using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;

namespace Pg.Syntax.Tests.GrammarTools;

/// <summary>
/// The plan's "Established facts" about the pinned grammar, asserted on the committed data of the oracle build
/// (plan: M0 exit, "GrammarTools asserts the Established facts"). After a bump of PG_COMMIT these numbers show
/// what moved.
/// </summary>
public class GrammarFactsTests
{
    private static readonly Grammar s_grammar = GrammarData.Grammar;
    private static readonly Automaton s_automaton = GrammarData.Automaton;
    private static readonly LookaheadAnalysis s_lookahead = new(s_grammar, s_automaton);
    private static readonly GrammarFacts s_facts = GrammarFacts.Compute(s_grammar, s_automaton, s_lookahead);

    [Fact]
    public void The_data_comes_from_the_pinned_commit_and_the_pinned_generators()
    {
        string pinned = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "vendor", "postgresql", "PG_COMMIT")).Trim();
        Assert.Equal($"pg={pinned} bison=3.8.2 flex=2.6.4", s_grammar.File.Stamp);
    }

    [Fact]
    public void Gram_y_has_the_established_size()
    {
        Assert.Equal(20077, s_facts.GramYLines);
        Assert.Equal(743, s_facts.Nonterminals);
        Assert.Equal(3477, s_facts.Rules);
        Assert.Equal(499, s_facts.Keywords);
        Assert.Equal(59, s_facts.PrecUses);
        Assert.Equal(["UIDENT", "USCONST", "DOT_DOT"], s_facts.UnusedTokens);
    }

    [Fact]
    public void The_automaton_has_the_established_shape()
    {
        Assert.Equal(6574, s_facts.States);
        Assert.Equal(2948, s_facts.ConsistentStates);
        Assert.Equal(3626, s_facts.LookaheadStates);
        Assert.Equal(1238, s_facts.LookaheadStatesWithDefaultReduction);
        Assert.Equal(1455, s_facts.Resolutions);
        Assert.Equal(643, s_facts.ResolvedAsReduce);
        Assert.Equal(631, s_facts.ResolvedAsShift);
        Assert.Equal(181, s_facts.ResolvedAsError);
        Assert.Equal(200, s_facts.InitDepth);
        Assert.Equal(10000, s_facts.MaxDepth);
    }

    [Fact]
    public void Every_explicit_error_entry_of_the_tables_is_a_nonassoc_resolution()
    {
        int entries = s_automaton.States.Sum(static state => state.ExplicitErrors.Count);
        Assert.Equal(181, entries);
        Assert.All(
            s_automaton.Resolutions.Where(static resolution => resolution.Kind == ResolutionKind.Error),
            static resolution => Assert.Contains(resolution.Token, s_automaton.States[resolution.State].ExplicitErrors));
    }

    [Fact]
    public void Thirty_four_consistent_states_reduce_an_empty_rule()
    {
        Assert.Equal(34, s_facts.ConsistentEpsilonStates.Count);

        // The nonterminals the design names (syntax-tree.md 3.7).
        ILookup<string, int> byNonterminal = s_facts.ConsistentEpsilonStates.ToLookup(state => s_grammar.Rules[s_automaton.States[state].DefaultReduction].Lhs.Name);
        Assert.Equal(12, byNonterminal["ConstraintAttributeSpec"].Count());
        Assert.Equal(5, byNonterminal["opt_indirection"].Count());
        Assert.Equal(3, byNonterminal["OptRoleList"].Count());
        Assert.Equal(3, byNonterminal["ColQualList"].Count());
        Assert.Single(byNonterminal["routine_body_stmt_list"]);
        Assert.Equal(2, byNonterminal["OptSchemaEltList"].Count());
        Assert.Equal(12, byNonterminal.Count);

        // The one on the main nesting cycle: after "( a_expr )" the empty opt_indirection is pushed before the next
        // token is read, which is where 9,994 parentheses exhaust the stack.
        LrState afterParens = s_automaton.States[3387];
        Assert.Contains(3387, s_facts.ConsistentEpsilonStates);
        Assert.Equal("c_expr: '(' a_expr ')' opt_indirection", s_grammar.Rules[Assert.Single(afterParens.Kernel).Rule].ToString());
        Assert.Equal(LookaheadStatus.Empty, s_lookahead.AtReduction(3387));
    }

    [Fact]
    public void The_rules_reduced_in_both_kinds_of_state_include_the_ones_the_plan_names()
    {
        Assert.Equal(183, s_facts.RulesReducedInBothKindsOfState.Count);
        string[] rules = [.. s_facts.RulesReducedInBothKindsOfState.Select(static rule => s_grammar.Rules[rule].ToString())];
        Assert.Contains("RoleId: RoleSpec", rules);
        Assert.Contains("OptSchemaEltList: %empty", rules);
        Assert.Contains("ColQualList: %empty", rules);
        Assert.Contains("ConstraintAttributeSpec: %empty", rules);
    }

    [Fact]
    public void Gram_y_has_the_established_check_sites()
    {
        Assert.Equal(89, s_facts.ErrorSites);
        Assert.Equal(5, s_facts.YyerrorSites);
        Assert.Equal(94, s_facts.CheckSites);
        Assert.Equal(4, s_facts.WarningSites);
        Assert.Equal(1, s_facts.InternalErrorSites);

        // The five parser_yyerror checks (syntax-tree.md 3.8), and bison's own error function.
        string[] yyerror = [.. s_grammar.File.CheckSites.Where(static site => site.Kind == "yyerror").Select(site => site.Function ?? s_grammar.Rules[site.Rule].Lhs.Name).Order(StringComparer.Ordinal)];
        Assert.Equal(["TriggerEvents", "base_yyerror", "check_func_name", "check_indirection", "check_qualified_name", "makeColumnRef"], yyerror);
        Assert.All(s_grammar.File.CheckSites.Where(static site => site.Kind == "WARNING"), static site => Assert.Equal("GLOBAL is deprecated in temporary table creation", site.Message));
    }

    [Fact]
    public void Every_check_site_has_a_message_and_belongs_to_a_rule_or_a_helper()
    {
        Assert.All(s_grammar.File.CheckSites, static site =>
        {
            Assert.NotEqual("", site.Message);
            Assert.True(site.Rule >= 2 ^ site.Function is not null, $"gram.y:{site.Line}");
        });

        // A helper with a site raises, and every rule that calls it is flagged.
        foreach (HelperInfo helper in s_grammar.File.Helpers)
        {
            bool hasSite = s_grammar.File.CheckSites.Any(site => site.Function == helper.Name && site.Kind != "WARNING");
            Assert.True(!hasSite || helper.Raises, helper.Name);
        }

        Assert.All(
            s_grammar.SourceRules.Where(static rule => rule.Info.Calls.Any(static call => s_grammar.File.Helpers.Any(helper => helper.Name == call && helper.Raises))),
            static rule => Assert.True(rule.CanRaise, rule.ToString()));
        Assert.DoesNotContain(s_grammar.SourceRules, static rule => rule.Info.Flags.HasFlag(ActionFlags.UnreviewedCall));
    }

    [Fact]
    public void The_report_and_the_tables_describe_the_same_automaton()
    {
        // Every state, every terminal: the action the report prints is the one yacc.c takes with the tables.
        s_automaton.VerifyAgainstTables(s_grammar);
    }

    [Fact]
    public void Keyword_tokens_carry_their_keyword()
    {
        GrammarSymbol select = s_grammar.Symbol("SELECT");
        Assert.Equal(new Keyword("select", "SELECT", Pg.Syntax.GrammarTools.KeywordCategory.Reserved, BareLabel: true), select.Keyword);
        Assert.Equal(499, s_grammar.Terminals.Count(static symbol => symbol.Keyword is not null));
        Assert.Null(s_grammar.Symbol("NOT_LA").Keyword);
    }

    [Fact]
    public void A_reduction_after_a_shift_in_a_consistent_state_has_no_lookahead()
    {
        // opt_float: '(' Iconst ')' is reduced right after ')' is shifted: its check fires before the next token
        // is read (plan: Trigger policy).
        GrammarRule optFloat = s_grammar.SourceRules.Single(static rule => rule.ToString() == "opt_float: '(' Iconst ')'");
        Assert.Equal(LookaheadStatus.Empty, s_lookahead.ForRule(optFloat.Index));

        // A binary operator is only reduced once the token after its right operand is known.
        GrammarRule plus = s_grammar.SourceRules.Single(static rule => rule.ToString() == "a_expr: a_expr '+' a_expr");
        Assert.Equal(LookaheadStatus.Read, s_lookahead.ForRule(plus.Index));

        // A rule can end both ways: after NULLS FIRST nothing more is read, after an empty opt_nulls_order the
        // lookahead was needed to see that it is empty.
        GrammarRule sortBy = s_grammar.SourceRules.Single(static rule => rule.ToString() == "sortby: a_expr USING qual_all_Op opt_nulls_order");
        Assert.Equal(LookaheadStatus.Both, s_lookahead.ForRule(sortBy.Index));
    }

    [Fact]
    public void TriggerEvents_is_reduced_with_and_without_a_lookahead()
    {
        // After OR INSERT the rule is reduced without reading on; after OR UPDATE the parser has looked for OF
        // (syntax-tree.md 3.8, TV-010 and TV-060). So the trigger of its check depends on the call site.
        GrammarRule rule = s_grammar.SourceRules.Single(static rule => rule.ToString() == "TriggerEvents: TriggerEvents OR TriggerOneEvent");
        Assert.True(rule.Info.Flags.HasFlag(ActionFlags.CallsYyerror));
        Assert.Equal(LookaheadStatus.Both, s_lookahead.ForRule(rule.Index));

        ReductionSite site = Assert.Single(s_lookahead.SitesByRule[rule.Index]);
        Assert.Equal(5239, site.State);
        var callSites = s_lookahead.EnteringReductions(site.State).ToDictionary(entering => s_grammar.Rules[entering.Rule].ToString(), entering => s_lookahead.AtReduction(entering.FromState));
        Assert.Equal(
            new Dictionary<string, LookaheadStatus>
            {
                ["TriggerOneEvent: INSERT"] = LookaheadStatus.Empty,
                ["TriggerOneEvent: DELETE_P"] = LookaheadStatus.Empty,
                ["TriggerOneEvent: TRUNCATE"] = LookaheadStatus.Empty,
                ["TriggerOneEvent: UPDATE"] = LookaheadStatus.Read,
                ["TriggerOneEvent: UPDATE OF columnList"] = LookaheadStatus.Read,
            },
            callSites);
    }

    [Fact]
    public void A_state_with_several_reductions_has_bisons_default()
    {
        // syntax-tree.md 3.8: on an erroneous lookahead, state 952 completes select_no_parens (insertSelectOptions
        // runs), and state 4312 completes qualified_name (check_qualified_name runs).
        Assert.Equal("select_no_parens: select_clause sort_clause", s_grammar.Rules[s_automaton.States[952].DefaultReduction].ToString());
        Assert.Equal("qualified_name: ColId indirection", s_grammar.Rules[s_automaton.States[4312].DefaultReduction].ToString());
        Assert.Equal(["'('"], s_automaton.States[4312].Reductions.Keys.Select(static token => s_grammar.Symbols[token].Name));
    }

    [Fact]
    public void The_reports_are_complete()
    {
        var reports = new GrammarReports(s_grammar, s_automaton, s_lookahead);
        Dictionary<string, string> all = reports.All().ToDictionary(static report => report.Name, static report => report.Content);
        Assert.Equal(182, Lines(all["explicit-errors.tsv"]));       // a header and the 181 entries
        Assert.Equal(35, Lines(all["epsilon-states.tsv"]));
        Assert.Equal(184, Lines(all["rules-in-both-kinds-of-state.tsv"]));
        Assert.Equal(101, Lines(all["check-sites.tsv"]));
        Assert.Contains("\n952\t", all["multi-reduce-states.tsv"], StringComparison.Ordinal);
        Assert.Contains("\n4312\t", all["multi-reduce-states.tsv"], StringComparison.Ordinal);

        // Every rule that can raise has a trigger row, and so has every empty rule.
        string policies = all["trigger-policies.tsv"];
        Assert.All(
            s_grammar.SourceRules.Where(static rule => rule.Rhs.Count == 0 || rule.Info.Flags.HasFlag(ActionFlags.RaisesError)),
            rule => Assert.Contains($"\n{rule.Index}\t", policies, StringComparison.Ordinal));

        static int Lines(string text) => text.AsSpan().Count('\n');
    }

    [Fact]
    public void Left_recursion_and_keyword_overlaps_show_as_LL1_conflicts()
    {
        var analysis = new Ll1Analysis(s_grammar);
        var conflicts = analysis.Conflicts().ToList();

        // stmtmulti: stmtmulti ';' toplevel_stmt | toplevel_stmt
        Assert.Contains(conflicts, static conflict => conflict.Nonterminal.Name == "stmtmulti" && conflict.Alternatives.Count == 2);

        // After CREATE the statement is not decided: 36 alternatives of stmt start with it.
        (_, IReadOnlyList<GrammarRule> create, _) = Assert.Single(conflicts, static conflict => conflict.Nonterminal.Name == "stmt" && conflict.Tokens.Any(static token => token.Name == "CREATE"));
        Assert.Equal(36, create.Count);

        // No conflict in the keyword lists themselves: every keyword is in exactly one category.
        Assert.DoesNotContain(conflicts, static conflict => conflict.Nonterminal.Name.EndsWith("_keyword", StringComparison.Ordinal));
        Assert.True(analysis.IsNullable(s_grammar.Symbol("opt_indirection")));
        Assert.Contains(s_grammar.Symbol("SELECT"), analysis.First(s_grammar.Symbol("SelectStmt")));
        Assert.Contains(s_grammar.Symbol("$end"), analysis.Follow(s_grammar.Symbol("stmtmulti")));
    }
}
