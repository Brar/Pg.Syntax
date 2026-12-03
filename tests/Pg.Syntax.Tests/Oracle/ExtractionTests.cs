using System.Buffers.Binary;
using System.Formats.Tar;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Extraction;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>The readers that turn sources into corpus inputs (oracle.md 4). No oracle is needed here.</summary>
public class ExtractionTests
{
    private static string[] Split(string script) => [.. SimpleSplitter.Split(script).Select(static part => part.Text)];

    [Fact]
    public void A_script_is_cut_at_top_level_semicolons()
    {
        var parts = SimpleSplitter.Split("SELECT 1;\n\n-- a comment\nSELECT 2; SELECT 3\n");
        Assert.Equal([("SELECT 1;", 1), ("SELECT 2;", 4), ("SELECT 3", 4)], parts);
    }

    [Theory]
    [InlineData("SELECT ';', 'a'';';")]
    [InlineData("SELECT E'\\';', e'\\\\';")]
    [InlineData("SELECT \"a;b\"\"c;\";")]
    [InlineData("SELECT $$;$$, $x$ ; $y$ ; $x$;")]
    [InlineData("SELECT /* ; /* ; */ ; */ 1;")]
    [InlineData("CREATE RULE r AS ON INSERT TO t DO (SELECT 1; SELECT 2);")]
    [InlineData("SELECT a$b$c, $1;")]
    public void Semicolons_inside_quotes_comments_and_parentheses_do_not_cut(string statement)
    {
        Assert.Equal([statement, "SELECT 2;"], Split(statement + " SELECT 2;"));
    }

    [Fact]
    public void An_extended_string_is_only_one_that_starts_with_E()
    {
        // In 'a\' the backslash is an ordinary character, so the string ends there.
        Assert.Equal(["SELECT 'a\\';", "SELECT 2;"], Split("SELECT 'a\\'; SELECT 2;"));
        Assert.Equal(["SELECT nameE'a\\';", "SELECT 2;"], Split("SELECT nameE'a\\'; SELECT 2;"));
    }

    [Fact]
    public void A_routine_body_keeps_its_semicolons()
    {
        string routine = "CREATE OR REPLACE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1; SELECT CASE WHEN a THEN 1 END; END;";
        Assert.Equal([routine, "SELECT 2;"], Split(routine + " SELECT 2;"));
        // Like psql, the splitter looks at words only outside parentheses: this "end" does not close the body.
        Assert.Equal(["CREATE PROCEDURE p() BEGIN ATOMIC SELECT (x.end); END;", "SELECT 2;"], Split("CREATE PROCEDURE p() BEGIN ATOMIC SELECT (x.end); END; SELECT 2;"));

        // BEGIN and END count only inside CREATE FUNCTION or PROCEDURE.
        Assert.Equal(["BEGIN;", "SELECT 1;", "END;"], Split("BEGIN; SELECT 1; END;"));
        Assert.Equal(["CREATE TABLE begin (a int);", "SELECT 1;"], Split("CREATE TABLE begin (a int); SELECT 1;"));
    }

    [Fact]
    public void Lines_are_joined_as_psql_does()
    {
        // An empty line is dropped, unless it is inside a quote or a comment.
        Assert.Equal(["SELECT 1\n;"], Split("SELECT 1\n\n;\n"));
        Assert.Equal(["SELECT '\n\n';"], Split("SELECT '\n\n';"));
        Assert.Equal(["SELECT /*\n\n*/ 1;"], Split("SELECT /*\n\n*/ 1;"));

        // Leading whitespace and -- comments are no part of a statement; a comment inside one is.
        Assert.Equal([("SELECT 1 -- b\n;", 2)], SimpleSplitter.Split("  -- a\n  SELECT 1 -- b\n;\n"));
        Assert.Equal(["/* kept */ SELECT 1;"], Split("/* kept */ SELECT 1;"));

        // A carriage return stays part of its line.
        Assert.Equal(["SELECT 1\r\n;"], Split("SELECT 1\r\n;"));
        Assert.Equal(["SELECT 1;"], Split((char)0xFEFF + "SELECT 1;"));
        Assert.Empty(Split("\n  \n-- only a comment\n"));
    }

    [Fact]
    public void A_meta_command_sends_what_is_buffered_and_takes_the_rest_of_its_line()
    {
        Assert.Equal(["SELECT 1 ", "SELECT 2;"], Split("SELECT 1 \\gset x_\n\\set y 1\nSELECT 2;\n\\q\n"));
    }

