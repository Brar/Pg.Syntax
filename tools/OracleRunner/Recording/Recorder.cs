using System.Globalization;
using System.Text;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Recording;

/// <summary>One input of a corpus source, before the oracle has seen it.</summary>
/// <param name="origin">Where it comes from; for a spec input, the generator spec that rebuilds the text.</param>
/// <param name="isSpec">
/// The golden file keeps only the id and the origin, which must be a generator spec: the input is too large to store.
/// </param>
public sealed class CorpusInput(
    string text, string origin, RawParseMode mode = RawParseMode.Default, BackslashQuote backslashQuote = BackslashQuote.Profile, bool isSpec = false)
{
    public string Text { get; } = text;

    public string Origin { get; } = origin;

    public RawParseMode Mode { get; } = mode;

    public BackslashQuote BackslashQuote { get; } = backslashQuote;

    public bool IsSpec { get; } = isSpec;

    public string Id { get; } = PgoId.Compute(mode, backslashQuote, text);
}

/// <summary>A recorded input: the golden record, and what only triage and the generators need.</summary>
/// <param name="ErrorSource"><c>file:line function</c> of the error; it goes to the uncommitted sidecar.</param>
/// <param name="End">Where the trace build stopped: state, lookahead and the rule whose action raised.</param>
/// <param name="CoreDump">The canonical dump of the core token stream, or null for a spec input.</param>
/// <param name="BaseDump">The same for the base stream, which is what bison reads.</param>
public sealed record Recorded(CorpusInput Input, PgoRecord Record, string? ErrorSource, TraceEnd? End, string? CoreDump, string? BaseDump)
{
    /// <summary>The evidence, if the input killed its backend and the record is a skip.</summary>
    public OracleCrash? Crash { get; init; }
}

/// <summary>The oracle contradicted itself: nothing may be written (oracle.md 5.4).</summary>
public sealed class OracleSelfCheckException(IReadOnlyList<string> failures)
    : Exception($"The oracle's answers fail {failures.Count} self-consistency check(s); nothing was written.\n  " + string.Join("\n  ", failures.Take(20)))
{
    public IReadOnlyList<string> Failures { get; } = failures;
}

/// <summary>
/// Runs inputs through the real oracle and turns the answers into golden records (oracle.md 5.1, 5.4). Every input
/// is parsed by the pristine build, lexed by both lexers, and parsed again by the trace build, whose outcome must
/// be the same and whose last trace line says which rule's action raised an error.
/// </summary>
public sealed class Recorder(OracleClient client)
{
    private const string SyntaxErrorAtOrNear = "syntax error at or near \"";
    private const string SyntaxErrorAtEnd = "syntax error at end of input";

    public OracleClient Client { get; } = client;

