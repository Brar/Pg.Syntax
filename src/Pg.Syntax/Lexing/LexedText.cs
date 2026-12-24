using System.Globalization;
using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>
/// A text with its tokens and the diagnostics of the lexer and the filter (lexer.md §9.1). The tokens are those of
/// PostgreSQL's core lexer, one to one; what the filter found is noted on them as flags.
/// </summary>
internal sealed class LexedText
{
    private const int BlockShift = 12;

    private readonly bool _hasSurrogates;
    private int[]? _pairsBeforeBlock;

    private LexedText(string text, int visibleLength, TokenData[] tokens, LexDiagnostic[] diagnostics, int maxBracketDepth, bool hasSurrogates, bool hasLoneSurrogate)
    {
        Text = text;
        VisibleLength = visibleLength;
        Tokens = tokens;
        Diagnostics = diagnostics;
        MaxBracketDepth = maxBracketDepth;
        _hasSurrogates = hasSurrogates;
        HasLoneSurrogate = hasLoneSurrogate;
    }

    public string Text { get; }

    /// <summary>
    /// The length of the text PostgreSQL sees: up to the first U+0000, because PostgreSQL takes its input as a C
    /// string (lexer.md §1.3).
    /// </summary>
    public int VisibleLength { get; }

    /// <summary>The tokens; the last one is the end of the file, at <see cref="VisibleLength"/>.</summary>
    public TokenData[] Tokens { get; }

    /// <summary>The diagnostics in PostgreSQL's order: by the ordering key of lexer.md §8.3.</summary>
    public LexDiagnostic[] Diagnostics { get; }

    /// <summary>The deepest nesting of parentheses and brackets.</summary>
    public int MaxBracketDepth { get; }

    /// <summary>
    /// Whether the visible text has a surrogate without its partner. PostgreSQL cannot receive one; values and
    /// messages show U+FFFD in its place (lexer.md §1.4).
    /// </summary>
    public bool HasLoneSurrogate { get; }

    /// <summary>The first diagnostic at which PostgreSQL's lexer or filter stops, or null.</summary>
    public LexDiagnostic? FirstError
    {
        get
        {
            foreach (LexDiagnostic diagnostic in Diagnostics)
            {
                if (diagnostic.IsError)
                {
                    return diagnostic;
                }
            }

            return null;
        }
    }

    /// <summary>Lexes SQL: PostgreSQL's keywords, and the filter.</summary>
    /// <param name="repairs">For recovery: what is done about quotes whose partner is missing (<see cref="QuoteRepair"/>).</param>
    public static LexedText Lex(string text, BackslashQuoteMode backslashQuote = BackslashQuoteMode.SafeEncoding, QuoteRepair[]? repairs = null) =>
        Lex(text, default(SqlKeywords), backslashQuote, filter: true, repairs: repairs);

