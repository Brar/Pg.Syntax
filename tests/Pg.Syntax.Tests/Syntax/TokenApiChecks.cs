using System.Globalization;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>What the members of tokens, trivia and lists have to agree on, whatever the text (syntax-tree.md §1.4, §1.5, §1.7).</summary>
internal static class TokenApiChecks
{
    /// <summary>Says what is wrong; null if nothing is.</summary>
    public static string? Check(SyntaxTree tree)
    {
        // The order of the nodes is the order of the text, with the missing tokens and without them.
        var all = new List<SyntaxToken>(tree.Root.DescendantTokens());
        List<SyntaxToken> present = [.. all.Where(static token => !token.IsMissing)];
        if (CheckOrder(tree, all, includeMissing: true) is { } problem || (problem = CheckOrder(tree, present, includeMissing: false)) is not null)
        {
            return problem;
        }

        foreach (SyntaxToken token in all)
        {
            if (CheckValue(token) is { } wrong)
            {
                return wrong;
            }

            foreach (SyntaxTriviaList list in new[] { token.LeadingTrivia, token.TrailingTrivia })
            {
                SyntaxTrivia[] items = [.. list.Where(static _ => true)];
                if (list.Count != items.Length || !Enumerable.Range(0, items.Length).All(i => list[i] == items[i]) || (items.Length > 0) != list.Any())
                {
                    return Say($"The trivia list at {list.FullSpan} counts {list.Count} items and enumerates {items.Length}.");
                }

                for (int i = 0; i < items.Length; i++)
                {
                    bool isTrailing = items[i].Span.Start >= token.Span.End && token.TrailingTrivia.Any();
                    if (CheckStructure(tree, token, items[i], isTrailing, all, present) is { } bad)
                    {
                        return bad;
                    }
                }
            }
        }

        return null;
    }

    private static string? CheckOrder(SyntaxTree tree, List<SyntaxToken> expected, bool includeMissing)
    {
        if (!tree.GetTokens(includeMissing).SequenceEqual(expected))
        {
            return Say($"GetTokens({includeMissing}) is not in the order of the nodes.");
        }

        for (int i = 0; i < expected.Count; i++)
        {
            SyntaxToken token = expected[i];
            if (token.GetNextToken(includeMissing) != (i + 1 < expected.Count ? expected[i + 1] : default))
            {
                return Say($"Behind the {token.Kind} at {token.Span} comes the {token.GetNextToken(includeMissing).Kind} ({includeMissing}).");
            }

            if (token.GetPreviousToken(includeMissing) != (i > 0 ? expected[i - 1] : default))
            {
                return Say($"Before the {token.Kind} at {token.Span} comes the {token.GetPreviousToken(includeMissing).Kind} ({includeMissing}).");
            }
        }

        return null;
    }

    private static string? CheckValue(SyntaxToken token)
    {
        string value = token.ValueText;
        if (!token.ValueTextEquals(value) || token.ValueTextEquals(value + "x") || (value.Length > 0 && token.ValueTextEquals(value.AsSpan(0, value.Length - 1))) || (value != "\u0001" && token.ValueTextEquals("\u0001")))
        {
            return Say($"The {token.LexicalKind} '{token.Text}' does not agree with itself that its value is '{value}'.");
        }

        bool fits = token.Value switch
        {
            int number => (token.Kind == SyntaxKind.IntegerLiteralToken && number >= 0) || (token.Kind == SyntaxKind.ParameterToken && number >= 0),
            NumericText number => token.Kind == SyntaxKind.NumericLiteralToken && number.Text == token.Text,
            string text => token.Kind == SyntaxKind.StringLiteralToken && text == value,
            BitString bits => token.Kind is SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken && bits.Text == value,
            null => token.IsMissing || token.Kind is not (SyntaxKind.IntegerLiteralToken or SyntaxKind.StringLiteralToken or SyntaxKind.BitStringLiteralToken or SyntaxKind.HexStringLiteralToken),
        };
        return fits ? null : Say($"The {token.LexicalKind} '{token.Text}' has the value '{token.Value}'.");
    }

