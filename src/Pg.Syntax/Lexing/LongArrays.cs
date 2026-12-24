using System.Runtime.CompilerServices;

namespace Pg.Syntax.Lexing;

/// <summary>
/// Copies the arrays of a parse, which are a hundred megabytes long for a text of a few. In one piece that can take a tenth of a
/// second, in which nobody notices that the parse has been cancelled (syntax-tree.md §5.3).
/// </summary>
internal static class LongArrays
{
    /// <summary>One or two milliseconds. Smaller pieces make the copy slower: with 1 MB it takes a fifth longer for 5 MB.</summary>
    internal const int PieceBytes = 1 << 22;

    public static void Copy<T>(ReadOnlySpan<T> source, Span<T> target, CancellationToken cancellationToken)
    {
        int piece = PieceBytes / Unsafe.SizeOf<T>();
        while (source.Length > piece)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source[..piece].CopyTo(target);
            source = source[piece..];
            target = target[piece..];
        }

        cancellationToken.ThrowIfCancellationRequested();
        source.CopyTo(target);
    }
}
