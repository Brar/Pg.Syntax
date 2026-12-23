namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>A generated input with what the grammar oracle predicts for it.</summary>
/// <param name="Origin">Where it comes from, for the golden file: a state and token, a keyword and position, or a cycle.</param>
/// <param name="Sentence">The base tokens the parser sees.</param>
/// <param name="Text">The SQL text.</param>
/// <param name="Prediction">The grammar oracle's result; only the real oracle's result is ever recorded.</param>
public sealed record GeneratedInput(string Origin, Sentence Sentence, string Text, LalrResult Prediction);

/// <summary>
/// The LR-state error suite (oracle.md 6.4): for every state that reads a lookahead, inputs that bring the parser
/// into the state and then show it one representative of every kind of token. Together they exercise every point
/// at which bison can detect a syntax error, and every default reduction it makes before.
/// </summary>
/// <remarks>
/// <para>
/// A combination is (state, what the state does with the token, kind of token). What a state does is: shift,
/// reduce a particular rule, report an error, or report a %nonassoc error. All shifts count as one, because a
/// keyword that is shifted has a target state of its own; taken apart they would give 610,000 inputs.
/// </para>
/// <para>
/// The kinds of token, per state: IDENT, ICONST, SCONST, <c>( ) , ;</c>, Op and the end of input each by
/// itself; the five keywords the lookahead filter may replace and their <c>_LA</c> forms each by itself where the
/// state does not simply reject them; the keywords by category where the state treats keywords differently, and
/// by label kind too where it tells bare labels apart; all other tokens together.
/// </para>
/// <para>
/// An input is kept if the grammar oracle, run on the tokens its text really lexes to, consults a combination that
/// no earlier input reached.
/// </para>
/// </remarks>
public sealed class LrStateSuite
{
    private static readonly string[] s_ownKind = ["IDENT", "ICONST", "SCONST", "'('", "')'", "','", "';'", "Op", "$end"];

    private readonly Grammar _grammar;
    private readonly Automaton _automaton;
    private readonly BisonTables _t;
    private readonly MinimalYields _yields;
    private readonly BaseTokenFilter _filter;
    private readonly TokenRealizer _realizer;
    private readonly LalrSimulator _simulator;
    private readonly bool[] _realizable;    // per terminal: some text produces it
    private readonly int[]?[] _kinds;       // per lookahead state and terminal: the kind, an index into _kindNames
    private readonly List<string> _kindNames = [];
    private readonly (GrammarSymbol Symbol, int From)?[] _parent;
    private (GrammarSymbol Symbol, int From)?[]? _unfiltered;

    public LrStateSuite(Grammar grammar, Automaton automaton)
    {
        _grammar = grammar;
        _automaton = automaton;
        _t = grammar.Tables;
        _yields = new MinimalYields(grammar);
        _filter = new BaseTokenFilter(grammar);
        _realizer = new TokenRealizer(grammar);
        _simulator = new LalrSimulator(grammar);
        _realizable = [.. grammar.Terminals.Select(symbol => symbol.Number == BisonTables.EndSymbol || _realizer.CanRealize([symbol.Number]))];
        _kinds = new int[]?[_t.StateCount];
        foreach (LrState state in automaton.States.Where(static state => !state.IsConsistent))
        {
            _kinds[state.Number] = Kinds(state.Number);
        }

        _parent = CheapestPaths(static _ => true);
    }

