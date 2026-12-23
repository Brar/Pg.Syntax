namespace Pg.Syntax.Syntax;

// Queries (docs/grammar-spec/chunk-11.md). gram.y: select_no_parens, select_with_parens, select_clause, simple_select.

/// <summary>A query: SELECT, VALUES, TABLE, a set operation, or one of them in parentheses or with ORDER BY and the like.</summary>
[SyntaxCategory]
public closed partial class QuerySyntax : SyntaxNode;

/// <summary>gram.y: simple_select. <c>SELECT ... FROM ...</c>.</summary>
[SyntaxNode]
public sealed partial class SelectQuerySyntax : QuerySyntax
{
    /// <summary>The <c>SELECT</c>.</summary>
    public partial SyntaxToken SelectKeyword { get; }

    /// <summary>The <c>ALL</c>, if it is there.</summary>
    public partial SyntaxToken? AllKeyword { get; }

    /// <summary>The DISTINCT clause, if there is one.</summary>
    public partial DistinctClauseSyntax? Distinct { get; }

    /// <summary>The target list, which can be empty.</summary>
    public partial SeparatedSyntaxList<TargetElementSyntax> Targets { get; }

    /// <summary>The INTO clause, if there is one.</summary>
    public partial IntoClauseSyntax? Into { get; }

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
}

/// <summary>gram.y: distinct_clause. <c>DISTINCT [ON (a, b)]</c>.</summary>
[SyntaxNode]
public sealed partial class DistinctClauseSyntax : SyntaxNode
{
    /// <summary>The <c>DISTINCT</c>.</summary>
    public partial SyntaxToken DistinctKeyword { get; }

    /// <summary>The <c>ON</c>, if it is there.</summary>
    public partial SyntaxToken? OnKeyword { get; }

    /// <summary>The <c>(</c>, if it is there.</summary>
    public partial SyntaxToken? OpenParenToken { get; }

    /// <summary>The expressions.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Expressions { get; }

    /// <summary>The <c>)</c>, if it is there.</summary>
    public partial SyntaxToken? CloseParenToken { get; }
}

/// <summary>gram.y: values_clause. <c>VALUES (1, 2), (3, 4)</c>.</summary>
[SyntaxNode]
public sealed partial class ValuesQuerySyntax : QuerySyntax
{
    /// <summary>The <c>VALUES</c>.</summary>
    public partial SyntaxToken ValuesKeyword { get; }

    /// <summary>The rows.</summary>
    public partial SeparatedSyntaxList<ValuesRowSyntax> Rows { get; }
}

