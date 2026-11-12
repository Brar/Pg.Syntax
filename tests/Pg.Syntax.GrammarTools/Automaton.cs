using System.Globalization;

namespace Pg.Syntax.GrammarTools;

/// <summary>An item of a state: a rule with a position in its right-hand side.</summary>
/// <param name="Rule">The rule's table index.</param>
/// <param name="Dot">The number of right-hand symbols before the dot.</param>
public readonly record struct LrItem(int Rule, int Dot);

/// <summary>How bison resolved a shift/reduce conflict by precedence.</summary>
public enum ResolutionKind
{
    Shift,
    Reduce,

    /// <summary>%nonassoc: the token is a syntax error in this state.</summary>
    Error,
}

/// <summary>A "Conflict between rule … and token … resolved as …" line of the report.</summary>
/// <param name="Rule">The table index of the rule that could be reduced.</param>
/// <param name="Token">The symbol number of the lookahead.</param>
/// <param name="Reason">Bison's reason, for example <c>%nonassoc '&lt;'</c> or <c>IS &lt; '+'</c>.</param>
public sealed record ConflictResolution(int State, int Rule, int Token, ResolutionKind Kind, string Reason);

/// <summary>A state of bison's LALR(1) automaton, as the report (gram.output) describes it.</summary>
public sealed class LrState
{
    public required int Number { get; init; }

    /// <summary>The kernel items. The report made with <c>--report=state,solved</c> lists no closure items.</summary>
    public required IReadOnlyList<LrItem> Kernel { get; init; }

    /// <summary>Terminal symbol number to the state the shift enters.</summary>
    public required IReadOnlyDictionary<int, int> Shifts { get; init; }

    /// <summary>Nonterminal symbol number to the state the goto enters.</summary>
    public required IReadOnlyDictionary<int, int> Gotos { get; init; }

    /// <summary>Terminal symbol number to the rule (table index) reduced on exactly that lookahead.</summary>
    public required IReadOnlyDictionary<int, int> Reductions { get; init; }

    /// <summary>The rule (table index) of <c>$default reduce</c>, or 0.</summary>
    public required int DefaultReduction { get; init; }

    /// <summary>The terminals with <c>error (nonassociative)</c>.</summary>
    public required IReadOnlyList<int> ExplicitErrors { get; init; }

    public required IReadOnlyList<ConflictResolution> Resolutions { get; init; }

    /// <summary>Whether the state is <c>$default accept</c>.</summary>
    public required bool Accepts { get; init; }

    /// <summary>
    /// Whether the state never reads a lookahead (bison: a consistent state; yypact is YYPACT_NINF): its only action
    /// is a default reduction, or it is the accepting state.
    /// </summary>
    public bool IsConsistent => Accepts || (DefaultReduction != 0 && Shifts.Count == 0 && Reductions.Count == 0 && ExplicitErrors.Count == 0);

    /// <summary>Every rule the state can reduce, the default one included.</summary>
    public IEnumerable<int> ReducedRules =>
        DefaultReduction == 0 ? Reductions.Values.Distinct() : Reductions.Values.Append(DefaultReduction).Distinct();
}

/// <summary>Bison's automaton, read from the report of the oracle build (gram.output).</summary>
public sealed class Automaton
{
    private Automaton(LrState[] states)
    {
        States = states;
    }

    public IReadOnlyList<LrState> States { get; }

    public IEnumerable<ConflictResolution> Resolutions => States.SelectMany(static state => state.Resolutions);

