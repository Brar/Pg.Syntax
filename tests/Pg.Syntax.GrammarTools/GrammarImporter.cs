using System.Text.RegularExpressions;

namespace Pg.Syntax.GrammarTools;

/// <summary>
/// Builds the <see cref="GrammarFile"/> from the oracle build's artefacts (oracle.md 6.1 and 6.2) and checks the
/// pieces against each other: the gram.y reader must reproduce bison's rule tables exactly.
/// </summary>
public static partial class GrammarImporter
{
    private static readonly string[] s_cKeywords = ["if", "for", "while", "switch", "return", "sizeof", "do", "else", "case"];

    /// <summary>Error reporting itself. The action flags and the check sites account for these calls.</summary>
    private static readonly string[] s_reporting =
        ["ereport", "elog", "errcode", "errmsg", "errdetail", "errhint", "parser_errposition", "parser_yyerror"];

    /// <param name="pureHelpers">The reviewed names of functions and macros that never raise (Data/pure-helpers.txt).</param>
    /// <param name="unreviewed">The called names that are neither gram.y helpers nor reviewed; the import must fail on any.</param>
    public static GrammarFile Import(
        string gramY, string gramC, string gramH, string kwlistH, string stamp, IReadOnlySet<string> pureHelpers, out IReadOnlyList<string> unreviewed)
    {
        BisonTables tables = GramCReader.Read(gramC, gramH);
        GramYFile source = GramYReader.Read(gramY);

        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < tables.SymbolNames.Length; i++)
        {
            numbers[tables.SymbolNames[i]] = i;
        }

        // The reader against bison's tables: same rules, in the same order, on the same lines.
        Require(source.Rules.Count == tables.RuleCount - 1, $"gram.y has {source.Rules.Count} rules, the tables {tables.RuleCount - 1}");
        var ruleSymbols = new int[tables.RuleCount + 1][];
        ruleSymbols[0] = [];
        ruleSymbols[1] = [];
        for (int i = 0; i < source.Rules.Count; i++)
        {
            GramYRule rule = source.Rules[i];
            int index = i + 2;
            Require(numbers.TryGetValue(rule.Lhs, out int lhs) && lhs >= tables.TokenCount, $"gram.y:{rule.Line}: {rule.Lhs} is no nonterminal of the tables");
            Require(tables.R1[index] == lhs, $"gram.y:{rule.Line}: rule {index} is {rule.Lhs}, but yyr1 says {tables.SymbolNames[tables.R1[index]]}");
            Require(tables.R2[index] == rule.Rhs.Count, $"gram.y:{rule.Line}: rule {index} ({rule.Lhs}) has {rule.Rhs.Count} symbols, but yyr2 says {tables.R2[index]}");
            Require(tables.RLine[index] == rule.Line, $"gram.y:{rule.Line}: rule {index} ({rule.Lhs}) is on line {rule.Line}, but yyrline says {tables.RLine[index]}");
            ruleSymbols[index] = new int[rule.Rhs.Count];
            for (int k = 0; k < rule.Rhs.Count; k++)
            {
                Require(numbers.TryGetValue(rule.Rhs[k], out ruleSymbols[index][k]), $"gram.y:{rule.Line}: unknown symbol {rule.Rhs[k]}");
            }

            Require(rule.PrecToken is null || (numbers.TryGetValue(rule.PrecToken, out int prec) && prec < tables.TokenCount), $"gram.y:{rule.Line}: %prec {rule.PrecToken} is no token");
        }

        int nonterminals = source.Rules.Select(static rule => rule.Lhs).Distinct(StringComparer.Ordinal).Count();
        Require(nonterminals == tables.NonterminalCount - 1, $"gram.y defines {nonterminals} nonterminals, the tables have {tables.NonterminalCount - 1}");
        foreach (GramYSymbol symbol in source.Symbols)
        {
            Require(numbers.TryGetValue(symbol.Name, out int number) && number < tables.TokenCount == symbol.IsToken, $"gram.y declares {symbol.Name} differently from the tables");
        }

        Keyword[] keywords = ReadKeywords(kwlistH);
        foreach (Keyword keyword in keywords)
        {
            Require(numbers.TryGetValue(keyword.Token, out int number) && number < tables.TokenCount, $"kwlist.h: {keyword.Token} is no token of the grammar");
        }

