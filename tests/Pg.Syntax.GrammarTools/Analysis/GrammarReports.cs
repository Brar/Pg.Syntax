using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>
/// The analysis reports of GrammarTools (plan: Verification 2; syntax-tree.md 3.7 and 3.8): what the hand-written
/// parser must know about bison's automaton. <c>OracleRunner grammar report</c> writes them to artifacts/grammar;
/// they are derived data and are not committed.
/// </summary>
public sealed class GrammarReports(Grammar grammar, Automaton automaton, LookaheadAnalysis lookahead)
{
    private readonly BisonTables _t = grammar.Tables;

    /// <summary>Every report as (file name, content).</summary>
    public IEnumerable<(string Name, string Content)> All()
    {
        yield return ("facts.txt", GrammarFacts.Compute(grammar, automaton, lookahead).Describe(grammar));
        yield return ("check-sites.tsv", CheckSites());
        yield return ("trigger-policies.tsv", TriggerPolicies());
        yield return ("context-dependent-reductions.tsv", ContextDependentReductions());
        yield return ("epsilon-states.tsv", EpsilonStates());
        yield return ("rules-in-both-kinds-of-state.tsv", RulesInBothKindsOfState());
        yield return ("explicit-errors.tsv", ExplicitErrors());
        yield return ("multi-reduce-states.tsv", MultiReduceStates());
        yield return ("conflict-states.tsv", ConflictStates());
        yield return ("ll1-conflicts.tsv", new Ll1Analysis(grammar).Report());
    }

    /// <summary>The trigger of a reduction, in the plan's words.</summary>
    public static string Trigger(LookaheadStatus status) => status switch
    {
        LookaheadStatus.Empty => "LastShifted",
        LookaheadStatus.Read => "Lookahead",
        LookaheadStatus.Both => "depends-on-context",
        _ => "never-reduced",
    };

    /// <summary>A state's kernel items, readable: <c>a_expr: a_expr • '+' a_expr</c>.</summary>
    public string Kernel(LrState state, int limit = 6)
    {
        IEnumerable<string> items = state.Kernel.Take(limit).Select(item =>
        {
            GrammarRule rule = grammar.Rules[item.Rule];
            IEnumerable<string> symbols = rule.Rhs.Select(static symbol => symbol.Name);
            return $"{rule.Lhs.Name}: {string.Join(' ', symbols.Take(item.Dot).Append("•").Concat(symbols.Skip(item.Dot)))}";
        });
        return string.Join(" ; ", items) + (state.Kernel.Count > limit ? $" ; … ({state.Kernel.Count} items)" : "");
    }

