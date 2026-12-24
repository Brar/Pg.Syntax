using System.Runtime.CompilerServices;
using Pg.Syntax.Smoke;

namespace Pg.Syntax.Tests.Smoke;

/// <summary>
/// The M0 language smoke test under JIT (plan: M0 step 3): the C# 15 features the design relies on, in hand-written
/// and generated code. Pg.Syntax.Smoke.Aot runs the same checks under NativeAOT.
/// </summary>
public class LanguageSmokeTests
{
    public static TheoryData<string> CheckNames => new(SmokeChecks.Names);

    [Theory]
    [MemberData(nameof(CheckNames))]
    public void Smoke_check_passes(string name)
    {
        SmokeResult result = SmokeChecks.Run(name);

        Assert.True(result.Passed, $"{result.Name}: {result.Detail}");
    }

    [Fact]
    public void Closed_hierarchy_is_exhaustive_from_another_assembly()
    {
        SmokeRootSyntax root = SmokeParser.Parse("(1 + 2) * 3", out _);

        // No default arms: the compiler knows every subtype of the closed types, across the assembly boundary.
        // Consumers of Pg.Syntax will switch over its node categories in the same way.
        string leaf = Describe(root.Expression!);
        string category = (SmokeNode)root switch
        {
            SmokeRootSyntax => "root",
            SmokeExpressionSyntax => "expression",
        };

        Assert.Equal("binary", leaf);
        Assert.Equal("root", category);

        static string Describe(SmokeNode node) => node switch
        {
            SmokeRootSyntax => "root",
            NumberExpressionSyntax => "number",
            Pg.Syntax.Smoke.BinaryExpressionSyntax => "binary",
            Pg.Syntax.Smoke.ParenthesizedExpressionSyntax => "parenthesized",
            MissingSmokeExpressionSyntax => "missing",
        };
    }

    [Fact]
    public void Union_is_exhaustive_and_does_not_box_from_another_assembly()
    {
        SmokeRootSyntax root = SmokeParser.Parse("1;", out _);
        SmokeNodeOrToken semicolon = root[1];
        _ = Describe(semicolon);                                 // warm up

        long before = GC.GetAllocatedBytesForCurrentThread();
        string described = Describe(semicolon);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("token", described);
        Assert.Equal(0, allocated);
        Assert.Equal("number", Describe(root[0]));
        Assert.Throws<SwitchExpressionException>(() => Describe(default));

        static string Describe(SmokeNodeOrToken child) => child switch
        {
            SmokeToken => "token",
            NumberExpressionSyntax => "number",
            SmokeNode => "node",
        };
    }
}
