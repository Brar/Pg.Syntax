using System.Runtime.CompilerServices;
using Pg.Syntax.Infrastructure;

namespace Pg.Syntax;

/// <summary>
/// Visits a node and everything below it, in the order of the text. Override the method for a type of node and call
/// the base method to go on below it.
/// </summary>
/// <remarks>
/// A walk calls itself once per level of the tree. Where the stack runs low it goes on on a thread with a large stack,
/// so the methods can run on another thread than the caller's; the calls still come one after the other. Its size is
/// <see cref="ParseOptions.LargeStackSize"/>. <see cref="SyntaxNode.DescendantNodes"/> and <see cref="SyntaxNode.Traverse"/>
/// need neither the stack nor a thread.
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
    private void VisitOnLargeStack(SyntaxNode node)
    {
        bool hasRun = LargeStack.TryRun(
            () =>
            {
                if (RuntimeHelpers.TryEnsureSufficientExecutionStack())
                {
                    node.Accept(this);
                }
                else
                {
                    VisitTooDeep(node);     // the size is so small that another thread would not help either
                }
            },
            node.SyntaxTree.Options.LargeStackSize);
        if (!hasRun)
        {
            VisitTooDeep(node);
        }
    }

    /// <summary>
    /// Is called in place of a visit where the tree is too deep for the stack and no thread can be started: in a browser, or if
    /// <see cref="ParseOptions.LargeStackSize"/> forbids it. Does nothing unless it is overridden, so the node and all below it are
    /// left out of the walk.
    /// </summary>
    protected virtual void VisitTooDeep(SyntaxNode node)
    {
    }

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
