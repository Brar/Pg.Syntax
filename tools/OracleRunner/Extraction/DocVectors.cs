using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Extraction;

/// <summary>A test vector of a normative document, as far as it is an input for <c>raw_parser</c>.</summary>
/// <param name="Id">The document's id, for example <c>T-01-003</c> or <c>LV-057</c>; with <c>#n</c> if one entry names several inputs.</param>
/// <param name="Document">The file, relative to the repository.</param>
/// <param name="Line">The 1-based line of the entry.</param>
/// <param name="Text">The input, or null if the entry names none that can reach PostgreSQL.</param>
/// <param name="Expected">What the document expects, as written.</param>
/// <param name="Problem">Why there is no input, if there is none.</param>
public sealed record DocVector(
    string Id, string Document, int Line, string? Text, RawParseMode Mode, BackslashQuote BackslashQuote, string Expected, string? Problem)
{
    /// <summary>The generator spec that rebuilds a large input; the golden file then keeps the spec, not the text.</summary>
    public string? Spec { get; init; }
}

/// <summary>
/// Reads the test vectors out of the normative documents (plan, M0 step 6: every spec test and lexer vector is
/// recorded on the real oracle before the docs are used). Each document has its own notation.
/// </summary>
public static partial class DocVectors
{
    /// <summary>A grammar-spec test: <c>- **T-01-003** · reject · `CREATE ROLE r WITH TIME`</c>, the reason on the next line.</summary>
    [GeneratedRegex(@"^- \*\*(?<id>T-\d\d-\d\d\d)\*\* · (?<outcome>accept|reject) · `(?<input>[^`]*)`", RegexOptions.CultureInvariant)]
    private static partial Regex SpecTest();

    /// <summary>A design vector: <c>- **LV-003** · input `"1..10"`</c>, the expectation on the next line.</summary>
    [GeneratedRegex(@"^- \*\*(?<id>[A-Z]V-\d\d\d)\*\* · input `(?<input>.*?)`(?= ·|\s*$)", RegexOptions.CultureInvariant)]
    private static partial Regex DesignVector();

    /// <summary>The notation of lexer.md 10.1: <c>⟨LF⟩</c>, <c>⟨U+00A0⟩</c>, <c>⟨'&lt;'×64⟩</c>.</summary>
    [GeneratedRegex(@"⟨(?:(?<name>LF|CR|VT|FF|NUL|TAB)|U\+(?<hex>[0-9A-Fa-f]{4,6})|'(?<char>.)'×(?<count>\d+))⟩", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Notation();

    /// <summary>A term of a concatenation: a JSON string, or a count and a unit (<c>64 × 'a'</c>, <c>5000 × "NOT "</c>).</summary>
    [GeneratedRegex(@"\G\s*(?:(?<count>\d[\d ]*|10\^\d+) × )?(?:(?<string>""(?:[^""\\]|\\.)*"")|'(?<char>[^'])')", RegexOptions.CultureInvariant)]
    private static partial Regex Term();

    /// <summary>A term of an SQL expression: <c>'text'</c> or <c>repeat('(', 9994)</c>.</summary>
    [GeneratedRegex(@"\G\s*(?:repeat\('(?<unit>(?:[^']|'')*)', (?<count>\d+)\)|'(?<text>(?:[^']|'')*)')\s*(?:\|\||$)", RegexOptions.CultureInvariant)]
    private static partial Regex SqlTerm();

    public static List<DocVector> Read(string repoRoot)
    {
        var vectors = new List<DocVector>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(repoRoot, "docs", "grammar-spec"), "chunk-*.md").Order(StringComparer.Ordinal))
        {
            ReadFile(repoRoot, path, vectors);
        }

        foreach (string name in (string[])["lexer.md", "oracle.md", "syntax-tree.md"])
        {
            ReadFile(repoRoot, Path.Combine(repoRoot, "docs", "design", name), vectors);
        }

        return vectors;
    }

