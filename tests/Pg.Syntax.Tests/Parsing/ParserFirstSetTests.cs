using Pg.Syntax.GrammarTools;
using Pg.Syntax.GrammarTools.Analysis;
using Pg.Syntax.Parsing;
using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Parsing;

/// <summary>
/// The parser's hand-written token sets are the FIRST sets that GrammarTools computes from gram.y
/// (syntax-tree.md §3.3), and its name predicates are gram.y's name nonterminals.
/// </summary>
public class ParserFirstSetTests
{
    private static readonly Grammar s_grammar = GrammarData.Grammar;
    private static readonly Ll1Analysis s_analysis = new(s_grammar);

    /// <summary>Every kind the parser can see, with gram.y's name of the token.</summary>
    private static IEnumerable<(SyntaxKind Kind, string Token)> ParserTokens()
    {
        var keywords = s_grammar.Keywords.ToDictionary(static keyword => keyword.Text, StringComparer.Ordinal);
        foreach (SyntaxKind kind in Enum.GetValues<SyntaxKind>())
        {
            // The U& kinds are the core lexer's; the parser sees them as IDENT and SCONST.
            if (kind is SyntaxKind.UnicodeIdentifierToken or SyntaxKind.UnicodeStringLiteralToken)
            {
                continue;
            }

            if ((SyntaxFacts.GetKeywordText(kind) is string text ? keywords[text].Token : BisonModel.TokenName(kind)) is string token)
            {
                yield return (kind, token);
            }
        }

        yield return (ParserKinds.NotLa, "NOT_LA");
        yield return (ParserKinds.NullsLa, "NULLS_LA");
        yield return (ParserKinds.WithLa, "WITH_LA");
        yield return (ParserKinds.WithoutLa, "WITHOUT_LA");
        yield return (ParserKinds.FormatLa, "FORMAT_LA");
    }

    private static void AssertIsFirstOf(string nonterminal, Func<SyntaxKind, bool> predicate)
    {
        var first = s_analysis.First(s_grammar.Symbol(nonterminal)).Select(static symbol => symbol.Name).ToHashSet(StringComparer.Ordinal);
        string[] missing = [.. ParserTokens().Where(token => first.Contains(token.Token) && !predicate(token.Kind)).Select(static token => token.Token)];
        string[] extra = [.. ParserTokens().Where(token => !first.Contains(token.Token) && predicate(token.Kind)).Select(static token => token.Token)];
        Assert.True(
            missing.Length == 0 && extra.Length == 0,
            $"FIRST({nonterminal}): the parser's set lacks [{string.Join(' ', missing)}] and has [{string.Join(' ', extra)}] too many.");
    }

    [Fact]
    public void The_parser_sees_every_terminal_of_the_grammar()
    {
        // gram.y's terminals without a token of the lexer: the end, bison's error tokens, the tokens the filter
        // makes (UIDENT, USCONST), the mode tokens that raw_parser injects, and the precedence names.
        string[] unseen = [.. s_grammar.Terminals.Select(static symbol => symbol.Name).Except(ParserTokens().Select(static token => token.Token)).Order(StringComparer.Ordinal)];
        Assert.Equal(
            ["$end", "$undefined", "MODE_PLPGSQL_ASSIGN1", "MODE_PLPGSQL_ASSIGN2", "MODE_PLPGSQL_ASSIGN3", "MODE_PLPGSQL_EXPR", "MODE_TYPE_NAME", "UIDENT", "UMINUS", "USCONST", "error"],
            unseen);
    }

    [Fact]
    public void The_expression_starts_are_the_FIRST_sets_of_gram_y()
    {
        AssertIsFirstOf("c_expr", Parser.IsCExprStart);
        AssertIsFirstOf("b_expr", Parser.IsBExprStart);
        AssertIsFirstOf("a_expr", Parser.IsAExprStart);
    }

    [Fact]
    public void The_name_predicates_are_the_name_nonterminals_of_gram_y()
    {
        AssertIsFirstOf("ColId", ParserKinds.IsColId);
        AssertIsFirstOf("type_function_name", ParserKinds.IsTypeFunctionName);
        AssertIsFirstOf("NonReservedWord", ParserKinds.IsNonReservedWord);
        AssertIsFirstOf("ColLabel", ParserKinds.IsColLabel);
        AssertIsFirstOf("BareColLabel", ParserKinds.IsBareColLabel);
        AssertIsFirstOf("col_name_keyword", ParserKinds.IsColumnNameKeyword);
        AssertIsFirstOf("type_func_name_keyword", ParserKinds.IsTypeFunctionNameKeyword);
        AssertIsFirstOf("unreserved_keyword", ParserKinds.IsUnreservedKeyword);
        AssertIsFirstOf("reserved_keyword", ParserKinds.IsReservedKeyword);
    }

    [Fact]
    public void The_statement_starts_are_the_FIRST_set_of_stmt()
    {
        AssertIsFirstOf("toplevel_stmt", static kind =>
            Parser.OtherStatementStarts.Contains(kind)
            || kind is SyntaxKind.SelectKeyword or SyntaxKind.OpenParenToken or SyntaxKind.ValuesKeyword or SyntaxKind.TableKeyword
                or SyntaxKind.WithKeyword or ParserKinds.WithLa);
    }
}
