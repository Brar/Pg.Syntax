using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>
/// Expressions: a_expr and b_expr by precedence climbing that reproduces bison's resolution of gram.y's
/// precedence declarations (docs/grammar-spec/chunk-13.md, DP-13-01 to DP-13-13).
/// </content>
internal sealed partial class Parser
{
    // gram.y's precedence levels, lowest first (gram.y 834-912). A binary operator of level L continues an operand
    // parsed with a minimum of at most L, and takes a right operand parsed with a minimum of L + 1.
    private const int LevelOr = 3;
    private const int LevelAnd = 4;
    private const int LevelIs = 6;
    private const int LevelComparison = 7;
    private const int LevelLike = 8;        // BETWEEN IN LIKE ILIKE SIMILAR NOT_LA
    private const int LevelOp = 12;
    private const int LevelAdd = 13;
    private const int LevelMultiply = 14;
    private const int LevelPower = 15;
    private const int LevelAt = 16;
    private const int LevelCollate = 17;
    private const int LevelUnaryOperand = 19;   // above UMINUS (18): what the operand of a sign takes
    private const int LevelTypecast = 21;

    [Flags]
    private enum ExprFlags : byte
    {
        None = 0,

        /// <summary>gram.y's b_expr: no boolean keywords, no predicates.</summary>
        Restricted = 1,

        /// <summary>
        /// The expression of a target_el, in its outermost operator loop: a keyword that is both an operator and a
        /// bare column label is the operator only if the token after it fits (DP-13-11).
        /// </summary>
        Target = 2,

        /// <summary>
        /// The first argument of SUBSTRING, in its outermost operator loop: SIMILAR without TO ends the expression,
        /// because it begins the SIMILAR … ESCAPE form of the argument list (DP-13-12).
        /// </summary>
        StopAtSimilar = 4,
    }

    private enum OperandKind : byte
    {
        /// <summary>An expression with an operator of a_expr or b_expr applied.</summary>
        Other,

        /// <summary>A c_expr and nothing more.</summary>
        Primary,

        /// <summary>
        /// A string literal and nothing more, also in parentheses: a c_expr that PostgreSQL keeps as a string
        /// constant. A string with a type before it is a cast, not this.
        /// </summary>
        StringConstant,

        /// <summary>A bare <c>ROW(…)</c> or <c>(a, b)</c>: a c_expr that can be the left side of OVERLAPS.</summary>
        Row,

        /// <summary>A sign before one numeric literal.</summary>
        SignedNumber,
    }

    /// <summary>
    /// What a procedure knows about the operand it parsed, as far as later decisions and checks need it. While the
    /// spike builds no tree, this stands for the node.
    /// </summary>
    /// <param name="Count">For a row or a list: the number of expressions.</param>
    /// <param name="FirstToken">The first token: gram.y's <c>@1</c> of the expression.</param>
    /// <param name="Location">
    /// What PostgreSQL's <c>exprLocation</c> gives for the node: a UTF-16 offset, or -1 where PostgreSQL knows none.
    /// It is often not the first token: parentheses do not count, and a subscripted value has no location.
    /// </param>
    /// <param name="Elements">For a row: the location of its first expression that has one, or -1.</param>
    private readonly record struct Operand(OperandKind Kind, int Count, int FirstToken, int Location, int Elements = -1);

    /// <summary>A c_expr whose location is its first token.</summary>
    private Operand Primary(int first) => new(OperandKind.Primary, 0, first, _tokens[first].Start);

    /// <summary>A c_expr for which PostgreSQL knows no location (A_Indirection and some JSON nodes).</summary>
    private static Operand Unlocated(int first) => new(OperandKind.Primary, 0, first, -1);

    /// <summary>An expression whose location is its first token: one that begins with its operator.</summary>
    private Operand Prefixed(int first) => new(OperandKind.Other, 0, first, _tokens[first].Start);