    /// <summary>
    /// The cheapest way into every state: Dijkstra over shifts and gotos, a nonterminal costing its shortest yield.
    /// </summary>
    private (GrammarSymbol Symbol, int From)?[] CheapestPaths(Func<GrammarSymbol, bool> allowed)
    {
        var parent = new (GrammarSymbol, int)?[_t.StateCount];
        int[] cost = new int[_t.StateCount];
        Array.Fill(cost, int.MaxValue);
        cost[0] = 0;
        var queue = new PriorityQueue<int, (int Cost, int State)>();
        queue.Enqueue(0, (0, 0));
        var done = new bool[_t.StateCount];
        while (queue.TryDequeue(out int state, out _))
        {
            if (done[state])
            {
                continue;
            }

            done[state] = true;
            LrState from = _automaton.States[state];
            foreach ((int symbol, int target) in from.Shifts.Concat(from.Gotos).OrderBy(static pair => pair.Key))
            {
                GrammarSymbol via = _grammar.Symbols[symbol];
                if (!allowed(via) || (!via.IsTerminal && !_yields.IsUsable(via)))
                {
                    continue;
                }

                int next = cost[state] + _yields.Length(via);
                if (next < cost[target])
                {
                    cost[target] = next;
                    parent[target] = (via, state);
                    queue.Enqueue(target, (next, target));
                }
            }
        }

        return parent;
    }

    /// <summary>The number of (state, action, kind) combinations the suite aims at.</summary>
    public int Targets { get; private set; }

    /// <summary>
    /// Combinations left out because no text produces them: the lookahead filter decides between a keyword and its
    /// <c>_LA</c> form by the next token, so after WITH the token TIME never arrives.
    /// </summary>
    public int ExcludedByFilter { get; private set; }

    /// <summary>The aimed-at combinations no input reached, as readable text.</summary>
    public List<string> Unreached { get; } = [];

    /// <summary>Whether a path of usable symbols leads from state 0 into the state.</summary>
    public bool IsReachable(int state) => state == 0 || _parent[state] is not null;

    /// <summary>The symbols on the cheapest path from state 0 into the state.</summary>
    public List<GrammarSymbol> AccessPath(int state) =>
        Path(_parent, state) ?? throw new InvalidOperationException($"State {state} has no access path.");

    /// <summary>
    /// The cheapest path without a token that the lookahead filter makes, or null. Such a token needs a certain
    /// token behind it, so the cheapest path of all may have no text.
    /// </summary>
    public List<GrammarSymbol>? AccessPathWithoutFilterTokens(int state) =>
        Path(_unfiltered ??= CheapestPaths(symbol => !symbol.IsTerminal || _yields.FilterConstraint(symbol.Number) is not (_, true)), state);

    private static List<GrammarSymbol>? Path((GrammarSymbol Symbol, int From)?[] parent, int state)
    {
        var path = new List<GrammarSymbol>();
        for (int current = state; current != 0; current = parent[current]!.Value.From)
        {
            if (parent[current] is null)
            {
                return null;
            }

            path.Add(parent[current]!.Value.Symbol);
        }

        path.Reverse();
        return path;
    }

