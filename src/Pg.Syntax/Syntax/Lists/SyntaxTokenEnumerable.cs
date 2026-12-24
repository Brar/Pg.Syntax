using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>The tokens of a tree in the order of the text. Enumerating it with <c>foreach</c> allocates nothing.</summary>
public readonly struct SyntaxTokenEnumerable : IEnumerable<SyntaxToken>
{
    private readonly SyntaxTree? _tree;
    private readonly bool _includeMissing;

    internal SyntaxTokenEnumerable(SyntaxTree tree, bool includeMissing)
    {
        _tree = tree;
        _includeMissing = includeMissing;
    }

    /// <summary>Enumerates the tokens.</summary>
    public Enumerator GetEnumerator() => new(_tree, _includeMissing);

    /// <inheritdoc/>
    IEnumerator<SyntaxToken> IEnumerable<SyntaxToken>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the tokens of a tree.</summary>
    public struct Enumerator : IEnumerator<SyntaxToken>
    {
        private readonly SyntaxTree? _tree;
        private readonly bool _includeMissing;
        private int _nextPresent;
        private int _nextMissing;
        private SyntaxToken _current;

        internal Enumerator(SyntaxTree? tree, bool includeMissing)
        {
            _tree = tree;
            _includeMissing = includeMissing;
        }

        /// <summary>The token the enumerator stands at; the default token before the first and behind the last one.</summary>
        public readonly SyntaxToken Current => _current;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => _current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            _current = _tree is null ? default : _tree.GetNextOf(_includeMissing, ref _nextPresent, ref _nextMissing);
            return _current.Parent is not null;
        }

        /// <inheritdoc/>
        public void Reset() => this = new Enumerator(_tree, _includeMissing);

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
