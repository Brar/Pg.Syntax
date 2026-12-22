using System.Globalization;
using System.Text;
using Pg.Syntax.Lexing;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Parsing;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// The M2 spike (plan: M2, "Spike first"): on every record of the corpus that the spike's rules cover, the parser's
/// outcome and first error are PostgreSQL's, and its count of bison's stack is bison's (<see cref="SpikeGate"/>).
/// </summary>
public class ParserSpikeTests
{
    private static readonly GeneratorSpecs s_specs = new();

    // The tests of a class run one after the other, so one gate serves them all.
    private static readonly Lazy<SpikeGate> s_gate = new(static () => new SpikeGate());

    public static TheoryData<string> AllFiles() => PgoCorpus.FilesBelow("");

    private static ParseOutcome Parse(string text) => Parser.Parse(LexedText.Lex(text));

    private static string Describe(string text)
    {
        ParseOutcome outcome = Parse(text);
        return outcome.Unsupported is string what ? "unsupported: " + what
            : outcome.FirstError is RenderedDiagnostic error ? string.Create(CultureInfo.InvariantCulture, $"{error.SqlState} at {error.CursorPosition}: {error.Message}")
            : "accepted";
    }

    [Theory]
    [InlineData("", "accepted")]
    [InlineData(";;", "accepted")]
    [InlineData("SELECT", "accepted")]
    [InlineData("SELECT 1", "accepted")]
    [InlineData("SELECT 1, 2 AS b, c d", "accepted")]
    [InlineData("SELECT 1 = 2 = 3", "42601 at 14: syntax error at or near \"=\"")]
    [InlineData("SELECT 1 IS NULL IS NULL", "accepted")]
    [InlineData("SELECT 1 IN (1) IN (true)", "accepted")]
    [InlineData("SELECT 2 between", "accepted")]
    [InlineData("SELECT 1 = 2 between", "42601 at 21: syntax error at end of input")]
    [InlineData("SELECT 1 NOT NULL", "42601 at 14: syntax error at or near \"NULL\"")]
    [InlineData("SELECT ((SELECT 1))", "accepted")]
    [InlineData("SELECT ((SELECT 1) UNION SELECT 2)", "accepted")]
    [InlineData("SELECT (1,2) OVERLAPS (3)", "42601 at 25: syntax error at or near \")\"")]
    [InlineData("SELECT (1,2,3) OVERLAPS (3,4)", "42601 at 8: wrong number of parameters on left side of OVERLAPS expression")]
    [InlineData("SELECT UNIQUE (SELECT 1) +", "0A000 at 8: UNIQUE predicate is not yet implemented")]
    [InlineData("SELECT $1.*.x", "42601 at 14: improper use of \"*\" at end of input")]
    [InlineData("SELECT 1 2", "42601 at 10: syntax error at or near \"2\"")]
    [InlineData("SELECT 'abc", "42601 at 8: unterminated quoted string at or near \"'abc\"")]
    public void The_parser_says_what_PostgreSQL_says(string text, string expected) => Assert.Equal(expected, Describe(text));

    [Fact]
    public void Deep_nesting_is_parsed_on_a_large_stack_up_to_bisons_limit()
    {
        // syntax-tree.md §3.7: SELECT, then N parentheses around 1. 9,993 are accepted; with 9,994 the empty
        // opt_indirection after the first ')' is bison's 10,000th stack entry.
        Assert.Equal("accepted", Describe("SELECT " + new string('(', 9993) + "1" + new string(')', 9993)));
        Assert.Equal(
            "42601 at 10003: memory exhausted at or near \")\"",
            Describe("SELECT " + new string('(', 9994) + "1" + new string(')', 9994)));
    }

