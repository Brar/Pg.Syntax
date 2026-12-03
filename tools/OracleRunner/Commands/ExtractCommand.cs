using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;
using Pg.Syntax.Oracle.Extraction;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Hosting;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>extract</c>: builds the natural corpus (oracle.md 4) and records it. The capture of PostgreSQL's own test
/// suites comes first, then the deparsed objects of the regression database, then the static sources that no suite
/// runs. An input that an earlier part already holds is not recorded again.
/// </summary>
public static partial class ExtractCommand
{
    private static readonly string[] s_parts = ["capture", "deparse", "static"];

    [GeneratedRegex(@"^\\echo.*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex EchoLine();

    [GeneratedRegex(@"@extschema(:[^@]*)?@", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionSchema();

    public static async Task<int> RunAsync(CommandContext context)
    {
        IReadOnlyList<string> parts = context.Arguments.Remaining();
        if (parts.Count == 0)
        {
            parts = s_parts;
        }

        if (parts.Except(s_parts).FirstOrDefault() is string unknown)
        {
            throw new UsageException($"extract knows {string.Join(", ", s_parts)}, not '{unknown}'.");
        }

        RecordingSession session = await RecordingSession.OpenAsync(context);
        // The capture must come from the pinned commit too. Only the stamp is read: any session on the capture
        // build's server would itself be captured.
        string captureStamp = await session.Client.GetTextAsync(OracleVariant.Capture, ["stamp"], context.CancellationToken);
        if (!captureStamp.Split(' ').Contains("pg=" + session.Store.Stamp.Commit))
        {
            throw new InvalidDataException($"The capture build is not at the pinned commit: {captureStamp.Trim()}. Run `OracleRunner oracle build --variant capture` and `OracleRunner oracle capture`.");
        }

        CaptureData? capture = null;
        if (parts.Contains("capture") || parts.Contains("deparse"))
        {
            using var tar = new MemoryStream();
            OracleRunResult result = await context.Host.RunAsync("oracle.sh", OracleVariant.Capture, ["capture-export"], tar, context.CancellationToken);
            if (result.ExitCode != 0)
            {
                throw new OracleCallException("capture-export", result);
            }

            tar.Position = 0;
            capture = CaptureData.Read(tar);

            // The OS user's name is replaced as a whole word. That is only safe if PostgreSQL's own test scripts
            // do not use the same word for something else.
            string user = capture.Environment.GetValueOrDefault("user", "");
            if (user is not ("" or "postgres") && new PgSource(context.RepoRoot).TryGit("grep", "-q", "-w", "-F", "-e", user, session.Store.Stamp.Commit, "--", "src/test", "contrib", "src/pl").ExitCode == 0)
            {
                throw new InvalidDataException(
                    $"The capture ran as the OS user '{user}', and PostgreSQL's test scripts contain that word too, so the name cannot be replaced safely. Record the capture as another user.");
            }

            capture.Neutralize();
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"capture: {capture.SessionFiles} session files, {capture.Calls.Count} raw_parser calls, {capture.Unrepresentable} not representable, {capture.TruncatedFiles} truncated files, {capture.Deparsed.Count} deparsed objects; user name and paths replaced in {capture.Neutralized} texts"));
        }

        // Ids already held by the parts that come before the ones extracted now.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string part in s_parts)
        {
            if (parts.Contains(part))
            {
                switch (part)
                {
                    case "capture":
                        await CaptureAsync(session, capture!, seen, context.CancellationToken);
                        break;
                    case "deparse":
                        var deparsed = new FileInputs("deparse/regression.pgo", "deparse:regression");
                        deparsed.Inputs.AddRange(capture!.Deparsed.Select(static row => new CorpusInput(row.Definition, row.Kind + " " + row.Identity)));
                        await WriteAsync(session, "deparse/", [deparsed], seen, context.CancellationToken);
                        break;
                    default:
                        await StaticAsync(session, new PgSource(context.RepoRoot), seen, context.CancellationToken);
                        break;
                }
            }
            else
            {
                string prefix = part == "static" ? "pg/" : part + "/";
                foreach (string path in session.Store.List(prefix))
                {
                    seen.UnionWith(session.Store.Read(path).Records.Select(static record => record.Id));
                }
            }
        }

        session.Finish();
        return 0;
    }

    /// <summary>The inputs of one golden file, in source order.</summary>
    private sealed record FileInputs(string Path, string Source)
    {
        public List<CorpusInput> Inputs { get; } = [];
    }

    /// <summary>
    /// Records the new inputs of all files in one run and writes each file that has any. Files below the folder
    /// that are not written are removed: their source is gone.
    /// </summary>
    private static async Task<List<Recorded>> WriteAsync(
        RecordingSession session, string folder, IReadOnlyList<FileInputs> files, HashSet<string> seen, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, Recorded>? alreadyRecorded = null)
    {
        var fresh = new List<(FileInputs File, CorpusInput Input)>();
        int duplicates = 0;
        foreach (FileInputs file in files)
        {
            foreach (CorpusInput input in file.Inputs)
            {
                if (seen.Add(input.Id))
                {
                    fresh.Add((file, input));
                }
                else
                {
                    duplicates++;
                }
            }
        }

        // What an earlier pass of the same part recorded (whole extension scripts) is not sent again.
        CorpusInput[] toRecord = [.. fresh.Where(item => alreadyRecorded?.ContainsKey(item.Input.Id) != true).Select(static item => item.Input)];
        IReadOnlyList<Recorded> recorded = await session.Recorder.RecordAsync(toRecord, cancellationToken);
        var byId = recorded.ToDictionary(static r => r.Record.Id, StringComparer.Ordinal);
        var all = new List<Recorded>(fresh.Count);
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (IGrouping<FileInputs, (FileInputs File, CorpusInput Input)> group in fresh.GroupBy(static item => item.File))
        {
            // The origin is the one of this file's input, also where the answer comes from an earlier pass.
            List<Recorded> records = [.. group.Select(item => byId.TryGetValue(item.Input.Id, out Recorded? r) ? r : alreadyRecorded![item.Input.Id] with { Input = item.Input })];
            session.Store.Write(group.Key.Path, group.Key.Source, records);
            written.Add(group.Key.Path);
            all.AddRange(records);
        }

        int removed = session.Store.RemoveOthers(folder, written, ".pgo");
        session.Crashes.AddRange(all.Where(static r => r.Record.Outcome == PgoOutcome.Skip).Select(r => (folder, r)));
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{folder}: {written.Count} files, {all.Count} records ({all.Count(static r => r.Record.Outcome == PgoOutcome.Ok)} accepted, {all.Count(static r => r.Record.Outcome == PgoOutcome.Error)} errors, {all.Count(static r => r.Record.Outcome == PgoOutcome.Skip)} skipped), {all.Sum(static r => (long)Encoding.UTF8.GetByteCount(r.Input.Text)).ToString("N0", CultureInfo.InvariantCulture)} bytes of text; {duplicates} duplicates left out; {removed} old files removed"));
        return all;
    }

    // ---- The capture (oracle.md 4.7) ----

    /// <summary>The golden file an application's calls go to, and the session name that prefixes their origins.</summary>
    private static (string Path, string Session) Target(string application)
    {
        string[] parts = application.Split('/');
        if (parts is ["pg_regress", string test] && test.Length > 0)
        {
            return ($"capture/pg_regress/{Safe(test)}.pgo", "");
        }

        if (parts is ["isolation", string spec, ..] && spec.Length > 0)
        {
            // isolationtester names its sessions isolation/<spec>/<session>; they go into one file per spec.
            return ($"capture/isolation/{Safe(spec)}.pgo", string.Join('/', parts.Skip(2)));
        }

        if (application == "pgo/pg_dump")
        {
            return ("capture/pgo/pg_dump.pgo", "");
        }

        // Everything else: pg_regress's own psql calls, the sessions postgres_fdw and dblink open (their names carry
        // process ids), and backends without a name.
        string name = application.Length == 0 ? "unnamed"
            : application.StartsWith("fdw_", StringComparison.Ordinal) || application == "postgres_fdw" ? "postgres_fdw"
            : Safe(application);
        return ($"capture/other/{name}.pgo", "");

        static string Safe(string name) => string.Concat(name.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_'));
    }

    private static async Task CaptureAsync(RecordingSession session, CaptureData capture, HashSet<string> seen, CancellationToken cancellationToken)
    {
        var files = new Dictionary<string, FileInputs>(StringComparer.Ordinal);
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        var sequences = new SortedDictionary<string, StringBuilder>(StringComparer.Ordinal);
        foreach (CapturedCall call in capture.Calls)
        {
            (string path, string sessionName) = Target(call.Application);
            if (!files.TryGetValue(path, out FileInputs? file))
            {
                files.Add(path, file = new FileInputs(path, "capture:" + path["capture/".Length..^".pgo".Length]));
            }

            // top:n or nested:n, where n counts the raw_parser calls of the application.
            int n = counters[call.Application] = counters.GetValueOrDefault(call.Application) + 1;
            string origin = string.Create(CultureInfo.InvariantCulture, $"{(sessionName.Length > 0 ? sessionName + " " : "")}{(call.TopLevel ? "top" : "nested")}:{n}");
            var input = new CorpusInput(call.Text, origin, call.Mode, call.BackslashQuote);
            file.Inputs.Add(input);

            // The script gate of M9 compares a test's script with what psql really sent: every top-level call, in order.
            if (call.TopLevel && path.StartsWith("capture/pg_regress/", StringComparison.Ordinal))
            {
                string sequencePath = path[..^".pgo".Length] + ".seq";
                if (!sequences.TryGetValue(sequencePath, out StringBuilder? sequence))
                {
                    sequences.Add(sequencePath, sequence = new StringBuilder());
                }

                sequence.Append(input.Id).Append('\n');
            }
        }

        // An input that several tests send belongs to the first file in path order. The order of the sessions
        // would decide otherwise from run to run, because pg_regress runs the tests of a group in parallel.
        await WriteAsync(session, "capture/", [.. files.Values.OrderBy(static file => file.Path, StringComparer.Ordinal)], seen, cancellationToken);
        foreach ((string path, StringBuilder sequence) in sequences)
        {
            session.Store.WriteText(path, sequence.ToString());
        }

        session.Store.RemoveOthers("capture/", new HashSet<string>(sequences.Keys, StringComparer.Ordinal), ".seq");
        session.Store.WriteText("capture/SUITES", capture.Suites);
    }

    // ---- Static sources, read at the pinned commit (oracle.md 4.1, 4.4 to 4.6) ----

    private static async Task StaticAsync(RecordingSession session, PgSource source, HashSet<string> seen, CancellationToken cancellationToken)
    {
        var files = new List<FileInputs>();
        var problems = new List<string>();
        FileInputs Add(string path)
        {
            var file = new FileInputs($"pg/{path}.pgo", "pg:" + path);
            files.Add(file);
            return file;
        }

        string? Text(string path, byte[] content, Encoding? encoding = null)
        {
            try
            {
                string text = (encoding ?? BatchFormat.StrictUtf8).GetString(content);
                if (BatchFormat.IsRepresentable(text))
                {
                    return text;
                }
            }
            catch (DecoderFallbackException)
            {
            }

            problems.Add($"{path}: not decodable, left out");
            return null;
        }

        // Extension scripts: the whole script as the server parses it, and its statements (oracle.md 4.6).
        string[] scripts = [.. source.ListFiles("contrib", "src/test/modules", "src/pl").Where(static path => path.EndsWith(".sql", StringComparison.Ordinal) && Path.GetFileName(path).Contains("--", StringComparison.Ordinal))];
        IReadOnlyList<byte[]> scriptContents = source.ShowMany(scripts);
        var whole = new List<(string Path, string Name, CorpusInput Input)>();
        for (int i = 0; i < scripts.Length; i++)
        {
            if (Text(scripts[i], scriptContents[i]) is not string text)
            {
                continue;
            }

            string name = Path.GetFileName(scripts[i]);
            string extension = name[..name.IndexOf("--", StringComparison.Ordinal)];
            text = EchoLine().Replace(text, "");
            text = ExtensionSchema().Replace(text, "public")
                .Replace("@extowner@", "postgres", StringComparison.Ordinal)
                .Replace("MODULE_PATHNAME", "$libdir/" + extension, StringComparison.Ordinal);
            whole.Add((scripts[i], name, new CorpusInput(text, name + ":1 script")));
        }

        // The statements are cut where PostgreSQL itself ends them: at the statement spans of the whole script.
        IReadOnlyList<Recorded> wholeRecorded = await session.Recorder.RecordAsync([.. whole.Select(static item => item.Input)], cancellationToken);
        var recordedScripts = new Dictionary<string, Recorded>(StringComparer.Ordinal);
        for (int i = 0; i < whole.Count; i++)
        {
            recordedScripts[wholeRecorded[i].Record.Id] = wholeRecorded[i];
            FileInputs file = Add(whole[i].Path);
            file.Inputs.Add(whole[i].Input);
            string text = whole[i].Input.Text;
            if (wholeRecorded[i].Record is { Outcome: PgoOutcome.Ok, Statements: { Length: > 0 } statements })
            {
                int[] offsets = CodePointOffsets(text);
                foreach (string statement in statements.Split(';'))
                {
                    string[] fields = statement.Split('|');
                    int start = offsets[int.Parse(fields[1], CultureInfo.InvariantCulture)];
                    int end = offsets[int.Parse(fields[2], CultureInfo.InvariantCulture)];
                    end += end < text.Length && text[end] == ';' ? 1 : 0;
                    file.Inputs.Add(new CorpusInput(text[start..end], Origin(whole[i].Name, text, start)));
                }
            }
            else
            {
                file.Inputs.AddRange(SimpleSplitter.Split(text).Select(part => new CorpusInput(part.Text, $"{whole[i].Name}:{part.Line}")));
            }
        }

        // Catalog scripts: initdb feeds them to a single-user backend with -j, where a query ends at a semicolon
        // followed by an empty line.
        string[] catalogs = [.. source.ListFiles("src/backend/catalog").Where(static path => path.EndsWith(".sql", StringComparison.Ordinal))];
        IReadOnlyList<byte[]> catalogContents = source.ShowMany(catalogs);
        for (int i = 0; i < catalogs.Length; i++)
        {
            if (Text(catalogs[i], catalogContents[i]) is not string text)
            {
                continue;
            }

            FileInputs file = Add(catalogs[i]);
            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOf(";\n\n", start, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 1;
                string query = text[start..end];
                if (!string.IsNullOrWhiteSpace(query))
                {
                    int leading = query.Length - query.TrimStart().Length;
                    file.Inputs.Add(new CorpusInput(query[leading..], Origin(Path.GetFileName(catalogs[i]), text, start + leading)));
                }

                start = end;
            }
        }

        // The tutorial and the multibyte tests, which no suite runs: the simple splitter.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string[] scriptsToSplit = [.. source.ListFiles("src/tutorial", "src/test/mb/sql").Where(static path => path.EndsWith(".source", StringComparison.Ordinal) || path.EndsWith(".sql", StringComparison.Ordinal))];
        IReadOnlyList<byte[]> splitContents = source.ShowMany(scriptsToSplit);
        for (int i = 0; i < scriptsToSplit.Length; i++)
        {
            string name = Path.GetFileName(scriptsToSplit[i]);
            Encoding? encoding = null;
            if (scriptsToSplit[i].StartsWith("src/test/mb/", StringComparison.Ordinal))
            {
                // Each file is in the encoding its name says.
                string? codePage = Path.GetFileNameWithoutExtension(name) switch
                {
                    "utf8" => "utf-8",
                    "sjis" => "shift_jis",
                    "euc_jp" => "euc-jp",
                    "euc_kr" => "euc-kr",
                    "euc_cn" => "gb2312",
                    "big5" => "big5",
                    "gb18030" => "gb18030",
                    _ => null,
                };
                if (codePage is null)
                {
                    problems.Add($"{scriptsToSplit[i]}: no decoder for this encoding, left out");
                    continue;
                }

                encoding = Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            }

            if (Text(scriptsToSplit[i], splitContents[i], encoding) is string text)
            {
                Add(scriptsToSplit[i]).Inputs.AddRange(SimpleSplitter.Split(text).Select(part => new CorpusInput(part.Text, $"{name}:{part.Line}")));
            }
        }

        // The documentation: program listings that start like a statement, and the examples of the function tables.
        Grammar grammar = GrammarData.Grammar;
        var starts = new HashSet<string>(StringComparer.Ordinal) { "(", "WITH", "VALUES", "TABLE", "EXPLAIN" };
        var keywordByToken = grammar.Keywords.ToDictionary(static keyword => keyword.Token, static keyword => keyword.Text.ToUpperInvariant(), StringComparer.Ordinal);
        foreach (GrammarSymbol terminal in new Ll1Analysis(grammar).First(grammar.Symbol("stmt")))
        {
            if (keywordByToken.TryGetValue(terminal.Name, out string? keyword))
            {
                starts.Add(keyword);
            }
        }

        string[] documents = [.. source.ListFiles("doc/src/sgml").Where(static path => path.EndsWith(".sgml", StringComparison.Ordinal))];
        IReadOnlyList<byte[]> documentContents = source.ShowMany(documents);
        for (int i = 0; i < documents.Length; i++)
        {
            if (Text(documents[i], documentContents[i]) is not string sgml)
            {
                continue;
            }

            string name = Path.GetFileName(documents[i]);
            FileInputs file = Add(documents[i]);
            foreach ((string listing, int line) in SgmlExtractor.ProgramListings(sgml, starts))
            {
                // The listing's lines are counted from the line on which it begins.
                file.Inputs.AddRange(SimpleSplitter.Split(listing).Select(part => new CorpusInput(part.Text, string.Create(CultureInfo.InvariantCulture, $"{name}:{line + part.Line - 1}"))));
            }

            if (documents[i].StartsWith("doc/src/sgml/func/", StringComparison.Ordinal))
            {
                file.Inputs.AddRange(SgmlExtractor.FunctionExamples(sgml).Select(example => new CorpusInput(example.Text, string.Create(CultureInfo.InvariantCulture, $"{name}:{example.Line} example"))));
            }
        }

        await WriteAsync(session, "pg/", files, seen, cancellationToken, recordedScripts);
        foreach (string problem in problems)
        {
            Console.WriteLine("  " + problem);
        }
    }

    private static string Origin(string name, string text, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"{name}:{text.AsSpan(0, index).Count('\n') + 1}");

    /// <summary>The UTF-16 index of every code point of the text, and of its end.</summary>
    private static int[] CodePointOffsets(string text)
    {
        var offsets = new List<int>(text.Length + 1);
        for (int i = 0; i < text.Length; i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1)
        {
            offsets.Add(i);
        }

        offsets.Add(text.Length);
        return [.. offsets];
    }
}
