using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>
/// When two trees are the same (syntax-tree.md §1.11, no. 5). That equivalent texts have the same parse tree is asked of
/// PostgreSQL itself, with <c>OracleRunner fuzz equivalence</c>.
/// </summary>
public class EquivalenceTests
{
    private static readonly ulong s_seed = ulong.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_SEED") ?? "1", CultureInfo.InvariantCulture);
    private static readonly int s_count = int.Parse(Environment.GetEnvironmentVariable("PGSYNTAX_FUZZ_COUNT") ?? "200000", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("SELECT a FROM t", "select  a\nfrom t -- c")]
    [InlineData("SELECT foo, \"foo\", FOO", "SELECT \"foo\", foo, U&\"f!006fo\" UESCAPE '!'")]
    [InlineData("SELECT 1_000, 16, $1", "SELECT 0x3E8, 0b10000, $01")]
    [InlineData("SELECT 'a', E'a', $$a$$", "SELECT $x$a$x$, U&'\\0061', 'a'")]
    [InlineData("SELECT 'ab'", "SELECT 'a'\n'b'")]
    [InlineData("SELECT a <> b", "SELECT a != b")]
    [InlineData("SELECT overlay(a, b), substring(a, b)", "SELECT \"overlay\"(a, b), \"substring\"(a, b)")]
    [InlineData("SELECT action FROM name", "SELECT \"action\" FROM \"name\"")]
    [InlineData("SELECT a )", "SELECT  a  )")]
    [InlineData("SELECT a + ", "SELECT a +")]
    [InlineData("SELECT 'a", "SELECT  'a")]
    [InlineData("SELECT U&'\\zz'", "select U&'\\zz'")]
    [InlineData("CREATE TABLE t (a int)", "create table T (A INT)")]
    public void The_same_in_another_spelling(string text, string other)
    {
        (SyntaxNode a, SyntaxNode b) = (SyntaxTree.Parse(text).Root, SyntaxTree.Parse(other).Root);

        Assert.True(a.IsEquivalentTo(b, EquivalenceMode.Semantic));
        Assert.True(b.IsEquivalentTo(a, EquivalenceMode.Semantic));
        Assert.False(a.IsEquivalentTo(b, EquivalenceMode.Exact));
    }

    [Theory]
    [InlineData("SELECT json_object(a, b)", "SELECT \"json_object\"(a, b)")]        // pg_catalog's, and the first one in the search path
    [InlineData("SELECT * FROM order", "SELECT * FROM \"order\"")]                  // PostgreSQL rejects the first
    [InlineData("SELECT id, desc FROM t", "SELECT id, \"desc\" FROM t")]
    [InlineData("SELECT U&'a\\zz'", "SELECT 'a'")]                                  // errors that leave a value
    [InlineData("SELECT U&'a' UESCAPE 'xx'", "SELECT 'a'")]
    [InlineData("SELECT U&'a' UESCAPE", "SELECT 'a'")]
    [InlineData("SELECT U&'a' UESCAPE 'xx'", "SELECT U&'a' UESCAPE 'yy'")]
    [InlineData("SELECT 1 /* x", "SELECT 1")]
    [InlineData("SELECT 'a", "SELECT 'a'")]
    [InlineData("SELECT \"Foo\"", "SELECT foo")]
    [InlineData("SELECT 1.50", "SELECT 1.5")]
    [InlineData("SELECT 1", "SELECT 1.0")]
    [InlineData("SELECT B'1'", "SELECT X'1'")]
    [InlineData("SELECT 'b1'", "SELECT B'1'")]
    [InlineData("SELECT a || b", "SELECT a |/ b")]
    [InlineData("SELECT {", "SELECT }")]
    [InlineData("SELECT a )", "SELECT a")]
    [InlineData("SELECT a ) , b", "SELECT a , b")]
    [InlineData("SELECT a )", "SELECT a (")]
    [InlineData("SELECT a +", "SELECT a")]
    [InlineData("SELECT (a)", "SELECT a")]                                          // other ways to say the same
    [InlineData("SELECT a AS b", "SELECT a b")]
    [InlineData("SELECT 1;", "SELECT 1")]
    [InlineData("SELECT CAST(a AS int)", "SELECT a::int")]
    [InlineData("SELECT a::int", "SELECT a::integer")]
    [InlineData("SELECT EXTRACT(year FROM a)", "SELECT EXTRACT(\"year\" FROM a)")]    // here year is a keyword, not a name
    public void Not_the_same(string text, string other)
    {
        (SyntaxNode a, SyntaxNode b) = (SyntaxTree.Parse(text).Root, SyntaxTree.Parse(other).Root);

        Assert.False(a.IsEquivalentTo(b, EquivalenceMode.Semantic));
        Assert.False(b.IsEquivalentTo(a, EquivalenceMode.Semantic));
        Assert.False(a.IsEquivalentTo(b, EquivalenceMode.Exact));
        Assert.True(a.IsEquivalentTo(SyntaxTree.Parse(text).Root, EquivalenceMode.Exact));
        Assert.True(b.IsEquivalentTo(SyntaxTree.Parse(other).Root, EquivalenceMode.Semantic));
        Assert.False(a.IsEquivalentTo(null, EquivalenceMode.Semantic));
        Assert.Throws<ArgumentOutOfRangeException>("mode", () => a.IsEquivalentTo(b, (EquivalenceMode)2));
    }

