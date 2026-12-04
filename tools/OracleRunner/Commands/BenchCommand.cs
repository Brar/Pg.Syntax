using System.Diagnostics;
using System.Globalization;
using System.Text;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>bench [--passes n]</c>: throughput on the natural corpus, for context (plan: Verification 6). PostgreSQL's
/// number is <c>pgo_bench</c>: <c>raw_parser</c>, which is its lexer, its parser and the building of the raw tree,
/// inside the server. The library's number is its lexer, measured here with a stopwatch; the benchmark project
/// measures it properly. Run it with <c>-c Release</c>.
/// </summary>
public static class BenchCommand
{
    public static async Task<int> RunAsync(CommandContext context)
    {
        int passes = int.Parse(context.Arguments.Option("passes") ?? "20", NumberStyles.None, CultureInfo.InvariantCulture);
        context.Arguments.End();

        // The records of the natural corpus, each with its parse mode.
        string root = CorpusStore.RootOf(context.RepoRoot);
        var inputs = new List<OracleInput>();
        foreach (string folder in (string[])["capture", "deparse", "pg"])
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.pgo", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                inputs.AddRange(PgoFile.Parse(File.ReadAllBytes(file), file).Records
                    .Where(static record => record.Text is not null)
                    .Select(static record => new OracleInput(record.Text!, record.Mode, record.BackslashQuote)));
            }
        }

        long bytes = inputs.Sum(static input => (long)Encoding.UTF8.GetByteCount(input.Text));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"natural corpus: {inputs.Count} records, {bytes / 1e6:F2} MB of UTF-8"));

        var client = new OracleClient(context.Host, context.RepoRoot);
        BenchRow postgres = await client.BenchAsync(inputs, passes, context.CancellationToken);
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"PostgreSQL raw_parser (lexer, parser, raw tree; {postgres.Passes} passes): {postgres.MegabytesPerSecond:F1} MB/s, {postgres.NanosecondsPerRecord:F0} ns per record, {postgres.Errors} records with an error"));

        if (!LexerProbe.IsOptimized)
        {
            Console.WriteLine("The library is a Debug build: its throughput is not measured. Run with -c Release.");
            return 0;
        }

        // The lexer: a warm-up, then the best of the passes (the least disturbed one).
        string[] texts = [.. inputs.Select(static input => input.Text)];
        long tokens = 0;
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            tokens = LexAll(texts);
        }

        double best = double.MaxValue;
        long allocated = 0;
        for (int pass = 0; pass < passes; pass++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            LexAll(texts);
            best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalSeconds);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Pg.Syntax lexer with the filter (best of {passes} passes): {bytes / 1e6 / best:F0} MB/s, {best * 1e9 / texts.Length:F0} ns per record, {tokens} tokens, {(double)allocated / tokens:F1} B/token allocated"));
        Console.WriteLine("The two numbers are not the same work: PostgreSQL's includes parsing. They are given side by side for context only.");
        return 0;

        static long LexAll(string[] texts)
        {
            long tokens = 0;
            foreach (string text in texts)
            {
                tokens += LexerProbe.CountTokens(text);
            }

            return tokens;
        }
    }
}
