using System.Globalization;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// What holds for every tree, whatever the text (syntax-tree.md §1): it has every character of the text, each token
/// belongs to one node and comes in the order of the text, and parents, spans and flags fit together.
/// </summary>
internal static class TreeValidator
{
    private struct OpenNode
    {
        public SyntaxNode Node;
        public ChildNodeOrTokenList.Enumerator Children;
        public SyntaxToken Last;
        public bool HasToken;
        public bool HasMissing;
        public bool HasPresent;
    }

    /// <summary>Says what is wrong with the tree; null if nothing is.</summary>
    public static string? Check(SyntaxTree tree, string text)
    {
        if (tree.Root is null || tree.Root.Parent is not null)
        {
            return "The root has a parent, or there is none.";
        }

        if (tree.Root.FullSpan != tree.Span)
        {
            return Say($"The root covers {tree.Root.FullSpan}, not {tree.Span}.");
        }

        using IEnumerator<SyntaxToken> tokens = tree.GetTokens().GetEnumerator();
        bool hasErrors = tree.HasErrors;
        int position = tree.Span.Start;
        int missing = 0;
        var open = new Stack<OpenNode>();
        open.Push(new OpenNode { Node = tree.Root, Children = tree.Root.ChildNodesAndTokens().GetEnumerator() });
        while (open.TryPop(out OpenNode current))
        {
            if (current.Children.MoveNext())
            {
                SyntaxNodeOrToken child = current.Children.Current;
                if (child.AsNode() is { } node)
                {
                    if (!ReferenceEquals(node.Parent, current.Node) || !ReferenceEquals(node.SyntaxTree, tree))
                    {
                        return Say($"{node.Kind} does not know that it is below {current.Node.Kind}.");
                    }

                    open.Push(current);
                    open.Push(new OpenNode { Node = node, Children = node.ChildNodesAndTokens().GetEnumerator() });
                    continue;
                }

                SyntaxToken token = child.AsToken();
                if (token.IsMissing)
                {
                    if (!hasErrors)
                    {
                        return Say($"{current.Node.Kind} misses a {token.Kind}, but PostgreSQL accepts the text.");
                    }

                    // The tree has a table of them, in their order, and nothing in it that no node has.
                    if (token.Handle != TokenHandle.FromMissing(missing++))
                    {
                        return Say($"The missing {token.Kind} of {current.Node.Kind} at {token.Span} is not the next one.");
                    }

                    if (token.FullSpan.Length != 0 || token.Span.Start != position)
                    {
                        return Say($"The missing {token.Kind} of {current.Node.Kind} is at {token.Span}, not at {position}.");
                    }
                }
                else
                {
                    if (!tokens.MoveNext() || tokens.Current != token)
                    {
                        return Say($"The {token.Kind} at {token.Span} of {current.Node.Kind} is not the next token of the text.");
                    }

                    if (CheckToken(tree, token, text, hasErrors, ref position) is { } problem)
                    {
                        return problem;
                    }
                }

                if (!current.HasToken && current.Node.GetFirstToken() != token)
                {
                    return Say($"The first token of {current.Node.Kind} is not the {token.Kind} at {token.Span}.");
                }

                current.HasToken = true;
                current.HasMissing |= token.IsMissing;
                current.HasPresent |= !token.IsMissing;
                current.Last = token;
                open.Push(current);
                continue;
            }

            if (!current.HasToken || current.Node.GetLastToken() != current.Last)
            {
                return Say($"The last token of {current.Node.Kind} is not the {current.Last.Kind} at {current.Last.Span}.");
            }

            if (current.Node.ContainsMissing != current.HasMissing || current.Node.IsMissing == current.HasPresent)
            {
                return Say($"{current.Node.Kind} at {current.Node.Span} does not know what of it is missing.");
            }

            if (open.TryPop(out OpenNode parent))
            {
                if (!parent.HasToken && parent.Node.GetFirstToken() != current.Node.GetFirstToken())
                {
                    return Say($"The first token of {parent.Node.Kind} is not that of its first child {current.Node.Kind}.");
                }

                parent.HasToken = true;
                parent.HasMissing |= current.HasMissing;
                parent.HasPresent |= current.HasPresent;
                parent.Last = current.Last;
                open.Push(parent);
            }
        }

        return tokens.MoveNext() ? Say($"No node has the {tokens.Current.LexicalKind} at {tokens.Current.Span}.")
            : position != tree.Span.End ? Say($"The tokens end at {position}, not at {tree.Span.End}.")
            : missing != tree.MissingCount ? Say($"There are {tree.MissingCount} missing tokens, and the nodes have {missing}.")
            : null;
    }