    /// <summary>Records the inputs, in their order. Throws <see cref="OracleSelfCheckException"/> if an answer cannot be right.</summary>
    public async Task<IReadOnlyList<Recorded>> RecordAsync(IReadOnlyList<CorpusInput> inputs, CancellationToken cancellationToken = default)
    {
        OracleInput[] oracleInputs = [.. inputs.Select(static input => new OracleInput(input.Text, input.Mode, input.BackslashQuote))];
        IReadOnlyList<ParseRow> parsed = await Client.ParseAsync(oracleInputs, cancellationToken: cancellationToken).ConfigureAwait(false);
        IReadOnlyList<TraceRow> traced = await Client.TraceAsync(oracleInputs, endOnly: true, cancellationToken: cancellationToken).ConfigureAwait(false);

        // Full dumps for everything that is stored as text; a spec input (megabytes of nesting) only gets hashes.
        int[] stored = [.. Enumerable.Range(0, inputs.Count).Where(i => !inputs[i].IsSpec)];
        int[] specs = [.. Enumerable.Range(0, inputs.Count).Where(i => inputs[i].IsSpec)];
        IReadOnlyList<LexRow> dumps = await Client.LexAsync([.. stored.Select(i => oracleInputs[i])], full: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        IReadOnlyList<LexRow> hashes = await Client.LexAsync([.. specs.Select(i => oracleInputs[i])], full: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        var lexed = new LexRow[inputs.Count];
        for (int i = 0; i < stored.Length; i++)
        {
            lexed[stored[i]] = dumps[i];
        }

        for (int i = 0; i < specs.Length; i++)
        {
            lexed[specs[i]] = hashes[i];
        }

        // The server's own hashes of a sample must be the hashes computed here from the full dumps.
        int[] sample = [.. stored.Take(64)];
        IReadOnlyList<LexRow> sampleHashes = await Client.LexAsync([.. sample.Select(i => oracleInputs[i])], full: false, cancellationToken: cancellationToken).ConfigureAwait(false);

        var failures = new List<string>();
        var result = new List<Recorded>(inputs.Count);
        for (int i = 0; i < inputs.Count; i++)
        {
            result.Add(Build(inputs[i], parsed[i], traced[i], lexed[i], failures));
        }

        for (int i = 0; i < sample.Length; i++)
        {
            PgoRecord record = result[sample[i]].Record;
            if (record.Outcome != PgoOutcome.Skip && (sampleHashes[i].Core != record.CoreHash || sampleHashes[i].Base != record.BaseHash))
            {
                failures.Add($"{record.Id}: the server hashes its dumps to {sampleHashes[i].Core} {sampleHashes[i].Base}, the runner to {record.CoreHash} {record.BaseHash}");
            }
        }

        return failures.Count == 0 ? result : throw new OracleSelfCheckException(failures);
    }

    private static Recorded Build(CorpusInput input, ParseRow parse, TraceRow trace, LexRow lex, List<string> failures)
    {
        string id = input.Id;
        if (parse.Crash is not null || trace.Crash is not null || lex.Crash is not null)
        {
            // No expectation: the input kills the backend. The evidence goes to the run's output, not into the file,
            // because it names process ids and times.
            return new Recorded(input, NewRecord(input, PgoOutcome.Skip) with { SkipReason = "crash" }, null, null, null, null)
            {
                Crash = parse.Crash ?? trace.Crash ?? lex.Crash,
            };
        }

        if (parse.Ok is null)
        {
            failures.Add($"{id}: the oracle did not parse the record ({parse.Message}); such an input must not reach the recorder");
            return new Recorded(input, NewRecord(input, PgoOutcome.Skip) with { SkipReason = "invalid" }, null, null, null, null);
        }

        if (parse.InternalPos is not (null or 0))
        {
            failures.Add($"{id}: internalpos is {parse.InternalPos}; an error-context callback moved the cursor position");
        }

        if (trace.Ok != parse.Ok || trace.SqlState != parse.SqlState || trace.CursorPos != parse.CursorPos || trace.Message != parse.Message)
        {
            failures.Add($"{id}: the trace build says {Outcome(trace.Ok, trace.SqlState, trace.CursorPos, trace.Message)}, the oracle {Outcome(parse.Ok, parse.SqlState, parse.CursorPos, parse.Message)}");
        }

        TraceEnd? end = TraceEnd.Parse(trace.Trace);
        string? coreHash, baseHash, coreDump = null, baseDump = null;
        if (input.IsSpec)
        {
            (coreHash, baseHash) = (lex.Core, lex.Base);
        }
        else
        {
            (coreDump, baseDump) = (lex.Core!, lex.Base!);
            (coreHash, baseHash) = (PgoId.Hash16(coreDump), PgoId.Hash16(baseDump));
            CheckPositions(input, parse, baseDump, failures);
        }

        PgoRecord record = NewRecord(input, parse.Ok.Value ? PgoOutcome.Ok : PgoOutcome.Error) with
        {
            Notices = [.. LexerDump.Parse(parse.Notices ?? "").Events.Select(static e => new PgoNotice(e.Event.Level, e.Event.SqlState, e.Event.CursorPos, PgoText.From(e.Event.Message)))],
            CoreHash = coreHash,
            BaseHash = baseHash,
        };
        if (parse.Ok.Value)
        {
            return new Recorded(input, record with { Statements = parse.Statements }, null, end, coreDump, baseDump);
        }

        // errsource is "file:line function". The file and the line move with every edit of gram.y or scan.l, so the
        // golden file keeps the function, and the rule if an action was running.
        string? function = parse.ErrorSource is { } source && source.AsSpan().LastIndexOf(' ') is >= 0 and int space ? source[(space + 1)..] : parse.ErrorSource;
        record = record with
        {
            SqlState = parse.SqlState,
            Position = parse.CursorPos ?? 0,
            Message = PgoText.From(parse.Message ?? ""),
            Detail = parse.Detail is null ? null : PgoText.From(parse.Detail),
            Hint = parse.Hint is null ? null : PgoText.From(parse.Hint),
            Source = end is { RaisingRule: > 0 } raised ? string.Create(CultureInfo.InvariantCulture, $"{function} r{raised.RaisingRule}") : function,
        };
        return new Recorded(input, record, parse.ErrorSource, end, coreDump, baseDump);
    }

    private static PgoRecord NewRecord(CorpusInput input, PgoOutcome outcome) => new()
    {
        Id = input.Id,
        Mode = input.Mode,
        BackslashQuote = input.BackslashQuote,
        Text = input.IsSpec ? null : input.Text,
        Origin = input.Origin,
        Outcome = outcome,
    };

    private static string Outcome(bool? ok, string? sqlState, int? position, string? message) =>
        ok == true ? "ok" : string.Create(CultureInfo.InvariantCulture, $"{sqlState} at {position}: {message}");

    /// <summary>
    /// The checks of oracle.md 5.4 that need the token stream: a syntax error points at the start of a token of the
    /// base stream, and statements begin and end at token boundaries. They catch a wrong position mapping in the module.
    /// </summary>
    private static void CheckPositions(CorpusInput input, ParseRow parse, string baseDump, List<string> failures)
    {
        LexerDump tokens = LexerDump.Parse(baseDump);
        var starts = new HashSet<int>(tokens.Tokens.Select(static token => token.Start));
        if (parse.Ok == false && parse.Message is { } message
            && (message.StartsWith(SyntaxErrorAtOrNear, StringComparison.Ordinal) || message == SyntaxErrorAtEnd)
            && !starts.Contains((parse.CursorPos ?? 0) - 1))
        {
            failures.Add($"{input.Id}: '{message}' at {parse.CursorPos}, where no token of the base stream starts");
        }

        if (parse.Ok != true || string.IsNullOrEmpty(parse.Statements))
        {
            return;
        }

        int length = CodePoints(input.Text);
        foreach (string statement in parse.Statements.Split(';'))
        {
            string[] fields = statement.Split('|');
            if (fields.Length != 3
                || !int.TryParse(fields[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int start)
                || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int end))
            {
                failures.Add($"{input.Id}: '{statement}' is no TAG|start|end");
                continue;
            }

            // A statement without any token has no location: bison gives an empty production the location -1,
            // and the empty PL/pgSQL expression is such a statement.
            if (start == -1 && tokens.Tokens.Count == 1)
            {
                continue;
            }

            if (!starts.Contains(start) || (end != length && !starts.Contains(end)) || end < start)
            {
                failures.Add($"{input.Id}: the statement {statement} does not start at a token and end at a token or at the end of the text ({length})");
            }
        }
    }

    private static int CodePoints(string text)
    {
        int count = 0;
        foreach (Rune unused in text.EnumerateRunes())
        {
            count++;
        }

        return count;
    }
}
