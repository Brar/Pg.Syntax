namespace Pg.Syntax.Syntax;

// Trivia with tokens in it (syntax-tree.md §1.5).

/// <summary>
/// The tokens in a piece of trivia. It is no part of the tree of nodes: it has no parent, only
/// <see cref="SyntaxTrivia.GetStructure"/> leads to it, and neither the descendants of a node nor a walker have it.
/// </summary>
[SyntaxCategory(GenerateMissingNode = false)]
public closed partial class StructuredTriviaSyntax : SyntaxNode
{
    /// <summary>The trivia that has these tokens.</summary>
    public SyntaxTrivia ParentTrivia { get; internal set; }
}

/// <summary>
/// A token that recovery skipped, because it fits nothing where it stands. It is a part of the leading trivia of the next token
/// that is in the tree.
/// </summary>
[SyntaxNode]
public sealed partial class SkippedTokensTriviaSyntax : StructuredTriviaSyntax
{
    /// <summary>The skipped token. Every skipped token is a piece of trivia of its own, so this is always one.</summary>
    public partial SyntaxTokenList Tokens { get; }
}

/// <summary>
/// The clause <c>UESCAPE '!'</c> behind an identifier or a string with <c>U&amp;</c>. To the grammar it is a part of that token,
/// and here of its trailing trivia.
/// </summary>
[SyntaxNode]
public sealed partial class UescapeClauseTriviaSyntax : StructuredTriviaSyntax
{
    /// <summary>The <c>UESCAPE</c>. What stands between it and the string is its trailing trivia.</summary>
    [TokenKinds("UescapeKeyword")]
    public partial SyntaxToken UescapeKeyword { get; }

    /// <summary>The string with the escape character; null if something else follows, which is an error.</summary>
    [TokenKinds("StringLiteralToken")]
    public partial SyntaxToken? EscapeString { get; }
}