    private static readonly KindSet s_primaryStartOthers = new(
        SyntaxKind.IntegerLiteralToken, SyntaxKind.NumericLiteralToken, SyntaxKind.StringLiteralToken, SyntaxKind.BitStringLiteralToken,
        SyntaxKind.HexStringLiteralToken, SyntaxKind.ParameterToken, SyntaxKind.OpenParenToken,
        SyntaxKind.TrueKeyword, SyntaxKind.FalseKeyword, SyntaxKind.NullKeyword, SyntaxKind.CaseKeyword, SyntaxKind.CastKeyword,
        SyntaxKind.ArrayKeyword, SyntaxKind.CurrentCatalogKeyword, SyntaxKind.CurrentDateKeyword, SyntaxKind.CurrentRoleKeyword,
        SyntaxKind.CurrentTimeKeyword, SyntaxKind.CurrentTimestampKeyword, SyntaxKind.CurrentUserKeyword, SyntaxKind.LocaltimeKeyword,
        SyntaxKind.LocaltimestampKeyword, SyntaxKind.SessionUserKeyword, SyntaxKind.SystemUserKeyword, SyntaxKind.UserKeyword);

    /// <summary>FIRST of gram.y's c_expr.</summary>
    internal static bool IsCExprStart(SyntaxKind kind) =>
        ParserKinds.IsColId(kind) || ParserKinds.IsTypeFunctionName(kind) || s_primaryStartOthers.Contains(kind);

    /// <summary>FIRST of gram.y's b_expr.</summary>
    internal static bool IsBExprStart(SyntaxKind kind) =>
        IsCExprStart(kind) || kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.OperatorToken;

    /// <summary>FIRST of gram.y's a_expr.</summary>
    internal static bool IsAExprStart(SyntaxKind kind) =>
        IsBExprStart(kind) || kind is SyntaxKind.NotKeyword or ParserKinds.NotLa or SyntaxKind.UniqueKeyword or SyntaxKind.DefaultKeyword;

    private static bool IsSubType(SyntaxKind kind) => kind is SyntaxKind.AnyKeyword or SyntaxKind.SomeKeyword or SyntaxKind.AllKeyword;

    /// <summary>gram.y: a_expr, b_expr. An operand and every operator of at least the level <paramref name="minLevel"/>.</summary>
    private Operand ParseExpr(int minLevel, ExprFlags flags)
    {
        if (!EnterRecursion())
        {
            return default;
        }

        int m = LrMark();
        Operand operand = ParseOperand(m, flags & ExprFlags.Restricted);
        operand = ParseOperators(m, operand, minLevel, flags);
        LeaveRecursion();
        return operand;
    }

    /// <summary>
    /// gram.y: a_expr, b_expr (the prefix operators and the primary), row. The level of a prefix operator's operand
    /// does not depend on the caller (DP-13-02).
    /// </summary>
    private Operand ParseOperand(int m, ExprFlags flags)
    {
        bool restricted = (flags & ExprFlags.Restricted) != 0;
        int first = _pos;
        switch (_cur)
        {
            case SyntaxKind.PlusToken:
            case SyntaxKind.MinusToken:
                // %prec UMINUS: only a type cast binds into the operand.
                EatToken();
                Operand signed = ParseExpr(LevelUnaryOperand, flags);
                LrReduce(m);

                // OFFSET and FETCH take a sign before one number where they take no other expression (DP-11-11).
                return signed.Kind == OperandKind.Primary && signed.FirstToken == _last
                    && _tokens[_last].Kind is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken
                    ? new Operand(OperandKind.SignedNumber, 0, first, _tokens[first].Start)
                    : Prefixed(first);

            case SyntaxKind.OperatorToken:
                // qual_Op a_expr %prec Op
                EatToken();
                ParseExpr(LevelOp + 1, flags);
                LrReduce(m);
                return Prefixed(first);

            case SyntaxKind.OperatorKeyword when Peek() == SyntaxKind.OpenParenToken:
                // At the start of an operand, OPERATOR ( is always the operator syntax (PREC-13-23).
                ParseOperatorSyntax();
                ParseExpr(LevelOp + 1, flags);
                LrReduce(m);
                return Prefixed(first);

            case SyntaxKind.NotKeyword when !restricted:
            case ParserKinds.NotLa when !restricted:
                // NOT a_expr, and NOT_LA a_expr %prec NOT: the operand takes everything but AND and OR.
                EatToken();
                ParseExpr(LevelIs, ExprFlags.None);
                LrReduce(m);
                return Prefixed(first);

            case SyntaxKind.UniqueKeyword when !restricted:
                ParseUniquePredicate(m);
                return Prefixed(first);

            case SyntaxKind.DefaultKeyword when !restricted:
                EatToken();
                return Prefixed(first);
        }

        Operand primary = ParseCExpr(m);
        return !restricted && primary.Kind == OperandKind.Row && _cur == SyntaxKind.OverlapsKeyword ? ParseOverlaps(m, primary) : primary;
    }

