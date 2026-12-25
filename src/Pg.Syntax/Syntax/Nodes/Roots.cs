namespace Pg.Syntax;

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

    /// <summary>
    /// The <c>;</c>; null if it is not there, behind the last statement or because it was forgotten before another one. The
    /// second is an error of this statement.
    /// </summary>
    public partial SyntaxToken? SemicolonToken { get; }

    /// <summary>
    /// Whether the statement has an error of the lexer or of the parser, wherever that points. PostgreSQL parses a text as a
    /// whole and rejects all of it if one statement has an error. This also holds for errors that are not listed because there
    /// are too many (<see cref="ParseOptions.MaxDiagnostics"/>), and for a statement that is nested too deeply for this library
    /// (<see cref="ParseOptions.LargeStackSize"/>): PostgreSQL may accept that one, but here it is not complete.
    /// </summary>
    /// <remarks>
    /// This is about the <see cref="SyntaxNode.Span"/> of the statement: what was skipped before it can belong to the statement
    /// before. To know whether anything is wrong with the whole text, ask <see cref="SyntaxTree.HasErrors"/>. Some errors belong to
    /// no statement: a comment behind the last semicolon that does not end; with <see cref="ErrorRecovery.StopAtFirstError"/> a token
    /// that begins no statement, because the tree ends before it; and what leaves a tree without statements, an internal error or no
    /// stack at all.
    /// </remarks>
    public bool HasErrors => HasErrorFlag;
}

/// <summary>The one type name of a text parsed in the mode <c>TypeName</c>.</summary>
[SyntaxNode]
public sealed partial class TypeNameRootSyntax : RootSyntax
{
    /// <summary>The type.</summary>
    public partial TypeNameSyntax TypeName { get; }

    /// <summary>The end of the text.</summary>
    public partial SyntaxToken EndOfFileToken { get; }
}

/// <summary>gram.y: parse_toplevel (MODE_PLPGSQL_EXPR). An expression as PL/pgSQL hands it to the SQL parser.</summary>
[SyntaxNode]
public sealed partial class PlpgsqlExpressionRootSyntax : RootSyntax
{
    /// <summary>
    /// The expression; null if no token belongs to one. PostgreSQL accepts that where there is nothing but blanks and
    /// comments; any other text without an expression has an error.
    /// </summary>
    public partial PlpgsqlExpressionSyntax? Expression { get; }

    /// <summary>The end of the text.</summary>
    public partial SyntaxToken EndOfFileToken { get; }
}

/// <summary>gram.y: parse_toplevel (MODE_PLPGSQL_ASSIGN1 to 3). An assignment as PL/pgSQL hands it to the SQL parser.</summary>
[SyntaxNode]
public sealed partial class PlpgsqlAssignmentRootSyntax : RootSyntax
{
    /// <summary>The assignment.</summary>
    public partial PlpgsqlAssignmentSyntax Assignment { get; }

    /// <summary>The end of the text.</summary>
    public partial SyntaxToken EndOfFileToken { get; }
}

/// <summary>
/// gram.y: PLpgSQL_Expr. A SELECT without the word SELECT: mostly one expression, but it can have ALL or DISTINCT,
/// several targets, FROM, WHERE, GROUP BY, HAVING, WINDOW, ORDER BY, LIMIT, OFFSET, FETCH and the locking clauses. It
/// cannot have WITH, INTO, UNION, INTERSECT or EXCEPT.
/// </summary>
[SyntaxNode]
public sealed partial class PlpgsqlExpressionSyntax : SyntaxNode
{
    /// <summary>The <c>ALL</c>, if it is there.</summary>
    public partial SyntaxToken? AllKeyword { get; }

    /// <summary>The DISTINCT clause, if there is one.</summary>
    public partial DistinctClauseSyntax? Distinct { get; }

    /// <summary>The target list, which can be empty.</summary>
    public partial SeparatedSyntaxList<TargetElementSyntax> Targets { get; }

    /// <summary>The FROM clause, if there is one.</summary>
    public partial FromClauseSyntax? From { get; }

    /// <summary>The WHERE clause, if there is one.</summary>
    public partial WhereClauseSyntax? Where { get; }

    /// <summary>The GROUP BY clause, if there is one.</summary>
    public partial GroupByClauseSyntax? GroupBy { get; }

    /// <summary>The HAVING clause, if there is one.</summary>
    public partial HavingClauseSyntax? Having { get; }

    /// <summary>The WINDOW clause, if there is one.</summary>
    public partial WindowClauseSyntax? Window { get; }

    /// <summary>The ORDER BY clause, if there is one.</summary>
    public partial OrderByClauseSyntax? OrderBy { get; }

    /// <summary>LIMIT, OFFSET, FETCH and the locking clauses, in the order of the text.</summary>
    public partial SyntaxList<QueryTailClauseSyntax> TailClauses { get; }
}

/// <summary>gram.y: PLAssignStmt, plassign_target, plassign_equals. <c>target := expression</c>.</summary>
[SyntaxNode]
public sealed partial class PlpgsqlAssignmentSyntax : SyntaxNode
{
    /// <summary>The variable, or a parameter such as <c>$1</c>.</summary>
    [TokenKinds("IdentifierToken", "ParameterToken")]
    [NameSlot("ColId")]
    public partial SyntaxToken Target { get; }

    /// <summary>The steps into the variable: fields and subscripts. The mode says how many names belong to the variable.</summary>
    public partial SyntaxList<IndirectionSyntax> Indirection { get; }

    /// <summary>The <c>:=</c> or <c>=</c>.</summary>
    [TokenKinds("ColonEqualsToken", "EqualsToken")]
    public partial SyntaxToken AssignmentToken { get; }

    /// <summary>What is assigned; null if there is nothing, which PostgreSQL's raw parser accepts.</summary>
    public partial PlpgsqlExpressionSyntax? Expression { get; }
}
