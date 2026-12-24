using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>fuzz parser</c>: differential fuzzing of the parser against PostgreSQL (plan: Verification, fuzzing;
/// oracle.md 6.7). Half of the inputs are random walks over bison's automaton (<see cref="RandomWalks"/>), half are
/// token mutants of the inputs PostgreSQL accepts in the corpus, with one to three changes each. Some walks are
/// nested so deep that bison's stack runs out inside them. Compared are the
/// notices and the first error with its SQLSTATE, position, message, detail and hint. What differs goes to
/// artifacts/oracle/fuzz-parser-SEED.txt, behind a table of the messages PostgreSQL gave.
/// </summary>
public static class FuzzParserCommand
{
    private const int ChunkSize = 50_000;
    private const int MaxSeedLength = 300;

    /// <summary>One input in so many is a walk at the limit of bison's stack. Each of those is long.</summary>
    private const int LimitEvery = 200;

    /// <summary>A change of the kinds of input, or of their shares, raises it.</summary>
    private const int MixVersion = 2;

    public static async Task<int> RunAsync(CommandContext context, ulong seed, int count)
    {
        var walks = new RandomWalks(GrammarData.Grammar, GrammarData.Automaton);
        (PgoRecord Record, List<(int Start, int End)> Tokens)[] seeds = [.. Seeds(context.RepoRoot, MaxSeedLength)];
        var mutator = new TokenMutator(GrammarData.Grammar.Keywords.Select(static keyword => keyword.Text));
        var client = new OracleClient(context.Host, context.RepoRoot);
        var differences = new List<string>();
        var messages = new Dictionary<string, int>(StringComparer.Ordinal);
        int found = 0;
        int accepted = 0;
        int crashes = 0;
        for (int from = 0; from < count; from += ChunkSize)
        {
            var inputs = new OracleInput[Math.Min(ChunkSize, count - from)];
            string[] ours = new string[inputs.Length];
            int first = from;
            Parallel.For(0, inputs.Length, k =>
            {
                inputs[k] = (first + k) % 2 != 0 ? Mutant(mutator, seeds, seed, first + k)
                    : (first + k) % LimitEvery == 0 ? AtTheLimit(walks, seed, first + k)
                    : Walk(walks, seed, first + k);
                ours[k] = ParserProbe.Describe(inputs[k].Text, (int)inputs[k].Mode, inputs[k].BackslashQuote switch
                {
                    BackslashQuote.Off => BackslashQuoteSetting.Off,
                    BackslashQuote.On => BackslashQuoteSetting.On,
                    _ => BackslashQuoteSetting.SafeEncoding,
                });
            });
            IReadOnlyList<ParseRow> rows = await client.ParseAsync(inputs, cancellationToken: context.CancellationToken);
            for (int k = 0; k < inputs.Length; k++)
            {
                if (rows[k].Crash is not null || rows[k].Ok is null)
                {
                    crashes++;
                    continue;
                }

                accepted += rows[k].Ok!.Value ? 1 : 0;
                string theirs = Describe(rows[k]);
                if (rows[k].Message is string message)
                {
                    string template = PgoText.Template(message);
                    messages[template] = messages.GetValueOrDefault(template) + 1;
                }

                if (theirs != ours[k])
                {
                    found++;
                    if (differences.Count < 5000)
                    {
                        differences.Add($"--- input {first + k} ({((first + k) % 2 == 0 ? "walk" : "mutant")}, {inputs[k].Mode}): {CanonicalText.Escape(inputs[k].Text)}\nPostgreSQL: {theirs}the parser: {ours[k]}");
                    }
                }
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {Math.Min(from + ChunkSize, count)} inputs, {found} differ"));
        }

        string directory = Path.Combine(context.RepoRoot, "artifacts", "oracle");
        Directory.CreateDirectory(directory);
        string summary = string.Create(
            CultureInfo.InvariantCulture,
            $"fuzz parser: version {MixVersion}, seed {seed}, walks version {RandomWalks.GeneratorVersion}, mutants version {TokenMutator.GeneratorVersion}, {count} inputs ({accepted} accepted by PostgreSQL): {messages.Count} different messages; {found} differ from PostgreSQL, {crashes} without an answer");
        File.WriteAllText(
            Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"fuzz-parser-{seed}.txt")),
            summary + "\n"
            + string.Concat(messages.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Value,9}  {pair.Key}\n")))
            + string.Concat(differences),
            new UTF8Encoding(false));
        Console.WriteLine(summary);
        foreach (string difference in differences.OrderBy(static text => text.Length).Take(10))
        {
            Console.Write(difference);
        }

        return found == 0 && crashes == 0 ? 0 : 1;
    }

    /// <summary>
    /// <c>fuzz parser --inputs file</c>: the same comparison on inputs written by hand. A line is a RawParseMode, a
    /// tab and the text, with the escapes of the canonical dumps (<c>\n</c>, <c>\t</c>, <c>\\</c>, <c>\xHH</c>,
    /// <c>\u{…}</c>).
    /// </summary>
    public static async Task<int> RunFileAsync(CommandContext context, string path)
    {
        OracleInput[] inputs = [.. File.ReadAllLines(path).Where(static line => line.Length > 0 && line[0] != '#').Select(static line =>
            line.Split('\t', 2) is [string mode, string text]
                ? new OracleInput(CanonicalText.Unescape(text), (RawParseMode)int.Parse(mode, NumberStyles.None, CultureInfo.InvariantCulture))
                : throw new InvalidDataException($"'{line}' is no mode, tab and text."))];
        IReadOnlyList<ParseRow> rows = await new OracleClient(context.Host, context.RepoRoot).ParseAsync(inputs, cancellationToken: context.CancellationToken);
        int differences = 0;
        int accepted = 0;
        for (int i = 0; i < inputs.Length; i++)
        {
            string theirs = rows[i].Ok is null ? "no answer\n" : Describe(rows[i]);
            string ours = ParserProbe.Describe(inputs[i].Text, (int)inputs[i].Mode, BackslashQuoteSetting.SafeEncoding);
            accepted += rows[i].Ok == true ? 1 : 0;
            if (theirs != ours)
            {
                differences++;
                Console.Write($"--- {inputs[i].Mode}: {CanonicalText.Escape(inputs[i].Text)}\nPostgreSQL: {theirs}the parser: {ours}");
            }
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{inputs.Length} inputs ({accepted} accepted by PostgreSQL): {differences} differ"));
        return differences == 0 ? 0 : 1;
    }

    private static OracleInput Walk(RandomWalks walks, ulong seed, int index)
    {
        Sentence sentence = walks.Generate(seed, index);
        return new OracleInput(walks.Realize(sentence, seed, index), (RawParseMode)sentence.Mode);
    }

    /// <summary>
    /// A walk inside SQL function bodies, so deep that the 10,000th entry of bison's stack falls into it. A walk of
    /// another mode than the default is left as it is.
    /// </summary>
    private static OracleInput AtTheLimit(RandomWalks walks, ulong seed, int index)
    {
        Sentence sentence = walks.Generate(seed, index);
        OracleInput walk = Walk(walks, seed, index);
        if (walk.Mode != RawParseMode.Default)
        {
            return walk;
        }

        int peak = new LalrSimulator(GrammarData.Grammar).Parse([.. sentence.Tokens]).PeakHeight;
        int height = 10_000 - (index / LimitEvery % peak);
        return walk with { Text = string.Concat(RandomWalks.NestStatement(height).Select(static part => new StringBuilder().Insert(0, part.Text, part.Count))) + walk.Text };
    }

    /// <summary>The mutant with an index: the first attempts whose operator applies, one to three on top of each other.</summary>
    private static OracleInput Mutant(TokenMutator mutator, (PgoRecord Record, List<(int Start, int End)> Tokens)[] seeds, ulong seed, int index)
    {
        var random = new DeterministicRandom(seed * 0x9E3779B97F4A7C15UL ^ (uint)index);
        (PgoRecord record, List<(int Start, int End)> tokens) = seeds[random.Next(seeds.Length)];
        string text = record.Text!;
        int changes = 1 + random.Next(3);
        for (int i = 0; i < changes; i++)
        {
            (PgoRecord donor, List<(int Start, int End)> donorTokens) = seeds[random.Next(seeds.Length)];
            if (mutator.Mutate(text, tokens, donor.Text!, donorTokens, random) is (string mutant, _) && BatchFormat.IsRepresentable(mutant))
            {
                text = mutant;
                tokens = TokenMutator.TokenRanges(text, CanonicalLexerDump.Core(text));
            }
        }

        return new OracleInput(text, record.Mode, record.BackslashQuote);
    }

    /// <summary>The accepted inputs of the natural corpus and the coverage sentences, up to a length, with their tokens.</summary>
    internal static IEnumerable<(PgoRecord Record, List<(int Start, int End)> Tokens)> Seeds(string repoRoot, int maxLength)
    {
        string root = CorpusStore.RootOf(repoRoot);
        string[] files =
        [
            .. ((string[])["capture", "deparse", "pg"]).SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.pgo", SearchOption.AllDirectories)).Order(StringComparer.Ordinal),
            Path.Combine(root, "generated", "coverage.pgo"),
        ];
        foreach (string file in files)
        {
            foreach (PgoRecord record in PgoFile.Parse(File.ReadAllBytes(file), Path.GetRelativePath(root, file)).Records)
            {
                if (record is { Outcome: PgoOutcome.Ok, Text: { Length: > 0 } } && record.Text.Length <= maxLength)
                {
                    yield return (record, TokenMutator.TokenRanges(record.Text, CanonicalLexerDump.Core(record.Text)));
                }
            }
        }
    }

    /// <summary>PostgreSQL's answer in the form of <see cref="ParserProbe.Describe"/>.</summary>
    internal static string Describe(ParseRow row)
    {
        var lines = new StringBuilder();
        foreach ((_, DumpEvent notice) in LexerDump.Parse(row.Notices ?? "").Events)
        {
            lines.Append(ParserProbe.Line(notice.Level, notice.SqlState, notice.CursorPos, notice.Message, null, null));
        }

        return lines.Append(row.Ok!.Value ? "ok\n" : ParserProbe.Line("ERROR", row.SqlState, row.CursorPos ?? 0, row.Message, row.Detail, row.Hint)).ToString();
    }
}
