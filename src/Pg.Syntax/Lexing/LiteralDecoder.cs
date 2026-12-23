using System.Buffers;
using System.Text;

namespace Pg.Syntax.Lexing;

/// <summary>
/// Receives the value of a literal piece by piece, each with the place in the token it comes from. The decoding
/// routines are generic over a struct sink (plan: M1), so the same code builds a value, counts its bytes, or
/// later records a map from value offsets to source offsets, without a virtual call per piece.
/// </summary>
internal interface ILiteralSink
{
    /// <summary>Characters of the source that are part of the value as they are.</summary>
    /// <param name="sourceOffset">Their offset in the token's text.</param>
    void Text(ReadOnlySpan<char> text, int sourceOffset);

    /// <summary>A character that an escape or a doubled quote stands for.</summary>
    void CodePoint(int codePoint, int sourceOffset, int sourceLength);

    /// <summary>One byte of a hexadecimal or octal escape of an escape string. Several can form one character.</summary>
    void Byte(byte value, int sourceOffset, int sourceLength);
}

/// <summary>How the sinks take a long text: in parts, so that no byte count can overflow an <see cref="int"/>.</summary>
internal static class TextParts
{
    /// <summary>The most characters of a part: about one million, at most three million bytes.</summary>
    public const int MaxLength = 1 << 20;

    /// <summary>The length of the first part of a text. A part never ends between the halves of a surrogate pair.</summary>
    public static int Next(ReadOnlySpan<char> text) =>
        text.Length <= MaxLength ? text.Length : char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
}

/// <summary>
/// Collects a value as a .NET string. A value is never longer than its source text, whose length the buffer has, so
/// every value fits, also one that is too large for PostgreSQL (A-01).
/// </summary>
internal struct Utf16Sink : ILiteralSink, IDisposable
{
    private readonly char[] _buffer;
    private int _length;
    private byte[]? _bytes;         // the bytes of the escapes just read: several can form one character
    private int _byteCount;

    /// <param name="sourceLength">The length of the token's text.</param>
    public Utf16Sink(int sourceLength) => _buffer = ArrayPool<char>.Shared.Rent(Math.Max(sourceLength, 16));

    public void Text(ReadOnlySpan<char> text, int sourceOffset)
    {
        EndBytes();
        Span<char> target = _buffer.AsSpan(_length, text.Length);
        text.CopyTo(target);

        // By piece: a half at the end of one is no pair with a half at the start of the next (lexer.md §1.4).
        LexedText.ReplaceLoneSurrogates(target);
        _length += text.Length;
    }

    public void CodePoint(int codePoint, int sourceOffset, int sourceLength)
    {
        EndBytes();
        _length += new Rune(codePoint).EncodeToUtf16(_buffer.AsSpan(_length));
    }

    public void Byte(byte value, int sourceOffset, int sourceLength)
    {
        if (_bytes is null || _byteCount == _bytes.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent(_byteCount == 0 ? 64 : (int)Math.Min(2L * _byteCount, Array.MaxLength));
            if (_bytes is not null)
            {
                _bytes.CopyTo(larger, 0);
                ArrayPool<byte>.Shared.Return(_bytes);
            }

            _bytes = larger;
        }

        _bytes[_byteCount++] = value;
    }

    /// <summary>The value collected so far.</summary>
    public string GetValue()
    {
        EndBytes();
        return new string(_buffer, 0, _length);
    }

    public void Dispose()
    {
        ArrayPool<char>.Shared.Return(_buffer);
        if (_bytes is not null)
        {
            ArrayPool<byte>.Shared.Return(_bytes);
            _bytes = null;
        }
    }

    private void EndBytes()
    {
        if (_byteCount > 0)
        {
            _length += Encoding.UTF8.GetChars(_bytes.AsSpan(0, _byteCount), _buffer.AsSpan(_length));
            _byteCount = 0;
        }
    }
}

/// <summary>
/// Collects a value as the UTF-8 bytes PostgreSQL has in its literal buffer, for the checks that count or read bytes. A
/// value that no array can hold is cut off and <see cref="Overflowed"/> is set; PostgreSQL has failed long before that
/// size (A-01), so nothing it says is lost.
/// </summary>
internal struct Utf8Sink : ILiteralSink, IDisposable
{
    private byte[] _buffer;
    private int _length;

    public Utf8Sink(int capacity)
    {
        _buffer = ArrayPool<byte>.Shared.Rent(Math.Max(capacity, 16));
        _length = 0;
    }

    public readonly ReadOnlySpan<byte> Bytes => _buffer.AsSpan(0, _length);

    /// <summary>Whether the value was cut off because it has more bytes than an array can hold.</summary>
    public bool Overflowed { get; private set; }

