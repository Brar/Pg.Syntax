using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>A list of nodes with a token between any two of them, mostly a comma.</summary>
/// <typeparam name="T">The type of the nodes.</typeparam>
public readonly struct SeparatedSyntaxList<T> : IReadOnlyList<T>
    where T : SyntaxNode
{
    private readonly SyntaxNode? _parent;
    private readonly T[]? _nodes;
    private readonly int[]? _separators;

    internal SeparatedSyntaxList(SyntaxNode parent, T[] nodes, int[] separators)
    {
        _parent = parent;
        _nodes = nodes;
        _separators = separators;
    }

    /// <inheritdoc/>
    public int Count => _nodes?.Length ?? 0;

    /// <summary>The number of separators: one less than the number of nodes, or 0.</summary>
    public int SeparatorCount => _separators?.Length ?? 0;

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">There is no such node.</exception>
    public T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _nodes![index];
        }
    }

    /// <summary>The token behind the node with this index.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such separator.</exception>
    public SyntaxToken GetSeparator(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, SeparatorCount);
        return new SyntaxToken(_parent!, _separators![index]);
    }

    /// <summary>The nodes as a span, for loops and list patterns.</summary>
    public ReadOnlySpan<T> AsSpan() => _nodes;

    /// <summary>The nodes and the separators, in the order of the text.</summary>
    public SyntaxNodeOrTokenList GetWithSeparators() => new(_parent, _nodes, _separators);

    /// <summary>Enumerates the nodes, without the separators.</summary>
    public SyntaxList<T>.Enumerator GetEnumerator() => new(_nodes);

    /// <inheritdoc/>
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
