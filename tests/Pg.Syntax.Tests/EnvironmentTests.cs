using System.Globalization;

namespace Pg.Syntax.Tests;

/// <summary>Checks that the test run has the environment a CI leg claims to have.</summary>
public class EnvironmentTests
{
    [Fact]
    public void Runs_on_dotnet_11()
    {
        Assert.Equal(11, Environment.Version.Major);
    }

    /// <summary>
    /// A leg whose culture setting silently did not apply must fail instead of passing vacuously.
    /// </summary>
    [Fact]
    public void Test_culture_is_applied()
    {
        string? expected = Environment.GetEnvironmentVariable(TestCulture.VariableName);

        if (expected is { Length: > 0 })
        {
            Assert.Equal(expected, CultureInfo.CurrentCulture.Name);
            Assert.Equal(expected, CultureInfo.CurrentUICulture.Name);
        }
    }

    /// <summary>The casing trap the tr-TR leg exists for: culture-sensitive lower-casing of "LIMIT".</summary>
    [Fact]
    public void Turkish_casing_differs_from_invariant_casing_under_tr_TR()
    {
        if (CultureInfo.CurrentCulture.Name == "tr-TR")
        {
#pragma warning disable CA1304, CA1311 // This test demonstrates the culture-sensitive overload on purpose.
            Assert.NotEqual("limit", "LIMIT".ToLower());
#pragma warning restore CA1304, CA1311
        }

        Assert.Equal("limit", "LIMIT".ToLowerInvariant());
    }
}
