using System.Globalization;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>generate coverage|lrstates|keywords|depth</c>: writes the suites of GrammarTools as golden files under
/// <c>generated/</c>, recorded by the real oracle (oracle.md 6.3 to 6.6). What the grammar oracle predicted is not
/// recorded; <c>grammar validate</c> and <c>grammar suites</c> compare the two.
/// </summary>
public static class GenerateCommands
{
    private static readonly string[] s_all = ["coverage", "lrstates", "keywords", "depth"];

    public static async Task<int> RunAsync(CommandContext context)
    {
        IReadOnlyList<string> names = context.Arguments.Remaining();
        if (names.Count == 0)
        {
            names = s_all;
        }

        if (names.Except(s_all).FirstOrDefault() is string unknown)
        {
            throw new UsageException($"generate knows {string.Join(", ", s_all)}, not '{unknown}'.");
        }

        Grammar grammar = GrammarData.Grammar;
        RecordingSession session = await RecordingSession.OpenAsync(context);
        foreach (string name in names)
        {
            IEnumerable<CorpusInput> inputs = name switch
            {
                "coverage" => Coverage(grammar),
                "lrstates" => new LrStateSuite(grammar, GrammarData.Automaton).Generate().Select(Input),
                "keywords" => new KeywordMatrix(grammar).Generate().Select(Input),
                _ => Depth(grammar, session.Specs),
            };
            await session.WriteAsync($"generated/{name}.pgo", "generated:" + name, inputs, sortById: true, context.CancellationToken);
        }

        session.Finish();
        return 0;
    }

    private static CorpusInput Input(GeneratedInput input) => new(input.Text, input.Origin, (RawParseMode)input.Sentence.Mode);

    /// <summary>One sentence per rule; the origin names the rule as gram.y and bison's tables do.</summary>
    private static IEnumerable<CorpusInput> Coverage(Grammar grammar)
    {
        (List<CoverageSentence> sentences, List<int> uncovered) = new CoverageGenerator(grammar).Generate();
        if (uncovered.Count > 0)
        {
            throw new InvalidDataException($"{uncovered.Count} rules have no coverage sentence; run `OracleRunner grammar validate`.");
        }

        return sentences.Select(sentence => new CorpusInput(
            sentence.Text,
            string.Create(CultureInfo.InvariantCulture, $"gram.y:{grammar.Rules[sentence.Rule].Line} r{sentence.Rule} {grammar.Rules[sentence.Rule]}"),
            (RawParseMode)sentence.Sentence.Mode));
    }

    /// <summary>
    /// Per cycle, the input at the limit and the one beyond it. They are megabytes of nesting, so the file keeps
    /// their generator specs.
    /// </summary>
    private static IEnumerable<CorpusInput> Depth(Grammar grammar, GeneratorSpecs specs)
    {
        var suite = new DepthSuite(grammar);
        foreach (DepthCycle cycle in suite.Cycles())
        {
            if (suite.Measure(cycle) is not DepthBoundary boundary)
            {
                continue;
            }

            for (int depth = boundary.MaxDepth; depth <= (boundary.Bounded ? boundary.MaxDepth + 1 : boundary.MaxDepth); depth++)
            {
                string spec = GeneratorSpecs.Depth(cycle, depth);
                (string text, RawParseMode mode) = specs.Resolve(spec);
                yield return new CorpusInput(text, spec, mode, isSpec: true);
            }
        }
    }
}
