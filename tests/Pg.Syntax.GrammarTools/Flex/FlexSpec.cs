using System.Globalization;

namespace Pg.Syntax.GrammarTools.Flex;

/// <summary>A rule of a flex file: a pattern, and the start conditions in which it applies.</summary>
/// <param name="Index">The rule's place in the file. On a tie in length the rule with the lower index wins.</param>
/// <param name="StartConditions">The conditions named before the pattern or by an enclosing block; empty for none.</param>
/// <param name="Pattern">The pattern as written, or <c>&lt;&lt;EOF&gt;&gt;</c>.</param>
/// <param name="Line">The line in the file, counted from 1.</param>
public sealed record FlexRule(int Index, IReadOnlyList<string> StartConditions, string Pattern, int Line)
{
    public const string EndOfFile = "<<EOF>>";

    public bool IsEndOfFile => Pattern == EndOfFile;

    /// <summary>The rule as one string: <c>&lt;xb,xh&gt;{quote}</c>.</summary>
    public string Key => (StartConditions.Count == 0 ? "" : "<" + string.Join(',', StartConditions) + ">") + Pattern;
}

/// <summary>
/// What a flex input file says about matching: its named definitions, its exclusive start conditions and its
/// rules in order. The actions are C and are not read. This reads the subset of flex that PostgreSQL's
/// <c>scan.l</c> uses, and refuses what it does not know.
/// </summary>
public sealed class FlexSpec
{
    private FlexSpec(Dictionary<string, string> definitions, List<string> exclusive, List<string> options, List<FlexRule> rules)
    {
        Definitions = definitions;
        ExclusiveStartConditions = exclusive;
        Options = options;
        Rules = rules;
    }

    public IReadOnlyDictionary<string, string> Definitions { get; }

    public IReadOnlyList<string> ExclusiveStartConditions { get; }

    public IReadOnlyList<string> Options { get; }

    public IReadOnlyList<FlexRule> Rules { get; }

    public static FlexSpec Parse(string source)
    {
        string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var definitions = new Dictionary<string, string>(StringComparer.Ordinal);
        var exclusive = new List<string>();
        var options = new List<string>();
        var rules = new List<FlexRule>();

        // The definitions section.
        int i = 0;
        for (; i < lines.Length && lines[i] != "%%"; i++)
        {
            string line = lines[i];
            if (line.StartsWith("%top{", StringComparison.Ordinal))
            {
                while (lines[i] != "}")
                {
                    i++;
                }
            }
            else if (line == "%{")
            {
                while (lines[i] != "%}")
                {
                    i++;
                }
            }
            else if (line.StartsWith("/*", StringComparison.Ordinal))
            {
                while (!lines[i].Contains("*/", StringComparison.Ordinal))
                {
                    i++;
                }
            }
            else if (line.StartsWith("%option ", StringComparison.Ordinal))
            {
                options.Add(line["%option ".Length..].Trim());
            }
            else if (line.StartsWith("%x ", StringComparison.Ordinal))
            {
                exclusive.AddRange(line[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries));
            }
            else if (line.Length > 0 && line[0] == '%')
            {
                throw new InvalidDataException($"Line {i + 1}: an unknown directive: {line}");
            }
            else if (line.Length > 0 && !char.IsWhiteSpace(line[0]))
            {
                int nameEnd = line.AsSpan().IndexOfAny(' ', '\t');
                if (nameEnd < 0)
                {
                    throw new InvalidDataException($"Line {i + 1}: a definition without a pattern: {line}");
                }

                definitions.Add(line[..nameEnd], line[nameEnd..].Trim());
            }
        }

        // The rules section. A rule starts in the first column; everything indented is an action.
        IReadOnlyList<string> block = [];
        for (i++; i < lines.Length && lines[i] != "%%"; i++)
        {
            string line = lines[i];
            if (line.Length == 0 || char.IsWhiteSpace(line[0]))
            {
                continue;
            }

            if (line[0] == '}')
            {
                block = [];
                continue;
            }

            IReadOnlyList<string> conditions = block;
            string rest = line;
            if (line[0] == '<' && !line.StartsWith(FlexRule.EndOfFile, StringComparison.Ordinal))
            {
                int close = line.IndexOf('>', StringComparison.Ordinal);
                conditions = line[1..close].Split(',');
                rest = line[(close + 1)..];
                if (rest.Trim() == "{")
                {
                    block = conditions;
                    continue;
                }
            }

            string pattern = rest.StartsWith(FlexRule.EndOfFile, StringComparison.Ordinal) ? FlexRule.EndOfFile : rest[..PatternLength(rest)];
            rules.Add(new FlexRule(rules.Count, conditions, pattern, i + 1));
        }

        return new FlexSpec(definitions, exclusive, options, rules);
    }

