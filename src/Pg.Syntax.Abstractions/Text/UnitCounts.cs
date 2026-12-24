namespace Pg.Syntax.Text;

/// <summary>
/// How many characters or UTF-8 bytes stand before a place in a text. The sums are kept for blocks of 4,096 UTF-16 units, so
/// a question costs one block at most, however long the text and its lines are.
/// </summary>
/// <remarks>
/// A surrogate pair counts with its second half. So a place between the halves has the same count as the pair's start. A
/// surrogate without its partner is one character, and U+FFFD in UTF-8.
/// </remarks>
internal sealed class UnitCounts
{
    private const int BlockShift = 12;

    private readonly SourceText _text;
    private readonly PositionEncoding _encoding;
    private readonly long[]? _beforeBlock;      // null if every unit of the text counts 1

    public UnitCounts(SourceText text, PositionEncoding encoding)
    {
        _text = text;
        _encoding = encoding;
        ReadOnlySpan<char> all = text.AsSpan();
        if (encoding == PositionEncoding.Utf8 ? !all.ContainsAnyExceptInRange('\0', '\x7F') : !all.ContainsAnyInRange('\uD800', '\uDFFF'))
        {
            return;
        }

        _beforeBlock = new long[(all.Length >> BlockShift) + 1];
        for (int block = 1; block < _beforeBlock.Length; block++)
        {
            int start = (block - 1) << BlockShift;
            long count = _beforeBlock[block - 1];
            for (int i = start; i < start + (1 << BlockShift); i++)
            {
                count += Weight(all, i);
            }

            _beforeBlock[block] = count;
        }
    }

    /// <summary>The characters or bytes before an offset.</summary>
    public long Before(int offset)
    {
        if (_beforeBlock is null)
        {
            return offset;
        }

        ReadOnlySpan<char> text = _text.AsSpan();
        int block = offset >> BlockShift;
        long count = _beforeBlock[block];
        for (int i = block << BlockShift; i < offset; i++)
        {
            count += Weight(text, i);
        }

        return count;
    }

    /// <summary>
    /// The start of the character before which there are so many characters or bytes, or that has them inside; the end of the
    /// text if it has no more than that.
    /// </summary>
    public int Find(long count)
    {
        if (_beforeBlock is null)
        {
            return (int)Math.Min(count, _text.Length);
        }

        // The last block that has no more before it.
        int low = 0;
        int high = _beforeBlock.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_beforeBlock[middle] <= count)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        ReadOnlySpan<char> text = _text.AsSpan();
        int offset = low << BlockShift;
        for (count -= _beforeBlock[low]; offset < text.Length && Weight(text, offset) <= count; offset++)
        {
            count -= Weight(text, offset);
        }

        return IsInsidePair(text, offset) ? offset - 1 : offset;
    }

    private int Weight(ReadOnlySpan<char> text, int i)
    {
        char c = text[i];
        if (c < '\u0080')
        {
            return 1;
        }

        bool isUtf8 = _encoding == PositionEncoding.Utf8;
        return IsInsidePair(text, i) ? (isUtf8 ? 4 : 1)
            : IsInsidePair(text, i + 1) ? 0
            : !isUtf8 ? 1
            : c < '\u0800' ? 2 : 3;
    }

    /// <summary>Whether an offset is between the halves of a pair.</summary>
    private static bool IsInsidePair(ReadOnlySpan<char> text, int offset) =>
        offset > 0 && offset < text.Length && char.IsLowSurrogate(text[offset]) && char.IsHighSurrogate(text[offset - 1]);
}
