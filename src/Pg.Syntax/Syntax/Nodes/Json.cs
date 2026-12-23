namespace Pg.Syntax.Syntax;

// The SQL/JSON functions (docs/grammar-spec/chunk-14.md).

/// <summary>gram.y: json_value_expr. What a JSON function reads: <c>expression [FORMAT JSON]</c>.</summary>
[SyntaxNode]
public sealed partial class JsonInputSyntax : SyntaxNode
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The FORMAT clause, if there is one.</summary>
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

    /// <summary>The FORMAT clause, if there is one.</summary>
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
    public partial JsonInputSyntax Value { get; }
}

/// <summary>gram.y: func_expr_common_subexpr (JSON_OBJECT), json_name_and_value_list.</summary>
[SyntaxNode]
public sealed partial class JsonObjectExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON_OBJECT</c>.</summary>
    public partial SyntaxToken JsonObjectKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The members.</summary>
    public partial SeparatedSyntaxList<JsonKeyValueSyntax> Members { get; }

    /// <summary>NULL ON NULL or ABSENT ON NULL, if it is there.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The UNIQUE KEYS clause, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: func_expr_common_subexpr (JSON_ARRAY), json_value_expr_list.</summary>
[SyntaxNode]
public sealed partial class JsonArrayExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON_ARRAY</c>.</summary>
    public partial SyntaxToken JsonArrayKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The elements.</summary>
    public partial SeparatedSyntaxList<JsonInputSyntax> Elements { get; }

    /// <summary>NULL ON NULL or ABSENT ON NULL, if it is there.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>JSON_ARRAY(query [FORMAT JSON] [RETURNING type])</c></summary>
[SyntaxNode]
public sealed partial class JsonArrayQueryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON_ARRAY</c>.</summary>
    public partial SyntaxToken JsonArrayKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The query.</summary>
    public partial QuerySyntax Query { get; }

    /// <summary>The FORMAT clause, if there is one.</summary>
    public partial JsonFormatClauseSyntax? Format { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: json_aggregate_func (JSON_OBJECTAGG).</summary>
[SyntaxNode]
public sealed partial class JsonObjectAggregateExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON_OBJECTAGG</c>.</summary>
    public partial SyntaxToken JsonObjectaggKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The member.</summary>
    public partial JsonKeyValueSyntax Member { get; }

    /// <summary>NULL ON NULL or ABSENT ON NULL, if it is there.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The UNIQUE KEYS clause, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The FILTER clause, if there is one.</summary>
    public partial FilterClauseSyntax? Filter { get; }

    /// <summary>The OVER clause, if there is one.</summary>
    public partial OverClauseSyntax? Over { get; }
}

/// <summary>gram.y: json_aggregate_func (JSON_ARRAYAGG), json_array_aggregate_order_by_clause_opt.</summary>
[SyntaxNode]
public sealed partial class JsonArrayAggregateExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON_ARRAYAGG</c>.</summary>
    public partial SyntaxToken JsonArrayaggKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The element.</summary>
    public partial JsonInputSyntax Element { get; }

    /// <summary>The ORDER BY clause, if there is one.</summary>
    public partial OrderByClauseSyntax? OrderBy { get; }

    /// <summary>NULL ON NULL or ABSENT ON NULL, if it is there.</summary>
    public partial JsonNullClauseSyntax? NullClause { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The FILTER clause, if there is one.</summary>
    public partial FilterClauseSyntax? Filter { get; }

    /// <summary>The OVER clause, if there is one.</summary>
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
    public partial JsonInputSyntax Value { get; }

    /// <summary>The UNIQUE KEYS clause, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>JSON_SCALAR(value)</c></summary>
[SyntaxNode]
public sealed partial class JsonScalarExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>JSON_SCALAR</c>.</summary>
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
    /// <summary>The <c>JSON_SERIALIZE</c>.</summary>
    public partial SyntaxToken JsonSerializeKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The value.</summary>
    public partial JsonInputSyntax Value { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>
/// A function that looks for a path in a document: <c>JSON_QUERY</c>, <c>JSON_EXISTS</c> or <c>JSON_VALUE</c>. Each has
/// only some of the clauses.
/// </summary>
[SyntaxNode]
public sealed partial class JsonPathFunctionExpressionSyntax : ExpressionSyntax
{
    /// <summary><c>JSON_QUERY</c>, <c>JSON_EXISTS</c> or <c>JSON_VALUE</c>.</summary>
    [TokenKinds("JsonQueryKeyword", "JsonExistsKeyword", "JsonValueKeyword")]
    public partial SyntaxToken FunctionNameKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The document.</summary>
    public partial JsonInputSyntax Document { get; }

    /// <summary>The <c>,</c>.</summary>
    public partial SyntaxToken CommaToken { get; }

    /// <summary>The path.</summary>
    public partial ExpressionSyntax Path { get; }

    /// <summary>The PASSING clause, if there is one.</summary>
    public partial JsonPassingClauseSyntax? Passing { get; }

    /// <summary>The RETURNING clause, if there is one.</summary>
    public partial JsonReturningClauseSyntax? Returning { get; }

    /// <summary>The WRAPPER clause, if there is one.</summary>
    public partial JsonWrapperClauseSyntax? Wrapper { get; }

    /// <summary>The QUOTES clause, if there is one.</summary>
    public partial JsonQuotesClauseSyntax? Quotes { get; }

    /// <summary>The ON EMPTY clause, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnEmpty { get; }

    /// <summary>The ON ERROR clause, if there is one.</summary>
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
    public partial JsonInputSyntax Value { get; }

    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken Name { get; }
}

/// <summary>
/// gram.y: json_wrapper_behavior. <c>WITH [CONDITIONAL | UNCONDITIONAL] [ARRAY] WRAPPER</c> or <c>WITHOUT [ARRAY]
/// WRAPPER</c>.
/// </summary>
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
    /// <summary><c>ERROR</c>, <c>NULL</c>, <c>TRUE</c>, <c>FALSE</c>, <c>UNKNOWN</c>, <c>EMPTY</c> or <c>DEFAULT</c>.</summary>
    [TokenKinds("ErrorKeyword", "NullKeyword", "TrueKeyword", "FalseKeyword", "UnknownKeyword", "EmptyKeyword", "DefaultKeyword")]
    public partial SyntaxToken BehaviorKeyword { get; }

    /// <summary><c>ARRAY</c> or <c>OBJECT</c>, if it is there.</summary>
    [TokenKinds("ArrayKeyword", "ObjectKeyword")]
    public partial SyntaxToken? EmptyKindKeyword { get; }

    /// <summary>The expression behind DEFAULT, if there is one.</summary>
    public partial ExpressionSyntax? Default { get; }

    /// <summary>The <c>ON</c>.</summary>
    public partial SyntaxToken OnKeyword { get; }

    /// <summary><c>EMPTY</c> or <c>ERROR</c>.</summary>
    [TokenKinds("EmptyKeyword", "ErrorKeyword")]
    public partial SyntaxToken EmptyOrErrorKeyword { get; }
}
