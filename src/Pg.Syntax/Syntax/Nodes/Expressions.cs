namespace Pg.Syntax.Syntax;

// Expressions (docs/grammar-spec/chunk-13.md, chunk-14.md). gram.y: a_expr, b_expr, c_expr.

/// <summary>An expression.</summary>
[SyntaxCategory]
public closed partial class ExpressionSyntax : SyntaxNode;

/// <summary>gram.y: AexprConst, Iconst, Sconst. A number, a string, a bit string, TRUE, FALSE or NULL.</summary>
[SyntaxNode]
public sealed partial class LiteralExpressionSyntax : ExpressionSyntax
{
    /// <summary>The literal.</summary>
    [TokenKinds(
        "IntegerLiteralToken", "NumericLiteralToken", "StringLiteralToken", "BitStringLiteralToken",
        "HexStringLiteralToken", "TrueKeyword", "FalseKeyword", "NullKeyword")]
    public partial SyntaxToken Literal { get; }
}

/// <summary>gram.y: AexprConst. A string with its type before it: <c>date '2026-01-01'</c>, <c>INTERVAL '1' DAY</c>.</summary>
[SyntaxNode]
public sealed partial class TypedLiteralExpressionSyntax : ExpressionSyntax
{
    /// <summary>The type.</summary>
    public partial SimpleTypeNameSyntax Type { get; }

    /// <summary>The string.</summary>
    public partial SyntaxToken StringLiteralToken { get; }

    /// <summary>For an interval: the fields behind the string.</summary>
    public partial IntervalQualifierSyntax? IntervalQualifier { get; }
}

/// <summary>A parameter: <c>$1</c>.</summary>
[SyntaxNode]
public sealed partial class ParameterExpressionSyntax : ExpressionSyntax
{
    /// <summary>The parameter.</summary>
    public partial SyntaxToken ParameterToken { get; }
}

/// <summary>gram.y: columnref. A column, or a table or value with a step into it: <c>a</c>, <c>t.a</c>, <c>t.*</c>, <c>a[1]</c>.</summary>
[SyntaxNode]
public sealed partial class ColumnReferenceSyntax : ExpressionSyntax
{
    /// <summary>The name, or its first part.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Identifier { get; }

    /// <summary>The steps behind the name: fields, a star, subscripts.</summary>
    public partial SyntaxList<IndirectionSyntax> Indirection { get; }
}

/// <summary>gram.y: c_expr with opt_indirection. A step into the value of another expression: <c>(row).field</c>, <c>$1[2]</c>.</summary>
[SyntaxNode]
public sealed partial class IndirectionExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The steps into the value: fields, a star, subscripts.</summary>
    public partial SyntaxList<IndirectionSyntax> Indirection { get; }
}

/// <summary><c>(expression)</c></summary>
[SyntaxNode]
public sealed partial class ParenthesizedExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>An operator between two expressions, also AND and OR. The operator is either one token or <c>OPERATOR(...)</c>.</summary>
[SyntaxNode]
public sealed partial class BinaryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The left operand.</summary>
    public partial ExpressionSyntax Left { get; }

    /// <summary>The operator; null if it is written with OPERATOR.</summary>
    [TokenKinds(
        "OperatorToken", "PlusToken", "MinusToken", "AsteriskToken", "SlashToken", "PercentToken", "CaretToken",
        "LessThanToken", "GreaterThanToken", "EqualsToken", "LessEqualsToken", "GreaterEqualsToken", "NotEqualsToken",
        "AndKeyword", "OrKeyword")]
    public partial SyntaxToken? OperatorToken { get; }

    /// <summary>The operator if it is written with OPERATOR.</summary>
    public partial QualifiedOperatorSyntax? QualifiedOperator { get; }

    /// <summary>The right operand.</summary>
    public partial ExpressionSyntax Right { get; }
}

