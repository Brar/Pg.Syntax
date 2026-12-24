using Pg.Syntax.Lexing;

namespace Pg.Syntax.Parsing;

/// <content>What a text consists of, statements, and SELECT (docs/grammar-spec/chunk-01.md, chunk-11.md).</content>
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
        if (_mode == SqlParseMode.Default)
        {
            RawStatementSyntax[] statements = ParseStatements();
            EndToplevel(m);
            FinishTokens();
            return new StatementListSyntax(_tree, statements, TokenHandle.FromRaw(_end));
        }

        _tolerant = _full;
        StatementMark mark = MarkStatement();
        SyntaxNode? content;
        do
        {
            content = ParseContent();
            EndToplevel(m - 1);
        }
        while (EndLiteralWithoutQuote(ref mark));

        if (_full && _stopped && !_stackLow)
        {
            int error = _pos;
            _lastError = error;
            if (_stopReason == ParseErrorCode.SyntaxError)
            {
                content = ParseAgain(mark, error, static parser => parser.ParseContent(), out _);
            }
            else
            {
                Resume();
            }

            if (_cur != SyntaxKind.EndOfFileToken && !_stackLow)
            {
                RecoveryError();
            }
        }

        FinishTokens();
        return MakeRoot(content);
    }

    /// <summary>
    /// A tree without any content, for a text that cannot be parsed at all: without stack, or after a mistake of this library.
    /// </summary>
    private RootSyntax SkipEverything()
    {
        EndTooDeep();
        SyntaxNode? content = _mode == SqlParseMode.Default ? null : ParseContent();
        FinishTokens();
        return _mode == SqlParseMode.Default ? new StatementListSyntax(_tree, [], TokenHandle.FromRaw(_end)) : MakeRoot(content);
    }

    /// <summary>The root of a text in another mode than the default one.</summary>
    private RootSyntax MakeRoot(SyntaxNode? content)
    {
        int end = TokenHandle.FromRaw(_end);
        return content switch
        {
            TypeNameSyntax type => new TypeNameRootSyntax(_tree, type, end),
            PlpgsqlAssignmentSyntax assignment => new PlpgsqlAssignmentRootSyntax(_tree, assignment, end),
            _ => new PlpgsqlExpressionRootSyntax(_tree, (PlpgsqlExpressionSyntax?)content, end),
        };
    }

    /// <summary>The one construct of a text that is not parsed as statements.</summary>
    private SyntaxNode? ParseContent() => _mode switch
    {
        SqlParseMode.TypeName => ParseTypename(out _),
        SqlParseMode.PlpgsqlExpression => ParsePlpgsqlExpr(out _),
        _ => ParsePlpgsqlAssignment(),
    };

    /// <summary>The end of parse_toplevel: nothing may be left, and bison shifts the end of the input.</summary>
    private void EndToplevel(int m)
    {
        LrReduce(m);
        if (_cur != SyntaxKind.EndOfFileToken)
        {
            SyntaxError();
        }
        else if (!_stopped && _pos == _end)
        {
            ShiftEnd();
        }
    }

    /// <summary>After the parse: what the grammar did not get to see is trivia of the end of the text.</summary>
    private void FinishTokens()
    {
        SkipRest();
        ForgetNames();
    }

    /// <summary>
    /// gram.y: stmtmulti. The stack is [state 0] before the first statement and [state 0, stmtmulti, ';'] before
    /// every later one.
    /// </summary>
    private RawStatementSyntax[] ParseStatements()
    {
        int m = LrMark();
        NodeListMark statements = BeginNodes();
        while (true)
        {
            StatementMark mark = MarkStatement();
            StatementSyntax? statement;
            do
            {
                if (_quoteRepairs is not null)
                {
                    _visibleEnd = FindEndBehindLiteral(_pos);
                    _limit = Math.Min(_limit, _visibleEnd);
                }

                _hasError = false;
                statement = ParseToplevelStmt();
                LrReduce(m);
            }
            while (EndLiteralWithoutQuote(ref mark));

            if (_full && _visibleEnd != _end && !_stopped)
            {
                Resume();       // the statement is complete behind such a literal
            }

            // An error of the lexer that ends the text for the grammar is one of the statement that ends there.
            bool isFaulty = _hasError || _cur is not (SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken) || (!_full && _pos >= _visibleEnd && _visibleEnd < _end);
            if (_full && !_stackLow && (_stopped || _cur is not (SyntaxKind.SemicolonToken or SyntaxKind.EndOfFileToken)))
            {
                statement = RecoverStatement(mark, statement);
                _lr = m + 1;
            }

            if (_cur == SyntaxKind.SemicolonToken)
            {
                Add(Finish(new RawStatementSyntax(_tree, statement, Eat())));
                continue;
            }

            // Nothing behind the last semicolon is no statement.
            if (statement is not null)
            {
                Add(Finish(new RawStatementSyntax(_tree, statement, TokenHandle.None)));
            }

            if (!_full || _stopped || _cur == SyntaxKind.EndOfFileToken)
            {
                return TakeNodes<RawStatementSyntax>(statements);
            }

            _lr = m + 2;        // another statement, as if the semicolon before it were there

            RawStatementSyntax Finish(RawStatementSyntax raw)
            {
                if (isFaulty || HasLexErrors(mark.Token, _pos))
                {
                    raw.MarkFaulty();
                }

                return raw;
            }
        }
    }

    /// <summary>
    /// Whether the lexer or the filter found an error in one of the tokens, or behind them in a comment that goes on to the end
    /// of the text.
    /// </summary>
    private bool HasLexErrors(int first, int end)
    {
        if (!_hasLexErrors)
        {
            return false;
        }

        for (int i = first; i < end; i++)
        {
            if ((_tokens[i].Flags & (TokenFlags.HasLexError | TokenFlags.HasFilterError)) != 0)
            {
                return true;
            }
        }

        return _lexed.HasOpenComment && _tokens[_last].Kind != SyntaxKind.SemicolonToken;
    }

    /// <summary>
    /// gram.y: PLpgSQL_Expr, opt_distinct_clause. What PL/pgSQL hands over as an expression: a SELECT without its
    /// first word, and possibly nothing at all: then this returns null. The WITH TIES check runs when it ends, before
    /// the end of the input is required (DP-01-02, CHK-01-12).
    /// </summary>
    /// <param name="trigger">
    /// Whether bison has read the token after the expression when it completes it: it has, unless the expression ends
    /// in FOR READ ONLY.
    /// </param>
    private PlpgsqlExpressionSyntax? ParsePlpgsqlExpr(out Trigger trigger)
    {
        int m = LrMark();
        int q = LrMark();
        int all = TokenHandle.None;
        DistinctClauseSyntax? distinct = null;
        if (_cur == SyntaxKind.DistinctKeyword)
        {
            distinct = ParseDistinctClause();
        }
        else
        {
            all = EatOptional(SyntaxKind.AllKeyword);
            LrReduce(q);        // opt_all_clause, also when empty
        }

        q = LrMark();
        Separated<TargetElementSyntax> targets = ParseOptTargetList();
        LrReduce(q);            // opt_target_list
        SelectClauses clauses = ParseFromThroughWindow();
        SkipToClause(Clause.OrderBy);
        q = LrMark();
        OrderByClauseSyntax? order = _cur == SyntaxKind.OrderKeyword ? ParseSortClause(out _) : null;
        LrReduce(q);            // opt_sort_clause
        SkipToClause(Clause.Tail);
        q = LrMark();
        NodeListMark tail = BeginNodes();
        LimitInfo limit = LimitInfo.None;
        if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.FetchKeyword)
        {
            limit = ParseSelectLimit();
        }

        LrReduce(q);            // opt_select_limit
        SkipToClause(Clause.Tail);
        q = LrMark();
        trigger = Trigger.Lookahead;
        if (_cur == SyntaxKind.ForKeyword && ParseForLockingClause() == Locking.ReadOnly)
        {
            trigger = Trigger.LastShifted;
        }

        LrReduce(q);            // opt_for_locking_clause
        if (order is null && limit.WithTiesToken >= 0 && !_recovering)
        {
            Check(ParseErrorCode.WithTiesWithoutOrderBy, trigger, limit.WithTiesToken);
        }

        LrReduce(m);
        QueryTailClauseSyntax[] tailClauses = TakeNodes<QueryTailClauseSyntax>(tail);
        bool isEmpty = all == TokenHandle.None && distinct is null && targets.Nodes.Length == 0 && clauses == default && order is null && tailClauses.Length == 0;
        return isEmpty
            ? null
            : new PlpgsqlExpressionSyntax(
                _tree, all, distinct, targets.Nodes, targets.Separators, clauses.From, clauses.Where, clauses.GroupBy, clauses.Having, clauses.Window,
                order, tailClauses);
    }

    /// <summary>
    /// gram.y: PLAssignStmt, plassign_target, plassign_equals. <c>target [indirection] := expression</c>;
    /// check_indirection runs when the statement ends (CHK-01-11).
    /// </summary>
    private PlpgsqlAssignmentSyntax ParsePlpgsqlAssignment()
    {
        int m = LrMark();
        int target;
        if (_cur == SyntaxKind.ParameterToken)
        {
            target = Eat();
        }
        else
        {
            target = ExpectColId();
        }

        // opt_indirection: the empty list is pushed before the next token is read.
        int list = LrMark();
        LrReduce(list, Trigger.LastShifted);
        NodeListMark steps = BeginNodes();
        bool afterStar = false;
        bool improperStar = false;
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            IndirectionSyntax step = ParseIndirectionEl();
            LrReduce(list);
            Add(step);
            improperStar |= afterStar && !step.ContainsMissing;
            afterStar |= step is StarSelectionSyntax;
        }

        IndirectionSyntax[] indirection = TakeNodes<IndirectionSyntax>(steps);
        int assign = ExpectOneOf(SyntaxKind.ColonEqualsToken, SyntaxKind.EqualsToken);

        // Bison completes the statement with the expression: no token is read in between.
        PlpgsqlExpressionSyntax? expression = ParsePlpgsqlExpr(out Trigger trigger);
        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, trigger);
        }

        LrReduce(m);
        return new PlpgsqlAssignmentSyntax(_tree, target, indirection, assign, expression);
    }

    /// <summary>gram.y: toplevel_stmt, stmt. Returns null where there is no statement.</summary>
    private StatementSyntax? ParseToplevelStmt()
    {
        if (BeginsSelect(_cur) || _cur is SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            _tolerant = _full;
            StatementSyntax select = ParseSelectStatement();
            _tolerant = false;
            return select;
        }

        int first = _pos;
        int missing = _tree.MissingCount;
        bool recovering = _recovering;
        _recovering = false;        // these procedures are not written for it
        ParseStmt();
        _recovering = recovering;
        return _pos > first ? Unmodeled(first, missing) : null;
    }

    /// <summary>gram.y: SelectStmt as a statement, or a WITH clause and the data modification behind it (DP-11-01).</summary>
    private StatementSyntax ParseSelectStatement()
    {
        int first = _pos;
        int missing = _tree.MissingCount;
        SelectInfo select = ParseSelectStmt(dataModificationAllowed: true);
        return select.Query is not null ? new SelectStatementSyntax(_tree, select.Query) : UnmodeledOrMissing(first, missing);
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
        /// <summary>The select itself. Null where a data modification stood in its place.</summary>
        public QuerySyntax Query;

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
        int withToken = -1;
        WithClauseSyntax? with = null;
        if (_cur is SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            withToken = _pos;
            with = ParseWithClause();
            if (dataModificationAllowed && IsDataModification(_cur))
            {
                // The WITH clause belongs to a data-modifying statement (DP-11-01).
                ParseDataModificationOnly(m);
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
        return ContinueSelect(m, clause, select, with, withToken);
    }

    /// <summary>
    /// gram.y: select_no_parens, opt_sort_clause, opt_select_limit, opt_for_locking_clause. The rest of a select
    /// after its first select_clause, which is closed at <paramref name="m"/> + 1: set operations, then ORDER BY,
    /// and the locking and limit clauses in either order (DP-11-04). Then insertSelectOptions' checks, which bison
    /// reaches before it looks at what follows (CHK-11-02 to CHK-11-07).
    /// </summary>
    /// <param name="m">The height at which the select_no_parens began.</param>
    /// <param name="clause">The height at which its first select_clause began: after the WITH clause, if there is one.</param>
    /// <param name="with">Its WITH clause, or null.</param>
    /// <param name="withToken">The WITH token of the clause, or -1.</param>
    private SelectInfo ContinueSelect(int m, int clause, SelectInfo select, WithClauseSyntax? with, int withToken)
    {
        while (true)
        {
            select = ContinueSelectOnce(m, clause, select, with, withToken, out bool isLeftSide);
            if (!isLeftSide)
            {
                return select;
            }
        }
    }

    /// <param name="isLeftSide">
    /// While a faulty statement is parsed again: a set operation follows behind the ORDER BY or LIMIT, and the select is
    /// its left side.
    /// </param>
    private SelectInfo ContinueSelectOnce(int m, int clause, SelectInfo select, WithClauseSyntax? with, int withToken, out bool isLeftSide)
    {
        isLeftSide = false;
        SkipToClause(Clause.SetOperation);
        select = ParseSetOperations(clause, 0, select);
        SkipToClause(Clause.OrderBy);
        int sortLocation = -1;
        int tail = LrMark();
        OrderByClauseSyntax? order = _cur == SyntaxKind.OrderKeyword ? ParseSortClause(out sortLocation) : null;

        // Bison runs the checks when it completes the select. It has read the next token by then, unless the
        // select ends in a clause that ends in a keyword: then they come before anything about that token.
        LimitInfo limit = LimitInfo.None;
        Locking locking = Locking.None;
        Trigger trigger = Trigger.Lookahead;
        SkipToClause(Clause.Tail);
        NodeListMark clauses = BeginNodes();
        if (_cur == SyntaxKind.ForKeyword)
        {
            LrReduce(tail);     // opt_sort_clause, also when empty
            locking = ParseForLockingClause();
            SkipToClause(Clause.Tail);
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
            SkipToClause(Clause.Tail);
            int q = LrMark();
            if (_cur == SyntaxKind.ForKeyword)
            {
                locking = ParseForLockingClause();
                trigger = locking == Locking.ReadOnly ? Trigger.LastShifted : Trigger.Lookahead;
            }

            LrReduce(q);        // opt_for_locking_clause
        }
        else if (order is null && with is null)
        {
            return select;      // select_no_parens: simple_select, or a select in parentheses as it is
        }

        if (_cur is SyntaxKind.UnionKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.ExceptKeyword && IsAllowed())
        {
            isLeftSide = true;
            LrReduce(clause);
            return new SelectInfo { Query = new QueryWithClausesSyntax(_tree, null, select.Query, order, TakeNodes<QueryTailClauseSyntax>(clauses)) };
        }

        // insertSelectOptions, in its order.
        if (order is not null)
        {
            if (select.HasSort && !order.Items[0].ContainsMissing)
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
                // A clause that recovery did not understand may have been the ORDER BY.
                if (!_recovering)
                {
                    Check(ParseErrorCode.WithTiesWithoutOrderBy, trigger, limit.WithTiesToken);
                }
            }
            else if (select.HasSkipLocked)
            {
                Check(ParseErrorCode.SkipLockedWithTies, trigger, limit.WithTiesToken);
            }
        }

        if (with is not null)
        {
            if (select.HasWith)
            {
                Check(ParseErrorCode.MultipleWith, trigger, withToken);
            }

            select.HasWith = true;
        }

        LrReduce(m);
        select.Parenthesized = false;
        select.Query = new QueryWithClausesSyntax(_tree, with, select.Query, order, TakeNodes<QueryTailClauseSyntax>(clauses));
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

            int keyword = Eat();
            int q = LrMark();
            int quantifier = _cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword ? Eat() : TokenHandle.None;
            LrReduce(q);        // set_quantifier, also when empty
            int r = LrMark();
            SelectInfo right = ParseSelectOperand();
            right = ParseSetOperations(r, level + 1, right);
            LrReduce(m);
            select = new SelectInfo { Query = new SetOperationQuerySyntax(_tree, select.Query, keyword, quantifier, right.Query) };
        }
    }

    /// <summary>gram.y: select_clause. A simple_select without set operations, or a select in parentheses.</summary>
    private SelectInfo ParseSelectOperand()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            return ParseParenthesizedSelect(m);
        }

        QuerySyntax query = ParseSimpleSelect();
        LrReduce(m);
        return new SelectInfo { Query = query };
    }

    /// <summary>gram.y: select_with_parens, where nothing else can stand.</summary>
    private ParenthesizedQuerySyntax ParseSelectWithParens() =>
        _cur == SyntaxKind.OpenParenToken ? (ParenthesizedQuerySyntax)ParseParenthesizedSelect(LrMark()).Query : MissingSubquery();

    /// <summary>gram.y: select_with_parens. A select in parentheses, from its <c>(</c>.</summary>
    private SelectInfo ParseParenthesizedSelect(int m)
    {
        if (!EnterRecursion())
        {
            return new SelectInfo { Query = MissingSubquery() };
        }

        int open = Eat();
        SelectInfo select;
        if (_cur is SyntaxKind.OpenParenToken or SyntaxKind.SelectKeyword or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword
            or SyntaxKind.WithKeyword or ParserKinds.WithLa)
        {
            select = ParseSelectStmt();
            if (select.Parenthesized && _cur != SyntaxKind.CloseParenToken)
            {
                SyntaxErrorAfterEmptyRule();        // opt_sort_clause: a select in parentheses that goes on
            }
        }
        else
        {
            SyntaxError();
            select = new SelectInfo { Query = MissingQuery() };
        }

        select.Query = new ParenthesizedQuerySyntax(_tree, open, select.Query, Expect(SyntaxKind.CloseParenToken));
        LrReduce(m);            // select_with_parens
        LeaveRecursion();
        select.Parenthesized = true;
        return select;
    }

    /// <summary>
    /// gram.y: simple_select (the SELECT, VALUES and TABLE forms), opt_all_clause, opt_target_list, into_clause,
    /// from_clause, where_clause, group_clause, having_clause, window_clause.
    /// </summary>
    private QuerySyntax ParseSimpleSelect()
    {
        if (_cur == SyntaxKind.ValuesKeyword)
        {
            // values_clause: VALUES '(' expr_list ')' | values_clause ',' '(' expr_list ')'
            int values = LrMark();
            int keyword = Eat();
            NodeListMark nodes = BeginNodes();
            Add(ParseValuesRow());
            LrReduce(values);
            while (EatComma(Element.Group))
            {
                Add(ParseValuesRow());
                LrReduce(values);
            }

            Separated<ValuesRowSyntax> rows = TakeSeparated<ValuesRowSyntax>(nodes);
            return new ValuesQuerySyntax(_tree, keyword, rows.Nodes, rows.Separators);
        }

        if (_cur == SyntaxKind.TableKeyword)
        {
            // simple_select: TABLE relation_expr
            return new TableQuerySyntax(_tree, Eat(), ParseRelationExpr());
        }

        if (_cur != SyntaxKind.SelectKeyword)
        {
            SyntaxError();
            return MissingQuery();
        }

        int select = Eat();
        int q = LrMark();
        int all = TokenHandle.None;
        DistinctClauseSyntax? distinct = null;
        Separated<TargetElementSyntax> targets;
        if (_cur == SyntaxKind.DistinctKeyword)
        {
            // After DISTINCT the target list is not optional.
            distinct = ParseDistinctClause();
            targets = ParseTargetList();
        }
        else
        {
            all = EatOptional(SyntaxKind.AllKeyword);
            LrReduce(q);        // opt_all_clause, also when empty
            q = LrMark();
            targets = ParseOptTargetList();
            LrReduce(q);        // opt_target_list
        }

        SkipToClause(Clause.Into);
        q = LrMark();
        IntoClauseSyntax? into = _cur == SyntaxKind.IntoKeyword ? ParseIntoTarget(Eat()) : null;
        LrReduce(q);            // into_clause
        SelectClauses clauses = ParseFromThroughWindow();
        return new SelectQuerySyntax(
            _tree, select, all, distinct, targets.Nodes, targets.Separators, into, clauses.From, clauses.Where, clauses.GroupBy, clauses.Having, clauses.Window);
    }

    /// <summary>gram.y: values_clause (one of its rows).</summary>
    private ValuesRowSyntax ParseValuesRow()
    {
        int open = Expect(SyntaxKind.OpenParenToken);
        ExprList values = _stopped || (open < 0 && !IsAExprStart(_cur)) ? new ExprList([], [], -1) : ParseExprList();
        return new ValuesRowSyntax(_tree, open, values.Nodes, values.Separators, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>gram.y: distinct_clause. <c>DISTINCT [ON (expressions)]</c>.</summary>
    private DistinctClauseSyntax ParseDistinctClause()
    {
        int m = LrMark();
        int distinct = Eat();
        int on = EatOptional(SyntaxKind.OnKeyword);
        int open = TokenHandle.None;
        int close = TokenHandle.None;
        ExprList list = new([], [], -1);
        if (on != TokenHandle.None)
        {
            open = Expect(SyntaxKind.OpenParenToken);
            list = ParseExprList();
            close = Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
        return new DistinctClauseSyntax(_tree, distinct, on, open, list.Nodes, list.Separators, close);
    }

    /// <summary>The clauses of a simple_select from FROM to WINDOW.</summary>
    private readonly record struct SelectClauses(
        FromClauseSyntax? From, WhereClauseSyntax? Where, GroupByClauseSyntax? GroupBy, HavingClauseSyntax? Having, WindowClauseSyntax? Window);

    /// <summary>gram.y: from_clause, where_clause, group_clause, having_clause, window_clause, in this order.</summary>
    private SelectClauses ParseFromThroughWindow()
    {
        SkipToClause(Clause.From);
        int q = LrMark();
        FromClauseSyntax? from = null;
        if (_cur == SyntaxKind.FromKeyword)
        {
            int keyword = Eat();
            Separated<TableReferenceSyntax> tables = ParseFromList();
            from = new FromClauseSyntax(_tree, keyword, tables.Nodes, tables.Separators);
        }

        LrReduce(q);            // from_clause
        SkipToClause(Clause.Where);
        q = LrMark();
        WhereClauseSyntax? where = _cur == SyntaxKind.WhereKeyword ? new WhereClauseSyntax(_tree, Eat(), ParseAExpr()) : null;
        LrReduce(q);            // where_clause
        SkipToClause(Clause.GroupBy);
        q = LrMark();
        GroupByClauseSyntax? group = null;
        if (_cur == SyntaxKind.GroupKeyword)
        {
            // group_clause: GROUP_P BY set_quantifier group_by_list
            int keyword = Eat();
            int by = Expect(SyntaxKind.ByKeyword);
            int mark = LrMark();
            int quantifier = _cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword ? Eat() : TokenHandle.None;
            LrReduce(mark);
            Separated<GroupingElementSyntax> elements = ParseGroupByList();
            group = new GroupByClauseSyntax(_tree, keyword, by, quantifier, elements.Nodes, elements.Separators);
        }

        LrReduce(q);            // group_clause
        SkipToClause(Clause.Having);
        q = LrMark();
        HavingClauseSyntax? having = _cur == SyntaxKind.HavingKeyword ? new HavingClauseSyntax(_tree, Eat(), ParseAExpr()) : null;
        LrReduce(q);            // having_clause
        SkipToClause(Clause.Window);
        q = LrMark();
        WindowClauseSyntax? window = null;
        if (_cur == SyntaxKind.WindowKeyword)
        {
            int keyword = Eat();
            Separated<WindowDefinitionSyntax> definitions = ParseWindowDefinitionList();
            window = new WindowClauseSyntax(_tree, keyword, definitions.Nodes, definitions.Separators);
        }

        LrReduce(q);            // window_clause
        return new SelectClauses(from, where, group, having, window);
    }

    /// <summary>gram.y: target_list.</summary>
    private Separated<TargetElementSyntax> ParseTargetList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(ParseTargetEl());
        LrReduce(m);
        while (EatComma(Element.Target))
        {
            Add(ParseTargetEl());
            LrReduce(m);
        }

        return TakeSeparated<TargetElementSyntax>(nodes);
    }

    /// <summary>gram.y: opt_target_list. The caller closes it.</summary>
    private Separated<TargetElementSyntax> ParseOptTargetList() =>
        _cur == SyntaxKind.AsteriskToken || IsAExprStart(_cur) ? ParseTargetList() : new([], []);

    /// <summary>gram.y: target_el. An expression with an optional label, or <c>*</c>.</summary>
    private TargetElementSyntax ParseTargetEl()
    {
        int m = LrMark();
        TargetElementSyntax target;
        if (_cur == SyntaxKind.AsteriskToken)
        {
            target = new StarTargetSyntax(_tree, Eat());
            LrReduce(m);
            return target;
        }

        ExpressionSyntax value = ParseExpr(0, ExprFlags.Target).Node;
        int asKeyword = EatOptional(SyntaxKind.AsKeyword);
        int label = asKeyword != TokenHandle.None ? ExpectColLabel()
            : ParserKinds.IsBareColLabel(_cur) && !IsNextStatement() ? EatName()
            : TokenHandle.None;
        LrReduce(m);
        return new ExpressionTargetSyntax(_tree, value, asKeyword, label);
    }
}