    /// <summary>
    /// The operator loop of a_expr and b_expr after an operand, which is closed at <paramref name="m"/> + 1
    /// (DP-13-01, DP-13-13).
    /// </summary>
    private Operand ParseOperators(int m, Operand operand, int minLevel, ExprFlags flags)
    {
        bool restricted = (flags & ExprFlags.Restricted) != 0;
        bool target = (flags & ExprFlags.Target) != 0;
        ExprFlags inner = flags & ExprFlags.Restricted;

        // The level of a %nonassoc rule whose right operand is just complete: another operator of that level is an
        // error, before anything else is considered.
        int pending = 0;
        while (true)
        {
            SyntaxKind kind = _cur;
            int level = InfixLevel(kind, restricted);
            if (level == 0)
            {
                break;
            }

            if (level == pending)
            {
                SyntaxError();
                break;
            }

            if (level < minLevel)
            {
                break;
            }

            // PostgreSQL's location of the new node: the operand's if it has one, else the operator (exprLocation
            // takes the leftmost of the two). The forms that differ say so.
            const int LeftmostOfOperandAndOperator = -2;
            int operatorStart = _tokens[_pos].Start;
            int location = LeftmostOfOperandAndOperator;
            pending = 0;
            switch (kind)
            {
                case SyntaxKind.ColonColonToken:
                    EatToken();
                    ParseTypename();
                    LrReduce(m);
                    break;

                case SyntaxKind.CollateKeyword:
                    if (target && !ParserKinds.IsColId(Peek()))
                    {
                        return operand;
                    }

                    EatToken();
                    ParseAnyName();
                    LrReduce(m);
                    location = operand.Location;    // CollateClause: its argument's, and nothing else
                    break;

                case SyntaxKind.AtKeyword:
                    switch (Peek())
                    {
                        case SyntaxKind.TimeKeyword:
                            EatToken();
                            EatToken();
                            Expect(SyntaxKind.ZoneKeyword);
                            Operand zone = ParseExpr(LevelAt + 1, ExprFlags.None);
                            LrReduce(m);

                            // timezone(zone, value) at AT: the zone is the first argument, and it stands right of AT.
                            if (zone.Location >= 0)
                            {
                                location = operatorStart;
                            }

                            break;
                        case SyntaxKind.LocalKeyword:
                            EatToken();
                            EatToken();
                            LrReduce(m);
                            location = operand.Location;    // timezone(value), without a location of its own
                            break;
                        default:
                            if (target)
                            {
                                return operand;
                            }

                            EatToken();
                            SyntaxError();
                            break;
                    }

                    break;

                case SyntaxKind.CaretToken:
                case SyntaxKind.AsteriskToken:
                case SyntaxKind.SlashToken:
                case SyntaxKind.PercentToken:
                case SyntaxKind.PlusToken:
                case SyntaxKind.MinusToken:
                case SyntaxKind.LessThanToken:
                case SyntaxKind.GreaterThanToken:
                case SyntaxKind.EqualsToken:
                case SyntaxKind.LessEqualsToken:
                case SyntaxKind.GreaterEqualsToken:
                case SyntaxKind.NotEqualsToken:
                case SyntaxKind.OperatorToken:
                    EatToken();
                    if (!restricted && IsSubType(_cur))
                    {
                        ParseQuantified(m);
                    }
                    else
                    {
                        ParseExpr(level + 1, inner);
                        LrReduce(m);
                        if (level == LevelComparison)
                        {
                            pending = LevelComparison;
                        }
                    }

                    break;

                case SyntaxKind.OperatorKeyword:
                    if (Peek() != SyntaxKind.OpenParenToken)
                    {
                        if (target)
                        {
                            return operand;
                        }

                        EatToken();
                        SyntaxError();
                        break;
                    }

                    ParseOperatorSyntax();
                    if (!restricted && IsSubType(_cur))
                    {
                        ParseQuantified(m);
                    }
                    else
                    {
                        ParseExpr(LevelOp + 1, inner);
                        LrReduce(m);
                    }

                    break;

                case SyntaxKind.LikeKeyword:
                case SyntaxKind.IlikeKeyword:
                    {
                        SyntaxKind next = Peek();
                        if (target && !IsSubType(next) && !IsAExprStart(next))
                        {
                            return operand;
                        }

                        EatToken();
                        if (IsSubType(_cur))
                        {
                            ParseQuantified(m);
                        }
                        else
                        {
                            ParsePatternAndEscape();
                            LrReduce(m);
                            pending = LevelLike;
                        }

                        break;
                    }

                case ParserKinds.NotLa:
                    // NOT_LA is NOT before BETWEEN, IN, LIKE, ILIKE or SIMILAR.
                    EatToken();
                    switch (_cur)
                    {
                        case SyntaxKind.LikeKeyword:
                        case SyntaxKind.IlikeKeyword:
                            EatToken();
                            if (IsSubType(_cur))
                            {
                                LrReduce(m + 1);    // subquery_Op: NOT_LA LIKE
                                ParseQuantified(m);
                            }
                            else
                            {
                                ParsePatternAndEscape();
                                LrReduce(m);
                                pending = LevelLike;
                            }

                            break;
                        case SyntaxKind.SimilarKeyword:
                            EatToken();
                            Expect(SyntaxKind.ToKeyword);
                            ParsePatternAndEscape();
                            LrReduce(m);
                            pending = LevelLike;
                            break;
                        case SyntaxKind.BetweenKeyword:
                            EatToken();
                            ParseBetweenBounds();
                            LrReduce(m);
                            pending = LevelLike;
                            break;
                        case SyntaxKind.InKeyword:
                            EatToken();
                            ParseInOperand();
                            LrReduce(m);
                            break;
                        default:
                            SyntaxError();
                            break;
                    }

                    break;

                case SyntaxKind.SimilarKeyword:
                    if (Peek() != SyntaxKind.ToKeyword)
                    {
                        if (target || (flags & ExprFlags.StopAtSimilar) != 0)
                        {
                            return operand;
                        }

                        EatToken();
                        SyntaxError();
                        break;
                    }

                    EatToken();
                    EatToken();
                    ParsePatternAndEscape();
                    LrReduce(m);
                    pending = LevelLike;
                    break;

                case SyntaxKind.BetweenKeyword:
                    {
                        SyntaxKind next = Peek();
                        if (target && FollowsTargetExpression(next))
                        {
                            return operand;
                        }

                        EatToken();
                        ParseBetweenBounds();
                        LrReduce(m);
                        pending = LevelLike;
                        break;
                    }

                case SyntaxKind.InKeyword:
                    if (target && Peek() != SyntaxKind.OpenParenToken)
                    {
                        return operand;
                    }

                    EatToken();
                    ParseInOperand();
                    LrReduce(m);
                    break;

                case SyntaxKind.IsKeyword:
                    if (target && !IsAfterIs(Peek()))
                    {
                        return operand;
                    }

                    switch (ParseIs(restricted, inner))
                    {
                        case IsForm.DistinctFrom:
                            pending = LevelIs;
                            break;
                        case IsForm.Json:
                            // JsonIsPredicate is made with @1, the first token of the whole operand.
                            location = _tokens[operand.FirstToken].Start;
                            break;
                    }

                    LrReduce(m);
                    break;

                case SyntaxKind.IsnullKeyword:
                case SyntaxKind.NotnullKeyword:
                    EatToken();
                    LrReduce(m);
                    break;

                case SyntaxKind.AndKeyword:
                case SyntaxKind.OrKeyword:
                    if (target && !IsAExprStart(Peek()))
                    {
                        return operand;
                    }

                    EatToken();
                    ParseExpr(level + 1, ExprFlags.None);
                    LrReduce(m);
                    break;
            }

            if (location == LeftmostOfOperandAndOperator)
            {
                location = operand.Location >= 0 ? operand.Location : operatorStart;
            }

            operand = new Operand(OperandKind.Other, 0, operand.FirstToken, location);
        }

        return operand;
    }

