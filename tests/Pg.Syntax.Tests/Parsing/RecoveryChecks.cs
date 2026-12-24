using System.Globalization;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Syntax;
using Pg.Syntax.Text;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>What holds for the parse that goes on after errors, whatever the text (syntax-tree.md §4).</summary>
internal static class RecoveryChecks
{
    /// <summary>
    /// Parses a text once more, now with recovery, and compares it with the parse that stops at the first error. Says what
    /// is wrong; null if nothing is.
    /// </summary>
    /// <param name="stopped">The tree of the parse that stops. It has been compared with PostgreSQL.</param>
    public static string? Compare(string text, SyntaxTree stopped, BackslashQuoteMode backslashQuote = BackslashQuoteMode.SafeEncoding)
    {
        SyntaxTree full;
#pragma warning disable CA1031 // Any exception is a finding, also a failed assertion of the parser.
        try
        {
            full = SyntaxTree.Parse(text, stopped.Mode, new ParseOptions { BackslashQuote = backslashQuote });
        }
        catch (Exception exception)
        {
            string[] frames = (exception.StackTrace ?? "").Split('\n');
            return $"With recovery the parser throws {exception.GetType().Name}: {exception.Message} "
                + string.Join(" < ", frames.Where(static frame => frame.Contains("Pg.Syntax.Parsing", StringComparison.Ordinal)).Take(6)
                    .Select(static frame => frame.Trim().Split('(')[0].Replace("at Pg.Syntax.Parsing.Parser.", "", StringComparison.Ordinal) + ":" + frame.Split(' ')[^1].Trim()));
        }
#pragma warning restore CA1031

        if (TreeValidator.Check(full, text) is { } problem)
        {
            return "With recovery: " + problem;
        }

        // The notices and warnings before the first error, and that error: the same and in the same order.
        Diagnostic[] expected = [.. stopped.Diagnostics.Where(static diagnostic => diagnostic.IsPostgresCompatible)];
        if (full.Diagnostics.Length < expected.Length || (!stopped.HasErrors && full.Diagnostics.Length != stopped.Diagnostics.Length))
        {
            return Say($"With recovery there are {full.Diagnostics.Length} diagnostics, without it {stopped.Diagnostics.Length}.");
        }

        for (int i = 0; i < expected.Length; i++)
        {
            if (Describe(full.Diagnostics[i]) != Describe(expected[i]))
            {
                return $"With recovery diagnostic {i} is '{Describe(full.Diagnostics[i])}', without it '{Describe(expected[i])}'.";
            }
        }

        // A quote that is passed over is no part of a token.
        foreach (Diagnostic diagnostic in full.Diagnostics.Where(static diagnostic => diagnostic.Id == "MissingQuote" && diagnostic.Message.Contains("before this one", StringComparison.Ordinal)))
        {
            TextSpan span = ((SourceLocation)diagnostic.Location).Span;
            if (span.Length != 1 || text[span.Start] is not ('\'' or '"') || full.FindToken(span.Start).Span.Contains(span.Start))
            {
                return Say($"The quote at {span.Start} is not passed over, but there is a warning about it.");
            }
        }

        // The syntax errors come in the order of the text, and none of them twice. If a quote is missing, PostgreSQL's own
        // error can lie behind others: it reads the text differently.
        int last = -1;
        bool isReadAgain = full.Diagnostics.Any(static diagnostic => diagnostic.Id == "MissingQuote");
        foreach (Diagnostic diagnostic in full.Diagnostics.Where(static diagnostic => diagnostic.Id == "SyntaxError").Skip(isReadAgain && full.FirstError!.Id == "SyntaxError" ? 1 : 0))
        {
            int position = ((SourceLocation)diagnostic.Location).Span.Start;
            if (position <= last)
            {
                return Say($"The syntax error at {position} comes behind the one at {last}.");
            }

            last = position;

            // The token that the message names is the one at its place in the tree.
            string near = diagnostic.Message[(diagnostic.Message.IndexOf('"', StringComparison.Ordinal) + 1)..^1];
            if (!diagnostic.Message.EndsWith("at end of input", StringComparison.Ordinal)
                && (((SourceLocation)diagnostic.Location).Span.Length == 0 || !text.AsSpan(position).StartsWith(near, StringComparison.Ordinal)))
            {
                return $"The message '{diagnostic.Message}' is not about the token at its place, {position.ToString(CultureInfo.InvariantCulture)}.";
            }
        }

        return null;
    }

    private static string Describe(Diagnostic diagnostic) =>
        Say($"{diagnostic} ({diagnostic.SqlState}, {diagnostic.PostgresPosition.Position}, {diagnostic.Detail}, {diagnostic.Hint})");

    private static string Say(FormattableString message) => message.ToString(CultureInfo.InvariantCulture);
}
