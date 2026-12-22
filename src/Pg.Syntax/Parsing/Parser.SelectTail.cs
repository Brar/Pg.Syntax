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

        public static LimitInfo None => new() { OffsetToken = -1, CountToken = -1, WithTiesToken = -1 };
    }

    /// <summary>
    /// gram.y: sort_clause, sortby_list, sortby, opt_asc_desc, opt_nulls_order, qual_all_Op. Returns the location of
    /// the list as PostgreSQL's exprLocation gives it: that of the first key that has one (DP-11-08).
    /// </summary>
    private int ParseSortClause()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.ByKeyword);
        int list = LrMark();
        int location = -1;
        while (true)
        {
            int item = LrMark();
            Operand key = ParseExpr(0, ExprFlags.None);
            if (location < 0)
            {
                location = key.Location;
            }

            if (_cur == SyntaxKind.UsingKeyword)
            {
                // USING qual_all_Op: an operator, or OPERATOR '(' any_operator ')'.
                EatToken();
                if (_cur == SyntaxKind.OperatorKeyword)
                {
                    ParseOperatorSyntax();
                }
                else if (IsOperator(_cur))
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }
            }
            else
            {
                int direction = LrMark();
                if (_cur is SyntaxKind.AscKeyword or SyntaxKind.DescKeyword)
                {
                    EatToken();
                }

                LrReduce(direction);    // opt_asc_desc, also when empty
            }

            // Only NULLS before FIRST or LAST is the nulls order.
            int nulls = LrMark();
            if (_cur == ParserKinds.NullsLa)
            {
                EatToken();
                if (_cur is SyntaxKind.FirstKeyword or SyntaxKind.LastKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }
            }

            LrReduce(nulls);
            LrReduce(item);
            LrReduce(list);
            if (_cur != SyntaxKind.CommaToken)
            {
                break;
            }

            EatToken();
        }

        LrReduce(m);
        return location;
    }

    /// <summary>gram.y: all_Op, MathOp. A token that is an operator by itself.</summary>
    private static bool IsOperator(SyntaxKind kind) => kind is SyntaxKind.OperatorToken or SyntaxKind.PlusToken or SyntaxKind.MinusToken
        or SyntaxKind.AsteriskToken or SyntaxKind.SlashToken or SyntaxKind.PercentToken or SyntaxKind.CaretToken or SyntaxKind.LessThanToken
        or SyntaxKind.GreaterThanToken or SyntaxKind.EqualsToken or SyntaxKind.LessEqualsToken or SyntaxKind.GreaterEqualsToken
        or SyntaxKind.NotEqualsToken;

    /// <summary>gram.y: select_limit. A limit and an offset, in either order, each at most once.</summary>
    private LimitInfo ParseSelectLimit()
    {
        int m = LrMark();
        LimitInfo limit = LimitInfo.None;
        if (_cur == SyntaxKind.OffsetKeyword)
        {
            limit.OffsetToken = ParseOffsetClause();
            if (_cur is SyntaxKind.LimitKeyword or SyntaxKind.FetchKeyword)
            {
                ParseLimitClause(ref limit);
            }
        }
        else
        {
            ParseLimitClause(ref limit);
            if (_cur == SyntaxKind.OffsetKeyword)
            {
                limit.OffsetToken = ParseOffsetClause();
            }
        }

        LrReduce(m);
        return limit;
    }

    /// <summary>
    /// gram.y: limit_clause, select_limit_value, select_offset_value, select_fetch_first_value, I_or_F_const,
    /// first_or_next, row_or_rows (DP-11-09, DP-11-10, CHK-11-08).
    /// </summary>
    private void ParseLimitClause(ref LimitInfo limit)
    {
        int m = LrMark();
        limit.CountToken = _pos;
        if (_cur == SyntaxKind.LimitKeyword)
        {
            int keyword = EatToken();
            if (_cur == SyntaxKind.AllKeyword)
            {
                EatToken();
            }
            else
            {
                ParseExpr(0, ExprFlags.None);
            }

            if (_cur == SyntaxKind.CommaToken)
            {
                // LIMIT #,# is parsed and then refused, once the second value is complete.
                EatToken();
                ParseExpr(0, ExprFlags.None);
                Check(ParseErrorCode.LimitCommaSyntax, Trigger.Lookahead, keyword);
            }

            LrReduce(m);
            return;
        }

        // FETCH first_or_next [select_fetch_first_value] row_or_rows ONLY | WITH TIES
        EatToken();
        if (_cur is SyntaxKind.FirstKeyword or SyntaxKind.NextKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        // ROW and ROWS are the noise word only before ONLY or WITH; otherwise they begin the count, as columns.
        if (!(_cur is SyntaxKind.RowKeyword or SyntaxKind.RowsKeyword && Peek() is SyntaxKind.OnlyKeyword or SyntaxKind.WithKeyword))
        {
            if (_cur is SyntaxKind.PlusToken or SyntaxKind.MinusToken)
            {
                int value = LrMark();
                EatToken();
                if (_cur is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                LrReduce(value);
            }
            else
            {
                ParsePrimaryOnly();
            }
        }

        if (_cur is SyntaxKind.RowKeyword or SyntaxKind.RowsKeyword)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        if (_cur == SyntaxKind.OnlyKeyword)
        {
            EatToken();
        }
        else if (_cur == SyntaxKind.WithKeyword)
        {
            limit.WithTiesToken = EatToken();
            Expect(SyntaxKind.TiesKeyword);
        }
        else
        {
            SyntaxError();
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: offset_clause. <c>OFFSET a_expr</c>, or <c>OFFSET value ROW|ROWS</c> where the value is a c_expr or
    /// a signed number and nothing more (DP-11-11). Returns the OFFSET token.
    /// </summary>
    private int ParseOffsetClause()
    {
        int m = LrMark();
        int keyword = EatToken();
        Operand value = ParseExpr(0, ExprFlags.None);
        if (_cur is SyntaxKind.RowKeyword or SyntaxKind.RowsKeyword)
        {
            if (value.Kind != OperandKind.Other)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(m);
        return keyword;
    }

    /// <summary>
    /// gram.y: for_locking_clause, for_locking_items, for_locking_item, for_locking_strength, locked_rels_list,
    /// opt_nowait_or_skip (DP-11-13). Returns whether an item says SKIP LOCKED.
    /// </summary>
    private bool ParseForLockingClause()
    {
        int m = LrMark();
        if (Peek() == SyntaxKind.ReadKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.OnlyKeyword);
            LrReduce(m);
            return false;
        }

        bool skipLocked = false;
        do
        {
            int item = LrMark();
            EatToken();
            switch (_cur)
            {
                case SyntaxKind.UpdateKeyword:
                case SyntaxKind.ShareKeyword:
                    EatToken();
                    break;
                case SyntaxKind.NoKeyword:
                    EatToken();
                    Expect(SyntaxKind.KeyKeyword);
                    Expect(SyntaxKind.UpdateKeyword);
                    break;
                case SyntaxKind.KeyKeyword:
                    EatToken();
                    Expect(SyntaxKind.ShareKeyword);
                    break;
                default:
                    SyntaxError();
                    break;
            }

            LrReduce(item);     // for_locking_strength
            int rels = LrMark();
            if (_cur == SyntaxKind.OfKeyword)
            {
                EatToken();
                ParseQualifiedNameList();
            }

            LrReduce(rels);     // locked_rels_list, also when empty
            int wait = LrMark();
            if (_cur == SyntaxKind.NowaitKeyword)
            {
                EatToken();
            }
            else if (_cur == SyntaxKind.SkipKeyword)
            {
                EatToken();
                Expect(SyntaxKind.LockedKeyword);
                skipLocked = true;
            }

            LrReduce(wait);     // opt_nowait_or_skip
            LrReduce(item);
            LrReduce(m);
        }
        while (_cur == SyntaxKind.ForKeyword);

        return skipLocked;
    }

    /// <summary>gram.y: qualified_name_list.</summary>
    private void ParseQualifiedNameList()
    {
        int m = LrMark();
        ParseQualifiedName();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseQualifiedName();
            LrReduce(m);
        }
    }

    /// <summary>
    /// gram.y: qualified_name. A name with the full syntax of indirection, which is then checked: only names, and
    /// at most three of them (DP-14-39, CHK-14-11, CHK-14-12). Bison reduces it on any token, so the checks come
    /// before a syntax error at the token after the name.
    /// </summary>
    private void ParseQualifiedName()
    {
        int m = LrMark();
        int first = _pos;
        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return;
        }

        EatToken();
        if (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            int list = LrMark();
            bool onlyNames = true;
            int names = 1;
            string text = NameOf(first);
            do
            {
                if (ParseIndirectionEl() == IndirectionKind.Name)
                {
                    names++;
                    text = string.Concat(text, ".", NameOf(_last));
                }
                else
                {
                    onlyNames = false;
                }

                LrReduce(list);
            }
            while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);

            if (!onlyNames)
            {
                // check_qualified_name: parser_yyerror("syntax error"), which reads like bison's own.
                SyntaxError();
            }
            else if (names > 3)
            {
                Report(ParseErrorCode.ImproperQualifiedName, _pos, _tokens[first].Start, -1, text);
            }
        }

        LrReduce(m);
    }

    /// <summary>The value of a name token: what the lexer made of an identifier, or the keyword in lower case.</summary>
    private string NameOf(int token) => _lexed.FilteredValueOf(token) ?? SyntaxFacts.GetKeywordText(_tokens[token].Kind) ?? "";

    /// <summary>gram.y: group_clause (after GROUP BY), group_by_list.</summary>
    private void ParseGroupByList()
    {
        int m = LrMark();
        ParseGroupByItem();
        LrReduce(m);
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseGroupByItem();
            LrReduce(m);
        }
    }

    /// <summary>
    /// gram.y: group_by_item, empty_grouping_set, rollup_clause, cube_clause, grouping_sets_clause. At the start of
    /// an item, <c>()</c>, <c>CUBE (</c>, <c>ROLLUP (</c> and <c>GROUPING SETS</c> are the grouping forms; anything
    /// else is an expression (DP-11-12).
    /// </summary>
    private void ParseGroupByItem()
    {
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        SyntaxKind next = Peek();
        if (_cur == SyntaxKind.OpenParenToken && next == SyntaxKind.CloseParenToken)
        {
            EatToken();
            EatToken();
            LrReduce(m);
        }
        else if (_cur is SyntaxKind.CubeKeyword or SyntaxKind.RollupKeyword && next == SyntaxKind.OpenParenToken)
        {
            EatToken();
            EatToken();
            ParseExprList();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
        }
        else if (_cur == SyntaxKind.GroupingKeyword && next == SyntaxKind.SetsKeyword)
        {
            EatToken();
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            ParseGroupByList();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
        }
        else
        {
            ParseExpr(0, ExprFlags.None);
        }

        LeaveRecursion();
    }

    /// <summary>gram.y: window_clause (after WINDOW), window_definition_list, window_definition.</summary>
    private void ParseWindowDefinitionList()
    {
        int m = LrMark();
        while (true)
        {
            int definition = LrMark();
            if (ParserKinds.IsColId(_cur))
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            Expect(SyntaxKind.AsKeyword);
            if (_cur == SyntaxKind.OpenParenToken)
            {
                ParseWindowSpecification();
            }
            else
            {
                SyntaxError();
            }

            LrReduce(definition);
            LrReduce(m);
            if (_cur != SyntaxKind.CommaToken)
            {
                return;
            }

            EatToken();
        }
    }

    /// <summary>
    /// gram.y: window_specification, opt_existing_window_name, opt_partition_clause, opt_frame_clause,
    /// opt_window_exclusion_clause. From its <c>(</c>. PARTITION, RANGE, ROWS and GROUPS are never the name of an
    /// existing window here (DP-14-07).
    /// </summary>
    private void ParseWindowSpecification()
    {
        int m = LrMark();
        EatToken();
        int q = LrMark();
        if (ParserKinds.IsColId(_cur)
            && _cur is not (SyntaxKind.PartitionKeyword or SyntaxKind.RangeKeyword or SyntaxKind.RowsKeyword or SyntaxKind.GroupsKeyword))
        {
            EatToken();
        }

        LrReduce(q);            // opt_existing_window_name, also when empty
        q = LrMark();
        if (_cur == SyntaxKind.PartitionKeyword)
        {
            EatToken();
            Expect(SyntaxKind.ByKeyword);
            ParseExprList();
        }

        LrReduce(q);            // opt_partition_clause
        q = LrMark();
        if (_cur == SyntaxKind.OrderKeyword)
        {
            ParseSortClause();
        }

        LrReduce(q);            // opt_sort_clause
        q = LrMark();
        if (_cur is SyntaxKind.RangeKeyword or SyntaxKind.RowsKeyword or SyntaxKind.GroupsKeyword)
        {
            EatToken();
            ParseFrameExtent();
            int exclusion = LrMark();
            if (_cur == SyntaxKind.ExcludeKeyword)
            {
                EatToken();
                switch (_cur)
                {
                    case SyntaxKind.CurrentKeyword:
                        EatToken();
                        Expect(SyntaxKind.RowKeyword);
                        break;
                    case SyntaxKind.GroupKeyword:
                    case SyntaxKind.TiesKeyword:
                        EatToken();
                        break;
                    case SyntaxKind.NoKeyword:
                        EatToken();
                        Expect(SyntaxKind.OthersKeyword);
                        break;
                    default:
                        SyntaxError();
                        break;
                }
            }

            LrReduce(exclusion);
        }

        LrReduce(q);            // opt_frame_clause
        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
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
    /// gram.y: frame_extent. One bound, or BETWEEN two bounds; then the checks of the action, which bison runs
    /// before it reads on (DP-14-08, CHK-14-01 to CHK-14-06).
    /// </summary>
    private void ParseFrameExtent()
    {
        int m = LrMark();
        bool between = false;
        if (_cur == SyntaxKind.BetweenKeyword)
        {
            // BETWEEN is also a column name: the token after it decides, as bison's precedences do.
            SyntaxKind next = Peek();
            if (next is SyntaxKind.BetweenKeyword or SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.SimilarKeyword or ParserKinds.NotLa)
            {
                EatToken();
                SyntaxError();
                return;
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
            FrameBound bound = ParseFrameBound();
            if (bound == FrameBound.UnboundedFollowing)
            {
                Check(ParseErrorCode.FrameStartUnboundedFollowing, Trigger.LastShifted, only);
            }
            else if (bound == FrameBound.OffsetFollowing)
            {
                Check(ParseErrorCode.FrameFollowingEndsWithCurrentRow, Trigger.LastShifted, only);
            }

            return;
        }

        EatToken();
        int startToken = _pos;
        FrameBound start = ParseFrameBound();
        Expect(SyntaxKind.AndKeyword);
        int endToken = _pos;
        FrameBound end = ParseFrameBound();
        if (start == FrameBound.UnboundedFollowing)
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
    }

    /// <summary>
    /// gram.y: frame_bound. UNBOUNDED and CURRENT are the keywords only before PRECEDING, FOLLOWING and ROW;
    /// otherwise they are columns of an offset expression (DP-14-09).
    /// </summary>
    private FrameBound ParseFrameBound()
    {
        int m = LrMark();
        FrameBound bound;
        SyntaxKind next = Peek();
        if (_cur == SyntaxKind.UnboundedKeyword && next is SyntaxKind.PrecedingKeyword or SyntaxKind.FollowingKeyword)
        {
            EatToken();
            bound = _cur == SyntaxKind.PrecedingKeyword ? FrameBound.UnboundedPreceding : FrameBound.UnboundedFollowing;
            EatToken();
        }
        else if (_cur == SyntaxKind.CurrentKeyword && next == SyntaxKind.RowKeyword)
        {
            EatToken();
            EatToken();
            bound = FrameBound.CurrentRow;
        }
        else
        {
            ParseExpr(0, ExprFlags.None);
            bound = _cur == SyntaxKind.PrecedingKeyword ? FrameBound.OffsetPreceding : FrameBound.OffsetFollowing;
            if (_cur is SyntaxKind.PrecedingKeyword or SyntaxKind.FollowingKeyword)
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(m);
        return bound;
    }
}
