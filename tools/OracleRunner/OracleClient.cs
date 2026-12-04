using System.Collections.Concurrent;
using System.Globalization;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Oracle;

/// <summary>An oracle call that failed for a reason other than the inputs' content.</summary>
public sealed class OracleCallException : Exception
{
    public OracleCallException(string command, OracleRunResult result)
        : base($"oracle.sh {command} failed with exit code {result.ExitCode}: {result.StandardError.Trim()}")
    {
        Result = result;
    }

    public OracleCallException(string message)
        : base(message)
    {
    }

    public OracleRunResult Result { get; }
}

/// <summary>
/// Sends inputs to the oracle in batches (oracle.md 3.2 to 3.4): a batch file under <c>artifacts/oracle/work</c>,
/// one <c>oracle.sh</c> call per batch, COPY text back on standard output.
/// </summary>
/// <remarks>
/// A lost connection (exit code 2) starts the crash protocol: no new batch is dispatched, the failed batches run
/// again one after the other, and a batch that fails again is halved down to single records. A record that kills a
/// fresh backend twice, with the postmaster's log line as evidence, comes back as a row with <c>Crash</c> set;
/// every other failure throws.
/// </remarks>
public sealed class OracleClient(IOracleHost host, string repoRoot)
{
    private const int InfrastructureAttempts = 3;

    private readonly string _workDirectory = Path.Combine(
        repoRoot, "artifacts", "oracle", "work", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

    private int _batchNumber;

    public IOracleHost Host { get; } = host;

    public string RepoRoot { get; } = repoRoot;

    /// <summary>Batches run concurrently up to this number (oracle.md 3.4: at most 16).</summary>
    public int Parallelism { get; init; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 16);

    /// <summary>How often a connection was lost in this client's calls; each loss started the crash protocol.</summary>
    public int LostConnections { get; private set; }

    /// <summary>Parses every input with <c>raw_parser</c>. The rows come back in input order; <c>Id</c> is the input's index.</summary>
    public async Task<IReadOnlyList<ParseRow>> ParseAsync(
        IReadOnlyList<OracleInput> inputs, int treeFormat = 0, string backslashQuote = "safe_encoding", CancellationToken cancellationToken = default)
    {
        List<object> rows = await RunBatchesAsync(
            OracleVariant.Oracle, inputs, path => ["parse", path, treeFormat.ToString(CultureInfo.InvariantCulture), backslashQuote], 14, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(static row => row is string?[] f
                ? new ParseRow(
                    CopyText.Int(f[0]), CopyText.Int(f[1]), CopyText.NullableBool(f[2]), f[3], CopyText.NullableInt(f[4]), CopyText.NullableInt(f[5]),
                    f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13])
                : new ParseRow(((OracleCrash)row).Index, 0, null, null, null, null, null, null, null, null, null, null, null, null) { Crash = (OracleCrash)row }),
        ];
    }

    /// <summary>The canonical token dumps of the core and base lexers, or their hashes when <paramref name="full"/> is false.</summary>
    public async Task<IReadOnlyList<LexRow>> LexAsync(
        IReadOnlyList<OracleInput> inputs, bool full = true, string backslashQuote = "safe_encoding", CancellationToken cancellationToken = default)
    {
        List<object> rows = await RunBatchesAsync(
            OracleVariant.Oracle, inputs, path => ["lex", path, full ? "full" : "hash", backslashQuote], 4, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(static row => row is string?[] f
                ? new LexRow(CopyText.Int(f[0]), CopyText.Int(f[1]), f[2], f[3])
                : new LexRow(((OracleCrash)row).Index, 0, null, null) { Crash = (OracleCrash)row }),
        ];
    }

    /// <summary>
    /// The canonical token dump of the core lexer over PL/pgSQL's reserved keywords (<c>pgo_lex_pl</c>), which is
    /// how pl_scanner.c runs it; or its hash. Keyword tokens are named <c>K_WORD</c>. <see cref="LexRow.Base"/> is null.
    /// </summary>
    public async Task<IReadOnlyList<LexRow>> LexPlpgsqlAsync(
        IReadOnlyList<OracleInput> inputs, bool full = true, string backslashQuote = "safe_encoding", CancellationToken cancellationToken = default)
    {
        List<object> rows = await RunBatchesAsync(
            OracleVariant.Oracle, inputs, path => ["lexpl", path, full ? "full" : "hash", backslashQuote], 3, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(static row => row is string?[] f
                ? new LexRow(CopyText.Int(f[0]), CopyText.Int(f[1]), f[2], null)
                : new LexRow(((OracleCrash)row).Index, 0, null, null) { Crash = (OracleCrash)row }),
        ];
    }

