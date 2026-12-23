using System.Globalization;

namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>
/// A way a nonterminal contains itself: a rule with one of its right-hand nonterminals, from which the rule's own
/// nonterminal can be derived again. Nesting it N times puts <see cref="Prefix"/> N times before the innermost
/// part and <see cref="Suffix"/> N times after it.
/// </summary>
/// <param name="Rule">The rule that starts the cycle.</param>
/// <param name="Slot">The position of the recursive nonterminal in the rule.</param>
/// <param name="Prefix">The symbols one level adds on the left.</param>
/// <param name="Suffix">The symbols one level adds on the right.</param>
/// <param name="PrefixText">The left side of one level as SQL text.</param>
/// <param name="SuffixText">The right side of one level as SQL text.</param>
public sealed record DepthCycle(
    GrammarRule Rule, int Slot, IReadOnlyList<GrammarSymbol> Prefix, IReadOnlyList<GrammarSymbol> Suffix, string PrefixText, string SuffixText);

/// <summary>What nesting a cycle does to bison's stack.</summary>
/// <param name="MaxDepth">
/// The deepest nesting bison accepts; for a cycle that does not grow the stack, the depth that was tried
/// (<see cref="DepthSuite.UnboundedDepth"/>).
/// </param>
/// <param name="Bounded">Whether one level more exhausts the stack (YYMAXDEPTH).</param>
/// <param name="AtLimit">The input nested <see cref="MaxDepth"/> times: accepted.</param>
/// <param name="Beyond">The input nested once more, with the token of <c>memory exhausted</c>; null for an unbounded cycle.</param>
public sealed record DepthBoundary(DepthCycle Cycle, int MaxDepth, bool Bounded, GeneratedInput AtLimit, GeneratedInput? Beyond);

/// <summary>
/// The depth suite (oracle.md 6.6; syntax-tree.md 3.7): for every self-embedding of the grammar the deepest nesting
/// that fits into bison's stack of 10,000 states, found with the grammar oracle. The inputs at the limit and one
/// beyond it pin the token at which PostgreSQL reports <c>memory exhausted</c>.
/// </summary>
public sealed class DepthSuite(Grammar grammar)
{
    /// <summary>The nesting depth tried for cycles that do not grow the stack, such as left-recursive lists.</summary>
    public const int UnboundedDepth = 12_000;

    private readonly MinimalYields _yields = new(grammar);
    private readonly BaseTokenFilter _filter = new(grammar);
    private readonly TokenRealizer _realizer = new(grammar);
    private readonly LalrSimulator _simulator = new(grammar);

    /// <summary>Every cycle of the grammar, one per (rule, recursive slot); cycles with the same text are listed once.</summary>
    public List<DepthCycle> Cycles()
    {
        var cycles = new List<DepthCycle>();
        var seen = new HashSet<(string, string, int)>();
        foreach (GrammarRule rule in grammar.SourceRules)
        {
            if (!_yields.IsUsable(rule.Lhs))
            {
                continue;
            }

            for (int slot = 0; slot < rule.Rhs.Count; slot++)
            {
                GrammarSymbol inner = rule.Rhs[slot];
                if (inner.IsTerminal || ReturnPath(inner, rule.Lhs) is not (List<GrammarSymbol> pathPrefix, List<GrammarSymbol> pathSuffix))
                {
                    continue;
                }

                List<GrammarSymbol> prefix = [.. rule.Rhs.Take(slot), .. pathPrefix];
                List<GrammarSymbol> suffix = [.. pathSuffix, .. rule.Rhs.Skip(slot + 1)];
                if (_yields.Expand(prefix, out _) is not List<int> prefixTokens || _yields.Expand(suffix, out _) is not List<int> suffixTokens
                    || prefixTokens.Count + suffixTokens.Count == 0 || !_realizer.CanRealize(prefixTokens) || !_realizer.CanRealize(suffixTokens))
                {
                    continue;
                }

                string prefixText = _realizer.Realize(prefixTokens);
                string suffixText = _realizer.Realize(suffixTokens);
                if (seen.Add((prefixText, suffixText, rule.Lhs.Number)))
                {
                    cycles.Add(new DepthCycle(rule, slot, prefix, suffix, prefixText, suffixText));
                }
            }
        }

        return cycles;
    }

    /// <summary>The input that nests the cycle <paramref name="depth"/> times, or null if it has no text.</summary>
    public GeneratedInput? Build(DepthCycle cycle, int depth)
    {
        if (Compose(cycle, depth) is not Sentence sentence)
        {
            return null;
        }

        LalrResult prediction = _simulator.Parse([.. sentence.Tokens], _realizer.ModeToken(sentence.Mode));
        string origin = string.Create(CultureInfo.InvariantCulture, $"depth {depth} of rule {cycle.Rule.Index} slot {cycle.Slot}: {cycle.PrefixText} … {cycle.SuffixText}");
        return new GeneratedInput(origin, sentence, _realizer.Realize(sentence.Tokens), prediction);
    }

