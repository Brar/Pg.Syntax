using System.Collections.Frozen;

namespace Pg.Syntax.GrammarTools;

/// <summary>The keyword categories of kwlist.h.</summary>
public enum KeywordCategory
{
    Unreserved,
    ColName,
    TypeFuncName,
    Reserved,
}

/// <summary>A keyword of kwlist.h.</summary>
/// <param name="Text">The keyword in lower case, as the lexer compares it.</param>
/// <param name="Token">The grammar's token name, for example <c>ABORT_P</c>.</param>
/// <param name="BareLabel">Whether it can be a column label without AS.</param>
public sealed record Keyword(string Text, string Token, KeywordCategory Category, bool BareLabel);

/// <summary>What an action of gram.y can do besides building its node.</summary>
[Flags]
public enum ActionFlags
{
    None = 0,

    /// <summary>The action itself contains <c>ereport(ERROR</c>.</summary>
    RaisesError = 1,

    /// <summary>The action itself calls <c>parser_yyerror</c>.</summary>
    CallsYyerror = 2,

    /// <summary>The action calls a gram.y helper that can raise an error.</summary>
    RaisingHelper = 4,

    /// <summary>The action calls a function that is neither a gram.y helper nor on the reviewed list of pure helpers.</summary>
    UnreviewedCall = 8,

    /// <summary>The action emits a WARNING, itself or through a helper.</summary>
    Warns = 16,

    /// <summary>Every flag that means the action can end the parse with an error.</summary>
    CanRaise = RaisesError | CallsYyerror | RaisingHelper | UnreviewedCall,
}

/// <summary>A declared attribute set of a grammar symbol.</summary>
public sealed record SymbolInfo(string Name, string? TypeTag, int PrecedenceLevel, Associativity Associativity);

/// <summary>What gram.y says about a rule beyond its symbols, which the tables hold.</summary>
/// <param name="PrecToken">The token of an explicit <c>%prec</c>, or null.</param>
/// <param name="Action">The action with its braces, or the empty string.</param>
/// <param name="Calls">The functions and function-like macros the action calls, sorted.</param>
public sealed record RuleInfo(string? PrecToken, string Action, int ActionLine, ActionFlags Flags, string[] Calls);

/// <summary>A C function of gram.y's epilogue.</summary>
/// <param name="Raises">Whether it can raise an error, itself or through another helper.</param>
/// <param name="Calls">The functions and function-like macros it calls, sorted.</param>
public sealed record HelperInfo(string Name, int Line, bool Raises, bool Warns, string[] Calls);

/// <summary>One place in gram.y that reports an error or a warning.</summary>
/// <param name="Line">The gram.y line of the <c>ereport(</c> or <c>parser_yyerror(</c>.</param>
/// <param name="Kind">
/// <c>ERROR</c> or <c>WARNING</c> (ereport), <c>yyerror</c> (parser_yyerror), or <c>internal</c> for an
/// <c>elog(ERROR)</c> that guards a state the grammar cannot produce.
/// </param>
/// <param name="Rule">The table index of the rule whose action holds the site, or 0 inside a helper.</param>
/// <param name="Function">The helper that holds the site, or null inside an action.</param>
/// <param name="ErrorCode">The <c>ERRCODE_…</c> macro, or null (parser_yyerror: syntax error).</param>
/// <param name="Message">The message literal, as written.</param>
/// <param name="Position">The argument of <c>parser_errposition</c>, or null.</param>
public sealed record CheckSite(int Line, string Kind, int Rule, string? Function, string? ErrorCode, string Message, string? Detail, string? Hint, string? Position);

/// <summary>The serialized form of everything GrammarTools knows about the oracle build's grammar.</summary>
public sealed class GrammarFile
{
    /// <summary>The oracle build's BUILDINFO line: commit, bison, flex and gcc versions.</summary>
    public required string Stamp { get; init; }

    public required BisonTables Tables { get; init; }

    /// <summary>The declared symbols of gram.y, in declaration order.</summary>
    public required SymbolInfo[] Symbols { get; init; }

    /// <summary>
    /// The right-hand symbols of each rule as symbol numbers, indexed like the tables. yacc.c needs no such table,
    /// so they come from gram.y; entries 0 and 1 (padding and <c>$accept</c>) are empty.
    /// </summary>
    public required int[][] RuleSymbols { get; init; }

    /// <summary>Indexed like the tables: entries 0 and 1 (padding and <c>$accept</c>) are empty.</summary>
    public required RuleInfo[] Rules { get; init; }

    public required Keyword[] Keywords { get; init; }

    public required HelperInfo[] Helpers { get; init; }

    public required CheckSite[] CheckSites { get; init; }

    public required int GramYLineCount { get; init; }
}

/// <summary>A terminal or nonterminal of the grammar.</summary>
public sealed class GrammarSymbol
{
    /// <summary>Bison's symbol number: terminals first, then nonterminals.</summary>
    public required int Number { get; init; }

    /// <summary>The name as gram.output prints it: <c>IDENT</c>, <c>'('</c>, <c>$end</c>, <c>a_expr</c>.</summary>
    public required string Name { get; init; }

    public required bool IsTerminal { get; init; }

    public string? TypeTag { get; init; }

    public int PrecedenceLevel { get; init; }

    public Associativity Associativity { get; init; }

    /// <summary>The keyword behind a keyword token, or null.</summary>
    public Keyword? Keyword { get; init; }

    public override string ToString() => Name;
}