    /// <summary>Parses the state descriptions of gram.output.</summary>
    public static Automaton Read(string report, Grammar grammar)
    {
        var states = new List<LrState>(grammar.Tables.StateCount);
        var kernel = new List<LrItem>();
        var shifts = new Dictionary<int, int>();
        var gotos = new Dictionary<int, int>();
        var reductions = new Dictionary<int, int>();
        var errors = new List<int>();
        var resolutions = new List<ConflictResolution>();
        int defaultReduction = 0;
        bool accepts = false;
        int number = -1;

        void Flush()
        {
            if (number < 0)
            {
                return;
            }

            if (number != states.Count)
            {
                throw new InvalidDataException($"gram.output: state {number} follows state {states.Count - 1}.");
            }

            states.Add(new LrState
            {
                Number = number,
                Kernel = [.. kernel],
                Shifts = new Dictionary<int, int>(shifts),
                Gotos = new Dictionary<int, int>(gotos),
                Reductions = new Dictionary<int, int>(reductions),
                DefaultReduction = defaultReduction,
                ExplicitErrors = [.. errors],
                Resolutions = [.. resolutions],
                Accepts = accepts,
            });
            kernel.Clear();
            shifts.Clear();
            gotos.Clear();
            reductions.Clear();
            errors.Clear();
            resolutions.Clear();
            defaultReduction = 0;
            accepts = false;
        }

        int start = report.IndexOf("\nState 0\n", StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidDataException("gram.output: no state descriptions found.");
        }

        foreach (ReadOnlySpan<char> line in report.AsSpan(start + 1).EnumerateLines())
        {
            if (line.IsEmpty)
            {
                continue;
            }

            if (line.StartsWith("State ", StringComparison.Ordinal))
            {
                Flush();
                number = ParseInt(line[6..]);
            }
            else if (line.StartsWith("  ", StringComparison.Ordinal) && char.IsAsciiDigit(line.TrimStart()[0]))
            {
                // "  2048 a_expr: a_expr • TYPECAST Typename" or "  2049       | a_expr • COLLATE any_name".
                // The rule number is right-aligned; no token name starts with a digit.
                ReadOnlySpan<char> rest = line.TrimStart();
                int space = rest.IndexOf(' ');
                int rule = ParseInt(rest[..space]) + 1;
                rest = rest[space..].TrimStart();
                int head = rest[0] == '|' ? 1 : rest.IndexOf(": ", StringComparison.Ordinal) + 1;
                int dot = 0;
                bool found = false;
                foreach (Range range in rest[head..].Split(' '))
                {
                    ReadOnlySpan<char> symbol = rest[head..][range];
                    if (symbol.IsEmpty || symbol is "%empty")
                    {
                        continue;
                    }

                    if (symbol is "•")
                    {
                        found = true;
                        break;
                    }

                    dot++;
                }

                if (!found)
                {
                    throw new InvalidDataException($"gram.output: an item without a dot in state {number}: {line}");
                }

                kernel.Add(new LrItem(rule, dot));
            }
            else if (line.StartsWith("    Conflict between rule ", StringComparison.Ordinal))
            {
                // Conflict between rule 2063 and token '<' resolved as an error (%nonassoc '<').
                ReadOnlySpan<char> rest = line["    Conflict between rule ".Length..];
                int space = rest.IndexOf(' ');
                int rule = ParseInt(rest[..space]) + 1;
                rest = rest[(space + " and token ".Length)..];
                int resolved = rest.IndexOf(" resolved as ", StringComparison.Ordinal);
                int token = grammar.Symbol(rest[..resolved].ToString()).Number;
                rest = rest[(resolved + " resolved as ".Length)..];
                int paren = rest.IndexOf(" (", StringComparison.Ordinal);
                ResolutionKind kind = rest[..paren] switch
                {
                    "shift" => ResolutionKind.Shift,
                    "reduce" => ResolutionKind.Reduce,
                    "an error" => ResolutionKind.Error,
                    _ => throw new InvalidDataException($"gram.output: unknown resolution in state {number}: {line}"),
                };
                resolutions.Add(new ConflictResolution(number, rule, token, kind, rest[(paren + 2)..^2].ToString()));
            }
            else if (line.StartsWith("    ", StringComparison.Ordinal) && line[4] != ' ')
            {
                // "    TOKEN  shift, and go to state N" and its relatives.
                ReadOnlySpan<char> rest = line[4..];
                int space = rest.IndexOf(' ');
                ReadOnlySpan<char> name = rest[..space];
                ReadOnlySpan<char> action = rest[space..].TrimStart();
                if (action.StartsWith("shift, and go to state ", StringComparison.Ordinal))
                {
                    shifts.Add(grammar.Symbol(name.ToString()).Number, ParseInt(action["shift, and go to state ".Length..]));
                }
                else if (action.StartsWith("go to state ", StringComparison.Ordinal))
                {
                    gotos.Add(grammar.Symbol(name.ToString()).Number, ParseInt(action["go to state ".Length..]));
                }
                else if (action.StartsWith("reduce using rule ", StringComparison.Ordinal))
                {
                    ReadOnlySpan<char> ruleText = action["reduce using rule ".Length..];
                    int rule = ParseInt(ruleText[..ruleText.IndexOf(' ')]) + 1;
                    if (name is "$default")
                    {
                        defaultReduction = rule;
                    }
                    else
                    {
                        reductions.Add(grammar.Symbol(name.ToString()).Number, rule);
                    }
                }
                else if (action is "error (nonassociative)")
                {
                    errors.Add(grammar.Symbol(name.ToString()).Number);
                }
                else if (action is "accept" && name is "$default")
                {
                    accepts = true;
                }
                else
                {
                    throw new InvalidDataException($"gram.output: unknown action in state {number}: {line}");
                }
            }
            else
            {
                throw new InvalidDataException($"gram.output: unexpected line in state {number}: {line}");
            }
        }

        Flush();
        return new Automaton([.. states]);
    }

