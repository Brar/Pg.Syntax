namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>
/// Random sentences for comparing the parser with the grammar oracle: walks over bison's automaton. A walk starts in
/// a random state, reached by its cheapest path, goes on with tokens the automaton can use there, and often ends in
/// one that does not fit. Unlike the LR-state suite, which shows every state every kind of token once, the walks
/// reach the states in ever new surroundings.
/// </summary>
/// <remarks>
/// The same seed and index give the same sentence. The instance holds nothing that changes, so threads can share it.
/// The tokens are what the walk intended: the text may lex to others, because of the lookahead filter. So whoever
/// uses a sentence takes the tokens from the text.
/// </remarks>
public sealed class RandomWalks
{
    /// <summary>A change that gives other sentences or texts for the same seed raises it.</summary>
    public const int GeneratorVersion = 2;

    private const int MaxTokens = 30;

    /// <summary>
    /// Names that an action of gram.y compares with: role options and role names, partition strategies and bounds,
    /// row-security words, encodings and the options of XMLTABLE. As identifiers: a keyword among them is quoted.
    /// </summary>
    private static readonly string[] s_names =
    [
        "\"none\"", "public", "superuser", "nosuperuser", "createrole", "nocreaterole", "replication", "noreplication", "createdb", "nocreatedb",
        "login", "nologin", "bypassrls", "nobypassrls", "noinherit", "permissive", "restrictive", "modulus", "remainder", "hash", "\"list\"",
        "\"range\"", "utf8", "UTF16", "latin1", "\"path\"", "\"default\"", "__pg__is_not_null", "\"NONE\"", "\"Public\"",
    ];

    private static readonly string[] s_integers = ["0", "1", "2", "53", "54", "32767", "32768", "2147483647", "0x0", "0b1"];
    private static readonly string[] s_strings = ["'s'", "''", "'utf8'", "'none'", "E'a'", "$$x$$"];

    /// <summary>What the lexer refuses, at the end of a text: it shows whether bison had read that far.</summary>
    private static readonly string[] s_broken = ["'abc", "\"\"", "1a", "/* c", "$1a", "E'\\xz'", "U&'\\zzzz'", "0x"];

    private readonly BisonTables _t;
    private readonly TokenRealizer _realizer;
    private readonly (int Mode, int[] Tokens)[] _starts;
    private readonly int[] _terminals;
    private readonly int _identifier;
    private readonly int _integer;
    private readonly int _string;
    private readonly int _semicolon;
    private readonly int[]?[] _words;       // per state: the keywords it can shift as a name
    private readonly int[]?[] _others;      // per state: the other tokens it has an action of its own for

    public RandomWalks(Grammar grammar, Automaton automaton)
    {
        _t = grammar.Tables;
        _realizer = new TokenRealizer(grammar);
        _identifier = grammar.Symbol("IDENT").Number;
        _integer = grammar.Symbol("ICONST").Number;
        _string = grammar.Symbol("SCONST").Number;
        _semicolon = grammar.Symbol("';'").Number;
        _terminals = [.. grammar.Terminals.Select(static symbol => symbol.Number).Where(number => number != BisonTables.EndSymbol && _realizer.CanRealize([number]))];
        var yields = new MinimalYields(grammar);
        var suite = new LrStateSuite(grammar, automaton);
        var starts = new List<(int, int[])>();
        int[] keywordLists =
        [
            .. ((string[])["unreserved_keyword", "col_name_keyword", "type_func_name_keyword", "reserved_keyword", "bare_label_keyword"]).Select(name => grammar.Symbol(name).Number),
        ];
        _words = new int[]?[_t.StateCount];
        _others = new int[]?[_t.StateCount];
        foreach (LrState state in automaton.States)
        {
            List<int>? path = !suite.IsReachable(state.Number) ? null
                : yields.Expand(suite.AccessPath(state.Number), out _)
                    ?? (suite.AccessPathWithoutFilterTokens(state.Number) is List<GrammarSymbol> plain ? yields.Expand(plain, out _) : null);
            if (path is not null && !path.Contains(BisonTables.EndSymbol))
            {
                Sentence sentence = _realizer.ToSentence(path);
                starts.Add((sentence.Mode, [.. sentence.Tokens]));
            }

            if (state.IsConsistent)
            {
                continue;
            }

            var words = new List<int>();
            var others = new List<int>();
            foreach (int token in _terminals)
            {
                int action = _t.Action(state.Number, token, out _);
                if (action == 0 || (action < 0 && -action == state.DefaultReduction))
                {
                    continue;
                }

                bool word = action > 0 && automaton.States[action].Kernel.All(item => keywordLists.Contains(grammar.Rules[item.Rule].Lhs.Number));
                (word ? words : others).Add(token);
            }

            _words[state.Number] = [.. words];
            _others[state.Number] = [.. others];
        }

        _starts = [.. starts];
    }

    /// <summary>The number of states a walk can start in.</summary>
    public int StartCount => _starts.Length;