    /// <summary>A pattern ends at the first blank outside a character class and outside quotes.</summary>
    private static int PatternLength(string text)
    {
        bool inClass = false;
        bool inQuotes = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
            }
            else if (inClass)
            {
                inClass = c != ']';
            }
            else if (inQuotes)
            {
                inQuotes = c != '"';
            }
            else if (c == '[')
            {
                inClass = true;
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c is ' ' or '\t')
            {
                return i;
            }
        }

        return text.Length;
    }
}

/// <summary>A flex pattern as a tree.</summary>
internal abstract record FlexNode
{
    /// <summary>One byte out of a set.</summary>
    internal sealed record Bytes(bool[] Set) : FlexNode;

    internal sealed record Sequence(IReadOnlyList<FlexNode> Parts) : FlexNode;

    internal sealed record Choice(IReadOnlyList<FlexNode> Alternatives) : FlexNode;

    /// <summary>Between <paramref name="Min"/> and <paramref name="Max"/> repetitions; a negative maximum is no limit.</summary>
    internal sealed record Repeat(FlexNode Inner, int Min, int Max) : FlexNode;
}

/// <summary>Reads flex patterns over bytes (<c>%option 8bit</c>): the syntax that scan.l uses.</summary>
internal sealed class FlexPatternParser(IReadOnlyDictionary<string, string> definitions)
{
    private readonly Dictionary<string, FlexNode> _expanded = new(StringComparer.Ordinal);
    private string _text = "";
    private int _p;

    public FlexNode Parse(string pattern)
    {
        (string savedText, int savedPosition) = (_text, _p);
        (_text, _p) = (pattern, 0);
        FlexNode node = ParseChoice();
        if (_p != _text.Length)
        {
            throw new InvalidDataException($"The pattern {pattern} has an unexpected '{_text[_p]}' at {_p}.");
        }

        (_text, _p) = (savedText, savedPosition);
        return node;
    }

    private bool At(char c) => _p < _text.Length && _text[_p] == c;

    private FlexNode ParseChoice()
    {
        var alternatives = new List<FlexNode> { ParseSequence() };
        while (At('|'))
        {
            _p++;
            alternatives.Add(ParseSequence());
        }

        return alternatives.Count == 1 ? alternatives[0] : new FlexNode.Choice(alternatives);
    }

    private FlexNode ParseSequence()
    {
        var parts = new List<FlexNode>();
        while (_p < _text.Length && _text[_p] is not ('|' or ')'))
        {
            parts.Add(ParsePostfix());
        }

        return parts.Count == 1 ? parts[0] : new FlexNode.Sequence(parts);
    }

    private FlexNode ParsePostfix()
    {
        FlexNode node = ParseAtom();
        while (_p < _text.Length)
        {
            char c = _text[_p];
            if (c == '*')
            {
                node = new FlexNode.Repeat(node, 0, -1);
            }
            else if (c == '+')
            {
                node = new FlexNode.Repeat(node, 1, -1);
            }
            else if (c == '?')
            {
                node = new FlexNode.Repeat(node, 0, 1);
            }
            else if (c == '{' && _p + 1 < _text.Length && char.IsAsciiDigit(_text[_p + 1]))
            {
                // {n}, {n,} or {n,m}
                int close = _p + _text.AsSpan(_p).IndexOf('}');
                string[] bounds = _text[(_p + 1)..close].Split(',');
                int min = int.Parse(bounds[0], CultureInfo.InvariantCulture);
                int max = bounds.Length == 1 ? min : bounds[1].Length == 0 ? -1 : int.Parse(bounds[1], CultureInfo.InvariantCulture);
                node = new FlexNode.Repeat(node, min, max);
                _p = close;
            }
            else
            {
                break;
            }

            _p++;
        }

        return node;
    }

