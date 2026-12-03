using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// The two suites that are built from recordings (oracle.md 6.5 and 6.7): the action-timing suite, from the
/// recorded inputs that a check of gram.y stops, and the token mutants, from the accepted inputs.
/// </summary>
public static class GenerateActionsAndMutants
{
    /// <summary>What is appended to an input that hits a check: does PostgreSQL run the check before it sees this?</summary>
    private static readonly (string Name, string Text)[] s_followers = [("end", ""), ("IDENT", " x1"), ("ICONST", " 1"), ("')'", " )"), ("';'", " ;")];

    private const int GeneratedSeedsPerSite = 3;

    /// <summary>
    /// <c>generate actions</c>: every recorded input whose error or warning comes from a check site, alone and with
    /// each junk follower. A check site that no recorded input reaches is reported as a gap.
    /// </summary>
    public static async Task ActionsAsync(RecordingSession session, CommandContext context)
    {
        Grammar grammar = GrammarData.Grammar;
        Automaton automaton = GrammarData.Automaton;
        var reports = new GrammarReports(grammar, automaton, new LookaheadAnalysis(grammar, automaton));
        CheckSite[] sites = [.. grammar.File.CheckSites.Where(static site => site.Kind is "ERROR" or "WARNING" || (site.Kind == "yyerror" && site.Function != "base_yyerror"))];

        // Candidates: an action raised (the record names its rule), or a WARNING was emitted.
        var candidates = new List<(string Path, CorpusInput Input)>();
        foreach (string path in session.Store.List().Where(static path => path != "generated/actions.pgo" && !path.StartsWith("fuzz/", StringComparison.Ordinal)))
        {
            candidates.AddRange(session.Store.Read(path).Records
                .Where(static record => record.Text is not null && (record.SourceRule != 0 || record.Notices.Any(static notice => notice.Level == "WARNING")))
                .Select(record => (path, new CorpusInput(record.Text!, record.Origin, record.Mode, record.BackslashQuote))));
        }

        // The hand-written inputs for sites that nothing else reaches, and the sites known to be unreachable.
        var unreachable = new Dictionary<int, string>();
        foreach (string line in File.ReadAllLines(Path.Combine(Path.GetDirectoryName(TraceCommand.SeedsPath(context.RepoRoot))!, "action-seeds.tsv")))
        {
            string[] fields = line.Split('\t');
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (fields is ["unreachable", string siteLine, string why])
            {
                unreachable.Add(int.Parse(siteLine, CultureInfo.InvariantCulture), why);
            }
            else if (fields is [string mode, string text, _])
            {
                candidates.Add(("action-seeds.tsv", new CorpusInput(text, "action-seeds.tsv", PgoFile.ParseMode(mode))));
            }
            else
            {
                throw new InvalidDataException($"action-seeds.tsv: '{line}' has not three fields.");
            }
        }

        // Recording them again gives the gram.y line of each error; the full trace gives the rules behind a warning.
        CorpusInput[] inputs = [.. candidates.Select(static item => item.Input)];
        IReadOnlyList<Recorded> recorded = await session.Recorder.RecordAsync(inputs, context.CancellationToken);
        int[] warned = [.. Enumerable.Range(0, candidates.Count).Where(i => recorded[i].Record.Notices.Any(static notice => notice.Level == "WARNING"))];
        IReadOnlyList<TraceRow> warningTraces = await session.Client.TraceAsync(
            [.. warned.Select(i => new OracleInput(inputs[i].Text, inputs[i].Mode, inputs[i].BackslashQuote))], cancellationToken: context.CancellationToken);

        var hits = new Dictionary<CheckSite, List<(int Candidate, bool Certain)>>();
        void Hit(int candidate, IReadOnlyList<CheckSite> reached)
        {
            foreach (CheckSite site in reached)
            {
                if (!hits.TryGetValue(site, out List<(int, bool)>? list))
                {
                    hits.Add(site, list = []);
                }

                list.Add((candidate, reached.Count == 1));
            }
        }

        int unattributed = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            Recorded r = recorded[i];
            if (r.Record.Outcome != PgoOutcome.Error || r.End is not { RaisingRule: > 0 } end || r.ErrorSource is null)
            {
                continue;
            }

            // "gram.y:13578 base_yyparse" names the site. A check that calls parser_yyerror reports from scan.l;
            // then the rule's reachable sites with that message are the candidates, and there can be two.
            CheckSite[] reachable = [.. reports.SitesOf(grammar.Rules[end.RaisingRule]).Select(static reached => reached.Site).Distinct()];
            string message = r.Record.Message!.Value.Value;
            CheckSite[] reached = r.ErrorSource.StartsWith("gram.y:", StringComparison.Ordinal)
                ? [.. reachable.Where(site => site.Kind == "ERROR" && r.ErrorSource.StartsWith(string.Create(CultureInfo.InvariantCulture, $"gram.y:{site.Line} "), StringComparison.Ordinal))]
                : [.. reachable.Where(site => site.Kind == "yyerror" && message.StartsWith(site.Message.Replace("\\\"", "\"", StringComparison.Ordinal), StringComparison.Ordinal))];
            if (reached.Length == 0)
            {
                unattributed++;
                Console.WriteLine($"  no check site found for {r.Record.Id} ({r.ErrorSource}, rule {end.RaisingRule}): {message}");
            }

            Hit(i, reached);
        }

