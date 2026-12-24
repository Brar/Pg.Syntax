using System.Diagnostics;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// Test vectors of syntax-tree.md (its appendix) that are about the tree and its API. What PostgreSQL says about their inputs is
/// recorded in <c>vectors.pgo</c>.
/// </summary>
public class DocumentVectorTests
{
    [Fact]
    public void TV_025_a_clause_is_structured_trivia_of_its_literal()
    {
        const string Text = "SELECT U&'d!0061t!+000061' UESCAPE '!'";
        SyntaxTree tree = SyntaxTree.Parse(Text);

        Assert.False(tree.HasErrors);
        Assert.Equal(["SELECT", "U&'d!0061t!+000061'", ""], tree.GetTokens().Select(static token => token.Text));
        SyntaxToken literal = tree.GetTokens().ElementAt(1);
        Assert.Equal((SyntaxKind.StringLiteralToken, SyntaxKind.UnicodeStringLiteralToken, "data"), (literal.Kind, literal.LexicalKind, literal.ValueText));
        Assert.Equal([SyntaxKind.WhitespaceTrivia, SyntaxKind.UescapeClauseTrivia], literal.TrailingTrivia.Select(static trivia => trivia.Kind));
        var clause = (UescapeClauseTriviaSyntax)literal.TrailingTrivia[1].GetStructure()!;
        Assert.Equal(("UESCAPE", " ", "'!'"), (clause.UescapeKeyword.Text, clause.UescapeKeyword.TrailingTrivia.ToString(), clause.EscapeString!.Value.Text));
        Assert.Equal(Text, tree.Root.ToFullString());
        Assert.EndsWith("at or near \"U&'a' UESCAPE '!'\"", SyntaxTree.Parse("SELECT FROM U&'a' UESCAPE '!'").FirstError!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TV_035_a_deep_text_gives_the_same_tree_on_every_stack()
    {
        string text = "SELECT " + new string('(', 5000) + "1" + new string(')', 5000);
        SyntaxTree? small = null;
        SyntaxTree? large = null;
        Run(1 << 20, () => small = SyntaxTree.Parse(text));
        Run(256 << 20, () => large = SyntaxTree.Parse(text));

        Assert.Empty(small!.Diagnostics);
        Assert.True(small.Root.IsEquivalentTo(large!.Root, EquivalenceMode.Exact));
        Assert.Null(TreeValidator.Check(small, text));
        Assert.True(small.Root.Traverse().Count(static step => step.Step == TraversalStep.Enter) > 5000);

        static void Run(int stack, Action work)
        {
            var thread = new Thread(() => work(), stack);
            thread.Start();
            thread.Join();
        }
    }

    [Fact]
    public void TV_045_and_TV_046_the_other_modes_have_roots_of_their_own()
    {
        Assert.IsType<TypeNameRootSyntax>(SyntaxTree.Parse("int[]", SqlParseMode.TypeName).Root);
        SyntaxTree faulty = SyntaxTree.Parse("int,", SqlParseMode.TypeName);
        Assert.Equal(("syntax error at or near \",\"", 4), (faulty.FirstError!.Message, faulty.FirstError.PostgresPosition.Position));
        Assert.Equal(",", Assert.IsType<SkippedTokensTriviaSyntax>(Assert.Single(faulty.Root.GetLastToken().LeadingTrivia).GetStructure()).Tokens[0].Text);

        SyntaxTree tree = SyntaxTree.Parse("a.b := 1", SqlParseMode.PlpgsqlAssignment2);
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(["a", ".", "b", ":=", "1", ""], Assert.IsType<PlpgsqlAssignmentRootSyntax>(tree.Root).DescendantTokens().Select(static token => token.Text));
    }

    [Fact]
    public void TV_049_each_skipped_token_is_a_piece_of_trivia()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT 1 2 3", new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError });
        SyntaxTriviaList trivia = tree.Root.GetLastToken().LeadingTrivia;

        Assert.Equal(["SkippedTokensTrivia 2", "WhitespaceTrivia  ", "SkippedTokensTrivia 3"], trivia.Select(static item => $"{item.Kind} {item}"));
        Assert.Equal(SyntaxKind.IntegerLiteralToken, ((SkippedTokensTriviaSyntax)trivia[0].GetStructure()!).Tokens[0].Kind);
        Assert.True(tree.Root.ContainsSkippedText);
        Assert.Equal(10, Assert.Single(tree.Diagnostics).PostgresPosition.Position);
    }

    [Fact]
    public void TV_054_many_threads_give_the_trees_of_one()
    {
        string[] texts = [.. CorpusInputs.Files.Where(static file => file.Key.StartsWith("capture", StringComparison.Ordinal)).OrderBy(static file => file.Key, StringComparer.Ordinal)
            .SelectMany(static file => file.Value.Texts).Where(static text => text.Length < 2000).Where(static (_, i) => i % 40 == 0)];
        Assert.InRange(texts.Length, 1000, 100_000);
        string[] alone = [.. texts.Select(Describe)];
        string[][] together = new string[32][];
        Thread[] threads = [.. Enumerable.Range(0, together.Length).Select(k => new Thread(() => together[k] = [.. texts.Select(Describe)]))];
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());

        Assert.All(together, trees => Assert.Equal(alone, trees));

        static string Describe(string text)
        {
            SyntaxTree tree = SyntaxTree.Parse(text);
            var hash = new HashCode();
            foreach (SyntaxNodeOrToken item in tree.Root.DescendantNodesAndTokens())
            {
                hash.Add((item.Kind, item.FullSpan, item.Span));
            }

            return $"{hash.ToHashCode()} {string.Join('|', tree.Diagnostics)}";
        }
    }

