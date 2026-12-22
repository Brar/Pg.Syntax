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

    /// <summary>
    /// What a select has that a later ORDER BY, LIMIT or WITH may not repeat: the fields of PostgreSQL's SelectStmt
    /// that insertSelectOptions tests. A select in parentheses keeps them, so they add up over the levels.
    /// </summary>
    private struct SelectInfo
    {
        /// <summary>A select_with_parens and nothing after it.</summary>
        public bool Parenthesized;
        public bool HasSort;
        public bool HasOffset;
        public bool HasCount;
        public bool HasSkipLocked;
    }

    /// <summary>The select of the parenthesized group that <see cref="ParseParen"/> has just found to be one.</summary>
    private SelectInfo _parenSelect;

    /// <summary>gram.y: SelectStmt, select_no_parens, select_with_parens.</summary>
    private SelectInfo ParseSelectStmt()
    {
        int m = LrMark();
        if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            Unsupported("WITH");
            return default;
        }

        SelectInfo select = ParseSelectOperand();
        return ContinueSelect(m, select);
    }

    /// <summary>
    /// gram.y: select_no_parens, opt_sort_clause, opt_select_limit, opt_for_locking_clause. The rest of a select
    /// after its first select_clause, which is closed at <paramref name="m"/> + 1: set operations, then ORDER BY,
    /// and the locking and limit clauses in either order (DP-11-04). Then insertSelectOptions' checks, which bison
    /// reaches before it looks at what follows (CHK-11-02 to CHK-11-06).
    /// </summary>
    private SelectInfo ContinueSelect(int m, SelectInfo select)
    {
        select = ParseSetOperations(m, 0, select);
        bool sorted = false;
        int sortLocation = -1;
        int tail = LrMark();
        if (_cur == SyntaxKind.OrderKeyword)
        {
            sortLocation = ParseSortClause();
            sorted = true;
        }

        LimitInfo limit = LimitInfo.None;
        bool skipLocked = false;
        if (_cur == SyntaxKind.ForKeyword)
        {
            LrReduce(tail);     // opt_sort_clause, also when empty
            skipLocked = ParseForLockingClause();
            int q = LrMark();
            if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword)
            {
                limit = ParseSelectLimit();
            }

            LrReduce(q);        // opt_select_limit
        }
        else if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword)
        {
            LrReduce(tail);     // opt_sort_clause
            limit = ParseSelectLimit();
            int q = LrMark();
            if (_cur == SyntaxKind.ForKeyword)
            {
                skipLocked = ParseForLockingClause();
            }

            LrReduce(q);        // opt_for_locking_clause
        }
        else if (!sorted)
        {
            return select;      // select_no_parens: simple_select, or a select in parentheses as it is
        }

        // insertSelectOptions, in its order.
        if (sorted)
        {
            if (select.HasSort)
            {
                CheckAt(ParseErrorCode.MultipleOrderBy, Trigger.Lookahead, sortLocation);
            }

            select.HasSort = true;
        }

        select.HasSkipLocked |= skipLocked;
        if (limit.OffsetToken >= 0)
        {
            if (select.HasOffset)
            {
                Check(ParseErrorCode.MultipleOffset, Trigger.Lookahead, limit.OffsetToken);
            }

            select.HasOffset = true;
        }

        if (limit.CountToken >= 0)
        {
            if (select.HasCount)
            {
                Check(ParseErrorCode.MultipleLimit, Trigger.Lookahead, limit.CountToken);
            }

            select.HasCount = true;
        }

        if (limit.WithTiesToken >= 0)
        {
            if (!select.HasSort)
            {
                Check(ParseErrorCode.WithTiesWithoutOrderBy, Trigger.Lookahead, limit.WithTiesToken);
            }
            else if (select.HasSkipLocked)
            {
                Check(ParseErrorCode.SkipLockedWithTies, Trigger.Lookahead, limit.WithTiesToken);
            }
        }

        LrReduce(m);
        select.Parenthesized = false;
        return select;
    }

    private static bool ContinuesSelect(SyntaxKind kind) =>
        kind is SyntaxKind.UnionKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.ExceptKeyword
            or SyntaxKind.OrderKeyword or SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword;

    /// <summary>
    /// gram.y: simple_select (select_clause UNION | INTERSECT | EXCEPT set_quantifier select_clause), set_quantifier.
    /// UNION and EXCEPT are left-associative on one level, INTERSECT binds tighter. A set operation is a new
    /// select: it has none of what its operands have.
    /// </summary>
    private SelectInfo ParseSetOperations(int m, int minLevel, SelectInfo select)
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
                return select;
            }

            EatToken();
            int q = LrMark();
            if (_cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword)
            {
                EatToken();
            }

            LrReduce(q);        // set_quantifier, also when empty
            int r = LrMark();
            SelectInfo right = ParseSelectOperand();
            ParseSetOperations(r, level + 1, right);
            LrReduce(m);
            select = default;
        }
    }

    /// <summary>gram.y: select_clause. A simple_select without set operations, or a select in parentheses.</summary>
    private SelectInfo ParseSelectOperand()
    {
        int m = LrMark();
        if (_cur != SyntaxKind.OpenParenToken)
        {
            ParseSimpleSelect();
            LrReduce(m);
            return default;
        }

        if (!EnterRecursion())
        {
            return default;
        }

        SelectInfo select = default;
        EatToken();
        if (_cur is SyntaxKind.OpenParenToken or SyntaxKind.SelectKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword
            or SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            select = ParseSelectStmt();
            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            SyntaxError();
        }

        LrReduce(m);            // select_with_parens
        LeaveRecursion();
        select.Parenthesized = true;
        return select;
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
            // simple_select: TABLE relation_expr
            EatToken();
            ParseRelationExpr();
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
            ParseFromList();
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
            // group_clause: GROUP_P BY set_quantifier group_by_list
            EatToken();
            Expect(SyntaxKind.ByKeyword);
            int quantifier = LrMark();
            if (_cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword)
            {
                EatToken();
            }

            LrReduce(quantifier);
            ParseGroupByList();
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
            ParseWindowDefinitionList();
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
