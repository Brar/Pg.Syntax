using Pg.Syntax.Text;

namespace Pg.Syntax.Syntax;

/// <summary>
/// A node of any language's syntax tree. The base holds no storage: each language implements the navigation over
/// its own tree and usually seals these members with its own types.
/// </summary>
/// <remarks>
/// M0 skeleton (pl-plugins.md §5). No algorithm here recurses over the tree (plan: stability). The API is not
/// frozen before the M2 review.
/// </remarks>
public abstract class LanguageSyntaxNode
{
    /// <summary>Initializes the node. The base holds no storage.</summary>
    protected LanguageSyntaxNode()
    {
    }

    /// <summary>The tree the node belongs to.</summary>
    public abstract LanguageSyntaxTree SyntaxTree { get; }

    /// <summary>The parent node; null for the root.</summary>
    public abstract LanguageSyntaxNode? Parent { get; }

    /// <summary>The node's kind as a number of its language.</summary>
    public abstract ushort RawKind { get; }

    /// <summary>The name of the node's kind.</summary>
    public string KindName => SyntaxTree.Facts.GetKindName(RawKind);

    /// <summary>The node's span, without the trivia around it.</summary>
    public abstract TextSpan Span { get; }

    /// <summary>The node's span, including its leading and trailing trivia.</summary>
    public abstract TextSpan FullSpan { get; }

    /// <summary>The number of child slots, including absent optional ones. Emitted by the generator.</summary>
    protected internal abstract int SlotCount { get; }

    /// <summary>The child in a slot; no value when the slot is absent or out of range. Emitted by the generator.</summary>
    protected internal abstract LanguageNodeOrToken GetSlot(int index);

    /// <summary>The child nodes and tokens that are present, in source order.</summary>
    public ChildSyntaxList ChildNodesAndTokens() => new(this);

    /// <summary>The ancestors of the node, nearest first.</summary>
    public IEnumerable<LanguageSyntaxNode> Ancestors()
    {
        for (LanguageSyntaxNode? node = Parent; node is not null; node = node.Parent)
        {
            yield return node;
        }
    }

    /// <summary>All nodes and tokens below the node, in source order. It walks with an explicit stack.</summary>
    public IEnumerable<LanguageNodeOrToken> DescendantNodesAndTokens()
    {
        var stack = new Stack<ChildSyntaxList.Enumerator>();
        stack.Push(ChildNodesAndTokens().GetEnumerator());
        while (stack.TryPop(out ChildSyntaxList.Enumerator children))
        {
            if (!children.MoveNext())
            {
                continue;
            }

            LanguageNodeOrToken child = children.Current;
            stack.Push(children);
            yield return child;
            if (child.TryGetValue(out LanguageSyntaxNode? node))
            {
                stack.Push(node.ChildNodesAndTokens().GetEnumerator());
            }
        }
    }

    /// <summary>The node's text, including its leading and trailing trivia.</summary>
    public string ToFullString() => SyntaxTree.Text.AsSpan(FullSpan).ToString();

    /// <summary>The node's text, without the trivia around it.</summary>
    public override string ToString() => SyntaxTree.Text.AsSpan(Span).ToString();
}
