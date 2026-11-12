namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>Whether bison has read the lookahead token when it reduces (plan: Trigger policy).</summary>
[Flags]
public enum LookaheadStatus
{
    None = 0,

    /// <summary>No lookahead has been read: the last token lexed is the last one shifted (<c>Trigger.LastShifted</c>).</summary>
    Empty = 1,

    /// <summary>The lookahead has been read (<c>Trigger.Lookahead</c>).</summary>
    Read = 2,

    /// <summary>It depends on how the parser got into the state.</summary>
    Both = Empty | Read,
}

/// <summary>A place where a rule is reduced: the state, and what is known about the lookahead there.</summary>
public readonly record struct ReductionSite(int State, int Rule, LookaheadStatus Lookahead, bool StateIsConsistent);

/// <summary>
/// For every reduction of the automaton, whether the lookahead has been read at that moment. This decides the order
/// of an action check and a lexer error in the next token, and which token <c>parser_yyerror</c> and
/// <c>memory exhausted</c> name (syntax-tree.md 3.7 and 3.8).
/// </summary>
/// <remarks>
/// A state that reads a lookahead always has one when it reduces. A consistent state reduces without reading: the
/// lookahead is present only if it was read before the state was entered. A state entered by a shift has none; a
/// state entered by a goto has whatever the reduction before it had. That makes the answer a fixed point over the
/// automaton's reductions and gotos.
/// </remarks>
public sealed class LookaheadAnalysis
{
    private readonly LookaheadStatus[] _onEntry;
    private readonly List<int>[] _predecessors;
    private readonly ILookup<int, (int FromState, int Rule)> _entering;

    public LookaheadAnalysis(Grammar grammar, Automaton automaton)
    {
        Grammar = grammar;
        Automaton = automaton;
        BisonTables t = grammar.Tables;
        int states = automaton.States.Count;

        _predecessors = new List<int>[states];
        for (int s = 0; s < states; s++)
        {
            _predecessors[s] = [];
        }

        foreach (LrState state in automaton.States)
        {
            foreach (int target in state.Shifts.Values.Concat(state.Gotos.Values))
            {
                _predecessors[target].Add(state.Number);
            }
        }

        // The gotos each reduction can lead to: reducing rule r in state q exposes a state p that lies |r| transitions
        // back, and enters goto(p, lhs(r)).
        var edges = new List<(int From, int Rule, int To)>();
        foreach (LrState state in automaton.States)
        {
            foreach (int rule in state.ReducedRules)
            {
                foreach (int exposed in StatesBelow(state.Number, t.R2[rule]))
                {
                    if (rule != 1 && automaton.States[exposed].Gotos.TryGetValue(t.R1[rule], out int target))
                    {
                        edges.Add((state.Number, rule, target));
                    }
                }
            }
        }

        // The lookahead on entry: a shift leaves none; a goto inherits it from the reducing state.
        _onEntry = new LookaheadStatus[states];
        _onEntry[0] = LookaheadStatus.Empty;
        foreach (LrState state in automaton.States)
        {
            if (state.Number != 0 && t.IsTerminal(t.Stos[state.Number]))
            {
                _onEntry[state.Number] = LookaheadStatus.Empty;
            }
        }

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach ((int from, _, int to) in edges)
            {
                LookaheadStatus atReduction = AtReduction(from);
                if ((_onEntry[to] | atReduction) != _onEntry[to])
                {
                    _onEntry[to] |= atReduction;
                    changed = true;
                }
            }
        }

        var sites = new List<ReductionSite>();
        foreach (LrState state in automaton.States)
        {
            foreach (int rule in state.ReducedRules.Order())
            {
                sites.Add(new ReductionSite(state.Number, rule, AtReduction(state.Number), state.IsConsistent));
            }
        }

        Sites = sites;
        SitesByRule = sites.ToLookup(static site => site.Rule);
        _entering = edges.Distinct().ToLookup(static edge => edge.To, static edge => (edge.From, edge.Rule));
    }

    public Grammar Grammar { get; }

    public Automaton Automaton { get; }

    /// <summary>Every (state, rule) pair in which the automaton reduces.</summary>
    public IReadOnlyList<ReductionSite> Sites { get; }

    public ILookup<int, ReductionSite> SitesByRule { get; }

    /// <summary>What is known about the lookahead when the parser is in the state and about to act.</summary>
    public LookaheadStatus OnEntry(int state) => _onEntry[state];

    /// <summary>What is known about the lookahead when the state reduces.</summary>
    public LookaheadStatus AtReduction(int state) => Automaton.States[state].IsConsistent ? _onEntry[state] : LookaheadStatus.Read;

    /// <summary>The union of the lookahead status over every state that reduces the rule; None if no state does.</summary>
    public LookaheadStatus ForRule(int rule) => SitesByRule[rule].Aggregate(LookaheadStatus.None, static (status, site) => status | site.Lookahead);

    /// <summary>The states from which <paramref name="length"/> transitions lead to <paramref name="state"/>.</summary>
    public IReadOnlyCollection<int> StatesBelow(int state, int length)
    {
        var current = new HashSet<int> { state };
        for (int i = 0; i < length; i++)
        {
            var next = new HashSet<int>();
            foreach (int s in current)
            {
                next.UnionWith(_predecessors[s]);
            }

            current = next;
        }

        return current;
    }

    /// <summary>
    /// The reductions after which a goto enters <paramref name="state"/>: the rule and the state that reduces it.
    /// These are the "call sites" of a state whose lookahead depends on the context (plan: Trigger policy).
    /// </summary>
    public IEnumerable<(int FromState, int Rule)> EnteringReductions(int state) => _entering[state];

    /// <summary>The states with a transition into <paramref name="state"/>.</summary>
    public IReadOnlyList<int> Predecessors(int state) => _predecessors[state];
}
