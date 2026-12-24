namespace Pg.Syntax.Text;

/// <summary>A line of a text. The default value is an empty line of no text.</summary>
public readonly struct TextLine : IEquatable<TextLine>
{
    private readonly int _lineBreakLength;

    internal TextLine(SourceText text, int lineNumber, int start, int end, int lineBreakLength)
    {
        Text = text;
        LineNumber = lineNumber;
        Start = start;
        End = end;
        _lineBreakLength = lineBreakLength;
    }

    /// <summary>The text that has the line; null for the default value.</summary>
    public SourceText? Text { get; }

    /// <summary>The number of the line, from 0.</summary>
    public int LineNumber { get; }

    /// <summary>Where the line starts.</summary>
    public int Start { get; }

    /// <summary>Where the line ends, without its line break.</summary>
    public int End { get; }

    /// <summary>Where the next line starts, or the end of the text.</summary>
    public int EndIncludingLineBreak => End + _lineBreakLength;

    /// <summary>The span of the line without its line break.</summary>
    public TextSpan Span => TextSpan.FromBounds(Start, End);

    /// <summary>The span of the line with its line break.</summary>
    public TextSpan SpanIncludingLineBreak => TextSpan.FromBounds(Start, EndIncludingLineBreak);

    /// <summary>Whether two values are the same line of the same text.</summary>
    public static bool operator ==(TextLine left, TextLine right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(TextLine left, TextLine right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(TextLine other) => ReferenceEquals(Text, other.Text) && Start == other.Start && End == other.End;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TextLine other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Text, Start);

    /// <summary>The characters of the line, without its line break.</summary>
    public override string ToString() => Text is null ? "" : Text.AsSpan(Span).ToString();
}