    /// <summary>
    /// The helpers a rule's action reaches that can raise or warn, with the path to each: the check sites are
    /// enumerated as (production × helper call) (syntax-tree.md 3.8).
    /// </summary>
    public IEnumerable<(CheckSite Site, string Path)> SitesOf(GrammarRule rule)
    {
        foreach (CheckSite site in grammar.File.CheckSites.Where(site => site.Rule == rule.Index))
        {
            yield return (site, "");
        }

        var helpers = grammar.File.Helpers.ToDictionary(static helper => helper.Name, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<(string Name, string Path)>(rule.Info.Calls.Where(helpers.ContainsKey).Select(static call => (call, call)));
        while (pending.TryDequeue(out (string Name, string Path) item))
        {
            if (!seen.Add(item.Name))
            {
                continue;
            }

            foreach (CheckSite site in grammar.File.CheckSites.Where(site => site.Function == item.Name))
            {
                yield return (site, item.Path);
            }

            foreach (string call in helpers[item.Name].Calls.Where(helpers.ContainsKey))
            {
                pending.Enqueue((call, item.Path + " > " + call));
            }
        }
    }

    private string CheckSites()
    {
        var text = new StringBuilder("line\tkind\towner\tsqlstate\tposition\tmessage\tdetail\thint\treached from rules\n");
        foreach (CheckSite site in grammar.File.CheckSites)
        {
            string owner = site.Function ?? Describe(site.Rule);
            IEnumerable<int> rules = site.Function is null
                ? [site.Rule]
                : grammar.SourceRules.Where(rule => SitesOf(rule).Any(reached => reached.Site == site)).Select(static rule => rule.Index);
            Row(text, site.Line, site.Kind, owner, site.ErrorCode ?? "", site.Position ?? "", site.Message, site.Detail ?? "", site.Hint ?? "", string.Join(' ', rules));
        }

        return text.ToString();
    }

    /// <summary>
    /// Per rule that reports something or pushes an empty symbol: in which states it is reduced and whether the
    /// lookahead has been read there. One row per (rule, site), so a helper reached from several rules has a row each.
    /// </summary>
    private string TriggerPolicies()
    {
        var text = new StringBuilder("rule\tgram.y line\tproduction\twhat\tvia helpers\ttrigger\tLastShifted in states\tLookahead in states\tdepends-on-context in states\n");
        foreach (GrammarRule rule in grammar.SourceRules)
        {
            var what = new List<(string What, string Path)>();
            foreach ((CheckSite site, string path) in SitesOf(rule))
            {
                what.Add(($"{site.Kind} gram.y:{site.Line} {site.Message}", path));
            }

            if (rule.Rhs.Count == 0)
            {
                what.Add(("empty rule (pushes a state)", ""));
            }

            if (what.Count == 0)
            {
                continue;
            }

            ReductionSite[] sites = [.. lookahead.SitesByRule[rule.Index]];
            string States(LookaheadStatus status) => string.Join(' ', sites.Where(site => site.Lookahead == status).Select(static site => site.State));
            foreach ((string item, string path) in what)
            {
                Row(text, rule.Index, rule.Line, rule, item, path, Trigger(lookahead.ForRule(rule.Index)), States(LookaheadStatus.Empty), States(LookaheadStatus.Read), States(LookaheadStatus.Both));
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The call sites of every reduction whose lookahead depends on the context: a consistent state entered by a
    /// goto has the lookahead of the reduction before it. One row per (state, entering reduction).
    /// </summary>
    private string ContextDependentReductions()
    {
        var text = new StringBuilder("state\trule\tproduction\tflags\ttrigger here\tafter rule\tafter production\treduced in state\n");
        foreach (ReductionSite site in lookahead.Sites.Where(static site => site.Lookahead == LookaheadStatus.Both))
        {
            foreach ((int from, int rule) in lookahead.EnteringReductions(site.State).OrderBy(static entering => entering.Rule).ThenBy(static entering => entering.FromState))
            {
                Row(
                    text, site.State, site.Rule, grammar.Rules[site.Rule], grammar.Rules[site.Rule].Info.Flags, Trigger(lookahead.AtReduction(from)),
                    rule, grammar.Rules[rule], from);
            }
        }

        return text.ToString();
    }

    private string EpsilonStates()
    {
        var text = new StringBuilder("state\trule\tproduction\tlookahead at the reduction\tkernel\n");
        foreach (LrState state in automaton.States.Where(state => state.IsConsistent && !state.Accepts && _t.R2[state.DefaultReduction] == 0))
        {
            Row(text, state.Number, state.DefaultReduction, grammar.Rules[state.DefaultReduction], Trigger(lookahead.AtReduction(state.Number)), Kernel(state));
        }

        return text.ToString();
    }

    private string RulesInBothKindsOfState()
    {
        var text = new StringBuilder("rule\tgram.y line\tproduction\tflags\ttrigger\tconsistent states\tlookahead states\n");
        foreach (GrammarRule rule in grammar.SourceRules)
        {
            ReductionSite[] sites = [.. lookahead.SitesByRule[rule.Index]];
            if (sites.Any(static site => site.StateIsConsistent) && sites.Any(static site => !site.StateIsConsistent))
            {
                Row(
                    text, rule.Index, rule.Line, rule, rule.Info.Flags, Trigger(lookahead.ForRule(rule.Index)),
                    string.Join(' ', sites.Where(static site => site.StateIsConsistent).Select(static site => site.State)),
                    string.Join(' ', sites.Where(static site => !site.StateIsConsistent).Select(static site => site.State)));
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The %nonassoc error entries. A parser that merely stopped its operator loop at such a token would let the
    /// enclosing constructs complete, and their checks would run before the syntax error (syntax-tree.md 3.8).
    /// The last column lists those checks: the rules with a check that bison's default reductions reach from the
    /// entry's state.
    /// </summary>
    private string ExplicitErrors()
    {
        var text = new StringBuilder("state\ttoken\trule not reduced\tproduction\treason\tkernel\tcheck-bearing productions above\n");
        var cache = new Dictionary<(int State, int Rule), string>();
        foreach (ConflictResolution resolution in automaton.Resolutions.Where(static resolution => resolution.Kind == ResolutionKind.Error))
        {
            if (!cache.TryGetValue((resolution.State, resolution.Rule), out string? above))
            {
                above = string.Join(" | ", ChecksAbove(resolution.State, resolution.Rule).Select(rule => $"{rule.Index} {rule}"));
                cache.Add((resolution.State, resolution.Rule), above);
            }

            Row(
                text, resolution.State, grammar.Symbols[resolution.Token], resolution.Rule, grammar.Rules[resolution.Rule], resolution.Reason,
                Kernel(automaton.States[resolution.State], 3), above);
        }

        return text.ToString();
    }

    /// <summary>
    /// The rules with a check that are reduced when, in <paramref name="state"/>, <paramref name="rule"/> is reduced
    /// and every state after it takes its default reduction, in any context. This is what completes when a parser
    /// treats the lookahead as "not mine" instead of reporting it.
    /// </summary>
    public IReadOnlyList<GrammarRule> ChecksAbove(int state, int rule)
    {
        var checks = new SortedSet<int>();
        var visited = new HashSet<int>();
        var pending = new Queue<(int State, int Rule)>();
        pending.Enqueue((state, rule));
        while (pending.TryDequeue(out (int State, int Rule) item))
        {
            if (grammar.Rules[item.Rule].CanRaise)
            {
                checks.Add(item.Rule);
            }

            foreach (int exposed in lookahead.StatesBelow(item.State, _t.R2[item.Rule]))
            {
                if (item.Rule != 1 && automaton.States[exposed].Gotos.TryGetValue(_t.R1[item.Rule], out int target) && visited.Add(target)
                    && automaton.States[target].DefaultReduction is not 0 and int next)
                {
                    pending.Enqueue((target, next));
                }
            }
        }

        return [.. checks.Select(index => grammar.Rules[index])];
    }

    /// <summary>
    /// The states that can reduce more than one rule, where at least one of them has a check. On an erroneous
    /// lookahead the parser must complete the construct of bison's default reduction, because that decides which
    /// checks run before the syntax error (syntax-tree.md 3.8).
    /// </summary>
    private string MultiReduceStates()
    {
        var text = new StringBuilder("state\tdefault reduction\tother reductions (rule on tokens)\tkernel\n");
        foreach (LrState state in automaton.States)
        {
            int[] rules = [.. state.ReducedRules];
            if (rules.Length < 2 || !rules.Any(rule => grammar.Rules[rule].CanRaise))
            {
                continue;
            }

            IEnumerable<string> others = state.Reductions.GroupBy(static pair => pair.Value)
                .Select(group => $"{Describe(group.Key)} on {string.Join(' ', group.Select(pair => grammar.Symbols[pair.Key].Name))}");
            Row(text, state.Number, state.DefaultReduction == 0 ? "(none: error)" : Describe(state.DefaultReduction), string.Join(" | ", others), Kernel(state, 4));
        }

        return text.ToString();
    }

    /// <summary>The states in which precedence resolved a shift/reduce conflict, with the resolutions grouped.</summary>
    private string ConflictStates()
    {
        var text = new StringBuilder("state\trule\tproduction\tshift on\treduce on\terror on\tkernel\n");
        foreach (LrState state in automaton.States.Where(static state => state.Resolutions.Count > 0))
        {
            foreach (IGrouping<int, ConflictResolution> group in state.Resolutions.GroupBy(static resolution => resolution.Rule))
            {
                string Tokens(ResolutionKind kind) => string.Join(' ', group.Where(resolution => resolution.Kind == kind).Select(resolution => grammar.Symbols[resolution.Token].Name));
                Row(text, state.Number, group.Key, grammar.Rules[group.Key], Tokens(ResolutionKind.Shift), Tokens(ResolutionKind.Reduce), Tokens(ResolutionKind.Error), Kernel(state, 2));
            }
        }

        return text.ToString();
    }

    private string Describe(int rule) => string.Create(CultureInfo.InvariantCulture, $"{rule} {grammar.Rules[rule]}");

    internal static void Row(StringBuilder text, params object[] cells)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            if (i > 0)
            {
                text.Append('\t');
            }

            text.Append(Convert.ToString(cells[i], CultureInfo.InvariantCulture)?.Replace('\t', ' ').Replace('\n', ' '));
        }

        text.Append('\n');
    }
}
