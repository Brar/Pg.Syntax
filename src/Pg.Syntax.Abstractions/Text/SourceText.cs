namespace Pg.Syntax.Text;

/// <summary>An immutable text, or a window into one. Windows share the buffer of the text they were cut from.</summary>
/// <remarks>
/// M0 skeleton (pl-plugins.md §4). Lines, PostgreSQL cursor positions and UTF-8 offsets arrive with the lexer (M1).
/// </remarks>
public sealed class SourceText
{
    private readonly string _buffer;
    private readonly int _start;
    private string? _text;

    private SourceText(string buffer, int start, int length)
    {
        _buffer = buffer;
        _start = start;
        Length = length;
    }

    /// <summary>The number of characters (UTF-16 code units).</summary>
    public int Length { get; }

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

    /// <summary>The text as a string. The string is cached; a text made from a whole string returns that string.</summary>
    public override string ToString() => _text ??= _buffer.Substring(_start, Length);

    private void CheckSpan(TextSpan span)
    {
        // Not by the end: that of a span that is too long overflows.
        if (span.Start < 0 || span.Length < 0 || span.Start > Length || span.Length > Length - span.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(span), span, "The span is not inside the text.");
        }
    }
}