    /// <summary>Generates the suite: the inputs in state order.</summary>
    public List<GeneratedInput> Generate()
    {
        var inputs = new List<GeneratedInput>();
        var covered = new HashSet<(int State, int Action, int Kind)>();
        var consulted = new List<(int State, int Token)>();
        _simulator.OnLookahead = (state, token) => consulted.Add((state, token));
        Unreached.Clear();
        Targets = 0;
        ExcludedByFilter = 0;

        foreach (LrState state in _automaton.States.Where(static state => !state.IsConsistent))
        {
            if (state.Number != 0 && _parent[state.Number] is null)
            {
                Unreached.Add($"state {state.Number}: no access path");
                continue;
            }

            List<int>? prefix = _yields.Expand(AccessPath(state.Number), out _);
            if (prefix is null)
            {
                Unreached.Add($"state {state.Number}: its access path has no text that survives the lookahead filter");
                continue;
            }

            // One representative per (action, kind): the first terminal of that kind with that action.
            int[] kinds = _kinds[state.Number]!;
            var representatives = new SortedDictionary<(int Action, int Kind), int>();
            for (int token = 0; token < _t.TokenCount; token++)
            {
                if (_realizable[token])
                {
                    representatives.TryAdd((ActionKey(state.Number, token), kinds[token]), token);
                }
            }

            foreach (((int action, int kind), int token) in representatives)
            {
                // An _LA token is the keyword's text before one of its followers; the plain keyword stands alone.
                List<int> tokens = [.. prefix];
                if (token != BisonTables.EndSymbol)
                {
                    tokens.Add(token);
                    if (_yields.FilterConstraint(token) is (int[] followers, true))
                    {
                        tokens.Add(followers[0]);
                    }
                }

                Sentence written = _realizer.ToSentence(tokens);
                var sentence = new Sentence(written.Mode, _filter.Refilter(written.Tokens));
                if (!sentence.Tokens.SequenceEqual(written.Tokens))
                {
                    ExcludedByFilter++;     // the text lexes to other tokens: this token cannot follow this prefix
                    continue;
                }

                Targets++;
                var target = (state.Number, action, kind);
                if (covered.Contains(target))
                {
                    continue;
                }

                consulted.Clear();
                LalrResult prediction = _simulator.Parse([.. sentence.Tokens], _realizer.ModeToken(sentence.Mode));
                bool added = false;
                foreach ((int at, int seen) in consulted)
                {
                    if (_realizable[seen])
                    {
                        added |= covered.Add((at, ActionKey(at, seen), _kinds[at]![seen]));
                    }
                }

                if (added)
                {
                    string origin = $"state {state.Number} {_grammar.Symbols[token].Name} ({_kindNames[kind]})";
                    inputs.Add(new GeneratedInput(origin, sentence, _realizer.Realize(sentence.Tokens), prediction));
                }

                if (!covered.Contains(target))
                {
                    Unreached.Add($"state {state.Number}, {_grammar.Symbols[token].Name} ({_kindNames[kind]}): the parser does not consult it there after '{_realizer.Realize(sentence.Tokens)}'");
                }
            }
        }

        _simulator.OnLookahead = null;
        return inputs;
    }

    /// <summary>The kind of every terminal in a state (see the remarks of the class).</summary>
    private int[] Kinds(int state)
    {
        // How the state treats keywords: all alike, by category, or also by label kind.
        var actions = new Dictionary<(KeywordCategory Category, bool Bare), HashSet<int>>();
        foreach (GrammarSymbol symbol in _grammar.Terminals)
        {
            if (symbol.Keyword is Keyword keyword)
            {
                if (!actions.TryGetValue((keyword.Category, keyword.BareLabel), out HashSet<int>? set))
                {
                    actions.Add((keyword.Category, keyword.BareLabel), set = []);
                }

                set.Add(ActionKey(state, symbol.Number));
            }
        }

        bool uniform = actions.Values.SelectMany(static set => set).Distinct().Count() == 1;
        bool byLabel = actions.GroupBy(static pair => pair.Key.Category).Any(static category => category.Count() == 2 && !category.First().Value.SetEquals(category.Last().Value));

        int[] kinds = new int[_t.TokenCount];
        foreach (GrammarSymbol symbol in _grammar.Terminals)
        {
            bool rejected = ActionKey(state, symbol.Number) == 0;
            string name = s_ownKind.Contains(symbol.Name) ? symbol.Name
                : _yields.FilterConstraint(symbol.Number) is not null && !rejected ? symbol.Name
                : symbol.Keyword is null ? "other"
                : uniform ? "keyword"
                : byLabel ? $"{symbol.Keyword.Category}/{(symbol.Keyword.BareLabel ? "bare" : "as")}"
                : symbol.Keyword.Category.ToString();
            int kind = _kindNames.IndexOf(name);
            if (kind < 0)
            {
                kind = _kindNames.Count;
                _kindNames.Add(name);
            }

            kinds[symbol.Number] = kind;
        }

        return kinds;
    }

    /// <summary>What the state does with the token, as one number: 1 for any shift, a rule (negative), 0 for an error, or int.MinValue for a %nonassoc error.</summary>
    private int ActionKey(int state, int token)
    {
        int action = _t.Action(state, token, out bool explicitError);
        return explicitError ? int.MinValue : Math.Min(action, 1);
    }
}