    [Theory]
    [MemberData(nameof(AllFiles))]
    public void On_the_spikes_gate_the_parser_is_PostgreSQL(string path)
    {
        SpikeGate gate = s_gate.Value;
        PgoFile file = PgoCorpus.Load(path);
        var problems = new List<string>();
        int inGate = 0;
        foreach (PgoRecord record in file.Records)
        {
            string text;
            lock (s_specs)
            {
                text = record.Text ?? s_specs.Resolve(record.Origin).Text;
            }

            SpikeVerdict verdict = gate.Check(record, text, out string detail);
            if (verdict == SpikeVerdict.OutOfGate)
            {
                continue;
            }

            inGate++;
            if (verdict != SpikeVerdict.Pass)
            {
                string excerpt = text.Length <= 300 ? text : text[..300] + "…";
                problems.Add($"{verdict} {record.Id}: {excerpt.ReplaceLineEndings("\\n")}\n    {detail}");
            }
        }

        Report(path, inGate, problems);
        Assert.True(
            problems.Count == 0,
            $"{problems.Count} of the {inGate} records of {path} in the spike's gate differ from PostgreSQL.\n" + string.Join("\n", problems.Take(8)));
    }

    /// <summary>
    /// The plan's exit of the spike is "100% on those nonterminals' LR-state probes". This reports how many probes
    /// of the LR-state suite aim at a state of the spike, and how many of those the gate covers: a probe is outside
    /// the gate when the sentence that leads to its state uses rules the spike does not have.
    /// </summary>
    [Fact]
    public void The_probes_of_the_spikes_states_are_counted()
    {
        SpikeGate gate = s_gate.Value;
        PgoFile file = PgoCorpus.Load("generated/lrstates.pgo");
        int aimed = 0;
        int covered = 0;
        var statesAimed = new HashSet<int>();
        var statesCovered = new HashSet<int>();
        var outside = new List<string>();
        foreach (PgoRecord record in file.Records)
        {
            // The origin of a probe is "state <number> <token> (<kind>)".
            string[] words = record.Origin.Split(' ');
            if (words is not ["state", string number, ..] || !gate.IsSpikeState(int.Parse(number, CultureInfo.InvariantCulture)))
            {
                continue;
            }

            int state = int.Parse(number, CultureInfo.InvariantCulture);
            aimed++;
            statesAimed.Add(state);
            SpikeVerdict verdict = gate.Check(record, record.Text!, out _);
            if (verdict == SpikeVerdict.OutOfGate)
            {
                outside.Add($"{record.Origin}: {record.Text}    [{gate.Why}]");
            }
            else
            {
                Assert.Equal(SpikeVerdict.Pass, verdict);
                covered++;
                statesCovered.Add(state);
            }
        }

        (int all, int spike) = gate.StateCounts;
        string directory = RepositoryRoot.Combine("artifacts", "parser-spike");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "_states.txt"),
            string.Create(CultureInfo.InvariantCulture, $"{gate.RuleCount} rules listed; {spike} of {all} states belong to the spike\n")
            + string.Create(CultureInfo.InvariantCulture, $"{aimed} probes aim at {statesAimed.Count} of these states; the gate covers {covered} probes and {statesCovered.Count} states\n")
            + string.Join('\n', outside.Order(StringComparer.Ordinal)) + "\n",
            new UTF8Encoding(false));
        Assert.True(covered > 0);
    }

    /// <summary>
    /// Which errors of gram.y's actions the gate holds: per message (without the part taken from the text), the
    /// records of the corpus that end in it and how many of them are in the gate. Written to
    /// artifacts/parser-spike/_checks.txt.
    /// </summary>
    [Fact]
    public void The_action_errors_in_the_gate_are_counted()
    {
        SpikeGate gate = s_gate.Value;
        var counts = new SortedDictionary<string, (int All, int InGate)>(StringComparer.Ordinal);
        foreach (string path in PgoCorpus.Files)
        {
            foreach (PgoRecord record in PgoCorpus.Load(path).Records)
            {
                if (record.SourceRule == 0 || record.Message is not PgoText message || record.Text is null)
                {
                    continue;
                }

                string key = PgoText.Template(message.Value);
                int quote = key.IndexOf(" at or near", StringComparison.Ordinal);
                key = quote < 0 ? key : key[..quote];
                SpikeVerdict verdict = gate.Check(record, record.Text, out _);
                (int all, int inGate) = counts.GetValueOrDefault(key);
                counts[key] = (all + 1, inGate + (verdict == SpikeVerdict.OutOfGate ? 0 : 1));
                Assert.True(verdict is SpikeVerdict.OutOfGate or SpikeVerdict.Pass, $"{record.Id}: {record.Text}");
            }
        }

        string directory = RepositoryRoot.Combine("artifacts", "parser-spike");
        Directory.CreateDirectory(directory);
        File.WriteAllLines(
            Path.Combine(directory, "_checks.txt"),
            counts.Select(static pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Value.InGate,6} of {pair.Value.All,6}  {pair.Key}")));
        Assert.Contains(counts, static pair => pair.Value.InGate > 0);
    }

    /// <summary>
    /// The plan's exit rule for M2 is "100% on the M2 gate set": the records whose earliest milestone is M2 by the
    /// milestone map (Oracle/gates.tsv). This counts how many of them the spike's gate holds, and lists the others
    /// with the rule that keeps each out, in artifacts/parser-spike/_m2.txt.
    /// </summary>
    [Fact]
    public void The_M2_gate_set_is_counted()
    {
        SpikeGate gate = s_gate.Value;
        var milestones = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(Path.Combine(PgoCorpus.Root, "gates.tsv")))
        {
            if (line.Length > 0 && line[0] != '#' && line.Split('\t') is [string path, string digits])
            {
                milestones.Add(path, digits);
            }
        }

        int all = 0;
        int held = 0;
        var outside = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string path in PgoCorpus.Files)
        {
            PgoFile file = PgoCorpus.Load(path);
            string digits = milestones[path];
            Assert.Equal(file.Records.Count, digits.Length);
            for (int i = 0; i < digits.Length; i++)
            {
                if (digits[i] != '2')
                {
                    continue;
                }

                PgoRecord record = file.Records[i];
                string text;
                lock (s_specs)
                {
                    text = record.Text ?? s_specs.Resolve(record.Origin).Text;
                }

                all++;
                SpikeVerdict verdict = gate.Check(record, text, out _);
                if (verdict == SpikeVerdict.OutOfGate)
                {
                    string why = System.Text.RegularExpressions.Regex.Replace(gate.Why, @" \(state \d+\)", "");
                    if (!outside.TryGetValue(why, out List<string>? examples))
                    {
                        outside.Add(why, examples = []);
                    }

                    examples.Add(text.Length <= 120 ? text : text[..120] + "…");
                }
                else
                {
                    Assert.Equal(SpikeVerdict.Pass, verdict);
                    held++;
                }
            }
        }

        var report = new StringBuilder();
        report.Append(CultureInfo.InvariantCulture, $"{all} records are in the M2 gate set; the spike's gate holds {held} of them, and they pass\n");
        foreach ((string why, List<string> examples) in outside.OrderByDescending(static pair => pair.Value.Count))
        {
            report.Append(CultureInfo.InvariantCulture, $"{examples.Count,6}  {why}\n");
            foreach (string example in examples.Take(3))
            {
                report.Append("            ").Append(example.ReplaceLineEndings(" ")).Append('\n');
            }
        }

        string directory = RepositoryRoot.Combine("artifacts", "parser-spike");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "_m2.txt"), report.ToString(), new UTF8Encoding(false));
        Assert.True(held > 0);
    }

    /// <summary>Writes what a file's run found to artifacts/parser-spike, for reading while the spike grows.</summary>
    private static void Report(string path, int inGate, List<string> problems)
    {
        string directory = RepositoryRoot.Combine("artifacts", "parser-spike");
        Directory.CreateDirectory(directory);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{path}\t{inGate} in the gate\t{problems.Count} differ\n");
        foreach (string problem in problems)
        {
            text.Append(problem).Append('\n');
        }

        File.WriteAllText(Path.Combine(directory, path.Replace('/', '_') + ".txt"), text.ToString(), new UTF8Encoding(false));
    }
}