/// <summary>A row of VALUES.</summary>
[SyntaxNode]
public sealed partial class ValuesRowSyntax : SyntaxNode
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The values.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Values { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: simple_select: TABLE relation_expr. Short for <c>SELECT * FROM table</c>.</summary>
[SyntaxNode]
public sealed partial class TableQuerySyntax : QuerySyntax
{
    /// <summary>The <c>TABLE</c>.</summary>
    public partial SyntaxToken TableKeyword { get; }

    /// <summary>The relation.</summary>
    public partial RelationExpressionSyntax Relation { get; }
}

/// <summary>gram.y: simple_select (UNION, INTERSECT, EXCEPT), set_quantifier.</summary>
[SyntaxNode]
public sealed partial class SetOperationQuerySyntax : QuerySyntax
{
    /// <summary>The left query.</summary>
    public partial QuerySyntax Left { get; }

    /// <summary><c>UNION</c>, <c>INTERSECT</c> or <c>EXCEPT</c>.</summary>
    [TokenKinds("UnionKeyword", "IntersectKeyword", "ExceptKeyword")]
    public partial SyntaxToken SetOperatorKeyword { get; }

    /// <summary><c>ALL</c> or <c>DISTINCT</c>, if it is there.</summary>
    [TokenKinds("AllKeyword", "DistinctKeyword")]
    public partial SyntaxToken? QuantifierKeyword { get; }

    /// <summary>The right query.</summary>
    public partial QuerySyntax Right { get; }
}

/// <summary>gram.y: select_with_parens. <c>(query)</c>. Each pair of parentheses is a node.</summary>
[SyntaxNode]
public sealed partial class ParenthesizedQuerySyntax : QuerySyntax
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The query.</summary>
    public partial QuerySyntax Query { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: select_no_parens. A query with WITH before it, or with ORDER BY, LIMIT, OFFSET, FETCH or a locking clause behind it.</summary>
[SyntaxNode]
public sealed partial class QueryWithClausesSyntax : QuerySyntax
{
    /// <summary>The WITH clause, if there is one.</summary>
    public partial WithClauseSyntax? With { get; }

    /// <summary>The query.</summary>
    public partial QuerySyntax Query { get; }

    /// <summary>The ORDER BY clause, if there is one.</summary>
    public partial OrderByClauseSyntax? OrderBy { get; }

    /// <summary>LIMIT, OFFSET, FETCH and the locking clauses, in the order of the text.</summary>
    public partial SyntaxList<QueryTailClauseSyntax> TailClauses { get; }
}

/// <summary>A clause behind ORDER BY.</summary>
[SyntaxCategory]
public closed partial class QueryTailClauseSyntax : SyntaxNode;

/// <summary>
/// gram.y: limit_clause, select_limit_value. <c>LIMIT count</c> or <c>LIMIT ALL</c>. <c>LIMIT value, value</c> is
/// parsed and refused.
/// </summary>
[SyntaxNode]
public sealed partial class LimitClauseSyntax : QueryTailClauseSyntax
{
    /// <summary>The <c>LIMIT</c>.</summary>
    public partial SyntaxToken LimitKeyword { get; }

    /// <summary>The <c>ALL</c>, if it is there.</summary>
    public partial SyntaxToken? AllKeyword { get; }

    /// <summary>The count; null for LIMIT ALL.</summary>
    public partial ExpressionSyntax? Count { get; }

    /// <summary>The <c>,</c>, if it is there.</summary>
    public partial SyntaxToken? CommaToken { get; }

    /// <summary>What stands behind the comma, if there is one. PostgreSQL refuses this form and gives the value no meaning.</summary>
    public partial ExpressionSyntax? SecondValue { get; }
}

/// <summary>gram.y: offset_clause. <c>OFFSET start [ROW | ROWS]</c>.</summary>
[SyntaxNode]
public sealed partial class OffsetClauseSyntax : QueryTailClauseSyntax
{
    /// <summary>The <c>OFFSET</c>.</summary>
    public partial SyntaxToken OffsetKeyword { get; }

    /// <summary>The offset.</summary>
    public partial ExpressionSyntax Offset { get; }

    /// <summary><c>ROW</c> or <c>ROWS</c>, if it is there.</summary>
    [TokenKinds("RowKeyword", "RowsKeyword")]
    public partial SyntaxToken? RowOrRowsKeyword { get; }
}

/// <summary>gram.y: limit_clause, first_or_next, row_or_rows. <c>FETCH FIRST [count] ROWS ONLY | WITH TIES</c>.</summary>
[SyntaxNode]
public sealed partial class FetchClauseSyntax : QueryTailClauseSyntax
{
    /// <summary>The <c>FETCH</c>.</summary>
    public partial SyntaxToken FetchKeyword { get; }

    /// <summary><c>FIRST</c> or <c>NEXT</c>.</summary>
    [TokenKinds("FirstKeyword", "NextKeyword")]
    public partial SyntaxToken FirstOrNextKeyword { get; }

    /// <summary>The count, if there is one.</summary>
    public partial ExpressionSyntax? Count { get; }

    /// <summary><c>ROW</c> or <c>ROWS</c>.</summary>
    [TokenKinds("RowKeyword", "RowsKeyword")]
    public partial SyntaxToken RowOrRowsKeyword { get; }

    /// <summary>The <c>ONLY</c>, if it is there.</summary>
    public partial SyntaxToken? OnlyKeyword { get; }

    /// <summary>The <c>WITH</c>, if it is there.</summary>
    public partial SyntaxToken? WithKeyword { get; }

    /// <summary>The <c>TIES</c>, if it is there.</summary>
    public partial SyntaxToken? TiesKeyword { get; }
}

/// <summary>
/// gram.y: for_locking_item, for_locking_strength, locked_rels_list, opt_nowait_or_skip. <c>FOR UPDATE [OF t] [NOWAIT
/// | SKIP LOCKED]</c>.
/// </summary>
[SyntaxNode]
public sealed partial class LockingClauseSyntax : QueryTailClauseSyntax
{
    /// <summary>The <c>FOR</c>.</summary>
    public partial SyntaxToken ForKeyword { get; }

    /// <summary>The <c>NO</c>, if it is there.</summary>
    public partial SyntaxToken? NoKeyword { get; }

    /// <summary>The <c>KEY</c>, if it is there.</summary>
    public partial SyntaxToken? KeyKeyword { get; }

    /// <summary><c>UPDATE</c> or <c>SHARE</c>.</summary>
    [TokenKinds("UpdateKeyword", "ShareKeyword")]
    public partial SyntaxToken StrengthKeyword { get; }

    /// <summary>The <c>OF</c>, if it is there.</summary>
    public partial SyntaxToken? OfKeyword { get; }

    /// <summary>The tables behind OF.</summary>
    public partial SeparatedSyntaxList<QualifiedNameSyntax> Relations { get; }

    /// <summary>The <c>NOWAIT</c>, if it is there.</summary>
    public partial SyntaxToken? NowaitKeyword { get; }

    /// <summary>The <c>SKIP</c>, if it is there.</summary>
    public partial SyntaxToken? SkipKeyword { get; }

    /// <summary>The <c>LOCKED</c>, if it is there.</summary>
    public partial SyntaxToken? LockedKeyword { get; }
}

/// <summary><c>FOR READ ONLY</c>, which asks for no locks.</summary>
[SyntaxNode]
public sealed partial class ForReadOnlyClauseSyntax : QueryTailClauseSyntax
{
    /// <summary>The <c>FOR</c>.</summary>
    public partial SyntaxToken ForKeyword { get; }

    /// <summary>The <c>READ</c>.</summary>
    public partial SyntaxToken ReadKeyword { get; }

    /// <summary>The <c>ONLY</c>.</summary>
    public partial SyntaxToken OnlyKeyword { get; }
}

/// <summary>gram.y: target_el. An element of a target list.</summary>
[SyntaxCategory]
public closed partial class TargetElementSyntax : SyntaxNode;

/// <summary><c>expression [[AS] label]</c></summary>
[SyntaxNode]
public sealed partial class ExpressionTargetSyntax : TargetElementSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary>The <c>AS</c>, if it is there.</summary>
    public partial SyntaxToken? AsKeyword { get; }

    /// <summary>The label, if there is one. Without AS it can only be a BareColLabel, as gram.y calls it.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken? Label { get; }
}

/// <summary><c>*</c></summary>
[SyntaxNode]
public sealed partial class StarTargetSyntax : TargetElementSyntax
{
    /// <summary>The <c>*</c>.</summary>
    public partial SyntaxToken AsteriskToken { get; }
}

/// <summary>gram.y: into_clause, OptTempTableName, opt_table. <c>INTO [TEMP] [TABLE] name</c>.</summary>
[SyntaxNode]
public sealed partial class IntoClauseSyntax : SyntaxNode
{
    /// <summary>The <c>INTO</c>.</summary>
    public partial SyntaxToken IntoKeyword { get; }

    /// <summary><c>LOCAL</c> or <c>GLOBAL</c>, if it is there.</summary>
    [TokenKinds("LocalKeyword", "GlobalKeyword")]
    public partial SyntaxToken? ScopeKeyword { get; }

    /// <summary><c>TEMPORARY</c>, <c>TEMP</c> or <c>UNLOGGED</c>, if it is there.</summary>
    [TokenKinds("TemporaryKeyword", "TempKeyword", "UnloggedKeyword")]
    public partial SyntaxToken? PersistenceKeyword { get; }

    /// <summary>The <c>TABLE</c>, if it is there.</summary>
    public partial SyntaxToken? TableKeyword { get; }

    /// <summary>The table.</summary>
    public partial QualifiedNameSyntax Table { get; }
}

/// <summary>gram.y: where_clause.</summary>
[SyntaxNode]
public sealed partial class WhereClauseSyntax : SyntaxNode
{
    /// <summary>The <c>WHERE</c>.</summary>
    public partial SyntaxToken WhereKeyword { get; }

    /// <summary>The condition.</summary>
    public partial ExpressionSyntax Condition { get; }
}

/// <summary>gram.y: group_clause, group_by_list. <c>GROUP BY [ALL | DISTINCT] a, b</c>.</summary>
[SyntaxNode]
public sealed partial class GroupByClauseSyntax : SyntaxNode
{
    /// <summary>The <c>GROUP</c>.</summary>
    public partial SyntaxToken GroupKeyword { get; }

    /// <summary>The <c>BY</c>.</summary>
    public partial SyntaxToken ByKeyword { get; }

    /// <summary><c>ALL</c> or <c>DISTINCT</c>, if it is there.</summary>
    [TokenKinds("AllKeyword", "DistinctKeyword")]
    public partial SyntaxToken? QuantifierKeyword { get; }

    /// <summary>What to group by. Also ALL and DISTINCT need at least one element, so the list is empty only after an error.</summary>
    public partial SeparatedSyntaxList<GroupingElementSyntax> Elements { get; }
}

/// <summary>gram.y: group_by_item.</summary>
[SyntaxCategory]
public closed partial class GroupingElementSyntax : SyntaxNode;

/// <summary>An expression to group by.</summary>
[SyntaxNode]
public sealed partial class ExpressionGroupingElementSyntax : GroupingElementSyntax
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }
}

