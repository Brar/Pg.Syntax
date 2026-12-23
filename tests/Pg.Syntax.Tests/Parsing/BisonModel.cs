using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Lexing;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// What bison does with a text, from the grammar oracle (<see cref="LalrSimulator"/>), in the terms in which the
/// parser accounts for it (<see cref="LrStep"/>). The grammar oracle equals bison's own trace on every record of
/// the corpus. It runs no actions: where an action raises an error in PostgreSQL, it parses on.
/// </summary>
internal sealed class BisonModel
{
    private readonly Grammar _grammar = GrammarData.Grammar;
    private readonly LalrSimulator _simulator;
    private readonly int[] _symbolByKind = new int[3000];
    private readonly int[] _modeTokens;         // by RawParseMode: the symbol raw_parser injects, or -1
    private readonly StringBuilder _trace = new();
    private readonly List<int> _symbols = [];
    private readonly List<int> _tokens = [];
    private readonly List<LrStep> _steps = [];
    private readonly List<int> _rules = [];
    private LalrResult _result;

    public BisonModel()
    {
        _simulator = new LalrSimulator(_grammar);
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
    }

    /// <summary>The states on bison's stack where it stopped, or while <c>onReduce</c> runs.</summary>
    public ReadOnlySpan<int> Stack => _simulator.Stack;

    /// <summary>The rules bison reduced, in order.</summary>
    public IReadOnlyList<int> Rules => _rules;

    /// <summary>Whether the grammar gets every token of the text: the lexer raises no error.</summary>
    public bool LexedToEnd { get; private set; }

    /// <summary>For a result that names a token: its index in the lexed text.</summary>
    public int TokenOfResult => _tokens[_result.Token];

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

