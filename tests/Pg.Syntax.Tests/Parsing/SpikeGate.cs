using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Lexing;
using Pg.Syntax.Oracle.Formats;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>How the parser did on one record of the corpus.</summary>
internal enum SpikeVerdict
{
    /// <summary>The record uses grammar outside <c>spike-rules.txt</c>.</summary>
    OutOfGate,

    /// <summary>The outcome is PostgreSQL's and the stack heights are bison's.</summary>
    Pass,

    /// <summary>The parser says it does not implement something, though the rules say it should.</summary>
    Unsupported,

    /// <summary>The outcome or the first error differs from PostgreSQL's.</summary>
    WrongOutcome,

    /// <summary>The outcome is right, but bison's stack was not as high as the parser thinks at some shift.</summary>
    WrongHeights,
}

/// <summary>
/// The gate of the M2 spike (plan: M2, "Spike first"): the records of the corpus that the spike's rules cover, and
/// for each of them whether the parser's outcome is PostgreSQL's and its stack heights are bison's.
/// </summary>
/// <remarks>
/// <para>
/// A record is in the gate if bison parses it with the rules of <c>spike-rules.txt</c> alone: every rule it reduces
/// is listed, and where it ends in a syntax error or an exhausted stack, the rules in progress there (the kernel
/// items of the state) belong to listed nonterminals and wait for a terminal or a listed nonterminal. What bison
/// does with a record comes from the grammar oracle (<see cref="LalrSimulator"/>), which equals bison's own trace
/// on every record of the corpus; what PostgreSQL says about it is the golden record.
/// </para>
/// <para>
/// The heights compared are those that decide "memory exhausted": the height after every shift, and the highest
/// push of an empty rule since the shift before.
/// </para>
/// </remarks>
internal sealed class SpikeGate
{
    private readonly Grammar _grammar = GrammarData.Grammar;
    private readonly Automaton _automaton = GrammarData.Automaton;
    private readonly LalrSimulator _simulator;
    private readonly bool[] _rules;             // by table index: listed
    private readonly bool[] _nonterminals;      // by symbol number: has a listed rule
    private readonly bool[] _known;             // by symbol number: has a listed rule, or the parser knows where it begins
    private readonly int[] _symbolByKind = new int[3000];
    private readonly StringBuilder _trace = new();
    private readonly List<int> _expected = [];
    private readonly List<int> _actual = [];
    private readonly Dictionary<int, HashSet<int>> _leftCorners = [];
    private readonly int[] _modeTokens;         // by RawParseMode: the symbol raw_parser injects, or -1

    /// <summary>For the last record judged outside the gate: the rule that put it there.</summary>
    public string Why { get; private set; } = "";

