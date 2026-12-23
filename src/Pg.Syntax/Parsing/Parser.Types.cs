using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>Type names (docs/grammar-spec/chunk-12.md, DP-12-20 to DP-12-26).</content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: Typename, opt_array_bounds. <c>[</c> after a type always belongs to it; after ARRAY at most one pair
    /// of brackets follows, and it needs its number (DP-12-20).
    /// </summary>
    /// <param name="closed">Whether the type ends in <c>ARRAY [ number ]</c>: then bison completes it without reading on.</param>
    private TypeNameSyntax ParseTypename(out bool closed)
    {
        int m = LrMark();
        int setof = EatOptional(SyntaxKind.SetofKeyword);
        SimpleTypeNameSyntax type = ParseSimpleTypename(out _);
        ArraySuffix array = ParseArraySuffix();
        closed = array.Closed;
        LrReduce(m);
        return new TypeNameSyntax(_tree, setof, type, array.Keyword, array.Bounds);
    }

    /// <summary>The array part of a Typename.</summary>
    /// <param name="Closed">Whether it is <c>ARRAY [ number ]</c>, after which nothing of the type can follow.</param>
    private readonly record struct ArraySuffix(int Keyword, ArrayBoundSyntax[] Bounds, bool Closed);

    /// <summary>The array part of a Typename, after its SimpleTypename.</summary>
    private ArraySuffix ParseArraySuffix()
    {
        if (_cur == SyntaxKind.ArrayKeyword)
        {
            int keyword = Eat();
            return _cur == SyntaxKind.OpenBracketToken
                ? new ArraySuffix(
                    keyword, [new ArrayBoundSyntax(_tree, Eat(), Expect(SyntaxKind.IntegerLiteralToken), Expect(SyntaxKind.CloseBracketToken))], true)
                : new ArraySuffix(keyword, [], false);
        }

        int mark = LrMark();
        LrReduce(mark);         // opt_array_bounds: EMPTY
        if (_cur != SyntaxKind.OpenBracketToken)
        {
            return new ArraySuffix(TokenHandle.None, [], false);
        }

        NodeListMark bounds = BeginNodes();
        do
        {
            Add(new ArrayBoundSyntax(_tree, Eat(), EatOptional(SyntaxKind.IntegerLiteralToken), Expect(SyntaxKind.CloseBracketToken)));
            LrReduce(mark);
        }
        while (_cur == SyntaxKind.OpenBracketToken);
        return new ArraySuffix(TokenHandle.None, TakeNodes<ArrayBoundSyntax>(bounds), false);
    }

    /// <summary>
    /// gram.y: SimpleTypename, GenericType, ConstInterval, opt_type_modifiers. A type keyword with its own form, or
    /// any other type name with attributes and modifiers (DP-12-22).
    /// </summary>
    /// <param name="closed">
    /// Whether bison completes the type without reading on: it ends in a word or a parenthesis after which nothing of
    /// the type can follow.
    /// </param>
    private SimpleTypeNameSyntax ParseSimpleTypename(out bool closed)
    {
        int m = LrMark();
        if (_cur == SyntaxKind.IntervalKeyword)
        {
            // ConstInterval opt_interval | ConstInterval '(' Iconst ')': after a precision no fields follow (DP-12-23).
            int interval = Eat();
            TypeModifiersSyntax? precision = ParseOptLength();
            closed = precision is not null;
            IntervalQualifierSyntax? qualifier = precision is null ? ParseOptInterval(out _, out closed) : null;
            LrReduce(m);
            return new IntervalTypeNameSyntax(_tree, interval, precision, qualifier);
        }

        if (ParseKeywordTypename(m, out closed) is { } keywordType)
        {
            return keywordType;
        }

        if (!ParserKinds.IsTypeFunctionName(_cur))
        {
            SyntaxError();
            return new MissingSimpleTypeNameSyntax(_tree, MissingPlaceholder());
        }

        // GenericType: type_function_name [attrs] opt_type_modifiers
        int name = EatName();
        IndirectionSyntax[] indirection = [];
        if (_cur == SyntaxKind.DotToken)
        {
            int attrs = LrMark();
            NodeListMark parts = BeginNodes();
            do
            {
                Add(new FieldSelectionSyntax(_tree, Eat(), ExpectColLabel()));
                LrReduce(attrs);
            }
            while (_cur == SyntaxKind.DotToken);
            indirection = TakeNodes<IndirectionSyntax>(parts);
        }

        TypeModifiersSyntax? modifiers = ParseOptTypeModifiers();
        closed = modifiers is not null;
        LrReduce(m);
        return name < 0 && indirection.Length == 0 && modifiers is null
            ? new MissingSimpleTypeNameSyntax(_tree, name)
            : new GenericTypeNameSyntax(_tree, name, indirection, modifiers);
    }

    /// <summary>gram.y: opt_type_modifiers. <c>(</c> after a type name is always its modifiers.</summary>
    private TypeModifiersSyntax? ParseOptTypeModifiers()
    {
        int q = LrMark();
        TypeModifiersSyntax? modifiers = _cur == SyntaxKind.OpenParenToken ? ParseTypeModifiers() : null;
        LrReduce(q);
        return modifiers;
    }

    /// <summary>The parentheses of a type and the expressions in them.</summary>
    private TypeModifiersSyntax ParseTypeModifiers()
    {
        int open = Eat();
        ExprList list = ParseExprList();
        return new TypeModifiersSyntax(_tree, open, list.Nodes, list.Separators, Expect(SyntaxKind.CloseParenToken));
    }

    /// <summary>
    /// gram.y: Numeric, opt_float, Bit, ConstBit, BitWithLength, BitWithoutLength, Character, ConstCharacter,
    /// CharacterWithLength, CharacterWithoutLength, character, opt_varying, ConstDatetime, opt_timezone, JsonType,
    /// ConstTypename. The types that begin with their own keyword, closed at <paramref name="m"/> + 1. Returns
    /// null, with nothing shifted, if the current token begins none of them.
    /// </summary>
    /// <param name="closed">Whether bison completes the type without reading on.</param>
    private SimpleTypeNameSyntax? ParseKeywordTypename(int m, out bool closed)
    {
        closed = false;
        switch (_cur)
        {
            case SyntaxKind.IntKeyword:
            case SyntaxKind.IntegerKeyword:
            case SyntaxKind.SmallintKeyword:
            case SyntaxKind.BigintKeyword:
            case SyntaxKind.RealKeyword:
            case SyntaxKind.BooleanKeyword:
                closed = true;
                return new NumericTypeNameSyntax(_tree, Eat(), TokenHandle.None, null);

            case SyntaxKind.JsonKeyword:
                closed = true;
                return new JsonTypeNameSyntax(_tree, Eat());

            case SyntaxKind.FloatKeyword:
                {
                    int keyword = Eat();
                    int q = LrMark();
                    int number = Peek() == SyntaxKind.IntegerLiteralToken && _cur == SyntaxKind.OpenParenToken ? _pos + 1 : -1;
                    TypeModifiersSyntax? precision = ParseOptLength();
                    closed = precision is not null;

                    // CHK-12-07, CHK-12-08: bison reduces opt_float without reading on.
                    if (number >= 0 && _tokens[number].Aux < 1)
                    {
                        Check(ParseErrorCode.FloatPrecisionTooSmall, Trigger.LastShifted, number);
                    }
                    else if (number >= 0 && _tokens[number].Aux > 53)
                    {
                        Check(ParseErrorCode.FloatPrecisionTooLarge, Trigger.LastShifted, number);
                    }

                    LrReduce(q);
                    LrReduce(m);
                    return new NumericTypeNameSyntax(_tree, keyword, TokenHandle.None, precision);
                }

            case SyntaxKind.DoubleKeyword when Peek() == SyntaxKind.PrecisionKeyword:
                {
                    var type = new NumericTypeNameSyntax(_tree, Eat(), Expect(SyntaxKind.PrecisionKeyword), null);
                    LrReduce(m);
                    closed = true;
                    return type;
                }

            case SyntaxKind.DecimalKeyword:
            case SyntaxKind.DecKeyword:
            case SyntaxKind.NumericKeyword:
                {
                    var type = new NumericTypeNameSyntax(_tree, Eat(), TokenHandle.None, ParseOptTypeModifiers());
                    closed = type.Modifiers is not null;
                    LrReduce(m);
                    return type;
                }

            case SyntaxKind.BitKeyword:
                {
                    var type = new BitTypeNameSyntax(_tree, Eat(), ParseOptVarying(), _cur == SyntaxKind.OpenParenToken ? ParseTypeModifiers() : null);
                    closed = type.Modifiers is not null;
                    LrReduce(m);
                    return type;
                }

            case SyntaxKind.CharacterKeyword:
            case SyntaxKind.CharKeyword:
            case SyntaxKind.NcharKeyword:
            case SyntaxKind.NationalKeyword:
                {
                    int national = EatOptional(SyntaxKind.NationalKeyword);
                    int keyword = national == TokenHandle.None ? Eat() : ExpectOneOf(SyntaxKind.CharacterKeyword, SyntaxKind.CharKeyword);
                    int varying = ParseOptVarying();
                    LrReduce(m);        // character
                    TypeModifiersSyntax? length = ParseOptLength();
                    closed = length is not null;
                    LrReduce(m);
                    return new CharacterTypeNameSyntax(_tree, national, keyword, varying, length);
                }

            case SyntaxKind.VarcharKeyword:
                {
                    var type = new CharacterTypeNameSyntax(_tree, TokenHandle.None, Eat(), TokenHandle.None, ParseOptLength());
                    closed = type.Modifiers is not null;
                    LrReduce(m);
                    return type;
                }

            case SyntaxKind.TimeKeyword:
            case SyntaxKind.TimestampKeyword:
                {
                    // ConstDatetime: only WITH and WITHOUT before TIME belong to the type (DP-12-24).
                    int keyword = Eat();
                    TypeModifiersSyntax? precision = ParseOptLength();
                    int zoneMark = LrMark();
                    int with = TokenHandle.None;
                    int time = TokenHandle.None;
                    int zone = TokenHandle.None;
                    if (_cur is ParserKinds.WithLa or ParserKinds.WithoutLa)
                    {
                        closed = true;
                        with = Eat();
                        time = Expect(SyntaxKind.TimeKeyword);
                        zone = Expect(SyntaxKind.ZoneKeyword);
                    }

                    LrReduce(zoneMark);
                    LrReduce(m);
                    return new DateTimeTypeNameSyntax(_tree, keyword, precision, with, time, zone);
                }

            default:
                return null;
        }
    }

    /// <summary>gram.y: opt_varying. VARYING after a character or bit type is always taken (DP-12-25).</summary>
    private int ParseOptVarying()
    {
        int q = LrMark();
        int varying = EatOptional(SyntaxKind.VaryingKeyword);
        LrReduce(q);
        return varying;
    }

    /// <summary>The optional <c>'(' Iconst ')'</c> of the types and functions with a length or a precision.</summary>
    private TypeModifiersSyntax? ParseOptLength() => _cur != SyntaxKind.OpenParenToken
        ? null
        : new TypeModifiersSyntax(
            _tree, Eat(), [new LiteralExpressionSyntax(_tree, Expect(SyntaxKind.IntegerLiteralToken))], [], Expect(SyntaxKind.CloseParenToken));

    /// <summary>The fields of an interval qualifier, as far as a check asks about them.</summary>
    private enum IntervalFields : byte
    {
        None,

        /// <summary>HOUR, MINUTE or HOUR TO MINUTE: what a time zone's interval may have.</summary>
        HourOrMinute,

        Other,
    }

    /// <summary>
    /// gram.y: opt_interval, interval_second. TO after a field is always taken (DP-12-23, DP-13-29).
    /// </summary>
    /// <param name="closed">
    /// Whether bison completes the qualifier without reading on: it ends in a word after which nothing of the
    /// qualifier can follow (MONTH, the second field of a range but SECOND, or a precision).
    /// </param>
    private IntervalQualifierSyntax? ParseOptInterval(out IntervalFields fields, out bool closed)
    {
        int q = LrMark();
        fields = IntervalFields.None;
        closed = false;
        IntervalQualifierSyntax? qualifier = null;
        SyntaxKind firstKind = _cur;
        if (firstKind is SyntaxKind.YearKeyword or SyntaxKind.MonthKeyword or SyntaxKind.DayKeyword or SyntaxKind.HourKeyword
            or SyntaxKind.MinuteKeyword or SyntaxKind.SecondKeyword)
        {
            TypeModifiersSyntax? precision = null;
            int to = TokenHandle.None;
            int last = TokenHandle.None;
            int first;
            fields = firstKind is SyntaxKind.HourKeyword or SyntaxKind.MinuteKeyword ? IntervalFields.HourOrMinute : IntervalFields.Other;
            if (firstKind == SyntaxKind.SecondKeyword)
            {
                first = ParseIntervalSecond(out precision);
                closed = precision is not null;
            }
            else
            {
                first = Eat();
                closed = firstKind == SyntaxKind.MonthKeyword;
                if (!closed && _cur == SyntaxKind.ToKeyword)
                {
                    to = Eat();
                    if (firstKind == SyntaxKind.YearKeyword)
                    {
                        last = Expect(SyntaxKind.MonthKeyword);
                        closed = true;
                    }
                    else if ((_cur == SyntaxKind.HourKeyword && firstKind == SyntaxKind.DayKeyword)
                        || (_cur == SyntaxKind.MinuteKeyword && firstKind != SyntaxKind.MinuteKeyword))
                    {
                        last = Eat();
                        closed = true;
                    }
                    else
                    {
                        fields = IntervalFields.Other;
                        last = ParseIntervalSecond(out precision);
                        closed = precision is not null;
                    }
                }
            }

            qualifier = new IntervalQualifierSyntax(_tree, first, to, last, precision);
        }

        LrReduce(q);
        return qualifier;
    }

    /// <summary>gram.y: interval_second. SECOND with an optional precision. Returns the handle of SECOND.</summary>
    private int ParseIntervalSecond(out TypeModifiersSyntax? precision)
    {
        int m = LrMark();
        int second = Expect(SyntaxKind.SecondKeyword);
        precision = ParseOptLength();
        LrReduce(m);
        return second;
    }

    /// <summary>
    /// gram.y: AexprConst (ConstTypename Sconst, ConstInterval Sconst opt_interval, ConstInterval '(' Iconst ')'
    /// Sconst). A literal that begins with a type keyword; the caller has seen that the keyword and the token
    /// after it commit to one (DP-13-31).
    /// </summary>
    private TypedLiteralExpressionSyntax ParseTypedLiteral(int m)
    {
        SimpleTypeNameSyntax type;
        IntervalQualifierSyntax? qualifier = null;
        int text;
        if (_cur == SyntaxKind.IntervalKeyword)
        {
            type = new IntervalTypeNameSyntax(_tree, Eat(), ParseOptLength(), null);
            text = Expect(SyntaxKind.StringLiteralToken);
            if (((IntervalTypeNameSyntax)type).Precision is null)
            {
                qualifier = ParseOptInterval(out _, out _);
            }
        }
        else
        {
            type = ParseKeywordTypename(m, out _) ?? new MissingSimpleTypeNameSyntax(_tree, MissingPlaceholder());
            text = Expect(SyntaxKind.StringLiteralToken);
        }

        LrReduce(m);
        return new TypedLiteralExpressionSyntax(_tree, type, text, qualifier);
    }
}
