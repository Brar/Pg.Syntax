# Grammar spec, chunk 12: `joined_table` … `opt_interval`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 12](../planning/workflows/gram19-rd-spec/agents/12-spec-12-joined-table.md) and its adversarial review [verify 12](../planning/workflows/gram19-rd-spec/agents/27-verify-12-joined-table.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-12-nn`, `PREC-12-nn`, `CHK-12-nn`, `T-12-nnn`, `N-12-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **59 nonterminals** (gram.y lines 13989–15108), 28 decision procedures, 4 precedence entries, 8 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `joined_table`

gram.y 13989 · role: other

- **Summary:** Join expression: '(' joined_table ')', CROSS JOIN, [join_type] JOIN ... ON/USING, NATURAL [join_type] JOIN; left-recursive over table_ref.
- **Node mapping:** JoinedTableSyntax : TableReferenceSyntax (closed: ParenthesizedJoinedTableSyntax, CrossJoinSyntax, QualifiedJoinSyntax, NaturalJoinSyntax)
- **FIRST:** '(' | FIRST(table_ref): '(' LATERAL_P ONLY ROWS XMLTABLE JSON_TABLE ColId type_function_name func_expr_common_subexpr-keywords JSON_OBJECTAGG JSON_ARRAYAGG

### `alias_clause`

gram.y 14080 · role: clause

- **Summary:** Table alias [AS] ColId with optional '(' name_list ')' column aliases.
- **Node mapping:** AliasClauseSyntax (AsKeyword?, Name, ColumnAliases: '(' SeparatedSyntaxList\<NameSyntax> ')' ?)
- **FIRST:** AS | ColId (IDENT, unreserved, col_name)

### `opt_alias_clause`

gram.y 14105 · role: option

- **Summary:** Optional alias_clause.
- **Node mapping:** inline: AliasClauseSyntax? in parent table reference
- **FIRST:** AS | ColId | empty

### `opt_alias_clause_for_join_using`

gram.y 14115 · role: option

- **Summary:** Optional AS ColId naming a JOIN ... USING; bare ColId and column list are not allowed.
- **Node mapping:** inline in JoinUsingClauseSyntax (AsKeyword?, AliasName?)
- **FIRST:** AS | empty

### `func_alias_clause`

gram.y 14129 · role: option

- **Summary:** Function-table alias: alias_clause, or column-definition list AS (..), AS name (..), name (..), or empty.
- **Node mapping:** AliasClauseSyntax | FunctionColumnDefinitionAliasSyntax (AsKeyword?, Name?, '(' SeparatedSyntaxList\<TableFunctionElementSyntax> ')')
- **FIRST:** AS | ColId | empty

### `join_type`

gram.y 14158 · role: other

- **Summary:** FULL/LEFT/RIGHT [OUTER] or INNER.
- **Node mapping:** JoinTypeSyntax (KindKeyword, OuterKeyword?)
- **FIRST:** FULL LEFT RIGHT INNER_P

### `opt_outer`

gram.y 14165 · role: option

- **Summary:** Noise word OUTER after FULL/LEFT/RIGHT.
- **Node mapping:** token (OuterKeyword? inside JoinTypeSyntax)
- **FIRST:** OUTER_P | empty

### `join_qual`

gram.y 14181 · role: clause

- **Summary:** USING '(' name_list ')' [AS alias] or ON a_expr.
- **Node mapping:** JoinQualificationSyntax (closed: JoinOnClauseSyntax, JoinUsingClauseSyntax)
- **FIRST:** USING ON

### `relation_expr`

gram.y 14192 · role: name

- **Summary:** Relation reference: qualified_name (implicit inheritance) or extended_relation_expr.
- **Node mapping:** RelationExpressionSyntax (OnlyKeyword?, OpenParen?, QualifiedNameSyntax, CloseParen?, StarToken?)
- **FIRST:** ONLY | ColId

### `extended_relation_expr`

gram.y 14206 · role: name

- **Summary:** name '\*', ONLY name, ONLY '(' name ')'; also used directly by PublicationObjSpec.
- **Node mapping:** inline in RelationExpressionSyntax
- **FIRST:** ONLY | ColId

### `relation_expr_list`

gram.y 14231 · role: list

- **Summary:** Comma list of relation_expr (TRUNCATE, LOCK, IMPORT FOREIGN SCHEMA LIMIT TO/EXCEPT, ...).
- **Node mapping:** SeparatedSyntaxList\<RelationExpressionSyntax>
- **FIRST:** ONLY | ColId

### `relation_expr_opt_alias`

gram.y 14246 · role: other

- **Summary:** UPDATE/DELETE/MERGE target: relation_expr [[AS] ColId]; bare alias can never be SET (%prec UMINUS).
- **Node mapping:** AliasedRelationSyntax (RelationExpressionSyntax, AsKeyword?, AliasName?)
- **FIRST:** ONLY | ColId

### `tablesample_clause`

gram.y 14271 · role: clause

- **Summary:** TABLESAMPLE func_name '(' expr_list ')' [REPEATABLE '(' a_expr ')'] after relation_expr [alias].
- **Node mapping:** TableSampleClauseSyntax (TablesampleKeyword, Method FunctionNameSyntax, '(' SeparatedSyntaxList\<ExpressionSyntax> ')', RepeatableClauseSyntax?)
- **FIRST:** TABLESAMPLE

### `opt_repeatable_clause`

gram.y 14285 · role: option

- **Summary:** Optional REPEATABLE '(' a_expr ')' seed.
- **Node mapping:** RepeatableClauseSyntax? (RepeatableKeyword, '(' ExpressionSyntax ')')
- **FIRST:** REPEATABLE | empty

### `func_table`

gram.y 14302 · role: other

- **Summary:** FROM function: func_expr_windowless or ROWS FROM '(' rowsfrom_list ')', either with optional WITH ORDINALITY.
- **Node mapping:** FunctionTableSyntax (closed: FunctionCallTableSyntax, RowsFromTableSyntax) + WithOrdinalitySyntax?
- **FIRST:** ROWS | func_name starts (type_function_name, ColId+indirection) | func_expr_common_subexpr keywords | JSON_OBJECTAGG JSON_ARRAYAGG

### `rowsfrom_item`

gram.y 14326 · role: other

- **Summary:** One function inside ROWS FROM with optional AS (column definitions).
- **Node mapping:** RowsFromItemSyntax (Function ExpressionSyntax, ColumnDefinitionListClauseSyntax?)
- **FIRST:** FIRST(func_expr_windowless)

### `rowsfrom_list`

gram.y 14330 · role: list

- **Summary:** Comma list (>=1) of rowsfrom_item.
- **Node mapping:** SeparatedSyntaxList\<RowsFromItemSyntax>
- **FIRST:** FIRST(func_expr_windowless)

### `opt_col_def_list`

gram.y 14335 · role: option

- **Summary:** AS '(' TableFuncElementList ')' with no alias name.
- **Node mapping:** ColumnDefinitionListClauseSyntax? (AsKeyword, '(' SeparatedSyntaxList\<TableFunctionElementSyntax> ')')
- **FIRST:** AS | empty

### `opt_ordinality`

gram.y 14339 · role: option

- **Summary:** WITH ORDINALITY; WITH arrives as WITH_LA from the lookahead filter.
- **Node mapping:** WithOrdinalitySyntax? (WithToken[kind WITH_LA], OrdinalityKeyword)
- **FIRST:** WITH_LA | empty

### `where_clause`

gram.y 14344 · role: clause

- **Summary:** Optional WHERE a_expr.
- **Node mapping:** WhereClauseSyntax? (WhereKeyword, ExpressionSyntax)
- **FIRST:** WHERE | empty

### `where_or_current_clause`

gram.y 14350 · role: clause

- **Summary:** UPDATE/DELETE WHERE: a_expr, CURRENT OF cursor_name, or empty.
- **Node mapping:** WhereClauseSyntax | WhereCurrentOfClauseSyntax (WHERE, CURRENT, OF, CursorName); optional
- **FIRST:** WHERE | empty

### `OptTableFuncElementList`

gram.y 14365 · role: list

- **Summary:** Possibly empty TableFuncElementList (CREATE TYPE x AS ()).
- **Node mapping:** SeparatedSyntaxList\<TableFunctionElementSyntax> (may be empty)
- **FIRST:** ColId | empty

### `TableFuncElementList`

gram.y 14370 · role: list

- **Summary:** Comma list (>=1) of TableFuncElement.
- **Node mapping:** SeparatedSyntaxList\<TableFunctionElementSyntax>
- **FIRST:** ColId

### `TableFuncElement`

gram.y 14381 · role: other

- **Summary:** Column definition ColId Typename [COLLATE any_name].
- **Node mapping:** TableFunctionElementSyntax (Name, TypeNameSyntax, CollateClauseSyntax?)
- **FIRST:** ColId

### `xmltable`

gram.y 14405 · role: other

