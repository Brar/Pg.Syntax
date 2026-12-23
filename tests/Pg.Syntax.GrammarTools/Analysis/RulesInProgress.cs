namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>A rule bison has begun and not completed.</summary>
/// <param name="Rule">Its table index.</param>
/// <param name="Dot">How many of its symbols are on the stack.</param>
/// <param name="Position">Where on the stack the last of them is: an index into the states.</param>
public readonly record struct BegunRule(int Rule, int Dot, int Position);

/// <summary>
/// The rules bison has begun, from its stack: the kernel items of the top state, and below them, in the state
/// where each such rule began, the kernel items that wait for a nonterminal which can begin with that rule. Where
/// several rules begin alike, bison is in the middle of all of them, and all are found.
/// </summary>
public sealed class RulesInProgress(Grammar grammar, Automaton automaton)
{
    private readonly Dictionary<int, HashSet<int>> _leftCorners = [];
    private readonly HashSet<BegunRule> _seen = [];
    private readonly Stack<BegunRule> _work = [];

    /// <summary>The rules begun, those of the top state first. <c>$accept</c> is left out.</summary>
    /// <param name="stack">The states on bison's stack, the start state first.</param>
    public List<BegunRule> Of(ReadOnlySpan<int> stack)
    {
        var found = new List<BegunRule>();
        _seen.Clear();
        _work.Clear();
        int top = stack.Length - 1;
        foreach (LrItem item in automaton.States[stack[top]].Kernel)
        {
            Add(new BegunRule(item.Rule, item.Dot, top));
        }

        while (_work.TryPop(out BegunRule current))
        {
            int start = current.Position - current.Dot;
            GrammarSymbol lhs = grammar.Rules[current.Rule].Lhs;
            foreach (LrItem item in automaton.States[stack[start]].Kernel)
            {
                GrammarRule rule = grammar.Rules[item.Rule];
                if (item.Dot < rule.Rhs.Count && CanBeginWith(rule.Rhs[item.Dot], lhs))
                {
                    Add(new BegunRule(item.Rule, item.Dot, start));
                }
            }
        }

        return found;

        void Add(BegunRule rule)
        {
            if (rule.Rule >= 2 && _seen.Add(rule))
            {
                found.Add(rule);
                _work.Push(rule);
            }
        }
    }

    /// <summary>Whether a symbol is the nonterminal or can begin with it, through any number of rules.</summary>
    private bool CanBeginWith(GrammarSymbol symbol, GrammarSymbol nonterminal)
    {
        if (symbol.IsTerminal || symbol.Number == nonterminal.Number)
        {
            return !symbol.IsTerminal;
        }

        if (!_leftCorners.TryGetValue(symbol.Number, out HashSet<int>? corners))
        {
            corners = [];
            var queue = new Queue<GrammarSymbol>();
            queue.Enqueue(symbol);
            while (queue.TryDequeue(out GrammarSymbol? current))
            {
                foreach (GrammarRule rule in grammar.RulesOf(current))
                {
                    if (rule.Rhs.Count > 0 && !rule.Rhs[0].IsTerminal && corners.Add(rule.Rhs[0].Number))
                    {
                        queue.Enqueue(rule.Rhs[0]);
                    }
                }
            }

            _leftCorners.Add(symbol.Number, corners);
        }

        return corners.Contains(nonterminal.Number);
    }
}
