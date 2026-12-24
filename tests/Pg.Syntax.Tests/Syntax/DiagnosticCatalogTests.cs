using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using Pg.Syntax.Diagnostics;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Tests.Oracle;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>The public list of all messages (syntax-tree.md §8), against what the parser says and what PostgreSQL's sources have.</summary>
public partial class DiagnosticCatalogTests
{
    /// <summary>The constants are the codes of PostgreSQL's errcodes.txt, and they are named as there.</summary>
    [Fact]
    public void The_error_codes_are_those_of_PostgreSQL()
    {
        Dictionary<string, string> known = File.ReadLines(RepositoryRoot.Combine("vendor", "postgresql", "errcodes.txt"))
            .Select(static line => ErrorCode().Match(line)).Where(static match => match.Success)
            .GroupBy(static match => match.Groups[1].Value).ToDictionary(static group => group.Key, static group => string.Join('|', group.Select(static match => match.Groups[2].Value)));
        FieldInfo[] constants = typeof(SqlStates).GetFields(BindingFlags.Public | BindingFlags.Static);

        Assert.All(constants, field =>
        {
            string name = string.Concat(field.Name.Select(static (c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
            Assert.Contains(name, known[(string)field.GetRawConstantValue()!].Split('|'));
        });

        string[] used = [.. DiagnosticCatalog.All.Select(static descriptor => descriptor.SqlState).OfType<string>().Distinct().Order(StringComparer.Ordinal)];
        Assert.Equal(constants.Select(static field => (string)field.GetRawConstantValue()!).Order(StringComparer.Ordinal), used);
    }

    [Fact]
    public void Every_descriptor_is_complete()
    {
        Assert.True(DiagnosticCatalog.All.Length > 100);
        Assert.All(DiagnosticCatalog.All, static descriptor =>
        {
            Assert.Same(descriptor, DiagnosticCatalog.Find(descriptor.Id));
            Assert.Matches("^[A-Z][A-Za-z0-9]+$", descriptor.Id);
            Assert.NotEqual("", descriptor.MessageFormat);
            Assert.DoesNotContain("  ", descriptor.MessageFormat, StringComparison.Ordinal);
            Assert.Equal(descriptor.IsPostgresCompatible, descriptor.SqlState is { Length: 5 });
            Assert.True(descriptor.IsPostgresCompatible || descriptor is { Hint: null, Detail: null, NamesPlace: false });
            Assert.True(descriptor.IsPostgresCompatible || descriptor.Severity == (descriptor.Id is "StatementTooDeep" or "InternalError" ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning));
        });
        Assert.Null(DiagnosticCatalog.Find("syntaxerror"));
        Assert.Null(DiagnosticCatalog.Find(""));
        Assert.Throws<ArgumentNullException>("id", static () => DiagnosticCatalog.Find(null!));
    }

    /// <summary>
    /// Every message of the corpus fits the descriptor with its id. The corpus has every message of PostgreSQL but the one for a
    /// literal that is too large; the one for bison's stack limit needs longer texts than are read here. That the messages are
    /// PostgreSQL's is what the gate compares (<c>ParserSpikeTests</c>).
    /// </summary>
    [Fact]
    public void The_messages_of_the_corpus_are_those_of_the_catalog()
    {
        var seen = new ConcurrentDictionary<string, bool>();
        var wrong = new ConcurrentBag<string>();
        Parallel.ForEach(CorpusInputs.Files.Values, file =>
        {
            for (int i = 0; i < file.Texts.Length; i++)
            {
                if (file.Texts[i].Length > 10_000)
                {
                    continue;
                }

                PgoRecord record = file.File.Records[i];
                var options = new ParseOptions
                {
                    BackslashQuote = record.BackslashQuote switch { BackslashQuote.Off => BackslashQuoteMode.Off, BackslashQuote.On => BackslashQuoteMode.On, _ => BackslashQuoteMode.SafeEncoding },
                };
                foreach (Diagnostic diagnostic in SyntaxTree.Parse(file.Texts[i], (SqlParseMode)record.Mode, options).Diagnostics)
                {
                    if (DiagnosticCatalog.Find(diagnostic.Id) is not { } descriptor || !Fits(diagnostic, descriptor))
                    {
                        wrong.Add($"{diagnostic.Id}: {diagnostic.Message}");
                    }

                    seen[diagnostic.Id] = true;
                }
            }
        });

        Assert.True(wrong.IsEmpty, string.Join('\n', wrong.Distinct().Take(10)));
        Assert.Equal(
            ["InternalError", "LiteralTooLarge", "LoneSurrogate", "MemoryExhausted", "NotDecided", "NotImplemented", "StatementTooDeep", "TextAfterNul"],
            DiagnosticCatalog.All.Select(static descriptor => descriptor.Id).Where(id => !seen.ContainsKey(id)).Order(StringComparer.Ordinal));
    }

    private static bool Fits(Diagnostic diagnostic, DiagnosticDescriptor descriptor)
    {
        string pattern = Regex.Escape(descriptor.MessageFormat).Replace("\\{0}", "(.|\n)*", StringComparison.Ordinal).Replace("\\{1}", "(.|\n)*", StringComparison.Ordinal);
        string place = descriptor.NamesPlace ? "( at or near \"(.|\n)*\"| at end of input)" : "";
        return Regex.IsMatch(diagnostic.Message, $"^{pattern}{place}\\z", RegexOptions.CultureInvariant)
            && (diagnostic.Severity, diagnostic.SqlState, diagnostic.Hint, diagnostic.Detail, diagnostic.IsPostgresCompatible)
                == (descriptor.Severity, descriptor.SqlState, descriptor.Hint, descriptor.Detail, descriptor.IsPostgresCompatible);
    }

    [Fact]
    public void Two_threads_can_ask_for_it_first()
    {
        // In a process of its own this would be a better test; here it holds that the tables do not need each other.
        string[] ids = ["SyntaxError", "UnterminatedString", "MissingClosingQuote"];
        Parallel.For(0, 64, i => Assert.NotNull(DiagnosticCatalog.Find(ids[i % 3])));
    }

    [GeneratedRegex("^(\\w{5})\\s+[EWS]\\s+ERRCODE_\\w+\\s+(\\w+)")]
    private static partial Regex ErrorCode();
}
