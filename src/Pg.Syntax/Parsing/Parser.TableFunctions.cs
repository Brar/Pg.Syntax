using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>XMLTABLE and JSON_TABLE (docs/grammar-spec/chunk-12.md, DP-12-14 to DP-12-19).</content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: table_ref ([LATERAL] xmltable opt_alias_clause), xmltable, xml_namespace_list, xml_namespace_el,
    /// xmltable_column_list. XMLNAMESPACES begins the namespace list only before <c>(</c>; otherwise it is a column of
    /// the row expression (DP-12-14).
    /// </summary>
    /// <param name="lateral">The handle of the LATERAL before it, or of no token.</param>
    private XmlTableReferenceSyntax ParseXmlTable(int lateral)
    {
        int m = LrMark();
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        XmlNamespacesClauseSyntax? namespaces = null;
        int comma = TokenHandle.None;
        if (_cur == SyntaxKind.XmlnamespacesKeyword && Peek() == SyntaxKind.OpenParenToken)
        {
            int namespacesKeyword = Eat();
            int namespacesOpen = Expect(SyntaxKind.OpenParenToken);
            int list = LrMark();
            NodeListMark elements = BeginNodes();
            while (true)
            {
                // xml_namespace_el: b_expr AS ColLabel | DEFAULT b_expr
                int element = LrMark();
                int defaultKeyword = EatOptional(SyntaxKind.DefaultKeyword);
                ExpressionSyntax uri = ParseBExpr();
                Add(defaultKeyword != TokenHandle.None
                    ? new XmlNamespaceSyntax(_tree, defaultKeyword, uri, TokenHandle.None, TokenHandle.None)
                    : new XmlNamespaceSyntax(_tree, TokenHandle.None, uri, Expect(SyntaxKind.AsKeyword), ExpectColLabel()));
                LrReduce(element);
                LrReduce(list);
                if (!EatComma(Element.Expression))
                {
                    break;
                }
            }

            Separated<XmlNamespaceSyntax> nodes = TakeSeparated<XmlNamespaceSyntax>(elements);
            namespaces = new XmlNamespacesClauseSyntax(
                _tree, namespacesKeyword, namespacesOpen, nodes.Nodes, nodes.Separators, Expect(SyntaxKind.CloseParenToken));
            comma = Expect(SyntaxKind.CommaToken);
        }

        ExpressionSyntax row = ParsePrimaryOnly();
        XmlPassingClauseSyntax passing = ParseXmlExistsArgument();
        int columnsKeyword = Expect(SyntaxKind.ColumnsKeyword);
        int columnsMark = LrMark();
        NodeListMark columnNodes = BeginNodes();
        Add(ParseXmlTableColumn());
        LrReduce(columnsMark);
        while (EatComma(Element.Name))
        {
            Add(ParseXmlTableColumn());
            LrReduce(columnsMark);
        }

        Separated<XmlTableColumnSyntax> columns = TakeSeparated<XmlTableColumnSyntax>(columnNodes);
        int close = Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
        return new XmlTableReferenceSyntax(
            _tree, lateral, keyword, open, namespaces, comma, row, passing, columnsKeyword, columns.Nodes, columns.Separators, close, ParseOptAliasClause());
    }

    /// <summary>
    /// gram.y: xmlexists_argument, xml_passing_mech. <c>PASSING [BY REF | BY VALUE] c_expr [BY REF | BY VALUE]</c>:
    /// BY is the passing mechanism only before REF or VALUE.
    /// </summary>
    private XmlPassingClauseSyntax ParseXmlExistsArgument()
    {
        int m = LrMark();
        int passing = Expect(SyntaxKind.PassingKeyword);
        XmlPassingMechanismSyntax? before = _cur == SyntaxKind.ByKeyword && Peek() is SyntaxKind.RefKeyword or SyntaxKind.ValueKeyword
            ? ParseXmlPassingMechanism() : null;
        ExpressionSyntax document = ParsePrimaryOnly();
        XmlPassingMechanismSyntax? after = _cur == SyntaxKind.ByKeyword ? ParseXmlPassingMechanism() : null;
        LrReduce(m);
        return new XmlPassingClauseSyntax(_tree, passing, before, document, after);
    }

    /// <summary>gram.y: xml_passing_mech.</summary>
    private XmlPassingMechanismSyntax ParseXmlPassingMechanism()
    {
        int m = LrMark();
        var mechanism = new XmlPassingMechanismSyntax(_tree, Eat(), ExpectOneOf(SyntaxKind.RefKeyword, SyntaxKind.ValueKeyword));
        LrReduce(m);
        return mechanism;
    }

    /// <summary>
    /// gram.y: xmltable_column_el, xmltable_column_option_list, xmltable_column_option_el. The options are checked
    /// when the column is complete, which is after the token behind them is read (DP-12-15, CHK-12-01 to
    /// CHK-12-05).
    /// </summary>
    private XmlTableColumnSyntax ParseXmlTableColumn()
    {
        int m = LrMark();
        int column = _pos;
        int columnName = ExpectColId();
        if (_cur == SyntaxKind.ForKeyword)
        {
            var ordinality = new XmlTableOrdinalityColumnSyntax(_tree, columnName, Eat(), Expect(SyntaxKind.OrdinalityKeyword));
            LrReduce(m);
            return ordinality;
        }

        TypeNameSyntax type = ParseTypename(out _);

        // What the action finds when it walks the options in their order: the first failure wins.
        ParseErrorCode failure = ParseErrorCode.None;
        int failureToken = -1;
        bool hasDefault = false;
        bool hasPath = false;
        bool hasNullability = false;
        int list = LrMark();
        NodeListMark options = BeginNodes();

        // An option is never a name that a correction has inserted.
        while (_cur is SyntaxKind.IdentifierToken or SyntaxKind.DefaultKeyword or SyntaxKind.NotKeyword or SyntaxKind.NullKeyword or SyntaxKind.PathKeyword
            && !(_cur == SyntaxKind.IdentifierToken && IsInserted))
        {
            int option = LrMark();
            int token = _pos;
            SyntaxKind kind = _cur;
            ParseErrorCode found;
            if (kind is SyntaxKind.NotKeyword or SyntaxKind.NullKeyword)
            {
                Add(new XmlTableColumnOptionSyntax(_tree, EatOptional(SyntaxKind.NotKeyword), Expect(SyntaxKind.NullKeyword), null));
                found = Seen(ref hasNullability, ParseErrorCode.XmlTableConflictingNull);
            }
            else
            {
                Add(new XmlTableColumnOptionSyntax(_tree, TokenHandle.None, Eat(), ParseBExpr()));
                if (kind == SyntaxKind.IdentifierToken)
                {
                    // IDENT b_expr: the name decides what the option is.
                    string name = _stopped ? "" : NameOf(token);
                    if (name == "__pg__is_not_null")
                    {
                        Check(ParseErrorCode.XmlTableOptionNameNotAllowed, Trigger.Lookahead, token, name);
                        LrReduce(option);
                        LrReduce(list);
                        continue;
                    }

                    kind = name switch
                    {
                        "default" => SyntaxKind.DefaultKeyword,
                        "path" => SyntaxKind.PathKeyword,
                        _ => kind,
                    };
                }

                found = kind switch
                {
                    SyntaxKind.DefaultKeyword => Seen(ref hasDefault, ParseErrorCode.XmlTableOnlyOneDefault),
                    SyntaxKind.PathKeyword => Seen(ref hasPath, ParseErrorCode.XmlTableOnlyOnePath),
                    _ => ParseErrorCode.XmlTableUnrecognizedOption,
                };
            }

            if (found != ParseErrorCode.None && failure == ParseErrorCode.None)
            {
                failure = found;
                failureToken = token;
            }

            LrReduce(option);
            LrReduce(list);
        }

        if (failure != ParseErrorCode.None && !_stopped)
        {
            string? argument = failure switch
            {
                ParseErrorCode.XmlTableConflictingNull => columnName > 0 ? NameOf(column) : "",
                ParseErrorCode.XmlTableUnrecognizedOption => NameOf(failureToken),
                _ => null,
            };
            Check(failure, Trigger.Lookahead, failureToken, argument);
        }

        LrReduce(m);
        return new XmlTableValueColumnSyntax(_tree, columnName, type, TakeNodes<XmlTableColumnOptionSyntax>(options));

        static ParseErrorCode Seen(ref bool seen, ParseErrorCode second)
        {
            if (seen)
            {
                return second;
            }

            seen = true;
            return ParseErrorCode.None;
        }
    }

    /// <summary>
    /// gram.y: table_ref ([LATERAL] json_table opt_alias_clause), json_table. The path must be a plain string constant,
    /// which is checked right after the closing parenthesis (DP-12-19, CHK-12-06).
    /// </summary>
    /// <param name="lateral">The handle of the LATERAL before it, or of no token.</param>
    private JsonTableReferenceSyntax ParseJsonTable(int lateral)
    {
        int m = LrMark();
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        JsonInputSyntax document = ParseJsonValueExpr();
        int comma = Expect(SyntaxKind.CommaToken);
        Operand path = ParseExpr(0, ExprFlags.None);
        int q = LrMark();
        JsonTablePathNameSyntax? pathName = ParseJsonTablePathName();
        LrReduce(q);            // json_table_path_name_opt
        JsonPassingClauseSyntax? passing = ParseJsonPassing();
        JsonTableColumnsClauseSyntax columns = ParseJsonTableColumns();
        JsonBehaviorClauseSyntax? onError = ParseJsonBehaviorClause(onErrorOnly: true).OnError;
        int close = Expect(SyntaxKind.CloseParenToken);
        if (path.Kind != OperandKind.StringConstant && !path.Node.ContainsMissing)
        {
            Check(ParseErrorCode.JsonTablePathNotString, Trigger.LastShifted, path.FirstToken);
        }

        LrReduce(m);
        return new JsonTableReferenceSyntax(
            _tree, lateral, keyword, open, document, comma, path.Node, pathName, passing, columns, onError, close, ParseOptAliasClause());
    }

    /// <summary>gram.y: json_table_path_name_opt. <c>AS name</c>, or nothing.</summary>
    private JsonTablePathNameSyntax? ParseJsonTablePathName() =>
        _cur == SyntaxKind.AsKeyword ? new JsonTablePathNameSyntax(_tree, Eat(), ExpectColId()) : null;

    /// <summary>gram.y: json_table_column_definition_list, with the COLUMNS and the parentheses around it.</summary>
    private JsonTableColumnsClauseSyntax ParseJsonTableColumns()
    {
        int keyword = Expect(SyntaxKind.ColumnsKeyword);
        int open = Expect(SyntaxKind.OpenParenToken);
        if (!EnterRecursion())
        {
            return new JsonTableColumnsClauseSyntax(_tree, keyword, open, [], [], Missing(SyntaxKind.CloseParenToken));
        }

        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(ParseJsonTableColumn());
        LrReduce(m);
        while (EatComma(Element.Name))
        {
            Add(ParseJsonTableColumn());
            LrReduce(m);
        }

        LeaveRecursion();
        Separated<JsonTableColumnSyntax> columns = TakeSeparated<JsonTableColumnSyntax>(nodes);
        return new JsonTableColumnsClauseSyntax(_tree, keyword, open, columns.Nodes, columns.Separators, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: json_table_column_definition, path_opt, json_table_column_path_clause_opt. NESTED begins nested
    /// columns only before PATH or a string; otherwise it is a column's name (DP-12-17, DP-12-18).
    /// </summary>
    private JsonTableColumnSyntax ParseJsonTableColumn()
    {
        int m = LrMark();
        JsonTableColumnSyntax column;
        if (_cur == SyntaxKind.NestedKeyword && Peek() is SyntaxKind.PathKeyword or SyntaxKind.StringLiteralToken)
        {
            int nested = Eat();
            int q = LrMark();
            int pathKeyword = EatOptional(SyntaxKind.PathKeyword);
            LrReduce(q);        // path_opt, also when empty
            column = new JsonTableNestedColumnSyntax(
                _tree, nested, pathKeyword, Expect(SyntaxKind.StringLiteralToken), ParseJsonTablePathName(), ParseJsonTableColumns());
            LrReduce(m);
            return column;
        }

        int name = ExpectColId();
        if (_cur == SyntaxKind.ForKeyword)
        {
            column = new JsonTableOrdinalityColumnSyntax(_tree, name, Eat(), Expect(SyntaxKind.OrdinalityKeyword));
            LrReduce(m);
            return column;
        }

        TypeNameSyntax type = ParseTypename(out _);
        if (_cur == SyntaxKind.ExistsKeyword)
        {
            int exists = Eat();
            JsonTablePathClauseSyntax? existsPath = ParseJsonColumnPath();
            column = new JsonTableExistsColumnSyntax(_tree, name, type, exists, existsPath, ParseJsonBehaviorClause(onErrorOnly: true).OnError);
            LrReduce(m);
            return column;
        }

        JsonFormatClauseSyntax? format = _cur == ParserKinds.FormatLa ? ParseJsonFormat() : null;
        JsonTablePathClauseSyntax? path = ParseJsonColumnPath();
        JsonWrapperClauseSyntax? wrapper = ParseJsonWrapper();
        JsonQuotesClauseSyntax? quotes = ParseJsonQuotes();
        (JsonBehaviorClauseSyntax? onEmpty, JsonBehaviorClauseSyntax? onError) = ParseJsonBehaviorClause(onErrorOnly: false);
        LrReduce(m);
        return new JsonTableRegularColumnSyntax(_tree, name, type, format, path, wrapper, quotes, onEmpty, onError);
    }

    /// <summary>gram.y: json_table_column_path_clause_opt.</summary>
    private JsonTablePathClauseSyntax? ParseJsonColumnPath()
    {
        int m = LrMark();
        JsonTablePathClauseSyntax? path = _cur == SyntaxKind.PathKeyword
            ? new JsonTablePathClauseSyntax(_tree, Eat(), Expect(SyntaxKind.StringLiteralToken))
            : null;
        LrReduce(m);
        return path;
    }
}
