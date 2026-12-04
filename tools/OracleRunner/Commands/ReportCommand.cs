using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Oracle.Reporting;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>report</c> (oracle.md 7.1): the statistics of the committed corpus, written to
/// <c>artifacts/oracle/report</c>, and the ratchet against <c>Oracle/report-baseline.json</c>. It needs no oracle.
/// </summary>
/// <remarks>
/// The report lexes every record and counts those whose token streams are PostgreSQL's (M1). M2 adds the parser's
/// outcomes and first errors; until then those fields and the gate sets hold agreement 0. The baseline only moves
/// up.
/// </remarks>
public static class ReportCommand
{
    public const string BaselineFileName = "report-baseline.json";

    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true };

    public static int Run(CommandContext context)
    {
        bool update = context.Arguments.Flag("update-baseline");
        context.Arguments.End();
        string root = CorpusStore.RootOf(context.RepoRoot);
        CorpusSummary summary = CorpusSummary.Read(root, measureTokens: true);
        JsonObject measured = summary.ToBaseline();

        string directory = Path.Combine(context.RepoRoot, "artifacts", "oracle", "report");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "summary.md"), summary.ToMarkdown(GrammarData.Grammar.Rules.Count - 2), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(directory, "summary.json"), Format(measured), new UTF8Encoding(false));
        foreach ((string name, StratumCounts counts) in summary.ByStratum)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{name}: {counts.Records} records in {counts.Files} files; {counts.Accepted} accepted, {counts.SyntaxErrors} syntax errors, {counts.CheckErrors} stopped by a check, {counts.Skipped} skipped"));
        }

        Console.WriteLine("token streams: " + string.Join(", ", summary.ByStratum.Select(static pair => string.Create(
            CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value.TokensAgree} of {pair.Value.Records - pair.Value.Skipped}"))));
        foreach (string difference in summary.TokenDifferences)
        {
            Console.WriteLine("  differs: " + difference);
        }

        Console.WriteLine("report: " + Path.Combine(directory, "summary.md"));

        string baselinePath = Path.Combine(root, BaselineFileName);
        JsonObject? baseline = File.Exists(baselinePath) ? JsonNode.Parse(File.ReadAllText(baselinePath))!.AsObject() : null;
        if (update)
        {
            // The denominators are the corpus's; agreement already reached is kept, never lowered.
            if (baseline is not null)
            {
                KeepAgreement(measured, baseline);
            }

            File.WriteAllText(baselinePath, Format(measured), new UTF8Encoding(false));
            Console.WriteLine("baseline written: " + Path.GetRelativePath(context.RepoRoot, baselinePath));
            return 0;
        }

        if (baseline is null)
        {
            Console.Error.WriteLine($"{BaselineFileName} does not exist; run `OracleRunner report --update-baseline`.");
            return 1;
        }

        List<string> problems = Compare(measured, baseline);
        foreach (string problem in problems)
        {
            Console.Error.WriteLine("BASELINE: " + problem);
        }

        return problems.Count == 0 ? 0 : 1;
    }

    public static string Format(JsonObject node) => node.ToJsonString(s_indented).ReplaceLineEndings("\n") + "\n";

    /// <summary>
    /// What is wrong with a baseline: denominators that are not the corpus's (the corpus changed and the baseline
    /// was not rewritten), or agreement below the baseline (a regression).
    /// </summary>
    public static List<string> Compare(JsonObject measured, JsonObject baseline)
    {
        var problems = new List<string>();
        if ((string?)baseline["pg"] != (string?)measured["pg"])
        {
            problems.Add($"the baseline is of '{baseline["pg"]}', the corpus of '{measured["pg"]}'");
        }

        JsonObject strata = measured["strata"]!.AsObject();
        JsonObject? baselineStrata = baseline["strata"] as JsonObject;
        foreach ((string name, JsonNode? node) in strata)
        {
            if (baselineStrata?[name] is not JsonObject expected)
            {
                problems.Add($"the baseline has no stratum '{name}'");
                continue;
            }

            JsonObject actual = node!.AsObject();
            foreach (string field in (string[])["records", "accepted", "rejected", "skipped"])
            {
                if ((int?)expected[field] != (int)actual[field]!)
                {
                    problems.Add($"{name}.{field} is {actual[field]} in the corpus and {expected[field]} in the baseline; run `OracleRunner report --update-baseline`");
                }
            }

            foreach ((string field, JsonNode? value) in actual["agree"]!.AsObject())
            {
                if ((int)value! < ((int?)expected["agree"]?[field] ?? 0))
                {
                    problems.Add($"{name}: agreement on {field} fell from {expected["agree"]![field]} to {value}");
                }
            }

            foreach ((string gate, JsonNode? value) in actual["gates"]!.AsObject())
            {
                JsonNode? expectedGate = expected["gates"]?[gate];
                if ((int?)expectedGate?["records"] != (int)value!["records"]!)
                {
                    problems.Add($"{name}.{gate} has {value["records"]} records in the corpus and {expectedGate?["records"]} in the baseline; run `OracleRunner trace` and `OracleRunner report --update-baseline`");
                }
                else if ((int)value["agree"]! < (int)expectedGate["agree"]!)
                {
                    problems.Add($"{name}.{gate}: agreement fell from {expectedGate["agree"]} to {value["agree"]}");
                }
            }
        }

        return problems;
    }

    private static void KeepAgreement(JsonObject measured, JsonObject baseline)
    {
        foreach ((string name, JsonNode? node) in measured["strata"]!.AsObject())
        {
            if (baseline["strata"]?[name] is not JsonObject old)
            {
                continue;
            }

            JsonObject agree = node!["agree"]!.AsObject();
            foreach (string field in agree.Select(static pair => pair.Key).ToArray())
            {
                // What was reached is kept, but never more than the stratum has records now.
                agree[field] = Math.Min((int)node["records"]!, Math.Max((int)agree[field]!, (int?)old["agree"]?[field] ?? 0));
            }

            foreach ((string gate, JsonNode? value) in node["gates"]!.AsObject())
            {
                value!["agree"] = Math.Max((int)value["agree"]!, (int?)old["gates"]?[gate]?["agree"] ?? 0);
            }
        }
    }
}
