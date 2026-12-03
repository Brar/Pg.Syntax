using System.Globalization;
using System.Text;
using Pg.Syntax.GrammarTools;
using Pg.Syntax.Oracle.Formats;

namespace Pg.Syntax.Oracle;

/// <summary>A difference between the grammar oracle and PostgreSQL.</summary>
/// <param name="Index">The index of the input.</param>
/// <param name="Kind">A short class name, for counting.</param>
public sealed record GrammarMismatch(int Index, string Kind, string Detail);

/// <summary>
/// Validates the in-process grammar oracle (GrammarTools' tables and simulator) against the real oracle and its
/// trace build (oracle.md 6.2, "Validation"): over PostgreSQL's own base tokens the simulator must make the same
/// moves bison made, and predict the same error.
/// </summary>
public sealed class GrammarValidation(Grammar grammar)
{
    private readonly LalrSimulator _simulator = new(grammar);
    private readonly int[] _modeTokens =
    [
        -1,
        grammar.Symbol("MODE_TYPE_NAME").Number,
        grammar.Symbol("MODE_PLPGSQL_EXPR").Number,
        grammar.Symbol("MODE_PLPGSQL_ASSIGN1").Number,
        grammar.Symbol("MODE_PLPGSQL_ASSIGN2").Number,
        grammar.Symbol("MODE_PLPGSQL_ASSIGN3").Number,
    ];

    /// <summary>Inputs on which the comparison ran to the end.</summary>
    public int Compared { get; private set; }

    /// <summary>Inputs PostgreSQL accepted.</summary>
    public int Accepted { get; private set; }

    /// <summary>Inputs that ended in an error raised by an action (a check).</summary>
    public int ActionErrors { get; private set; }

    /// <summary>Inputs that ended in a syntax error or an exhausted stack.</summary>
    public int ParserErrors { get; private set; }

    /// <summary>Inputs whose lexing failed; the grammar oracle has nothing to say about them.</summary>
    public int LexerErrors { get; private set; }

    /// <summary>The (state, lookahead token) pairs the replay of PostgreSQL's tokens went through: the table entries the inputs use.</summary>
    public HashSet<(int State, int Token)> Lookaheads { get; } = [];

    /// <summary>The table indexes of the rules PostgreSQL reduced, over all traced inputs.</summary>
    public HashSet<int> ReducedRules { get; } = [];