    /// <summary>The text of that input and its parse mode, without the grammar oracle's prediction for it.</summary>
    public (string Text, int Mode)? BuildText(DepthCycle cycle, int depth) =>
        Compose(cycle, depth) is Sentence sentence ? (_realizer.Realize(sentence.Tokens), sentence.Mode) : null;

    private Sentence? Compose(DepthCycle cycle, int depth)
    {
        (List<GrammarSymbol> contextPrefix, List<GrammarSymbol> contextSuffix) = _yields.Contexts(cycle.Rule.Lhs, levels: 0).First();
        var form = new List<GrammarSymbol>(contextPrefix);
        for (int i = 0; i < depth; i++)
        {
            form.AddRange(cycle.Prefix);
        }

        form.Add(cycle.Rule.Lhs);
        for (int i = 0; i < depth; i++)
        {
            form.AddRange(cycle.Suffix);
        }

        form.AddRange(contextSuffix);
        if (_yields.Expand(form, out int[]? open) is not List<int> terminals || open is not null)
        {
            return null;
        }

        Sentence written = _realizer.ToSentence(terminals);
        return _realizer.CanRealize(written.Tokens) ? new Sentence(written.Mode, _filter.Refilter(written.Tokens)) : null;
    }

    /// <summary>Finds the deepest accepted nesting of a cycle, or null if the cycle cannot be nested at all.</summary>
    public DepthBoundary? Measure(DepthCycle cycle)
    {
        // Two shallow probes tell whether a level grows the stack at all.
        if (Build(cycle, 8) is not { Prediction.Outcome: LalrOutcome.Accepted } shallow || Build(cycle, 16) is not { Prediction.Outcome: LalrOutcome.Accepted } deeper)
        {
            return null;
        }

        if (deeper.Prediction.PeakHeight == shallow.Prediction.PeakHeight)
        {
            return Build(cycle, UnboundedDepth) is { Prediction.Outcome: LalrOutcome.Accepted } far ? new DepthBoundary(cycle, UnboundedDepth, false, far, null) : null;
        }

        // Find a depth that is not accepted: usually YYMAXDEPTH levels, more if a level adds less than one state.
        int low = 16;
        int high = grammar.Tables.MaxDepth;
        while (Build(cycle, high) is { Prediction.Outcome: LalrOutcome.Accepted })
        {
            low = high;
            high *= 2;
            if (high > 16 * grammar.Tables.MaxDepth)
            {
                return null;
            }
        }

        while (high - low > 1)
        {
            int middle = (low + high) / 2;
            if (Build(cycle, middle) is { Prediction.Outcome: LalrOutcome.Accepted })
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        GeneratedInput? atLimit = Build(cycle, low);
        GeneratedInput? beyond = Build(cycle, low + 1);
        return atLimit is { Prediction.Outcome: LalrOutcome.Accepted } && beyond is { Prediction.Outcome: LalrOutcome.Exhausted }
            ? new DepthBoundary(cycle, low, true, atLimit, beyond)
            : null;
    }

    /// <summary>
    /// The cheapest derivation of <paramref name="target"/> from <paramref name="from"/>: the symbols it puts before
    /// and after the target. Null if there is none.
    /// </summary>
    private (List<GrammarSymbol> Prefix, List<GrammarSymbol> Suffix)? ReturnPath(GrammarSymbol from, GrammarSymbol target)
    {
        if (from == target)
        {
            return ([], []);
        }

        var parent = new Dictionary<int, (GrammarRule Rule, int Position)>();
        var cost = new Dictionary<int, int> { [from.Number] = 0 };
        var queue = new PriorityQueue<int, (int Cost, int Number)>();
        queue.Enqueue(from.Number, (0, from.Number));
        var done = new HashSet<int>();
        while (queue.TryDequeue(out int current, out _))
        {
            if (!done.Add(current))
            {
                continue;
            }

            if (current == target.Number)
            {
                break;
            }

            foreach (GrammarRule rule in grammar.RulesOf(grammar.Symbols[current]))
            {
                int total = _yields.Length(rule);
                for (int position = 0; position < rule.Rhs.Count; position++)
                {
                    GrammarSymbol child = rule.Rhs[position];
                    if (child.IsTerminal || !_yields.IsUsable(child) || total > 1_000_000)
                    {
                        continue;
                    }

                    int next = cost[current] + total - _yields.Length(child);
                    if (!cost.TryGetValue(child.Number, out int known) || next < known)
                    {
                        cost[child.Number] = next;
                        parent[child.Number] = (rule, position);
                        queue.Enqueue(child.Number, (next, child.Number));
                    }
                }
            }
        }

        if (!parent.ContainsKey(target.Number))
        {
            return null;
        }

        // Walk back from the target: each step is a rule around the previous symbol.
        var prefix = new List<GrammarSymbol>();
        var suffix = new List<GrammarSymbol>();
        for (int current = target.Number; current != from.Number;)
        {
            (GrammarRule rule, int position) = parent[current];
            prefix.InsertRange(0, rule.Rhs.Take(position));
            suffix.AddRange(rule.Rhs.Skip(position + 1));
            current = rule.Lhs.Number;
        }

        return (prefix, suffix);
    }
}