    [Fact]
    public void TV_068_a_long_gap_is_read_once()
    {
        string text = "SELECT " + string.Concat(Enumerable.Repeat("NOT ", 5000)) + "x -- " + new string('c', 10_000_000);
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.False(tree.HasErrors);
        var watch = Stopwatch.StartNew();
        SyntaxNode[] nodes = [.. tree.Root.DescendantNodes()];
        Assert.True(nodes.Length > 5000);
        Assert.All(nodes, node => Assert.Equal(text.Length, node.FullSpan.End));
        Assert.Equal("x", tree.Root.FindNode(new TextSpan(text.IndexOf('x', StringComparison.Ordinal), 1), getInnermostNodeForTie: true).ToString());

        SyntaxTriviaList breaks = SyntaxTree.Parse("SELECT 1" + new string('\n', 1_000_000)).Root.GetLastToken().LeadingTrivia;
        int count = 0;
        for (int i = 0; i < breaks.Count; i++)
        {
            count += breaks[i].Kind == SyntaxKind.EndOfLineTrivia ? 1 : 0;
        }

        Assert.Equal(999_999, count);

        // Read again for each node or index it would be 50 GB and 10^12 characters.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"{watch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void TV_074_a_part_of_a_text_has_its_places_and_PostgreSQLs_positions()
    {
        SyntaxTree tree = SyntaxTree.Parse(SourceText.From("SELECT 1;\nSELECT 2 +;"), new TextSpan(10, 11));

        Diagnostic error = tree.FirstError!;
        Assert.Equal(("42601", "syntax error at or near \";\""), (error.SqlState, error.Message));
        Assert.Equal(new PostgresPosition(PostgresPositionKind.Cursor, 11, PostgresPositionBase.Statement), error.PostgresPosition);
        Assert.Equal(new TextSpan(20, 1), ((SourceLocation)error.Location).Span);
        Assert.Equal(new LinePosition(1, 10), tree.Text.Lines.GetLinePosition(20));
        Assert.Equal(["SELECT", "2", "+", ";", ""], tree.GetTokens().Select(static token => token.Text));
        Assert.Equal([false, false, false, true, false, false], tree.GetTokens(includeMissing: true).Select(static token => token.IsMissing));
        Assert.IsType<MissingExpressionSyntax>(tree.GetTokens(includeMissing: true).ElementAt(3).Parent);
    }
}
