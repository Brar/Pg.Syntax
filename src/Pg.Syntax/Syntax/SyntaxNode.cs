using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>
/// A node of the SQL syntax tree. A node is immutable, knows its parent and its place in the text, and has a typed
/// property for each of its parts. No type outside this library can derive from it.
/// </summary>
/// <remarks>
/// The declared properties of a node class are its slots, in the order of the text; the generator writes the rest
/// (syntax-tree.md §1.6, §2). Nothing here recurses over the tree: chains of operators can be a million levels deep.
/// </remarks>
public closed partial class SyntaxNode : LanguageSyntaxNode
{
    private readonly SyntaxTree _tree;
    private readonly int _first;
    private readonly int _last;
    private readonly SyntaxKind _kind;
    private NodeFlags _flags;
    private SyntaxNode? _parent;

    [Flags]
    private enum NodeFlags : byte
    {
        None = 0,

        /// <summary>A token below the node is missing.</summary>
        ContainsMissing = 1,

        /// <summary>A token below the node is in the text.</summary>
        ContainsPresent = 2,
    }

    /// <summary>The generated constructors pass the handles of the node's first and last token.</summary>
    private protected SyntaxNode(SyntaxTree tree, SyntaxKind kind, int first, int last)
    {
        _tree = tree;
        _kind = kind;
        _first = first;
        _last = last;
    }

    /// <summary>The node's kind.</summary>
    public SyntaxKind Kind => _kind;

    /// <inheritdoc/>
    public sealed override ushort RawKind => (ushort)_kind;

    /// <summary>The tree the node belongs to.</summary>
    public sealed override SyntaxTree SyntaxTree => _tree;

    /// <summary>The parent node; null for the root.</summary>
    public sealed override SyntaxNode? Parent => _parent;

    /// <summary>The node's span, without the trivia around it.</summary>
    public sealed override TextSpan Span
    {
        get
        {
            int start = _tree.GetSpan(_first).Start;
            return TextSpan.FromBounds(start, Math.Max(start, _tree.GetSpan(_last).End));
        }
    }

    /// <summary>The node's span with the leading trivia of its first token and the trailing trivia of its last.</summary>
    public sealed override TextSpan FullSpan
    {
        get
        {
            int start = _tree.GetFullSpan(_first).Start;
            return TextSpan.FromBounds(start, Math.Max(start, _tree.GetFullSpan(_last).End));
        }
    }

    /// <summary>Where the node starts, without its leading trivia.</summary>
    public int SpanStart => _tree.GetSpan(_first).Start;

    /// <summary>Whether nothing of the node is in the text: it stands for something the grammar requires there.</summary>
    public bool IsMissing => (_flags & NodeFlags.ContainsPresent) == 0;

    /// <summary>Whether a token at or below the node is missing.</summary>
    public bool ContainsMissing => (_flags & NodeFlags.ContainsMissing) != 0;

    internal int FirstHandle => _first;

    internal int LastHandle => _last;

    /// <summary>The number of slots the node declares: a list is one slot.</summary>
    internal abstract int DeclaredSlotCount { get; }

    /// <summary>What a declared slot holds.</summary>
    internal abstract Slot GetDeclaredSlot(int index);

    /// <summary>
    /// For a declared slot that holds a name: the category in its declaration. In some nodes it depends on the other
    /// parts which words fit; <see cref="NameSlots"/> knows that.
    /// </summary>
    internal virtual NameCategory GetDeclaredNameCategory(int index) => NameCategory.None;

    /// <summary>Calls the visitor's method for this type of node.</summary>
    public abstract void Accept(SqlSyntaxVisitor visitor);

    /// <summary>Calls the visitor's method for this type of node and returns its result.</summary>
    public abstract TResult? Accept<TResult>(SqlSyntaxVisitor<TResult> visitor);

    /// <summary>The first token of the node. It can be missing.</summary>
    public SyntaxToken GetFirstToken() => this is StructuredTriviaSyntax ? Token(_first) : _tree.GetToken(_first);

    /// <summary>The last token of the node. It can be missing.</summary>
    public SyntaxToken GetLastToken() => this is StructuredTriviaSyntax ? Token(_last) : _tree.GetToken(_last);

    /// <summary>The trivia before the node's first token.</summary>
    public SyntaxTriviaList GetLeadingTrivia() => GetFirstToken().LeadingTrivia;

    /// <summary>The trivia behind the node's last token.</summary>
    public SyntaxTriviaList GetTrailingTrivia() => GetLastToken().TrailingTrivia;

    /// <summary>The nodes and tokens directly below the node, in the order of the text.</summary>
    public new ChildNodeOrTokenList ChildNodesAndTokens() => new(this);

    /// <summary>The nodes directly below the node.</summary>
    public IEnumerable<SyntaxNode> ChildNodes()
    {
        foreach (SyntaxNodeOrToken child in ChildNodesAndTokens())
        {
            if (child.AsNode() is { } node)
            {
                yield return node;
            }
        }
    }

    /// <summary>The tokens directly below the node.</summary>
    public IEnumerable<SyntaxToken> ChildTokens()
    {
        foreach (SyntaxNodeOrToken child in ChildNodesAndTokens())
        {
            if (child.IsToken)
            {
                yield return child.AsToken();
            }
        }
    }

    /// <summary>The nodes above the node, nearest first.</summary>
    public new IEnumerable<SyntaxNode> Ancestors() => _parent?.AncestorsAndSelf() ?? [];

    /// <summary>The node and the nodes above it, nearest first.</summary>
    public IEnumerable<SyntaxNode> AncestorsAndSelf()
    {
        for (SyntaxNode? node = this; node is not null; node = node._parent)
        {
            yield return node;
        }
    }

    /// <summary>The nearest of the node and the nodes above it that is of the type and fits the condition.</summary>
    public T? FirstAncestorOrSelf<T>(Func<T, bool>? predicate = null)
        where T : SyntaxNode
    {
        for (SyntaxNode? node = this; node is not null; node = node._parent)
        {
            if (node is T found && (predicate is null || predicate(found)))
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>All nodes below the node, in the order of the text; a node comes before the nodes below it.</summary>
    /// <param name="descendIntoChildren">Whether to go below a node; null goes everywhere.</param>
    public IEnumerable<SyntaxNode> DescendantNodes(Func<SyntaxNode, bool>? descendIntoChildren = null)
    {
        foreach (SyntaxNodeOrToken item in Descendants(descendIntoChildren, tokens: false))
        {
            yield return item.AsNode()!;
        }
    }

    /// <summary>The node and all nodes below it, in the order of the text.</summary>
    /// <param name="descendIntoChildren">Whether to go below a node; null goes everywhere.</param>
    public IEnumerable<SyntaxNode> DescendantNodesAndSelf(Func<SyntaxNode, bool>? descendIntoChildren = null) =>
        DescendantNodes(descendIntoChildren).Prepend(this);

    /// <summary>All nodes and tokens below the node, in the order of the text.</summary>
    /// <param name="descendIntoChildren">Whether to go below a node; null goes everywhere.</param>
    public IEnumerable<SyntaxNodeOrToken> DescendantNodesAndTokens(Func<SyntaxNode, bool>? descendIntoChildren = null) =>
        Descendants(descendIntoChildren, tokens: true);

    /// <summary>All tokens below the node, in the order of the text.</summary>
    /// <param name="descendIntoChildren">Whether to go below a node; null goes everywhere.</param>
    public IEnumerable<SyntaxToken> DescendantTokens(Func<SyntaxNode, bool>? descendIntoChildren = null)
    {
        foreach (SyntaxNodeOrToken item in Descendants(descendIntoChildren, tokens: true))
        {
            if (item.IsToken)
            {
                yield return item.AsToken();
            }
        }
    }

    private IEnumerable<SyntaxNodeOrToken> Descendants(Func<SyntaxNode, bool>? descendIntoChildren, bool tokens)
    {
        if (descendIntoChildren is not null && !descendIntoChildren(this))
        {
            yield break;
        }

        var stack = new Stack<ChildNodeOrTokenList.Enumerator>();
        stack.Push(ChildNodesAndTokens().GetEnumerator());
        while (stack.TryPop(out ChildNodeOrTokenList.Enumerator children))
        {
            if (!children.MoveNext())
            {
                continue;
            }

            SyntaxNodeOrToken child = children.Current;
            stack.Push(children);
            if (child.AsNode() is { } node)
            {
                yield return child;
                if (descendIntoChildren is null || descendIntoChildren(node))
                {
                    stack.Push(node.ChildNodesAndTokens().GetEnumerator());
                }
            }
            else if (tokens)
            {
                yield return child;
            }
        }
    }

    /// <summary>Writes the node's text with its leading and trailing trivia.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    public void WriteTo(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Write(_tree.Text.AsSpan(FullSpan));
    }

    // ---- What the kernel sees: the children of the lists count one by one ----

    /// <inheritdoc/>
    protected sealed override int SlotCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < DeclaredSlotCount; i++)
            {
                count += Math.Max(1, GetDeclaredSlot(i).Count);
            }

            return count;
        }
    }

    /// <inheritdoc/>
    protected sealed override LanguageNodeOrToken GetSlot(int index)
    {
        for (int i = 0; i < DeclaredSlotCount; i++)
        {
            Slot slot = GetDeclaredSlot(i);
            int count = slot.Count;
            if (index < Math.Max(1, count))
            {
                return count == 0 || index < 0 ? default
                    : slot.GetChild(index, out int handle) is { } node ? node
                    : _tree.ToKernelToken(this, handle);
            }

            index -= Math.Max(1, count);
        }

        return default;
    }

    // ---- Called by the generated constructors and properties ----

    /// <summary>Makes this node the parent of a child node.</summary>
    [return: NotNullIfNotNull(nameof(child))]
    private protected T Adopt<T>(T child)
        where T : SyntaxNode?
    {
        if (child is not null)
        {
            Debug.Assert(child._parent is null, $"{child._kind} is adopted twice.");
            child._parent = this;
            _flags |= child._flags;
        }

        return child;
    }

    /// <summary>Takes the node out of a node that will not be part of the tree. Only the parser may do that.</summary>
    internal void Detach() => _parent = null;

    private protected T[] AdoptList<T>(T[] children)
        where T : SyntaxNode
    {
        foreach (T child in children)
        {
            Adopt(child);
        }

        return children;
    }

    /// <summary>Makes this node the parent of a token.</summary>
    private protected int AdoptToken(int handle)
    {
        if (handle > 0)
        {
            _flags |= NodeFlags.ContainsPresent;
        }
        else if (handle < 0)
        {
            _flags |= NodeFlags.ContainsMissing;
            _tree.SetMissingParent(handle, this);
        }

        return handle;
    }

    private protected int[] AdoptTokens(int[] handles)
    {
        foreach (int handle in handles)
        {
            AdoptToken(handle);
        }

        return handles;
    }

    private protected TokenRange AdoptRange(TokenRange tokens)
    {
        if (tokens.First != TokenHandle.None)
        {
            _flags |= NodeFlags.ContainsPresent;
        }

        return tokens;
    }

    private protected SyntaxToken Token(int handle) => new(this, handle);

    private protected SyntaxToken? OptionalToken(int handle) => handle == TokenHandle.None ? null : new SyntaxToken(this, handle);

    /// <summary>In debug builds: the token is of one of the kinds that its slot declares.</summary>
    [Conditional("DEBUG")]
    private protected void CheckToken(int handle, bool optional, params ReadOnlySpan<SyntaxKind> kinds) =>
        Debug.Assert(
            handle == TokenHandle.None ? optional : kinds.Contains(_tree.GetKind(handle)),
            $"{_kind} has a {(handle == TokenHandle.None ? SyntaxKind.None : _tree.GetKind(handle))} where it declares {string.Join(" or ", kinds.ToArray())}.");
}
