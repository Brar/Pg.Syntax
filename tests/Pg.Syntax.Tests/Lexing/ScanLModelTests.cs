using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Flex;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Testing;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Lexing;

/// <summary>
/// The reference model of scan.l is only worth fuzzing against if it is PostgreSQL's lexer. These tests hold it to
/// the recorded corpus: its core token stream must be PostgreSQL's on every record, exactly as the product's must.
/// </summary>
public class ScanLModelTests
{
    private static readonly GeneratorSpecs s_specs = new();

    public static TheoryData<string> AllFiles() => PgoCorpus.FilesBelow("");

    [Fact]
    public void The_model_reads_every_rule_of_scan_l()
    {
        // The constructor refuses a scan.l whose rules are not the ones it translates.
        Assert.NotNull(GrammarData.ScanLModel);
        Assert.Equal(
            "SELECT 0 6\nIDENT 7 8 s:x\nNOT 9 12\nIN_P 13 15\n'(' 16 17\nICONST 17 18 i:1\n',' 18 19\nSCONST 20 25 s:a b\n')' 25 26\n$end 31 31\n",
            GrammarData.ScanLModel.CoreDump("SELECT x NOT IN (1, 'a b') -- c"u8));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void The_models_core_token_stream_is_PostgreSQLs(string path)
    {
        PgoFile file = PgoCorpus.Load(path);
        var differences = new List<string>();
        int compared = 0;
        foreach (PgoRecord record in file.Records)
        {
            if (record.Outcome == PgoOutcome.Skip || record.CoreHash is null)
            {
                continue;
            }

            string text;
            lock (s_specs)
            {
                text = record.Text ?? s_specs.Resolve(record.Origin).Text;
            }

            string core = GrammarData.ScanLModel.CoreDump(Encoding.UTF8.GetBytes(text), record.BackslashQuote switch
            {
                BackslashQuote.Off => ModelBackslashQuote.Off,
                BackslashQuote.On => ModelBackslashQuote.On,
                _ => ModelBackslashQuote.SafeEncoding,
            });
            compared++;
            if (record.CoreDump is not null ? core == record.CoreDump : CanonicalLexerDump.Hash(core) == record.CoreHash)
            {
                continue;
            }

            string excerpt = text.Length <= 200 ? text : text[..200] + "…";
            differences.Add($"{record.Id} ({record.Origin}): {excerpt}\n  the model:\n{core}" + (record.CoreDump is null ? "" : $"  PostgreSQL:\n{record.CoreDump}"));
        }

        Assert.Equal(file.Records.Count, compared);
        Assert.True(differences.Count == 0, $"{differences.Count} of {compared} records of {path} differ.\n" + string.Join("\n", differences.Take(3)));
    }
}
