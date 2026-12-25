using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Pg.Syntax.Diagnostics;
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
        SourceText source, TextSpan span, int visibleEnd, TokenData[] tokens, LexDiagnostic[] diagnostics, int maxBracketDepth, bool hasSurrogates, bool hasLoneSurrogate, bool hasOpenComment)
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
        HasOpenComment = hasOpenComment;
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

    /// <summary>The same after the parser or the lexer has failed. If the lexer fails again, the whole text is one token.</summary>
    /// <param name="lex">For the tests: a lexer that fails.</param>
    public static LexedText LexOrTakeWhole(
        SourceText text, TextSpan span, BackslashQuoteMode backslashQuote, CancellationToken cancellationToken, Func<LexedText>? lex = null)
    {
        try
        {
            return lex is null ? Lex(text, span, backslashQuote, cancellationToken: cancellationToken) : lex();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return TakeWhole(text, span);
        }
    }

    /// <summary>A text without the lexer: one token that is none of PostgreSQL's.</summary>
    internal static LexedText TakeWhole(SourceText text, TextSpan span)
    {
        int nul = text.AsSpan(span).IndexOf('\0');
        int end = nul < 0 ? span.End : span.Start + nul;
        TokenData[] tokens =
        [
            .. end == span.Start ? (TokenData[])[] : [new TokenData { Kind = SyntaxKind.OtherCharacterToken, Start = span.Start, Length = end - span.Start }],
            new TokenData { Kind = SyntaxKind.EndOfFileToken, Start = end },
        ];
        return new LexedText(text, span, end, tokens, [], 0, false, false, false);
    }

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
        bool hasOpenComment = fromLexer > 0 && diagnostics![^1].Code == LexDiagnosticCode.UnterminatedComment;      // it runs to the end, so nothing comes behind it
        int maxDepth = filter ? TokenFilter.Run(visible, tokens, ref diagnostics, cancellationToken) : 0;

        // The filter's diagnostics were added after the lexer's. Each of the two is in the order of the key, and by the key each
        // stands where PostgreSQL raises it: with the token it was reading at that moment.
        LexDiagnostic[] sorted = diagnostics is null ? []
            : Merge(CollectionsMarshal.AsSpan(diagnostics)[..fromLexer], CollectionsMarshal.AsSpan(diagnostics)[fromLexer..], cancellationToken);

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

        return new LexedText(source, span, visibleEnd, tokens, sorted, maxDepth, hasSurrogates, loneSurrogate >= 0, hasOpenComment);

        void AddWarning(LexDiagnosticCode code, int position) =>
            sorted = [.. sorted, new LexDiagnostic(code, tokens.Length, LexStage.Lexer, sorted.Length, position, NearKind.None, 0, 0, tokens.Length - 1)];
    }

    /// <summary>Puts two lists together that are each in the order of the key.</summary>
    internal static LexDiagnostic[] Merge(ReadOnlySpan<LexDiagnostic> lexer, ReadOnlySpan<LexDiagnostic> filter, CancellationToken cancellationToken)
    {
        LexDiagnostic[] merged = new LexDiagnostic[lexer.Length + filter.Length];
        int fromLexer = 0;
        int fromFilter = 0;
        while (fromLexer < lexer.Length && fromFilter < filter.Length)
        {
            int count = fromLexer + fromFilter;
            if (count % (1 << 14) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            merged[count] = LexDiagnostic.CompareKeys(filter[fromFilter], lexer[fromLexer]) < 0 ? filter[fromFilter++] : lexer[fromLexer++];
        }

        LongArrays.Copy(lexer[fromLexer..], merged.AsSpan(fromLexer + fromFilter), cancellationToken);
        LongArrays.Copy(filter[fromFilter..], merged.AsSpan(lexer.Length + fromFilter), cancellationToken);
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
/// <param name="Descriptor">What it has in common with others of its kind.</param>
/// <param name="CursorPosition">One-based, in characters; 0 if there is none.</param>
/// <param name="Position">The UTF-16 offset it points at; -1 if there is none.</param>
internal readonly record struct RenderedDiagnostic(DiagnosticDescriptor Descriptor, string Message, int CursorPosition, int Position, int Token = -1)
{
    public string Id => Descriptor.Id;

    /// <summary><c>ERROR</c>, <c>WARNING</c> or <c>NOTICE</c>, as PostgreSQL writes it.</summary>
    public string Severity => Descriptor.Severity switch
    {
        DiagnosticSeverity.Error => "ERROR",
        DiagnosticSeverity.Warning => "WARNING",
        _ => "NOTICE",
    };

    public string SqlState => Descriptor.SqlState ?? "";

    public string? Hint => Descriptor.Hint;

    /// <summary>PostgreSQL's DETAIL line, which only a few errors of the parser have.</summary>
    public string? Detail => Descriptor.Detail;
}

/// <summary>The texts of the lexer's and the filter's diagnostics (lexer.md §5).</summary>
internal static class LexMessages
{
    private static readonly DiagnosticDescriptor[] s_descriptors = DiagnosticDescriptor.ForCodes<LexDiagnosticCode>(Describe);

    /// <summary>All of them, without the one for no error.</summary>
    public static ReadOnlySpan<DiagnosticDescriptor> Descriptors => s_descriptors.AsSpan(1);

    public static RenderedDiagnostic Render(LexedText lexed, LexDiagnostic diagnostic)
    {
        DiagnosticDescriptor descriptor = s_descriptors[(int)diagnostic.Code];
        (string? first, string? second) = diagnostic.Code switch
        {
            LexDiagnosticCode.IdentifierTruncated => Truncation(lexed, diagnostic.Token),
            LexDiagnosticCode.InvalidByteSequence => (InvalidByteSequence(diagnostic.Bytes), null),
            _ => (null, null),
        };

        // scanner_yyerror: "<message> at or near "<text>"", with the text printed as it is, or "at end of input".
        string message = descriptor.Format(first, second);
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

        return new RenderedDiagnostic(descriptor, message, lexed.CursorPosition(diagnostic.Position), diagnostic.Position, diagnostic.Token);
    }

    // No arm for all other codes: the compiler then names a code without a text (CS8509). It would also like one for numbers that
    // are no code at all (CS8524).
#pragma warning disable CS8524
    private static DiagnosticDescriptor Describe(LexDiagnosticCode code, string id)
    {
        const string BackslashQuoteHint = "Use '' to write quotes in strings. \\' is insecure in client-only encodings.";
        return code switch
        {
            LexDiagnosticCode.None => Error("", ""),
            LexDiagnosticCode.UnterminatedComment => Syntax("unterminated /* comment"),
            LexDiagnosticCode.UnterminatedBitString => Syntax("unterminated bit string literal"),
            LexDiagnosticCode.UnterminatedHexString => Syntax("unterminated hexadecimal string literal"),
            LexDiagnosticCode.UnterminatedString => Syntax("unterminated quoted string"),
            LexDiagnosticCode.UnterminatedDollarString => Syntax("unterminated dollar-quoted string"),
            LexDiagnosticCode.UnterminatedIdentifier => Syntax("unterminated quoted identifier"),
            LexDiagnosticCode.ZeroLengthIdentifier => Syntax("zero-length delimited identifier"),
            LexDiagnosticCode.InvalidSurrogatePair => Syntax("invalid Unicode surrogate pair"),
            LexDiagnosticCode.InvalidUnicodeEscape => Error(SqlStates.InvalidEscapeSequence, "invalid Unicode escape", "Unicode escapes must be \\uXXXX or \\UXXXXXXXX."),
            LexDiagnosticCode.InvalidUnicodeEscapeValue => Syntax("invalid Unicode escape value"),
            LexDiagnosticCode.UnsafeBackslashQuote => Error(SqlStates.NonstandardUseOfEscapeCharacter, "unsafe use of \\' in a string literal", BackslashQuoteHint),
            LexDiagnosticCode.InvalidByteSequence => Error(SqlStates.CharacterNotInRepertoire, "invalid byte sequence for encoding \"UTF8\": {0}"),
            LexDiagnosticCode.OperatorTooLong => Syntax("operator too long"),
            LexDiagnosticCode.ParameterTooLarge => Syntax("parameter number too large"),
            LexDiagnosticCode.TrailingJunkAfterParameter => Syntax("trailing junk after parameter"),
            LexDiagnosticCode.InvalidHexInteger => Syntax("invalid hexadecimal integer"),
            LexDiagnosticCode.InvalidOctalInteger => Syntax("invalid octal integer"),
            LexDiagnosticCode.InvalidBinaryInteger => Syntax("invalid binary integer"),
            LexDiagnosticCode.TrailingJunkAfterNumber => Syntax("trailing junk after numeric literal"),
            LexDiagnosticCode.IdentifierTruncated => new(id, DiagnosticSeverity.Notice, SqlStates.NameTooLong, "identifier \"{0}\" will be truncated to \"{1}\""),
            LexDiagnosticCode.UescapeNotString => Syntax("UESCAPE must be followed by a simple string literal"),
            LexDiagnosticCode.InvalidUescapeCharacter => Syntax("invalid Unicode escape character"),
            LexDiagnosticCode.InvalidUnicodeEscapeInUnicodeLiteral => Error(SqlStates.SyntaxError, "invalid Unicode escape", "Unicode escapes must be \\XXXX or \\+XXXXXX."),
            LexDiagnosticCode.InvalidUnicodeEscapeValueInUnicodeLiteral => Error(SqlStates.SyntaxError, "invalid Unicode escape value"),
            LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral => Error(SqlStates.SyntaxError, "invalid Unicode surrogate pair"),
            LexDiagnosticCode.LiteralTooLarge => Error(SqlStates.InternalError, "invalid memory alloc request size 1073741824"),
            LexDiagnosticCode.TextAfterNul => DiagnosticDescriptor.OfLibrary(id, "the text from the first U+0000 on is ignored: PostgreSQL cannot receive it"),
            LexDiagnosticCode.LoneSurrogate => DiagnosticDescriptor.OfLibrary(id, "the text contains a lone surrogate, which is treated as U+FFFD"),
        };

        // What scan.l raises with yyerror: a syntax error that names the place.
        DiagnosticDescriptor Syntax(string message) => new(id, DiagnosticSeverity.Error, SqlStates.SyntaxError, message, namesPlace: true);

        DiagnosticDescriptor Error(string sqlState, string messageFormat, string? hint = null) => new(id, DiagnosticSeverity.Error, sqlState, messageFormat, hint: hint);
    }
#pragma warning restore CS8524

    private static string InvalidByteSequence(long packed)
    {
        var bytes = new StringBuilder();
        int count = (int)(packed >> 32);
        for (int i = 0; i < count; i++)
        {
            bytes.Append(i == 0 ? "0x" : " 0x").Append(((byte)(packed >> (8 * i))).ToString("x2", CultureInfo.InvariantCulture));
        }

        return bytes.ToString();
    }

    /// <summary>scansup.c's NOTICE: the whole identifier, and the prefix that is kept.</summary>
    private static (string Full, string Kept) Truncation(LexedText lexed, int tokenIndex)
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

        return (full, kept);
    }
}
