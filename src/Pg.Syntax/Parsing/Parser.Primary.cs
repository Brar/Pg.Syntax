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

        /// <summary>The parentheses and the expr_list of IN, or the parentheses and the one expression of ANY, SOME or ALL.</summary>
        List,
    }

    /// <summary>What <see cref="ParseParen"/> has just found after IN, ANY, SOME or ALL: the parentheses and the expressions.</summary>
    private readonly record struct ParenList(int Open, Separated<ExpressionSyntax> Values, int Close);

    private ParenList _parenList;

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
        ExpressionSyntax node;
        switch (kind)
        {
            case SyntaxKind.StringLiteralToken:
                return new Operand(new LiteralExpressionSyntax(_tree, Eat()), OperandKind.StringConstant, 0, first, _tokens[first].Start);

            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
            case SyntaxKind.BitStringLiteralToken:
            case SyntaxKind.HexStringLiteralToken:
            case SyntaxKind.TrueKeyword:
            case SyntaxKind.FalseKeyword:
            case SyntaxKind.NullKeyword:
                return Primary(new LiteralExpressionSyntax(_tree, Eat()), first);

            case SyntaxKind.ParameterToken:
                // PARAM opt_indirection: the empty list is pushed before the next token is read.
                node = new ParameterExpressionSyntax(_tree, Eat());
                IndirectionSyntax[] steps = ParseOptIndirection(LrMark(), Trigger.LastShifted);
                LrReduce(m);
                return steps.Length > 0 ? Unlocated(new IndirectionExpressionSyntax(_tree, node, steps), first) : Primary(node, first);

            case SyntaxKind.OpenParenToken:
                return ParseParen(ParenMode.Primary, out Operand content) == ParenKind.Subquery ? FinishSubqueryPrimary(m, first) : content;

            case SyntaxKind.CaseKeyword:
                return Primary(ParseCase(m), first);

            case SyntaxKind.ArrayKeyword:
                int array = Eat();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    node = new ArraySubqueryExpressionSyntax(_tree, array, ParseSelectWithParens());
                }
                else
                {
                    node = ParseArrayExpr(array);
                }

                LrReduce(m);
                return Primary(node, first);
        }

        switch (TryParseKeywordFunction(m, out ExpressionSyntax? function))
        {
            case KeywordFunction.Parsed:
                return Primary(function!, first);
            case KeywordFunction.ParsedUnlocated:
                return Unlocated(function!, first);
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
                                RowExpressionSyntax row = ParseExplicitRow(out int location);
                                LrReduce(m);
                                return new Operand(row, OperandKind.Row, row.Values.Count, first, _tokens[first].Start, location);
                            }

                        case SyntaxKind.ExistsKeyword:
                            node = new ExistsExpressionSyntax(_tree, Eat(), ParseSelectWithParens());
                            LrReduce(m);
                            return Primary(node, first);

                        case SyntaxKind.GroupingKeyword:
                            {
                                int grouping = Eat();
                                int open = Expect(SyntaxKind.OpenParenToken);
                                ExprList arguments = ParseExprList();
                                node = new GroupingExpressionSyntax(
                                    _tree, grouping, open, arguments.Nodes, arguments.Separators, Expect(SyntaxKind.CloseParenToken));
                                LrReduce(m);
                                return Primary(node, first);
                            }
                    }
                }

                if (BeginsTypedLiteral(kind, next))
                {
                    return Primary(ParseTypedLiteral(m), first);
                }
            }

            return ParseNamePrimary(m, isColId: true, columnNameKeyword);
        }

        if (ParserKinds.IsTypeFunctionName(kind))
        {
            return ParseNamePrimary(m, isColId: false, columnNameKeyword: false);
        }

        SyntaxError();
        return MissingOperand();
    }

    private enum KeywordFunction : byte
    {
        /// <summary>The current token begins no special function form; nothing is shifted.</summary>
        None,

        /// <summary>A form was parsed and is closed.</summary>
        Parsed,

        /// <summary>A form was parsed whose node has no location in PostgreSQL (JsonScalarExpr).</summary>
        ParsedUnlocated,
    }

    /// <summary>
    /// gram.y: func_expr_common_subexpr. The function forms that begin with their own keyword: the SQL value
    /// functions, CAST, COLLATION FOR, and the keywords of <see cref="s_functionForms"/> before <c>(</c>
    /// (DP-13-15, DP-13-20). Closed at <paramref name="m"/> + 1.
    /// </summary>
    /// <param name="windowless">
    /// Whether this is a func_expr_windowless: then FILTER and OVER do not follow a JSON aggregate.
    /// </param>
    private KeywordFunction TryParseKeywordFunction(int m, out ExpressionSyntax? node, bool windowless = false)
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
                node = new SqlValueFunctionExpressionSyntax(_tree, Eat(), null);
                return KeywordFunction.Parsed;

            case SyntaxKind.CurrentTimeKeyword:
            case SyntaxKind.CurrentTimestampKeyword:
            case SyntaxKind.LocaltimeKeyword:
            case SyntaxKind.LocaltimestampKeyword:
                // ... and those with an optional precision: '(' is always taken.
                int function = Eat();
                TypeModifiersSyntax? precision = ParseOptLength();
                if (precision is not null)
                {
                    LrReduce(m);
                }

                node = new SqlValueFunctionExpressionSyntax(_tree, function, precision);
                return KeywordFunction.Parsed;

            case SyntaxKind.CastKeyword:
                node = ParseCast();
                LrReduce(m);
                return KeywordFunction.Parsed;

            case SyntaxKind.CollationKeyword when Peek() == SyntaxKind.ForKeyword:
                // COLLATION FOR '(' a_expr ')'
                node = new CollationForExpressionSyntax(
                    _tree, Eat(), Expect(SyntaxKind.ForKeyword), Expect(SyntaxKind.OpenParenToken), ParseAExpr(), Expect(SyntaxKind.CloseParenToken));
                LrReduce(m);
                return KeywordFunction.Parsed;

            // CURRENT_SCHEMA is a name only before what a function or type name needs; otherwise it is the SQL
            // value function.
            case SyntaxKind.CurrentSchemaKeyword
                when Peek() is not (SyntaxKind.OpenParenToken or SyntaxKind.StringLiteralToken or SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken):
                node = new SqlValueFunctionExpressionSyntax(_tree, Eat(), null);
                return KeywordFunction.Parsed;
        }

        if (!s_functionForms.Contains(kind) || Peek() != SyntaxKind.OpenParenToken)
        {
            node = null;
            return KeywordFunction.None;
        }

        node = ParseFunctionForm(m, kind, windowless);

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
    /// </summary>
    private Operand ParseNamePrimary(int m, bool isColId, bool columnNameKeyword)
    {
        int first = _pos;
        int name = EatName();
        IndirectionSyntax[] indirection = [];
        bool improperStar = false;
        bool onlyNames = true;
        bool subscripted = false;
        if (isColId && _cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            // indirection: indirection_el | indirection indirection_el
            int list = LrMark();
            NodeListMark steps = BeginNodes();
            bool afterStar = false;
            do
            {
                IndirectionSyntax step = ParseIndirectionEl();
                LrReduce(list);
                Add(step);
                improperStar |= afterStar && !step.ContainsMissing;
                afterStar |= step is StarSelectionSyntax;
                onlyNames &= step is FieldSelectionSyntax;
                subscripted |= step is SubscriptSyntax or SliceSyntax;
            }
            while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);
            indirection = TakeNodes<IndirectionSyntax>(steps);
        }

        if (_cur is SyntaxKind.OpenParenToken or SyntaxKind.StringLiteralToken)
        {
            if (!onlyNames)
            {
                CheckNear(ParseErrorCode.SyntaxError, Trigger.Lookahead);       // check_func_name
                return Column();
            }

            if (columnNameKeyword && indirection.Length == 0)
            {
                // No function name: bison takes it for a column, which neither of the two can follow.
                LrReduce(m);
                return Column();
            }

            LrReduce(m);        // func_name
            if (_cur == SyntaxKind.OpenParenToken)
            {
                return Primary(ParseFunctionArguments(m, name, indirection, decorations: true), first);
            }

            // AexprConst: func_name Sconst
            var literal = new TypedLiteralExpressionSyntax(_tree, new GenericTypeNameSyntax(_tree, name, indirection, null), Eat(), null);
            LrReduce(m);
            return Primary(literal, first);
        }

        if (!isColId || (!columnNameKeyword && indirection.Length == 0 && NeedsFunctionName(_cur)))
        {
            // A type-or-function-name keyword is a function or type name only. Before := and => any name is one
            // to bison, though only an argument's name can be followed by them.
            SyntaxError();
            return Column();
        }

        // columnref (makeColumnRef): "*" must be the last element.
        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }

        LrReduce(m);

        // makeColumnRef: with a subscript the column is inside an A_Indirection, which has no location.
        return subscripted ? Unlocated(new ColumnReferenceSyntax(_tree, name, indirection), first) : Column();

        Operand Column() => Primary(ColumnOrMissing(name, indirection), first);
    }

    /// <summary>
    /// gram.y: func_application (from its <c>(</c>), func_expr, within_group_clause, null_treatment, AexprConst
    /// (func_name '(' func_arg_list opt_sort_clause ')' Sconst). The name is closed at <paramref name="m"/> + 1
    /// (DP-13-18, DP-13-19).
    /// </summary>
    /// <param name="name">The first part of the function's name, and the other parts.</param>
    /// <param name="decorations">
    /// Whether what follows the arguments in an expression may follow here: the string of a typed literal, or
    /// WITHIN GROUP, FILTER, the null treatment and OVER. Not after CALL.
    /// </param>
    private ExpressionSyntax ParseFunctionArguments(int m, int name, IndirectionSyntax[] indirection, bool decorations)
    {
        FunctionArgumentListSyntax arguments = ParseArgumentList(out ArgumentFacts facts);
        if (!decorations)
        {
            LrReduce(m);        // func_application
            return Call(arguments);
        }

        if (facts.IsPlainList && _cur == SyntaxKind.StringLiteralToken)
        {
            // AexprConst: func_name '(' func_arg_list opt_sort_clause ')' Sconst. Bison reduces without reading on.
            ExpressionSyntax literal = FinishTypedLiteral(name, indirection, arguments, facts);
            LrReduce(m);
            return literal;
        }

        LrReduce(m);            // func_application

        // func_expr: within_group_clause filter_clause null_treatment over_clause, in this order, each possibly
        // empty (DP-13-19).
        int within = -1;
        WithinGroupClauseSyntax? withinGroup = null;
        int q = LrMark();
        if (_cur == SyntaxKind.WithinKeyword)
        {
            within = _pos;
            withinGroup = new WithinGroupClauseSyntax(
                _tree, Eat(), Expect(SyntaxKind.GroupKeyword), Expect(SyntaxKind.OpenParenToken), ExpectSortClause(), Expect(SyntaxKind.CloseParenToken));
        }

        LrReduce(q);
        FilterClauseSyntax? filter = ParseOptFilterClause();
        NullTreatmentClauseSyntax? nulls = null;
        q = LrMark();
        if (_cur is SyntaxKind.IgnoreKeyword or SyntaxKind.RespectKeyword)
        {
            nulls = new NullTreatmentClauseSyntax(_tree, Eat(), Expect(SyntaxKind.NullsKeyword));
        }

        LrReduce(q);
        OverClauseSyntax? over = ParseOptOverClause();

        // CHK-13-07 to CHK-13-09, at WITHIN. After OVER bison reduces without reading on; without it, it has read
        // the next token to see that no OVER comes.
        if (within >= 0 && !arguments.ContainsMissing)
        {
            Trigger trigger = over is not null ? Trigger.LastShifted : Trigger.Lookahead;
            if (facts.OrderBy >= 0)
            {
                Check(ParseErrorCode.WithinGroupMultipleOrderBy, trigger, within);
            }
            else if (facts.IsDistinct)
            {
                Check(ParseErrorCode.WithinGroupDistinct, trigger, within);
            }
            else if (facts.IsVariadic)
            {
                Check(ParseErrorCode.WithinGroupVariadic, trigger, within);
            }
        }

        LrReduce(m);
        return new FunctionCallExpressionSyntax(_tree, new FunctionNameSyntax(_tree, name, indirection), arguments, withinGroup, filter, nulls, over);

        FunctionCallExpressionSyntax Call(FunctionArgumentListSyntax list) =>
            new(_tree, new FunctionNameSyntax(_tree, name, indirection), list, null, null, null, null);
    }

    /// <summary>What the checks need to know about the arguments of a call.</summary>
    /// <param name="IsPlainList">func_arg_list opt_sort_clause: what the modifiers of a type look like too.</param>
    /// <param name="FirstNamed">The token of the first argument name, or -1.</param>
    /// <param name="OrderBy">The token ORDER, or -1.</param>
    private readonly record struct ArgumentFacts(bool IsPlainList, bool IsDistinct, bool IsVariadic, int FirstNamed, int OrderBy);

    /// <summary>gram.y: func_application (its parentheses and what is in them), func_arg_list, opt_sort_clause.</summary>
    private FunctionArgumentListSyntax ParseArgumentList(out ArgumentFacts facts)
    {
        int open = Eat();
        facts = new ArgumentFacts(false, false, false, -1, -1);
        if (_cur is SyntaxKind.CloseParenToken or SyntaxKind.AsteriskToken)
        {
            return new FunctionArgumentListSyntax(
                _tree, open, TokenHandle.None, EatOptional(SyntaxKind.AsteriskToken), [], [], null, Expect(SyntaxKind.CloseParenToken));
        }

        bool plainList = false;
        bool distinct = false;
        bool variadic = false;
        int firstNamed = -1;
        int quantifier = TokenHandle.None;
        NodeListMark arguments = BeginNodes();
        if (_cur == SyntaxKind.VariadicKeyword)
        {
            Add(ParseFuncArgExpr(Eat(), out _));
            variadic = true;
        }
        else
        {
            if (_cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword)
            {
                distinct = _cur == SyntaxKind.DistinctKeyword;
                quantifier = Eat();
            }

            plainList = quantifier == TokenHandle.None;
            int list = LrMark();
            Add(ParseFuncArgExpr(TokenHandle.None, out firstNamed));
            LrReduce(list);
            while (EatComma(Element.Argument))
            {
                if (_cur == SyntaxKind.VariadicKeyword && quantifier == TokenHandle.None)
                {
                    // func_arg_list ',' VARIADIC func_arg_expr: the last argument.
                    Add(ParseFuncArgExpr(Eat(), out _));
                    plainList = false;
                    variadic = true;
                    break;
                }

                Add(ParseFuncArgExpr(TokenHandle.None, out int named));
                if (firstNamed < 0)
                {
                    firstNamed = named;
                }

                LrReduce(list);
            }
        }

        Separated<FunctionArgumentSyntax> nodes = TakeSeparated<FunctionArgumentSyntax>(arguments);
        int sort = LrMark();
        int orderBy = _cur == SyntaxKind.OrderKeyword ? _pos : -1;
        OrderByClauseSyntax? order = orderBy >= 0 ? ParseSortClause(out _) : null;
        LrReduce(sort);     // opt_sort_clause, also when empty
        facts = new ArgumentFacts(plainList, distinct, variadic, firstNamed, orderBy);
        return new FunctionArgumentListSyntax(
            _tree, open, quantifier, TokenHandle.None, nodes.Nodes, nodes.Separators, order, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: AexprConst (func_name '(' func_arg_list opt_sort_clause ')' Sconst), from its string. What was parsed as
    /// the arguments of a call are the modifiers of a type (CHK-14-08, CHK-14-09).
    /// </summary>
    private ExpressionSyntax FinishTypedLiteral(int name, IndirectionSyntax[] indirection, FunctionArgumentListSyntax arguments, ArgumentFacts facts)
    {
        int text = Expect(SyntaxKind.StringLiteralToken);
        if (facts.FirstNamed < 0 && facts.OrderBy < 0)
        {
            var modifiers = new ExpressionSyntax[arguments.Arguments.Count];
            int[] commas = new int[arguments.Arguments.SeparatorCount];
            for (int i = 0; i < modifiers.Length; i++)
            {
                modifiers[i] = arguments.Arguments[i].Expression;
                modifiers[i].Detach();
            }

            for (int i = 0; i < commas.Length; i++)
            {
                commas[i] = arguments.Arguments.GetSeparator(i).Handle;
            }

            var type = new GenericTypeNameSyntax(
                _tree, name, indirection,
                new TypeModifiersSyntax(_tree, arguments.OpenParenToken.Handle, modifiers, commas, arguments.CloseParenToken.Handle));
            return new TypedLiteralExpressionSyntax(_tree, type, text, null);
        }

        if (!_stopped && text > 0)
        {
            if (facts.FirstNamed >= 0)
            {
                Check(ParseErrorCode.TypeModifierParameterName, Trigger.LastShifted, facts.FirstNamed);
            }
            else
            {
                Check(ParseErrorCode.TypeModifierOrderBy, Trigger.LastShifted, facts.OrderBy);
            }

            // It is a call after all, and nothing can have the string.
            SkipToken(text);
        }
        else if (text < 0)
        {
            _tree.TruncateMissing(TokenHandle.MissingIndex(text));      // nor the one that is not there
        }

        return new FunctionCallExpressionSyntax(_tree, new FunctionNameSyntax(_tree, name, indirection), arguments, null, null, null, null);
    }

    /// <summary>gram.y: filter_clause. <c>FILTER (WHERE condition)</c>, or nothing.</summary>
    private FilterClauseSyntax? ParseOptFilterClause()
    {
        int m = LrMark();
        FilterClauseSyntax? filter = null;
        if (_cur == SyntaxKind.FilterKeyword)
        {
            filter = new FilterClauseSyntax(
                _tree, Eat(), Expect(SyntaxKind.OpenParenToken), Expect(SyntaxKind.WhereKeyword), ParseAExpr(), Expect(SyntaxKind.CloseParenToken));
        }

        LrReduce(m);
        return filter;
    }

    /// <summary>
    /// gram.y: over_clause. <c>OVER name</c>, <c>OVER (specification)</c>, or nothing (DP-14-06). If it is there, bison
    /// completes the call without reading on.
    /// </summary>
    private OverClauseSyntax? ParseOptOverClause()
    {
        int m = LrMark();
        OverClauseSyntax? over = null;
        if (_cur == SyntaxKind.OverKeyword)
        {
            int keyword = Eat();
            over = _cur == SyntaxKind.OpenParenToken
                ? new OverClauseSyntax(_tree, keyword, TokenHandle.None, ParseWindowSpecification())
                : new OverClauseSyntax(_tree, keyword, ExpectColId(), null);
        }

        LrReduce(m);
        return over;
    }

    /// <summary>
    /// gram.y: func_arg_expr, param_name. An argument, named if <c>:=</c> or <c>=></c> follows a name.
    /// </summary>
    /// <param name="variadic">The handle of the VARIADIC before it, or of no token.</param>
    /// <param name="named">The token of the name, or -1.</param>
    private FunctionArgumentSyntax ParseFuncArgExpr(int variadic, out int named)
    {
        int m = LrMark();
        if (ParserKinds.IsTypeFunctionName(_cur) && Peek() is SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken)
        {
            named = _pos;
            var argument = new FunctionArgumentSyntax(
                _tree, variadic, EatName(), ExpectOneOf(SyntaxKind.EqualsGreaterToken, SyntaxKind.ColonEqualsToken), ParseAExpr());
            LrReduce(m);
            return argument;
        }

        named = -1;
        return new FunctionArgumentSyntax(_tree, variadic, TokenHandle.None, TokenHandle.None, ParseAExpr());
    }

    /// <summary>
    /// The one pass over a parenthesized group (plan: "Parentheses"; DP-13-14, DP-13-08, DP-13-03). A select takes
    /// as many parentheses as it can: what a group is is decided at the first token that is not <c>(</c> and after
    /// each inner <c>)</c>.
    /// </summary>
    /// <param name="content">
    /// For an expression and for a row: what it is, with its parentheses. For a list, <see cref="_parenList"/> has it,
    /// and for a select <see cref="_parenSelect"/>.
    /// </param>
    private ParenKind ParseParen(ParenMode mode, out Operand content)
    {
        content = default;
        if (!EnterRecursion())
        {
            if (mode == ParenMode.Primary)
            {
                content = MissingOperand();
                return ParenKind.Expression;
            }

            int missing = Missing(SyntaxKind.OpenParenToken);
            _parenList = new ParenList(missing, new Separated<ExpressionSyntax>([MissingExpression()], []), Missing(SyntaxKind.CloseParenToken));
            return ParenKind.List;
        }

        int m = LrMark();
        int openToken = _pos;
        int open = Eat();
        int im = LrMark();
        ParenKind result;
        Operand first;
        if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            CloseSubquery(m, open, ParseSelectStmt());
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
                    CloseSubquery(m, open, _parenSelect);
                    return ParenKind.Subquery;
                }

                if (ContinuesSelect(_cur))
                {
                    // The inner select is the first select_clause of a larger select.
                    CloseSubquery(m, open, ContinueSelect(im, im, _parenSelect, null, -1));
                    return ParenKind.Subquery;
                }

                seed = FinishSubqueryPrimary(im, innerFirst);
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

        if (_recovering && mode == ParenMode.Primary)
        {
            SkipToComma();
        }

        switch (mode)
        {
            case ParenMode.Primary when _cur == SyntaxKind.CommaToken:
                {
                    // implicit_row: '(' expr_list ',' a_expr ')'. The last expression stays out of the list.
                    int elements = first.Location;
                    NodeListMark list = BeginNodes();
                    Add(first.Node);
                    while (EatComma(Element.Expression))
                    {
                        Operand next = ParseExpr(0, ExprFlags.None);
                        Add(next.Node);
                        if (elements < 0)
                        {
                            elements = next.Location;
                        }

                        if (_cur == SyntaxKind.CommaToken)
                        {
                            LrReduce(im);
                        }
                    }

                    Separated<ExpressionSyntax> values = TakeSeparated<ExpressionSyntax>(list);
                    var row = new RowExpressionSyntax(_tree, TokenHandle.None, open, values.Nodes, values.Separators, Expect(SyntaxKind.CloseParenToken));
                    LrReduce(m);
                    content = new Operand(row, OperandKind.Row, values.Nodes.Length, openToken, _tokens[openToken].Start, elements);
                    result = ParenKind.Row;
                    break;
                }

            case ParenMode.InList:
                {
                    NodeListMark list = BeginNodes();
                    Add(first.Node);
                    while (EatComma(Element.Expression))
                    {
                        Add(ParseAExpr());
                        LrReduce(im);
                    }

                    _parenList = new ParenList(open, TakeSeparated<ExpressionSyntax>(list), Expect(SyntaxKind.CloseParenToken));
                    result = ParenKind.List;
                    break;
                }

            case ParenMode.QuantArg:
                _parenList = new ParenList(open, new Separated<ExpressionSyntax>([first.Node], []), Expect(SyntaxKind.CloseParenToken));
                result = ParenKind.List;
                break;

            default:
                {
                    var group = new ParenthesizedExpressionSyntax(_tree, open, first.Node, Expect(SyntaxKind.CloseParenToken));
                    result = ParenKind.Expression;

                    // c_expr: '(' a_expr ')' opt_indirection. The empty list is pushed before the next token is read.
                    IndirectionSyntax[] steps = ParseOptIndirection(LrMark(), Trigger.LastShifted);
                    LrReduce(m);

                    // The parentheses leave no node: the location is the expression's, unless indirection wraps it.
                    content = steps.Length > 0
                        ? Unlocated(new IndirectionExpressionSyntax(_tree, group, steps), openToken)
                        : new Operand(
                            group, first.Kind == OperandKind.StringConstant ? OperandKind.StringConstant : OperandKind.Primary, 0, openToken, first.Location);
                    break;
                }
        }

        LeaveRecursion();
        return result;
    }

    /// <summary>Ends a group that is a select: its <c>)</c>, and then <see cref="_parenSelect"/> has it.</summary>
    private void CloseSubquery(int m, int open, SelectInfo select)
    {
        select.Query = new ParenthesizedQuerySyntax(_tree, open, select.Query, Expect(SyntaxKind.CloseParenToken));
        LrReduce(m);
        _parenSelect = select;
        LeaveRecursion();
    }

    /// <summary>
    /// gram.y: c_expr (select_with_parens, select_with_parens indirection). <see cref="_parenSelect"/> has the select,
    /// which is closed at <paramref name="m"/> + 1 (DP-13-17, CHK-13-06).
    /// </summary>
    private Operand FinishSubqueryPrimary(int m, int first)
    {
        var subquery = new ScalarSubqueryExpressionSyntax(_tree, (ParenthesizedQuerySyntax)_parenSelect.Query);
        if (_cur is not (SyntaxKind.DotToken or SyntaxKind.OpenBracketToken))
        {
            return Primary(subquery, first);
        }

        IndirectionSyntax[] steps = ParseIndirection(LrMark());
        LrReduce(m);
        return Unlocated(new IndirectionExpressionSyntax(_tree, subquery, steps), first);
    }

    /// <summary>
    /// gram.y: opt_indirection. The list begins empty at <paramref name="listMark"/> + 1; then check_indirection:
    /// <c>.*</c> must be the last element (CHK-13-04, CHK-13-05).
    /// </summary>
    private IndirectionSyntax[] ParseOptIndirection(int listMark, Trigger emptyTrigger)
    {
        LrReduce(listMark, emptyTrigger);
        return _cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken ? ParseIndirection(listMark) : [];
    }

    /// <summary>gram.y: indirection, with check_indirection. At least one step.</summary>
    private IndirectionSyntax[] ParseIndirection(int listMark)
    {
        NodeListMark steps = BeginNodes();
        bool afterStar = false;
        bool improperStar = false;
        do
        {
            IndirectionSyntax step = ParseIndirectionEl();
            LrReduce(listMark);
            Add(step);
            improperStar |= afterStar && !step.ContainsMissing;
            afterStar |= step is StarSelectionSyntax;
        }
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);

        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }

        return TakeNodes<IndirectionSyntax>(steps);
    }

    /// <summary>gram.y: indirection_el, opt_slice_bound, attr_name.</summary>
    private IndirectionSyntax ParseIndirectionEl()
    {
        if (_cur == SyntaxKind.DotToken)
        {
            int dot = Eat();
            return _cur == SyntaxKind.AsteriskToken ? new StarSelectionSyntax(_tree, dot, Eat()) : new FieldSelectionSyntax(_tree, dot, ExpectColLabel());
        }

        int open = Eat();       // '['
        if (_cur == SyntaxKind.CloseBracketToken)
        {
            LrReduce(LrMark());     // opt_slice_bound: EMPTY, although a colon must follow
            SyntaxError();
        }

        ExpressionSyntax? lower = ParseOptSliceBound();
        return _cur == SyntaxKind.ColonToken
            ? new SliceSyntax(_tree, open, lower, Eat(), ParseOptSliceBound(), Expect(SyntaxKind.CloseBracketToken))
            : new SubscriptSyntax(_tree, open, lower ?? MissingExpression(), Expect(SyntaxKind.CloseBracketToken));
    }

    private ExpressionSyntax? ParseOptSliceBound()
    {
        int m = LrMark();
        ExpressionSyntax? bound = IsAExprStart(_cur) ? ParseAExpr() : null;
        LrReduce(m);
        return bound;
    }

    /// <summary>gram.y: explicit_row, from ROW.</summary>
    /// <param name="location">The location of its first expression that has one, or -1.</param>
    private RowExpressionSyntax ParseExplicitRow(out int location)
    {
        int row = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        ExprList values = _cur == SyntaxKind.CloseParenToken ? new ExprList([], [], -1) : ParseExprList();
        location = values.Location;
        return new RowExpressionSyntax(_tree, row, open, values.Nodes, values.Separators, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>The nodes of an expr_list, and the location of the first of them that has one (exprLocation of a list).</summary>
    private readonly record struct ExprList(ExpressionSyntax[] Nodes, int[] Separators, int Location);

    /// <summary>gram.y: expr_list.</summary>
    private ExprList ParseExprList()
    {
        int m = LrMark();
        NodeListMark list = BeginNodes();
        Operand first = ParseExpr(0, ExprFlags.None);
        Add(first.Node);
        int location = first.Location;
        LrReduce(m);
        while (EatComma(Element.Expression))
        {
            Operand next = ParseExpr(0, ExprFlags.None);
            Add(next.Node);
            if (location < 0)
            {
                location = next.Location;
            }

            LrReduce(m);
        }

        Separated<ExpressionSyntax> nodes = TakeSeparated<ExpressionSyntax>(list);
        return new ExprList(nodes.Nodes, nodes.Separators, location);
    }

    /// <summary>gram.y: array_expr, array_expr_list. From its <c>[</c>.</summary>
    /// <param name="keyword">The handle of the ARRAY before it; that of no token for an array inside another one.</param>
    private ArrayExpressionSyntax ParseArrayExpr(int keyword)
    {
        if (!EnterRecursion())
        {
            return new ArrayExpressionSyntax(_tree, keyword, Missing(SyntaxKind.OpenBracketToken), [], [], Missing(SyntaxKind.CloseBracketToken));
        }

        int m = LrMark();
        int open = Expect(SyntaxKind.OpenBracketToken);
        Separated<ExpressionSyntax> elements = new([], []);
        if (open < 0)
        {
            // Nothing that belongs to an array.
        }
        else if (_cur == SyntaxKind.OpenBracketToken)
        {
            int list = LrMark();
            NodeListMark arrays = BeginNodes();
            Add(ParseArrayExpr(TokenHandle.None));
            LrReduce(list);
            while (EatComma(Element.Array))
            {
                Add(ParseArrayExpr(TokenHandle.None));
                LrReduce(list);
            }

            elements = TakeSeparated<ExpressionSyntax>(arrays);
        }
        else if (_cur != SyntaxKind.CloseBracketToken && !_stopped)
        {
            ExprList values = ParseExprList();
            elements = new Separated<ExpressionSyntax>(values.Nodes, values.Separators);
        }

        var array = new ArrayExpressionSyntax(_tree, keyword, open, elements.Nodes, elements.Separators, Expect(SyntaxKind.CloseBracketToken));
        LrReduce(m);
        LeaveRecursion();
        return array;
    }

    /// <summary>gram.y: case_expr, case_arg, when_clause_list, when_clause, case_default (DP-14-22).</summary>
    private CaseExpressionSyntax ParseCase(int m)
    {
        int keyword = Eat();
        int q = LrMark();
        ExpressionSyntax? value = IsAExprStart(_cur) ? ParseAExpr() : null;
        LrReduce(q);            // case_arg, also when empty
        int list = LrMark();
        NodeListMark clauses = BeginNodes();
        do
        {
            int when = LrMark();
            Add(new CaseWhenClauseSyntax(_tree, Expect(SyntaxKind.WhenKeyword), ParseAExpr(), Expect(SyntaxKind.ThenKeyword), ParseAExpr()));
            LrReduce(when);
            LrReduce(list);
        }
        while (_cur == SyntaxKind.WhenKeyword);

        CaseWhenClauseSyntax[] nodes = TakeNodes<CaseWhenClauseSyntax>(clauses);
        q = LrMark();
        CaseElseClauseSyntax? otherwise = _cur == SyntaxKind.ElseKeyword ? new CaseElseClauseSyntax(_tree, Eat(), ParseAExpr()) : null;
        LrReduce(q);            // case_default, also when empty
        var node = new CaseExpressionSyntax(_tree, keyword, value, nodes, otherwise, Expect(SyntaxKind.EndKeyword));
        LrReduce(m);
        return node;
    }
}