- **Summary:** XMLTABLE '(' [XMLNAMESPACES '(' list ')' ','] c_expr xmlexists_argument COLUMNS xmltable_column_list ')'.
- **Node mapping:** XmlTableSyntax (XMLTABLE, '(', XmlNamespacesClauseSyntax?, Comma?, Row ExpressionSyntax, XmlPassingSyntax, COLUMNS, SeparatedSyntaxList\<XmlTableColumnSyntax>, ')')
- **FIRST:** XMLTABLE

### `xmltable_column_list`

gram.y 14431 · role: list

- **Summary:** Comma list (>=1) of XMLTABLE columns.
- **Node mapping:** SeparatedSyntaxList\<XmlTableColumnSyntax>
- **FIRST:** ColId

### `xmltable_column_el`

gram.y 14435 · role: other

- **Summary:** ColId FOR ORDINALITY or ColId Typename [options]; options validated in action (duplicates, conflicts, unknown names).
- **Node mapping:** XmlTableColumnSyntax (closed: XmlTableOrdinalityColumnSyntax, XmlTableValueColumnSyntax(Name, TypeNameSyntax, SyntaxList\<XmlTableColumnOptionSyntax>))
- **FIRST:** ColId

### `xmltable_column_option_list`

gram.y 14520 · role: list

- **Summary:** Unseparated sequence (>=1) of column options.
- **Node mapping:** SyntaxList\<XmlTableColumnOptionSyntax>
- **FIRST:** IDENT DEFAULT NOT NULL_P PATH

### `xmltable_column_option_el`

gram.y 14527 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** IDENT b_expr | DEFAULT b_expr | NOT NULL | NULL | PATH b_expr; IDENT __pg__is_not_null rejected.
- **Node mapping:** XmlTableColumnOptionSyntax (NotKeyword?, Option token: PATH, DEFAULT, NULL or an identifier, Value ExpressionSyntax?). Its member OptionKind says what an identifier means: the values path and default are the same as the keywords.
- **FIRST:** IDENT DEFAULT NOT NULL_P PATH

### `xml_namespace_list`

gram.y 14547 · role: list

- **Summary:** Comma list (>=1) of namespace declarations.
- **Node mapping:** SeparatedSyntaxList\<XmlNamespaceSyntax>
- **FIRST:** DEFAULT | FIRST(b_expr)

### `xml_namespace_el`

gram.y 14554 · role: other

- **Summary:** b_expr AS ColLabel or DEFAULT b_expr.
- **Node mapping:** XmlNamespaceSyntax (DefaultKeyword?, Uri ExpressionSyntax, AsKeyword?, Prefix(ColLabel token)?)
- **FIRST:** DEFAULT | FIRST(b_expr)

### `json_table`

gram.y 14573 · role: other

- **Summary:** JSON_TABLE '(' json_value_expr ',' path a_expr [AS name] [PASSING ...] COLUMNS '(' cols ')' [behavior ON ERROR] ')'.
- **Node mapping:** JsonTableSyntax (JSON_TABLE, '(', JsonInputSyntax, ',', Path ExpressionSyntax, JsonTablePathNameSyntax?, JsonPassingClauseSyntax?, COLUMNS, '(' SeparatedSyntaxList\<JsonTableColumnSyntax> ')', JsonBehaviorClauseSyntax?, ')')
- **FIRST:** JSON_TABLE

### `json_table_path_name_opt`

gram.y 14601 · role: option

- **Summary:** Optional AS name for a JSON path.
- **Node mapping:** JsonTablePathNameSyntax? (AsKeyword, Name)
- **FIRST:** AS | empty

### `json_table_column_definition_list`

gram.y 14606 · role: list

- **Summary:** Comma list (>=1) of JSON_TABLE column definitions.
- **Node mapping:** SeparatedSyntaxList\<JsonTableColumnSyntax>
- **FIRST:** ColId | NESTED

### `json_table_column_definition`

gram.y 14613 · role: other

- **Summary:** ColId FOR ORDINALITY; ColId Typename [FORMAT JSON] regular tail; ColId Typename EXISTS tail; NESTED [PATH] Sconst [AS name] COLUMNS (...).
- **Node mapping:** JsonTableColumnSyntax (closed: JsonTableOrdinalityColumnSyntax, JsonTableRegularColumnSyntax (JsonFormatClauseSyntax? covers FORMATTED), JsonTableExistsColumnSyntax, JsonTableNestedColumnSyntax)
- **FIRST:** ColId | NESTED

### `path_opt`

gram.y 14707 · role: option

- **Summary:** Noise PATH before a NESTED path string.
- **Node mapping:** token (PathKeyword? in JsonTableNestedColumnSyntax)
- **FIRST:** PATH | empty

### `json_table_column_path_clause_opt`

gram.y 14712 · role: option

- **Summary:** Optional PATH Sconst of a column.
- **Node mapping:** JsonTablePathClauseSyntax? (PathKeyword, PathLiteral)
- **FIRST:** PATH | empty

### `Typename`

gram.y 14729 · role: type

*Corrected by review item R-12-OC-5.*

- **Summary:** [SETOF] SimpleTypename with '[' [n] ']' bounds or ARRAY ['[' n ']']. Typename is also the whole body of parse_toplevel's MODE_TYPE_NAME alternative (line 929, raw_parser RAW_PARSE_TYPE_NAME): the RD needs a Typename-only entry point that then requires end of input.
- **Node mapping:** TypeNameSyntax (SetofKeyword?, SimpleTypeNameSyntax, SyntaxList\<ArrayBoundSyntax> | ArrayKeywordSuffixSyntax?)
- **FIRST:** SETOF | FIRST(SimpleTypename)

### `opt_array_bounds`

gram.y 14765 · role: option

- **Summary:** Zero or more '[' [ICONST] ']'.
- **Node mapping:** SyntaxList\<ArrayBoundSyntax> ('[' IntegerLiteral? ']')
- **FIRST:** '[' | empty

### `SimpleTypename`

gram.y 14774 · role: type

- **Summary:** Generic, numeric, bit, character, datetime, interval (fields or precision) or JSON type.
- **Node mapping:** SimpleTypeNameSyntax (closed: GenericTypeNameSyntax, NumericTypeNameSyntax, BitTypeNameSyntax, CharacterTypeNameSyntax, DateTimeTypeNameSyntax, IntervalTypeNameSyntax, JsonTypeNameSyntax)
- **FIRST:** IDENT unreserved(incl. DOUBLE_P) type_func_name | INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIMESTAMP TIME INTERVAL JSON

### `ConstTypename`

gram.y 14805 · role: type

- **Summary:** Type prefix of typed string literals in AexprConst: Numeric, ConstBit, ConstCharacter, ConstDatetime, JsonType.
- **Node mapping:** no own node: SimpleTypeNameSyntax subset inside TypedStringLiteralSyntax
- **FIRST:** INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DOUBLE_P DECIMAL_P DEC NUMERIC BOOLEAN_P BIT CHARACTER CHAR_P VARCHAR NATIONAL NCHAR TIMESTAMP TIME JSON

### `GenericType`

gram.y 14820 · role: type

- **Summary:** type_function_name {'.' ColLabel} ['(' expr_list ')']; modifiers are arbitrary expressions syntactically.
- **Node mapping:** GenericTypeNameSyntax (SeparatedSyntaxList\<NameToken> by '.', TypeModifiersSyntax?)
- **FIRST:** IDENT | unreserved | type_func_name

### `opt_type_modifiers`

gram.y 14835 · role: option

- **Summary:** Optional '(' expr_list ')' type modifiers.
- **Node mapping:** TypeModifiersSyntax? ('(' SeparatedSyntaxList\<ExpressionSyntax> ')')
- **FIRST:** '(' | empty

### `Numeric`

gram.y 14842 · role: type

- **Summary:** INT, INTEGER, SMALLINT, BIGINT, REAL, FLOAT[(p)], DOUBLE PRECISION, DECIMAL/DEC/NUMERIC[(mods)], BOOLEAN.
- **Node mapping:** NumericTypeNameSyntax (Keyword, PrecisionKeyword?, TypeLengthSyntax? | TypeModifiersSyntax?)
- **FIRST:** INT_P INTEGER SMALLINT BIGINT REAL FLOAT_P DOUBLE_P DECIMAL_P DEC NUMERIC BOOLEAN_P

### `opt_float`

gram.y 14902 · role: option

- **Summary:** FLOAT precision '(' ICONST ')' checked in action: 1..24 float4, 25..53 float8, else error.
- **Node mapping:** TypeLengthSyntax? ('(' IntegerLiteral ')')
- **FIRST:** '(' | empty

### `Bit`

gram.y 14933 · role: type

- **Summary:** BitWithLength | BitWithoutLength in type contexts (plain BIT means bit(1)).
- **Node mapping:** BitTypeNameSyntax (BitKeyword, VaryingKeyword?, TypeModifiersSyntax?)
- **FIRST:** BIT

### `ConstBit`

gram.y 14945 · role: type

- **Summary:** Bit for typed literals: BIT without length stays unconstrained.
- **Node mapping:** BitTypeNameSyntax (same node; semantic difference only)
- **FIRST:** BIT

