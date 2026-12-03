using System.Globalization;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>drift</c>: has upstream's REL_19_STABLE moved in a file the parser is ported from (plan: Context; oracle.md 7.3)?
/// </summary>
public static class DriftCommand
{
    /// <summary>The files whose change stops the work until the spec and the recordings are updated (plan).</summary>
    public static readonly string[] GrammarFiles =
    [
        "src/backend/parser/gram.y",
        "src/backend/parser/scan.l",
        "src/backend/parser/parser.c",
        "src/include/parser/kwlist.h",
        "src/fe_utils/psqlscan.l",
    ];

    /// <summary>Files the designs cite. A change is reported, not failed: someone has to read the diff.</summary>
    public static readonly string[] WatchedFiles =
    [
        "src/backend/nodes/nodeFuncs.c",
        "src/backend/parser/scansup.c",
        "src/backend/utils/errcodes.txt",
        "src/backend/utils/mb/mbutils.c",
        "src/bin/psql/mainloop.c",
        "src/bin/psql/psqlscanslash.l",
        "src/common/keywords.c",
        "src/common/kwlookup.c",
        "src/common/wchar.c",
        "src/include/parser/gramparse.h",
        "src/include/parser/scanner.h",
        "src/include/pg_config_manual.h",
        "src/interfaces/libpq/fe-protocol3.c",
        "src/pl/plpgsql/src/pl_gram.y",
        "src/pl/plpgsql/src/pl_scanner.c",
        "src/test/isolation/specscanner.l",
    ];

    public static int Run(CommandContext context)
    {
        bool fetch = !context.Arguments.Flag("no-fetch");
        string branch = context.Arguments.Option("branch") ?? "REL_19_STABLE";
        context.Arguments.End();

        var source = new PgSource(context.RepoRoot);
        string pin = source.PinnedCommit;
        string upstream = "refs/remotes/origin/" + branch;
        if (fetch)
        {
            // Only this branch and the REL_19 tags: the clone is reference material and stays as it is otherwise.
            source.Git("fetch", "--quiet", "--no-tags", "origin", $"+refs/heads/{branch}:{upstream}", "+refs/tags/REL_19_*:refs/tags/REL_19_*");
        }

        string head = source.GitText("rev-parse", "--verify", upstream + "^{commit}");
        string ahead = source.GitText("rev-list", "--count", $"{pin}..{head}");
        string behind = source.GitText("rev-list", "--count", $"{head}..{pin}");
        string tagsAtPin = source.GitText("tag", "--points-at", pin, "-l", "REL_19_*").Replace('\n', ' ');
        string laterTags = string.Join(' ', source.GitText("tag", "--contains", pin, "-l", "REL_19_*").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(tag => !tagsAtPin.Split(' ').Contains(tag)));

        Console.WriteLine($"pin       {pin}{(tagsAtPin.Length > 0 ? " (" + tagsAtPin + ")" : "")}");
        Console.WriteLine($"upstream  {head} (origin/{branch}{(fetch ? "" : ", not fetched")}): {ahead} commits after the pin{(behind != "0" ? ", and the pin is not on this branch" : "")}");
        if (laterTags.Length > 0)
        {
            Console.WriteLine("tags after the pin: " + laterTags);
        }

        int changedGrammarFiles = Report(source, pin, head, "Grammar files (a change stops the work: re-run GrammarTools, re-record, update the spec):", GrammarFiles);
        Report(source, pin, head, "Watched files (cited by the designs; read the diff):", WatchedFiles);
        Console.WriteLine(changedGrammarFiles == 0
            ? "No drift in the grammar files."
            : string.Create(CultureInfo.InvariantCulture, $"DRIFT: {changedGrammarFiles} grammar file(s) changed upstream."));
        return changedGrammarFiles == 0 ? 0 : 1;
    }

    private static int Report(PgSource source, string pin, string head, string title, string[] files)
    {
        Console.WriteLine(title);
        int changed = 0;
        foreach (string file in files)
        {
            string? before = source.BlobId(pin, file);
            string? after = source.BlobId(head, file);
            if (before == after)
            {
                Console.WriteLine($"  {file,-40} unchanged");
                continue;
            }

            changed++;
            string stat = before is null || after is null
                ? (before is null ? "added" : "removed")
                : source.GitText("diff", "--shortstat", pin, head, "--", file).Trim();
            Console.WriteLine($"  {file,-40} CHANGED: {stat}");
        }

        return changed;
    }
}