    public void Text(ReadOnlySpan<char> text, int sourceOffset)
    {
        while (!text.IsEmpty)
        {
            // A lone surrogate becomes U+FFFD (lexer.md §1.4).
            ReadOnlySpan<char> part = text[..TextParts.Next(text)];
            Span<byte> target = Reserve(Encoding.UTF8.GetByteCount(part));
            if (Overflowed)
            {
                return;
            }

            _length += Encoding.UTF8.GetBytes(part, target);
            text = text[part.Length..];
        }
    }

    public void CodePoint(int codePoint, int sourceOffset, int sourceLength)
    {
        Span<byte> target = Reserve(4);
        if (!Overflowed)
        {
            _length += new Rune(codePoint).EncodeToUtf8(target);
        }
    }

    public void Byte(byte value, int sourceOffset, int sourceLength)
    {
        Span<byte> target = Reserve(1);
        if (!Overflowed)
        {
            target[0] = value;
            _length++;
        }
    }

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = [];
    }

    private Span<byte> Reserve(int count)
    {
        long needed = (long)_length + count;
        if (Overflowed || needed > Array.MaxLength)
        {
            Overflowed = true;
            return default;
        }

        if (needed > _buffer.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent((int)Math.Min(Math.Max(_buffer.Length * 2L, needed), Array.MaxLength));
            _buffer.AsSpan(0, _length).CopyTo(larger);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = larger;
        }

        return _buffer.AsSpan(_length);
    }
}

/// <summary>
/// Counts the bytes of a value without building it, and notes the piece with which they reach a limit: the place
/// where PostgreSQL's literal buffer can no longer grow (lexer.md §5.2, A-01).
/// </summary>
internal struct LimitSink(long limit) : ILiteralSink
{
    private long _count;

    /// <summary>The offset in the token of the piece that reaches the limit, or -1.</summary>
    public int CrossingOffset { get; private set; } = -1;

    public void Text(ReadOnlySpan<char> text, int sourceOffset)
    {
        // PostgreSQL adds such a text in one piece, so the piece's start is where it fails.
        while (!text.IsEmpty && CrossingOffset < 0)
        {
            ReadOnlySpan<char> part = text[..TextParts.Next(text)];
            Count(Encoding.UTF8.GetByteCount(part), sourceOffset);
            text = text[part.Length..];
        }
    }

    public void CodePoint(int codePoint, int sourceOffset, int sourceLength) => Count(new Rune(codePoint).Utf8SequenceLength, sourceOffset);

    public void Byte(byte value, int sourceOffset, int sourceLength) => Count(1, sourceOffset);

    private void Count(int bytes, int sourceOffset)
    {
        _count += bytes;
        if (_count >= limit && CrossingOffset < 0)
        {
            CrossingOffset = sourceOffset;
        }
    }
}

/// <summary>
/// The values of literals (lexer.md §6): what scan.l collects in its literal buffer while it matches a string or a
/// quoted identifier. The lexer only finds where such a token ends; the value is decoded here when it is needed.
/// </summary>
internal static class LiteralDecoder
{
    /// <summary>
    /// The literal of a quoted string token: its segments joined, doubled quotes collapsed, and for an escape
    /// string the escapes replaced. A bit or hexadecimal string starts with <c>b</c> or <c>x</c>. A Unicode
    /// string is not de-escaped here; the filter does that.
    /// </summary>
    /// <param name="token">The token's text, as lexed; it may be unterminated.</param>
    public static void DecodeQuoted<TSink>(ReadOnlySpan<char> token, QuoteKind kind, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        if (kind is QuoteKind.Bit or QuoteKind.Hex)
        {
            sink.CodePoint(kind == QuoteKind.Bit ? 'b' : 'x', 0, 1);
        }

        int i = QuoteScanning.OpenerLength(kind);
        while (true)
        {
            int close = kind switch
            {
                QuoteKind.Escape => DecodeEscapeSegment(token, i, ref sink),
                QuoteKind.Bit or QuoteKind.Hex => DecodeRawSegment(token, i, ref sink),
                _ => DecodePlainSegment(token, i, ref sink),
            };
            if (close < 0)
            {
                return;
            }

            int next = QuoteScanning.MatchContinuation(token, close + 1);
            if (next < 0)
            {
                return;
            }

            i = next + 1;
        }
    }

    private static int DecodeRawSegment<TSink>(ReadOnlySpan<char> s, int from, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        int rest = s[from..].IndexOf('\'');
        int end = rest < 0 ? s.Length : from + rest;
        if (end > from)
        {
            sink.Text(s[from..end], from);
        }

        return rest < 0 ? -1 : end;
    }

