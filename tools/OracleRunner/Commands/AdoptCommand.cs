using System.Globalization;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Oracle.Recording;

namespace Pg.Syntax.Oracle.Commands;

/// <summary>
/// <c>adopt</c>: records inputs on which the parser once differed from PostgreSQL, and neighbours of them, in
/// <c>regressions.pgo</c> (oracle.md 6.7, 7.3), beside those that are there. Each line of the file it reads is an
/// input: a label, the RawParseMode as a number, the stack height at which its statement begins or 0, and the text,
/// with tabs between them. The text has the escapes in which <c>fuzz parser</c> prints an input. With a height the text stands inside SQL function bodies that bring bison's stack there
/// (<see cref="RandomWalks.NestStatement"/>), and the golden file names it by a spec.
/// </summary>
public static class AdoptCommand
{
    public const string FileName = "regressions.pgo";

    public static async Task<int> RunAsync(CommandContext context)
    {
        string path = context.Arguments.Next() ?? throw new UsageException("adopt needs a file: per line a label, a mode, a stack height or 0, and the text, separated by tabs.");
        context.Arguments.End();
        RecordingSession session = await RecordingSession.OpenAsync(context);
        var inputs = new List<CorpusInput>();
        if (session.Store.List(FileName).Count > 0)
        {
            inputs.AddRange(session.Store.Read(FileName).Records.Select(record => RecordCommands.Input(record, session.Specs)));
        }

        int before = inputs.Count;
        foreach (string line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t', 4);
            if (fields.Length != 4)
            {
                throw new InvalidDataException($"'{line}' has no four fields.");
            }

            string text = CanonicalText.Unescape(fields[3]);
            var mode = (RawParseMode)int.Parse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture);
            int height = int.Parse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture);
            if (height == 0)
            {
                inputs.Add(new CorpusInput(text, fields[0], mode));
                continue;
            }

            string spec = GeneratorSpecs.Concat([.. RandomWalks.NestStatement(height).Where(static part => part.Count > 0), (1, text)]);
            inputs.Add(new CorpusInput(session.Specs.Resolve(spec).Text, spec + GeneratorSpecs.LabelSeparator + fields[0], mode, isSpec: true));
        }

        IReadOnlyList<Recorded> recorded = await session.WriteAsync(FileName, "regressions", inputs, sortById: false, context.CancellationToken);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{recorded.Count - before} inputs adopted; run `OracleRunner trace` and `OracleRunner report --update-baseline`"));
        session.Finish();
        return 0;
    }
}
