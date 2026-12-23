namespace Pg.Syntax.Syntax;

// Function calls, and the functions with a syntax of their own (docs/grammar-spec/chunk-13.md, chunk-14.md).

/// <summary>gram.y: func_expr, func_application. A call: <c>f(a, b)</c>, with what an aggregate or a window function can have behind it.</summary>
[SyntaxNode]
public sealed partial class FunctionCallExpressionSyntax : ExpressionSyntax
{
    /// <summary>The name of the function.</summary>
    public partial FunctionNameSyntax Function { get; }

    /// <summary>The argument list.</summary>
    public partial FunctionArgumentListSyntax ArgumentList { get; }

    /// <summary>The WITHIN GROUP clause, if there is one.</summary>
    public partial WithinGroupClauseSyntax? WithinGroup { get; }

    /// <summary>The FILTER clause, if there is one.</summary>
    public partial FilterClauseSyntax? Filter { get; }

    /// <summary>IGNORE NULLS or RESPECT NULLS, if it is there.</summary>
    public partial NullTreatmentClauseSyntax? NullTreatment { get; }

    /// <summary>The OVER clause, if there is one.</summary>
    public partial OverClauseSyntax? Over { get; }

    /// <summary>
    /// Whether PostgreSQL calls the function in <c>pg_catalog</c>, whatever the search path says. That is so for one
    /// call only: <c>json_object(...)</c> with neither quotes nor a schema, where the name is the keyword JSON_OBJECT.
    /// Such a call has a plain list of arguments, without ALL, DISTINCT, VARIADIC and ORDER BY, and nothing can stand
    /// behind it.
    /// </summary>
    public bool IsSystemFunction => Function.Identifier.LexicalKind == SyntaxKind.JsonObjectKeyword && Function.Indirection.Count == 0;
}

/// <summary>gram.y: func_arg_list, and what stands around it in the parentheses.</summary>
[SyntaxNode]
public sealed partial class FunctionArgumentListSyntax : SyntaxNode
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary><c>ALL</c> or <c>DISTINCT</c>, if it is there.</summary>
    [TokenKinds("AllKeyword", "DistinctKeyword")]
    public partial SyntaxToken? QuantifierKeyword { get; }

    /// <summary>For <c>count(*)</c>.</summary>
    public partial SyntaxToken? AsteriskToken { get; }

    /// <summary>The arguments.</summary>
    public partial SeparatedSyntaxList<FunctionArgumentSyntax> Arguments { get; }

    /// <summary>The ORDER BY clause, if there is one.</summary>
    public partial OrderByClauseSyntax? OrderBy { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: func_arg_expr, param_name. An argument: <c>a</c>, <c>name => a</c>, <c>VARIADIC a</c>.</summary>
[SyntaxNode]
public sealed partial class FunctionArgumentSyntax : SyntaxNode
{
    /// <summary>The <c>VARIADIC</c>, if it is there.</summary>
    public partial SyntaxToken? VariadicKeyword { get; }

    /// <summary>The name, if there is one.</summary>
    [NameSlot("TypeFunctionName")]
    public partial SyntaxToken? Name { get; }

    /// <summary>The <c>=&gt;</c> or <c>:=</c> behind the name, if there is one.</summary>
    [TokenKinds("EqualsGreaterToken", "ColonEqualsToken")]
    public partial SyntaxToken? ArrowToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }
}

/// <summary>gram.y: within_group_clause. <c>WITHIN GROUP (ORDER BY ...)</c>.</summary>
[SyntaxNode]
public sealed partial class WithinGroupClauseSyntax : SyntaxNode
{
    /// <summary>The <c>WITHIN</c>.</summary>
    public partial SyntaxToken WithinKeyword { get; }