### `BitWithLength`

gram.y 14956 · role: type

- **Summary:** BIT [VARYING] '(' expr_list ')'.
- **Node mapping:** BitTypeNameSyntax with TypeModifiersSyntax
- **FIRST:** BIT

### `BitWithoutLength`

gram.y 14968 · role: type

- **Summary:** BIT [VARYING] without length.
- **Node mapping:** BitTypeNameSyntax without modifiers
- **FIRST:** BIT

### `Character`

gram.y 14990 · role: type

- **Summary:** Character type with or without '(' ICONST ')' (plain CHAR means char(1)).
- **Node mapping:** CharacterTypeNameSyntax (NationalKeyword?, Keyword, VaryingKeyword?, TypeLengthSyntax?)
- **FIRST:** CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

### `ConstCharacter`

gram.y 15000 · role: type

- **Summary:** Character for typed literals: no length means unconstrained.
- **Node mapping:** CharacterTypeNameSyntax (same node)
- **FIRST:** CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

### `CharacterWithLength`

gram.y 15017 · role: type

- **Summary:** character '(' ICONST ')'.
- **Node mapping:** CharacterTypeNameSyntax with TypeLengthSyntax
- **FIRST:** CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

### `CharacterWithoutLength`

gram.y 15025 · role: type

- **Summary:** character without length.
- **Node mapping:** CharacterTypeNameSyntax without length
- **FIRST:** CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

### `character`

gram.y 15035 · role: type

- **Summary:** CHARACTER|CHAR [VARYING], VARCHAR, NATIONAL CHARACTER|CHAR [VARYING], NCHAR [VARYING].
- **Node mapping:** inline in CharacterTypeNameSyntax (keyword tokens)
- **FIRST:** CHARACTER CHAR_P VARCHAR NATIONAL NCHAR

### `opt_varying`

gram.y 15049 · role: option

- **Summary:** Optional VARYING.
- **Node mapping:** token (VaryingKeyword?)
- **FIRST:** VARYING | empty

### `ConstDatetime`

gram.y 15057 · role: type

- **Summary:** TIMESTAMP|TIME ['(' ICONST ')'] [WITH|WITHOUT TIME ZONE].
- **Node mapping:** DateTimeTypeNameSyntax (Keyword, TypeLengthSyntax?, TimeZoneSpecSyntax?)
- **FIRST:** TIMESTAMP TIME

### `ConstInterval`

gram.y 15094 · role: type

*Corrected by review item R-12-OC-4.*

- **Summary:** The INTERVAL keyword; fields or precision attached by SimpleTypename/AexprConst, and by zone_value (lines 1927 and 1944: SET TIME ZONE INTERVAL Sconst opt_interval and INTERVAL '(' Iconst ')' Sconst). zone_value reuses ConstInterval and opt_interval and adds its own check: 42601 'time zone interval must be HOUR or HOUR TO MINUTE' at @3 (CHK-01-06).
- **Node mapping:** token (IntervalKeyword in IntervalTypeNameSyntax / interval literal)
- **FIRST:** INTERVAL

### `opt_timezone`

gram.y 15102 · role: option

- **Summary:** WITH_LA TIME ZONE | WITHOUT_LA TIME ZONE | empty.
- **Node mapping:** TimeZoneSpecSyntax? (WithOrWithoutToken, TimeKeyword, ZoneKeyword)
- **FIRST:** WITH_LA WITHOUT_LA | empty

### `opt_interval`

gram.y 15108 · role: option

- **Summary:** Interval qualifier: single field, field TO field, SECOND ['(' ICONST ')'].
- **Node mapping:** IntervalQualifierSyntax? (StartField, ToKeyword?, EndField?, SecondsPrecision TypeLengthSyntax?)
- **FIRST:** YEAR_P MONTH_P DAY_P HOUR_P MINUTE_P SECOND_P | empty

## Decision procedures

### DP-12-01 · joined_table / table_ref '(' forms · gram.y 13990