    private static int DecodePlainSegment<TSink>(ReadOnlySpan<char> s, int from, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        int i = from;
        while (true)
        {
            int rest = s[i..].IndexOf('\'');
            int end = rest < 0 ? s.Length : i + rest;
            if (end > i)
            {
                sink.Text(s[i..end], i);
            }

            if (rest < 0)
            {
                return -1;
            }

            if (end + 1 < s.Length && s[end + 1] == '\'')
            {
                sink.CodePoint('\'', end, 2);
                i = end + 2;
                continue;
            }

            return end;
        }
    }

    /// <summary>A segment of an escape string (lexer.md §4.9). An invalid escape gives U+FFFD and decoding goes on.</summary>
    private static int DecodeEscapeSegment<TSink>(ReadOnlySpan<char> s, int from, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        const int Replacement = 0xFFFD;
        int i = from;
        while (true)
        {
            int rest = s[i..].IndexOfAny('\\', '\'');
            int end = rest < 0 ? s.Length : i + rest;
            if (end > i)
            {
                sink.Text(s[i..end], i);
            }

            if (rest < 0)
            {
                return -1;
            }

            i = end;
            if (s[i] == '\'')
            {
                if (i + 1 < s.Length && s[i + 1] == '\'')
                {
                    sink.CodePoint('\'', i, 2);
                    i += 2;
                    continue;
                }

                return i;
            }

            if (i + 1 >= s.Length)
            {
                sink.CodePoint('\\', i, 1);
                return -1;
            }

            char c = s[i + 1];
            switch (c)
            {
                case 'u' or 'U':
                    int need = c == 'u' ? 4 : 8;
                    int have = QuoteScanning.CountHexDigits(s, i + 2, need);
                    int escapeEnd = i + 2 + have;
                    if (have < need)
                    {
                        i = escapeEnd;      // the invalid escape is skipped (lexer.md §5.3)
                        break;
                    }

                    uint codePoint = QuoteScanning.ParseHex(s.Slice(i + 2, need));
                    if (codePoint is >= 0xD800 and <= 0xDBFF)
                    {
                        // The low surrogate must follow at once.
                        uint second = 0;
                        int secondEnd = escapeEnd;
                        if (escapeEnd + 1 < s.Length && s[escapeEnd] == '\\' && s[escapeEnd + 1] is 'u' or 'U')
                        {
                            int secondNeed = s[escapeEnd + 1] == 'u' ? 4 : 8;
                            int secondHave = QuoteScanning.CountHexDigits(s, escapeEnd + 2, secondNeed);
                            secondEnd = escapeEnd + 2 + secondHave;
                            second = secondHave == secondNeed ? QuoteScanning.ParseHex(s.Slice(escapeEnd + 2, secondNeed)) : 0;
                        }

                        sink.CodePoint(
                            second is >= 0xDC00 and <= 0xDFFF ? (int)(0x10000 + ((codePoint - 0xD800) << 10) + (second - 0xDC00)) : Replacement,
                            i,
                            secondEnd - i);
                        i = secondEnd;
                    }
                    else
                    {
                        sink.CodePoint(codePoint is 0 or > 0x10FFFF or (>= 0xDC00 and <= 0xDFFF) ? Replacement : (int)codePoint, i, escapeEnd - i);
                        i = escapeEnd;
                    }

                    break;
                case 'x':
                    int hex = QuoteScanning.CountHexDigits(s, i + 2, 2);
                    if (hex == 0)
                    {
                        sink.CodePoint('x', i, 2);
                    }
                    else
                    {
                        sink.Byte((byte)QuoteScanning.ParseHex(s.Slice(i + 2, hex)), i, 2 + hex);
                    }

                    i += 2 + hex;
                    break;
                case >= '0' and <= '7':
                    int digits = 1;
                    int value = c - '0';
                    while (digits < 3 && i + 1 + digits < s.Length && s[i + 1 + digits] is >= '0' and <= '7')
                    {
                        value = (value * 8) + (s[i + 1 + digits] - '0');
                        digits++;
                    }

                    sink.Byte((byte)value, i, 1 + digits);
                    i += 1 + digits;
                    break;
                default:
                    int unescaped = c switch
                    {
                        'b' => '\b',
                        'f' => '\f',
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        'v' => '\v',
                        _ => -1,
                    };
                    if (unescaped >= 0)
                    {
                        sink.CodePoint(unescaped, i, 2);
                        i += 2;
                    }
                    else
                    {
                        // The character itself, which may be a surrogate pair.
                        int units = char.IsHighSurrogate(c) && i + 2 < s.Length && char.IsLowSurrogate(s[i + 2]) ? 2 : 1;
                        sink.Text(s.Slice(i + 1, units), i + 1);
                        i += 1 + units;
                    }

                    break;
            }
        }
    }