    /// <summary>Runs bison over a text.</summary>
    /// <param name="raises">
    /// Whether a rule's action may be the one that raised, by its table index. Its reductions become steps.
    /// </param>
    /// <param name="onReduce">Called for every reduction with the rule's table index, before the symbols are popped.</param>
    public LalrResult Run(LexedText lexed, ParseMode mode, Func<int, bool> raises, Action<int>? onReduce = null)
    {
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

        _symbols.Clear();
        _tokens.Clear();
        for (int k = 0; k < limit; k++)
        {
            if ((tokens[k].Flags & TokenFlags.UescapeClause) == 0)
            {
                _symbols.Add(Symbol(tokens[k]));
                _tokens.Add(k);
            }
        }

        _tokens.Add(limit);
        LexedToEnd = limit == end;
        _trace.Clear();
        _simulator.OnReduce = onReduce;
        _result = _simulator.Parse(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_symbols), _modeTokens[(int)mode], _trace, incomplete: !LexedToEnd);
        _simulator.OnReduce = null;
        ReadSteps(raises);
        return _result;
    }

    private int Symbol(in TokenData token) => (token.Flags & TokenFlags.Lookahead) == 0
        ? _symbolByKind[(int)token.Kind]
        : _grammar.Symbol(token.Kind switch
        {
            SyntaxKind.NotKeyword => "NOT_LA",
            SyntaxKind.NullsKeyword => "NULLS_LA",
            SyntaxKind.WithKeyword => "WITH_LA",
            SyntaxKind.WithoutKeyword => "WITHOUT_LA",
            _ => "FORMAT_LA",
        }).Number;

    /// <summary>Takes the steps from bison's canonical trace (oracle.md 1.6).</summary>
    private void ReadSteps(Func<int, bool> raises)
    {
        _steps.Clear();
        _rules.Clear();
        bool read = false;      // whether bison holds a token it has read and not shifted
        foreach (ReadOnlySpan<char> line in _trace.ToString().AsSpan().EnumerateLines())
        {
            if (line.IsEmpty)
            {
                continue;
            }

            if (line[0] == 'F')
            {
                read = true;
            }
            else if (line[0] == 'S')
            {
                int a = line[2..].IndexOf(' ') + 2;
                int b = line[(a + 1)..].IndexOf(' ') + a + 1;
                int token = int.Parse(line[2..a], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                int height = int.Parse(line[(a + 1)..b], NumberStyles.None, CultureInfo.InvariantCulture);
                _steps.Add(new LrStep(LrStepKind.Shift, Trigger.LastShifted, token < 0 ? -1 : _tokens[token], height));
                read = false;
            }
            else if (line[0] == 'R')
            {
                int a = line[2..].IndexOf(' ') + 2;
                int rule = int.Parse(line[2..a], NumberStyles.None, CultureInfo.InvariantCulture);
                _rules.Add(rule);
                Trigger trigger = read ? Trigger.Lookahead : Trigger.LastShifted;
                int height = int.Parse(line[(line.LastIndexOf(' ') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
                if (raises(rule))
                {
                    _steps.Add(new LrStep(LrStepKind.Raise, trigger, rule, height));
                }

                if (_grammar.Tables.R2[rule] == 0)
                {
                    _steps.Add(new LrStep(LrStepKind.EmptyRule, trigger, rule, height + 1));
                }
            }
        }
    }

    /// <summary>
    /// Compares the steps the parser accounted for with bison's on the text of the last run: every shift and every
    /// push of an empty rule, in order, with the height after it and with whether bison had read the next token.
    /// Where the parser says that an action raised, bison must reduce a rule there that can.
    /// </summary>
    public bool Agrees(List<LrStep> ours, out string detail)
    {
        // Where the lexer raised, bison stopped when it read that token. What the parser did after reading it says
        // nothing.
        int count = ours.Count;
        if (_result.Outcome == LalrOutcome.Incomplete)
        {
            count = ours.FindLastIndex(static step => step.Kind == LrStepKind.Shift) + 1;
            while (count < ours.Count && ours[count].Trigger == Trigger.LastShifted)
            {
                count++;
            }
        }

        int theirs = 0;
        for (int i = 0; i < count; i++)
        {
            LrStep step = ours[i];
            if (step.Kind == LrStepKind.Raise)
            {
                int raise = theirs;
                while (raise < _steps.Count && _steps[raise].Kind == LrStepKind.Raise && _steps[raise].Trigger != step.Trigger)
                {
                    raise++;
                }

                if (raise < _steps.Count && _steps[raise].Kind == LrStepKind.Raise)
                {
                    detail = "";
                    return true;
                }

                detail = Difference(i);
                return false;
            }

            SkipRaises();
            if (theirs >= _steps.Count || _steps[theirs].Kind != step.Kind || _steps[theirs].Trigger != step.Trigger || _steps[theirs].Height != step.Height
                || (step.Kind == LrStepKind.Shift && _steps[theirs].Token != step.Token))
            {
                detail = Difference(i);
                return false;
            }

            theirs++;
        }

        SkipRaises();
        detail = theirs == _steps.Count ? "" : Difference(count);
        return theirs == _steps.Count;

        void SkipRaises()
        {
            while (theirs < _steps.Count && _steps[theirs].Kind == LrStepKind.Raise)
            {
                theirs++;
            }
        }

        string Difference(int index)
        {
            int shifts = ours.Take(index).Count(static step => step.Kind == LrStepKind.Shift);
            return string.Create(CultureInfo.InvariantCulture, $"after {shifts} shifts: bison {Describe(_steps, theirs)}, the parser {Describe(ours, index)}");
        }

        string Describe(List<LrStep> steps, int index)
        {
            if (index >= steps.Count)
            {
                return "stops";
            }

            LrStep step = steps[index];
            string read = step.Trigger == Trigger.Lookahead ? "with the next token read" : "without reading on";
            return step.Kind switch
            {
                LrStepKind.Shift => string.Create(CultureInfo.InvariantCulture, $"shifts token {step.Token} to height {step.Height}"),
                LrStepKind.EmptyRule => string.Create(CultureInfo.InvariantCulture, $"pushes {(step.Token >= 0 ? _grammar.Rules[step.Token].Lhs.Name : "an empty rule")} to height {step.Height} {read}"),
                _ => $"raises {read}",
            };
        }
    }
}
