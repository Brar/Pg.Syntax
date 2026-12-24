using Pg.Syntax.Diagnostics;
using Pg.Syntax.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>The tree's own behaviour: tokens, trivia, diagnostics and navigation (syntax-tree.md §1).</summary>
public class SyntaxTreeTests
{
    [Fact]
    public void An_empty_text_has_a_root_and_the_end_of_the_text()
    {
        SyntaxTree tree = SyntaxTree.Parse("");

        StatementListSyntax root = Assert.IsType<StatementListSyntax>(tree.Root);
        Assert.Empty(root.Statements);
        Assert.Equal(SyntaxKind.EndOfFileToken, root.EndOfFileToken.Kind);
        Assert.False(tree.HasErrors);
        Assert.Empty(tree.Diagnostics);
    }

    [Fact]
    public void Semicolons_belong_to_the_statement_before_them()
    {
        StatementListSyntax root = Assert.IsType<StatementListSyntax>(SyntaxTree.Parse(";CHECKPOINT; ; CHECKPOINT").Root);

        Assert.Equal(["", "CHECKPOINT", "", "CHECKPOINT"], root.Statements.Select(static statement => statement.Statement?.ToString() ?? ""));
        Assert.Equal([true, true, true, false], root.Statements.Select(static statement => statement.SemicolonToken is not null));
    }

    [Fact]
    public void Trivia_behind_a_token_ends_with_its_line()
    {
        SyntaxTree tree = SyntaxTree.Parse("/* a */ CHECKPOINT /* b */ -- c\n  -- d\n;\n");

        SyntaxToken checkpoint = tree.FindToken(9);
        Assert.Equal("CHECKPOINT", checkpoint.Text);
        Assert.Equal([SyntaxKind.MultiLineCommentTrivia, SyntaxKind.WhitespaceTrivia], checkpoint.LeadingTrivia.Select(static trivia => trivia.Kind));
        Assert.Equal(" /* b */ -- c\n", checkpoint.TrailingTrivia.ToString());
        Assert.Equal("  -- d\n", checkpoint.GetNextToken().LeadingTrivia.ToString());
    }

    [Fact]
    public void The_first_error_is_PostgreSQLs_and_the_rest_of_the_text_is_kept()
    {
        const string Text = "CHECKPOINT; /* \U0001F418 */ + CHECKPOINT";
        SyntaxTree tree = SyntaxTree.Parse(Text, new ParseOptions { Recovery = ErrorRecovery.StopAtFirstError });

        Diagnostic error = Assert.Single(tree.Diagnostics);
        Assert.Same(error, tree.FirstError);
        Assert.Equal("syntax error at or near \"+\"", error.Message);
        Assert.Equal("42601", error.SqlState);
        Assert.Equal("SyntaxError", error.Id);
        Assert.True(error.IsPostgresCompatible);

        // PostgreSQL counts characters, the location UTF-16 units.
        Assert.Equal(21, error.PostgresPosition.Position);
        Assert.Equal(new TextSpan(21, 1), Assert.IsType<SourceLocation>(error.Location).Span);
        Assert.Equal(
            [SyntaxKind.SkippedTokensTrivia, SyntaxKind.WhitespaceTrivia, SyntaxKind.SkippedTokensTrivia],
            tree.Root.GetLastToken().LeadingTrivia.Select(static trivia => trivia.Kind));
        Assert.Null(TreeValidator.Check(tree, Text));
    }

