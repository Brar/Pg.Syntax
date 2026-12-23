using System.Collections.Concurrent;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Oracle;
using Pg.Syntax.Tests.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>What the gate said about one record.</summary>
/// <param name="Detail">What differs, or empty.</param>
/// <param name="Why">For a record outside the gate: the rule that put it there.</param>
/// <param name="TreeProblem">What is wrong with the tree (<see cref="TreeValidator"/>), or null.</param>
internal readonly record struct SpikeJudgement(SpikeVerdict Verdict, string Detail, string Why, string? TreeProblem);

/// <summary>One file of the corpus with what the gate said about each of its records.</summary>
internal sealed record SpikeFile(PgoFile File, string[] Texts, SpikeJudgement[] Judgements);

/// <summary>
/// The spike's gate on the whole corpus. Every record is judged once, in parallel; the tests of the gate read the
/// result.
/// </summary>
internal static class SpikeRun
{
    private static readonly Lazy<IReadOnlyDictionary<string, SpikeFile>> s_files = new(Judge);

    private static HashSet<SyntaxKind> s_kinds = [];

    public static IReadOnlyDictionary<string, SpikeFile> Files => s_files.Value;

    /// <summary>The kinds of the nodes in the texts that PostgreSQL accepts. Read <see cref="Files"/> first.</summary>
    public static IReadOnlySet<SyntaxKind> KindsOfAcceptedTexts => s_kinds;

    private static Dictionary<string, SpikeFile> Judge()
    {
        Dictionary<string, SpikeFile> files = CorpusInputs.Files.ToDictionary(
            static file => file.Key,
            static file => new SpikeFile(file.Value.File, file.Value.Texts, new SpikeJudgement[file.Value.Texts.Length]),
            StringComparer.Ordinal);

        // A gate has buffers of its own, so each thread takes one.
        var gates = new ConcurrentBag<SpikeGate>();
        CorpusInputs.ForEach(
            () => gates.TryTake(out SpikeGate? gate) ? gate : new SpikeGate(),
            (path, input, i, gate) =>
            {
                SpikeVerdict verdict = gate.Check(input.File.Records[i], input.Texts[i], out string detail);
                files[path].Judgements[i] = new SpikeJudgement(verdict, detail, verdict == SpikeVerdict.OutOfGate ? gate.Why : "", gate.TreeProblem);
            },
            gates.Add);
        s_kinds = [.. gates.SelectMany(static gate => gate.KindsOfAcceptedTexts)];
        return files;
    }
}
