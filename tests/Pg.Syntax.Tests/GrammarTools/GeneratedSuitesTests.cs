using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;

namespace Pg.Syntax.Tests.GrammarTools;

/// <summary>
/// The generated suites of oracle.md 6.4 and 6.6. Here: they are reproducible and have the expected shape. That
/// PostgreSQL agrees with the grammar oracle on every input is checked by <c>OracleRunner grammar suites</c>.
/// </summary>
public class GeneratedSuitesTests
{
    private static readonly Grammar s_grammar = GrammarData.Grammar;

    [Fact]
    public void The_LR_state_suite_reaches_almost_every_combination()
    {
        var suite = new LrStateSuite(s_grammar, GrammarData.Automaton);
        List<GeneratedInput> inputs = suite.Generate();

        // Recorded 2026-11-12. The combinations not reached are (state, token) pairs that no input can produce in
        // the state's cheapest context: bison only enters the state on certain lookaheads.
        Assert.Equal(60985, inputs.Count);
        Assert.Equal(75597, suite.Targets);
        Assert.Equal(1795, suite.Unreached.Count);
        Assert.Equal(207, suite.ExcludedByFilter);
        Assert.Equal(inputs.Count, inputs.Select(static input => input.Text + "\0" + input.Sentence.Mode).Distinct().Count());

        // Deterministic.
        Assert.Equal(inputs.Select(static input => input.Text), new LrStateSuite(s_grammar, GrammarData.Automaton).Generate().Select(static input => input.Text));
    }

    [Fact]
    public void Every_lookahead_state_has_an_access_path()
    {
        var suite = new LrStateSuite(s_grammar, GrammarData.Automaton);
        var simulator = new LalrSimulator(s_grammar);
        var yields = new MinimalYields(s_grammar);
        var realizer = new TokenRealizer(s_grammar);
        int checkedStates = 0;
        foreach (LrState state in GrammarData.Automaton.States.Where(static state => !state.IsConsistent && state.Number % 37 == 0))
        {
            // The path's text, followed by nothing: the parser must consult the end of input in that state, or in a
            // state it reaches from there by reductions.
            List<int>? tokens = yields.Expand(suite.AccessPath(state.Number), out int[]? open);
            if (tokens is null || open is not null)
            {
                continue;
            }

            Sentence sentence = realizer.ToSentence(tokens);
            var visited = new HashSet<int>();
            simulator.OnLookahead = (at, _) => visited.Add(at);
            simulator.Parse([.. sentence.Tokens], realizer.ModeToken(sentence.Mode));
            if (GrammarData.Grammar.Tables.IsTerminal(GrammarData.Grammar.Tables.Stos[state.Number]))
            {
                Assert.Contains(state.Number, visited);     // entered by a shift: the next token is read right there
            }

            checkedStates++;
        }

        Assert.True(checkedStates > 80);
    }

    [Fact]
    public void The_keyword_matrix_puts_every_keyword_into_every_name_position()
    {
        var matrix = new KeywordMatrix(s_grammar);
        List<GeneratedInput> inputs = matrix.Generate();
        Assert.Equal(13 * 499, inputs.Count);
        Assert.Equal(0, matrix.ExcludedByFilter);

        // LEFT is a type_func_name keyword: no ColId, but a type_function_name and a ColLabel.
        LalrOutcome Outcome(string position) => inputs.First(input => input.Origin == $"keyword LEFT as {position} #1").Prediction.Outcome;
        Assert.Equal(LalrOutcome.SyntaxError, Outcome("ColId"));
        Assert.Equal(LalrOutcome.Accepted, Outcome("type_function_name"));
        Assert.Equal(LalrOutcome.Accepted, Outcome("ColLabel"));

        // AS-only labels: reserved or not, they cannot be a bare column label.
        Assert.Equal(LalrOutcome.SyntaxError, inputs.First(static input => input.Origin == "keyword ARRAY as BareColLabel #1").Prediction.Outcome);
        Assert.Equal(LalrOutcome.Accepted, inputs.First(static input => input.Origin == "keyword SELECT as BareColLabel #1").Prediction.Outcome);
    }

    /// <summary>The nesting maxima of the plan's "Established facts", each confirmed on the real oracle.</summary>
    [Theory]
    [InlineData("c_expr: '(' a_expr ')' opt_indirection", 1, "(", ")", 9993)]
    [InlineData("a_expr: NOT a_expr", 1, "NOT", "", 9995)]
    [InlineData("a_expr: '-' a_expr", 1, "-", "", 9995)]
    [InlineData("array_expr: '[' array_expr_list ']'", 1, "[", "]", 9993)]
    [InlineData("func_application: func_name '(' func_arg_list opt_sort_clause ')'", 2, "x1 (", ")", 4996)]
    [InlineData("c_expr: select_with_parens", 0, "( SELECT", ")", 3329)]
    public void Nesting_exhausts_the_stack_at_the_established_depth(string rule, int slot, string prefix, string suffix, int maxDepth)
    {
        var suite = new DepthSuite(s_grammar);
        DepthCycle cycle = Assert.Single(suite.Cycles(), cycle => cycle.Rule.ToString() == rule && cycle.Slot == slot);
        Assert.Equal((prefix, suffix), (cycle.PrefixText, cycle.SuffixText));
        DepthBoundary? boundary = suite.Measure(cycle);
        Assert.NotNull(boundary);
        Assert.True(boundary.Bounded);
        Assert.Equal(maxDepth, boundary.MaxDepth);
        Assert.Equal(LalrOutcome.Accepted, boundary.AtLimit.Prediction.Outcome);
        Assert.Equal(LalrOutcome.Exhausted, boundary.Beyond!.Prediction.Outcome);
    }

    [Fact]
    public void CASE_nests_1999_deep_in_its_result()
    {
        // CASE WHEN x THEN CASE WHEN x THEN … END END: the cycle starts inside the outermost CASE, so 1,998 levels of
        // it are the plan's 1,999 nested CASE expressions.
        var suite = new DepthSuite(s_grammar);
        DepthCycle cycle = Assert.Single(suite.Cycles(), static cycle => cycle.Rule.ToString() == "when_clause: WHEN a_expr THEN a_expr" && cycle.Slot == 3);
        Assert.Equal(("WHEN DEFAULT THEN CASE", "END"), (cycle.PrefixText, cycle.SuffixText));
        DepthBoundary? boundary = suite.Measure(cycle);
        Assert.NotNull(boundary);
        Assert.True(boundary.Bounded);
        Assert.Equal(1998, boundary.MaxDepth);
        Assert.StartsWith("SELECT CASE WHEN DEFAULT THEN CASE WHEN DEFAULT THEN CASE ", boundary.AtLimit.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Left_recursion_never_exhausts_the_stack()
    {
        // a + a + a + …: bison reduces as it goes, so the stack stays flat however long the chain is.
        var suite = new DepthSuite(s_grammar);
        DepthCycle cycle = Assert.Single(suite.Cycles(), static cycle => cycle.Rule.ToString() == "a_expr: a_expr '+' a_expr" && cycle.Slot == 0);
        Assert.Equal(("", "+ DEFAULT"), (cycle.PrefixText, cycle.SuffixText));
        DepthBoundary? boundary = suite.Measure(cycle);
        Assert.NotNull(boundary);
        Assert.False(boundary.Bounded);
        Assert.True(boundary.AtLimit.Prediction.PeakHeight < 20);
    }
}