    private static void ReadFile(string repoRoot, string path, List<DocVector> vectors)
    {
        string document = Path.GetRelativePath(repoRoot, path).Replace('\\', '/');
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            string next = i + 1 < lines.Length ? lines[i + 1].Trim() : "";
            if (SpecTest().Match(lines[i]) is { Success: true } test)
            {
                // One test names its parse mode in front of the input.
                string input = test.Groups["input"].Value;
                RawParseMode mode = RawParseMode.Default;
                if (input.StartsWith("(MODE_", StringComparison.Ordinal))
                {
                    int close = input.IndexOf(") ", StringComparison.Ordinal);
                    mode = ModeOf(input[1..close]);
                    input = input[(close + 2)..];
                }

                vectors.Add(new DocVector(test.Groups["id"].Value, document, i + 1, input, mode, BackslashQuote.Profile, test.Groups["outcome"].Value + ": " + next, null));
            }
            else if (DesignVector().Match(lines[i]) is { Success: true } vector)
            {
                string expected = next.StartsWith("expected:", StringComparison.Ordinal) ? next["expected:".Length..].Trim().Trim('`') : next;
                AddDesignVector(vector.Groups["id"].Value, document, i + 1, vector.Groups["input"].Value, expected, vectors);
            }
        }
    }

    private static RawParseMode ModeOf(string name) => name.Replace("RAW_PARSE_", "", StringComparison.Ordinal).Replace("MODE_", "", StringComparison.Ordinal) switch
    {
        "TYPE_NAME" => RawParseMode.TypeName,
        "PLPGSQL_EXPR" => RawParseMode.PlpgsqlExpr,
        "PLPGSQL_ASSIGN1" => RawParseMode.PlpgsqlAssign1,
        "PLPGSQL_ASSIGN2" => RawParseMode.PlpgsqlAssign2,
        "PLPGSQL_ASSIGN3" => RawParseMode.PlpgsqlAssign3,
        _ => throw new InvalidDataException($"'{name}' is no parse mode."),
    };

    private static void AddDesignVector(string id, string document, int line, string code, string expected, List<DocVector> vectors)
    {
        void Add(string suffix, string? text, RawParseMode mode = RawParseMode.Default, BackslashQuote backslashQuote = BackslashQuote.Profile, string? problem = null, string? spec = null)
        {
            if (text is not null && !BatchFormat.IsRepresentable(text))
            {
                (text, problem) = (null, "contains U+0000 or a lone surrogate, which cannot reach PostgreSQL");
            }

            vectors.Add(new DocVector(id + suffix, document, line, text, mode, backslashQuote, expected, problem) { Spec = text is null ? null : spec });
        }

        string input;
        try
        {
            input = JsonSerializer.Deserialize<string>(code) ?? "";
        }
        catch (JsonException)
        {
            Add("", null, problem: "the input is no JSON string");
            return;
        }

        switch (id[..2])
        {
            case "LV":
                Add("", Expand(input));
                break;
            case "OV":
                RawParseMode mode = RawParseMode.Default;
                BackslashQuote backslashQuote = BackslashQuote.Profile;
                if (input.StartsWith("[mode ", StringComparison.Ordinal))
                {
                    int close = input.IndexOf("] ", StringComparison.Ordinal);
                    mode = ModeOf(input[6..close]);
                    input = input[(close + 2)..];
                }
                else if (input.StartsWith("[backslash_quote off] ", StringComparison.Ordinal))
                {
                    backslashQuote = BackslashQuote.Off;
                    input = input["[backslash_quote off] ".Length..];
                }

                if (SqlExpression(input) is { } terms)
                {
                    (string text, string? spec) = FromTerms(terms);
                    Add("", text, mode, backslashQuote, spec: spec);
                }
                else
                {
                    Add("", input, mode, backslashQuote);
                }

                break;
            default:
                // The tree design describes scenarios. Every string expression in a description is an input; a
                // description without one tests the API, not the grammar.
                List<(string Text, string? Spec, RawParseMode Mode)> inputs = Scenario(input);
                if (inputs.Count == 0)
                {
                    Add("", null, problem: "names no SQL text");
                }

                for (int i = 0; i < inputs.Count; i++)
                {
                    Add(inputs.Count == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $"#{i + 1}"), inputs[i].Text, inputs[i].Mode, spec: inputs[i].Spec);
                }

                break;
        }
    }

    /// <summary>Expands the special-character notation of lexer.md 10.1.</summary>
    public static string Expand(string text) => Notation().Replace(text, static match =>
    {
        if (match.Groups["name"].Success)
        {
            return match.Groups["name"].Value switch
            {
                "LF" => "\n",
                "CR" => "\r",
                "VT" => "\v",
                "FF" => "\f",
                "TAB" => "\t",
                _ => "\0",
            };
        }

        if (match.Groups["hex"].Success)
        {
            int codePoint = int.Parse(match.Groups["hex"].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return codePoint is >= 0xD800 and <= 0xDFFF ? ((char)codePoint).ToString() : char.ConvertFromUtf32(codePoint);
        }

        return new string(match.Groups["char"].Value[0], int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture));
    });

    /// <summary>The text of a concatenation, and its generator spec if the text is too large to store.</summary>
    private static (string Text, string? Spec) FromTerms(List<(int Count, string Unit)> terms)
    {
        var text = new StringBuilder();
        foreach ((int count, string unit) in terms)
        {
            text.Insert(text.Length, unit, count);
        }

        return (text.ToString(), text.Length > MaxStoredSize ? Recording.GeneratorSpecs.Concat(terms) : null);
    }

    /// <summary><c>'SELECT ' || repeat('(', 9994) || '1'</c> as its terms, or null if the text is no such expression.</summary>
    private static List<(int Count, string Unit)>? SqlExpression(string text)
    {
        if (!text.Contains("||", StringComparison.Ordinal))
        {
            return null;
        }

        var result = new List<(int, string)>();
        int position = 0;
        while (position < text.Length)
        {
            Match term = SqlTerm().Match(text, position);
            if (!term.Success)
            {
                return null;
            }

            if (term.Groups["unit"].Success)
            {
                result.Add((int.Parse(term.Groups["count"].Value, CultureInfo.InvariantCulture), term.Groups["unit"].Value.Replace("''", "'", StringComparison.Ordinal)));
            }
            else
            {
                result.Add((1, term.Groups["text"].Value.Replace("''", "'", StringComparison.Ordinal)));
            }

            position = term.Index + term.Length;
        }

        return result;
    }

    /// <summary>
    /// The inputs a scenario names: each concatenation of strings and repeated units (<c>"SELECT " + 9994 × '('
    /// + "1"</c>). A parenthesized group cannot be evaluated here and makes the entry a scenario without input.
    /// </summary>
    private static List<(string Text, string? Spec, RawParseMode Mode)> Scenario(string description)
    {
        var inputs = new List<(string, string?, RawParseMode)>();
        if (description.StartsWith("SqlScript:", StringComparison.Ordinal) || description.StartsWith("Parse(", StringComparison.Ordinal)
            || description.Contains("× (", StringComparison.Ordinal))
        {
            return inputs;      // a psql script, a parse of a part of a text, or a nested repetition
        }

        int position = 0;
        while (position < description.Length)
        {
            Match first = Term().Match(description, position);
            if (!first.Success)
            {
                position++;
                continue;
            }

            int start = first.Index;
            var terms = new List<(int Count, string Unit)>();
            Match term = first;
            long size = 0;
            while (true)
            {
                string unit = term.Groups["string"].Success ? JsonSerializer.Deserialize<string>(term.Groups["string"].Value)! : term.Groups["char"].Value;
                long count = 1;
                if (term.Groups["count"].Success)
                {
                    string number = term.Groups["count"].Value.Replace(" ", "", StringComparison.Ordinal);
                    count = number.StartsWith("10^", StringComparison.Ordinal)
                        ? (long)Math.Pow(10, int.Parse(number[3..], CultureInfo.InvariantCulture))
                        : long.Parse(number, CultureInfo.InvariantCulture);
                }

                size += count * unit.Length;
                if (size <= MaxScenarioSize)
                {
                    terms.Add(((int)count, unit));
                }

                position = term.Index + term.Length;
                if (position + 3 <= description.Length && string.CompareOrdinal(description, position, " + ", 0, 3) == 0 && Term().Match(description, position + 3) is { Success: true } following)
                {
                    term = following;
                }
                else
                {
                    break;
                }
            }

            if (size > MaxScenarioSize)
            {
                continue;       // megabytes of repetition test the library's limits, not the grammar
            }

            // ParseTypeName("…") and ParsePlpgsqlAssignment("…", n) name their mode.
            string before = description[..start];
            RawParseMode mode = before.EndsWith("ParseTypeName(", StringComparison.Ordinal) ? RawParseMode.TypeName
                : before.EndsWith("ParsePlpgsqlAssignment(", StringComparison.Ordinal) && position + 3 < description.Length && description[position] == ','
                    ? description[position + 2] switch
                    {
                        '2' => RawParseMode.PlpgsqlAssign2,
                        '3' => RawParseMode.PlpgsqlAssign3,
                        _ => RawParseMode.PlpgsqlAssign1,
                    }
                : RawParseMode.Default;
            (string text, string? spec) = FromTerms(terms);
            inputs.Add((text, spec, mode));
        }

        return inputs;
    }

    /// <summary>Scenario inputs above this size are left to the library's own stress tests.</summary>
    public const int MaxScenarioSize = 4 * 1024 * 1024;

    /// <summary>A larger input is recorded as a generator spec.</summary>
    public const int MaxStoredSize = 4096;
}
