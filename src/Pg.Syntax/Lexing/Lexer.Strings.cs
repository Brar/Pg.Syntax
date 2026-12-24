using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>The five kinds of quoted string literal (lexer.md §4.8). The first segment's kind governs the others.</summary>
internal enum QuoteKind : byte
{
    /// <summary><c>'…'</c> (scan.l's xq): <c>''</c> is a quote, a backslash is a backslash.</summary>
    Plain,

    /// <summary><c>E'…'</c> (xe): backslash escapes.</summary>
    Escape,

    /// <summary><c>U&amp;'…'</c> (xus): like a plain string here; the filter decodes its escapes.</summary>
    Unicode,

    /// <summary><c>B'…'</c> (xb): a quote always ends the segment.</summary>
    Bit,

    /// <summary><c>X'…'</c> (xh): a quote always ends the segment.</summary>
    Hex,
}

/// <summary>
/// The forms of literal whose value PostgreSQL collects in its literal buffer. The strings have the values of
/// <see cref="QuoteKind"/>.
/// </summary>
internal enum LiteralShape : byte
{
    PlainString = QuoteKind.Plain,
    EscapeString = QuoteKind.Escape,
    UnicodeString = QuoteKind.Unicode,
    BitString = QuoteKind.Bit,
    HexString = QuoteKind.Hex,
    Identifier,
    UnicodeIdentifier,
    Dollar,
}

/// <summary>What the lexer and the value decoder share about quoted literals.</summary>
internal static class QuoteScanning
{
    /// <summary>The length of the opener: the quote and the letters before it.</summary>
    public static int OpenerLength(QuoteKind kind) => kind switch
    {
        QuoteKind.Plain => 1,
        QuoteKind.Unicode => 3,
        _ => 2,
    };

    public static SyntaxKind TokenKind(QuoteKind kind) => kind switch
    {
        QuoteKind.Unicode => SyntaxKind.UnicodeStringLiteralToken,
        QuoteKind.Bit => SyntaxKind.BitStringLiteralToken,
        QuoteKind.Hex => SyntaxKind.HexStringLiteralToken,
        _ => SyntaxKind.StringLiteralToken,
    };

    /// <summary>
    /// After a closing quote: does the string go on in a next segment? It does if only whitespace and <c>--</c>
    /// comments follow up to a quote, with at least one line break among them (scan.l's
    /// <c>{whitespace_with_newline}{quote}</c>). A comment in such a gap belongs to the token.
    /// </summary>
    /// <param name="after">The index after the closing quote.</param>
    /// <returns>The index of the quote that opens the next segment, or -1.</returns>
    public static int MatchContinuation(ReadOnlySpan<char> s, int after)
    {
        // Up to the first line break: blanks and comments ({non_newline_whitespace}*).
        int k = after;
        while (true)
        {
            char c = k < s.Length ? s[k] : '\0';
            if (c is ' ' or '\t' or '\f' or '\v')
            {
                k++;
            }
            else if (c == '-' && k + 1 < s.Length && s[k + 1] == '-')
            {
                int rest = s[k..].IndexOfAny('\n', '\r');
                if (rest < 0)
                {
                    return -1;
                }

                k += rest;
            }
            else
            {
                break;
            }
        }

        if (k >= s.Length || s[k] is not ('\n' or '\r'))
        {
            return -1;
        }

        // After it: any whitespace, and comments that end with a line break ({special_whitespace}*).
        k++;
        while (k < s.Length)
        {
            char c = s[k];
            if (c is ' ' or '\t' or '\n' or '\r' or '\f' or '\v')
            {
                k++;
            }
            else if (c == '-' && k + 1 < s.Length && s[k + 1] == '-')
            {
                int rest = s[k..].IndexOfAny('\n', '\r');
                if (rest < 0)
                {
                    return -1;
                }

                k += rest + 1;
            }
            else
            {
                break;
            }
        }

        return k < s.Length && s[k] == '\'' ? k : -1;
    }

    /// <summary>The number of hexadecimal digits at an index, up to a maximum.</summary>
    public static int CountHexDigits(ReadOnlySpan<char> s, int start, int max)
    {
        int count = 0;
        while (count < max && start + count < s.Length && CharClasses.IsHexDigit(s[start + count]))
        {
            count++;
        }

        return count;
    }

    /// <summary>The value of up to eight hexadecimal digits. Unsigned: <c>\UFFFFFFFF</c> is no negative number.</summary>
    public static uint ParseHex(ReadOnlySpan<char> digits)
    {
        uint value = 0;
        foreach (char c in digits)
        {
            value = (value << 4) | (uint)CharClasses.HexValue(c);
        }

        return value;
    }
}

