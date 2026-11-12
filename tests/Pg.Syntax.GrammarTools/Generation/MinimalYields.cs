namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>
/// The shortest derivations of the grammar (oracle.md 6.3, steps 1 to 3): the shortest terminal string of every
/// symbol, the shortest one that starts with a given terminal, and the cheapest sentential forms around every
/// nonterminal. Deterministic. A set of banned rules steers derivations away from rules whose checks always fail.
/// </summary>
public sealed class MinimalYields
{
    private const int Unreachable = int.MaxValue / 4;

    /// <summary>
    /// The weight of a terminal. An <c>_LA</c> token weighs one more, so among equally short yields the one without
    /// such tokens wins: they constrain what may follow.
    /// </summary>
    private const int TerminalWeight = 1024;

    private readonly Grammar _grammar;
    private readonly int _tokens;
    private readonly int[] _length;
    private readonly GrammarRule?[] _rule;
    private readonly int[] _firstOfShortest;    // first terminal of the shortest yield, or -1 if it is empty
    private readonly int[][] _lengthWithFirst;  // [nonterminal - tokens][terminal]
    private readonly int[][] _choiceWithFirst;  // rule index * 64 + position of the symbol that supplies the first terminal
    private readonly List<(GrammarRule Rule, int Position)>[] _occurrences;
    private readonly int[] _contextCost;
    private readonly (GrammarRule Rule, int Position)?[] _bestParent;
    private readonly Dictionary<int, (int[] Set, bool MustBeIn)> _filterConstraints = [];

    /// <param name="banned">Table indexes of rules that no derivation may use.</param>
    public MinimalYields(Grammar grammar, IReadOnlySet<int>? banned = null)
    {
        _grammar = grammar;
        _tokens = grammar.Tables.TokenCount;
        int symbols = grammar.Symbols.Count;
        GrammarRule[] rules = [.. grammar.SourceRules.Where(rule => banned is null || !banned.Contains(rule.Index))];

        // 1. The weight of the shortest yield, by fixed point. A rule is recorded only when it strictly improves its
        //    nonterminal, so the recorded derivations are well-founded.
        _length = new int[symbols];
        _rule = new GrammarRule?[symbols];
        for (int i = 0; i < symbols; i++)
        {
            _length[i] = i >= _tokens ? Unreachable : grammar.Symbols[i].Name.EndsWith("_LA", StringComparison.Ordinal) ? TerminalWeight + 1 : TerminalWeight;
        }

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (GrammarRule rule in rules)
            {
                int length = RhsLength(rule, 0);
                if (length < _length[rule.Lhs.Number])
                {
                    _length[rule.Lhs.Number] = length;
                    _rule[rule.Lhs.Number] = rule;
                    changed = true;
                }
            }
        }

        _firstOfShortest = new int[symbols];
        for (int i = 0; i < symbols; i++)
        {
            _firstOfShortest[i] = i < _tokens ? i : -2;
        }

        foreach (GrammarSymbol symbol in grammar.Nonterminals)
        {
            if (_length[symbol.Number] < Unreachable)
            {
                _firstOfShortest[symbol.Number] = FirstOfShortest(symbol);
            }
        }

