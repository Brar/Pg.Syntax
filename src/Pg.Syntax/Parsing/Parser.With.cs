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
    private void ParseWithClause()
    {
        int m = LrMark();
        bool plainWith = _cur == SyntaxKind.WithKeyword;
        EatToken();
        if (plainWith && _cur == SyntaxKind.RecursiveKeyword && ParserKinds.IsColId(Peek()))
        {
            EatToken();
        }

        int list = LrMark();
        ParseCommonTableExpr();
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseCommonTableExpr();
            LrReduce(list);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: common_table_expr, opt_name_list, opt_materialized, opt_search_clause, opt_cycle_clause, columnList,
    /// columnElem, PreparableStmt (DP-11-21).
    /// </summary>
    private void ParseCommonTableExpr()
    {
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        ExpectColId();
        int q = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseNameList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);            // opt_name_list, also when empty
        Expect(SyntaxKind.AsKeyword);
        q = LrMark();
        if (_cur == SyntaxKind.MaterializedKeyword)
        {
            EatToken();
        }
        else if (_cur == SyntaxKind.NotKeyword)
        {
            EatToken();
            Expect(SyntaxKind.MaterializedKeyword);
        }

        LrReduce(q);            // opt_materialized
        Expect(SyntaxKind.OpenParenToken);
        if (IsDataModification(_cur))
        {
            int statement = LrMark();
            LrReduce(statement);    // opt_with_clause: EMPTY
            ParseDataModification(statement);
        }
        else
        {
            ParseSelectStmt(dataModificationAllowed: true);
        }

        Expect(SyntaxKind.CloseParenToken);
        q = LrMark();
        if (_cur == SyntaxKind.SearchKeyword)
        {
            EatToken();
            if (_cur is SyntaxKind.DepthKeyword or SyntaxKind.BreadthKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            Expect(SyntaxKind.FirstKeyword);
            Expect(SyntaxKind.ByKeyword);
            ParseNameList();        // columnList has the shape of name_list
            Expect(SyntaxKind.SetKeyword);
            ExpectColId();
        }

        LrReduce(q);            // opt_search_clause
        q = LrMark();
        if (_cur == SyntaxKind.CycleKeyword)
        {
            EatToken();
            ParseNameList();
            Expect(SyntaxKind.SetKeyword);
            ExpectColId();
            if (_cur == SyntaxKind.ToKeyword)
            {
                EatToken();
                ParseAexprConst();
                Expect(SyntaxKind.DefaultKeyword);
                ParseAexprConst();
            }

            Expect(SyntaxKind.UsingKeyword);
            ExpectColId();
        }

        LrReduce(q);            // opt_cycle_clause
        LrReduce(m);
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: AexprConst, where nothing but a constant can stand: a literal, TRUE, FALSE, NULL, or a string with a
    /// type before it. No sign and no expression.
    /// </summary>
    private void ParseAexprConst()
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
                EatToken();
                return;

        }

        if (BeginsTypedLiteral(_cur, Peek()))
        {
            // ConstTypename Sconst. Before any other token the keyword is the first part of a function's name.
            ParseTypedLiteral(m);
            return;
        }

        // func_name Sconst | func_name '(' func_arg_list opt_sort_clause ')' Sconst
        if (ParserKinds.IsColId(_cur))
        {
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(_cur);
            DottedName name = ParseDottedName();
            if (!name.OnlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return;
            }

            if (columnNameKeyword && !name.HasIndirection)
            {
                SyntaxError();
                return;
            }
        }
        else if (ParserKinds.IsTypeFunctionName(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
            return;
        }

        LrReduce(m);            // func_name
        int firstNamed = -1;
        int orderBy = -1;
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            int list = LrMark();
            firstNamed = ParseFuncArgExpr();
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                int named = ParseFuncArgExpr();
                if (firstNamed < 0)
                {
                    firstNamed = named;
                }

                LrReduce(list);
            }

            int sort = LrMark();
            if (_cur == SyntaxKind.OrderKeyword)
            {
                orderBy = _pos;
                ParseSortClause();
            }

            LrReduce(sort);
            Expect(SyntaxKind.CloseParenToken);
        }

        Expect(SyntaxKind.StringLiteralToken);
        if (firstNamed >= 0)
        {
            Check(ParseErrorCode.TypeModifierParameterName, Trigger.LastShifted, firstNamed);
        }
        else if (orderBy >= 0)
        {
            Check(ParseErrorCode.TypeModifierOrderBy, Trigger.LastShifted, orderBy);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: into_clause (after INTO), OptTempTableName, opt_table. TEMP, TEMPORARY, UNLOGGED, LOCAL and GLOBAL
    /// are the keywords only before what can follow them as such; otherwise they begin the table's name (DP-11-07).
    /// </summary>
    private void ParseIntoTarget()
    {
        int m = LrMark();
        SyntaxKind next = Peek();
        int global = -1;
        switch (_cur)
        {
            case SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword or SyntaxKind.UnloggedKeyword
                when !(next is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken
                    || (FollowsTargetExpression(next) && next is not (SyntaxKind.IntoKeyword or SyntaxKind.CommaToken))):
                EatToken();
                ParseOptTable();
                break;

            case SyntaxKind.LocalKeyword or SyntaxKind.GlobalKeyword when next is SyntaxKind.TempKeyword or SyntaxKind.TemporaryKeyword:
                if (_cur == SyntaxKind.GlobalKeyword)
                {
                    global = _pos;
                }

                EatToken();
                EatToken();
                ParseOptTable();
                break;

            case SyntaxKind.TableKeyword:
                EatToken();
                break;
        }

        ParseQualifiedName();
        if (global >= 0)
        {
            // NW-11-01, NW-11-02: when the rule is reduced, which is after the token behind the name is read.
            Warn(ParseErrorCode.GlobalIsDeprecated, Trigger.Lookahead, global);
        }

        LrReduce(m);
    }

    private void ParseOptTable()
    {
        int m = LrMark();
        TryEat(SyntaxKind.TableKeyword);
        LrReduce(m);
    }
}
