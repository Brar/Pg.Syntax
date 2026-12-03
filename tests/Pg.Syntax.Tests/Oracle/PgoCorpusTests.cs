using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>
/// The integrity of the committed golden files (oracle.md 5.1 and 5.3): the manifest covers them, every file is
/// exactly what OracleRunner writes, and every record is the real oracle's answer to the input its id names.
/// </summary>
public class PgoCorpusTests
{
    public static TheoryData<string> AllFiles() => PgoCorpus.FilesBelow("");

    [Fact]
    public void The_manifest_lists_exactly_the_files_of_the_corpus()
    {
        // Next to the golden files the folder holds the tests themselves and the lists that are edited by hand.
        string[] onDisk =
        [
            .. Directory.EnumerateFiles(PgoCorpus.Root, "*", SearchOption.AllDirectories)
                .Select(static path => Path.GetRelativePath(PgoCorpus.Root, path).Replace('\\', '/'))
                .Where(static path => !path.EndsWith(".cs", StringComparison.Ordinal) && path is not (PgoManifest.FileName or "known-diffs.tsv" or "report-baseline.json" or "gates.tsv" or "corpus-rules.tsv" or "README.md"))
                .Order(StringComparer.Ordinal),
        ];
        Assert.Equal(PgoCorpus.Manifest.Files.Keys, onDisk);
    }

