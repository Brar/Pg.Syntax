using System.Globalization;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>grammar suites</c>: the generated suites of oracle.md 6.4 and 6.6 on the real oracle. Each input is checked
/// like a coverage sentence: PostgreSQL's tokens, trace and error against the grammar oracle's.
/// </summary>
public static class SuiteCommands
{
    public static async Task<int> RunAsync(CommandContext context)
    {
        bool offline = context.Arguments.Flag("offline");
        string? only = context.Arguments.Option("only");
        context.Arguments.End();
        Grammar grammar = GrammarData.Grammar;
        Automaton automaton = GrammarData.Automaton;
        string directory = Path.Combine(context.RepoRoot, "artifacts", "grammar");
        Directory.CreateDirectory(directory);
        var client = new OracleClient(context.Host, context.RepoRoot);
        bool ok = true;

        if (only is null or "lrstates")
        {
            var suite = new LrStateSuite(grammar, automaton);
            List<GeneratedInput> inputs = suite.Generate();
            Console.WriteLine($"LR-state suite: {inputs.Count} inputs for {suite.Targets} (state, action, kind) combinations; {suite.Unreached.Count} not reached; {suite.ExcludedByFilter} impossible after the lookahead filter");
            Console.WriteLine($"  {inputs.Sum(static input => (long)input.Text.Length).ToString("N0", CultureInfo.InvariantCulture)} bytes of text; predictions: " + Outcomes(inputs));
            File.WriteAllLines(Path.Combine(directory, "lrstates-unreached.txt"), suite.Unreached);
            Write(directory, "lrstates.tsv", inputs);
            ok &= offline || await CheckAsync(grammar, client, inputs, traces: true, context.CancellationToken);
        }

        if (only is null or "keywords")
        {
            var matrix = new KeywordMatrix(grammar);
            List<GeneratedInput> inputs = matrix.Generate();
            Console.WriteLine($"keyword matrix: {inputs.Count} inputs ({grammar.Keywords.Count} keywords × {KeywordMatrix.NameNonterminals.Count} names × {KeywordMatrix.ContextsPerName} contexts; {matrix.ExcludedByFilter} impossible after the lookahead filter)");
            Console.WriteLine($"  {inputs.Sum(static input => (long)input.Text.Length).ToString("N0", CultureInfo.InvariantCulture)} bytes of text; predictions: " + Outcomes(inputs));
            Write(directory, "keywords.tsv", inputs);
            ok &= offline || await CheckAsync(grammar, client, inputs, traces: true, context.CancellationToken);
        }

        if (only is null or "depth")
        {
            var suite = new DepthSuite(grammar);
            List<DepthCycle> cycles = suite.Cycles();
            var boundaries = new List<DepthBoundary>();
            int notNestable = 0;
            foreach (DepthCycle cycle in cycles)
            {
                if (suite.Measure(cycle) is DepthBoundary boundary)
                {
                    boundaries.Add(boundary);
                }
                else
                {
                    notNestable++;
                }
            }

            Console.WriteLine(
                $"depth suite: {cycles.Count} cycles; {boundaries.Count(static boundary => boundary.Bounded)} exhaust the stack, " +
                $"{boundaries.Count(static boundary => !boundary.Bounded)} never do (tried {DepthSuite.UnboundedDepth} levels), {notNestable} cannot be nested");
            File.WriteAllLines(
                Path.Combine(directory, "depth.tsv"),
                boundaries.Select(static boundary => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{boundary.Cycle.Rule.Index}\t{boundary.Cycle.Slot}\t{(boundary.Bounded ? boundary.MaxDepth : -1)}\t{boundary.Beyond?.Prediction.Token}\t{boundary.Cycle.Rule}\t{boundary.Cycle.PrefixText}\t{boundary.Cycle.SuffixText}")));
            ok &= offline || await CheckDepthAsync(grammar, suite, client, boundaries, context.CancellationToken);
        }

        Console.WriteLine(ok ? "OK" : "FAILED");
        return ok ? 0 : 1;
    }

    /// <summary>
    /// The depth inputs on the oracle: accepted at the limit, and one level deeper <c>memory exhausted</c> at the
    /// predicted token. Outcomes only: the trace of such an input is megabytes long.
    /// </summary>
    /// <remarks>
    /// Where a rule with a check is reduced, PostgreSQL may stop at the check instead, and the message does not
    /// always tell: <c>check_qualified_name</c> reports "syntax error at or near" like bison. For such a cycle the
    /// same nesting at depth 8 goes through the trace build, which names the rule whose action raised.
    /// </remarks>
    private static async Task<bool> CheckDepthAsync(Grammar grammar, DepthSuite suite, OracleClient client, List<DepthBoundary> boundaries, CancellationToken cancellationToken)
    {
        var generated = new List<(GeneratedInput Input, int Boundary)>();
        for (int b = 0; b < boundaries.Count; b++)
        {
            generated.Add((boundaries[b].AtLimit, b));
            if (boundaries[b].Beyond is GeneratedInput beyond)
            {
                generated.Add((beyond, b));
            }
        }

        OracleInput[] inputs = [.. generated.Select(static item => new OracleInput(item.Input.Text, (RawParseMode)item.Input.Sentence.Mode))];
        IReadOnlyList<ParseRow> parsed = await client.ParseAsync(inputs, cancellationToken: cancellationToken);
        int failures = 0;
        var unconfirmed = new SortedSet<int>();
        for (int i = 0; i < inputs.Length; i++)
        {
            LalrResult prediction = generated[i].Input.Prediction;
            string expected = "ok";
            if (prediction.Outcome == LalrOutcome.Exhausted)
            {
                // Tokens are separated by single spaces, so the token's offset follows from the text.
                string[] words = inputs[i].Text.Split(' ');
                int offset = words.Take(prediction.Token).Sum(static word => word.Length + 1);
                expected = prediction.Token < words.Length
                    ? string.Create(CultureInfo.InvariantCulture, $"42601 at {offset + 1}: memory exhausted at or near \"{words[prediction.Token]}\"")
                    : string.Create(CultureInfo.InvariantCulture, $"42601 at {inputs[i].Text.Length + 1}: memory exhausted at end of input");
            }

            string actual = parsed[i].Ok == true ? "ok" : string.Create(CultureInfo.InvariantCulture, $"{parsed[i].SqlState} at {parsed[i].CursorPos}: {parsed[i].Message}");
            if (actual == expected)
            {
                continue;
            }

            if (prediction.IsCertain)
            {
                failures++;
                Console.WriteLine($"  MISMATCH [{generated[i].Input.Origin}]\n      predicted {expected}\n      PostgreSQL {actual}");
            }
            else
            {
                unconfirmed.Add(generated[i].Boundary);
            }
        }

        // The cycles PostgreSQL did not confirm: at depth 8 the trace build must show a check that raised.
        int[] cycles = [.. unconfirmed];
        GeneratedInput[] shallow = [.. cycles.Select(b => suite.Build(boundaries[b].Cycle, 8)!)];
        OracleInput[] shallowInputs = [.. shallow.Select(static input => new OracleInput(input.Text, (RawParseMode)input.Sentence.Mode))];
        IReadOnlyList<LexRow> lexed = await client.LexAsync(shallowInputs, cancellationToken: cancellationToken);
        IReadOnlyList<ParseRow> shallowParsed = await client.ParseAsync(shallowInputs, cancellationToken: cancellationToken);
        IReadOnlyList<TraceRow> traced = await client.TraceAsync(shallowInputs, cancellationToken: cancellationToken);
        var validation = new GrammarValidation(grammar);
        var blocked = new List<string>();
        for (int k = 0; k < cycles.Length; k++)
        {
            GrammarMismatch[] mismatches = [.. validation.Check(k, shallowInputs[k], lexed[k], shallowParsed[k], traced[k], shallow[k].Sentence.Tokens)];
            bool raised = traced[k].Trace is string trace && !trace.TrimEnd('\n').EndsWith(" -", StringComparison.Ordinal);
            if (mismatches.Length > 0 || !raised)
            {
                failures++;
                Console.WriteLine($"  MISMATCH [{boundaries[cycles[k]].AtLimit.Origin}]: PostgreSQL does not confirm the boundary, and no check explains it at depth 8: {shallowParsed[k].Message}");
                foreach (GrammarMismatch mismatch in mismatches)
                {
                    Console.WriteLine($"      {mismatch.Kind}: {mismatch.Detail}");
                }
            }
            else
            {
                blocked.Add(string.Create(CultureInfo.InvariantCulture, $"{boundaries[cycles[k]].Cycle.Rule.Index}\t{boundaries[cycles[k]].Cycle.Slot}\t{shallowParsed[k].Message}\t{shallow[k].Text}"));
            }
        }

        File.WriteAllLines(Path.Combine(client.RepoRoot, "artifacts", "grammar", "depth-stopped-by-a-check.tsv"), blocked);
        Console.WriteLine(
            $"  real oracle: {inputs.Length} inputs, {inputs.Sum(static input => (long)input.Text.Length).ToString("N0", CultureInfo.InvariantCulture)} bytes; " +
            $"{boundaries.Count - cycles.Length} cycles confirmed, {blocked.Count} stopped by a check before the depth matters, {failures} failures");
        return failures == 0;
    }

    private static string Outcomes(List<GeneratedInput> inputs) => string.Join(", ", inputs
        .GroupBy(static input => (input.Prediction.Outcome, input.Prediction.IsCertain))
        .OrderBy(static group => group.Key)
        .Select(static group => $"{group.Count()} {group.Key.Outcome}{(group.Key.IsCertain ? "" : " (uncertain: a check may raise first)")}"));

    private static void Write(string directory, string name, List<GeneratedInput> inputs) => File.WriteAllLines(
        Path.Combine(directory, name),
        inputs.Select(static input => string.Create(CultureInfo.InvariantCulture, $"{input.Origin}\t{input.Sentence.Mode}\t{input.Prediction.Outcome}\t{input.Prediction.Token}\t{input.Text}")));

    /// <summary>Runs the inputs on the oracle and compares each with the grammar oracle.</summary>
    private static async Task<bool> CheckAsync(Grammar grammar, OracleClient client, List<GeneratedInput> generated, bool traces, CancellationToken cancellationToken)
    {
        OracleInput[] inputs = [.. generated.Select(static input => new OracleInput(input.Text, (RawParseMode)input.Sentence.Mode))];
        IReadOnlyList<LexRow> lexed = await client.LexAsync(inputs, cancellationToken: cancellationToken);
        IReadOnlyList<ParseRow> parsed = await client.ParseAsync(inputs, cancellationToken: cancellationToken);
        IReadOnlyList<TraceRow> traced = traces ? await client.TraceAsync(inputs, cancellationToken: cancellationToken) : [];
        var validation = new GrammarValidation(grammar);
        var mismatches = new List<GrammarMismatch>();
        for (int i = 0; i < inputs.Length; i++)
        {
            mismatches.AddRange(validation.Check(i, inputs[i], lexed[i], parsed[i], traces ? traced[i] : null, generated[i].Sentence.Tokens));

            // A prediction made without any check-bearing reduction must hold.
            LalrResult prediction = generated[i].Prediction;
            if (prediction.IsCertain && (prediction.Outcome == LalrOutcome.Accepted) != (parsed[i].Ok == true))
            {
                mismatches.Add(new GrammarMismatch(i, "certain-prediction", $"predicted {prediction.Outcome}; PostgreSQL: {parsed[i].SqlState} at {parsed[i].CursorPos}: {parsed[i].Message}"));
            }
        }

        Console.WriteLine(
            $"  real oracle: {validation.Compared} compared; {validation.Accepted} accepted, {validation.ActionErrors} stopped by a check, " +
            $"{validation.ParserErrors} syntax errors or exhausted stacks, {validation.LexerErrors} lexer errors");
        foreach (IGrouping<string, GrammarMismatch> group in mismatches.GroupBy(static mismatch => mismatch.Kind))
        {
            Console.WriteLine($"  MISMATCH {group.Key}: {group.Count()}");
            foreach (GrammarMismatch mismatch in group.Take(10))
            {
                string text = inputs[mismatch.Index].Text;
                Console.WriteLine($"    [{generated[mismatch.Index].Origin}] {(text.Length <= 150 ? text : text[..147] + "...")}\n        {mismatch.Detail}");
            }
        }

        return mismatches.Count == 0;
    }
}