/// <summary>How a quote is repaired that is missing, or that is one too many because its partner is missing.</summary>
internal enum QuoteRepairKind : byte
{
    /// <summary>No repair.</summary>
    None,

    /// <summary>The literal ends at the end of a line: the first one on which it is open, but none before a certain place.</summary>
    EndAtLine,

    /// <summary>The literal ends at a certain place, where the text for the next one begins.</summary>
    EndAtPlace,

    /// <summary>The quote begins no literal. It is a character that fits nothing, and the parser passes over it.</summary>
    PassOver,
}

/// <summary>
/// What recovery does about a quote whose partner is missing (Parser.Quotes.cs). PostgreSQL knows no such thing.
/// </summary>
/// <param name="Start">Where the literal or the quoted identifier begins, or where the quote is that begins none.</param>
/// <param name="Place">
/// Where the literal ends; for <see cref="QuoteRepairKind.EndAtLine"/> any place on the first line at whose end it may end.
/// </param>
/// <param name="Kind">What is done.</param>
internal readonly record struct QuoteRepair(int Start, int Place, QuoteRepairKind Kind = QuoteRepairKind.EndAtLine)
{
    /// <summary>The repair of what begins at a place in the text.</summary>
    public static QuoteRepair Find(QuoteRepair[] repairs, int start)
    {
        foreach (QuoteRepair repair in repairs)
        {
            if (repair.Start == start)
            {
                return repair;
            }
        }

        return default;
    }
}

