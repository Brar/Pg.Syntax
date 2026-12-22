using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Benchmarks;

/// <summary>
/// The lexer on the natural corpus (plan: Verification 6; M1): the statements PostgreSQL's own test suites send to
/// its parser, the deparsed catalog objects and the SQL files of its sources. The columns MB/s and B/token are the
/// numbers the plan asks for: throughput by UTF-8 bytes, as PostgreSQL counts its input, and allocated bytes per
/// token.
/// </summary>
/// <remarks>
/// <c>dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*Lexer*'</c>.
/// For PostgreSQL's own throughput on the same statements: <c>dotnet run -c Release --project tools/OracleRunner -- bench</c>.
/// </remarks>
[MemoryDiagnoser]
[Config(typeof(ThroughputConfig))]
public class LexerBenchmarks
{
    private string[] _statements = [];
    private string _script = "";

    [GlobalSetup]
    public void Setup()
    {
        _statements = [.. LexerBenchmarkInput.Statements];
        _script = LexerBenchmarkInput.Script;
    }

    /// <summary>Each statement on its own, as an application lexes them: 76,600 short texts.</summary>
    [Benchmark]
    public int Statements()
    {
        int tokens = 0;
        foreach (string statement in _statements)
        {
            tokens += LexerProbe.CountTokens(statement);
        }

        return tokens;
    }

    /// <summary>The same statements as one script of several megabytes.</summary>
    [Benchmark]
    public int Script() => LexerProbe.CountTokens(_script);

    /// <summary>The script without the filter pass: the core lexer alone.</summary>
    [Benchmark]
    public int ScriptCoreOnly() => LexerProbe.CountCoreTokens(_script);

    private sealed class ThroughputConfig : ManualConfig
    {
        public ThroughputConfig() => AddColumn(
            new ThroughputColumn("MB/s", megabytesPerSecond: true, static () => LexerBenchmarkInput.Bytes, Tokens),
            new ThroughputColumn("B/token", megabytesPerSecond: false, static () => LexerBenchmarkInput.Bytes, Tokens));

        private static long Tokens(string method) => method == nameof(Statements) ? LexerBenchmarkInput.StatementTokens : LexerBenchmarkInput.ScriptTokens;
    }
}

/// <summary>MB/s from the mean time and the input's UTF-8 bytes; B/token from the allocated bytes and the token count.</summary>
/// <param name="name">The column's title.</param>
/// <param name="megabytesPerSecond">Whether the column shows MB/s; otherwise B/token.</param>
/// <param name="bytes">The UTF-8 bytes of the input.</param>
/// <param name="tokens">The tokens of the input of a benchmark method.</param>
internal sealed class ThroughputColumn(string name, bool megabytesPerSecond, Func<long> bytes, Func<string, long> tokens) : IColumn
{
    public string Id => nameof(ThroughputColumn) + "." + name;

    public string ColumnName => name;

    public bool AlwaysShow => true;

    public ColumnCategory Category => ColumnCategory.Custom;

    public int PriorityInCategory => megabytesPerSecond ? 0 : 1;

    public bool IsNumeric => true;

    public UnitType UnitType => UnitType.Dimensionless;

    public string Legend => megabytesPerSecond
        ? "Megabytes (10^6 bytes of UTF-8) per second"
        : "Bytes allocated per token (the end of the file counts as a token)";

    public bool IsAvailable(Summary summary) => true;

    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style) => GetValue(summary, benchmarkCase);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase)
    {
        BenchmarkReport? report = summary[benchmarkCase];
        if (megabytesPerSecond)
        {
            return report?.ResultStatistics is { Mean: > 0 } statistics
                ? (bytes() / 1e6 / (statistics.Mean / 1e9)).ToString("F0", CultureInfo.InvariantCulture)
                : "-";
        }

        return report?.GcStats.GetBytesAllocatedPerOperation(benchmarkCase) is long allocated
            ? ((double)allocated / tokens(benchmarkCase.Descriptor.WorkloadMethod.Name)).ToString("F1", CultureInfo.InvariantCulture)
            : "-";
    }

    public override string ToString() => name;
}

/// <summary>The benchmark's input, the same in the process that measures and in the one that prints the table.</summary>
internal static class LexerBenchmarkInput
{
    private static readonly Lazy<IReadOnlyList<string>> s_statements = new(static () => CorpusTexts.Natural(CorpusTexts.FindRepositoryRoot()));
    private static readonly Lazy<string> s_script = new(static () => string.Join(";\n", s_statements.Value));

    public static IReadOnlyList<string> Statements => s_statements.Value;

    /// <summary>
    /// The statements joined by semicolons. A statement that ends inside a string or a comment swallows what
    /// follows; that changes the tokens, not the amount of text.
    /// </summary>
    public static string Script => s_script.Value;

    /// <summary>The UTF-8 bytes of the statements. The script has two more per statement, which are not counted.</summary>
    public static long Bytes { get; } = s_statements.Value.Sum(static statement => (long)Encoding.UTF8.GetByteCount(statement));

    public static long StatementTokens { get; } = s_statements.Value.Sum(static statement => (long)LexerProbe.CountTokens(statement));

    public static long ScriptTokens { get; } = LexerProbe.CountTokens(s_script.Value);
}
