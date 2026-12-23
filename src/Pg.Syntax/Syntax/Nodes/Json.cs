namespace Pg.Syntax.Syntax;

// The SQL/JSON functions (docs/grammar-spec/chunk-14.md).

/// <summary>gram.y: json_value_expr. <c>expression [FORMAT JSON]</c>.</summary>
[SyntaxNode]
public sealed partial class JsonValueExpressionSyntax : SyntaxNode
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The format, if there is one.</summary>
    public partial JsonFormatClauseSyntax? Format { get; }
}

/// <summary>gram.y: json_format_clause. <c>FORMAT JSON [ENCODING name]</c>.</summary>
[SyntaxNode]
public sealed partial class JsonFormatClauseSyntax : SyntaxNode
{
    /// <summary>The <c>FORMAT</c>.</summary>
    public partial SyntaxToken FormatKeyword { get; }

    /// <summary>The <c>JSON</c>.</summary>
    public partial SyntaxToken JsonKeyword { get; }

    /// <summary>The <c>ENCODING</c>, if it is there.</summary>
    public partial SyntaxToken? EncodingKeyword { get; }

    /// <summary>The encoding, if there is one.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken? Encoding { get; }
}

/// <summary>gram.y: json_returning_clause_opt. <c>RETURNING type [FORMAT JSON]</c>.</summary>
[SyntaxNode]
public sealed partial class JsonReturningClauseSyntax : SyntaxNode
{
    /// <summary>The <c>RETURNING</c>.</summary>
    public partial SyntaxToken ReturningKeyword { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The format, if there is one.</summary>
    public partial JsonFormatClauseSyntax? Format { get; }
}

/// <summary>
/// gram.y: json_object_constructor_null_clause_opt, json_array_constructor_null_clause_opt. <c>NULL ON NULL</c> or
/// <c>ABSENT ON NULL</c>.
/// </summary>
[SyntaxNode]
public sealed partial class JsonNullClauseSyntax : SyntaxNode
{
    /// <summary><c>NULL</c> or <c>ABSENT</c>.</summary>
    [TokenKinds("NullKeyword", "AbsentKeyword")]
    public partial SyntaxToken BehaviorKeyword { get; }

    /// <summary>The <c>ON</c>.</summary>
    public partial SyntaxToken OnKeyword { get; }

    /// <summary>The <c>NULL</c>.</summary>
    public partial SyntaxToken NullKeyword { get; }
}

/// <summary>gram.y: json_key_uniqueness_constraint_opt. <c>WITH | WITHOUT UNIQUE [KEYS]</c>.</summary>
[SyntaxNode]
public sealed partial class JsonKeyUniquenessClauseSyntax : SyntaxNode
{
    /// <summary><c>WITH</c> or <c>WITHOUT</c>.</summary>
    [TokenKinds("WithKeyword", "WithoutKeyword")]
    public partial SyntaxToken WithOrWithoutKeyword { get; }

    /// <summary>The <c>UNIQUE</c>.</summary>
    public partial SyntaxToken UniqueKeyword { get; }

    /// <summary>The <c>KEYS</c>, if it is there.</summary>
    public partial SyntaxToken? KeysKeyword { get; }
}

/// <summary>gram.y: json_name_and_value. <c>key VALUE value</c> or <c>key : value</c>.</summary>
[SyntaxNode]
public sealed partial class JsonKeyValueSyntax : SyntaxNode
{
    /// <summary>The key.</summary>
    public partial ExpressionSyntax Key { get; }

    /// <summary><c>VALUE</c> or <c>:</c>.</summary>
    [TokenKinds("ValueKeyword", "ColonToken")]
    public partial SyntaxToken SeparatorToken { get; }

    /// <summary>The value.</summary>
    public partial JsonValueExpressionSyntax Value { get; }
}

/// <summary>gram.y: func_expr_common_subexpr (JSON_OBJECT), json_name_and_value_list.</summary>
[SyntaxNode]
public sealed partial class JsonObjectExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONOBJECT</c>.</summary>
    public partial SyntaxToken JsonObjectKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The members.</summary>
    public partial SeparatedSyntaxList<JsonKeyValueSyntax> Members { get; }