    /// <summary>The <c>GROUP</c>.</summary>
    public partial SyntaxToken GroupKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The ORDER BY clause.</summary>
    public partial OrderByClauseSyntax OrderBy { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: filter_clause. <c>FILTER (WHERE condition)</c>.</summary>
[SyntaxNode]
public sealed partial class FilterClauseSyntax : SyntaxNode
{
    /// <summary>The <c>FILTER</c>.</summary>
    public partial SyntaxToken FilterKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The <c>WHERE</c>.</summary>
    public partial SyntaxToken WhereKeyword { get; }

    /// <summary>The condition.</summary>
    public partial ExpressionSyntax Condition { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: null_treatment. <c>IGNORE NULLS</c> or <c>RESPECT NULLS</c>.</summary>
[SyntaxNode]
public sealed partial class NullTreatmentClauseSyntax : SyntaxNode
{
    /// <summary><c>IGNORE</c> or <c>RESPECT</c>.</summary>
    [TokenKinds("IgnoreKeyword", "RespectKeyword")]
    public partial SyntaxToken TreatmentKeyword { get; }

    /// <summary>The <c>NULLS</c>.</summary>
    public partial SyntaxToken NullsKeyword { get; }
}

/// <summary>gram.y: over_clause. <c>OVER window</c> or <c>OVER (...)</c>.</summary>
[SyntaxNode]
public sealed partial class OverClauseSyntax : SyntaxNode
{
    /// <summary>The <c>OVER</c>.</summary>
    public partial SyntaxToken OverKeyword { get; }

    /// <summary>The name of the window; null if the window is specified here.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken? WindowName { get; }

    /// <summary>The specification of the window in parentheses; null if the window has a name.</summary>
    public partial WindowSpecificationSyntax? Specification { get; }
}

/// <summary>
/// A function whose name is a keyword and whose arguments are a plain list: COALESCE, GREATEST, LEAST, NULLIF,
/// XMLCONCAT and MERGE_ACTION.
/// </summary>
[SyntaxNode]
public sealed partial class KeywordFunctionExpressionSyntax : ExpressionSyntax
{
    /// <summary>The keyword that names the function.</summary>
    [TokenKinds("CoalesceKeyword", "GreatestKeyword", "LeastKeyword", "NullifKeyword", "XmlconcatKeyword", "MergeActionKeyword")]
    public partial SyntaxToken FunctionNameKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The arguments.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Arguments { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>A function of the SQL standard without parentheses: CURRENT_DATE, <c>CURRENT_TIMESTAMP(3)</c>, SESSION_USER.</summary>
[SyntaxNode]
public sealed partial class SqlValueFunctionExpressionSyntax : ExpressionSyntax
{
    /// <summary>The keyword that names the function.</summary>
    [TokenKinds(
        "CurrentDateKeyword", "CurrentTimeKeyword", "CurrentTimestampKeyword", "LocaltimeKeyword",
        "LocaltimestampKeyword", "CurrentRoleKeyword", "CurrentUserKeyword", "SessionUserKeyword", "SystemUserKeyword",
        "UserKeyword", "CurrentCatalogKeyword", "CurrentSchemaKeyword")]
    public partial SyntaxToken FunctionNameKeyword { get; }

    /// <summary>The precision in parentheses, if there is one.</summary>
    public partial TypeModifiersSyntax? Precision { get; }
}

/// <summary><c>CAST(expression AS type)</c> or <c>TREAT(expression AS type)</c></summary>
[SyntaxNode]
public sealed partial class CastExpressionSyntax : ExpressionSyntax
{
    /// <summary><c>CAST</c> or <c>TREAT</c>.</summary>
    [TokenKinds("CastKeyword", "TreatKeyword")]
    public partial SyntaxToken CastOrTreatKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>COLLATION FOR (expression)</c></summary>
[SyntaxNode]
public sealed partial class CollationForExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>COLLATION</c>.</summary>
    public partial SyntaxToken CollationKeyword { get; }

    /// <summary>The <c>FOR</c>.</summary>
    public partial SyntaxToken ForKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: extract_list, extract_arg. <c>EXTRACT(field FROM expression)</c>.</summary>
[SyntaxNode]
public sealed partial class ExtractExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>EXTRACT</c>.</summary>
    public partial SyntaxToken ExtractKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The field.</summary>
    [TokenKinds(
        "IdentifierToken", "YearKeyword", "MonthKeyword", "DayKeyword", "HourKeyword", "MinuteKeyword",
        "SecondKeyword", "StringLiteralToken")]
    public partial SyntaxToken Field { get; }

    /// <summary>The <c>FROM</c>.</summary>
    public partial SyntaxToken FromKeyword { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: func_expr_common_subexpr (NORMALIZE), unicode_normal_form. <c>NORMALIZE(expression [, NFC])</c>.</summary>
[SyntaxNode]
public sealed partial class NormalizeExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>NORMALIZE</c>.</summary>
    public partial SyntaxToken NormalizeKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>,</c>, if it is there.</summary>
    public partial SyntaxToken? CommaToken { get; }

    /// <summary><c>NFC</c>, <c>NFD</c>, <c>NFKC</c> or <c>NFKD</c>, if it is there.</summary>
    [TokenKinds("NfcKeyword", "NfdKeyword", "NfkcKeyword", "NfkdKeyword")]
    public partial SyntaxToken? FormKeyword { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: overlay_list. <c>OVERLAY(text PLACING new FROM start [FOR count])</c>.</summary>
[SyntaxNode]
public sealed partial class OverlayExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>OVERLAY</c>.</summary>
    public partial SyntaxToken OverlayKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>PLACING</c>.</summary>
    public partial SyntaxToken PlacingKeyword { get; }

    /// <summary>The replacement.</summary>
    public partial ExpressionSyntax Replacement { get; }

    /// <summary>The <c>FROM</c>.</summary>
    public partial SyntaxToken FromKeyword { get; }

    /// <summary>The start.</summary>
    public partial ExpressionSyntax Start { get; }

    /// <summary>The <c>FOR</c>, if it is there.</summary>
    public partial SyntaxToken? ForKeyword { get; }

    /// <summary>The length, if there is one.</summary>
    public partial ExpressionSyntax? Length { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: position_list. <c>POSITION(part IN text)</c>.</summary>
[SyntaxNode]
public sealed partial class PositionExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>POSITION</c>.</summary>
    public partial SyntaxToken PositionKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The substring.</summary>
    public partial ExpressionSyntax Substring { get; }

    /// <summary>The <c>IN</c>.</summary>
    public partial SyntaxToken InKeyword { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>
/// gram.y: substr_list. <c>SUBSTRING(text FROM start FOR count)</c>, with the parts in either order, or
/// <c>SUBSTRING(text SIMILAR pattern ESCAPE escape)</c>.
/// </summary>
[SyntaxNode]
public sealed partial class SubstringExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>SUBSTRING</c>.</summary>
    public partial SyntaxToken SubstringKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The parts.</summary>
    public partial SyntaxList<SubstringPartSyntax> Parts { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary><c>FROM start</c>, <c>FOR count</c>, <c>SIMILAR pattern</c> or <c>ESCAPE escape</c> in SUBSTRING.</summary>
[SyntaxNode]
public sealed partial class SubstringPartSyntax : SyntaxNode
{
    /// <summary><c>FROM</c>, <c>FOR</c>, <c>SIMILAR</c> or <c>ESCAPE</c>.</summary>
    [TokenKinds("FromKeyword", "ForKeyword", "SimilarKeyword", "EscapeKeyword")]
    public partial SyntaxToken PartKeyword { get; }

    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }
}

/// <summary>gram.y: trim_list. <c>TRIM([BOTH | LEADING | TRAILING] [characters] [FROM] text, ...)</c>.</summary>
[SyntaxNode]
public sealed partial class TrimExpressionSyntax : ExpressionSyntax
{
    /// <summary>The <c>TRIM</c>.</summary>
    public partial SyntaxToken TrimKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary><c>BOTH</c>, <c>LEADING</c> or <c>TRAILING</c>, if it is there.</summary>
    [TokenKinds("BothKeyword", "LeadingKeyword", "TrailingKeyword")]
    public partial SyntaxToken? SideKeyword { get; }

    /// <summary>What stands before FROM.</summary>
    public partial ExpressionSyntax? Characters { get; }

    /// <summary>The <c>FROM</c>, if it is there.</summary>
    public partial SyntaxToken? FromKeyword { get; }

    /// <summary>The arguments.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Arguments { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}
