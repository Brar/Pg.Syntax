namespace Pg.Syntax.Syntax;

// FROM and what stands in it (docs/grammar-spec/chunk-11.md, chunk-12.md).

/// <summary>gram.y: from_clause, from_list.</summary>
[SyntaxNode]
public sealed partial class FromClauseSyntax : SyntaxNode
{
    /// <summary>The <c>FROM</c>.</summary>
    public partial SyntaxToken FromKeyword { get; }

    /// <summary>The tables.</summary>
    public partial SeparatedSyntaxList<TableReferenceSyntax> Tables { get; }
}

/// <summary>gram.y: table_ref. A table, a function, a subquery or a join.</summary>
[SyntaxCategory]
public closed partial class TableReferenceSyntax : SyntaxNode;

/// <summary>A table or view by its name.</summary>
[SyntaxNode]
public sealed partial class RelationTableReferenceSyntax : TableReferenceSyntax
{
    /// <summary>The relation.</summary>
    public partial RelationExpressionSyntax Relation { get; }

    /// <summary>The alias, if there is one.</summary>
    public partial AliasClauseSyntax? Alias { get; }

    /// <summary>The TABLESAMPLE clause, if there is one.</summary>
    public partial TableSampleClauseSyntax? Sample { get; }
}

/// <summary>gram.y: relation_expr, extended_relation_expr. <c>name [*]</c>, <c>ONLY name</c> or <c>ONLY (name)</c>.</summary>
[SyntaxNode]
public sealed partial class RelationExpressionSyntax : SyntaxNode
{
    /// <summary>The <c>ONLY</c>, if it is there.</summary>
    public partial SyntaxToken? OnlyKeyword { get; }

    /// <summary>The <c>(</c>, if it is there.</summary>
    public partial SyntaxToken? OpenParenToken { get; }

    /// <summary>The name.</summary>
    public partial QualifiedNameSyntax Name { get; }

    /// <summary>The <c>)</c>, if it is there.</summary>
    public partial SyntaxToken? CloseParenToken { get; }

    /// <summary>The <c>*</c>, if it is there.</summary>
    public partial SyntaxToken? AsteriskToken { get; }
}

/// <summary>gram.y: table_ref: [LATERAL] func_table func_alias_clause, opt_ordinality. A function in FROM.</summary>
[SyntaxNode]
public sealed partial class FunctionTableReferenceSyntax : TableReferenceSyntax
{
    /// <summary>The <c>LATERAL</c>, if it is there.</summary>
    public partial SyntaxToken? LateralKeyword { get; }

    /// <summary>The function.</summary>
    public partial FunctionTableSyntax Function { get; }

    /// <summary>The <c>WITH</c>, if it is there.</summary>
    public partial SyntaxToken? WithKeyword { get; }

    /// <summary>The <c>ORDINALITY</c>, if it is there.</summary>
    public partial SyntaxToken? OrdinalityKeyword { get; }

    /// <summary>The alias, if there is one.</summary>
    public partial TableAliasSyntax? Alias { get; }
}

/// <summary>gram.y: func_table.</summary>
[SyntaxCategory]
public closed partial class FunctionTableSyntax : SyntaxNode;

/// <summary>One function.</summary>
[SyntaxNode]
public sealed partial class FunctionCallTableSyntax : FunctionTableSyntax
{
    /// <summary>The function.</summary>
    public partial ExpressionSyntax Function { get; }
}

/// <summary>gram.y: rowsfrom_list. <c>ROWS FROM (f(), g())</c>.</summary>
[SyntaxNode]
public sealed partial class RowsFromTableSyntax : FunctionTableSyntax
{
    /// <summary>The <c>ROWS</c>.</summary>
    public partial SyntaxToken RowsKeyword { get; }

