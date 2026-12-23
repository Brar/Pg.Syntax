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

    /// <summary>The characters after which a batch ends. The depth sentences are up to megabytes long.</summary>
    private const int BatchCharacters = 200_000;

    private static readonly Lazy<IReadOnlyDictionary<string, SpikeFile>> s_files = new(Judge);

    public static IReadOnlyDictionary<string, SpikeFile> Files => s_files.Value;

    private static ConcurrentDictionary<string, SpikeFile> Judge()
    {
        var files = new ConcurrentDictionary<string, SpikeFile>(StringComparer.Ordinal);
        Parallel.ForEach(PgoCorpus.Files, path =>
        {
            PgoFile file = PgoCorpus.Load(path);
            files[path] = new SpikeFile(file, [.. file.Records.Select(static record => record.Text ?? "")], new SpikeJudgement[file.Records.Count]);
        });

        // The texts that are only named by a generator. Each thread has a generator of its own.
        Parallel.ForEach(
            files.Values.SelectMany(static file => Enumerable.Range(0, file.Texts.Length).Where(i => file.File.Records[i].Text is null).Select(i => (File: file, Index: i))),
            static () => new GeneratorSpecs(),
            static (item, _, specs) =>
            {
                item.File.Texts[item.Index] = specs.Resolve(item.File.File.Records[item.Index].Origin).Text;
                return specs;
            },
            static _ => { });

        // The long batches first, so that none is left for the end.
        (SpikeFile File, int Start, int End, long Characters)[] batches = [.. files.Values.SelectMany(Batches).OrderByDescending(static batch => batch.Characters)];

        // A gate has buffers of its own, so each thread takes one.
        var gates = new ConcurrentBag<SpikeGate>();
        Parallel.ForEach(
            Partitioner.Create(batches, EnumerablePartitionerOptions.NoBuffering),
            () => gates.TryTake(out SpikeGate? gate) ? gate : new SpikeGate(),
            static (batch, state, gate) =>
            {
                (SpikeFile file, int start, int end, long _) = batch;
                for (int i = start; i < end; i++)
                {
                    SpikeVerdict verdict = gate.Check(file.File.Records[i], file.Texts[i], out string detail);
                    file.Judgements[i] = new SpikeJudgement(verdict, detail, verdict == SpikeVerdict.OutOfGate ? gate.Why : "");
                }

                return gate;
            },
            gates.Add);
        return files;
    }

    private static IEnumerable<(SpikeFile File, int Start, int End, long Characters)> Batches(SpikeFile file)
    {
        int start = 0;
        long characters = 0;
        for (int i = 0; i < file.Texts.Length; i++)
        {
            characters += file.Texts[i].Length;
            if (i + 1 - start == BatchSize || characters >= BatchCharacters || i + 1 == file.Texts.Length)
            {
                yield return (file, start, i + 1, characters);
                start = i + 1;
                characters = 0;
            }
        }
    }
}
