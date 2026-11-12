using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>grammar validate</c> and <c>grammar tune</c>: the coverage sentences (oracle.md 6.3) on the real oracle, and
/// through them the grammar oracle itself (oracle.md 6.2).
/// </summary>
public static class CoverageCommands
{
    /// <summary>
    /// Runs the generated coverage sentences through the real oracle and its trace build, and checks the grammar
    /// oracle against both: same tokens, same reductions and stack heights, same errors.
    /// </summary>
    public static async Task<int> ValidateAsync(CommandContext context)
    {
        context.Arguments.End();
        Grammar grammar = GrammarData.Grammar;
        var client = new OracleClient(context.Host, context.RepoRoot);
        Run run = await RunAsync(grammar, new CoverageGenerator(grammar), client, full: true, context.CancellationToken);
        run.Print(grammar);

        string directory = Path.Combine(context.RepoRoot, "artifacts", "grammar");
        Directory.CreateDirectory(directory);
        File.WriteAllLines(
            Path.Combine(directory, "coverage.tsv"),
            run.Sentences.Select(sentence => string.Create(CultureInfo.InvariantCulture, $"{sentence.Rule}\t{sentence.Sentence.Mode}\t{sentence.Quality}\t{sentence.Attempt}\t{grammar.Rules[sentence.Rule]}\t{sentence.Text}")));

        bool ok = run.Mismatches.Count == 0 && run.Uncovered.Count == 0;
        Console.WriteLine(ok ? "OK: the grammar oracle agrees with PostgreSQL on every sentence, and every rule is covered." : "FAILED");
        return ok ? 0 : 1;
    }

