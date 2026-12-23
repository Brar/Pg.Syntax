using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// WITH and its common table expressions, and SELECT … INTO (docs/grammar-spec/chunk-11.md, DP-11-01, DP-11-02,
/// DP-11-07, DP-11-21).
/// </content>
internal sealed partial class Parser
{
    private static bool IsDataModification(SyntaxKind kind) =>
        kind is SyntaxKind.InsertKeyword or SyntaxKind.UpdateKeyword or SyntaxKind.DeleteKeyword or SyntaxKind.MergeKeyword;

    /// <summary>
    /// gram.y: with_clause, cte_list. RECURSIVE is the keyword only before a name; otherwise it is the name of the
    /// first table expression (DP-11-02).
    /// </summary>
    private WithClauseSyntax ParseWithClause()
    {
        int m = LrMark();
        bool plainWith = _cur == SyntaxKind.WithKeyword;
        int with = Eat();
        int recursive = plainWith && _cur == SyntaxKind.RecursiveKeyword && ParserKinds.IsColId(Peek()) ? Eat() : TokenHandle.None;
        int list = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(ParseCommonTableExpr());
        LrReduce(list);
        while (!IsStatementOfWithClause() && EatComma(Element.Name))
        {
            Add(ParseCommonTableExpr());
            LrReduce(list);
        }

        LrReduce(m);
        Separated<CommonTableExpressionSyntax> expressions = TakeSeparated<CommonTableExpressionSyntax>(nodes);
        return new WithClauseSyntax(_tree, with, recursive, expressions.Nodes, expressions.Separators);
    }

    /// <summary>
    /// gram.y: common_table_expr, opt_name_list, opt_materialized, opt_search_clause, opt_cycle_clause, columnList,
    /// columnElem, PreparableStmt (DP-11-21).
    /// </summary>
    private CommonTableExpressionSyntax ParseCommonTableExpr()
    {
        if (!EnterRecursion())
        {
            return MissingCommonTableExpr(MissingPlaceholder());
        }

        int m = LrMark();
        if (IsStatementOfWithClause())
        {
            // Only a comma too many.
            RecoveryError();
            LeaveRecursion();
            return MissingCommonTableExpr(MissingPlaceholder());
        }

        int name = ExpectColId();

        int q = LrMark();

        // In WITH a (SELECT ...) the AS is missing: the error is known, at the token behind the parenthesis.
        ColumnNameListSyntax? columns = _cur == SyntaxKind.OpenParenToken
            && !(_recovering && NextToken(_pos) == _knownError && Peek() is SyntaxKind.SelectKeyword or SyntaxKind.WithKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword)
            ? ParseColumnNameList() : null;
        LrReduce(q);            // opt_name_list, also when empty
        int asKeyword = Expect(SyntaxKind.AsKeyword);
        q = LrMark();
        int not = EatOptional(SyntaxKind.NotKeyword);
        int materialized = not != TokenHandle.None ? Expect(SyntaxKind.MaterializedKeyword) : EatOptional(SyntaxKind.MaterializedKeyword);
        LrReduce(q);            // opt_materialized
        int open = Expect(SyntaxKind.OpenParenToken);
        StatementSyntax statement;
        if (IsDataModification(_cur))
        {
            int first = _pos;
            int missing = _tree.MissingCount;
            int mark = LrMark();
            LrReduce(mark);     // opt_with_clause: EMPTY
            ParseDataModificationOnly(mark, open);
            statement = UnmodeledOrMissing(first, missing);
        }
        else
        {
            statement = ParseSelectStatement();
        }

        int close = Expect(SyntaxKind.CloseParenToken);
        q = LrMark();
        CteSearchClauseSyntax? search = null;
        if (_cur == SyntaxKind.SearchKeyword)
        {
            int keyword = Eat();
            int order = ExpectOneOf(SyntaxKind.DepthKeyword, SyntaxKind.BreadthKeyword);
            int firstKeyword = Expect(SyntaxKind.FirstKeyword);
            int by = Expect(SyntaxKind.ByKeyword);
            Separated<NameSyntax> names = ParseNameList();        // columnList has the shape of name_list
            search = new CteSearchClauseSyntax(
                _tree, keyword, order, firstKeyword, by, names.Nodes, names.Separators, Expect(SyntaxKind.SetKeyword), ExpectColId());
        }

        LrReduce(q);            // opt_search_clause
        q = LrMark();
        CteCycleClauseSyntax? cycle = null;
        if (_cur == SyntaxKind.CycleKeyword)
        {
            int keyword = Eat();
            Separated<NameSyntax> names = ParseNameList();
            int set = Expect(SyntaxKind.SetKeyword);
            int mark = ExpectColId();
            int to = EatOptional(SyntaxKind.ToKeyword);
            ExpressionSyntax? value = null;
            int defaultKeyword = TokenHandle.None;
            ExpressionSyntax? defaultValue = null;
            if (to != TokenHandle.None)
            {
                value = ParseAexprConst();
                defaultKeyword = Expect(SyntaxKind.DefaultKeyword);
                defaultValue = ParseAexprConst();
            }

            cycle = new CteCycleClauseSyntax(
                _tree, keyword, names.Nodes, names.Separators, set, mark, to, value, defaultKeyword, defaultValue,
                Expect(SyntaxKind.UsingKeyword), ExpectColId());
        }

        LrReduce(q);            // opt_cycle_clause
        LrReduce(m);
        LeaveRecursion();
        return new CommonTableExpressionSyntax(_tree, name, columns, asKeyword, not, materialized, open, statement, close, search, cycle);
    }