/// <summary>A rule of the grammar.</summary>
public sealed class GrammarRule
{
    /// <summary>The table index (oracle.md 6.1): 1 is <c>$accept</c>. gram.output prints <see cref="ReportNumber"/>.</summary>
    public required int Index { get; init; }

    public int ReportNumber => Index - 1;

    public required GrammarSymbol Lhs { get; init; }

    public required IReadOnlyList<GrammarSymbol> Rhs { get; init; }

    /// <summary>The gram.y line (yyrline).</summary>
    public required int Line { get; init; }

    public required RuleInfo Info { get; init; }

    /// <summary>The rule's precedence: that of its %prec token, else of its last terminal; 0 for none.</summary>
    public required int PrecedenceLevel { get; init; }

    public bool CanRaise => (Info.Flags & ActionFlags.CanRaise) != 0;

    public override string ToString() =>
        Rhs.Count == 0 ? $"{Lhs.Name}: %empty" : $"{Lhs.Name}: {string.Join(' ', Rhs.Select(static symbol => symbol.Name))}";
}

/// <summary>The grammar of the oracle build: bison's tables joined with what gram.y and kwlist.h say.</summary>
public sealed class Grammar
{
    private readonly FrozenDictionary<string, GrammarSymbol> _symbolsByName;
    private readonly GrammarRule[][] _rulesByLhs;

    public Grammar(GrammarFile file)
    {
        File = file;
        BisonTables t = file.Tables;
        var declared = file.Symbols.ToDictionary(static symbol => symbol.Name, StringComparer.Ordinal);
        var keywords = file.Keywords.ToDictionary(static keyword => keyword.Token, StringComparer.Ordinal);

        var symbols = new GrammarSymbol[t.SymbolNames.Length];
        for (int i = 0; i < symbols.Length; i++)
        {
            string name = i switch
            {
                BisonTables.EndSymbol => "$end",
                BisonTables.UndefinedSymbol => "$undefined",
                _ => t.SymbolNames[i],
            };
            declared.TryGetValue(name, out SymbolInfo? info);
            keywords.TryGetValue(name, out Keyword? keyword);
            symbols[i] = new GrammarSymbol
            {
                Number = i,
                Name = name,
                IsTerminal = i < t.TokenCount,
                TypeTag = info?.TypeTag,
                PrecedenceLevel = info?.PrecedenceLevel ?? 0,
                Associativity = info?.Associativity ?? Associativity.None,
                Keyword = keyword,
            };
        }

        Symbols = symbols;
        _symbolsByName = symbols.ToFrozenDictionary(static symbol => symbol.Name, StringComparer.Ordinal);

        // Rules: the right-hand sides are not in yacc.c's tables, so they come from the stored gram.y rules.
        var rules = new GrammarRule[t.RuleCount + 1];
        var emptyInfo = new RuleInfo(null, "", 0, ActionFlags.None, []);
        for (int index = 1; index <= t.RuleCount; index++)
        {
            RuleInfo info = index < file.Rules.Length ? file.Rules[index] ?? emptyInfo : emptyInfo;
            GrammarSymbol[] rhs = index == 1
                ? [symbols[t.R1[2]], symbols[BisonTables.EndSymbol]]
                : [.. file.RuleSymbols[index].Select(number => symbols[number])];
            int precedence = info.PrecToken is not null
                ? _symbolsByName[info.PrecToken].PrecedenceLevel
                : rhs.LastOrDefault(static symbol => symbol.IsTerminal)?.PrecedenceLevel ?? 0;
            rules[index] = new GrammarRule
            {
                Index = index,
                Lhs = symbols[t.R1[index]],
                Rhs = rhs,
                Line = t.RLine[index],
                Info = info,
                PrecedenceLevel = precedence,
            };
        }

        rules[0] = rules[1];    // padding: never a real rule; keeps the array free of nulls
        Rules = rules;
        _rulesByLhs = new GrammarRule[symbols.Length][];
        foreach (IGrouping<int, GrammarRule> group in rules.Skip(1).GroupBy(static rule => rule.Lhs.Number))
        {
            _rulesByLhs[group.Key] = [.. group];
        }

        Keywords = file.Keywords;
    }

    public GrammarFile File { get; }

    public BisonTables Tables => File.Tables;

    /// <summary>Every symbol by its number.</summary>
    public IReadOnlyList<GrammarSymbol> Symbols { get; }

    /// <summary>Every rule by its table index; index 0 is padding and repeats rule 1.</summary>
    public IReadOnlyList<GrammarRule> Rules { get; }

    public IReadOnlyList<Keyword> Keywords { get; }

    public IEnumerable<GrammarSymbol> Terminals => Symbols.Take(Tables.TokenCount);

    public IEnumerable<GrammarSymbol> Nonterminals => Symbols.Skip(Tables.TokenCount);

    /// <summary>The rules with table index 2 and up: every rule gram.y wrote.</summary>
    public IEnumerable<GrammarRule> SourceRules => Rules.Skip(2);

    public GrammarSymbol Symbol(string name) =>
        _symbolsByName.TryGetValue(name, out GrammarSymbol? symbol) ? symbol : throw new ArgumentException($"The grammar has no symbol '{name}'.", nameof(name));

    public bool TryGetSymbol(string name, out GrammarSymbol? symbol) => _symbolsByName.TryGetValue(name, out symbol);

    /// <summary>The alternatives of a nonterminal, in source order.</summary>
    public IReadOnlyList<GrammarRule> RulesOf(GrammarSymbol nonterminal) => _rulesByLhs[nonterminal.Number] ?? [];
}
