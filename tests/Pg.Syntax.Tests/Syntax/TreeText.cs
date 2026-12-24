using System.Text;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// Trees in one line: a node in brackets with its kind, tokens by their text, <c>~X</c> for what is missing and
/// <c>{x}</c> for a token that was skipped. A node with only one child is left out.
/// </summary>
internal static class TreeText
{
    /// <summary>All statements of a tree, separated by <c>||</c>, and what was skipped behind the last one.</summary>
    public static string Statements(SyntaxTree tree)
    {
        var output = new StringBuilder();
        foreach (RawStatementSyntax raw in ((StatementListSyntax)tree.Root).Statements)
        {
            output.Append(output.Length == 0 ? "" : " ||");
            Append(output, raw);
        }

        AppendSkipped(output, tree.Root.GetLastToken());
        return output.ToString().Trim();
    }

    /// <summary>A node and everything below it, with the tokens that were skipped in there and before it, or without.</summary>
    public static string Of(SyntaxNode node, bool withSkipped = true)
    {
        var output = new StringBuilder();
        Append(output, node, withSkipped);
        return output.ToString().Trim();
    }

    private static void Append(StringBuilder output, SyntaxNode root, bool withSkipped = true)
    {
        // Not by recursion: some trees are deep.
        var open = new Stack<(ChildNodeOrTokenList.Enumerator Children, bool HasBracket)>();
        Open(root);
        while (open.TryPop(out (ChildNodeOrTokenList.Enumerator Children, bool HasBracket) current))
        {
            if (!current.Children.MoveNext())
            {
                output.Append(current.HasBracket ? " ]" : "");
                continue;
            }

            SyntaxNodeOrToken child = current.Children.Current;
            open.Push(current);
            if (child.AsNode() is { } node)
            {
                Open(node);
                continue;
            }

            SyntaxToken token = child.AsToken();
            if (token.IsMissing)
            {
                output.Append(" ~").Append(token.Kind);
            }
            else
            {
                if (withSkipped)
                {
                    AppendSkipped(output, token);
                }

                output.Append(' ').Append(token.Text);
            }
        }

        void Open(SyntaxNode node)
        {
            string kind = node.Kind.ToString();
            if (kind.StartsWith("Missing", StringComparison.Ordinal))
            {
                output.Append(" ~").Append(kind.AsSpan(7));
                return;
            }

            bool hasBracket = node is not (RawStatementSyntax or SelectStatementSyntax) && node.ChildNodesAndTokens().Skip(1).Any();
            if (hasBracket)
            {
                output.Append(' ').Append(kind).Append('[');
            }

            open.Push((node.ChildNodesAndTokens().GetEnumerator(), hasBracket));
        }
    }

    private static void AppendSkipped(StringBuilder output, SyntaxToken token)
    {
        foreach (SyntaxTrivia trivia in token.LeadingTrivia)
        {
            if (trivia.Kind == SyntaxKind.SkippedTokensTrivia)
            {
                output.Append(" {").Append(trivia).Append('}');
            }
        }
    }
}
