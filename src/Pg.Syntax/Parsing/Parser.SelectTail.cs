using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// What follows a select: ORDER BY, LIMIT, OFFSET, FETCH and the locking clauses
/// (docs/grammar-spec/chunk-11.md, DP-11-08 to DP-11-13), and qualified names (chunk-14.md, DP-14-39).
/// </content>
internal sealed partial class Parser
{
    /// <summary>The tokens of a select_limit that insertSelectOptions points at; -1 where a part is absent.</summary>
    private struct LimitInfo
    {
        /// <summary>The OFFSET keyword.</summary>
        public int OffsetToken;

        /// <summary>The LIMIT or FETCH keyword: every such clause sets a count, also LIMIT ALL and FETCH without a number.</summary>
        public int CountToken;

        /// <summary>The WITH of WITH TIES.</summary>
        public int WithTiesToken;

        /// <summary>
        /// Whether bison completes the select_limit without reading the token after it: it has two clauses, and
        /// the second ends in a keyword (ROW, ROWS, ONLY or TIES).
        /// </summary>
        public bool Closed;

        public static LimitInfo None => new() { OffsetToken = -1, CountToken = -1, WithTiesToken = -1 };
    }

    /// <summary>gram.y: sort_clause, sortby_list, sortby, opt_asc_desc, opt_nulls_order, qual_all_Op.</summary>
    /// <param name="location">
    /// The location of the list as PostgreSQL's exprLocation gives it: that of the first key that has one (DP-11-08).
    /// </param>
    private OrderByClauseSyntax ParseSortClause(out int location)
    {
        int m = LrMark();
        int order = Eat();
        int by = Expect(SyntaxKind.ByKeyword);
        int list = LrMark();
        NodeListMark nodes = BeginNodes();
        location = -1;
        while (true)
        {
            int item = LrMark();
            Operand key = ParseExpr(0, ExprFlags.None);
            if (location < 0)
            {
                location = key.Location;
            }

            int direction = TokenHandle.None;
            int usingKeyword = EatOptional(SyntaxKind.UsingKeyword);
            int token = TokenHandle.None;
            QualifiedOperatorSyntax? qualified = null;
            if (usingKeyword != TokenHandle.None)
            {
                // USING qual_all_Op: an operator, or OPERATOR '(' any_operator ')'.
                if (_cur == SyntaxKind.OperatorKeyword)
                {
                    qualified = ParseOperatorSyntax();
                }
                else if (IsOperator(_cur))
                {
                    token = Eat();
                }
                else
                {
                    SyntaxError();
                    token = Missing(SyntaxKind.OperatorToken);
                }
            }
            else
            {
                int q = LrMark();
                direction = _cur is SyntaxKind.AscKeyword or SyntaxKind.DescKeyword ? Eat() : TokenHandle.None;
                LrReduce(q);        // opt_asc_desc, also when empty
            }

            // Only NULLS before FIRST or LAST is the nulls order.
            int nullsMark = LrMark();
            NullsOrderingSyntax? nulls = _cur == ParserKinds.NullsLa
                ? new NullsOrderingSyntax(_tree, Eat(), ExpectOneOf(SyntaxKind.FirstKeyword, SyntaxKind.LastKeyword))
                : null;
            LrReduce(nullsMark);
            LrReduce(item);
            LrReduce(list);
            Add(new SortItemSyntax(_tree, key.Node, direction, usingKeyword, token, qualified, nulls));
            if (!EatComma(Element.Expression))
            {
                break;
            }
        }

        LrReduce(m);
        Separated<SortItemSyntax> items = TakeSeparated<SortItemSyntax>(nodes);
        return new OrderByClauseSyntax(_tree, order, by, items.Nodes, items.Separators);
    }

    /// <summary>gram.y: sort_clause, where one is required.</summary>
    private OrderByClauseSyntax ExpectSortClause()
    {
        if (_cur == SyntaxKind.OrderKeyword)
        {
            return ParseSortClause(out _);
        }

        SyntaxError();
        return new OrderByClauseSyntax(_tree, Missing(SyntaxKind.OrderKeyword), Missing(SyntaxKind.ByKeyword), [], []);
    }

