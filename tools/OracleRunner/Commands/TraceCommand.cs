using System.Globalization;
using System.IO.Compression;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>trace</c>: runs the committed corpus through the trace build once and derives from bison's own traces
/// <list type="bullet">
/// <item>the trace data of the structural gates (oracle.md 1.6, 6.9): per accepted input of the natural corpus and
/// per coverage sentence, the reductions of the structural rules with their token spans, and the stack height at
/// every shift;</item>
/// <item>the milestone gate set of every record (plan: Milestones, exit rule; oracle.md 7.2);</item>
/// <item>which rules the corpus reduces, for the coverage figures of the report (oracle.md 7.1).</item>
/// </list>
/// On the way it compares every trace with the grammar oracle's, so the grammar oracle is validated on the whole
/// corpus, not only on the generated suites.
/// </summary>
public static class TraceCommand
{
    public const string GatesFileName = "gates.tsv";
    public const string CoverageFileName = "corpus-rules.tsv";
    private const int ChunkSize = 40_000;

    /// <summary>Spec inputs up to this size are lexed in full, so that the grammar oracle can replay them.</summary>
    private const int MaxSimulatedSize = 8 * 1024 * 1024;

    public static async Task<int> RunAsync(CommandContext context)
    {
        context.Arguments.End();
        Grammar grammar = GrammarData.Grammar;
        var inProgress = new RulesInProgress(grammar, GrammarData.Automaton);
        var map = new MilestoneMap(grammar, File.ReadAllText(SeedsPath(context.RepoRoot)));
        if (map.Problems.Count > 0)
        {
            throw new InvalidDataException("The milestone seeds are incomplete:\n  " + string.Join("\n  ", map.Problems));
        }

        RecordingSession session = await RecordingSession.OpenAsync(context);
        if (session.Store.StaleFiles.Count > 0)
        {
            throw new InvalidDataException("The golden files were recorded by another build; run `OracleRunner record` first.");
        }

        IReadOnlySet<int> structural = StructuralRules.Compute(grammar);
        var files = new List<(string Path, PgoFile File, char[] Gates)>();
        var work = new List<(int File, int Record)>();
        foreach (string path in session.Store.List())
        {
            PgoFile file = session.Store.Read(path);
            files.Add((path, file, new char[file.Records.Count]));
            work.AddRange(Enumerable.Range(0, file.Records.Count).Select(record => (files.Count - 1, record)));
        }

        var validations = new SortedDictionary<string, GrammarValidation>(StringComparer.Ordinal);
        var mismatches = new List<(string Path, PgoRecord Record, GrammarMismatch Mismatch)>();
        var traces = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);     // group -> id -> lines
        var simulator = new LalrSimulator(grammar);
        int[] modeTokens = [-1, .. ((string[])["MODE_TYPE_NAME", "MODE_PLPGSQL_EXPR", "MODE_PLPGSQL_ASSIGN1", "MODE_PLPGSQL_ASSIGN2", "MODE_PLPGSQL_ASSIGN3"]).Select(name => grammar.Symbol(name).Number)];

