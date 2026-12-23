namespace Pg.Syntax.Syntax;

// Names, and what can follow a name or an expression with a dot or a bracket.

/// <summary>gram.y: name, in a list of names.</summary>
[SyntaxNode]
public sealed partial class NameSyntax : SyntaxNode
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Identifier { get; }
}

/// <summary>Names in parentheses: <c>(a, b)</c>.</summary>
[SyntaxNode]
public sealed partial class ColumnNameListSyntax : SyntaxNode
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The names.</summary>
    public partial SeparatedSyntaxList<NameSyntax> Names { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: qualified_name, any_name. The name of an object, with or without a schema before it: <c>a</c>, <c>a.b</c>.</summary>
[SyntaxNode]
public sealed partial class QualifiedNameSyntax : SyntaxNode
{
    /// <summary>The first part of the name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Identifier { get; }

    /// <summary>The other parts. PostgreSQL accepts only names here; anything else is an error it reports.</summary>
    public partial SyntaxList<IndirectionSyntax> Indirection { get; }
}

/// <summary>
/// gram.y: func_name. The name of a function, with or without a schema before it: <c>f</c>, <c>a.f</c>. Which words can
/// be the first part without quotes depends on that: alone it is a type_function_name, before a dot a ColId.
/// </summary>
[SyntaxNode]
public sealed partial class FunctionNameSyntax : SyntaxNode
{
    /// <summary>The first part of the name.</summary>
    [NameSlot("TypeFunctionName")]
    public partial SyntaxToken Identifier { get; }

    /// <summary>The other parts. PostgreSQL accepts only names here; anything else is an error it reports.</summary>
    public partial SyntaxList<IndirectionSyntax> Indirection { get; }
}

/// <summary>gram.y: indirection_el. One step behind a name or a value: a field, all fields, or a subscript.</summary>
[SyntaxCategory]
public closed partial class IndirectionSyntax : SyntaxNode;

/// <summary><c>.name</c></summary>
[SyntaxNode]
public sealed partial class FieldSelectionSyntax : IndirectionSyntax
{
    /// <summary>The <c>.</c>.</summary>
    public partial SyntaxToken DotToken { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken Name { get; }
}

/// <summary><c>.*</c></summary>
[SyntaxNode]
public sealed partial class StarSelectionSyntax : IndirectionSyntax
{
    /// <summary>The <c>.</c>.</summary>
    public partial SyntaxToken DotToken { get; }

    /// <summary>The <c>*</c>.</summary>
    public partial SyntaxToken AsteriskToken { get; }
}

/// <summary><c>[index]</c></summary>
[SyntaxNode]
public sealed partial class SubscriptSyntax : IndirectionSyntax
{
    /// <summary>The <c>[</c>.</summary>
    public partial SyntaxToken OpenBracketToken { get; }

    /// <summary>The index.</summary>
    public partial ExpressionSyntax Index { get; }

    /// <summary>The <c>]</c>.</summary>
    public partial SyntaxToken CloseBracketToken { get; }
}

/// <summary>gram.y: indirection_el, opt_slice_bound. <c>[lower : upper]</c>, where either bound can be left out.</summary>
[SyntaxNode]
public sealed partial class SliceSyntax : IndirectionSyntax
{
    /// <summary>The <c>[</c>.</summary>
    public partial SyntaxToken OpenBracketToken { get; }

    /// <summary>The lower bound, if there is one.</summary>
    public partial ExpressionSyntax? LowerBound { get; }

    /// <summary>The <c>:</c>.</summary>
    public partial SyntaxToken ColonToken { get; }

    /// <summary>The upper bound, if there is one.</summary>
    public partial ExpressionSyntax? UpperBound { get; }

    /// <summary>The <c>]</c>.</summary>
    public partial SyntaxToken CloseBracketToken { get; }
}

/// <summary>gram.y: qual_Op, qual_all_Op, any_operator. <c>OPERATOR(schema.+)</c>.</summary>
[SyntaxNode]
public sealed partial class QualifiedOperatorSyntax : SyntaxNode
{
    /// <summary>The <c>OPERATOR</c>.</summary>
    public partial SyntaxToken OperatorKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The schemas, each with its dot.</summary>
    public partial SyntaxList<OperatorQualifierSyntax> Qualifiers { get; }

    /// <summary>The operator.</summary>
    [TokenKinds(
        "OperatorToken", "PlusToken", "MinusToken", "AsteriskToken", "SlashToken", "PercentToken", "CaretToken",
        "LessThanToken", "GreaterThanToken", "EqualsToken", "LessEqualsToken", "GreaterEqualsToken", "NotEqualsToken")]
    public partial SyntaxToken OperatorToken { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>A schema before an operator: <c>pg_catalog.</c></summary>
[SyntaxNode]
public sealed partial class OperatorQualifierSyntax : SyntaxNode
{
    /// <summary>The name of the schema.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Identifier { get; }

    /// <summary>The <c>.</c>.</summary>
    public partial SyntaxToken DotToken { get; }
}

/// <summary>gram.y: opt_collate_clause, opt_collate. <c>COLLATE name</c>.</summary>
[SyntaxNode]
public sealed partial class CollateClauseSyntax : SyntaxNode
{
    /// <summary>The <c>COLLATE</c>.</summary>
    public partial SyntaxToken CollateKeyword { get; }

    /// <summary>The collation.</summary>
    public partial QualifiedNameSyntax Collation { get; }
}
