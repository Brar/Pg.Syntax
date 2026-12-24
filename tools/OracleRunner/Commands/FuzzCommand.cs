using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Flex;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>fuzz parser</c> is <see cref="FuzzParserCommand"/>, and <c>fuzz equivalence</c> is <see cref="FuzzEquivalenceCommand"/>. <c>fuzz lexer</c>: differential fuzzing of the lexer against PostgreSQL (plan: Verification, fuzzing; lexer.md
/// §10.2). The inputs of <see cref="LexerFuzzInputs"/> go to the oracle in batches; the hashes of PostgreSQL's core
/// and filtered token streams are compared with the lexer's, and the core stream also with the scan.l reference
/// model's. With <c>--record n</c> the first n inputs become the golden file <c>fuzz/lexer.pgo</c>, so that every
/// test run replays them without an oracle.
/// </summary>
public static class FuzzCommand
{
    /// <summary>The seed of the committed campaign. Changing it changes every recorded input.</summary>
    public const ulong LexerSeed = 20261204;

    private const int ChunkSize = 50_000;

    public static async Task<int> RunAsync(CommandContext context)
    {
        ulong seed = ulong.Parse(context.Arguments.Option("seed") ?? LexerSeed.ToString(CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture);
        int count = int.Parse(context.Arguments.Option("count") ?? "200000", NumberStyles.None, CultureInfo.InvariantCulture);
        int record = int.Parse(context.Arguments.Option("record") ?? "0", NumberStyles.None, CultureInfo.InvariantCulture);
        string? keywords = context.Arguments.Option("keywords");
        string? file = context.Arguments.Option("inputs");
        IReadOnlyList<string> names = context.Arguments.Remaining();
        if (names is ["parser"] && keywords is null && record == 0)
        {
            return file is not null ? await FuzzParserCommand.RunFileAsync(context, file) : await FuzzParserCommand.RunAsync(context, seed, count);
        }

        if (names is ["equivalence"] && keywords is null && record == 0 && file is null)
        {
            return await FuzzEquivalenceCommand.RunAsync(context, seed, count);
        }

        if (names is not ["lexer"] || keywords is not (null or "plpgsql") || (keywords is not null && record > 0))
        {
            throw new UsageException(
                "fuzz knows lexer, parser and equivalence: fuzz lexer [--seed s] [--count n] [--record n], fuzz lexer --keywords plpgsql [--seed s] [--count n], fuzz parser [--seed s] [--count n], fuzz parser --inputs file, or fuzz equivalence [--seed s] [--count n]");
        }

        if (keywords is not null)
        {
            return await PlpgsqlAsync(context, seed, count);
        }

        var client = new OracleClient(context.Host, context.RepoRoot);
        ScanLModel model = GrammarData.ScanLModel;
        var differences = new List<(long Index, OracleInput Input, string What)>();
        int crashes = 0;
        int errors = 0;
        for (int from = 0; from < count; from += ChunkSize)
        {
            OracleInput[] inputs = [.. Enumerable.Range(from, Math.Min(ChunkSize, count - from)).Select(i => Input(seed, i))];
            IReadOnlyList<LexRow> rows = await client.LexAsync(inputs, full: false, cancellationToken: context.CancellationToken);
            for (int k = 0; k < inputs.Length; k++)
            {
                if (rows[k].Crash is not null || rows[k].Core is null)
                {
                    crashes++;
                    differences.Add((from + k, inputs[k], "PostgreSQL gave no answer (a crash, or an input it refuses)"));
                    continue;
                }

                BackslashQuoteSetting setting = inputs[k].BackslashQuote == BackslashQuote.Off ? BackslashQuoteSetting.Off : BackslashQuoteSetting.SafeEncoding;
                (string core, string filtered) = CanonicalLexerDump.Both(inputs[k].Text, setting);
                string modelCore = model.CoreDump(
                    Encoding.UTF8.GetBytes(inputs[k].Text), inputs[k].BackslashQuote == BackslashQuote.Off ? ModelBackslashQuote.Off : ModelBackslashQuote.SafeEncoding);
                errors += filtered.Contains("!ERROR ", StringComparison.Ordinal) ? 1 : 0;
                var what = new List<string>(3);
                if (CanonicalLexerDump.Hash(core) != rows[k].Core)
                {
                    what.Add("the lexer's core stream");
                }

                if (CanonicalLexerDump.Hash(filtered) != rows[k].Base)
                {
                    what.Add("the lexer's filtered stream");
                }

                if (CanonicalLexerDump.Hash(modelCore) != rows[k].Core)
                {
                    what.Add("the scan.l model's core stream");
                }

                if (what.Count > 0)
                {
                    differences.Add((from + k, inputs[k], string.Join(", ", what)));
                }
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {Math.Min(from + ChunkSize, count)} inputs, {differences.Count} differ"));
        }

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"fuzz lexer: seed {seed}, generator version {LexerFuzzInputs.GeneratorVersion}, {count} inputs ({errors} with a lexer or filter error): {differences.Count} differ from PostgreSQL, {crashes} without an answer"));

        // What PostgreSQL says about the first differences, in full.
        if (differences.Count > 0)
        {
            (long Index, OracleInput Input, string What)[] shown = [.. differences.Take(10)];
            IReadOnlyList<LexRow> full = await client.LexAsync([.. shown.Select(static d => d.Input)], full: true, cancellationToken: context.CancellationToken);
            for (int k = 0; k < shown.Length; k++)
            {
                BackslashQuoteSetting setting = shown[k].Input.BackslashQuote == BackslashQuote.Off ? BackslashQuoteSetting.Off : BackslashQuoteSetting.SafeEncoding;
                (string core, string filtered) = CanonicalLexerDump.Both(shown[k].Input.Text, setting);
                Console.WriteLine($"--- input {shown[k].Index}{(setting == BackslashQuoteSetting.Off ? " (backslash_quote off)" : "")}: {CanonicalText.Escape(shown[k].Input.Text)}");
                Console.WriteLine("    differs in: " + shown[k].What);
                Console.WriteLine("PostgreSQL core:\n" + full[k].Core + "the lexer's core:\n" + core);
                Console.WriteLine("PostgreSQL filtered:\n" + full[k].Base + "the lexer's filtered:\n" + filtered);
            }
        }

        if (record > 0)
        {
            if (differences.Count > 0)
            {
                Console.Error.WriteLine("Nothing is recorded while the lexer differs from PostgreSQL.");
                return 1;
            }

            RecordingSession session = await RecordingSession.OpenAsync(context);
            IEnumerable<CorpusInput> inputs = Enumerable.Range(0, Math.Min(record, count)).Select(i =>
            {
                OracleInput input = Input(seed, i);
                return new CorpusInput(input.Text, string.Create(CultureInfo.InvariantCulture, $"fuzz:lexer #{i}"), input.Mode, input.BackslashQuote);
            });
            IReadOnlyList<Recorded> recorded = await session.WriteAsync("fuzz/lexer.pgo", "fuzz:lexer", inputs, sortById: true, context.CancellationToken);
            Campaigns.Update(session.Store, "fuzz/lexer.pgo", string.Create(
                CultureInfo.InvariantCulture,
                $"{{ \"file\": \"fuzz/lexer.pgo\", \"generator\": \"lexer-fragments\", \"version\": {LexerFuzzInputs.GeneratorVersion}, \"seed\": {seed}, \"count\": {recorded.Count}, \"generated\": {Math.Min(record, count)}, \"committed\": \"in full\" }}"));
            session.Finish();
        }

        return differences.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// The core lexer over PL/pgSQL's reserved keywords (plan: M1, the token oracle for that list): PostgreSQL's
    /// <c>core_yylex</c> as pl_scanner.c initializes it, against the lexer over a keyword table of the same words
    /// and against the scan.l model. The inputs are the texts of the natural corpus, which are full of these
    /// words, and the fuzzer's inputs with the words put in.
    /// </summary>
    private static async Task<int> PlpgsqlAsync(CommandContext context, ulong seed, int count)
    {
        var client = new OracleClient(context.Host, context.RepoRoot);
        var list = new LexerKeywordList(GrammarData.PlpgsqlReservedKeywords);
        ScanLModel model = GrammarData.PlpgsqlScanLModel;
        string[] words = [.. GrammarData.PlpgsqlReservedKeywords.Select(static keyword => keyword.Key)];
        string[] natural = [.. CorpusTexts.Natural(context.RepoRoot).Where(BatchFormat.IsRepresentable)];
        int total = natural.Length + count;
        var differences = new List<(int Index, OracleInput Input, string What)>();
        int withKeywords = 0;
        for (int from = 0; from < total; from += ChunkSize)
        {
            OracleInput[] inputs =
            [
                .. Enumerable.Range(from, Math.Min(ChunkSize, total - from)).Select(i => i < natural.Length
                    ? new OracleInput(natural[i])
                    : new OracleInput(
                        LexerFuzzInputs.GenerateWithWords(seed, i - natural.Length, words), RawParseMode.Default, i % 4 == 0 ? BackslashQuote.Off : BackslashQuote.Profile)),
            ];
            IReadOnlyList<LexRow> rows = await client.LexPlpgsqlAsync(inputs, full: false, cancellationToken: context.CancellationToken);
            for (int k = 0; k < inputs.Length; k++)
            {
                bool off = inputs[k].BackslashQuote == BackslashQuote.Off;
                string core = CanonicalLexerDump.Core(inputs[k].Text, list, off ? BackslashQuoteSetting.Off : BackslashQuoteSetting.SafeEncoding);
                string modelCore = model.CoreDump(Encoding.UTF8.GetBytes(inputs[k].Text), off ? ModelBackslashQuote.Off : ModelBackslashQuote.SafeEncoding);
                withKeywords += core.Contains("\nK_", StringComparison.Ordinal) || core.StartsWith("K_", StringComparison.Ordinal) ? 1 : 0;
                bool lexerDiffers = rows[k].Core is null || CanonicalLexerDump.Hash(core) != rows[k].Core;
                bool modelDiffers = rows[k].Core is null || CanonicalLexerDump.Hash(modelCore) != rows[k].Core;
                if (lexerDiffers || modelDiffers)
                {
                    differences.Add((from + k, inputs[k], (lexerDiffers ? "the lexer" : "") + (lexerDiffers && modelDiffers ? ", " : "") + (modelDiffers ? "the scan.l model" : "")));
                }
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {Math.Min(from + ChunkSize, total)} inputs, {differences.Count} differ"));
        }

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"fuzz lexer over PL/pgSQL's {words.Length} reserved keywords: {natural.Length} texts of the natural corpus and {count} generated inputs (seed {seed}); {withKeywords} have such a keyword; {differences.Count} differ from PostgreSQL"));
        if (differences.Count > 0)
        {
            (int Index, OracleInput Input, string What)[] shown = [.. differences.Take(10)];
            IReadOnlyList<LexRow> full = await client.LexPlpgsqlAsync([.. shown.Select(static d => d.Input)], full: true, cancellationToken: context.CancellationToken);
            for (int k = 0; k < shown.Length; k++)
            {
                bool off = shown[k].Input.BackslashQuote == BackslashQuote.Off;
                Console.WriteLine($"--- input {shown[k].Index}: {CanonicalText.Escape(shown[k].Input.Text)}");
                Console.WriteLine("    differs: " + shown[k].What);
                Console.WriteLine("PostgreSQL:\n" + full[k].Core + "the lexer:\n" + CanonicalLexerDump.Core(shown[k].Input.Text, list, off ? BackslashQuoteSetting.Off : BackslashQuoteSetting.SafeEncoding));
            }
        }

        return differences.Count == 0 ? 0 : 1;
    }

    /// <summary>The input with an index: every fourth one runs with <c>backslash_quote = off</c>.</summary>
    private static OracleInput Input(ulong seed, int index) =>
        new(LexerFuzzInputs.Generate(seed, index), RawParseMode.Default, index % 4 == 0 ? BackslashQuote.Off : BackslashQuote.Profile);
}

/// <summary><c>fuzz/campaigns.json</c>: one line per campaign, saying what was generated from which seed.</summary>
public static class Campaigns
{
    public const string FileName = "fuzz/campaigns.json";

    /// <summary>Sets the entry of a file and keeps the others. The entries are in the order of their files.</summary>
    public static void Update(CorpusStore store, string file, string entry)
    {
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string path = Path.Combine(store.Root, FileName.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(path))
        {
            foreach (string line in File.ReadAllLines(path))
            {
                string trimmed = line.Trim().TrimEnd(',');
                const string Prefix = "{ \"file\": \"";
                if (trimmed.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    entries[trimmed[Prefix.Length..(Prefix.Length + trimmed.AsSpan(Prefix.Length).IndexOf('"'))]] = trimmed;
                }
            }
        }

        entries[file] = entry;
        store.WriteText(FileName, "[\n" + string.Join(",\n", entries.Values.Select(static value => "  " + value)) + "\n]\n");
    }
}
