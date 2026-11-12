using System.Text;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>The formats between OracleRunner and the oracle (oracle.md 3.3 and 5.2). No oracle is needed here.</summary>
public class OracleFormatsTests
{
    [Fact]
    public void A_batch_is_the_magic_and_length_prefixed_records()
    {
        using var stream = new MemoryStream();
        BatchFormat.Write(stream, [new OracleInput("SELECT 1"), new OracleInput("ä", RawParseMode.TypeName, BackslashQuote.Off)], firstId: 7);
        byte[] expected =
        [
            .. "PGOB1\0\0\0"u8,
            7, 0, 0, 0, 0, 0, 0, 0, 8, 0, 0, 0, .. "SELECT 1"u8,
            8, 0, 0, 0, 1, 1, 0, 0, 2, 0, 0, 0, 0xC3, 0xA4,
        ];
        Assert.Equal(expected, stream.ToArray());
    }

    [Fact]
    public void Only_valid_text_without_NUL_can_reach_PostgreSQL()
    {
        Assert.True(BatchFormat.IsRepresentable("SELECT 1"));
        Assert.True(BatchFormat.IsRepresentable("SELECT '😀'"));
        Assert.False(BatchFormat.IsRepresentable("SELECT '\0'"));

        // Lone surrogates, built here because a test runner may not carry them through as theory data.
        string high = "SELECT '" + (char)0xD83D + "'";
        string swapped = "SELECT '" + (char)0xDE00 + (char)0xD83D + "'";
        Assert.False(BatchFormat.IsRepresentable(high));
        Assert.False(BatchFormat.IsRepresentable(swapped));
        Assert.Throws<EncoderFallbackException>(() => BatchFormat.Write(Stream.Null, [new OracleInput(high)]));
        Assert.Throws<EncoderFallbackException>(() => BatchFormat.Write(Stream.Null, [new OracleInput(swapped)]));
    }

    [Fact]
    public void Copy_text_rows_are_split_and_unescaped()
    {
        byte[] output = Encoding.UTF8.GetBytes("0\t0\tf\t42601\t10\t\\N\ta\\tb\\nc\\\\d\\r\n1\t0\tt\t\\N\t\\N\t0\tä😀\t\n");
        List<string?[]> rows = CopyText.Read(output);
        Assert.Equal(2, rows.Count);
        Assert.Equal(["0", "0", "f", "42601", "10", null, "a\tb\nc\\d\r"], rows[0]);
        Assert.Equal(["1", "0", "t", null, null, "0", "ä😀", ""], rows[1]);
        Assert.False(CopyText.NullableBool(rows[0][2]));
        Assert.Null(CopyText.NullableInt(rows[0][5]));
        Assert.Equal(10, CopyText.NullableInt(rows[0][4]));
    }

    [Fact]
    public void Truncated_copy_output_is_rejected()
    {
        Assert.Throws<InvalidDataException>(() => CopyText.Read("0\t1"u8));
        Assert.Throws<DecoderFallbackException>(() => CopyText.Read([0xC3, (byte)'\n']));
    }

    [Fact]
    public void A_lexer_dump_is_parsed_into_tokens_and_events()
    {
        // The base stream of: SELECT x NOT IN (1, 'a b') followed by a NOTICE and an ERROR line.
        LexerDump dump = LexerDump.Parse(
            """
            SELECT 0 6
            IDENT 7 8 s:x
            NOT_LA 9 12
            IN_P 13 15
            '(' 16 17
            ICONST 17 18 i:1
            ',' 18 19
            SCONST 20 25 s:a b
            !NOTICE 42622 0 identifier "aa" will be truncated to "a"
            ')' 25 26
            !ERROR 42601 27 unterminated quoted string at or near "'x\ty"

            """);
        Assert.Equal(9, dump.Tokens.Count);
        Assert.Equal(new DumpToken("IDENT", 7, 8, "x"), dump.Tokens[1]);
        Assert.Equal(new DumpToken("','", 18, 19, null), dump.Tokens[6]);
        Assert.Equal(new DumpToken("SCONST", 20, 25, "a b"), dump.Tokens[7]);
        Assert.Equal(2, dump.Events.Count);
        Assert.Equal((8, new DumpEvent("NOTICE", "42622", 0, "identifier \"aa\" will be truncated to \"a\"")), dump.Events[0]);
        Assert.Equal(new DumpEvent("ERROR", "42601", 27, "unterminated quoted string at or near \"'x\ty\""), dump.Error);
    }

    [Fact]
    public void A_dump_that_ends_normally_has_no_error()
    {
        LexerDump dump = LexerDump.Parse("ICONST 0 1 i:1\n$end 1 1\n");
        Assert.Null(dump.Error);
        Assert.Equal("$end", dump.Tokens[^1].Name);
    }

    [Theory]
    [InlineData(@"C:\Users\x\repo\tools\oracle\oracle.sh", "/mnt/c/Users/x/repo/tools/oracle/oracle.sh")]
    [InlineData(@"D:\a b\c", "/mnt/d/a b/c")]
    public void Windows_paths_map_to_the_WSL_automount(string windows, string linux)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows paths are resolved on Windows only.");
        Assert.Equal(linux, new WslOracleHost("Ubuntu-26.04", @"C:\Users\x\repo").ToOraclePath(windows));
    }

    [Fact]
    public void The_backend_pid_is_read_from_standard_error()
    {
        Assert.Equal(4711, new OracleRunResult(0, "pgo-backend-pid 4711\n").BackendPid);
        Assert.Equal(4711, new OracleRunResult(2, "psql: warning\npgo-backend-pid 4711\nserver closed the connection unexpectedly\n").BackendPid);
        Assert.Equal(0, new OracleRunResult(5, "oracle does not accept connections\n").BackendPid);
    }
}
