using System.Globalization;
using BenchmarkDotNet.Attributes;
using Pg.Syntax.Smoke;

namespace Pg.Syntax.Benchmarks;

/// <summary>
/// Proves that BenchmarkDotNet runs on net11.0 with the memory diagnoser (plan: M0 step 3). It measures the smoke
/// tree, not the product; the real benchmarks arrive with the lexer (M1) and the parser (M2).
/// </summary>
[MemoryDiagnoser]
public class SmokeBenchmarks
{
    private string _text = "";
    private SmokeRootSyntax _root = null!;

    [Params(1_000)]
    public int Terms { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _text = string.Join(" + ", Enumerable.Range(1, Terms).Select(static i => $"({i.ToString(CultureInfo.InvariantCulture)} * 2)"));
        _root = SmokeParser.Parse(_text, out _);
    }

    [Benchmark]
    public SmokeRootSyntax Parse() => SmokeParser.Parse(_text, out _);

    [Benchmark]
    public int WalkTokens() => SmokeNodeFacts.CountTokens(_root, int.MaxValue);
}