    /// <summary>The value of a quoted identifier, without truncation: the body with <c>""</c> collapsed.</summary>
    public static void DecodeQuotedIdentifier<TSink>(ReadOnlySpan<char> token, bool unicode, ref TSink sink)
        where TSink : struct, ILiteralSink
    {
        int i = unicode ? 3 : 1;
        while (true)
        {
            int rest = token[i..].IndexOf('"');
            int end = rest < 0 ? token.Length : i + rest;
            if (end > i)
            {
                sink.Text(token[i..end], i);
            }

            if (rest < 0 || end + 1 >= token.Length || token[end + 1] != '"')
            {
                return;
            }

            sink.CodePoint('"', end, 2);
            i = end + 2;
        }
    }

    /// <summary>The body of a dollar-quoted string: the text between the opener and its repetition.</summary>
    public static ReadOnlySpan<char> DollarBody(ReadOnlySpan<char> token)
    {
        int openerLength = token[1..].IndexOf('$') + 2;
        bool terminated = token.Length >= 2 * openerLength && token[^openerLength..].SequenceEqual(token[..openerLength]);
        return terminated ? token[openerLength..^openerLength] : token[openerLength..];
    }

    /// <summary>
    /// The check PostgreSQL runs on an escape string whose escapes produced a NUL or a byte above 0x7F
    /// (<c>pg_verifymbstr</c>; lexer.md §6.5). Returns 0 if the literal is valid UTF-8 without NUL; otherwise the
    /// bytes PostgreSQL lists in its message, packed as in <see cref="LexDiagnostic.PackBytes"/>.
    /// </summary>
    public static long FindInvalidUtf8(ReadOnlySpan<char> token)
    {
        var sink = new Utf8Sink(token.Length + 8);
        try
        {
            DecodeQuoted(token, QuoteKind.Escape, ref sink);
            return FindInvalidUtf8(sink.Bytes);
        }
        finally
        {
            sink.Dispose();
        }
    }

    public static long FindInvalidUtf8(ReadOnlySpan<byte> bytes)
    {
        for (int i = 0; i < bytes.Length;)
        {
            byte b = bytes[i];
            if (b < 0x80)
            {
                if (b == 0)
                {
                    return LexDiagnostic.PackBytes(bytes.Slice(i, 1));
                }

                i++;
                continue;
            }

            int length = Utf8SequenceLength(b);
            if (length > bytes.Length - i || !IsLegalUtf8(bytes.Slice(i, length)))
            {
                // report_invalid_encoding lists the bytes of the character the lead byte announces, as far as
                // they exist.
                return LexDiagnostic.PackBytes(bytes.Slice(i, Math.Min(length, bytes.Length - i)));
            }

            i += length;
        }

        return 0;
    }

    /// <summary><c>pg_utf_mblen</c>: the length a lead byte announces; 1 for a byte that is no lead byte.</summary>
    public static int Utf8SequenceLength(byte lead) => (lead & 0xE0) == 0xC0 ? 2 : (lead & 0xF0) == 0xE0 ? 3 : (lead & 0xF8) == 0xF0 ? 4 : 1;

    /// <summary><c>pg_utf8_islegal</c>.</summary>
    private static bool IsLegalUtf8(ReadOnlySpan<byte> sequence)
    {
        byte lead = sequence[0];
        for (int i = sequence.Length - 1; i >= 2; i--)
        {
            if (sequence[i] is < 0x80 or > 0xBF)
            {
                return false;
            }
        }

        if (sequence.Length >= 2)
        {
            byte second = sequence[1];
            bool ok = lead switch
            {
                0xE0 => second is >= 0xA0 and <= 0xBF,
                0xED => second is >= 0x80 and <= 0x9F,
                0xF0 => second is >= 0x90 and <= 0xBF,
                0xF4 => second is >= 0x80 and <= 0x8F,
                _ => second is >= 0x80 and <= 0xBF,
            };
            if (!ok)
            {
                return false;
            }
        }

        return lead is not ((>= 0x80 and < 0xC2) or > 0xF4);
    }

    /// <summary>
    /// The longest prefix of a UTF-8 text that has at most <paramref name="limit"/> bytes and ends between
    /// characters (<c>pg_mbcliplen</c>).
    /// </summary>
    public static int ClipLength(ReadOnlySpan<byte> utf8, int limit)
    {
        int clip = 0;
        while (clip < utf8.Length)
        {
            int length = Utf8SequenceLength(utf8[clip]);
            if (clip + length > limit)
            {
                break;
            }

            clip += length;
        }

        return Math.Min(clip, utf8.Length);
    }
}