    [Fact]
    public void Program_listings_that_start_like_a_statement_are_extracted()
    {
        var starts = new HashSet<string> { "SELECT", "CREATE", "(" };
        string sgml =
            "<para>text</para>\n" +
            "<programlisting>\nSELECT a &lt; b &amp;&amp; c FROM <replaceable>table</replaceable>;<co id=\"x\"/>\n</programlisting>\n" +
            "<programlisting>#include &lt;stdio.h&gt;</programlisting>\n" +
            "<programlisting><![CDATA[CREATE TABLE t (a int CHECK (a < 3 && true));]]></programlisting>\n" +
            "<screen>SELECT ignored;</screen>\n" +
            "<programlisting>\n<prompt>$</prompt> <userinput>SELECT 1;</userinput>\n<computeroutput> ?column?</computeroutput>\n<userinput>SELECT 2;</userinput>\n</programlisting>\n" +
            "<programlisting>\ntestdb=&gt; SELECT 1\ntestdb-&gt; + 2;\n ?column?\n----------\n        3\n(1 row)\n=# SELECT 3; <lineannotation>-- not SQL</lineannotation>\n</programlisting>\n";
        (string Text, int Line)[] listings = [.. SgmlExtractor.ProgramListings(sgml, starts)];

        Assert.Equal(4, listings.Length);
        Assert.Equal(("\nSELECT a < b && c FROM table;\n", 2), listings[0]);
        Assert.Equal(("CREATE TABLE t (a int CHECK (a < 3 && true));", 6), listings[1]);
        Assert.Equal(("SELECT 1;\nSELECT 2;", 8), listings[2]);
        Assert.Equal(("SELECT 1\n+ 2;\nSELECT 3; ", 13), listings[3]);
    }

    [Fact]
    public void Function_examples_become_select_statements()
    {
        string sgml =
            "<row><entry role=\"func_table_entry\"><para role=\"func_signature\">\n" +
            " <function>abs</function> ( <replaceable>numeric_type</replaceable> )\n <returnvalue><replaceable>numeric_type</replaceable></returnvalue>\n</para>\n" +
            "<para>\n Absolute value\n</para>\n" +
            "<para>\n <literal>abs(-17.4)</literal>\n <returnvalue>17.4</returnvalue>\n</para>\n" +
            "<para>\n <literal>'a' &lt; <replaceable>b</replaceable></literal> <returnvalue>t</returnvalue>\n" +
            " <literal>SELECT 1</literal>\n <returnvalue>1</returnvalue>\n <literal>not an example</literal> text\n</para></entry></row>\n";
        Assert.Equal(
            [("SELECT abs(-17.4)", 9), ("SELECT 'a' < b", 13), ("SELECT 1", 14)],
            SgmlExtractor.FunctionExamples(sgml));
    }

    [Theory]
    [InlineData("a &lt;&gt;&amp;&quot;&apos; b", "a <>&\"' b")]
    [InlineData("&#65;&#x42;&#0;&mdash;&#xD800;", "AB&#0;&mdash;&#xD800;")]
    [InlineData("<optional> x </optional><emphasis>y</emphasis>", " x y")]
    [InlineData("a<![CDATA[<b>&lt;]]>c", "a<b>&lt;c")]
    public void Markup_is_decoded(string markup, string text)
    {
        Assert.Equal(text, SgmlExtractor.Decode(markup));
    }

