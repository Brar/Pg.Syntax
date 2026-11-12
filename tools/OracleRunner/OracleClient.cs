using System.Globalization;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Oracle;

/// <summary>An oracle call that failed for a reason other than the inputs' content.</summary>
public sealed class OracleCallException(string command, OracleRunResult result)
    : Exception($"oracle.sh {command} failed with exit code {result.ExitCode}: {result.StandardError.Trim()}")
{
    public OracleRunResult Result { get; } = result;
}

/// <summary>
/// Sends inputs to the oracle in batches (oracle.md 3.2 to 3.4): a batch file under <c>artifacts/oracle/work</c>,
/// one <c>oracle.sh</c> call per batch, COPY text back on standard output.
/// </summary>
/// <remarks>
/// This is the direct path for tools and checks. The crash protocol with retries and bisection belongs to
/// <c>record</c> (M0 step 6); here a failed call throws.
/// </remarks>
public sealed class OracleClient(IOracleHost host, string repoRoot)
{
    private readonly string _workDirectory = Path.Combine(
        repoRoot, "artifacts", "oracle", "work", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

    private int _batchNumber;

    public IOracleHost Host { get; } = host;

    public string RepoRoot { get; } = repoRoot;

    /// <summary>Batches run concurrently up to this number (oracle.md 3.4: at most 16).</summary>
    public int Parallelism { get; init; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 16);

    /// <summary>Parses every input with <c>raw_parser</c>. The rows come back in input order; <c>Id</c> is the input's index.</summary>
    public async Task<IReadOnlyList<ParseRow>> ParseAsync(
        IReadOnlyList<OracleInput> inputs, int treeFormat = 0, string backslashQuote = "safe_encoding", CancellationToken cancellationToken = default)
    {
        List<string?[]> rows = await RunBatchesAsync(
            OracleVariant.Oracle, inputs, path => ["parse", path, treeFormat.ToString(CultureInfo.InvariantCulture), backslashQuote], 14, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(static f => new ParseRow(
                CopyText.Int(f[0]), CopyText.Int(f[1]), CopyText.NullableBool(f[2]), f[3], CopyText.NullableInt(f[4]), CopyText.NullableInt(f[5]),
                f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13])),
        ];
    }

    /// <summary>The canonical token dumps of the core and base lexers, or their hashes when <paramref name="full"/> is false.</summary>
    public async Task<IReadOnlyList<LexRow>> LexAsync(
        IReadOnlyList<OracleInput> inputs, bool full = true, string backslashQuote = "safe_encoding", CancellationToken cancellationToken = default)
    {
        List<string?[]> rows = await RunBatchesAsync(
            OracleVariant.Oracle, inputs, path => ["lex", path, full ? "full" : "hash", backslashQuote], 4, cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(static f => new LexRow(CopyText.Int(f[0]), CopyText.Int(f[1]), f[2], f[3]))];
    }

    /// <summary>Parses every input on the trace build and returns the canonical traces.</summary>
    public async Task<IReadOnlyList<TraceRow>> TraceAsync(
        IReadOnlyList<OracleInput> inputs, string backslashQuote = "safe_encoding", CancellationToken cancellationToken = default)
    {
        List<string?[]> rows = await RunBatchesAsync(
            OracleVariant.Trace, inputs, path => ["trace", path, backslashQuote], 8, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(static f => new TraceRow(
                CopyText.Int(f[0]), CopyText.Int(f[1]), CopyText.NullableBool(f[2]), f[3], CopyText.NullableInt(f[4]), CopyText.NullableInt(f[5]), f[6], f[7])),
        ];
    }

    /// <summary>Fetches a grammar artefact of the oracle build (gram.y, gram.c, gram.h, gram.output, kwlist.h, BUILDINFO).</summary>
    public async Task<byte[]> GetArtifactAsync(string name, OracleVariant variant = OracleVariant.Oracle, CancellationToken cancellationToken = default)
    {
        using var output = new MemoryStream();
        OracleRunResult result = await Host.RunAsync("oracle.sh", variant, ["artifact", name], output, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? output.ToArray() : throw new OracleCallException("artifact " + name, result);
    }

    private async Task<List<string?[]>> RunBatchesAsync(
        OracleVariant variant, IReadOnlyList<OracleInput> inputs, Func<string, string[]> arguments, int columns, CancellationToken cancellationToken)
    {
        // Batches of at most 5,000 records or 2 MB.
        var batches = new List<(int First, int Count)>();
        int first = 0;
        long bytes = 0;
        for (int i = 0; i < inputs.Count; i++)
        {
            long size = 12 + (inputs[i].Text.Length * 3L);     // an upper bound without encoding twice
            if (i > first && (i - first == BatchFormat.MaxRecords || bytes + size > BatchFormat.MaxBytes))
            {
                batches.Add((first, i - first));
                first = i;
                bytes = 0;
            }

            bytes += size;
        }

        if (inputs.Count > first)
        {
            batches.Add((first, inputs.Count - first));
        }

        Directory.CreateDirectory(_workDirectory);
        var results = new List<string?[]>[batches.Count];
        await using IAsyncDisposable run = await Host.BeginRunAsync(variant, cancellationToken).ConfigureAwait(false);
        await Parallel.ForEachAsync(
            Enumerable.Range(0, batches.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                (int batchFirst, int count) = batches[index];
                string path = Path.Combine(_workDirectory, $"b{Interlocked.Increment(ref _batchNumber):D5}.pgob");
                await using (FileStream file = File.Create(path))
                {
                    BatchFormat.Write(file, inputs.Skip(batchFirst).Take(count), batchFirst);
                }

                string[] call = arguments(Host.ToOraclePath(path));
                using var output = new MemoryStream();
                OracleRunResult result = await Host.RunAsync("oracle.sh", variant, call, output, token).ConfigureAwait(false);
                if (result.ExitCode != 0)
                {
                    throw new OracleCallException(call[0], result);
                }

                List<string?[]> rows = CopyText.Read(output.GetBuffer().AsSpan(0, (int)output.Length));
                if (rows.Count != count || rows.Any(row => row.Length != columns))
                {
                    throw new InvalidDataException($"oracle.sh {call[0]} returned {rows.Count} rows for {count} records, or rows without {columns} columns.");
                }

                results[index] = rows;
                File.Delete(path);
            }).ConfigureAwait(false);

        var all = new List<string?[]>(inputs.Count);
        foreach (List<string?[]> rows in results)
        {
            all.AddRange(rows);
        }

        for (int i = 0; i < all.Count; i++)
        {
            if (CopyText.Int(all[i][0]) != i)
            {
                throw new InvalidDataException($"The oracle returned record {all[i][0]} where record {i} was expected.");
            }
        }

        return all;
    }
}
