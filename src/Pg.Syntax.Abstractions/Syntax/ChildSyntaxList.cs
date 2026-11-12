using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>The present child nodes and tokens of a node, in source order. Enumerating it allocates nothing.</summary>
public readonly struct ChildSyntaxList : IEnumerable<LanguageNodeOrToken>
{
    private readonly LanguageSyntaxNode? _node;

    internal ChildSyntaxList(LanguageSyntaxNode node) => _node = node;

    /// <summary>Enumerates the children.</summary>
    public Enumerator GetEnumerator() => new(_node);

    /// <inheritdoc/>
    IEnumerator<LanguageNodeOrToken> IEnumerable<LanguageNodeOrToken>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the present children of a node: it skips absent optional slots.</summary>
    public struct Enumerator : IEnumerator<LanguageNodeOrToken>
    {
        private readonly LanguageSyntaxNode? _node;
        private int _index;
        private LanguageNodeOrToken _current;

        internal Enumerator(LanguageSyntaxNode? node)
        {
            _node = node;
            _index = -1;
            _current = default;
        }

        /// <inheritdoc/>
        public readonly LanguageNodeOrToken Current => _current;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => _current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_node is not null)
            {
                while (++_index < _node.SlotCount)
                {
                    LanguageNodeOrToken slot = _node.GetSlot(_index);
                    if (slot.HasValue)
                    {
                        _current = slot;
                        return true;
                    }
                }
            }

            _current = default;
            return false;
        }

        /// <inheritdoc/>
        public void Reset()
        {
            _index = -1;
            _current = default;
        }

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
