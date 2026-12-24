using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>The nodes of a separated list and the tokens between them, in the order of the text.</summary>
public readonly struct SyntaxNodeOrTokenList : IReadOnlyList<SyntaxNodeOrToken>
{
    private readonly SyntaxNode? _parent;
    private readonly SyntaxNode[]? _nodes;
    private readonly int[]? _separators;

    internal SyntaxNodeOrTokenList(SyntaxNode? parent, SyntaxNode[]? nodes, int[]? separators)
    {
        _parent = parent;
        _nodes = nodes;
        _separators = separators;
    }

    /// <inheritdoc/>
    public int Count => (_nodes?.Length ?? 0) + (_separators?.Length ?? 0);

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">There is no such node or token.</exception>
    public SyntaxNodeOrToken this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return index % 2 == 0 ? _nodes![index / 2] : new SyntaxToken(_parent!, _separators![index / 2]);
        }
    }

    /// <summary>Enumerates the nodes and the tokens.</summary>
    public Enumerator GetEnumerator() => new(this);

    /// <inheritdoc/>
    IEnumerator<SyntaxNodeOrToken> IEnumerable<SyntaxNodeOrToken>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the nodes and tokens of a list.</summary>
    public struct Enumerator : IEnumerator<SyntaxNodeOrToken>
    {
        private readonly SyntaxNodeOrTokenList _list;
        private int _index;

        internal Enumerator(SyntaxNodeOrTokenList list)
        {
            _list = list;
            _index = -1;
        }

        /// <summary>Where the enumerator stands; no value before the first and behind the last one.</summary>
        public readonly SyntaxNodeOrToken Current => (uint)_index < (uint)_list.Count ? _list[_index] : default;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => _index < _list.Count && ++_index < _list.Count;

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
