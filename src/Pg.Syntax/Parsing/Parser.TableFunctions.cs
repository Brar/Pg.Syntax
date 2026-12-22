using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>XMLTABLE and JSON_TABLE (docs/grammar-spec/chunk-12.md, DP-12-14 to DP-12-19).</content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: xmltable, xml_namespace_list, xml_namespace_el, xmltable_column_list. XMLNAMESPACES begins the
    /// namespace list only before <c>(</c>; otherwise it is a column of the row expression (DP-12-14).
    /// </summary>
    private void ParseXmlTable()
    {
        int m = LrMark();
        EatToken();
        EatToken();
        if (_cur == SyntaxKind.XmlnamespacesKeyword && Peek() == SyntaxKind.OpenParenToken)
        {
            EatToken();
            EatToken();
            int list = LrMark();
            while (true)
            {
                // xml_namespace_el: b_expr AS ColLabel | DEFAULT b_expr
                int element = LrMark();
                if (_cur == SyntaxKind.DefaultKeyword)
                {
                    EatToken();
                    ParseExpr(0, ExprFlags.Restricted);
                }
                else
                {
                    ParseExpr(0, ExprFlags.Restricted);
                    Expect(SyntaxKind.AsKeyword);
                    ExpectColLabel();
                }

                LrReduce(element);
                LrReduce(list);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }

            Expect(SyntaxKind.CloseParenToken);
            Expect(SyntaxKind.CommaToken);
        }

        ParsePrimaryOnly();
        ParseXmlExistsArgument();
        Expect(SyntaxKind.ColumnsKeyword);
        int columns = LrMark();
        ParseXmlTableColumn();
        LrReduce(columns);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseXmlTableColumn();
            LrReduce(columns);
        }

        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: xmlexists_argument, xml_passing_mech. <c>PASSING [BY REF | BY VALUE] c_expr [BY REF | BY VALUE]</c>:
    /// BY is the passing mechanism only before REF or VALUE.
    /// </summary>
    private void ParseXmlExistsArgument()
    {
        int m = LrMark();
        Expect(SyntaxKind.PassingKeyword);
        if (_cur == SyntaxKind.ByKeyword && Peek() is SyntaxKind.RefKeyword or SyntaxKind.ValueKeyword)
        {
            int mechanism = LrMark();
            EatToken();
            EatToken();
            LrReduce(mechanism);
        }

        ParsePrimaryOnly();
        if (_cur == SyntaxKind.ByKeyword)
        {
            int mechanism = LrMark();
            EatToken();
            if (_cur is SyntaxKind.RefKeyword or SyntaxKind.ValueKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(mechanism);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: xmltable_column_el, xmltable_column_option_list, xmltable_column_option_el. The options are checked
    /// when the column is complete, which is after the token behind them is read (DP-12-15, CHK-12-01 to
    /// CHK-12-05).
    /// </summary>
    private void ParseXmlTableColumn()
    {
        int m = LrMark();
        int column = _pos;
        ExpectColId();
        if (_cur == SyntaxKind.ForKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OrdinalityKeyword);
            LrReduce(m);
            return;
        }

        ParseTypename();

        // What the action finds when it walks the options in their order: the first failure wins.
        ParseErrorCode failure = ParseErrorCode.None;
        int failureToken = -1;
        bool hasDefault = false;
        bool hasPath = false;
        bool hasNullability = false;
        int list = LrMark();
        while (_cur is SyntaxKind.IdentifierToken or SyntaxKind.DefaultKeyword or SyntaxKind.NotKeyword or SyntaxKind.NullKeyword or SyntaxKind.PathKeyword)
        {
            int option = LrMark();
            int token = _pos;
            ParseErrorCode found = ParseErrorCode.None;
            switch (_cur)
            {
                case SyntaxKind.NotKeyword:
                    EatToken();
                    Expect(SyntaxKind.NullKeyword);
                    found = Seen(ref hasNullability, ParseErrorCode.XmlTableConflictingNull);
                    break;
                case SyntaxKind.NullKeyword:
                    EatToken();
                    found = Seen(ref hasNullability, ParseErrorCode.XmlTableConflictingNull);
                    break;
                case SyntaxKind.DefaultKeyword:
                    EatToken();
                    ParseExpr(0, ExprFlags.Restricted);
                    found = Seen(ref hasDefault, ParseErrorCode.XmlTableOnlyOneDefault);
                    break;
                case SyntaxKind.PathKeyword:
                    EatToken();
                    ParseExpr(0, ExprFlags.Restricted);
                    found = Seen(ref hasPath, ParseErrorCode.XmlTableOnlyOnePath);
                    break;
                default:
                    {
                        // IDENT b_expr: the name decides what the option is.
                        EatToken();
                        ParseExpr(0, ExprFlags.Restricted);
                        string name = _stopped ? "" : NameOf(token);
                        if (name == "__pg__is_not_null")
                        {
                            Report(ParseErrorCode.XmlTableOptionNameNotAllowed, _pos, _tokens[token].Start, -1, name);
                        }

                        found = name switch
                        {
                            "default" => Seen(ref hasDefault, ParseErrorCode.XmlTableOnlyOneDefault),
                            "path" => Seen(ref hasPath, ParseErrorCode.XmlTableOnlyOnePath),
                            _ => ParseErrorCode.XmlTableUnrecognizedOption,
                        };
                        break;
                    }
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
                ParseErrorCode.XmlTableConflictingNull => NameOf(column),
                ParseErrorCode.XmlTableUnrecognizedOption => NameOf(failureToken),
                _ => null,
            };
            Report(failure, _pos, _tokens[failureToken].Start, -1, argument);
        }

        LrReduce(m);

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
    /// gram.y: json_table, json_table_path_name_opt. The path must be a plain string constant, which is checked
    /// right after the closing parenthesis (DP-12-19, CHK-12-06).
    /// </summary>
    private void ParseJsonTable()
    {
        int m = LrMark();
        EatToken();
        EatToken();
        ParseJsonValueExpr();
        Expect(SyntaxKind.CommaToken);
        Operand path = ParseExpr(0, ExprFlags.None);
        int q = LrMark();
        if (_cur == SyntaxKind.AsKeyword)
        {
            EatToken();
            ExpectColId();
        }

        LrReduce(q);            // json_table_path_name_opt
        ParseJsonPassing();
        Expect(SyntaxKind.ColumnsKeyword);
        Expect(SyntaxKind.OpenParenToken);
        ParseJsonTableColumns();
        Expect(SyntaxKind.CloseParenToken);
        ParseJsonBehaviorClause(onErrorOnly: true);
        Expect(SyntaxKind.CloseParenToken);
        if (path.Kind != OperandKind.StringConstant)
        {
            Check(ParseErrorCode.JsonTablePathNotString, Trigger.LastShifted, path.FirstToken);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: json_table_column_definition_list.</summary>
    private void ParseJsonTableColumns()
    {
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        ParseJsonTableColumn();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseJsonTableColumn();
            LrReduce(m);
        }

        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: json_table_column_definition, path_opt, json_table_column_path_clause_opt. NESTED begins nested
    /// columns only before PATH or a string; otherwise it is a column's name (DP-12-17, DP-12-18).
    /// </summary>
    private void ParseJsonTableColumn()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.NestedKeyword && Peek() is SyntaxKind.PathKeyword or SyntaxKind.StringLiteralToken)
        {
            EatToken();
            int path = LrMark();
            TryEat(SyntaxKind.PathKeyword);
            LrReduce(path);     // path_opt, also when empty
            Expect(SyntaxKind.StringLiteralToken);
            if (_cur == SyntaxKind.AsKeyword)
            {
                EatToken();
                ExpectColId();
            }

            Expect(SyntaxKind.ColumnsKeyword);
            Expect(SyntaxKind.OpenParenToken);
            ParseJsonTableColumns();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
            return;
        }

        ExpectColId();
        if (_cur == SyntaxKind.ForKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OrdinalityKeyword);
            LrReduce(m);
            return;
        }

        ParseTypename();
        if (_cur == SyntaxKind.ExistsKeyword)
        {
            EatToken();
            ParseJsonColumnPath();
            ParseJsonBehaviorClause(onErrorOnly: true);
            LrReduce(m);
            return;
        }

        if (_cur == ParserKinds.FormatLa)
        {
            ParseJsonFormat();
        }

        ParseJsonColumnPath();
        ParseJsonWrapper();
        ParseJsonQuotes();
        ParseJsonBehaviorClause(onErrorOnly: false);
        LrReduce(m);
    }

    private void ParseJsonColumnPath()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.PathKeyword)
        {
            EatToken();
            Expect(SyntaxKind.StringLiteralToken);
        }

        LrReduce(m);
    }
}
