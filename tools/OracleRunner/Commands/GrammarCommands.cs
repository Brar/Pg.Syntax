using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;
using Pg.Syntax.Oracle.Hosting;

namespace Pg.Syntax.Oracle.Commands;

/// <summary><c>grammar import|facts|report</c>, and the dispatch of <c>validate|tune|suites</c> (oracle.md 6).</summary>
public static class GrammarCommands
{
    public static Task<int> RunAsync(CommandContext context) => context.Arguments.Next() switch
    {
        "import" => ImportAsync(context),
        "facts" => Task.FromResult(Facts(context)),
        "report" => Task.FromResult(Report(context)),
        "validate" => CoverageCommands.ValidateAsync(context),
        "tune" => CoverageCommands.TuneAsync(context),
        "suites" => SuiteCommands.RunAsync(context),
        "milestones" => Task.FromResult(Milestones(context)),
        _ => throw new UsageException("grammar needs import, facts, report, validate, tune, suites or milestones."),
    };

    /// <summary>
    /// Reads the grammar artefacts of the oracle build, checks them against each other and writes
    /// <c>tests/Pg.Syntax.GrammarTools/Data/REL_19</c>. The tables are by construction the ones the oracle executes.
    /// </summary>
    private static async Task<int> ImportAsync(CommandContext context)
    {
        context.Arguments.End();
        var client = new OracleClient(context.Host, context.RepoRoot);
        async Task<string> Text(string name) =>
            new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(await client.GetArtifactAsync(name, OracleVariant.Oracle, context.CancellationToken));

        // Of the build's stamp, the data keeps what the tables depend on: the commit and the generator versions.
        string buildInfo = (await Text("BUILDINFO")).Trim();
        string stamp = string.Join(' ', buildInfo.Split(' ').Where(static part =>
            part.StartsWith("pg=", StringComparison.Ordinal) || part.StartsWith("bison=", StringComparison.Ordinal) || part.StartsWith("flex=", StringComparison.Ordinal)));
        string pinned = File.ReadAllText(Path.Combine(context.RepoRoot, "vendor", "postgresql", "PG_COMMIT")).Trim();
        if (!stamp.Split(' ').Contains("pg=" + pinned))
        {
            throw new InvalidDataException($"The oracle build is not at the pinned commit {pinned}: {buildInfo}. Run `OracleRunner oracle build`.");
        }

        byte[] kwlist = await client.GetArtifactAsync("kwlist.h", OracleVariant.Oracle, context.CancellationToken);
        if (!kwlist.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(context.RepoRoot, "vendor", "postgresql", "kwlist.h"))))
        {
            throw new InvalidDataException("The oracle build's kwlist.h differs from vendor/postgresql/kwlist.h.");
        }

        string report = await Text("gram.output");
        GrammarFile file = GrammarImporter.Import(
            await Text("gram.y"), await Text("gram.c"), await Text("gram.h"), Encoding.UTF8.GetString(kwlist), stamp,
            GrammarData.LoadPureHelpers(), out IReadOnlyList<string> unreviewed);
        if (unreviewed.Count > 0)
        {
            Console.Error.WriteLine(
                "gram.y calls functions that are neither its own helpers nor on the reviewed list of pure helpers. Review each\n" +
                "(can it raise an error?) and add the pure ones to tests/Pg.Syntax.GrammarTools/Data/pure-helpers.txt:");
            foreach (string name in unreviewed)
            {
                int uses = file.Rules.Count(rule => rule.Calls.Contains(name)) + file.Helpers.Count(helper => helper.Calls.Contains(name));
                Console.Error.WriteLine($"  {name}  ({uses} uses)");
            }

            return 1;
        }

        var grammar = new Grammar(file);
        Automaton automaton = Automaton.Read(report, grammar);
        automaton.VerifyAgainstTables(grammar);

        string directory = Path.Combine(context.RepoRoot, "tests", "Pg.Syntax.GrammarTools", "Data", "REL_19");
        Directory.CreateDirectory(directory);
        GrammarData.WriteFile(file, Path.Combine(directory, GrammarData.TablesFileName));
        GrammarData.WriteReport(report, Path.Combine(directory, GrammarData.ReportFileName));

        // scan.l, for the lexer's reference model. It is no artefact of the build, so it comes from the pinned
        // commit of the clone; the model refuses a file whose rules it does not translate.
        string scanL = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(new PgSource(context.RepoRoot).Show("src/backend/parser/scan.l"));
        _ = new Pg.Syntax.GrammarTools.Flex.ScanLModel(
            Pg.Syntax.GrammarTools.Flex.FlexSpec.Parse(scanL),
            file.Keywords.Select(static keyword => KeyValuePair.Create(keyword.Text, keyword.Token)));
        GrammarData.WriteReport(scanL, Path.Combine(directory, GrammarData.ScanLFileName));

        // PL/pgSQL's reserved keywords: the list pl_scanner.c runs the core lexer with.
        string plKeywords = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(new PgSource(context.RepoRoot).Show("src/pl/plpgsql/src/pl_reserved_kwlist.h"));
        if (GrammarData.ParseKeywordList(plKeywords).Count == 0)
        {
            throw new InvalidDataException("pl_reserved_kwlist.h has no PG_KEYWORD lines.");
        }

        GrammarData.WriteReport(plKeywords, Path.Combine(directory, GrammarData.PlpgsqlReservedKeywordsFileName));

        Console.WriteLine("imported into " + Path.GetRelativePath(context.RepoRoot, directory));
        foreach (string name in (string[])[GrammarData.TablesFileName, GrammarData.ReportFileName, GrammarData.ScanLFileName, GrammarData.PlpgsqlReservedKeywordsFileName])
        {
            Console.WriteLine($"  {name}: {new FileInfo(Path.Combine(directory, name)).Length.ToString("N0", CultureInfo.InvariantCulture)} bytes");
        }

        Console.Write(GrammarFacts.Compute(grammar, automaton, new LookaheadAnalysis(grammar, automaton)).Describe(grammar));
        return 0;
    }

    /// <summary>Writes the analysis reports from the committed grammar data. They are derived, so they are not committed.</summary>
    private static int Report(CommandContext context)
    {
        string directory = context.Arguments.Option("out") ?? Path.Combine(context.RepoRoot, "artifacts", "grammar");
        context.Arguments.End();
        Directory.CreateDirectory(directory);
        Grammar grammar = GrammarData.Grammar;
        Automaton automaton = GrammarData.Automaton;
        var reports = new GrammarReports(grammar, automaton, new LookaheadAnalysis(grammar, automaton));
        foreach ((string name, string content) in reports.All())
        {
            File.WriteAllText(Path.Combine(directory, name), content, new UTF8Encoding(false));
            Console.WriteLine($"{name}: {content.AsSpan().Count('\n')} lines");
        }

        Console.WriteLine("written to " + directory);
        return 0;
    }

    /// <summary>
    /// Derives the milestone of every nonterminal from the hand-written seeds and writes milestones.tsv, the table
    /// that is reviewed (plan: Milestones, exit rule).
    /// </summary>
    private static int Milestones(CommandContext context)
    {
        context.Arguments.End();
        Grammar grammar = GrammarData.Grammar;
        var map = new MilestoneMap(grammar, File.ReadAllText(TraceCommand.SeedsPath(context.RepoRoot)));
        foreach (string problem in map.Problems)
        {
            Console.Error.WriteLine("PROBLEM: " + problem);
        }

        if (map.Problems.Count > 0)
        {
            return 1;
        }

        string path = Path.Combine(Path.GetDirectoryName(TraceCommand.SeedsPath(context.RepoRoot))!, MilestoneMap.DerivedFileName);
        File.WriteAllText(path, map.Format(), new UTF8Encoding(false));
        foreach ((int milestone, int nonterminals, int rules, int seeds) in map.Summary())
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"M{milestone}: {nonterminals} nonterminals with {rules} rules ({seeds} seeds)"));
        }

        Console.WriteLine("written to " + Path.GetRelativePath(context.RepoRoot, path));
        return 0;
    }

    /// <summary>Prints the established facts of the committed grammar data.</summary>
    private static int Facts(CommandContext context)
    {
        context.Arguments.End();
        Grammar grammar = GrammarData.Grammar;
        Automaton automaton = GrammarData.Automaton;
        Console.Write(GrammarFacts.Compute(grammar, automaton, new LookaheadAnalysis(grammar, automaton)).Describe(grammar));
        return 0;
    }
}
