using System.Diagnostics;
using System.Text;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Text;

/// <summary>Lines, columns and PostgreSQL's positions (syntax-tree.md §1.10, §1.11).</summary>
public class TextLineTests
{
    /// <summary>One unit, two and three bytes, a pair, both halves of a pair alone, and the line breaks.</summary>
    private static readonly string[] s_pieces = ["a", "b", " ", "\u00E9", "\u20AC", "\U0001F600", "\uD83D", "\uDE00", "\r", "\n", "\r\n", "\u2028", "\u0085", "\f"];

    [Theory]
    [InlineData("", "[0..0)")]
    [InlineData("a", "[0..1)")]
    [InlineData("a\n", "[0..1)+1 [2..2)")]
    [InlineData("a\r\nb\rc\n\n", "[0..1)+2 [3..4)+1 [5..6)+1 [7..7)+1 [8..8)")]
    [InlineData("\n\r", "[0..0)+1 [1..1)+1 [2..2)")]
    [InlineData("a\u2028b\u2029c\u0085d\fe\vf", "[0..11)")]
    public void Only_CR_LF_and_both_end_a_line(string text, string expected)
    {
        TextLineCollection lines = SourceText.From(text).Lines;

        Assert.Equal(expected, string.Join(' ', lines.Select(static line => line.Span + (line.EndIncludingLineBreak > line.End ? $"+{line.EndIncludingLineBreak - line.End}" : ""))));
        Assert.Equal(Enumerable.Range(0, lines.Count), lines.Select(static line => line.LineNumber));
        Assert.Equal(text, string.Concat(lines.Select(line => text.Substring(line.Start, line.SpanIncludingLineBreak.Length))));
    }

    /// <summary>Every position of random texts, in every encoding, against a count from the beginning of the text.</summary>
    [Fact]
    public void Positions_agree_with_a_count_from_the_start()
    {
        for (int i = 0; i < 3000; i++)
        {
            var random = new DeterministicRandom((ulong)i);
            string text = string.Concat(Enumerable.Range(0, random.Next(30)).Select(_ => s_pieces[random.Next(s_pieces.Length)]));
            Check(text, Enumerable.Range(0, text.Length + 1));
        }
    }

    /// <summary>The positions are counted in blocks of 4,096 units: pairs across their ends, and texts of exactly that length.</summary>
    [Fact]
    public void Positions_agree_at_the_ends_of_the_blocks()
    {
        foreach (string piece in new[] { "\U0001F600", "a\U0001F600", "\uD83D", "\uDE00a", "ab" })
        {
            foreach (int length in new[] { 4094, 4095, 4096, 4097, 8191, 8192, 8193, 12289 })
            {
                foreach (string start in new[] { "", "x" })
                {
                    string text = start + string.Concat(Enumerable.Repeat(piece, (length / piece.Length) + 1));
                    text = text[..length];
                    Check(text, Enumerable.Range(0, 4).SelectMany(static block => Enumerable.Range((block * 4096) - 3, 7)).Append(length).Where(position => position >= 0 && position <= length));
                }
            }
        }
    }

    private static void Check(string text, IEnumerable<int> positions)
    {
        SourceText source = SourceText.From(text);
        TextLineCollection lines = source.Lines;
        foreach (int position in positions)
        {
            bool isInside = position > 0 && position < text.Length && char.IsSurrogatePair(text[position - 1], text[position]);
            int characterStart = isInside ? position - 1 : position;
            string before = text[..characterStart];
            int postgres = before.EnumerateRunes().Count() + 1;     // a lone surrogate is one rune, U+FFFD
            Assert.Equal(postgres, source.ToPostgresPosition(position));
            Assert.Equal(characterStart, source.FromPostgresPosition(postgres));

            // The line begins behind the last line break before the position; between CR and LF it is still the line before, at
            // its end.
            bool isInBreak = position > 0 && position < text.Length && text[position - 1] == '\r' && text[position] == '\n';
            int place = isInBreak ? position - 1 : position;
            int breaks = text[..place].Replace("\r\n", "\n", StringComparison.Ordinal).Count(static c => c is '\r' or '\n');
            int start = text[..place].LastIndexOfAny(['\r', '\n']) + 1;
            Assert.Equal(breaks, lines.IndexOf(position));
            Assert.Equal(new LinePosition(breaks, place - start), lines.GetLinePosition(position));
            Assert.Equal(place, lines.GetPosition(new LinePosition(breaks, place - start)));
            Assert.Equal(breaks, lines.GetLineFromPosition(position).LineNumber);

            characterStart = isInBreak ? place : characterStart;
            string column = text[start..characterStart];
            var utf8 = new LinePosition(breaks, Encoding.UTF8.GetByteCount(column));
            var utf32 = new LinePosition(breaks, column.EnumerateRunes().Count());
            Assert.Equal(utf8, lines.GetLinePosition(position, PositionEncoding.Utf8));
            Assert.Equal(utf32, lines.GetLinePosition(position, PositionEncoding.Utf32));
            Assert.Equal(characterStart, lines.GetPosition(utf8, PositionEncoding.Utf8));
            Assert.Equal(characterStart, lines.GetPosition(utf32, PositionEncoding.Utf32));
        }

        Assert.Throws<ArgumentOutOfRangeException>("position", () => source.FromPostgresPosition(source.ToPostgresPosition(text.Length) + 1));
    }

    [Fact]
    public void A_column_inside_of_a_character_gives_its_start()
    {
        TextLineCollection lines = SourceText.From("x\n\u20AC\U0001F600b").Lines;

        Assert.Equal([2, 2, 2, 3, 3, 3, 3, 5, 6], Enumerable.Range(0, 9).Select(column => lines.GetPosition(new LinePosition(1, column), PositionEncoding.Utf8)));
    }

