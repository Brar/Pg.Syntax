using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools;

/// <summary>How a simulated parse ended.</summary>
public enum LalrOutcome
{
    Accepted,

    /// <summary>A syntax error at the lookahead token.</summary>
    SyntaxError,

    /// <summary>Bison's stack reached YYMAXDEPTH: <c>memory exhausted</c>.</summary>
    Exhausted,

    /// <summary>
    /// The tokens ended where bison needed another one, and the caller said they are not the whole input: the
    /// lexer raised an error while bison read on.
    /// </summary>
    Incomplete,
}

/// <summary>The result of a simulated parse.</summary>
/// <param name="Token">
/// The index of the token PostgreSQL names in the message: the lookahead for a syntax error; for an exhausted stack
/// the lookahead if one was read, else the last shifted token. The index after the last token is the end of input.
/// −1 is the MODE token of a non-default parse mode. Meaningless when the parse is accepted.
/// </param>
/// <param name="State">The last state entered.</param>
/// <param name="Height">The number of states on the stack at the end.</param>
/// <param name="ExplicitError">Whether a syntax error came from a %nonassoc error entry.</param>
/// <param name="FirstRaisingRule">
/// The table index of the first reduced rule whose action can raise an error (see <see cref="GrammarRule.CanRaise"/>),
/// or 0. The simulation is certain about the outcome only when this is 0: it does not run actions.
/// </param>
/// <param name="Shifts">The number of tokens shifted.</param>
/// <param name="PeakHeight">The largest number of states the stack held.</param>
public readonly record struct LalrResult(LalrOutcome Outcome, int Token, int State, int Height, bool ExplicitError, int FirstRaisingRule, int Shifts, int PeakHeight)
{
    /// <summary>Whether no action that can raise ran before the outcome was decided.</summary>
    public bool IsCertain => FirstRaisingRule == 0;
}

/// <summary>
/// An exact port of the parser loop of bison 3.8.2's yacc.c over the oracle build's tables (oracle.md 6.2): default
/// reductions, %nonassoc error entries and the stack limit. It reads base tokens, that is tokens after
/// <c>base_yylex</c>'s lookahead filter, as symbol numbers.
/// </summary>
public sealed class LalrSimulator(Grammar grammar)
{
    private readonly BisonTables _t = grammar.Tables;
    private int[] _stack = new int[256];
    private (int First, int Last)[] _spans = new (int, int)[256];
    private int _count;

    /// <summary>The states on the stack when the last parse ended, the start state first.</summary>
    public ReadOnlySpan<int> Stack => _stack.AsSpan(0, _count);

    /// <summary>Called for every reduction with the rule's table index, before the rule's symbols are popped.</summary>
    public Action<int>? OnReduce { get; set; }

    /// <summary>
    /// Called after every shift with the token's index and the number of states on the stack: the S line of the
    /// canonical trace.
    /// </summary>
    public Action<int, int>? OnShift { get; set; }

    /// <summary>While <see cref="OnReduce"/> runs: whether bison holds a token that it has read and not shifted.</summary>
    public bool HasLookahead { get; private set; }

    /// <summary>While <see cref="OnReduce"/> runs: the first and last token the rule's symbols cover; −1 for none.</summary>
    public (int First, int Last) ReducedSpan { get; private set; }

    /// <summary>While <see cref="OnReduce"/> runs: whether the rule's symbols cover a token.</summary>
    public bool ReducesTokens => ReducedSpan.First >= 0;

    /// <summary>Called when a state is entered that reads a lookahead, with the state and the lookahead's symbol number.</summary>
    public Action<int, int>? OnLookahead { get; set; }

