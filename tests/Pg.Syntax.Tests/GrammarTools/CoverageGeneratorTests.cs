using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;

namespace Pg.Syntax.Tests.GrammarTools;

/// <summary>
/// The coverage sentences (oracle.md 6.3): one minimal sentence per rule. Whether PostgreSQL really reduces each rule
/// is checked by <c>OracleRunner grammar validate</c>; here the generation must be complete and reproducible.
/// </summary>
public class CoverageGeneratorTests
{
    private static readonly Grammar s_grammar = GrammarData.Grammar;
    private static readonly Lazy<(List<CoverageSentence> Sentences, List<int> Uncovered)> s_generated = new(static () => new CoverageGenerator(s_grammar).Generate());

    [Fact]
    public void Every_rule_has_a_sentence()
    {
        (List<CoverageSentence> sentences, List<int> uncovered) = s_generated.Value;
        Assert.Empty(uncovered);
        Assert.Equal(3476, sentences.Count);
        Assert.Equal(Enumerable.Range(2, 3476), sentences.Select(static sentence => sentence.Rule));
    }

    [Fact]
    public void Generation_is_deterministic()
    {
        (List<CoverageSentence> again, _) = new CoverageGenerator(s_grammar).Generate();
        Assert.Equal(s_generated.Value.Sentences.Select(static sentence => sentence.Text), again.Select(static sentence => sentence.Text));
    }

    [Fact]
    public void The_grammar_oracle_reduces_the_rule_of_every_sentence()
    {
        var simulator = new LalrSimulator(s_grammar);
        var realizer = new TokenRealizer(s_grammar);
        foreach (CoverageSentence sentence in s_generated.Value.Sentences)
        {
            bool reduced = false;
            simulator.OnReduce = rule => reduced |= rule == sentence.Rule;
            LalrResult result = simulator.Parse([.. sentence.Sentence.Tokens], realizer.ModeToken(sentence.Sentence.Mode));
            Assert.True(reduced, sentence.Text);
            Assert.Equal(sentence.Quality == CoverageQuality.ErrorPath ? LalrOutcome.SyntaxError : LalrOutcome.Accepted, result.Outcome);
        }
    }

    [Fact]
    public void Sentences_survive_the_lookahead_filter_unchanged()
    {
        // What was generated is what the parser sees after lexing the text: an _LA token has its follower, and the
        // plain keyword has none.
        var filter = new BaseTokenFilter(s_grammar);
        Assert.All(s_generated.Value.Sentences, sentence => Assert.Equal(sentence.Sentence.Tokens, filter.Refilter(sentence.Sentence.Tokens)));
    }

    [Theory]
    [InlineData("parse_toplevel: stmtmulti", 0, "")]
    [InlineData("parse_toplevel: MODE_TYPE_NAME Typename", 1, "INT")]
    [InlineData("stmtmulti: stmtmulti ';' toplevel_stmt", 0, ";")]
    [InlineData("a_expr: a_expr '+' a_expr", 0, "SELECT DEFAULT + DEFAULT")]
    [InlineData("with_clause: WITH_LA cte_list", 0, "WITH ORDINALITY AS ( SELECT ) DELETE FROM x1")]
    [InlineData("a_expr: NOT_LA a_expr", 0, "SELECT NOT BETWEEN")]
    [InlineData("OptPartitionSpec: PartitionSpec", 0, "CREATE TABLE x1 ( ) PARTITION BY list ( x2 )")]
    public void Sentences_are_minimal(string rule, int mode, string text)
    {
        CoverageSentence sentence = s_generated.Value.Sentences.Single(sentence => s_grammar.Rules[sentence.Rule].ToString() == rule);
        Assert.Equal(mode, sentence.Sentence.Mode);
        Assert.Equal(text, sentence.Text);
    }

    [Fact]
    public void A_rule_that_exists_only_on_the_way_to_an_error_gets_an_error_path_sentence()
    {
        // WITH before TIME or ORDINALITY lexes as WITH_LA, and nothing that may follow opt_with starts with either.
        CoverageSentence sentence = Assert.Single(s_generated.Value.Sentences, static sentence => sentence.Quality == CoverageQuality.ErrorPath);
        Assert.Equal("opt_with: WITH_LA", s_grammar.Rules[sentence.Rule].ToString());
    }

    [Fact]
    public void Lookahead_tokens_constrain_the_shortest_yields()
    {
        var yields = new MinimalYields(s_grammar);
        GrammarSymbol[] form = [s_grammar.Symbol("WITH_LA"), s_grammar.Symbol("cte_list")];
        List<int>? terminals = yields.Expand(form, out int[]? open);
        Assert.NotNull(terminals);
        Assert.Null(open);
        Assert.Contains(s_grammar.Symbols[terminals[1]].Name, (string[])["TIME", "ORDINALITY"]);

        // The plain keyword must not be followed by one of them: cte_list then starts with an identifier.
        terminals = yields.Expand([s_grammar.Symbol("WITH"), s_grammar.Symbol("cte_list")], out open);
        Assert.NotNull(terminals);
        Assert.Equal("IDENT", s_grammar.Symbols[terminals[1]].Name);

        // An _LA token at the very end stays open: the caller must add a follower.
        terminals = yields.Expand([s_grammar.Symbol("NOT_LA")], out open);
        Assert.NotNull(terminals);
        Assert.NotNull(open);
    }
}
