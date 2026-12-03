using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>
/// Which milestone implements which nonterminal (plan: Milestones, exit rule). The hand-written seeds
/// (Data/REL_19/milestone-seeds.tsv) name every statement and the parts the plan gives to a later milestone; every
/// other nonterminal belongs to the earliest milestone that reaches it from a seed.
/// </summary>
/// <remarks>
/// The user approved the map on 2026-12-04 (see the header of the seeds file). The gate sets of the exit rule are
/// computed from it.
/// </remarks>
public sealed class MilestoneMap
{
    public const string SeedsFileName = "milestone-seeds.tsv";
    public const string DerivedFileName = "milestones.tsv";
    public const int First = 2;
    public const int Last = 8;

    private readonly int[] _milestones;     // by symbol number; 0 = none
    private readonly string[] _how;

    public MilestoneMap(Grammar grammar, string seeds)
    {
        Grammar = grammar;
        _milestones = new int[grammar.Symbols.Count];
        _how = new string[grammar.Symbols.Count];
        var problems = new List<string>();
        foreach (string rawLine in seeds.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');     // a checkout may have turned the line ends into CR LF
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length != 3 || fields[1].Length != 2 || fields[1][0] != 'M' || fields[1][1] - '0' is < First or > Last)
            {
                problems.Add($"'{line}' is no line of nonterminal, M2..M8 and reason");
            }
            else if (!grammar.TryGetSymbol(fields[0], out GrammarSymbol? symbol) || symbol!.IsTerminal)
            {
                problems.Add($"'{fields[0]}' is no nonterminal of the grammar");
            }
            else if (_milestones[symbol.Number] != 0)
            {
                problems.Add($"'{fields[0]}' is seeded twice");
            }
            else
            {
                _milestones[symbol.Number] = fields[1][1] - '0';
                _how[symbol.Number] = "seed: " + fields[2];
            }
        }

        // Every statement must be seeded: a statement nobody assigned would silently fall to whatever reaches it.
        foreach (GrammarRule rule in grammar.RulesOf(grammar.Symbol("stmt")))
        {
            if (rule.Rhs is [GrammarSymbol statement] && _milestones[statement.Number] == 0)
            {
                problems.Add($"the statement '{statement.Name}' has no seed");
            }
        }

        // Milestone by milestone, everything a seed reaches and nobody has yet: the earliest milestone gets it.
        for (int milestone = First; milestone <= Last; milestone++)
        {
            var queue = new Queue<GrammarSymbol>(grammar.Nonterminals.Where(symbol => _milestones[symbol.Number] == milestone));
            while (queue.TryDequeue(out GrammarSymbol? current))
            {
                foreach (GrammarRule rule in grammar.RulesOf(current))
                {
                    foreach (GrammarSymbol symbol in rule.Rhs)
                    {
                        if (!symbol.IsTerminal && _milestones[symbol.Number] == 0)
                        {
                            _milestones[symbol.Number] = milestone;
                            _how[symbol.Number] = "reached from " + current.Name;
                            queue.Enqueue(symbol);
                        }
                    }
                }
            }
        }

        foreach (GrammarSymbol symbol in grammar.Nonterminals)
        {
            if (_milestones[symbol.Number] == 0 && symbol.Name != "$accept")
            {
                problems.Add($"'{symbol.Name}' is not reached from any seed");
            }
        }

        Problems = problems;
    }

    public Grammar Grammar { get; }

    /// <summary>What is wrong with the seeds; empty if the map is complete.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>The map of the committed seeds.</summary>
    public static MilestoneMap Load(Grammar grammar)
    {
        using Stream stream = typeof(MilestoneMap).Assembly.GetManifestResourceStream("REL_19/" + SeedsFileName)
            ?? throw new InvalidOperationException(SeedsFileName + " is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return new MilestoneMap(grammar, reader.ReadToEnd());
    }

    /// <summary>The milestone (2 to 8) that implements a nonterminal; 0 for <c>$accept</c>.</summary>
    public int Of(GrammarSymbol nonterminal) => _milestones[nonterminal.Number];

    /// <summary>The milestone of the nonterminal a rule defines.</summary>
    public int Of(GrammarRule rule) => _milestones[rule.Lhs.Number];

    /// <summary>
    /// The whole map as a table: nonterminal, milestone, number of rules, and whether it is a seed or from where it
    /// was reached. This is what gets reviewed (milestones.tsv).
    /// </summary>
    public string Format()
    {
        var text = new StringBuilder();
        text.Append("# Written by `OracleRunner grammar milestones` from milestone-seeds.tsv; do not edit. The seeds were approved by the user on 2026-12-04.\n");
        text.Append("# nonterminal\tmilestone\trules\thow\n");
        foreach (GrammarSymbol symbol in Grammar.Nonterminals.Where(static symbol => symbol.Name != "$accept").OrderBy(symbol => _milestones[symbol.Number]).ThenBy(static symbol => symbol.Name, StringComparer.Ordinal))
        {
            text.Append(CultureInfo.InvariantCulture, $"{symbol.Name}\tM{_milestones[symbol.Number]}\t{Grammar.RulesOf(symbol).Count}\t{_how[symbol.Number]}\n");
        }

        return text.ToString();
    }

    /// <summary>How many nonterminals and rules each milestone has.</summary>
    public IEnumerable<(int Milestone, int Nonterminals, int Rules, int Seeds)> Summary() =>
        Grammar.Nonterminals.Where(symbol => _milestones[symbol.Number] != 0)
            .GroupBy(symbol => _milestones[symbol.Number])
            .OrderBy(static group => group.Key)
            .Select(group => (group.Key, group.Count(), group.Sum(symbol => Grammar.RulesOf(symbol).Count), group.Count(symbol => _how[symbol.Number].StartsWith("seed", StringComparison.Ordinal))));
}
