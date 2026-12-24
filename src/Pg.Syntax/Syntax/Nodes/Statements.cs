namespace Pg.Syntax.Syntax;

// Statements.

/// <summary>gram.y: stmt. A statement.</summary>
[SyntaxCategory]
public closed partial class StatementSyntax : SyntaxNode;

/// <summary>gram.y: SelectStmt. A query as a statement.</summary>
[SyntaxNode]
public sealed partial class SelectStatementSyntax : StatementSyntax
{
    /// <summary>The query.</summary>
    public partial QuerySyntax Query { get; }
}

/// <summary>Tokens that begin no statement.</summary>
[SyntaxNode]
public sealed partial class BadStatementSyntax : StatementSyntax
{
    /// <summary>The tokens.</summary>
    public partial SyntaxTokenList Tokens { get; }
}

/// <summary>
/// A statement that has no nodes of its own yet: only its tokens. If the statement has a syntax error, these are the
/// tokens before it. This node goes away when every statement has its nodes.
/// </summary>
/// <remarks>
/// Its tokens are what the lexer says: a keyword that is used as a name is a keyword (<see cref="SyntaxToken.Kind"/>), and no
/// token has a <see cref="SyntaxToken.NameCategory"/>.
/// </remarks>
[SyntaxNode]
public sealed partial class UnmodeledStatementSyntax : StatementSyntax
{
    /// <summary>The tokens.</summary>
    public partial SyntaxTokenList Tokens { get; }
}
