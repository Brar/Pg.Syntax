using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>Statements and SELECT. The spike has a minimal SELECT: a target list, WHERE, HAVING and set operations.</content>
internal sealed partial class Parser
{
    /// <summary>The tokens that can begin a statement (FIRST of gram.y's stmt), other than those of a SELECT.</summary>
    internal static readonly KindSet OtherStatementStarts = new(
        SyntaxKind.AbortKeyword, SyntaxKind.AlterKeyword, SyntaxKind.AnalyseKeyword, SyntaxKind.AnalyzeKeyword, SyntaxKind.BeginKeyword,
        SyntaxKind.CallKeyword, SyntaxKind.CheckpointKeyword, SyntaxKind.CloseKeyword, SyntaxKind.ClusterKeyword, SyntaxKind.CommentKeyword,
        SyntaxKind.CommitKeyword, SyntaxKind.CopyKeyword, SyntaxKind.CreateKeyword, SyntaxKind.DeallocateKeyword, SyntaxKind.DeclareKeyword,
        SyntaxKind.DeleteKeyword, SyntaxKind.DiscardKeyword, SyntaxKind.DoKeyword, SyntaxKind.DropKeyword, SyntaxKind.EndKeyword,
        SyntaxKind.ExecuteKeyword, SyntaxKind.ExplainKeyword, SyntaxKind.FetchKeyword, SyntaxKind.GrantKeyword, SyntaxKind.ImportKeyword,
        SyntaxKind.InsertKeyword, SyntaxKind.ListenKeyword, SyntaxKind.LoadKeyword, SyntaxKind.LockKeyword, SyntaxKind.MergeKeyword,
        SyntaxKind.MoveKeyword, SyntaxKind.NotifyKeyword, SyntaxKind.PrepareKeyword, SyntaxKind.ReassignKeyword, SyntaxKind.RefreshKeyword,
        SyntaxKind.ReindexKeyword, SyntaxKind.ReleaseKeyword, SyntaxKind.RepackKeyword, SyntaxKind.ResetKeyword, SyntaxKind.RevokeKeyword,
        SyntaxKind.RollbackKeyword, SyntaxKind.SavepointKeyword, SyntaxKind.SecurityKeyword, SyntaxKind.SetKeyword, SyntaxKind.ShowKeyword,
        SyntaxKind.StartKeyword, SyntaxKind.TruncateKeyword, SyntaxKind.UnlistenKeyword, SyntaxKind.UpdateKeyword, SyntaxKind.VacuumKeyword,
        SyntaxKind.WaitKeyword);

    /// <summary>
    /// gram.y: parse_toplevel, stmtmulti. The stack is [state 0] before the first statement and
    /// [state 0, stmtmulti, ';'] before every later one.
    /// </summary>
    private void ParseToplevel()
    {
        int m = LrMark();
        ParseToplevelStmt();
        LrReduce(m);
        while (_cur == SyntaxKind.SemicolonToken)
        {
            EatToken();
            ParseToplevelStmt();
            LrReduce(m);
        }

        if (_cur != SyntaxKind.EndOfFileToken)
        {
            SyntaxError();
        }
        else if (!_stopped && _pos == _end)
        {
            ShiftEnd();
        }
    }

    /// <summary>gram.y: toplevel_stmt, stmt.</summary>
    private void ParseToplevelStmt()
    {
        int m = LrMark();
        switch (_cur)
        {
            case SyntaxKind.SemicolonToken:
            case SyntaxKind.EndOfFileToken:
                LrReduce(m);        // stmt: EMPTY
                break;
            case SyntaxKind.SelectKeyword:
            case SyntaxKind.OpenParenToken:
            case SyntaxKind.ValuesKeyword:
            case SyntaxKind.TableKeyword:
            case SyntaxKind.WithKeyword:
            case ParserKinds.WithLa:
                ParseSelectStmt();
                break;
            case SyntaxKind.CallKeyword:
                ParseCallStmt();
                break;
            default:
                if (OtherStatementStarts.Contains(_cur))
                {
                    Unsupported("a statement other than SELECT");
                }
                else
                {
                    SyntaxError();
                }

                break;
        }
    }

