using System.Collections.Concurrent;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>One file of the corpus with the texts of all its records.</summary>
internal sealed record CorpusInputFile(PgoFile File, string[] Texts);

/// <summary>Some neighbouring records of a file: a turn of work for one thread.</summary>
internal readonly record struct CorpusBatch(string Path, CorpusInputFile Input, int Start, int End, long Characters);

/// <summary>The whole corpus with its texts, also those that are only named by a generator. Loaded once.</summary>
internal static class CorpusInputs
{
    /// <summary>The records of a batch: enough to be worth a turn, few enough to spread a large file.</summary>
    private const int BatchSize = 256;

    /// <summary>The characters after which a batch ends. The depth sentences are up to megabytes long.</summary>
    private const int BatchCharacters = 200_000;

    private static readonly Lazy<IReadOnlyDictionary<string, CorpusInputFile>> s_files = new(Load);

    public static IReadOnlyDictionary<string, CorpusInputFile> Files => s_files.Value;

    /// <summary>All records in batches, the long ones first, so that none is left for the end of a parallel run.</summary>
    public static CorpusBatch[] Batches() =>
        [.. Files.SelectMany(static file => Split(file.Key, file.Value)).OrderByDescending(static batch => batch.Characters)];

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
        long characters = 0;
        for (int i = 0; i < file.Texts.Length; i++)
        {
            characters += file.Texts[i].Length;
            if (i + 1 - start == BatchSize || characters >= BatchCharacters || i + 1 == file.Texts.Length)
            {
                yield return new CorpusBatch(path, file, start, i + 1, characters);
                start = i + 1;
                characters = 0;
            }
        }
    }
}
