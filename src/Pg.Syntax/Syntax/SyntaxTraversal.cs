using System.Collections;

namespace Pg.Syntax.Syntax;

/// <summary>What a <see cref="TraversalEvent"/> says.</summary>
public enum TraversalStep : byte
{
    /// <summary>Nothing: the default value.</summary>
    None,

    /// <summary>The walk comes to a node, before its children.</summary>
    Enter,

    /// <summary>The walk comes to a token. It can be missing.</summary>
    Token,

    /// <summary>The walk leaves a node, behind its children.</summary>
    Leave,
}

/// <summary>A step of a walk through a tree.</summary>
/// <param name="Step">What happens.</param>
/// <param name="Item">The node, or the token.</param>
public readonly record struct TraversalEvent(TraversalStep Step, SyntaxNodeOrToken Item);

/// <summary>
/// A walk through a node and everything below it, in the order of the text. It says where each node begins and where it ends,
/// and it works for a tree of any depth, on the caller's thread.
/// </summary>
public readonly struct SyntaxTraversal : IEnumerable<TraversalEvent>
{
    private readonly SyntaxNode? _node;
    private readonly Func<SyntaxNode, bool>? _descendIntoChildren;

    internal SyntaxTraversal(SyntaxNode node, Func<SyntaxNode, bool>? descendIntoChildren)
    {
        _node = node;
        _descendIntoChildren = descendIntoChildren;
    }

    /// <summary>Begins the walk.</summary>
    public Enumerator GetEnumerator() => new(_node, _descendIntoChildren);

    /// <inheritdoc/>
    IEnumerator<TraversalEvent> IEnumerable<TraversalEvent>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The walk. Do not copy it while it is in use: a copy shares what it remembers.</summary>
    public struct Enumerator : IEnumerator<TraversalEvent>
    {
        private readonly SyntaxNode? _root;
        private readonly Func<SyntaxNode, bool>? _descendIntoChildren;
        private TreeCursor _cursor;
        private TraversalEvent _current;
        private bool _isOver;

        internal Enumerator(SyntaxNode? node, Func<SyntaxNode, bool>? descendIntoChildren)
        {
            _root = node;
            _descendIntoChildren = descendIntoChildren;
        }

        /// <inheritdoc/>
        public readonly TraversalEvent Current => _current;

        /// <inheritdoc/>
        readonly object IEnumerator.Current => _current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_root is null || _isOver)
            {
                _current = default;
                return false;
            }

            if (_current.Step == TraversalStep.None)
            {
                _cursor = new TreeCursor(_root);
                _current = new TraversalEvent(TraversalStep.Enter, _root);
                return true;
            }

            if (_current is { Step: TraversalStep.Enter } entered)
            {
                SyntaxNode node = entered.Item.AsNode()!;
                if (_descendIntoChildren is not null && !_descendIntoChildren(node))
                {
                    _isOver = ReferenceEquals(node, _root);
                    _current = new TraversalEvent(TraversalStep.Leave, node);
                    return true;
                }

                if (!ReferenceEquals(node, _root))
                {
                    _cursor.Enter(node);
                }
            }

            if (_cursor.MoveNext(out SyntaxNode? child, out int handle))
            {
                _current = child is not null ? new TraversalEvent(TraversalStep.Enter, child)
                    : new TraversalEvent(TraversalStep.Token, new SyntaxToken(_cursor.Node, handle));
                return true;
            }

            _current = new TraversalEvent(TraversalStep.Leave, _cursor.Node);
            _isOver = !_cursor.Leave();
            return true;
        }

        /// <inheritdoc/>
        public void Reset() => this = new Enumerator(_root, _descendIntoChildren);

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
