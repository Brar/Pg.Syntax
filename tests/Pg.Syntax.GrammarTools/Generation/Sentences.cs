using System.Globalization;
using System.Text;

namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>A generated input: base tokens (as the grammar sees them), ready to be written as SQL text.</summary>
/// <param name="Mode">The RawParseMode, 0 to 5: the MODE token is not part of <paramref name="Tokens"/>.</param>
/// <param name="Tokens">The terminals as symbol numbers, after <c>base_yylex</c>'s filter.</param>
public sealed record Sentence(int Mode, IReadOnlyList<int> Tokens);

/// <summary>
/// <c>base_yylex</c>'s one-token lookahead (parser.c) on token kinds: NOT, NULLS, WITH, WITHOUT and FORMAT become
/// their <c>_LA</c> forms before certain followers. The U&amp; forms are a lexer matter and do not occur in
/// generated sentences.
/// </summary>
public sealed class BaseTokenFilter
{
    private readonly Dictionary<int, (int Replacement, int[] Followers)> _rules = [];
    private readonly Dictionary<int, int> _core = [];

    public BaseTokenFilter(Grammar grammar)
    {
        Add("NOT", "NOT_LA", "BETWEEN", "IN_P", "LIKE", "ILIKE", "SIMILAR");
        Add("NULLS_P", "NULLS_LA", "FIRST_P", "LAST_P");
        Add("WITH", "WITH_LA", "TIME", "ORDINALITY");
        Add("WITHOUT", "WITHOUT_LA", "TIME");
        Add("FORMAT", "FORMAT_LA", "JSON");

        void Add(string token, string replacement, params string[] followers)
        {
            int number = grammar.Symbol(token).Number;
            int replaced = grammar.Symbol(replacement).Number;
            _rules.Add(number, (replaced, [.. followers.Select(name => grammar.Symbol(name).Number)]));
            _core.Add(replaced, number);
        }
    }

    /// <summary>The token <c>core_yylex</c> returns for a base token: the <c>_LA</c> forms map back to their keyword.</summary>
    public int ToCore(int baseToken) => _core.TryGetValue(baseToken, out int core) ? core : baseToken;

    /// <summary>Applies the filter to core tokens (symbol numbers). The end of input follows the last token.</summary>
    public int[] Apply(IReadOnlyList<int> coreTokens)
    {
        int[] result = new int[coreTokens.Count];
        for (int i = 0; i < result.Length; i++)
        {
            int token = coreTokens[i];
            int next = i + 1 < coreTokens.Count ? coreTokens[i + 1] : BisonTables.EndSymbol;
            result[i] = _rules.TryGetValue(token, out (int Replacement, int[] Followers) rule) && rule.Followers.Contains(next) ? rule.Replacement : token;
        }

        return result;
    }

    /// <summary>What the parser sees after the text of the base tokens has gone through the lexer and the filter again.</summary>
    public int[] Refilter(IReadOnlyList<int> baseTokens) => Apply([.. baseTokens.Select(ToCore)]);
}

/// <summary>Writes terminals as SQL text (oracle.md 6.3, step 4): one fixed spelling per terminal, single spaces between.</summary>
public sealed class TokenRealizer
{
    private readonly string?[] _text;
    private readonly int _ident;
    private readonly int[] _modes;

    public TokenRealizer(Grammar grammar)
    {
        _text = new string?[grammar.Tables.TokenCount];
        _ident = grammar.Symbol("IDENT").Number;
        foreach (GrammarSymbol symbol in grammar.Terminals)
        {
            _text[symbol.Number] = symbol.Name switch
            {
                _ when symbol.Keyword is not null => symbol.Keyword.Text.ToUpperInvariant(),
                "ICONST" => "1",
                "FCONST" => "1.5",
                "SCONST" => "'s'",
                "BCONST" => "B'1'",
                "XCONST" => "X'1F'",
                "Op" => "~~~",
                "PARAM" => "$1",
                "TYPECAST" => "::",
                "COLON_EQUALS" => ":=",
                "EQUALS_GREATER" => "=>",
                "LESS_EQUALS" => "<=",
                "GREATER_EQUALS" => ">=",
                "NOT_EQUALS" => "<>",
                "NOT_LA" => "NOT",
                "NULLS_LA" => "NULLS",
                "WITH_LA" => "WITH",
                "WITHOUT_LA" => "WITHOUT",
                "FORMAT_LA" => "FORMAT",
                ['\'', char c, '\''] => c.ToString(),
                _ => null,      // IDENT (numbered), MODE tokens, and the tokens no rule uses
            };
        }

        _modes =
        [
            -1,
            grammar.Symbol("MODE_TYPE_NAME").Number,
            grammar.Symbol("MODE_PLPGSQL_EXPR").Number,
            grammar.Symbol("MODE_PLPGSQL_ASSIGN1").Number,
            grammar.Symbol("MODE_PLPGSQL_ASSIGN2").Number,
            grammar.Symbol("MODE_PLPGSQL_ASSIGN3").Number,
        ];
    }

    /// <summary>The MODE token that raw_parser injects for a RawParseMode, or −1 for the default mode.</summary>
    public int ModeToken(int mode) => _modes[mode];

    /// <summary>Splits a terminal string that may start with a MODE token into the mode and the rest.</summary>
    public Sentence ToSentence(IReadOnlyList<int> terminals)
    {
        int mode = terminals.Count > 0 ? Array.IndexOf(_modes, terminals[0], 1) : -1;
        return mode > 0 ? new Sentence(mode, [.. terminals.Skip(1)]) : new Sentence(0, terminals);
    }

    /// <summary>Whether every token has a spelling.</summary>
    public bool CanRealize(IReadOnlyList<int> tokens) => tokens.All(token => token == _ident || _text[token] is not null);

    /// <summary>
    /// The SQL text: identifiers are <c>x1</c>, <c>x2</c>, … in order, which are never keywords.
    /// <paramref name="spellings"/> may give a token its own spelling.
    /// </summary>
    public string Realize(IReadOnlyList<int> tokens, IReadOnlyList<string?>? spellings = null)
    {
        var text = new StringBuilder();
        int identifiers = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            int token = tokens[i];
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            if (spellings?[i] is string spelling)
            {
                text.Append(spelling);
            }
            else if (token == _ident)
            {
                text.Append(CultureInfo.InvariantCulture, $"x{++identifiers}");
            }
            else
            {
                text.Append(_text[token] ?? throw new ArgumentException($"Token {token} has no spelling.", nameof(tokens)));
            }
        }

        return text.ToString();
    }
}
