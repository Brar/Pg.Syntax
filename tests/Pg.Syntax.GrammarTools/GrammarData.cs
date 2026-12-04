using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pg.Syntax.GrammarTools;

/// <summary>
/// The committed grammar data of the pinned PostgreSQL release (Data/REL_19), written by
/// <c>OracleRunner grammar import</c> from the oracle build and embedded in this assembly.
/// </summary>
public static class GrammarData
{
    public const string TablesFileName = "gram.tables.json.gz";
    public const string ReportFileName = "gram.output.gz";

    /// <summary>scan.l of the pinned commit, as it is: the patterns of the lexer's reference model.</summary>
    public const string ScanLFileName = "scan.l.gz";

    private static readonly JsonSerializerOptions s_json = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly Lazy<Grammar> s_grammar = new(static () => new Grammar(ReadFile(Open(TablesFileName))));
    private static readonly Lazy<Automaton> s_automaton = new(static () => Automaton.Read(ReadText(Open(ReportFileName)), s_grammar.Value));

    private static readonly Lazy<Flex.ScanLModel> s_scanLModel = new(static () => new Flex.ScanLModel(
        Flex.FlexSpec.Parse(ReadText(Open(ScanLFileName))),
        s_grammar.Value.Keywords.Select(static keyword => KeyValuePair.Create(keyword.Text, keyword.Token))));

    /// <summary>The reference model of PostgreSQL's core lexer, on the committed scan.l. Loaded once.</summary>
    public static Flex.ScanLModel ScanLModel => s_scanLModel.Value;

    /// <summary>The grammar of the pinned release. Loaded once.</summary>
    public static Grammar Grammar => s_grammar.Value;

    /// <summary>Bison's automaton for <see cref="Grammar"/>, from the committed report. Loaded once.</summary>
    public static Automaton Automaton => s_automaton.Value;

    /// <summary>The reviewed names of functions and macros that gram.y calls and that never raise an error.</summary>
    public static IReadOnlySet<string> LoadPureHelpers()
    {
        using Stream stream = typeof(GrammarData).Assembly.GetManifestResourceStream("pure-helpers.txt")
            ?? throw new InvalidOperationException("The resource pure-helpers.txt is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var names = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is string line)
        {
            int comment = line.IndexOf('#', StringComparison.Ordinal);
            string name = (comment < 0 ? line : line[..comment]).Trim();
            if (name.Length > 0)
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static GrammarFile ReadFile(Stream gzip)
    {
        using var unzipped = new GZipStream(gzip, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<GrammarFile>(unzipped, s_json) ?? throw new InvalidDataException("The grammar file is empty.");
    }

    public static void WriteFile(GrammarFile file, string path)
    {
        using FileStream stream = File.Create(path);
        using var zipped = new GZipStream(stream, CompressionLevel.SmallestSize);
        JsonSerializer.Serialize(zipped, file, s_json);
    }

    public static void WriteReport(string report, string path)
    {
        using FileStream stream = File.Create(path);
        using var zipped = new GZipStream(stream, CompressionLevel.SmallestSize);
        zipped.Write(new UTF8Encoding(false).GetBytes(report));
    }

    public static string ReadText(Stream gzip)
    {
        using var unzipped = new GZipStream(gzip, CompressionMode.Decompress);
        using var reader = new StreamReader(unzipped, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Stream Open(string name) =>
        typeof(GrammarData).Assembly.GetManifestResourceStream("REL_19/" + name)
        ?? throw new InvalidOperationException($"The resource REL_19/{name} is missing: run `OracleRunner grammar import`.");
}
