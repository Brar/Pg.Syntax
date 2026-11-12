using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>How sure the grammar oracle is that PostgreSQL reduces the rule of a coverage sentence.</summary>
public enum CoverageQuality
{
    /// <summary>Accepted, and no reduced rule has an action that can raise.</summary>
    Certain,

    /// <summary>Accepted by the grammar; the rule itself has a check, which this sentence may or may not violate.</summary>
    RuleHasCheck,

    /// <summary>Accepted by the grammar; a check of a rule reduced later may raise, after the rule was reduced.</summary>
    LaterCheck,

    /// <summary>
    /// Accepted by the grammar, but a rule with a check is reduced first, often a part of the rule itself
    /// (<c>c_expr: columnref</c> after <c>columnref: ColId</c>). Only the real oracle can tell whether the check passes.
    /// </summary>
    EarlierCheck,

    /// <summary>
    /// No accepted sentence reduces the rule: this one reduces it and then runs into a syntax error. Such rules
    /// exist only on the way to an error, for example <c>opt_with: WITH_LA</c>.
    /// </summary>
    ErrorPath,

    /// <summary>Written by hand (Data/REL_19/coverage-manual.tsv): the rule's check needs particular spellings.</summary>
    Manual,

    /// <summary>
    /// PostgreSQL can never reduce the rule, because an action below it always raises. The sentence shows it: the
    /// grammar reduces the rule, the real parser stops before.
    /// </summary>
    Unreachable,
}

/// <summary>A minimal sentence that makes the parser reduce one rule (oracle.md 6.3).</summary>
/// <param name="Rule">The table index of the rule.</param>
/// <param name="Sentence">The base tokens the parser sees.</param>
/// <param name="Text">The SQL text.</param>
/// <param name="Attempt">1 if the cheapest context worked, else the number of the context that did.</param>
public sealed record CoverageSentence(int Rule, Sentence Sentence, string Text, CoverageQuality Quality, int Attempt);

/// <summary>
/// Generates one minimal sentence per rule by generate-and-test (oracle.md 6.3): the cheapest sentential form
/// around the rule, expanded to its shortest terminal string and checked with the grammar oracle; on failure the
/// next contexts.
/// </summary>
/// <remarks>
/// The grammar oracle cannot run actions, so a shortest sentence can violate a check before its rule is reduced
/// (<c>CREATE ROLE CURRENT_ROLE</c>). The real oracle finds these, and <c>OracleRunner grammar tune</c> records for
/// each such rule the rules its derivation must avoid (Data/REL_19/coverage-bans.tsv). With that file the
/// generation is deterministic and needs no oracle.
/// </remarks>
public sealed class CoverageGenerator
{
    private readonly Grammar _grammar;
    private readonly IReadOnlyDictionary<int, int[]> _bans;
    private readonly Dictionary<string, (bool Unreachable, string Tokens)> _manual;
    private readonly Dictionary<string, MinimalYields> _yields = [];
    private readonly BaseTokenFilter _filter;
    private readonly TokenRealizer _realizer;
    private readonly LalrSimulator _simulator;

    /// <param name="bans">Per rule (table index), the rules its sentence must not use; null loads the committed file.</param>
    public CoverageGenerator(Grammar grammar, IReadOnlyDictionary<int, int[]>? bans = null)
    {
        _grammar = grammar;
        _bans = bans ?? LoadBans();
        _manual = LoadManual();
        _filter = new BaseTokenFilter(grammar);
        _realizer = new TokenRealizer(grammar);
        _simulator = new LalrSimulator(grammar);
    }

    /// <summary>
    /// The hand-written sentences of the pinned release, by rule text. Each is a list of terminal names; a name may
    /// carry its spelling after a colon (<c>IDENT:list</c>).
    /// </summary>
    public static Dictionary<string, (bool Unreachable, string Tokens)> LoadManual()
    {
        var manual = new Dictionary<string, (bool, string)>(StringComparer.Ordinal);
        using Stream? stream = typeof(CoverageGenerator).Assembly.GetManifestResourceStream("REL_19/coverage-manual.tsv");
        if (stream is null)
        {
            return manual;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            bool unreachable = fields[0] switch
            {
                "sentence" => false,
                "unreachable" => true,
                _ => throw new InvalidDataException($"coverage-manual.tsv: unknown kind '{fields[0]}'."),
            };
            manual.Add(fields[1], (unreachable, fields[2]));
        }

        return manual;
    }

    /// <summary>The committed bans of the pinned release; empty if there are none.</summary>
    public static Dictionary<int, int[]> LoadBans()
    {
        var bans = new Dictionary<int, int[]>();
        using Stream? stream = typeof(CoverageGenerator).Assembly.GetManifestResourceStream("REL_19/coverage-bans.tsv");
        if (stream is null)
        {
            return bans;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            bans.Add(
                int.Parse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture),
                [.. fields[1].Split(',').Select(static rule => int.Parse(rule, NumberStyles.None, CultureInfo.InvariantCulture))]);
        }