    /// <summary>
    /// Finds, with the real oracle, the rules each coverage sentence must avoid so that no check fires before its
    /// rule is reduced, and writes them to Data/REL_19/coverage-bans.tsv.
    /// </summary>
    /// <remarks>
    /// A shortest sentence can violate a check that only the real parser runs. PostgreSQL's trace names the rule
    /// whose action raised. The sentence then avoids that rule if its nonterminal has another alternative, and
    /// otherwise the rules that built its parts.
    /// </remarks>
    public static async Task<int> TuneAsync(CommandContext context)
    {
        context.Arguments.End();
        Grammar grammar = GrammarData.Grammar;
        var client = new OracleClient(context.Host, context.RepoRoot);
        var simulator = new LalrSimulator(grammar);
        var realizer = new TokenRealizer(grammar);
        var groups = new Dictionary<int, List<HashSet<int>>>();     // per rule: the ban groups added so far
        var notAlone = new Dictionary<int, HashSet<int>>();         // per rule: raising rules whose own ban did not work
        var stuck = new HashSet<int>();

        Dictionary<int, int[]> Bans() => groups.Where(static pair => pair.Value.Count > 0)
            .ToDictionary(static pair => pair.Key, static pair => pair.Value.SelectMany(static group => group).Distinct().Order().ToArray());

        for (int round = 1; round <= 30; round++)
        {
            var generator = new CoverageGenerator(grammar, Bans());
            Run run = await RunAsync(grammar, generator, client, full: false, context.CancellationToken);
            int changes = 0;

            // A ban that left its rule without any sentence goes too far: take the group back.
            foreach (int rule in run.Uncovered)
            {
                if (groups.TryGetValue(rule, out List<HashSet<int>>? list) && list.Count > 0)
                {
                    HashSet<int> last = list[^1];
                    list.RemoveAt(list.Count - 1);
                    if (last.Count == 1)
                    {
                        Add(notAlone, rule, last.Single());
                    }
                    else
                    {
                        stuck.Add(rule);
                    }

                    changes++;
                }
            }

            for (int i = 0; i < run.Sentences.Count; i++)
            {
                CoverageSentence sentence = run.Sentences[i];
                if (run.Reduced[i] || stuck.Contains(sentence.Rule) || run.Traces[i].Trace is not string trace)
                {
                    continue;
                }

                string[] theirs = trace.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                if (!int.TryParse(theirs[^1].Split(' ')[4], NumberStyles.None, CultureInfo.InvariantCulture, out int raising))
                {
                    stuck.Add(sentence.Rule);       // a syntax error, not a check: bans cannot help
                    continue;
                }

                // The parts of the raising rule: what the simulator reduced inside its span.
                var ours = new StringBuilder();
                simulator.Parse([.. sentence.Sentence.Tokens], realizer.ModeToken(sentence.Sentence.Mode), ours);
                string[] lines = ours.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                var parts = new HashSet<int>();
                string[] reduction = lines[theirs.Length - 1].Split(' ');
                if (reduction[0] == "R" && reduction[2] != "-")
                {
                    int first = int.Parse(reduction[2], CultureInfo.InvariantCulture);
                    int last = int.Parse(reduction[3], CultureInfo.InvariantCulture);
                    foreach (string line in lines.Take(theirs.Length - 1))
                    {
                        string[] fields = line.Split(' ');
                        if (fields[0] == "R" && fields[2] != "-" && int.Parse(fields[2], CultureInfo.InvariantCulture) >= first && int.Parse(fields[3], CultureInfo.InvariantCulture) <= last)
                        {
                            int part = int.Parse(fields[1], CultureInfo.InvariantCulture);
                            if (part != sentence.Rule && grammar.RulesOf(grammar.Rules[part].Lhs).Count > 1)
                            {
                                parts.Add(part);
                            }
                        }
                    }
                }

                List<HashSet<int>> list = groups.TryGetValue(sentence.Rule, out List<HashSet<int>>? existing) ? existing : groups[sentence.Rule] = [];
                bool alone = grammar.RulesOf(grammar.Rules[raising].Lhs).Count > 1 && !(notAlone.TryGetValue(sentence.Rule, out HashSet<int>? tried) && tried.Contains(raising));
                HashSet<int> group = alone ? [raising] : parts;
                group.ExceptWith(list.SelectMany(static g => g));
                if (group.Count == 0)
                {
                    stuck.Add(sentence.Rule);
                    continue;
                }

                list.Add(group);
                changes++;
            }

            int failing = run.Reduced.Count(static reduced => !reduced);
            Console.WriteLine($"round {round}: {run.Sentences.Count} sentences, {failing} not reduced by PostgreSQL, {run.Uncovered.Count} rules without a sentence, {changes} ban changes");
            if (changes == 0)
            {
                break;
            }
        }

        Dictionary<int, int[]> bans = Bans();
        string path = Path.Combine(context.RepoRoot, "tests", "Pg.Syntax.GrammarTools", "Data", "REL_19", "coverage-bans.tsv");
        File.WriteAllText(path, CoverageGenerator.FormatBans(grammar, bans));
        Console.WriteLine($"wrote {Path.GetRelativePath(context.RepoRoot, path)}: bans for {bans.Count} rules");
        foreach (int rule in stuck.Order())
        {
            Console.WriteLine($"  could not be helped: rule {rule} (gram.y:{grammar.Rules[rule].Line}): {grammar.Rules[rule]}");
        }

        Console.WriteLine("Run `grammar validate` (it rebuilds with the new file) to check the result.");
        return 0;

        static void Add(Dictionary<int, HashSet<int>> map, int key, int value)
        {
            if (!map.TryGetValue(key, out HashSet<int>? set))
            {
                map[key] = set = [];
            }

            set.Add(value);
        }
    }

