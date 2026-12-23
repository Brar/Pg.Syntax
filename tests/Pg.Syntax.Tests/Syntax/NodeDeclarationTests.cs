using System.Text.RegularExpressions;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// Rules for the declarations of the nodes (syntax-tree.md §2.1) that the compiler and the generator do not check. The
/// tests read the source files, because the attributes and the comments are not in the assembly.
/// </summary>
public partial class NodeDeclarationTests
{
    /// <summary>A slot that holds one token: its node, its name, the kinds it can hold and its summary.</summary>
    private sealed record TokenSlot(string Node, string Name, string[] Kinds, string Summary)
    {
        public override string ToString() => $"{Node}.{Name}";
    }

    private static readonly string[] s_sources =
        [.. Directory.GetFiles(RepositoryRoot.Combine("src", "Pg.Syntax", "Syntax", "Nodes"), "*.cs").Order(StringComparer.Ordinal).Select(File.ReadAllText)];

    private static readonly TokenSlot[] s_slots = [.. s_sources.SelectMany(ReadSlots)];

    [Fact]
    public void Every_slot_of_a_token_is_read() =>
        Assert.Equal(s_sources.Sum(static source => source.Split("partial SyntaxToken ").Length - 1 + source.Split("partial SyntaxToken? ").Length - 1), s_slots.Length);

    /// <summary>
    /// <c>RowKeyword</c> is ROW wherever it stands: a slot that can also hold ROWS has a name that says so, or one for
    /// its role. <c>OperatorToken</c> is the only exception: it is the operator, whatever token that is.
    /// </summary>
    [Fact]
    public void A_slot_named_like_a_kind_of_token_holds_only_that_kind()
    {
        const int FirstKindOfNode = 3000;
        Assert.DoesNotContain(
            s_slots,
            static slot => slot.Name != nameof(SyntaxKind.OperatorToken)
                && Enum.TryParse(slot.Name, out SyntaxKind kind) && (int)kind < FirstKindOfNode
                && !(slot.Kinds is [string only] && only == slot.Name));
    }

    [Fact]
    public void The_kinds_of_a_slot_exist() =>
        Assert.DoesNotContain(s_slots, static slot => slot.Kinds.Any(static kind => !Enum.TryParse<SyntaxKind>(kind, out _)));

    /// <summary>Where a summary names keywords (<c>&lt;c>X&lt;/c></c>), they are those of the slot, spelled as in SQL.</summary>
    [Fact]
    public void Summaries_name_the_keywords_of_their_slot()
    {
        var wrong = new List<string>();
        foreach (TokenSlot slot in s_slots)
        {
            string[] expected = [.. slot.Kinds.Select(static kind => SyntaxFacts.GetKeywordText(Enum.Parse<SyntaxKind>(kind))?.ToUpperInvariant()).OfType<string>()];
            string[] named = [.. Code().Matches(slot.Summary).Select(static match => match.Groups[1].Value).Where(static text => Word().IsMatch(text))];

            // A slot with one keyword always names it. One with several can also say what they are for.
            if (named.Length == 0 ? slot.Kinds is [_] && expected.Length == 1 : !expected.Order(StringComparer.Ordinal).SequenceEqual(named.Order(StringComparer.Ordinal)))
            {
                wrong.Add($"{slot}: '{slot.Summary}' for {string.Join(", ", expected)}");
            }
        }

        Assert.Empty(wrong);
    }

    private static IEnumerable<TokenSlot> ReadSlots(string source)
    {
        string node = "";
        foreach (Match match in Declaration().Matches(source))
        {
            if (match.Groups["node"].Success)
            {
                node = match.Groups["node"].Value;
                continue;
            }

            string name = match.Groups["name"].Value;
            string attributes = match.Groups["attributes"].Value;
            string[] kinds = attributes.Contains("[TokenKinds(", StringComparison.Ordinal)
                ? [.. Quoted().Matches(attributes[attributes.IndexOf("[TokenKinds(", StringComparison.Ordinal)..attributes.IndexOf(")]", StringComparison.Ordinal)])
                    .Select(static kind => kind.Groups[1].Value)]
                : attributes.Contains("[NameSlot(", StringComparison.Ordinal) ? [nameof(SyntaxKind.IdentifierToken)]
                : [name];
            yield return new TokenSlot(node, name, kinds, match.Groups["summary"].Value);
        }
    }

    [GeneratedRegex(
        """
        public\ (?:sealed|closed)\ partial\ class\ (?<node>\w+)Syntax\b
        | ///\ <summary>(?<summary>(?:(?!</summary>)[\s\S])*)</summary>\s*
          (?<attributes>(?:\[\w+\([^\]]*\)\]\s*)*)
          public\ partial\ SyntaxToken\??\ (?<name>\w+)\ \{\ get;\ \}
        """,
        RegexOptions.IgnorePatternWhitespace | RegexOptions.ExplicitCapture)]
    private static partial Regex Declaration();

    [GeneratedRegex("<c>([^<]*)</c>")]
    private static partial Regex Code();

    [GeneratedRegex("^[A-Z_]+$")]
    private static partial Regex Word();

    [GeneratedRegex("\"(\\w+)\"")]
    private static partial Regex Quoted();
}
