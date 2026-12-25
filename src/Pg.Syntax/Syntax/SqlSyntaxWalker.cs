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
/// <see cref="ParseOptions.LargeStackSize"/>. If that forbids a thread, or if none can be started, as in a browser, a walk that needs
/// one throws an <see cref="InsufficientExecutionStackException"/>. That takes a very deep tree: a chain of some thousand operators
/// is one, although its text parses without any problem. <see cref="SyntaxNode.DescendantNodes"/> and
/// <see cref="SyntaxNode.Traverse"/> need neither the stack nor a thread.
/// </remarks>
public abstract class SqlSyntaxWalker : SqlSyntaxVisitor
{
    /// <inheritdoc/>
    /// <exception cref="InsufficientExecutionStackException">
    /// The tree is too deep for the stack, and no other thread may or can be started.
    /// </exception>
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
                RuntimeHelpers.EnsureSufficientExecutionStack();        // or a thread would start a thread, and so on
                node.Accept(this);
            },
            node.SyntaxTree.Options.LargeStackSize);
        if (!hasRun)
        {
            throw new InsufficientExecutionStackException(
                "The tree is too deep to be walked on this thread, and no thread with a larger stack can be started (ParseOptions.LargeStackSize). "
                + "SyntaxNode.DescendantNodes and SyntaxNode.Traverse do not need one.");
        }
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
