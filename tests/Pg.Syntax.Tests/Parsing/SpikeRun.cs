using System.Collections.Concurrent;
using Pg.Syntax.Oracle.Formats;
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
    private static readonly Lazy<IReadOnlyDictionary<string, SpikeFile>> s_files = new(Judge);

    public static IReadOnlyDictionary<string, SpikeFile> Files => s_files.Value;

    private static Dictionary<string, SpikeFile> Judge()
    {
        Dictionary<string, SpikeFile> files = CorpusInputs.Files.ToDictionary(
            static file => file.Key,
            static file => new SpikeFile(file.Value.File, file.Value.Texts, new SpikeJudgement[file.Value.Texts.Length]),
            StringComparer.Ordinal);

        // A gate has buffers of its own, so each thread takes one.
        var gates = new ConcurrentBag<SpikeGate>();
        Parallel.ForEach(
            Partitioner.Create(CorpusInputs.Batches(), EnumerablePartitionerOptions.NoBuffering),
            () => gates.TryTake(out SpikeGate? gate) ? gate : new SpikeGate(),
            (batch, state, gate) =>
            {
                SpikeFile file = files[batch.Path];
                for (int i = batch.Start; i < batch.End; i++)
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
