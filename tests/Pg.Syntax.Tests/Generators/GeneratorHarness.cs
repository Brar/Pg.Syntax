using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Pg.Syntax.Generators;

namespace Pg.Syntax.Tests.Generators;

/// <summary>
/// Runs the syntax generator in memory. The tests use Roslyn 4.12, the oldest compiler the generator supports, so
/// their sources stay within C# 13; the build of the smoke library covers the current compiler and C# 15.
/// </summary>
internal static class GeneratorHarness
{
    private static readonly CSharpParseOptions s_parseOptions = new(LanguageVersion.CSharp13);

    private static readonly ImmutableArray<MetadataReference> s_references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path)),
    ];

    public static GeneratorRun Run(string source, params (string Path, string Text)[] additionalFiles)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratorTests",
            [Parse(source)],
            s_references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new SyntaxGenerator().AsSourceGenerator()],
            additionalTexts: [.. additionalFiles.Select(static file => (AdditionalText)new InMemoryText(file.Path, file.Text))],
            parseOptions: s_parseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        return new GeneratorRun(driver.RunGenerators(compilation, TestContext.Current.CancellationToken), compilation);
    }

    public static Microsoft.CodeAnalysis.SyntaxTree Parse(string source) =>
        CSharpSyntaxTree.ParseText(source, s_parseOptions, "Test.cs", cancellationToken: TestContext.Current.CancellationToken);

    private sealed class InMemoryText(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override Microsoft.CodeAnalysis.Text.SourceText GetText(CancellationToken cancellationToken = default) =>
            Microsoft.CodeAnalysis.Text.SourceText.From(text);
    }
}

/// <summary>The result of a generator run, and the driver to run it again after an edit.</summary>
internal sealed class GeneratorRun(GeneratorDriver driver, CSharpCompilation compilation)
{
    public GeneratorDriver Driver => driver;

    public CSharpCompilation Compilation => compilation;

    public GeneratorRunResult Result => driver.GetRunResult().Results[0];

    /// <summary>The ids of the generator's diagnostics, sorted.</summary>
    public string[] DiagnosticIds => [.. Result.Diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal)];

    public string Messages => string.Join("\n", Result.Diagnostics.Select(static diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>The generated file names, sorted, without the marker attributes.</summary>
    public string[] FileNames =>
    [
        .. Result.GeneratedSources.Select(static file => file.HintName).Where(static name => name != "SyntaxAttributes.g.cs").Order(StringComparer.Ordinal),
    ];

    public string Source(string hintName) =>
        Result.GeneratedSources.Single(file => file.HintName == hintName).SourceText.ToString();

    /// <summary>Runs the generator again on the same compilation with the source replaced.</summary>
    public GeneratorRun Edit(string newSource)
    {
        CSharpCompilation edited = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees[0], GeneratorHarness.Parse(newSource));
        return new GeneratorRun(driver.RunGenerators(edited, TestContext.Current.CancellationToken), edited);
    }
}