    /// <summary>The null clause, if there is one.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The key uniqueness, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: func_expr_common_subexpr (JSON_ARRAY), json_value_expr_list.</summary>
[SyntaxNode]
public sealed partial class JsonArrayExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONARRAY</c>.</summary>
    public partial SyntaxToken JsonArrayKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The elements.</summary>
    public partial SeparatedSyntaxList<JsonValueExpressionSyntax> Elements { get; }

    /// <summary>The null clause, if there is one.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>JSON_ARRAY(query [FORMAT JSON] [RETURNING type])</c></summary>
[SyntaxNode]
public sealed partial class JsonArrayQueryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONARRAY</c>.</summary>
    public partial SyntaxToken JsonArrayKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The query.</summary>
    public partial QuerySyntax Query { get; }

    /// <summary>The format, if there is one.</summary>
    public partial JsonFormatClauseSyntax? Format { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: json_aggregate_func (JSON_OBJECTAGG).</summary>
[SyntaxNode]
public sealed partial class JsonObjectAggregateExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONOBJECTAGG</c>.</summary>
    public partial SyntaxToken JsonObjectaggKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The member.</summary>
    public partial JsonKeyValueSyntax Member { get; }

    /// <summary>The null clause, if there is one.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The key uniqueness, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The filter, if there is one.</summary>
    public partial FilterClauseSyntax? Filter { get; }

    /// <summary>The over, if there is one.</summary>
    public partial OverClauseSyntax? Over { get; }
}

/// <summary>gram.y: json_aggregate_func (JSON_ARRAYAGG), json_array_aggregate_order_by_clause_opt.</summary>
[SyntaxNode]
public sealed partial class JsonArrayAggregateExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONARRAYAGG</c>.</summary>
    public partial SyntaxToken JsonArrayaggKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The element.</summary>
    public partial JsonValueExpressionSyntax Element { get; }

    /// <summary>The order by, if there is one.</summary>
    public partial OrderByClauseSyntax? OrderBy { get; }

    /// <summary>The null clause, if there is one.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The filter, if there is one.</summary>
    public partial FilterClauseSyntax? Filter { get; }

    /// <summary>The over, if there is one.</summary>
    public partial OverClauseSyntax? Over { get; }
}

/// <summary><c>JSON(text [WITH UNIQUE KEYS])</c></summary>
[SyntaxNode]
public sealed partial class JsonParseExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON</c>.</summary>
    public partial SyntaxToken JsonKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The value.</summary>
    public partial JsonValueExpressionSyntax Value { get; }

    /// <summary>The key uniqueness, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>JSON_SCALAR(value)</c></summary>