    private static string? CheckToken(SyntaxTree tree, SyntaxToken token, string text, bool hasErrors, ref int position)
    {
        if (token.FullSpan.Start != position)
        {
            return Say($"The {token.Kind} at {token.Span} begins at {token.FullSpan.Start} with its trivia, not at {position}.");
        }

        foreach (SyntaxTrivia trivia in token.LeadingTrivia)
        {
            if (CheckTrivia(trivia, text, hasErrors, ref position) is { } problem)
            {
                return problem;
            }
        }

        if (token.Span.Start != position)
        {
            return Say($"The leading trivia of the {token.Kind} at {token.Span} ends at {position}.");
        }

        position = token.Span.End;
        // The trivia of a U& token goes on through its UESCAPE clause, whatever line breaks are before that.
        int clauses = token.TrailingTrivia.Count(static trivia => trivia.Kind == SyntaxKind.UescapeClauseTrivia);
        bool isLineOver = false;
        foreach (SyntaxTrivia trivia in token.TrailingTrivia)
        {
            if (trivia.Kind == SyntaxKind.UescapeClauseTrivia)
            {
                clauses--;
                isLineOver = false;
            }

            if (isLineOver && clauses == 0)
            {
                return Say($"The trailing trivia of the {token.Kind} at {token.Span} goes on behind its line.");
            }

            isLineOver = trivia.Kind == SyntaxKind.EndOfLineTrivia;
            if (CheckTrivia(trivia, text, hasErrors, ref position) is { } problem)
            {
                return problem;
            }
        }

        return token.FullSpan.End != position ? Say($"The trailing trivia of the {token.Kind} at {token.Span} ends at {position}.")
            : token.Kind == SyntaxKind.EndOfFileToken != (token == tree.Root.GetLastToken()) ? "The end of the text is not the last token."
            : null;
    }

    private static string? CheckTrivia(SyntaxTrivia trivia, string text, bool hasErrors, ref int position)
    {
        int end = trivia.Token.SyntaxTree!.Span.End;
        if (trivia.Span.Start != position || trivia.Span.Length == 0)
        {
            return Say($"The {trivia.Kind} at {trivia.Span} should begin at {position}.");
        }

        position = trivia.Span.End;
        ReadOnlySpan<char> piece = text.AsSpan(trivia.Span.Start, trivia.Span.Length);
        bool fits = trivia.Kind switch
        {
            SyntaxKind.WhitespaceTrivia => !piece.ContainsAnyExcept(" \t\f\v"),
            SyntaxKind.EndOfLineTrivia => piece is "\n" or "\r" or "\r\n",
            SyntaxKind.SingleLineCommentTrivia => piece.StartsWith("--") && !piece.ContainsAny('\r', '\n'),
            SyntaxKind.MultiLineCommentTrivia => piece.StartsWith("/*") && (hasErrors || piece.EndsWith("*/")),
            SyntaxKind.UescapeClauseTrivia => piece.StartsWith("uescape", StringComparison.OrdinalIgnoreCase),
            SyntaxKind.SkippedTokensTrivia => hasErrors,
            SyntaxKind.NulTailTrivia => piece[0] == '\0' && position == end,
            _ => false,
        };
        return fits ? null : Say($"The text at {trivia.Span} is no {trivia.Kind}.");
    }

    private static string Say(FormattableString message) => message.ToString(CultureInfo.InvariantCulture);
}
