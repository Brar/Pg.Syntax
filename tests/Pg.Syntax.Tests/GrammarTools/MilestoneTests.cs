using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;

namespace Pg.Syntax.Tests.GrammarTools;

/// <summary>
/// The map from nonterminals to milestones that the gate sets are computed from (plan: Milestones, exit rule), and
/// the rule set of the structural gates. The user approved the map on 2026-12-04; these tests keep it complete
/// and keep the committed table equal to what the seeds give.
/// </summary>
public class MilestoneTests
{
    private static readonly Grammar s_grammar = GrammarData.Grammar;
    private static readonly MilestoneMap s_map = MilestoneMap.Load(s_grammar);

    [Fact]
    public void Every_nonterminal_has_a_milestone()
    {
        Assert.Empty(s_map.Problems);
        Assert.All(
            s_grammar.Nonterminals.Where(static symbol => symbol.Name != "$accept"),
            static symbol => Assert.InRange(s_map.Of(symbol), MilestoneMap.First, MilestoneMap.Last));
        Assert.Equal(743, s_map.Summary().Sum(static row => row.Nonterminals));
    }

    [Fact]
    public void The_committed_table_is_the_one_the_seeds_give()
    {
        string committed = File.ReadAllText(RepositoryRoot.Combine("tests", "Pg.Syntax.GrammarTools", "Data", "REL_19", MilestoneMap.DerivedFileName));
        Assert.True(
            s_map.Format() == committed.ReplaceLineEndings("\n"),
            "milestones.tsv is not what milestone-seeds.tsv gives; run `OracleRunner grammar milestones` and `OracleRunner trace`.");
    }

    [Theory]
    [InlineData("parse_toplevel", 2)]
    [InlineData("SelectStmt", 2)]
    [InlineData("a_expr", 2)]               // the expression grammar comes with SELECT
    [InlineData("Typename", 2)]
    [InlineData("joined_table", 2)]
    [InlineData("window_specification", 2)] // OVER (...) is part of an expression
    [InlineData("window_clause", 3)]        // the WINDOW clause is not
    [InlineData("cte_list", 3)]
    [InlineData("opt_cycle_clause", 3)]
    [InlineData("for_locking_item", 3)]
    [InlineData("json_table_column_definition", 3)]
    [InlineData("json_value_expr", 2)]      // JSON functions are expressions
    [InlineData("InsertStmt", 4)]
    [InlineData("returning_clause", 4)]
    [InlineData("TableElement", 5)]
    [InlineData("func_arg", 6)]
    [InlineData("set_rest_more", 6)]        // first needed by CREATE FUNCTION ... SET, before SET itself in M8
    [InlineData("GrantStmt", 7)]
    [InlineData("copy_from", 8)]
    [InlineData("PLAssignStmt", 8)]
    public void A_nonterminal_belongs_to_the_earliest_milestone_that_needs_it(string nonterminal, int milestone)
    {
        Assert.Equal(milestone, s_map.Of(s_grammar.Symbol(nonterminal)));
    }

    [Theory]
    [InlineData("SELECT 1 +", 2)]
    [InlineData("SELECT 1 + )", 2)]
    [InlineData("WITH x AS ( SELECT 1 +", 3)]
    [InlineData("INSERT INTO t VALUES ( 1 +", 4)]
    [InlineData("CREATE TABLE t ( a INT DEFAULT 1 +", 5)]
    [InlineData("CREATE FUNCTION f ( ) BEGIN ATOMIC SELECT ( 1", 6)]
    [InlineData("CREATE SCHEMA s CREATE VIEW v AS SELECT ( 1 +", 7)]
    public void A_statement_that_fails_inside_an_expression_belongs_to_the_statements_milestone(string text, int milestone)
    {
        // User, 2026-12-22: every rule bison had begun counts, not only those of the state it stopped in.
        var simulator = new LalrSimulator(s_grammar);
        int[] tokens = [.. text.Split(' ').Select(static word => s_grammar.Keywords.FirstOrDefault(keyword => keyword.Text == word.ToLowerInvariant() && word == word.ToUpperInvariant())?.Token
            ?? (word is "1" ? "ICONST" : char.IsLetter(word[0]) ? "IDENT" : $"'{word}'")).Select(static name => s_grammar.Symbol(name).Number)];
        Assert.Equal(LalrOutcome.SyntaxError, simulator.Parse(tokens).Outcome);
        var inProgress = new RulesInProgress(s_grammar, GrammarData.Automaton);
        Assert.Equal(milestone, inProgress.Milestone(simulator.Stack, s_map));
        List<BegunRule> begun = inProgress.Of(simulator.Stack);

        // The state alone knows only the expression.
        Assert.Equal(2, begun.Where(rule => rule.Position == simulator.Stack.Length - 1).Max(static rule => s_map.Of(s_grammar.Rules[rule.Rule])));
    }