    /// <summary>gram.y: all_Op, MathOp. A token that is an operator by itself.</summary>
    private static bool IsOperator(SyntaxKind kind) => kind is SyntaxKind.OperatorToken or SyntaxKind.PlusToken or SyntaxKind.MinusToken
        or SyntaxKind.AsteriskToken or SyntaxKind.SlashToken or SyntaxKind.PercentToken or SyntaxKind.CaretToken or SyntaxKind.LessThanToken
        or SyntaxKind.GreaterThanToken or SyntaxKind.EqualsToken or SyntaxKind.LessEqualsToken or SyntaxKind.GreaterEqualsToken
        or SyntaxKind.NotEqualsToken;

    /// <summary>
    /// gram.y: select_limit. A limit and an offset, in either order, each at most once. Adds their nodes to the list
    /// begun last.
    /// </summary>
    private LimitInfo ParseSelectLimit()
    {
        int m = LrMark();
        LimitInfo limit = LimitInfo.None;
        if (_cur == SyntaxKind.OffsetKeyword)
        {
            limit.OffsetToken = _pos;
            Add(ParseOffsetClause());
            SkipToClause(Clause.Tail);
            if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.FetchKeyword)
            {
                QueryTailClauseSyntax count = ParseLimitClause(ref limit);
                Add(count);
                limit.Closed = count is FetchClauseSyntax;
            }
        }
        else
        {
            Add(ParseLimitClause(ref limit));
            SkipToClause(Clause.Tail);
            if (_cur == SyntaxKind.OffsetKeyword)
            {
                limit.OffsetToken = _pos;
                OffsetClauseSyntax offset = ParseOffsetClause();
                Add(offset);
                limit.Closed = offset.RowOrRowsKeyword is not null;
            }
        }

