using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>The nodes and tokens directly below a node, in the order of the text. Enumerating it allocates nothing.</summary>
public readonly struct ChildNodeOrTokenList : IEnumerable<SyntaxNodeOrToken>
{
    private readonly SyntaxNode? _node;

    internal ChildNodeOrTokenList(SyntaxNode node) => _node = node;

    /// <summary>Enumerates the children.</summary>
    public Enumerator GetEnumerator() => new(_node);

    /// <inheritdoc/>
    IEnumerator<SyntaxNodeOrToken> IEnumerable<SyntaxNodeOrToken>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the children: absent optional parts are left out, and the elements of a list come one by one.</summary>
    public struct Enumerator : IEnumerator<SyntaxNodeOrToken>
    {
        private readonly SyntaxNode? _node;
        private int _slotIndex;
        private int _childIndex;
        private int _childCount;
        private Slot _slot;
        private SyntaxNodeOrToken _current;

        internal Enumerator(SyntaxNode? node)
        {
            _node = node;
            _slotIndex = -1;
        }

        /// <inheritdoc/>
        public readonly SyntaxNodeOrToken Current => _current;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => _current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_node is null)
            {
                return false;
            }

            while (_childIndex >= _childCount)
            {
                if (++_slotIndex >= _node.DeclaredSlotCount)
                {
                    _slotIndex--;
                    _current = default;
                    return false;
                }

                _slot = _node.GetDeclaredSlot(_slotIndex);
                _childCount = _slot.Count;
                _childIndex = 0;
            }

            _current = _slot.GetChild(_childIndex++, out int handle) is { } child ? child : new SyntaxToken(_node, handle);
            return true;
        }

        /// <inheritdoc/>
        public void Reset() => this = new Enumerator(_node);

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