    /// <summary>
    /// While recovering, at the known error: whether the statement that a WITH clause belongs to begins here, and not
    /// another expression of the clause. INSERT and the like are names too; then the error is behind them.
    /// </summary>
    private bool IsStatementOfWithClause() => _recovering
        && ((_pos >= _knownError && _cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword)
            || (_pos == _knownError && _cur == SyntaxKind.ValuesKeyword)
            || (NextToken(_pos) == _knownError && IsDataModification(_cur)));

    private CommonTableExpressionSyntax MissingCommonTableExpr(int name) => new(
        _tree, name, null, Missing(SyntaxKind.AsKeyword), TokenHandle.None, TokenHandle.None, Missing(SyntaxKind.OpenParenToken),
        new MissingStatementSyntax(_tree, MissingPlaceholder()), Missing(SyntaxKind.CloseParenToken), null, null);

    /// <summary>
    /// gram.y: AexprConst, where nothing but a constant can stand: a literal, TRUE, FALSE, NULL, or a string with a
    /// type before it. No sign and no expression.
    /// </summary>
    private ExpressionSyntax ParseAexprConst()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
            case SyntaxKind.StringLiteralToken:
            case SyntaxKind.BitStringLiteralToken:
            case SyntaxKind.HexStringLiteralToken:
            case SyntaxKind.TrueKeyword:
            case SyntaxKind.FalseKeyword:
            case SyntaxKind.NullKeyword:
                return new LiteralExpressionSyntax(_tree, Eat());
        }

        if (BeginsTypedLiteral(_cur, Peek()))
        {
            // ConstTypename Sconst. Before any other token the keyword is the first part of a function's name.
            return ParseTypedLiteral(m);
        }

        // func_name Sconst | func_name '(' func_arg_list opt_sort_clause ')' Sconst
        int name;
        IndirectionSyntax[] indirection = [];
        if (ParserKinds.IsColId(_cur))
        {
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(_cur);
            DottedName dotted = ParseDottedName();
            name = dotted.Name;
            indirection = dotted.Indirection;
            if (!dotted.OnlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return ColumnOrMissing(name, indirection);
            }

            if (columnNameKeyword && indirection.Length == 0)
            {
                SyntaxError();
                return ColumnOrMissing(name, indirection);
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            name = EatName();
        }
        else
        {
            SyntaxError();
            return MissingExpression();
        }

        LrReduce(m);            // func_name
        ExpressionSyntax literal;
        if (_cur != SyntaxKind.OpenParenToken)
        {
            literal = new TypedLiteralExpressionSyntax(
                _tree, new GenericTypeNameSyntax(_tree, name, indirection, null), Expect(SyntaxKind.StringLiteralToken), null);
        }
        else
        {
            int open = Eat();
            int list = LrMark();
            NodeListMark nodes = BeginNodes();
            Add(ParseFuncArgExpr(TokenHandle.None, out int firstNamed));
            LrReduce(list);
            while (EatComma(Element.Argument))
            {
                Add(ParseFuncArgExpr(TokenHandle.None, out int named));
                if (firstNamed < 0)
                {
                    firstNamed = named;
                }

                LrReduce(list);
            }

            Separated<FunctionArgumentSyntax> arguments = TakeSeparated<FunctionArgumentSyntax>(nodes);
            int sort = LrMark();
            int orderBy = _cur == SyntaxKind.OrderKeyword ? _pos : -1;
            OrderByClauseSyntax? order = orderBy >= 0 ? ParseSortClause(out _) : null;
            LrReduce(sort);
            literal = FinishTypedLiteral(
                name, indirection,
                new FunctionArgumentListSyntax(
                    _tree, open, TokenHandle.None, TokenHandle.None, arguments.Nodes, arguments.Separators, order, Expect(SyntaxKind.CloseParenToken)),
                new ArgumentFacts(true, false, false, firstNamed, orderBy));
        }

        LrReduce(m);
        return literal;
    }

    /// <summary>
    /// gram.y: into_clause (after INTO), OptTempTableName, opt_table. TEMP, TEMPORARY, UNLOGGED, LOCAL and GLOBAL
    /// are the keywords only before what can follow them as such; otherwise they begin the table's name (DP-11-07).
    /// </summary>
    /// <param name="into">The handle of the INTO.</param>
    private IntoClauseSyntax ParseIntoTarget(int into)
    {
        int m = LrMark();
        SyntaxKind next = Peek();
        int global = -1;
        int scope = TokenHandle.None;
        int persistence = TokenHandle.None;
        int table = TokenHandle.None;
        switch (_cur)
        {
            case SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword or SyntaxKind.UnloggedKeyword
                when !(next is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken
                    || (FollowsTargetExpression(next) && next is not (SyntaxKind.IntoKeyword or SyntaxKind.CommaToken))):
                persistence = Eat();
                table = ParseOptTable();
                break;

            case SyntaxKind.LocalKeyword or SyntaxKind.GlobalKeyword when next is SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword:
                if (_cur == SyntaxKind.GlobalKeyword)
                {
                    global = _pos;
                }

                scope = Eat();
                persistence = ExpectOneOf(SyntaxKind.TempKeyword, SyntaxKind.TemporaryKeyword);
                table = ParseOptTable();
                break;

            case SyntaxKind.TableKeyword:
                table = Eat();
                break;
        }

        var clause = new IntoClauseSyntax(_tree, into, scope, persistence, table, ParseQualifiedName());
        if (global >= 0)
        {
            // NW-11-01, NW-11-02: when the rule is reduced, which is after the token behind the name is read.
            Warn(ParseErrorCode.GlobalIsDeprecated, Trigger.Lookahead, global);
        }

        LrReduce(m);
        return clause;
    }

    /// <summary>gram.y: opt_table.</summary>
    private int ParseOptTable()
    {
        int m = LrMark();
        int table = EatOptional(SyntaxKind.TableKeyword);
        LrReduce(m);
        return table;
    }
}