    /// <summary>
    /// Parses every input on the trace build. The rows carry the canonical traces, or with <paramref name="endOnly"/>
    /// only each trace's last line, which says where and why parsing ended.
    /// </summary>
    public async Task<IReadOnlyList<TraceRow>> TraceAsync(
        IReadOnlyList<OracleInput> inputs, string backslashQuote = "safe_encoding", bool endOnly = false, CancellationToken cancellationToken = default)
    {
        List<object> rows = await RunBatchesAsync(
            OracleVariant.Trace, inputs, path => ["trace", path, backslashQuote, endOnly ? "end" : "full"], 8, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(static row => row is string?[] f
                ? new TraceRow(CopyText.Int(f[0]), CopyText.Int(f[1]), CopyText.NullableBool(f[2]), f[3], CopyText.NullableInt(f[4]), CopyText.NullableInt(f[5]), f[6], f[7])
                : new TraceRow(((OracleCrash)row).Index, 0, null, null, null, null, null, null) { Crash = (OracleCrash)row }),
        ];
    }

    /// <summary>
    /// <c>pgo_bench</c>: how fast PostgreSQL's <c>raw_parser</c> runs over the inputs, all in one batch and one
    /// backend, after a warm-up pass.
    /// </summary>
    public async Task<BenchRow> BenchAsync(IReadOnlyList<OracleInput> inputs, int passes, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_workDirectory);
        string path = Path.Combine(_workDirectory, $"b{Interlocked.Increment(ref _batchNumber):D5}.pgob");
        await using (FileStream file = File.Create(path))
        {
            BatchFormat.Write(file, inputs, 0);
        }

