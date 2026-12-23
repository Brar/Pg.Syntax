using System.Globalization;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Generation;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle.Recording;

/// <summary>
/// Rebuilds the inputs that golden files only name (oracle.md 5.1: huge generated inputs are stored as generator
/// specs). The record's id proves that the rebuilt text is the recorded one.
/// </summary>
/// <remarks>
/// <c>gen:depth(rule,slot,depth)</c>: the depth suite's nesting of a cycle (oracle.md 6.6).
/// <c>gen:concat(count*text,count*text,…)</c>: each text repeated <c>count</c> times, one after the other; a text
/// uses the escaping of the canonical dumps, and a comma or a number sign inside it is written <c>\x2C</c> or
/// <c>\x23</c>. A depth spec carries its parse mode; a concatenation has the mode of its record.
/// </remarks>
public sealed class GeneratorSpecs
{
    // Finding the cycles takes a while, and they are the same for everyone. The suite itself has buffers.
    private static readonly Lazy<Dictionary<(int Rule, int Slot), DepthCycle>> s_cycles = new(static () =>
        new DepthSuite(GrammarData.Grammar).Cycles().ToDictionary(static cycle => (cycle.Rule.Index, cycle.Slot)));

    private readonly Lazy<DepthSuite> _suite = new(static () => new DepthSuite(GrammarData.Grammar));

    public static string Depth(DepthCycle cycle, int depth) =>
        string.Create(CultureInfo.InvariantCulture, $"gen:depth({cycle.Rule.Index},{cycle.Slot},{depth})");

    /// <summary>Between a spec and a label that says where the input is used: <c>gen:concat(…) # TV-056</c>.</summary>
    public const string LabelSeparator = " # ";

    public static string Concat(IEnumerable<(int Count, string Text)> terms) =>
        "gen:concat(" + string.Join(',', terms.Select(static term =>
            term.Count.ToString(CultureInfo.InvariantCulture) + "*" + CanonicalText.Escape(term.Text)
                .Replace(",", "\\x2C", StringComparison.Ordinal).Replace("#", "\\x23", StringComparison.Ordinal))) + ")";

    public static bool IsSpec(string origin) => origin.StartsWith("gen:", StringComparison.Ordinal);

    /// <summary>The text and the parse mode a spec stands for.</summary>
    public (string Text, RawParseMode Mode) Resolve(string spec)
    {
        int label = spec.IndexOf(LabelSeparator, StringComparison.Ordinal);
        spec = label < 0 ? spec : spec[..label];
        int open = spec.IndexOf('(', StringComparison.Ordinal);
        if (!IsSpec(spec) || open < 0 || spec[^1] != ')')
        {
            throw new InvalidDataException($"'{spec}' is no generator spec.");
        }

        string[] arguments = spec[(open + 1)..^1].Split(',');
        switch (spec[4..open])
        {
            case "depth" when arguments.Length == 3:
                if (!s_cycles.Value.TryGetValue((Number(arguments[0]), Number(arguments[1])), out DepthCycle? cycle)
                    || _suite.Value.BuildText(cycle, Number(arguments[2])) is not (string built, int mode))
                {
                    throw new InvalidDataException($"'{spec}' names no cycle of the grammar.");
                }

                return (built, (RawParseMode)mode);
            case "concat":
                var text = new System.Text.StringBuilder();
                foreach (string argument in arguments)
                {
                    int star = argument.IndexOf('*', StringComparison.Ordinal);
                    if (star <= 0)
                    {
                        throw new InvalidDataException($"'{spec}' has a term without a count.");
                    }

                    text.Insert(text.Length, CanonicalText.Unescape(argument[(star + 1)..]), Number(argument[..star]));
                }

                return (text.ToString(), RawParseMode.Default);
            default:
                throw new InvalidDataException($"'{spec}' is no known generator spec.");
        }

        static int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