    [Fact]
    public void Rules_whose_first_symbol_is_still_being_parsed_count_too()
    {
        // DISTINCT ON (1 + in the mode of a PL/pgSQL expression: PLpgSQL_Expr has begun, but no state on the stack has
        // an item of it, because its first symbol is not complete.
        var simulator = new LalrSimulator(s_grammar);
        int[] tokens = [.. ((string[])["DISTINCT", "ON", "'('", "ICONST", "'+'"]).Select(static name => s_grammar.Symbol(name).Number)];
        Assert.Equal(LalrOutcome.SyntaxError, simulator.Parse(tokens, s_grammar.Symbol("MODE_PLPGSQL_EXPR").Number).Outcome);
        var inProgress = new RulesInProgress(s_grammar, GrammarData.Automaton);
        Assert.Equal(2, inProgress.Of(simulator.Stack).Max(static rule => s_map.Of(s_grammar.Rules[rule.Rule])));
        Assert.Equal(8, inProgress.Milestone(simulator.Stack, s_map));
    }

    [Fact]
    public void Wrong_seeds_are_reported()
    {
        var map = new MilestoneMap(s_grammar, "# comment\nSelectStmt\tM2\tx\nSelectStmt\tM3\ttwice\nNoSuchThing\tM4\tx\nIDENT\tM2\ta terminal\nInsertStmt\tM9\tx\nbad line\n");
        Assert.Contains("'SelectStmt' is seeded twice", map.Problems);
        Assert.Contains("'NoSuchThing' is no nonterminal of the grammar", map.Problems);
        Assert.Contains("'IDENT' is no nonterminal of the grammar", map.Problems);
        Assert.Contains(map.Problems, static problem => problem.StartsWith("'InsertStmt\tM9", StringComparison.Ordinal));
        Assert.Contains("the statement 'InsertStmt' has no seed", map.Problems);
        Assert.Contains(map.Problems, static problem => problem.EndsWith("is not reached from any seed", StringComparison.Ordinal));
    }

    [Fact]
    public void The_structural_rules_are_the_ones_that_group()
    {
        IReadOnlySet<int> rules = StructuralRules.Compute(s_grammar);
        string[] texts = [.. rules.Select(static index => s_grammar.Rules[index].ToString())];

        Assert.Contains("a_expr: a_expr '+' a_expr", texts);
        Assert.Contains("a_expr: a_expr IS NULL_P", texts);
        Assert.Contains("a_expr: '-' a_expr", texts);
        Assert.Contains("simple_select: select_clause UNION set_quantifier select_clause", texts);
        Assert.Contains("joined_table: table_ref CROSS JOIN table_ref", texts);
        Assert.DoesNotContain("a_expr: c_expr", texts);         // a unit rule groups nothing
        Assert.All(texts, static text => Assert.Contains(text[..text.IndexOf(':', StringComparison.Ordinal)], StructuralRules.Nonterminals));
        Assert.Matches("^[0-9a-f]{16}$", StructuralRules.Hash(s_grammar));
    }
}
