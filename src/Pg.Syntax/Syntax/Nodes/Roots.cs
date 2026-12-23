namespace Pg.Syntax.Syntax;

// The roots: what a whole text is.

/// <summary>The root of a tree. Its type says what the text was parsed as.</summary>
[SyntaxCategory(GenerateMissingNode = false)]
public closed partial class RootSyntax : SyntaxNode;

/// <summary>gram.y: parse_toplevel, stmtmulti. The statements of a text.</summary>
[SyntaxNode]
public sealed partial class StatementListSyntax : RootSyntax
{
    /// <summary>The statements.</summary>
    public partial SyntaxList<RawStatementSyntax> Statements { get; }

    /// <summary>The end of the text.</summary>
    public partial SyntaxToken EndOfFileToken { get; }
}

/// <summary>gram.y: toplevel_stmt. One statement with the semicolon behind it. Between two semicolons there may be no statement.</summary>
[SyntaxNode]
public sealed partial class RawStatementSyntax : SyntaxNode
{
    /// <summary>The statement; null where there is only a semicolon.</summary>
    public partial StatementSyntax? Statement { get; }

    /// <summary>The <c>;</c>, if it is there.</summary>
    public partial SyntaxToken? SemicolonToken { get; }
}

/// <summary>The one type name of a text parsed in the mode <c>TypeName</c>.</summary>
[SyntaxNode]
public sealed partial class TypeNameRootSyntax : RootSyntax
{
    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The end of the text.</summary>
    public partial SyntaxToken EndOfFileToken { get; }
}
