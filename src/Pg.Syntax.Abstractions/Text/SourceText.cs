namespace Pg.Syntax.Text;

/// <summary>An immutable text, or a window into one. Windows share the buffer of the text they were cut from.</summary>
/// <remarks>
/// M2 draft (pl-plugins.md §4). The API is not frozen before the M2 review. UTF-8 offsets come with PL/pgSQL (M10b).
/// </remarks>
public sealed class SourceText
{
    private readonly string _buffer;
    private readonly int _start;
    private string? _text;
    private TextLineCollection? _lines;
    private UnitCounts? _characters;        // of code points
    private UnitCounts? _bytes;             // of UTF-8

    private SourceText(string buffer, int start, int length)
    {
        _buffer = buffer;
        _start = start;
        Length = length;
    }

    /// <summary>The number of characters (UTF-16 code units).</summary>
    public int Length { get; }

    /// <summary>The lines of the text. They are found once, when they are asked for first.</summary>
    public TextLineCollection Lines
    {
        get
        {
            if (_lines is null)
            {
                Interlocked.CompareExchange(ref _lines, new TextLineCollection(this), null);
            }

            return _lines;
        }
    }

    /// <summary>The character at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the text.</exception>
    public char this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Length, nameof(index));
            return _buffer[_start + index];
        }
    }

    /// <summary>Creates a text from a string, without copying it.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static SourceText From(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new SourceText(text, 0, text.Length) { _text = text };
    }

    /// <summary>A window into this text, without copying it. Windows of windows are flattened.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="span"/> is not inside the text.</exception>
    public SourceText Window(TextSpan span)
    {
        CheckSpan(span);
        return new SourceText(_buffer, _start + span.Start, span.Length);
    }

    /// <summary>The characters of the text.</summary>
    public ReadOnlySpan<char> AsSpan() => _buffer.AsSpan(_start, Length);

    /// <summary>The characters of a part of the text.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="span"/> is not inside the text.</exception>
    public ReadOnlySpan<char> AsSpan(TextSpan span)
    {
        CheckSpan(span);
        return _buffer.AsSpan(_start + span.Start, span.Length);
    }

    /// <summary>
    /// A place in the text as PostgreSQL's error messages give it: 1 for the first character, and a surrogate pair is one
    /// character. So is a surrogate without its partner. A place inside of a pair counts as its start.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is outside the text.</exception>
    public int ToPostgresPosition(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Length);
        return (int)GetCounts(PositionEncoding.Utf32).Before(offset) + 1;
    }

    /// <summary>The place in the text of a position in PostgreSQL's error messages: the reverse of <see cref="ToPostgresPosition"/>.</summary>
    /// <param name="position">1 for the first character; one more than the number of characters for the end of the text.</param>
    /// <exception cref="ArgumentOutOfRangeException">The text has no such position.</exception>
    public int FromPostgresPosition(int position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, ToPostgresPosition(Length));
        return GetCounts(PositionEncoding.Utf32).Find(position - 1);
    }

    /// <summary>The text as a string. The string is cached; a text made from a whole string returns that string.</summary>
    public override string ToString() => _text ?? Interlocked.CompareExchange(ref _text, _buffer.Substring(_start, Length), null) ?? _text;

    /// <summary>The counts of characters or of UTF-8 bytes, made once when they are needed first.</summary>
    internal UnitCounts GetCounts(PositionEncoding encoding)
    {
        ref UnitCounts? counts = ref encoding == PositionEncoding.Utf8 ? ref _bytes : ref _characters;
        if (counts is null)
        {
            Interlocked.CompareExchange(ref counts, new UnitCounts(this, encoding), null);
        }

        return counts;
    }

    internal void CheckSpan(TextSpan span)
    {
        // Not by the end: that of a span that is too long overflows.
        if (span.Start < 0 || span.Length < 0 || span.Start > Length || span.Length > Length - span.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(span), span, "The span is not inside the text.");
        }
    }
}