/// <summary>An operator before an expression, also NOT.</summary>
[SyntaxNode]
public sealed partial class PrefixUnaryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The operator; null if it is written with OPERATOR.</summary>
    [TokenKinds("PlusToken", "MinusToken", "OperatorToken", "NotKeyword")]
    public partial SyntaxToken? OperatorToken { get; }

    /// <summary>The operator if it is written with OPERATOR.</summary>
    public partial QualifiedOperatorSyntax? QualifiedOperator { get; }

    /// <summary>The operand.</summary>
    public partial ExpressionSyntax Operand { get; }
}

/// <summary><c>expression :: type</c></summary>
[SyntaxNode]
public sealed partial class TypeCastExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>::</c>.</summary>
    public partial SyntaxToken ColonColonToken { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }
}

/// <summary><c>expression COLLATE name</c></summary>
[SyntaxNode]
public sealed partial class CollateExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>COLLATE</c>.</summary>
    public partial SyntaxToken CollateKeyword { get; }

    /// <summary>The collation.</summary>
    public partial QualifiedNameSyntax Collation { get; }
}

/// <summary><c>expression AT TIME ZONE zone</c></summary>
[SyntaxNode]
public sealed partial class AtTimeZoneExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>AT</c>.</summary>
    public partial SyntaxToken AtKeyword { get; }

    /// <summary>The <c>TIME</c>.</summary>
    public partial SyntaxToken TimeKeyword { get; }

    /// <summary>The <c>ZONE</c>.</summary>
    public partial SyntaxToken ZoneKeyword { get; }

    /// <summary>The time zone.</summary>
    public partial ExpressionSyntax TimeZone { get; }
}

/// <summary><c>expression AT LOCAL</c></summary>
[SyntaxNode]
public sealed partial class AtLocalExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>AT</c>.</summary>
    public partial SyntaxToken AtKeyword { get; }

    /// <summary>The <c>LOCAL</c>.</summary>
    public partial SyntaxToken LocalKeyword { get; }
}

/// <summary><c>expression [NOT] LIKE | ILIKE | SIMILAR TO pattern [ESCAPE escape]</c></summary>
[SyntaxNode]
public sealed partial class LikeExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary><c>LIKE</c>, <c>ILIKE</c> or <c>SIMILAR</c>.</summary>
    [TokenKinds("LikeKeyword", "IlikeKeyword", "SimilarKeyword")]
    public partial SyntaxToken PatternOperatorKeyword { get; }

    /// <summary>The <c>TO</c>, if it is there.</summary>
    public partial SyntaxToken? ToKeyword { get; }

    /// <summary>The pattern.</summary>
    public partial ExpressionSyntax Pattern { get; }

    /// <summary>The <c>ESCAPE</c>, if it is there.</summary>
    public partial SyntaxToken? EscapeKeyword { get; }

    /// <summary>The escape character, if there is one.</summary>
    public partial ExpressionSyntax? Escape { get; }
}

/// <summary>gram.y: a_expr (BETWEEN), opt_asymmetric. <c>expression [NOT] BETWEEN [SYMMETRIC] lower AND upper</c>.</summary>
[SyntaxNode]
public sealed partial class BetweenExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>BETWEEN</c>.</summary>
    public partial SyntaxToken BetweenKeyword { get; }

    /// <summary><c>SYMMETRIC</c> or <c>ASYMMETRIC</c>, if it is there.</summary>
    [TokenKinds("SymmetricKeyword", "AsymmetricKeyword")]
    public partial SyntaxToken? SymmetryKeyword { get; }

    /// <summary>The lower bound.</summary>
    public partial ExpressionSyntax LowerBound { get; }

    /// <summary>The <c>AND</c>.</summary>
    public partial SyntaxToken AndKeyword { get; }

    /// <summary>The upper bound.</summary>
    public partial ExpressionSyntax UpperBound { get; }
}