        // The records with a stored text: bison's own trace of each.
        (int File, int Record)[] stored = [.. work.Where(item => files[item.File].File.Records[item.Record].Text is not null)];
        for (int first = 0; first < stored.Length; first += ChunkSize)
        {
            (int File, int Record)[] chunk = stored[first..Math.Min(first + ChunkSize, stored.Length)];
            OracleInput[] inputs = [.. chunk.Select(item => Input(files[item.File].File.Records[item.Record], null))];
            IReadOnlyList<LexRow> lexed = await session.Client.LexAsync(inputs, cancellationToken: context.CancellationToken);
            IReadOnlyList<ParseRow> parsed = await session.Client.ParseAsync(inputs, cancellationToken: context.CancellationToken);
            IReadOnlyList<TraceRow> traced = await session.Client.TraceAsync(inputs, cancellationToken: context.CancellationToken);
            for (int i = 0; i < chunk.Length; i++)
            {
                (string path, PgoFile file, char[] gates) = files[chunk[i].File];
                PgoRecord record = file.Records[chunk[i].Record];
                if (record.Outcome == PgoOutcome.Skip || traced[i].Trace is not string trace)
                {
                    gates[chunk[i].Record] = '0';
                    continue;
                }

                string stratum = Stratum(path);
                if (!validations.TryGetValue(stratum, out GrammarValidation? validation))
                {
                    validations.Add(stratum, validation = new GrammarValidation(grammar));
                }

                mismatches.AddRange(validation.Check(i, inputs[i], lexed[i], parsed[i], traced[i]).Select(mismatch => (path, record, mismatch)));

                (int milestone, int reductions, string lines) = Walk(trace, grammar, map, structural);
                var end = TraceEnd.Parse(trace)!.Value;
                gates[chunk[i].Record] = (char)('0' + Math.Max(milestone, EndMilestone(record, lexed[i].Base!, end, reductions)));
                if (record.Outcome == PgoOutcome.Ok && TraceGroup(path) is string group)
                {
                    if (!traces.TryGetValue(group, out SortedDictionary<string, string>? byId))
                    {
                        traces.Add(group, byId = new SortedDictionary<string, string>(StringComparer.Ordinal));
                    }

                    byId[record.Id] = lines;
                }
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"traced {Math.Min(first + ChunkSize, stored.Length)} of {stored.Length} records"));
        }

        // The records that are only named (megabytes of nesting): the grammar oracle replays PostgreSQL's tokens, and
        // the trace build says where it really ended.
        (int File, int Record)[] specs = [.. work.Where(item => files[item.File].File.Records[item.Record].Text is null)];
        string[] specTexts = [.. specs.Select(item => session.Specs.Resolve(files[item.File].File.Records[item.Record].Origin).Text)];
        OracleInput[] specInputs = [.. specs.Select((item, i) => Input(files[item.File].File.Records[item.Record], specTexts[i]))];
        IReadOnlyList<TraceRow> ends = await session.Client.TraceAsync(specInputs, endOnly: true, cancellationToken: context.CancellationToken);
        int[] replayed = [.. Enumerable.Range(0, specs.Length).Where(i => specTexts[i].Length <= MaxSimulatedSize)];
        IReadOnlyList<LexRow> specLexed = await session.Client.LexAsync([.. replayed.Select(i => specInputs[i])], cancellationToken: context.CancellationToken);
        var dumps = new Dictionary<int, string?>();
        for (int k = 0; k < replayed.Length; k++)
        {
            dumps[replayed[k]] = specLexed[k].Base;
        }

        for (int i = 0; i < specs.Length; i++)
        {
            (_, PgoFile file, char[] gates) = files[specs[i].File];
            PgoRecord record = file.Records[specs[i].Record];
            if (record.Outcome == PgoOutcome.Skip || TraceEnd.Parse(ends[i].Trace) is not TraceEnd end || dumps.GetValueOrDefault(i) is not string dump)
            {
                gates[specs[i].Record] = '0';
                continue;
            }

            int milestone = MilestoneMap.First;
            simulator.OnReduce = rule => milestone = grammar.Rules[rule].Rhs.Count == 0 ? milestone : Math.Max(milestone, map.Of(grammar.Rules[rule]));
            Replay(record, dump);
            gates[specs[i].Record] = (char)('0' + Math.Max(milestone, EndMilestone(record, dump, end, reductions: 0)));
        }

        // What the grammar oracle and PostgreSQL disagree on.
        foreach ((string stratum, GrammarValidation validation) in validations)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{stratum}: {validation.Compared} traces compared with the grammar oracle; {validation.Accepted} accepted, {validation.ActionErrors} stopped by a check, {validation.ParserErrors} syntax errors or exhausted stacks, {validation.LexerErrors} lexer errors; {validation.ReducedRules.Count} rules reduced"));
        }

        foreach (IGrouping<string, (string Path, PgoRecord Record, GrammarMismatch Mismatch)> group in mismatches.GroupBy(static item => item.Mismatch.Kind))
        {
            Console.WriteLine($"MISMATCH {group.Key}: {group.Count()}");
            foreach ((string path, PgoRecord record, GrammarMismatch mismatch) in group.Take(10))
            {
                Console.WriteLine($"  {record.Id} in {path} ({record.Origin})\n      {mismatch.Detail}");
            }
        }

        if (mismatches.Count > 0)
        {
            Console.Error.WriteLine("The grammar oracle and PostgreSQL disagree; nothing was written.");
            return 1;
        }

        WriteGates(context.RepoRoot, session.Store.Stamp, files);
        WriteCoverage(context.RepoRoot, session.Store.Stamp, grammar, validations);
        WriteTraces(context.RepoRoot, session.Store.Stamp, StructuralRules.Hash(grammar), structural.Count, traces);
        return 0;

        // Bison over the tokens PostgreSQL's lexer returned, up to its error if it raised one.
        void Replay(PgoRecord record, string dump)
        {
            LexerDump lexer = LexerDump.Parse(dump);
            bool lexedToEnd = lexer.Error is null && lexer.Tokens.Count > 0 && lexer.Tokens[^1].Name == "$end";
            int[] tokens = [.. lexer.Tokens.Where(static token => token.Name != "$end").Select(token => grammar.TryGetSymbol(token.Name, out GrammarSymbol? symbol) && symbol!.IsTerminal ? symbol.Number : BisonTables.UndefinedSymbol)];
            simulator.Parse(tokens, modeTokens[(int)record.Mode], incomplete: !lexedToEnd);
        }

        // What the end of parsing adds to a record's milestone: the rule whose action raised, and the rules bison
        // had begun anywhere on its stack by then (user, 2026-12-22). The trace says where parsing ended, and the
        // grammar oracle, which makes the same moves, has the stack.
        int EndMilestone(PgoRecord record, string dump, TraceEnd end, int reductions)
        {
            if (record.Outcome == PgoOutcome.Ok)
            {
                return 0;
            }

            int[]? stack = null;
            int reduced = 0;
            simulator.OnReduce = end.RaisingRule == 0 ? null : rule =>
            {
                // The raise is the last reduction of the trace. Without a trace: the first of the raising rule.
                reduced++;
                if (stack is null && (reductions == 0 ? rule == end.RaisingRule : reduced == reductions))
                {
                    stack = simulator.Stack.ToArray();
                }
            };
            Replay(record, dump);
            simulator.OnReduce = null;
            stack ??= simulator.Stack.ToArray();
            if (end.RaisingRule == 0 && (stack[^1] != end.State || stack.Length != end.Height))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{record.Id}: bison ended in state {end.State} at height {end.Height}, the grammar oracle in state {stack[^1]} at height {stack.Length}."));
            }

            int milestone = end.RaisingRule == 0 ? 0 : map.Of(grammar.Rules[end.RaisingRule]);
            return Math.Max(milestone, inProgress.Of(stack).Select(begun => map.Of(grammar.Rules[begun.Rule])).DefaultIfEmpty(0).Max());
        }
    }

    /// <summary>
    /// One walk over a canonical trace: the milestone of the rules it reduces, how many reductions it has, and its
    /// lines of the structural trace data (the heights at the shifts, and the reductions of structural rules with
    /// their spans).
    /// </summary>
    private static (int Milestone, int Reductions, string Lines) Walk(string trace, Grammar grammar, MilestoneMap map, IReadOnlySet<int> structural)
    {
        int milestone = MilestoneMap.First;
        int all = 0;
        var shifts = new StringBuilder("S");
        var reductions = new StringBuilder("R");
        Span<Range> fields = stackalloc Range[6];
        foreach (ReadOnlySpan<char> line in trace.AsSpan().EnumerateLines())
        {
            if (line.IsEmpty)
            {
                continue;
            }

            line.Split(fields, ' ');
            switch (line[0])
            {
                case 'S':
                    shifts.Append(' ').Append(line[fields[2]]).Append(' ').Append(line[fields[3]]);
                    break;
                case 'R':
                    all++;

                    // A reduction over no tokens uses nothing: "SELECT 1" reduces the empty into_clause.
                    if (line[fields[2]] is not "-")
                    {
                        int rule = int.Parse(line[fields[1]], NumberStyles.None, CultureInfo.InvariantCulture);
                        milestone = Math.Max(milestone, map.Of(grammar.Rules[rule]));
                        if (structural.Contains(rule))
                        {
                            reductions.Append(' ').Append(line[fields[1]]).Append(' ').Append(line[fields[2]]).Append(' ').Append(line[fields[3]]);
                        }
                    }

                    break;
            }
        }

        return (milestone, all, shifts.Append('\n').Append(reductions).Append('\n').ToString());
    }

    public static string SeedsPath(string repoRoot) => Path.Combine(repoRoot, "tests", "Pg.Syntax.GrammarTools", "Data", "REL_19", MilestoneMap.SeedsFileName);

    private static OracleInput Input(PgoRecord record, string? text) => new(text ?? record.Text!, record.Mode, record.BackslashQuote);

    /// <summary>natural (what people and tools wrote), generated, or the documents' vectors (oracle.md 7.1, strata).</summary>
    private static string Stratum(string path) =>
        path.StartsWith("capture/", StringComparison.Ordinal) || path.StartsWith("deparse/", StringComparison.Ordinal) || path.StartsWith("pg/", StringComparison.Ordinal) ? "natural"
        : path.StartsWith("generated/", StringComparison.Ordinal) ? "generated"
        : path.StartsWith("fuzz/", StringComparison.Ordinal) || path == "regressions.pgo" ? "fuzz"
        : "vectors";

    /// <summary>The trace file an accepted record's lines go to: the natural corpus and the coverage sentences.</summary>
    private static string? TraceGroup(string path) =>
        path.StartsWith("capture/", StringComparison.Ordinal) ? "capture"
        : path.StartsWith("deparse/", StringComparison.Ordinal) ? "deparse"
        : path.StartsWith("pg/", StringComparison.Ordinal) ? "pg"
        : path == "generated/coverage.pgo" ? "coverage"
        : null;

    private static void WriteGates(string repoRoot, PgoStamp stamp, List<(string Path, PgoFile File, char[] Gates)> files)
    {
        var text = new StringBuilder();
        text.Append("# The milestone gate set of every record (plan: Milestones, exit rule): per golden file one digit per record, in the\n");
        text.Append("# file's order. 2 to 8 is the earliest milestone whose nonterminals cover the record's trace up to the first error and\n");
        text.Append("# every rule bison had begun by then, anywhere on its stack (user, 2026-12-22); 0 marks a record without an\n");
        text.Append("# expectation. Written by `OracleRunner trace` from milestone-seeds.tsv, which the user approved on 2026-12-04; do\n");
        text.Append("# not edit.\n");
        text.Append("#pg ").Append(stamp.Pg).Append('\n');
        var totals = new SortedDictionary<char, int>();
        foreach ((string path, _, char[] gates) in files)
        {
            text.Append(path).Append('\t').Append(gates).Append('\n');
            foreach (char gate in gates)
            {
                totals[gate] = totals.GetValueOrDefault(gate) + 1;
            }
        }

        File.WriteAllText(Path.Combine(CorpusStore.RootOf(repoRoot), GatesFileName), text.ToString(), new UTF8Encoding(false));
        Console.WriteLine("gate sets: " + string.Join(", ", totals.Select(static pair => string.Create(CultureInfo.InvariantCulture, $"{(pair.Key == '0' ? "none" : "M" + pair.Key)} {pair.Value}"))));
    }

    private static void WriteCoverage(string repoRoot, PgoStamp stamp, Grammar grammar, SortedDictionary<string, GrammarValidation> validations)
    {
        var text = new StringBuilder();
        text.Append("# The rules of gram.y (bison's table indexes) that PostgreSQL reduced while parsing the corpus, per stratum.\n");
        text.Append("# Written by `OracleRunner trace` from the trace build's traces; do not edit.\n");
        text.Append("#pg ").Append(stamp.Pg).Append('\n');
        foreach ((string stratum, GrammarValidation validation) in validations)
        {
            text.Append(stratum).Append('\t').Append(validation.ReducedRules.Count.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .AppendJoin(' ', validation.ReducedRules.Order().Select(static rule => rule.ToString(CultureInfo.InvariantCulture))).Append('\n');
        }

        File.WriteAllText(Path.Combine(CorpusStore.RootOf(repoRoot), CoverageFileName), text.ToString(), new UTF8Encoding(false));
        if (validations.TryGetValue("natural", out GrammarValidation? natural))
        {
            int total = grammar.Rules.Count - 2;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"the natural corpus reduces {natural.ReducedRules.Count} of the {total} rules of gram.y"));
        }
    }

    private static void WriteTraces(string repoRoot, PgoStamp stamp, string rulesHash, int ruleCount, SortedDictionary<string, SortedDictionary<string, string>> traces)
    {
        string directory = Path.Combine(repoRoot, "tests", "Pg.Syntax.GrammarTools", "Data", "REL_19", "traces");
        Directory.CreateDirectory(directory);
        foreach ((string group, SortedDictionary<string, string> byId) in traces)
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"#traces v1 rules={rulesHash} ({ruleCount} structural rules)\n#pg {stamp.Pg}\n");
            text.Append("# Per accepted input: @id; S, the stack height after each shift and its peak since the shift before; R, per reduction of a\n");
            text.Append("# structural rule its table index and the first and last token it spans. Written by `OracleRunner trace`; do not edit.\n");
            foreach ((string id, string lines) in byId)
            {
                text.Append('@').Append(id).Append('\n').Append(lines);
            }

            string path = Path.Combine(directory, group + ".traces.gz");
            byte[] bytes = Encoding.UTF8.GetBytes(text.ToString());
            using (FileStream file = File.Create(path))
            using (var gzip = new GZipStream(file, CompressionLevel.SmallestSize))
            {
                gzip.Write(bytes);
            }

            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"traces/{group}.traces.gz: {byId.Count} records, {bytes.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes, {new FileInfo(path).Length.ToString("N0", CultureInfo.InvariantCulture)} compressed"));
        }
    }
}