    private static string? CheckStructure(SyntaxTree tree, SyntaxToken owner, SyntaxTrivia trivia, bool isTrailing, List<SyntaxToken> all, List<SyntaxToken> present)
    {
        StructuredTriviaSyntax? structure = trivia.GetStructure();
        if (trivia.HasStructure != structure is not null || trivia.HasStructure != trivia.Kind is SyntaxKind.SkippedTokensTrivia or SyntaxKind.UescapeClauseTrivia)
        {
            return Say($"The {trivia.Kind} at {trivia.Span} has a structure, or it has none.");
        }

        if (structure is null)
        {
            return null;
        }

        if (!ReferenceEquals(structure, trivia.GetStructure()) || structure.ParentTrivia != trivia || structure.Parent is not null || structure.SyntaxTree != tree
            || structure.Kind != trivia.Kind || structure.Span != trivia.Span || structure.FullSpan != trivia.Span || structure.IsMissing || structure.ContainsMissing)
        {
            return Say($"The structure of the {trivia.Kind} at {trivia.Span} does not fit it: {structure.Kind} at {structure.Span}, {structure.FullSpan}.");
        }

        // Its tokens and their trivia are the whole text of it.
        int position = trivia.Span.Start;
        SyntaxToken[] tokens = [.. structure.DescendantTokens()];
        if (tokens.Length == 0 || structure.GetFirstToken() != tokens[0] || structure.GetLastToken() != tokens[^1])
        {
            return Say($"The structure at {trivia.Span} does not begin and end with its tokens.");
        }

        // Where it stands among the tokens of the tree: behind its owner, or before it and behind what is missing there.
        int ownerInAll = all.IndexOf(owner);
        int ownerInPresent = present.IndexOf(owner);
        SyntaxToken next = isTrailing ? At(present, ownerInPresent + 1) : owner;
        SyntaxToken nextOfAll = isTrailing ? At(all, ownerInAll + 1) : owner;
        SyntaxToken previous = isTrailing ? owner : At(present, ownerInPresent - 1);
        SyntaxToken previousOfAll = isTrailing ? owner : At(all, ownerInAll - 1);
        foreach (SyntaxToken token in tokens)
        {
            if (token.Parent != structure || token.IsMissing || token.LeadingTrivia.Any() || token.FullSpan.Start != position
                || token.Span.Start != position || CheckValue(token) is not null || token.NameCategory != NameCategory.None)
            {
                return Say($"The {token.Kind} at {token.Span} in the structure at {trivia.Span} is wrong.");
            }

            position = token.Span.End;
            foreach (SyntaxTrivia gap in token.TrailingTrivia)
            {
                if (gap.Span.Start != position || gap.HasStructure)
                {
                    return Say($"The gap at {gap.Span} in the structure at {trivia.Span} is wrong.");
                }

                position = gap.Span.End;
            }

            if (token.FullSpan.End != position)
            {
                return Say($"The {token.Kind} at {token.Span} in the structure at {trivia.Span} ends at {token.FullSpan.End} with its trivia, not at {position}.");
            }

            if (token.GetNextToken() != next || token.GetNextToken(includeMissing: true) != nextOfAll
                || token.GetPreviousToken() != previous || token.GetPreviousToken(includeMissing: true) != previousOfAll)
            {
                return Say($"The {token.Kind} at {token.Span} in the structure at {trivia.Span} does not know the tokens around it.");
            }
        }

        return position == trivia.Span.End ? null : Say($"The structure at {trivia.Span} ends at {position}.");

        static SyntaxToken At(List<SyntaxToken> tokens, int index) => index >= 0 && index < tokens.Count ? tokens[index] : default;
    }

    private static string Say(FormattableString message) => message.ToString(CultureInfo.InvariantCulture);
}
