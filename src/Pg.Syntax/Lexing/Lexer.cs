using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>
/// PostgreSQL's core lexer (<c>core_yylex</c>, scan.l), written by hand (lexer.md §4, §9). It turns the whole text
/// into tokens at once and never throws; where PostgreSQL raises an error it records a diagnostic, emits a token
/// that covers what the failing rule matched, and goes on.
/// </summary>
/// <remarks>
/// flex picks the longest match, and on a tie the earlier rule. Each procedure here states which rules compete at
/// its first character and how they resolve. Where flex rescans (operator runs, nested comments, dollar quotes),
/// the procedures are single passes that give the same tokens.
/// </remarks>
internal ref partial struct Lexer<TKeywords>
    where TKeywords : struct, IKeywordLookup
{
    /// <summary>NAMEDATALEN: identifiers keep at most 63 bytes, and an operator of 64 characters is an error.</summary>
    internal const int NameDataLength = 64;

    /// <summary>
    /// The number of bytes at which a literal fails in PostgreSQL (A-01): scan.l's literal buffer doubles, and the
    /// size after 2^29 is more than PostgreSQL allocates in one piece.
    /// </summary>
    internal const int LiteralByteLimit = 1 << 29;

    private const int CheckInterval = 1 << 16;  // the characters after which a cancellation is noticed

    private ReadOnlySpan<char> _s;              // the text up to the end of what PostgreSQL sees: the first U+0000 at most
    private readonly BackslashQuoteMode _backslashQuote;
    private readonly TKeywords _keywords;
    private readonly int _literalLimit;
    private readonly CancellationToken _cancellationToken;
    private readonly QuoteRepair[]? _repairs;   // for recovery: what is done about quotes whose partner is missing
    private int _literalErrorOffset;            // where the first escape error of the string being read starts
    private int _p;
    private TokenData[] _tokens;
    private int _count;
    private List<LexDiagnostic>? _diagnostics;

    /// <param name="start">Where the lexer begins. It does not look at what comes before that.</param>
    /// <param name="repairs">
    /// What recovery does about quotes whose partner is missing (Parser.Quotes.cs): literals and quoted identifiers that end at
    /// a line or at a place if they have not ended before, and quotes that are passed over. PostgreSQL knows no such thing; null
    /// for its tokens.
    /// </param>
    public Lexer(
        ReadOnlySpan<char> visibleText, int start, TKeywords keywords, BackslashQuoteMode backslashQuote, int literalLimit, QuoteRepair[]? repairs,
        CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        _repairs = repairs;
        _s = visibleText;
        _p = start;
        _keywords = keywords;
        _backslashQuote = backslashQuote;
        _literalLimit = literalLimit;
        _tokens = ArrayPool<TokenData>.Shared.Rent(((visibleText.Length - start) / 5) + 16);
    }

    /// <summary>Lexes the text and hands out the tokens (the last one is the end of the file) and the diagnostics.</summary>
    public (TokenData[] Tokens, List<LexDiagnostic>? Diagnostics) Run()
    {
        ReadOnlySpan<char> s = _s;
        _cancellationToken.ThrowIfCancellationRequested();
        int nextCheck = _p + CheckInterval;
        while (true)
        {
            // Trivia can only start with whitespace, - or /. Most tokens follow the token before them directly, or
            // after one blank, so the call is worth avoiding.
            int start = _p;
            char c = At(start);
            if (c <= ' ' || c == '-' || c == '/')
            {
                SkipTrivia();
                start = _p;
                if (start >= s.Length)
                {
                    Add(SyntaxKind.EndOfFileToken, s.Length, 0);
                    break;
                }

                c = s[start];
            }

            if (start >= nextCheck)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                nextCheck = start + CheckInterval;
            }

            switch (CharClasses.Of(c))
            {
                case CharClass.Ident:
                    ScanIdentifierOrKeyword(start);
                    break;
                case CharClass.PrefixB when At(start + 1) == '\'':
                    ScanQuoted(start, QuoteKind.Bit);
                    break;
                case CharClass.PrefixX when At(start + 1) == '\'':
                    ScanQuoted(start, QuoteKind.Hex);
                    break;
                case CharClass.PrefixE when At(start + 1) == '\'':
                    ScanQuoted(start, QuoteKind.Escape);
                    break;
                case CharClass.PrefixN when At(start + 1) == '\'':
                    // {xnstart} with yyless(1): the keyword NCHAR if the active table has one, else the identifier n.
                    // The quote then starts an ordinary string, or recovery passes over it, and then the n is a name.
                    SyntaxKind nchar = IsPassedOver(start + 1) ? SyntaxKind.None : _keywords.Lookup("nchar");
                    Add(nchar != SyntaxKind.None ? nchar : SyntaxKind.IdentifierToken, start, 1, nchar == SyntaxKind.None && c == 'N' ? TokenFlags.NeedsDowncase : TokenFlags.None);
                    _p = start + 1;
                    break;
                case CharClass.PrefixU when At(start + 1) == '&':
                    switch (At(start + 2))
                    {
                        case '\'':
                            ScanQuoted(start, QuoteKind.Unicode);
                            break;
                        case '"':
                            ScanQuotedIdentifier(start, unicode: true);
                            break;
                        default:
                            // {xufailed} with yyless(1): the identifier u; the & is scanned again as an operator.
                            Add(SyntaxKind.IdentifierToken, start, 1, c == 'U' ? TokenFlags.NeedsDowncase : TokenFlags.None);
                            _p = start + 1;
                            break;
                    }

                    break;
                case CharClass.PrefixB or CharClass.PrefixX or CharClass.PrefixE or CharClass.PrefixN or CharClass.PrefixU:
                    ScanIdentifierOrKeyword(start);
                    break;
                case CharClass.Digit:
                    ScanNumber(start);
                    break;
                case CharClass.Dot:
                    if (At(start + 1) == '.')
                    {
                        Add(SyntaxKind.DotDotToken, start, 2);      // {dot_dot}; "..." is ".." "."
                        _p = start + 2;
                    }
                    else if (CharClasses.IsDigit(At(start + 1)))
                    {
                        ScanNumber(start);
                    }
                    else
                    {
                        Add(SyntaxKind.DotToken, start, 1);
                        _p = start + 1;
                    }

                    break;
                case CharClass.Dollar:
                    ScanDollar(start);
                    break;
                case CharClass.Quote:
                    ScanQuoted(start, QuoteKind.Plain);
                    break;
                case CharClass.DoubleQuote:
                    ScanQuotedIdentifier(start, unicode: false);
                    break;
                case CharClass.Colon:
                    // ':' is no operator character, so ":=>" is ":=" ">" and ":::" is "::" ":".
                    char afterColon = At(start + 1);
                    if (afterColon is ':' or '=')
                    {
                        Add(afterColon == ':' ? SyntaxKind.ColonColonToken : SyntaxKind.ColonEqualsToken, start, 2);
                        _p = start + 2;
                    }
                    else
                    {
                        Add(SyntaxKind.ColonToken, start, 1);
                        _p = start + 1;
                    }

                    break;
                case CharClass.Punct:
                    Add(PunctuationKind(c), start, 1);
                    _p = start + 1;
                    break;
                case CharClass.Operator:
                    ScanOperatorRun(start);
                    break;
                default:
                    // {other}. gram.y has no such terminal, so the parser reports a syntax error at it.
                    Add(SyntaxKind.OtherCharacterToken, start, 1);
                    _p = start + 1;
                    break;
            }
        }

        TokenData[] tokens = GC.AllocateUninitializedArray<TokenData>(_count);
        LongArrays.Copy(_tokens.AsSpan(0, _count), tokens, _cancellationToken);
        ArrayPool<TokenData>.Shared.Return(_tokens);
        _tokens = [];
        return (tokens, _diagnostics);
    }

    /// <summary>The character at an index, or U+0000 past the end. The visible text itself contains no U+0000.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly char At(int index) => (uint)index < (uint)_s.Length ? _s[index] : '\0';

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(SyntaxKind kind, int start, int length, TokenFlags flags = TokenFlags.None, int aux = 0)
    {
        TokenData[] tokens = _tokens;
        int count = _count;
        if ((uint)count >= (uint)tokens.Length)
        {
            tokens = Grow();
        }

        _count = count + 1;
        ref TokenData token = ref tokens[count];
        token.Start = start;
        token.Length = length;
        token.Kind = kind;
        token.Flags = flags;
        token.Aux = aux;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private TokenData[] Grow()
    {
        TokenData[] larger = ArrayPool<TokenData>.Shared.Rent(_tokens.Length * 2);
        LongArrays.Copy(_tokens.AsSpan(0, _count), larger, _cancellationToken);
        ArrayPool<TokenData>.Shared.Return(_tokens);
        return _tokens = larger;
    }

    /// <summary>
    /// Records a diagnostic of the token that is being read: PostgreSQL raises it while it reads the token with
    /// the next index.
    /// </summary>
    private void Report(LexDiagnosticCode code, int position, NearKind near = NearKind.None, int nearStart = 0, int nearLength = 0, long bytes = 0)
    {
        _diagnostics ??= new List<LexDiagnostic>(4);
        _diagnostics.Add(new LexDiagnostic(code, _count, LexStage.Lexer, _diagnostics.Count, position, near, nearStart, nearLength, _count, bytes));
    }

    /// <summary>An error of the form "message at or near "text"", where the text is what the failing rule matched.</summary>
    private void ReportNear(LexDiagnosticCode code, int start, int length) => Report(code, start, NearKind.Text, start, length);

    // ---- Whitespace and comments (lexer.md §4.1, §4.2) ----

    private void SkipTrivia()
    {
        ReadOnlySpan<char> s = _s;
        int p = _p;
        while (p < s.Length)
        {
            char c = s[p];
            if (c is ' ' or '\n' or '\t' or '\r' or '\f' or '\v')
            {
                // One blank between two tokens is the common case; a longer run is skipped at once.
                p++;
                if (p < s.Length && s[p] <= ' ')
                {
                    int rest = s[p..].IndexOfAnyExcept(CharClasses.Space);
                    p = rest < 0 ? s.Length : p + rest;
                }
            }
            else if (c == '-' && p + 1 < s.Length && s[p + 1] == '-')
            {
                // {comment}: to the end of the line. It is at least as long as {operator} and comes first.
                int rest = s[p..].IndexOfAny('\n', '\r');
                p = rest < 0 ? s.Length : p + rest;
            }
            else if (c == '/' && p + 1 < s.Length && s[p + 1] == '*')
            {
                p = SkipBlockComment(p);
            }
            else
            {
                break;
            }
        }

        _p = p;
    }

    /// <summary>
    /// A <c>/* */</c> comment, which nests. In flex's xc state <c>/*</c> opens a level (the yyless(2) of
    /// <c>{xcstart}</c> gives back whatever follows it), a run of stars followed by a slash closes one, and
    /// everything else is skipped. So <c>/*/</c> closes nothing.
    /// </summary>
    private int SkipBlockComment(int start)
    {
        ReadOnlySpan<char> s = _s;
        int depth = 0;
        int i = start + 2;
        while (true)
        {
            int rest = s[i..].IndexOfAny('*', '/');
            if (rest < 0)
            {
                // L-01. PostgreSQL is reading the token after the comment, which can only be the end of the file.
                ReportNear(LexDiagnosticCode.UnterminatedComment, start, s.Length - start);
                return s.Length;
            }

            i += rest;
            if (s[i] == '/')
            {
                if (i + 1 < s.Length && s[i + 1] == '*')
                {
                    depth++;
                    i += 2;
                }
                else
                {
                    i++;
                }

                continue;
            }

            do
            {
                i++;
            }
            while (i < s.Length && s[i] == '*');
            if (i < s.Length && s[i] == '/')
            {
                i++;
                if (depth == 0)
                {
                    return i;
                }

                depth--;
            }
        }
    }

    // ---- Punctuation and operators (lexer.md §4.3, §9.4) ----

    private static SyntaxKind PunctuationKind(char c) => c switch
    {
        ',' => SyntaxKind.CommaToken,
        '(' => SyntaxKind.OpenParenToken,
        ')' => SyntaxKind.CloseParenToken,
        '[' => SyntaxKind.OpenBracketToken,
        ']' => SyntaxKind.CloseBracketToken,
        _ => SyntaxKind.SemicolonToken,
    };

    /// <summary>
    /// A run of operator characters, which flex matches as one <c>{operator}</c> and then cuts: before a comment
    /// start inside it, and before trailing <c>+</c> and <c>-</c> unless the operator contains a character that
    /// is no SQL operator character. What it gives back is scanned again, so one run can be several tokens.
    /// This is one pass with the same result.
    /// </summary>
    private void ScanOperatorRun(int start)
    {
        ReadOnlySpan<char> s = _s;

        // The operator ends where the run ends, or before a comment start inside the run. A comment can only
        // start at offset 1 or later here: at offset 0 it was skipped as trivia. The search must stop at the
        // cut: after a comment the run may go on, and looking for its end from every cut again would be
        // quadratic.
        int cut = start + 1;
        while (cut < s.Length)
        {
            char c = s[cut];
            if (CharClasses.Of(c) != CharClass.Operator
                || (cut + 1 < s.Length && ((c == '/' && s[cut + 1] == '*') || (c == '-' && s[cut + 1] == '-'))))
            {
                break;
            }

            cut++;
        }

        // Facts about [start, cut), which hold for every operator cut from it: the last character that blocks
        // stripping, and the last character that is no sign.
        int lastBlocking = -1;
        int lastNonSign = -1;
        for (int j = start; j < cut; j++)
        {
            char c = s[j];
            if (c is '~' or '!' or '@' or '#' or '^' or '&' or '|' or '`' or '?' or '%')
            {
                lastBlocking = j;
            }

            if (c is not ('+' or '-'))
            {
                lastNonSign = j;
            }
        }

        int i = start;
        while (i < cut)
        {
            int n = cut - i;
            if (n > 1 && s[cut - 1] is '+' or '-' && lastBlocking < i)
            {
                n = Math.Max(1, lastNonSign + 1 - i);
            }

            AddOperator(i, n);
            i += n;
            if ((i - start) % CheckInterval == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();      // the run can be the whole text, and each sign a token
            }
        }

        _p = cut;
    }

    /// <summary>
    /// One operator of <paramref name="length"/> characters. A single self character and the five fixed pairs are
    /// tokens of their own: the rules <c>{self}</c>, <c>{less_equals}</c> and so on win a tie against
    /// <c>{operator}</c>, and <c>{operator}</c> itself returns them after cutting.
    /// </summary>
    private void AddOperator(int start, int length)
    {
        char c = _s[start];
        SyntaxKind kind = SyntaxKind.OperatorToken;
        if (length == 1)
        {
            kind = c switch
            {
                '+' => SyntaxKind.PlusToken,
                '-' => SyntaxKind.MinusToken,
                '*' => SyntaxKind.AsteriskToken,
                '/' => SyntaxKind.SlashToken,
                '%' => SyntaxKind.PercentToken,
                '^' => SyntaxKind.CaretToken,
                '<' => SyntaxKind.LessThanToken,
                '>' => SyntaxKind.GreaterThanToken,
                '=' => SyntaxKind.EqualsToken,
                _ => SyntaxKind.OperatorToken,
            };
        }
        else if (length == 2)
        {
            kind = (c, _s[start + 1]) switch
            {
                ('=', '>') => SyntaxKind.EqualsGreaterToken,
                ('>', '=') => SyntaxKind.GreaterEqualsToken,
                ('<', '=') => SyntaxKind.LessEqualsToken,
                ('<', '>') or ('!', '=') => SyntaxKind.NotEqualsToken,
                _ => SyntaxKind.OperatorToken,
            };
        }

        if (length >= NameDataLength)
        {
            ReportNear(LexDiagnosticCode.OperatorTooLong, start, length);      // L-14
            Add(kind, start, length, TokenFlags.HasLexError);
        }
        else
        {
            Add(kind, start, length);
        }
    }

    // ---- Identifiers and keywords (lexer.md §4.7) ----

    /// <summary>The end of the longest run of identifier characters from <paramref name="start"/> on.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly int IdentifierRunEnd(int start)
    {
        int rest = _s[start..].IndexOfAny(CharClasses.IdentifierStop);
        return rest < 0 ? _s.Length : start + rest;
    }

    private void ScanIdentifierOrKeyword(int start)
    {
        // Most words are short and ASCII. One pass over such a word finds its end, whether it has a capital
        // letter, and the hash the keyword lookup needs.
        const int ShortWord = 32;
        ReadOnlySpan<char> s = _s;
        int limit = Math.Min(s.Length, start + ShortWord);
        int end = start;
        uint hash = KeywordTable.HashSeed;
        bool hasCapital = false;
        bool complete = false;
        while (end < limit)
        {
            uint c = s[end];
            if (c >= 0x80)
            {
                break;
            }

            byte part = CharClasses.IdentifierPart((char)c);
            if (part == 0)
            {
                complete = true;
                break;
            }

            if (part == 2)
            {
                hasCapital = true;
                c |= 0x20;
            }

            hash = (hash ^ c) * KeywordTable.HashPrime;
            end++;
        }

        if (complete || end == s.Length)
        {
            _p = end;
            SyntaxKind shortKeyword = _keywords.Lookup(s[start..end], hash);
            if (shortKeyword != SyntaxKind.None)
            {
                Add(shortKeyword, start, end - start);
            }
            else
            {
                // At most 32 bytes: never truncated.
                Add(SyntaxKind.IdentifierToken, start, end - start, hasCapital ? TokenFlags.NeedsDowncase : TokenFlags.None);
            }

            return;
        }

        // A long word, or one with a character outside ASCII.
        end = IdentifierRunEnd(end);
        ReadOnlySpan<char> word = s[start..end];
        _p = end;
        SyntaxKind keyword = _keywords.Lookup(word);
        if (keyword != SyntaxKind.None)
        {
            Add(keyword, start, word.Length);
            return;
        }

        TokenFlags flags = word.ContainsAnyInRange('A', 'Z') ? TokenFlags.NeedsDowncase : TokenFlags.None;

        // downcase_truncate_identifier: 64 bytes or more are cut, with a NOTICE. A UTF-16 unit is at least one
        // byte and at most three.
        if (word.Length >= NameDataLength || (word.Length * 3 >= NameDataLength && Encoding.UTF8.GetByteCount(word) >= NameDataLength))
        {
            Report(LexDiagnosticCode.IdentifierTruncated, -1);     // N-01
            flags |= TokenFlags.Truncated;
        }

        Add(SyntaxKind.IdentifierToken, start, word.Length, flags);
    }

    /// <summary>
    /// A quoted identifier (lexer.md §4.10): to the next double quote that is not doubled. <c>U&amp;"…"</c> is
    /// de-escaped and truncated by the filter, not here.
    /// </summary>
    private void ScanQuotedIdentifier(int start, bool unicode)
    {
        ReadOnlySpan<char> s = _s;
        int bodyStart = start + (unicode ? 3 : 1);
        TokenFlags flags = TokenFlags.None;
        if (_repairs is not null && PassesOverQuote(start, bodyStart - 1))
        {
            return;
        }

        int i = ScanPlainSegment(bodyStart, '"', ref flags);
        if (_repairs is not null && QuoteRepair.Find(_repairs, start) is { Kind: not QuoteRepairKind.None } repair
            && EndOf(repair, bodyStart) is int end && (i < 0 || i > end))
        {
            Add(unicode ? SyntaxKind.UnicodeIdentifierToken : SyntaxKind.IdentifierToken, start, end - start, flags | TokenFlags.Unterminated | TokenFlags.HasLexError);
            _p = end;
            return;
        }

        if (i < 0)
        {
            if (!ReportLiteralTooLarge(start, s.Length - start, unicode ? LiteralShape.UnicodeIdentifier : LiteralShape.Identifier))
            {
                ReportNear(LexDiagnosticCode.UnterminatedIdentifier, start, s.Length - start);     // L-06
            }

            Add(unicode ? SyntaxKind.UnicodeIdentifierToken : SyntaxKind.IdentifierToken, start, s.Length - start, flags | TokenFlags.Unterminated | TokenFlags.HasLexError);
            _p = s.Length;
            return;
        }

        int length = i + 1 - start;
        _p = i + 1;
        if (i == bodyStart)
        {
            // L-07: the text from the token's start through the closing quote, so the message ends in """".
            ReportNear(LexDiagnosticCode.ZeroLengthIdentifier, start, length);
            flags |= TokenFlags.HasLexError;
        }
        else if (ReportLiteralTooLarge(start, length, unicode ? LiteralShape.UnicodeIdentifier : LiteralShape.Identifier))
        {
            flags |= TokenFlags.HasLexError;
        }
        else if (!unicode && HasNameDataLength(s[bodyStart..i]))
        {
            Report(LexDiagnosticCode.IdentifierTruncated, -1);     // N-01
            flags |= TokenFlags.Truncated;
        }

        Add(unicode ? SyntaxKind.UnicodeIdentifierToken : SyntaxKind.IdentifierToken, start, length, flags);
    }

    /// <summary>
    /// Whether the value of a quoted identifier has 64 bytes or more. Each UTF-16 unit of the body is at most three
    /// bytes of the value, and two units are at least one (a doubled quote).
    /// </summary>
    private static bool HasNameDataLength(ReadOnlySpan<char> body) =>
        body.Length >= 2 * NameDataLength || (body.Length * 3 >= NameDataLength && QuotedIdentifierByteCount(body) >= NameDataLength);

    /// <summary>The UTF-8 length of a quoted identifier's value: its body with each doubled quote counted once.</summary>
    private static int QuotedIdentifierByteCount(ReadOnlySpan<char> body)
    {
        int doubled = 0;
        for (int i = body.IndexOf('"'); i >= 0;)
        {
            doubled++;
            int next = body[(i + 2)..].IndexOf('"');
            i = next < 0 ? -1 : i + 2 + next;
        }

        return Encoding.UTF8.GetByteCount(body) - doubled;
    }

    // ---- $: parameters and dollar quotes (lexer.md §4.6) ----

    private void ScanDollar(int start)
    {
        ReadOnlySpan<char> s = _s;
        char next = At(start + 1);
        if (CharClasses.IsDigit(next))
        {
            // {param} against {param_junk}; a parameter never contains an underscore.
            int end = start + 2;
            while (end < s.Length && CharClasses.IsDigit(s[end]))
            {
                end++;
            }

            if (end < s.Length && CharClasses.IsIdentifierStart(s[end]))
            {
                int junkEnd = IdentifierRunEnd(end);
                ReportNear(LexDiagnosticCode.TrailingJunkAfterParameter, start, junkEnd - start);      // L-16
                Add(SyntaxKind.ParameterToken, start, junkEnd - start, TokenFlags.HasLexError);
                _p = junkEnd;
                return;
            }

            long value = 0;
            for (int i = start + 1; i < end && value <= int.MaxValue; i++)
            {
                value = (value * 10) + (s[i] - '0');
            }

            _p = end;
            if (value > int.MaxValue)
            {
                ReportNear(LexDiagnosticCode.ParameterTooLarge, start, end - start);       // L-15
                Add(SyntaxKind.ParameterToken, start, end - start, TokenFlags.HasLexError);
            }
            else
            {
                Add(SyntaxKind.ParameterToken, start, end - start, TokenFlags.None, (int)value);
            }

            return;
        }

        // {dolqdelim}: $, an optional tag, $. The tag starts like an identifier and has no $ in it.
        int tagEnd = start + 1;
        if (next != '$' && CharClasses.IsIdentifierStart(next))
        {
            int rest = s[tagEnd..].IndexOfAny(CharClasses.DollarTagStop);
            tagEnd = rest < 0 ? s.Length : tagEnd + rest;
        }

        if (tagEnd < s.Length && s[tagEnd] == '$' && (next == '$' || tagEnd > start + 1))
        {
            ScanDollarQuoted(start, tagEnd + 1 - start);
            return;
        }

        // {dolqfailed} with yyless(1), or {other}: the $ alone. A tag after it is scanned again, as an identifier.
        Add(SyntaxKind.OtherCharacterToken, start, 1);
        _p = start + 1;
    }

    /// <summary>
    /// The body of a dollar-quoted string, which ends at the first occurrence of its opener. flex tries a
    /// delimiter at every <c>$</c> and, if it is another one, goes on at that delimiter's closing <c>$</c>
    /// (yyless), so <c>$a$x$b$y$a$</c> has the value <c>x$b$y</c>. One pass, whatever the length of the tag.
    /// </summary>
    private void ScanDollarQuoted(int start, int openerLength)
    {
        ReadOnlySpan<char> s = _s;
        ReadOnlySpan<char> opener = s.Slice(start, openerLength);
        int i = start + openerLength;
        while (true)
        {
            int rest = s[i..].IndexOf('$');
            if (rest < 0)
            {
                if (!ReportLiteralTooLarge(start, s.Length - start, LiteralShape.Dollar))
                {
                    ReportNear(LexDiagnosticCode.UnterminatedDollarString, start, s.Length - start);       // L-05
                }

                Add(SyntaxKind.StringLiteralToken, start, s.Length - start, TokenFlags.Unterminated | TokenFlags.HasLexError);
                _p = s.Length;
                return;
            }

            i += rest;

            // The delimiter candidate at this $.
            int tagEnd = i + 1;
            if (tagEnd < s.Length && s[tagEnd] != '$' && CharClasses.IsIdentifierStart(s[tagEnd]))
            {
                int tagRest = s[tagEnd..].IndexOfAny(CharClasses.DollarTagStop);
                tagEnd = tagRest < 0 ? s.Length : tagEnd + tagRest;
            }

            if (tagEnd < s.Length && s[tagEnd] == '$')
            {
                if (tagEnd + 1 - i == openerLength && s.Slice(i, openerLength).SequenceEqual(opener))
                {
                    int end = tagEnd + 1;
                    Add(SyntaxKind.StringLiteralToken, start, end - start, ReportLiteralTooLarge(start, end - start, LiteralShape.Dollar) ? TokenFlags.HasLexError : TokenFlags.None);
                    _p = end;
                    return;
                }

                i = tagEnd;     // another delimiter: its closing $ may open the right one
            }
            else
            {
                i = tagEnd;     // {dolqfailed} or a lone $: plain text
            }
        }
    }
}
