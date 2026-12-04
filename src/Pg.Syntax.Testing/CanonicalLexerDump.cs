using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Testing;

/// <summary>PostgreSQL's <c>backslash_quote</c> setting, for the dumps.</summary>
public enum BackslashQuoteSetting
{
    /// <summary>PostgreSQL's default: <c>\'</c> is allowed, because the client encoding is UTF-8.</summary>
    SafeEncoding,

    /// <summary><c>\'</c> is always allowed.</summary>
    On,

    /// <summary><c>\'</c> in an escape string is an error.</summary>
    Off,
}

/// <summary>A keyword list for the lexer other than SQL's, with the name of each keyword's token in a dump.</summary>
public sealed class LexerKeywordList
{
    /// <param name="keywords">The keywords in lower case, each with the name of its token.</param>
    public LexerKeywordList(IEnumerable<KeyValuePair<string, string>> keywords)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        KeyValuePair<string, string>[] list = [.. keywords];
        Table = KeywordTable.Create([.. list.Select(static keyword => keyword.Key)]);
        TokenNames = [.. list.Select(static keyword => keyword.Value)];
    }

    internal KeywordTable Table { get; }

    internal string[] TokenNames { get; }
}

/// <summary>
/// The token streams of this library's lexer in the canonical text form of the test oracle
/// (docs/design/oracle.md §5.2), so that they can be compared with PostgreSQL's, character for character:
/// <code>
/// NAME start end [s:value | i:value]
/// !NOTICE sqlstate position message
/// !ERROR sqlstate position message
/// </code>
/// NAME is gram.y's name of the token; start and end count characters from 0. A stream ends after <c>$end</c> or
/// after the first error, as PostgreSQL's does.
/// </summary>
public static class CanonicalLexerDump
{
    private static readonly string[] s_keywordTokens = ReadKeywordTokens();

    /// <summary>The stream of the core lexer (<c>core_yylex</c>).</summary>
    public static string Core(string text, BackslashQuoteSetting backslashQuote = BackslashQuoteSetting.SafeEncoding) =>
        Write(Lex(text, backslashQuote), filtered: false);

    /// <summary>
    /// The stream the parser reads (<c>base_yylex</c>): with NOT_LA and its like, and <c>U&amp;</c> literals
    /// decoded and joined with their UESCAPE clause.
    /// </summary>
    public static string Filtered(string text, BackslashQuoteSetting backslashQuote = BackslashQuoteSetting.SafeEncoding) =>
        Write(Lex(text, backslashQuote), filtered: true);

