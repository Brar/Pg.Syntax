using System.Collections.Concurrent;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>One file of the corpus with the texts of all its records.</summary>
internal sealed record CorpusInputFile(PgoFile File, string[] Texts);

/// <summary>Some neighbouring records of a file: a turn of work for one thread.</summary>
internal readonly record struct CorpusBatch(string Path, CorpusInputFile Input, int Start, int End, int Longest);

/// <summary>The whole corpus with its texts, also those that are only named by a generator. Loaded once.</summary>
internal static class CorpusInputs
{
    /// <summary>The records of a batch: enough to be worth a turn, few enough to spread a large file.</summary>
    private const int BatchSize = 256;

    /// <summary>The characters after which a batch ends. The depth sentences are up to megabytes long.</summary>
    private const int BatchCharacters = 200_000;

    private static readonly Lazy<IReadOnlyDictionary<string, CorpusInputFile>> s_files = new(Load);

    public static IReadOnlyDictionary<string, CorpusInputFile> Files => s_files.Value;

    /// <summary>The length from which on a text may be nested so deep that its parse needs a large stack.</summary>
    private const int DeepLength = 10_000;

    /// <summary>Does something for each record of the corpus, on all processors.</summary>
    /// <param name="rent">What a thread needs for itself.</param>
    /// <param name="body">Is called with the file's path, the file, the index of the record and what the thread has.</param>
    /// <param name="giveBack">Is called when a thread has no more use for it.</param>
    public static void ForEach<TLocal>(Func<TLocal> rent, Action<string, CorpusInputFile, int, TLocal> body, Action<TLocal> giveBack)
    {
        // The long batches first, so that none is left for the end.
        CorpusBatch[] batches = [.. Files.SelectMany(static file => Split(file.Key, file.Value)).OrderByDescending(static batch => batch.Longest)];
        int deep = batches.TakeWhile(static batch => batch.Longest >= DeepLength).Count();

        // Every garbage collection reads the stacks of all threads, so the deep texts get only half of the processors.
        int half = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.Invoke(() => Run(batches.Take(deep), half), () => Run(batches.Skip(deep), half));

        void Run(IEnumerable<CorpusBatch> work, int threads) => Parallel.ForEach(
            Partitioner.Create(work, EnumerablePartitionerOptions.NoBuffering),
            new ParallelOptions { MaxDegreeOfParallelism = threads },
            rent,
            (batch, _, local) =>
            {
                for (int i = batch.Start; i < batch.End; i++)
                {
                    body(batch.Path, batch.Input, i, local);
                }

                return local;
            },
            giveBack);
    }

    private static ConcurrentDictionary<string, CorpusInputFile> Load()
    {
        var files = new ConcurrentDictionary<string, CorpusInputFile>(StringComparer.Ordinal);
        Parallel.ForEach(PgoCorpus.Files, path =>
        {
            PgoFile file = PgoCorpus.Load(path);
            files[path] = new CorpusInputFile(file, [.. file.Records.Select(static record => record.Text ?? "")]);
        });

        // Each thread has a generator of its own.
        Parallel.ForEach(
            files.Values.SelectMany(static file => Enumerable.Range(0, file.Texts.Length).Where(i => file.File.Records[i].Text is null).Select(i => (File: file, Index: i))),
            static () => new GeneratorSpecs(),
            static (item, _, specs) =>
            {
                item.File.Texts[item.Index] = specs.Resolve(item.File.File.Records[item.Index].Origin).Text;
                return specs;
            },
            static _ => { });
        return files;
    }

    private static IEnumerable<CorpusBatch> Split(string path, CorpusInputFile file)
    {
        int start = 0;
        int longest = 0;
        long characters = 0;
        for (int i = 0; i < file.Texts.Length; i++)
        {
            int length = file.Texts[i].Length;
            longest = Math.Max(longest, length);
            characters += length;
            bool isLast = i + 1 == file.Texts.Length;

            // A deep text is a batch of its own.
            if (isLast || i + 1 - start == BatchSize || characters >= BatchCharacters || length >= DeepLength || file.Texts[i + 1].Length >= DeepLength)
            {
                yield return new CorpusBatch(path, file, start, i + 1, longest);
                start = i + 1;
                longest = 0;
                characters = 0;
            }
        }
    }
}
