using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>
/// The values of tokens (lexer.md §6): what PostgreSQL's lexer puts into <c>yylval</c>. They are computed when
/// asked for; the tokens themselves only hold where their text is.
/// </summary>
internal static class TokenValues
{
    /// <summary>The value of a string token of the kind SCONST: plain, escape or dollar-quoted, by its first character.</summary>
    public static void DecodeString<TSink>(ReadOnlySpan<char> token, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        switch (token[0])
        {
            case '$':
                ReadOnlySpan<char> body = LiteralDecoder.DollarBody(token);
                if (body.Length > 0)
                {
                    sink.Text(body, token[1..].IndexOf('$') + 2);
                }

                break;
            case 'E' or 'e':
                LiteralDecoder.DecodeQuoted(token, QuoteKind.Escape, ref sink);
                break;
            default:
                LiteralDecoder.DecodeQuoted(token, QuoteKind.Plain, ref sink);
                break;
        }
    }

    /// <summary>The literal of a <c>U&amp;</c> token before its escapes are decoded, which is its value in the core lexer.</summary>
    public static void DecodeUnicodeLiteral<TSink>(ReadOnlySpan<char> token, bool isIdentifier, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        if (isIdentifier)
        {
            LiteralDecoder.DecodeQuotedIdentifier(token, unicode: true, ref sink);
        }
        else
        {
            LiteralDecoder.DecodeQuoted(token, QuoteKind.Unicode, ref sink);
        }
    }

    /// <summary>
    /// The value the core lexer gives a token, or null for a kind without one (keywords, punctuation, integers and
    /// parameters, whose value is in <see cref="TokenData.Aux"/>).
    /// </summary>
    public static string? GetCoreValue(ReadOnlySpan<char> text, in TokenData token)
    {
        ReadOnlySpan<char> tokenText = text.Slice(token.Start, token.Length);
        switch (token.Kind)
        {
            case SyntaxKind.IdentifierToken:
                return GetIdentifierValue(tokenText, token.Flags, out _);
            case SyntaxKind.NumericLiteralToken or SyntaxKind.OperatorToken:
                return tokenText.ToString();
            case SyntaxKind.StringLiteralToken:
                // The common case: one segment, nothing to replace.
                if (tokenText[0] == '\'' && (token.Flags & (TokenFlags.DoubledQuote | TokenFlags.Continued | TokenFlags.Unterminated)) == 0)
                {
                    return tokenText[1..^1].ToString();
                }

                break;
            case SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken
                or SyntaxKind.UnicodeStringLiteralToken or SyntaxKind.UnicodeIdentifierToken:
                break;
            default:
                return null;
        }

        var sink = new Utf8Sink(tokenText.Length + 8);
        try
        {
            switch (token.Kind)
            {
                case SyntaxKind.StringLiteralToken:
                    DecodeString(tokenText, ref sink);
                    break;
                case SyntaxKind.BitStringLiteralToken:
                    LiteralDecoder.DecodeQuoted(tokenText, QuoteKind.Bit, ref sink);
                    break;
                case SyntaxKind.HexStringLiteralToken:
                    LiteralDecoder.DecodeQuoted(tokenText, QuoteKind.Hex, ref sink);
                    break;
                default:
                    DecodeUnicodeLiteral(tokenText, token.Kind == SyntaxKind.UnicodeIdentifierToken, ref sink);
                    break;
            }

            return Encoding.UTF8.GetString(sink.Bytes);
        }
        finally
        {
            sink.Dispose();
        }
    }