    /// <summary>The precedence level of a token that continues an expression, or 0.</summary>
    private static int InfixLevel(SyntaxKind kind, bool restricted) => kind switch
    {
        SyntaxKind.ColonColonToken => LevelTypecast,
        SyntaxKind.CaretToken => LevelPower,
        SyntaxKind.AsteriskToken or SyntaxKind.SlashToken or SyntaxKind.PercentToken => LevelMultiply,
        SyntaxKind.PlusToken or SyntaxKind.MinusToken => LevelAdd,
        SyntaxKind.OperatorToken or SyntaxKind.OperatorKeyword => LevelOp,
        SyntaxKind.LessThanToken or SyntaxKind.GreaterThanToken or SyntaxKind.EqualsToken or SyntaxKind.LessEqualsToken
            or SyntaxKind.GreaterEqualsToken or SyntaxKind.NotEqualsToken => LevelComparison,
        SyntaxKind.IsKeyword => LevelIs,
        _ when restricted => 0,
        SyntaxKind.CollateKeyword => LevelCollate,
        SyntaxKind.AtKeyword => LevelAt,
        SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.SimilarKeyword or SyntaxKind.BetweenKeyword
            or SyntaxKind.InKeyword or ParserKinds.NotLa => LevelLike,
        SyntaxKind.IsnullKeyword or SyntaxKind.NotnullKeyword => LevelIs,
        SyntaxKind.AndKeyword => LevelAnd,
        SyntaxKind.OrKeyword => LevelOr,
        _ => 0,
    };

