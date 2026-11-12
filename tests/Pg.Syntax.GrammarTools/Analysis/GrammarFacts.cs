using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools.Analysis;

/// <summary>
/// The facts about the pinned grammar that the plan relies on ("Established facts"), computed from the oracle
/// build's tables, its report and gram.y. The tests assert them, so a bump of the pinned commit shows what moved.
/// </summary>
public sealed record GrammarFacts
{
    public required int GramYLines { get; init; }

    /// <summary>The nonterminals gram.y defines, without bison's <c>$accept</c>.</summary>
    public required int Nonterminals { get; init; }

    /// <summary>The rules, <c>$accept</c> included (YYNRULES).</summary>
    public required int Rules { get; init; }

    /// <summary>The tokens gram.y declares or uses, without bison's three internal ones.</summary>
    public required int Tokens { get; init; }

    public required IReadOnlyList<string> UnusedTokens { get; init; }

    public required int Keywords { get; init; }

    /// <summary>The <c>%prec</c> annotations on rules.</summary>
    public required int PrecUses { get; init; }

    public required int PrecedenceLevels { get; init; }

    public required int States { get; init; }

    /// <summary>States that never read a lookahead: those that only reduce by default, and the accepting state.</summary>
    public required int ConsistentStates { get; init; }

    /// <summary>States that read a lookahead: the denominator of the LR-state error suite.</summary>
    public required int LookaheadStates { get; init; }

    /// <summary>Lookahead states with a default reduction: there bison reduces before it detects a syntax error.</summary>
    public required int LookaheadStatesWithDefaultReduction { get; init; }

    public required int ResolvedAsReduce { get; init; }

    public required int ResolvedAsShift { get; init; }

    /// <summary>%nonassoc: (state, token) pairs that are explicit errors.</summary>
    public required int ResolvedAsError { get; init; }

    /// <summary>The consistent states whose reduction is an empty rule: they push a state without reading a token.</summary>
    public required IReadOnlyList<int> ConsistentEpsilonStates { get; init; }

    /// <summary>The rules that some consistent state and some lookahead state reduce.</summary>
    public required IReadOnlyList<int> RulesReducedInBothKindsOfState { get; init; }

    /// <summary><c>ereport(ERROR)</c> sites.</summary>
    public required int ErrorSites { get; init; }

    /// <summary><c>parser_yyerror</c> calls that are checks: every use except <c>base_yyerror</c>, the generic syntax error.</summary>
    public required int YyerrorSites { get; init; }

    public required int WarningSites { get; init; }

    /// <summary><c>elog(ERROR)</c> sites: states the grammar cannot produce.</summary>
    public required int InternalErrorSites { get; init; }

    /// <summary>Rules whose action can raise an error, directly or through a helper.</summary>
    public required int RulesThatCanRaise { get; init; }

    public required int InitDepth { get; init; }

    public required int MaxDepth { get; init; }

    public int Resolutions => ResolvedAsReduce + ResolvedAsShift + ResolvedAsError;

    /// <summary>The check sites of the plan: errors raised by actions and helpers.</summary>
    public int CheckSites => ErrorSites + YyerrorSites;

