using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Lexing;

/// <summary>
/// What PostgreSQL's <c>base_yylex</c> (parser.c) does between the core lexer and the parser (lexer.md §7, §9.9),
/// as one pass over the tokens:
/// <list type="bullet">
/// <item>NOT, NULLS, WITH, WITHOUT and FORMAT get the <see cref="TokenFlags.Lookahead"/> bit where the next token
/// makes them NOT_LA and so on;</item>
/// <item>a <c>U&amp;</c> token takes its UESCAPE clause, and its escapes are checked;</item>
/// <item>every bracket learns the index of its partner.</item>
/// </list>
/// </summary>
internal static class TokenFilter
{
    private const byte Not = 1;
    private const byte Nulls = 2;
    private const byte With = 3;
    private const byte Without = 4;
    private const byte Format = 5;
    private const byte Unicode = 6;
    private const byte Open = 7;
    private const byte Close = 8;

    /// <summary>What the filter does at a token, by its kind; 0 for the kinds it passes by, which are nearly all.</summary>
    private static readonly byte[] s_actions = CreateActions();

    private static byte[] CreateActions()
    {
        byte[] actions = new byte[(int)SqlKeywords.First + SyntaxFacts.KeywordCount];
        actions[(int)SyntaxKind.NotKeyword] = Not;
        actions[(int)SyntaxKind.NullsKeyword] = Nulls;
        actions[(int)SyntaxKind.WithKeyword] = With;
        actions[(int)SyntaxKind.WithoutKeyword] = Without;
        actions[(int)SyntaxKind.FormatKeyword] = Format;
        actions[(int)SyntaxKind.UnicodeIdentifierToken] = Unicode;
        actions[(int)SyntaxKind.UnicodeStringLiteralToken] = Unicode;
        actions[(int)SyntaxKind.OpenParenToken] = Open;
        actions[(int)SyntaxKind.OpenBracketToken] = Open;
        actions[(int)SyntaxKind.CloseParenToken] = Close;
        actions[(int)SyntaxKind.CloseBracketToken] = Close;
        return actions;
    }

    /// <summary>Runs the filter. Returns the deepest nesting of brackets.</summary>
    public static int Run(ReadOnlySpan<char> text, TokenData[] tokens, ref List<LexDiagnostic>? diagnostics, CancellationToken cancellationToken)
    {
        Span<int> stack = stackalloc int[64];
        int[]? rented = null;
        int depth = 0;
        int maxDepth = 0;
        byte[] actions = s_actions;
        int nextCheck = 0;
        for (int k = 0; k < tokens.Length; k++)
        {
            if (k >= nextCheck)
            {
                cancellationToken.ThrowIfCancellationRequested();
                nextCheck = k + (1 << 16);
            }

            int kind = (int)tokens[k].Kind;
            if ((uint)kind >= (uint)actions.Length || actions[kind] == 0)
            {
                continue;       // that is nearly every token, and nearly no work
            }

            ref TokenData token = ref tokens[k];
            switch (actions[kind])
            {
                // The test uses the kind the core lexer gave the next token, whatever lies between the two. The
                // last token is the end of the file, so there is always a next one.
                case Not:
                    if (tokens[k + 1].Kind is SyntaxKind.BetweenKeyword or SyntaxKind.InKeyword or SyntaxKind.LikeKeyword or SyntaxKind.IlikeKeyword or SyntaxKind.SimilarKeyword)
                    {
                        token.Flags |= TokenFlags.Lookahead;
                    }

                    break;
                case Nulls:
                    if (tokens[k + 1].Kind is SyntaxKind.FirstKeyword or SyntaxKind.LastKeyword)
                    {
                        token.Flags |= TokenFlags.Lookahead;
                    }

                    break;
                case With:
                    if (tokens[k + 1].Kind is SyntaxKind.TimeKeyword or SyntaxKind.OrdinalityKeyword)
                    {
                        token.Flags |= TokenFlags.Lookahead;
                    }

                    break;
                case Without:
                    if (tokens[k + 1].Kind == SyntaxKind.TimeKeyword)
                    {
                        token.Flags |= TokenFlags.Lookahead;
                    }

                    break;
                case Format:
                    if (tokens[k + 1].Kind == SyntaxKind.JsonKeyword)
                    {
                        token.Flags |= TokenFlags.Lookahead;
                    }

                    break;
                case Unicode:
                    if ((token.Flags & TokenFlags.HasLexError) == 0)
                    {
                        FilterUnicodeToken(text, tokens, k, ref diagnostics);
                    }

                    break;
                case Open:
                    if (depth == stack.Length)
                    {
                        int[] larger = ArrayPool<int>.Shared.Rent(stack.Length * 2);
                        stack.CopyTo(larger);
                        if (rented is not null)
                        {
                            ArrayPool<int>.Shared.Return(rented);
                        }

                        stack = rented = larger;
                    }

                    token.Aux = -1;
                    stack[depth++] = k;
                    maxDepth = Math.Max(maxDepth, depth);
                    break;
                default:
                    SyntaxKind open = token.Kind == SyntaxKind.CloseParenToken ? SyntaxKind.OpenParenToken : SyntaxKind.OpenBracketToken;
                    if (depth > 0 && tokens[stack[depth - 1]].Kind == open)
                    {
                        int partner = stack[--depth];
                        token.Aux = partner;
                        tokens[partner].Aux = k;
                    }
                    else
                    {
                        token.Aux = -1;
                    }

                    break;
            }
        }

        if (rented is not null)
        {
            ArrayPool<int>.Shared.Return(rented);
        }

        return maxDepth;
    }