    /// <summary>
    /// The tokens that make BETWEEN the label of a target expression: those that can follow a target. Before any
    /// other token it is the operator, also before one that cannot follow the operator (DP-13-11).
    /// </summary>
    private static bool FollowsTargetExpression(SyntaxKind kind) =>
        kind is SyntaxKind.EndOfFileToken or SyntaxKind.CloseParenToken or SyntaxKind.SemicolonToken or SyntaxKind.CommaToken or ParserKinds.FormatLa
            or SyntaxKind.CreateKeyword or SyntaxKind.ExceptKeyword or SyntaxKind.FetchKeyword or SyntaxKind.ForKeyword or SyntaxKind.FromKeyword
            or SyntaxKind.GrantKeyword or SyntaxKind.GroupKeyword or SyntaxKind.HavingKeyword or SyntaxKind.IntersectKeyword or SyntaxKind.IntoKeyword
            or SyntaxKind.LimitKeyword or SyntaxKind.OffsetKeyword or SyntaxKind.OnKeyword or SyntaxKind.OrderKeyword or SyntaxKind.ReturningKeyword
            or SyntaxKind.UnionKeyword or SyntaxKind.WhereKeyword or SyntaxKind.WindowKeyword or SyntaxKind.WithKeyword;

    /// <summary>The tokens that make IS an operator after a target expression (DP-13-11).</summary>
    private static bool IsAfterIs(SyntaxKind kind) => kind is SyntaxKind.NullKeyword or SyntaxKind.NotKeyword or SyntaxKind.TrueKeyword
        or SyntaxKind.FalseKeyword or SyntaxKind.UnknownKeyword or SyntaxKind.DistinctKeyword or SyntaxKind.DocumentKeyword
        or SyntaxKind.NormalizedKeyword or SyntaxKind.NfcKeyword or SyntaxKind.NfdKeyword or SyntaxKind.NfkcKeyword or SyntaxKind.NfkdKeyword
        or SyntaxKind.JsonKeyword;

    private enum IsForm : byte
    {
        /// <summary>A test that ends in a keyword.</summary>
        Postfix,

        /// <summary>IS [NOT] DISTINCT FROM, the one form with a right operand.</summary>
        DistinctFrom,

        /// <summary>IS [NOT] JSON.</summary>
        Json,
    }

