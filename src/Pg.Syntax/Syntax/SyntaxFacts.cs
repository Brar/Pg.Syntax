using Pg.Syntax.Lexing;

namespace Pg.Syntax.Syntax;

public static partial class SyntaxFacts
{
    /// <summary>
    /// The text of a kind of token that has only one: a keyword in lower case, an operator with a kind of its own, or a
    /// punctuation mark. Null for any other kind, also for <see cref="SyntaxKind.NotEqualsToken"/>, which is written
    /// <c>&lt;&gt;</c> or <c>!=</c>.
    /// </summary>
    public static string? GetText(SyntaxKind kind) => kind switch
    {
        SyntaxKind.ColonColonToken => "::",
        SyntaxKind.DotDotToken => "..",
        SyntaxKind.ColonEqualsToken => ":=",
        SyntaxKind.EqualsGreaterToken => "=>",
        SyntaxKind.LessEqualsToken => "<=",
        SyntaxKind.GreaterEqualsToken => ">=",
        SyntaxKind.CommaToken => ",",
        SyntaxKind.OpenParenToken => "(",
        SyntaxKind.CloseParenToken => ")",
        SyntaxKind.OpenBracketToken => "[",
        SyntaxKind.CloseBracketToken => "]",
        SyntaxKind.DotToken => ".",
        SyntaxKind.SemicolonToken => ";",
        SyntaxKind.ColonToken => ":",
        SyntaxKind.PlusToken => "+",
        SyntaxKind.MinusToken => "-",
        SyntaxKind.AsteriskToken => "*",
        SyntaxKind.SlashToken => "/",
        SyntaxKind.PercentToken => "%",
        SyntaxKind.CaretToken => "^",
        SyntaxKind.LessThanToken => "<",
        SyntaxKind.GreaterThanToken => ">",
        SyntaxKind.EqualsToken => "=",
        _ => GetKeywordText(kind),
    };

    /// <summary>
    /// Whether a name has to be written in double quotes in a place for a name (<see cref="SyntaxToken.NameCategory"/>). It does
    /// if it is no identifier as PostgreSQL's lexer reads one, if it has a capital letter from A to Z, which would be folded, or
    /// if it is a keyword that means something else there.
    /// </summary>
    /// <remarks>
    /// Some words are accepted by the grammar and still mean something else beside certain neighbours: <c>rows</c> begins a
    /// clause of a window, <c>nulls first</c> is no column with an alias, and <c>operator(</c> is no call. For these the
    /// answer is always yes: quotes that are not needed do no harm.
    /// </remarks>
    /// <param name="name">The name, without quotes.</param>
    /// <param name="place">What gram.y takes in that place.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="place"/> is no place for a name.</exception>
    public static bool NeedsQuotes(ReadOnlySpan<char> name, NameCategory place)
    {
        if (place is NameCategory.None or > NameCategory.RoleSpec)
        {
            throw new ArgumentOutOfRangeException(nameof(place), place, "That is no place for a name.");
        }

        if (name.IsEmpty || !CharClasses.IsIdentifierStart(name[0]) || name.ContainsAny(CharClasses.IdentifierStop) || name.ContainsAnyInRange('A', 'Z'))
        {
            return true;
        }

        SyntaxKind keyword = default(SqlKeywords).Lookup(name);
        return keyword != SyntaxKind.None && (!NameSlots.Accepts(place, keyword) || NameSlots.DependsOnNeighbours(keyword));
    }
}
