using System.Globalization;
using System.Runtime.CompilerServices;

namespace Pg.Syntax.Tests;

/// <summary>
/// Runs the whole test assembly under the culture named by PGSYNTAX_TEST_CULTURE, when it is set. One CI leg sets
/// it to tr-TR (plan: Verification 7): PostgreSQL's lexer and messages are culture-invariant, and Turkish casing
/// (i/İ, ı/I) is the classic way to break that.
/// </summary>
internal static class TestCulture
{
    public const string VariableName = "PGSYNTAX_TEST_CULTURE";

    [ModuleInitializer]
    internal static void Apply()
    {
        if (Environment.GetEnvironmentVariable(VariableName) is { Length: > 0 } name)
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(name);
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }
    }
}

/// <summary>
/// In the tests a mistake of the parser is an exception. <see cref="SyntaxTree"/> would otherwise return a tree that says so,
/// and a test that only looks at something else would pass.
/// </summary>
internal static class TestStrictness
{
    [ModuleInitializer]
    internal static void Apply() => SyntaxTree.ThrowsOnInternalError = true;
}
