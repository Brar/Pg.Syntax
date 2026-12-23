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

    /// <summary>An operand: its node, and what later decisions and checks need to know about it.</summary>
    /// <param name="Count">For a row or a list: the number of expressions.</param>
    /// <param name="FirstToken">The first token: gram.y's <c>@1</c> of the expression.</param>
    /// <param name="Location">
    /// What PostgreSQL's <c>exprLocation</c> gives for the node: a UTF-16 offset, or -1 where PostgreSQL knows none.
    /// It is often not the first token: parentheses do not count, and a subscripted value has no location.
    /// </param>
    /// <param name="Elements">For a row: the location of its first expression that has one, or -1.</param>
    private readonly record struct Operand(ExpressionSyntax Node, OperandKind Kind, int Count, int FirstToken, int Location, int Elements = -1);

    /// <summary>A c_expr whose location is its first token.</summary>
    private Operand Primary(ExpressionSyntax node, int first) => new(node, OperandKind.Primary, 0, first, _tokens[first].Start);

    /// <summary>A c_expr for which PostgreSQL knows no location (A_Indirection and some JSON nodes).</summary>
    private static Operand Unlocated(ExpressionSyntax node, int first) => new(node, OperandKind.Primary, 0, first, -1);

    /// <summary>An expression whose location is its first token: one that begins with its operator.</summary>
    private Operand Prefixed(ExpressionSyntax node, int first) => new(node, OperandKind.Other, 0, first, _tokens[first].Start);

    /// <summary>What stands for an operand where none can be parsed. An error has been reported.</summary>
    private Operand MissingOperand() => new(MissingExpression(), OperandKind.Other, 0, _pos, -1);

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
            return MissingOperand();
        }

        int m = LrMark();
        Operand operand = ParseOperand(m, flags & ExprFlags.Restricted);
        operand = ParseOperators(m, operand, minLevel, flags);
        LeaveRecursion();
        return operand;
    }

    /// <summary>gram.y: a_expr. An expression of any kind.</summary>
    private ExpressionSyntax ParseAExpr() => ParseExpr(0, ExprFlags.None).Node;

    /// <summary>gram.y: b_expr. An expression where the boolean operators and tests would be ambiguous.</summary>
    private ExpressionSyntax ParseBExpr() => ParseExpr(0, ExprFlags.Restricted).Node;

    /// <summary>
    /// gram.y: a_expr, b_expr (the prefix operators and the primary), row. The level of a prefix operator's operand
    /// does not depend on the caller (DP-13-02).
    /// </summary>
    private Operand ParseOperand(int m, ExprFlags flags)
    {
        bool restricted = (flags & ExprFlags.Restricted) != 0;
        int first = _pos;
        ExpressionSyntax node;
        switch (_cur)
        {
            case SyntaxKind.PlusToken:
            case SyntaxKind.MinusToken:
                // %prec UMINUS: only a type cast binds into the operand.
                int sign = Eat();
                Operand signed = ParseExpr(LevelUnaryOperand, flags);
                LrReduce(m);
                node = new PrefixUnaryExpressionSyntax(_tree, sign, null, signed.Node);

                // OFFSET and FETCH take a sign before one number where they take no other expression (DP-11-11).
                return signed.Kind == OperandKind.Primary && signed.FirstToken == _last
                    && _tokens[_last].Kind is SyntaxKind.IntegerLiteralToken or SyntaxKind.NumericLiteralToken
                    ? new Operand(node, OperandKind.SignedNumber, 0, first, _tokens[first].Start)
                    : Prefixed(node, first);

            case SyntaxKind.OperatorToken:
                // qual_Op a_expr %prec Op
                node = new PrefixUnaryExpressionSyntax(_tree, Eat(), null, ParseExpr(LevelOp + 1, flags).Node);
                LrReduce(m);
                return Prefixed(node, first);

            case SyntaxKind.OperatorKeyword when Peek() == SyntaxKind.OpenParenToken:
                // At the start of an operand, OPERATOR ( is always the operator syntax (PREC-13-23).
                node = new PrefixUnaryExpressionSyntax(_tree, TokenHandle.None, ParseOperatorSyntax(), ParseExpr(LevelOp + 1, flags).Node);
                LrReduce(m);
                return Prefixed(node, first);

            case SyntaxKind.NotKeyword when !restricted:
            case ParserKinds.NotLa when !restricted:
                // NOT a_expr, and NOT_LA a_expr %prec NOT: the operand takes everything but AND and OR.
                node = new PrefixUnaryExpressionSyntax(_tree, Eat(), null, ParseExpr(LevelIs, ExprFlags.None).Node);
                LrReduce(m);
                return Prefixed(node, first);

            case SyntaxKind.UniqueKeyword when !restricted:
                return Prefixed(ParseUniquePredicate(m), first);

            case SyntaxKind.DefaultKeyword when !restricted:
                return Prefixed(new DefaultExpressionSyntax(_tree, Eat()), first);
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
                if (!IsAllowed())
                {
                    SyntaxError();
                    if (!_recovering || _stopped)
                    {
                        break;
                    }
                }

                pending = 0;        // in a faulty statement a = b = c is (a = b) = c
                if (level < minLevel)
                {
                    break;
                }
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
            ExpressionSyntax left = operand.Node;
            ExpressionSyntax node;
            pending = 0;
            switch (kind)
            {
                case SyntaxKind.ColonColonToken:
                    node = new TypeCastExpressionSyntax(_tree, left, Eat(), ParseTypename(out _));
                    LrReduce(m);
                    break;

                case SyntaxKind.CollateKeyword:
                    if (target && !ParserKinds.IsColId(Peek()))
                    {
                        return operand;
                    }

                    node = new CollateExpressionSyntax(_tree, left, Eat(), ParseAnyName().Node);
                    LrReduce(m);
                    location = operand.Location;    // CollateClause: its argument's, and nothing else
                    break;

                case SyntaxKind.AtKeyword:
                    {
                        SyntaxKind next = Peek();
                        if (next == SyntaxKind.LocalKeyword)
                        {
                            node = new AtLocalExpressionSyntax(_tree, left, Eat(), Expect(SyntaxKind.LocalKeyword));
                            LrReduce(m);
                            location = operand.Location;    // timezone(value), without a location of its own
                            break;
                        }

                        if (target && next != SyntaxKind.TimeKeyword)
                        {
                            return operand;
                        }

                        int at = Eat();
                        int time = Expect(SyntaxKind.TimeKeyword);
                        int zoneKeyword = Expect(SyntaxKind.ZoneKeyword);
                        Operand zone = ParseExpr(LevelAt + 1, ExprFlags.None);
                        node = new AtTimeZoneExpressionSyntax(_tree, left, at, time, zoneKeyword, zone.Node);
                        LrReduce(m);

                        // timezone(zone, value) at AT: the zone is the first argument, and it stands right of AT.
                        if (zone.Location >= 0)
                        {
                            location = operatorStart;
                        }

                        break;
                    }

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
                    {
                        int token = Eat();
                        if (!restricted && IsSubType(_cur))
                        {
                            node = ParseQuantified(m, left, TokenHandle.None, token, null);
                        }
                        else
                        {
                            node = new BinaryExpressionSyntax(_tree, left, token, null, ParseExpr(level + 1, inner).Node);
                            LrReduce(m);
                            if (level == LevelComparison)
                            {
                                pending = LevelComparison;
                            }
                        }

                        break;
                    }

                case SyntaxKind.OperatorKeyword:
                    {
                        if (target && Peek() != SyntaxKind.OpenParenToken)
                        {
                            return operand;
                        }

                        QualifiedOperatorSyntax qualified = ParseOperatorSyntax();
                        if (!restricted && IsSubType(_cur))
                        {
                            node = ParseQuantified(m, left, TokenHandle.None, TokenHandle.None, qualified);
                        }
                        else
                        {
                            node = new BinaryExpressionSyntax(_tree, left, TokenHandle.None, qualified, ParseExpr(LevelOp + 1, inner).Node);
                            LrReduce(m);
                        }

                        break;
                    }

                case SyntaxKind.LikeKeyword:
                case SyntaxKind.IlikeKeyword:
                    {
                        SyntaxKind next = Peek();
                        if (target && !IsSubType(next) && !IsAExprStart(next))
                        {
                            return operand;
                        }

                        int like = Eat();
                        if (IsSubType(_cur))
                        {
                            node = ParseQuantified(m, left, TokenHandle.None, like, null);
                        }
                        else
                        {
                            node = ParsePatternAndEscape(left, TokenHandle.None, like, TokenHandle.None);
                            LrReduce(m);
                            pending = LevelLike;
                        }

                        break;
                    }

                case ParserKinds.NotLa:
                    {
                        // NOT_LA is NOT before BETWEEN, IN, LIKE, ILIKE or SIMILAR.
                        int not = Eat();
                        switch (_cur)
                        {
                            case SyntaxKind.SimilarKeyword:
                                node = ParsePatternAndEscape(left, not, Eat(), Expect(SyntaxKind.ToKeyword));
                                LrReduce(m);
                                pending = LevelLike;
                                break;
                            case SyntaxKind.BetweenKeyword:
                                node = ParseBetween(left, not);
                                LrReduce(m);
                                pending = LevelLike;
                                break;
                            case SyntaxKind.InKeyword:
                                node = ParseIn(left, not);
                                LrReduce(m);
                                break;
                            default:
                                int like = ExpectOneOf(SyntaxKind.LikeKeyword, SyntaxKind.IlikeKeyword);
                                if (IsSubType(_cur))
                                {
                                    LrReduce(m + 1);    // subquery_Op: NOT_LA LIKE
                                    node = ParseQuantified(m, left, not, like, null);
                                }
                                else
                                {
                                    node = ParsePatternAndEscape(left, not, like, TokenHandle.None);
                                    LrReduce(m);
                                    pending = LevelLike;
                                }

                                break;
                        }

                        break;
                    }

                case SyntaxKind.SimilarKeyword:
                    if (Peek() != SyntaxKind.ToKeyword && (target || (flags & ExprFlags.StopAtSimilar) != 0))
                    {
                        return operand;
                    }

                    node = ParsePatternAndEscape(left, TokenHandle.None, Eat(), Expect(SyntaxKind.ToKeyword));
                    LrReduce(m);
                    pending = LevelLike;
                    break;

                case SyntaxKind.BetweenKeyword:
                    if (target && FollowsTargetExpression(Peek()))
                    {
                        return operand;
                    }

                    node = ParseBetween(left, TokenHandle.None);
                    LrReduce(m);
                    pending = LevelLike;
                    break;

                case SyntaxKind.InKeyword:
                    if (target && Peek() != SyntaxKind.OpenParenToken)
                    {
                        return operand;
                    }

                    node = ParseIn(left, TokenHandle.None);
                    LrReduce(m);
                    break;

                case SyntaxKind.IsKeyword:
                    if (target && !IsAfterIs(Peek()))
                    {
                        return operand;
                    }

                    node = ParseIs(left, restricted, inner);
                    switch (node)
                    {
                        case IsDistinctFromExpressionSyntax:
                            pending = LevelIs;
                            break;
                        case IsJsonExpressionSyntax:
                            // JsonIsPredicate is made with @1, the first token of the whole operand.
                            location = _tokens[operand.FirstToken].Start;
                            break;
                    }

                    LrReduce(m);
                    break;

                case SyntaxKind.IsnullKeyword:
                case SyntaxKind.NotnullKeyword:
                    node = new NullTestExpressionSyntax(_tree, left, Eat());
                    LrReduce(m);
                    break;

                default:
                    // AND and OR
                    if (target && !IsAExprStart(Peek()))
                    {
                        return operand;
                    }

                    node = new BinaryExpressionSyntax(_tree, left, Eat(), null, ParseExpr(level + 1, ExprFlags.None).Node);
                    LrReduce(m);
                    break;
            }

            if (location == LeftmostOfOperandAndOperator)
            {
                location = operand.Location >= 0 ? operand.Location : operatorStart;
            }

            operand = new Operand(node, OperandKind.Other, 0, operand.FirstToken, location);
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

    /// <summary>
    /// gram.y: a_expr, b_expr (the IS forms), unicode_normal_form, json_predicate_type_constraint,
    /// json_key_uniqueness_constraint_opt (DP-13-06).
    /// </summary>
    private ExpressionSyntax ParseIs(ExpressionSyntax operand, bool restricted, ExprFlags inner)
    {
        int isKeyword = Eat();
        int not = EatOptional(SyntaxKind.NotKeyword);
        switch (_cur)
        {
            case SyntaxKind.DistinctKeyword:
                return new IsDistinctFromExpressionSyntax(
                    _tree, operand, isKeyword, not, Eat(), Expect(SyntaxKind.FromKeyword), ParseExpr(LevelIs + 1, inner).Node);

            case SyntaxKind.DocumentKeyword:
            case SyntaxKind.NullKeyword when !restricted:
            case SyntaxKind.TrueKeyword when !restricted:
            case SyntaxKind.FalseKeyword when !restricted:
            case SyntaxKind.UnknownKeyword when !restricted:
                return new IsExpressionSyntax(_tree, operand, isKeyword, not, Eat());

            case SyntaxKind.NormalizedKeyword when !restricted:
                return new IsNormalizedExpressionSyntax(_tree, operand, isKeyword, not, TokenHandle.None, Eat());

            case SyntaxKind.NfcKeyword when !restricted:
            case SyntaxKind.NfdKeyword when !restricted:
            case SyntaxKind.NfkcKeyword when !restricted:
            case SyntaxKind.NfkdKeyword when !restricted:
                return new IsNormalizedExpressionSyntax(_tree, operand, isKeyword, not, Eat(), Expect(SyntaxKind.NormalizedKeyword));

            case SyntaxKind.JsonKeyword when !restricted:
                {
                    // json_predicate_type_constraint: the type word is always taken (PREC-13-24).
                    int q = LrMark();
                    int json = Eat();
                    int type = _cur is SyntaxKind.ValueKeyword or SyntaxKind.ArrayKeyword or SyntaxKind.ObjectKeyword or SyntaxKind.ScalarKeyword
                        ? Eat() : TokenHandle.None;
                    LrReduce(q);
                    return new IsJsonExpressionSyntax(_tree, operand, isKeyword, not, json, type, ParseJsonKeyUniqueness());
                }

            default:
                SyntaxError();
                return new IsExpressionSyntax(_tree, operand, isKeyword, not, Missing(SyntaxKind.NullKeyword));
        }
    }

    /// <summary>The pattern of LIKE, ILIKE or SIMILAR TO and its optional ESCAPE, which is always taken (DP-13-04).</summary>
    private LikeExpressionSyntax ParsePatternAndEscape(ExpressionSyntax operand, int not, int like, int to)
    {
        ExpressionSyntax pattern = ParseExpr(LevelLike + 1, ExprFlags.None).Node;
        return _cur == SyntaxKind.EscapeKeyword
            ? new LikeExpressionSyntax(_tree, operand, not, like, to, pattern, Eat(), ParseExpr(LevelLike + 1, ExprFlags.None).Node)
            : new LikeExpressionSyntax(_tree, operand, not, like, to, pattern, TokenHandle.None, null);
    }

    /// <summary>gram.y: a_expr (BETWEEN), opt_asymmetric. The lower bound is a b_expr (DP-13-05).</summary>
    private BetweenExpressionSyntax ParseBetween(ExpressionSyntax operand, int not)
    {
        int between = Eat();
        int q = LrMark();
        int symmetry = TokenHandle.None;
        if (_cur is SyntaxKind.SymmetricKeyword or SyntaxKind.AsymmetricKeyword)
        {
            symmetry = Eat();
        }
        else
        {
            LrReduce(q);        // opt_asymmetric: EMPTY
        }

        return new BetweenExpressionSyntax(
            _tree, operand, not, between, symmetry, ParseBExpr(), Expect(SyntaxKind.AndKeyword), ParseExpr(LevelLike + 1, ExprFlags.None).Node);
    }

    /// <summary>gram.y: a_expr (IN), in_expr. A select in parentheses or a list of expressions (DP-13-08).</summary>
    private ExpressionSyntax ParseIn(ExpressionSyntax operand, int not)
    {
        int inKeyword = Eat();
        if (_cur != SyntaxKind.OpenParenToken)
        {
            SyntaxError();
        }
        else
        {
            switch (ParseParen(ParenMode.InList, out _))
            {
                case ParenKind.Subquery:
                    return new InSubqueryExpressionSyntax(_tree, operand, not, inKeyword, (ParenthesizedQuerySyntax)_parenSelect.Query);
                case ParenKind.List:
                    return new InListExpressionSyntax(_tree, operand, not, inKeyword, _parenList.Open, _parenList.Values.Nodes, _parenList.Values.Separators, _parenList.Close);
            }
        }

        return new InListExpressionSyntax(
            _tree, operand, not, inKeyword, Missing(SyntaxKind.OpenParenToken), [], [], Missing(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: a_expr (a_expr subquery_Op sub_type …), sub_type. The operator is shifted and closed as subquery_Op
    /// at <paramref name="m"/> + 2 (DP-13-03).
    /// </summary>
    private ExpressionSyntax ParseQuantified(int m, ExpressionSyntax left, int not, int token, QualifiedOperatorSyntax? qualified)
    {
        int quantifier = Eat();         // ANY, SOME or ALL
        if (_cur != SyntaxKind.OpenParenToken)
        {
            SyntaxError();
        }
        else
        {
            ParenKind kind = ParseParen(ParenMode.QuantArg, out _);
            LrReduce(m);
            switch (kind)
            {
                case ParenKind.Subquery:
                    return new QuantifiedSubqueryComparisonExpressionSyntax(
                        _tree, left, not, token, qualified, quantifier, (ParenthesizedQuerySyntax)_parenSelect.Query);
                case ParenKind.List:
                    return new QuantifiedComparisonExpressionSyntax(
                        _tree, left, not, token, qualified, quantifier, _parenList.Open, _parenList.Values.Nodes[0], _parenList.Close);
            }
        }

        return new QuantifiedComparisonExpressionSyntax(
            _tree, left, not, token, qualified, quantifier, Missing(SyntaxKind.OpenParenToken), MissingExpression(), Missing(SyntaxKind.CloseParenToken));
    }

    /// <summary>gram.y: a_expr (row OVERLAPS row), row. The left row is closed at <paramref name="m"/> + 1 (DP-13-09).</summary>
    private Operand ParseOverlaps(int m, Operand left)
    {
        int overlaps = Eat();
        int r = LrMark();
        int rightFirst = _pos;
        bool isWhole = true;
        RowExpressionSyntax right;
        if (_cur == SyntaxKind.RowKeyword)
        {
            right = ParseExplicitRow(out _);
        }
        else if (_cur == SyntaxKind.OpenParenToken)
        {
            // implicit_row: '(' expr_list ',' a_expr ')', so at least two expressions.
            int open = Eat();
            int list = LrMark();
            NodeListMark values = BeginNodes();
            Add(ParseAExpr());
            if (_cur != SyntaxKind.CommaToken)
            {
                SyntaxError();
                isWhole = false;
                SkipToComma();
            }

            while (EatComma(Element.Expression))
            {
                Add(ParseAExpr());
                if (_cur == SyntaxKind.CommaToken)
                {
                    LrReduce(list);
                }
            }

            Separated<ExpressionSyntax> nodes = TakeSeparated<ExpressionSyntax>(values);
            right = new RowExpressionSyntax(_tree, TokenHandle.None, open, nodes.Nodes, nodes.Separators, Expect(SyntaxKind.CloseParenToken));
        }
        else
        {
            SyntaxError();
            right = MissingRow();
        }

        LrReduce(r);

        // CHK-13-01, CHK-13-02: bison reduces without reading on, so these come before the next token.
        if (left.Count != 2 && !left.Node.ContainsMissing)
        {
            Check(ParseErrorCode.OverlapsLeftParameters, Trigger.LastShifted, left.FirstToken);
        }
        else if (right.Values.Count != 2 && isWhole && !right.ContainsMissing)
        {
            Check(ParseErrorCode.OverlapsRightParameters, Trigger.LastShifted, rightFirst);
        }

        LrReduce(m);

        // overlaps(...) at OVERLAPS, with the expressions of both rows as arguments: the first of them that has a
        // location decides, and those of the left row stand left of OVERLAPS.
        return new Operand(
            new OverlapsExpressionSyntax(_tree, (RowExpressionSyntax)left.Node, overlaps, right),
            OperandKind.Other, 0, left.FirstToken, left.Elements >= 0 ? left.Elements : _tokens[TokenHandle.RawIndex(overlaps)].Start);
    }

    /// <summary>gram.y: a_expr (UNIQUE …), opt_unique_null_treatment (DP-13-10, CHK-13-03).</summary>
    private UniquePredicateExpressionSyntax ParseUniquePredicate(int m)
    {
        int unique = Eat();
        int q = LrMark();
        NullsDistinctClauseSyntax? nulls = null;
        if (_cur == SyntaxKind.NullsKeyword)
        {
            nulls = new NullsDistinctClauseSyntax(_tree, Eat(), EatOptional(SyntaxKind.NotKeyword), Expect(SyntaxKind.DistinctKeyword));
        }

        LrReduce(q);
        if (_cur != SyntaxKind.OpenParenToken)
        {
            SyntaxError();
            return new UniquePredicateExpressionSyntax(_tree, unique, nulls, MissingSubquery());
        }

        var predicate = new UniquePredicateExpressionSyntax(_tree, unique, nulls, ParseSelectWithParens());
        Check(ParseErrorCode.UniquePredicateNotImplemented, Trigger.LastShifted, TokenHandle.RawIndex(unique));
        LrReduce(m);
        return predicate;
    }

    /// <summary>gram.y: qual_Op (OPERATOR '(' any_operator ')').</summary>
    private QualifiedOperatorSyntax ParseOperatorSyntax()
    {
        int m = LrMark();
        int keyword = Eat();
        int open = Expect(SyntaxKind.OpenParenToken);
        AnyOperator name = ParseAnyOperator();
        var node = new QualifiedOperatorSyntax(_tree, keyword, open, name.Qualifiers, name.Operator, Expect(SyntaxKind.CloseParenToken));
        LrReduce(m);
        return node;
    }

    /// <summary>gram.y: any_operator, all_Op, MathOp. An operator, possibly qualified by schema names.</summary>
    private AnyOperator ParseAnyOperator()
    {
        NodeListMark qualifiers = BeginNodes();
        int token = ParseAnyOperatorPart();
        return new AnyOperator(TakeNodes<OperatorQualifierSyntax>(qualifiers), token);
    }

    /// <summary>
    /// The operator itself, or a schema and the rest: the rule is recursive on the right. Adds the schemas to the list
    /// begun last and returns the handle of the operator.
    /// </summary>
    private int ParseAnyOperatorPart()
    {
        if (!EnterRecursion())
        {
            return Missing(SyntaxKind.OperatorToken);
        }

        int m = LrMark();
        int token;
        if (ParserKinds.IsColId(_cur))
        {
            Add(new OperatorQualifierSyntax(_tree, EatName(), Expect(SyntaxKind.DotToken)));
            token = ParseAnyOperatorPart();
            LrReduce(m);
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

        LeaveRecursion();
        return token;
    }

    /// <summary>An any_name: its first and last token, the number of its parts, and its node.</summary>
    private readonly record struct AnyName(int First, int Last, int Names, QualifiedNameSyntax Node);

    /// <summary>An any_operator: the schemas, and the handle of the operator.</summary>
    private readonly record struct AnyOperator(OperatorQualifierSyntax[] Qualifiers, int Operator);

    /// <summary>gram.y: any_name, attrs, attr_name.</summary>
    private AnyName ParseAnyName()
    {
        int m = LrMark();
        int first = _pos;
        if (!ParserKinds.IsColId(_cur))
        {
            SyntaxError();
            return new AnyName(first, first, 0, new QualifiedNameSyntax(_tree, MissingPlaceholder(), []));
        }

        int name = EatName();
        NodeListMark parts = BeginNodes();
        while (_cur == SyntaxKind.DotToken)
        {
            Add(new FieldSelectionSyntax(_tree, Eat(), ExpectColLabel()));
            LrReduce(m + 1);    // attrs
        }

        LrReduce(m);
        IndirectionSyntax[] indirection = TakeNodes<IndirectionSyntax>(parts);
        return new AnyName(first, _last, indirection.Length + 1, new QualifiedNameSyntax(_tree, name, indirection));
    }
}