    /// <summary>
    /// The stream of the core lexer over another keyword list, as a procedural language runs it: no filter, and a
    /// keyword's token is named as the list names it.
    /// </summary>
    public static string Core(string text, LexerKeywordList keywords, BackslashQuoteSetting backslashQuote = BackslashQuoteSetting.SafeEncoding)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        LexedText lexed = LexedText.Lex(text, new TableKeywords(keywords.Table), Mode(backslashQuote), filter: false);
        return Write(lexed, filtered: false, keywords.TokenNames);
    }

    /// <summary>Both streams of one text, lexed once.</summary>
    public static (string Core, string Filtered) Both(string text, BackslashQuoteSetting backslashQuote = BackslashQuoteSetting.SafeEncoding)
    {
        LexedText lexed = Lex(text, backslashQuote);
        return (Write(lexed, filtered: false), Write(lexed, filtered: true));
    }

    /// <summary>The hash the golden files keep of a dump: the first 16 hexadecimal digits of the SHA-256 of its UTF-8 bytes.</summary>
    public static string Hash(string dump) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(dump)))[..16];

    private static LexedText Lex(string text, BackslashQuoteSetting backslashQuote) => LexedText.Lex(text, Mode(backslashQuote));

    private static BackslashQuoteMode Mode(BackslashQuoteSetting backslashQuote) => backslashQuote switch
    {
        BackslashQuoteSetting.On => BackslashQuoteMode.On,
        BackslashQuoteSetting.Off => BackslashQuoteMode.Off,
        _ => BackslashQuoteMode.SafeEncoding,
    };

    private static string Write(LexedText lexed, bool filtered, string[]? listTokens = null)
    {
        var dump = new StringBuilder();
        ReadOnlySpan<TokenData> tokens = lexed.Tokens;
        LexDiagnostic[] diagnostics = lexed.Diagnostics;
        var positions = new PositionCounter(lexed.Text);
        int nextDiagnostic = 0;
        for (int k = 0; k < tokens.Length; k++)
        {
            ref readonly TokenData token = ref tokens[k];
            if (filtered && (token.Flags & TokenFlags.UescapeClause) != 0)
            {
                continue;       // part of the U& token before it
            }

            // What PostgreSQL raises before it returns this token: everything of the tokens it has read by then.
            // The core lexer has read this token; the filter may have read one or two more, and has done its
            // own work on a U& token.
            int horizon = filtered ? k + TokenFilter.ExtraRead(tokens, k) : k;
            while (nextDiagnostic < diagnostics.Length)
            {
                LexDiagnostic diagnostic = diagnostics[nextDiagnostic];
                if (diagnostic.RaiseIndex > horizon)
                {
                    break;
                }

                nextDiagnostic++;
                if (diagnostic.IsLibraryWarning || (!filtered && diagnostic.Stage != LexStage.Lexer))
                {
                    continue;
                }

                RenderedDiagnostic rendered = LexMessages.Render(lexed, diagnostic);
                dump.Append('!').Append(rendered.Severity).Append(' ').Append(rendered.SqlState).Append(' ')
                    .Append(rendered.CursorPosition.ToString(CultureInfo.InvariantCulture)).Append(' ');
                AppendEscaped(dump, rendered.Message);
                dump.Append('\n');
                if (diagnostic.IsError)
                {
                    return dump.ToString();
                }
            }

            // A U& token with a UESCAPE clause runs through the escape string.
            int end = token.End;
            if (filtered && k + 2 < tokens.Length && (tokens[k + 1].Flags & TokenFlags.UescapeClause) != 0)
            {
                end = tokens[k + 2].End;
            }

            if (listTokens is not null && (int)token.Kind - TableKeywords.FirstKind is >= 0 and int listIndex && listIndex < listTokens.Length)
            {
                dump.Append(listTokens[listIndex]);
            }
            else
            {
                AppendName(dump, lexed.Text, token, filtered);
            }

            dump.Append(' ').Append(positions.At(token.Start).ToString(CultureInfo.InvariantCulture))
                .Append(' ').Append(positions.At(end).ToString(CultureInfo.InvariantCulture));
            if (token.Kind is SyntaxKind.IntegerLiteralToken or SyntaxKind.ParameterToken)
            {
                dump.Append(" i:").Append(token.Aux.ToString(CultureInfo.InvariantCulture));
            }
            else if ((filtered ? lexed.FilteredValueOf(k) : lexed.CoreValueOf(k)) is string value)
            {
                dump.Append(" s:");
                AppendEscaped(dump, value);
            }

            dump.Append('\n');
        }

        return dump.ToString();
    }

    private static void AppendName(StringBuilder dump, string text, in TokenData token, bool filtered)
    {
        SyntaxKind kind = token.Kind;
        if (kind >= SqlKeywords.First && kind - SqlKeywords.First < s_keywordTokens.Length)
        {
            dump.Append(s_keywordTokens[kind - SqlKeywords.First]);
            if (filtered && (token.Flags & TokenFlags.Lookahead) != 0)
            {
                // NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, FORMAT_LA; gram.y's NULLS_P loses its suffix.
                if (kind == SyntaxKind.NullsKeyword)
                {
                    dump.Length -= 2;
                }

                dump.Append("_LA");
            }

            return;
        }

        string? name = kind switch
        {
            SyntaxKind.EndOfFileToken => "$end",
            SyntaxKind.IdentifierToken => "IDENT",
            SyntaxKind.UnicodeIdentifierToken => filtered ? "IDENT" : "UIDENT",
            SyntaxKind.IntegerLiteralToken => "ICONST",
            SyntaxKind.NumericLiteralToken => "FCONST",
            SyntaxKind.StringLiteralToken => "SCONST",
            SyntaxKind.UnicodeStringLiteralToken => filtered ? "SCONST" : "USCONST",
            SyntaxKind.BitStringLiteralToken => "BCONST",
            SyntaxKind.HexStringLiteralToken => "XCONST",
            SyntaxKind.OperatorToken => "Op",
            SyntaxKind.ParameterToken => "PARAM",
            SyntaxKind.ColonColonToken => "TYPECAST",
            SyntaxKind.DotDotToken => "DOT_DOT",
            SyntaxKind.ColonEqualsToken => "COLON_EQUALS",
            SyntaxKind.EqualsGreaterToken => "EQUALS_GREATER",
            SyntaxKind.LessEqualsToken => "LESS_EQUALS",
            SyntaxKind.GreaterEqualsToken => "GREATER_EQUALS",
            SyntaxKind.NotEqualsToken => "NOT_EQUALS",
            _ => null,
        };
        if (name is not null)
        {
            dump.Append(name);
            return;
        }

        // A token of one character is named by the character, as bison does.
        char c = text[token.Start];
        if (c is > ' ' and < '\x7f' and not '\'' and not '\\')
        {
            dump.Append('\'').Append(c).Append('\'');
        }
        else
        {
            dump.Append("'\\x").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture)).Append('\'');
        }
    }

    /// <summary>The oracle's escaping: backslash, line feed, carriage return and tab by name, other control characters as \xHH.</summary>
    private static void AppendEscaped(StringBuilder dump, string value)
    {
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    dump.Append("\\\\");
                    break;
                case '\n':
                    dump.Append("\\n");
                    break;
                case '\r':
                    dump.Append("\\r");
                    break;
                case '\t':
                    dump.Append("\\t");
                    break;
                case < ' ' or '\x7f':
                    dump.Append("\\x").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                    break;
                default:
                    dump.Append(c);
                    break;
            }
        }
    }

    /// <summary>gram.y's token names of the keywords, in the order of kwlist.h: <c>PG_KEYWORD("abort", ABORT_P, …)</c>.</summary>
    private static string[] ReadKeywordTokens()
    {
        using Stream stream = typeof(CanonicalLexerDump).Assembly.GetManifestResourceStream("kwlist.h")
            ?? throw new InvalidOperationException("kwlist.h is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var names = new List<string>();
        while (reader.ReadLine() is string line)
        {
            if (line.StartsWith("PG_KEYWORD(", StringComparison.Ordinal))
            {
                names.Add(line.Split(',')[1].Trim());
            }
        }

        return names.Count == SyntaxFacts.KeywordCount
            ? [.. names]
            : throw new InvalidOperationException($"kwlist.h has {names.Count} keywords, the library {SyntaxFacts.KeywordCount}.");
    }

    /// <summary>Converts ascending UTF-16 offsets to character offsets in one pass over the text.</summary>
    private struct PositionCounter(string text)
    {
        private int _offset;
        private int _characters;

        public int At(int offset)
        {
            if (offset < _offset)
            {
                (_offset, _characters) = (0, 0);
            }

            ReadOnlySpan<char> span = text.AsSpan(_offset, offset - _offset);
            int pairs = 0;
            for (int i = 0; i + 1 < span.Length; i++)
            {
                if (char.IsHighSurrogate(span[i]) && char.IsLowSurrogate(span[i + 1]))
                {
                    pairs++;
                    i++;
                }
            }

            _characters += span.Length - pairs;
            _offset = offset;
            return _characters;
        }
    }
}
