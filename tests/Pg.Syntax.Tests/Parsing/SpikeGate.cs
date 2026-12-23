using System.Globalization;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;
using Pg.Syntax.Lexing;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;
using Pg.Syntax.Tests.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>How the parser did on one record of the corpus.</summary>
internal enum SpikeVerdict
{
    /// <summary>Nobody judged the record: a fault of the tests.</summary>
    NotJudged,

    /// <summary>The record uses grammar outside <c>spike-rules.txt</c>.</summary>
    OutOfGate,

    /// <summary>The outcome is PostgreSQL's and the parser's steps are bison's.</summary>
    Pass,

    /// <summary>The parser says it does not implement something, though the rules say it should.</summary>
    Unsupported,

    /// <summary>The outcome or the first error differs from PostgreSQL's.</summary>
    WrongOutcome,

    /// <summary>
    /// The outcome is right, but the parser's account of bison's steps is not: a shift, the push of an empty rule,
    /// or whether bison had read the next token then.
    /// </summary>
    WrongSteps,
}

/// <summary>
/// The gate of the M2 spike (plan: M2, "Spike first"): the records of the corpus that the spike's rules cover, and
/// for each of them whether the parser's outcome is PostgreSQL's and its steps are bison's.
/// </summary>
/// <remarks>
/// <para>
/// A record is in the gate if bison parses it with the rules of <c>spike-rules.txt</c> alone: every rule it reduces
/// is listed, and where PostgreSQL stops at an error, so are the rules bison had begun by then anywhere on its stack
/// (<see cref="RulesInProgress"/>). What bison does with a record comes from the grammar oracle
/// (<see cref="BisonModel"/>); what PostgreSQL says about it is the golden record. The list has every rule of
/// gram.y since 2026-12-22, so every record is in the gate, and the tests fail if one is not.
/// </para>
/// <para>
/// The steps compared are those that decide "memory exhausted" and the token it names: every shift and every push of
/// a rule without symbols, with the height after it and with whether bison had read the next token by then
/// (<see cref="BisonModel.Agrees"/>). They are compared up to the point where PostgreSQL stops, so also between
/// the last shift and a syntax error, where bison still reduces by default.
/// </para>
/// </remarks>
internal sealed class SpikeGate
{
    private readonly Grammar _grammar = GrammarData.Grammar;
    private readonly Automaton _automaton = GrammarData.Automaton;
    private readonly BisonModel _bison = new();
    private readonly bool[] _rules;             // by table index: listed
    private readonly bool[] _nonterminals;      // by symbol number: has a listed rule
    private readonly bool[] _known;             // by symbol number: has a listed rule, or the parser knows where it begins
    private readonly List<LrStep> _steps = [];
    private readonly TreeShape _shape = new();
    private readonly RulesInProgress _rulesInProgress = new(GrammarData.Grammar, GrammarData.Automaton);

    /// <summary>For the last record judged outside the gate: the rule that put it there.</summary>
    public string Why { get; private set; } = "";

    /// <summary>After <see cref="Check"/>: what is wrong with the tree of the text, or null.</summary>
    public string? TreeProblem { get; private set; }

    /// <summary>The kinds of the nodes in the accepted texts so far.</summary>
    public IReadOnlySet<SyntaxKind> KindsOfAcceptedTexts => _shape.KindsOfAcceptedTexts;

