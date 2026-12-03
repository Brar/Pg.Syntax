using System.Globalization;
using System.Text.RegularExpressions;

namespace Pg.Syntax.Oracle.Extraction;

/// <summary>
/// SQL from PostgreSQL's documentation (oracle.md 4.4 and 4.5): the <c>programlisting</c> blocks that look like
/// SQL, and the expression examples of the function tables. Whatever comes out is a valid oracle input, so this
/// reads the SGML with patterns, not with an SGML parser.
/// </summary>
public static partial class SgmlExtractor
{
    [GeneratedRegex(@"<programlisting[^>]*>(?<body>.*?)</programlisting>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ProgramListing();

    [GeneratedRegex(@"<userinput>(?<body>.*?)</userinput>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex UserInput();

    [GeneratedRegex(@"<lineannotation>.*?</lineannotation>|<co\b[^>]*>(</co>)?", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Removed();

    [GeneratedRegex(@"<!\[CDATA\[(?<cdata>.*?)\]\]>|<[^>]*>|&(?<entity>#?[A-Za-z0-9]+);", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Markup();

    /// <summary>A psql prompt at the start of a line: <c>name=&gt;</c>, <c>name=#</c>, <c>=&gt;</c>, <c>-&gt;</c>, <c>name(#</c> and so on.</summary>
    [GeneratedRegex(@"^(?:[A-Za-z_][A-Za-z0-9_]*)?[=\-(][>#] ?", RegexOptions.CultureInvariant)]
    private static partial Regex Prompt();

    [GeneratedRegex(@"<para(?<attributes>[^>]*)>(?<body>.*?)</para>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Para();

    [GeneratedRegex(@"<literal>(?<e>(?:(?!</literal>).)*)</literal>\s*<returnvalue>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Example();

    [GeneratedRegex(@"^\s*(?<word>\(|[A-Za-z_]+)", RegexOptions.CultureInvariant)]
    private static partial Regex FirstWord();

    /// <summary>
    /// The program listings whose first word can start a statement, each with its line in the file.
    /// </summary>
    /// <param name="statementStarts">The keywords that can start a statement, upper-case, and <c>(</c>.</param>
    public static IEnumerable<(string Text, int Line)> ProgramListings(string sgml, IReadOnlySet<string> statementStarts)
    {
        foreach (Match match in ProgramListing().Matches(sgml))
        {
            string body = match.Groups["body"].Value;
            string text;
            if (UserInput().Matches(body) is { Count: > 0 } inputs)
            {
                text = string.Join('\n', inputs.Select(static input => Decode(input.Groups["body"].Value)));
            }
            else
            {
                text = Decode(body);
                string[] lines = text.Split('\n');
                if (lines.Any(static line => Prompt().IsMatch(line)))
                {
                    // A psql session: the lines with a prompt are the input, the others its output.
                    text = string.Join('\n', lines.Where(static line => Prompt().IsMatch(line)).Select(static line => Prompt().Replace(line, "")));
                }
            }

            if (FirstWord().Match(text) is { Success: true } first && statementStarts.Contains(first.Groups["word"].Value.ToUpperInvariant()))
            {
                yield return (text, LineOf(sgml, match.Groups["body"].Index));
            }
        }
    }

    /// <summary>
    /// The examples of the function tables as <c>SELECT &lt;expression&gt;</c>: a <c>literal</c> directly before a
    /// <c>returnvalue</c>, in a paragraph that is no function signature.
    /// </summary>
    public static IEnumerable<(string Text, int Line)> FunctionExamples(string sgml)
    {
        foreach (Match para in Para().Matches(sgml))
        {
            if (para.Groups["attributes"].Value.Contains("func_signature", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match example in Example().Matches(para.Groups["body"].Value))
            {
                string expression = Decode(example.Groups["e"].Value).Trim();
                if (expression.Length == 0)
                {
                    continue;
                }

                string first = FirstWord().Match(expression) is { Success: true } word ? word.Groups["word"].Value.ToUpperInvariant() : "";
                yield return (
                    first is "SELECT" or "VALUES" or "WITH" or "TABLE" ? expression : "SELECT " + expression,
                    LineOf(sgml, para.Groups["body"].Index + example.Groups["e"].Index));
            }
        }
    }

    /// <summary>
    /// Removes annotations and tags, keeps the content of every other element, and decodes CDATA sections and the
    /// standard entities. An entity of the documentation itself (<c>&amp;mdash;</c>) stays as it is.
    /// </summary>
    public static string Decode(string markup) => Markup().Replace(Removed().Replace(markup, ""), static match =>
    {
        if (match.Groups["cdata"].Success)
        {
            return match.Groups["cdata"].Value;
        }

        if (!match.Groups["entity"].Success)
        {
            return "";      // a tag
        }

        string entity = match.Groups["entity"].Value;
        return entity switch
        {
            "lt" => "<",
            "gt" => ">",
            "amp" => "&",
            "quot" => "\"",
            "apos" => "'",
            _ when entity[0] == '#' && TryCodePoint(entity.AsSpan(1), out int codePoint) => char.ConvertFromUtf32(codePoint),
            _ => match.Value,
        };
    });

    private static bool TryCodePoint(ReadOnlySpan<char> number, out int codePoint)
    {
        bool parsed = number.Length > 1 && number[0] is 'x' or 'X'
            ? int.TryParse(number[1..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out codePoint)
            : int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out codePoint);
        return parsed && codePoint is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF);
    }

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;
}
