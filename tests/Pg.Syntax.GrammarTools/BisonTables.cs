using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Pg.Syntax.GrammarTools;

/// <summary>
/// The parser tables bison 3.8.2 generated for the oracle build (gram.c), under yacc.c's own names.
/// Symbols are bison's internal numbers: tokens first (0 is the end of input), then the nonterminals.
/// Rules use the table index: 0 is padding, 1 is <c>$accept</c>; gram.output and bison's trace print index − 1.
/// </summary>
public sealed class BisonTables
{
    /// <summary>YYFINAL: the accepting state.</summary>
    public required int Final { get; init; }

    /// <summary>YYLAST: the last index of <see cref="Table"/> and <see cref="Check"/>.</summary>
    public required int Last { get; init; }

    /// <summary>YYNTOKENS: the number of terminals, the three internal ones included.</summary>
    public required int TokenCount { get; init; }

    /// <summary>YYNNTS: the number of nonterminals, <c>$accept</c> included.</summary>
    public required int NonterminalCount { get; init; }

    /// <summary>YYNRULES: the number of rules, <c>$accept</c> included.</summary>
    public required int RuleCount { get; init; }

    /// <summary>YYNSTATES.</summary>
    public required int StateCount { get; init; }

    /// <summary>YYMAXUTOK: the largest token code the lexer returns.</summary>
    public required int MaxUserToken { get; init; }

    /// <summary>YYPACT_NINF: the <see cref="Pact"/> value of a state that never reads a lookahead.</summary>
    public required int PactNinf { get; init; }

    /// <summary>YYTABLE_NINF: the <see cref="Table"/> value of an explicit error (%nonassoc).</summary>
    public required int TableNinf { get; init; }

    /// <summary>YYINITDEPTH: the initial stack size.</summary>
    public required int InitDepth { get; init; }

    /// <summary>YYMAXDEPTH: the stack size at which bison reports "memory exhausted".</summary>
    public required int MaxDepth { get; init; }

    /// <summary>yytranslate: the lexer's token code to the symbol number.</summary>
    public required int[] Translate { get; init; }

    public required int[] Pact { get; init; }

    /// <summary>yydefact: the default reduction of each state (a rule's table index), or 0 for an error.</summary>
    public required int[] DefAct { get; init; }

    public required int[] Pgoto { get; init; }

    public required int[] DefGoto { get; init; }

    public required int[] Table { get; init; }

    public required int[] Check { get; init; }

    /// <summary>yystos: the symbol that leads into each state.</summary>
    public required int[] Stos { get; init; }

    /// <summary>yyr1: the left-hand symbol of each rule.</summary>
    public required int[] R1 { get; init; }

    /// <summary>yyr2: the number of right-hand symbols of each rule.</summary>
    public required int[] R2 { get; init; }

    /// <summary>yyrline: the gram.y line of each rule.</summary>
    public required int[] RLine { get; init; }

    /// <summary>yytname: the name of each symbol, as bison prints it (<c>'('</c>, <c>IDENT</c>, <c>"end of file"</c>).</summary>
    public required string[] SymbolNames { get; init; }

    /// <summary>The token names of gram.h's <c>enum yytokentype</c>, in order.</summary>
    public required string[] TokenNames { get; init; }

    /// <summary>The lexer's code of each entry of <see cref="TokenNames"/>.</summary>
    public required int[] TokenCodes { get; init; }

    /// <summary>The symbol number of the end of input.</summary>
    public const int EndSymbol = 0;

    /// <summary>The symbol number of bison's "invalid token": every token the grammar does not know.</summary>
    public const int UndefinedSymbol = 2;

    public bool IsTerminal(int symbol) => symbol < TokenCount;

    /// <summary>
    /// The parser's reaction to a lookahead in a state, exactly as yacc.c's yybackup decides it.
    /// A positive value is the state to shift to, a negative one the rule to reduce (its table index, negated),
    /// and 0 is a syntax error. <paramref name="explicitError"/> tells a %nonassoc error entry from a missing one.
    /// </summary>
    public int Action(int state, int symbol, out bool explicitError)
    {
        explicitError = false;
        int n = Pact[state];
        if (n != PactNinf)
        {
            int k = n + symbol;
            if (k >= 0 && k <= Last && Check[k] == symbol)
            {
                int action = Table[k];
                if (action > 0)
                {
                    return action;
                }

                if (action == TableNinf)
                {
                    explicitError = true;
                    return 0;
                }

                return action;
            }
        }

        return -DefAct[state];
    }

    /// <summary>The state yacc.c's yyreduce enters after it reduced to <paramref name="lhs"/> with <paramref name="top"/> exposed.</summary>
    public int Goto(int top, int lhs)
    {
        int nonterminal = lhs - TokenCount;
        int k = Pgoto[nonterminal] + top;
        return k >= 0 && k <= Last && Check[k] == top ? Table[k] : DefGoto[nonterminal];
    }

    /// <summary>Whether the state reduces without reading a lookahead (bison: a consistent state).</summary>
    public bool IsConsistent(int state) => Pact[state] == PactNinf;
}

