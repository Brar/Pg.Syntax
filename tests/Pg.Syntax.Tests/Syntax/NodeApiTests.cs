using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>The walker, and what wrong arguments give (plan: the standard argument exceptions).</summary>
public class NodeApiTests
{
    private sealed class CountingWalker : SqlSyntaxWalker
    {
        public int Tokens { get; private set; }

        public override void VisitToken(SyntaxToken token) => Tokens++;
    }

    private sealed class NameVisitor : SqlSyntaxVisitor<string>;

    /// <summary>An object for each node made walks of deep trees quadratic: every collection reads the whole deep stack.</summary>
    [Fact]
    public void A_walk_allocates_nothing()
    {
        SyntaxNode root = SyntaxTree.Parse("SELECT a, f(b, 1 + 2) FROM t WHERE x = ANY (SELECT 1) ORDER BY 1; SELECT 2").Root;
        var walker = new CountingWalker();
        walker.Visit(root);         // what is made once
        int tokens = walker.Tokens;

        long before = GC.GetAllocatedBytesForCurrentThread();
        walker.Visit(root);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(root.DescendantTokens().Count(), tokens);
        Assert.Equal(2 * tokens, walker.Tokens);
    }

    [Fact]
    public void A_walk_of_a_deep_tree_goes_on_on_a_large_stack()
    {
        const int Operators = 100_000;
        SyntaxNode root = SyntaxTree.Parse("SELECT 1" + string.Concat(Enumerable.Repeat("+1", Operators))).Root;
        var walker = new CountingWalker();

        walker.Visit(root);

        Assert.Equal((2 * Operators) + 3, walker.Tokens);       // SELECT, 1, and the end of the text
    }

    [Fact]
    public void A_visitor_is_required()
    {
        SyntaxNode root = SyntaxTree.Parse("SELECT 1").Root;

        Assert.Throws<ArgumentNullException>(() => root.Accept(null!));
        Assert.Throws<ArgumentNullException>(() => root.Accept<string>(null!));
        Assert.Null(root.Accept(new NameVisitor()));
        SyntaxNode missing = Assert.Single(SyntaxTree.Parse("SELECT 1 +").Root.DescendantNodes().OfType<MissingExpressionSyntax>());
        Assert.Throws<ArgumentNullException>(() => missing.Accept(null!));
    }

    [Fact]
    public void An_index_outside_a_list_is_an_argument_out_of_range()
    {
        var root = (StatementListSyntax)SyntaxTree.Parse("SELECT 1, 2; SELECT 3").Root;
        SyntaxList<RawStatementSyntax> list = root.Statements;
        SeparatedSyntaxList<TargetElementSyntax> targets = Assert.Single(list[0].DescendantNodes().OfType<SelectQuerySyntax>()).Targets;

        Assert.Equal(2, list.Count);
        Assert.Equal("2", targets[1].ToString());
        foreach (int index in new[] { -1, 2, int.MinValue, int.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("index", () => list[index]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => targets[index]);
        }

        Assert.Throws<ArgumentOutOfRangeException>("index", static () => default(SyntaxList<RawStatementSyntax>)[0]);
        Assert.Throws<ArgumentOutOfRangeException>("index", static () => default(SeparatedSyntaxList<RawStatementSyntax>)[0]);
    }

    [Fact]
    public void An_enumerator_that_stands_at_no_node_has_none()
    {
        Assert.Null(default(SyntaxList<RawStatementSyntax>.Enumerator).Current);

        SyntaxList<RawStatementSyntax>.Enumerator statements = ((StatementListSyntax)SyntaxTree.Parse("CHECKPOINT").Root).Statements.GetEnumerator();
        Assert.Null(statements.Current);
        Assert.True(statements.MoveNext());
        Assert.Equal("CHECKPOINT", statements.Current?.ToString());
        Assert.False(statements.MoveNext());
        Assert.False(statements.MoveNext());
        Assert.Null(statements.Current);
        statements.Reset();
        Assert.True(statements.MoveNext());
    }

    [Theory]
    [InlineData(1, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    [InlineData(4, 0)]
    [InlineData(0, 4)]
    [InlineData(3, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    public void A_span_outside_a_text_is_an_argument_out_of_range(int start, int length)
    {
        SourceText text = SourceText.From("abc");

        Assert.Throws<ArgumentOutOfRangeException>("span", () => text.Window(new TextSpan(start, length)));
        Assert.Throws<ArgumentOutOfRangeException>("span", () => text.AsSpan(new TextSpan(start, length)).ToString());
    }

    [Fact]
    public void A_window_of_a_window_is_checked_against_the_window()
    {
        SourceText window = SourceText.From("abcdef").Window(new TextSpan(1, 3));

        Assert.Equal("cd", window.Window(new TextSpan(1, 2)).ToString());
        Assert.Equal("", window.Window(new TextSpan(3, 0)).ToString());
        Assert.Throws<ArgumentOutOfRangeException>("span", () => window.Window(new TextSpan(1, 3)));
    }
}
