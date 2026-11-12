using System.Collections;
using System.Text;

namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>
/// Where one token of lookahead does not choose the alternative of a nonterminal (plan: Verification 2, "LL(1)
/// conflicts with keyword categories expanded"): FIRST and FOLLOW sets over the individual tokens, so a conflict
/// names the keywords themselves and not the keyword-category nonterminals they come through.
/// </summary>
public sealed class Ll1Analysis
{
    private readonly Grammar _grammar;
    private readonly int _tokens;
    private readonly bool[] _nullable;
    private readonly BitArray[] _first;
    private readonly BitArray[] _follow;

    public Ll1Analysis(Grammar grammar)
    {
        _grammar = grammar;
        _tokens = grammar.Tables.TokenCount;
        int symbols = grammar.Symbols.Count;
        _nullable = new bool[symbols];
        _first = new BitArray[symbols];
        _follow = new BitArray[symbols];
        for (int i = 0; i < symbols; i++)
        {
            _first[i] = new BitArray(_tokens);
            _follow[i] = new BitArray(_tokens);
            if (i < _tokens)
            {
                _first[i][i] = true;
            }
        }

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (GrammarRule rule in grammar.SourceRules)
            {
                int lhs = rule.Lhs.Number;
                bool allNullable = true;
                foreach (GrammarSymbol symbol in rule.Rhs)
                {
                    changed |= Union(_first[lhs], _first[symbol.Number]);
                    if (!_nullable[symbol.Number])
                    {
                        allNullable = false;
                        break;
                    }
                }

                if (allNullable && !_nullable[lhs])
                {
                    _nullable[lhs] = true;
                    changed = true;
                }
            }
        }

        _follow[grammar.Rules[1].Rhs[0].Number][BisonTables.EndSymbol] = true;
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (GrammarRule rule in grammar.SourceRules)
            {
                for (int i = 0; i < rule.Rhs.Count; i++)
                {
                    if (rule.Rhs[i].IsTerminal)
                    {
                        continue;
                    }

                    bool restNullable = true;
                    for (int k = i + 1; k < rule.Rhs.Count && restNullable; k++)
                    {
                        changed |= Union(_follow[rule.Rhs[i].Number], _first[rule.Rhs[k].Number]);
                        restNullable = _nullable[rule.Rhs[k].Number];
                    }

                    if (restNullable)
                    {
                        changed |= Union(_follow[rule.Rhs[i].Number], _follow[rule.Lhs.Number]);
                    }
                }
            }
        }
    }

    public bool IsNullable(GrammarSymbol symbol) => _nullable[symbol.Number];

    /// <summary>The terminals that can begin a yield of the symbol.</summary>
    public IEnumerable<GrammarSymbol> First(GrammarSymbol symbol) => Members(_first[symbol.Number]);

    /// <summary>The terminals that can follow the nonterminal in a sentence; the end of input is <c>$end</c>.</summary>
    public IEnumerable<GrammarSymbol> Follow(GrammarSymbol nonterminal) => Members(_follow[nonterminal.Number]);

    /// <summary>The tokens on which an LL(1) parser would choose the rule: FIRST of its right-hand side, and FOLLOW of its nonterminal if that side can be empty.</summary>
    public BitArray Predict(GrammarRule rule)
    {
        var predict = new BitArray(_tokens);
        foreach (GrammarSymbol symbol in rule.Rhs)
        {
            predict.Or(_first[symbol.Number]);
            if (!_nullable[symbol.Number])
            {
                return predict;
            }
        }

        return predict.Or(_follow[rule.Lhs.Number]);
    }

    /// <summary>
    /// One conflict per nonterminal and set of alternatives: the tokens on which exactly these alternatives are all
    /// predicted.
    /// </summary>
    public IEnumerable<(GrammarSymbol Nonterminal, IReadOnlyList<GrammarRule> Alternatives, IReadOnlyList<GrammarSymbol> Tokens)> Conflicts()
    {
        foreach (GrammarSymbol nonterminal in _grammar.Nonterminals)
        {
            IReadOnlyList<GrammarRule> rules = _grammar.RulesOf(nonterminal);
            if (rules.Count < 2 || nonterminal.Number == _tokens)
            {
                continue;
            }

            BitArray[] predicts = [.. rules.Select(Predict)];
            var groups = new SortedDictionary<string, (List<GrammarRule> Rules, List<GrammarSymbol> Tokens)>(StringComparer.Ordinal);
            for (int token = 0; token < _tokens; token++)
            {
                List<GrammarRule> predicted = [.. rules.Where((_, i) => predicts[i][token])];
                if (predicted.Count < 2)
                {
                    continue;
                }

                string key = string.Join(',', predicted.Select(static rule => rule.Index.ToString("D5", System.Globalization.CultureInfo.InvariantCulture)));
                if (!groups.TryGetValue(key, out (List<GrammarRule> Rules, List<GrammarSymbol> Tokens) group))
                {
                    groups.Add(key, group = (predicted, []));
                }

                group.Tokens.Add(_grammar.Symbols[token]);
            }

            foreach ((List<GrammarRule> alternatives, List<GrammarSymbol> tokens) in groups.Values)
            {
                yield return (nonterminal, alternatives, tokens);
            }
        }
    }

    /// <summary>The conflicts as a table. Keywords are summarized per category when there are many.</summary>
    public string Report()
    {
        var text = new StringBuilder("nonterminal\tkind\talternatives\ttokens\tproductions\n");
        foreach ((GrammarSymbol nonterminal, IReadOnlyList<GrammarRule> alternatives, IReadOnlyList<GrammarSymbol> tokens) in Conflicts())
        {
            bool leftRecursive = alternatives.Any(rule => rule.Rhs.Count > 0 && rule.Rhs[0] == nonterminal);
            bool empty = alternatives.Any(rule => rule.Rhs.All(symbol => _nullable[symbol.Number]));
            string kind = leftRecursive ? "left-recursion" : empty ? "first/follow" : "first/first";
            GrammarReports.Row(
                text, nonterminal, kind, string.Join(' ', alternatives.Select(static rule => rule.Index)), Summarize(tokens),
                string.Join(" | ", alternatives.Select(static rule => rule.ToString())));
        }

        return text.ToString();
    }

    /// <summary>Token names; a keyword category with more than eight members is written as a count.</summary>
    public static string Summarize(IReadOnlyList<GrammarSymbol> tokens)
    {
        var parts = new List<string>(tokens.Where(static token => token.Keyword is null).Select(static token => token.Name));
        foreach (IGrouping<KeywordCategory, GrammarSymbol> category in tokens.Where(static token => token.Keyword is not null).GroupBy(static token => token.Keyword!.Category).OrderBy(static group => group.Key))
        {
            parts.Add(category.Count() > 8
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{category.Key}×{category.Count()}")
                : string.Join(' ', category.Select(static token => token.Name)));
        }

        return string.Join(' ', parts);
    }

    private static bool Union(BitArray target, BitArray source)
    {
        // BitArray has no "did this change" union: compare the population before and after only when bits are missing.
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] && !target[i])
            {
                target.Or(source);
                return true;
            }
        }

        return false;
    }

    private IEnumerable<GrammarSymbol> Members(BitArray set)
    {
        for (int i = 0; i < set.Length; i++)
        {
            if (set[i])
            {
                yield return _grammar.Symbols[i];
            }
        }
    }
}