        // Helpers: which of gram.y's own functions can raise, directly or through each other.
        var helperCalls = source.Functions.ToDictionary(static function => function.Name, static function => Calls(function.Body), StringComparer.Ordinal);
        var raising = new HashSet<string>(StringComparer.Ordinal);
        var warning = new HashSet<string>(StringComparer.Ordinal);
        foreach (GramYFunction function in source.Functions)
        {
            string code = CCode.StripNonCode(function.Body);
            if (RaisesDirectly().IsMatch(code))
            {
                raising.Add(function.Name);
            }

            if (WarnsDirectly().IsMatch(code))
            {
                warning.Add(function.Name);
            }
        }

        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach ((string name, string[] calls) in helperCalls)
            {
                changed |= calls.Any(raising.Contains) && raising.Add(name);
                changed |= calls.Any(warning.Contains) && warning.Add(name);
            }
        }

        foreach (string[] calls in helperCalls.Values)
        {
            unknown.UnionWith(calls.Where(call => !helperCalls.ContainsKey(call) && !pureHelpers.Contains(call)));
        }

        // Rules.
        var rules = new RuleInfo[tables.RuleCount + 1];
        var noInfo = new RuleInfo(null, "", 0, ActionFlags.None, []);
        rules[0] = noInfo;
        rules[1] = noInfo;
        for (int i = 0; i < source.Rules.Count; i++)
        {
            GramYRule rule = source.Rules[i];
            string code = CCode.StripNonCode(rule.Action);
            string[] calls = Calls(rule.Action);
            ActionFlags flags = ActionFlags.None;
            if (ErrorDirectly().IsMatch(code))
            {
                flags |= ActionFlags.RaisesError;
            }

            if (YyerrorDirectly().IsMatch(code))
            {
                flags |= ActionFlags.CallsYyerror;
            }

            if (WarnsDirectly().IsMatch(code) || calls.Any(warning.Contains))
            {
                flags |= ActionFlags.Warns;
            }

            if (calls.Any(raising.Contains))
            {
                flags |= ActionFlags.RaisingHelper;
            }

            foreach (string call in calls)
            {
                if (!helperCalls.ContainsKey(call) && !pureHelpers.Contains(call))
                {
                    flags |= ActionFlags.UnreviewedCall;
                    unknown.Add(call);
                }
            }

            rules[i + 2] = new RuleInfo(rule.PrecToken, rule.Action, rule.ActionLine, flags, calls);
        }

        // Check sites, in source order.
        var sites = new List<CheckSite>();
        sites.AddRange(FindSites(source.Prologue, 1, 0, "(prologue)"));
        for (int i = 0; i < source.Rules.Count; i++)
        {
            sites.AddRange(FindSites(source.Rules[i].Action, source.Rules[i].ActionLine, i + 2, null));
        }

        foreach (GramYFunction function in source.Functions)
        {
            sites.AddRange(FindSites(function.Body, function.Line, 0, function.Name));
        }

        unreviewed = [.. unknown];
        return new GrammarFile
        {
            Stamp = stamp.Trim(),
            Tables = tables,
            Symbols = [.. source.Symbols.Select(static symbol => new SymbolInfo(symbol.Name, symbol.TypeTag, symbol.PrecedenceLevel, symbol.Associativity))],
            RuleSymbols = ruleSymbols,
            Rules = rules,
            Keywords = keywords,
            Helpers =
            [
                .. source.Functions.Select(function =>
                    new HelperInfo(function.Name, function.Line, raising.Contains(function.Name), warning.Contains(function.Name), helperCalls[function.Name])),
            ],
            CheckSites = [.. sites.OrderBy(static site => site.Line)],
            GramYLineCount = source.LineCount,
        };
    }

    /// <summary>The keywords of kwlist.h, in file order.</summary>
    public static Keyword[] ReadKeywords(string kwlistH)
    {
        var keywords = new List<Keyword>();
        foreach (Match match in KeywordLine().Matches(kwlistH))
        {
            KeywordCategory category = match.Groups[3].Value switch
            {
                "UNRESERVED_KEYWORD" => KeywordCategory.Unreserved,
                "COL_NAME_KEYWORD" => KeywordCategory.ColName,
                "TYPE_FUNC_NAME_KEYWORD" => KeywordCategory.TypeFuncName,
                "RESERVED_KEYWORD" => KeywordCategory.Reserved,
                string other => throw new InvalidDataException($"kwlist.h: unknown category {other}."),
            };
            keywords.Add(new Keyword(match.Groups[1].Value, match.Groups[2].Value, category, match.Groups[4].Value == "BARE_LABEL"));
        }

        return [.. keywords];
    }

    /// <summary>The names an action or function calls like a function, sorted; C's own keywords are left out.</summary>
    private static string[] Calls(string text)
    {
        var calls = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match match in CallName().Matches(CCode.StripNonCode(text)))
        {
            string name = match.Groups[1].Value;
            if (!s_cKeywords.Contains(name) && !s_reporting.Contains(name))
            {
                calls.Add(name);
            }
        }

        return [.. calls];
    }

    private static IEnumerable<CheckSite> FindSites(string text, int firstLine, int rule, string? function)
    {
        string code = CCode.StripNonCode(text, keepStrings: true);
        foreach (Match match in SiteStart().Matches(code))
        {
            // #define parser_yyerror(msg) is the macro's definition, not a use.
            int lineStart = code.AsSpan(0, match.Index).LastIndexOf('\n') + 1;
            if (code.AsSpan(lineStart, match.Index - lineStart).TrimStart().StartsWith("#define", StringComparison.Ordinal))
            {
                continue;
            }

            int open = code.IndexOf("(", match.Index, StringComparison.Ordinal);
            string call = code[match.Index..BalancedEnd(code, open)];
            // elog(ERROR) marks a state the grammar cannot produce ("unexpected node type"): listed, but no check.
            string kind = !match.Groups[2].Success ? "yyerror" : match.Groups[1].Value == "elog" ? "internal" : match.Groups[2].Value;
            int line = firstLine + code.AsSpan(0, match.Index).Count('\n');
            Match errorCode = ErrorCode().Match(call);
            yield return new CheckSite(
                line,
                kind,
                rule,
                function,
                errorCode.Success ? errorCode.Groups[1].Value : null,
                kind switch
                {
                    "yyerror" => Literal(call, "parser_yyerror") ?? "(not a literal)",
                    "internal" => StringLiteral().Match(call) is { Success: true } literal ? literal.Groups[1].Value : "",
                    _ => Literal(call, "errmsg") ?? "",
                },
                Literal(call, "errdetail"),
                Literal(call, "errhint"),
                Argument(call, "parser_errposition"));
        }
    }

    /// <summary>The index after the parenthesis that closes the one at <paramref name="open"/>.</summary>
    private static int BalancedEnd(string code, int open)
    {
        int depth = 0;
        int line = 0;
        int i = open;
        while (i < code.Length)
        {
            if (CCode.TrySkipNonCode(code, ref i, ref line))
            {
                continue;
            }

            char c = code[i++];
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')' && --depth == 0)
            {
                return i;
            }
        }

        throw new InvalidDataException("gram.y: an ereport call is not closed.");
    }

    /// <summary>The string literal that starts the arguments of <paramref name="function"/>, adjacent literals joined.</summary>
    private static string? Literal(string call, string function)
    {
        Match match = Regex.Match(call, @"\b" + function + @"\s*\(\s*((?:""(?:[^""\\]|\\.)*""\s*)+)");
        return match.Success ? string.Concat(StringLiteral().Matches(match.Groups[1].Value).Select(static literal => literal.Groups[1].Value)) : null;
    }

    private static string? Argument(string call, string function)
    {
        int start = call.IndexOf(function + "(", StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        int open = start + function.Length;
        return call[(open + 1)..(BalancedEnd(call, open) - 1)].Trim();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException("Grammar import: " + message + ".");
        }
    }

    [GeneratedRegex(@"\b(ereport|elog)\s*\(\s*ERROR\b|\bparser_yyerror\s*\(")]
    private static partial Regex RaisesDirectly();

    [GeneratedRegex(@"\b(ereport|elog)\s*\(\s*ERROR\b")]
    private static partial Regex ErrorDirectly();

    [GeneratedRegex(@"\bparser_yyerror\s*\(")]
    private static partial Regex YyerrorDirectly();

    [GeneratedRegex(@"\b(ereport|elog)\s*\(\s*WARNING\b")]
    private static partial Regex WarnsDirectly();

    [GeneratedRegex(@"\b(ereport|elog)\s*\(\s*(ERROR|WARNING)\b|\bparser_yyerror\s*\(")]
    private static partial Regex SiteStart();

    [GeneratedRegex(@"\berrcode\s*\(\s*(\w+)\s*\)")]
    private static partial Regex ErrorCode();

    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""")]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"(?<![\w.>])([A-Za-z_]\w*)\s*\(")]
    private static partial Regex CallName();

    [GeneratedRegex(@"^PG_KEYWORD\(""([^""]+)"",\s*(\w+),\s*(\w+),\s*(\w+)\)", RegexOptions.Multiline)]
    private static partial Regex KeywordLine();
}