    /// <summary>Compares one input.</summary>
    /// <param name="trace">The trace build's row; null compares outcomes and errors only (for inputs with huge traces).</param>
    /// <param name="expectedTokens">The base tokens a generator meant to write, or null.</param>
    public IEnumerable<GrammarMismatch> Check(int index, OracleInput input, LexRow lex, ParseRow parse, TraceRow? trace, IReadOnlyList<int>? expectedTokens = null)
    {
        if (parse.Ok is null || lex.Base is null || (trace is not null && trace.Trace is null))
        {
            yield return new GrammarMismatch(index, "not-representable", parse.Message ?? "");
            yield break;
        }

        if (parse.InternalPos is not 0 || (trace is not null && trace.InternalPos is not 0))
        {
            yield return new GrammarMismatch(index, "internalpos", $"oracle {parse.InternalPos}, trace build {trace?.InternalPos}");
        }

        // The trace build must behave like the pristine oracle.
        if (trace is not null && (parse.Ok != trace.Ok || parse.SqlState != trace.SqlState || parse.CursorPos != trace.CursorPos || parse.Message != trace.Message))
        {
            yield return new GrammarMismatch(index, "trace-build-differs", $"oracle: {Describe(parse)}; trace build: {Describe(trace.Ok, trace.SqlState, trace.CursorPos, trace.Message)}");
            yield break;
        }

        LexerDump dump = LexerDump.Parse(lex.Base);
        bool lexedToEnd = dump.Error is null && dump.Tokens.Count > 0 && dump.Tokens[^1].Name == "$end";
        int[] tokens = [.. dump.Tokens.Where(static token => token.Name != "$end").Select(token => grammar.TryGetSymbol(token.Name, out GrammarSymbol? symbol) && symbol!.IsTerminal ? symbol.Number : BisonTables.UndefinedSymbol)];
        if (expectedTokens is not null && lexedToEnd && !tokens.AsSpan().SequenceEqual([.. expectedTokens]))
        {
            yield return new GrammarMismatch(index, "tokens", $"PostgreSQL lexed {Names(tokens)}, the generator meant {Names(expectedTokens)}");
        }

        StringBuilder? simulated = trace is null ? null : new StringBuilder();
        _simulator.OnReduce = null;
        _simulator.OnLookahead = (state, token) => Lookaheads.Add((state, token));
        LalrResult result = _simulator.Parse(tokens, _modeTokens[(int)input.Mode], simulated);
        string expected = ExpectedMessage(result, input.Text, dump, out int position);
        bool parserError = parse.Ok == false && parse.SqlState == "42601" && parse.Message == expected && parse.CursorPos == position && result.Outcome != LalrOutcome.Accepted;

        if (trace is null)
        {
            // Without a trace: the outcome, and the error wherever no check can have come first.
            if (parse.Ok.Value)
            {
                Accepted++;
                if (result.Outcome != LalrOutcome.Accepted)
                {
                    yield return new GrammarMismatch(index, "outcome", $"PostgreSQL accepts, the grammar oracle says {result.Outcome}");
                }
            }
            else if (parserError)
            {
                ParserErrors++;
            }
            else if (!lexedToEnd)
            {
                LexerErrors++;
            }
            else if (result.IsCertain)
            {
                yield return new GrammarMismatch(index, "error", $"PostgreSQL: {Describe(parse)}; the grammar oracle: {(result.Outcome == LalrOutcome.Accepted ? "accepted" : $"42601 at {position}: {expected}")}");
            }
            else
            {
                ActionErrors++;
            }

            Compared++;
            yield break;
        }

        string[] ours = simulated!.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string[] theirs = trace.Trace!.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (theirs.Length == 0 || !theirs[^1].StartsWith("Z ", StringComparison.Ordinal))
        {
            yield return new GrammarMismatch(index, "trace-incomplete", "the trace does not end with a Z line");
            yield break;
        }

        foreach (string line in theirs)
        {
            if (line.StartsWith("R ", StringComparison.Ordinal))
            {
                ReadOnlySpan<char> rule = line.AsSpan(2);
                ReducedRules.Add(int.Parse(rule[..rule.IndexOf(' ')], NumberStyles.None, CultureInfo.InvariantCulture));
            }
        }

        string raisingRule = theirs[^1].Split(' ')[4];
        if (parse.Ok.Value || (raisingRule == "-" && lexedToEnd))
        {
            // Accepted, a syntax error or an exhausted stack: bison ran to its own end, so the traces are equal.
            if (!ours.AsSpan().SequenceEqual(theirs))
            {
                yield return new GrammarMismatch(index, "trace", FirstDifference(ours, theirs));
                yield break;
            }

            if (parse.Ok.Value)
            {
                Accepted++;
                if (result.Outcome != LalrOutcome.Accepted)
                {
                    yield return new GrammarMismatch(index, "outcome", $"PostgreSQL accepts, the grammar oracle says {result.Outcome}");
                }
            }
            else
            {
                ParserErrors++;
                if (!parserError)
                {
                    yield return new GrammarMismatch(index, "error", $"PostgreSQL: {Describe(parse)}; the grammar oracle: 42601 at {position}: {expected}");
                }
            }
        }
        else if (raisingRule != "-")
        {
            // An action raised: the trace stops in the middle of that reduction.
            ActionErrors++;
            int rule = int.Parse(raisingRule, NumberStyles.None, CultureInfo.InvariantCulture);
            int common = theirs.Length - 1;
            if (ours.Length <= common || !ours.AsSpan(0, common).SequenceEqual(theirs.AsSpan(0, common)))
            {
                yield return new GrammarMismatch(index, "trace", FirstDifference(ours, theirs[..common]));
            }
            else if (!ours[common].StartsWith($"R {rule} ", StringComparison.Ordinal))
            {
                yield return new GrammarMismatch(index, "trace", $"PostgreSQL raised in rule {rule}, the grammar oracle continues with '{ours[common]}'");
            }

            if (!grammar.Rules[rule].CanRaise)
            {
                yield return new GrammarMismatch(index, "unflagged-raise", $"rule {rule} ({grammar.Rules[rule]}) raised '{parse.Message}' but is not flagged as raising");
            }
        }
        else
        {
            // The lexer raised while bison was reading: the trace is a prefix of ours, up to the failed read.
            LexerErrors++;
            int common = theirs.Length - 1;
            if (ours.Length < common || !ours.AsSpan(0, common).SequenceEqual(theirs.AsSpan(0, common)))
            {
                yield return new GrammarMismatch(index, "trace", FirstDifference(ours, theirs[..common]));
            }
        }

        Compared++;
    }

    /// <summary>The message and cursor position PostgreSQL produces for the simulator's outcome.</summary>
    private static string ExpectedMessage(LalrResult result, string text, LexerDump dump, out int position)
    {
        position = 0;
        if (dump.Tokens.Count == 0)
        {
            return "";
        }

        string what = result.Outcome == LalrOutcome.Exhausted ? "memory exhausted" : "syntax error";
        DumpToken token = result.Token >= 0 && result.Token < dump.Tokens.Count ? dump.Tokens[result.Token] : dump.Tokens[^1];
        position = token.Start + 1;
        if (token.Name == "$end")
        {
            return what + " at end of input";
        }

        // Offsets are code points; the text PostgreSQL quotes runs from the token to its end.
        int start = 0;
        for (int skipped = 0; skipped < token.Start; skipped++)
        {
            start += char.IsHighSurrogate(text[start]) ? 2 : 1;
        }

        int end = start;
        for (int taken = token.Start; taken < token.End; taken++)
        {
            end += char.IsHighSurrogate(text[end]) ? 2 : 1;
        }

        return $"{what} at or near \"{text[start..end]}\"";
    }

    private static string Describe(ParseRow parse) => Describe(parse.Ok, parse.SqlState, parse.CursorPos, parse.Message);

    private static string Describe(bool? ok, string? sqlState, int? cursorPos, string? message) =>
        ok == true ? "ok" : string.Create(CultureInfo.InvariantCulture, $"{sqlState} at {cursorPos}: {message}");

    private static string FirstDifference(string[] ours, string[] theirs)
    {
        int i = 0;
        while (i < ours.Length && i < theirs.Length && ours[i] == theirs[i])
        {
            i++;
        }

        string Line(string[] lines) => i < lines.Length ? lines[i] : "(end)";
        return string.Create(CultureInfo.InvariantCulture, $"line {i + 1}: the grammar oracle '{Line(ours)}', PostgreSQL '{Line(theirs)}'");
    }

    private string Names(IEnumerable<int> tokens) => string.Join(' ', tokens.Select(token => grammar.Symbols[token].Name));
}