    /// <summary>
    /// The value the parser sees: as <see cref="GetCoreValue"/>, but a <c>U&amp;</c> token has its escapes decoded,
    /// and a <c>U&amp;</c> identifier is truncated after that (lexer.md §7.2).
    /// </summary>
    public static string? GetFilteredValue(ReadOnlySpan<char> text, ReadOnlySpan<TokenData> tokens, int index)
    {
        ref readonly TokenData token = ref tokens[index];
        if (token.Kind is not (SyntaxKind.UnicodeIdentifierToken or SyntaxKind.UnicodeStringLiteralToken))
        {
            return GetCoreValue(text, token);
        }

        byte[] decoded = DecodeUnicodeToken(text, tokens, index);
        int length = token.Kind == SyntaxKind.UnicodeIdentifierToken && decoded.Length >= Lexer<SqlKeywords>.NameDataLength
            ? LiteralDecoder.ClipLength(decoded, Lexer<SqlKeywords>.NameDataLength - 1)
            : decoded.Length;
        return Encoding.UTF8.GetString(decoded.AsSpan(0, length));
    }

    /// <summary>The de-escaped bytes of a <c>U&amp;</c> token, before any truncation.</summary>
    public static byte[] DecodeUnicodeToken(ReadOnlySpan<char> text, ReadOnlySpan<TokenData> tokens, int index)
    {
        ref readonly TokenData token = ref tokens[index];
        ReadOnlySpan<char> tokenText = text.Slice(token.Start, token.Length);
        bool hasClause = index + 2 < tokens.Length && (tokens[index + 1].Flags & TokenFlags.UescapeClause) != 0;
        var literal = new Utf8Sink(tokenText.Length + 8);
        var value = new Utf8Sink(tokenText.Length + 8);
        try
        {
            DecodeUnicodeLiteral(tokenText, token.Kind == SyntaxKind.UnicodeIdentifierToken, ref literal);
            UnicodeEscapes.Decode(literal.Bytes, hasClause ? (byte)token.Aux : (byte)'\\', ref value);
            return value.Bytes.ToArray();
        }
        finally
        {
            literal.Dispose();
            value.Dispose();
        }
    }

    /// <summary>
    /// The value of an IDENT token (lexer.md §6.1): an unquoted one with <c>A</c> to <c>Z</c> folded and nothing
    /// else, a quoted one as written with <c>""</c> collapsed; either cut to 63 bytes between characters if it has
    /// 64 or more.
    /// </summary>
    /// <param name="untruncated">The value before truncation, which the truncation NOTICE quotes.</param>
    public static string GetIdentifierValue(ReadOnlySpan<char> tokenText, TokenFlags flags, out string untruncated)
    {
        string value;
        if (tokenText[0] == '"')
        {
            if ((flags & (TokenFlags.DoubledQuote | TokenFlags.Unterminated)) == 0)
            {
                value = tokenText[1..^1].ToString();
            }
            else
            {
                var sink = new Utf8Sink(tokenText.Length + 8);
                LiteralDecoder.DecodeQuotedIdentifier(tokenText, unicode: false, ref sink);
                value = Encoding.UTF8.GetString(sink.Bytes);
                sink.Dispose();
            }
        }
        else if ((flags & TokenFlags.NeedsDowncase) != 0)
        {
            value = string.Create(tokenText.Length, tokenText, static (target, source) =>
            {
                for (int i = 0; i < source.Length; i++)
                {
                    char c = source[i];
                    target[i] = (uint)(c - 'A') <= 'Z' - 'A' ? (char)(c | 0x20) : c;
                }
            });
        }
        else
        {
            value = tokenText.ToString();
        }

        untruncated = value;
        if ((flags & TokenFlags.Truncated) == 0)
        {
            return value;
        }

        // 63 bytes are at most 63 UTF-16 units, so the first 64 units decide. If the 64th is the first half of a
        // pair it reads as three bytes here, and it lies beyond the cut either way.
        const int Limit = Lexer<SqlKeywords>.NameDataLength;
        Span<byte> bytes = stackalloc byte[Limit * 3];
        int count = Encoding.UTF8.GetBytes(value.AsSpan(0, Math.Min(value.Length, Limit)), bytes);
        return Encoding.UTF8.GetString(bytes[..LiteralDecoder.ClipLength(bytes[..count], Limit - 1)]);
    }
}