    /// <summary>Generates the sentences and runs them on the oracle; with <paramref name="full"/> also compares everything.</summary>
    private static async Task<Run> RunAsync(Grammar grammar, CoverageGenerator generator, OracleClient client, bool full, CancellationToken cancellationToken)
    {
        (List<CoverageSentence> sentences, List<int> uncovered) = generator.Generate();
        OracleInput[] inputs = [.. sentences.Select(static sentence => new OracleInput(sentence.Text, (RawParseMode)sentence.Sentence.Mode))];
        IReadOnlyList<TraceRow> traced = await client.TraceAsync(inputs, cancellationToken: cancellationToken);
        var run = new Run(sentences, uncovered, traced, new bool[sentences.Count], [], new GrammarValidation(grammar));
        IReadOnlyList<LexRow>? lexed = full ? await client.LexAsync(inputs, cancellationToken: cancellationToken) : null;
        IReadOnlyList<ParseRow>? parsed = full ? await client.ParseAsync(inputs, cancellationToken: cancellationToken) : null;
        for (int i = 0; i < inputs.Length; i++)
        {
            if (lexed is not null && parsed is not null)
            {
                run.Mismatches.AddRange(run.Validation.Check(i, inputs[i], lexed[i], parsed[i], traced[i], sentences[i].Sentence.Tokens).Select(mismatch => (mismatch, inputs[i].Text)));
            }

            // The point of a coverage sentence: PostgreSQL really reduces the rule, or raises inside its action.
            string trace = "\n" + traced[i].Trace;
            int rule = sentences[i].Rule;
            run.Reduced[i] = trace.Contains(string.Create(CultureInfo.InvariantCulture, $"\nR {rule} "), StringComparison.Ordinal)
                || trace.EndsWith(string.Create(CultureInfo.InvariantCulture, $" {rule}\n"), StringComparison.Ordinal);
            if (sentences[i].Quality == CoverageQuality.Unreachable)
            {
                if (run.Reduced[i])
                {
                    run.Mismatches.Add((new GrammarMismatch(i, "unreachable-but-reduced", $"PostgreSQL reduced rule {rule}, which coverage-manual.tsv calls unreachable"), inputs[i].Text));
                }

                run.Reduced[i] = true;      // as expected: nothing to tune
            }
            else if (!run.Reduced[i])
            {
                run.Mismatches.Add((new GrammarMismatch(i, "rule-not-reduced", $"PostgreSQL did not reduce rule {rule}: {traced[i].Message}"), inputs[i].Text));
            }

            // A sentence the grammar accepts with certainty must be accepted by PostgreSQL.
            if (sentences[i].Quality == CoverageQuality.Certain && traced[i].Ok != true)
            {
                run.Mismatches.Add((new GrammarMismatch(i, "certain-but-rejected", $"{traced[i].SqlState} at {traced[i].CursorPos}: {traced[i].Message}"), inputs[i].Text));
            }
        }

        return run;
    }

    private sealed record Run(
        List<CoverageSentence> Sentences, List<int> Uncovered, IReadOnlyList<TraceRow> Traces, bool[] Reduced,
        List<(GrammarMismatch Mismatch, string Text)> Mismatches, GrammarValidation Validation)
    {
        public void Print(Grammar grammar)
        {
            Console.WriteLine($"coverage sentences: {Sentences.Count} of {grammar.Tables.RuleCount - 1} rules");
            foreach (IGrouping<CoverageQuality, CoverageSentence> group in Sentences.GroupBy(static sentence => sentence.Quality).OrderBy(static group => group.Key))
            {
                Console.WriteLine($"  {group.Key}: {group.Count()}");
            }

            Console.WriteLine($"  found only in a later context: {Sentences.Count(static sentence => sentence.Attempt > 1)}");
            foreach (int rule in Uncovered)
            {
                Console.WriteLine($"  no sentence for rule {rule} (gram.y:{grammar.Rules[rule].Line}): {grammar.Rules[rule]}");
            }

            Console.WriteLine(
                $"real oracle: {Validation.Compared} compared; {Validation.Accepted} accepted, {Validation.ActionErrors} stopped by a check, " +
                $"{Validation.ParserErrors} syntax errors, {Validation.LexerErrors} lexer errors; {Validation.ReducedRules.Count} distinct rules reduced");
            foreach (IGrouping<string, (GrammarMismatch Mismatch, string Text)> group in Mismatches.GroupBy(static item => item.Mismatch.Kind))
            {
                Console.WriteLine($"MISMATCH {group.Key}: {group.Count()}");
                foreach ((GrammarMismatch mismatch, string text) in group.Take(12))
                {
                    Console.WriteLine($"  [{Sentences[mismatch.Index].Rule}] {(text.Length <= 160 ? text : text[..157] + "...")}\n      {mismatch.Detail}");
                }
            }
        }
    }
}
