using System.Text;
using Pg.Syntax.Parsing;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>What the lines of a string tell about the place where it should have ended (syntax-tree.md §4.9).</summary>
public class LiteralLinesTests
{
    /// <summary>
    /// The lines of a string with their marks: <c>s</c> begins like a statement, <c>e</c> behind an empty line, <c>;</c>
    /// behind a semicolon, <c>i</c> indented.
    /// </summary>
    [Theory]
    [InlineData("'a\nSELECT 1", "a|s:SELECT 1")]
    [InlineData("'a\nselect 1", "a|s:select 1")]
    [InlineData("'a\n  select 1", "a|si:  select 1")]
    [InlineData("'a\nSelect the open ones", "a|Select the open ones")]
    [InlineData("'a\nselected\nupdate_time\ninsert1", "a|selected|update_time|insert1")]
    [InlineData("'a\nwith b c\n\nwith a bit\nWITH a b\nwith (1", "a|with b c|e:with a bit|WITH a b|with (1")]
    [InlineData("'a\nwith b\nWITH b as\nwith b (\nwith recursive b\nwith \"b c\"\nWITH", "a|s:with b|s:WITH b as|s:with b (|s:with recursive b|s:with \"b c\"|s:WITH")]
    [InlineData("'a\nwith b assumed", "a|with b assumed")]
    [InlineData("'a\nset b\nSET c\n SET d", "a|set b|s:SET c|i: SET d")]
    [InlineData("'a;\nset b\nset c", "a;|s;:set b|set c")]
    [InlineData("'a\n\nset b\n\nSet c", "a|se:set b|e:Set c")]
    [InlineData("'a\n\nVALUES (1)\n\ntable b\n\ncomment on", "a|se:VALUES (1)|se:table b|se:comment on")]
    [InlineData("'\n\nBEGIN\n\nEND", "s:BEGIN|se:END")]
    [InlineData("'\n \t\nBEGIN", "s:BEGIN")]
    [InlineData("'BEGIN\nEND", "s:BEGIN|s:END")]
    [InlineData("'a\n\n-- c\nset b", "a|se:set b")]
    [InlineData("'a\n-- c\nset b", "a|-- c|set b")]
    [InlineData("'a\n\n/* c */\n/* d\nSELECT\n*/\nset b", "a|se:set b")]
    [InlineData("'a\r\n\r\nset b\r\nc", "a|se:set b|c")]
    [InlineData("'a\r\rset b\rc", "a|se:set b|c")]
    [InlineData("'a\u2028SELECT 1\fSELECT 2", "a\u2028SELECT 1\fSELECT 2")]
    [InlineData("E'a\nSELECT", "a|s:SELECT")]
    [InlineData("U&'a\nSELECT", "a|s:SELECT")]
    [InlineData("'", "")]
    [InlineData("'\n\n", "")]
    public void Lines_are_known_by_their_first_word(string literal, string expected)
    {
        var actual = new StringBuilder();
        var lines = new LiteralLines(literal);
        while (lines.MoveNext())
        {
            string marks = (lines.BeginsStatement ? "s" : "") + (lines.IsBehindEmptyLine ? "e" : "") + (lines.IsBehindSemicolon ? ";" : "") + (lines.IsIndented ? "i" : "");
            actual.Append(actual.Length == 0 ? "" : "|").Append(marks).Append(marks.Length == 0 ? "" : ":").Append(lines.Line);

            // The place is that of the line, and that of the literal for the first one.
            Assert.True(lines.Start == 0 || literal.AsSpan(lines.Start).StartsWith(lines.Line));
        }

        Assert.Equal(expected, actual.ToString());
    }

    /// <summary>Lines that are only tried as statements, because prose has such lines too.</summary>
    [Theory]
    [InlineData("'a\nset b\n set c\nSet d\nSET e\nselect f\nsettle g\nset", "set b|set")]
    [InlineData("'a\ntable b\nvalues (1)\ncomment on c\ncall us\nno\n", "table b|values (1)|comment on c|call us")]
    public void Some_lines_may_begin_a_statement(string literal, string expected)
    {
        List<string> actual = [];
        var lines = new LiteralLines(literal);
        while (lines.MoveNext())
        {
            if (lines.Start > 0 && lines.MayBeginStatement)
            {
                actual.Add(lines.Line.ToString());
            }
        }

        Assert.Equal(expected, string.Join('|', actual));
    }

    [Theory]
    [InlineData("'\nDECLARE\n  a;\n\nBEGIN\n\n  SELECT 1;\nEND;\n\nSELECT 2;\nselect 3;", "DECLARE|SELECT 2;|select 3;")]
    [InlineData("'BEGIN\nDELETE FROM a;\nend;\nbegin;", "DELETE FROM a;")]
    public void Some_lines_can_follow_a_body(string literal, string expected)
    {
        List<string> actual = [];
        var lines = new LiteralLines(literal);
        while (lines.MoveNext())
        {
            if (lines.Start > 0 && lines.CanFollowBody)
            {
                actual.Add(lines.Line.ToString());
            }
        }

        Assert.Equal(expected, string.Join('|', actual));
    }

    [Theory]
    [InlineData("'BEGIN\n  a", true)]
    [InlineData("'\n\n  begin\n  a", true)]
    [InlineData("'DELETE FROM a", true)]
    [InlineData("'VACUUM a", true)]
    [InlineData("'vacuum a", false)]
    [InlineData("'a\nBEGIN", false)]
    [InlineData("'{\n  \"a\": 1", false)]
    [InlineData("'", false)]
    public void A_body_begins_like_a_statement(string literal, bool expected) => Assert.Equal(expected, LiteralLines.IsBody(literal));
}