    /// <summary>
    /// The number of tokens PostgreSQL reads beyond token <paramref name="index"/> before it hands that token to
    /// the parser (lexer.md §8.2): one after NOT, NULLS, WITH, WITHOUT, FORMAT and a <c>U&amp;</c> token, two after
    /// a <c>U&amp;</c> token that UESCAPE follows.
    /// </summary>
    public static int ExtraRead(ReadOnlySpan<TokenData> tokens, int index) => tokens[index].Kind switch
    {
        SyntaxKind.NotKeyword or SyntaxKind.NullsKeyword or SyntaxKind.WithKeyword or SyntaxKind.WithoutKeyword or SyntaxKind.FormatKeyword => 1,
        SyntaxKind.UnicodeIdentifierToken or SyntaxKind.UnicodeStringLiteralToken =>
            (tokens[index].Flags & TokenFlags.HasLexError) != 0 ? 0 : tokens[index + 1].Kind == SyntaxKind.UescapeKeyword ? 2 : 1,
        _ => 0,
    };

    /// <summary>parser.c's <c>check_uescapechar</c>: no hexadecimal digit, plus sign, quote or whitespace.</summary>
    public static bool IsValidEscapeCharacter(byte escape) =>
        !(escape is (>= (byte)'0' and <= (byte)'9') or (>= (byte)'a' and <= (byte)'f') or (>= (byte)'A' and <= (byte)'F')
            or (byte)'+' or (byte)'\'' or (byte)'"' or (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'\v' or (byte)'\f');

    private static void FilterUnicodeToken(ReadOnlySpan<char> text, TokenData[] tokens, int k, ref List<LexDiagnostic>? diagnostics)
    {
        ref TokenData token = ref tokens[k];
        bool isIdentifier = token.Kind == SyntaxKind.UnicodeIdentifierToken;
        byte escape = (byte)'\\';
        int horizon = k + 1;
        if (tokens[k + 1].Kind == SyntaxKind.UescapeKeyword)
        {
            // UESCAPE: the third token must be a simple string of one byte. PostgreSQL has read it by now.
            horizon = k + 2;
            ref TokenData third = ref tokens[k + 2];

            // The clause is part of the U& token from here on: the parser's cursor passes over it. That is so for a broken one
            // as well (syntax-tree.md §1.5), only then the escapes are read with a backslash.
            tokens[k + 1].Flags |= TokenFlags.UescapeClause;
            token.Aux = escape;
            if (third.Kind == SyntaxKind.StringLiteralToken)
            {
                third.Flags |= TokenFlags.UescapeClause;
            }

            if ((third.Flags & TokenFlags.HasLexError) != 0)
            {
                token.Flags |= TokenFlags.HasFilterError;
                return;     // its own error comes first
            }

            if (third.Kind != SyntaxKind.StringLiteralToken)
            {
                // F-01, at the third token.
                token.Flags |= TokenFlags.HasFilterError;
                Add(ref diagnostics, new LexDiagnostic(
                    LexDiagnosticCode.UescapeNotString, horizon, LexStage.Filter, 0, third.Start,
                    third.Kind == SyntaxKind.EndOfFileToken ? NearKind.EndOfInput : NearKind.Text, third.Start, third.Length, k + 2));
                return;
            }

            ReadOnlySpan<char> thirdText = text.Slice(third.Start, third.Length);
            var escapeValue = new Utf8Sink(8);
            TokenValues.DecodeString(thirdText, ref escapeValue);
            bool valid = escapeValue.Bytes.Length == 1 && IsValidEscapeCharacter(escapeValue.Bytes[0]);
            if (valid)
            {
                escape = escapeValue.Bytes[0];
            }

            escapeValue.Dispose();
            if (!valid)
            {
                // F-02, at the third token, with its whole source text.
                token.Flags |= TokenFlags.HasFilterError;
                Add(ref diagnostics, new LexDiagnostic(
                    LexDiagnosticCode.InvalidUescapeCharacter, horizon, LexStage.Filter, 0, third.Start, NearKind.Text, third.Start, third.Length, k + 2));
                return;
            }

            token.Aux = escape;
        }

        // str_udeescape runs on the literal: segments joined, doubled quotes collapsed.
        ReadOnlySpan<char> tokenText = text.Slice(token.Start, token.Length);
        var literal = new Utf8Sink(tokenText.Length + 8);
        var value = new Utf8Sink(tokenText.Length + 8);
        TokenValues.DecodeUnicodeLiteral(tokenText, isIdentifier, ref literal);
        (LexDiagnosticCode error, int offset) = UnicodeEscapes.Decode<byte, Utf8Sink>(literal.Bytes, escape, ref value);
        if (error != LexDiagnosticCode.None)
        {
            // The cursor is "token start + 3 + offset in the literal", in bytes. That ignores collapsed quotes and
            // the gaps between segments, so it can point inside a character; PostgreSQL 19 then reports
            // 22021 without a position (lexer.md §1.2, §7.4).
            token.Flags |= TokenFlags.HasFilterError;
            (int index, long midCharacter) = ResolveByteOffset(tokenText, 3 + offset);
            Add(ref diagnostics, midCharacter != 0
                ? new LexDiagnostic(LexDiagnosticCode.InvalidByteSequence, horizon, LexStage.Filter, 0, -1, NearKind.None, 0, 0, k, midCharacter)
                : new LexDiagnostic(error, horizon, LexStage.Filter, 0, token.Start + index, NearKind.None, 0, 0, k));
        }
        else if (isIdentifier && value.Bytes.Length >= Lexer<SqlKeywords>.NameDataLength)
        {
            // N-02: an identifier is truncated only after de-escaping.
            token.Flags |= TokenFlags.Truncated;
            Add(ref diagnostics, new LexDiagnostic(LexDiagnosticCode.IdentifierTruncated, horizon, LexStage.Filter, 0, -1, NearKind.None, 0, 0, k));
        }

        literal.Dispose();
        value.Dispose();
    }

    private static void Add(ref List<LexDiagnostic>? diagnostics, LexDiagnostic diagnostic)
    {
        diagnostics ??= new List<LexDiagnostic>(4);
        diagnostics.Add(diagnostic with { Sequence = diagnostics.Count });
    }

    /// <summary>
    /// Finds the character of a token at a byte offset from the token's start. Returns its UTF-16 offset; if the
    /// byte offset is inside a character, also the bytes of that character before the offset, packed as in
    /// <see cref="LexDiagnostic.PackBytes"/>.
    /// </summary>
    internal static (int Index, long MidCharacterBytes) ResolveByteOffset(ReadOnlySpan<char> token, int byteOffset)
    {
        Span<byte> encoded = stackalloc byte[4];
        int bytes = 0;
        for (int i = 0; i < token.Length;)
        {
            if (bytes == byteOffset)
            {
                return (i, 0);
            }

            if (Rune.DecodeFromUtf16(token[i..], out Rune rune, out int used) != OperationStatus.Done)
            {
                rune = Rune.ReplacementChar;
                used = 1;
            }

            int length = rune.EncodeToUtf8(encoded);
            if (byteOffset < bytes + length)
            {
                return (i, LexDiagnostic.PackBytes(encoded[..(byteOffset - bytes)]));
            }

            bytes += length;
            i += used;
        }

        return (token.Length, 0);
    }
}

/// <summary>parser.c's <c>str_udeescape</c>: the escapes of a <c>U&amp;</c> literal (lexer.md §7.4).</summary>
internal static class UnicodeEscapes
{
    /// <summary>
    /// Decodes a literal. Returns the first error and the offset in the literal at which PostgreSQL reports it, or
    /// <see cref="LexDiagnosticCode.None"/>. After an error the output holds what was decoded up to it.
    /// </summary>
    /// <typeparam name="TUnit">
    /// The unit of the literal: its UTF-8 bytes, as PostgreSQL reads it and counts the offset, or its characters, for the
    /// value alone. An escape is ASCII in both.
    /// </typeparam>
    /// <typeparam name="TSink">What takes the value.</typeparam>
    public static (LexDiagnosticCode Error, int Offset) Decode<TUnit, TSink>(ReadOnlySpan<TUnit> literal, byte escapeCharacter, ref TSink output)
        where TUnit : unmanaged, IBinaryInteger<TUnit>
        where TSink : struct, ILiteralSink
    {
        var escape = TUnit.CreateTruncating(escapeCharacter);
        var plus = TUnit.CreateTruncating('+');
        int pairFirst = 0;
        int i = 0;
        while (i < literal.Length)
        {
            if (literal[i] != escape)
            {
                if (pairFirst != 0)
                {
                    return (LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral, i);
                }

                int run = literal[i..].IndexOf(escape);
                run = run < 0 ? literal.Length - i : run;
                Copy(literal.Slice(i, run), i, ref output);
                i += run;
                continue;
            }

            int codePoint;
            int length;
            if (i + 1 < literal.Length && literal[i + 1] == escape)
            {
                if (pairFirst != 0)
                {
                    return (LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral, i);
                }

                output.CodePoint(escapeCharacter, i, 2);
                i += 2;
                continue;
            }
            else if (HexDigits(literal, i + 1, 4))
            {
                codePoint = ParseHex(literal.Slice(i + 1, 4));
                length = 5;
            }
            else if (i + 1 < literal.Length && literal[i + 1] == plus && HexDigits(literal, i + 2, 6))
            {
                codePoint = ParseHex(literal.Slice(i + 2, 6));
                length = 8;
            }
            else
            {
                return (LexDiagnosticCode.InvalidUnicodeEscapeInUnicodeLiteral, i);
            }

            // The value is checked before the pairing.
            if (codePoint is 0 or > 0x10FFFF)
            {
                return (LexDiagnosticCode.InvalidUnicodeEscapeValueInUnicodeLiteral, i);
            }

            bool isLow = codePoint is >= 0xDC00 and <= 0xDFFF;
            if (pairFirst != 0)
            {
                if (!isLow)
                {
                    return (LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral, i);
                }

                codePoint = 0x10000 + ((pairFirst - 0xD800) << 10) + (codePoint - 0xDC00);
                pairFirst = 0;
            }
            else if (isLow)
            {
                return (LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral, i);
            }

            if (codePoint is >= 0xD800 and <= 0xDBFF)
            {
                pairFirst = codePoint;
            }
            else
            {
                output.CodePoint(codePoint, i, length);
            }

            i += length;
        }

        return pairFirst != 0 ? (LexDiagnosticCode.InvalidSurrogatePairInUnicodeLiteral, literal.Length) : (LexDiagnosticCode.None, 0);
    }

