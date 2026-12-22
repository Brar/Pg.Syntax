using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// More utility statements: cursors, TRUNCATE, LOCK, DO, VACUUM and ANALYZE (docs/grammar-spec/chunk-06.md,
/// DP-06-12, DP-06-16; chunk-08.md, DP-08-01; chunk-10.md, DP-10-11 to DP-10-13, DP-10-27; chunk-11.md, DP-11-20).
/// </content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: DeclareCursorStmt, cursor_options, opt_hold. The word after DECLARE is always the cursor's name;
    /// the options follow it (DP-11-20).
    /// </summary>
    private void ParseDeclareCursorStmt()
    {
        int m = LrMark();
        EatToken();
        ExpectColId();

        // cursor_options begins empty, and bison pushes that before it reads on.
        int options = LrMark();
        LrReduce(options, Trigger.LastShifted);
        while (true)
        {
            if (_cur == SyntaxKind.NoKeyword)
            {
                EatToken();
                Expect(SyntaxKind.ScrollKeyword);
            }
            else if (_cur is SyntaxKind.ScrollKeyword or SyntaxKind.BinaryKeyword or SyntaxKind.AsensitiveKeyword or SyntaxKind.InsensitiveKeyword)
            {
                EatToken();
            }
            else
            {
                break;
            }

            LrReduce(options);
        }

        Expect(SyntaxKind.CursorKeyword);
        int hold = LrMark();
        if (_cur is SyntaxKind.WithKeyword or SyntaxKind.WithoutKeyword)
        {
            EatToken();
            Expect(SyntaxKind.HoldKeyword);
        }

        LrReduce(hold);
        Expect(SyntaxKind.ForKeyword);
        ParseSelectStmt();
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: FetchStmt, fetch_args, from_in, opt_from_in. The direction words are unreserved, so each can be the
    /// cursor's name: it is, if the statement ends after it (DP-06-16).
    /// </summary>
    private void ParseFetchStmt()
    {
        int m = LrMark();
        EatToken();
        int arguments = LrMark();
        SyntaxKind next = Peek();
        bool ends = next is SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken;
        bool signed = next is SyntaxKind.IntegerLiteralToken or SyntaxKind.PlusToken or SyntaxKind.MinusToken;
        switch (_cur)
        {
            case SyntaxKind.NextKeyword or SyntaxKind.PriorKeyword or SyntaxKind.FirstKeyword or SyntaxKind.LastKeyword when !ends:
            case SyntaxKind.AllKeyword:
                EatToken();
                ParseOptFromIn();
                break;

            case SyntaxKind.AbsoluteKeyword or SyntaxKind.RelativeKeyword when signed:
                EatToken();
                ParseSignedIconst();
                ParseOptFromIn();
                break;

            case SyntaxKind.ForwardKeyword or SyntaxKind.BackwardKeyword when !ends:
                EatToken();
                if (_cur == SyntaxKind.AllKeyword)
                {
                    EatToken();
                }
                else if (_cur is SyntaxKind.IntegerLiteralToken or SyntaxKind.PlusToken or SyntaxKind.MinusToken)
                {
                    ParseSignedIconst();
                }

                ParseOptFromIn();
                break;

            case SyntaxKind.FromKeyword:
            case SyntaxKind.InKeyword:
                EatToken();
                break;

            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.PlusToken:
            case SyntaxKind.MinusToken:
                ParseSignedIconst();
                ParseOptFromIn();
                break;
        }

        ExpectColId();          // cursor_name
        LrReduce(arguments);
        LrReduce(m);
    }

    private void ParseOptFromIn()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.FromKeyword or SyntaxKind.InKeyword)
        {
            EatToken();
        }

        LrReduce(m);
    }

    /// <summary>gram.y: SignedIconst. An integer with an optional sign.</summary>
    private void ParseSignedIconst()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.PlusToken or SyntaxKind.MinusToken)
        {
            EatToken();
        }

        Expect(SyntaxKind.IntegerLiteralToken);
        LrReduce(m);
    }

    /// <summary>
    /// gram.y: TruncateStmt, opt_restart_seqs, LockStmt, opt_lock, lock_type, opt_nowait, relation_expr_list,
    /// opt_drop_behavior (DP-06-12, DP-10-27).
    /// </summary>
    private void ParseTruncateOrLockStmt()
    {
        int m = LrMark();
        bool truncate = _cur == SyntaxKind.TruncateKeyword;
        EatToken();
        ParseOptTable();
        int list = LrMark();
        ParseRelationExpr();
        LrReduce(list);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseRelationExpr();
            LrReduce(list);
        }

        int q = LrMark();
        if (truncate)
        {
            if (_cur is SyntaxKind.ContinueKeyword or SyntaxKind.RestartKeyword)
            {
                EatToken();
                Expect(SyntaxKind.IdentityKeyword);
            }

            LrReduce(q);        // opt_restart_seqs
            ParseOptDropBehavior();
        }
        else
        {
            if (_cur == SyntaxKind.InKeyword)
            {
                EatToken();
                int type = LrMark();
                switch (_cur)
                {
                    case SyntaxKind.AccessKeyword:
                    case SyntaxKind.RowKeyword:
                        EatToken();
                        if (_cur is SyntaxKind.ShareKeyword or SyntaxKind.ExclusiveKeyword)
                        {
                            EatToken();
                        }
                        else
                        {
                            SyntaxError();
                        }

                        break;
                    case SyntaxKind.ShareKeyword:
                        EatToken();
                        if (_cur is SyntaxKind.UpdateKeyword or SyntaxKind.RowKeyword)
                        {
                            EatToken();
                            Expect(SyntaxKind.ExclusiveKeyword);
                        }

                        break;
                    default:
                        Expect(SyntaxKind.ExclusiveKeyword);
                        break;
                }

                LrReduce(type);
                Expect(SyntaxKind.ModeKeyword);
            }

            LrReduce(q);        // opt_lock
            q = LrMark();
            TryEat(SyntaxKind.NowaitKeyword);
            LrReduce(q);        // opt_nowait
        }

        LrReduce(m);
    }

    /// <summary>gram.y: opt_drop_behavior. CASCADE, RESTRICT, or nothing.</summary>
    private void ParseOptDropBehavior()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.CascadeKeyword or SyntaxKind.RestrictKeyword)
        {
            EatToken();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: DoStmt, dostmt_opt_list, dostmt_opt_item. Strings and LANGUAGE names in any order, at least one
    /// (DP-08-01).
    /// </summary>
    private void ParseDoStmt()
    {
        int m = LrMark();
        EatToken();
        int list = LrMark();
        if (_cur is not (SyntaxKind.StringLiteralToken or SyntaxKind.LanguageKeyword))
        {
            SyntaxError();
            return;
        }

        do
        {
            int item = LrMark();
            if (_cur == SyntaxKind.LanguageKeyword)
            {
                EatToken();
                if (_cur == SyntaxKind.StringLiteralToken || ParserKinds.IsNonReservedWord(_cur))
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                LrReduce(item);
            }
            else
            {
                EatToken();
            }

            LrReduce(list);
        }
        while (_cur is SyntaxKind.StringLiteralToken or SyntaxKind.LanguageKeyword);

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: VacuumStmt, AnalyzeStmt, opt_full, opt_freeze, opt_verbose, opt_analyze, opt_vacuum_relation_list,
    /// vacuum_relation_list, vacuum_relation. Options in parentheses, or the old keywords in their fixed order
    /// (DP-10-11 to DP-10-13).
    /// </summary>
    private void ParseVacuumOrAnalyzeStmt()
    {
        int m = LrMark();
        bool vacuum = _cur == SyntaxKind.VacuumKeyword;
        EatToken();
        if (vacuum && _cur != SyntaxKind.OpenParenToken)
        {
            ParseOptKeyword(SyntaxKind.FullKeyword);
            ParseOptKeyword(SyntaxKind.FreezeKeyword);
            ParseOptKeyword(SyntaxKind.VerboseKeyword);
            int analyze = LrMark();
            if (_cur is SyntaxKind.AnalyzeKeyword or SyntaxKind.AnalyseKeyword)
            {
                EatToken();
            }

            LrReduce(analyze);
        }
        else if (vacuum)
        {
            EatToken();
            ParseUtilityOptionList();
            Expect(SyntaxKind.CloseParenToken);
        }
        else if (_cur == SyntaxKind.VerboseKeyword)
        {
            EatToken();
        }
        else
        {
            int options = LrMark();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                ParseUtilityOptionList();
                Expect(SyntaxKind.CloseParenToken);
            }

            LrReduce(options);  // opt_utility_option_list
        }

        int relations = LrMark();
        if (_cur == SyntaxKind.OnlyKeyword || ParserKinds.IsColId(_cur))
        {
            while (true)
            {
                int relation = LrMark();
                ParseRelationExpr();
                int columns = LrMark();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    EatToken();
                    ParseNameList();
                    Expect(SyntaxKind.CloseParenToken);
                }

                LrReduce(columns);      // opt_name_list
                LrReduce(relation);
                LrReduce(relations);
                if (_cur != SyntaxKind.CommaToken)
                {
                    break;
                }

                EatToken();
            }
        }

        LrReduce(relations);    // opt_vacuum_relation_list, also when empty
        LrReduce(m);
    }

    /// <summary>A nonterminal that is one keyword or nothing.</summary>
    private void ParseOptKeyword(SyntaxKind keyword)
    {
        int m = LrMark();
        TryEat(keyword);
        LrReduce(m);
    }
}