        return bans;
    }

    /// <summary>The text of the bans file: one line per rule with its banned rules, and what they are as a comment.</summary>
    public static string FormatBans(Grammar grammar, IReadOnlyDictionary<int, int[]> bans)
    {
        var text = new StringBuilder(
            "# Rules that the coverage sentence of a rule must not use, because the shortest sentence violates a check\n" +
            "# before the rule is reduced. Written by `OracleRunner grammar tune` with the real oracle; do not edit.\n" +
            "# rule\tbanned rules\twhat they are\n");
        foreach ((int rule, int[] banned) in bans.OrderBy(static pair => pair.Key))
        {
            text.Append(CultureInfo.InvariantCulture, $"{rule}\t{string.Join(',', banned.Order())}\t{grammar.Rules[rule]}  avoids  {string.Join("  |  ", banned.Order().Select(index => grammar.Rules[index].ToString()))}\n");
        }

        return text.ToString();
    }

    /// <summary>The sentences in rule order, and the rules for which none was found.</summary>
    public (List<CoverageSentence> Sentences, List<int> Uncovered) Generate()
    {
        var sentences = new List<CoverageSentence>();
        var uncovered = new List<int>();
        foreach (GrammarRule rule in _grammar.SourceRules)
        {
            if (TryCover(rule) is CoverageSentence sentence)
            {
                sentences.Add(sentence);
            }
            else
            {
                uncovered.Add(rule.Index);
            }
        }

        return (sentences, uncovered);
    }

    /// <summary>The best sentence for the rule, or null if no tried context makes the parser reduce it.</summary>
    public CoverageSentence? TryCover(GrammarRule rule)
    {
        if (_manual.TryGetValue(rule.ToString(), out (bool Unreachable, string Tokens) manual))
        {
            // Hand-written: the grammar must still accept it and reduce the rule, or the entry is stale.
            var terminals = new List<int>();
            var spellings = new List<string?>();
            foreach (string item in manual.Tokens.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = item[0] == '\'' ? -1 : item.IndexOf(':', StringComparison.Ordinal);
                terminals.Add(_grammar.Symbol(colon < 0 ? item : item[..colon]).Number);
                spellings.Add(colon < 0 ? null : item[(colon + 1)..]);
            }

            if (_realizer.ToSentence(terminals).Mode != 0)
            {
                spellings.RemoveAt(0);
            }

            CoverageSentence written = Candidate(rule, terminals, 1, errorPath: false, spellings)
                ?? throw new InvalidDataException($"coverage-manual.tsv: the grammar does not accept the sentence for '{rule}', or does not reduce the rule.");
            return written with { Quality = manual.Unreachable ? CoverageQuality.Unreachable : CoverageQuality.Manual };
        }

        MinimalYields yields = YieldsFor(rule.Index);
        if (!yields.IsUsable(rule.Lhs))
        {
            return null;
        }

        CoverageSentence? best = null;
        int attempt = 0;
        foreach ((List<GrammarSymbol> prefix, List<GrammarSymbol> suffix) in yields.Contexts(rule.Lhs))
        {
            attempt++;
            if (yields.Expand([.. prefix, .. rule.Rhs, .. suffix], out int[]? open) is not List<int> terminals || open is not null
                || Candidate(rule, terminals, attempt, errorPath: false) is not CoverageSentence candidate)
            {
                continue;
            }

            if (best is null || candidate.Quality < best.Quality)
            {
                best = candidate;
                if (best.Quality == CoverageQuality.Certain || (best.Quality == CoverageQuality.RuleHasCheck && rule.CanRaise))
                {
                    break;
                }
            }
        }

        if (best is not null)
        {
            return best;
        }

        // No accepted sentence: the rule may exist only on the way to a syntax error. Stop right after it; an _LA
        // token at the end still needs its follower, or the lexer would not produce it.
        attempt = 0;
        foreach ((List<GrammarSymbol> prefix, _) in yields.Contexts(rule.Lhs))
        {
            attempt++;
            if (yields.Expand([.. prefix, .. rule.Rhs], out int[]? open) is not List<int> terminals)
            {
                continue;
            }

            if (open is not null)
            {
                terminals.Add(open[0]);
            }

            if (Candidate(rule, terminals, attempt, errorPath: true) is CoverageSentence candidate)
            {
                return candidate;
            }
        }

        return null;
    }

    private CoverageSentence? Candidate(GrammarRule rule, List<int> terminals, int attempt, bool errorPath, IReadOnlyList<string?>? spellings = null)
    {
        Sentence written = _realizer.ToSentence(terminals);
        if (!_realizer.CanRealize(written.Tokens))
        {
            return null;
        }

        // The text decides: its tokens go through the filter again, and the result is what the parser sees.
        var sentence = new Sentence(written.Mode, _filter.Refilter(written.Tokens));
        bool reduced = false;
        bool raisedBefore = false;
        bool raisedAfter = false;
        _simulator.OnReduce = index =>
        {
            if (index == rule.Index)
            {
                reduced = true;
            }
            else if (_grammar.Rules[index].CanRaise)
            {
                raisedBefore |= !reduced;
                raisedAfter |= reduced;
            }
        };
        LalrResult result = _simulator.Parse([.. sentence.Tokens], _realizer.ModeToken(sentence.Mode));
        _simulator.OnReduce = null;
        if (!reduced || (result.Outcome != LalrOutcome.Accepted && !errorPath))
        {
            return null;
        }

        CoverageQuality quality = result.Outcome != LalrOutcome.Accepted ? CoverageQuality.ErrorPath
            : raisedBefore ? CoverageQuality.EarlierCheck
            : rule.CanRaise ? CoverageQuality.RuleHasCheck
            : raisedAfter ? CoverageQuality.LaterCheck
            : CoverageQuality.Certain;
        return new CoverageSentence(rule.Index, sentence, _realizer.Realize(sentence.Tokens, spellings), quality, attempt);
    }

    private MinimalYields YieldsFor(int rule)
    {
        int[] banned = _bans.TryGetValue(rule, out int[]? list) ? list : [];
        string key = string.Join(',', banned.Order());
        if (!_yields.TryGetValue(key, out MinimalYields? yields))
        {
            yields = new MinimalYields(_grammar, banned.Length == 0 ? null : new HashSet<int>(banned));
            _yields.Add(key, yields);
        }

        return yields;
    }
}