    public SpikeGate()
    {
        (_rules, _nonterminals, _known) = ReadRules(_grammar, File.ReadAllText(RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Parsing", "spike-rules.txt")));
    }

    /// <summary>The number of listed rules.</summary>
    public int RuleCount => _rules.Count(static listed => listed);

    /// <summary>
    /// Whether a state of bison's automaton belongs to the spike: every rule it is in the middle of (its kernel
    /// items) is listed.
    /// </summary>
    public bool IsSpikeState(int state) => _automaton.States[state].Kernel.All(item => item.Rule < 2 || _rules[item.Rule]);

    /// <summary>The number of states of the automaton, and how many of them belong to the spike.</summary>
    public (int All, int Spike) StateCounts => (_automaton.States.Count, Enumerable.Range(0, _automaton.States.Count).Count(IsSpikeState));

    /// <summary>
    /// Reads the rule list: a line names a nonterminal (all its rules), one rule as <see cref="GrammarRule.ToString"/>
    /// prints it, with a leading <c>!</c> a rule to leave out, or with a leading <c>~</c> a nonterminal the parser
    /// does not implement but whose first tokens it knows.
    /// </summary>
    internal static (bool[] Rules, bool[] Nonterminals, bool[] Known) ReadRules(Grammar grammar, string text)
    {
        bool[] known = new bool[grammar.Symbols.Count];
        var byText = grammar.SourceRules.ToDictionary(static rule => rule.ToString(), StringComparer.Ordinal);
        bool[] rules = new bool[grammar.Rules.Count];
        var excluded = new List<int>();
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '~')
            {
                known[grammar.Symbol(line[1..].Trim()).Number] = true;
            }
            else if (line[0] == '!')
            {
                excluded.Add(Rule(line[1..].Trim()).Index);
            }
            else if (line.Contains(':', StringComparison.Ordinal))
            {
                rules[Rule(line).Index] = true;
            }
            else
            {
                GrammarSymbol symbol = grammar.Symbol(line);
                Assert.False(symbol.IsTerminal, $"spike-rules.txt: '{line}' is a terminal.");
                foreach (GrammarRule rule in grammar.RulesOf(symbol))
                {
                    rules[rule.Index] = true;
                }
            }
        }

        foreach (int rule in excluded)
        {
            Assert.True(rules[rule], $"spike-rules.txt: '!{grammar.Rules[rule]}' leaves out a rule that is not listed.");
            rules[rule] = false;
        }

        bool[] nonterminals = new bool[grammar.Symbols.Count];
        for (int i = 2; i < rules.Length; i++)
        {
            if (rules[i])
            {
                nonterminals[grammar.Rules[i].Lhs.Number] = true;
                known[grammar.Rules[i].Lhs.Number] = true;
            }
        }

        return (rules, nonterminals, known);

        GrammarRule Rule(string ruleText) =>
            byText.TryGetValue(ruleText, out GrammarRule? rule) ? rule : throw new InvalidDataException($"spike-rules.txt: gram.y has no rule '{ruleText}'.");
    }

    /// <summary>Whether the rules bison had begun when it stopped (<see cref="RulesInProgress"/>) are the spike's.</summary>
    /// <param name="atError">
    /// Whether bison stopped at a token it cannot use. Then the top state's rules must also wait for something the
    /// spike knows: a terminal or a listed nonterminal.
    /// </param>
    private bool RulesInProgressAreListed(ReadOnlySpan<int> stack, bool atError)
    {
        foreach (BegunRule begun in _rulesInProgress.Of(stack))
        {
            GrammarRule rule = _grammar.Rules[begun.Rule];
            if (begun.Position < stack.Length - 1)
            {
                if (!_rules[begun.Rule])
                {
                    Why = $"has begun {rule} (state {stack[begun.Position]})";
                    return false;
                }

                continue;
            }

            // A rule that is not listed may be among them, as one more way to go on that the parser knows it lacks
            // (a_expr: a_expr . TYPECAST Typename; select_no_parens: select_clause . sort_clause), as long as none
            // of its tokens has been shifted: then the parser would be inside what it lacks.
            if (!_nonterminals[rule.Lhs.Number] || (!_rules[begun.Rule] && rule.Rhs.Take(begun.Dot).Any(static symbol => symbol.IsTerminal)))
            {
                Why = $"stops in {rule} (state {stack[^1]})";
                return false;
            }

            if (atError && begun.Dot < rule.Rhs.Count && !rule.Rhs[begun.Dot].IsTerminal && !_known[rule.Rhs[begun.Dot].Number])
            {
                Why = $"stops before {rule.Rhs[begun.Dot].Name} in {rule} (state {stack[^1]})";
                return false;
            }
        }

        return true;
    }

