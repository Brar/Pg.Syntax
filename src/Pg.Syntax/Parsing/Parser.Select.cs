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
    /// gram.y: parse_toplevel. The statements of the default mode, or the one construct of another mode, and then
    /// the end of the input. In the other modes raw_parser hands bison a mode token first, which is on the stack
    /// below everything else.
    /// </summary>
    private RootSyntax ParseToplevel()
    {
        int m = LrMark();
        NodeListMark statements = BeginNodes();
        int first = _pos;
        switch (_mode)
        {
            case SqlParseMode.Default:
                ParseStatements();
                break;
            case SqlParseMode.TypeName:
                ParseTypename();
                break;
            case SqlParseMode.PlpgsqlExpression:
                ParsePlpgsqlExpr();
                break;
            default:
                ParsePlpgsqlAssignment();
                break;
        }

        if (_mode != SqlParseMode.Default && _pos > first)
        {
            Add(new RawStatementSyntax(_tree, Unmodeled(first, 0), TokenHandle.None));
        }

        LrReduce(_mode == SqlParseMode.Default ? m : m - 1);       // parse_toplevel
        if (_cur != SyntaxKind.EndOfFileToken)
        {
            SyntaxError();
        }
        else if (!_stopped && _pos == _end)
        {
            ShiftEnd();
        }

        SkipRest();
        ForgetNames();
        return new StatementListSyntax(_tree, TakeNodes<RawStatementSyntax>(statements), TokenHandle.FromRaw(_end));
    }

    /// <summary>
    /// gram.y: stmtmulti. The stack is [state 0] before the first statement and [state 0, stmtmulti, ';'] before
    /// every later one.
    /// </summary>
    private void ParseStatements()
    {
        int m = LrMark();
        while (true)
        {
            StatementSyntax? statement = ParseToplevelStmt();
            LrReduce(m);
            if (_cur != SyntaxKind.SemicolonToken)
            {
                // Nothing behind the last semicolon is no statement.
                if (statement is not null)
                {
                    Add(new RawStatementSyntax(_tree, statement, TokenHandle.None));
                }

                break;
            }

            Add(new RawStatementSyntax(_tree, statement, Eat()));
        }
    }

    /// <summary>
    /// gram.y: PLpgSQL_Expr, opt_distinct_clause. What PL/pgSQL hands over as an expression: a SELECT without its
    /// first word, and possibly nothing at all. The WITH TIES check runs when it ends, before the end of the
    /// input is required (DP-01-02, CHK-01-12). Returns whether bison has read the token after the expression
    /// when it completes it: it has, unless the expression ends in FOR READ ONLY.
    /// </summary>
    private Trigger ParsePlpgsqlExpr()
    {
        int m = LrMark();
        int q = LrMark();
        if (_cur == SyntaxKind.DistinctKeyword)
        {
            ParseDistinctClause();
        }
        else
        {
            TryEat(SyntaxKind.AllKeyword);
            LrReduce(q);        // opt_all_clause, also when empty
        }

        q = LrMark();
        if (_cur == SyntaxKind.AsteriskToken || IsAExprStart(_cur))
        {
            ParseTargetList();
        }

        LrReduce(q);            // opt_target_list
        ParseFromThroughWindow();
        q = LrMark();
        bool sorted = _cur == SyntaxKind.OrderKeyword;
        if (sorted)
        {
            ParseSortClause();
        }

        LrReduce(q);            // opt_sort_clause
        q = LrMark();
        LimitInfo limit = LimitInfo.None;
        if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword)
        {
            limit = ParseSelectLimit();
        }

        LrReduce(q);            // opt_select_limit
        q = LrMark();
        Trigger trigger = Trigger.Lookahead;
        if (_cur == SyntaxKind.ForKeyword && ParseForLockingClause() == Locking.ReadOnly)
        {
            trigger = Trigger.LastShifted;
        }

        LrReduce(q);            // opt_for_locking_clause
        if (!sorted && limit.WithTiesToken >= 0)
        {
            Check(ParseErrorCode.WithTiesWithoutOrderBy, trigger, limit.WithTiesToken);
        }

        LrReduce(m);
        return trigger;
    }

    /// <summary>
    /// gram.y: PLAssignStmt, plassign_target, plassign_equals. <c>target [indirection] := expression</c>;
    /// check_indirection runs when the statement ends (CHK-01-11).
    /// </summary>
    private void ParsePlpgsqlAssignment()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.ParameterToken || ParserKinds.IsColId(_cur))
        {
            EatToken();
        }
        else
        {
            SyntaxError();
            return;
        }

        // opt_indirection: the empty list is pushed before the next token is read.
        int list = LrMark();
        LrReduce(list, Trigger.LastShifted);
        bool afterStar = false;
        bool improperStar = false;
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            IndirectionKind element = ParseIndirectionEl();
            LrReduce(list);
            improperStar |= afterStar;
            afterStar |= element == IndirectionKind.Star;
        }

        if (_cur is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsToken)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        // Bison completes the statement with the expression: no token is read in between.
        Trigger trigger = ParsePlpgsqlExpr();
        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, trigger);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: toplevel_stmt, stmt. Returns null where there is no statement.</summary>
    private StatementSyntax? ParseToplevelStmt()
    {
        int first = _pos;
        int missing = _tree.MissingCount;
        ParseStmt();
        return _pos > first ? Unmodeled(first, missing) : null;
    }

    private void ParseStmt()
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
                ParseSelectStmt(dataModificationAllowed: true);
                break;
            case SyntaxKind.InsertKeyword:
            case SyntaxKind.UpdateKeyword:
            case SyntaxKind.DeleteKeyword:
            case SyntaxKind.MergeKeyword:
                LrReduce(m);        // opt_with_clause: EMPTY
                ParseDataModification(m);
                break;
            case SyntaxKind.CallKeyword:
                ParseCallStmt();
                break;
            case SyntaxKind.SetKeyword:
                ParseSetStmt();
                break;
            case SyntaxKind.ResetKeyword:
            case SyntaxKind.ShowKeyword:
                ParseResetOrShowStmt();
                break;
            case SyntaxKind.ExplainKeyword:
                ParseExplainStmt();
                break;
            case SyntaxKind.ExecuteKeyword:
                ParseExecuteStmt();
                break;
            case SyntaxKind.DeclareKeyword:
                ParseDeclareCursorStmt();
                break;
            case SyntaxKind.FetchKeyword:
            case SyntaxKind.MoveKeyword:
                ParseFetchStmt();
                break;
            case SyntaxKind.TruncateKeyword:
            case SyntaxKind.LockKeyword:
                ParseTruncateOrLockStmt();
                break;
            case SyntaxKind.DoKeyword:
                ParseDoStmt();
                break;
            case SyntaxKind.DropKeyword:
                ParseDropStmt();
                break;
            case SyntaxKind.ReassignKeyword:
                ParseReassignOwnedStmt();
                break;
            case SyntaxKind.CopyKeyword:
                ParseCopyStmt();
                break;
            case SyntaxKind.CreateKeyword:
                ParseCreateStmt(CreateContext.Statement);
                break;
            case SyntaxKind.AlterKeyword:
                ParseAlterStmt();
                break;
            case SyntaxKind.GrantKeyword:
                ParseGrantStmt();
                break;
            case SyntaxKind.RevokeKeyword:
                ParseRevokeStmt();
                break;
            case SyntaxKind.CommentKeyword:
            case SyntaxKind.SecurityKeyword:
                ParseCommentOrSecLabelStmt();
                break;
            case SyntaxKind.ImportKeyword:
                ParseImportForeignSchemaStmt();
                break;
            case SyntaxKind.ReindexKeyword:
                ParseReindexStmt();
                break;
            case SyntaxKind.ClusterKeyword:
                ParseClusterStmt();
                break;
            case SyntaxKind.RepackKeyword:
                ParseRepackStmt();
                break;
            case SyntaxKind.RefreshKeyword:
                ParseRefreshMatViewStmt();
                break;
            case SyntaxKind.WaitKeyword:
                ParseWaitStmt();
                break;
            case SyntaxKind.VacuumKeyword:
            case SyntaxKind.AnalyzeKeyword:
            case SyntaxKind.AnalyseKeyword:
                ParseVacuumOrAnalyzeStmt();
                break;
            case SyntaxKind.DeallocateKeyword:
            case SyntaxKind.CloseKeyword:
            case SyntaxKind.ListenKeyword:
            case SyntaxKind.UnlistenKeyword:
            case SyntaxKind.NotifyKeyword:
            case SyntaxKind.LoadKeyword:
            case SyntaxKind.CheckpointKeyword:
            case SyntaxKind.DiscardKeyword:
                ParseSmallUtilityStmt();
                break;
            case SyntaxKind.BeginKeyword:
            case SyntaxKind.EndKeyword:
            case SyntaxKind.AbortKeyword:
            case SyntaxKind.CommitKeyword:
            case SyntaxKind.RollbackKeyword:
            case SyntaxKind.StartKeyword:
            case SyntaxKind.SavepointKeyword:
            case SyntaxKind.ReleaseKeyword:
                ParseTransactionStmt();
                break;

            // PREPARE TRANSACTION 'id' is the two-phase commit; any other PREPARE names a statement (DP-09-19).
            case SyntaxKind.PrepareKeyword when Peek() == SyntaxKind.TransactionKeyword && PeekSecond() == SyntaxKind.StringLiteralToken:
                ParseTransactionStmt();
                break;
            case SyntaxKind.PrepareKeyword:
                ParsePrepareStmt();
                break;
            default:
                if (OtherStatementStarts.Contains(_cur))
                {
                    Unsupported("a statement other than SELECT");
                }
                else
                {
                    SyntaxErrorAfterEmptyRule();    // opt_with_clause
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
        public bool HasWith;
    }

    /// <summary>The select of the parenthesized group that <see cref="ParseParen"/> has just found to be one.</summary>
    private SelectInfo _parenSelect;

    /// <summary>The tokens that begin a select without a WITH clause.</summary>
    private static bool BeginsSelect(SyntaxKind kind) =>
        kind is SyntaxKind.SelectKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword or SyntaxKind.OpenParenToken;

    /// <summary>gram.y: SelectStmt, select_no_parens, select_with_parens. A select, with a WITH clause before it or without.</summary>
    /// <param name="dataModificationAllowed">
    /// Whether INSERT, UPDATE, DELETE or MERGE may follow the WITH clause: where a statement stands, not where
    /// only a select does (DP-11-01).
    /// </param>
    private SelectInfo ParseSelectStmt(bool dataModificationAllowed = false)
    {
        int m = LrMark();
        int with = -1;
        if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            with = _pos;
            ParseWithClause();
            if (dataModificationAllowed && IsDataModification(_cur))
            {
                // The WITH clause belongs to a data-modifying statement (DP-11-01).
                ParseDataModification(m);
                return default;
            }
        }
        else if (dataModificationAllowed && !BeginsSelect(_cur))
        {
            SyntaxErrorAfterEmptyRule();            // opt_with_clause
            return default;
        }

        int clause = LrMark();
        SelectInfo select = ParseSelectOperand();
        return ContinueSelect(m, clause, select, with);
    }

    /// <summary>
    /// gram.y: select_no_parens, opt_sort_clause, opt_select_limit, opt_for_locking_clause. The rest of a select
    /// after its first select_clause, which is closed at <paramref name="m"/> + 1: set operations, then ORDER BY,
    /// and the locking and limit clauses in either order (DP-11-04). Then insertSelectOptions' checks, which bison
    /// reaches before it looks at what follows (CHK-11-02 to CHK-11-07).
    /// </summary>
    /// <param name="m">The height at which the select_no_parens began.</param>
    /// <param name="clause">The height at which its first select_clause began: after the WITH clause, if there is one.</param>
    /// <param name="with">The WITH token of its WITH clause, or -1.</param>
    private SelectInfo ContinueSelect(int m, int clause, SelectInfo select, int with)
    {
        select = ParseSetOperations(clause, 0, select);
        bool sorted = false;
        int sortLocation = -1;
        int tail = LrMark();
        if (_cur == SyntaxKind.OrderKeyword)
        {
            sortLocation = ParseSortClause();
            sorted = true;
        }

        // Bison runs the checks when it completes the select. It has read the next token by then, unless the
        // select ends in a clause that ends in a keyword: then they come before anything about that token.
        LimitInfo limit = LimitInfo.None;
        Locking locking = Locking.None;
        Trigger trigger = Trigger.Lookahead;
        if (_cur == SyntaxKind.ForKeyword)
        {
            LrReduce(tail);     // opt_sort_clause, also when empty
            locking = ParseForLockingClause();
            int q = LrMark();
            if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword)
            {
                limit = ParseSelectLimit();
                trigger = limit.Closed ? Trigger.LastShifted : Trigger.Lookahead;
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
                locking = ParseForLockingClause();
                trigger = locking == Locking.ReadOnly ? Trigger.LastShifted : Trigger.Lookahead;
            }

            LrReduce(q);        // opt_for_locking_clause
        }
        else if (!sorted && with < 0)
        {
            return select;      // select_no_parens: simple_select, or a select in parentheses as it is
        }

        // insertSelectOptions, in its order.
        if (sorted)
        {
            if (select.HasSort)
            {
                CheckAt(ParseErrorCode.MultipleOrderBy, trigger, sortLocation);
            }

            select.HasSort = true;
        }

        select.HasSkipLocked |= locking == Locking.SkipLocked;
        if (limit.OffsetToken >= 0)
        {
            if (select.HasOffset)
            {
                Check(ParseErrorCode.MultipleOffset, trigger, limit.OffsetToken);
            }

            select.HasOffset = true;
        }

        if (limit.CountToken >= 0)
        {
            if (select.HasCount)
            {
                Check(ParseErrorCode.MultipleLimit, trigger, limit.CountToken);
            }

            select.HasCount = true;
        }

        if (limit.WithTiesToken >= 0)
        {
            if (!select.HasSort)
            {
                Check(ParseErrorCode.WithTiesWithoutOrderBy, trigger, limit.WithTiesToken);
            }
            else if (select.HasSkipLocked)
            {
                Check(ParseErrorCode.SkipLockedWithTies, trigger, limit.WithTiesToken);
            }
        }

        if (with >= 0)
        {
            if (select.HasWith)
            {
                Check(ParseErrorCode.MultipleWith, trigger, with);
            }

            select.HasWith = true;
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
            if (select.Parenthesized && _cur != SyntaxKind.CloseParenToken)
            {
                SyntaxErrorAfterEmptyRule();        // opt_sort_clause: a select in parentheses that goes on
            }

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
            // After DISTINCT the target list is not optional.
            ParseDistinctClause();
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
            ParseIntoTarget();
        }

        LrReduce(q);            // into_clause
        ParseFromThroughWindow();
    }

    /// <summary>gram.y: distinct_clause. <c>DISTINCT [ON (expressions)]</c>.</summary>
    private void ParseDistinctClause()
    {
        int m = LrMark();
        EatToken();
        if (_cur == SyntaxKind.OnKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseExprList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: from_clause, where_clause, group_clause, having_clause, window_clause, in this order.</summary>
    private void ParseFromThroughWindow()
    {
        int q = LrMark();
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