        LrReduce(m);
        return limit;
    }

    /// <summary>
    /// gram.y: limit_clause, select_limit_value, select_offset_value, select_fetch_first_value, I_or_F_const,
    /// first_or_next, row_or_rows (DP-11-09, DP-11-10, CHK-11-08). The FETCH form ends in a keyword, so that bison
    /// completes it without reading on.
    /// </summary>
    private QueryTailClauseSyntax ParseLimitClause(ref LimitInfo limit)
    {
        int m = LrMark();
        limit.CountToken = _pos;
        if (_cur == SyntaxKind.LimitKeyword)
        {
            int keyword = Eat();
            int all = EatOptional(SyntaxKind.AllKeyword);
            ExpressionSyntax? value = all == TokenHandle.None ? ParseAExpr() : null;
            int comma = EatOptional(SyntaxKind.CommaToken);
            ExpressionSyntax? second = null;
            if (comma != TokenHandle.None)
            {
                // LIMIT #,# is parsed and then refused, once the second value is complete.
                second = ParseAExpr();
                if (comma > 0 && !second.ContainsMissing && value is not { ContainsMissing: true })
                {
                    Check(ParseErrorCode.LimitCommaSyntax, Trigger.Lookahead, TokenHandle.RawIndex(keyword));
                }
            }

            LrReduce(m);
            return new LimitClauseSyntax(_tree, keyword, all, value, comma, second);
        }

        // FETCH first_or_next [select_fetch_first_value] row_or_rows ONLY | WITH TIES
        int fetch = Eat();
        int first = ExpectOneOf(SyntaxKind.FirstKeyword, SyntaxKind.NextKeyword);
        ExpressionSyntax? count = null;

        // ROW and ROWS are the noise word only before ONLY or WITH; otherwise they begin the count, as columns.
        if (!(_cur is SyntaxKind.RowKeyword or SyntaxKind.RowsKeyword && Peek() is SyntaxKind.OnlyKeyword or SyntaxKind.WithKeyword))
        {
            if (_cur is SyntaxKind.PlusToken or SyntaxKind.MinusToken)
            {
                int mark = LrMark();
                count = new PrefixUnaryExpressionSyntax(
                    _tree, Eat(), null, new LiteralExpressionSyntax(_tree, ExpectOneOf(SyntaxKind.IntegerLiteralToken, SyntaxKind.NumericLiteralToken)));
                LrReduce(mark);
            }
            else
            {
                count = ParsePrimaryOnly();
            }
        }

        int row = ExpectOneOf(SyntaxKind.RowKeyword, SyntaxKind.RowsKeyword);
        int only = TokenHandle.None;
        int with = TokenHandle.None;
        int ties = TokenHandle.None;
        if (_cur == SyntaxKind.WithKeyword)
        {
            limit.WithTiesToken = _pos;
            with = Eat();
            ties = Expect(SyntaxKind.TiesKeyword);
        }
        else
        {
            only = Expect(SyntaxKind.OnlyKeyword);
        }

        LrReduce(m);
        return new FetchClauseSyntax(_tree, fetch, first, count, row, only, with, ties);
    }

    /// <summary>
    /// gram.y: offset_clause. <c>OFFSET a_expr</c>, or <c>OFFSET value ROW|ROWS</c> where the value is a c_expr or
    /// a signed number and nothing more (DP-11-11). With ROW or ROWS bison completes it without reading on.
    /// </summary>
    private OffsetClauseSyntax ParseOffsetClause()
    {
        int m = LrMark();
        int keyword = Eat();
        Operand value = ParseExpr(0, ExprFlags.None);
        int row = _cur is SyntaxKind.RowKeyword or SyntaxKind.RowsKeyword && value.Kind != OperandKind.Other ? Eat() : TokenHandle.None;
        LrReduce(m);
        return new OffsetClauseSyntax(_tree, keyword, value.Node, row);
    }

    /// <summary>
    /// gram.y: for_locking_clause, for_locking_items, for_locking_item, for_locking_strength, locked_rels_list,
    /// opt_nowait_or_skip (DP-11-13). Adds the nodes to the list begun last.
    /// </summary>
    private Locking ParseForLockingClause()
    {
        int m = LrMark();
        if (Peek() == SyntaxKind.ReadKeyword)
        {
            Add(new ForReadOnlyClauseSyntax(_tree, Eat(), Expect(SyntaxKind.ReadKeyword), Expect(SyntaxKind.OnlyKeyword)));
            LrReduce(m);
            return Locking.ReadOnly;
        }

        bool skipLocked = false;
        do
        {
            int item = LrMark();
            LockingStrength strength = ParseForLockingStrength();
            int rels = LrMark();
            int of = EatOptional(SyntaxKind.OfKeyword);
            Separated<QualifiedNameSyntax> relations = of != TokenHandle.None ? ParseQualifiedNameList() : new([], []);
            LrReduce(rels);     // locked_rels_list, also when empty
            int wait = LrMark();
            int nowait = EatOptional(SyntaxKind.NowaitKeyword);
            int skip = nowait == TokenHandle.None ? EatOptional(SyntaxKind.SkipKeyword) : TokenHandle.None;
            int locked = TokenHandle.None;
            if (skip != TokenHandle.None)
            {
                locked = Expect(SyntaxKind.LockedKeyword);
                skipLocked = true;
            }

            LrReduce(wait);     // opt_nowait_or_skip
            LrReduce(item);
            LrReduce(m);
            Add(new LockingClauseSyntax(
                _tree, strength.For, strength.No, strength.Key, strength.Strength, of, relations.Nodes, relations.Separators, nowait, skip, locked));
        }
        while (_cur == SyntaxKind.ForKeyword);

        return skipLocked ? Locking.SkipLocked : Locking.Items;
    }

    /// <summary>The handles of a for_locking_strength.</summary>
    private readonly record struct LockingStrength(int For, int No, int Key, int Strength);

    /// <summary>gram.y: for_locking_strength. <c>FOR UPDATE | NO KEY UPDATE | SHARE | KEY SHARE</c>.</summary>
    private LockingStrength ParseForLockingStrength()
    {
        int m = LrMark();
        int forKeyword = Eat();
        int no = EatOptional(SyntaxKind.NoKeyword);
        int key = no != TokenHandle.None ? Expect(SyntaxKind.KeyKeyword) : EatOptional(SyntaxKind.KeyKeyword);
        int strength = no != TokenHandle.None ? Expect(SyntaxKind.UpdateKeyword)
            : key != TokenHandle.None ? Expect(SyntaxKind.ShareKeyword)
            : ExpectOneOf(SyntaxKind.UpdateKeyword, SyntaxKind.ShareKeyword);
        LrReduce(m);
        return new LockingStrength(forKeyword, no, key, strength);
    }

    /// <summary>What a for_locking_clause was.</summary>
    private enum Locking : byte
    {
        None,

        /// <summary>Locking items; bison reads the token after them, to see whether another item follows.</summary>
        Items,

        /// <summary>Locking items, one of which says SKIP LOCKED.</summary>
        SkipLocked,

        /// <summary>FOR READ ONLY, which locks nothing. Bison completes it without reading on.</summary>
        ReadOnly,
    }

    /// <summary>gram.y: qualified_name_list.</summary>
    private Separated<QualifiedNameSyntax> ParseQualifiedNameList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(ParseQualifiedName());
        LrReduce(m);
        while (EatComma(Element.Name))
        {
            Add(ParseQualifiedName());
            LrReduce(m);
        }

        return TakeSeparated<QualifiedNameSyntax>(nodes);
    }

    /// <summary>gram.y: qualified_name. A relation name, with its checks (DP-14-39).</summary>
    private QualifiedNameSyntax ParseQualifiedName()
    {
        int m = LrMark();
        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return new QualifiedNameSyntax(_tree, MissingPlaceholder(), []);
        }

        DottedName name = ParseDottedName();
        CheckQualifiedName(name);
        LrReduce(m);
        return new QualifiedNameSyntax(_tree, name.Name, name.Indirection);
    }

    /// <summary>The value of a name token: what the lexer made of an identifier, or the keyword in lower case.</summary>
    private string NameOf(int token)
    {
        if (_trial)
        {
            _attemptsRead += _tokens[token].Length / 8;     // every attempt decodes the name again, and it can be long
        }

        return _lexed.FilteredValueOf(token) ?? SyntaxFacts.GetKeywordText(_tokens[token].Kind) ?? "";
    }

    /// <summary>gram.y: group_clause (after GROUP BY), group_by_list.</summary>
    private Separated<GroupingElementSyntax> ParseGroupByList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        Add(ParseGroupByItem());
        LrReduce(m);
        while (EatComma(Element.Expression))
        {
            Add(ParseGroupByItem());
            LrReduce(m);
        }

        return TakeSeparated<GroupingElementSyntax>(nodes);
    }

    /// <summary>
    /// gram.y: group_by_item, empty_grouping_set, rollup_clause, cube_clause, grouping_sets_clause. At the start of
    /// an item, <c>()</c>, <c>CUBE (</c>, <c>ROLLUP (</c> and <c>GROUPING SETS</c> are the grouping forms; anything
    /// else is an expression (DP-11-12).
    /// </summary>
    private GroupingElementSyntax ParseGroupByItem()
    {
        if (!EnterRecursion())
        {
            return new MissingGroupingElementSyntax(_tree, MissingPlaceholder());
        }

        int m = LrMark();
        SyntaxKind next = Peek();
        GroupingElementSyntax element;
        if (_cur == SyntaxKind.OpenParenToken && next == SyntaxKind.CloseParenToken)
        {
            element = new EmptyGroupingSetSyntax(_tree, Eat(), Expect(SyntaxKind.CloseParenToken));
            LrReduce(m);
        }
        else if (_cur is SyntaxKind.CubeKeyword or SyntaxKind.RollupKeyword && next == SyntaxKind.OpenParenToken)
        {
            bool isCube = _cur == SyntaxKind.CubeKeyword;
            int keyword = Eat();
            int open = Expect(SyntaxKind.OpenParenToken);
            ExprList list = ParseExprList();
            int close = Expect(SyntaxKind.CloseParenToken);
            element = isCube
                ? new CubeGroupingElementSyntax(_tree, keyword, open, list.Nodes, list.Separators, close)
                : new RollupGroupingElementSyntax(_tree, keyword, open, list.Nodes, list.Separators, close);
            LrReduce(m);
        }
        else if (_cur == SyntaxKind.GroupingKeyword && next == SyntaxKind.SetsKeyword)
        {
            int keyword = Eat();
            int sets = Expect(SyntaxKind.SetsKeyword);
            int open = Expect(SyntaxKind.OpenParenToken);
            Separated<GroupingElementSyntax> list = ParseGroupByList();
            element = new GroupingSetsElementSyntax(_tree, keyword, sets, open, list.Nodes, list.Separators, Expect(SyntaxKind.CloseParenToken));
            LrReduce(m);
        }
        else
        {
            element = new ExpressionGroupingElementSyntax(_tree, ParseAExpr());
        }

        LeaveRecursion();
        return element;
    }

    /// <summary>gram.y: window_clause (after WINDOW), window_definition_list, window_definition.</summary>
    private Separated<WindowDefinitionSyntax> ParseWindowDefinitionList()
    {
        int m = LrMark();
        NodeListMark nodes = BeginNodes();
        while (true)
        {
            int definition = LrMark();
            Add(new WindowDefinitionSyntax(_tree, ExpectColId(), Expect(SyntaxKind.AsKeyword), ParseWindowSpecification()));
            LrReduce(definition);
            LrReduce(m);
            if (!EatComma(Element.Name))
            {
                return TakeSeparated<WindowDefinitionSyntax>(nodes);
            }
        }
    }

    /// <summary>
    /// gram.y: window_specification, opt_existing_window_name, opt_partition_clause, opt_frame_clause,
    /// opt_window_exclusion_clause. From its <c>(</c>. PARTITION, RANGE, ROWS and GROUPS are never the name of an
    /// existing window here (DP-14-07).
    /// </summary>
    private WindowSpecificationSyntax ParseWindowSpecification()
    {
        int m = LrMark();
        int open = Expect(SyntaxKind.OpenParenToken);
        int q = LrMark();
        int existing = ParserKinds.IsColId(_cur)
            && _cur is not (SyntaxKind.PartitionKeyword or SyntaxKind.RangeKeyword or SyntaxKind.RowsKeyword or SyntaxKind.GroupsKeyword)
            ? EatName() : TokenHandle.None;
        LrReduce(q);            // opt_existing_window_name, also when empty
        q = LrMark();
        WindowPartitionClauseSyntax? partition = null;
        if (_cur == SyntaxKind.PartitionKeyword)
        {
            int keyword = Eat();
            int by = Expect(SyntaxKind.ByKeyword);
            ExprList list = ParseExprList();
            partition = new WindowPartitionClauseSyntax(_tree, keyword, by, list.Nodes, list.Separators);
        }

        LrReduce(q);            // opt_partition_clause
        q = LrMark();
        OrderByClauseSyntax? order = _cur == SyntaxKind.OrderKeyword ? ParseSortClause(out _) : null;
        LrReduce(q);            // opt_sort_clause
        q = LrMark();
        WindowFrameClauseSyntax? frame = _cur is SyntaxKind.RangeKeyword or SyntaxKind.RowsKeyword or SyntaxKind.GroupsKeyword ? ParseFrameExtent() : null;
        LrReduce(q);            // opt_frame_clause
        int close = Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
        return new WindowSpecificationSyntax(_tree, open, existing, partition, order, frame, close);
    }

    /// <summary>gram.y: opt_window_exclusion_clause.</summary>
    private FrameExclusionClauseSyntax? ParseOptFrameExclusion()
    {
        int m = LrMark();
        FrameExclusionClauseSyntax? exclusion = null;
        if (_cur == SyntaxKind.ExcludeKeyword)
        {
            int exclude = Eat();
            SyntaxKind kind = _cur;
            int what = ExpectOneOf(SyntaxKind.CurrentKeyword, SyntaxKind.GroupKeyword, SyntaxKind.TiesKeyword, SyntaxKind.NoKeyword);
            int second = kind == SyntaxKind.CurrentKeyword ? Expect(SyntaxKind.RowKeyword)
                : kind == SyntaxKind.NoKeyword ? Expect(SyntaxKind.OthersKeyword)
                : TokenHandle.None;
            exclusion = new FrameExclusionClauseSyntax(_tree, exclude, what, second);
        }

        LrReduce(m);
        return exclusion;
    }

    private enum FrameBound : byte
    {
        UnboundedPreceding,
        UnboundedFollowing,
        CurrentRow,
        OffsetPreceding,
        OffsetFollowing,
    }

    /// <summary>
    /// gram.y: opt_frame_clause (from its keyword), frame_extent. One bound, or BETWEEN two bounds; then the checks of
    /// the action, which bison runs before it reads on (DP-14-08, CHK-14-01 to CHK-14-06).
    /// </summary>
    private WindowFrameClauseSyntax ParseFrameExtent()
    {
        int unit = Eat();
        int m = LrMark();
        bool between = false;
        if (_cur == SyntaxKind.BetweenKeyword)
        {
            // BETWEEN is also a column name: the token after it decides, as bison's precedences do.
            SyntaxKind next = Peek();
            if (next is SyntaxKind.BetweenKeyword or SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.SimilarKeyword or ParserKinds.NotLa)
            {
                int keyword = Eat();
                SyntaxError();
                return new WindowFrameClauseSyntax(
                    _tree, unit, keyword, new MissingFrameBoundSyntax(_tree, MissingPlaceholder()), Missing(SyntaxKind.AndKeyword),
                    new MissingFrameBoundSyntax(_tree, MissingPlaceholder()), null);
            }

            between = next is not (SyntaxKind.IsKeyword or SyntaxKind.IsnullKeyword or SyntaxKind.NotnullKeyword or SyntaxKind.ColonColonToken
                or SyntaxKind.DotToken or SyntaxKind.OpenBracketToken or SyntaxKind.LessThanToken or SyntaxKind.GreaterThanToken
                or SyntaxKind.EqualsToken or SyntaxKind.LessEqualsToken or SyntaxKind.GreaterEqualsToken or SyntaxKind.NotEqualsToken
                or SyntaxKind.AsteriskToken or SyntaxKind.SlashToken or SyntaxKind.PercentToken or SyntaxKind.CaretToken
                or SyntaxKind.AndKeyword or SyntaxKind.OrKeyword or SyntaxKind.InKeyword or SyntaxKind.CollateKeyword);
        }

        if (!between)
        {
            int only = _pos;
            FrameBoundSyntax boundNode = ParseFrameBound(out FrameBound bound);
            if (boundNode.ContainsMissing)
            {
                // Nothing to check.
            }
            else if (bound == FrameBound.UnboundedFollowing)
            {
                Check(ParseErrorCode.FrameStartUnboundedFollowing, Trigger.LastShifted, only);
            }
            else if (bound == FrameBound.OffsetFollowing)
            {
                Check(ParseErrorCode.FrameFollowingEndsWithCurrentRow, Trigger.LastShifted, only);
            }

            return new WindowFrameClauseSyntax(_tree, unit, TokenHandle.None, boundNode, TokenHandle.None, null, ParseOptFrameExclusion());
        }

        int betweenKeyword = Eat();
        int startToken = _pos;
        FrameBoundSyntax startNode = ParseFrameBound(out FrameBound start);
        int and = Expect(SyntaxKind.AndKeyword);
        int endToken = _pos;
        FrameBoundSyntax endNode = ParseFrameBound(out FrameBound end);
        if (startNode.ContainsMissing || endNode.ContainsMissing)
        {
            // Nothing to check.
        }
        else if (start == FrameBound.UnboundedFollowing)
        {
            Check(ParseErrorCode.FrameStartUnboundedFollowing, Trigger.LastShifted, startToken);
        }
        else if (end == FrameBound.UnboundedPreceding)
        {
            Check(ParseErrorCode.FrameEndUnboundedPreceding, Trigger.LastShifted, endToken);
        }
        else if (start == FrameBound.CurrentRow && end == FrameBound.OffsetPreceding)
        {
            Check(ParseErrorCode.FrameCurrentRowWithPreceding, Trigger.LastShifted, endToken);
        }
        else if (start == FrameBound.OffsetFollowing && end is FrameBound.OffsetPreceding or FrameBound.CurrentRow)
        {
            Check(ParseErrorCode.FrameFollowingWithPreceding, Trigger.LastShifted, endToken);
        }

        LrReduce(m);
        return new WindowFrameClauseSyntax(_tree, unit, betweenKeyword, startNode, and, endNode, ParseOptFrameExclusion());
    }

    /// <summary>
    /// gram.y: frame_bound. UNBOUNDED and CURRENT are the keywords only before PRECEDING, FOLLOWING and ROW;
    /// otherwise they are columns of an offset expression (DP-14-09).
    /// </summary>
    private FrameBoundSyntax ParseFrameBound(out FrameBound bound)
    {
        int m = LrMark();
        FrameBoundSyntax node;
        SyntaxKind next = Peek();
        if (_cur == SyntaxKind.UnboundedKeyword && next is SyntaxKind.PrecedingKeyword or SyntaxKind.FollowingKeyword)
        {
            bound = next == SyntaxKind.PrecedingKeyword ? FrameBound.UnboundedPreceding : FrameBound.UnboundedFollowing;
            node = new UnboundedFrameBoundSyntax(_tree, Eat(), ExpectOneOf(SyntaxKind.PrecedingKeyword, SyntaxKind.FollowingKeyword));
        }
        else if (_cur == SyntaxKind.CurrentKeyword && next == SyntaxKind.RowKeyword)
        {
            bound = FrameBound.CurrentRow;
            node = new CurrentRowFrameBoundSyntax(_tree, Eat(), Expect(SyntaxKind.RowKeyword));
        }
        else
        {
            ExpressionSyntax offset = ParseAExpr();
            bound = _cur == SyntaxKind.FollowingKeyword ? FrameBound.OffsetFollowing : FrameBound.OffsetPreceding;
            node = new OffsetFrameBoundSyntax(_tree, offset, ExpectOneOf(SyntaxKind.PrecedingKeyword, SyntaxKind.FollowingKeyword));
        }

        LrReduce(m);
        return node;
    }
}