[SyntaxNode]
public sealed partial class JsonScalarExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONSCALAR</c>.</summary>
    public partial SyntaxToken JsonScalarKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The value.</summary>
    public partial ExpressionSyntax Value { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>JSON_SERIALIZE(value [RETURNING type])</c></summary>
[SyntaxNode]
public sealed partial class JsonSerializeExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSONSERIALIZE</c>.</summary>
    public partial SyntaxToken JsonSerializeKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The value.</summary>
    public partial JsonValueExpressionSyntax Value { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>JSON_QUERY</c>, <c>JSON_EXISTS</c> or <c>JSON_VALUE</c>. Each has only some of the clauses.</summary>
[SyntaxNode]
public sealed partial class JsonQueryExpressionSyntax : ExpressionSyntax
{
    /// <summary><c>JSONQUERY</c>, <c>JSONEXISTS</c> or <c>JSONVALUE</c>.</summary>
    [TokenKinds("JsonQueryKeyword", "JsonExistsKeyword", "JsonValueKeyword")]
    public partial SyntaxToken FunctionKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The document.</summary>
    public partial JsonValueExpressionSyntax Document { get; }

    /// <summary>The <c>,</c>.</summary>
    public partial SyntaxToken CommaToken { get; }

    /// <summary>The path.</summary>
    public partial ExpressionSyntax Path { get; }

    /// <summary>The passing, if there is one.</summary>
    public partial JsonPassingClauseSyntax? Passing { get; }

    /// <summary>The returning, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The wrapper, if there is one.</summary>
    public partial JsonWrapperClauseSyntax? Wrapper { get; }

    /// <summary>The quotes, if there is one.</summary>
    public partial JsonQuotesClauseSyntax? Quotes { get; }

    /// <summary>The on empty, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnEmpty { get; }

    /// <summary>The on error, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnError { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: json_passing_clause_opt, json_arguments. <c>PASSING value AS name, ...</c>.</summary>
[SyntaxNode]
public sealed partial class JsonPassingClauseSyntax : SyntaxNode
{
    /// <summary>The <c>PASSING</c>.</summary>
    public partial SyntaxToken PassingKeyword { get; }

    /// <summary>The arguments.</summary>
    public partial SeparatedSyntaxList<JsonArgumentSyntax> Arguments { get; }
}

/// <summary>gram.y: json_argument. <c>value AS name</c>.</summary>
[SyntaxNode]
public sealed partial class JsonArgumentSyntax : SyntaxNode
{
    /// <summary>The value.</summary>
    public partial JsonValueExpressionSyntax Value { get; }

    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken Name { get; }
}

/// <summary>gram.y: json_wrapper_behavior. <c>WITH | WITHOUT [CONDITIONAL | UNCONDITIONAL] [ARRAY] WRAPPER</c>.</summary>
[SyntaxNode]
public sealed partial class JsonWrapperClauseSyntax : SyntaxNode
{
    /// <summary><c>WITH</c> or <c>WITHOUT</c>.</summary>
    [TokenKinds("WithKeyword", "WithoutKeyword")]
    public partial SyntaxToken WithOrWithoutKeyword { get; }

    /// <summary><c>CONDITIONAL</c> or <c>UNCONDITIONAL</c>, if it is there.</summary>
    [TokenKinds("ConditionalKeyword", "UnconditionalKeyword")]
    public partial SyntaxToken? ConditionKeyword { get; }

    /// <summary>The <c>ARRAY</c>, if it is there.</summary>
    public partial SyntaxToken? ArrayKeyword { get; }

    /// <summary>The <c>WRAPPER</c>.</summary>
    public partial SyntaxToken WrapperKeyword { get; }
}

/// <summary>gram.y: json_quotes_clause_opt. <c>KEEP | OMIT QUOTES [ON SCALAR STRING]</c>.</summary>
[SyntaxNode]
public sealed partial class JsonQuotesClauseSyntax : SyntaxNode
{
    /// <summary><c>KEEP</c> or <c>OMIT</c>.</summary>
    [TokenKinds("KeepKeyword", "OmitKeyword")]
    public partial SyntaxToken BehaviorKeyword { get; }

    /// <summary>The <c>QUOTES</c>.</summary>
    public partial SyntaxToken QuotesKeyword { get; }

    /// <summary>The <c>ON</c>, if it is there.</summary>
    public partial SyntaxToken? OnKeyword { get; }

    /// <summary>The <c>SCALAR</c>, if it is there.</summary>
    public partial SyntaxToken? ScalarKeyword { get; }

    /// <summary>The <c>STRING</c>, if it is there.</summary>
    public partial SyntaxToken? StringKeyword { get; }
}

/// <summary>
/// gram.y: json_behavior, json_behavior_type, json_behavior_clause_opt, json_on_error_clause_opt. <c>NULL | ERROR |
/// EMPTY ARRAY | DEFAULT expression ... ON EMPTY | ON ERROR</c>.
/// </summary>
[SyntaxNode]
public sealed partial class JsonBehaviorClauseSyntax : SyntaxNode
{
    /// <summary>The behavior keyword.</summary>
    [TokenKinds("ErrorKeyword", "NullKeyword", "TrueKeyword", "FalseKeyword", "UnknownKeyword", "EmptyKeyword", "DefaultKeyword")]
    public partial SyntaxToken BehaviorKeyword { get; }

    /// <summary><c>ARRAY</c> or <c>OBJECT</c>, if it is there.</summary>
    [TokenKinds("ArrayKeyword", "ObjectKeyword")]
    public partial SyntaxToken? EmptyKindKeyword { get; }

    /// <summary>The default, if there is one.</summary>
    public partial ExpressionSyntax? Default { get; }

    /// <summary>The <c>ON</c>.</summary>
    public partial SyntaxToken OnKeyword { get; }

    /// <summary><c>EMPTY</c> or <c>ERROR</c>.</summary>
    [TokenKinds("EmptyKeyword", "ErrorKeyword")]
    public partial SyntaxToken EventKeyword { get; }
}