    /// <summary>How many names belong to the variable stands in the mode alone.</summary>
    [Fact]
    public void Assignments_of_different_modes_differ()
    {
        SyntaxNode one = SyntaxTree.Parse("a.b.c := 1", SqlParseMode.PlpgsqlAssignment1).Root;
        SyntaxNode two = SyntaxTree.Parse("a.b.c := 1", SqlParseMode.PlpgsqlAssignment2).Root;

        Assert.False(one.IsEquivalentTo(two, EquivalenceMode.Exact));
        Assert.False(one.ChildNodes().Single().IsEquivalentTo(two.ChildNodes().Single(), EquivalenceMode.Semantic));
        Assert.True(one.IsEquivalentTo(SyntaxTree.Parse("a.b.c := 1", SqlParseMode.PlpgsqlAssignment1).Root, EquivalenceMode.Exact));
    }

    /// <summary>Other blanks, comments and case at every place of a text make the same of it.</summary>
    [Fact]
    public void Layout_and_case_do_not_count()
    {
        string[] texts = [.. CorpusInputs.Files.OrderBy(static file => file.Key, StringComparer.Ordinal)
            .SelectMany(static file => file.Value.Texts).Where(static text => text is { Length: > 0 and < 400 } && !text.Contains('\0', StringComparison.Ordinal)).Select(static text => text!)];
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Partitioner.Create(0, s_count / 8, 500), range =>
        {
            for (int i = range.Item1; i < range.Item2 && problems.Count < 100; i++)
            {
                var random = new DeterministicRandom((s_seed * 1_000_000_223UL) + (ulong)i);
                string text = texts[random.Next(texts.Length)];
                SyntaxTree tree = SyntaxTree.Parse(text);
                var other = new StringBuilder();
                foreach (SyntaxToken token in tree.GetTokens())
                {
                    Append(token.LeadingTrivia);
                    string word = token.Text;
                    other.Append(token.IsKeyword && random.Next(2) == 0 ? word.ToUpperInvariant() : word);
                    Append(token.TrailingTrivia);
                    if (random.Next(4) == 0 && token.Kind != SyntaxKind.EndOfFileToken && !tree.HasErrors)
                    {
                        other.Append(random.Next(2) == 0 ? " " : " /* c */ ");
                    }
                }

                SyntaxTree changed = SyntaxTree.Parse(other.ToString());
                bool isSame = other.Equals(text);
                if (!tree.Root.IsEquivalentTo(changed.Root, EquivalenceMode.Semantic) || tree.Root.IsEquivalentTo(changed.Root, EquivalenceMode.Exact) != isSame)
                {
                    problems.Add($"{text.ReplaceLineEndings("\\n")}\n    {other.ToString().ReplaceLineEndings("\\n")}");
                }

                void Append(SyntaxTriviaList list) => other.Append(list.ToString());
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} problems\n" + string.Join("\n", problems.OrderBy(static problem => problem.Length).Take(8)));
    }

    /// <summary>A part of a tree is compared with what was skipped in its full span, as <see cref="SyntaxNode.ContainsSkippedText"/> counts.</summary>
    [Fact]
    public void Parts_of_trees_can_be_compared()
    {
        SyntaxNode root = SyntaxTree.Parse("SELECT f(a) , f( a ), f(a) FROM t WHERE x = f(A) AND y = f(b)").Root;
        FunctionCallExpressionSyntax[] calls = [.. root.DescendantNodes().OfType<FunctionCallExpressionSyntax>()];

        Assert.All(calls[1..4], call => Assert.True(calls[0].IsEquivalentTo(call, EquivalenceMode.Semantic)));
        Assert.False(calls[0].IsEquivalentTo(calls[4], EquivalenceMode.Semantic));
        Assert.True(calls[0].IsEquivalentTo(calls[2], EquivalenceMode.Exact));
        Assert.False(calls[0].IsEquivalentTo(calls[1], EquivalenceMode.Exact));
        Assert.False(calls[0].IsEquivalentTo(calls[0].Parent, EquivalenceMode.Semantic));
        Assert.True(calls[0].IsEquivalentTo(calls[0], EquivalenceMode.Exact));

        SyntaxNode[] literals = [.. SyntaxTree.Parse("SELECT 1, 1 , ) 1").Root.DescendantNodes().OfType<LiteralExpressionSyntax>()];
        Assert.Equal([false, false, true], literals.Select(static literal => literal.ContainsSkippedText));
        Assert.True(literals[0].IsEquivalentTo(literals[1], EquivalenceMode.Semantic));
        Assert.False(literals[1].IsEquivalentTo(literals[2], EquivalenceMode.Semantic));
    }

    /// <summary>The clause of a literal is a part of its value. Compared alone it is what it says.</summary>
    [Fact]
    public void Clauses_are_compared_when_they_are_asked_for()
    {
        UescapeClauseTriviaSyntax[] clauses =
        [
            .. ((string[])["UESCAPE '!'", "uescape /* a */ '!'", "UESCAPE '#'", "UESCAPE 'xx'", "UESCAPE"]).Select(static clause =>
                SyntaxTree.Parse("SELECT U&'a' " + clause).Root.DescendantTrivia().Select(static trivia => trivia.GetStructure()).OfType<UescapeClauseTriviaSyntax>().Single()),
        ];
        SyntaxToken literal = SyntaxTree.Parse("SELECT '!'").GetTokens().ElementAt(1);

        Assert.True(clauses[0].IsEquivalentTo(clauses[1], EquivalenceMode.Semantic));
        Assert.False(clauses[0].IsEquivalentTo(clauses[1], EquivalenceMode.Exact));
        Assert.True(clauses[0].EscapeString!.Value.IsEquivalentTo(clauses[1].EscapeString!.Value, EquivalenceMode.Semantic));
        Assert.False(clauses[0].EscapeString!.Value.IsEquivalentTo(literal, EquivalenceMode.Semantic));
        for (int i = 2; i < clauses.Length; i++)
        {
            Assert.False(clauses[0].IsEquivalentTo(clauses[i], EquivalenceMode.Semantic));
            Assert.False(clauses[i].IsEquivalentTo(clauses[0], EquivalenceMode.Semantic));
        }

        Assert.False(clauses[0].EscapeString!.Value.IsEquivalentTo(clauses[2].EscapeString!.Value, EquivalenceMode.Semantic));
    }

    /// <summary>PostgreSQL would get U+FFFD for both.</summary>
    [Fact]
    public void Halves_of_surrogate_pairs_mean_the_same()
    {
        SyntaxNode high = SyntaxTree.Parse("SELECT '\uD83D'").Root;
        SyntaxNode low = SyntaxTree.Parse("SELECT '\uDE00'").Root;

        Assert.True(high.IsEquivalentTo(low, EquivalenceMode.Semantic));
        Assert.False(high.IsEquivalentTo(low, EquivalenceMode.Exact));
    }

    [Fact]
    public void Tokens_can_be_compared()
    {
        SyntaxToken[] tokens = [.. SyntaxTree.Parse("SELECT a , A ,\"a\", order FROM t").GetTokens()];
        SyntaxToken[] others = [.. SyntaxTree.Parse("select a ) , \"order\"").GetTokens()];

        Assert.True(tokens[0].IsEquivalentTo(others[0], EquivalenceMode.Semantic));
        Assert.False(tokens[0].IsEquivalentTo(others[0], EquivalenceMode.Exact));
        Assert.True(tokens[1].IsEquivalentTo(tokens[3], EquivalenceMode.Semantic));
        Assert.True(tokens[1].IsEquivalentTo(tokens[5], EquivalenceMode.Semantic));
        Assert.False(tokens[2].IsEquivalentTo(others[2], EquivalenceMode.Semantic));       // a parenthesis was skipped before the other comma
        Assert.Equal("order", tokens[7].Text);
        Assert.False(tokens[7].IsEquivalentTo(others[3], EquivalenceMode.Semantic));
        Assert.True(default(SyntaxToken).IsEquivalentTo(default, EquivalenceMode.Exact));
        Assert.False(default(SyntaxToken).IsEquivalentTo(tokens[0], EquivalenceMode.Semantic));
        Assert.False(tokens[0].IsEquivalentTo(default, EquivalenceMode.Semantic));

        // What was skipped is not the same as what is in the tree.
        SyntaxToken skipped = SyntaxTree.Parse("SELECT 1 )").Root.DescendantTrivia().Select(static trivia => trivia.GetStructure()).OfType<SkippedTokensTriviaSyntax>().Single().Tokens[0];
        SyntaxToken inTree = SyntaxTree.Parse("SELECT (1)").GetTokens().ElementAt(3);
        Assert.Equal((")", ")"), (skipped.ToFullString(), inTree.ToFullString()));
        Assert.False(skipped.IsEquivalentTo(inTree, EquivalenceMode.Exact));
        Assert.False(inTree.IsEquivalentTo(skipped, EquivalenceMode.Semantic));
        SyntaxToken bracket = SyntaxTree.Parse("SELECT a[1").GetTokens(includeMissing: true).Single(static token => token.IsMissing);
        SyntaxToken parenthesis = SyntaxTree.Parse("SELECT (1").GetTokens(includeMissing: true).Single(static token => token.IsMissing);
        Assert.False(bracket.IsEquivalentTo(parenthesis, EquivalenceMode.Semantic));
        Assert.False(bracket.IsEquivalentTo(parenthesis, EquivalenceMode.Exact));

        SyntaxToken missing = SyntaxTree.Parse("SELECT (1").GetTokens(includeMissing: true).Single(static token => token.IsMissing);
        Assert.True(missing.IsEquivalentTo(SyntaxTree.Parse("SELECT (2").GetTokens(includeMissing: true).Single(static token => token.IsMissing), EquivalenceMode.Exact));
        Assert.False(missing.IsEquivalentTo(SyntaxTree.Parse("SELECT (1)").GetTokens().ElementAt(3), EquivalenceMode.Semantic));
    }
}