    /// <summary>gram.y: SelectStmt, select_no_parens, select_with_parens. Returns whether it is a select in parentheses and nothing else.</summary>
    private bool ParseSelectStmt()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            Unsupported("WITH");
            return false;
        }

        bool bare = ParseSelectOperand();
        return ContinueSelect(m, bare);
    }

    /// <summary>
    /// The rest of a select_no_parens after its first select_clause, which is closed at <paramref name="m"/> + 1:
    /// set operations, then ORDER BY, LIMIT and locking.
    /// </summary>
    private bool ContinueSelect(int m, bool bare)
    {
        bare = ParseSetOperations(m, 0, bare);
        if (_cur is SyntaxKind.OrderKeyword or SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword)
        {
            Unsupported("ORDER BY, LIMIT, OFFSET, FETCH or FOR after a select");
        }

        return bare;
    }

    private static bool ContinuesSelect(SyntaxKind kind) =>
        kind is SyntaxKind.UnionKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.ExceptKeyword
            or SyntaxKind.OrderKeyword or SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword;

    /// <summary>
    /// gram.y: simple_select (select_clause UNION | INTERSECT | EXCEPT set_quantifier select_clause), set_quantifier.
    /// UNION and EXCEPT are left-associative on one level, INTERSECT binds tighter.
    /// </summary>
    private bool ParseSetOperations(int m, int minLevel, bool bare)
    {
        while (true)
        {
            int level = _cur switch
            {
                SyntaxKind.UnionKeyword or SyntaxKind.ExceptKeyword => 1,
                SyntaxKind.IntersectKeyword => 2,
                _ => 0,
            };
            if (level == 0 || level < minLevel)
            {
                return bare;
            }

            EatToken();
            int q = LrMark();
            if (_cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword)
            {
                EatToken();
            }

            LrReduce(q);        // set_quantifier, also when empty
            int r = LrMark();
            bool rightBare = ParseSelectOperand();
            ParseSetOperations(r, level + 1, rightBare);
            LrReduce(m);
            bare = false;
        }
    }

    /// <summary>
    /// gram.y: select_clause. A simple_select without set operations, or a select in parentheses. Returns whether
    /// it was in parentheses.
    /// </summary>
    private bool ParseSelectOperand()
    {
        int m = LrMark();
        if (_cur != SyntaxKind.OpenParenToken)
        {
            ParseSimpleSelect();
            LrReduce(m);
            return false;
        }

        if (!EnterRecursion())
        {
            return true;
        }

        EatToken();
        if (_cur is SyntaxKind.OpenParenToken or SyntaxKind.SelectKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword
            or SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            ParseSelectStmt();
            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            SyntaxError();
        }

        LrReduce(m);            // select_with_parens
        LeaveRecursion();
        return true;
    }

    /// <summary>
    /// gram.y: simple_select (the SELECT, VALUES and TABLE forms), opt_all_clause, opt_target_list, into_clause,
    /// from_clause, where_clause, group_clause, having_clause, window_clause.
    /// </summary>
    private void ParseSimpleSelect()
    {
        if (_cur == SyntaxKind.ValuesKeyword)
        {
            // values_clause: VALUES '(' expr_list ')' | values_clause ',' '(' expr_list ')'
            int values = LrMark();
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseExprList();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(values);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExprList();
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(values);
            }

            return;
        }

        if (_cur == SyntaxKind.TableKeyword)
        {
            EatToken();
            Unsupported("TABLE");
            return;
        }

        if (_cur != SyntaxKind.SelectKeyword)
        {
            SyntaxError();
            return;
        }

        EatToken();
        int q = LrMark();
        if (_cur == SyntaxKind.DistinctKeyword)
        {
            // distinct_clause, and then the target list is not optional.
            EatToken();
            if (_cur == SyntaxKind.OnKeyword)
            {
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExprList();
                Expect(SyntaxKind.CloseParenToken);
            }

            LrReduce(q);
            ParseTargetList();
        }
        else
        {
            if (_cur == SyntaxKind.AllKeyword)
            {
                EatToken();
            }

            LrReduce(q);        // opt_all_clause, also when empty
            q = LrMark();
            if (_cur == SyntaxKind.AsteriskToken || IsAExprStart(_cur))
            {
                ParseTargetList();
            }

            LrReduce(q);        // opt_target_list
        }

        // An introducing keyword is shifted before the parser gives up on what it does not implement, so that an
        // error bison finds right after the keyword is still the parser's.
        q = LrMark();
        if (_cur == SyntaxKind.IntoKeyword)
        {
            EatToken();
            Unsupported("INTO");
            return;
        }

        LrReduce(q);            // into_clause
        q = LrMark();
        if (_cur == SyntaxKind.FromKeyword)
        {
            EatToken();
            Unsupported("FROM");
            return;
        }

        LrReduce(q);            // from_clause
        q = LrMark();
        if (_cur == SyntaxKind.WhereKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(q);            // where_clause
        q = LrMark();
        if (_cur == SyntaxKind.GroupKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ByKeyword);
            Unsupported("GROUP BY");
            return;
        }

        LrReduce(q);            // group_clause
        q = LrMark();
        if (_cur == SyntaxKind.HavingKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(q);            // having_clause
        q = LrMark();
        if (_cur == SyntaxKind.WindowKeyword)
        {
            EatToken();
            Unsupported("WINDOW");
            return;
        }

        LrReduce(q);            // window_clause
    }

    /// <summary>gram.y: target_list.</summary>
    private void ParseTargetList()
    {
        int m = LrMark();
        ParseTargetEl();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseTargetEl();
            LrReduce(m);
        }
    }

    /// <summary>gram.y: target_el. An expression with an optional label, or <c>*</c>.</summary>
    private void ParseTargetEl()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.AsteriskToken)
        {
            EatToken();
            LrReduce(m);
            return;
        }

        ParseExpr(0, ExprFlags.Target);
        if (_cur == SyntaxKind.AsKeyword)
        {
            EatToken();
            if (ParserKinds.IsColLabel(_cur))
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }
        }
        else if (ParserKinds.IsBareColLabel(_cur))
        {
            EatToken();
        }

        LrReduce(m);
    }
}