/// <summary><c>expression [NOT] IN (value, ...)</c></summary>
[SyntaxNode]
public sealed partial class InListExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>IN</c>.</summary>
    public partial SyntaxToken InKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The values.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Values { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>expression [NOT] IN (query)</c></summary>
[SyntaxNode]
public sealed partial class InSubqueryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>IN</c>.</summary>
    public partial SyntaxToken InKeyword { get; }

    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }
}

/// <summary>
/// gram.y: a_expr subquery_Op sub_type '(' a_expr ')'. <c>expression operator ANY | SOME | ALL (array)</c>. The
/// operator can be [NOT] LIKE or ILIKE.
/// </summary>
[SyntaxNode]
public sealed partial class QuantifiedComparisonExpressionSyntax : ExpressionSyntax
{
    /// <summary>The left operand.</summary>
    public partial ExpressionSyntax Left { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The operator; null if it is written with OPERATOR.</summary>
    [TokenKinds(
        "OperatorToken", "PlusToken", "MinusToken", "AsteriskToken", "SlashToken", "PercentToken", "CaretToken",
        "LessThanToken", "GreaterThanToken", "EqualsToken", "LessEqualsToken", "GreaterEqualsToken", "NotEqualsToken",
        "LikeKeyword", "IlikeKeyword")]
    public partial SyntaxToken? OperatorToken { get; }

    /// <summary>The operator if it is written with OPERATOR.</summary>
    public partial QualifiedOperatorSyntax? QualifiedOperator { get; }

    /// <summary><c>ANY</c>, <c>SOME</c> or <c>ALL</c>.</summary>
    [TokenKinds("AnyKeyword", "SomeKeyword", "AllKeyword")]
    public partial SyntaxToken QuantifierKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The array. Parentheses around it that the grammar does not need are part of it.</summary>
    public partial ExpressionSyntax Array { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>
/// gram.y: a_expr subquery_Op sub_type select_with_parens. <c>expression operator ANY | SOME | ALL (query)</c>. The
/// operator can be [NOT] LIKE or ILIKE.
/// </summary>
[SyntaxNode]
public sealed partial class QuantifiedSubqueryComparisonExpressionSyntax : ExpressionSyntax
{
    /// <summary>The left operand.</summary>
    public partial ExpressionSyntax Left { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The operator; null if it is written with OPERATOR.</summary>
    [TokenKinds(
        "OperatorToken", "PlusToken", "MinusToken", "AsteriskToken", "SlashToken", "PercentToken", "CaretToken",
        "LessThanToken", "GreaterThanToken", "EqualsToken", "LessEqualsToken", "GreaterEqualsToken", "NotEqualsToken",
        "LikeKeyword", "IlikeKeyword")]
    public partial SyntaxToken? OperatorToken { get; }

    /// <summary>The operator if it is written with OPERATOR.</summary>
    public partial QualifiedOperatorSyntax? QualifiedOperator { get; }

    /// <summary><c>ANY</c>, <c>SOME</c> or <c>ALL</c>.</summary>
    [TokenKinds("AnyKeyword", "SomeKeyword", "AllKeyword")]
    public partial SyntaxToken QuantifierKeyword { get; }

    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }
}

/// <summary><c>expression IS [NOT] NULL | TRUE | FALSE | UNKNOWN | DOCUMENT</c></summary>
[SyntaxNode]
public sealed partial class IsExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>IS</c>.</summary>
    public partial SyntaxToken IsKeyword { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary><c>NULL</c>, <c>TRUE</c>, <c>FALSE</c>, <c>UNKNOWN</c> or <c>DOCUMENT</c>.</summary>
    [TokenKinds("NullKeyword", "TrueKeyword", "FalseKeyword", "UnknownKeyword", "DocumentKeyword")]
    public partial SyntaxToken TestKeyword { get; }
}

/// <summary><c>expression IS [NOT] [NFC] NORMALIZED</c></summary>
[SyntaxNode]
public sealed partial class IsNormalizedExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>IS</c>.</summary>
    public partial SyntaxToken IsKeyword { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary><c>NFC</c>, <c>NFD</c>, <c>NFKC</c> or <c>NFKD</c>, if it is there.</summary>
    [TokenKinds("NfcKeyword", "NfdKeyword", "NfkcKeyword", "NfkdKeyword")]
    public partial SyntaxToken? FormKeyword { get; }

    /// <summary>The <c>NORMALIZED</c>.</summary>
    public partial SyntaxToken NormalizedKeyword { get; }
}

/// <summary><c>expression IS [NOT] DISTINCT FROM expression</c></summary>
[SyntaxNode]
public sealed partial class IsDistinctFromExpressionSyntax : ExpressionSyntax
{
    /// <summary>The left operand.</summary>
    public partial ExpressionSyntax Left { get; }

    /// <summary>The <c>IS</c>.</summary>
    public partial SyntaxToken IsKeyword { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>DISTINCT</c>.</summary>
    public partial SyntaxToken DistinctKeyword { get; }

    /// <summary>The <c>FROM</c>.</summary>
    public partial SyntaxToken FromKeyword { get; }

    /// <summary>The right operand.</summary>
    public partial ExpressionSyntax Right { get; }
}

/// <summary>gram.y: a_expr (IS JSON), json_predicate_type_constraint. <c>expression IS [NOT] JSON [OBJECT] [WITH UNIQUE KEYS]</c>.</summary>
[SyntaxNode]
public sealed partial class IsJsonExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>IS</c>.</summary>
    public partial SyntaxToken IsKeyword { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>JSON</c>.</summary>
    public partial SyntaxToken JsonKeyword { get; }

    /// <summary><c>VALUE</c>, <c>ARRAY</c>, <c>OBJECT</c> or <c>SCALAR</c>, if it is there.</summary>
    [TokenKinds("ValueKeyword", "ArrayKeyword", "ObjectKeyword", "ScalarKeyword")]
    public partial SyntaxToken? ItemTypeKeyword { get; }

    /// <summary>The UNIQUE KEYS clause, if there is one.</summary>
    public partial JsonKeyUniquenessClauseSyntax? KeyUniqueness { get; }
}

/// <summary><c>expression ISNULL</c> or <c>expression NOTNULL</c>, PostgreSQL's short forms of IS NULL and IS NOT NULL.</summary>
[SyntaxNode]
public sealed partial class NullTestExpressionSyntax : ExpressionSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary><c>ISNULL</c> or <c>NOTNULL</c>.</summary>
    [TokenKinds("IsnullKeyword", "NotnullKeyword")]
    public partial SyntaxToken TestKeyword { get; }
}

/// <summary><c>(start, end) OVERLAPS (start, end)</c></summary>
[SyntaxNode]
public sealed partial class OverlapsExpressionSyntax : ExpressionSyntax
{
    /// <summary>The left row.</summary>
    public partial RowExpressionSyntax Left { get; }

    /// <summary>The <c>OVERLAPS</c>.</summary>
    public partial SyntaxToken OverlapsKeyword { get; }

    /// <summary>The right row.</summary>
    public partial RowExpressionSyntax Right { get; }
}

/// <summary><c>UNIQUE (query)</c>, which PostgreSQL parses and refuses.</summary>
[SyntaxNode]
public sealed partial class UniquePredicateExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>UNIQUE</c>.</summary>
    public partial SyntaxToken UniqueKeyword { get; }

    /// <summary>NULLS DISTINCT or NULLS NOT DISTINCT, if it is there.</summary>
    public partial NullsDistinctClauseSyntax? NullsDistinct { get; }

    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }
}

/// <summary>gram.y: opt_unique_null_treatment. <c>NULLS [NOT] DISTINCT</c>.</summary>
[SyntaxNode]
public sealed partial class NullsDistinctClauseSyntax : SyntaxNode
{
    /// <summary>The <c>NULLS</c>.</summary>
    public partial SyntaxToken NullsKeyword { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>DISTINCT</c>.</summary>
    public partial SyntaxToken DistinctKeyword { get; }
}

/// <summary><c>DEFAULT</c>. The grammar takes it in every expression; PostgreSQL refuses it later where it makes no sense.</summary>
[SyntaxNode]
public sealed partial class DefaultExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>DEFAULT</c>.</summary>
    public partial SyntaxToken DefaultKeyword { get; }
}

/// <summary>gram.y: c_expr: select_with_parens. A query as a value: at most one row with one column.</summary>
[SyntaxNode]
public sealed partial class ScalarSubqueryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }
}