    /// <summary>
    /// gram.y: a_expr, b_expr (the IS forms), unicode_normal_form, json_predicate_type_constraint,
    /// json_key_uniqueness_constraint_opt (DP-13-06).
    /// </summary>
    private IsForm ParseIs(bool restricted, ExprFlags inner)
    {
        EatToken();
        TryEat(SyntaxKind.NotKeyword);
        switch (_cur)
        {
            case SyntaxKind.DistinctKeyword:
                EatToken();
                Expect(SyntaxKind.FromKeyword);
                ParseExpr(LevelIs + 1, inner);
                return IsForm.DistinctFrom;

            case SyntaxKind.DocumentKeyword:
                EatToken();
                return IsForm.Postfix;

            case SyntaxKind.NullKeyword when !restricted:
            case SyntaxKind.TrueKeyword when !restricted:
            case SyntaxKind.FalseKeyword when !restricted:
            case SyntaxKind.UnknownKeyword when !restricted:
            case SyntaxKind.NormalizedKeyword when !restricted:
                EatToken();
                return IsForm.Postfix;

            case SyntaxKind.NfcKeyword when !restricted:
            case SyntaxKind.NfdKeyword when !restricted:
            case SyntaxKind.NfkcKeyword when !restricted:
            case SyntaxKind.NfkdKeyword when !restricted:
                EatToken();
                Expect(SyntaxKind.NormalizedKeyword);
                return IsForm.Postfix;

            case SyntaxKind.JsonKeyword when !restricted:
                {
                    // json_predicate_type_constraint: the type word is always taken (PREC-13-24).
                    int q = LrMark();
                    EatToken();
                    if (_cur is SyntaxKind.ValueKeyword or SyntaxKind.ArrayKeyword or SyntaxKind.ObjectKeyword or SyntaxKind.ScalarKeyword)
                    {
                        EatToken();
                    }

                    LrReduce(q);

                    ParseJsonKeyUniqueness();
                    return IsForm.Json;
                }

            default:
                SyntaxError();
                return IsForm.Postfix;
        }
    }

    /// <summary>The pattern of LIKE, ILIKE or SIMILAR TO and its optional ESCAPE, which is always taken (DP-13-04).</summary>
    private void ParsePatternAndEscape()
    {
        ParseExpr(LevelLike + 1, ExprFlags.None);
        if (_cur == SyntaxKind.EscapeKeyword)
        {
            EatToken();
            ParseExpr(LevelLike + 1, ExprFlags.None);
        }
    }

    /// <summary>gram.y: a_expr (BETWEEN), opt_asymmetric. The lower bound is a b_expr (DP-13-05).</summary>
    private void ParseBetweenBounds()
    {
        int q = LrMark();
        if (_cur is SyntaxKind.SymmetricKeyword or SyntaxKind.AsymmetricKeyword)
        {
            EatToken();
        }
        else
        {
            LrReduce(q);        // opt_asymmetric: EMPTY
        }

        ParseExpr(0, ExprFlags.Restricted);
        Expect(SyntaxKind.AndKeyword);
        ParseExpr(LevelLike + 1, ExprFlags.None);
    }

    /// <summary>gram.y: a_expr (IN), in_expr. A select in parentheses or a list of expressions (DP-13-08).</summary>
    private void ParseInOperand()
    {
        if (_cur != SyntaxKind.OpenParenToken)
        {
            SyntaxError();
            return;
        }

        ParseParen(ParenMode.InList, out _);
    }

    /// <summary>
    /// gram.y: a_expr (a_expr subquery_Op sub_type …), sub_type. The operator is shifted and closed as subquery_Op
    /// at <paramref name="m"/> + 2 (DP-13-03).
    /// </summary>
    private void ParseQuantified(int m)
    {
        EatToken();         // ANY, SOME or ALL
        if (_cur != SyntaxKind.OpenParenToken)
        {
            SyntaxError();
            return;
        }

        ParseParen(ParenMode.QuantArg, out _);
        LrReduce(m);
    }

