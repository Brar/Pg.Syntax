using System.Globalization;

namespace Pg.Syntax.Text;

/// <summary>How the column of a <see cref="LinePosition"/> counts: LSP's <c>positionEncoding</c>.</summary>
public enum PositionEncoding : byte
{
    /// <summary>UTF-16 code units, as .NET strings and all spans of this library count.</summary>
    Utf16,

    /// <summary>UTF-8 bytes. A surrogate without its partner counts as U+FFFD: three bytes.</summary>
    Utf8,

    /// <summary>Characters (Unicode code points). A surrogate without its partner is one.</summary>
    Utf32,
}

/// <summary>A place in a text as a line and a column, both from 0.</summary>
/// <param name="Line">The line, from 0.</param>
/// <param name="Character">The column, from 0, in the units of the <see cref="PositionEncoding"/> that was asked for.</param>
public readonly record struct LinePosition(int Line, int Character) : IComparable<LinePosition>
{
    /// <summary>Whether a place comes before another one.</summary>
    public static bool operator <(LinePosition left, LinePosition right) => left.CompareTo(right) < 0;

    /// <summary>Whether a place comes before another one or is the same.</summary>
    public static bool operator <=(LinePosition left, LinePosition right) => left.CompareTo(right) <= 0;

    /// <summary>Whether a place comes behind another one.</summary>
    public static bool operator >(LinePosition left, LinePosition right) => left.CompareTo(right) > 0;

    /// <summary>Whether a place comes behind another one or is the same.</summary>
    public static bool operator >=(LinePosition left, LinePosition right) => left.CompareTo(right) >= 0;

    /// <inheritdoc/>
    public int CompareTo(LinePosition other) => Line != other.Line ? Line.CompareTo(other.Line) : Character.CompareTo(other.Character);

    /// <summary>The line and the column, both from 0: <c>2,14</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Line},{Character}");
}

/// <summary>A range of a text by the lines and columns of its ends.</summary>
/// <param name="Start">The place of the first character.</param>
/// <param name="End">The place behind the last character.</param>
public readonly record struct LinePositionSpan(LinePosition Start, LinePosition End)
{
    /// <summary>Both ends: <c>(2,14)-(2,20)</c>.</summary>
    public override string ToString() => $"({Start})-({End})";
}
