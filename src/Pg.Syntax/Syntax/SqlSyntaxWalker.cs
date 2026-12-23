using System.Runtime.CompilerServices;
using Pg.Syntax.Infrastructure;

namespace Pg.Syntax.Syntax;

/// <summary>
/// Visits a node and everything below it, in the order of the text. Override the method for a type of node and call
/// the base method to go on below it.
/// </summary>
/// <remarks>
/// A walk calls itself once per level of the tree. Where the stack runs low it goes on on a thread with a large stack,
/// so the methods can run on another thread than the caller's; the calls still come one after the other.
/// <see cref="SyntaxNode.DescendantNodes"/> walks without that.
/// </remarks>
public abstract class SqlSyntaxWalker : SqlSyntaxVisitor
{
    /// <inheritdoc/>
    public override void Visit(SyntaxNode? node)
    {
        if (node is null)
        {
            return;
        }

        if (RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            node.Accept(this);
        }
        else
        {
            VisitOnLargeStack(node);
        }
    }

    /// <summary>
    /// A method of its own, because the object that holds what a lambda captures is made where the captured variable
    /// begins: in <see cref="Visit"/> that would be one for every node.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void VisitOnLargeStack(SyntaxNode node) => LargeStack.Run(() => node.Accept(this));

    /// <summary>Visits the children of the node.</summary>
    public override void DefaultVisit(SyntaxNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        foreach (SyntaxNodeOrToken child in node.ChildNodesAndTokens())
        {
            if (child.AsNode() is { } childNode)
            {
                Visit(childNode);
            }
            else
            {
                VisitToken(child.AsToken());
            }
        }
    }

    /// <summary>Visits a token. Does nothing unless it is overridden.</summary>
    public virtual void VisitToken(SyntaxToken token)
    {
    }
}
