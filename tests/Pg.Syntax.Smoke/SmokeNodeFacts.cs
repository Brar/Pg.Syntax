namespace Pg.Syntax.Smoke;

/// <summary>
/// Helpers over the smoke tree that use the C# 15 features the design relies on: exhaustive switches over a closed
/// hierarchy, extension indexers, labeled loops and collection expression arguments.
/// </summary>
public static class SmokeNodeFacts
{
    /// <summary>The kind name of a node, from its type.</summary>
    /// <remarks>The switch has no default arm: the node hierarchy is closed, so the compiler checks that every node type is handled.</remarks>
    public static string GetKindName(SmokeNode node) => node switch
    {
        SmokeRootSyntax => "SmokeRoot",
        NumberExpressionSyntax => "NumberExpression",
        BinaryExpressionSyntax => "BinaryExpression",
        ParenthesizedExpressionSyntax => "ParenthesizedExpression",
        MissingSmokeExpressionSyntax => "MissingSmokeExpression",
    };

    extension(SmokeNode node)
    {
        /// <summary>The child in the given slot; no value when the slot is absent or out of range.</summary>
        public SmokeNodeOrToken this[int slot] => node.GetTypedSlot(slot);
    }

    /// <summary>The node and all its descendant nodes and tokens, in source order. Iterative: it never recurses over the tree.</summary>
    public static List<SmokeNodeOrToken> DescendantsAndSelf(SmokeNode root)
    {
        List<SmokeNodeOrToken> result = [with(capacity: 16), root];
        List<(SmokeNode Node, int Next)> stack = [with(capacity: 16), (root, 0)];
        descend:
        while (stack.Count > 0)
        {
            (SmokeNode node, int next) = stack[^1];
            for (int i = next; i < node.DeclaredSlotCount; i++)
            {
                SmokeNodeOrToken child = node[i];
                if (child is null)
                {
                    continue;
                }

                result.Add(child);
                if (child is SmokeNode childNode)
                {
                    stack[^1] = (node, i + 1);
                    stack.Add((childNode, 0));
                    continue descend;
                }
            }

            stack.RemoveAt(stack.Count - 1);
        }

        return result;
    }

    /// <summary>Counts the tokens below a node, stopping at <paramref name="limit"/>.</summary>
    public static int CountTokens(SmokeNode root, int limit)
    {
        int count = 0;
        List<SmokeNode> pending = [with(capacity: 8), root];
        scan:
        while (pending.Count > 0)
        {
            SmokeNode node = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            for (int i = 0; i < node.DeclaredSlotCount; i++)
            {
                switch (node[i])
                {
                    case SmokeToken:
                        if (++count >= limit)
                        {
                            break scan;
                        }

                        break;
                    case SmokeNode child:
                        pending.Add(child);
                        break;
                    case null:
                        break;
                }
            }
        }

        return count;
    }
}