    /// <summary>
    /// Lexes a text over any keyword list. The filter belongs to SQL; another language reads the core tokens.
    /// </summary>
    /// <param name="literalLimit">The bytes at which a literal is too large; tests lower it.</param>
    public static LexedText Lex<TKeywords>(
        string text, TKeywords keywords, BackslashQuoteMode backslashQuote, bool filter, int literalLimit = Lexer<SqlKeywords>.LiteralByteLimit,
        QuoteRepair[]? repairs = null)
        where TKeywords : struct, IKeywordLookup
    {
        ArgumentNullException.ThrowIfNull(text);
        int nul = text.IndexOf('\0', StringComparison.Ordinal);
        int visibleLength = nul < 0 ? text.Length : nul;
        ReadOnlySpan<char> visible = text.AsSpan(0, visibleLength);
        (TokenData[] tokens, List<LexDiagnostic>? diagnostics) = new Lexer<TKeywords>(visible, keywords, backslashQuote, literalLimit, repairs).Run();
        int maxDepth = filter ? TokenFilter.Run(visible, tokens, ref diagnostics) : 0;

        // Warnings of this library, which PostgreSQL does not have. They sort after everything PostgreSQL says.
        if (nul >= 0)
        {
            (diagnostics ??= []).Add(new LexDiagnostic(LexDiagnosticCode.TextAfterNul, tokens.Length, LexStage.Lexer, diagnostics.Count, nul, NearKind.None, 0, 0, tokens.Length - 1));
        }

        bool hasSurrogates = visible.IndexOfAnyInRange('\uD800', '\uDFFF') >= 0;
        int surrogate = hasSurrogates ? FirstLoneSurrogate(visible) : -1;
        bool hasLoneSurrogate = surrogate >= 0;
        if (hasLoneSurrogate)
        {
            (diagnostics ??= []).Add(new LexDiagnostic(LexDiagnosticCode.LoneSurrogate, tokens.Length, LexStage.Lexer, diagnostics.Count, surrogate, NearKind.None, 0, 0, tokens.Length - 1));
        }

        LexDiagnostic[] sorted = [];
        if (diagnostics is not null)
        {
            sorted = [.. diagnostics];
            if (filter && sorted.Length > 1)
            {
                // The filter's diagnostics were added after the lexer's. Sorting by the key puts each where
                // PostgreSQL raises it: with the token it was reading at that moment.
                Array.Sort(sorted, LexDiagnostic.CompareKeys);
            }
        }

        return new LexedText(text, visibleLength, tokens, sorted, maxDepth, hasSurrogates, hasLoneSurrogate);
    }

    /// <summary>A text with every lone surrogate replaced by U+FFFD.</summary>
    internal static string ReplaceLoneSurrogates(string value) => FirstLoneSurrogate(value) < 0
        ? value
        : string.Create(value.Length, value, static (target, source) =>
        {
            source.CopyTo(target);
            ReplaceLoneSurrogates(target);
        });

    /// <summary>Replaces every lone surrogate of a text by U+FFFD.</summary>
    internal static void ReplaceLoneSurrogates(Span<char> text)
    {
        for (int i = FirstLoneSurrogate(text); i >= 0;)
        {
            text[i] = '\uFFFD';
            int next = FirstLoneSurrogate(text[(i + 1)..]);
            i = next < 0 ? -1 : i + 1 + next;
        }
    }

    private static int FirstLoneSurrogate(ReadOnlySpan<char> text)
    {
        int i = text.IndexOfAnyInRange('\uD800', '\uDFFF');
        while (i >= 0)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                int next = text[(i + 2)..].IndexOfAnyInRange('\uD800', '\uDFFF');
                i = next < 0 ? -1 : i + 2 + next;
            }
            else
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The source text of a token.</summary>
    public ReadOnlySpan<char> TextOf(int index) => Text.AsSpan(Tokens[index].Start, Tokens[index].Length);

    /// <summary>The value the core lexer gives a token (<see cref="TokenValues.GetCoreValue"/>).</summary>
    public string? CoreValueOf(int index) => Scrub(TokenValues.GetCoreValue(Text, Tokens[index]));

    /// <summary>The value the parser sees (<see cref="TokenValues.GetFilteredValue"/>).</summary>
    public string? FilteredValueOf(int index) => Scrub(TokenValues.GetFilteredValue(Text, Tokens, index));

    private string? Scrub(string? value) => value is null || !HasLoneSurrogate ? value : ReplaceLoneSurrogates(value);

    /// <summary>
    /// PostgreSQL's cursor position for a UTF-16 offset: the number of characters before it, plus one. A surrogate
    /// pair is one character, and so is a lone surrogate (lexer.md §1.2). Returns 0 for a negative offset, which
    /// stands for "no position".
    /// </summary>
    /// <remarks>
    /// A text without surrogates needs no work. Otherwise the pairs before each block of 4,096 characters are
    /// counted once, so a position costs at most one block (lexer.md §9.10).
    /// </remarks>
    public int CursorPosition(int offset)
    {
        if (offset < 0)
        {
            return 0;
        }

        offset = Math.Min(offset, VisibleLength);
        if (!_hasSurrogates)
        {
            return offset + 1;
        }

        int[] pairsBeforeBlock = _pairsBeforeBlock ?? BuildPairCounts();
        int block = offset >> BlockShift;
        return offset - pairsBeforeBlock[block] - CountPairEnds(block << BlockShift, offset) + 1;
    }