    /// <summary>
    /// Checks the report against the tables: every state must react to every terminal and nonterminal exactly as
    /// yacc.c would with the tables. A difference means that a reader, or <see cref="BisonTables.Action"/>, is wrong.
    /// </summary>
    public void VerifyAgainstTables(Grammar grammar)
    {
        BisonTables t = grammar.Tables;
        Require(States.Count == t.StateCount, $"the report has {States.Count} states, the tables {t.StateCount}");
        foreach (LrState state in States)
        {
            int s = state.Number;
            Require(state.IsConsistent == t.IsConsistent(s), $"state {s}: consistent in the report only, or in the tables only");
            Require(state.Accepts == (s == t.Final), $"state {s}: accepting in the report only, or in the tables only");
            foreach (LrItem item in state.Kernel)
            {
                GrammarRule rule = grammar.Rules[item.Rule];
                Require(item.Dot <= rule.Rhs.Count, $"state {s}: the dot of rule {item.Rule} is outside the rule");
                Require(s == 0 || item.Dot == 0 || rule.Rhs[item.Dot - 1].Number == t.Stos[s], $"state {s}: an item does not end in the state's accessing symbol");
            }

            for (int symbol = 0; symbol < t.TokenCount; symbol++)
            {
                if (symbol == 1)
                {
                    continue;   // bison's error token: gram.y has no error rules
                }

                int action = state.Accepts ? 0 : t.Action(s, symbol, out bool explicitError);
                int expected;
                if (state.Shifts.TryGetValue(symbol, out int target))
                {
                    expected = target;
                }
                else if (state.Reductions.TryGetValue(symbol, out int rule))
                {
                    expected = -rule;
                }
                else if (state.ExplicitErrors.Contains(symbol))
                {
                    expected = 0;
                    Require(state.Accepts || t.Action(s, symbol, out explicitError) == 0 && explicitError, $"state {s}: {grammar.Symbols[symbol]} is no explicit error in the tables");
                }
                else
                {
                    expected = -state.DefaultReduction;
                }

                Require(action == expected, $"state {s}, lookahead {grammar.Symbols[symbol]}: the tables say {action}, the report {expected}");
            }

            foreach ((int nonterminal, int target) in state.Gotos)
            {
                Require(t.Goto(s, nonterminal) == target, $"state {s}: goto on {grammar.Symbols[nonterminal]} differs");
            }
        }

        static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidDataException("gram.output against gram.c: " + message + ".");
            }
        }
    }

    private static int ParseInt(ReadOnlySpan<char> text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
}
