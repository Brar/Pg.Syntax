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
            case SyntaxKind.IntegerLiteralToken:
            case SyntaxKind.NumericLiteralToken:
            case SyntaxKind.StringLiteralToken:
            case SyntaxKind.BitStringLiteralToken:
            case SyntaxKind.HexStringLiteralToken:
            case SyntaxKind.TrueKeyword:
            case SyntaxKind.FalseKeyword:
            case SyntaxKind.NullKeyword:
                EatToken();
                return new Operand(OperandKind.Other, 0, first);

            case SyntaxKind.ParameterToken:
                // PARAM opt_indirection: the empty list is pushed before the next token is read.
                EatToken();
                ParseOptIndirection(LrMark(), Trigger.LastShifted);
                LrReduce(m);
                return new Operand(OperandKind.Other, 0, first);

            case SyntaxKind.OpenParenToken:
                switch (ParseParen(ParenMode.Primary, out int count))
                {
                    case ParenKind.Subquery:
                        FinishSubqueryPrimary(m);
                        return new Operand(OperandKind.Other, 0, first);
                    case ParenKind.Row:
                        return new Operand(OperandKind.Row, count, first);
                    default:
                        return new Operand(OperandKind.Other, 0, first);
                }

            case SyntaxKind.CaseKeyword:
                ParseCase(m);
                return new Operand(OperandKind.Other, 0, first);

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
                return new Operand(OperandKind.Other, 0, first);

            case SyntaxKind.CurrentCatalogKeyword:
            case SyntaxKind.CurrentDateKeyword:
            case SyntaxKind.CurrentRoleKeyword:
            case SyntaxKind.CurrentUserKeyword:
            case SyntaxKind.SessionUserKeyword:
            case SyntaxKind.SystemUserKeyword:
            case SyntaxKind.UserKeyword:
                // func_expr_common_subexpr: the SQL value functions that take nothing.
                EatToken();
                return new Operand(OperandKind.Other, 0, first);

            case SyntaxKind.CurrentTimeKeyword:
            case SyntaxKind.CurrentTimestampKeyword:
            case SyntaxKind.LocaltimeKeyword:
            case SyntaxKind.LocaltimestampKeyword:
                // ... and those with an optional precision: '(' is always taken (DP-13-20).
                EatToken();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    EatToken();
                    Expect(SyntaxKind.IntegerLiteralToken);
                    Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                }

                return new Operand(OperandKind.Other, 0, first);

            case SyntaxKind.CastKeyword:
                // func_expr_common_subexpr: CAST '(' a_expr AS Typename ')'
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.AsKeyword);
                ParseTypename();
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                return new Operand(OperandKind.Other, 0, first);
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
                                int rowCount = ParseExplicitRowTail();
                                LrReduce(m);
                                return new Operand(OperandKind.Row, rowCount, first);
                            }

                        case SyntaxKind.ExistsKeyword:
                            EatToken();
                            ParseSelectOperand();
                            LrReduce(m);
                            return new Operand(OperandKind.Other, 0, first);

                        case SyntaxKind.GroupingKeyword:
                            EatToken();
                            EatToken();
                            ParseExprList();
                            Expect(SyntaxKind.CloseParenToken);
                            LrReduce(m);
                            return new Operand(OperandKind.Other, 0, first);
                    }

                    if (s_functionForms.Contains(kind))
                    {
                        if (!TryParseFunctionForm(m, kind))
                        {
                            Unsupported("a special function form");
                            return default;
                        }

                        return new Operand(OperandKind.Other, 0, first);
                    }
                }

                if (BeginsTypedLiteral(kind, next))
                {
                    ParseTypedLiteral(m);
                    return new Operand(OperandKind.Other, 0, first);
                }
            }

            ParseNamePrimary(m, isColId: true, columnNameKeyword);
            return new Operand(OperandKind.Other, 0, first);
        }

        if (ParserKinds.IsTypeFunctionName(kind))
        {
            if (kind == SyntaxKind.CollationKeyword && Peek() == SyntaxKind.ForKeyword)
            {
                // func_expr_common_subexpr: COLLATION FOR '(' a_expr ')'
                EatToken();
                EatToken();
                Expect(SyntaxKind.OpenParenToken);
                ParseExpr(0, ExprFlags.None);
                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                return new Operand(OperandKind.Other, 0, first);
            }

            // CURRENT_SCHEMA is a name only before what a function or type name needs; otherwise it is the SQL
            // value function (DP-13-15).
            if (kind == SyntaxKind.CurrentSchemaKeyword
                && Peek() is not (SyntaxKind.OpenParenToken or SyntaxKind.StringLiteralToken or SyntaxKind.ColonEqualsToken or SyntaxKind.EqualsGreaterToken))
            {
                EatToken();
                return new Operand(OperandKind.Other, 0, first);
            }

            ParseNamePrimary(m, isColId: false, columnNameKeyword: false);
            return new Operand(OperandKind.Other, 0, first);
        }

        SyntaxError();
        return default;
    }

    /// <summary>
    /// gram.y: columnref, func_name, func_application, func_expr, AexprConst (func_name Sconst). A name, its
    /// indirection, and then what the next token makes of it: a call, a typed literal or a column (DP-13-16).
    /// </summary>
    private void ParseNamePrimary(int m, bool isColId, bool columnNameKeyword)
    {
        EatToken();
        bool hasIndirection = false;
        bool improperStar = false;
        bool onlyNames = true;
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
            }
            while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken);
        }

        if (_cur == SyntaxKind.OpenParenToken)
        {
            if (!onlyNames || (columnNameKeyword && !hasIndirection))
            {
                // check_func_name's "syntax error", or no rule at all for a column-name keyword before '('.
                SyntaxError();
                return;
            }

            LrReduce(m);        // func_name
            ParseFunctionArguments(m);
            return;
        }

        if (_cur == SyntaxKind.StringLiteralToken)
        {
            if (!onlyNames || (columnNameKeyword && !hasIndirection))
            {
                SyntaxError();
                return;
            }

            // AexprConst: func_name Sconst
            LrReduce(m);
            EatToken();
            LrReduce(m);
            return;
        }

        if (!isColId)
        {
            // A type-or-function-name keyword is a function or type name only.
            SyntaxError();
            return;
        }

        // columnref (makeColumnRef): "*" must be the last element.
        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: func_application (from its <c>(</c>), func_arg_list, func_expr (the empty decorations). The name is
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
        int firstNamed = -1;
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
            }
            else
            {
                bool quantified = _cur is SyntaxKind.AllKeyword or SyntaxKind.DistinctKeyword;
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
                Unsupported("ORDER BY in a function call");
                return;
            }

            LrReduce(sort);     // opt_sort_clause: EMPTY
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
            // (CHK-14-08). Bison reduces without reading on.
            EatToken();
            if (firstNamed >= 0)
            {
                Check(ParseErrorCode.TypeModifierParameterName, Trigger.LastShifted, firstNamed);
            }

            LrReduce(m);
            return;
        }

        LrReduce(m);            // func_application

        // func_expr: within_group_clause filter_clause null_treatment over_clause, in this order, each possibly
        // empty (DP-13-19).
        int q = LrMark();
        if (_cur == SyntaxKind.WithinKeyword)
        {
            EatToken();
            Expect(SyntaxKind.GroupKeyword);
            Expect(SyntaxKind.OpenParenToken);
            Unsupported("WITHIN GROUP");
            return;
        }

        LrReduce(q);
        q = LrMark();
        if (_cur == SyntaxKind.FilterKeyword)
        {
            EatToken();
            Expect(SyntaxKind.OpenParenToken);
            Expect(SyntaxKind.WhereKeyword);
            ParseExpr(0, ExprFlags.None);
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);
        q = LrMark();
        if (_cur is SyntaxKind.IgnoreKeyword or SyntaxKind.RespectKeyword)
        {
            EatToken();
            Expect(SyntaxKind.NullsKeyword);
        }

        LrReduce(q);
        q = LrMark();
        if (_cur == SyntaxKind.OverKeyword)
        {
            EatToken();
            if (ParserKinds.IsColId(_cur))
            {
                EatToken();
            }
            else if (_cur == SyntaxKind.OpenParenToken)
            {
                Unsupported("a window specification");
                return;
            }
            else
            {
                SyntaxError();
            }
        }

        LrReduce(q);
        LrReduce(m);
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
    /// <param name="count">For a row or a list: the number of expressions.</param>
    private ParenKind ParseParen(ParenMode mode, out int count)
    {
        count = 0;
        if (!EnterRecursion())
        {
            return ParenKind.Expression;
        }

        int m = LrMark();
        EatToken();
        int im = LrMark();
        ParenKind result;
        if (_cur is SyntaxKind.SelectKeyword or SyntaxKind.TableKeyword or SyntaxKind.WithKeyword or ParserKinds.WithLa
            || (_cur == SyntaxKind.ValuesKeyword && Peek() == SyntaxKind.OpenParenToken))
        {
            ParseSelectStmt();
            Expect(SyntaxKind.CloseParenToken);
            LrReduce(m);
            LeaveRecursion();
            return ParenKind.Subquery;
        }

        if (_cur == SyntaxKind.OpenParenToken)
        {
            int innerFirst = _pos;
            ParenKind inner = ParseParen(ParenMode.Primary, out int innerCount);
            var seed = new Operand(inner == ParenKind.Row ? OperandKind.Row : OperandKind.Other, innerCount, innerFirst);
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
                    ContinueSelect(im, bare: true);
                    Expect(SyntaxKind.CloseParenToken);
                    LrReduce(m);
                    LeaveRecursion();
                    return ParenKind.Subquery;
                }

                FinishSubqueryPrimary(im);
            }

            // The inner group is the first primary of an expression.
            if (seed.Kind == OperandKind.Row && _cur == SyntaxKind.OverlapsKeyword)
            {
                ParseOverlaps(im, seed);
                seed = new Operand(OperandKind.Other, 0, innerFirst);
            }

            ParseOperators(im, seed, 0, ExprFlags.None);
        }
        else
        {
            ParseExpr(0, ExprFlags.None);
        }

        count = 1;
        switch (mode)
        {
            case ParenMode.Primary when _cur == SyntaxKind.CommaToken:
                // implicit_row: '(' expr_list ',' a_expr ')'. The last expression stays out of the list.
                while (_cur == SyntaxKind.CommaToken)
                {
                    EatToken();
                    ParseExpr(0, ExprFlags.None);
                    count++;
                    if (_cur == SyntaxKind.CommaToken)
                    {
                        LrReduce(im);
                    }
                }

                Expect(SyntaxKind.CloseParenToken);
                LrReduce(m);
                result = ParenKind.Row;
                break;

            case ParenMode.Primary:
                // c_expr: '(' a_expr ')' opt_indirection. The empty list is pushed before the next token is read.
                Expect(SyntaxKind.CloseParenToken);
                ParseOptIndirection(LrMark(), Trigger.LastShifted);
                LrReduce(m);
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
    /// <paramref name="m"/> + 1 (DP-13-17, CHK-13-06).
    /// </summary>
    private void FinishSubqueryPrimary(int m)
    {
        if (_cur is not (SyntaxKind.DotToken or SyntaxKind.OpenBracketToken))
        {
            return;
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
    }

    /// <summary>
    /// gram.y: opt_indirection. The list begins empty at <paramref name="listMark"/> + 1; then check_indirection:
    /// <c>.*</c> must be the last element (CHK-13-04, CHK-13-05).
    /// </summary>
    private void ParseOptIndirection(int listMark, Trigger emptyTrigger)
    {
        LrReduce(listMark, emptyTrigger);
        bool afterStar = false;
        bool improperStar = false;
        while (_cur is SyntaxKind.DotToken or SyntaxKind.OpenBracketToken)
        {
            IndirectionKind element = ParseIndirectionEl();
            LrReduce(listMark);
            improperStar |= afterStar;
            afterStar |= element == IndirectionKind.Star;
        }

        if (improperStar)
        {
            CheckNear(ParseErrorCode.ImproperUseOfStar, Trigger.Lookahead);
        }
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
        int q = LrMark();
        if (_cur == SyntaxKind.ColonToken)
        {
            LrReduce(q);        // opt_slice_bound: EMPTY
        }
        else
        {
            ParseExpr(0, ExprFlags.None);
        }

        if (_cur == SyntaxKind.ColonToken)
        {
            EatToken();
            q = LrMark();
            if (_cur == SyntaxKind.CloseBracketToken)
            {
                LrReduce(q);    // opt_slice_bound: EMPTY
            }
            else
            {
                ParseExpr(0, ExprFlags.None);
            }
        }

        Expect(SyntaxKind.CloseBracketToken);
        return IndirectionKind.Subscript;
    }

    /// <summary>gram.y: explicit_row, after ROW. Returns the number of expressions.</summary>
    private int ParseExplicitRowTail()
    {
        Expect(SyntaxKind.OpenParenToken);
        int count = 0;
        if (_cur != SyntaxKind.CloseParenToken)
        {
            count = ParseExprList();
        }

        Expect(SyntaxKind.CloseParenToken);
        return count;
    }

    /// <summary>gram.y: expr_list. Returns the number of expressions.</summary>
    private int ParseExprList()
    {
        int m = LrMark();
        ParseExpr(0, ExprFlags.None);
        LrReduce(m);
        int count = 1;
        while (_cur == SyntaxKind.CommaToken)
        {
            EatToken();
            ParseExpr(0, ExprFlags.None);
            LrReduce(m);
            count++;
        }

        return count;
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
        if (_cur != SyntaxKind.WhenKeyword)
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
