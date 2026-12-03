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
                .Where(static path => !path.EndsWith(".cs", StringComparison.Ordinal) && path is not (PgoManifest.FileName or "known-diffs.tsv" or "report-baseline.json" or "gates.tsv" or "README.md"))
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
