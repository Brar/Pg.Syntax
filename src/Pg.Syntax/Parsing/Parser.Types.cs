using Pg.Syntax.Syntax;

namespace Pg.Syntax.Parsing;

/// <content>Type names (docs/grammar-spec/chunk-12.md, DP-12-20 to DP-12-26).</content>
internal sealed partial class Parser
{
    /// <summary>
    /// gram.y: Typename, opt_array_bounds. <c>[</c> after a type always belongs to it; after ARRAY at most one pair
    /// of brackets follows, and it needs its number (DP-12-20).
    /// </summary>
    private void ParseTypename()
    {
        int m = LrMark();
        TryEat(SyntaxKind.SetofKeyword);
        ParseSimpleTypename();
        if (_cur == SyntaxKind.ArrayKeyword)
        {
            EatToken();
            if (_cur == SyntaxKind.OpenBracketToken)
            {
                EatToken();
                Expect(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.CloseBracketToken);
            }
        }
        else
        {
            int bounds = LrMark();
            LrReduce(bounds);       // opt_array_bounds: EMPTY
            while (_cur == SyntaxKind.OpenBracketToken)
            {
                EatToken();
                TryEat(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.CloseBracketToken);
                LrReduce(bounds);
            }
        }

        LrReduce(m);
    }

    /// <summary>
    /// gram.y: SimpleTypename, GenericType, ConstInterval, opt_type_modifiers. A type keyword with its own form, or
    /// any other type name with attributes and modifiers (DP-12-22).
    /// </summary>
    private void ParseSimpleTypename()
    {
        int m = LrMark();
        if (_cur == SyntaxKind.IntervalKeyword)
        {
            // ConstInterval opt_interval | ConstInterval '(' Iconst ')': after a precision no fields follow (DP-12-23).
            EatToken();
            if (_cur == SyntaxKind.OpenParenToken)
            {
                EatToken();
                Expect(SyntaxKind.IntegerLiteralToken);
                Expect(SyntaxKind.CloseParenToken);
            }
            else
            {
                ParseOptInterval();
            }

            LrReduce(m);
            return;
        }

        if (ParseKeywordTypename(m))
        {
            return;
        }

        if (!ParserKinds.IsTypeFunctionName(_cur))
        {
            SyntaxError();
            return;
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

        ParseOptTypeModifiers();
        LrReduce(m);
    }

    /// <summary>gram.y: opt_type_modifiers. <c>(</c> after a type name is always its modifiers.</summary>
    private void ParseOptTypeModifiers()
    {
        int q = LrMark();
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            ParseExprList();
            Expect(SyntaxKind.CloseParenToken);
        }

        LrReduce(q);
    }

    /// <summary>
    /// gram.y: Numeric, opt_float, Bit, ConstBit, BitWithLength, BitWithoutLength, Character, ConstCharacter,
    /// CharacterWithLength, CharacterWithoutLength, character, opt_varying, ConstDatetime, opt_timezone, JsonType,
    /// ConstTypename. The types that begin with their own keyword, closed at <paramref name="m"/> + 1. Returns
    /// false, with nothing shifted, if the current token begins none of them.
    /// </summary>
    private bool ParseKeywordTypename(int m)
    {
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
                return true;

            case SyntaxKind.FloatKeyword:
                {
                    EatToken();
                    int q = LrMark();
                    if (_cur == SyntaxKind.OpenParenToken)
                    {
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
                return true;

            case SyntaxKind.DecimalKeyword:
            case SyntaxKind.DecKeyword:
            case SyntaxKind.NumericKeyword:
                EatToken();
                ParseOptTypeModifiers();
                LrReduce(m);
                return true;

            case SyntaxKind.BitKeyword:
                EatToken();
                ParseOptVarying();
                if (_cur == SyntaxKind.OpenParenToken)
                {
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
                ParseOptLength();
                LrReduce(m);
                return true;

            case SyntaxKind.VarcharKeyword:
                EatToken();
                ParseOptLength();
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
                ParseOptLength();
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

    /// <summary>The optional <c>'(' Iconst ')'</c> of the character and time types.</summary>
    private void ParseOptLength()
    {
        if (_cur == SyntaxKind.OpenParenToken)
        {
            EatToken();
            Expect(SyntaxKind.IntegerLiteralToken);
            Expect(SyntaxKind.CloseParenToken);
        }
    }

    /// <summary>gram.y: opt_interval, interval_second. TO after a field is always taken (DP-12-23, DP-13-29).</summary>
    private void ParseOptInterval()
    {
        int q = LrMark();
        switch (_cur)
        {
            case SyntaxKind.YearKeyword:
                EatToken();
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    Expect(SyntaxKind.MonthKeyword);
                }

                break;
            case SyntaxKind.MonthKeyword:
                EatToken();
                break;
            case SyntaxKind.DayKeyword:
                EatToken();
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    if (_cur is SyntaxKind.HourKeyword or SyntaxKind.MinuteKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        ParseIntervalSecond();
                    }
                }

                break;
            case SyntaxKind.HourKeyword:
                EatToken();
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    if (_cur == SyntaxKind.MinuteKeyword)
                    {
                        EatToken();
                    }
                    else
                    {
                        ParseIntervalSecond();
                    }
                }

                break;
            case SyntaxKind.MinuteKeyword:
                EatToken();
                if (TryEat(SyntaxKind.ToKeyword))
                {
                    ParseIntervalSecond();
                }

                break;
            case SyntaxKind.SecondKeyword:
                ParseIntervalSecond();
                break;
        }

        LrReduce(q);
    }

    private void ParseIntervalSecond()
    {
        int m = LrMark();
        if (_cur != SyntaxKind.SecondKeyword)
        {
            SyntaxError();
            return;
        }

        EatToken();
        ParseOptLength();
        LrReduce(m);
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
                ParseOptInterval();
            }
        }
        else
        {
            ParseKeywordTypename(m);
            Expect(SyntaxKind.StringLiteralToken);
        }

        LrReduce(m);
    }
}