    /// <summary>
    /// Counts the low surrogates in a range that follow a high surrogate. Such a low surrogate always completes a
    /// pair, because a high surrogate is never the second half of one.
    /// </summary>
    private int CountPairEnds(int from, int to)
    {
        ReadOnlySpan<char> text = Text;
        int pairs = 0;
        for (int i = Math.Max(from, 1); i < to; i++)
        {
            if (char.IsLowSurrogate(text[i]) && char.IsHighSurrogate(text[i - 1]))
            {
                pairs++;
            }
        }

        return pairs;
    }

    private int[] BuildPairCounts()
    {
        int[] counts = new int[(VisibleLength >> BlockShift) + 1];
        for (int block = 1; block < counts.Length; block++)
        {
            counts[block] = counts[block - 1] + CountPairEnds((block - 1) << BlockShift, block << BlockShift);
        }

        // Two threads may both build it; the results are equal.
        return Interlocked.CompareExchange(ref _pairsBeforeBlock, counts, null) ?? counts;
    }
}

/// <summary>A diagnostic as PostgreSQL reports it to a client.</summary>
/// <param name="Severity"><c>ERROR</c>, <c>NOTICE</c> or, for a warning of this library, <c>WARNING</c>.</param>
/// <param name="CursorPosition">One-based, in characters; 0 if there is none.</param>
/// <param name="Detail">PostgreSQL's DETAIL line, which only a few errors of the parser have.</param>
/// <param name="Id">The name of the message template.</param>
/// <param name="Position">The UTF-16 offset it points at; -1 if there is none.</param>
internal readonly record struct RenderedDiagnostic(
    string Severity, string SqlState, string Message, string? Hint, int CursorPosition, string? Detail, string Id, int Position, int Token = -1);