    [Fact]
    public void A_place_outside_of_the_text_is_an_argument_out_of_range()
    {
        SourceText text = SourceText.From("ab\r\nc");
        TextLineCollection lines = text.Lines;

        foreach (int position in new[] { -1, 6, int.MinValue, int.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("position", () => lines.IndexOf(position));
            Assert.Throws<ArgumentOutOfRangeException>("position", () => lines.GetLinePosition(position));
            Assert.Throws<ArgumentOutOfRangeException>("offset", () => text.ToPostgresPosition(position));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => lines[position]);
        }

        Assert.Throws<ArgumentOutOfRangeException>("position", () => text.FromPostgresPosition(0));
        foreach (PositionEncoding encoding in Enum.GetValues<PositionEncoding>())
        {
            foreach (LinePosition place in new LinePosition[] { new(0, -1), new(-1, 0), new(2, 0), new(int.MaxValue, 0) })
            {
                Assert.Throws<ArgumentOutOfRangeException>("position", () => lines.GetPosition(place, encoding));
            }

            Assert.Throws<ArgumentOutOfRangeException>("span", () => lines.GetTextSpan(new LinePositionSpan(new(2, 0), new(2, 0)), encoding));
            Assert.Throws<ArgumentOutOfRangeException>("span", () => lines.GetTextSpan(new LinePositionSpan(new(0, 0), new(2, 1)), encoding));
        }

        Assert.Throws<ArgumentOutOfRangeException>("encoding", () => lines.GetLinePosition(0, (PositionEncoding)3));
        Assert.Throws<ArgumentOutOfRangeException>("encoding", () => lines.GetPosition(default, (PositionEncoding)3));
        Assert.Throws<ArgumentOutOfRangeException>("span", () => lines.GetLinePositionSpan(new TextSpan(3, 3)));
        Assert.Throws<ArgumentOutOfRangeException>("span", () => lines.GetTextSpan(new LinePositionSpan(new(1, 0), new(0, 0))));
        Assert.Equal(new TextSpan(1, 4), lines.GetTextSpan(lines.GetLinePositionSpan(new TextSpan(1, 4))));
    }

    /// <summary>LSP: a column behind the end of a line means its end, also one in the line break. Clients send such columns.</summary>
    [Fact]
    public void A_column_behind_the_end_of_a_line_is_its_end()
    {
        TextLineCollection lines = SourceText.From("ab\r\ncd\nef").Lines;

        foreach (PositionEncoding encoding in Enum.GetValues<PositionEncoding>())
        {
            foreach (int column in new[] { 2, 3, 4, 5, int.MaxValue })
            {
                Assert.Equal(2, lines.GetPosition(new LinePosition(0, column), encoding));
                Assert.Equal(6, lines.GetPosition(new LinePosition(1, column), encoding));
                Assert.Equal(9, lines.GetPosition(new LinePosition(2, column), encoding));
            }

            Assert.Equal(new LinePosition(0, 2), lines.GetLinePosition(3, encoding));
            Assert.Equal(new TextSpan(1, 8), lines.GetTextSpan(new LinePositionSpan(new(0, 1), new(3, 0)), encoding));
        }
    }

    /// <summary>A script can be one line. Every column was counted from its start once, and 200,000 characters took 15 s.</summary>
    [Theory]
    [InlineData("a")]
    [InlineData("\u00E9")]
    [InlineData("\U0001F600")]
    public void Columns_of_a_long_line_do_not_cost_its_length(string piece)
    {
        string text = string.Concat(Enumerable.Repeat(piece, 4_000_000 / piece.Length));
        TextLineCollection lines = SourceText.From(text).Lines;
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < text.Length; i += 4000)
        {
            foreach (PositionEncoding encoding in Enum.GetValues<PositionEncoding>())
            {
                Assert.Equal(i, lines.GetPosition(lines.GetLinePosition(i, encoding), encoding));
            }
        }

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void A_window_has_lines_and_positions_of_its_own()
    {
        SourceText window = SourceText.From("a\n\U0001F600b\nc").Window(new TextSpan(2, 5));

        Assert.Equal(["\U0001F600b", "c"], window.Lines.Select(static line => line.ToString()));
        Assert.Equal(3, window.ToPostgresPosition(3));
        Assert.Same(window.Lines, window.Lines);
        Assert.NotEqual(SourceText.From("abc").Lines[0], SourceText.From("xyz").Lines[0]);
        Assert.Equal(window.Lines[1], window.Lines.Last());
        Assert.False(new TextSpan(0, 10).Contains(new TextSpan(1, int.MaxValue)));
        Assert.True(new TextSpan(0, 10).Contains(new TextSpan(10, 0)));
    }

    [Fact]
    public void The_default_values_are_harmless()
    {
        TextLine line = default;

        Assert.Null(line.Text);
        Assert.Equal("", line.ToString());
        Assert.Equal(new TextSpan(0, 0), line.SpanIncludingLineBreak);
        Assert.False(default(TextLineCollection.Enumerator).MoveNext());
        Assert.Equal(default, default(TextLineCollection.Enumerator).Current);
        Assert.True(new LinePosition(1, 9) < new LinePosition(2, 0) && new LinePosition(2, 1) >= new LinePosition(2, 1));
        Assert.Equal("(0,1)-(2,3)", new LinePositionSpan(new(0, 1), new(2, 3)).ToString());
    }
}