    [Fact]
    public void The_text_behind_a_nul_is_trivia_with_a_warning()
    {
        const string Text = "CHECKPOINT\0 DROP";
        SyntaxTree tree = SyntaxTree.Parse(Text);

        Assert.False(tree.HasErrors);
        Diagnostic warning = Assert.Single(tree.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.False(warning.IsPostgresCompatible);
        Assert.Null(warning.SqlState);
        SyntaxTrivia tail = Assert.Single(tree.Root.GetLastToken().TrailingTrivia.Concat(tree.Root.GetLastToken().LeadingTrivia));
        Assert.Equal(SyntaxKind.NulTailTrivia, tail.Kind);
        Assert.Equal("\0 DROP", tail.ToString());
        Assert.Null(TreeValidator.Check(tree, Text));
    }

    [Fact]
    public void A_uescape_clause_is_trivia_of_its_literal()
    {
        const string Text = "LISTEN U&\"d!0061t\" UESCAPE '!' ;";
        SyntaxTree tree = SyntaxTree.Parse(Text);

        SyntaxToken name = tree.FindToken(8);
        Assert.Equal(SyntaxKind.IdentifierToken, name.Kind);
        Assert.Equal("dat", name.ValueText);
        Assert.Contains(name.TrailingTrivia, static trivia => trivia.Kind == SyntaxKind.UescapeClauseTrivia && trivia.ToString() == "UESCAPE '!'");
        Assert.Equal(";", name.GetNextToken().Text);
        Assert.Null(TreeValidator.Check(tree, Text));
    }

    /// <summary>
    /// A clause that is not right belongs to its literal as well, so nothing behind it goes wrong (TV-062). Also a line
    /// break before it is part of the literal's trivia.
    /// </summary>
    [Theory]
    [InlineData("SELECT U&'x'\nUESCAPE '!' b", " \nUESCAPE '!'", null)]
    [InlineData("SELECT U&'x' UESCAPE 'ab', b", " UESCAPE 'ab'", "invalid Unicode escape character at or near \"'ab'\"")]
    [InlineData("SELECT U&'x' UESCAPE 5", " UESCAPE", "UESCAPE must be followed by a simple string literal at or near \"5\"")]
    [InlineData("SELECT U&'x' UESCAPE 'abc", " UESCAPE 'abc", "unterminated quoted string at or near \"'abc\"")]
    public void A_uescape_clause_belongs_to_its_literal_even_if_it_is_wrong(string text, string trivia, string? error)
    {
        SyntaxTree tree = SyntaxTree.Parse(text);
        Assert.Equal(error, tree.FirstError?.Message);
        SyntaxToken literal = tree.FindToken(7);
        Assert.Equal("U&'x'", literal.Text);
        Assert.Equal("x", literal.ValueText);
        Assert.StartsWith(trivia.Trim(), literal.TrailingTrivia.ToString().Trim(), StringComparison.Ordinal);
        Assert.Null(TreeValidator.Check(tree, text));
    }

    /// <summary>PostgreSQL gives no position for some diagnostics. Their location says what they are about.</summary>
    [Theory]
    [InlineData("SELECT a, xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", 10, 66)]
    [InlineData("SELECT 1, E'\\xff'", 10, 7)]
    [InlineData("COPY t TO PROGRAM STDOUT", 18, 6)]
    public void A_diagnostic_without_a_position_has_a_location(string text, int start, int length)
    {
        Diagnostic diagnostic = Assert.Single(SyntaxTree.Parse(text).Diagnostics);
        Assert.Equal(default, diagnostic.PostgresPosition);
        Assert.Equal(new TextSpan(start, length), Assert.IsType<SourceLocation>(diagnostic.Location).Span);
    }

    [Fact]
    public void Arguments_are_checked()
    {
        Assert.Throws<ArgumentNullException>("text", static () => SyntaxTree.Parse((string)null!));
        Assert.Throws<ArgumentNullException>("text", static () => SyntaxTree.Parse((SourceText)null!));
        Assert.Throws<ArgumentOutOfRangeException>(static () => SyntaxTree.Parse("", (SqlParseMode)6));
        SyntaxTree tree = SyntaxTree.Parse("CHECKPOINT");
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.FindToken(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.FindToken(11));
        Assert.Equal(SyntaxKind.EndOfFileToken, tree.FindToken(10).Kind);
    }
}