- **Problem:** '(' at table_ref start may open select_with_parens or '(' joined_table ')' [alias_clause]; the join's first operand may itself be a subquery/nested paren, so Bison shifts '(' and decides later (states 3510, 4287, 4891).
- **Lookahead:** 1 token per paren level (2 for VALUES '('); recursive, no backtracking
- **Procedure:** ParseParen(): eat '('. If cur=='(' -> inner=ParseParen(). Elif cur in {SELECT,TABLE,WITH,WITH_LA} or (cur==VALUES && next=='(') -> select_no_parens, expect ')' => S. Else (VALUES alone is a ColId relation) -> primary table_ref, join loop requiring >=1 join op, expect ')' => J. After inner S: ')' -> wrap S; UNION|INTERSECT|EXCEPT|ORDER|LIMIT|OFFSET|FETCH|FOR -> continue select_no_parens with S as first select_clause, expect ')' => S; otherwise S is a table_ref: opt_alias_clause, join loop requiring >=1, expect ')' => J. After inner J: ')' -> J (nested); else optional alias_clause (AS|ColId), join loop requiring >=1, expect ')' => J. At table_ref level: S -> opt_alias_clause; J -> alias_clause if AS|ColId else bare joined_table; then normal join loop. Every test uses the token Bison decides on, so errors coincide.
- **Examples:**
  - ((SELECT 1) x JOIN t ON true)
  - ((SELECT 1) UNION (SELECT 2)) s
  - (values v JOIN t ON true)

### DP-12-02 · joined_table join loop · gram.y 13994

- **Problem:** After CROSS/NATURAL joins a following join keyword is a S/R conflict resolved as reduce (%left); qualified joins cannot reduce before join_qual, so following joins nest into their right operand.
- **Lookahead:** 1
- **Procedure:** loop: CROSS -> expect JOIN, right=ParsePrimaryTableRef() (no join loop), left=Cross; NATURAL -> optional join_type, expect JOIN, right=Primary, left=Natural; JOIN|FULL|LEFT|RIGHT|INNER_P -> optional join_type, expect JOIN, right=ParseTableRef() (primary plus its own greedy join loop), then require ON a_expr | USING '(' name_list ')' [AS ColId], else error at cur; any other token ends the loop.
- **Examples:**
  - a JOIN b JOIN c ON x ON y  => a JOIN (b JOIN c ON x) ON y
  - a CROSS JOIN b JOIN c ON x => (a CROSS JOIN b) JOIN c ON x
  - a JOIN b CROSS JOIN c ON x => a JOIN (b CROSS JOIN c) ON x

### DP-12-03 · join_type / opt_outer · gram.y 14158

- **Problem:** join_type cannot be empty in the LALR grammar (comment at 13977); RD only needs an optional join_type before JOIN.
- **Lookahead:** 1
- **Procedure:** FULL|LEFT|RIGHT -> eat, eat OUTER if present; INNER_P -> eat; then expect JOIN. NATURAL may be followed by join_type; CROSS may not. OUTER_P alone is type_func_name (not ColId alias) -> error at OUTER.
- **Examples:**
  - a NATURAL LEFT OUTER JOIN b
  - a OUTER JOIN b ON true -> error at OUTER
  - a NATURAL CROSS JOIN b -> error at CROSS

### DP-12-04 · join_qual / opt_alias_clause_for_join_using · gram.y 14115

*Corrected by review item R-12-OC-3.*

- **Problem:** After USING (...) only AS ColId may name the join; a bare ColId must not be consumed.
- **Lookahead:** 1
- **Procedure:** after ')': if cur==AS -> eat, require ColId; else no alias. The caller continues at that token, which is often valid (JOIN, CROSS, ',', ')', WHERE, ...); only a bare ColId fails there.
- **Examples:**
  - a JOIN b USING (x) AS j
  - a JOIN b USING (x) j -> error at j
  - a JOIN b USING (x) AS j(c) -> error at (

### DP-12-05 · alias_clause / opt_alias_clause · gram.y 14080

- **Problem:** Optional alias whose name is a keyword-category token; must not swallow type_func_name/reserved keywords (LEFT, JOIN, TABLESAMPLE...) nor filtered \*_LA tokens.
- **Lookahead:** 1
- **Procedure:** alias present iff cur==AS or cur in ColId (IDENT|unreserved|col_name; WITH_LA/WITHOUT_LA/NULLS_LA/FORMAT_LA/NOT_LA are never ColId). After AS a ColId is mandatory. Then if cur=='(' -> name_list ')' (>=1 ColId).
- **Examples:**
  - FROM t int (alias int)
  - FROM t left JOIN u ON true
  - FROM t AS left -> error at left

### DP-12-06 · func_alias_clause · gram.y 14129

*Corrected by review item R-12-REF-1.*

- **Problem:** alias_clause (name list) and coldef-list alternatives share AS? ColId '('; Bison decides at the token after the first element name. In Bison's state after AS ColId '(' there is no reduction, so a first element that is not a ColId is diagnosed at once and Bison never asks for the token after it.
- **Lookahead:** 3 ('(' ColId next); the third token is consulted only when the second is a ColId
- **Procedure:** if AS: eat; if cur=='(' -> '(' TableFuncElementList ')' (no alias name). Else if (after AS) or cur in ColId: take ColId; if cur=='(': after '(' look only at t1. If t1 is not a ColId, take the TableFuncElementList path and report a syntax error at t1. Only when t1 is a ColId, peek t2, which is exactly when Bison reads it: t2 in {',', ')'} means name_list; otherwise TableFuncElementList (ColId Typename [COLLATE any_name] {, ...}). Without AS and cur not ColId -> empty. In general, a token that Bison would not have requested must neither drive a decision nor have its lexical error reported first.
- **Examples:**
  - f() AS x(a, b)
  - f() x(a int, b text)
  - f() AS x(a, b int) -> error at int
  - f() AS x(1 'abc -> error at 1, not the unterminated literal after it (T-12-037)

### DP-12-07 · relation_expr_opt_alias · gram.y 14246

- **Problem:** UPDATE t set ...: SET can be alias or keyword; %prec UMINUS reduces on SET in LALR state 1514 shared with DELETE FROM and MERGE INTO.
- **Lookahead:** 1
- **Procedure:** after relation_expr: AS -> AS ColId (SET allowed); elif cur in ColId && cur!=SET -> bare alias; else none. Same rule in UPDATE, DELETE and MERGE.
- **Examples:**
  - UPDATE t set SET a = 1 -> error at a
  - DELETE FROM t set -> error at set
  - UPDATE t AS set SET a = 1

### DP-12-08 · relation_expr / extended_relation_expr · gram.y 14206

- **Problem:** ONLY forms vs plain name; '\*' allowed only after a non-ONLY qualified_name.
- **Lookahead:** 1
- **Procedure:** if ONLY: eat; if cur=='(' -> '(' qualified_name ')' else qualified_name; never consume '\*'. Else qualified_name (ColId [indirection], qualified_name action checks) then eat '\*' if cur=='\*'.
- **Examples:**
  - ONLY (t)
  - t \*
  - ONLY t \* -> error at \*

### DP-12-09 · func_table · gram.y 14313

- **Problem:** ROWS is unreserved: ROWS FROM (...) vs function rows(...) vs relation rows.
- **Lookahead:** 2
- **Procedure:** cur==ROWS && next==FROM -> ROWS FROM '(' rowsfrom_list ')' opt_ordinality; otherwise ROWS is an ordinary name (table_ref decides function vs relation on '(').
- **Examples:**
  - ROWS FROM (f(), g() AS (a int))
  - rows(1) WITH ORDINALITY
  - FROM rows

### DP-12-10 · opt_ordinality (+ func_alias_clause order) · gram.y 14339

- **Problem:** WITH ORDINALITY must precede the alias; WITH is WITH_LA only before ORDINALITY/TIME.
- **Lookahead:** 1
- **Procedure:** after the function (or ROWS FROM ')'): if cur==WITH_LA -> expect ORDINALITY; then func_alias_clause. A WITH_LA after the alias is an error.
- **Examples:**
  - f() WITH ORDINALITY AS t(a, n)
  - f() AS t WITH ORDINALITY -> error at WITH

### DP-12-11 · rowsfrom_item / opt_col_def_list · gram.y 14335

- **Problem:** Per-function coldef list allows only AS (...), no alias name.
- **Lookahead:** 1
- **Procedure:** after func_expr_windowless: if AS -> expect '(' TableFuncElementList ')'; ',' or ')' ends the item.
- **Examples:**
  - ROWS FROM (f() AS (a int), g())
  - ROWS FROM (f() AS x(a int)) -> error at x

### DP-12-12 · where_or_current_clause · gram.y 14352

- **Problem:** CURRENT is unreserved and may be a column.
- **Lookahead:** 2
- **Procedure:** after WHERE: cur==CURRENT_P && next==OF -> CURRENT OF ColId; else a_expr. where_clause (SELECT etc.) has no CURRENT OF form.
- **Examples:**
  - DELETE FROM t WHERE CURRENT OF c
  - DELETE FROM t WHERE current = 1
  - SELECT \* FROM t WHERE CURRENT OF c -> error at OF

### DP-12-13 · tablesample_clause / opt_repeatable_clause · gram.y 14271

- **Problem:** TABLESAMPLE only after relation_expr opt_alias_clause; REPEATABLE optional.
- **Lookahead:** 1
- **Procedure:** in table_ref after relation_expr [alias]: if TABLESAMPLE -> func_name '(' expr_list(>=1) ')' then if REPEATABLE -> '(' a_expr ')'. Not offered after functions, xmltable, json_table, subqueries (error at TABLESAMPLE) nor after it (alias after TABLESAMPLE is an error).
- **Examples:**
  - t AS x TABLESAMPLE system (10) REPEATABLE (1)
  - t TABLESAMPLE system (10) AS x -> error at AS
  - f() TABLESAMPLE system (1) -> error at TABLESAMPLE

### DP-12-14 · xmltable · gram.y 14417

- **Problem:** XMLNAMESPACES is col_name, so it may start the row c_expr as a column reference.
- **Lookahead:** 2
- **Procedure:** after XMLTABLE '(': cur==XMLNAMESPACES && next=='(' -> namespace list ')' then expect ',' then c_expr; else c_expr. Row expr is c_expr: unparenthesised operators fail at the operator.
- **Examples:**
  - XMLTABLE(XMLNAMESPACES('u' AS x), '/r' PASSING d COLUMNS a int)
  - XMLTABLE(xmlnamespaces PASSING d COLUMNS a int)
  - XMLTABLE('/a' || '/b' PASSING d COLUMNS a int) -> error at ||

### DP-12-15 · xmltable_column_el / xmltable_column_option_list · gram.y 14435

- **Problem:** FOR ORDINALITY vs Typename; open-ended option list whose IDENT alternative accepts only the IDENT token kind.
- **Lookahead:** 1
- **Procedure:** ColId; FOR -> FOR ORDINALITY. Else Typename (greedy), then while cur in {IDENT, DEFAULT, NOT, NULL_P, PATH}: IDENT b_expr (run __pg__is_not_null check right after b_expr) | DEFAULT b_expr | NOT NULL_P | NULL_P | PATH b_expr. When the loop stops (any other token, valid or not) run the column checks before diagnosing that token.
- **Examples:**
  - a int PATH 'x' DEFAULT 1 NOT NULL
  - a int version 1 -> error at version
  - a FOR ORDINALITY PATH 'x' -> error at PATH

### DP-12-16 · xml_namespace_el · gram.y 14554

- **Problem:** DEFAULT b_expr vs b_expr AS ColLabel.
- **Lookahead:** 1
- **Procedure:** cur==DEFAULT -> DEFAULT b_expr; else b_expr, expect AS, ColLabel (any keyword).
- **Examples:**
  - XMLNAMESPACES('u' AS x, DEFAULT 'v')
  - XMLNAMESPACES('u' x) -> error at x

### DP-12-17 · json_table_column_definition (NESTED) · gram.y 14681

- **Problem:** NESTED is unreserved: column named nested vs NESTED [PATH] Sconst; S/R vs PATH resolved as shift (NESTED \< PATH).
- **Lookahead:** 2
- **Procedure:** cur==NESTED && next in {PATH, SCONST} -> nested column: [PATH] Sconst [AS name] COLUMNS '(' list ')'; else NESTED is the ColId of an ordinality/regular/exists column.
- **Examples:**
  - NESTED PATH '$.a' AS n COLUMNS (b int)
  - nested int, nested nested (columns named nested)
  - nested path) -> error at )

### DP-12-18 · json_table_column_definition (ColId forms) · gram.y 14613

- **Problem:** FOR ORDINALITY vs Typename; then formatted / exists / regular variants with fixed-order optional tails.
- **Lookahead:** 1
- **Procedure:** ColId; FOR -> FOR ORDINALITY. Else Typename; then FORMAT_LA -> json_format_clause + regular tail; EXISTS -> [PATH Sconst] [json_behavior ON ERROR]; else regular tail: [PATH Sconst] [WITH|WITHOUT wrapper] [KEEP|OMIT QUOTES [ON SCALAR STRING]] [behavior ON EMPTY [behavior ON ERROR] | behavior ON ERROR]. Behaviors start with DEFAULT ERROR_P NULL_P TRUE_P FALSE_P UNKNOWN EMPTY_P.
- **Examples:**
  - a int PATH '$' WITH WRAPPER KEEP QUOTES NULL ON EMPTY
  - a bool EXISTS NULL ON EMPTY -> error at EMPTY
  - a int WITH WRAPPER PATH '$' -> error at PATH

### DP-12-19 · json_table · gram.y 14573

- **Problem:** Optional AS name, PASSING, and trailing ON ERROR clause.
- **Lookahead:** 1
- **Procedure:** JSON_TABLE '(' a_expr [FORMAT_LA JSON [ENCODING name]] ',' a_expr; AS -> name; PASSING -> json_arguments; expect COLUMNS '(' list ')'; if cur in behavior starts -> json_behavior ON ERROR_P (ON EMPTY not allowed); expect ')'; then immediately (no peek) run the path-constant check.
- **Examples:**
  - JSON_TABLE(j, '$' AS p PASSING 1 AS x COLUMNS (a int) ERROR ON ERROR)
  - ... COLUMNS (a int) NULL ON EMPTY) -> error at EMPTY

### DP-12-20 · Typename / opt_array_bounds · gram.y 14729

- **Problem:** Array suffix variants after SimpleTypename.
- **Lookahead:** 1
- **Procedure:** [SETOF] SimpleTypename; if cur==ARRAY -> eat; if cur=='[' -> '[' ICONST ']' exactly once (ICONST mandatory). Else while cur=='[' -> '[' [ICONST] ']'. '[' never follows a complete Typename in any context.
- **Examples:**
  - int[][3]
  - int ARRAY[3]
  - '{}'::int ARRAY[3][4] -> error at second [

### DP-12-21 · Numeric / GenericType (DOUBLE) · gram.y 14872

- **Problem:** DOUBLE_P is unreserved (type_function_name) and also starts DOUBLE PRECISION.
- **Lookahead:** 2
- **Procedure:** cur==DOUBLE_P && next==PRECISION -> Numeric; else GenericType with name double (then '.'/'(' as usual).
- **Examples:**
  - x::double precision
  - x::double
  - XMLTABLE ... COLUMNS a double PATH 'x'

### DP-12-22 · SimpleTypename dispatch · gram.y 14774

- **Problem:** type_function_name vs keyword-introduced types (those keywords are col_name, never type_function_name).
- **Lookahead:** 1
- **Procedure:** INT_P|INTEGER|SMALLINT|BIGINT|REAL|BOOLEAN_P -> Numeric (no modifiers); FLOAT_P -> ['(' ICONST ')']; DECIMAL_P|DEC|NUMERIC -> ['(' expr_list ')']; DOUBLE_P -> see DOUBLE; BIT -> [VARYING] ['(' expr_list ')']; CHARACTER|CHAR_P|NCHAR -> [VARYING] ['(' ICONST ')']; VARCHAR -> ['(' ICONST ')']; NATIONAL -> CHARACTER|CHAR_P [VARYING] ['(' ICONST ')']; TIMESTAMP|TIME -> datetime; INTERVAL -> interval; JSON -> JsonType; other type_function_name -> GenericType {'.' ColLabel} ['(' expr_list ')']; else error at cur.
- **Examples:**
  - x::int(4) -> error at (
  - x::bit(n)
  - x::char(1+1) -> error at +

### DP-12-23 · SimpleTypename (ConstInterval) / opt_interval · gram.y 14780

- **Problem:** INTERVAL '(' p ')' vs field qualifier; TO-sequences.
- **Lookahead:** 1
- **Procedure:** INTERVAL; if cur=='(' -> '(' ICONST ')' and stop (no fields). Else optional: YEAR [TO MONTH] | MONTH | DAY [TO HOUR|MINUTE|SECOND['(' ICONST ')']] | HOUR [TO MINUTE|SECOND['(' ICONST ')']] | MINUTE [TO SECOND['(' ICONST ')']] | SECOND ['(' ICONST ')']; TO after a field is always consumed and must be followed by an allowed field.
- **Examples:**
  - interval day to second(3)
  - interval(3) second -> error at second
  - interval year to day -> error at day

### DP-12-24 · ConstDatetime / opt_timezone · gram.y 15057

- **Problem:** Optional precision and time-zone spec; relies on WITH_LA/WITHOUT_LA.
- **Lookahead:** 1
- **Procedure:** TIME|TIMESTAMP; if '(' -> '(' ICONST ')'; if WITH_LA|WITHOUT_LA -> expect TIME ZONE. Plain WITH/WITHOUT never belong to the type (e.g. JSON wrapper clause).
- **Examples:**
  - timestamp(3) with time zone[]
  - a time WITH WRAPPER (json_table column)
  - x::time with zone -> error at with

### DP-12-25 · character / opt_varying / Bit · gram.y 15035

- **Problem:** Optional VARYING and length after character/bit keywords.
- **Lookahead:** 1
- **Procedure:** VARYING (unreserved, not a bare label) is always consumed after CHARACTER, CHAR_P, NCHAR, NATIONAL CHARACTER|CHAR_P and BIT; VARCHAR takes none; then optional '(' length per dispatch.
- **Examples:**
  - character varying(10)
  - national char varying(3)
  - x::varchar varying -> error at varying

### DP-12-26 · ConstTypename (called from AexprConst) · gram.y 14805

- **Problem:** ConstTypename keywords are col_name keywords that may also be column refs; JSON also starts JSON(...).
- **Lookahead:** 2
- **Procedure:** Take the typed-literal path only if: INT_P|INTEGER|SMALLINT|BIGINT|REAL|BOOLEAN_P + SCONST; FLOAT_P|NUMERIC|DECIMAL_P|DEC + ('(' or SCONST); BIT|CHARACTER|CHAR_P|NCHAR + (VARYING|'('|SCONST); VARCHAR + ('('|SCONST); NATIONAL + (CHARACTER|CHAR_P); TIME|TIMESTAMP + ('('|WITH_LA|WITHOUT_LA|SCONST); JSON + SCONST ('(' = JSON() constructor); INTERVAL + ('('|SCONST); DOUBLE_P + PRECISION. Otherwise column/function name.
- **Examples:**
  - SELECT float(0) '1' -> precision error
  - SELECT char varying(3) 'x'
  - SELECT time FROM t

### DP-12-27 · table_ref LATERAL '(' (boundary of joined_table DP1) · gram.y 13921

*Source: added from review item R-12-MDP-1.*

- **Problem:** DP1's ParseParen applies only to a bare '(' at table_ref level. After LATERAL_P, '(' may start only select_with_parens. A parenthesised join and an aliased inner subquery are both errors there. If an RD reuses ParseParen after LATERAL, it accepts or mis-locates errors. Bison gives: 'FROM LATERAL (a JOIN b ON true)' -> syntax error at "a" (position 24); 'FROM LATERAL ((SELECT 1) x JOIN t ON true)' -> syntax error at "x" (position 35).
- **Procedure:** After LATERAL_P: if cur=='(' parse select_with_parens only. Eat '('. If cur=='(' recurse (select_with_parens only). Elif cur in {SELECT, TABLE, WITH, WITH_LA}, or cur==VALUES (then '(' is mandatory), parse select_no_parens. Else report a syntax error at cur. After an inner select_with_parens accept only ')' or the continuation set {UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR}; anything else (alias, join keyword) is an error at that token. Then opt_alias_clause (name list only). Otherwise LATERAL must be followed by func_table, xmltable or json_table.

### DP-12-28 · tablesample_clause (method func_name) · gram.y 14272

*Source: added from review item R-12-MDP-2.*

- **Problem:** The DP only says 'TABLESAMPLE func_name'. The keyword-category rules of func_name decide where the error lands, and check_func_name raises parser_yyerror at the '(' lookahead. Bison results: 'TABLESAMPLE int (1)' -> error at '(' (position 33); 'TABLESAMPLE left (1)' accepted; 'TABLESAMPLE left.x (1)' -> error at '.'; 'TABLESAMPLE int.x (1)' accepted; 'TABLESAMPLE s.\* (1)' -> syntax error at or near "(" from check_func_name.
- **Procedure:** After TABLESAMPLE: if cur is a type_function_name (IDENT/unreserved/type_func_name) and next=='(', the method is a single name. Elif cur is a ColId (IDENT/unreserved/col_name) and next in {'.', '['}, parse ColId indirection, then run check_func_name: any non-String element gives 'syntax error at or near' the current token, i.e. the '('. Otherwise report a syntax error at the first token that fits neither form. Then '(' expr_list (>=1) ')' [REPEATABLE '(' a_expr ')'].

## Precedence

### PREC-12-01 · gram.y 14246

*Corrected by review item R-12-OC-1.*

- **Rule:** relation_expr_opt_alias: relation_expr %prec UMINUS
- **Precedence:** UMINUS (%right, line 900) > token SET (%nonassoc IDENT level; SET sits on line 892, the continuation of the %nonassoc IDENT declaration that starts at 891)
- **Effect:** S/R on SET resolved as reduce in LALR state 1514, whose lookaheads {$end, RETURNING, SET, USING, WHERE, ')', ';'} merge UPDATE, DELETE FROM and MERGE INTO targets: a bare alias is never SET in any of them; AS set is fine.

### PREC-12-02 · gram.y 13994

- **Rule:** joined_table: table_ref CROSS JOIN table_ref
- **Precedence:** rule prec = JOIN (last terminal); %left JOIN CROSS LEFT FULL RIGHT INNER_P NATURAL (line 912)
- **Effect:** After the right operand, lookahead CROSS/JOIN/NATURAL/LEFT/RIGHT/FULL/INNER_P -> reduce (left-assoc, state 5361): CROSS JOIN's right operand is a single table_ref.

### PREC-12-03 · gram.y 14051

- **Rule:** joined_table: table_ref NATURAL join_type JOIN table_ref | table_ref NATURAL JOIN table_ref (14064)
- **Precedence:** rule prec = JOIN; same %left level (line 912)
- **Effect:** Same reduce on following join keywords (states 5659, 5365): NATURAL joins are left-associative. Qualified joins (14008, 14029) never conflict because join_qual is mandatory, so following joins nest into their right operand.

### PREC-12-04 · gram.y 14681

*Corrected by review item R-12-OC-2.*

*Corrected: line citation (M0 step 2, checked against gram.y).*

- **Rule:** json_table_column_definition: NESTED path_opt Sconst ... (also 14693) vs unreserved_keyword: NESTED
- **Precedence:** %nonassoc UNBOUNDED NESTED (line 890) \< %nonassoc IDENT ... PATH (PATH sits on line 892, the continuation of the declaration that starts at 891)
- **Effect:** In state 6441, lookahead PATH after NESTED is shifted (path_opt) instead of reducing NESTED to ColId: the unquoted keyword sequence NESTED PATH always begins a nested column. Only that sequence is forced into the nested-column form: ("nested" path), (nested "path") and (nested pg_catalog.path) are all accepted as a regular column named nested of type path (T-12-031).

## Action checks

### CHK-12-01 · xmltable_column_el · gram.y 14471

- **Message:** `only one DEFAULT value is allowed`
- **SQLSTATE:** `42601`
- **Position:** defel->location = first token of the 2nd option named default (DEFAULT keyword or IDENT "default")
- **Condition:** Second option with defname 'default' (DEFAULT b_expr, or quoted IDENT "default" b_expr). Checked in list order when ColId Typename option_list is reduced, i.e. after reading the token following the option list (default reduction, even if that token is invalid); per column, before later columns are parsed.

### CHK-12-02 · xmltable_column_el · gram.y 14480

- **Message:** `only one PATH value per column is allowed`
- **SQLSTATE:** `42601`
- **Position:** defel->location = first token of the 2nd path option (PATH keyword or IDENT "path")
- **Condition:** Second option with defname 'path'; same timing/order as above.

### CHK-12-03 · xmltable_column_el · gram.y 14489

- **Message:** `conflicting or redundant NULL / NOT NULL declarations for column "%s" (%s = column name as scanned)`
- **SQLSTATE:** `42601`
- **Position:** defel->location = NOT or NULL token of the 2nd nullability option
- **Condition:** Second NULL / NOT NULL option (any combination); same timing/order.

### CHK-12-04 · xmltable_column_el · gram.y 14498

- **Message:** `unrecognized column option "%s" (%s = IDENT text, downcased unless quoted)`
- **SQLSTATE:** `42601`
- **Position:** defel->location = the IDENT token
- **Condition:** IDENT option whose name is not default/path/__pg__is_not_null; first offending option in list order wins; raised only at column reduction.

### CHK-12-05 · xmltable_column_option_el · gram.y 14531

- **Message:** `option name "%s" cannot be used in XMLTABLE (%s = __pg__is_not_null)`
- **SQLSTATE:** `42601`
- **Position:** @1 = the IDENT token
- **Condition:** IDENT text exactly '__pg__is_not_null'; raised when IDENT b_expr is reduced (one token after b_expr is read), i.e. before later options and before the column-level checks.

### CHK-12-06 · json_table · gram.y 14587

- **Message:** `only string constants are supported in JSON_TABLE path specification`
- **SQLSTATE:** `0A000`
- **Position:** @5 = first token of the path a_expr ('(' if parenthesised)
- **Condition:** Path a_expr is not an A_Const holding a String (numbers, NULL, B''/X'', N'' cast, typed literals, casts, operators, params, column refs). Parenthesised string passes. Raised right after JSON_TABLE's closing ')' in a consistent state, before any lookahead is read, so it beats later syntax errors.

### CHK-12-07 · opt_float · gram.y 14909

- **Message:** `precision for type float must be at least 1 bit`
- **SQLSTATE:** `22023`
- **Position:** @2 = the ICONST
- **Condition:** FLOAT '(' ICONST ')' with value \< 1 (i.e. 0). Raised immediately after ')' (consistent state, no lookahead) in any Typename/ConstTypename context.

### CHK-12-08 · opt_float · gram.y 14918

- **Message:** `precision for type float must be less than 54 bits`
- **SQLSTATE:** `22023`
- **Position:** @2 = the ICONST
- **Condition:** ICONST > 53; same timing. Values >= 2^31 are FCONST and give a plain syntax error instead.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-12-001** · accept · `SELECT * FROM a JOIN b JOIN c ON true ON true`  
  Qualified join cannot reduce before join_qual, so the second JOIN nests into the right operand: a JOIN (b JOIN c ON true) ON true.
- **T-12-002** · reject · `SELECT * FROM a CROSS JOIN b ON true`  
  CROSS JOIN has no qualification: syntax error at or near "ON" (42601), position 30.
- **T-12-003** · reject · `SELECT * FROM a JOIN b USING (x) j`  
  USING alias only as AS ColId: syntax error at or near "j", position 34.
- **T-12-004** · accept · `SELECT * FROM (a JOIN b USING (x)) AS j(y)`  
  table_ref: '(' joined_table ')' alias_clause with column alias list.
- **T-12-005** · reject · `SELECT * FROM (t)`  
  A parenthesised FROM item must be a subquery or contain a join: syntax error at or near ")", position 17.
- **T-12-006** · accept · `SELECT * FROM ((SELECT 1) x JOIN t ON true)`  
  Inner select_with_parens followed by alias becomes the left table_ref of a parenthesised join.
- **T-12-007** · reject · `SELECT * FROM ((SELECT 1) x)`  
  Aliased subquery inside parens must be followed by a join: syntax error at or near ")", position 28.
- **T-12-008** · accept · `SELECT * FROM ((SELECT 1) UNION (SELECT 2)) s`  
  Inner select_with_parens followed by UNION continues select_no_parens; outer paren is select_with_parens with alias s.
- **T-12-009** · accept · `SELECT * FROM (values v JOIN t ON true)`  
  VALUES not followed by '(' is a col_name ColId relation, so the paren is a joined_table.
- **T-12-010** · reject · `DELETE FROM t set`  
  %prec UMINUS reduce on SET in the LALR state shared with UPDATE: syntax error at or near "set", position 15.
- **T-12-011** · reject · `SELECT * FROM ONLY t *`  
  '\*' only after a non-ONLY qualified_name: syntax error at or near "\*", position 22.
- **T-12-012** · reject · `SELECT * FROM f() AS x(a, b int)`  
  ',' after the first name selects name_list: syntax error at or near "int", position 29.
- **T-12-013** · reject · `SELECT * FROM f() AS (format json)`  
  Filter makes FORMAT before JSON into FORMAT_LA, which is not a ColId: syntax error at or near "format", position 23.
- **T-12-014** · reject · `SELECT * FROM ROWS FROM (f() AS x(a int))`  
  opt_col_def_list is only AS '(' ... ')': syntax error at or near "x", position 33.
- **T-12-015** · reject · `SELECT * FROM t WHERE CURRENT OF c`  
  where_clause has no CURRENT OF; current parses as a column: syntax error at or near "OF", position 31.
- **T-12-016** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int version 1)`  
  XMLTABLE option names must be IDENT tokens, VERSION is a keyword: syntax error at or near "version", position 53.
- **T-12-017** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int "default" 1 DEFAULT 2)`  
  Quoted IDENT "default" counts as DEFAULT: 42601 only one DEFAULT value is allowed, position 65.
- **T-12-018** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int PATH 'a' PATH 'b', b garbage garbage)`  
  Column a is checked when ',' is read, before column b's syntax error: 42601 only one PATH value per column is allowed, position 62.
- **T-12-019** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int NULL NOT NULL)`  
  42601 conflicting or redundant NULL / NOT NULL declarations for column "a", position 58.
- **T-12-020** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int foo 1)`  
  42601 unrecognized column option "foo", position 53.
- **T-12-021** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int __pg__is_not_null 1)`  
  42601 option name "__pg__is_not_null" cannot be used in XMLTABLE, position 53.
- **T-12-022** · reject · `SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (nested path))`  
  NESTED \< PATH: NESTED PATH is nested-column syntax, Sconst expected: syntax error at or near ")", position 62.
- **T-12-023** · accept · `SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (nested int, nested nested))`  
  NESTED not followed by PATH/SCONST is a ColId column name; second column has generic type nested.
- **T-12-024** · reject · `SELECT * FROM JSON_TABLE(jsonb '{}', 1 COLUMNS (a int)) x y z`  
  Path check fires at JSON_TABLE's ')' before the later syntax error: 0A000 only string constants are supported in JSON_TABLE path specification, position 38.
