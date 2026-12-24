using System.Collections;

namespace Pg.Syntax.Text;

/// <summary>
/// The lines of a text. A line ends at CR LF, CR or LF and at nothing else, as for PostgreSQL and for LSP. There is always
/// one line at least, and behind a line break at the end of the text there is an empty one.
/// </summary>
public sealed class TextLineCollection : IReadOnlyList<TextLine>
{
    private readonly SourceText _text;
    private readonly int[] _starts;

    internal TextLineCollection(SourceText text)
    {
        _text = text;
        _starts = FindStarts(text.AsSpan());
    }

    /// <summary>The number of lines.</summary>
    public int Count => _starts.Length;

    /// <summary>The line with a number, from 0.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such line.</exception>
    public TextLine this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _starts.Length);
            int start = _starts[index];
            if (index == _starts.Length - 1)
            {
                return new TextLine(_text, index, start, _text.Length, 0);
            }

            int next = _starts[index + 1];
            int lineBreak = next - start >= 2 && _text[next - 1] == '\n' && _text[next - 2] == '\r' ? 2 : 1;
            return new TextLine(_text, index, start, next - lineBreak, lineBreak);
        }
    }

    /// <summary>The number of the line that has the character at a position; a line break belongs to the line before it.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside the text.</exception>
    public int IndexOf(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, _text.Length);
        int line = Array.BinarySearch(_starts, position);
        return line >= 0 ? line : ~line - 1;
    }

    /// <summary>The line that has the character at a position.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside the text.</exception>
    public TextLine GetLineFromPosition(int position) => this[IndexOf(position)];

    /// <summary>
    /// The line and the column of a position. A position between CR and LF counts as the end of its line, because a column in a
    /// line break means that to LSP. In UTF-8 and UTF-32 a position between the halves of a character counts as its start.
    /// </summary>
    /// <param name="position">The position in the text, in UTF-16 units.</param>
    /// <param name="encoding">What the column counts.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside the text, or there is no such encoding.</exception>
    public LinePosition GetLinePosition(int position, PositionEncoding encoding = PositionEncoding.Utf16)
    {
        CheckEncoding(encoding);
        TextLine line = GetLineFromPosition(position);
        position = Math.Min(position, line.End);
        if (encoding == PositionEncoding.Utf16)
        {
            return new LinePosition(line.LineNumber, position - line.Start);
        }

        UnitCounts counts = _text.GetCounts(encoding);
        return new LinePosition(line.LineNumber, (int)Math.Min(int.MaxValue, counts.Before(position) - counts.Before(line.Start)));
    }

    /// <summary>The lines and columns of both ends of a span.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="span"/> is not inside the text, or there is no such encoding.</exception>
    public LinePositionSpan GetLinePositionSpan(TextSpan span, PositionEncoding encoding = PositionEncoding.Utf16)
    {
        _text.CheckSpan(span);
        return new LinePositionSpan(GetLinePosition(span.Start, encoding), GetLinePosition(span.End, encoding));
    }

    /// <summary>
    /// The position of a line and a column. A column behind the end of the line means its end, as LSP has it, and one inside of
    /// a character gives its start.
    /// </summary>
    /// <param name="position">The line and the column.</param>
    /// <param name="encoding">What the column counts.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The text has no such line, the column is negative, or there is no such encoding.
    /// </exception>
    public int GetPosition(LinePosition position, PositionEncoding encoding = PositionEncoding.Utf16)
    {
        CheckEncoding(encoding);
        if ((uint)position.Line >= (uint)_starts.Length || position.Character < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "The text has no such line or column.");
        }

        TextLine line = this[position.Line];
        if (encoding == PositionEncoding.Utf16)
        {
            return line.Start + Math.Min(position.Character, line.End - line.Start);
        }

        UnitCounts counts = _text.GetCounts(encoding);
        return Math.Min(counts.Find(counts.Before(line.Start) + position.Character), line.End);
    }

    /// <summary>
    /// The span between two lines and columns. As an end, the line behind the last one stands for the end of the text: that is
    /// how LSP clients name the whole text.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The text has no such line, a column is negative, the end comes before the start, or there is no such encoding.
    /// </exception>
    public TextSpan GetTextSpan(LinePositionSpan span, PositionEncoding encoding = PositionEncoding.Utf16)
    {
        CheckEncoding(encoding);
        if (!IsPlace(span.Start) || !(IsPlace(span.End) || span.End == new LinePosition(_starts.Length, 0)) || span.End < span.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(span), span, "The text has no such lines and columns, or the end comes before the start.");
        }

        int start = GetPosition(span.Start, encoding);
        return TextSpan.FromBounds(start, span.End.Line == _starts.Length ? _text.Length : GetPosition(span.End, encoding));

        bool IsPlace(LinePosition place) => (uint)place.Line < (uint)_starts.Length && place.Character >= 0;
    }

    /// <summary>Enumerates the lines.</summary>
    public Enumerator GetEnumerator() => new(this);

    /// <inheritdoc/>
    IEnumerator<TextLine> IEnumerable<TextLine>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static int[] FindStarts(ReadOnlySpan<char> text)
    {
        var starts = new List<int> { 0 };
        int position = 0;
        while (text[position..].IndexOfAny('\r', '\n') is >= 0 and int rest)
        {
            position += rest;
            position += text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n' ? 2 : 1;
            starts.Add(position);
        }

        return [.. starts];
    }

    private static void CheckEncoding(PositionEncoding encoding) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((byte)encoding, (byte)PositionEncoding.Utf32, nameof(encoding));

    /// <summary>Enumerates the lines of a text.</summary>
    public struct Enumerator : IEnumerator<TextLine>
    {
        private readonly TextLineCollection _lines;
        private int _index;

        internal Enumerator(TextLineCollection lines)
        {
            _lines = lines;
            _index = -1;
        }

        /// <summary>The line the enumerator stands at; the default value before the first and behind the last one.</summary>
        public readonly TextLine Current => _lines is not null && (uint)_index < (uint)_lines.Count ? _lines[_index] : default;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_lines is null || _index >= _lines.Count)
            {
                return false;
            }

            return ++_index < _lines.Count;
        }

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
