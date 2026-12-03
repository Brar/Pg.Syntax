using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

internal ref partial struct Lexer<TKeywords>
{
    // Numbers (lexer.md §4.5). scan.l's rules, in their order, which breaks ties:
    //   decinteger hexinteger octinteger bininteger hexfail octfail binfail numeric numericfail real realfail
    //   integer_junk numeric_junk real_junk
    // The junk rules are a number followed by an identifier; they match where a number runs into letters.

    /// <summary>The end of <c>{decinteger}</c> = <c>[0-9](_?[0-9])*</c> at a digit: an underscore only before a digit.</summary>
    private readonly int DecimalIntegerEnd(int start)
    {
        ReadOnlySpan<char> s = _s;
        int i = start + 1;
        while (i < s.Length)
        {
            if (CharClasses.IsDigit(s[i]))
            {
                i++;
            }
            else if (s[i] == '_' && i + 1 < s.Length && CharClasses.IsDigit(s[i + 1]))
            {
                i += 2;
            }
            else
            {
                break;
            }
        }

        return i;
    }

    /// <summary>A number that starts with a digit, or with a dot that a digit follows.</summary>
    private void ScanNumber(int start)
    {
        ReadOnlySpan<char> s = _s;
        if (s[start] == '0' && At(start + 1) is 'x' or 'X' or 'o' or 'O' or 'b' or 'B')
        {
            ScanPrefixedInteger(start);
            return;
        }

        // clean: the end of the longest number; group: where its last run of digits starts; junk: the end of the
        // longest junk rule, or -1.
        int clean;
        int group;
        bool isInteger = true;
        int junk = -1;
        int integerEnd = start;
        if (s[start] != '.')
        {
            integerEnd = DecimalIntegerEnd(start);
            clean = integerEnd;
            group = start;
            if (integerEnd < s.Length && CharClasses.IsIdentifierStart(s[integerEnd]))
            {
                junk = IdentifierRunEnd(integerEnd);        // integer_junk
            }
        }
        else
        {
            clean = start;      // set below: a leading dot is the numeric rule's \.{decinteger}
            group = start;
        }

        if (At(integerEnd) == '.')
        {
            if (At(integerEnd + 1) == '.' && integerEnd > start)
            {
                // {numericfail}: "1..10" is 1 .. 10. yyless gives the two dots back.
                AddInteger(start, integerEnd);
                return;
            }

            // {numeric}: digits, a dot and optional digits; or a dot and digits.
            clean = CharClasses.IsDigit(At(integerEnd + 1)) ? DecimalIntegerEnd(integerEnd + 1) : integerEnd + 1;
            group = integerEnd + 1;
            isInteger = false;
            junk = clean < s.Length && CharClasses.IsIdentifierStart(s[clean]) ? IdentifierRunEnd(clean) : -1;     // numeric_junk
        }

        if (At(clean) is 'e' or 'E')
        {
            int exponent = clean + 1;
            bool signed = At(exponent) is '+' or '-';
            if (signed && !CharClasses.IsDigit(At(exponent + 1)))
            {
                // {realfail}: through the sign. It is one longer than the junk rule, which stops after the e.
                AddNumberError(LexDiagnosticCode.TrailingJunkAfterNumber, start, exponent + 1);
                return;
            }

            if (signed)
            {
                exponent++;
            }

            if (CharClasses.IsDigit(At(exponent)))
            {
                // {real}
                clean = DecimalIntegerEnd(exponent);
                group = exponent;
                isInteger = false;
                if (clean < s.Length && CharClasses.IsIdentifierStart(s[clean]))
                {
                    junk = Math.Max(junk, IdentifierRunEnd(clean));     // real_junk
                }
            }

            // Otherwise "1e" or "1.5e": no exponent, and the junk rule found above takes the e.
        }

        // $ continues an identifier but cannot start one. A junk rule can still reach it: it may end its number
        // early and start the identifier at an underscore of the last digit group ("1_0$" is 1 and _0$).
        if (At(clean) == '$' && s[group..clean].Contains('_'))
        {
            junk = Math.Max(junk, IdentifierRunEnd(clean));
        }

        if (junk > clean)
        {
            AddNumberError(LexDiagnosticCode.TrailingJunkAfterNumber, start, junk);     // L-18; on equal length the number wins
        }
        else if (isInteger)
        {
            AddInteger(start, clean);
        }
        else
        {
            Add(SyntaxKind.NumericLiteralToken, start, clean - start);
            _p = clean;
        }
    }

    /// <summary>
    /// <c>0x</c>, <c>0o</c> or <c>0b</c>. Three rules compete: the integer, the "fail" rule (the prefix and an
    /// optional underscore), and integer_junk (the 0 and an identifier that starts at the letter), which is never
    /// shorter than the others and loses only a tie.
    /// </summary>
    private void ScanPrefixedInteger(int start)
    {
        ReadOnlySpan<char> s = _s;
        int radix = (s[start + 1] | 0x20) switch
        {
            'x' => 16,
            'o' => 8,
            _ => 2,
        };

        int integerEnd = start + 2;
        while (integerEnd < s.Length)
        {
            if (IsRadixDigit(s[integerEnd], radix))
            {
                integerEnd++;
            }
            else if (s[integerEnd] == '_' && integerEnd + 1 < s.Length && IsRadixDigit(s[integerEnd + 1], radix))
            {
                integerEnd += 2;
            }
            else
            {
                break;
            }
        }

        bool hasInteger = integerEnd > start + 2;
        int failEnd = At(start + 2) == '_' ? start + 3 : start + 2;
        int junkEnd = IdentifierRunEnd(start + 1);
        if (hasInteger && integerEnd == junkEnd)
        {
            AddInteger(start, integerEnd);
        }
        else if (!hasInteger && failEnd == junkEnd)
        {
            // L-17
            AddNumberError(
                radix switch
                {
                    16 => LexDiagnosticCode.InvalidHexInteger,
                    8 => LexDiagnosticCode.InvalidOctalInteger,
                    _ => LexDiagnosticCode.InvalidBinaryInteger,
                },
                start,
                failEnd);
        }
        else
        {
            AddNumberError(LexDiagnosticCode.TrailingJunkAfterNumber, start, junkEnd);      // L-18
        }

        static bool IsRadixDigit(char c, int radix) => radix switch
        {
            16 => CharClasses.IsHexDigit(c),
            8 => (uint)(c - '0') <= 7,
            _ => c is '0' or '1',
        };
    }

    private void AddNumberError(LexDiagnosticCode code, int start, int end)
    {
        ReportNear(code, start, end - start);
        Add(SyntaxKind.NumericLiteralToken, start, end - start, TokenFlags.HasLexError);
        _p = end;
    }

    /// <summary>
    /// <c>process_integer_literal</c>: an integer token if the value fits in 32 bits, else a numeric literal with
    /// the same text. <c>pg_strtoint32_safe</c> reads the radix prefix and skips underscores.
    /// </summary>
    private void AddInteger(int start, int end)
    {
        ReadOnlySpan<char> s = _s[start..end];
        int radix = 10;
        int i = 0;
        if (s.Length > 2 && s[0] == '0')
        {
            switch (s[1] | 0x20)
            {
                case 'x':
                    (radix, i) = (16, 2);
                    break;
                case 'o':
                    (radix, i) = (8, 2);
                    break;
                case 'b':
                    (radix, i) = (2, 2);
                    break;
            }
        }

        ulong value = 0;
        for (; i < s.Length && value <= int.MaxValue; i++)
        {
            if (s[i] != '_')
            {
                value = (value * (ulong)radix) + (ulong)CharClasses.HexValue(s[i]);
            }
        }

        _p = end;
        if (value > int.MaxValue)
        {
            Add(SyntaxKind.NumericLiteralToken, start, end - start, TokenFlags.IntegerOverflow);
        }
        else
        {
            Add(SyntaxKind.IntegerLiteralToken, start, end - start, TokenFlags.None, (int)value);
        }
    }
}