/// <summary>The texts of the lexer's and the filter's diagnostics (lexer.md §5).</summary>
internal static class LexMessages
{
    public static RenderedDiagnostic Render(LexedText lexed, LexDiagnostic diagnostic)
    {
        (string message, string sqlState, string? hint) = diagnostic.Code switch
        {
            LexDiagnosticCode.UnterminatedComment => ("unterminated /* comment", "42601", null),
            LexDiagnosticCode.UnterminatedBitString => ("unterminated bit string literal", "42601", null),
            LexDiagnosticCode.UnterminatedHexString => ("unterminated hexadecimal string literal", "42601", null),
            LexDiagnosticCode.UnterminatedString => ("unterminated quoted string", "42601", null),
            LexDiagnosticCode.UnterminatedDollarString => ("unterminated dollar-quoted string", "42601", null),
            LexDiagnosticCode.UnterminatedIdentifier => ("unterminated quoted identifier", "42601", null),
            LexDiagnosticCode.ZeroLengthIdentifier => ("zero-length delimited identifier", "42601", null),
            LexDiagnosticCode.InvalidSurrogatePair or LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral => ("invalid Unicode surrogate pair", "42601", null),
            LexDiagnosticCode.InvalidUnicodeEscape => ("invalid Unicode escape", "22025", "Unicode escapes must be \\uXXXX or \\UXXXXXXXX."),
            LexDiagnosticCode.InvalidUnicodeEscapeValue or LexDiagnosticCode.InvalidUnicodeEscapeValueInUnicodeLiteral => ("invalid Unicode escape value", "42601", null),
            LexDiagnosticCode.UnsafeBackslashQuote => ("unsafe use of \\' in a string literal", "22P06", "Use '' to write quotes in strings. \\' is insecure in client-only encodings."),
            LexDiagnosticCode.InvalidByteSequence => (InvalidByteSequence(diagnostic.Bytes), "22021", null),
            LexDiagnosticCode.OperatorTooLong => ("operator too long", "42601", null),
            LexDiagnosticCode.ParameterTooLarge => ("parameter number too large", "42601", null),
            LexDiagnosticCode.TrailingJunkAfterParameter => ("trailing junk after parameter", "42601", null),
            LexDiagnosticCode.InvalidHexInteger => ("invalid hexadecimal integer", "42601", null),
            LexDiagnosticCode.InvalidOctalInteger => ("invalid octal integer", "42601", null),
            LexDiagnosticCode.InvalidBinaryInteger => ("invalid binary integer", "42601", null),
            LexDiagnosticCode.TrailingJunkAfterNumber => ("trailing junk after numeric literal", "42601", null),
            LexDiagnosticCode.IdentifierTruncated => (IdentifierTruncated(lexed, diagnostic.Token), "42622", null),
            LexDiagnosticCode.UescapeNotString => ("UESCAPE must be followed by a simple string literal", "42601", null),
            LexDiagnosticCode.InvalidUescapeCharacter => ("invalid Unicode escape character", "42601", null),
            LexDiagnosticCode.InvalidUnicodeEscapeInUnicodeLiteral => ("invalid Unicode escape", "42601", "Unicode escapes must be \\XXXX or \\+XXXXXX."),
            LexDiagnosticCode.LiteralTooLarge => ("invalid memory alloc request size 1073741824", "XX000", null),
            LexDiagnosticCode.TextAfterNul => ("the text from the first U+0000 on is ignored: PostgreSQL cannot receive it", "", null),
            LexDiagnosticCode.LoneSurrogate => ("the text contains a lone surrogate, which is treated as U+FFFD", "", null),
            _ => throw new ArgumentOutOfRangeException(nameof(diagnostic)),
        };

        // scanner_yyerror: "<message> at or near "<text>"", with the text printed as it is, or "at end of input".
        message = diagnostic.Near switch
        {
            NearKind.Text => string.Concat(message, " at or near \"", lexed.Text.AsSpan(diagnostic.NearStart, diagnostic.NearLength), "\""),
            NearKind.FirstByte => message + " at or near \"\uFFFD\"",
            NearKind.EndOfInput => message + " at end of input",
            _ => message,
        };

        if (lexed.HasLoneSurrogate)
        {
            message = LexedText.ReplaceLoneSurrogates(message);
        }

        string severity = diagnostic.IsNotice ? "NOTICE" : diagnostic.IsLibraryWarning ? "WARNING" : "ERROR";
        return new RenderedDiagnostic(
            severity, sqlState, message, hint, lexed.CursorPosition(diagnostic.Position), null, diagnostic.Code.ToString(), diagnostic.Position, diagnostic.Token);
    }

    private static string InvalidByteSequence(long packed)
    {
        var message = new StringBuilder("invalid byte sequence for encoding \"UTF8\":");
        int count = (int)(packed >> 32);
        for (int i = 0; i < count; i++)
        {
            message.Append(" 0x").Append(((byte)(packed >> (8 * i))).ToString("x2", CultureInfo.InvariantCulture));
        }

        return message.ToString();
    }

    /// <summary>scansup.c's NOTICE: the whole identifier, and the prefix that is kept.</summary>
    private static string IdentifierTruncated(LexedText lexed, int tokenIndex)
    {
        TokenData token = lexed.Tokens[tokenIndex];
        string full;
        string kept;
        if (token.Kind == SyntaxKind.UnicodeIdentifierToken)
        {
            full = TokenValues.DecodeUnicodeToken(lexed.Text, lexed.Tokens, tokenIndex);
            kept = TokenValues.TruncateIdentifier(full);
        }
        else
        {
            kept = TokenValues.GetIdentifierValue(lexed.TextOf(tokenIndex), token.Flags, out full);
        }

        return $"identifier \"{full}\" will be truncated to \"{kept}\"";
    }
}
