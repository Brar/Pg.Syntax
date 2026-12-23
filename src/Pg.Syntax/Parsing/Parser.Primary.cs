using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Primaries: gram.y's c_expr, and the single pass over parentheses that decides between a select, an expression,
/// a row and a list (docs/grammar-spec/chunk-13.md, DP-13-14 to DP-13-18; chunk-14.md, DP-14-10 to DP-14-25).
/// </content>
internal sealed partial class Parser
{
    /// <summary>What a pair of parentheses may hold, by what stands before it.</summary>
    private enum ParenMode : byte
    {
        /// <summary>At a primary: a select, an expression (with indirection after it) or a row.</summary>
        Primary,

        /// <summary>After IN: a select or a list of expressions.</summary>
        InList,

        /// <summary>After ANY, SOME or ALL: a select or one expression.</summary>
        QuantArg,
    }

    private enum ParenKind : byte
    {
        /// <summary>A select_with_parens, closed.</summary>
        Subquery,

        /// <summary>An expression in parentheses. At a primary it is closed as c_expr, with its indirection.</summary>
        Expression,

        /// <summary>An implicit_row, closed.</summary>
        Row,

        /// <summary>The parentheses and the expr_list of IN.</summary>
        List,
    }

    private enum IndirectionKind : byte
    {
        Name,
        Star,
        Subscript,
    }

    /// <summary>The keywords that begin a special function form when <c>(</c> follows them (DP-13-15).</summary>
    private static readonly KindSet s_functionForms = new(
        SyntaxKind.ExtractKeyword, SyntaxKind.NormalizeKeyword, SyntaxKind.OverlayKeyword, SyntaxKind.PositionKeyword,
        SyntaxKind.SubstringKeyword, SyntaxKind.TreatKeyword, SyntaxKind.TrimKeyword, SyntaxKind.NullifKeyword, SyntaxKind.CoalesceKeyword,
        SyntaxKind.GreatestKeyword, SyntaxKind.LeastKeyword, SyntaxKind.XmlconcatKeyword, SyntaxKind.XmlelementKeyword,
        SyntaxKind.XmlexistsKeyword, SyntaxKind.XmlforestKeyword, SyntaxKind.XmlparseKeyword, SyntaxKind.XmlpiKeyword,
        SyntaxKind.XmlrootKeyword, SyntaxKind.XmlserializeKeyword, SyntaxKind.JsonObjectKeyword, SyntaxKind.JsonArrayKeyword,
        SyntaxKind.JsonScalarKeyword, SyntaxKind.JsonSerializeKeyword, SyntaxKind.MergeActionKeyword, SyntaxKind.JsonQueryKeyword,
        SyntaxKind.JsonExistsKeyword, SyntaxKind.JsonValueKeyword, SyntaxKind.JsonObjectaggKeyword, SyntaxKind.JsonArrayaggKeyword,
        SyntaxKind.JsonKeyword);

    /// <summary>
    /// Whether a type keyword and the token after it begin a typed literal (AexprConst: ConstTypename Sconst and the
    /// ConstInterval forms). Without such a continuation the keyword is a column name (DP-13-31).
    /// </summary>
    private static bool BeginsTypedLiteral(SyntaxKind kind, SyntaxKind next) => kind switch
    {
        SyntaxKind.IntKeyword or SyntaxKind.IntegerKeyword or SyntaxKind.SmallintKeyword or SyntaxKind.BigintKeyword or SyntaxKind.RealKeyword
            or SyntaxKind.BooleanKeyword or SyntaxKind.JsonKeyword => next == SyntaxKind.StringLiteralToken,
        SyntaxKind.FloatKeyword or SyntaxKind.DecimalKeyword or SyntaxKind.DecKeyword or SyntaxKind.NumericKeyword or SyntaxKind.VarcharKeyword
            or SyntaxKind.IntervalKeyword => next is SyntaxKind.StringLiteralToken or SyntaxKind.OpenParenToken,
        SyntaxKind.BitKeyword or SyntaxKind.CharacterKeyword or SyntaxKind.CharKeyword or SyntaxKind.NcharKeyword =>
            next is SyntaxKind.StringLiteralToken or SyntaxKind.OpenParenToken or SyntaxKind.VaryingKeyword,
        SyntaxKind.NationalKeyword => next is SyntaxKind.CharacterKeyword or SyntaxKind.CharKeyword,
        SyntaxKind.TimeKeyword or SyntaxKind.TimestampKeyword =>
            next is SyntaxKind.StringLiteralToken or SyntaxKind.OpenParenToken or ParserKinds.WithLa or ParserKinds.WithoutLa,
        SyntaxKind.DoubleKeyword => next == SyntaxKind.PrecisionKeyword,
        _ => false,
    };

