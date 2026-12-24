using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Lexing;

/// <summary>
/// A text, or a part of one, with its tokens and the diagnostics of the lexer and the filter (lexer.md §9.1). The tokens are
/// those of PostgreSQL's core lexer, one to one; what the filter found is noted on them as flags. All offsets are those of the
/// whole text, and nothing outside of the part is read.
/// </summary>
internal sealed class LexedText
{
    private readonly bool _hasSurrogates;

    private LexedText(
        SourceText source, TextSpan span, int visibleEnd, TokenData[] tokens, LexDiagnostic[] diagnostics, int maxBracketDepth, bool hasSurrogates, bool hasLoneSurrogate)
    {
        Source = source;
        Text = source.ToString();
        Start = span.Start;
        End = span.End;
        VisibleEnd = visibleEnd;
        Tokens = tokens;
        Diagnostics = diagnostics;
        MaxBracketDepth = maxBracketDepth;
        _hasSurrogates = hasSurrogates;
        HasLoneSurrogate = hasLoneSurrogate;

        // The comment runs to the end, so this is the last error of the lexer, and few others can come behind it.
        HasOpenComment = Array.FindLastIndex(diagnostics, static diagnostic => diagnostic.Code == LexDiagnosticCode.UnterminatedComment) >= 0;
    }

    public SourceText Source { get; }

    /// <summary>The whole text, also if only a part of it was lexed.</summary>
    public string Text { get; }

    /// <summary>Where the part begins that was lexed.</summary>
    public int Start { get; }

    /// <summary>Where that part ends.</summary>
    public int End { get; }

    /// <summary>
    /// Where the text ends that PostgreSQL sees: at the first U+0000, because PostgreSQL takes its input as a C string
    /// (lexer.md §1.3).
    /// </summary>
    public int VisibleEnd { get; }

    /// <summary>The tokens; the last one is the end of the file, at <see cref="VisibleEnd"/>.</summary>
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

    /// <summary>Whether the text ends in a comment without its end. That is an error, but no token has it.</summary>
    public bool HasOpenComment { get; }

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

    /// <summary>Lexes a part of a text as SQL.</summary>
    public static LexedText Lex(
        SourceText text, TextSpan span, BackslashQuoteMode backslashQuote, QuoteRepair[]? repairs = null, CancellationToken cancellationToken = default) =>
        Lex(text, span, default(SqlKeywords), backslashQuote, true, Lexer<SqlKeywords>.LiteralByteLimit, repairs, cancellationToken);

    /// <summary>
    /// Lexes a text over any keyword list. The filter belongs to SQL; another language reads the core tokens.
    /// </summary>
    /// <param name="literalLimit">The bytes at which a literal is too large; tests lower it.</param>
    public static LexedText Lex<TKeywords>(
        string text, TKeywords keywords, BackslashQuoteMode backslashQuote, bool filter, int literalLimit = Lexer<SqlKeywords>.LiteralByteLimit,
        QuoteRepair[]? repairs = null)
        where TKeywords : struct, IKeywordLookup =>
        Lex(SourceText.From(text), new TextSpan(0, text.Length), keywords, backslashQuote, filter, literalLimit, repairs, default);

    private static LexedText Lex<TKeywords>(
        SourceText source, TextSpan span, TKeywords keywords, BackslashQuoteMode backslashQuote, bool filter, int literalLimit, QuoteRepair[]? repairs,
        CancellationToken cancellationToken)
        where TKeywords : struct, IKeywordLookup
    {
        ReadOnlySpan<char> part = source.AsSpan(span);
        int nul = part.IndexOf('\0');
        part = nul < 0 ? part : part[..nul];
        int visibleEnd = span.Start + part.Length;
        ReadOnlySpan<char> visible = source.AsSpan(new TextSpan(0, visibleEnd));
        (TokenData[] tokens, List<LexDiagnostic>? diagnostics) =
            new Lexer<TKeywords>(visible, span.Start, keywords, backslashQuote, literalLimit, repairs, cancellationToken).Run();
        int fromLexer = diagnostics?.Count ?? 0;
        int maxDepth = filter ? TokenFilter.Run(visible, tokens, ref diagnostics, cancellationToken) : 0;

        // The filter's diagnostics were added after the lexer's. Each of the two is in the order of the key, and by the key each
        // stands where PostgreSQL raises it: with the token it was reading at that moment.
        LexDiagnostic[] sorted = diagnostics is null ? []
            : Merge(CollectionsMarshal.AsSpan(diagnostics)[..fromLexer], CollectionsMarshal.AsSpan(diagnostics)[fromLexer..]);

        // Warnings of this library, which PostgreSQL does not have. They come behind everything PostgreSQL says.
        if (nul >= 0)
        {
            AddWarning(LexDiagnosticCode.TextAfterNul, visibleEnd);
        }

        bool hasSurrogates = part.ContainsAnyInRange('\uD800', '\uDFFF');
        int loneSurrogate = hasSurrogates ? FirstLoneSurrogate(part) : -1;
        if (loneSurrogate >= 0)
        {
            AddWarning(LexDiagnosticCode.LoneSurrogate, span.Start + loneSurrogate);
        }

        return new LexedText(source, span, visibleEnd, tokens, sorted, maxDepth, hasSurrogates, loneSurrogate >= 0);

        void AddWarning(LexDiagnosticCode code, int position) =>
            sorted = [.. sorted, new LexDiagnostic(code, tokens.Length, LexStage.Lexer, sorted.Length, position, NearKind.None, 0, 0, tokens.Length - 1)];
    }

    private static LexDiagnostic[] Merge(ReadOnlySpan<LexDiagnostic> lexer, ReadOnlySpan<LexDiagnostic> filter)
    {
        var merged = new LexDiagnostic[lexer.Length + filter.Length];
        int next = 0;
        int count = 0;
        foreach (LexDiagnostic diagnostic in lexer)
        {
            while (next < filter.Length && LexDiagnostic.CompareKeys(filter[next], diagnostic) < 0)
            {
                merged[count++] = filter[next++];
            }

            merged[count++] = diagnostic;
        }

        filter[next..].CopyTo(merged.AsSpan(count));
        return merged;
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
    /// stands for "no position". PostgreSQL gets the part of the text that was lexed, and counts from its beginning.
    /// </summary>
    public int CursorPosition(int offset)
    {
        if (offset < 0)
        {
            return 0;
        }

        offset = Math.Min(offset, VisibleEnd);
        if (!_hasSurrogates)
        {
            return offset - Start + 1;
        }

        // To the text a place inside of a pair is its start. For the part, half of a pair at its end is a character.
        bool endsInsidePair = offset == End && offset > Start && offset < Text.Length && char.IsSurrogatePair(Text[offset - 1], Text[offset]);
        return Source.ToPostgresPosition(offset) - Source.ToPostgresPosition(Start) + (endsInsidePair ? 2 : 1);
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
