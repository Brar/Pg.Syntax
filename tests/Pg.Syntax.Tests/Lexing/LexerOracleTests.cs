using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Testing;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Lexing;

/// <summary>
/// The M1 gate (plan: M1): on every record of the corpus the lexer's token streams are PostgreSQL's. Each golden
/// record holds the hashes of the canonical dumps of PostgreSQL's core lexer and of its filter; <c>lexer.pgo</c>
/// holds the dumps themselves. One test per golden file, so a failure names the file and its first differences.
/// </summary>
public class LexerOracleTests
{
    private static readonly GeneratorSpecs s_specs = new();

    public static TheoryData<string> AllFiles() => PgoCorpus.FilesBelow("");

    [Fact]
    public void A_dump_is_what_the_oracle_writes_for_a_simple_statement()
    {
        // The form itself, so that the comparison of hashes below cannot be vacuous: PostgreSQL's dumps of
        // "SELECT x NOT IN (1, 'a b') -- c" with its filter's NOT_LA.
        (string core, string filtered) = CanonicalLexerDump.Both("SELECT x NOT IN (1, 'a b') -- c");
        Assert.Equal("SELECT 0 6\nIDENT 7 8 s:x\nNOT 9 12\nIN_P 13 15\n'(' 16 17\nICONST 17 18 i:1\n',' 18 19\nSCONST 20 25 s:a b\n')' 25 26\n$end 31 31\n", core);
        Assert.Equal(core.Replace("NOT 9 12", "NOT_LA 9 12", StringComparison.Ordinal), filtered);
        Assert.Matches("^[0-9a-f]{16}$", CanonicalLexerDump.Hash(core));
        Assert.NotEqual(CanonicalLexerDump.Hash(core), CanonicalLexerDump.Hash(filtered));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void Token_streams_are_those_of_PostgreSQL(string path)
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

            (string core, string filtered) = CanonicalLexerDump.Both(text, record.BackslashQuote switch
            {
                BackslashQuote.Off => BackslashQuoteSetting.Off,
                BackslashQuote.On => BackslashQuoteSetting.On,
                _ => BackslashQuoteSetting.SafeEncoding,
            });
            compared++;
            bool coreEqual = record.CoreDump is not null ? core == record.CoreDump : CanonicalLexerDump.Hash(core) == record.CoreHash;
            bool filteredEqual = record.BaseDump is not null ? filtered == record.BaseDump : CanonicalLexerDump.Hash(filtered) == record.BaseHash;
            if (coreEqual && filteredEqual)
            {
                continue;
            }

            if (differences.Count < 5)
            {
                string excerpt = text.Length <= 200 ? text : text[..200] + "…";
                string detail = record.CoreDump is not null
                    ? $"  PostgreSQL core:\n{Indent(record.CoreDump)}  ours:\n{Indent(core)}  PostgreSQL filtered:\n{Indent(record.BaseDump!)}  ours:\n{Indent(filtered)}"
                    : $"  ours ({(coreEqual ? "filtered stream differs" : "core stream differs")}):\n{Indent(coreEqual ? filtered : core)}";
                differences.Add($"{record.Id} ({record.Origin}): {excerpt}\n{detail}");
            }
            else
            {
                differences.Add(record.Id);
            }
        }

        // Every record with an expectation was compared.
        Assert.Equal(file.Records.Count(static record => record.Outcome != PgoOutcome.Skip), compared);
        Assert.True(
            differences.Count == 0,
            $"{differences.Count} of {compared} records of {path} differ from PostgreSQL's token streams.\n" + string.Join("\n", differences.Take(5))
            + "\nSee PostgreSQL's side with: dotnet run --project tools/OracleRunner -- parse --lex \"<sql>\"");

        static string Indent(string dump)
        {
            string[] lines = dump.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            return string.Concat(lines.Take(40).Select(static line => "      " + line + "\n")) + (lines.Length > 40 ? "      …\n" : "");
        }
    }
}
