using System.Security.Cryptography;
using System.Text;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>The golden-file format <c>.pgo</c> v1 and the manifest (oracle.md 5.1). No oracle is needed here.</summary>
public class PgoFormatTests
{
    private static readonly PgoStamp s_stamp = new("REL_19_STABLE 0123456789abcdef0123456789abcdef01234567 (19.0)", "pg_parse_oracle 1.0 bison 3.8.2 flex 2.6.4");

    [Fact]
    public void An_id_is_the_hash_of_the_key_byte_and_the_text()
    {
        byte[] text = Encoding.UTF8.GetBytes("SELECT 'ä';");
        Assert.Equal(Expected(0, text), PgoId.Compute(RawParseMode.Default, BackslashQuote.Profile, "SELECT 'ä';"));
        Assert.Equal(Expected(1, text), PgoId.Compute(RawParseMode.TypeName, BackslashQuote.Profile, "SELECT 'ä';"));
        Assert.Equal(Expected(16, text), PgoId.Compute(RawParseMode.Default, BackslashQuote.Off, "SELECT 'ä';"));
        Assert.Equal(Expected(32 + 5, text), PgoId.Compute(RawParseMode.PlpgsqlAssign3, BackslashQuote.On, "SELECT 'ä';"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PgoId.Compute(RawParseMode.Default, BackslashQuote.SafeEncoding, "x"));

        static string Expected(byte key, byte[] text) => Convert.ToHexStringLower(SHA256.HashData([key, .. text]))[..16];
    }

    [Fact]
    public void A_file_is_written_exactly_as_the_design_shows()
    {
        var file = new PgoFile
        {
            Source = "capture:pg_regress/select",
            Stamp = s_stamp,
            Records =
            [
                new PgoRecord
                {
                    Id = PgoId.Compute(RawParseMode.Default, BackslashQuote.Profile, "SELECT 1 +"),
                    Mode = RawParseMode.Default,
                    Text = "SELECT 1 +",
                    Origin = "top:118",
                    Outcome = PgoOutcome.Error,
                    SqlState = "42601",
                    Position = 11,
                    Message = PgoText.From("syntax error at end of input"),
                    CoreHash = "3f9a0c1d2e4b5a69",
                    BaseHash = "3f9a0c1d2e4b5a60",
                    Source = "scanner_yyerror",
                },
                new PgoRecord
                {
                    Id = PgoId.Compute(RawParseMode.Default, BackslashQuote.Profile, "SELECT 1;"),
                    Mode = RawParseMode.Default,
                    Text = "SELECT 1;",
                    Origin = "top:120",
                    Outcome = PgoOutcome.Ok,
                    Statements = "SELECT|0|8",
                    CoreHash = "1b2c1b2c1b2c1b2c",
                    BaseHash = "1b2c1b2c1b2c1b2c",
                },
            ],
        };
        string expected =
            "#pgo v1 source=capture:pg_regress/select\n" +
            "#pg REL_19_STABLE 0123456789abcdef0123456789abcdef01234567 (19.0)\n" +
            "#oracle pg_parse_oracle 1.0 bison 3.8.2 flex 2.6.4\n" +
            "#profile backslash_quote=safe_encoding client_encoding=UTF8 lc_messages=C\n" +
            "@" + file.Records[0].Id + " sql 10 top:118\n" +
            "SELECT 1 +\n" +
            "=err 42601 11 syntax error at end of input\n" +
            "~by pg\n" +
            "~lex 3f9a0c1d2e4b5a69 3f9a0c1d2e4b5a60\n" +
            "~src scanner_yyerror\n" +
            "@" + file.Records[1].Id + " sql 9 top:120\n" +
            "SELECT 1;\n" +
            "=ok\n" +
            "~by pg\n" +
            "~stmts SELECT|0|8\n" +
            "~lex 1b2c1b2c1b2c1b2c\n";
        Assert.Equal(expected, Encoding.UTF8.GetString(file.ToBytes()));
        Assert.Equal("0123456789abcdef0123456789abcdef01234567", file.Stamp.Commit);
    }

    [Fact]
    public void Every_kind_of_record_survives_writing_and_reading()
    {
        // A text may contain anything, because it is length-prefixed: line breaks, a line that looks like a record
        // header or an annotation, and no line break at its end.
        string tricky = "SELECT 1;\r\n@0123456789abcdef sql 3 x\n=ok\n~by pg\n\tSELECT '😀'";
        string longMessage = "unterminated quoted string at or near \"'" + new string('ä', 400) + "\"";
        var records = new List<PgoRecord>
        {
            new()
            {
                Id = PgoId.Compute(RawParseMode.Default, BackslashQuote.Profile, tricky),
                Mode = RawParseMode.Default,
                Text = tricky,
                Origin = "src/test/regress/sql/a b.sql:12",
                Outcome = PgoOutcome.Ok,
                Statements = "SELECT|0|8;SELECT|11|52",
                Notices = [new PgoNotice("NOTICE", "42622", 0, PgoText.From("identifier \"a\tb\" will be truncated")), new PgoNotice("WARNING", "01000", 8, PgoText.From("GLOBAL is deprecated"))],
                CoreHash = "0000000000000001",
                BaseHash = "0000000000000002",
            },
            new()
            {
                Id = PgoId.Compute(RawParseMode.PlpgsqlExpr, BackslashQuote.Off, "E'\\''"),
                Mode = RawParseMode.PlpgsqlExpr,
                BackslashQuote = BackslashQuote.Off,
                Text = "E'\\''",
                Origin = "nested:7",
                Outcome = PgoOutcome.Error,
                SqlState = "22P06",
                Position = 1,
                Message = PgoText.From("unsafe use of \\' in a string literal"),
                Detail = PgoText.From("a detail\nwith two lines"),
                Hint = PgoText.From("Use '' to write quotes in strings."),
                CoreHash = "0000000000000003",
                BaseHash = "0000000000000004",
                Source = "core_yylex",
            },
            new()
            {
                Id = "00000000000000aa",
                Mode = RawParseMode.Default,
                Text = null,
                Origin = "gen:depth(61,0,1111)",
                Outcome = PgoOutcome.Error,
                SqlState = "42601",
                Position = 123456,
                Message = PgoText.From(longMessage),
                CoreHash = "0000000000000005",
                BaseHash = "0000000000000006",
                Source = "base_yyparse r1234",
            },
            new()
            {
                Id = PgoId.Compute(RawParseMode.TypeName, BackslashQuote.On, ""),
                Mode = RawParseMode.TypeName,
                BackslashQuote = BackslashQuote.On,
                Text = "",
                Origin = "x",
                Outcome = PgoOutcome.Skip,
                SkipReason = "crash",
            },
            new()
            {
                Id = PgoId.Compute(RawParseMode.Default, BackslashQuote.Profile, "SELECT 1"),
                Mode = RawParseMode.Default,
                Text = "SELECT 1",
                Origin = "L-01",
                Outcome = PgoOutcome.Ok,
                Statements = "SELECT|0|8",
                CoreHash = "0000000000000007",
                BaseHash = "0000000000000008",
                CoreDump = "SELECT 0 6\nICONST 7 8 i:1\n$end 8 8\n",
                BaseDump = "SELECT 0 6\nICONST 7 8 i:1\n$end 8 8\n",
            },
        };
        var file = new PgoFile { Source = "test", Stamp = s_stamp, Records = records };
        byte[] bytes = file.ToBytes();
        PgoFile read = PgoFile.Parse(bytes, "test.pgo");

        Assert.Equal(file.Source, read.Source);
        Assert.Equal(file.Stamp, read.Stamp);
        Assert.Equal(PgoFile.DefaultProfile, read.Profile);
        Assert.Equal(records, read.Records);
        Assert.Equal(bytes, read.ToBytes());
        Assert.Equal(1234, read.Records[2].SourceRule);
        Assert.Equal(0, read.Records[1].SourceRule);
        Assert.True(read.Records[2].Message!.Value.IsLong);
        Assert.True(read.Records[2].Message!.Value.Matches(longMessage));
        Assert.False(read.Records[2].Message!.Value.Matches(longMessage.Replace("unterminated", "Unterminated", StringComparison.Ordinal)));
        Assert.DoesNotContain(new string('ä', 300), Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_text_is_kept_as_length_hash_and_template()
    {
        Assert.False(PgoText.From(new string('a', 256)).IsLong);
        Assert.Equal(new string('a', 256), PgoText.From(new string('a', 256)).ToField());

        string text = "syntax error at or near \"" + new string('x', 300) + "\" and \"y\" then " + new string('ö', 200);
        PgoText compact = PgoText.From(text);
        Assert.True(compact.IsLong);
        Assert.Equal(Encoding.UTF8.GetByteCount(text), compact.Bytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16], compact.Hash);

        // The template: quoted fragments become "%s", then it is cut to 256 bytes without splitting a character.
        string template = "syntax error at or near \"%s\" and \"%s\" then ";
        Assert.StartsWith(template, compact.Value, StringComparison.Ordinal);
        Assert.Equal(template + new string('ö', (256 - template.Length) / 2), compact.Value);
        Assert.True(Encoding.UTF8.GetByteCount(compact.Value) <= PgoText.MaxBytes);

        string field = compact.ToField();
        Assert.StartsWith("\\L" + compact.Bytes + ":" + compact.Hash + " ", field, StringComparison.Ordinal);
        Assert.Equal(compact, PgoText.Parse(field));

        // A short text that happens to start with \L cannot be mistaken for the long form, because \ is escaped.
        PgoText literal = PgoText.From("\\L12:0123456789abcdef x");
        Assert.Equal("\\\\L12:0123456789abcdef x", literal.ToField());
        Assert.Equal(literal, PgoText.Parse(literal.ToField()));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a\\b", "a\\\\b")]
    [InlineData("line\nbreak\r\ttab", "line\\nbreak\\r\\ttab")]
    [InlineData("bell\u0007 del\u007f", "bell\\x07 del\\x7F")]
    [InlineData("ä😀", "ä😀")]
    public void Text_fields_use_the_escaping_of_the_canonical_dumps(string text, string escaped)
    {
        Assert.Equal(escaped, CanonicalText.Escape(text));
        Assert.Equal(text, CanonicalText.Unescape(escaped));
    }

    [Theory]
    [InlineData("#pgo v2 source=x\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n#profile p\n@0123456789abcdef sql 5 x\nabc\n=ok\n~by pg\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n#profile p\n@0123456789abcdef sql 3 x\nabc\n~by pg\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n#profile p\n@0123456789abcdef sql 3 x\nabc\n=ok\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n#profile p\n@0123456789abcdef sql 3 x\nabc\n=ok\n~by pg\n~what 1\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n#profile p\n@0123456789abcdef sql/maybe 3 x\nabc\n=ok\n~by pg\n")]
    [InlineData("#pgo v1 source=x\n#pg a b (c)\n#oracle o\n#profile p\n@0123456789abcdef sql 3 x\nabc\n=ok\n~by pg")]
    public void A_damaged_file_is_rejected(string content)
    {
        InvalidDataException e = Assert.Throws<InvalidDataException>(() => PgoFile.Parse(Encoding.UTF8.GetBytes(content), "damaged.pgo"));
        Assert.StartsWith("damaged.pgo: ", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_manifest_lists_each_file_with_its_hash_and_record_count()
    {
        var manifest = new PgoManifest { Stamp = s_stamp };
        manifest.Files["generated/coverage.pgo"] = (PgoManifest.Sha256Hex("b"u8), 3476);
        manifest.Files["capture/pg_regress/select.pgo"] = (PgoManifest.Sha256Hex("a"u8), 12);
        byte[] bytes = manifest.ToBytes();
        Assert.Equal(
            "#manifest v1\n#pg " + s_stamp.Pg + "\n#oracle " + s_stamp.Oracle + "\n" +
            "capture/pg_regress/select.pgo\tca978112ca1bbdcafac231b39a23dc4da786eff8147c4e72b9807785afee48bb\t12\n" +
            "generated/coverage.pgo\t3e23e8160039594a33894f6564e1b1348bbd7a0088d42c4acb73eeaed59c009d\t3476\n",
            Encoding.UTF8.GetString(bytes));

        PgoManifest read = PgoManifest.Parse(bytes);
        Assert.Equal(s_stamp, read.Stamp);
        Assert.Equal(manifest.Files, read.Files);
        Assert.Throws<InvalidDataException>(() => PgoManifest.Parse("#manifest v1\n"u8));
    }

    [Theory]
    [InlineData("F 0\nS 0 2 2\nZ 123 4 17 -\n", 123, 4, 17, 0)]
    [InlineData("Z 0 - 1 2764\n", 0, -1, 1, 2764)]
    [InlineData(" 9 9\nZ 5 12 300 88\n", 5, 12, 300, 88)]
    public void The_last_line_of_a_trace_says_where_parsing_ended(string trace, int state, int lookahead, int height, int rule)
    {
        Assert.Equal(new TraceEnd(state, lookahead, height, rule), TraceEnd.Parse(trace));
        Assert.Null(TraceEnd.Parse(null));
        Assert.Throws<InvalidDataException>(() => TraceEnd.Parse("R 1 2 3 4\n"));
    }
}