    [Fact]
    public void The_corpus_was_recorded_at_the_pinned_commit()
    {
        string pinned = File.ReadAllText(RepositoryRoot.Combine("vendor", "postgresql", "PG_COMMIT")).Trim();
        Assert.Equal(pinned, PgoCorpus.Manifest.Stamp.Commit);
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void A_golden_file_is_intact(string path)
    {
        byte[] bytes = PgoCorpus.ReadVerified(path);
        PgoFile file = PgoFile.Parse(bytes, path);

        Assert.Equal(PgoCorpus.Manifest.Stamp, file.Stamp);
        Assert.Equal(PgoFile.DefaultProfile, file.Profile);
        Assert.Equal(PgoCorpus.Manifest.Files[path].Records, file.Records.Count);

        // The file is byte for byte what the writer produces from its records: nothing in it is hand-made.
        Assert.True(bytes.AsSpan().SequenceEqual(file.ToBytes()), "The file is not in the writer's form.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (PgoRecord record in file.Records)
        {
            Assert.True(ids.Add(record.Id), $"{record.Id} occurs twice.");
            Assert.Equal("pg", record.By);      // only the real oracle's answers are committed (plan: Verification 4)
            if (record.Text is not null)
            {
                Assert.Equal(record.Id, PgoId.Compute(record.Mode, record.BackslashQuote, record.Text));
            }
            else
            {
                Assert.True(GeneratorSpecs.IsSpec(record.Origin), $"{record.Id} has neither a text nor a generator spec.");
            }

            switch (record.Outcome)
            {
                case PgoOutcome.Ok:
                    Assert.NotNull(record.Statements);
                    Assert.Null(record.Message);
                    break;
                case PgoOutcome.Error:
                    Assert.Matches("^[0-9A-Z]{5}$", record.SqlState);
                    Assert.NotNull(record.Message);
                    Assert.NotNull(record.Source);
                    break;
                default:
                    Assert.Equal("crash", record.SkipReason);
                    break;
            }

            if (record.Outcome != PgoOutcome.Skip)
            {
                Assert.Matches("^[0-9a-f]{16}$", record.CoreHash);
                Assert.Matches("^[0-9a-f]{16}$", record.BaseHash);
            }
        }
    }

    [Fact]
    public void The_natural_corpus_holds_every_input_once()
    {
        // The capture, the deparsed objects and the static sources are extracted one after the other, and an
        // input that an earlier one holds is left out (oracle.md 4).
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in PgoCorpus.Files.Where(static path => path.StartsWith("capture/", StringComparison.Ordinal) || path.StartsWith("deparse/", StringComparison.Ordinal) || path.StartsWith("pg/", StringComparison.Ordinal)))
        {
            foreach (PgoRecord record in PgoCorpus.Load(path).Records)
            {
                Assert.True(owners.TryAdd(record.Id, path), $"{record.Id} is in {path} and in {owners.GetValueOrDefault(record.Id)}.");
            }
        }

        // The sequences name what psql sent for each regression test, in order: every id must be a captured input.
        foreach (string path in PgoCorpus.Manifest.Files.Keys.Where(static path => path.EndsWith(".seq", StringComparison.Ordinal)))
        {
            string[] ids = File.ReadAllLines(PgoCorpus.FullPath(path));
            Assert.Equal(PgoCorpus.Manifest.Files[path].Records, ids.Length);
            Assert.All(ids, id => Assert.True(owners.ContainsKey(id), $"{path} names {id}, which no capture file holds."));
        }
    }

    [Fact]
    public void Every_record_has_a_gate_set()
    {
        // gates.tsv: per golden file one digit per record, the milestone whose gate set the record belongs to.
        var gates = File.ReadAllLines(Path.Combine(PgoCorpus.Root, "gates.tsv"))
            .Where(static line => line.Length > 0 && line[0] != '#')
            .Select(static line => line.Split('\t'))
            .ToDictionary(static fields => fields[0], static fields => fields[1], StringComparer.Ordinal);
        Assert.Equal(PgoCorpus.Files, gates.Keys.Order(StringComparer.Ordinal));
        foreach (string path in PgoCorpus.Files)
        {
            PgoFile file = PgoCorpus.Load(path);
            Assert.Equal(file.Records.Count, gates[path].Length);
            for (int i = 0; i < file.Records.Count; i++)
            {
                // 0 only where there is no expectation; else M2 to M8.
                Assert.Equal(file.Records[i].Outcome == PgoOutcome.Skip, gates[path][i] == '0');
                Assert.InRange(gates[path][i], '0', '8');
                Assert.NotEqual('1', gates[path][i]);
            }
        }
    }

    [Theory]
    [InlineData("capture", "capture/")]
    [InlineData("deparse", "deparse/")]
    [InlineData("pg", "pg/")]
    [InlineData("coverage", "generated/coverage.pgo")]
    public void The_structural_trace_data_covers_every_accepted_record(string group, string prefix)
    {
        string path = RepositoryRoot.Combine("tests", "Pg.Syntax.GrammarTools", "Data", "REL_19", "traces", group + ".traces.gz");
        using var gzip = new System.IO.Compression.GZipStream(File.OpenRead(path), System.IO.Compression.CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        string[] lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Pg.Syntax.GrammarTools.Grammar grammar = Pg.Syntax.GrammarTools.GrammarData.Grammar;
        Assert.StartsWith("#traces v1 rules=" + Pg.Syntax.GrammarTools.Analysis.StructuralRules.Hash(grammar) + " ", lines[0], StringComparison.Ordinal);
        Assert.Equal("#pg " + PgoCorpus.Manifest.Stamp.Pg, lines[1]);

        // @id, then the S line (two numbers per shifted token) and the R line (three per structural reduction).
        var traced = new Dictionary<string, (string Shifts, string Reductions)>(StringComparer.Ordinal);
        for (int i = Array.FindIndex(lines, static line => line[0] == '@'); i < lines.Length; i += 3)
        {
            Assert.StartsWith("S", lines[i + 1], StringComparison.Ordinal);
            Assert.StartsWith("R", lines[i + 2], StringComparison.Ordinal);
            traced.Add(lines[i][1..], (lines[i + 1], lines[i + 2]));
        }

        IReadOnlySet<int> structural = Pg.Syntax.GrammarTools.Analysis.StructuralRules.Compute(grammar);
        int accepted = 0;
        foreach (string file in PgoCorpus.Files.Where(file => file.StartsWith(prefix, StringComparison.Ordinal)))
        {
            foreach (PgoRecord record in PgoCorpus.Load(file).Records.Where(static record => record.Outcome == PgoOutcome.Ok && record.Text is not null))
            {
                accepted++;
                Assert.True(traced.TryGetValue(record.Id, out (string Shifts, string Reductions) trace), $"{record.Id} of {file} has no trace.");
                string[] shifts = trace.Shifts.Split(' ');
                string[] reductions = trace.Reductions.Split(' ');
                Assert.True(shifts.Length % 2 == 1 && reductions.Length % 3 == 1, $"{record.Id}: incomplete lines.");
                for (int k = 1; k < reductions.Length; k += 3)
                {
                    Assert.Contains(int.Parse(reductions[k], System.Globalization.CultureInfo.InvariantCulture), structural);
                }
            }
        }

        Assert.Equal(accepted, traced.Count);
    }

    [Fact]
    public void Every_generator_spec_rebuilds_the_recorded_input()
    {
        var specs = new GeneratorSpecs();
        int checkedRecords = 0;
        foreach (string path in PgoCorpus.Files)
        {
            foreach (PgoRecord record in PgoCorpus.Load(path).Records.Where(static record => record.Text is null))
            {
                // The id covers the mode and the text, so it proves both.
                string text = specs.Resolve(record.Origin).Text;
                Assert.True(record.Id == PgoId.Compute(record.Mode, record.BackslashQuote, text), $"{record.Origin} in {path} does not rebuild the input {record.Id}.");
                checkedRecords++;
            }
        }

        Assert.True(checkedRecords > 0);
    }
}