- **T-12-025** · accept · `SELECT * FROM JSON_TABLE(jsonb '{}', ('$') COLUMNS (a int))`  
  Parentheses are transparent in c_expr, path is an A_Const String.
- **T-12-026** · reject · `SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (a bool EXISTS NULL ON EMPTY))`  
  EXISTS column only takes ON ERROR: syntax error at or near "EMPTY", position 73.
- **T-12-027** · reject · `SELECT 1::float(0) x y`  
  opt_float reduced without lookahead: 22023 precision for type float must be at least 1 bit, position 17 (beats syntax error at y).
- **T-12-028** · reject · `SELECT 1::float(54)`  
  22023 precision for type float must be less than 54 bits, position 17.
- **T-12-029** · reject · `SELECT '{}'::int ARRAY[3][4]`  
  ARRAY form allows exactly one [n]: syntax error at or near "[", position 26.
- **T-12-030** · reject · `SELECT 1::char(1+1)`  
  CHAR length is Iconst only (BIT takes expr_list): syntax error at or near "+", position 17.
- **T-12-031** · accept · `SELECT * FROM JSON_TABLE(j, '$' COLUMNS ("nested" path))` · *review R-12-XT-1*  
  Only the unquoted keyword pair NESTED PATH is forced into a nested column. Quoting either word, or writing nested pg_catalog.path, gives a regular column named nested of type path.
