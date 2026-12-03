using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Reporting;

/// <summary>The counts of one stratum or gate set: the denominators of every rate the report publishes (oracle.md 7.1).</summary>
public sealed class StratumCounts
{
    public int Files { get; set; }

    public int Records { get; set; }

    public int Accepted { get; set; }

    /// <summary>Rejected by bison or by the lexer: the error has no rule.</summary>
    public int SyntaxErrors { get; set; }

    /// <summary>Rejected by a check: an action of gram.y raised.</summary>
    public int CheckErrors { get; set; }

    /// <summary>Records without an expectation (a backend crash).</summary>
    public int Skipped { get; set; }

    public int WithNotices { get; set; }

    /// <summary>Whole extension scripts, which are counted apart from the statements cut out of them.</summary>
    public int WholeScripts { get; set; }

    /// <summary>Inputs that are only named by a generator spec.</summary>
    public int Specs { get; set; }

    public long TextBytes { get; set; }

    public int[] Modes { get; } = new int[6];

    /// <summary>Records per milestone gate set, index 2 to 8.</summary>
    public int[] Gates { get; } = new int[9];

    public int Rejected => SyntaxErrors + CheckErrors;
}

/// <summary>
/// What the committed corpus holds, per stratum (oracle.md 7.1): natural inputs, generated suites, fuzz mutants and
/// the documents' vectors are never added up, because tens of thousands of generated inputs would swamp the few
/// natural rejections.
/// </summary>
public sealed class CorpusSummary
{
    public static readonly IReadOnlyList<string> Strata = ["natural", "generated", "fuzz", "vectors"];

    public required PgoStamp Stamp { get; init; }

    public SortedDictionary<string, StratumCounts> ByStratum { get; } = new(StringComparer.Ordinal);

    public SortedDictionary<string, StratumCounts> BySource { get; } = new(StringComparer.Ordinal);

    /// <summary>Rules of gram.y that PostgreSQL reduced, per stratum (corpus-rules.tsv); empty before <c>trace</c> ran.</summary>
    public SortedDictionary<string, int> RulesReduced { get; } = new(StringComparer.Ordinal);

    public static string StratumOf(string path) =>
        path.StartsWith("capture/", StringComparison.Ordinal) || path.StartsWith("deparse/", StringComparison.Ordinal) || path.StartsWith("pg/", StringComparison.Ordinal) ? "natural"
        : path.StartsWith("generated/", StringComparison.Ordinal) ? "generated"
        : path.StartsWith("fuzz/", StringComparison.Ordinal) ? "fuzz"
        : "vectors";

    /// <summary>The source a file is reported under: its folder, down to the suite.</summary>
    public static string SourceOf(string path)
    {
        string[] parts = path.Split('/');
        return parts.Length switch
        {
            1 => path,
            2 => parts[0] is "generated" or "fuzz" ? path : parts[0],
            _ => parts[0] == "pg" ? string.Join('/', parts.Take(parts[1] == "src" ? 4 : 2)) : parts[0] + "/" + parts[1],
        };
    }

    /// <summary>Reads the corpus below <paramref name="root"/> (the Oracle folder), verified against its manifest.</summary>
    public static CorpusSummary Read(string root)
    {
        PgoManifest manifest = PgoManifest.Parse(File.ReadAllBytes(Path.Combine(root, PgoManifest.FileName)));
        var summary = new CorpusSummary { Stamp = manifest.Stamp };
        var gates = new Dictionary<string, string>(StringComparer.Ordinal);
        string gatesPath = Path.Combine(root, "gates.tsv");
        if (File.Exists(gatesPath))
        {
            foreach (string line in File.ReadLines(gatesPath).Where(static line => line.Length > 0 && line[0] != '#'))
            {
                string[] fields = line.Split('\t');
                gates[fields[0]] = fields[1];
            }
        }

        string rulesPath = Path.Combine(root, "corpus-rules.tsv");
        if (File.Exists(rulesPath))
        {
            foreach (string line in File.ReadLines(rulesPath).Where(static line => line.Length > 0 && line[0] != '#'))
            {
                string[] fields = line.Split('\t');
                summary.RulesReduced[fields[0]] = int.Parse(fields[1], CultureInfo.InvariantCulture);
            }
        }

        foreach ((string path, (string sha256, _)) in manifest.Files.Where(static file => file.Key.EndsWith(".pgo", StringComparison.Ordinal)))
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
            if (PgoManifest.Sha256Hex(bytes) != sha256)
            {
                throw new InvalidDataException($"{path} does not have the hash of manifest.tsv.");
            }

            PgoFile file = PgoFile.Parse(bytes, path);
            string? fileGates = gates.GetValueOrDefault(path);
            foreach (StratumCounts counts in (StratumCounts[])[Get(summary.ByStratum, StratumOf(path)), Get(summary.BySource, SourceOf(path))])
            {
                counts.Files++;
                for (int i = 0; i < file.Records.Count; i++)
                {
                    PgoRecord record = file.Records[i];
                    counts.Records++;
                    counts.Modes[(int)record.Mode]++;
                    counts.TextBytes += record.Text is null ? 0 : Encoding.UTF8.GetByteCount(record.Text);
                    counts.Specs += record.Text is null ? 1 : 0;
                    counts.WholeScripts += record.Origin.EndsWith(" script", StringComparison.Ordinal) ? 1 : 0;
                    counts.WithNotices += record.Notices.Count > 0 ? 1 : 0;
                    switch (record.Outcome)
                    {
                        case PgoOutcome.Ok:
                            counts.Accepted++;
                            break;
                        case PgoOutcome.Error when record.SourceRule != 0:
                            counts.CheckErrors++;
                            break;
                        case PgoOutcome.Error:
                            counts.SyntaxErrors++;
                            break;
                        default:
                            counts.Skipped++;
                            break;
                    }

                    if (fileGates is not null && fileGates[i] is >= '2' and <= '8')
                    {
                        counts.Gates[fileGates[i] - '0']++;
                    }
                }
            }
        }

