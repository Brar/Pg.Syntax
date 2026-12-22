using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>Type names (docs/grammar-spec/chunk-12.md, DP-12-20 to DP-12-26).</content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: Typename, opt_array_bounds. <c>[</c> after a type always belongs to it; after ARRAY at most one pair
    /// of brackets follows, and it needs its number (DP-12-20). Returns whether the type ends in
    /// <c>ARRAY [ number ]</c>: then bison completes it without reading on.
    /// </summary>
    private bool ParseTypename()
    {
        int m = LrMark();
        TryEat(SyntaxKind.SetofKeyword);
        ParseSimpleTypename();
        bool closed = ParseArraySuffix();
        LrReduce(m);
        return closed;
    }

    /// <summary>The array part of a Typename, after its SimpleTypename.</summary>
    private bool ParseArraySuffix()
    {
        if (_cur == SyntaxKind.ArrayKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.OpenBracketToken)
            {
                EatToken();
                Expect(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.CloseBracketToken);
                return true;
            }

            return false;
        }

        int bounds = LrMark();
        LrReduce(bounds);       // opt_array_bounds: EMPTY
        while (_cur == SyntaxKind.OpenBracketToken)
        {
            EatToken();
            TryEat(SyntaxKind.IntegerLiteralToken);
            Expect(SyntaxKind.CloseBracketToken);
            LrReduce(bounds);
        }

        return false;
    }

    /// <summary>
    /// gram.y: SimpleTypename, GenericType, ConstInterval, opt_type_modifiers. A type keyword with its own form, or
    /// any other type name with attributes and modifiers (DP-12-22). Returns whether bison completes the type
    /// without reading on: it ends in a word or a parenthesis after which nothing of the type can follow.
    /// </summary>
    private bool ParseSimpleTypename()
    {
        int m = LrMark();
        bool closed;
        if (_cur == SyntaxKind.IntervalKeyword)
        {
            // ConstInterval opt_interval | ConstInterval '(' Iconst ')': after a precision no fields follow (DP-12-23).
            EatToken();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                Expect(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.CloseParenToken);
                closed = true;
            }
            else
            {
                ParseOptInterval(out closed);
            }

            LrReduce(m);
            return closed;
        }

        if (ParseKeywordTypename(m, out closed))
        {
            return closed;
        }

        if (!ParserKinds.IsTypeFunctionName(_cur))
        {
            SyntaxError();
            return false;
        }

        // GenericType: type_function_name [attrs] opt_type_modifiers
        EatToken();
        if (_cur == SyntaxKind.DotToken)
        {
            int attrs = LrMark();
            do
            {
                EatToken();
                ExpectColLabel();
                LrReduce(attrs);
            }
            while (_cur == SyntaxKind.DotToken);
        }

        closed = ParseOptTypeModifiers();
        LrReduce(m);
        return closed;
    }

    /// <summary>
    /// gram.y: opt_type_modifiers. <c>(</c> after a type name is always its modifiers. Returns whether they are
    /// there.
    /// </summary>
    private bool ParseOptTypeModifiers()
    {
        int q = LrMark();
        bool written = _cur == SyntaxKind.OpenParenToken;
        if (written)
        {
            EatToken();
            ParseExprList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);
        return written;
    }

    /// <summary>
    /// gram.y: Numeric, opt_float, Bit, ConstBit, BitWithLength, BitWithoutLength, Character, ConstCharacter,
    /// CharacterWithLength, CharacterWithoutLength, character, opt_varying, ConstDatetime, opt_timezone, JsonType,
    /// ConstTypename. The types that begin with their own keyword, closed at <paramref name="m"/> + 1. Returns
    /// false, with nothing shifted, if the current token begins none of them.
    /// </summary>
    /// <param name="closed">Whether bison completes the type without reading on.</param>
    private bool ParseKeywordTypename(int m, out bool closed)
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
            case SyntaxKind.JsonKeyword:
                EatToken();
                closed = true;
                return true;

            case SyntaxKind.FloatKeyword:
                {
                    EatToken();
                    int q = LrMark();
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
                        closed = true;
                        EatToken();
                        int precision = _pos;
                        Expect(SyntaxKind.IntegerLiteralToken);
                        Expect(SyntaxKind.CloseParenToken);

                        // CHK-12-07, CHK-12-08: bison reduces opt_float without reading on.
                        if (_tokens[precision].Aux < 1)
                        {
                            Check(ParseErrorCode.FloatPrecisionTooSmall, Trigger.LastShifted, precision);
                        }
                        else if (_tokens[precision].Aux > 53)
                        {
                            Check(ParseErrorCode.FloatPrecisionTooLarge, Trigger.LastShifted, precision);
                        }
                    }

                    LrReduce(q);
                    LrReduce(m);
                    return true;
                }

            case SyntaxKind.DoubleKeyword when Peek() == SyntaxKind.PrecisionKeyword:
                EatToken();
                EatToken();
                LrReduce(m);
                closed = true;
                return true;

            case SyntaxKind.DecimalKeyword:
            case SyntaxKind.DecKeyword:
            case SyntaxKind.NumericKeyword:
                EatToken();
                closed = ParseOptTypeModifiers();
                LrReduce(m);
                return true;

            case SyntaxKind.BitKeyword:
                EatToken();
                ParseOptVarying();
                if (_cur == SyntaxKind.OpenParenToken)
                {
                    closed = true;
                    EatToken();
                    ParseExprList();
                    Expect(SyntaxKind.CloseParenToken);
                }

                LrReduce(m);
                return true;

            case SyntaxKind.CharacterKeyword:
            case SyntaxKind.CharKeyword:
            case SyntaxKind.NcharKeyword:
                EatToken();
                ParseOptVarying();
                LrReduce(m);        // character
                closed = ParseOptLength();
                LrReduce(m);
                return true;

            case SyntaxKind.VarcharKeyword:
                EatToken();
                closed = ParseOptLength();
                LrReduce(m);
                return true;

            case SyntaxKind.NationalKeyword:
                EatToken();
                if (_cur is SyntaxKind.CharacterKeyword or SyntaxKind.CharKeyword)
                {
                    EatToken();
                }
                else
                {
                    SyntaxError();
                }

                ParseOptVarying();
                LrReduce(m);        // character
                closed = ParseOptLength();
                LrReduce(m);
                return true;

            case SyntaxKind.TimeKeyword:
            case SyntaxKind.TimestampKeyword:
                {
                    // ConstDatetime: only WITH and WITHOUT before TIME belong to the type (DP-12-24).
                    EatToken();
                    ParseOptLength();
                    int zone = LrMark();
                    if (_cur is ParserKinds.WithLa or ParserKinds.WithoutLa)
                    {
                        closed = true;
                        EatToken();
                        Expect(SyntaxKind.TimeKeyword);
                        Expect(SyntaxKind.ZoneKeyword);
                    }

                    LrReduce(zone);
                    LrReduce(m);
                    return true;
                }

            default:
                return false;
        }
    }

    /// <summary>gram.y: opt_varying. VARYING after a character or bit type is always taken (DP-12-25).</summary>
    private void ParseOptVarying()
    {
        int q = LrMark();
        TryEat(SyntaxKind.VaryingKeyword);
        LrReduce(q);
    }

    /// <summary>The optional <c>'(' Iconst ')'</c> of the character and time types. Returns whether it is there.</summary>
    private bool ParseOptLength()
    {
        if (_cur != SyntaxKind.OpenParenToken)
        {
            return false;
        }

        EatToken();
        Expect(SyntaxKind.IntegerLiteralToken);
        Expect(SyntaxKind.CloseParenToken);
        return true;
    }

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
    private IntervalFields ParseOptInterval(out bool closed)
    {
        int q = LrMark();
        IntervalFields fields = IntervalFields.Other;
        closed = false;
        switch (_cur)
        {
            case SyntaxKind.YearKeyword:
                EatToken();
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    Expect(SyntaxKind.MonthKeyword);
                    closed = true;
                }

                break;
            case SyntaxKind.MonthKeyword:
                EatToken();
                closed = true;
                break;
            case SyntaxKind.DayKeyword:
                EatToken();
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    if (_cur is SyntaxKind.HourKeyword or SyntaxKind.MinuteKeyword)
                    {
                        EatToken();
                        closed = true;
                    }
                    else
                    {
                        closed = ParseIntervalSecond();
                    }
                }

                break;
            case SyntaxKind.HourKeyword:
                EatToken();
                fields = IntervalFields.HourOrMinute;
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    if (_cur == SyntaxKind.MinuteKeyword)
                    {
                        EatToken();
                        closed = true;
                    }
                    else
                    {
                        fields = IntervalFields.Other;
                        closed = ParseIntervalSecond();
                    }
                }

                break;
            case SyntaxKind.MinuteKeyword:
                EatToken();
                fields = IntervalFields.HourOrMinute;
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    fields = IntervalFields.Other;
                    closed = ParseIntervalSecond();
                }

                break;
            case SyntaxKind.SecondKeyword:
                closed = ParseIntervalSecond();
                break;
            default:
                fields = IntervalFields.None;
                break;
        }

        LrReduce(q);
        return fields;
    }

    /// <summary>gram.y: interval_second. Returns whether it has a precision.</summary>
    private bool ParseIntervalSecond()
    {
        int m = LrMark();
        if (_cur != SyntaxKind.SecondKeyword)
        {
            SyntaxError();
            return false;
        }

        EatToken();
        bool precision = _cur == SyntaxKind.OpenParenToken;
        ParseOptLength();
        LrReduce(m);
        return precision;
    }

    /// <summary>
    /// gram.y: AexprConst (ConstTypename Sconst, ConstInterval Sconst opt_interval, ConstInterval '(' Iconst ')'
    /// Sconst). A literal that begins with a type keyword; the caller has seen that the keyword and the token
    /// after it commit to one (DP-13-31).
    /// </summary>
    private void ParseTypedLiteral(int m)
    {
        if (_cur == SyntaxKind.IntervalKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                Expect(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.CloseParenToken);
                Expect(SyntaxKind.StringLiteralToken);
            }
            else
            {
                Expect(SyntaxKind.StringLiteralToken);
                ParseOptInterval(out _);
            }
        }
        else
        {
            ParseKeywordTypename(m, out _);
            Expect(SyntaxKind.StringLiteralToken);
        }

        LrReduce(m);
    }
}