/// <summary>Reads the tables out of the gram.c and gram.h that bison wrote.</summary>
public static partial class GramCReader
{
    public static BisonTables Read(string gramC, string gramH)
    {
        (string[] tokenNames, int[] tokenCodes) = ReadTokenEnum(gramH);
        var tables = new BisonTables
        {
            Final = Constant(gramC, "YYFINAL"),
            Last = Constant(gramC, "YYLAST"),
            TokenCount = Constant(gramC, "YYNTOKENS"),
            NonterminalCount = Constant(gramC, "YYNNTS"),
            RuleCount = Constant(gramC, "YYNRULES"),
            StateCount = Constant(gramC, "YYNSTATES"),
            MaxUserToken = Constant(gramC, "YYMAXUTOK"),
            PactNinf = Constant(gramC, "YYPACT_NINF"),
            TableNinf = Constant(gramC, "YYTABLE_NINF"),
            InitDepth = Constant(gramC, "YYINITDEPTH"),
            MaxDepth = Constant(gramC, "YYMAXDEPTH"),
            Translate = Array(gramC, "yytranslate"),
            Pact = Array(gramC, "yypact"),
            DefAct = Array(gramC, "yydefact"),
            Pgoto = Array(gramC, "yypgoto"),
            DefGoto = Array(gramC, "yydefgoto"),
            Table = Array(gramC, "yytable"),
            Check = Array(gramC, "yycheck"),
            Stos = Array(gramC, "yystos"),
            R1 = Array(gramC, "yyr1"),
            R2 = Array(gramC, "yyr2"),
            RLine = Array(gramC, "yyrline"),
            SymbolNames = ReadSymbolNames(gramC),
            TokenNames = tokenNames,
            TokenCodes = tokenCodes,
        };
        Validate(tables);
        return tables;
    }

    /// <summary>Checks the sizes the tables must have by construction; a failure means the reader is wrong.</summary>
    public static void Validate(BisonTables t)
    {
        Require(t.Translate.Length == t.MaxUserToken + 1, "yytranslate");
        Require(t.Pact.Length == t.StateCount && t.DefAct.Length == t.StateCount && t.Stos.Length == t.StateCount, "per-state tables");
        Require(t.Pgoto.Length == t.NonterminalCount && t.DefGoto.Length == t.NonterminalCount, "per-nonterminal tables");
        Require(t.Table.Length == t.Last + 1 && t.Check.Length == t.Last + 1, "yytable and yycheck");
        Require(t.R1.Length == t.RuleCount + 1 && t.R2.Length == t.RuleCount + 1 && t.RLine.Length == t.RuleCount + 1, "per-rule tables");
        Require(t.SymbolNames.Length == t.TokenCount + t.NonterminalCount, "yytname");
        Require(t.TokenNames.Length == t.TokenCodes.Length && t.TokenNames.Length > 0, "the token enum");
        Require(t.SymbolNames[t.TokenCount] == "$accept" && t.R1[1] == t.TokenCount && t.R2[1] == 2, "the $accept rule");

        static void Require(bool condition, string what)
        {
            if (!condition)
            {
                throw new InvalidDataException($"gram.c: unexpected shape of {what}.");
            }
        }
    }

    private static int Constant(string text, string name)
    {
        Match match = Regex.Match(text, @"^#\s*define\s+" + name + @"\s+\(?(-?\d+)\)?\s*$", RegexOptions.Multiline);
        return match.Success
            ? int.Parse(match.Groups[1].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)
            : throw new InvalidDataException($"gram.c: #define {name} not found.");
    }

    private static int[] Array(string text, string name)
    {
        Match match = Regex.Match(text, @"^static const \w+ " + name + @"\[\] =\s*\{([^}]*)\};", RegexOptions.Multiline);
        if (!match.Success)
        {
            throw new InvalidDataException($"gram.c: table {name} not found.");
        }

        var values = new List<int>();
        foreach (Range range in match.Groups[1].ValueSpan.Split(','))
        {
            ReadOnlySpan<char> item = match.Groups[1].ValueSpan[range].Trim();
            if (!item.IsEmpty)
            {
                values.Add(int.Parse(item, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
            }
        }

        return [.. values];
    }

    private static string[] ReadSymbolNames(string text)
    {
        Match match = Regex.Match(text, @"^static const char \*const yytname\[\] =\s*\{(.*?)YY_NULLPTR\s*\};", RegexOptions.Multiline | RegexOptions.Singleline);
        if (!match.Success)
        {
            throw new InvalidDataException("gram.c: yytname not found.");
        }

        var names = new List<string>();
        ReadOnlySpan<char> body = match.Groups[1].ValueSpan;
        var name = new StringBuilder();
        int i = 0;
        while (i < body.Length)
        {
            if (body[i] != '"')
            {
                i++;
                continue;
            }

            name.Clear();
            for (i++; body[i] != '"'; i++)
            {
                if (body[i] == '\\')
                {
                    i++;
                }

                name.Append(body[i]);
            }

            i++;
            names.Add(name.ToString());
        }

        return [.. names];
    }

    private static (string[] Names, int[] Codes) ReadTokenEnum(string gramH)
    {
        Match block = Regex.Match(gramH, @"enum yytokentype\s*\{(.*?)\};", RegexOptions.Singleline);
        if (!block.Success)
        {
            throw new InvalidDataException("gram.h: enum yytokentype not found.");
        }

        var names = new List<string>();
        var codes = new List<int>();
        foreach (Match entry in TokenEnumEntry().Matches(block.Groups[1].Value))
        {
            string name = entry.Groups[1].Value;
            if (name.StartsWith("YY", StringComparison.Ordinal))
            {
                continue;   // YYEMPTY, YYEOF, YYerror, YYUNDEF
            }

            names.Add(name);
            codes.Add(int.Parse(entry.Groups[2].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
        }

        return ([.. names], [.. codes]);
    }

    [GeneratedRegex(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(-?\d+)", RegexOptions.Multiline)]
    private static partial Regex TokenEnumEntry();
}