    [Fact]
    public void The_capture_is_read_session_by_session_in_start_order()
    {
        byte[] later = Session(
            Record(mode: 0, topLevel: 1, backslashQuote: 2, encoding: 6, "pg_regress/b", "SELECT 3"u8),
            Record(mode: 2, topLevel: 0, backslashQuote: 0, encoding: 6, "pg_regress/b", "x + 1"u8));
        byte[] earlier = Session(
            Record(mode: 0, topLevel: 1, backslashQuote: 2, encoding: 35, "pg_regress/a", "SELECT E'\\''"u8),
            Record(mode: 1, topLevel: 0, backslashQuote: 1, encoding: 6, "", "int4"u8),
            Record(mode: 0, topLevel: 1, backslashQuote: 2, encoding: 8, "pg_regress/a", [(byte)'S', 0xE4]),      // not UTF-8
            Record(mode: 0, topLevel: 1, backslashQuote: 2, encoding: 6, "pg_regress/a", "SELECT '\0'"u8));
        byte[] truncated = [.. Session(Record(mode: 0, topLevel: 1, backslashQuote: 2, encoding: 6, "x", "SELECT 9"u8)), 1, 2, 3];

        using var tar = new MemoryStream();
        using (var writer = new TarWriter(tar, TarEntryFormat.Pax, leaveOpen: true))
        {
            Add(writer, "./cap-200-5000.pgoc", later);
            Add(writer, "./cap-100-1000.pgoc", earlier);
            Add(writer, "./cap-300-9000.pgoc", truncated);
            Add(writer, "./deparse.tsv", "view\tv1\tSELECT 1\\n  FROM t;\nrule\tr ON t\tCREATE RULE r AS …;\n"u8.ToArray());
            Add(writer, "./SUITES", "regress\tmake=0\n"u8.ToArray());
        }

        tar.Position = 0;
        CaptureData capture = CaptureData.Read(tar);

        Assert.Equal(3, capture.SessionFiles);
        Assert.Equal(2, capture.Unrepresentable);
        Assert.Equal(1, capture.TruncatedFiles);
        Assert.Equal("regress\tmake=0\n", capture.Suites);
        Assert.Equal([("view", "v1", "SELECT 1\n  FROM t;"), ("rule", "r ON t", "CREATE RULE r AS …;")], capture.Deparsed);
        Assert.Equal(
            [
                // safe_encoding under a client-only encoding (35 = SJIS) acts like off.
                new CapturedCall("pg_regress/a", true, RawParseMode.Default, BackslashQuote.Off, "SELECT E'\\''"),
                new CapturedCall("", false, RawParseMode.TypeName, BackslashQuote.On, "int4"),
                new CapturedCall("pg_regress/b", true, RawParseMode.Default, BackslashQuote.Profile, "SELECT 3"),
                new CapturedCall("pg_regress/b", false, RawParseMode.PlpgsqlExpr, BackslashQuote.Off, "x + 1"),
                new CapturedCall("x", true, RawParseMode.Default, BackslashQuote.Profile, "SELECT 9"),
            ],
            capture.Calls);

        static void Add(TarWriter writer, string name, byte[] content) =>
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(content) });

        static byte[] Session(params byte[][] records) => [.. "PGOC1\0\0\0"u8, .. records.SelectMany(static record => record)];

        static byte[] Record(byte mode, byte topLevel, byte backslashQuote, byte encoding, string application, ReadOnlySpan<byte> text)
        {
            byte[] app = Encoding.UTF8.GetBytes(application);
            byte[] record = new byte[16 + app.Length + text.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(record, 1);
            (record[4], record[5], record[6], record[7], record[8]) = (mode, topLevel, backslashQuote, encoding, (byte)app.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(12), (uint)text.Length);
            app.CopyTo(record, 16);
            text.CopyTo(record.AsSpan(16 + app.Length));
            return record;
        }
    }

    [Fact]
    public void A_generator_spec_rebuilds_its_input()
    {
        var specs = new GeneratorSpecs();
        string concat = GeneratorSpecs.Concat([(1, "SELECT "), (3, "("), (1, "1, 'a\tb' * 2")]);
        Assert.Equal("gen:concat(1*SELECT ,3*(,1*1\\x2C 'a\\tb' * 2)", concat);
        Assert.Equal(("SELECT (((1, 'a\tb' * 2", RawParseMode.Default), specs.Resolve(concat));
        Assert.Equal("SELECT (((1, 'a\tb' * 2", specs.Resolve(concat + GeneratorSpecs.LabelSeparator + "TV-001, OV-002").Text);
        Assert.Equal("a#b", specs.Resolve(GeneratorSpecs.Concat([(1, "a#b")])).Text);
        Assert.Throws<InvalidDataException>(() => specs.Resolve("gen:concat(SELECT)"));

        var suite = new DepthSuite(GrammarData.Grammar);
        DepthCycle cycle = suite.Cycles()[0];
        string depth = GeneratorSpecs.Depth(cycle, 3);
        Assert.StartsWith("gen:depth(", depth, StringComparison.Ordinal);
        Assert.Equal(suite.Build(cycle, 3)!.Text, specs.Resolve(depth).Text);

        Assert.True(GeneratorSpecs.IsSpec(depth));
        Assert.False(GeneratorSpecs.IsSpec("top:3"));
        Assert.Throws<InvalidDataException>(() => specs.Resolve("gen:depth(1,2)"));
        Assert.Throws<InvalidDataException>(() => specs.Resolve("gen:unknown(1)"));
        Assert.Throws<InvalidDataException>(() => specs.Resolve("gen:depth(999999,0,3)"));
    }
}
