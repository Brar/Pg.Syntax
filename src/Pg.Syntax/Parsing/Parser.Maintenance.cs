using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// REINDEX, CLUSTER, REPACK, REFRESH MATERIALIZED VIEW and WAIT FOR (docs/grammar-spec/chunk-08.md, DP-08-07;
/// chunk-10.md, DP-10-09, DP-10-10; chunk-04.md, DP-04-12; chunk-14.md, DP-14-40), and the values of storage
/// parameters (chunk-02.md, DP-02-16; chunk-05.md, DP-05-25, DP-05-26).
/// </content>
internal sealed partial class Parser
{
    /// <summary>gram.y: opt_utility_option_list. Options in parentheses, or nothing.</summary>
    private void ParseOptUtilityOptionList()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseUtilityOptionList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: ReindexStmt, reindex_target_relation, reindex_target_all, opt_concurrently, opt_single_name. The
    /// target's keyword decides what is named; a system or a database needs no name (DP-08-07).
    /// </summary>
    private void ParseReindexStmt()
    {
        int m = LrMark();
        EatToken();
        ParseOptUtilityOptionList();
        switch (_cur)
        {
            case SyntaxKind.IndexKeyword:
            case SyntaxKind.TableKeyword:
                EatToken();
                ParseOptKeyword(SyntaxKind.ConcurrentlyKeyword);
                ParseQualifiedName();
                break;

            case SyntaxKind.SchemaKeyword:
                EatToken();
                ParseOptKeyword(SyntaxKind.ConcurrentlyKeyword);
                ExpectColId();
                break;

            case SyntaxKind.SystemKeyword:
            case SyntaxKind.DatabaseKeyword:
                {
                    EatToken();
                    ParseOptKeyword(SyntaxKind.ConcurrentlyKeyword);
                    int name = LrMark();
                    if (ParserKinds.IsColId(_cur))
                    {
                        EatToken();
                    }

                    LrReduce(name);     // opt_single_name, also when empty
                    break;
                }

            default:
                SyntaxError();
                return;
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RepackStmt (the REPACK forms), opt_usingindex. USING INDEX takes a name only after a relation
    /// (DP-10-09).
    /// </summary>
    private void ParseRepackStmt()
    {
        int m = LrMark();
        EatToken();
        ParseOptUtilityOptionList();
        if (ParserKinds.IsColId(_cur))
        {
            ParseQualifiedName();
            int columns = LrMark();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                ParseNameList();
                Expect(SyntaxKind.CloseParenToken);
            }

            LrReduce(columns);      // opt_name_list, also when empty
            int index = LrMark();
            if (_cur == SyntaxKind.UsingKeyword)
            {
                EatToken();
                Expect(SyntaxKind.IndexKeyword);
                if (ParserKinds.IsColId(_cur))
                {
                    EatToken();     // USING INDEX name is part of the statement's own rule
                    LrReduce(m);
                    return;
                }
            }

            LrReduce(index);        // opt_usingindex, also when empty
        }
        else
        {
            int index = LrMark();
            if (_cur == SyntaxKind.UsingKeyword)
            {
                EatToken();
                Expect(SyntaxKind.IndexKeyword);
            }

            LrReduce(index);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RepackStmt (the CLUSTER forms), opt_verbose, cluster_index_specification. Options in parentheses or
    /// VERBOSE; then nothing, a table with an optional index, or the old <c>index ON table</c> (DP-10-10).
    /// </summary>
    private void ParseClusterStmt()
    {
        int m = LrMark();
        EatToken();
        int options = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseUtilityOptionList();
            Expect(SyntaxKind.CloseParenToken);
            if (ParserKinds.IsColId(_cur))
            {
                ParseQualifiedName();
                ParseClusterIndexSpecification();
            }
            else
            {
                LrReduce(options);  // opt_utility_option_list
            }

            LrReduce(m);
            return;
        }

        bool ends = _cur is SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken;
        if (_cur == SyntaxKind.VerboseKeyword)
        {
            EatToken();
            if (_cur is SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken)
            {
                LrReduce(m);        // CLUSTER VERBOSE
                return;
            }
        }
        else if (ends)
        {
            LrReduce(options);      // opt_utility_option_list: EMPTY
            LrReduce(m);
            return;
        }

        LrReduce(options);          // opt_verbose, also when empty
        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return;
        }

        if (Peek() == SyntaxKind.OnKeyword)
        {
            EatToken();
            EatToken();
            ParseQualifiedName();
        }
        else
        {
            ParseQualifiedName();
            ParseClusterIndexSpecification();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: cluster_index_specification. <c>USING index</c>, or nothing.</summary>
    private void ParseClusterIndexSpecification()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.UsingKeyword)
        {
            EatToken();
            ExpectColId();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: RefreshMatViewStmt, opt_with_data. WITH is the clause only as the plain token: before TIME or
    /// ORDINALITY the filter makes another token of it, which nothing accepts here (DP-04-12).
    /// </summary>
    private void ParseRefreshMatViewStmt()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.MaterializedKeyword);
        Expect(SyntaxKind.ViewKeyword);
        ParseOptKeyword(SyntaxKind.ConcurrentlyKeyword);
        ParseQualifiedName();
        int data = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            TryEat(SyntaxKind.NoKeyword);
            Expect(SyntaxKind.DataKeyword);
        }

        LrReduce(data);             // opt_with_data, also when empty
        LrReduce(m);
    }

    /// <summary>gram.y: WaitStmt, opt_wait_with_clause. <c>WAIT FOR LSN 'lsn' [WITH (options)]</c> (DP-14-40).</summary>
    private void ParseWaitStmt()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.ForKeyword);
        Expect(SyntaxKind.LsnKeyword);
        Expect(SyntaxKind.StringLiteralToken);
        int with = LrMark();
        if (_cur == SyntaxKind.WithKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseUtilityOptionList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(with);             // opt_wait_with_clause, also when empty
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: reloptions, reloption_list, reloption_elem. Storage parameters in parentheses: a label, an optional
    /// second label after a dot, and an optional value (DP-02-16).
    /// </summary>
    private void ParseReloptions()
    {
        int m = LrMark();
        Expect(SyntaxKind.OpenParenToken);
        int list = LrMark();
        while (true)
        {
            int element = LrMark();
            ExpectColLabel();
            if (_cur == SyntaxKind.DotToken)
            {
                EatToken();
                ExpectColLabel();
            }

            if (_cur == SyntaxKind.EqualsToken)
            {
                EatToken();
                ParseDefArg();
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
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: def_arg, qual_all_Op, NumericOnly. A definition's value: a type, a reserved keyword, an operator, a
    /// number, a string or NONE. A sign is part of a number only directly before one; OPERATOR begins the
    /// operator syntax only before a parenthesis (DP-05-25, DP-15-10).
    /// </summary>
    private void ParseDefArg()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.PlusToken:
            case SyntaxKind.MinusToken:
                EatToken();
                if (_cur is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken)
                {
                    EatToken();
                    LrReduce(m);
                }

                break;

            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
            case SyntaxKind.StringLiteralToken:
            case SyntaxKind.NoneKeyword:
                EatToken();
                break;

            case SyntaxKind.OperatorKeyword when Peek() == SyntaxKind.OpenParenToken:
                ParseOperatorSyntax();
                break;

            default:
                if (IsOperator(_cur) || ParserKinds.IsReservedKeyword(_cur))
                {
                    EatToken();
                }
                else
                {
                    ParseFuncType();
                }

                break;
        }
    }
}
