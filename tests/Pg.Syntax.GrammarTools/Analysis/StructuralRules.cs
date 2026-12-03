using System.Security.Cryptography;
using System.Text;

namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>
/// The rules whose reductions the structural gates compare (plan: Verification 5, Structural; oracle.md 6.9b):
/// operators, set operations, joins and clauses. A reduction of one of them, with the span of tokens it covers,
/// says how the parser grouped the input: <c>a - b - c</c> reduces the same rule twice whichever way it is
/// grouped, but over different spans.
/// </summary>
public static class StructuralRules
{
    /// <summary>
    /// The nonterminals whose rules build the shape of an expression or a query. Unit rules (<c>a_expr: c_expr</c>)
    /// are left out: they group nothing.
    /// </summary>
    public static readonly IReadOnlyList<string> Nonterminals =
    [
        "a_expr", "b_expr",                                                         // operators, with their precedence and associativity
        "simple_select", "select_clause", "select_no_parens", "select_with_parens",  // set operations, and the clauses of a query
        "joined_table", "table_ref",                                                // joins
    ];

    /// <summary>The table indexes of the structural rules.</summary>
    public static IReadOnlySet<int> Compute(Grammar grammar)
    {
        var rules = new SortedSet<int>();
        foreach (string name in Nonterminals)
        {
            foreach (GrammarRule rule in grammar.RulesOf(grammar.Symbol(name)))
            {
                if (rule.Rhs.Count >= 2)
                {
                    rules.Add(rule.Index);
                }
            }
        }

        return rules;
    }

    /// <summary>A hash of the rule set, which heads the committed trace data: other rules mean other data.</summary>
    public static string Hash(Grammar grammar)
    {
        var text = new StringBuilder();
        foreach (int index in Compute(grammar))
        {
            text.Append(index).Append(' ').Append(grammar.Rules[index]).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }
}