    /// <summary>Hands on what is no escape.</summary>
    private static void Copy<TUnit, TSink>(ReadOnlySpan<TUnit> units, int offset, ref TSink output)
        where TUnit : unmanaged, IBinaryInteger<TUnit>
        where TSink : struct, ILiteralSink
    {
        if (typeof(TUnit) == typeof(char))
        {
            output.Text(MemoryMarshal.Cast<TUnit, char>(units), offset);
            return;
        }

        foreach (TUnit unit in units)
        {
            output.Byte(byte.CreateTruncating(unit), offset++, 1);
        }
    }

    private static bool HexDigits<TUnit>(ReadOnlySpan<TUnit> units, int start, int count)
        where TUnit : unmanaged, IBinaryInteger<TUnit>
    {
        if (start + count > units.Length)
        {
            return false;
        }

        for (int i = start; i < start + count; i++)
        {
            if (!CharClasses.IsHexDigit((char)ushort.CreateTruncating(units[i])))
            {
                return false;
            }
        }

        return true;
    }

    private static int ParseHex<TUnit>(ReadOnlySpan<TUnit> digits)
        where TUnit : unmanaged, IBinaryInteger<TUnit>
    {
        int value = 0;
        foreach (TUnit digit in digits)
        {
            value = (value << 4) | CharClasses.HexValue((char)ushort.CreateTruncating(digit));
        }

        return value;
    }
}