internal ref partial struct Lexer<TKeywords>
{
    /// <summary>
    /// A quoted string literal with its continuation segments. The token's text includes the gaps between the
    /// segments.
    /// </summary>
    private void ScanQuoted(int start, QuoteKind kind)
    {
        if (_repairs is not null && (PassesOverQuote(start, start + QuoteScanning.OpenerLength(kind) - 1) || ScanRepaired(start, kind, QuoteRepair.Find(_repairs, start))))
        {
            return;
        }

        ReadOnlySpan<char> s = _s;
        TokenFlags flags = TokenFlags.None;
        bool hadError = false;
        int diagnosticsBefore = _diagnostics?.Count ?? 0;
        _literalErrorOffset = int.MaxValue;
        int i = start + QuoteScanning.OpenerLength(kind);
        while (true)
        {
            int close = ScanSegment(start, i, kind, ref flags, ref hadError);
            if (close < 0)
            {
                // L-02, L-03, L-04: from the token's start to the end of the text. In an escape string an error
                // of the last escape may already stand for this token; PostgreSQL would have stopped there. It
                // also stops before the end if the literal is too large.
                hadError |= ReportLiteralTooLarge(start, s.Length - start, (LiteralShape)kind, diagnosticsBefore);
                if (!hadError)
                {
                    ReportNear(
                        kind switch
                        {
                            QuoteKind.Bit => LexDiagnosticCode.UnterminatedBitString,
                            QuoteKind.Hex => LexDiagnosticCode.UnterminatedHexString,
                            _ => LexDiagnosticCode.UnterminatedString,
                        },
                        start,
                        s.Length - start);
                }

                Add(QuoteScanning.TokenKind(kind), start, s.Length - start, flags | TokenFlags.Unterminated | TokenFlags.HasLexError);
                _p = s.Length;
                return;
            }

            int next = QuoteScanning.MatchContinuation(s, close + 1);
            if (next >= 0)
            {
                flags |= TokenFlags.Continued;
                i = next + 1;
                continue;
            }

            // The string ends here. Only now does PostgreSQL check the bytes of an escape string, so an
            // unterminated one never fails that check.
            int length = close + 1 - start;
            hadError |= ReportLiteralTooLarge(start, length, (LiteralShape)kind, diagnosticsBefore);
            if ((flags & TokenFlags.SawNonAsciiEscape) != 0 && !hadError)
            {
                long invalid = LiteralDecoder.FindInvalidUtf8(s.Slice(start, length));
                if (invalid != 0)
                {
                    Report(LexDiagnosticCode.InvalidByteSequence, -1, bytes: invalid);     // L-13
                    hadError = true;
                }
            }

            Add(QuoteScanning.TokenKind(kind), start, length, hadError ? flags | TokenFlags.HasLexError : flags);
            _p = close + 1;
            return;
        }
    }

    /// <summary>
    /// For a quote that begins no literal (<see cref="QuoteRepairKind.PassOver"/>): makes a token of it, or of the letters
    /// before it that would be a part of the literal. Returns whether it is one.
    /// </summary>
    private bool PassesOverQuote(int start, int quote)
    {
        if (!IsPassedOver(quote))
        {
            return false;
        }

        if (quote > start)
        {
            // B, X, E, or U and an operator. The quote comes next. N is a token of its own in any case.
            Add(SyntaxKind.IdentifierToken, start, 1, _s[start] is >= 'A' and <= 'Z' ? TokenFlags.NeedsDowncase : TokenFlags.None);
            _p = start + 1;
            return true;
        }

        Add(SyntaxKind.OtherCharacterToken, start, 1, TokenFlags.HasLexError | TokenFlags.Skipped);
        _p = start + 1;
        return true;
    }

    private readonly bool IsPassedOver(int quote) => _repairs is not null && QuoteRepair.Find(_repairs, quote).Kind == QuoteRepairKind.PassOver;

    /// <summary>Where a literal ends that goes on at a place and has no closing quote before that.</summary>
    private readonly int EndOf(QuoteRepair repair, int from) =>
        repair.Kind == QuoteRepairKind.EndAtPlace ? Math.Max(from, repair.Place) : LineEnd(Math.Max(from, repair.Place));

    /// <summary>
    /// The same for a literal whose quote is probably missing: it ends where recovery says. Reports nothing for that; recovery
    /// does. Returns false if there is no such repair, or if the literal ends before that, and then nothing is done.
    /// </summary>
    private bool ScanRepaired(int start, QuoteKind kind, QuoteRepair repair)
    {
        if (repair.Kind == QuoteRepairKind.None)
        {
            return false;
        }

        ReadOnlySpan<char> s = _s;
        TokenFlags flags = TokenFlags.None;
        bool hadError = false;
        int diagnosticsBefore = _diagnostics?.Count ?? 0;
        int i = start + QuoteScanning.OpenerLength(kind);
        while (true)
        {
            // For the segment the text ends there.
            int end = EndOf(repair, i);
            _s = s[..end];
            int close = ScanSegment(start, i, kind, ref flags, ref hadError);
            _s = s;
            if (close < 0)
            {
                // An escape that the end of the text cuts off is an error only if that is the end of the text.
                if (end < s.Length && _diagnostics is [.., { Near: NearKind.EndOfInput } _] && _diagnostics.Count > diagnosticsBefore)
                {
                    _diagnostics.RemoveAt(_diagnostics.Count - 1);
                }

                Add(QuoteScanning.TokenKind(kind), start, end - start, flags | TokenFlags.Unterminated | TokenFlags.HasLexError);
                _p = end;
                return true;
            }

            int next = QuoteScanning.MatchContinuation(s, close + 1);
            if (next < 0)
            {
                // It is read once more, and then its errors are reported.
                _diagnostics?.RemoveRange(diagnosticsBefore, _diagnostics.Count - diagnosticsBefore);
                return false;
            }

            flags |= TokenFlags.Continued;
            i = next + 1;
        }
    }

    /// <summary>One segment of a quoted string. Returns the index of its closing quote, or -1.</summary>
    private int ScanSegment(int start, int from, QuoteKind kind, ref TokenFlags flags, ref bool hadError) => kind switch
    {
        QuoteKind.Escape => ScanEscapeSegment(start, from, ref flags, ref hadError),
        QuoteKind.Bit or QuoteKind.Hex => IndexOfQuote(from),
        _ => ScanPlainSegment(from, '\'', ref flags),
    };

    private readonly int LineEnd(int from)
    {
        int rest = _s[from..].IndexOfAny('\r', '\n');
        return rest < 0 ? _s.Length : from + rest;
    }

    private readonly int IndexOfQuote(int from)
    {
        int rest = _s[from..].IndexOf('\'');
        return rest < 0 ? -1 : from + rest;
    }

    /// <summary>
    /// A segment in which a doubled quote, <c>''</c> or <c>""</c>, stands for one. Returns the index of the closing quote,
    /// or -1.
    /// </summary>
    private readonly int ScanPlainSegment(int from, char quote, ref TokenFlags flags)
    {
        ReadOnlySpan<char> s = _s;
        int i = from;
        while (true)
        {
            int rest = s[i..].IndexOf(quote);
            if (rest < 0)
            {
                return -1;
            }

            i += rest;
            if (i + 1 < s.Length && s[i + 1] == quote)
            {
                flags |= TokenFlags.DoubledQuote;
                i += 2;
                continue;
            }

            return i;
        }
    }

    /// <summary>
    /// A segment of an escape string (lexer.md §4.9). It only finds the end and the errors; the value is decoded
    /// on demand by <see cref="LiteralDecoder"/>.
    /// </summary>
    private int ScanEscapeSegment(int tokenStart, int from, ref TokenFlags flags, ref bool hadError)
    {
        ReadOnlySpan<char> s = _s;
        int i = from;
        while (true)
        {
            int rest = s[i..].IndexOfAny('\\', '\'');
            if (rest < 0)
            {
                return -1;
            }

            i += rest;
            if (s[i] == '\'')
            {
                if (i + 1 < s.Length && s[i + 1] == '\'')
                {
                    flags |= TokenFlags.DoubledQuote;
                    i += 2;
                    continue;
                }

                return i;
            }

            // A backslash.
            int backslash = i;
            bool hadErrorBefore = hadError;
            flags |= TokenFlags.HasEscapes;
            if (i + 1 >= s.Length)
            {
                return -1;      // <xe>. takes the backslash itself, and then the string is unterminated
            }

            char c = s[i + 1];
            switch (c)
            {
                case 'u' or 'U':
                    i = ScanUnicodeEscape(i, ref hadError);
                    if (hadError && !hadErrorBefore)
                    {
                        _literalErrorOffset = backslash;
                    }

                    if (i < 0)
                    {
                        return -1;
                    }

                    break;
                case 'x':
                    int hex = QuoteScanning.CountHexDigits(s, i + 2, 2);
                    if (hex > 0 && QuoteScanning.ParseHex(s.Slice(i + 2, hex)) is 0 or >= 0x80)
                    {
                        flags |= TokenFlags.SawNonAsciiEscape;
                    }

                    i += 2 + hex;       // without a digit it is {xeescape}: the letter x
                    break;
                case >= '0' and <= '7':
                    int digits = 1;
                    int value = c - '0';
                    while (digits < 3 && i + 1 + digits < s.Length && s[i + 1 + digits] is >= '0' and <= '7')
                    {
                        value = (value * 8) + (s[i + 1 + digits] - '0');
                        digits++;
                    }

                    if ((value & 0xFF) is 0 or >= 0x80)     // the value is cut to one byte: \400 is 0x00
                    {
                        flags |= TokenFlags.SawNonAsciiEscape;
                    }

                    i += 1 + digits;
                    break;
                case '\'':
                    if (_backslashQuote == BackslashQuoteMode.Off && !hadError)
                    {
                        // L-12: no "at or near", and the position stays at the token's start.
                        Report(LexDiagnosticCode.UnsafeBackslashQuote, tokenStart);
                        hadError = true;
                        _literalErrorOffset = backslash;
                    }

                    i += 2;
                    break;
                default:
                    // {xeescape}: the character itself (or the control character of b f n r t v). scan.l matches
                    // one byte and sets saw_non_ascii for a byte above 0x7F; the rest of the character follows.
                    if (c >= 0x80)
                    {
                        flags |= TokenFlags.SawNonAsciiEscape;
                    }

                    i += 2;
                    break;
            }
        }
    }

    /// <summary>
    /// <c>\uXXXX</c> or <c>\UXXXXXXXX</c> at a backslash, with the low surrogate that must follow a high one
    /// (scan.l's xeu state). Returns the index after what was consumed, or -1 at the end of the text.
    /// </summary>
    private int ScanUnicodeEscape(int backslash, ref bool hadError)
    {
        ReadOnlySpan<char> s = _s;
        int need = s[backslash + 1] == 'u' ? 4 : 8;
        int have = QuoteScanning.CountHexDigits(s, backslash + 2, need);
        int end = backslash + 2 + have;
        if (have < need)
        {
            // {xeunicodefail}, which wins the tie with {xeescape} for a bare \u. L-10: the position is the
            // backslash, and there is no "at or near".
            ReportOnce(ref hadError, LexDiagnosticCode.InvalidUnicodeEscape, backslash);
            return end;
        }

        uint codePoint = QuoteScanning.ParseHex(s.Slice(backslash + 2, need));
        if (codePoint is >= 0xDC00 and <= 0xDFFF)
        {
            ReportOnce(ref hadError, LexDiagnosticCode.InvalidSurrogatePair, backslash, NearKind.Text, backslash, end - backslash);     // L-08
            return end;
        }

        if (codePoint is not (>= 0xD800 and <= 0xDBFF))
        {
            if (codePoint is 0 or > 0x10FFFF)
            {
                ReportOnce(ref hadError, LexDiagnosticCode.InvalidUnicodeEscapeValue, backslash, NearKind.Text, backslash, end - backslash);   // L-11
            }

            return end;
        }

        // A high surrogate: the very next thing must be an escape with a low surrogate.
        if (end >= s.Length)
        {
            ReportOnce(ref hadError, LexDiagnosticCode.InvalidSurrogatePair, end, NearKind.EndOfInput);      // L-09 at end of input
            return -1;
        }

        if (s[end] == '\\' && end + 1 < s.Length && s[end + 1] is 'u' or 'U')
        {
            int secondNeed = s[end + 1] == 'u' ? 4 : 8;
            int secondHave = QuoteScanning.CountHexDigits(s, end + 2, secondNeed);
            int secondEnd = end + 2 + secondHave;
            if (secondHave < secondNeed)
            {
                ReportOnce(ref hadError, LexDiagnosticCode.InvalidUnicodeEscape, end);      // L-10
                return secondEnd;
            }

            uint second = QuoteScanning.ParseHex(s.Slice(end + 2, secondNeed));
            if (second is not (>= 0xDC00 and <= 0xDFFF))
            {
                ReportOnce(ref hadError, LexDiagnosticCode.InvalidSurrogatePair, end, NearKind.Text, end, secondEnd - end);    // L-08
            }

            return secondEnd;
        }

        // L-09: any other character, also the closing quote. scan.l's <xeu>. matches one byte, so of a character
        // outside ASCII PostgreSQL prints only the first byte.
        ReportOnce(ref hadError, LexDiagnosticCode.InvalidSurrogatePair, end, s[end] >= 0x80 ? NearKind.FirstByte : NearKind.Text, end, 1);
        return end;
    }

    /// <summary>
    /// A-01 (lexer.md §5.2): PostgreSQL fails as soon as the bytes it has collected for a literal reach
    /// <see cref="LiteralByteLimit"/>. The bytes are those of the value: escapes decoded, doubled quotes
    /// collapsed, over all segments, and a bit or hexadecimal string with its leading letter.
    /// </summary>
    /// <param name="diagnosticsBefore">
    /// For a string: the number of diagnostics before this token. The token may have one already, the first error
    /// of an escape. That error stands if PostgreSQL meets it first; otherwise this one replaces it.
    /// </param>
    /// <returns>Whether the literal is too large and PostgreSQL stops for that reason.</returns>
    private bool ReportLiteralTooLarge(int start, int length, LiteralShape shape, int diagnosticsBefore = -1)
    {
        // A UTF-16 unit has at most 3 bytes; a bit string has one byte more than its text.
        if ((length + 1L) * 3 < _literalLimit)
        {
            return false;
        }

        ReadOnlySpan<char> token = _s.Slice(start, length);
        var sink = new LimitSink(_literalLimit);
        switch (shape)
        {
            case LiteralShape.Identifier or LiteralShape.UnicodeIdentifier:
                LiteralDecoder.DecodeQuotedIdentifier(token, shape == LiteralShape.UnicodeIdentifier, ref sink);
                break;
            case LiteralShape.Dollar:
                ReadOnlySpan<char> body = LiteralDecoder.DollarBody(token);
                if (body.Length > 0)
                {
                    sink.Text(body, 0);
                }

                break;
            default:
                LiteralDecoder.DecodeQuoted(token, (QuoteKind)shape, ref sink);
                break;
        }

        // Up to the first error the bytes are exactly PostgreSQL's. An escape with an error adds nothing before
        // PostgreSQL raises that error, so on a tie the escape's error comes first.
        if (sink.CrossingOffset < 0 || (diagnosticsBefore >= 0 && start + (long)sink.CrossingOffset >= _literalErrorOffset))
        {
            return false;
        }

        if (diagnosticsBefore >= 0 && _diagnostics is not null && _diagnostics.Count > diagnosticsBefore)
        {
            _diagnostics.RemoveRange(diagnosticsBefore, _diagnostics.Count - diagnosticsBefore);
        }

        Report(LexDiagnosticCode.LiteralTooLarge, -1);
        return true;
    }

    /// <summary>Records the first error of a token only: PostgreSQL stops there, and the rest is recovery.</summary>
    private void ReportOnce(ref bool hadError, LexDiagnosticCode code, int position, NearKind near = NearKind.None, int nearStart = 0, int nearLength = 0)
    {
        if (!hadError)
        {
            Report(code, position, near, nearStart, nearLength);
            hadError = true;
        }
    }
}
