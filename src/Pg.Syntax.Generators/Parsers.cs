using System.Globalization;
using System.Text.RegularExpressions;

namespace Pg.Syntax.Generators;

/// <summary>
/// Reads a kind manifest (<c>{KindEnum}s.manifest</c>) or a shipped-kinds file (<c>{KindEnum}s.Shipped.txt</c>).
/// </summary>
/// <remarks>
/// <para>
/// One kind per line: <c>&lt;number&gt; &lt;Name&gt; [description]</c>. Blank lines and lines starting with
/// <c>#</c> are ignored. The manifest is append-only: a number is permanent, because enum constants are compiled
/// into the assemblies that use them (syntax-tree.md §2.3).
/// </para>
/// <para>
/// Ranges: <c>None</c> is 0; names ending in Token or Trivia are 1–999; names ending in Keyword are 1000–2999;
/// every other name is a node kind, 3000 and above.
/// </para>
/// </remarks>
internal static class KindFileParser
{
    private static readonly char[] s_blanks = [' ', '\t'];

    public static KindFile Parse(string path, string text)
    {
        var entries = new List<KindEntry>();
        var diagnostics = new List<DiagnosticInfo>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var values = new Dictionary<int, string>();
        string[] lines = text.Split('\n');
        for (int lineNumber = 0; lineNumber < lines.Length; lineNumber++)
        {
            string line = lines[lineNumber].Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split(s_blanks, 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                || value > ushort.MaxValue
                || !IsIdentifier(parts[1]))
            {
                Report($"expected '<number> <Name> [description]', found '{line}'");
                continue;
            }

            string name = parts[1];
            if (!names.Add(name))
            {
                Report($"the kind '{name}' appears twice");
                continue;
            }

            if (values.TryGetValue(value, out string? other))
            {
                Report($"the number {value.ToString(CultureInfo.InvariantCulture)} is used by '{other}' and by '{name}'");
                continue;
            }

            if (ExpectedRange(name) is var (low, high) && (value < low || value > high))
            {
                Report($"'{name}' must have a number from {low.ToString(CultureInfo.InvariantCulture)} to {high.ToString(CultureInfo.InvariantCulture)}");
                continue;
            }

            values.Add(value, name);
            entries.Add(new KindEntry(name, value, parts.Length == 3 ? parts[2].Trim() : ""));

            void Report(string problem) => diagnostics.Add(new DiagnosticInfo(
                Diagnostics.ManifestInvalid,
                LocationInfo.File(path, lineNumber),
                $"{FileName(path)}, line {(lineNumber + 1).ToString(CultureInfo.InvariantCulture)}: {problem}"));
        }

        entries.Sort(static (left, right) => left.Value.CompareTo(right.Value));
        return new KindFile(path, FileName(path), new EquatableArray<KindEntry>([.. entries]), new EquatableArray<DiagnosticInfo>([.. diagnostics]));
    }

    public static string FileName(string path) => path.Substring(path.LastIndexOfAny(['/', '\\']) + 1);

    private static (int Low, int High) ExpectedRange(string name) => name switch
    {
        "None" => (0, 0),
        _ when name.EndsWith("Keyword", StringComparison.Ordinal) => (1000, 2999),
        _ when name.EndsWith("Token", StringComparison.Ordinal) || name.EndsWith("Trivia", StringComparison.Ordinal) => (1, 999),
        _ => (3000, ushort.MaxValue),
    };

    private static bool IsIdentifier(string text)
    {
        foreach (char c in text)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
            {
                return false;
            }
        }

        return text.Length > 0 && !(text[0] is >= '0' and <= '9');
    }
}

/// <summary>Reads PostgreSQL's <c>kwlist.h</c>: one <c>PG_KEYWORD("text", TOKEN, CATEGORY, LABEL)</c> per keyword.</summary>
internal static class KeywordListParser
{
    private static readonly Regex s_keyword = new(
        """^PG_KEYWORD\("(?<text>[a-z0-9_]+)",\s*\w+,\s*(?<category>\w+),\s*(?<label>\w+)\)""",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static EquatableArray<KeywordModel> Parse(string text)
    {
        var keywords = new List<KeywordModel>();
        foreach (Match match in s_keyword.Matches(text))
        {
            string category = match.Groups["category"].Value switch
            {
                "UNRESERVED_KEYWORD" => "Unreserved",
                "COL_NAME_KEYWORD" => "ColumnName",
                "TYPE_FUNC_NAME_KEYWORD" => "TypeFunctionName",
                "RESERVED_KEYWORD" => "Reserved",
                var unknown => unknown,
            };
            keywords.Add(new KeywordModel(match.Groups["text"].Value, category, match.Groups["label"].Value == "BARE_LABEL"));
        }

        return new EquatableArray<KeywordModel>([.. keywords]);
    }
}
