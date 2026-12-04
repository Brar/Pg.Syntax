using System.Text.Json.Nodes;
using Pg.Syntax.Oracle.Commands;
using Pg.Syntax.Oracle.Reporting;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>
/// The ratchet and the list of known differences (plan: Verification 4; oracle.md 5.3, 7.3). The token streams
/// are measured (M1): a record on which the lexer no longer agrees with PostgreSQL fails the ratchet. The parser's
/// fields come with M2; until then these tests keep their denominators in step with the corpus.
/// </summary>
public class ReportBaselineTests
{
    private static readonly Lazy<CorpusSummary> s_summary = new(static () => CorpusSummary.Read(PgoCorpus.Root, measureTokens: true));

    [Fact]
    public void The_baseline_has_the_denominators_of_the_corpus()
    {
        JsonObject baseline = JsonNode.Parse(File.ReadAllText(Path.Combine(PgoCorpus.Root, ReportCommand.BaselineFileName)))!.AsObject();
        List<string> problems = ReportCommand.Compare(s_summary.Value.ToBaseline(), baseline);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_token_streams_of_every_record_agree_and_the_baseline_says_so()
    {
        JsonObject baseline = JsonNode.Parse(File.ReadAllText(Path.Combine(PgoCorpus.Root, ReportCommand.BaselineFileName)))!.AsObject();
        Assert.Empty(s_summary.Value.TokenDifferences);
        foreach ((string name, StratumCounts counts) in s_summary.Value.ByStratum)
        {
            Assert.Equal(counts.Records - counts.Skipped, counts.TokensAgree);
            Assert.Equal(counts.TokensAgree, (int)baseline["strata"]![name]!["agree"]!["tokens"]!);
        }
    }

    [Fact]
    public void The_ratchet_reports_a_stale_baseline_and_a_regression()
    {
        JsonObject measured = s_summary.Value.ToBaseline();
        JsonObject baseline = JsonNode.Parse(measured.ToJsonString())!.AsObject();
        Assert.Empty(ReportCommand.Compare(measured, baseline));

        // The corpus grew and nobody rewrote the baseline.
        baseline["strata"]!["natural"]!["records"] = 1;
        Assert.Contains(ReportCommand.Compare(measured, baseline), static problem => problem.StartsWith("natural.records is ", StringComparison.Ordinal));

        // Agreement that was reached once must not fall.
        baseline = JsonNode.Parse(measured.ToJsonString())!.AsObject();
        int tokens = (int)measured["strata"]!["natural"]!["agree"]!["tokens"]!;
        baseline["strata"]!["natural"]!["agree"]!["tokens"] = tokens + 5;
        baseline["strata"]!["generated"]!["gates"]!["M2"]!["agree"] = 7;
        List<string> problems = ReportCommand.Compare(measured, baseline);
        Assert.Contains($"natural: agreement on tokens fell from {tokens + 5} to {tokens}", problems);
        Assert.Contains("generated.M2: agreement fell from 7 to 0", problems);

        baseline["pg"] = "another build";
        Assert.Contains(ReportCommand.Compare(measured, baseline), static problem => problem.StartsWith("the baseline is of 'another build'", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_stratum_has_records_and_gate_sets()
    {
        CorpusSummary summary = s_summary.Value;
        Assert.Equal(CorpusSummary.Strata.Order(), summary.ByStratum.Keys);
        foreach ((string name, StratumCounts counts) in summary.ByStratum)
        {
            Assert.True(counts.Records > 0, name);
            Assert.Equal(counts.Records, counts.Accepted + counts.Rejected + counts.Skipped);
            Assert.Equal(counts.Records - counts.Skipped, counts.Gates.Sum());      // every record with an expectation is in one gate set
            Assert.Equal(counts.Records, counts.Modes.Sum());
        }

        // The natural corpus is the one with the other parse modes: types and PL/pgSQL expressions come from the capture.
        Assert.All(summary.ByStratum["natural"].Modes, static count => Assert.True(count > 0));
        Assert.True(summary.RulesReduced["natural"] > 2000);
        Assert.Equal("natural", CorpusSummary.StratumOf("pg/contrib/hstore/hstore--1.4.sql.pgo"));
        Assert.Equal("vectors", CorpusSummary.StratumOf("lexer.pgo"));
        Assert.Equal("capture/pg_regress", CorpusSummary.SourceOf("capture/pg_regress/select.pgo"));
        Assert.Equal("pg/contrib", CorpusSummary.SourceOf("pg/contrib/hstore/hstore--1.4.sql.pgo"));
        Assert.Equal("pg/src/backend/catalog", CorpusSummary.SourceOf("pg/src/backend/catalog/system_views.sql.pgo"));
        Assert.Equal("generated/lrstates.pgo", CorpusSummary.SourceOf("generated/lrstates.pgo"));
    }

    [Fact]
    public void Known_differences_name_records_of_the_corpus()
    {
        string[] fields = ["tokens", "outcome", "error", "notices", "statements"];
        var ids = new HashSet<string>(PgoCorpus.Files.SelectMany(static path => PgoCorpus.Load(path).Records).Select(static record => record.Id), StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(PgoCorpus.Root, "known-diffs.tsv")).Where(static line => line.Length > 0 && line[0] != '#'))
        {
            string[] columns = line.Split('\t');
            Assert.True(columns.Length == 5, $"'{line}' has not five columns.");
            Assert.Contains(columns[0], ids);
            Assert.Contains(columns[1], fields);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", columns[2]);
            Assert.NotEqual("", columns[3]);     // every known difference has an issue (plan: exit rule)
            Assert.NotEqual("", columns[4]);
        }
    }
}
