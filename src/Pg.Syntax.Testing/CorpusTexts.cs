using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Pg.Syntax.Lexing;

namespace Pg.Syntax.Testing;

/// <summary>
/// The input texts of the recorded corpus (<c>tests/Pg.Syntax.Tests/Oracle</c>), for benchmarks and measurements.
/// Only the texts are read; what PostgreSQL said about them is the business of the golden-file reader in
/// OracleRunner.
/// </summary>
public static class CorpusTexts
{
    /// <summary>The repository's root: the folder above the running program that holds <c>Pg.Syntax.slnx</c>.</summary>
    public static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Pg.Syntax.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"Pg.Syntax.slnx not found above {AppContext.BaseDirectory}.");
    }

    /// <summary>
    /// The texts of the natural corpus in a fixed order: what PostgreSQL's own test suites sent to its parser, the
    /// deparsed catalog objects, and the SQL files of PostgreSQL's sources.
    /// </summary>
    public static IReadOnlyList<string> Natural(string repositoryRoot)
    {
        string root = Path.Combine(repositoryRoot, "tests", "Pg.Syntax.Tests", "Oracle");
        var texts = new List<string>();
        foreach (string folder in (string[])["capture", "deparse", "pg"])
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.pgo", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                texts.AddRange(ReadTexts(File.ReadAllBytes(file)));
            }
        }

        return texts;
    }

    /// <summary>
    /// The texts of a golden file. A record starts with <c>@id mode bytes origin</c>, and its text is the given
    /// number of bytes after that line; a record whose input is only named by a generator has <c>-</c> there and is
    /// left out.
    /// </summary>
    public static IEnumerable<string> ReadTexts(byte[] pgoFile)
    {
        ArgumentNullException.ThrowIfNull(pgoFile);
        int position = 0;
        while (position < pgoFile.Length)
        {
            int lineEnd = Array.IndexOf(pgoFile, (byte)'\n', position);
            if (lineEnd < 0)
            {
                lineEnd = pgoFile.Length;
            }

            if (pgoFile[position] != '@')
            {
                position = lineEnd + 1;
                continue;
            }

            string[] header = Encoding.UTF8.GetString(pgoFile, position, lineEnd - position).Split(' ', 4);
            position = lineEnd + 1;
            if (header.Length >= 3 && int.TryParse(header[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bytes))
            {
                yield return Encoding.UTF8.GetString(pgoFile, position, bytes);
                position += bytes + 1;
            }
        }
    }
}

/// <summary>What a measurement needs from the lexer, which is internal to the library.</summary>
public static class LexerProbe
{
    /// <summary>
    /// Whether the library was compiled with optimizations. Throughput measured on a Debug build says nothing.
    /// </summary>
    public static bool IsOptimized { get; } =
        typeof(LexedText).Assembly.GetCustomAttribute<DebuggableAttribute>() is not { IsJITOptimizerDisabled: true };

    /// <summary>Lexes a text as SQL, with the filter, and returns the number of its tokens, the end of the file included.</summary>
    public static int CountTokens(string text) => LexedText.Lex(text).Tokens.Length;

    /// <summary>Lexes a text without the filter: the core lexer alone.</summary>
    public static int CountCoreTokens(string text) =>
        LexedText.Lex(text, default(SqlKeywords), BackslashQuoteMode.SafeEncoding, filter: false).Tokens.Length;
}

/// <summary>What the parser of the M2 spike says about a text.</summary>
public enum ParserProbeOutcome
{
    /// <summary>PostgreSQL accepts the text.</summary>
    Accepted,

    /// <summary>PostgreSQL raises an error.</summary>
    Error,

    /// <summary>The text uses grammar the parser does not implement yet.</summary>
    NotImplemented,
}

/// <summary>What a measurement needs from the parser, which is internal to the library.</summary>
public static class ParserProbe
{
    /// <summary>Lexes and parses a text as SQL statements.</summary>
    public static ParserProbeOutcome Parse(string text)
    {
        Parsing.ParseOutcome outcome = Parsing.Parser.Parse(LexedText.Lex(text));
        return outcome.Unsupported is not null ? ParserProbeOutcome.NotImplemented
            : outcome.FirstError is null ? ParserProbeOutcome.Accepted
            : ParserProbeOutcome.Error;
    }

    /// <summary>
    /// What the parser says about a text, for the comparison with PostgreSQL: a line per notice or warning, in
    /// order, and then <c>ok</c> or the first error, with its detail and hint. See <see cref="Line"/>.
    /// </summary>
    /// <param name="mode">PostgreSQL's RawParseMode, 0 to 5.</param>
    public static string Describe(string text, int mode, BackslashQuoteSetting backslashQuote)
    {
        Parsing.ParseOutcome outcome = Parsing.Parser.Parse(
            LexedText.Lex(text, backslashQuote switch
            {
                BackslashQuoteSetting.Off => BackslashQuoteMode.Off,
                BackslashQuoteSetting.On => BackslashQuoteMode.On,
                _ => BackslashQuoteMode.SafeEncoding,
            }),
            (Parsing.ParseMode)mode);
        var lines = new StringBuilder();
        foreach (RenderedDiagnostic notice in outcome.Notices ?? [])
        {
            lines.Append(Line(notice.Severity, notice.SqlState, notice.CursorPosition, notice.Message, null, null));
        }

        return lines.Append(
            outcome.Unsupported is string what ? "not implemented: " + what + "\n"
            : outcome.FirstError is RenderedDiagnostic error ? Line(error.Severity, error.SqlState, error.CursorPosition, error.Message, error.Detail, error.Hint)
            : "ok\n").ToString();
    }

    /// <summary>One message as <see cref="Describe"/> writes it.</summary>
    public static string Line(string severity, string? sqlState, int position, string? message, string? detail, string? hint) =>
        string.Create(CultureInfo.InvariantCulture, $"{severity} {sqlState} {position} {message}{(detail is null ? "" : " DETAIL " + detail)}{(hint is null ? "" : " HINT " + hint)}\n");
}
