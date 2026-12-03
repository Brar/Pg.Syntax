using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Pg.Syntax.Oracle.Extraction;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>vectors</c>: records every test vector of the normative documents on the real oracle (plan, M0 step 6) as
/// <c>vectors.pgo</c>, and the lexer vectors with their full token dumps as <c>lexer.pgo</c>. It also compares
/// what each document expects with what PostgreSQL says and writes the differences to
/// <c>artifacts/oracle/vectors-report.md</c>: where they disagree, the document is wrong.
/// </summary>
public static partial class VectorsCommand
{
    [GeneratedRegex(@"(?:position|pos\.?|cursorpos|at offset|char|character)\s+(?<n>\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PositionMention();

    [GeneratedRegex(@"(?<![\w'""])(?<code>(?=[0-9A-Z]*\d)(?=\d|[A-Z]{1,2}\d|\d[A-Z])[0-9A-Z]{5})(?![\w'""])", RegexOptions.CultureInvariant)]
    private static partial Regex SqlStateMention();

    /// <summary>A lexer vector's error: <c>ERROR 42601 «message» pos 8</c>, <c>pos —</c> for none.</summary>
    [GeneratedRegex(@"ERROR (?<state>[0-9A-Z]{5}) «(?<message>.*?)» pos (?<pos>\d+|—)", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex LexerError();

    [GeneratedRegex(@"(?<level>NOTICE|WARNING) (?<state>[0-9A-Z]{5}) «(?<message>.*?)»", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex NoticeExpectation();

    /// <summary>An oracle vector's error: <c>ERROR 42601, cursorpos 14: message.</c></summary>
    [GeneratedRegex(@"^ERROR (?<state>[0-9A-Z]{5}), (?:cursorpos (?<pos>\d+)|no cursor position(?: \(cursorpos 0\))?): (?<rest>.*)$", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex OracleError();

    /// <summary>One token of a lexer vector: <c>KIND⟦text⟧=value</c>, both parts optional.</summary>
    [GeneratedRegex(@"\G\s*(?<kind>'(?:[^']|'')'|[A-Za-z_$][A-Za-z_0-9]*)(?:⟦(?<text>.*?)⟧)?(?:=(?:«(?<quoted>.*?)»|(?<value>[^ ]+)))?(?:\(pos \d+\))?", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ExpectedToken();

    public static async Task<int> RunAsync(CommandContext context)
    {
        context.Arguments.End();
        List<DocVector> vectors = DocVectors.Read(context.RepoRoot);
        RecordingSession session = await RecordingSession.OpenAsync(context);

        // One record per distinct input; its origin names every vector that uses it.
        var byId = new Dictionary<string, (CorpusInput Input, List<DocVector> Vectors)>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (DocVector vector in vectors.Where(static vector => vector.Text is not null))
        {
            var probe = new CorpusInput(vector.Text!, vector.Id, vector.Mode, vector.BackslashQuote);
            if (!byId.TryGetValue(probe.Id, out (CorpusInput Input, List<DocVector> Vectors) entry))
            {
                byId.Add(probe.Id, entry = (probe, []));
                order.Add(probe.Id);
            }

            entry.Vectors.Add(vector);
        }

        CorpusInput Final(string id)
        {
            (CorpusInput input, List<DocVector> users) = byId[id];
            string names = string.Join(", ", users.Select(static user => user.Id));
            return users[0].Spec is { } spec
                ? new CorpusInput(input.Text, spec + GeneratorSpecs.LabelSeparator + names, input.Mode, input.BackslashQuote, isSpec: true)
                : new CorpusInput(input.Text, names, input.Mode, input.BackslashQuote);
        }

        IReadOnlyList<Recorded> all = await session.WriteAsync("vectors.pgo", "vectors", order.Select(Final), sortById: false, context.CancellationToken);
        var lexerIds = order.Where(id => byId[id].Vectors.Any(static vector => vector.Id.StartsWith("LV-", StringComparison.Ordinal)));
        await session.WriteAsync("lexer.pgo", "lexer", lexerIds.Select(Final), sortById: false, context.CancellationToken, fullDumps: true);
        session.Finish();

        // The comparison of the documents with the oracle.
        var recorded = all.ToDictionary(static r => r.Record.Id, StringComparer.Ordinal);
        var report = new StringBuilder();
        var counts = new SortedDictionary<string, (int Vectors, int Agree, int Differ, int NoInput)>(StringComparer.Ordinal);
        var findings = new List<string>();
        foreach (DocVector vector in vectors)
        {
            string family = vector.Id[..vector.Id.IndexOf('-', StringComparison.Ordinal)];
            (int total, int agree, int differ, int noInput) = counts.GetValueOrDefault(family);
            if (vector.Text is null)
            {
                counts[family] = (total + 1, agree, differ, noInput + 1);
                findings.Add($"- {vector.Id} ({vector.Document}:{vector.Line}): no oracle input: {vector.Problem}");
                continue;
            }

            Recorded r = recorded[PgoId.Compute(vector.Mode, vector.BackslashQuote, vector.Text)];
            List<string> differences = family switch
            {
                "T" => CompareProse(vector.Expected["accept: ".Length..], vector.Expected.StartsWith("accept", StringComparison.Ordinal), r, strict: true),
                "LV" => CompareLexer(vector, r),
                "OV" => CompareOracleVector(vector.Expected, r),
                _ => CompareProse(vector.Expected, vector.Expected.StartsWith("Accepted", StringComparison.Ordinal) ? true : null, r, strict: false),
            };
            counts[family] = differences.Count == 0 ? (total + 1, agree + 1, differ, noInput) : (total + 1, agree, differ + 1, noInput);
            if (differences.Count > 0)
            {
                findings.Add($"- **{vector.Id}** ({vector.Document}:{vector.Line}) `{Shorten(vector.Text)}`\n  - document: {vector.Expected}\n  - oracle: {Describe(r)}\n" + string.Concat(differences.Select(static d => $"  - {d}\n")).TrimEnd('\n'));
            }
        }

        report.Append("# Test vectors of the documents against the oracle\n\n");
        report.Append(CultureInfo.InvariantCulture, $"Stamp: {session.Store.Stamp.Pg}\n\n| Family | Vectors | Agree | Differ | No oracle input |\n|---|---|---|---|---|\n");
        foreach ((string family, (int total, int agree, int differ, int noInput)) in counts)
        {
            report.Append(CultureInfo.InvariantCulture, $"| {family} | {total} | {agree} | {differ} | {noInput} |\n");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{family}: {total} vectors, {agree} agree, {differ} differ, {noInput} without oracle input"));
        }

        report.Append('\n').AppendJoin('\n', findings).Append('\n');
        string path = Path.Combine(context.RepoRoot, "artifacts", "oracle", "vectors-report.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, report.ToString(), new UTF8Encoding(false));
        Console.WriteLine("report: " + path);
        return 0;
    }

    private static string Shorten(string text) => text.Length <= 120 ? text.Replace("\n", "⏎", StringComparison.Ordinal) : text[..100].Replace("\n", "⏎", StringComparison.Ordinal) + string.Create(CultureInfo.InvariantCulture, $"… ({text.Length} characters)");

    private static string Describe(Recorded r)
    {
        PgoRecord record = r.Record;
        string notices = string.Concat(record.Notices.Select(static n => string.Create(CultureInfo.InvariantCulture, $"; {n.Level} {n.SqlState} at {n.Position}: {n.Message}")));
        return record.Outcome switch
        {
            PgoOutcome.Ok => "accepted (" + record.Statements + ")" + notices,
            PgoOutcome.Error => string.Create(CultureInfo.InvariantCulture, $"ERROR {record.SqlState} at {record.Position}: {record.Message}")
                + (record.Detail is { } detail ? " DETAIL: " + detail : "") + (record.Hint is { } hint ? " HINT: " + hint : "") + $" [{r.ErrorSource}]" + notices,
            _ => "skipped: " + record.SkipReason,
        };
    }

    /// <summary>
    /// An expectation written as a sentence: the outcome must be the oracle's, and where the sentence names a
    /// position, an SQLSTATE or the message, they must be the oracle's too.
    /// </summary>
    private static List<string> CompareProse(string expected, bool? accepted, Recorded r, bool strict)
    {
        var differences = new List<string>();
        PgoRecord record = r.Record;
        if (accepted is bool expectAccept && expectAccept != (record.Outcome == PgoOutcome.Ok))
        {
            differences.Add(expectAccept ? "OUTCOME: the document accepts, PostgreSQL rejects" : "OUTCOME: the document rejects, PostgreSQL accepts");
            return differences;
        }

        if (record.Outcome != PgoOutcome.Error || (accepted is null && !strict && !expected.Contains("rror", StringComparison.Ordinal)))
        {
            return differences;
        }

        string message = Normalize(record.Message!.Value.Value);
        int[] positions = [.. PositionMention().Matches(expected).Select(static m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture))];
        bool positionNamed = positions.Contains(record.Position);
        if (positions.Length > 0 && !positionNamed)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"POSITION: the document says {string.Join(" or ", positions)}, PostgreSQL {record.Position}"));
        }

        // The message; for a syntax error the token it names is enough ("syntax error at the second 'ARRAY'").
        string normalized = Normalize(expected);
        bool named = normalized.Contains(message, StringComparison.OrdinalIgnoreCase)
            || (message.StartsWith("syntax error at or near ", StringComparison.Ordinal) && normalized.Contains(message["syntax error at or near ".Length..], StringComparison.Ordinal))
            || (message.EndsWith("at end of input", StringComparison.Ordinal) && normalized.Contains("end of input", StringComparison.Ordinal));

        // A sentence may name other SQLSTATEs, for the error that does not happen. So they are only compared where
        // the sentence does not name the message.
        string[] states = [.. SqlStateMention().Matches(expected).Select(static m => m.Groups["code"].Value)];
        if (!named && states.Length > 0 && !states.Contains(record.SqlState))
        {
            differences.Add($"SQLSTATE: the document says {string.Join(" or ", states)}, PostgreSQL {record.SqlState}");
        }

        if (!named && !positionNamed && strict)
        {
            differences.Add("MESSAGE: the document names neither PostgreSQL's message nor its position");
        }

        return differences;

        // Markdown escapes, and either kind of quote around a token.
        static string Normalize(string text) => text.Replace("\\*", "*", StringComparison.Ordinal).Replace("\\<", "<", StringComparison.Ordinal)
            .Replace("\\_", "_", StringComparison.Ordinal).Replace('\'', '"').Replace('’', '"');
    }

    private static List<string> CompareOracleVector(string expected, Recorded r)
    {
        var differences = new List<string>();
        PgoRecord record = r.Record;
        if (expected.StartsWith("Accepted", StringComparison.Ordinal))
        {
            if (record.Outcome != PgoOutcome.Ok)
            {
                differences.Add("OUTCOME: the document accepts, PostgreSQL rejects");
            }

            return differences;
        }

        if (OracleError().Match(expected) is not { Success: true } error)
        {
            differences.Add("FORM: the expectation is neither 'Accepted' nor 'ERROR state, cursorpos n: message'");
            return differences;
        }

        int position = error.Groups["pos"].Success ? int.Parse(error.Groups["pos"].Value, CultureInfo.InvariantCulture) : 0;
        if (record.Outcome != PgoOutcome.Error || record.SqlState != error.Groups["state"].Value || record.Position != position
            || !error.Groups["rest"].Value.StartsWith(record.Message!.Value.Value, StringComparison.Ordinal))
        {
            differences.Add("ERROR: SQLSTATE, position or message differ");
        }

        return differences;
    }

    /// <summary>
    /// A lexer vector: an error must be the one of PostgreSQL's lexer (or, where no lexer error exists, of the
    /// parser); a token stream must be the stream of the core lexer, and after <c>⇒</c> of the filter.
    /// </summary>
    private static List<string> CompareLexer(DocVector vector, Recorded r)
    {
        var differences = new List<string>();
        LexerDump core = LexerDump.Parse(r.CoreDump ?? "");
        LexerDump filtered = LexerDump.Parse(r.BaseDump ?? "");
        string expected = DocVectors.Expand(vector.Expected);

        // One vector gives its expectation for two settings; the recorded input is the default one.
        const string DefaultOptions = "default options: ";
        if (expected.Contains(DefaultOptions, StringComparison.Ordinal))
        {
            int start = expected.IndexOf(DefaultOptions, StringComparison.Ordinal) + DefaultOptions.Length;
            int end = expected.IndexOf(". With ", start, StringComparison.Ordinal);
            if (r.Record.Outcome != PgoOutcome.Ok || !expected[start..(end < 0 ? expected.Length : end)].Contains("no error", StringComparison.Ordinal))
            {
                differences.Add("ERROR: the document expects no error under the default options");
            }

            return differences;
        }

        // "no error; NOTICE 42622 «…»": the notices must be PostgreSQL's.
        if (NoticeExpectation().Matches(expected) is { Count: > 0 } notices && !expected.Contains("ERROR", StringComparison.Ordinal))
        {
            foreach (Match notice in notices)
            {
                if (!r.Record.Notices.Any(n => n.Level == notice.Groups["level"].Value && n.SqlState == notice.Groups["state"].Value && n.Message.Value == notice.Groups["message"].Value))
                {
                    differences.Add($"NOTICE: PostgreSQL does not emit {notice.Value}");
                }
            }

            if (r.Record.Outcome != PgoOutcome.Ok)
            {
                differences.Add("ERROR: the document expects no error");
            }

            return differences;
        }

        if (LexerError().Match(expected) is { Success: true } error)
        {
            int position = error.Groups["pos"].Value == "—" ? 0 : int.Parse(error.Groups["pos"].Value, CultureInfo.InvariantCulture);
            (string State, int Position, string Message) wanted = (error.Groups["state"].Value, position, error.Groups["message"].Value);
            var actual = new List<(string, int, string)>();
            if (core.Error is { } coreError)
            {
                actual.Add((coreError.SqlState, coreError.CursorPos, coreError.Message));
            }

            if (filtered.Error is { } baseError)
            {
                actual.Add((baseError.SqlState, baseError.CursorPos, baseError.Message));
            }

            if (r.Record.Outcome == PgoOutcome.Error)
            {
                actual.Add((r.Record.SqlState!, r.Record.Position, r.Record.Message!.Value.Value));
            }

            if (!actual.Contains(wanted))
            {
                differences.Add("ERROR: PostgreSQL reports " + (actual.Count == 0 ? "no error" : string.Join(" / ", actual.Distinct().Select(static a => string.Create(CultureInfo.InvariantCulture, $"{a.Item1} «{a.Item3}» pos {a.Item2}")))));
            }

            int hintStart = expected.IndexOf("HINT «", StringComparison.Ordinal);
            if (hintStart >= 0)
            {
                string hint = expected[(hintStart + 6)..(hintStart + expected.AsSpan(hintStart).IndexOf('»'))];
                if (r.Record.Hint?.Value != hint)
                {
                    differences.Add($"HINT: PostgreSQL's hint is «{r.Record.Hint?.Value}»");
                }
            }

            return differences;
        }

        // [T12] tokens…  |  [T39] core: tokens… ⇒ tokens…  |  [T41] ⇒ tokens…
        string streams = expected is ['[', ..] ? expected[(expected.IndexOf(']', StringComparison.Ordinal) + 1)..] : expected;
        int arrow = streams.IndexOf('⇒', StringComparison.Ordinal);
        string coreExpected = (arrow < 0 ? streams : streams[..arrow]).Trim();
        coreExpected = coreExpected.StartsWith("core:", StringComparison.Ordinal) ? coreExpected[5..] : coreExpected;
        if (coreExpected.Trim().Length > 0)
        {
            CompareStream("core", coreExpected, core, vector.Text!, differences);
        }

        if (arrow >= 0)
        {
            CompareStream("filtered", streams[(arrow + 1)..], filtered, vector.Text!, differences);
        }

        return differences;
    }

    private static void CompareStream(string name, string expected, LexerDump actual, string input, List<string> differences)
    {
        int[] offsets = [.. CodePointOffsets(input)];
        int position = 0;
        int index = 0;
        while (ExpectedToken().Match(expected, position) is { Success: true, Length: > 0 } token)
        {
            string kind = token.Groups["kind"].Value;
            position = token.Index + token.Length;
            if (index >= actual.Tokens.Count)
            {
                differences.Add($"TOKENS ({name}): the document expects {kind} as token {index + 1}, PostgreSQL's stream ends after {actual.Tokens.Count} tokens ({Names(actual)})");
                return;
            }

            DumpToken real = actual.Tokens[index++];
            bool sameKind = kind switch
            {
                "EOF" => real.Name == "$end",
                "OTHER" => real.Name[0] == '\'',
                _ => kind == real.Name,
            };
            if (!sameKind)
            {
                differences.Add($"TOKENS ({name}): token {index} is {real.Name} in PostgreSQL, {kind} in the document ({Names(actual)})");
                return;
            }

            string text = input[offsets[real.Start]..offsets[real.End]];
            if (token.Groups["text"].Success && token.Groups["text"].Value != text)
            {
                differences.Add($"TEXT ({name}): token {index} ({kind}) spans ⟦{text}⟧ in PostgreSQL, ⟦{token.Groups["text"].Value}⟧ in the document");
            }

            string? value = token.Groups["quoted"].Success ? token.Groups["quoted"].Value : token.Groups["value"].Success ? token.Groups["value"].Value : null;
            string? realValue = real.Value is null ? null : CanonicalText.Unescape(real.Value);
            if (value is not null && realValue is not null && value != realValue)
            {
                differences.Add($"VALUE ({name}): token {index} ({kind}) has the value «{realValue}» in PostgreSQL, «{value}» in the document");
            }

            if (kind == "EOF")
            {
                return;
            }
        }

        // The notation ended before EOF: a remark in parentheses, or something this reader does not know.
        string rest = expected[position..].Trim();
        if (rest.Length > 0 && rest[0] is not ('(' or '+' or ';'))
        {
            differences.Add($"NOTATION ({name}): not understood from '{(rest.Length > 40 ? rest[..40] : rest)}' on; PostgreSQL's stream is {Names(actual)}");
        }
    }

    private static string Names(LexerDump dump) =>
        string.Join(' ', dump.Tokens.Select(static token => token.Name)) + (dump.Error is { } error ? string.Create(CultureInfo.InvariantCulture, $" !ERROR {error.SqlState} «{error.Message}» pos {error.CursorPos}") : "");

    private static IEnumerable<int> CodePointOffsets(string text)
    {
        for (int i = 0; i < text.Length; i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1)
        {
            yield return i;
        }

        yield return text.Length;
    }
}