    private FlexNode ParseAtom()
    {
        char c = _text[_p++];
        switch (c)
        {
            case '(':
                FlexNode inner = ParseChoice();
                Expect(')');
                return inner;
            case '{':
                // A definition. flex puts its text in parentheses.
                int close = _p + _text.AsSpan(_p).IndexOf('}');
                string name = _text[_p..close];
                _p = close + 1;
                if (!_expanded.TryGetValue(name, out FlexNode? definition))
                {
                    if (!definitions.TryGetValue(name, out string? text))
                    {
                        throw new InvalidDataException($"The pattern {_text} uses the unknown definition {name}.");
                    }

                    definition = Parse(text);
                    _expanded.Add(name, definition);
                }

                return definition;
            case '[':
                return ParseClass();
            case '"':
                var bytes = new List<FlexNode>();
                while (!At('"'))
                {
                    bytes.Add(Single(_text[_p] == '\\' ? ParseEscape(ref _p) : (byte)_text[_p++]));
                }

                _p++;
                return bytes.Count == 1 ? bytes[0] : new FlexNode.Sequence(bytes);
            case '.':
                // Any byte but a line feed.
                bool[] any = new bool[256];
                Array.Fill(any, true);
                any['\n'] = false;
                return new FlexNode.Bytes(any);
            case '\\':
                _p--;
                return Single(ParseEscape(ref _p));
            case '*' or '+' or '?' or ')' or '|' or ']' or '}' or '/' or '^' or '$' or '<' or '>':
                throw new InvalidDataException($"The pattern {_text} has an operator this reader does not know: '{c}' at {_p - 1}.");
            default:
                return Single((byte)c);
        }
    }

    private void Expect(char c)
    {
        if (!At(c))
        {
            throw new InvalidDataException($"The pattern {_text} lacks a '{c}' at {_p}.");
        }

        _p++;
    }

    private static FlexNode.Bytes Single(byte value)
    {
        bool[] set = new bool[256];
        set[value] = true;
        return new FlexNode.Bytes(set);
    }

    /// <summary>A character class. A negated class matches a line feed too, unless it names it.</summary>
    private FlexNode.Bytes ParseClass()
    {
        bool negated = At('^');
        if (negated)
        {
            _p++;
        }

        bool[] set = new bool[256];
        while (!At(']'))
        {
            byte first = _text[_p] == '\\' ? ParseEscape(ref _p) : (byte)_text[_p++];
            byte last = first;
            if (At('-') && _p + 1 < _text.Length && _text[_p + 1] != ']')
            {
                _p++;
                last = _text[_p] == '\\' ? ParseEscape(ref _p) : (byte)_text[_p++];
            }

            for (int b = first; b <= last; b++)
            {
                set[b] = true;
            }
        }

        _p++;
        if (negated)
        {
            for (int b = 0; b < 256; b++)
            {
                set[b] = !set[b];
            }
        }

        return new FlexNode.Bytes(set);
    }

    /// <summary>A backslash escape: a control character by letter, a byte in octal, or the character itself.</summary>
    private byte ParseEscape(ref int p)
    {
        char c = _text[p + 1];
        p += 2;
        switch (c)
        {
            case 'n':
                return (byte)'\n';
            case 'r':
                return (byte)'\r';
            case 't':
                return (byte)'\t';
            case 'f':
                return (byte)'\f';
            case 'v':
                return (byte)'\v';
            case 'b':
                return (byte)'\b';
            case 'a':
                return 7;
            case >= '0' and <= '7':
                int value = c - '0';
                for (int digits = 1; digits < 3 && p < _text.Length && _text[p] is >= '0' and <= '7'; digits++)
                {
                    value = (value * 8) + (_text[p++] - '0');
                }

                return (byte)value;
            case 'x':
                throw new InvalidDataException($"The pattern {_text} uses a hexadecimal escape, which this reader does not know.");
            default:
                return (byte)c;
        }
    }
}