- **T-12-032** · reject · `SELECT * FROM LATERAL (a JOIN b ON true)` · *review R-12-XT-2*  
  LATERAL '(' admits only select_with_parens: syntax error at or near "a", position 24.
- **T-12-033** · reject · `SELECT * FROM ((SELECT 1) UNION SELECT 2 JOIN t ON true)` · *review R-12-XT-3*  
  JOIN is a bare column label, so it becomes the alias of 2 in the second SELECT's target list: syntax error at or near "t", position 47 (not at JOIN).
- **T-12-034** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int PATH 'a' PATH 'b' NOT IN)` · *review R-12-XT-4*  
  NOT before IN becomes NOT_LA, which ends the option list. The column is default-reduced on that token: 42601 only one PATH value per column is allowed, position 62, before the syntax error at NOT.
- **T-12-035** · reject · `SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int PATH 'a' PATH 'b' NOT x)` · *review R-12-XT-5*  
  A plain NOT keeps the option list open, so the column checks never run: syntax error at or near "x", position 75. An RD that checks duplicates eagerly would report the PATH error instead.
- **T-12-036** · reject · `SELECT * FROM a.b.c.d 1` · *review R-12-XT-6*  
  qualified_name is default-reduced on the invalid lookahead, so makeRangeVarFromQualifiedName fires first: 42601 improper qualified name (too many dotted names): a.b.c.d, position 15.
- **T-12-037** · reject · `SELECT * FROM f() AS x(1 'abc` · *review R-12-XT-7*  
  Bison fails at t1 without lexing further: syntax error at or near "1", position 24, not an unterminated-literal lexer error.
- **T-12-038** · reject · `SELECT * FROM t TABLESAMPLE int (1)` · *review R-12-XT-8*  
  A col_name keyword cannot be an unqualified func_name: syntax error at or near "(", position 33. TABLESAMPLE left (1) is accepted.
- **T-12-039** · reject · `SELECT * FROM JSON_TABLE(j, '$' COLUMNS (a jsonb FORMAT JSON ENCODING foo x))` · *review R-12-XT-9*  
  json_format_clause reduces in consistent states right after the encoding name, before x is read: 22023 unrecognized JSON encoding: foo, position 71.
- **T-12-040** · reject · `SELECT * FROM t TABLESAMPLE s.* (1)` · *review R-12-XT-10*  
  func_name ColId indirection contains A_Star, so check_func_name calls parser_yyerror at the '(' lookahead: syntax error at or near "(", position 33.

## Notes

- **N-12-01:** Verification: rule numbers 1871-2043 and all conflict claims were checked against bison 3.8.2 LALR tables of REL_19 gram.y. Every test above (and about 150 more) was run through a table-driven LALR simulation with the parser.c filter applied. Syntax outcomes are confirmed; action-check outcomes were derived by reading the actions, and their timing was confirmed via reduction traces.
- **N-12-02:** Lookahead-filter interplay at ColId positions: FORMAT before JSON (FORMAT_LA), WITHOUT before TIME (WITHOUT_LA), NULLS before FIRST/LAST (NULLS_LA) and WITH before TIME/ORDINALITY (WITH_LA) are not ColId. So `f() AS (format json)`, `AS (without time)` and `FROM t nulls first` fail at that word. opt_ordinality/opt_timezone see only the _LA kinds; JSON wrapper clauses see plain WITH/WITHOUT.
- **N-12-03:** LALR merge quirk: the relation_expr_opt_alias state is shared by UPDATE, DELETE FROM and MERGE INTO, so `DELETE FROM t set` and `MERGE INTO t set USING ...` are rejected at set, and `UPDATE t set SET a = 1` at a. Use AS to alias as set.
- **N-12-04:** Action timing: opt_float and json_table reduce in consistent states (states 3485 and 6537), so their checks run right after ')' before the next token is lexed. The same rule applies to json_format_clause's encoding check (reached from json_table_column_definition and json_value_expr): it runs in consistent states right after the encoding name, before the next token is lexed (T-12-039). The RD must not pre-lex or peek there; a lexer error in the next token must not win. Exception: when the encoding name is a UIDENT (`ENCODING U&"x"`), base_yylex has already lexed the following token while looking for UESCAPE, so a lexer error in that token comes before the 22023 error *(R-14-OC-7, chunk 14)*. The xmltable option and column checks run after exactly one token past the b_expr or option list (default reduction), even when that token is invalid. They run per column, before later columns. *(corrected by R-12-OC-6)*
- **N-12-05:** Locations: YYLLOC_DEFAULT is the first RHS symbol with location >= 0 (empty rule gives -1). json_table @5 is the first token of the path expression. xmltable defel->location is the option's first token. opt_float @2 is the ICONST. Cursor position is the character offset + 1.
- **N-12-06:** Iconst-only slots: array bounds, ARRAY[n], CHAR/VARCHAR/NCHAR(n), TIME/TIMESTAMP(p), INTERVAL(p), SECOND(p) and FLOAT(p). No sign, no expression; literals >= 2^31 lex as FCONST and give a syntax error. BIT(...), NUMERIC/DECIMAL/DEC(...) and GenericType modifiers take a full expr_list. INT/INTEGER/SMALLINT/BIGINT/REAL/BOOLEAN take no modifiers, so `int(4)` errors at '('.
- **N-12-07:** Typename always admits SETOF. raw_parser therefore accepts `1::setof int`, `CAST(x AS setof int)` and `AS (a setof int)`. SimpleTypename-only contexts (CREATE SEQUENCE AS, XMLSERIALIZE AS) reject array suffixes.
- **N-12-08:** Typename continuation tokens are consumed greedily in every context, because none of them can follow a complete Typename: VARYING, PRECISION, YEAR..SECOND, TO, WITH_LA/WITHOUT_LA, '(', '.', '[' and ARRAY. For example `x::interval year` qualifies the type and `x::int year` is a syntax error at year.
- **N-12-09:** Bit/ConstBit and Character/ConstCharacter differ only in typmod defaults: a column BIT/CHAR means length 1, a literal BIT/CHAR is unconstrained. They should share CST nodes and let the semantic layer decide from context.
- **N-12-10:** Cross-chunk helper errors reached through this chunk: relation_expr -> qualified_name -> makeRangeVarFromQualifiedName. For `FROM t.*` or `t[1]` it gives parser_yyerror("syntax error") at the token after the name (end of input if none). For `a.b.c.d` it gives 42601 improper qualified name (too many dotted names): a.b.c.d at @1. The TABLESAMPLE func_name goes through check_func_name the same way. Timing: qualified_name (makeRangeVarFromQualifiedName/check_qualified_name) and func_name (check_func_name) are reduced by default reduction on whatever token follows, even an invalid one, so their errors beat a syntax error at that token (T-12-036, T-12-040). json_format_clause's encoding check runs in consistent states before the next token is lexed (N-12-04). *(corrected by R-12-OC-6)*
- **N-12-11:** table_ref ordering: relation_expr [alias] [TABLESAMPLE ...]; func_table [WITH ORDINALITY] [func_alias_clause]; xmltable/json_table/subquery [opt_alias_clause] (name list only, no coldefs). OVER, FILTER and WITHIN are unreserved, so after a FROM function they parse as aliases (`f() over ()` fails at ')').
- **N-12-12:** Parenthesis rules: `FROM (t)` is invalid but `FROM ONLY (t)` is valid with exactly one paren level. `(join) alias` is allowed only as a table_ref (top level or join operand), never directly inside another paren: `((a JOIN b ON true) j)` fails at ')'. `((a JOIN b ON true))` is valid.
- **N-12-13:** The select continuation after a parenthesised select inside a FROM paren is exactly {UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR} (state 4287). The RD select parser needs an entry point that continues select_no_parens from an already-parsed select_with_parens.
- **N-12-14:** XMLTABLE options compare scanned identifier text (unquoted names are downcased). Quoted "default" and "path" behave as DEFAULT and PATH. Other IDENTs fail only at column reduction. __pg__is_not_null fails earlier, at option reduction. Unreserved keywords cannot be option names (syntax error).
- **N-12-15:** JSON_TABLE path: only an A_Const String passes (plain, E'', $$, U&'' strings, also parenthesised). B''/X'' bit strings, N'' (NCHAR typed literal), numbers, NULL, casts, operators and $n fail with 0A000. Errors raised inside JSON_TABLE (e.g. unrecognized JSON encoding) come first because they reduce earlier.
- **N-12-16:** col_name keywords such as XMLTABLE, JSON_TABLE, COALESCE and VALUES are plain relation names unless the construct-specific '(' follows: `FROM json_table`, `FROM xmltable.x` and `FROM (values v JOIN t ON true)` are accepted, and `FROM values(1)` fails at '('.
- **N-12-17:** CST shape: successive joins are left-deep; a qualified join's right operand may be an unparenthesised join chain; CROSS/NATURAL right operands are single table refs. ParenthesizedJoinedTableSyntax.Alias exists only for the table_ref-level form. WITH_LA, WITHOUT_LA and FORMAT_LA tokens keep their source text (WITH/WITHOUT/FORMAT) for round-tripping.
- **N-12-18:** OptTableFuncElementList allows `CREATE TYPE x AS ()`. TableFuncElementList, name_list, rowsfrom_list, xmltable/json_table column lists and TABLESAMPLE expr_list all require at least 1 element; an empty '()' fails at ')'.
- **N-12-19:** No WARNING/NOTICE ereports exist in lines 13989-15166.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- table_ref (13881, uses joined_table/alias forms; '(' joined_table ')' alias_clause at 13949)
- select_with_parens (13092, via table_ref '(' decision)
- ColId (17930)
- name (17625)
- name_list (17618)
- ColLabel (17953)
- type_function_name (17937)
- attrs (7210)
- qualified_name (17607; makeRangeVarFromQualifiedName/check_qualified_name)
- func_name (17639; check_func_name)
- cursor_name (13027)
- a_expr (15215)
- b_expr (15726)
- c_expr (15791)
- expr_list (16992)
- func_expr_windowless (16074)
- opt_collate_clause (3086)
- xmlexists_argument (16605)
- json_value_expr (17356)
- json_passing_clause_opt (17285)
- json_on_error_clause_opt (17349)
- json_format_clause (17365)
- json_wrapper_behavior (17307)
- json_quotes_clause_opt (17401)
- json_behavior_clause_opt (17338)
- Sconst (17751)
- Iconst (17750)
- JsonType (15179)
- interval_second (15167)
- zone_value (1918; reuses ConstInterval and opt_interval at 1927 and 1944) *(source: review item R-12-OC-4)*
- parse_toplevel (923; MODE_TYPE_NAME Typename at 929) *(source: review item R-12-OC-5)*

## Review items

Every item of the adversarial review ([verify 12](../planning/workflows/gram19-rd-spec/agents/27-verify-12-joined-table.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable. I re-derived it with a separate bison 3.8.2 table-driven simulation, and every decision procedure, precedence claim, LALR state number (1514, 3485, 3510, 4287, 4891, 5361, 5365, 5659, 6441, 6537), test outcome and position, action check and timing claim checked out. The remaining issues are one peek-order hazard in func_alias_clause, an overstated NESTED/PATH claim, two off-by-one precedence line numbers, and a few missing boundary notes (LATERAL '(', TABLESAMPLE method name, zone_value, MODE_TYPE_NAME).

### Refuted decision procedures

#### R-12-REF-1 · func_alias_clause

- **Why:** The procedure says to peek t1 and t2 before deciding. In Bison's state after AS ColId '(' there is no reduction, so a non-ColId t1 (here ICONST 1) is diagnosed at once: syntax error at or near "1", position 24. Bison never asks for t2. An RD that peeks t2 eagerly lexes the unterminated literal and reports 'unterminated quoted string' at position 26 instead. The same applies to an unterminated /\* comment after t1. All the other 2-token lookaheads in the spec (VALUES '(', ROWS FROM, CURRENT OF, XMLNAMESPACES '(', NESTED PATH/SCONST, DOUBLE PRECISION, ConstTypename keyword+next) are safe, because Bison shifts the first token and reads the second anyway.
- **Counterexample:** SELECT \* FROM f() AS x(1 'abc
- **Fixed procedure:** After '(' (with or without the ColId alias) look only at t1. If t1 is not a ColId, take the TableFuncElementList path and report a syntax error at t1. Only when t1 is a ColId, peek t2, which is exactly when Bison reads it: t2 in {',', ')'} means name_list; otherwise TableFuncElementList (ColId Typename [COLLATE any_name] {, ...}). In general the RD lexer must be on-demand and never scan a token that Bison would not have requested.
- **Applied:** DP-12-06. The procedure now looks only at t1 after '(' (a non-ColId t1 is a syntax error at t1) and peeks t2 only when t1 is a ColId, with the problem, lookahead and a new example updated to match; the review's closing rule ('the RD lexer must be on-demand and never scan a token that Bison would not have requested') conflicts with docs/plan.md's eager lexing with RaiseIndex ordering, so its observable part (such a token must neither drive a decision nor have its lexical error reported first) was applied and the conflict is reported.

### Missing decision procedures

- **R-12-MDP-1:** added verbatim as DP-12-27.
- **R-12-MDP-2:** added verbatim as DP-12-28.

### Missing action checks

None.


### Extra tests

R-12-XT-1 … R-12-XT-10 are added verbatim as T-12-031 … T-12-040.

### Other corrections

#### R-12-OC-1

> precedenceUses[0]: %right UMINUS is on line 900, not 899 (899 is COLLATE). SET sits on line 892, the continuation of the %nonassoc IDENT declaration that starts at 891.

- **Applied:** PREC-12-01. The precedence line now gives UMINUS at line 900 and says SET sits on line 892, the continuation of the %nonassoc IDENT declaration that starts at 891.

#### R-12-OC-2

> precedenceUses[3]: %nonassoc UNBOUNDED NESTED is on line 890, not 889. The effect 'a column named nested of type path is impossible' is overstated. Only the unquoted keyword sequence NESTED PATH is forced into the nested-column form. ("nested" path), (nested "path") and (nested pg_catalog.path) are all accepted as a regular column named nested of type path.

- **Applied:** PREC-12-04. NESTED's declaration is now line 890, and the effect now says only the unquoted keyword sequence NESTED PATH is forced into a nested column, while ("nested" path), (nested "path") and (nested pg_catalog.path) are regular columns.

#### R-12-OC-3

> decisionPoints 'join_qual / opt_alias_clause_for_join_using': the parenthetical 'else no alias (caller then fails at that token)' is wrong in general. After USING (...) the next token is often valid (JOIN, CROSS, ',', ')', WHERE, ...). Only a bare ColId fails there.

- **Applied:** DP-12-04. The procedure no longer says the caller then fails at the token after USING (...): that token is often valid (JOIN, CROSS, ',', ')', WHERE, ...), and only a bare ColId fails.

#### R-12-OC-4

> ConstInterval summary and crossRefs omit zone_value (lines 1927 and 1944: SET TIME ZONE INTERVAL Sconst opt_interval and INTERVAL '(' Iconst ')' Sconst). It reuses ConstInterval and opt_interval and adds its own check: 42601 'time zone interval must be HOUR or HOUR TO MINUTE' at @3.

- **Applied:** ConstInterval (summary), Cross-references. The summary now names zone_value (1927, 1944) and its 'time zone interval must be HOUR or HOUR TO MINUTE' check (CHK-01-06), and zone_value was added to the cross-references.

#### R-12-OC-5

> Typename is also the whole body of parse_toplevel's MODE_TYPE_NAME alternative (line 929, raw_parser RAW_PARSE_TYPE_NAME). The RD needs a Typename-only entry point that then requires end of input.

- **Applied:** Typename (summary), Cross-references. The summary now says Typename is the whole body of parse_toplevel's MODE_TYPE_NAME alternative and needs a Typename-only entry point that requires end of input, and parse_toplevel was added to the cross-references; chunk 01 already provides that entry point (TypeNameRootSyntax, N-01-11).

#### R-12-OC-6

> Timing note for cross-chunk helpers reached through this chunk. qualified_name (makeRangeVarFromQualifiedName/check_qualified_name) and func_name (check_func_name) are reduced by default reduction on whatever token follows, even an invalid one, so their errors beat a syntax error at that token. json_format_clause's encoding check (reached from json_table_column_definition and json_value_expr) runs in consistent states before the next token is lexed, so the RD must not peek there either. This is the same rule the spec already states for opt_float and json_table.

- **Applied:** N-12-04, N-12-10. N-12-04 now extends the consistent-state rule to json_format_clause's encoding check, and N-12-10 says qualified_name and func_name are default-reduced on whatever token follows, so their errors beat a syntax error at it.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