/// <summary><c>EXISTS (query)</c></summary>
[SyntaxNode]
public sealed partial class ExistsExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>EXISTS</c>.</summary>
    public partial SyntaxToken ExistsKeyword { get; }

    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }
}

/// <summary><c>ARRAY(query)</c></summary>
[SyntaxNode]
public sealed partial class ArraySubqueryExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>ARRAY</c>.</summary>
    public partial SyntaxToken ArrayKeyword { get; }

    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }
}

/// <summary>gram.y: array_expr, array_expr_list. <c>ARRAY[...]</c>. An array inside another one can leave out the keyword.</summary>
[SyntaxNode]
public sealed partial class ArrayExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>ARRAY</c>, if it is there.</summary>
    public partial SyntaxToken? ArrayKeyword { get; }

    /// <summary>The <c>[</c>.</summary>
    public partial SyntaxToken OpenBracketToken { get; }

    /// <summary>The elements.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Elements { get; }

    /// <summary>The <c>]</c>.</summary>
    public partial SyntaxToken CloseBracketToken { get; }
}

/// <summary>gram.y: explicit_row, implicit_row, row. <c>ROW(a, b)</c>, or <c>(a, b)</c> with two values or more.</summary>
[SyntaxNode]
public sealed partial class RowExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>ROW</c>, if it is there.</summary>
    public partial SyntaxToken? RowKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The values.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Values { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>GROUPING(a, b)</c></summary>
[SyntaxNode]
public sealed partial class GroupingExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>GROUPING</c>.</summary>
    public partial SyntaxToken GroupingKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The arguments.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Arguments { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: case_expr, case_arg. <c>CASE [value] WHEN ... THEN ... [ELSE ...] END</c>.</summary>
[SyntaxNode]
public sealed partial class CaseExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>CASE</c>.</summary>
    public partial SyntaxToken CaseKeyword { get; }

    /// <summary>The value, if there is one.</summary>
    public partial ExpressionSyntax? Value { get; }

    /// <summary>The WHEN clauses.</summary>
    public partial SyntaxList<CaseWhenClauseSyntax> WhenClauses { get; }

    /// <summary>The ELSE clause, if there is one.</summary>
    public partial CaseElseClauseSyntax? ElseClause { get; }

    /// <summary>The <c>END</c>.</summary>
    public partial SyntaxToken EndKeyword { get; }
}

/// <summary>gram.y: when_clause. <c>WHEN condition THEN result</c>.</summary>
[SyntaxNode]
public sealed partial class CaseWhenClauseSyntax : SyntaxNode
{
    /// <summary>The <c>WHEN</c>.</summary>
    public partial SyntaxToken WhenKeyword { get; }

    /// <summary>The condition.</summary>
    public partial ExpressionSyntax Condition { get; }

    /// <summary>The <c>THEN</c>.</summary>
    public partial SyntaxToken ThenKeyword { get; }

    /// <summary>The result.</summary>
    public partial ExpressionSyntax Result { get; }
}

/// <summary>gram.y: case_default. <c>ELSE result</c>.</summary>
[SyntaxNode]
public sealed partial class CaseElseClauseSyntax : SyntaxNode
{
    /// <summary>The <c>ELSE</c>.</summary>
    public partial SyntaxToken ElseKeyword { get; }

    /// <summary>The result.</summary>
    public partial ExpressionSyntax Result { get; }
}
