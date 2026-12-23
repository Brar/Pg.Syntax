using System.Collections.Concurrent;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>What the gate said about one record.</summary>
/// <param name="Detail">What differs, or empty.</param>
/// <param name="Why">For a record outside the gate: the rule that put it there.</param>
internal readonly record struct SpikeJudgement(SpikeVerdict Verdict, string Detail, string Why);

/// <summary>One file of the corpus with what the gate said about each of its records.</summary>
internal sealed record SpikeFile(PgoFile File, string[] Texts, SpikeJudgement[] Judgements);

/// <summary>
/// The spike's gate on the whole corpus. Every record is judged once, in parallel; the tests of the gate read the
/// result.
/// </summary>
internal static class SpikeRun
{
    /// <summary>The records judged together: enough to be worth a turn, few enough to spread a large file.</summary>
    private const int BatchSize = 256;

    private static readonly Lazy<IReadOnlyDictionary<string, SpikeFile>> s_files = new(Judge);

    public static IReadOnlyDictionary<string, SpikeFile> Files => s_files.Value;

    private static Dictionary<string, SpikeFile> Judge()
    {
        var specs = new GeneratorSpecs();
        var files = new Dictionary<string, SpikeFile>(StringComparer.Ordinal);
        foreach (string path in PgoCorpus.Files)
        {
            PgoFile file = PgoCorpus.Load(path);
            files.Add(path, new SpikeFile(
                file,
                [.. file.Records.Select(record => record.Text ?? specs.Resolve(record.Origin).Text)],
                new SpikeJudgement[file.Records.Count]));
        }

        (SpikeFile File, int Start)[] batches =
        [
            .. files.Values.SelectMany(static file => Enumerable.Range(0, (file.Texts.Length + BatchSize - 1) / BatchSize).Select(i => (file, i * BatchSize))),
        ];

        // A gate has buffers of its own, so each thread takes one.
        var gates = new ConcurrentBag<SpikeGate>();
        Parallel.ForEach(
            Partitioner.Create(batches, loadBalance: true),
            () => gates.TryTake(out SpikeGate? gate) ? gate : new SpikeGate(),
            static (batch, _, gate) =>
            {
                (SpikeFile file, int start) = batch;
                for (int i = start; i < Math.Min(start + BatchSize, file.Texts.Length); i++)
                {
                    SpikeVerdict verdict = gate.Check(file.File.Records[i], file.Texts[i], out string detail);
                    file.Judgements[i] = new SpikeJudgement(verdict, detail, verdict == SpikeVerdict.OutOfGate ? gate.Why : "");
                }

                return gate;
            },
            gates.Add);
        return files;
    }
}