    /// <summary>The <c>FROM</c>.</summary>
    public partial SyntaxToken FromKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The items.</summary>
    public partial SeparatedSyntaxList<RowsFromItemSyntax> Items { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: rowsfrom_item. A function with an optional column definition list.</summary>
[SyntaxNode]
public sealed partial class RowsFromItemSyntax : SyntaxNode
{
    /// <summary>The function.</summary>
    public partial ExpressionSyntax Function { get; }

    /// <summary>The column definitions, if there are any.</summary>
    public partial ColumnDefinitionListSyntax? ColumnDefinitions { get; }
}

/// <summary>gram.y: opt_col_def_list, TableFuncElementList. <c>AS (a int, b text)</c>.</summary>
[SyntaxNode]
public sealed partial class ColumnDefinitionListSyntax : SyntaxNode
{
    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The columns.</summary>
    public partial SeparatedSyntaxList<TableFunctionElementSyntax> Columns { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: TableFuncElement. <c>name type [COLLATE collation]</c>.</summary>
[SyntaxNode]
public sealed partial class TableFunctionElementSyntax : SyntaxNode
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The COLLATE clause, if there is one.</summary>
    public partial CollateClauseSyntax? Collate { get; }
}

/// <summary><c>[LATERAL] (query) [alias]</c></summary>
[SyntaxNode]
public sealed partial class SubqueryTableReferenceSyntax : TableReferenceSyntax
{
    /// <summary>The <c>LATERAL</c>, if it is there.</summary>
    public partial SyntaxToken? LateralKeyword { get; }

    /// <summary>The subquery.</summary>
    public partial ParenthesizedQuerySyntax Subquery { get; }

    /// <summary>The alias, if there is one.</summary>
    public partial AliasClauseSyntax? Alias { get; }
}

/// <summary>gram.y: joined_table, join_type, opt_outer. <c>left [CROSS | NATURAL] [LEFT [OUTER]] JOIN right [ON ... | USING (...)]</c>.</summary>
[SyntaxNode]
public sealed partial class JoinedTableSyntax : TableReferenceSyntax
{
    /// <summary>The left table.</summary>
    public partial TableReferenceSyntax Left { get; }

    /// <summary>The <c>NATURAL</c>, if it is there.</summary>
    public partial SyntaxToken? NaturalKeyword { get; }

    /// <summary><c>CROSS</c>, <c>INNER</c>, <c>LEFT</c>, <c>RIGHT</c> or <c>FULL</c>, if it is there.</summary>
    [TokenKinds("CrossKeyword", "InnerKeyword", "LeftKeyword", "RightKeyword", "FullKeyword")]
    public partial SyntaxToken? JoinTypeKeyword { get; }

    /// <summary>The <c>OUTER</c>, if it is there.</summary>
    public partial SyntaxToken? OuterKeyword { get; }

    /// <summary>The <c>JOIN</c>.</summary>
    public partial SyntaxToken JoinKeyword { get; }

    /// <summary>The right table.</summary>
    public partial TableReferenceSyntax Right { get; }

    /// <summary>The ON or USING clause, if there is one.</summary>
    public partial JoinQualificationSyntax? Qualification { get; }
}

/// <summary>A join in parentheses, with an optional alias.</summary>
[SyntaxNode]
public sealed partial class ParenthesizedJoinSyntax : TableReferenceSyntax
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The join.</summary>
    public partial TableReferenceSyntax Join { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The alias, if there is one.</summary>
    public partial AliasClauseSyntax? Alias { get; }
}

/// <summary>gram.y: join_qual.</summary>
[SyntaxCategory]
public closed partial class JoinQualificationSyntax : SyntaxNode;

/// <summary><c>ON condition</c></summary>
[SyntaxNode]
public sealed partial class JoinOnClauseSyntax : JoinQualificationSyntax
{
    /// <summary>The <c>ON</c>.</summary>
    public partial SyntaxToken OnKeyword { get; }

    /// <summary>The condition.</summary>
    public partial ExpressionSyntax Condition { get; }
}

/// <summary>gram.y: join_qual, opt_alias_clause_for_join_using. <c>USING (a, b) [AS alias]</c>.</summary>
[SyntaxNode]
public sealed partial class JoinUsingClauseSyntax : JoinQualificationSyntax
{
    /// <summary>The <c>USING</c>.</summary>
    public partial SyntaxToken UsingKeyword { get; }

    /// <summary>The column names in parentheses.</summary>
    public partial ColumnNameListSyntax Columns { get; }

    /// <summary>The <c>AS</c>, if it is there.</summary>
    public partial SyntaxToken? AsKeyword { get; }

    /// <summary>The alias, if there is one.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken? AliasName { get; }
}

/// <summary>gram.y: alias_clause, func_alias_clause.</summary>
[SyntaxCategory]
public closed partial class TableAliasSyntax : SyntaxNode;

/// <summary><c>[AS] name [(columns)]</c></summary>
[SyntaxNode]
public sealed partial class AliasClauseSyntax : TableAliasSyntax
{
    /// <summary>The <c>AS</c>, if it is there.</summary>
    public partial SyntaxToken? AsKeyword { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The column names in parentheses, if there are any.</summary>
    public partial ColumnNameListSyntax? Columns { get; }
}

/// <summary>An alias of a function that also says what columns it returns: <c>AS [name] (a int)</c>, <c>name (a int)</c>.</summary>
[SyntaxNode]
public sealed partial class ColumnDefinitionAliasSyntax : TableAliasSyntax
{
    /// <summary>The <c>AS</c>, if it is there.</summary>
    public partial SyntaxToken? AsKeyword { get; }

    /// <summary>The name, if there is one.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken? Name { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The columns.</summary>
    public partial SeparatedSyntaxList<TableFunctionElementSyntax> Columns { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: tablesample_clause. <c>TABLESAMPLE method (arguments) [REPEATABLE (seed)]</c>.</summary>
[SyntaxNode]
public sealed partial class TableSampleClauseSyntax : SyntaxNode
{
    /// <summary>The <c>TABLESAMPLE</c>.</summary>
    public partial SyntaxToken TablesampleKeyword { get; }

    /// <summary>The name of the sampling method.</summary>
    public partial FunctionNameSyntax Method { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The arguments.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Arguments { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The REPEATABLE clause, if there is one.</summary>
    public partial RepeatableClauseSyntax? Repeatable { get; }
}

/// <summary>gram.y: opt_repeatable_clause.</summary>
[SyntaxNode]
public sealed partial class RepeatableClauseSyntax : SyntaxNode
{
    /// <summary>The <c>REPEATABLE</c>.</summary>
    public partial SyntaxToken RepeatableKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The seed.</summary>
    public partial ExpressionSyntax Seed { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: table_ref: [LATERAL] xmltable. <c>XMLTABLE([XMLNAMESPACES(...),] row PASSING document COLUMNS ...)</c>.</summary>
[SyntaxNode]
public sealed partial class XmlTableReferenceSyntax : TableReferenceSyntax
{
    /// <summary>The <c>LATERAL</c>, if it is there.</summary>
    public partial SyntaxToken? LateralKeyword { get; }

    /// <summary>The <c>XMLTABLE</c>.</summary>
    public partial SyntaxToken XmltableKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The XMLNAMESPACES clause, if there is one.</summary>
    public partial XmlNamespacesClauseSyntax? Namespaces { get; }

    /// <summary>The <c>,</c>, if it is there.</summary>
    public partial SyntaxToken? CommaToken { get; }

    /// <summary>The path of the rows.</summary>
    public partial ExpressionSyntax Row { get; }

    /// <summary>The PASSING clause.</summary>
    public partial XmlPassingClauseSyntax Passing { get; }

    /// <summary>The <c>COLUMNS</c>.</summary>
    public partial SyntaxToken ColumnsKeyword { get; }

    /// <summary>The columns.</summary>
    public partial SeparatedSyntaxList<XmlTableColumnSyntax> Columns { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The alias, if there is one.</summary>
    public partial AliasClauseSyntax? Alias { get; }
}

/// <summary>gram.y: xmltable, xml_namespace_list. <c>XMLNAMESPACES(uri AS name, ...)</c>.</summary>
[SyntaxNode]
public sealed partial class XmlNamespacesClauseSyntax : SyntaxNode
{
    /// <summary>The <c>XMLNAMESPACES</c>.</summary>
    public partial SyntaxToken XmlnamespacesKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The namespaces.</summary>
    public partial SeparatedSyntaxList<XmlNamespaceSyntax> Namespaces { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: xml_namespace_el. <c>uri AS name</c> or <c>DEFAULT uri</c>.</summary>
[SyntaxNode]
public sealed partial class XmlNamespaceSyntax : SyntaxNode
{
    /// <summary>The <c>DEFAULT</c>, if it is there.</summary>
    public partial SyntaxToken? DefaultKeyword { get; }

    /// <summary>The URI.</summary>
    public partial ExpressionSyntax Uri { get; }

    /// <summary>The <c>AS</c>, if it is there.</summary>
    public partial SyntaxToken? AsKeyword { get; }

    /// <summary>The name, if there is one.</summary>
    [NameSlot("ColLabel")]
    public partial SyntaxToken? Name { get; }
}

/// <summary>gram.y: xmltable_column_el.</summary>
[SyntaxCategory]
public closed partial class XmlTableColumnSyntax : SyntaxNode;

/// <summary><c>name FOR ORDINALITY</c></summary>
[SyntaxNode]
public sealed partial class XmlTableOrdinalityColumnSyntax : XmlTableColumnSyntax
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The <c>FOR</c>.</summary>
    public partial SyntaxToken ForKeyword { get; }

    /// <summary>The <c>ORDINALITY</c>.</summary>
    public partial SyntaxToken OrdinalityKeyword { get; }
}

/// <summary><c>name type [options]</c></summary>
[SyntaxNode]
public sealed partial class XmlTableValueColumnSyntax : XmlTableColumnSyntax
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The options.</summary>
    public partial SyntaxList<XmlTableColumnOptionSyntax> Options { get; }
}

/// <summary>
/// gram.y: xmltable_column_option_el. <c>PATH expression</c>, <c>DEFAULT expression</c> or <c>[NOT] NULL</c>. The grammar
/// also takes an identifier for the option. PostgreSQL then compares its value: <c>path</c> and <c>default</c> mean the
/// same as the keywords, and it refuses every other one.
/// </summary>
[SyntaxNode]
public sealed partial class XmlTableColumnOptionSyntax : SyntaxNode
{
    /// <summary>The <c>NOT</c>, if it is there.</summary>
    public partial SyntaxToken? NotKeyword { get; }

    /// <summary><c>PATH</c>, <c>DEFAULT</c> or <c>NULL</c>, or an identifier, which can mean PATH or DEFAULT: see <see cref="OptionKind"/>.</summary>
    [TokenKinds("PathKeyword", "DefaultKeyword", "NullKeyword", "IdentifierToken")]
    public partial SyntaxToken Option { get; }

    /// <summary>The value; null for NULL and NOT NULL.</summary>
    public partial ExpressionSyntax? Value { get; }

    /// <summary>
    /// What the option says, for an identifier by its value as PostgreSQL compares it: <c>"path"</c> and
    /// <c>U&amp;"\0070ath"</c> are PATH, <c>"PATH"</c> is not.
    /// </summary>
    public XmlTableColumnOptionKind OptionKind => Option.Kind switch
    {
        SyntaxKind.PathKeyword => XmlTableColumnOptionKind.Path,
        SyntaxKind.DefaultKeyword => XmlTableColumnOptionKind.Default,
        SyntaxKind.NullKeyword => NotKeyword is null ? XmlTableColumnOptionKind.Null : XmlTableColumnOptionKind.NotNull,
        _ => Option.ValueText switch
        {
            "path" => XmlTableColumnOptionKind.Path,
            "default" => XmlTableColumnOptionKind.Default,
            _ => XmlTableColumnOptionKind.Unknown,
        },
    };
}

/// <summary>What an <see cref="XmlTableColumnOptionSyntax"/> says about its column.</summary>
public enum XmlTableColumnOptionKind : byte
{
    /// <summary>A name that PostgreSQL does not know and refuses.</summary>
    Unknown,

    /// <summary>PATH: where the value is.</summary>
    Path,

    /// <summary>DEFAULT: the value where there is none.</summary>
    Default,

    /// <summary>NULL: the column can be null.</summary>
    Null,

    /// <summary>NOT NULL: the column cannot be null.</summary>
    NotNull,
}

/// <summary>gram.y: table_ref: [LATERAL] json_table. <c>JSON_TABLE(document, path COLUMNS (...))</c>.</summary>
[SyntaxNode]
public sealed partial class JsonTableReferenceSyntax : TableReferenceSyntax
{
    /// <summary>The <c>LATERAL</c>, if it is there.</summary>
    public partial SyntaxToken? LateralKeyword { get; }

    /// <summary>The <c>JSON_TABLE</c>.</summary>
    public partial SyntaxToken JsonTableKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The document.</summary>
    public partial JsonInputSyntax Document { get; }

    /// <summary>The <c>,</c>.</summary>
    public partial SyntaxToken CommaToken { get; }

    /// <summary>The path.</summary>
    public partial ExpressionSyntax Path { get; }

    /// <summary>The name of the path, if it has one.</summary>
    public partial JsonTablePathNameSyntax? PathName { get; }

    /// <summary>The PASSING clause, if there is one.</summary>
    public partial JsonPassingClauseSyntax? Passing { get; }

    /// <summary>The COLUMNS clause.</summary>
    public partial JsonTableColumnsClauseSyntax Columns { get; }

    /// <summary>The ON ERROR clause, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnError { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }

    /// <summary>The alias, if there is one.</summary>
    public partial AliasClauseSyntax? Alias { get; }
}

/// <summary>gram.y: json_table_path_name_opt. <c>AS name</c>.</summary>
[SyntaxNode]
public sealed partial class JsonTablePathNameSyntax : SyntaxNode
{
    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }
}

/// <summary>gram.y: json_table_column_definition_list. <c>COLUMNS (...)</c>.</summary>
[SyntaxNode]
public sealed partial class JsonTableColumnsClauseSyntax : SyntaxNode
{
    /// <summary>The <c>COLUMNS</c>.</summary>
    public partial SyntaxToken ColumnsKeyword { get; }

    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>The columns.</summary>
    public partial SeparatedSyntaxList<JsonTableColumnSyntax> Columns { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: json_table_column_definition.</summary>
[SyntaxCategory]
public closed partial class JsonTableColumnSyntax : SyntaxNode;

/// <summary><c>name FOR ORDINALITY</c></summary>
[SyntaxNode]
public sealed partial class JsonTableOrdinalityColumnSyntax : JsonTableColumnSyntax
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The <c>FOR</c>.</summary>
    public partial SyntaxToken ForKeyword { get; }

    /// <summary>The <c>ORDINALITY</c>.</summary>
    public partial SyntaxToken OrdinalityKeyword { get; }
}

/// <summary><c>name type [FORMAT JSON] [PATH path] [wrapper] [quotes] [ON EMPTY] [ON ERROR]</c></summary>
[SyntaxNode]
public sealed partial class JsonTableRegularColumnSyntax : JsonTableColumnSyntax
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The FORMAT clause, if there is one.</summary>
    public partial JsonFormatClauseSyntax? Format { get; }

    /// <summary>The PATH clause, if there is one.</summary>
    public partial JsonTablePathClauseSyntax? Path { get; }

    /// <summary>The WRAPPER clause, if there is one.</summary>
    public partial JsonWrapperClauseSyntax? Wrapper { get; }

    /// <summary>The QUOTES clause, if there is one.</summary>
    public partial JsonQuotesClauseSyntax? Quotes { get; }

    /// <summary>The ON EMPTY clause, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnEmpty { get; }

    /// <summary>The ON ERROR clause, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnError { get; }
}

/// <summary><c>name type EXISTS [PATH path] [ON ERROR]</c></summary>
[SyntaxNode]
public sealed partial class JsonTableExistsColumnSyntax : JsonTableColumnSyntax
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The type.</summary>
    public partial TypeNameSyntax Type { get; }

    /// <summary>The <c>EXISTS</c>.</summary>
    public partial SyntaxToken ExistsKeyword { get; }

    /// <summary>The PATH clause, if there is one.</summary>
    public partial JsonTablePathClauseSyntax? Path { get; }

    /// <summary>The ON ERROR clause, if there is one.</summary>
    public partial JsonBehaviorClauseSyntax? OnError { get; }
}

/// <summary>gram.y: json_table_column_definition (NESTED), path_opt. <c>NESTED [PATH] path [AS name] COLUMNS (...)</c>.</summary>
[SyntaxNode]
public sealed partial class JsonTableNestedColumnSyntax : JsonTableColumnSyntax
{
    /// <summary>The <c>NESTED</c>.</summary>
    public partial SyntaxToken NestedKeyword { get; }

    /// <summary>The <c>PATH</c>, if it is there.</summary>
    public partial SyntaxToken? PathKeyword { get; }

    /// <summary>The path, a string.</summary>
    [TokenKinds("StringLiteralToken")]
    public partial SyntaxToken PathLiteral { get; }

    /// <summary>The name of the path, if it has one.</summary>
    public partial JsonTablePathNameSyntax? PathName { get; }

    /// <summary>The COLUMNS clause.</summary>
    public partial JsonTableColumnsClauseSyntax Columns { get; }
}

/// <summary>gram.y: json_table_column_path_clause_opt. <c>PATH path</c>.</summary>
[SyntaxNode]
public sealed partial class JsonTablePathClauseSyntax : SyntaxNode
{
    /// <summary>The <c>PATH</c>.</summary>
    public partial SyntaxToken PathKeyword { get; }

    /// <summary>The path, a string.</summary>
    [TokenKinds("StringLiteralToken")]
    public partial SyntaxToken PathLiteral { get; }
}
