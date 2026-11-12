using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;

namespace Pg.Syntax.Tests.GrammarTools;

/// <summary>
/// The grammar oracle's parser loop (oracle.md 6.2). The expected traces were recorded from PostgreSQL's trace
/// build (oracle.md 1.6) on 2026-11-12; <c>OracleRunner grammar validate</c> repeats the comparison on one sentence
/// per rule whenever the oracle is at hand.
/// </summary>
public class LalrSimulatorTests
{
    private static readonly Grammar s_grammar = GrammarData.Grammar;

    private static int[] Tokens(string names) => [.. names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static name => s_grammar.Symbol(name).Number)];

    private static (LalrResult Result, string Trace) Parse(string names, string? mode = null)
    {
        var trace = new StringBuilder();
        LalrResult result = new LalrSimulator(s_grammar).Parse(Tokens(names), mode is null ? -1 : s_grammar.Symbol(mode).Number, trace);
        return (result, trace.ToString());
    }

    [Fact]
    public void Select_1_gives_the_trace_of_the_trace_build()
    {
        // SELECT 1
        (LalrResult result, string trace) = Parse("SELECT ICONST");
        Assert.Equal(LalrOutcome.Accepted, result.Outcome);
        Assert.True(result.IsCertain);
        Assert.Equal(
            """
            F 0
            S 0 2 2
            F 1
            R 1788 - - 2
            S 1 4 4
            R 2486 1 1 4
            R 2473 1 1 4
            R 2141 1 1 4
            R 2048 1 1 4
            F 2
            R 2460 1 1 4
            R 2456 1 1 4
            R 2454 1 1 4
            R 1770 - - 4
            R 1857 - - 5
            R 1922 - - 6
            R 1825 - - 7
            R 1838 - - 8
            R 2263 - - 9
            R 1745 0 1 10
            R 1735 0 1 2
            R 1731 0 1 2
            R 126 0 1 2
            R 10 0 1 2
            R 9 0 1 2
            R 2 0 1 2
            S 2 3 10
            Z 943 - 3 -

            """.ReplaceLineEndings("\n"),
            trace);
    }

    [Fact]
    public void A_type_name_parse_starts_with_the_mode_token()
    {
        // mode RAW_PARSE_TYPE_NAME: int[]
        (LalrResult result, string trace) = Parse("INT_P '[' ']'", "MODE_TYPE_NAME");
        Assert.Equal(LalrOutcome.Accepted, result.Outcome);
        Assert.Equal(
            """
            F -1
            S -1 2 2
            F 0
            S 0 3 3
            R 1990 0 0 3
            R 1974 0 0 3
            F 1
            R 1972 - - 3
            S 1 5 5
            F 2
            S 2 6 6
            R 1970 1 2 6
            F 3
            R 1964 0 2 4
            R 3 0 2 3
            S 3 3 4
            Z 943 - 3 -

            """.ReplaceLineEndings("\n"),
            trace);
    }

    [Fact]
    public void A_syntax_error_is_at_the_lookahead()
    {
        // SELECT a - b - c x y: "y" (token 7) cannot follow the alias x. The trace build ends with "Z 59 7 2 -".
        (LalrResult result, string trace) = Parse("SELECT IDENT '-' IDENT '-' IDENT IDENT IDENT");
        Assert.Equal(LalrOutcome.SyntaxError, result.Outcome);
        Assert.Equal(7, result.Token);
        Assert.False(result.ExplicitError);
        Assert.EndsWith("\nZ 59 7 2 -\n", trace, StringComparison.Ordinal);

        // Left associativity shows in the spans: (a - b) covers tokens 1 to 3, the whole chain 1 to 5.
        Assert.Contains("\nR 2056 1 3 6\n", trace, StringComparison.Ordinal);
        Assert.Contains("\nR 2056 1 5 6\n", trace, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nonassoc_violation_is_an_explicit_error_without_reductions()
    {
        // SELECT 1 < 2 < 3: the second '<' is an explicit error in the state after "1 < 2" (trace build: Z 3430 4 6 -).
        (LalrResult result, string trace) = Parse("SELECT ICONST '<' ICONST '<' ICONST");
        Assert.Equal(LalrOutcome.SyntaxError, result.Outcome);
        Assert.Equal(4, result.Token);
        Assert.True(result.ExplicitError);
        Assert.EndsWith("\nF 4\nZ 3430 4 6 -\n", trace, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reduction_that_can_raise_makes_the_result_uncertain()
    {
        // SELECT 1 FETCH FIRST ROW WITH TIES x: bison reduces up to select_no_parens, whose action reports the missing
        // ORDER BY, before it would find the syntax error at x (OV-020). The simulator runs no actions.
        (LalrResult result, _) = Parse("SELECT ICONST FETCH FIRST_P ROW WITH TIES IDENT");
        Assert.Equal(LalrOutcome.SyntaxError, result.Outcome);
        Assert.False(result.IsCertain);
        Assert.Equal("select_no_parens: select_clause opt_sort_clause select_limit opt_for_locking_clause", s_grammar.Rules[result.FirstRaisingRule].ToString());
    }

    [Theory]
    [InlineData(9993, LalrOutcome.Accepted)]
    [InlineData(9994, LalrOutcome.Exhausted)]
    public void Parentheses_exhaust_the_stack_at_YYMAXDEPTH(int depth, LalrOutcome expected)
    {
        // SELECT ((((…1…)))): with 9994 parentheses the state pushed after the first ')' is the 10,000th
        // (OV-025; trace build: "R 2382 - - 9999" then "Z 4208 - 10000 -").
        int[] tokens = [.. Tokens("SELECT"), .. Enumerable.Repeat(s_grammar.Symbol("'('").Number, depth), .. Tokens("ICONST"), .. Enumerable.Repeat(s_grammar.Symbol("')'").Number, depth)];
        var trace = new StringBuilder();
        LalrResult result = new LalrSimulator(s_grammar).Parse(tokens, trace: trace);
        Assert.Equal(expected, result.Outcome);
        if (expected == LalrOutcome.Exhausted)
        {
            Assert.Equal(depth + 2, result.Token);      // the first ')': the last token shifted, no lookahead read
            Assert.EndsWith("\nR 2382 - - 9999\nZ 4208 - 10000 -\n", trace.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_filter_replaces_keywords_before_their_followers()
    {
        var filter = new BaseTokenFilter(s_grammar);
        Assert.Equal(Tokens("IDENT NOT_LA IN_P '(' ICONST ')'"), filter.Apply(Tokens("IDENT NOT IN_P '(' ICONST ')'")));
        Assert.Equal(Tokens("NOT IDENT WITH_LA ORDINALITY WITH IDENT"), filter.Apply(Tokens("NOT IDENT WITH ORDINALITY WITH IDENT")));
        Assert.Equal(Tokens("NULLS_LA FIRST_P NULLS_P WITHOUT_LA TIME WITHOUT FORMAT_LA JSON FORMAT"), filter.Apply(Tokens("NULLS_P FIRST_P NULLS_P WITHOUT TIME WITHOUT FORMAT JSON FORMAT")));
        Assert.Equal(Tokens("NOT"), filter.Refilter(Tokens("NOT_LA")));     // nothing follows: the text NOT lexes as NOT
    }
}
