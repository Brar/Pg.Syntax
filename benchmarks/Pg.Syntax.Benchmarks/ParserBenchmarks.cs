using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pg.Syntax.Testing;

namespace Pg.Syntax.Benchmarks;

/// <summary>
/// The parser of the M2 spike on the statements of the natural corpus that it implements (plan: Verification 6).
/// It builds no tree yet, so this is the cost of deciding what PostgreSQL decides: the baseline that the tree's
/// cost will be measured against. MB/s is by UTF-8 bytes; B/token is allocated bytes per token.
/// </summary>
/// <remarks>
/// <c>dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*Parser*'</c>.
/// </remarks>
[MemoryDiagnoser]
[Config(typeof(ThroughputConfig))]
public class ParserBenchmarks
{
    private string[] _statements = [];

    [GlobalSetup]
    public void Setup() => _statements = [.. ParserBenchmarkInput.Statements];

    /// <summary>The lexer alone on these statements, for comparison.</summary>
    [Benchmark(Baseline = true)]
    public int Lex()
    {
        int tokens = 0;
        foreach (string statement in _statements)
        {
            tokens += LexerProbe.CountTokens(statement);
        }

        return tokens;
    }

    /// <summary>Lexing and parsing.</summary>
    [Benchmark]
    public int LexAndParse()
    {
        int accepted = 0;
        foreach (string statement in _statements)
        {
            if (ParserProbe.Parse(statement) == ParserProbeOutcome.Accepted)
            {
                accepted++;
            }
        }

        return accepted;
    }

    private sealed class ThroughputConfig : ManualConfig
    {
        public ThroughputConfig() => AddColumn(
            new ThroughputColumn("MB/s", megabytesPerSecond: true, static () => ParserBenchmarkInput.Bytes, static _ => ParserBenchmarkInput.Tokens),
            new ThroughputColumn("B/token", megabytesPerSecond: false, static () => ParserBenchmarkInput.Bytes, static _ => ParserBenchmarkInput.Tokens));
    }
}

/// <summary>The benchmark's input, the same in the process that measures and in the one that prints the table.</summary>
internal static class ParserBenchmarkInput
{
    private static readonly Lazy<IReadOnlyList<string>> s_statements = new(static () =>
        [.. CorpusTexts.Natural(CorpusTexts.FindRepositoryRoot()).Where(static text => ParserProbe.Parse(text) != ParserProbeOutcome.NotImplemented)]);

    /// <summary>The statements of the natural corpus that the parser implements.</summary>
    public static IReadOnlyList<string> Statements => s_statements.Value;

    public static long Bytes { get; } = s_statements.Value.Sum(static statement => (long)Encoding.UTF8.GetByteCount(statement));

    public static long Tokens { get; } = s_statements.Value.Sum(static statement => (long)LexerProbe.CountTokens(statement));
}
