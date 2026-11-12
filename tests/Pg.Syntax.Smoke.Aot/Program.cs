using System.Runtime.CompilerServices;
using Pg.Syntax.Smoke;

// Runs the language smoke checks (plan: M0 step 3). The exit code is the number of failed checks.
// CI publishes this project with NativeAOT and runs the binary with --require-aot.

int failed = 0;
foreach (SmokeResult result in SmokeChecks.RunAll())
{
    Report(result.Name, result.Passed, result.Detail);
}

// A consumer in another assembly: exhaustive switches over the closed hierarchy and the union, with no default arm.
SmokeRootSyntax root = SmokeParser.Parse("1 + 2", out _);
string described = $"{Describe(root)}/{Describe(root.Expression!)}/{DescribeChild(root[^1])}";
Report("CrossAssemblySwitches", described == "root/binary/token", described);

bool isAot = !RuntimeFeature.IsDynamicCodeSupported;
if (args.Contains("--require-aot"))
{
    Report("RunsAsNativeAot", isAot, isAot ? "ok" : "this build is not NativeAOT");
}

Console.WriteLine($"{(isAot ? "NativeAOT" : "JIT")}, .NET {Environment.Version}: {(failed == 0 ? "all checks passed" : "FAILED")}");
return failed;

void Report(string name, bool passed, string detail)
{
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  {name}: {detail}");
    failed += passed ? 0 : 1;
}

static string Describe(SmokeNode node) => node switch
{
    SmokeRootSyntax => "root",
    NumberExpressionSyntax => "number",
    BinaryExpressionSyntax => "binary",
    ParenthesizedExpressionSyntax => "parenthesized",
    MissingSmokeExpressionSyntax => "missing",
};

static string DescribeChild(SmokeNodeOrToken child) => child switch
{
    SmokeToken => "token",
    SmokeNode => "node",
};
