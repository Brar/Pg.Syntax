namespace Pg.Syntax.GrammarTools.Generation;

/// <summary>
/// The keyword × name-position matrix (oracle.md 6.4): every keyword of kwlist.h in the place of every kind of name,
/// each in the cheapest sentences around that name. A parser whose name predicate accepts one keyword too many, or
/// one too few, fails here: LEFT is no ColId, but it is a type_function_name.
/// </summary>
public sealed class KeywordMatrix(Grammar grammar)
{
    /// <summary>The nonterminals that stand for a name: an identifier or keywords of certain categories.</summary>
    public static readonly IReadOnlyList<string> NameNonterminals = ["ColId", "type_function_name", "NonReservedWord", "ColLabel", "BareColLabel"];

    /// <summary>The number of cheapest contexts per name nonterminal.</summary>
    public const int ContextsPerName = 3;

    private readonly MinimalYields _yields = new(grammar);
    private readonly BaseTokenFilter _filter = new(grammar);
    private readonly TokenRealizer _realizer = new(grammar);
    private readonly LalrSimulator _simulator = new(grammar);

    /// <summary>Keyword and position pairs for which no text exists: the lookahead filter would change the keyword.</summary>
    public int ExcludedByFilter { get; private set; }

    /// <summary>The inputs: per name nonterminal and context, one per keyword in kwlist.h order.</summary>
    public List<GeneratedInput> Generate()
    {
        var inputs = new List<GeneratedInput>();
        ExcludedByFilter = 0;
        foreach (string name in NameNonterminals)
        {
            GrammarSymbol nonterminal = grammar.Symbol(name);
            int position = 0;

            // One level of alternatives: the cheapest parents of the name, each in its own cheapest context.
            foreach ((List<GrammarSymbol> prefix, List<GrammarSymbol> suffix) in _yields.Contexts(nonterminal, levels: 1, perLevel: ContextsPerName))
            {
                position++;
                foreach (Keyword keyword in grammar.Keywords)
                {
                    if (_yields.Expand([.. prefix, grammar.Symbol(keyword.Token), .. suffix], out int[]? open) is not List<int> terminals || open is not null)
                    {
                        ExcludedByFilter++;
                        continue;
                    }

                    Sentence written = _realizer.ToSentence(terminals);
                    var sentence = new Sentence(written.Mode, _filter.Refilter(written.Tokens));
                    if (!sentence.Tokens.SequenceEqual(written.Tokens))
                    {
                        ExcludedByFilter++;
                        continue;
                    }

                    LalrResult prediction = _simulator.Parse([.. sentence.Tokens], _realizer.ModeToken(sentence.Mode));
                    inputs.Add(new GeneratedInput($"keyword {keyword.Token} as {name} #{position}", sentence, _realizer.Realize(sentence.Tokens), prediction));
                }
            }
        }

        return inputs;
    }
}