    /// <summary>gram.y: a_expr (row OVERLAPS row), row. The left row is closed at <paramref name="m"/> + 1 (DP-13-09).</summary>
    private Operand ParseOverlaps(int m, Operand left)
    {
        int overlaps = EatToken();
        int r = LrMark();
        int rightFirst = _pos;
        int rightCount;
        if (_cur == SyntaxKind.RowKeyword)
        {
            EatToken();
            rightCount = ParseExplicitRowTail().Count;
        }
        else if (_cur == SyntaxKind.OpenParenToken)
        {
            // implicit_row: '(' expr_list ',' a_expr ')', so at least two expressions.
            EatToken();
            int list = LrMark();
            ParseExpr(0, ExprFlags.None);
            rightCount = 1;
            if (_cur != SyntaxKind.CommaToken)
            {
                SyntaxError();
            }

            while (_cur == SyntaxKind.CommaToken)
            {
                EatToken();
                ParseExpr(0, ExprFlags.None);
                rightCount++;
                if (_cur == SyntaxKind.CommaToken)
                {
                    LrReduce(list);
                }
            }

            Expect(SyntaxKind.CloseParenToken);
        }
        else
        {
            SyntaxError();
            return default;
        }

        LrReduce(r);

        // CHK-13-01, CHK-13-02: bison reduces without reading on, so these come before the next token.
        if (left.Count != 2)
        {
            Check(ParseErrorCode.OverlapsLeftParameters, Trigger.LastShifted, left.FirstToken);
        }
        else if (rightCount != 2)
        {
            Check(ParseErrorCode.OverlapsRightParameters, Trigger.LastShifted, rightFirst);
        }

        LrReduce(m);

        // overlaps(...) at OVERLAPS, with the expressions of both rows as arguments: the first of them that has a
        // location decides, and those of the left row stand left of OVERLAPS.
        return new Operand(OperandKind.Other, 0, left.FirstToken, left.Elements >= 0 ? left.Elements : _tokens[overlaps].Start);
    }

    /// <summary>gram.y: a_expr (UNIQUE …), opt_unique_null_treatment (DP-13-10, CHK-13-03).</summary>
    private void ParseUniquePredicate(int m)
    {
        int unique = EatToken();
        int q = LrMark();
        if (_cur == SyntaxKind.NullsKeyword)
        {
            EatToken();
            TryEat(SyntaxKind.NotKeyword);
            Expect(SyntaxKind.DistinctKeyword);
        }

        LrReduce(q);
        if (_cur != SyntaxKind.OpenParenToken)
        {
            SyntaxError();
            return;
        }

        ParseSelectOperand();
        Check(ParseErrorCode.UniquePredicateNotImplemented, Trigger.LastShifted, unique);
        LrReduce(m);
    }

    /// <summary>gram.y: qual_Op (OPERATOR '(' any_operator ')').</summary>
    private void ParseOperatorSyntax()
    {
        int m = LrMark();
        EatToken();
        Expect(SyntaxKind.OpenParenToken);
        ParseAnyOperator();
        Expect(SyntaxKind.CloseParenToken);
        LrReduce(m);
    }

    /// <summary>gram.y: any_operator, all_Op, MathOp. An operator, possibly qualified by schema names.</summary>
    private void ParseAnyOperator()
    {
        if (!EnterRecursion())
        {
            return;
        }

        int m = LrMark();
        if (ParserKinds.IsColId(_cur))
        {
            EatToken();
            Expect(SyntaxKind.DotToken);
            ParseAnyOperator();
            LrReduce(m);
        }
        else if (_cur is SyntaxKind.OperatorToken or SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.AsteriskToken
            or SyntaxKind.SlashToken or SyntaxKind.PercentToken or SyntaxKind.CaretToken or SyntaxKind.LessThanToken
            or SyntaxKind.GreaterThanToken or SyntaxKind.EqualsToken or SyntaxKind.LessEqualsToken or SyntaxKind.GreaterEqualsToken
            or SyntaxKind.NotEqualsToken)
        {
            EatToken();
        }
        else
        {
            SyntaxError();
        }

        LeaveRecursion();
    }

    /// <summary>An any_name: its first and last token and the number of its parts.</summary>
    private readonly record struct AnyName(int First, int Last, int Names);

    /// <summary>gram.y: any_name, attrs, attr_name.</summary>
    private AnyName ParseAnyName()
    {
        int m = LrMark();
        int first = _pos;
        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return new AnyName(first, first, 0);
        }

        EatToken();
        int names = 1;
        while (_cur == SyntaxKind.DotToken)
        {
            EatToken();
            if (ParserKinds.IsColLabel(_cur))
            {
                EatToken();
                names++;
            }
            else
            {
                SyntaxError();
            }

            LrReduce(m + 1);    // attrs
        }

        LrReduce(m);
        return new AnyName(first, _last, names);
    }
}
