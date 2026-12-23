using Pg.Syntax.Lexing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Parsing;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>The tree of every text of the corpus, also of those that PostgreSQL rejects.</summary>
public class SyntaxTreeCorpusTests
{
    /// <summary>
    /// The gate parses every record once and checks the tree with <see cref="TreeValidator"/>, and its shape against
    /// bison's parse with <see cref="TreeShape"/>. This reads what it found.
    /// </summary>
    [Fact]
    public void Every_tree_is_complete_and_consistent()
    {
        int trees = 0;
        var problems = new List<string>();
        foreach ((string path, SpikeFile file) in SpikeRun.Files)
        {
            for (int i = 0; i < file.Judgements.Length; i++)
            {
                trees++;
                if (file.Judgements[i].TreeProblem is { } problem)
                {
                    string text = file.Texts[i];
                    problems.Add($"{path} {file.File.Records[i].Id}: {problem}\n    {(text.Length > 300 ? text[..300] : text)}");
                }
            }
        }

        Directory.CreateDirectory(RepositoryRoot.Combine("artifacts", "parser-spike"));
        File.WriteAllLines(RepositoryRoot.Combine("artifacts", "parser-spike", "_trees.txt"), problems);
        Assert.True(problems.Count == 0, $"{problems.Count} trees have a problem (artifacts/parser-spike/_trees.txt):\n{string.Join("\n", problems.Take(20))}");
        Assert.True(trees > 180_000);
    }

    [Fact]
    public void Every_kind_of_node_is_compared_with_the_grammar() => Assert.Empty(TreeShape.UnlistedKinds);

    [Fact]
    public void Every_kind_of_node_occurs_in_a_text_that_PostgreSQL_accepts()
    {
        _ = SpikeRun.Files;
        Assert.Empty(TreeShape.NodeKinds.Select(static node => node.Kind).Except(SpikeRun.KindsOfAcceptedTexts).Except(s_unused));
    }

    private static readonly SyntaxKind[] s_unused =
    [
        // For junk at the start of a statement. The parser makes it when it can go on after an error.
        SyntaxKind.BadStatement,

        // PostgreSQL parses the UNIQUE predicate and refuses it.
        SyntaxKind.UniquePredicateExpression, SyntaxKind.NullsDistinctClause,

        // Only in the examples (tree-examples.txt) and in the random walks: COLLATE in the column definitions of a function.
        SyntaxKind.CollateClause,
    ];

    /// <summary>The comparison of shapes is not vacuous: with bison's parse of a text of the same tokens it fails.</summary>
    [Theory]
    [InlineData("SELECT 1 + 2 * 3", "SELECT 1 * 2 + 3")]
    [InlineData("SELECT a = b OR c AND d", "SELECT a = b AND c OR d")]
    [InlineData("SELECT 1 UNION SELECT 2 INTERSECT SELECT 3", "SELECT 1 INTERSECT SELECT 2 UNION SELECT 3")]
    [InlineData("SELECT FROM a CROSS JOIN b JOIN c ON true", "SELECT FROM a JOIN b CROSS JOIN c ON true")]
    [InlineData("SELECT a.b", "SELECT a b;")]
    public void Another_parse_of_the_same_tokens_has_another_shape(string text, string other)
    {
        var bison = new BisonModel();
        bison.Run(LexedText.Lex(other), SqlParseMode.Default, static _ => false);
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.NotNull(new TreeShape().Check(tree, bison.Reductions, isAccepted: true));

        bison.Run(LexedText.Lex(text), SqlParseMode.Default, static _ => false);
        Assert.Null(new TreeShape().Check(tree, bison.Reductions, isAccepted: true));
    }
}
