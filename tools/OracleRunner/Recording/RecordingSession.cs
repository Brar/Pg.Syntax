using System.Globalization;
using Pg.Syntax.Oracle.Commands;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Oracle.Recording;

/// <summary>What the commands that write golden files share: the client, the stamp check, the recorder and the store.</summary>
public sealed class RecordingSession
{
    private RecordingSession(OracleClient client, CorpusStore store)
    {
        Client = client;
        Store = store;
        Recorder = new Recorder(client);
    }

    public OracleClient Client { get; }

    public CorpusStore Store { get; }

    public Recorder Recorder { get; }

    public GeneratorSpecs Specs { get; } = new();

    /// <summary>The records that crashed their backend, with the evidence, for the run's output.</summary>
    public List<(string File, Recorded Record)> Crashes { get; } = [];

    /// <summary>Checks that the oracle and the trace build are at the pinned commit, and opens the store.</summary>
    public static async Task<RecordingSession> OpenAsync(CommandContext context)
    {
        var client = new OracleClient(context.Host, context.RepoRoot);
        PgoStamp stamp = await client.GetStampAsync([OracleVariant.Oracle, OracleVariant.Trace], context.CancellationToken).ConfigureAwait(false);
        return new RecordingSession(client, new CorpusStore(context.RepoRoot, stamp));
    }

    /// <summary>
    /// Records the inputs and writes them as one golden file. Inputs with the same id are recorded once, keeping
    /// the first origin; <paramref name="sortById"/> is for generated files (oracle.md 5.1, Ordering).
    /// </summary>
    public async Task<IReadOnlyList<Recorded>> WriteAsync(
        string relativePath, string source, IEnumerable<CorpusInput> inputs, bool sortById, CancellationToken cancellationToken, bool fullDumps = false)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        List<CorpusInput> distinct = [.. inputs.Where(input => seen.Add(input.Id))];
        if (sortById)
        {
            distinct.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        IReadOnlyList<Recorded> recorded = await Recorder.RecordAsync(distinct, cancellationToken).ConfigureAwait(false);
        if (fullDumps)
        {
            recorded = [.. recorded.Select(static r => r with { Record = r.Record with { CoreDump = r.CoreDump, BaseDump = r.BaseDump } })];
        }

        Store.Write(relativePath, source, recorded);
        Crashes.AddRange(recorded.Where(static r => r.Record.Outcome == PgoOutcome.Skip).Select(r => (relativePath, r)));
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{relativePath}: {recorded.Count} records ({recorded.Count(static r => r.Record.Outcome == PgoOutcome.Ok)} accepted, {recorded.Count(static r => r.Record.Outcome == PgoOutcome.Error)} errors, {recorded.Count(static r => r.Record.Outcome == PgoOutcome.Skip)} skipped)"));
        return recorded;
    }

    /// <summary>Writes the manifest and says what changed.</summary>
    public void Finish()
    {
        Store.Save();
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{Store.FilesWritten} file(s) written, {Store.FilesUnchanged} unchanged; stamp: {Store.Stamp.Pg}; {Store.Stamp.Oracle}"));
        if (Client.LostConnections > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The connection was lost {Client.LostConnections} time(s); the crash protocol ran."));
        }

        foreach ((string file, Recorded record) in Crashes)
        {
            Console.WriteLine($"SKIPPED {record.Record.Id} in {file} ({record.Record.SkipReason}): {record.Input.Origin}");
            if (record.Crash is { } crash)
            {
                Console.WriteLine($"    {crash.LogExcerpt}\n    {crash.StandardError.ReplaceLineEndings("\n    ")}");
            }
        }
    }
}