        return summary;

        static StratumCounts Get(SortedDictionary<string, StratumCounts> map, string key)
        {
            if (!map.TryGetValue(key, out StratumCounts? counts))
            {
                map.Add(key, counts = new StratumCounts());
            }

            return counts;
        }
    }

    /// <summary>
    /// The baseline of the ratchet (plan: Verification 4): the denominators per stratum and gate set, and the
    /// agreement reached so far. Agreement can only be measured once the lexer (M1) and the parser (M2) exist; until
    /// then it is 0 everywhere.
    /// </summary>
    public JsonObject ToBaseline()
    {
        var strata = new JsonObject();
        foreach ((string name, StratumCounts counts) in ByStratum)
        {
            var gates = new JsonObject();
            for (int milestone = 2; milestone <= 8; milestone++)
            {
                gates.Add(string.Create(CultureInfo.InvariantCulture, $"M{milestone}"), new JsonObject { ["records"] = counts.Gates[milestone], ["agree"] = 0 });
            }

            strata.Add(name, new JsonObject
            {
                ["records"] = counts.Records,
                ["accepted"] = counts.Accepted,
                ["rejected"] = counts.Rejected,
                ["skipped"] = counts.Skipped,
                ["agree"] = new JsonObject { ["tokens"] = 0, ["outcome"] = 0, ["firstError"] = 0, ["notices"] = 0, ["statements"] = 0 },
                ["gates"] = gates,
            });
        }

        return new JsonObject { ["version"] = 1, ["pg"] = Stamp.Pg, ["strata"] = strata };
    }

    public string ToMarkdown(int totalRules)
    {
        var text = new StringBuilder();
        text.Append("# Corpus report\n\n");
        text.Append(CultureInfo.InvariantCulture, $"Recorded on {Stamp.Pg} ({Stamp.Oracle}).\n\n");
        text.Append("Agreement of the C# lexer and parser is not measured yet: the lexer comes with M1, the parser with M2.\n");
        text.Append("Until then this report gives the denominators. Strata are never added up (oracle.md 7.1).\n\n");
        text.Append("## Strata\n\n| Stratum | Files | Records | Accepted | Syntax errors | Stopped by a check | Skipped | With notices | Whole scripts | As specs | Text (bytes) | Rules of gram.y reduced |\n|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach ((string name, StratumCounts c) in ByStratum)
        {
            string rules = RulesReduced.TryGetValue(name, out int reduced) ? string.Create(CultureInfo.InvariantCulture, $"{reduced} of {totalRules}") : "";
            text.Append(CultureInfo.InvariantCulture, $"| {name} | {c.Files} | {c.Records} | {c.Accepted} | {c.SyntaxErrors} | {c.CheckErrors} | {c.Skipped} | {c.WithNotices} | {c.WholeScripts} | {c.Specs} | {c.TextBytes} | {rules} |\n");
        }

        text.Append("\n## Gate sets (records per milestone; the map is a proposal under review)\n\n| Stratum | M2 | M3 | M4 | M5 | M6 | M7 | M8 |\n|---|---|---|---|---|---|---|---|\n");
        foreach ((string name, StratumCounts c) in ByStratum)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {name} | {c.Gates[2]} | {c.Gates[3]} | {c.Gates[4]} | {c.Gates[5]} | {c.Gates[6]} | {c.Gates[7]} | {c.Gates[8]} |\n");
        }

        text.Append("\n## Parse modes\n\n| Stratum | sql | type | expr | assign1 | assign2 | assign3 |\n|---|---|---|---|---|---|---|\n");
        foreach ((string name, StratumCounts c) in ByStratum)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {name} | {c.Modes[0]} | {c.Modes[1]} | {c.Modes[2]} | {c.Modes[3]} | {c.Modes[4]} | {c.Modes[5]} |\n");
        }

        text.Append("\n## Sources\n\n| Source | Files | Records | Accepted | Syntax errors | Stopped by a check | Text (bytes) |\n|---|---|---|---|---|---|---|\n");
        foreach ((string name, StratumCounts c) in BySource)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {name} | {c.Files} | {c.Records} | {c.Accepted} | {c.SyntaxErrors} | {c.CheckErrors} | {c.TextBytes} |\n");
        }

        return text.ToString();
    }
}