        for (int k = 0; k < warned.Length; k++)
        {
            var reduced = new HashSet<int>();
            foreach (string line in (warningTraces[k].Trace ?? "").Split('\n'))
            {
                if (line.StartsWith("R ", StringComparison.Ordinal))
                {
                    ReadOnlySpan<char> rule = line.AsSpan(2);
                    reduced.Add(int.Parse(rule[..rule.IndexOf(' ')], NumberStyles.None, CultureInfo.InvariantCulture));
                }
            }

            foreach (CheckSite site in sites.Where(site => site.Kind == "WARNING" && reduced.Contains(site.Rule)))
            {
                Hit(warned[k], [site]);
            }
        }

        // Per site: every input of the documents and the natural corpus, and the shortest few of the generated suites.
        var suite = new List<CorpusInput>();
        var gaps = new List<string>();
        int shared = 0;
        var summary = new StringBuilder("line\tkind\twhere\tinputs\tcertain\tmessage\n");
        foreach (CheckSite site in sites.OrderBy(static site => site.Line))
        {
            List<(int Candidate, bool Certain)> siteHits = hits.GetValueOrDefault(site) ?? [];
            string where = site.Function ?? grammar.Rules[site.Rule].ToString();
            summary.Append(CultureInfo.InvariantCulture, $"{site.Line}\t{site.Kind}\t{where}\t{siteHits.Count}\t{siteHits.Count(static hit => hit.Certain)}\t{site.Message}\n");
            if (unreachable.TryGetValue(site.Line, out string? why))
            {
                // Reviewed: no input can reach it. An input that does would contradict the review.
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  gram.y:{site.Line} is marked unreachable: {why}"));
                if (siteHits.Count > 0)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"gram.y:{site.Line} is marked unreachable in action-seeds.tsv, but {inputs[siteHits[0].Candidate].Id} reaches it."));
                }
            }
            else if (siteHits.Count == 0)
            {
                gaps.Add(string.Create(CultureInfo.InvariantCulture, $"gram.y:{site.Line} {site.Kind} in {where}: {site.Message}"));
            }
            else if (!siteHits.Any(static hit => hit.Certain))
            {
                shared++;
            }

            IEnumerable<int> chosen = siteHits.Select(static hit => hit.Candidate)
                .Where(i => !candidates[i].Path.StartsWith("generated/", StringComparison.Ordinal))
                .Concat(siteHits.Select(static hit => hit.Candidate)
                    .Where(i => candidates[i].Path.StartsWith("generated/", StringComparison.Ordinal))
                    .OrderBy(i => inputs[i].Text.Length).ThenBy(i => inputs[i].Id, StringComparer.Ordinal)
                    .Take(GeneratedSeedsPerSite));
            foreach (int i in chosen)
            {
                foreach ((string name, string text) in s_followers)
                {
                    suite.Add(new CorpusInput(
                        inputs[i].Text + text,
                        string.Create(CultureInfo.InvariantCulture, $"gram.y:{site.Line} +{name} of {inputs[i].Id}"),
                        inputs[i].Mode, inputs[i].BackslashQuote));
                }
            }
        }

        await session.WriteAsync("generated/actions.pgo", "generated:actions", suite, sortById: true, context.CancellationToken);
        string directory = Path.Combine(context.RepoRoot, "artifacts", "oracle");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "actions-sites.tsv"), summary.ToString(), new UTF8Encoding(false));
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"  {candidates.Count} recorded inputs reach a check or a warning; of the {sites.Length} sites, {sites.Length - gaps.Count - unreachable.Count} are reached ({shared} of them only by inputs that a second site with the same message explains as well), {unreachable.Count} are marked unreachable, {gaps.Count} are gaps; {unattributed} inputs without a site"));
        foreach (string gap in gaps)
        {
            Console.WriteLine("  GAP " + gap);
        }
    }

    /// <summary>
    /// <c>generate mutants</c>: the fixed-seed token mutants, the mutant gate set (oracle.md 6.7; the user decided on
    /// 2026-11-05 that they are committed in full).
    /// </summary>
    public static async Task MutantsAsync(RecordingSession session, CommandContext context, ulong seed, int count)
    {
        const int MaxSeedLength = 300;

        // Seeds: the accepted inputs of the natural corpus and the coverage sentences, in the order of their ids.
        var seeds = new SortedDictionary<string, PgoRecord>(StringComparer.Ordinal);
        foreach (string path in session.Store.List().Where(static path =>
            path.StartsWith("capture/", StringComparison.Ordinal) || path.StartsWith("deparse/", StringComparison.Ordinal) || path.StartsWith("pg/", StringComparison.Ordinal) || path == "generated/coverage.pgo"))
        {
            foreach (PgoRecord record in session.Store.Read(path).Records)
            {
                if (record is { Outcome: PgoOutcome.Ok, Text: { Length: > 0 and <= MaxSeedLength } })
                {
                    seeds[record.Id] = record;
                }
            }
        }

        PgoRecord[] records = [.. seeds.Values];
        IReadOnlyList<LexRow> lexed = await session.Client.LexAsync(
            [.. records.Select(static record => new OracleInput(record.Text!, record.Mode, record.BackslashQuote))], cancellationToken: context.CancellationToken);
        List<(int Start, int End)>[] tokens = [.. records.Select((record, i) => TokenMutator.TokenRanges(record.Text!, lexed[i].Core!))];

        var mutator = new TokenMutator(GrammarData.Grammar.Keywords.Select(static keyword => keyword.Text));
        var random = new DeterministicRandom(seed);
        var mutants = new Dictionary<string, CorpusInput>(StringComparer.Ordinal);
        for (int attempt = 0; mutants.Count < count && attempt < count * 20; attempt++)
        {
            int s = random.Next(records.Length);
            int d = random.Next(records.Length);
            if (mutator.Mutate(records[s].Text!, tokens[s], records[d].Text!, tokens[d], random) is not (string text, string description)
                || text == records[s].Text || !BatchFormat.IsRepresentable(text))
            {
                continue;
            }

            string origin = description.StartsWith("splice", StringComparison.Ordinal)
                ? $"{description} of {records[s].Id} from {records[d].Id}"
                : $"{description} of {records[s].Id}";
            var input = new CorpusInput(text, origin, records[s].Mode, records[s].BackslashQuote);
            mutants.TryAdd(input.Id, input);
        }

        IReadOnlyList<Recorded> recorded = await session.WriteAsync("fuzz/mutants.pgo", "fuzz:mutants", mutants.Values, sortById: true, context.CancellationToken);
        Console.WriteLine("  by operator: " + string.Join(", ", recorded
            .GroupBy(static r => r.Input.Origin[..r.Input.Origin.IndexOf(' ', StringComparison.Ordinal)])
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} {group.Count()} ({group.Count(static r => r.Record.Outcome == PgoOutcome.Ok)} accepted)"))));

        // The campaigns: what was generated from which seed. Larger campaigns are added here as seeds only.
        session.Store.WriteText("fuzz/campaigns.json", string.Create(
            CultureInfo.InvariantCulture,
            $"[\n  {{ \"file\": \"fuzz/mutants.pgo\", \"generator\": \"token-mutants\", \"version\": {TokenMutator.GeneratorVersion}, \"seed\": {seed}, \"count\": {recorded.Count}, \"seeds\": {records.Length}, \"committed\": \"in full\" }}\n]\n"));
    }
}