    /// <summary>The sentence of a seed and an index.</summary>
    public Sentence Generate(ulong seed, int index)
    {
        var random = new SplitMix(seed * 0x9E3779B97F4A7C15UL ^ (uint)index);
        (int mode, int[] prefix) = _starts[random.Next(4) == 0 ? 0 : random.Next(_starts.Length)];
        var tokens = new List<int>(prefix);
        var stack = new List<int> { 0 };
        int modeToken = _realizer.ModeToken(mode);
        if (modeToken >= 0 && !Advance(stack, modeToken))
        {
            return new Sentence(mode, tokens);
        }

        foreach (int token in prefix)
        {
            if (!Advance(stack, token))
            {
                return new Sentence(mode, tokens);
            }
        }

        int length = tokens.Count + 1 + random.Next(MaxTokens);
        while (tokens.Count < length)
        {
            int token = Choose(stack, ref random);
            tokens.Add(token);
            if (!Advance(stack, token))
            {
                // The token does not fit: the walk ends here.
                return new Sentence(mode, tokens);
            }
        }

        if (random.Next(3) == 0)
        {
            tokens.Add(_terminals[random.Next(_terminals.Length)]);
        }

        return new Sentence(mode, tokens);
    }

    /// <summary>
    /// The text of a sentence with the same seed and index: now and then a name or number that the grammar's
    /// actions look at, and now and then a token at the end that the lexer refuses.
    /// </summary>
    public string Realize(Sentence sentence, ulong seed, int index)
    {
        var random = new SplitMix(seed * 0xD1B54A32D192ED03UL ^ (uint)index);
        string?[] spellings = new string?[sentence.Tokens.Count];
        for (int i = 0; i < spellings.Length; i++)
        {
            int token = sentence.Tokens[i];
            string[]? choices = token == _identifier ? s_names : token == _integer ? s_integers : token == _string ? s_strings : null;
            if (choices is not null && random.Next(4) == 0)
            {
                spellings[i] = choices[random.Next(choices.Length)];
            }
        }

        string text = _realizer.Realize(sentence.Tokens, spellings);
        return random.Next(20) == 0 ? text + " " + s_broken[random.Next(s_broken.Length)] : text;
    }

    /// <summary>
    /// The beginning of a text that nests SQL function bodies until a statement begins with this many entries on
    /// bison's stack, as texts to repeat. A walk behind it meets the stack limit where the caller wants it. Every
    /// height from 89 on can be reached.
    /// </summary>
    public static (int Count, string Text)[] NestStatement(int height)
    {
        // A body adds nine entries: CREATE opt_or_replace FUNCTION func_name func_args opt_createfunc_opt_list BEGIN
        // ATOMIC routine_body_stmt_list. RETURNS int makes them eleven.
        const int Body = 9;
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 89);
        int rest = height - 1;          // state 0
        int longer = 0;
        for (; rest % Body != 0; rest -= Body + 2)
        {
            longer++;
        }

        return [(longer, "CREATE FUNCTION f()RETURNS int BEGIN ATOMIC "), (rest / Body, "CREATE FUNCTION f()BEGIN ATOMIC ")];
    }

    /// <summary>A token to go on with: mostly one that bison can use now or after some default reductions.</summary>
    private int Choose(List<int> stack, ref SplitMix random)
    {
        if (random.Next(25) == 0)
        {
            return _terminals[random.Next(_terminals.Length)];
        }

        var ahead = new List<int>(stack);
        for (int steps = 0; steps < 200; steps++)
        {
            int state = ahead[^1];
            if (state == _t.Final)
            {
                break;
            }

            int reduction = _t.DefAct[state];
            if (_t.IsConsistent(state))
            {
                Reduce(ahead, reduction);
                continue;
            }

            int[] words = _words[state]!;
            int[] others = _others[state]!;
            if (reduction != 0 && (random.Next(2) == 0 || words.Length + others.Length == 0))
            {
                Reduce(ahead, reduction);
                continue;
            }

            if (words.Length > 0 && Array.IndexOf(others, _identifier) >= 0 && random.Next(3) == 0)
            {
                return _identifier;
            }

            if (others.Length > 0 && (words.Length == 0 || random.Next(3) != 0))
            {
                return others[random.Next(others.Length)];
            }

            if (words.Length > 0)
            {
                return words[random.Next(words.Length)];
            }

            break;
        }

        return _semicolon;
    }

    private void Reduce(List<int> stack, int rule)
    {
        stack.RemoveRange(stack.Count - _t.R2[rule], _t.R2[rule]);
        stack.Add(_t.Goto(stack[^1], _t.R1[rule]));
    }

    /// <summary>Lets bison read the token. Returns false if it cannot use it.</summary>
    private bool Advance(List<int> stack, int token)
    {
        while (true)
        {
            int state = stack[^1];
            if (state == _t.Final)
            {
                return false;
            }

            int action = _t.IsConsistent(state) ? -_t.DefAct[state] : _t.Action(state, token, out _);
            if (action > 0)
            {
                stack.Add(action);
                return true;
            }

            if (action == 0)
            {
                return false;
            }

            Reduce(stack, -action);
        }
    }

    /// <summary>SplitMix64: the same numbers on every runtime, which <see cref="Random"/> does not promise.</summary>
    private struct SplitMix(ulong seed)
    {
        private ulong _state = seed;

        /// <summary>A number from 0 up to, but not including, <paramref name="bound"/>.</summary>
        public int Next(int bound)
        {
            ulong z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (int)((z ^ (z >> 31)) % (ulong)bound);
        }
    }
}