    public static GrammarFacts Compute(Grammar grammar, Automaton automaton, LookaheadAnalysis lookahead)
    {
        BisonTables t = grammar.Tables;
        var usedTerminals = new HashSet<int>(grammar.Rules.SelectMany(static rule => rule.Rhs).Where(static symbol => symbol.IsTerminal).Select(static symbol => symbol.Number));
        var consistentRules = new HashSet<int>(automaton.States.Where(static state => state.IsConsistent && !state.Accepts).Select(static state => state.DefaultReduction));
        var lookaheadRules = new HashSet<int>(automaton.States.Where(static state => !state.IsConsistent).SelectMany(static state => state.ReducedRules));
        CheckSite[] sites = grammar.File.CheckSites;
        return new GrammarFacts
        {
            GramYLines = grammar.File.GramYLineCount,
            Nonterminals = t.NonterminalCount - 1,
            Rules = t.RuleCount,
            Tokens = t.TokenCount - 3,
            UnusedTokens =
            [
                .. grammar.Terminals.Where(symbol => symbol.Number > BisonTables.UndefinedSymbol && !usedTerminals.Contains(symbol.Number)
                    && !grammar.SourceRules.Any(rule => rule.Info.PrecToken == symbol.Name)).Select(static symbol => symbol.Name),
            ],
            Keywords = grammar.Keywords.Count,
            PrecUses = grammar.SourceRules.Count(static rule => rule.Info.PrecToken is not null),
            PrecedenceLevels = grammar.Terminals.Max(static symbol => symbol.PrecedenceLevel),
            States = automaton.States.Count,
            ConsistentStates = automaton.States.Count(static state => state.IsConsistent),
            LookaheadStates = automaton.States.Count(static state => !state.IsConsistent),
            LookaheadStatesWithDefaultReduction = automaton.States.Count(static state => !state.IsConsistent && state.DefaultReduction != 0),
            ResolvedAsReduce = automaton.Resolutions.Count(static resolution => resolution.Kind == ResolutionKind.Reduce),
            ResolvedAsShift = automaton.Resolutions.Count(static resolution => resolution.Kind == ResolutionKind.Shift),
            ResolvedAsError = automaton.Resolutions.Count(static resolution => resolution.Kind == ResolutionKind.Error),
            ConsistentEpsilonStates = [.. automaton.States.Where(state => state.IsConsistent && !state.Accepts && t.R2[state.DefaultReduction] == 0).Select(static state => state.Number)],
            RulesReducedInBothKindsOfState = [.. consistentRules.Intersect(lookaheadRules).Order()],
            ErrorSites = sites.Count(static site => site.Kind == "ERROR"),
            YyerrorSites = sites.Count(static site => site.Kind == "yyerror" && site.Function != "base_yyerror"),
            WarningSites = sites.Count(static site => site.Kind == "WARNING"),
            InternalErrorSites = sites.Count(static site => site.Kind == "internal"),
            RulesThatCanRaise = grammar.SourceRules.Count(static rule => rule.CanRaise),
            InitDepth = t.InitDepth,
            MaxDepth = t.MaxDepth,
        };
    }

    /// <summary>A readable list of the facts.</summary>
    public string Describe(Grammar grammar)
    {
        var text = new StringBuilder();
        void Line(string name, object value) => text.Append(CultureInfo.InvariantCulture, $"{name,-46} {value}\n");

        Line("oracle build", grammar.File.Stamp);
        Line("gram.y lines", GramYLines);
        Line("nonterminals", Nonterminals);
        Line("rules ($accept included)", Rules);
        Line("tokens", Tokens);
        Line("tokens unused in the grammar", string.Join(' ', UnusedTokens));
        Line("keywords (kwlist.h)", Keywords);
        Line("%prec uses", PrecUses);
        Line("precedence levels", PrecedenceLevels);
        Line("states", States);
        Line("  consistent (never read a lookahead)", ConsistentStates);
        Line("  reading a lookahead", LookaheadStates);
        Line("    of these with a default reduction", LookaheadStatesWithDefaultReduction);
        Line("precedence resolutions", Resolutions);
        Line("  as reduce", ResolvedAsReduce);
        Line("  as shift", ResolvedAsShift);
        Line("  as an error (%nonassoc)", ResolvedAsError);
        Line("consistent states that reduce an empty rule", ConsistentEpsilonStates.Count);
        Line("rules reduced in both kinds of state", RulesReducedInBothKindsOfState.Count);
        Line("check sites", CheckSites);
        Line("  ereport(ERROR)", ErrorSites);
        Line("  parser_yyerror calls (base_yyerror aside)", YyerrorSites);
        Line("ereport(WARNING) sites", WarningSites);
        Line("elog(ERROR) sites (unreachable states)", InternalErrorSites);
        Line("rules whose action can raise", RulesThatCanRaise);
        Line("YYINITDEPTH / YYMAXDEPTH", $"{InitDepth} / {MaxDepth}");
        return text.ToString();
    }
}