/// <summary>gram.y: empty_grouping_set. <c>()</c>.</summary>
[SyntaxNode]
public sealed partial class EmptyGroupingSetSyntax : GroupingElementSyntax
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: cube_clause.</summary>
[SyntaxNode]
public sealed partial class CubeGroupingElementSyntax : GroupingElementSyntax
{
    /// <summary>The <c>CUBE</c>.</summary>
    public partial SyntaxToken CubeKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expressions.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Expressions { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: rollup_clause.</summary>
[SyntaxNode]
public sealed partial class RollupGroupingElementSyntax : GroupingElementSyntax
{
    /// <summary>The <c>ROLLUP</c>.</summary>
    public partial SyntaxToken RollupKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The expressions.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Expressions { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: grouping_sets_clause.</summary>
[SyntaxNode]
public sealed partial class GroupingSetsElementSyntax : GroupingElementSyntax
{
    /// <summary>The <c>GROUPING</c>.</summary>
    public partial SyntaxToken GroupingKeyword { get; }

    /// <summary>The <c>SETS</c>.</summary>
    public partial SyntaxToken SetsKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The elements.</summary>
    public partial SeparatedSyntaxList<GroupingElementSyntax> Elements { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: having_clause.</summary>
[SyntaxNode]
public sealed partial class HavingClauseSyntax : SyntaxNode
{
    /// <summary>The <c>HAVING</c>.</summary>
    public partial SyntaxToken HavingKeyword { get; }

    /// <summary>The condition.</summary>
    public partial ExpressionSyntax Condition { get; }
}

/// <summary>gram.y: sort_clause, sortby_list. <c>ORDER BY a, b DESC</c>.</summary>
[SyntaxNode]
public sealed partial class OrderByClauseSyntax : SyntaxNode
{
    /// <summary>The <c>ORDER</c>.</summary>
    public partial SyntaxToken OrderKeyword { get; }

    /// <summary>The <c>BY</c>.</summary>
    public partial SyntaxToken ByKeyword { get; }

    /// <summary>The items.</summary>
    public partial SeparatedSyntaxList<SortItemSyntax> Items { get; }
}

/// <summary>gram.y: sortby, opt_asc_desc, opt_nulls_order.</summary>
[SyntaxNode]
public sealed partial class SortItemSyntax : SyntaxNode
{
    /// <summary>The expression.</summary>
    public partial ExpressionSyntax Expression { get; }

    /// <summary><c>ASC</c> or <c>DESC</c>, if it is there.</summary>
    [TokenKinds("AscKeyword", "DescKeyword")]
    public partial SyntaxToken? DirectionKeyword { get; }

    /// <summary>The <c>USING</c>, if it is there.</summary>
    public partial SyntaxToken? UsingKeyword { get; }

    /// <summary>With USING: the operator, unless it is written with OPERATOR.</summary>
    [TokenKinds(
        "OperatorToken", "PlusToken", "MinusToken", "AsteriskToken", "SlashToken", "PercentToken", "CaretToken",
        "LessThanToken", "GreaterThanToken", "EqualsToken", "LessEqualsToken", "GreaterEqualsToken", "NotEqualsToken")]
    public partial SyntaxToken? OperatorToken { get; }

    /// <summary>The operator if it is written with OPERATOR.</summary>
    public partial QualifiedOperatorSyntax? QualifiedOperator { get; }

    /// <summary>NULLS FIRST or NULLS LAST, if it is there.</summary>
    public partial NullsOrderingSyntax? NullsOrdering { get; }
}

/// <summary>gram.y: opt_nulls_order. <c>NULLS FIRST</c> or <c>NULLS LAST</c>.</summary>
[SyntaxNode]
public sealed partial class NullsOrderingSyntax : SyntaxNode
{
    /// <summary>The <c>NULLS</c>.</summary>
    public partial SyntaxToken NullsKeyword { get; }

    /// <summary><c>FIRST</c> or <c>LAST</c>.</summary>
    [TokenKinds("FirstKeyword", "LastKeyword")]
    public partial SyntaxToken FirstOrLastKeyword { get; }
}

/// <summary>gram.y: with_clause, cte_list. <c>WITH [RECURSIVE] a AS (...), ...</c>.</summary>
[SyntaxNode]
public sealed partial class WithClauseSyntax : SyntaxNode
{
    /// <summary>The <c>WITH</c>.</summary>
    public partial SyntaxToken WithKeyword { get; }

    /// <summary>The <c>RECURSIVE</c>, if it is there.</summary>
    public partial SyntaxToken? RecursiveKeyword { get; }

    /// <summary>The common table expressions.</summary>
    public partial SeparatedSyntaxList<CommonTableExpressionSyntax> Expressions { get; }
}

/// <summary>gram.y: common_table_expr, opt_materialized. <c>name [(columns)] AS [[NOT] MATERIALIZED] (statement)</c>.</summary>
[SyntaxNode]
public sealed partial class CommonTableExpressionSyntax : SyntaxNode
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The column names in parentheses, if there are any.</summary>
    public partial ColumnNameListSyntax? Columns { get; }

    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary>The <c>MATERIALIZED</c>, if it is there.</summary>
    public partial SyntaxToken? MaterializedKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The statement.</summary>
    public partial StatementSyntax Statement { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The SEARCH clause, if there is one.</summary>
    public partial CteSearchClauseSyntax? Search { get; }

    /// <summary>The CYCLE clause, if there is one.</summary>
    public partial CteCycleClauseSyntax? Cycle { get; }
}

/// <summary>gram.y: opt_search_clause. <c>SEARCH DEPTH FIRST BY a, b SET c</c>.</summary>
[SyntaxNode]
public sealed partial class CteSearchClauseSyntax : SyntaxNode
{
    /// <summary>The <c>SEARCH</c>.</summary>
    public partial SyntaxToken SearchKeyword { get; }

    /// <summary><c>DEPTH</c> or <c>BREADTH</c>.</summary>
    [TokenKinds("DepthKeyword", "BreadthKeyword")]
    public partial SyntaxToken DepthOrBreadthKeyword { get; }

    /// <summary>The <c>FIRST</c>.</summary>
    public partial SyntaxToken FirstKeyword { get; }

    /// <summary>The <c>BY</c>.</summary>
    public partial SyntaxToken ByKeyword { get; }

    /// <summary>The columns.</summary>
    public partial SeparatedSyntaxList<NameSyntax> Columns { get; }

    /// <summary>The <c>SET</c>.</summary>
    public partial SyntaxToken SetKeyword { get; }

    /// <summary>The sequence column.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken SequenceColumn { get; }
}

/// <summary>gram.y: opt_cycle_clause. <c>CYCLE a, b SET c [TO value DEFAULT value] USING d</c>.</summary>
[SyntaxNode]
public sealed partial class CteCycleClauseSyntax : SyntaxNode
{
    /// <summary>The <c>CYCLE</c>.</summary>
    public partial SyntaxToken CycleKeyword { get; }

    /// <summary>The columns.</summary>
    public partial SeparatedSyntaxList<NameSyntax> Columns { get; }

    /// <summary>The <c>SET</c>.</summary>
    public partial SyntaxToken SetKeyword { get; }

    /// <summary>The mark column.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken MarkColumn { get; }

    /// <summary>The <c>TO</c>, if it is there.</summary>
    public partial SyntaxToken? ToKeyword { get; }

    /// <summary>The mark value, if there is one.</summary>
    public partial ExpressionSyntax? MarkValue { get; }

    /// <summary>The <c>DEFAULT</c>, if it is there.</summary>
    public partial SyntaxToken? DefaultKeyword { get; }

    /// <summary>The mark default, if there is one.</summary>
    public partial ExpressionSyntax? MarkDefault { get; }

    /// <summary>The <c>USING</c>.</summary>
    public partial SyntaxToken UsingKeyword { get; }

    /// <summary>The path column.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken PathColumn { get; }
}