    /// <summary>
    /// Parses the tokens. With <paramref name="modeToken"/>, that symbol is read first, as raw_parser injects a MODE
    /// token; it has index −1.
    /// </summary>
    /// <param name="tokens">The base tokens as symbol numbers, without the end of input.</param>
    /// <param name="trace">Receives the canonical trace of oracle.md 1.6, as the trace build writes it.</param>
    /// <param name="incomplete">
    /// Whether the tokens stop before the end of the input. The parse then ends as <see cref="LalrOutcome.Incomplete"/>
    /// where bison reads past them, instead of reading the end of the input.
    /// </param>
    public LalrResult Parse(ReadOnlySpan<int> tokens, int modeToken = -1, StringBuilder? trace = null, bool incomplete = false)
    {
        int first = modeToken >= 0 ? -1 : 0;    // index of the first token read
        int next = first;                       // index of the next token to fetch
        int lookahead = -1;                     // symbol number, or -1: none
        int lookaheadIndex = 0;
        int lastShifted = first - 1;
        int size = _t.InitDepth;
        int count = 0;
        int peak = 0;
        int firstRaising = 0;
        int shifts = 0;
        int highest = 1;
        int state = 0;
        bool shiftPending = false;

        Push(ref count, 0, (-1, -1));
        peak = 1;
        while (true)
        {
            // yysetstate: the state is on the stack; grow the stack or give up, then accept.
            if (shiftPending)
            {
                trace?.Append(CultureInfo.InvariantCulture, $"S {lastShifted} {count} {peak}\n");
                OnShift?.Invoke(lastShifted, count);
                shiftPending = false;
                peak = 0;
            }

            if (count >= size)
            {
                if (size >= _t.MaxDepth)
                {
                    return End(LalrOutcome.Exhausted, lookahead >= 0 ? lookaheadIndex : lastShifted, false);
                }

                size = Math.Min(size * 2, _t.MaxDepth);
            }

            if (state == _t.Final)
            {
                return End(LalrOutcome.Accepted, lookaheadIndex, false);
            }

            // yybackup
            int rule;
            if (_t.Pact[state] != _t.PactNinf)
            {
                if (lookahead < 0)
                {
                    lookaheadIndex = next++;
                    if (incomplete && lookaheadIndex >= tokens.Length)
                    {
                        _count = count;
                        return new LalrResult(LalrOutcome.Incomplete, lookaheadIndex, state, count, false, firstRaising, shifts, highest);
                    }

                    lookahead = lookaheadIndex < 0 ? modeToken : lookaheadIndex < tokens.Length ? tokens[lookaheadIndex] : BisonTables.EndSymbol;
                    trace?.Append(CultureInfo.InvariantCulture, $"F {lookaheadIndex}\n");
                }

                OnLookahead?.Invoke(state, lookahead);
                int action = _t.Action(state, lookahead, out bool explicitError);
                if (action > 0)
                {
                    state = action;
                    Push(ref count, state, (lookaheadIndex, lookaheadIndex));
                    peak = Math.Max(peak, count);
                    highest = Math.Max(highest, count);
                    lastShifted = lookaheadIndex;
                    lookahead = -1;
                    shiftPending = true;
                    shifts++;
                    continue;
                }

                if (action == 0)
                {
                    return End(LalrOutcome.SyntaxError, lookaheadIndex, explicitError);
                }

                rule = -action;
            }
            else
            {
                rule = _t.DefAct[state];
                if (rule == 0)
                {
                    return End(LalrOutcome.SyntaxError, lookaheadIndex, false);
                }
            }

            // yyreduce
            int length = _t.R2[rule];
            (int First, int Last) span = (-1, -1);
            for (int i = count - length; i < count; i++)
            {
                if (_spans[i].First < 0)
                {
                    continue;   // an empty symbol, or the MODE token (index -1), as in pgo_trace.c
                }

                if (span.First < 0)
                {
                    span.First = _spans[i].First;
                }

                span.Last = _spans[i].Last;
            }

            _count = count;
            HasLookahead = lookahead >= 0;
            ReducedSpan = span;
            OnReduce?.Invoke(rule);
            if (firstRaising == 0 && grammar.Rules[rule].CanRaise)
            {
                firstRaising = rule;
            }

            if (trace is not null)
            {
                if (span.First < 0)
                {
                    trace.Append(CultureInfo.InvariantCulture, $"R {rule} - - {count}\n");
                }
                else
                {
                    trace.Append(CultureInfo.InvariantCulture, $"R {rule} {span.First} {span.Last} {count}\n");
                }
            }

            count -= length;
            state = _t.Goto(_stack[count - 1], _t.R1[rule]);
            Push(ref count, state, span);
            peak = Math.Max(peak, count);
            highest = Math.Max(highest, count);
        }

        LalrResult End(LalrOutcome outcome, int token, bool explicitError)
        {
            _count = count;
            if (trace is not null)
            {
                string la = lookahead >= 0 ? lookaheadIndex.ToString(CultureInfo.InvariantCulture) : "-";
                trace.Append(CultureInfo.InvariantCulture, $"Z {state} {la} {count} -\n");
            }

            return new LalrResult(outcome, token, state, count, explicitError, firstRaising, shifts, highest);
        }
    }

    private void Push(ref int count, int state, (int First, int Last) span)
    {
        if (count == _stack.Length)
        {
            Array.Resize(ref _stack, count * 2);
            Array.Resize(ref _spans, count * 2);
        }

        _stack[count] = state;
        _spans[count] = span;
        count++;
    }
}
