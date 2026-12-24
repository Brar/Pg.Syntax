using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>A list of tokens that follow each other in the text.</summary>
public readonly struct SyntaxTokenList : IReadOnlyList<SyntaxToken>
{
    private readonly SyntaxNode? _parent;
    private readonly TokenRange _tokens;

    internal SyntaxTokenList(SyntaxNode parent, TokenRange tokens)
    {
        _parent = parent;
        _tokens = tokens;
    }

    /// <inheritdoc/>
    public int Count => _parent is null ? 0 : _parent.SyntaxTree.CountTokens(_tokens.First, _tokens.Last);

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">There is no such token.</exception>
    public SyntaxToken this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return new SyntaxToken(_parent!, _parent!.SyntaxTree.GetTokenOf(_tokens.First, index));
        }
    }

    /// <summary>Enumerates the tokens.</summary>
    public Enumerator GetEnumerator() => new(this);

    /// <inheritdoc/>
    IEnumerator<SyntaxToken> IEnumerable<SyntaxToken>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the tokens of a list.</summary>
    public struct Enumerator : IEnumerator<SyntaxToken>
    {
        private readonly SyntaxTokenList _list;
        private readonly int _count;
        private int _index;

        internal Enumerator(SyntaxTokenList list)
        {
            _list = list;
            _count = list.Count;
            _index = -1;
        }

        /// <summary>The token the enumerator stands at; the default token before the first and behind the last one.</summary>
        public readonly SyntaxToken Current => (uint)_index < (uint)_count ? _list[_index] : default;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => _index < _count && ++_index < _count;

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