    public SpikeGate()
    {
        _simulator = new LalrSimulator(_grammar);
        (_rules, _nonterminals, _known) = ReadRules(_grammar, File.ReadAllText(RepositoryRoot.Combine("tests", "Pg.Syntax.Tests", "Parsing", "spike-rules.txt")));

        _modeTokens = [-1, .. ((string[])["MODE_TYPE_NAME", "MODE_PLPGSQL_EXPR", "MODE_PLPGSQL_ASSIGN1", "MODE_PLPGSQL_ASSIGN2", "MODE_PLPGSQL_ASSIGN3"]).Select(name => _grammar.Symbol(name).Number)];
        Array.Fill(_symbolByKind, BisonTables.UndefinedSymbol);
        var keywords = _grammar.Keywords.ToDictionary(static keyword => keyword.Text, StringComparer.Ordinal);
        foreach (SyntaxKind kind in Enum.GetValues<SyntaxKind>())
        {
            string? name = SyntaxFacts.GetKeywordText(kind) is string text ? keywords[text].Token : TokenName(kind);
            if (name is not null)
            {
                _symbolByKind[(int)kind] = _grammar.Symbol(name).Number;
            }
        }

        _symbolByKind[(int)ParserKinds.NotLa] = _grammar.Symbol("NOT_LA").Number;
        _symbolByKind[(int)ParserKinds.NullsLa] = _grammar.Symbol("NULLS_LA").Number;
        _symbolByKind[(int)ParserKinds.WithLa] = _grammar.Symbol("WITH_LA").Number;
        _symbolByKind[(int)ParserKinds.WithoutLa] = _grammar.Symbol("WITHOUT_LA").Number;
        _symbolByKind[(int)ParserKinds.FormatLa] = _grammar.Symbol("FORMAT_LA").Number;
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

    /// <summary>gram.y's name of a token that is no keyword, or null.</summary>
    internal static string? TokenName(SyntaxKind kind) => kind switch
    {
        SyntaxKind.IdentifierToken or SyntaxKind.UnicodeIdentifierToken => "IDENT",
        SyntaxKind.IntegerLiteralToken => "ICONST",
        SyntaxKind.NumericLiteralToken => "FCONST",
        SyntaxKind.StringLiteralToken or SyntaxKind.UnicodeStringLiteralToken => "SCONST",
        SyntaxKind.BitStringLiteralToken => "BCONST",
        SyntaxKind.HexStringLiteralToken => "XCONST",
        SyntaxKind.OperatorToken => "Op",
        SyntaxKind.ParameterToken => "PARAM",
        SyntaxKind.ColonColonToken => "TYPECAST",
        SyntaxKind.DotDotToken => "DOT_DOT",
        SyntaxKind.ColonEqualsToken => "COLON_EQUALS",
        SyntaxKind.EqualsGreaterToken => "EQUALS_GREATER",
        SyntaxKind.LessEqualsToken => "LESS_EQUALS",
        SyntaxKind.GreaterEqualsToken => "GREATER_EQUALS",
        SyntaxKind.NotEqualsToken => "NOT_EQUALS",
        SyntaxKind.CommaToken => "','",
        SyntaxKind.OpenParenToken => "'('",
        SyntaxKind.CloseParenToken => "')'",
        SyntaxKind.OpenBracketToken => "'['",
        SyntaxKind.CloseBracketToken => "']'",
        SyntaxKind.DotToken => "'.'",
        SyntaxKind.SemicolonToken => "';'",
        SyntaxKind.ColonToken => "':'",
        SyntaxKind.PlusToken => "'+'",
        SyntaxKind.MinusToken => "'-'",
        SyntaxKind.AsteriskToken => "'*'",
        SyntaxKind.SlashToken => "'/'",
        SyntaxKind.PercentToken => "'%'",
        SyntaxKind.CaretToken => "'^'",
        SyntaxKind.LessThanToken => "'<'",
        SyntaxKind.GreaterThanToken => "'>'",
        SyntaxKind.EqualsToken => "'='",
        _ => null,
    };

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

    /// <summary>
    /// Whether the rules bison had begun when it stopped are the spike's. They are found from its stack: the
    /// kernel items of the top state, and below them, in the state where each such rule began, the kernel items
    /// that wait for a nonterminal which can begin with that rule.
    /// </summary>
    /// <param name="atError">
    /// Whether bison stopped at a token it cannot use. Then the top state's rules must also wait for something the
    /// spike knows: a terminal or a listed nonterminal.
    /// </param>
    private bool RulesInProgressAreListed(ReadOnlySpan<int> stack, bool atError)
    {
        int top = stack.Length - 1;
        var seen = new HashSet<(int Rule, int Dot, int Position)>();
        var work = new Stack<(int Rule, int Dot, int Position)>();
        foreach (LrItem item in _automaton.States[stack[top]].Kernel)
        {
            if (item.Rule < 2)
            {
                continue;
            }

            // A rule that is not listed may be among them, as one more way to go on that the parser knows it lacks
            // (a_expr: a_expr . TYPECAST Typename; select_no_parens: select_clause . sort_clause), as long as none
            // of its tokens has been shifted: then the parser would be inside what it lacks.
            GrammarRule rule = _grammar.Rules[item.Rule];
            if (!_nonterminals[rule.Lhs.Number] || (!_rules[item.Rule] && rule.Rhs.Take(item.Dot).Any(static symbol => symbol.IsTerminal)))
            {
                Why = $"stops in {rule} (state {stack[top]})";
                return false;
            }

            if (atError && item.Dot < rule.Rhs.Count && !rule.Rhs[item.Dot].IsTerminal && !_known[rule.Rhs[item.Dot].Number])
            {
                Why = $"stops before {rule.Rhs[item.Dot].Name} in {rule} (state {stack[top]})";
                return false;
            }

            work.Push((item.Rule, item.Dot, top));
        }

        while (work.TryPop(out (int Rule, int Dot, int Position) current))
        {
            int start = current.Position - current.Dot;
            GrammarSymbol lhs = _grammar.Rules[current.Rule].Lhs;
            foreach (LrItem item in _automaton.States[stack[start]].Kernel)
            {
                GrammarRule rule = _grammar.Rules[item.Rule];
                if (item.Rule < 2 || item.Dot >= rule.Rhs.Count)
                {
                    continue;
                }

                GrammarSymbol next = rule.Rhs[item.Dot];
                if (next.IsTerminal || !(next.Number == lhs.Number || LeftCorners(next).Contains(lhs.Number)))
                {
                    continue;
                }

                if (!_rules[item.Rule])
                {
                    Why = $"has begun {rule} (state {stack[start]})";
                    return false;
                }

                if (seen.Add((item.Rule, item.Dot, start)))
                {
                    work.Push((item.Rule, item.Dot, start));
                }
            }
        }

        return true;
    }

    /// <summary>The nonterminals a nonterminal can begin with, through any number of rules.</summary>
    private HashSet<int> LeftCorners(GrammarSymbol nonterminal)
    {
        if (_leftCorners.TryGetValue(nonterminal.Number, out HashSet<int>? corners))
        {
            return corners;
        }

        corners = [];
        var queue = new Queue<GrammarSymbol>();
        queue.Enqueue(nonterminal);
        while (queue.TryDequeue(out GrammarSymbol? current))
        {
            foreach (GrammarRule rule in _grammar.RulesOf(current))
            {
                if (rule.Rhs.Count > 0 && !rule.Rhs[0].IsTerminal && corners.Add(rule.Rhs[0].Number))
                {
                    queue.Enqueue(rule.Rhs[0]);
                }
            }
        }

        _leftCorners.Add(nonterminal.Number, corners);
        return corners;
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

        LexedText lexed = LexedText.Lex(text, record.BackslashQuote switch
        {
            BackslashQuote.Off => BackslashQuoteMode.Off,
            BackslashQuote.On => BackslashQuoteMode.On,
            _ => BackslashQuoteMode.SafeEncoding,
        });

        // The tokens the grammar gets: up to the one whose reading raises the lexer's first error.
        TokenData[] tokens = lexed.Tokens;
        int end = tokens.Length - 1;
        int limit = end;
        if (lexed.FirstError is LexDiagnostic lexError)
        {
            limit = 0;
            while (limit < end && limit + TokenFilter.ExtraRead(tokens, limit) < lexError.RaiseIndex)
            {
                limit++;
            }
        }

        var symbols = new List<int>(limit);
        var coreIndex = new List<int>(limit + 1);
        for (int k = 0; k < limit; k++)
        {
            if ((tokens[k].Flags & TokenFlags.UescapeClause) != 0)
            {
                continue;
            }

            int symbol = _symbolByKind[(int)tokens[k].Kind];
            if ((tokens[k].Flags & TokenFlags.Lookahead) != 0)
            {
                symbol = _symbolByKind[(int)(tokens[k].Kind switch
                {
                    SyntaxKind.NotKeyword => ParserKinds.NotLa,
                    SyntaxKind.NullsKeyword => ParserKinds.NullsLa,
                    SyntaxKind.WithKeyword => ParserKinds.WithLa,
                    SyntaxKind.WithoutKeyword => ParserKinds.WithoutLa,
                    _ => ParserKinds.FormatLa,
                })];
            }

            symbols.Add(symbol);
            coreIndex.Add(k);
        }

        coreIndex.Add(limit);
        bool lexedToEnd = limit == end;
        bool raisedByAction = record.SourceRule != 0;

        // What bison does, and whether the listed rules are all it needs.
        // Where an action raised, the grammar oracle parses on. The rules in progress are then taken where it first
        // reduces the raising rule, which is the raise itself unless an earlier use of the rule passed its check.
        _trace.Clear();
        bool raiseCovered = true;
        bool raiseSeen = false;
        int raisingRule = record.SourceRule;
        _simulator.OnReduce = !raisedByAction ? null : rule =>
        {
            if (rule == raisingRule && !raiseSeen)
            {
                raiseSeen = true;
                raiseCovered = RulesInProgressAreListed(_simulator.Stack, atError: false);
            }
        };
        LalrResult result = _simulator.Parse(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(symbols), _modeTokens[(int)record.Mode], _trace, incomplete: !lexedToEnd);
        _simulator.OnReduce = null;
        _expected.Clear();
        int emptyPeak = 0;
        bool covered = true;
        foreach (ReadOnlySpan<char> line in _trace.ToString().AsSpan().EnumerateLines())
        {
            if (line.IsEmpty)
            {
                continue;
            }

            if (line[0] == 'S')
            {
                int a = line[2..].IndexOf(' ') + 2;
                int b = line[(a + 1)..].IndexOf(' ') + a + 1;
                int token = int.Parse(line[2..a], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                int height = int.Parse(line[(a + 1)..b], NumberStyles.None, CultureInfo.InvariantCulture);
                _expected.Add(token < 0 ? -1 : coreIndex[token]);
                _expected.Add(height);
                _expected.Add(Math.Max(height, emptyPeak));
                emptyPeak = 0;
            }
            else if (line[0] == 'R')
            {
                int a = line[2..].IndexOf(' ') + 2;
                int rule = int.Parse(line[2..a], NumberStyles.None, CultureInfo.InvariantCulture);
                if (!_rules[rule] && covered)
                {
                    covered = false;
                    Why = "reduces " + _grammar.Rules[rule];
                }

                if (_grammar.Tables.R2[rule] == 0)
                {
                    int height = int.Parse(line[(line.LastIndexOf(' ') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
                    emptyPeak = Math.Max(emptyPeak, height + 1);
                }
            }
        }

        if (!covered || !raiseCovered)
        {
            return SpikeVerdict.OutOfGate;
        }

        if (!raisedByAction && result.Outcome != LalrOutcome.Accepted && !RulesInProgressAreListed(_simulator.Stack, result.Outcome != LalrOutcome.Incomplete))
        {
            return SpikeVerdict.OutOfGate;
        }

        _actual.Clear();
        ParseOutcome outcome = Parser.Parse(lexed, (ParseMode)(int)record.Mode, _actual);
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

        // Where an action or the lexer raised, bison's shifts stop where the parser's do; the grammar oracle's go on.
        bool prefix = raisedByAction || !lexedToEnd;
        int common = Math.Min(_expected.Count, _actual.Count);
        int difference = -1;
        for (int i = 0; i < common; i++)
        {
            if (_expected[i] != _actual[i])
            {
                difference = i / 3 * 3;
                break;
            }
        }

        if (difference < 0 && (prefix ? _actual.Count > _expected.Count : _actual.Count != _expected.Count))
        {
            difference = common / 3 * 3;
        }

        if (difference >= 0)
        {
            detail = $"at shift {difference / 3}: bison {Shift(_expected, difference)}, the parser {Shift(_actual, difference)} (token, height after the shift, highest push before it)";
            return SpikeVerdict.WrongHeights;
        }

        return SpikeVerdict.Pass;

        static string Shift(List<int> shifts, int index) =>
            index + 2 < shifts.Count ? string.Create(CultureInfo.InvariantCulture, $"({shifts[index]}, {shifts[index + 1]}, {shifts[index + 2]})") : "(none)";
    }
}
