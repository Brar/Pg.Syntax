using System.Globalization;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>record</c> and <c>verify</c> (oracle.md 5.4, 7.3): both ask the oracle again about inputs that the committed
/// golden files hold. <c>record</c> rewrites the files, which is what a change of the pin needs; <c>verify</c>
/// only compares, and fails on any difference.
/// </summary>
public static class RecordCommands
{
    /// <summary>Rewrites the golden files below <c>--source</c> (all by default) from the oracle's answers to their own inputs.</summary>
    public static async Task<int> RecordAsync(CommandContext context)
    {
        string prefix = context.Arguments.Option("source") ?? "";
        context.Arguments.End();
        RecordingSession session = await RecordingSession.OpenAsync(context);
        IReadOnlyList<string> paths = session.Store.List(prefix);
        if (paths.Count == 0)
        {
            throw new UsageException($"No golden file is below '{prefix}'.");
        }

        var files = new List<(string Path, PgoFile File, int First)>();
        var inputs = new List<CorpusInput>();
        foreach (string path in paths)
        {
            PgoFile file = session.Store.Read(path);
            files.Add((path, file, inputs.Count));
            inputs.AddRange(file.Records.Select(record => Input(record, session.Specs)));
        }

        IReadOnlyList<Recorded> recorded = await session.Recorder.RecordAsync(inputs, context.CancellationToken);
        int changedRecords = 0;
        foreach ((string path, PgoFile file, int first) in files)
        {
            List<Recorded> records = [.. Enumerable.Range(0, file.Records.Count).Select(i => WithDumps(recorded[first + i], file.Records[i]))];
            changedRecords += records.Where((r, i) => r.Record != file.Records[i]).Count();
            session.Store.Write(path, file.Source, records);
            session.Crashes.AddRange(records.Where(static r => r.Record.Outcome == PgoOutcome.Skip).Select(r => (path, r)));
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{inputs.Count} records of {files.Count} files recorded again; {changedRecords} changed"));
        session.Finish();
        return 0;
    }

    /// <summary>
    /// Records a random sample again and compares it with the committed files. Any difference fails: either
    /// PostgreSQL at the pinned commit no longer says what the files say, or a file was changed.
    /// </summary>
    public static async Task<int> VerifyAsync(CommandContext context)
    {
        bool all = context.Arguments.Flag("all");
        int sampleSize = int.Parse(context.Arguments.Option("sample") ?? "2000", NumberStyles.None, CultureInfo.InvariantCulture);
        // A new sample every day, and the same one all day, so that a failure can be repeated.
        int seed = int.Parse(context.Arguments.Option("seed") ?? (DateTime.UtcNow - DateTime.UnixEpoch).Days.ToString(CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture);
        context.Arguments.End();

        RecordingSession session = await RecordingSession.OpenAsync(context);
        if (session.Store.StaleFiles.Count > 0)
        {
            Console.Error.WriteLine("The golden files were recorded by another build than the one that is installed; `OracleRunner record` rewrites them.");
            return 1;
        }

        var committed = new List<(string Path, PgoRecord Record)>();
        foreach (string path in session.Store.List())
        {
            committed.AddRange(session.Store.Read(path).Records.Select(record => (path, record)));
        }

        if (!all && sampleSize < committed.Count)
        {
            var random = new Random(seed);
            random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(committed));
            committed.RemoveRange(sampleSize, committed.Count - sampleSize);
        }

        IReadOnlyList<Recorded> recorded = await session.Recorder.RecordAsync([.. committed.Select(item => Input(item.Record, session.Specs))], context.CancellationToken);
        int differences = 0;
        for (int i = 0; i < committed.Count; i++)
        {
            PgoRecord now = WithDumps(recorded[i], committed[i].Record).Record;
            if (now != committed[i].Record && differences++ < 20)
            {
                Console.WriteLine($"DIFFERENT {committed[i].Record.Id} in {committed[i].Path} ({committed[i].Record.Origin})");
                Console.WriteLine("  committed: " + Describe(committed[i].Record));
                Console.WriteLine("  oracle:    " + Describe(now));
            }
        }

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{committed.Count} records{(all ? "" : $" (sample, seed {seed})")} recorded again: {differences} differ from the committed files"));
        if (session.Client.LostConnections > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The connection was lost {session.Client.LostConnections} time(s); the crash protocol ran."));
        }

        return differences == 0 ? 0 : 1;
    }

    /// <summary>The input of a committed record.</summary>
    internal static CorpusInput Input(PgoRecord record, GeneratorSpecs specs) => record.Text is not null
        ? new CorpusInput(record.Text, record.Origin, record.Mode, record.BackslashQuote)
        : new CorpusInput(specs.Resolve(record.Origin).Text, record.Origin, record.Mode, record.BackslashQuote, isSpec: true);

    /// <summary>A file that holds full dumps (lexer.pgo) keeps holding them.</summary>
    private static Recorded WithDumps(Recorded recorded, PgoRecord committed) => committed.CoreDump is null
        ? recorded
        : recorded with { Record = recorded.Record with { CoreDump = recorded.CoreDump, BaseDump = recorded.BaseDump } };

    private static string Describe(PgoRecord record) => record.Outcome switch
    {
        PgoOutcome.Ok => $"ok {record.Statements}; lex {record.CoreHash} {record.BaseHash}; {record.Notices.Count} notices",
        PgoOutcome.Error => string.Create(CultureInfo.InvariantCulture, $"{record.SqlState} at {record.Position}: {record.Message} [{record.Source}]; lex {record.CoreHash} {record.BaseHash}; {record.Notices.Count} notices"),
        _ => "skip " + record.SkipReason,
    };
}