    /// <summary>gram.y: c_expr, AexprConst, columnref, func_expr, explicit_row. A primary that begins at <paramref name="m"/>.</summary>
    private Operand ParseCExpr(int m)
    {
        int first = _pos;
        SyntaxKind kind = _cur;
        switch (kind)
        {
            case SyntaxKind.StringLiteralToken:
                EatToken();
                return new Operand(OperandKind.StringConstant, 0, first, _tokens[first].Start);

            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
            case SyntaxKind.BitStringLiteralToken:
            case SyntaxKind.HexStringLiteralToken:
            case SyntaxKind.TrueKeyword:
            case SyntaxKind.FalseKeyword:
            case SyntaxKind.NullKeyword:
                EatToken();
                return Primary(first);

            case SyntaxKind.ParameterToken:
                // PARAM opt_indirection: the empty list is pushed before the next token is read.
                EatToken();
                bool subscripted = ParseOptIndirection(LrMark(), Trigger.LastShifted);
                LrReduce(m);
                return subscripted ? Unlocated(first) : Primary(first);

            case SyntaxKind.OpenParenToken:
                return ParseParen(ParenMode.Primary, out Operand content) == ParenKind.Subquery
                    ? FinishSubqueryPrimary(m) ? Unlocated(first) : Primary(first)
                    : content;

            case SyntaxKind.CaseKeyword:
                ParseCase(m);
                return Primary(first);

            case SyntaxKind.ArrayKeyword:
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    ParseSelectOperand();
                }
                else if (_cur == SyntaxKind.OpenBracketToken)
                {
                    ParseArrayExpr();
                }
                else
                {
                    SyntaxError();
                }

                LrReduce(m);
                return Primary(first);
        }

        switch (TryParseKeywordFunction(m))
        {
            case KeywordFunction.Parsed:
                return Primary(first);
            case KeywordFunction.ParsedUnlocated:
                return Unlocated(first);
            case KeywordFunction.Unsupported:
                return default;
        }

        if (ParserKinds.IsColId(kind))
        {
            bool columnNameKeyword = ParserKinds.IsColumnNameKeyword(kind);
            if (columnNameKeyword || kind == SyntaxKind.DoubleKeyword)
            {
                SyntaxKind next = Peek();
                if (next == SyntaxKind.OpenParenToken)
                {
                    switch (kind)
                    {
                        case SyntaxKind.RowKeyword:
                            {
                                EatToken();
                                (int rowCount, int rowLocation) = ParseExplicitRowTail();
                                LrReduce(m);
                                return new Operand(OperandKind.Row, rowCount, first, _tokens[first].Start, rowLocation);
                            }

                        case SyntaxKind.ExistsKeyword:
                            EatToken();
                            ParseSelectOperand();
                            LrReduce(m);
                            return Primary(first);

                        case SyntaxKind.GroupingKeyword:
                            EatToken();
                            EatToken();
                            ParseExprList();
                            Expect(SyntaxKind.CloseParenToken);
                            LrReduce(m);
                            return Primary(first);
                    }
                }

                if (BeginsTypedLiteral(kind, next))
                {
                    ParseTypedLiteral(m);
                    return Primary(first);
                }
            }

            return ParseNamePrimary(m, isColId: true, columnNameKeyword) ? Primary(first) : Unlocated(first);
        }

        if (ParserKinds.IsTypeFunctionName(kind))
        {
            return ParseNamePrimary(m, isColId: false, columnNameKeyword: false) ? Primary(first) : Unlocated(first);
        }