    /// <summary>Judges one record. <paramref name="detail"/> says what differs.</summary>
    public SpikeVerdict Check(PgoRecord record, string text, out string detail)
    {
        detail = "";
        if (record.Outcome == PgoOutcome.Skip)
        {
            Why = "has no expectation";
            return SpikeVerdict.OutOfGate;
        }

        BackslashQuoteMode backslashQuote = record.BackslashQuote switch
        {
            BackslashQuote.Off => BackslashQuoteMode.Off,
            BackslashQuote.On => BackslashQuoteMode.On,
            _ => BackslashQuoteMode.SafeEncoding,
        };
        LexedText lexed = LexedText.Lex(text, backslashQuote);

        // What bison does, and whether the listed rules are all it needs.
        // Where an action raised, the grammar oracle parses on. The rules in progress are then taken where it first
        // reduces the raising rule, which is the raise itself unless an earlier use of the rule passed its check.
        int raisingRule = record.SourceRule;
        bool raisedByAction = raisingRule != 0;
        bool raiseCovered = true;
        bool raiseSeen = false;
        LalrResult result = _bison.Run(lexed, (SqlParseMode)(int)record.Mode, rule => rule == raisingRule && raisedByAction, !raisedByAction ? null : rule =>
        {
            if (rule == raisingRule && !raiseSeen)
            {
                raiseSeen = true;
                raiseCovered = RulesInProgressAreListed(_bison.Stack, atError: false);
            }
        });
        bool covered = true;
        foreach (int rule in _bison.Rules)
        {
            if (!_rules[rule])
            {
                covered = false;
                Why = "reduces " + _grammar.Rules[rule];
                break;
            }
        }

        if (!covered || !raiseCovered)
        {
            return SpikeVerdict.OutOfGate;
        }

        if (!raisedByAction && result.Outcome != LalrOutcome.Accepted && !RulesInProgressAreListed(_bison.Stack, result.Outcome != LalrOutcome.Incomplete))
        {
            return SpikeVerdict.OutOfGate;
        }

        _steps.Clear();
        ParseOutcome outcome = Parser.Parse(lexed, (SqlParseMode)(int)record.Mode, _steps, out SyntaxTree tree);
        TreeProblem = TreeValidator.Check(tree, text) ?? (raisedByAction ? null : _shape.Check(tree, _bison.Reductions, outcome.IsAccepted))
            ?? RecoveryChecks.Compare(text, tree, backslashQuote);
        if (outcome.Unsupported is not null)
        {
            detail = "the parser does not implement " + outcome.Unsupported;
            return SpikeVerdict.Unsupported;
        }

        string ours = outcome.FirstError is RenderedDiagnostic error
            ? string.Create(CultureInfo.InvariantCulture, $"{error.SqlState} at {error.CursorPosition}: {error.Message}")
            : "accepted";
        bool same = record.Outcome == PgoOutcome.Ok
            ? outcome.FirstError is null
            : outcome.FirstError is RenderedDiagnostic e && e.SqlState == record.SqlState && e.CursorPosition == record.Position
                && record.Message!.Value.Matches(e.Message) && (record.Hint is PgoText hint ? e.Hint is string ourHint && hint.Matches(ourHint) : e.Hint is null)
                && (record.Detail is PgoText theirDetail ? e.Detail is string ourDetail && theirDetail.Matches(ourDetail) : e.Detail is null);
        // The notices and warnings before the outcome, as an ordered list.
        RenderedDiagnostic[] notices = outcome.Notices ?? [];
        bool sameNotices = notices.Length == record.Notices.Count;
        for (int i = 0; sameNotices && i < notices.Length; i++)
        {
            PgoNotice expected = record.Notices[i];
            sameNotices = notices[i].Severity == expected.Level && notices[i].SqlState == expected.SqlState
                && notices[i].CursorPosition == expected.Position && expected.Message.Matches(notices[i].Message);
        }

        if (same && !sameNotices)
        {
            detail = $"PostgreSQL emits {record.Notices.Count} notices before the outcome [{string.Join(" | ", record.Notices.Select(static notice => $"{notice.Level} {notice.SqlState} at {notice.Position}: {notice.Message}"))}]; "
                + $"the parser {notices.Length} [{string.Join(" | ", notices.Select(static notice => $"{notice.Severity} {notice.SqlState} at {notice.CursorPosition}: {notice.Message}"))}]";
            return SpikeVerdict.WrongOutcome;
        }

        if (!same)
        {
            string theirs = record.Outcome == PgoOutcome.Ok
                ? "accepted"
                : string.Create(CultureInfo.InvariantCulture, $"{record.SqlState} at {record.Position}: {record.Message}");
            detail = $"PostgreSQL: {theirs}; the parser: {ours}";
            return SpikeVerdict.WrongOutcome;
        }

        return _bison.Agrees(_steps, out detail) ? SpikeVerdict.Pass : SpikeVerdict.WrongSteps;
    }
}
