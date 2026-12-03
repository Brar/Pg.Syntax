using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Pg.Syntax.Oracle;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Tests.Oracle;

/// <summary>
/// The driver's crash protocol (oracle.md 3.4) against a host that plays the oracle: a lost connection says nothing
/// about the batch, and only a record that kills a fresh backend twice, with the postmaster's log as evidence,
/// becomes a skip.
/// </summary>
public sealed class CrashProtocolTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pgsyntax-crash-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static OracleInput[] Inputs(int count, params int[] poisoned) =>
        [.. Enumerable.Range(0, count).Select(i => new OracleInput(poisoned.Contains(i) ? "POISON " + i.ToString(CultureInfo.InvariantCulture) : "SELECT " + i.ToString(CultureInfo.InvariantCulture)))];

    [Fact]
    public async Task Without_a_lost_connection_every_batch_runs_once()
    {
        var host = new FakeHost();
        var client = new OracleClient(host, _directory) { Parallelism = 4 };
        IReadOnlyList<ParseRow> rows = await client.ParseAsync(Inputs(12_000), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(12_000, rows.Count);
        Assert.All(rows, static row => Assert.True(row.Ok));
        Assert.Equal(3, host.Calls("parse"));       // 5,000 records per batch
        Assert.Equal(0, client.LostConnections);
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.pgob", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_record_that_kills_the_backend_twice_in_isolation_is_a_crash_and_all_others_are_answered()
    {
        var host = new FakeHost();
        var client = new OracleClient(host, _directory) { Parallelism = 4 };
        IReadOnlyList<ParseRow> rows = await client.ParseAsync(Inputs(12_000, 7_777), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(12_000, rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            Assert.Equal(i, rows[i].Id);
            Assert.Equal(i == 7_777 ? null : true, rows[i].Ok);
        }

        OracleCrash crash = Assert.IsType<OracleCrash>(rows[7_777].Crash);
        Assert.Equal(7_777, crash.Index);
        Assert.Contains("terminated by signal 11", crash.LogExcerpt, StringComparison.Ordinal);
        Assert.Contains($"(PID {crash.BackendPid})", crash.LogExcerpt, StringComparison.Ordinal);
        Assert.Equal(1, client.LostConnections);

        // The poisoned record ran alone twice, and the server was asked to be ready before every serial attempt.
        Assert.Equal(2, host.SingleRecordCalls("POISON 7777"));
        Assert.True(host.Calls("start") >= 3);
    }

    [Fact]
    public async Task Two_crashing_records_in_one_batch_are_both_found()
    {
        var host = new FakeHost();
        var client = new OracleClient(host, _directory) { Parallelism = 2 };
        IReadOnlyList<LexRow> rows = await client.LexAsync(Inputs(300, 10, 299), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([10, 299], rows.Where(static row => row.Crash is not null).Select(static row => row.Id));
        Assert.Equal(298, rows.Count(static row => row.Core is not null));
    }

    [Fact]
    public async Task A_connection_lost_for_another_reason_costs_nothing()
    {
        // The first call fails as if another session's crash had taken this one along.
        var host = new FakeHost { FailFirstBatchCalls = 1 };
        var client = new OracleClient(host, _directory) { Parallelism = 1 };
        IReadOnlyList<ParseRow> rows = await client.ParseAsync(Inputs(50), cancellationToken: TestContext.Current.CancellationToken);

        Assert.All(rows, static row => Assert.True(row.Ok));
        Assert.Equal(1, client.LostConnections);
        Assert.Equal(2, host.Calls("parse"));
    }

    [Fact]
    public async Task Without_evidence_in_the_server_log_a_lost_connection_is_a_failure_not_a_skip()
    {
        var host = new FakeHost { LogsCrashes = false };
        var client = new OracleClient(host, _directory);
        OracleCallException e = await Assert.ThrowsAsync<OracleCallException>(
            () => client.ParseAsync(Inputs(20, 3), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("lost its connection twice in isolation", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Infrastructure_failures_are_retried_a_bounded_number_of_times_and_sql_errors_never()
    {
        var flaky = new FakeHost { ExitCodes = new Queue<int>([5, 1]) };
        IReadOnlyList<ParseRow> rows = await new OracleClient(flaky, _directory).ParseAsync(Inputs(5), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(5, rows.Count);
        Assert.Equal(3, flaky.Calls("parse"));

        var down = new FakeHost { ExitCodes = new Queue<int>([5, 5, 5, 5]) };
        await Assert.ThrowsAsync<OracleCallException>(() => new OracleClient(down, _directory).ParseAsync(Inputs(5), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(3, down.Calls("parse"));

        var broken = new FakeHost { ExitCodes = new Queue<int>([3]) };
        await Assert.ThrowsAsync<OracleCallException>(() => new OracleClient(broken, _directory).ParseAsync(Inputs(5), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(1, broken.Calls("parse"));

        var notBuilt = new FakeHost { ExitCodes = new Queue<int>([4]) };
        await Assert.ThrowsAsync<OracleUnavailableException>(() => new OracleClient(notBuilt, _directory).ParseAsync(Inputs(5), cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>Plays <c>oracle.sh</c>: answers every record, except that a record starting with POISON kills the "backend".</summary>
    private sealed class FakeHost : IOracleHost
    {
        private readonly Lock _lock = new();
        private readonly List<(string Command, string[] Texts)> _calls = [];
        private readonly HashSet<int> _crashedPids = [];
        private int _nextPid = 1000;
        private int _batchCalls;

        public bool LogsCrashes { get; init; } = true;

        public int FailFirstBatchCalls { get; init; }

        /// <summary>Exit codes to answer the next batch calls with, before any real answer.</summary>
        public Queue<int> ExitCodes { get; init; } = new();

        public int Calls(string command)
        {
            lock (_lock)
            {
                return _calls.Count(call => call.Command == command);
            }
        }

        public int SingleRecordCalls(string text)
        {
            lock (_lock)
            {
                return _calls.Count(call => call.Texts is [string single] && single == text);
            }
        }

        public string ToOraclePath(string localPath) => localPath;

        public Task<IAsyncDisposable> BeginRunAsync(OracleVariant variant, CancellationToken cancellationToken) => Task.FromResult<IAsyncDisposable>(new Nothing());

        public Task<OracleRunResult> RunAsync(string script, OracleVariant variant, IReadOnlyList<string> arguments, Stream standardOutput, CancellationToken cancellationToken)
        {
            Assert.Equal("oracle.sh", script);
            lock (_lock)
            {
                switch (arguments[0])
                {
                    case "start":
                        _calls.Add(("start", []));
                        return Task.FromResult(new OracleRunResult(0, ""));
                    case "crashlog":
                        int asked = int.Parse(arguments[1], CultureInfo.InvariantCulture);
                        if (LogsCrashes && _crashedPids.Contains(asked))
                        {
                            standardOutput.Write(Encoding.UTF8.GetBytes($"2026-12-03 10:00:00.000 UTC [1] LOG:  server process (PID {asked}) was terminated by signal 11: Segmentation fault\n"));
                        }

                        return Task.FromResult(new OracleRunResult(0, ""));
                }

                (int Id, string Text)[] records = ReadBatch(File.ReadAllBytes(arguments[1]));
                _calls.Add((arguments[0], [.. records.Select(static record => record.Text)]));
                int pid = _nextPid++;
                string stderr = $"pgo-backend-pid {pid}\n";
                if (ExitCodes.TryDequeue(out int exitCode))
                {
                    return Task.FromResult(new OracleRunResult(exitCode, exitCode == 5 ? "cannot connect" : stderr));
                }

                if (++_batchCalls <= FailFirstBatchCalls || records.Any(static record => record.Text.StartsWith("POISON", StringComparison.Ordinal)))
                {
                    _crashedPids.Add(pid);
                    return Task.FromResult(new OracleRunResult(2, stderr + "psql: error: connection to server was lost\n"));
                }

                var output = new StringBuilder();
                foreach ((int id, _) in records)
                {
                    output.Append(CultureInfo.InvariantCulture, $"{id}\t0\t");
                    output.Append(arguments[0] == "lex" ? "CORE\tBASE\n" : "t\t\\N\t\\N\t0\t\\N\t\\N\t\\N\t\\N\t\\N\tSELECT|0|8\t\\N\t\\N\n");
                }

                standardOutput.Write(Encoding.UTF8.GetBytes(output.ToString()));
                return Task.FromResult(new OracleRunResult(0, stderr));
            }
        }

        private static (int Id, string Text)[] ReadBatch(ReadOnlySpan<byte> batch)
        {
            Assert.True(batch.StartsWith("PGOB1\0\0\0"u8));
            var records = new List<(int, string)>();
            for (int position = 8; position < batch.Length;)
            {
                int id = BinaryPrimitives.ReadInt32LittleEndian(batch[position..]);
                int length = BinaryPrimitives.ReadInt32LittleEndian(batch[(position + 8)..]);
                records.Add((id, Encoding.UTF8.GetString(batch.Slice(position + 12, length))));
                position += 12 + length;
            }

            return [.. records];
        }

        private sealed class Nothing : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
