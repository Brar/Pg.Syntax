using System.Text.RegularExpressions;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// The generated kinds and keyword facts against the vendored kwlist.h, parsed here independently of the generator
/// (syntax-tree.md §2.3).
/// </summary>
public partial class KeywordFactsTests
{
    private static readonly (string Text, string Category, bool IsBareLabel)[] s_keywords =
    [
        .. KeywordLine().Matches(File.ReadAllText(RepositoryRoot.Combine("vendor", "postgresql", "kwlist.h")))
            .Select(static match => (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value == "BARE_LABEL")),
    ];

    [Fact]
    public void Kwlist_has_499_keywords()
    {
        Assert.Equal(499, s_keywords.Length);
        Assert.Equal(499, SyntaxFacts.KeywordCount);
    }

    [Fact]
    public void Every_keyword_has_a_kind_with_its_text_category_and_label_flag()
    {
        foreach ((string text, string category, bool isBareLabel) in s_keywords)
        {
            string name = string.Concat(text.Split('_').Select(static part => char.ToUpperInvariant(part[0]) + part[1..])) + "Keyword";

            Assert.True(Enum.TryParse(name, out SyntaxKind kind), $"SyntaxKind.{name} is missing for '{text}'.");
            Assert.InRange((int)kind, 1000, 2999);
            Assert.True(SyntaxFacts.IsKeyword(kind));
            Assert.Equal(text, SyntaxFacts.GetKeywordText(kind));
            Assert.Equal(isBareLabel, SyntaxFacts.IsBareLabelKeyword(kind));
            Assert.Equal(
                category switch
                {
                    "UNRESERVED_KEYWORD" => KeywordCategory.Unreserved,
                    "COL_NAME_KEYWORD" => KeywordCategory.ColumnName,
                    "TYPE_FUNC_NAME_KEYWORD" => KeywordCategory.TypeFunctionName,
                    "RESERVED_KEYWORD" => KeywordCategory.Reserved,
                    _ => KeywordCategory.None,
                },
                SyntaxFacts.GetKeywordCategory(kind));
            Assert.Equal(name, SyntaxFacts.GetKindName(kind));
            Assert.Equal(name, SyntaxLanguageFacts.Instance.GetKindName((ushort)kind));
        }
    }

    [Fact]
    public void Only_keywords_are_keywords()
    {
        int keywords = 0;
        foreach (SyntaxKind kind in Enum.GetValues<SyntaxKind>())
        {
            bool isKeyword = kind.ToString().EndsWith("Keyword", StringComparison.Ordinal);
            keywords += isKeyword ? 1 : 0;

            Assert.Equal(isKeyword, SyntaxFacts.IsKeyword(kind));
            Assert.Equal(isKeyword, SyntaxFacts.GetKeywordCategory(kind) != KeywordCategory.None);
            Assert.Equal(kind.ToString(), SyntaxFacts.GetKindName(kind));
        }

        Assert.Equal(499, keywords);
        Assert.Null(SyntaxFacts.GetKeywordText(SyntaxKind.IdentifierToken));
        Assert.False(SyntaxFacts.IsBareLabelKeyword(SyntaxKind.None));
        Assert.Equal("", SyntaxFacts.GetKindName((SyntaxKind)999));
    }

    [Fact]
    public void Kinds_have_the_numbers_of_the_manifest()
    {
        // Spot checks: the numbers are permanent once released (SyntaxKinds.manifest).
        Assert.Equal(0, (int)SyntaxKind.None);
        Assert.Equal(1, (int)SyntaxKind.EndOfFileToken);
        Assert.Equal(2, (int)SyntaxKind.IdentifierToken);
        Assert.Equal(20, (int)SyntaxKind.ColonColonToken);
        Assert.Equal(56, (int)SyntaxKind.EqualsToken);
        Assert.Equal(500, (int)SyntaxKind.WhitespaceTrivia);
        Assert.Equal(1000, (int)SyntaxKind.AbortKeyword);
        Assert.Equal("sql", SyntaxLanguageFacts.Instance.LanguageName);

        SyntaxKind[] kinds = Enum.GetValues<SyntaxKind>();
        Assert.Equal(kinds.Length, kinds.Distinct().Count());
    }

    [GeneratedRegex("""^PG_KEYWORD\("([a-z0-9_]+)",\s*\w+,\s*(\w+),\s*(\w+)\)""", RegexOptions.Multiline)]
    private static partial Regex KeywordLine();
}