        try
        {
            await using IAsyncDisposable run = await Host.BeginRunAsync(OracleVariant.Oracle, cancellationToken).ConfigureAwait(false);
            using var output = new MemoryStream();
            OracleRunResult result = await Host.RunAsync(
                "oracle.sh", OracleVariant.Oracle, ["bench", Host.ToOraclePath(path), passes.ToString(CultureInfo.InvariantCulture)], output, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new OracleCallException("bench", result);
            }

            string?[] f = CopyText.Read(output.GetBuffer().AsSpan(0, (int)output.Length)).Single();
            return new BenchRow(
                CopyText.Int(f[0]), long.Parse(f[1]!, CultureInfo.InvariantCulture), CopyText.Int(f[2]), long.Parse(f[3]!, CultureInfo.InvariantCulture),
                long.Parse(f[4]!, CultureInfo.InvariantCulture), double.Parse(f[5]!, CultureInfo.InvariantCulture), double.Parse(f[6]!, CultureInfo.InvariantCulture));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Fetches a grammar artefact of the oracle build (gram.y, gram.c, gram.h, gram.output, kwlist.h, BUILDINFO).</summary>
    public async Task<byte[]> GetArtifactAsync(string name, OracleVariant variant = OracleVariant.Oracle, CancellationToken cancellationToken = default)
    {
        using var output = new MemoryStream();
        OracleRunResult result = await Host.RunAsync("oracle.sh", variant, ["artifact", name], output, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? output.ToArray() : throw new OracleCallException("artifact " + name, result);
    }

    /// <summary>Runs an <c>oracle.sh</c> command that prints text, such as <c>stamp</c> or <c>info</c>.</summary>
    public async Task<string> GetTextAsync(OracleVariant variant, IReadOnlyList<string> command, CancellationToken cancellationToken = default)
    {
        using var output = new MemoryStream();
        OracleRunResult result = await Host.RunAsync("oracle.sh", variant, command, output, cancellationToken).ConfigureAwait(false);
        return result.ExitCode switch
        {
            0 => BatchFormat.StrictUtf8.GetString(output.GetBuffer().AsSpan(0, (int)output.Length)),
            4 or 5 => throw new OracleUnavailableException(result.ExitCode, result.StandardError),
            _ => throw new OracleCallException(string.Join(' ', command), result),
        };
    }

    /// <summary>
    /// What heads every golden file: the build's commit, PostgreSQL's version, and the versions of the module, bison
    /// and flex. Fails if a build is not at the pinned commit (oracle.md 3.4, stamp check).
    /// </summary>
    public async Task<PgoStamp> GetStampAsync(IReadOnlyList<OracleVariant> variants, CancellationToken cancellationToken = default)
    {
        string pinned = File.ReadAllText(Path.Combine(RepoRoot, "vendor", "postgresql", "PG_COMMIT")).Trim();
        PgoStamp? stamp = null;
        foreach (OracleVariant variant in variants)
        {
            string name = OracleHostBase.VariantName(variant);
            Dictionary<string, string> build = (await GetTextAsync(variant, ["stamp"], cancellationToken).ConfigureAwait(false))
                .Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(static part => part.Split('=', 2))
                .Where(static pair => pair.Length == 2)
                .ToDictionary(static pair => pair[0], static pair => pair[1], StringComparer.Ordinal);
            if (build.GetValueOrDefault("pg") != pinned)
            {
                throw new OracleCallException(
                    $"The {name} build is at {build.GetValueOrDefault("pg")}, not at the pinned commit {pinned}. Run `OracleRunner oracle build --variant all`.");
            }

            string[] info = (await GetTextAsync(variant, ["info"], cancellationToken).ConfigureAwait(false)).Trim().Split('|');
            if (info.Length != 2)
            {
                throw new OracleCallException($"oracle.sh info of the {name} build printed '{string.Join('|', info)}'.");
            }

            var current = new PgoStamp($"REL_19_STABLE {pinned} ({info[0]})", $"pg_parse_oracle {info[1]} bison {build["bison"]} flex {build["flex"]}");
            if (stamp is not null && stamp != current)
            {
                throw new OracleCallException($"The builds differ: '{stamp.Pg}; {stamp.Oracle}' and, for {name}, '{current.Pg}; {current.Oracle}'.");
            }

            stamp = current;
        }

        return stamp ?? throw new ArgumentException("No variant was named.", nameof(variants));
    }

    /// <summary>Each element is the row's fields (<c>string?[]</c>), or the <see cref="OracleCrash"/> of a record that kills the backend.</summary>
    private async Task<List<object>> RunBatchesAsync(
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
        var call = new Call(variant, inputs, arguments, columns);
        var results = new List<object>?[batches.Count];
        var failed = new ConcurrentBag<int>();
        bool connectionLost = false;
        await using IAsyncDisposable run = await Host.BeginRunAsync(variant, cancellationToken).ConfigureAwait(false);
        await Parallel.ForEachAsync(
            Enumerable.Range(0, batches.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                // After a lost connection nothing new is dispatched: a crash takes every session with it, so the
                // batches still in flight fail too, and none of these failures says anything about its batch.
                if (Volatile.Read(ref connectionLost))
                {
                    failed.Add(index);
                    return;
                }

                (List<object>? rows, _) = await RunBatchAsync(call, batches[index].First, batches[index].Count, token).ConfigureAwait(false);
                if (rows is null)
                {
                    Volatile.Write(ref connectionLost, true);
                    failed.Add(index);
                }
                else
                {
                    results[index] = rows;
                }
            }).ConfigureAwait(false);

        if (connectionLost)
        {
            LostConnections++;
            foreach (int index in failed.Order())
            {
                results[index] = await RunSeriallyAsync(call, batches[index].First, batches[index].Count, cancellationToken).ConfigureAwait(false);
            }
        }

        var all = new List<object>(inputs.Count);
        foreach (List<object>? rows in results)
        {
            all.AddRange(rows!);
        }

        for (int i = 0; i < all.Count; i++)
        {
            int id = all[i] is string?[] fields ? CopyText.Int(fields[0]) : ((OracleCrash)all[i]).Index;
            if (id != i)
            {
                throw new InvalidDataException($"The oracle returned record {id} where record {i} was expected.");
            }
        }

        return all;
    }

    /// <summary>
    /// The serial part of the crash protocol: wait for the server, run the records again, and halve them while
    /// the connection keeps getting lost. One record alone gets two attempts on fresh backends.
    /// </summary>
    private async Task<List<object>> RunSeriallyAsync(Call call, int first, int count, CancellationToken cancellationToken)
    {
        await WaitForServerAsync(call.Variant, cancellationToken).ConfigureAwait(false);
        (List<object>? rows, OracleRunResult result) = await RunBatchAsync(call, first, count, cancellationToken).ConfigureAwait(false);
        if (rows is not null)
        {
            return rows;
        }

        if (count > 1)
        {
            int half = count / 2;
            List<object> left = await RunSeriallyAsync(call, first, half, cancellationToken).ConfigureAwait(false);
            left.AddRange(await RunSeriallyAsync(call, first + half, count - half, cancellationToken).ConfigureAwait(false));
            return left;
        }

        await WaitForServerAsync(call.Variant, cancellationToken).ConfigureAwait(false);
        (rows, result) = await RunBatchAsync(call, first, 1, cancellationToken).ConfigureAwait(false);
        if (rows is not null)
        {
            return rows;
        }

        // Twice in isolation. It is a crash only if the postmaster says so about this backend.
        await WaitForServerAsync(call.Variant, cancellationToken).ConfigureAwait(false);
        int pid = result.BackendPid;
        string log = pid == 0
            ? ""
            : (await GetTextAsync(call.Variant, ["crashlog", pid.ToString(CultureInfo.InvariantCulture)], cancellationToken).ConfigureAwait(false)).Trim();
        if (!log.Contains("terminated by signal", StringComparison.Ordinal))
        {
            throw new OracleCallException(
                $"Record {first} of an oracle.sh {call.Arguments("…")[0]} call lost its connection twice in isolation, but the server log shows no "
                + $"terminated backend (PID {pid}): {result.StandardError.Trim()}");
        }

        return [new OracleCrash(first, pid, result.StandardError.Trim(), log)];
    }

    private async Task WaitForServerAsync(OracleVariant variant, CancellationToken cancellationToken)
    {
        // oracle.sh start polls pg_isready, which also waits out crash recovery.
        OracleRunResult result = await Host.RunAsync("oracle.sh", variant, ["start"], Stream.Null, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new OracleUnavailableException(result.ExitCode, result.StandardError);
        }
    }

    /// <summary>Runs one batch. The rows are null if the connection was lost during the query (exit code 2).</summary>
    private async Task<(List<object>? Rows, OracleRunResult Result)> RunBatchAsync(Call call, int first, int count, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_workDirectory, $"b{Interlocked.Increment(ref _batchNumber):D5}.pgob");
        await using (FileStream file = File.Create(path))
        {
            BatchFormat.Write(file, call.Inputs.Skip(first).Take(count), first);
        }

        string[] arguments = call.Arguments(Host.ToOraclePath(path));
        for (int attempt = 1; ; attempt++)
        {
            using var output = new MemoryStream();
            OracleRunResult result = await Host.RunAsync("oracle.sh", call.Variant, arguments, output, cancellationToken).ConfigureAwait(false);
            switch (result.ExitCode)
            {
                case 0:
                    List<string?[]> rows = CopyText.Read(output.GetBuffer().AsSpan(0, (int)output.Length));
                    if (rows.Count != count || rows.Any(row => row.Length != call.Columns))
                    {
                        throw new InvalidDataException($"oracle.sh {arguments[0]} returned {rows.Count} rows for {count} records, or rows without {call.Columns} columns.");
                    }

                    File.Delete(path);
                    return ([.. rows], result);
                case 2:
                    File.Delete(path);
                    return (null, result);
                case 3 or 64:
                    throw new OracleCallException(arguments[0], result);    // an SQL error or a wrong call: the tooling is broken
                case 4:
                    throw new OracleUnavailableException(result.ExitCode, result.StandardError);
                default:
                    // Cannot start or connect (5), or a code of wsl.exe itself: try again after starting the server.
                    if (attempt == InfrastructureAttempts)
                    {
                        throw new OracleCallException(arguments[0], result);
                    }

                    await WaitForServerAsync(call.Variant, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
    }

    private sealed record Call(OracleVariant Variant, IReadOnlyList<OracleInput> Inputs, Func<string, string[]> Arguments, int Columns);
}