        SyntaxError();
        return default;
    }

    private enum KeywordFunction : byte
    {
        /// <summary>The current token begins no special function form; nothing is shifted.</summary>
        None,

        /// <summary>A form was parsed and is closed.</summary>
        Parsed,

        /// <summary>A form was parsed whose node has no location in PostgreSQL (JsonScalarExpr).</summary>
        ParsedUnlocated,

        /// <summary>A form the spike does not implement; the parse has stopped.</summary>
        Unsupported,
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr. The function forms that begin with their own keyword: the SQL value
    /// functions, CAST, COLLATION FOR, and the keywords of <see cref="s_functionForms"/> before <c>(</c>
    /// (DP-13-15, DP-13-20). Closed at <paramref name="m"/> + 1.
    /// </summary>
    /// <param name="windowless">
    /// Whether this is a func_expr_windowless: then FILTER and OVER do not follow a JSON aggregate.
    /// </param>
    private KeywordFunction TryParseKeywordFunction(int m, bool windowless = false)
    {
        SyntaxKind kind = _cur;
        switch (kind)
        {
            case SyntaxKind.CurrentCatalogKeyword:
            case SyntaxKind.CurrentDateKeyword:
            case SyntaxKind.CurrentRoleKeyword:
            case SyntaxKind.CurrentUserKeyword:
            case SyntaxKind.SessionUserKeyword:
            case SyntaxKind.SystemUserKeyword:
            case SyntaxKind.UserKeyword:
                // The SQL value functions that take nothing.
                EatToken();
                return KeywordFunction.Parsed;

            case SyntaxKind.CurrentTimeKeyword:
            case SyntaxKind.CurrentTimestampKeyword:
            case SyntaxKind.LocaltimeKeyword:
            case SyntaxKind.LocaltimestampKeyword:
                // ... and those with an optional precision: '(' is always taken.
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    EatToken();
                    Expect(SyntaxKind.IntegerLiteralToken);
                    Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                }

                return KeywordFunction.Parsed;

            case SyntaxKind.CastKeyword:
                // CAST '(' a_expr AS Typename ')'
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.AsKeyword);
                ParseTypename();
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                return KeywordFunction.Parsed;

            case SyntaxKind.CollationKeyword when Peek() == SyntaxKind.ForKeyword:
                // COLLATION FOR '(' a_expr ')'
                EatToken();
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                return KeywordFunction.Parsed;

            // CURRENT_SCHEMA is a name only before what a function or type name needs; otherwise it is the SQL
            // value function.
            case SyntaxKind.CurrentSchemaKeyword
                when Peek() is not (SyntaxKind.OpenParenToken or SyntaxKind.StringLiteralToken or SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken):
                EatToken();
                return KeywordFunction.Parsed;
        }

        if (!s_functionForms.Contains(kind) || Peek() != SyntaxKind.OpenParenToken)
        {
            return KeywordFunction.None;
        }

        if (!TryParseFunctionForm(m, kind))
        {
            Unsupported("a special function form");
            return KeywordFunction.Unsupported;
        }

        if (kind is SyntaxKind.JsonObjectaggKeyword or SyntaxKind.JsonArrayaggKeyword && !windowless)
        {
            // func_expr: json_aggregate_func filter_clause over_clause
            ParseOptFilterClause();
            ParseOptOverClause();
            LrReduce(m);
        }

        // PostgreSQL's exprLocation knows the JSON constructors and aggregates, but not these nodes.
        return kind is SyntaxKind.JsonKeyword or SyntaxKind.JsonScalarKeyword or SyntaxKind.JsonSerializeKeyword or SyntaxKind.JsonQueryKeyword
            or SyntaxKind.JsonExistsKeyword or SyntaxKind.JsonValueKeyword
            ? KeywordFunction.ParsedUnlocated
            : KeywordFunction.Parsed;
    }

    /// <summary>
    /// The tokens before which bison takes a name that stands alone for a type_function_name, everywhere where it
    /// could be that or a ColId: also where such a name cannot be followed by the token.
    /// </summary>
    private static bool NeedsFunctionName(SyntaxKind next) =>
        next is SyntaxKind.OpenParenToken or SyntaxKind.StringLiteralToken or SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken;

    /// <summary>
    /// gram.y: columnref, func_name, func_application, func_expr, AexprConst (func_name Sconst). A name, its
    /// indirection, and then what the next token makes of it: a call, a typed literal or a column (DP-13-16).
    /// Returns whether PostgreSQL knows a location for it.
    /// </summary>
    private bool ParseNamePrimary(int m, bool isColId, bool columnNameKeyword)
    {
        EatToken();
        bool hasIndirection = false;
        bool improperStar = false;
        bool onlyNames = true;
        bool subscripted = false;
        if (isColId && _cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            // indirection: indirection_el | indirection indirection_el
            hasIndirection = true;
            int list = LrMark();
            bool afterStar = false;
            do
            {
                IndirectionKind element = ParseIndirectionEl();
                LrReduce(list);
                improperStar |= afterStar;
                afterStar |= element == IndirectionKind.Star;
                onlyNames &= element == IndirectionKind.Name;
                subscripted |= element == IndirectionKind.Subscript;
            }
            while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);
        }

        if (_cur == SyntaxKind.OpenParenToken)
        {
            if (!onlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return true;
            }

            if (columnNameKeyword && !hasIndirection)
            {
                // No function name: bison takes it for a column, which '(' cannot follow.
                LrReduce(m);
                return true;
            }

            LrReduce(m);        // func_name
            ParseFunctionArguments(m);
            return true;
        }

        if (_cur == SyntaxKind.StringLiteralToken)
        {
            if (!onlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return true;
            }

            if (columnNameKeyword && !hasIndirection)
            {
                LrReduce(m);
                return true;
            }

            // AexprConst: func_name Sconst
            LrReduce(m);
            EatToken();
            LrReduce(m);
            return true;
        }

        if (!isColId || (!columnNameKeyword && !hasIndirection && NeedsFunctionName(_cur)))
        {
            // A type-or-function-name keyword is a function or type name only. Before := and => any name is one
            // to bison, though only an argument's name can be followed by them.
            SyntaxError();
            return true;
        }

        // columnref (makeColumnRef): "*" must be the last element.
        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }

        LrReduce(m);

        // makeColumnRef: with a subscript the column is inside an A_Indirection, which has no location.
        return !subscripted;
    }

    /// <summary>
    /// gram.y: func_application (from its <c>(</c>), func_arg_list, func_expr, within_group_clause, filter_clause,
    /// null_treatment, over_clause, AexprConst (func_name '(' func_arg_list opt_sort_clause ')' Sconst). The name is
    /// closed at <paramref name="m"/> + 1 (DP-13-18, DP-13-19).
    /// </summary>
    /// <param name="decorations">
    /// Whether what follows the arguments in an expression may follow here: the string of a typed literal, or
    /// WITHIN GROUP, FILTER, the null treatment and OVER. Not after CALL.
    /// </param>
    private void ParseFunctionArguments(int m, bool decorations = true)
    {
        EatToken();
        bool plainList = false;     // func_name '(' func_arg_list opt_sort_clause ')': what a type with modifiers looks like too
        bool distinct = false;
        bool variadic = false;
        int firstNamed = -1;
        int orderBy = -1;
        if (_cur == SyntaxKind.CloseParenToken)
        {
            EatToken();
        }
        else if (_cur == SyntaxKind.AsteriskToken)
        {
            EatToken();
            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            if (_cur == SyntaxKind.VariadicKeyword)
            {
                EatToken();
                ParseFuncArgExpr();
                variadic = true;
            }
            else
            {
                bool quantified = _cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword;
                distinct = _cur == SyntaxKind.DistinctKeyword;
                if (quantified)
                {
                    EatToken();
                }

                plainList = !quantified;
                int list = LrMark();
                firstNamed = ParseFuncArgExpr();
                LrReduce(list);
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    if (_cur == SyntaxKind.VariadicKeyword && !quantified)
                    {
                        // func_arg_list ',' VARIADIC func_arg_expr: the last argument.
                        EatToken();
                        ParseFuncArgExpr();
                        plainList = false;
                        variadic = true;
                        break;
                    }

                    int named = ParseFuncArgExpr();
                    if (firstNamed < 0)
                    {
                        firstNamed = named;
                    }

                    LrReduce(list);
                }
            }

            int sort = LrMark();
            if (_cur == SyntaxKind.OrderKeyword)
            {
                orderBy = _pos;
                ParseSortClause();
            }

            LrReduce(sort);     // opt_sort_clause, also when empty
            Expect(SyntaxKind.CloseParenToken);
        }

        if (!decorations)
        {
            LrReduce(m);        // func_application
            return;
        }

        if (plainList && _cur == SyntaxKind.StringLiteralToken)
        {
            // AexprConst: func_name '(' func_arg_list opt_sort_clause ')' Sconst. The arguments are type modifiers
            // (CHK-14-08, CHK-14-09). Bison reduces without reading on.
            EatToken();
            if (firstNamed >= 0)
            {
                Check(ParseErrorCode.TypeModifierParameterName, Trigger.LastShifted, firstNamed);
            }
            else if (orderBy >= 0)
            {
                Check(ParseErrorCode.TypeModifierOrderBy, Trigger.LastShifted, orderBy);
            }

            LrReduce(m);
            return;
        }

        LrReduce(m);            // func_application

        // func_expr: within_group_clause filter_clause null_treatment over_clause, in this order, each possibly
        // empty (DP-13-19).
        int within = -1;
        int q = LrMark();
        if (_cur == SyntaxKind.WithinKeyword)
        {
            within = EatToken();
            Expect(SyntaxKind.GroupKeyword);
            Expect(SyntaxKind.OpenParenToken);
            if (_cur == SyntaxKind.OrderKeyword)
            {
                ParseSortClause();
            }
            else
            {
                SyntaxError();
            }

            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);
        ParseOptFilterClause();
        q = LrMark();
        if (_cur is SyntaxKind.IgnoreKeyword or SyntaxKind.RespectKeyword)
        {
            EatToken();
            Expect(SyntaxKind.NullsKeyword);
        }

        LrReduce(q);
        bool over = ParseOptOverClause();

        // CHK-13-07 to CHK-13-09, at WITHIN. After OVER bison reduces without reading on; without it, it has read
        // the next token to see that no OVER comes.
        if (within >= 0)
        {
            Trigger trigger = over ? Trigger.LastShifted : Trigger.Lookahead;
            if (orderBy >= 0)
            {
                Check(ParseErrorCode.WithinGroupMultipleOrderBy, trigger, within);
            }
            else if (distinct)
            {
                Check(ParseErrorCode.WithinGroupDistinct, trigger, within);
            }
            else if (variadic)
            {
                Check(ParseErrorCode.WithinGroupVariadic, trigger, within);
            }
        }

        LrReduce(m);
    }

    /// <summary>gram.y: filter_clause. <c>FILTER (WHERE condition)</c>, or nothing.</summary>
    private void ParseOptFilterClause()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.FilterKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            Expect(SyntaxKind.WhereKeyword);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: over_clause. <c>OVER name</c>, <c>OVER (specification)</c>, or nothing (DP-14-06). Returns whether
    /// it is there: then bison completes the call without reading on.
    /// </summary>
    private bool ParseOptOverClause()
    {
        int m = LrMark();
        bool over = _cur == SyntaxKind.OverKeyword;
        if (over)
        {
            EatToken();
            if (ParserKinds.IsColId(_cur))
            {
                EatToken();
            }
            else if (_cur == SyntaxKind.OpenParenToken)
            {
                ParseWindowSpecification();
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(m);
        return over;
    }

    /// <summary>
    /// gram.y: func_arg_expr, param_name. An argument, named if <c>:=</c> or <c>=></c> follows a name. Returns the
    /// token of the name, or -1.
    /// </summary>
    private int ParseFuncArgExpr()
    {
        int m = LrMark();
        if (ParserKinds.IsTypeFunctionName(_cur) && Peek() is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken)
        {
            int name = EatToken();
            EatToken();
            ParseExpr(0, ExprFlags.None);
            LrReduce(m);
            return name;
        }

        ParseExpr(0, ExprFlags.None);
        return -1;
    }

    /// <summary>
    /// The one pass over a parenthesized group (plan: "Parentheses"; DP-13-14, DP-13-08, DP-13-03). A select takes
    /// as many parentheses as it can: what a group is is decided at the first token that is not <c>(</c> and after
    /// each inner <c>)</c>.
    /// </summary>
    /// <param name="content">
    /// For an expression at a primary and for a row: the c_expr it is. For a list: the number of its expressions.
    /// For a select, <see cref="_parenSelect"/> says what it has.
    /// </param>
    private ParenKind ParseParen(ParenMode mode, out Operand content)
    {
        content = default;
        if (!EnterRecursion())
        {
            return ParenKind.Expression;
        }

        int m = LrMark();
        int open = EatToken();
        int im = LrMark();
        ParenKind result;
        Operand first;
        if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            SelectInfo select = ParseSelectStmt();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
            _parenSelect = select;
            LeaveRecursion();
            return ParenKind.Subquery;
        }

        if (_cur == SyntaxKind.OpenParenToken)
        {
            int innerFirst = _pos;
            ParenKind inner = ParseParen(ParenMode.Primary, out Operand seed);
            if (inner == ParenKind.Subquery)
            {
                if (_cur == SyntaxKind.CloseParenToken)
                {
                    // select_with_parens: '(' select_with_parens ')'
                    EatToken();
                    LrReduce(m);
                    LeaveRecursion();
                    return ParenKind.Subquery;
                }

                if (ContinuesSelect(_cur))
                {
                    // The inner select is the first select_clause of a larger select.
                    SelectInfo select = ContinueSelect(im, im, _parenSelect, -1);
                    Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                    _parenSelect = select;
                    LeaveRecursion();
                    return ParenKind.Subquery;
                }

                seed = FinishSubqueryPrimary(im) ? Unlocated(innerFirst) : Primary(innerFirst);
            }

            // The inner group is the first primary of an expression.
            if (seed.Kind == OperandKind.Row && _cur == SyntaxKind.OverlapsKeyword)
            {
                seed = ParseOverlaps(im, seed);
            }

            first = ParseOperators(im, seed, 0, ExprFlags.None);
        }
        else
        {
            first = ParseExpr(0, ExprFlags.None);
        }

        int count = 1;
        int elements = first.Location;
        switch (mode)
        {
            case ParenMode.Primary when _cur == SyntaxKind.CommaToken:
                // implicit_row: '(' expr_list ',' a_expr ')'. The last expression stays out of the list.
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    Operand next = ParseExpr(0, ExprFlags.None);
                    count++;
                    if (elements < 0)
                    {
                        elements = next.Location;
                    }

                    if (_cur == SyntaxKind.CommaToken)
                    {
                        LrReduce(im);
                    }
                }

                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                content = new Operand(OperandKind.Row, count, open, _tokens[open].Start, elements);
                result = ParenKind.Row;
                break;

            case ParenMode.Primary:
                // c_expr: '(' a_expr ')' opt_indirection. The empty list is pushed before the next token is read.
                Expect(SyntaxKind.CloseParenToken);
                bool subscripted = ParseOptIndirection(LrMark(), Trigger.LastShifted);
                LrReduce(m);

                // The parentheses leave no node: the location is the expression's, unless indirection wraps it.
                content = new Operand(
                    first.Kind == OperandKind.StringConstant && !subscripted ? OperandKind.StringConstant : OperandKind.Primary,
                    0, open, subscripted ? -1 : first.Location);
                result = ParenKind.Expression;
                break;

            case ParenMode.InList:
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    ParseExpr(0, ExprFlags.None);
                    LrReduce(im);
                    count++;
                }

                Expect(SyntaxKind.CloseParenToken);
                content = new Operand(OperandKind.Other, count, open, -1);
                result = ParenKind.List;
                break;

            default:
                Expect(SyntaxKind.CloseParenToken);
                result = ParenKind.Expression;
                break;
        }

        LeaveRecursion();
        return result;
    }

    /// <summary>
    /// gram.y: c_expr (select_with_parens, select_with_parens indirection). The select is closed at
    /// <paramref name="m"/> + 1 (DP-13-17, CHK-13-06). Returns whether it has indirection.
    /// </summary>
    private bool FinishSubqueryPrimary(int m)
    {
        if (_cur is not (SyntaxKind.DotToken or SyntaxKind.OpenBracketToken))
        {
            return false;
        }

        int list = LrMark();
        bool afterStar = false;
        bool improperStar = false;
        do
        {
            IndirectionKind element = ParseIndirectionEl();
            LrReduce(list);
            improperStar |= afterStar;
            afterStar |= element == IndirectionKind.Star;
        }
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);

        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }

        LrReduce(m);
        return true;
    }

    /// <summary>
    /// gram.y: opt_indirection. The list begins empty at <paramref name="listMark"/> + 1; then check_indirection:
    /// <c>.*</c> must be the last element (CHK-13-04, CHK-13-05). Returns whether the list has an element.
    /// </summary>
    private bool ParseOptIndirection(int listMark, Trigger emptyTrigger)
    {
        LrReduce(listMark, emptyTrigger);
        bool any = false;
        bool afterStar = false;
        bool improperStar = false;
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            IndirectionKind element = ParseIndirectionEl();
            LrReduce(listMark);
            any = true;
            improperStar |= afterStar;
            afterStar |= element == IndirectionKind.Star;
        }

        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }

        return any;
    }

    /// <summary>gram.y: indirection_el, opt_slice_bound, attr_name.</summary>
    private IndirectionKind ParseIndirectionEl()
    {
        if (_cur == SyntaxKind.DotToken)
        {
            EatToken();
            if (_cur == SyntaxKind.AsteriskToken)
            {
                EatToken();
                return IndirectionKind.Star;
            }

            if (ParserKinds.IsColLabel(_cur))
            {
                EatToken();
            }
            else
            {
                SyntaxError();
            }

            return IndirectionKind.Name;
        }

        EatToken();             // '['
        if (_cur == SyntaxKind.CloseBracketToken)
        {
            LrReduce(LrMark());     // opt_slice_bound: EMPTY, although a colon must follow
            SyntaxError();
        }

        ParseOptSliceBound();
        if (_cur == SyntaxKind.ColonToken)
        {
            EatToken();
            ParseOptSliceBound();
        }

        Expect(SyntaxKind.CloseBracketToken);
        return IndirectionKind.Subscript;
    }

    private void ParseOptSliceBound()
    {
        int m = LrMark();
        if (IsAExprStart(_cur))
        {
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(m);
    }

    /// <summary>gram.y: explicit_row, after ROW. Returns what <see cref="ParseExprList"/> returns.</summary>
    private (int Count, int Location) ParseExplicitRowTail()
    {
        Expect(SyntaxKind.OpenParenToken);
        (int Count, int Location) list = (0, -1);
        if (_cur != SyntaxKind.CloseParenToken)
        {
            list = ParseExprList();
        }

        Expect(SyntaxKind.CloseParenToken);
        return list;
    }

    /// <summary>
    /// gram.y: expr_list. Returns the number of expressions, and the location of the first of them that has one
    /// (PostgreSQL's exprLocation of a list).
    /// </summary>
    private (int Count, int Location) ParseExprList()
    {
        int m = LrMark();
        int location = ParseExpr(0, ExprFlags.None).Location;
        LrReduce(m);
        int count = 1;
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            Operand next = ParseExpr(0, ExprFlags.None);
            if (location < 0)
            {
                location = next.Location;
            }

            LrReduce(m);
            count++;
        }

        return (count, location);
    }

    /// <summary>gram.y: array_expr, array_expr_list. From its <c>[</c>.</summary>
    private void ParseArrayExpr()
    {
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        EatToken();
        if (_cur == SyntaxKind.OpenBracketToken)
        {
            int list = LrMark();
            ParseArrayExpr();
            LrReduce(list);
            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                if (_cur == SyntaxKind.OpenBracketToken)
                {
                    ParseArrayExpr();
                }
                else
                {
                    SyntaxError();
                }

                LrReduce(list);
            }
        }
        else if (_cur != SyntaxKind.CloseBracketToken)
        {
            ParseExprList();
        }

        Expect(SyntaxKind.CloseBracketToken);
        LrReduce(m);
        LeaveRecursion();
    }

    /// <summary>gram.y: case_expr, case_arg, when_clause_list, when_clause, case_default (DP-14-22).</summary>
    private void ParseCase(int m)
    {
        EatToken();
        int q = LrMark();
        if (IsAExprStart(_cur))
        {
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(q);            // case_arg, also when empty
        int list = LrMark();
        if (_cur != SyntaxKind.WhenKeyword)
        {
            SyntaxError();
            return;
        }

        do
        {
            int when = LrMark();
            EatToken();
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.ThenKeyword);
            ParseExpr(0, ExprFlags.None);
            LrReduce(when);
            LrReduce(list);
        }
        while (_cur == SyntaxKind.WhenKeyword);

        q = LrMark();
        if (_cur == SyntaxKind.ElseKeyword)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
        }

        LrReduce(q);            // case_default, also when empty
        Expect(SyntaxKind.EndKeyword);
        LrReduce(m);
    }
}