        // 2. The same with a required first terminal.
        _lengthWithFirst = new int[symbols - _tokens][];
        _choiceWithFirst = new int[symbols - _tokens][];
        for (int i = 0; i < _lengthWithFirst.Length; i++)
        {
            _lengthWithFirst[i] = new int[_tokens];
            Array.Fill(_lengthWithFirst[i], Unreachable);
            _choiceWithFirst[i] = new int[_tokens];
        }

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (GrammarRule rule in rules)
            {
                int[] lengths = _lengthWithFirst[rule.Lhs.Number - _tokens];
                int[] choices = _choiceWithFirst[rule.Lhs.Number - _tokens];
                for (int position = 0; position < rule.Rhs.Count; position++)
                {
                    GrammarSymbol symbol = rule.Rhs[position];
                    int rest = RhsLength(rule, position + 1);
                    if (rest >= Unreachable)
                    {
                        break;
                    }

                    if (symbol.IsTerminal)
                    {
                        if (_length[symbol.Number] + rest < lengths[symbol.Number])
                        {
                            lengths[symbol.Number] = _length[symbol.Number] + rest;
                            choices[symbol.Number] = (rule.Index * 64) + position;
                            changed = true;
                        }
                    }
                    else
                    {
                        int[] inner = _lengthWithFirst[symbol.Number - _tokens];
                        for (int terminal = 0; terminal < _tokens; terminal++)
                        {
                            if (inner[terminal] + rest < lengths[terminal])
                            {
                                lengths[terminal] = inner[terminal] + rest;
                                choices[terminal] = (rule.Index * 64) + position;
                                changed = true;
                            }
                        }
                    }

                    if (_length[symbol.Number] != 0)
                    {
                        break;      // only empty symbols may come before the one that supplies the first terminal
                    }
                }
            }
        }

        // 3. The cheapest context of every nonterminal: Dijkstra from the start symbol.
        _occurrences = new List<(GrammarRule, int)>[symbols];
        for (int i = 0; i < symbols; i++)
        {
            _occurrences[i] = [];
        }

        foreach (GrammarRule rule in rules)
        {
            for (int position = 0; position < rule.Rhs.Count; position++)
            {
                if (!rule.Rhs[position].IsTerminal)
                {
                    _occurrences[rule.Rhs[position].Number].Add((rule, position));
                }
            }
        }

        _contextCost = new int[symbols];
        Array.Fill(_contextCost, Unreachable);
        _bestParent = new (GrammarRule, int)?[symbols];
        Start = grammar.Rules[1].Rhs[0];
        _contextCost[Start.Number] = 0;
        var queue = new PriorityQueue<int, (int Cost, int Number)>();
        queue.Enqueue(Start.Number, (0, Start.Number));
        var done = new bool[symbols];
        while (queue.TryDequeue(out int parent, out _))
        {
            if (done[parent])
            {
                continue;
            }

            done[parent] = true;
            foreach (GrammarRule rule in grammar.RulesOf(grammar.Symbols[parent]))
            {
                if (banned is not null && banned.Contains(rule.Index))
                {
                    continue;
                }

                for (int position = 0; position < rule.Rhs.Count; position++)
                {
                    GrammarSymbol child = rule.Rhs[position];
                    int cost = OccurrenceCost((rule, position));
                    if (!child.IsTerminal && cost < _contextCost[child.Number])
                    {
                        _contextCost[child.Number] = cost;
                        _bestParent[child.Number] = (rule, position);
                        queue.Enqueue(child.Number, (cost, child.Number));
                    }
                }
            }
        }

        foreach (List<(GrammarRule Rule, int Position)> list in _occurrences)
        {
            list.Sort((a, b) => OccurrenceCost(a).CompareTo(OccurrenceCost(b)) is not 0 and int c ? c : a.Rule.Index.CompareTo(b.Rule.Index));
        }

        // base_yylex's filter: an _LA token needs one of its followers next, and the plain keyword must not have one.
        AddFilter("NOT", "NOT_LA", "BETWEEN", "IN_P", "LIKE", "ILIKE", "SIMILAR");
        AddFilter("NULLS_P", "NULLS_LA", "FIRST_P", "LAST_P");
        AddFilter("WITH", "WITH_LA", "TIME", "ORDINALITY");
        AddFilter("WITHOUT", "WITHOUT_LA", "TIME");
        AddFilter("FORMAT", "FORMAT_LA", "JSON");

        void AddFilter(string plain, string lookahead, params string[] followers)
        {
            int[] set = [.. followers.Select(name => grammar.Symbol(name).Number)];
            _filterConstraints.Add(grammar.Symbol(plain).Number, (set, false));
            _filterConstraints.Add(grammar.Symbol(lookahead).Number, (set, true));
        }
    }

    /// <summary>The grammar's start symbol, <c>parse_toplevel</c>.</summary>
    public GrammarSymbol Start { get; }

    /// <summary>The number of terminals in the symbol's shortest yield.</summary>
    public int Length(GrammarSymbol symbol) => _length[symbol.Number] / TerminalWeight;

    /// <summary>The number of terminals in the shortest yield of the rule's right-hand side.</summary>
    public int Length(GrammarRule rule) => RhsLength(rule, 0) / TerminalWeight;

    /// <summary>Whether any sentence contains the nonterminal and the nonterminal derives a terminal string.</summary>
    public bool IsUsable(GrammarSymbol nonterminal) => _contextCost[nonterminal.Number] < Unreachable && _length[nonterminal.Number] < Unreachable;

    /// <summary>
    /// The followers that <c>base_yylex</c> requires after the terminal (an <c>_LA</c> token), or forbids (the plain
    /// keyword of such a token); null for every other terminal.
    /// </summary>
    public (int[] Set, bool MustBeIn)? FilterConstraint(int terminal) => _filterConstraints.TryGetValue(terminal, out (int[], bool) constraint) ? constraint : null;

    /// <summary>
    /// The shortest terminal string of a sentential form that survives <c>base_yylex</c>'s filter unchanged: after
    /// an <c>_LA</c> token comes one of its followers, after the plain keyword none of them.
    /// </summary>
    /// <param name="symbols">The sentential form.</param>
    /// <param name="openFollowers">
    /// If the string ends in an <c>_LA</c> token, the followers one of which must come next; otherwise null.
    /// </param>
    /// <returns>The terminals, or null if the form has no such string.</returns>
    public List<int>? Expand(IReadOnlyList<GrammarSymbol> symbols, out int[]? openFollowers)
    {
        openFollowers = null;
        var result = new List<int>();
        var pending = new Stack<(GrammarSymbol Symbol, int First)>();     // First: -1 free, -2 must be empty, else the first terminal
        for (int i = symbols.Count - 1; i >= 0; i--)
        {
            pending.Push((symbols[i], -1));
        }

        (int[] Set, bool MustBeIn)? constraint = null;
        while (pending.TryPop(out (GrammarSymbol Symbol, int First) item))
        {
            GrammarSymbol symbol = item.Symbol;
            if (symbol.IsTerminal)
            {
                if (constraint is var (set, mustBeIn) && set.Contains(symbol.Number) != mustBeIn)
                {
                    return null;
                }

                result.Add(symbol.Number);
                constraint = FilterConstraint(symbol.Number);
                continue;
            }

            if (_length[symbol.Number] >= Unreachable)
            {
                return null;
            }

            int first = item.First;
            if (first == -1 && constraint is var (followers, required))
            {
                int natural = _firstOfShortest[symbol.Number];
                if (natural == -1 ? required : followers.Contains(natural) != required)
                {
                    // The shortest yield does not fit: take the shortest one with a fitting first terminal. An empty
                    // yield after an _LA token is kept only if nothing better exists; the next symbol may fit then.
                    int[] lengths = _lengthWithFirst[symbol.Number - _tokens];
                    int best = -1;
                    for (int terminal = 0; terminal < _tokens; terminal++)
                    {
                        if (lengths[terminal] < Unreachable && followers.Contains(terminal) == required && (best < 0 || lengths[terminal] < lengths[best]))
                        {
                            best = terminal;
                        }
                    }

                    if (best < 0 && natural != -1)
                    {
                        return null;
                    }

                    first = best;
                }
            }

            if (first >= 0)
            {
                int choice = _choiceWithFirst[symbol.Number - _tokens][first];
                GrammarRule rule = _grammar.Rules[choice / 64];
                int position = choice % 64;
                for (int i = rule.Rhs.Count - 1; i >= 0; i--)
                {
                    pending.Push((rule.Rhs[i], i < position ? -2 : i == position ? (rule.Rhs[i].IsTerminal ? -1 : first) : -1));
                }
            }
            else
            {
                GrammarRule rule = _rule[symbol.Number]!;
                for (int i = rule.Rhs.Count - 1; i >= 0; i--)
                {
                    pending.Push((rule.Rhs[i], first));
                }
            }
        }

        if (constraint is var (open, must) && must)
        {
            openFollowers = open;
        }

        return result;
    }

    /// <summary>
    /// The sentential forms around a nonterminal as (prefix, suffix), cheapest first: the best one follows the
    /// cheapest parent at every level; the alternatives vary the parent occurrence at the first
    /// <paramref name="levels"/> levels, up to <paramref name="perLevel"/> each.
    /// </summary>
    public IEnumerable<(List<GrammarSymbol> Prefix, List<GrammarSymbol> Suffix)> Contexts(GrammarSymbol nonterminal, int levels = 2, int perLevel = 6)
    {
        if (nonterminal == Start)
        {
            yield return ([], []);
            yield break;
        }

        if (_contextCost[nonterminal.Number] >= Unreachable)
        {
            yield break;
        }

        IEnumerable<(GrammarRule Rule, int Position)> occurrences = levels > 0
            ? _occurrences[nonterminal.Number].Where(occurrence => OccurrenceCost(occurrence) < Unreachable).Take(perLevel)
            : [_bestParent[nonterminal.Number]!.Value];
        foreach ((GrammarRule rule, int position) in occurrences)
        {
            foreach ((List<GrammarSymbol> outerPrefix, List<GrammarSymbol> outerSuffix) in Contexts(rule.Lhs, levels - 1, perLevel))
            {
                yield return ([.. outerPrefix, .. rule.Rhs.Take(position)], [.. rule.Rhs.Skip(position + 1), .. outerSuffix]);
            }
        }
    }

    private int RhsLength(GrammarRule rule, int from)
    {
        int length = 0;
        for (int i = from; i < rule.Rhs.Count; i++)
        {
            length = Math.Min(Unreachable, length + _length[rule.Rhs[i].Number]);
        }

        return length;
    }

    private int FirstOfShortest(GrammarSymbol symbol)
    {
        // Follow the shortest derivation down its left edge, skipping empty symbols.
        var pending = new Stack<GrammarSymbol>();
        pending.Push(symbol);
        while (pending.TryPop(out GrammarSymbol? current))
        {
            if (current.IsTerminal)
            {
                return current.Number;
            }

            GrammarRule rule = _rule[current.Number]!;
            for (int i = rule.Rhs.Count - 1; i >= 0; i--)
            {
                pending.Push(rule.Rhs[i]);
            }
        }

        return -1;
    }

    private int OccurrenceCost((GrammarRule Rule, int Position) occurrence)
    {
        int siblings = 0;
        for (int i = 0; i < occurrence.Rule.Rhs.Count; i++)
        {
            if (i != occurrence.Position)
            {
                siblings = Math.Min(Unreachable, siblings + _length[occurrence.Rule.Rhs[i].Number]);
            }
        }

        return Math.Min(Unreachable, _contextCost[occurrence.Rule.Lhs.Number] + siblings);
    }
}
