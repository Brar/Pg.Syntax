# Grammar spec, chunk 04: `opt_no_inherit` … `alter_generic_option_elem`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 4](../planning/workflows/gram19-rd-spec/agents/04-spec-4-opt-no-inherit.md) and its adversarial review [verify 4](../planning/workflows/gram19-rd-spec/agents/19-verify-4-opt-no-inherit.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `4a80214270a76316d2967ed1275b969914fa0267`. IDs (`DP-04-nn`, `PREC-04-nn`, `CHK-04-nn`, `T-04-nnn`, `N-04-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **74 nonterminals** (gram.y lines 4487–5620), 29 decision procedures, 3 precedence entries, 4 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `opt_no_inherit`

gram.y 4487 · role: option

- **Summary:** Optional NO INHERIT after column-level NOT NULL and CHECK(...) constraints (ColConstraintElem 4026, 4071).
- **Node mapping:** NoInheritClauseSyntax (NO, INHERIT); optional member of the NotNull/Check column-constraint nodes
- **FIRST:** NO | ε

### `opt_without_overlaps`

gram.y 4491 · role: option

- **Summary:** Optional WITHOUT OVERLAPS after the last key column inside UNIQUE/PRIMARY KEY (...) table constraints (4310, 4345).
- **Node mapping:** WithoutOverlapsSyntax (WITHOUT, OVERLAPS); optional
- **FIRST:** WITHOUT (plain token, never WITHOUT_LA) | ε

### `opt_column_list`

gram.y 4496 · role: list

- **Summary:** Optional non-empty parenthesized column-name list (CTAS/matview targets, REFERENCES, SET NULL/DEFAULT, COPY, privileges, views, publications).
- **Node mapping:** ColumnNameListSyntax ('(' SeparatedSyntaxList\<ColumnNameSyntax> ')'); null when absent
- **FIRST:** '(' | ε

### `columnList`

gram.y 4501 · role: list

- **Summary:** One or more ColId column names separated by commas.
- **Node mapping:** SeparatedSyntaxList\<ColumnNameSyntax>
- **FIRST:** ColId: IDENT | unreserved_keyword | col_name_keyword

### `optionalPeriodName`

gram.y 4506 · role: clause

- **Summary:** Temporal-FK suffix ', PERIOD column' inside FOREIGN KEY (...) and inside the referenced-column list.
- **Node mapping:** PeriodColumnSyntax (',' PERIOD ColumnNameSyntax), owns its comma; optional
- **FIRST:** ',' followed by PERIOD and a ColId | ε

### `opt_column_and_period_list`

gram.y 4511 · role: list

- **Summary:** Optional referenced-column list of a table-level FOREIGN KEY, allowing a trailing PERIOD column.
- **Node mapping:** ColumnAndPeriodListSyntax ('(' SeparatedSyntaxList\<ColumnNameSyntax> PeriodColumnSyntax? ')'); optional
- **FIRST:** '(' | ε

### `columnElem`

gram.y 4516 · role: name

- **Summary:** A single column name.
- **Node mapping:** ColumnNameSyntax (wraps one ColId token)
- **FIRST:** IDENT | unreserved_keyword | col_name_keyword

### `opt_c_include`

gram.y 4522 · role: clause

- **Summary:** Optional INCLUDE (columns) of UNIQUE / PRIMARY KEY / EXCLUDE table constraints.
- **Node mapping:** IncludeColumnsClauseSyntax (INCLUDE, ColumnNameListSyntax); optional
- **FIRST:** INCLUDE | ε

### `key_match`

gram.y 4526 · role: clause

- **Summary:** Optional MATCH FULL | PARTIAL | SIMPLE of FK constraints; PARTIAL is rejected with 0A000 when reduced.
- **Node mapping:** ForeignKeyMatchClauseSyntax (MATCH, FULL|PARTIAL|SIMPLE); optional
- **FIRST:** MATCH | ε

### `ExclusionConstraintList`

gram.y 4548 · role: list

- **Summary:** Comma-separated exclusion elements inside EXCLUDE [USING am] ( ... ).
- **Node mapping:** SeparatedSyntaxList\<ExclusionElementSyntax>
- **FIRST:** FIRST(index_elem): '(' | ColId | type_func_name kw | func_expr_common_subexpr keywords | JSON_OBJECTAGG | JSON_ARRAYAGG

### `ExclusionConstraintElem`

gram.y 4554 · role: other

- **Summary:** index_elem WITH operator, or index_elem WITH OPERATOR(operator) (decoration emitted by ruleutils).
- **Node mapping:** ExclusionElementSyntax (IndexElementSyntax, WITH, ExclusionOperatorSyntax = closed {OperatorNameSyntax | OperatorKeywordFormSyntax(OPERATOR '(' OperatorNameSyntax ')')})
- **FIRST:** same as index_elem

### `OptWhereClause`

gram.y 4565 · role: clause

- **Summary:** Optional WHERE ( a_expr ) with its own mandatory parentheses (EXCLUDE predicate, publication row filter).
- **Node mapping:** ParenthesizedWhereClauseSyntax (WHERE, '(', ExpressionSyntax, ')'); optional
- **FIRST:** WHERE | ε

### `key_actions`

gram.y 4570 · role: list

- **Summary:** Zero to two referential action clauses: ON UPDATE and/or ON DELETE, either order, each kind at most once.
- **Node mapping:** SyntaxList\<ReferentialActionClauseSyntax> (0..2, source order)
- **FIRST:** ON | ε

### `key_update`

gram.y 4621 · role: clause

- **Summary:** ON UPDATE key_action; a SET NULL/SET DEFAULT column list is rejected (0A000 at ON).
- **Node mapping:** ReferentialActionClauseSyntax (ON, UPDATE, ReferentialActionSyntax)
- **FIRST:** ON (then UPDATE)

### `key_delete`

gram.y 4633 · role: clause

- **Summary:** ON DELETE key_action (column list allowed for SET NULL/SET DEFAULT).
- **Node mapping:** ReferentialActionClauseSyntax (ON, DELETE, ReferentialActionSyntax)
- **FIRST:** ON (then DELETE_P)

### `key_action`

gram.y 4639 · role: option

- **Summary:** NO ACTION | RESTRICT | CASCADE | SET NULL [(cols)] | SET DEFAULT [(cols)].
- **Node mapping:** ReferentialActionSyntax (action keyword tokens + optional ColumnNameListSyntax)
- **FIRST:** NO | RESTRICT | CASCADE | SET

### `OptInherit`

gram.y 4682 · role: clause

- **Summary:** Optional INHERITS (qualified_name, ...) of CREATE TABLE / CREATE FOREIGN TABLE.
- **Node mapping:** InheritsClauseSyntax (INHERITS '(' SeparatedSyntaxList\<QualifiedNameSyntax> ')'); optional
- **FIRST:** INHERITS | ε

### `OptPartitionSpec`

gram.y 4687 · role: clause

- **Summary:** Optional PartitionSpec in the CREATE TABLE variants.
- **Node mapping:** inline in CreateTableStatementSyntax as PartitionByClauseSyntax?
- **FIRST:** PARTITION | ε

### `PartitionSpec`

gram.y 4691 · role: clause

- **Summary:** PARTITION BY strategy ( part_params ); strategy ColId checked (list/range/hash, case-insensitive) right after ')'.
- **Node mapping:** PartitionByClauseSyntax (PARTITION, BY, strategy name token, '(' SeparatedSyntaxList\<PartitionElementSyntax> ')')
- **FIRST:** PARTITION

### `part_params`

gram.y 4703 · role: list

- **Summary:** Comma-separated partition key elements.
- **Node mapping:** SeparatedSyntaxList\<PartitionElementSyntax>
- **FIRST:** FIRST(part_elem)

### `part_elem`

gram.y 4707 · role: expression

*Corrected by review item R-04-OC-4.*

- **Summary:** Column, func_expr_windowless expression (function call or special function form), or parenthesized a_expr, each with optional COLLATE and operator class.
- **Node mapping:** PartitionElementSyntax (Key: ExpressionSyntax from the shared hierarchy, restricted at parse time to ColumnNameSyntax, the func_expr_windowless subset or ParenthesizedKeyExpressionSyntax, the same way index_elem does; CollateClauseSyntax?, OperatorClass QualifiedNameSyntax?). A key typed as FunctionCallExpressionSyntax is too narrow: func_expr_windowless also covers func_expr_common_subexpr (CAST, COALESCE, EXTRACT, TRIM, NULLIF, GREATEST/LEAST, POSITION, SUBSTRING, OVERLAY, NORMALIZE, TREAT, XML\*, JSON\*, MERGE_ACTION, the CURRENT_\*/USER value functions, COLLATION FOR and CURRENT_SCHEMA) and json_aggregate_func (JSON_OBJECTAGG and JSON_ARRAYAGG).
- **FIRST:** '(' | ColId | type_func_name kw | CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG CAST (special functions via col_name kw + '(')

### `table_access_method_clause`

gram.y 4742 · role: clause

- **Summary:** Optional USING access_method for CREATE TABLE, CTAS and materialized views.
- **Node mapping:** UsingAccessMethodClauseSyntax (USING, name token); optional
- **FIRST:** USING | ε

### `OptWith`

gram.y 4748 · role: clause

- **Summary:** Optional WITH (reloptions) or legacy WITHOUT OIDS (CREATE TABLE, CTAS).
- **Node mapping:** TableStorageOptionsSyntax closed {WithReloptionsSyntax (WITH ReloptionListSyntax) | WithoutOidsSyntax (WITHOUT OIDS)}; optional
- **FIRST:** WITH | WITHOUT | ε (plain tokens only, never WITH_LA/WITHOUT_LA)

### `OnCommitOption`

gram.y 4754 · role: clause

- **Summary:** Optional ON COMMIT DROP | DELETE ROWS | PRESERVE ROWS.
- **Node mapping:** OnCommitClauseSyntax (ON, COMMIT, DROP | DELETE ROWS | PRESERVE ROWS); optional
- **FIRST:** ON | ε

### `OptTableSpace`

gram.y 4760 · role: clause

- **Summary:** Optional TABLESPACE name.
- **Node mapping:** TablespaceClauseSyntax (TABLESPACE, name token); optional
- **FIRST:** TABLESPACE | ε

### `OptConsTableSpace`

gram.y 4764 · role: clause

- **Summary:** Optional USING INDEX TABLESPACE name of UNIQUE / PRIMARY KEY / EXCLUDE constraints.
- **Node mapping:** IndexTablespaceClauseSyntax (USING, INDEX, TABLESPACE, name token); optional
- **FIRST:** USING | ε

### `ExistingIndex`

gram.y 4768 · role: clause

- **Summary:** USING INDEX name for table UNIQUE/PRIMARY KEY constraints built on an existing index.
- **Node mapping:** UsingIndexClauseSyntax (USING, INDEX, name token)
- **FIRST:** USING

### `CreateStatsStmt`

gram.y 4787 · role: statement

- **Summary:** CREATE STATISTICS [[IF NOT EXISTS] name] [(kinds)] ON stats_params FROM from_list.
- **Node mapping:** CreateStatisticsStatementSyntax
- **FIRST:** CREATE (then STATISTICS)

### `stats_params`

gram.y 4823 · role: list

- **Summary:** Comma-separated statistics targets, terminated by FROM.
- **Node mapping:** SeparatedSyntaxList\<StatisticsElementSyntax>
- **FIRST:** FIRST(stats_param)

### `stats_param`

gram.y 4827 · role: expression

*Corrected by review item R-04-OC-4.*

- **Summary:** Column name, func_expr_windowless expression (function call or special function form), or parenthesized a_expr.
- **Node mapping:** StatisticsElementSyntax (Key: ExpressionSyntax from the shared hierarchy, restricted at parse time to ColumnNameSyntax, the func_expr_windowless subset or ParenthesizedKeyExpressionSyntax, the same way index_elem does). A key typed as FunctionCallExpressionSyntax is too narrow (see part_elem).
- **FIRST:** same as part_elem

### `AlterStatsStmt`

gram.y 4855 · role: statement

- **Summary:** ALTER STATISTICS [IF EXISTS] any_name SET STATISTICS SignedIconst | DEFAULT.
- **Node mapping:** AlterStatisticsStatementSyntax
- **FIRST:** ALTER (then STATISTICS)

### `CreateAsStmt`

gram.y 4886 · role: statement

- **Summary:** CREATE [OptTemp] TABLE [IF NOT EXISTS] create_as_target AS SelectStmt [WITH [NO] DATA].
- **Node mapping:** CreateTableAsStatementSyntax (Query = closed {SelectStatementSyntax | ExecuteQuerySyntax for the ExecuteStmt form at 12397})
- **FIRST:** CREATE

### `create_as_target`

gram.y 4917 · role: clause

- **Summary:** qualified_name [(cols)] [USING am] [WITH (...) | WITHOUT OIDS] [ON COMMIT ...] [TABLESPACE ts], fixed order.
- **Node mapping:** CreateTableAsTargetSyntax
- **FIRST:** ColId (qualified_name)

### `opt_with_data`

gram.y 4933 · role: option

- **Summary:** Optional WITH DATA | WITH NO DATA (CTAS, matview, REFRESH, CTAS ... EXECUTE).
- **Node mapping:** WithDataClauseSyntax (WITH, NO?, DATA); optional
- **FIRST:** WITH (plain) | ε

### `CreateMatViewStmt`

gram.y 4947 · role: statement

- **Summary:** CREATE [UNLOGGED] MATERIALIZED VIEW [IF NOT EXISTS] create_mv_target AS SelectStmt [WITH [NO] DATA].
- **Node mapping:** CreateMaterializedViewStatementSyntax
- **FIRST:** CREATE

### `create_mv_target`

gram.y 4978 · role: clause

- **Summary:** qualified_name [(cols)] [USING am] [WITH (reloptions)] [TABLESPACE ts]; no ON COMMIT, no WITHOUT OIDS.
- **Node mapping:** MaterializedViewTargetSyntax
- **FIRST:** ColId (qualified_name)

### `OptNoLog`

gram.y 4993 · role: option

- **Summary:** Optional UNLOGGED before MATERIALIZED VIEW.
- **Node mapping:** token (UNLOGGED), optional
- **FIRST:** UNLOGGED | ε

### `RefreshMatViewStmt`

gram.y 5005 · role: statement

- **Summary:** REFRESH MATERIALIZED VIEW [CONCURRENTLY] qualified_name [WITH [NO] DATA].
- **Node mapping:** RefreshMaterializedViewStatementSyntax
- **FIRST:** REFRESH

### `CreateSeqStmt`

gram.y 5026 · role: statement

- **Summary:** CREATE [OptTemp] SEQUENCE [IF NOT EXISTS] qualified_name [SeqOptElem ...]; also allowed as a CREATE SCHEMA element.
- **Node mapping:** CreateSequenceStatementSyntax
- **FIRST:** CREATE

### `AlterSeqStmt`

gram.y 5051 · role: statement

- **Summary:** ALTER SEQUENCE [IF EXISTS] qualified_name SeqOptElem+; competes with AlterTableStmt, RENAME and SET SCHEMA forms.
- **Node mapping:** AlterSequenceStatementSyntax
- **FIRST:** ALTER

### `OptSeqOptList`

gram.y 5073 · role: list

- **Summary:** Zero or more sequence options (CREATE SEQUENCE).
- **Node mapping:** SyntaxList\<SequenceOptionSyntax> (possibly empty)
- **FIRST:** FIRST(SeqOptElem) | ε

### `OptParenthesizedSeqOptList`

gram.y 5077 · role: list

- **Summary:** Optional ( SeqOptElem+ ) after GENERATED ... AS IDENTITY.
- **Node mapping:** SequenceOptionListSyntax ('(' SyntaxList\<SequenceOptionSyntax> ')'); optional
- **FIRST:** '(' | ε

### `SeqOptList`

gram.y 5081 · role: list

- **Summary:** One or more sequence options without separators.
- **Node mapping:** SyntaxList\<SequenceOptionSyntax> (>= 1)
- **FIRST:** FIRST(SeqOptElem)

### `SeqOptElem`

gram.y 5085 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** AS type, CACHE/INCREMENT [BY]/MAXVALUE/MINVALUE/START [WITH]/RESTART [[WITH] n], [NO] CYCLE, NO MAX/MINVALUE, OWNED BY, SEQUENCE NAME, [UN]LOGGED.
- **Node mapping:** SequenceOptionSyntax closed {SequenceAsTypeOptionSyntax, SequenceValueOptionSyntax, SequenceFlagOptionSyntax, SequenceOwnedByOptionSyntax, SequenceNameOptionSyntax, SequenceRestartOptionSyntax}
- **FIRST:** AS CACHE CYCLE NO INCREMENT LOGGED MAXVALUE MINVALUE OWNED SEQUENCE START RESTART UNLOGGED

### `opt_by`

gram.y 5151 · role: other

- **Summary:** Optional noise word BY after INCREMENT.
- **Node mapping:** token (BY), optional; inline in SequenceValueOptionSyntax
- **FIRST:** BY | ε

### `NumericOnly`

gram.y 5155 · role: expression

- **Summary:** Optionally signed numeric literal: [+|-] FCONST, or SignedIconst ([+|-] ICONST).
- **Node mapping:** SignedNumericLiteralSyntax (sign token?, ICONST|FCONST token)
- **FIRST:** ICONST | FCONST | '+' | '-'

### `NumericOnly_list`

gram.y 5168 · role: list

- **Summary:** Comma-separated NumericOnly (GRANT/REVOKE ... ON LARGE OBJECT list).
- **Node mapping:** SeparatedSyntaxList\<SignedNumericLiteralSyntax>
- **FIRST:** ICONST | FCONST | '+' | '-'

### `CreatePLangStmt`

gram.y 5180 · role: statement

- **Summary:** CREATE [OR REPLACE] [TRUSTED] [PROCEDURAL] LANGUAGE name [HANDLER h [INLINE i] [VALIDATOR v | NO VALIDATOR]].
- **Node mapping:** CreateLanguageStatementSyntax (handler part optional)
- **FIRST:** CREATE

### `opt_trusted`

gram.y 5212 · role: option

- **Summary:** Optional TRUSTED.
- **Node mapping:** token (TRUSTED), optional
- **FIRST:** TRUSTED | ε

### `handler_name`

gram.y 5221 · role: name

- **Summary:** Function name name {'.' ColLabel}; plain func_name is avoided because of reduce/reduce conflicts.
- **Node mapping:** QualifiedNameSyntax (ColId token, then '.' + ColLabel parts)
- **FIRST:** IDENT | unreserved_keyword | col_name_keyword

### `opt_inline_handler`

gram.y 5226 · role: clause

- **Summary:** Optional INLINE handler_name.
- **Node mapping:** InlineHandlerClauseSyntax (INLINE, QualifiedNameSyntax); optional
- **FIRST:** INLINE_P | ε

### `validator_clause`

gram.y 5231 · role: clause

- **Summary:** VALIDATOR handler_name | NO VALIDATOR.
- **Node mapping:** ValidatorClauseSyntax (NO?, VALIDATOR, QualifiedNameSyntax?)
- **FIRST:** VALIDATOR | NO

### `opt_validator`

gram.y 5236 · role: clause

- **Summary:** Optional validator_clause.
- **Node mapping:** ValidatorClauseSyntax?, optional
- **FIRST:** VALIDATOR | NO | ε

### `opt_procedural`

gram.y 5241 · role: option

- **Summary:** Optional noise word PROCEDURAL (also used by drop_type_name and ALTER LANGUAGE).
- **Node mapping:** token (PROCEDURAL), optional
- **FIRST:** PROCEDURAL | ε

### `CreateTableSpaceStmt`

gram.y 5253 · role: statement

- **Summary:** CREATE TABLESPACE name [OWNER role] LOCATION 'dir' [WITH (options)].
- **Node mapping:** CreateTablespaceStatementSyntax
- **FIRST:** CREATE

### `OptTableSpaceOwner`

gram.y 5265 · role: clause

- **Summary:** Optional OWNER RoleSpec.
- **Node mapping:** OwnerClauseSyntax (OWNER, RoleSpecSyntax); optional
- **FIRST:** OWNER | ε

### `DropTableSpaceStmt`

gram.y 5279 · role: statement

- **Summary:** DROP TABLESPACE [IF EXISTS] name; exactly one name, no CASCADE/RESTRICT.
- **Node mapping:** DropTablespaceStatementSyntax
- **FIRST:** DROP

### `CreateExtensionStmt`

gram.y 5305 · role: statement

- **Summary:** CREATE EXTENSION [IF NOT EXISTS] name [WITH] {SCHEMA s | VERSION v | FROM v | CASCADE}\*.
- **Node mapping:** CreateExtensionStatementSyntax
- **FIRST:** CREATE

### `create_extension_opt_list`

gram.y 5325 · role: list

- **Summary:** Zero or more CREATE EXTENSION options, any order, repeats allowed.
- **Node mapping:** SyntaxList\<CreateExtensionOptionSyntax>
- **FIRST:** SCHEMA | VERSION_P | FROM | CASCADE | ε

### `create_extension_opt_item`

gram.y 5332 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** SCHEMA name | VERSION NonReservedWord_or_Sconst | FROM ... (0A000 error) | CASCADE.
- **Node mapping:** CreateExtensionOptionSyntax closed {Schema, Version, From, Cascade}
- **FIRST:** SCHEMA | VERSION_P | FROM | CASCADE

### `AlterExtensionStmt`

gram.y 5360 · role: statement

- **Summary:** ALTER EXTENSION name UPDATE [TO version]\*.
- **Node mapping:** AlterExtensionUpdateStatementSyntax
- **FIRST:** ALTER

### `alter_extension_opt_list`

gram.y 5370 · role: list

- **Summary:** Zero or more TO version items.
- **Node mapping:** SyntaxList\<ExtensionUpdateToOptionSyntax>
- **FIRST:** TO | ε

### `alter_extension_opt_item`

gram.y 5377 · role: option

- **Summary:** TO NonReservedWord_or_Sconst.
- **Node mapping:** ExtensionUpdateToOptionSyntax (TO, version token)
- **FIRST:** TO

### `AlterExtensionContentsStmt`

gram.y 5390 · role: statement

- **Summary:** ALTER EXTENSION name ADD|DROP member object, 13 object-kind forms.
- **Node mapping:** AlterExtensionAddDropStatementSyntax (ADD|DROP token, ObjectReferenceSyntax closed hierarchy)
- **FIRST:** ALTER

### `CreateFdwStmt`

gram.y 5530 · role: statement

- **Summary:** CREATE FOREIGN DATA WRAPPER name [fdw_option ...] [OPTIONS (...)].
- **Node mapping:** CreateForeignDataWrapperStatementSyntax
- **FIRST:** CREATE

### `fdw_option`

gram.y 5541 · role: option

- **Summary:** HANDLER|VALIDATOR|CONNECTION handler_name, or NO HANDLER|VALIDATOR|CONNECTION.
- **Node mapping:** FdwFunctionOptionSyntax (NO?, kind token, QualifiedNameSyntax?)
- **FIRST:** HANDLER | NO | VALIDATOR | CONNECTION

### `fdw_options`

gram.y 5550 · role: list

- **Summary:** One or more fdw_option, no separators.
- **Node mapping:** SyntaxList\<FdwFunctionOptionSyntax> (>= 1)
- **FIRST:** HANDLER | NO | VALIDATOR | CONNECTION

### `opt_fdw_options`

gram.y 5555 · role: list

- **Summary:** Zero or more fdw_option.
- **Node mapping:** SyntaxList\<FdwFunctionOptionSyntax> (possibly empty)
- **FIRST:** HANDLER | NO | VALIDATOR | CONNECTION | ε

### `AlterFdwStmt`

gram.y 5567 · role: statement

- **Summary:** ALTER FOREIGN DATA WRAPPER name fdw_option\* OPTIONS(...), or name fdw_option+ without OPTIONS.
- **Node mapping:** AlterForeignDataWrapperStatementSyntax (SyntaxList\<FdwFunctionOptionSyntax>, AlterGenericOptionsClauseSyntax?)
- **FIRST:** ALTER

### `create_generic_options`

gram.y 5588 · role: clause

- **Summary:** Optional OPTIONS (name 'value', ...).
- **Node mapping:** GenericOptionsClauseSyntax (OPTIONS '(' SeparatedSyntaxList\<GenericOptionSyntax> ')'); optional
- **FIRST:** OPTIONS | ε

### `generic_option_list`

gram.y 5593 · role: list

- **Summary:** Comma-separated ColLabel Sconst pairs.
- **Node mapping:** SeparatedSyntaxList\<GenericOptionSyntax>
- **FIRST:** ColLabel: IDENT | any keyword (never \*_LA)

### `alter_generic_options`

gram.y 5605 · role: clause

- **Summary:** Mandatory OPTIONS ( alter_generic_option_list ).
- **Node mapping:** AlterGenericOptionsClauseSyntax (OPTIONS '(' SeparatedSyntaxList\<AlterGenericOptionSyntax> ')')
- **FIRST:** OPTIONS

### `alter_generic_option_list`

gram.y 5609 · role: list

- **Summary:** Comma-separated alter_generic_option_elem.
- **Node mapping:** SeparatedSyntaxList\<AlterGenericOptionSyntax>
- **FIRST:** ColLabel (incl. SET, ADD_P, DROP)

### `alter_generic_option_elem`

gram.y 5620 · role: option

- **Summary:** name 'v' | SET name 'v' | ADD name 'v' | DROP name; SET/ADD/DROP directly followed by a string are option names.
- **Node mapping:** AlterGenericOptionSyntax (action token? SET|ADD|DROP, name token, value SCONST?)
- **FIRST:** ColLabel (incl. SET, ADD_P, DROP)

## Decision procedures

### DP-04-01 · CreateAsStmt / create_as_target vs CreateStmt (3692) vs ExecuteStmt CTAS (12397) · gram.y 4887

- **Problem:** After CREATE OptTemp TABLE [IF NOT EXISTS] qualified_name both CreateStmt and create_as_target are live (LALR state 1930: shift '(' OF PARTITION, default-reduce empty opt_column_list). The '(' is shared by '(' OptTableElementList ')' and opt_column_list; Bison decides only after the first ColId (state 3985: reduce columnElem on ',' or ')', else shift into Typename).
- **Lookahead:** LL(3) when t0=='(' else LL(1)
- **Procedure:** If parsing a CREATE SCHEMA element (schema_stmt 1637), only CreateStmt is possible. Otherwise: t0=='(' -> if t1 is ColIdTok (IDENT|unreserved|col_name, incl. EXCLUDE) and t2 in {',' , ')'} -> CTAS column list; else (incl. t1==')') -> CreateStmt element list. t0 in {OF, PARTITION} -> CreateStmt. Any other t0 -> CTAS target: parse USING / WITH|WITHOUT / ON COMMIT / TABLESPACE in that order, then require AS (the first token fitting none is the syntax-error token, same as Bison after its default reductions). After AS: EXECUTE -> ExecuteStmt CTAS form; else SelectStmt (SELECT, VALUES, TABLE, WITH, WITH_LA, '(').
- **Examples:**
  - CREATE TABLE t (a, b) AS SELECT 1, 2
  - CREATE TABLE t (a, b int) -> syntax error at "int"
  - CREATE TABLE t () AS SELECT 1 -> syntax error at "AS"

### DP-04-02 · IF [NOT] EXISTS vs object named 'if' (CreateStatsStmt, CreateAsStmt, CreateMatViewStmt, CreateSeqStmt, CreateExtensionStmt, AlterSeqStmt, AlterStatsStmt, DropTableSpaceStmt) · gram.y 4801

- **Problem:** IF_P is unreserved and can start the name; Bison shifts IF_P and decides on the next token (e.g. state 1128: reduce IF_P->unreserved_keyword on ON '(' '.', shift NOT; state 1928 similar for CREATE TABLE).
- **Lookahead:** LL(2)
- **Procedure:** CREATE forms: t0==IF_P && t1==NOT -> IF NOT EXISTS (then EXISTS required, else error at that token; the name is mandatory afterwards); otherwise IF is the first ColId of the name. ALTER SEQUENCE / ALTER STATISTICS / DROP TABLESPACE: t0==IF_P && t1==EXISTS -> IF EXISTS, else name. NOT here is plain NOT (the filter only makes NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR).
- **Examples:**
  - CREATE STATISTICS if ON a, b FROM t (statistics named if)
  - CREATE STATISTICS IF NOT EXISTS ON a FROM t -> syntax error at "ON"
  - DROP TABLESPACE IF EXISTS -> syntax error at end of input

### DP-04-03 · CREATE dispatch: OptTemp vs OptNoLog vs opt_or_replace/opt_trusted/opt_procedural · gram.y 4948

- **Problem:** UNLOGGED belongs to OptTemp (TABLE/SEQUENCE/VIEW/RECURSIVE) and to OptNoLog (MATERIALIZED); LALR state 712 reduces UNLOGGED by lookahead. OR REPLACE / TRUSTED / PROCEDURAL are optional prefixes of LANGUAGE.
- **Lookahead:** LL(2)
- **Procedure:** After CREATE: UNLOGGED+MATERIALIZED or MATERIALIZED -> CreateMatViewStmt. TEMP|TEMPORARY|LOCAL (TEMP|TEMPORARY)|GLOBAL (TEMP|TEMPORARY)|UNLOGGED -> OptTemp (emit the GLOBAL WARNING right after TEMP/TEMPORARY), then require TABLE|SEQUENCE|VIEW|RECURSIVE (MATERIALIZED -> syntax error at MATERIALIZED). [OR REPLACE] then TRUSTED|PROCEDURAL|LANGUAGE -> CreatePLangStmt. STATISTICS -> CreateStatsStmt; TABLESPACE -> CreateTableSpaceStmt; EXTENSION -> CreateExtensionStmt; FOREIGN+DATA -> CreateFdwStmt (FOREIGN+TABLE -> foreign table, other chunk).
- **Examples:**
  - CREATE UNLOGGED MATERIALIZED VIEW mv AS SELECT 1
  - CREATE TEMP MATERIALIZED VIEW mv AS SELECT 1 -> syntax error at "MATERIALIZED"
  - CREATE TRUSTED FUNCTION f -> syntax error at "FUNCTION"

### DP-04-04 · part_elem / stats_param / index_elem (in ExclusionConstraintElem): head classification · gram.y 4707

*Corrected by review item R-04-REF-1.*

- **Problem:** ColId vs func_expr_windowless vs '(' a_expr ')' share leading tokens: IDENT/unreserved are both ColId and type_function_name (state 237 reduces to type_function_name only on '(' or SCONST); col_name keywords are ColId but start special functions with '('; '.'/'[' after a ColId continue a func_name (states 6210, 3962); type_func_name keywords can only start a function.
- **Lookahead:** LL(2)
- **Procedure:** t0=='(' -> parenthesized element (next DP). t0 in {IDENT, unreserved}: t1=='(' -> func_application; t1 in {'.','['} -> func_name = ColId indirection, then '(' required (else syntax error at that token; a '\*'/subscript indirection gives 'syntax error' at the token after it via check_func_name, even if it is '('); otherwise ColId element. t0 col_name_keyword: t1=='(' and t0 in {COALESCE EXTRACT GREATEST LEAST NORMALIZE NULLIF OVERLAY POSITION SUBSTRING TREAT TRIM XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON JSON_ARRAY JSON_OBJECT JSON_SCALAR JSON_SERIALIZE JSON_QUERY JSON_EXISTS JSON_VALUE MERGE_ACTION JSON_ARRAYAGG JSON_OBJECTAGG} -> that special form; t1 in {'.','['} -> func_name indirection; else ColId element (so 'int(' fails at '('). t0 type_func_name_keyword: COLLATION+FOR -> COLLATION FOR (...); CURRENT_SCHEMA without '(' -> SQL value function; otherwise commit to func_application and require '(' (error at t1). t0 in {CURRENT_DATE CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG} -> bare; {CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP} -> optional '(' Iconst ')'; CAST -> CAST(...). Else syntax error at t0. There is no WITHIN/FILTER/OVER special case: FILTER, OVER, WITHIN, IGNORE and RESPECT are unreserved keywords, so they are ColIdTok. After any head (ColId, function, or '(' a_expr ')'): stats_param: the next token must be ',' or FROM, otherwise syntax error at that token (WITHIN, FILTER, OVER, '::', '[' and COLLATE all fail here). part_elem: [COLLATE any_name]; then, if the next token is a ColIdTok (IDENT, unreserved or col_name keyword, including FILTER, OVER, WITHIN, IGNORE, RESPECT, and NULLS when not followed by FIRST/LAST), parse it as the opclass any_name; then require ',' or ')'. index_elem: [COLLATE any_name]; optional opclass any_name (same ColIdTok rule), optionally followed by '(' reloption_list ')' with ColLabel names; [ASC|DESC]; [NULLS_LA FIRST|LAST]; then plain WITH. Directly after a head, only tokens that are neither a ColIdTok nor a suffix keyword fail immediately ('::', '[', GROUP, other reserved words).
- **Examples:**
  - PARTITION BY RANGE (lower(a), coalesce, current_user, operator(a))
  - CREATE STATISTICS s ON a.b FROM t -> syntax error at "FROM"
  - PARTITION BY RANGE (left) -> syntax error at ")"
  - `CREATE STATISTICS s ON f(a) OVER () FROM t` -> syntax error at "OVER" (29): stats_param has no opclass suffix
  - `CREATE TABLE p (a int) PARTITION BY RANGE (f(a) OVER ())` -> syntax error at "(" (54), not at OVER (49): OVER is the opclass name
  - `CREATE TABLE t (a int, EXCLUDE (f(a) OVER (w) WITH =))` -> accepted: in index_elem OVER is the opclass and (w) its reloption list

### DP-04-05 · parenthesized element '(' a_expr ')' (part_elem 4729, stats_param 4839, index_elem, OptWhereClause 4565) · gram.y 4729

- **Problem:** The '(' is the element's own token, not the start of a c_expr/select_with_parens: the inner a_expr cannot start with SELECT, and only the element suffix may follow ')'. Routing the '(' through the generic expression parser would accept too much.
- **Lookahead:** LL(1)
- **Procedure:** Consume '(' explicitly, ParseAExpr(), require ')'. Then: part_elem -> [COLLATE any_name] [opclass any_name] then ',' or ')'; index_elem -> index_elem_options then WITH; stats_param -> ',' or FROM; OptWhereClause -> done. '((SELECT 1))' is valid because the inner paren is a select_with_parens.
- **Examples:**
  - CREATE STATISTICS s ON (SELECT 1) FROM t -> syntax error at "SELECT"
  - PARTITION BY RANGE ((a) + 1) -> syntax error at "+"
  - EXCLUDE (a WITH =) WHERE (SELECT true) -> syntax error at "SELECT"; WHERE ((SELECT true)) accepted

### DP-04-06 · optionalPeriodName vs next columnElem (FOREIGN KEY 4399, opt_column_and_period_list 4512) · gram.y 4506

- **Problem:** PERIOD is unreserved: after ',' it can be a column name or start ', PERIOD col'. Bison shifts PERIOD and decides on the following token (state 5711: reduce PERIOD->ColId on ',' or ')', shift ColId tokens, default-reduce otherwise).
- **Lookahead:** LL(3) from ','
- **Procedure:** Only in FOREIGN KEY (...) and REFERENCES t (...) of table constraints: on ',' with t1==PERIOD and t2 in ColIdTok -> PeriodColumnSyntax, then ')' required; otherwise ',' columnElem. In every other columnList PERIOD is an ordinary ColId (', PERIOD b' fails at b). The first list element is always a columnElem.
- **Examples:**
  - FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y)
  - FOREIGN KEY (a, period) REFERENCES p (column named period)
  - FOREIGN KEY (a, PERIOD b, c) -> syntax error at the second ","

### DP-04-07 · opt_without_overlaps after columnList (UNIQUE 4310, PRIMARY KEY 4345) · gram.y 4491

- **Problem:** WITHOUT is unreserved (ColId) and may also start WITHOUT OVERLAPS after a key column.
- **Lookahead:** LL(1) on filtered tokens
- **Procedure:** First element is always columnElem (a leading WITHOUT is a column name). After each element: ',' -> next element; plain WITHOUT -> require OVERLAPS then ')'; ')' -> end. WITHOUT_LA (WITHOUT before TIME) is neither a ColId nor this clause -> syntax error at it.
- **Examples:**
  - UNIQUE (a, b WITHOUT OVERLAPS)
  - PRIMARY KEY (a WITHOUT OVERLAPS, b) -> syntax error at ","
  - UNIQUE (without overlaps) -> syntax error at "overlaps"

### DP-04-08 · key_actions · gram.y 4570

- **Problem:** Both clauses start with ON; order is free, each kind at most once; Bison shifts ON before seeing UPDATE/DELETE (state 6019: shift ON, default reduce key_actions).
- **Lookahead:** LL(2)
- **Procedure:** seenU=seenD=false; while t0==ON and !(seenU&&seenD): t1==UPDATE && !seenU -> key_update; t1==DELETE_P && !seenD -> key_delete; else syntax error at t1. After both clauses stop; a further ON is a syntax error at that ON (no caller continues with ON). Run the key_update column-list check right after its key_action.
- **Examples:**
  - REFERENCES p ON DELETE SET NULL (a) ON UPDATE CASCADE
  - ... ON DELETE CASCADE ON DELETE CASCADE -> syntax error at second "DELETE"
  - ... ON DELETE CASCADE ON UPDATE CASCADE ON DELETE CASCADE -> syntax error at third "ON"; REFERENCES p ON COMMIT -> error at "COMMIT"

### DP-04-09 · key_action / key_match · gram.y 4639

- **Problem:** Multi-token alternatives sharing first tokens (NO ACTION; SET NULL|DEFAULT [cols]; MATCH FULL|PARTIAL|SIMPLE).
- **Lookahead:** LL(1)
- **Procedure:** NO -> require ACTION. SET -> NULL_P or DEFAULT, then optional '(' columnList ')' ('(' never follows a key_action otherwise; state 6405). MATCH -> FULL | PARTIAL (emit 0A000 at MATCH immediately) | SIMPLE. Any other token after NO/SET/MATCH -> syntax error at it.
- **Examples:**
  - REFERENCES p MATCH SIMPLE ON DELETE NO ACTION
  - REFERENCES p ON DELETE SET DEFAULT (a, b)
  - REFERENCES p MATCH PARTIAL x -> 0A000 at MATCH before any syntax error

### DP-04-10 · ExclusionConstraintElem · gram.y 4554

- **Problem:** OPERATOR is unreserved: after WITH it is either the OPERATOR(op) decoration or a schema name in any_operator (state 5706: shift '(' else reduce to ColId).
- **Lookahead:** LL(2)
- **Procedure:** Require plain WITH (WITH_LA, produced when the next token is TIME or ORDINALITY, is a syntax error at WITH). Then t0==OPERATOR && t1=='(' -> OPERATOR '(' any_operator ')'; else any_operator: all_Op token (Op, + - \* / % ^ \< > = \<= >= \<>) or ColIdTok '.' any_operator (OPERATOR counts as ColId).
- **Examples:**
  - EXCLUDE USING gist (c WITH &&)
  - EXCLUDE (c WITH OPERATOR(pg_catalog.=))
  - EXCLUDE (c WITH time.=) -> syntax error at "WITH"

### DP-04-11 · OptWith (CreateStmt tail, create_as_target) / opt_reloptions (create_mv_target) · gram.y 4748

- **Problem:** WITH/WITHOUT introduce different continuations; matview targets only allow WITH (reloptions).
- **Lookahead:** LL(1)
- **Procedure:** OptWith: plain WITH -> '(' reloption_list ')' required; plain WITHOUT -> OIDS required; else empty. create_mv_target: only WITH '(' ...; WITHOUT is a syntax error. WITH_LA/WITHOUT_LA never match.
- **Examples:**
  - CREATE TABLE t (a int) WITH OIDS -> syntax error at "OIDS"
  - CREATE TABLE t WITHOUT OIDS AS SELECT 1
  - CREATE MATERIALIZED VIEW mv WITHOUT OIDS AS SELECT 1 -> syntax error at "WITHOUT"

### DP-04-12 · opt_with_data (after SelectStmt in CTAS/matview) · gram.y 4933

- **Problem:** Optional WITH [NO] DATA after a query; the expression grammar may itself consume a WITH after IS [NOT] JSON (precedence-resolved shift, states 3420/4229).
- **Lookahead:** LL(2)
- **Procedure:** After the query: plain WITH -> DATA | NO DATA required, else syntax error at that token. Inside the query the a_expr parser must, directly after IS [NOT] JSON [VALUE|ARRAY|OBJECT|SCALAR], always consume WITH/WITHOUT as WITH|WITHOUT UNIQUE [KEYS]; hence '... IS JSON WITH DATA' fails at DATA.
- **Examples:**
  - CREATE TABLE t AS SELECT 1 WITH NO DATA
  - CREATE TABLE t AS SELECT '{}' IS JSON WITH DATA -> syntax error at "DATA"
  - CREATE MATERIALIZED VIEW mv AS SELECT 1 WITH CHECK OPTION -> syntax error at "CHECK"

### DP-04-13 · CreateStatsStmt optional parts · gram.y 4787

- **Problem:** Name, IF NOT EXISTS and the kinds list are optional and precede ON.
- **Lookahead:** LL(2)
- **Procedure:** After STATISTICS: IF+NOT -> IF NOT EXISTS any_name (name mandatory); ColIdTok -> any_name; then optional '(' name_list ')'; then ON; stats_params (',' separated; FROM is reserved so it always terminates); FROM from_list; statement end.
- **Examples:**
  - CREATE STATISTICS (dependencies) ON a, b FROM t
  - CREATE STATISTICS ON (a + b) FROM t
  - CREATE STATISTICS s ON a FROM t WHERE x -> syntax error at "WHERE"

### DP-04-14 · AlterStatsStmt vs RenameStmt (10034) / AlterObjectSchemaStmt (10328) / AlterOwnerStmt (10677) · gram.y 4855

- **Problem:** All start with ALTER STATISTICS any_name; SET is shared by SET STATISTICS and SET SCHEMA.
- **Lookahead:** LL(2)
- **Procedure:** After any_name: SET+STATISTICS -> AlterStatsStmt (SignedIconst | DEFAULT; FCONST incl. int32-overflowing integers is an error); SET+SCHEMA -> set schema; RENAME / OWNER -> other statements. After IF EXISTS any_name only SET STATISTICS is valid.
- **Examples:**
  - ALTER STATISTICS s SET STATISTICS -1
  - ALTER STATISTICS IF EXISTS s RENAME TO x -> syntax error at "RENAME"
  - ALTER STATISTICS s SET STATISTICS 1.5 -> syntax error at "1.5"

### DP-04-15 · AlterSeqStmt vs AlterTableStmt (2284) / RenameStmt (9745) / AlterObjectSchemaStmt (10378) · gram.y 5051

- **Problem:** After ALTER SEQUENCE [IF EXISTS] qualified_name (state 1025) SeqOptElem and alter_table_cmd starters overlap on NO (state 1670: NO CYCLE|MAXVALUE|MINVALUE vs NO INHERIT|FORCE).
- **Lookahead:** LL(2)
- **Procedure:** t0 in {AS CACHE CYCLE INCREMENT LOGGED MAXVALUE MINVALUE OWNED SEQUENCE START RESTART UNLOGGED} -> AlterSeqStmt; t0==NO: t1 in {CYCLE MAXVALUE MINVALUE} -> AlterSeqStmt, t1 in {INHERIT FORCE} -> AlterTableStmt, else syntax error at t1; RENAME -> RenameStmt; SET+SCHEMA -> AlterObjectSchemaStmt; other alter_table_cmd starters (ADD_P ALTER CLUSTER DISABLE_P DROP ENABLE_P FORCE INHERIT NOT OF OPTIONS OWNER REPLICA RESET SET VALIDATE) -> AlterTableStmt; else error at t0. Once committed, SeqOptList has no commas and alter_table_cmds no SeqOptElem.
- **Examples:**
  - ALTER SEQUENCE s NO MAXVALUE RESTART
  - ALTER SEQUENCE s NO FOO -> syntax error at "FOO"
  - ALTER SEQUENCE s RESTART, OWNER TO x -> syntax error at ","

### DP-04-16 · SeqOptElem · gram.y 5085

- **Problem:** NO-prefixed alternatives; RESTART with optional [WITH] value (state 1673); optional noise words BY/WITH; AS SimpleTypename boundary.
- **Lookahead:** LL(2)
- **Procedure:** Inside SeqOptList, NO must be followed by CYCLE|MAXVALUE|MINVALUE (error at t1 otherwise). RESTART: t1 in {WITH, WITH_LA, ICONST, FCONST, '+', '-'} -> RESTART [WITH] NumericOnly, else bare RESTART. INCREMENT [BY] NumericOnly; START [WITH|WITH_LA] NumericOnly. AS SimpleTypename: no array bounds, never absorbs a following option keyword. OWNED BY any_name; SEQUENCE NAME any_name.
- **Examples:**
  - CREATE SEQUENCE s RESTART 5 RESTART
  - ALTER SEQUENCE s CYCLE NO INHERIT x -> syntax error at "INHERIT"
  - CREATE SEQUENCE s AS integer[] -> syntax error at "["

### DP-04-17 · NumericOnly · gram.y 5155

*Corrected by review item R-04-OC-5.*

- **Problem:** '+'/'-' are shared by the FCONST and SignedIconst alternatives. In def_arg (6645) and operator_def_arg (10504) a leading '+'/'-' also competes with qual_all_Op/all_Op, so NumericOnly must not assume that a sign always starts a number: there the caller decides before entering NumericOnly (def_arg: chunk 05, DP-05-25).
- **Lookahead:** LL(2)
- **Procedure:** Optional '+' or '-', then FCONST -> float literal, ICONST -> integer literal; anything else after a sign -> syntax error at it. Integers overflowing int32 arrive as FCONST from the lexer.
- **Examples:**
  - CREATE SEQUENCE s INCREMENT BY -1 MINVALUE -10 MAXVALUE 10.5 START WITH +1
  - MAXVALUE -9223372036854775808 (FCONST)
  - CREATE SEQUENCE s CACHE - -> syntax error at end of input

### DP-04-18 · CreatePLangStmt alt1 vs alt2, handler_name · gram.y 5197

- **Problem:** Both alternatives share CREATE ... LANGUAGE name; alt2 continues with HANDLER (state 4024: reduce alt1 on $end/';', shift HANDLER).
- **Lookahead:** LL(2)
- **Procedure:** After LANGUAGE name: HANDLER -> handler_name (ColId {'.' ColLabel}), then optional INLINE handler_name, then optional VALIDATOR handler_name | NO VALIDATOR (NO must be followed by VALIDATOR); fixed order. Else statement end.
- **Examples:**
  - CREATE LANGUAGE plpgsql
  - CREATE OR REPLACE TRUSTED PROCEDURAL LANGUAGE l HANDLER h INLINE i NO VALIDATOR
  - CREATE LANGUAGE l HANDLER h VALIDATOR v INLINE i -> syntax error at "INLINE"

### DP-04-19 · CreateTableSpaceStmt / OptTableSpaceOwner · gram.y 5253

- **Problem:** Optional OWNER before mandatory LOCATION.
- **Lookahead:** LL(1)
- **Procedure:** After name (single ColId): OWNER -> RoleSpec; then LOCATION Sconst (SCONST only); then optional WITH reloptions.
- **Examples:**
  - CREATE TABLESPACE ts OWNER CURRENT_USER LOCATION '/x' WITH (seq_page_cost = 1)
  - CREATE TABLESPACE owner OWNER u LOCATION ''
  - CREATE TABLESPACE ts LOCATION x -> syntax error at "x"

### DP-04-20 · CreateExtensionStmt option list · gram.y 5305

- **Problem:** Optional WITH followed by an unordered, repeatable, possibly empty item list.
- **Lookahead:** LL(1)
- **Procedure:** After name: optional WITH or WITH_LA (opt_with); then loop on SCHEMA name | VERSION_P NonReservedWord_or_Sconst | FROM NonReservedWord_or_Sconst (emit 0A000 at FROM right after its argument) | CASCADE; stop on any other token.
- **Examples:**
  - CREATE EXTENSION foo WITH
  - CREATE EXTENSION foo FROM bar baz -> 0A000 at FROM
  - CREATE EXTENSION foo VERSION 1.0 -> syntax error at "1.0"

### DP-04-21 · ALTER EXTENSION dispatch and AlterExtensionContentsStmt object kinds · gram.y 5390

- **Problem:** UPDATE / ADD|DROP / SET SCHEMA share ALTER EXTENSION name (state 972); within ADD|DROP, OPERATOR CLASS/FAMILY vs operator_with_argtypes whose any_operator may start with a schema named class/family/operator (state 3632); FOREIGN TABLE vs FOREIGN DATA WRAPPER.
- **Lookahead:** LL(3)
- **Procedure:** After name: UPDATE -> AlterExtensionStmt (loop TO NonReservedWord_or_Sconst); ADD_P|DROP -> contents; SET -> SET SCHEMA (other chunk). Object kind: OPERATOR: t1 in {CLASS, FAMILY} and t2 != '.' -> OPERATOR CLASS|FAMILY any_name USING name, else operator_with_argtypes; FOREIGN: t1==TABLE -> any_name, t1==DATA -> DATA WRAPPER name; MATERIALIZED VIEW, TEXT SEARCH {PARSER|DICTIONARY|TEMPLATE|CONFIGURATION}, ACCESS METHOD, EVENT TRIGGER, [PROCEDURAL] LANGUAGE are fixed sequences; object_type_name kinds take a single name, object_type_any_name kinds take any_name.
- **Examples:**
  - ALTER EXTENSION e ADD OPERATOR class.+ (int4, int4)
  - ALTER EXTENSION e DROP OPERATOR CLASS c USING btree
  - ALTER EXTENSION e ADD SCHEMA a.b -> syntax error at "."

### DP-04-22 · fdw_option · gram.y 5541

- **Problem:** Three alternatives start with NO.
- **Lookahead:** LL(2)
- **Procedure:** NO -> t1 must be HANDLER | VALIDATOR | CONNECTION, else syntax error at t1; HANDLER|VALIDATOR|CONNECTION -> handler_name.
- **Examples:**
  - CREATE FOREIGN DATA WRAPPER w NO HANDLER CONNECTION pg_catalog.c VALIDATOR v
  - ALTER FOREIGN DATA WRAPPER w NO OPTIONS (a 'b') -> syntax error at "OPTIONS"

### DP-04-23 · AlterFdwStmt alt1 vs alt2 vs RenameStmt/AlterOwnerStmt · gram.y 5567

- **Problem:** OPTIONS is mandatory only when no fdw_option is present (state 2829: default-reduce empty opt_fdw_options; shift CONNECTION HANDLER NO OWNER RENAME VALIDATOR).
- **Lookahead:** LL(1)
- **Procedure:** After name: RENAME/OWNER -> other statements. Parse fdw_option\*; then OPTIONS -> alter_generic_options; else if >= 1 fdw_option -> done (alt2); else syntax error at the current token.
- **Examples:**
  - ALTER FOREIGN DATA WRAPPER w NO VALIDATOR
  - ALTER FOREIGN DATA WRAPPER w HANDLER h OPTIONS (a 'b')
  - ALTER FOREIGN DATA WRAPPER w -> syntax error at end of input

### DP-04-24 · alter_generic_option_elem · gram.y 5620

*Corrected by review item R-05-OC-9.*

- **Problem:** SET, ADD_P and DROP are also ColLabels (option names). States 3710 (DROP .) and 3711 (SET .) default-reduce the keyword to unreserved_keyword on every token they do not shift; they do not reduce only when the next token is SCONST. The RD procedure still reports errors at the same token.
- **Lookahead:** LL(2)
- **Procedure:** t0 in {SET, ADD_P, DROP} && t1==SCONST -> plain option named set/add/drop; t0 in {SET, ADD_P} -> action + ColLabel SCONST; t0==DROP -> DROP ColLabel (no value); else plain ColLabel SCONST. ColLabel = IDENT or any keyword (never \*_LA).
- **Examples:**
  - OPTIONS (SET 'x', ADD a 'b', DROP c, SET d 'e')
  - OPTIONS (DROP a 'b') -> syntax error at "'b'"
  - OPTIONS (SET) -> syntax error at ")"

### DP-04-25 · optional clause order (CreateStmt tail, create_as_target, create_mv_target) · gram.y 4917

- **Problem:** Several optional clauses, each recognized by its first token, in a fixed order.
- **Lookahead:** LL(1)
- **Procedure:** Try each optional clause once in grammar order; a clause token appearing after a later clause is a syntax error at that token (Bison default-reduces the empty clauses and errors at the same token).
- **Examples:**
  - CREATE TABLE t (a int) USING heap PARTITION BY RANGE (a) -> syntax error at "PARTITION"
  - CREATE TABLE t TABLESPACE x USING heap AS SELECT 1 -> syntax error at "USING"
  - CREATE MATERIALIZED VIEW mv ON COMMIT DROP AS SELECT 1 -> syntax error at "ON"

### DP-04-26 · PartitionSpec / part_elem suffix · gram.y 4691

- **Problem:** Strategy is any ColId; after a ColId head, COLLATE, opclass ColId, '.', '[' and ',' / ')' must be told apart (state 6210).
- **Lookahead:** LL(1)
- **Procedure:** PARTITION BY ColIdTok '(' part_params ')' then strategy check. After a ColId head: COLLATE any_name (optional), then ColIdTok -> opclass any_name (optional), then ',' or ')'. '.'/'[' right after the head mean func_name (DP head classification). After a function or parenthesized head: same COLLATE/opclass suffix.
- **Examples:**
  - PARTITION BY LIST (a COLLATE "C" text_pattern_ops)
  - PARTITION BY RANGE (a int4_ops COLLATE "C") -> syntax error at "COLLATE"
  - PARTITION BY RANGE (a.b) -> syntax error at ")"

### DP-04-27 · opt_no_inherit · gram.y 4487

- **Problem:** NO after NOT NULL / CHECK(...) in a column constraint; no other ColQualList item starts with NO.
- **Lookahead:** LL(1)
- **Procedure:** After NOT NULL or CHECK (...) in ColConstraintElem: NO -> require INHERIT. A second NO INHERIT is a syntax error at that NO.
- **Examples:**
  - a int NOT NULL NO INHERIT CHECK (a > 0) NO INHERIT
  - a int NOT NULL NO INHERIT NO INHERIT -> syntax error at second "NO"

### DP-04-28 · OptConsTableSpace vs ExistingIndex · gram.y 4768

- **Problem:** Both start with USING INDEX, but in different positions; TABLESPACE is unreserved and can be an index name.
- **Lookahead:** LL(1)
- **Procedure:** Directly after UNIQUE / PRIMARY KEY of a table constraint: USING -> ExistingIndex (USING INDEX name, name may be 'tablespace'). After the column list / opt_definition (or in column constraints): USING must be USING INDEX TABLESPACE name.
- **Examples:**
  - PRIMARY KEY USING INDEX tablespace
  - UNIQUE (a) USING INDEX TABLESPACE ts
  - UNIQUE (a) USING INDEX foo -> syntax error at "foo"

### DP-04-29 · ExclusionConstraintElem: suffix between the index_elem head and WITH (index_elem_options, 8410) · gram.y 4554

*Source: added from review item R-04-MDP-1.*

- **Problem:** The spec only says 'index_elem -> index_elem_options then WITH'. Before WITH: any ColId token after the head is the opclass, even FILTER, OVER, WITHIN, or NULLS when not followed by FIRST/LAST. '(' after an opclass starts opclass reloptions, whose option names are ColLabels. NULLS before FIRST/LAST is the NULLS_LA ordering. ASC/DESC must follow the opclass, never precede it.
- **Procedure:** After the head: [COLLATE any_name]; if ColIdTok, parse the opclass any_name, then if '(' parse reloptions '(' reloption_list ')' (ColLabel ['=' def_arg] | ColLabel '.' ColLabel ['=' def_arg]); then [ASC|DESC]; then [NULLS_LA (FIRST|LAST)]; then require plain WITH (WITH_LA is a syntax error at WITH). Simulated against the REL_19 tables:
  - EXCLUDE (c nulls WITH =): accepted, opclass 'nulls'.
  - EXCLUDE (c NULLS FIRST WITH =): accepted.
  - EXCLUDE (c COLLATE "C" text_ops (p = 1) ASC WITH =): accepted.
  - EXCLUDE (c over WITH =): accepted.
  - CREATE TABLE t (c int, EXCLUDE (c ASC text_ops WITH =)): syntax error at "text_ops" (39).

## Precedence

### PREC-04-01 · gram.y 4487

- **Rule:** all rules of lines 4487-5640 (bison rules 567-750)
- **Precedence:** none (no %prec in the chunk)
- **Effect:** bison 3.8.2 --report=solved on REL_19 gram.y: none of the 1455 precedence-resolved conflicts has a reduce rule from this chunk. All alternatives here are separated by plain LALR(1) lookahead; the IDENT-level %nonassoc of WITH, WITHOUT, SET, PARTITION, RANGE and %left OPERATOR never fires inside these rules.

### PREC-04-02 · gram.y 17450

- **Rule:** json_key_uniqueness_constraint_opt: /\*EMPTY\*/ %prec UNBOUNDED, reduced after a_expr IS [NOT] json_predicate_type_constraint (15664; LALR states 3420/4229)
- **Precedence:** UNBOUNDED \< WITH, WITHOUT: shift
- **Effect:** WITH right after IS [NOT] JSON[...] is always taken as WITH UNIQUE [KEYS], so opt_with_data (4933) cannot follow a CTAS/matview query that ends in such a predicate: 'AS SELECT x IS JSON WITH DATA' fails at DATA, 'WITH NO DATA' at NO. Parenthesizing the predicate avoids it.

### PREC-04-03 · gram.y 16958

- **Rule:** qual_Op: OPERATOR '(' any_operator ')' vs unreserved_keyword: OPERATOR (bison rule 2707), a_expr operand position (state 1342)
- **Precedence:** OPERATOR \< '(': shift
- **Effect:** Inside the parenthesized a_expr of part_elem/stats_param/index_elem/OptWhereClause, 'OPERATOR(' always starts a qualified prefix operator, never a function named operator: PARTITION BY RANGE ((operator(a))) fails at ')'. At an element head (outside the parens) no qual_Op item exists, so PARTITION BY RANGE (operator(a)) is a function call and is accepted.

## Action checks

### CHK-04-01 · key_match · gram.y 4532

- **Message:** `MATCH PARTIAL not yet implemented`
- **SQLSTATE:** `0A000`
- **Position:** @1: start of the MATCH token
- **Condition:** Alternative MATCH PARTIAL (4530). Reduced in consistent state 6015 right after PARTIAL, without reading a lookahead, so it precedes any syntax or lexer error in later tokens.

### CHK-04-02 · key_update · gram.y 4624

- **Message:** `a column list with SET NULL is only supported for ON DELETE actions | a column list with SET DEFAULT is only supported for ON DELETE actions (%s = 'SET NULL' if action is SET NULL else 'SET DEFAULT')`
- **SQLSTATE:** `0A000`
- **Position:** @1: start of the ON token of the ON UPDATE clause
- **Condition:** key_action has a non-empty column list (SET NULL (cols) / SET DEFAULT (cols)) under ON UPDATE. The opt_column_list, key_action and key_update reductions all happen in consistent states (3230, 6456, 6320), so the error fires immediately after the closing ')'.

### CHK-04-03 · PartitionSpec (helper parsePartitionStrategy, 19860) · gram.y 4695

*Corrected by review item R-04-OC-6.*

- **Message:** `unrecognized partitioning strategy "%s" (%s = the ColId value after the lexer's truncation to 63 bytes, quoted or not: unquoted identifiers downcased (ASCII letters only), quoted ones verbatim, keywords in lowercase)`
- **SQLSTATE:** `22023`
- **Position:** @3: start of the strategy ColId token
- **Condition:** pg_strcasecmp(value, 'list'/'range'/'hash') all non-zero (so quoted "LIST" or "Range" pass). Raised when PartitionSpec reduces in consistent state 6332, i.e. right after the closing ')' of part_params: after any syntax error inside the parentheses, before anything that follows. A strategy identifier longer than NAMEDATALEN-1 (63 bytes), quoted or not, is truncated by the lexer first, with NOTICE 42622 'identifier "..." will be truncated to "..."', and the 22023 message shows the truncated value.

### CHK-04-04 · create_extension_opt_item · gram.y 5343

*Corrected by review item R-04-OC-2.*

- **Message:** `CREATE EXTENSION ... FROM is no longer supported`
- **SQLSTATE:** `0A000`
- **Position:** @1: start of the FROM token
- **Condition:** Alternative FROM NonReservedWord_or_Sconst (5341). Reductions of NonReservedWord_or_Sconst (state 1158) and the item (state 4611) are consistent, so the error fires right after the FROM argument, before Bison reads the next token. The parser.c exception of N-04-02 applies when the FROM argument is one of the tokens listed there: after `nulls`, or a U& literal without UESCAPE, the filter has already lexed the next token, so a lexer error there comes first (T-04-034). With UESCAPE the token after the escape string is not lexed and the 0A000 wins (T-04-035).

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

### NW-04-01 · none · gram.y 4487

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** No WARNING/NOTICE-level ereport occurs in the actions of lines 4487-5640.

### NW-04-02 · WARNING · gram.y 3835

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** GLOBAL is deprecated in temporary table creation (cross-chunk OptTemp action, reached via CreateAsStmt/CreateSeqStmt here). Position @1 = GLOBAL token. OptTemp: GLOBAL TEMP|TEMPORARY reduces in a consistent state right after TEMP/TEMPORARY, so the WARNING is emitted before any later syntax error, e.g. CREATE GLOBAL TEMP MATERIALIZED VIEW ... warns and then fails at MATERIALIZED.

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-04-001** · reject · `CREATE TABLE t (a, b int)`  
  syntax error at or near "int" (42601, position 22): '(' ColId ',' commits to the CTAS column list (state 3985), so a type cannot follow.
- **T-04-002** · reject · `CREATE TABLE t () AS SELECT 1`  
  syntax error at or near "AS" (position 19): empty () is only a CreateStmt element list; the CTAS column list must be non-empty.
- **T-04-003** · accept · `CREATE TABLE t (a, b) WITH (fillfactor = 70) AS SELECT 1, 2 WITH NO DATA`  
  CTAS with column list, OptWith reloptions and WITH NO DATA.
- **T-04-004** · reject · `CREATE SCHEMA s CREATE TABLE t (a, b)`  
  syntax error at or near "," (position 34): CreateAsStmt is not a schema_stmt, so after '(' a only a column definition is possible.
- **T-04-005** · reject · `CREATE TABLE t AS SELECT '{}' IS JSON WITH DATA`  
  syntax error at or near "DATA" (position 44): WITH after IS JSON is shifted as WITH UNIQUE [KEYS] (EMPTY %prec UNBOUNDED \< WITH).
- **T-04-006** · accept · `CREATE TABLE t AS SELECT ('{}' IS JSON) WITH DATA`  
  The parenthesis closes the IS JSON predicate, so WITH DATA is opt_with_data.
- **T-04-007** · reject · `CREATE STATISTICS s ON a.b FROM t`  
  syntax error at or near "FROM" (position 28): ColId '.' can only continue a func_name, which needs '('.
- **T-04-008** · reject · `CREATE STATISTICS s ON (SELECT 1) FROM t`  
  syntax error at or near "SELECT" (position 25): the '(' belongs to stats_param '(' a_expr ')' and a_expr cannot start with SELECT.
- **T-04-009** · accept · `CREATE STATISTICS if ON a, b FROM t`  
  IF not followed by NOT is the statistics name 'if'.
- **T-04-010** · reject · `CREATE TABLE p (a int) PARTITION BY RANGE ((a) + 1)`  
  syntax error at or near "+" (position 48): part_elem '(' a_expr ')' may only be followed by COLLATE, an opclass, ',' or ')'.
- **T-04-011** · accept · `CREATE TABLE p (a int) PARTITION BY "LIST" (a)`  
  parsePartitionStrategy uses pg_strcasecmp, so quoted "LIST" matches list.
- **T-04-012** · reject · `CREATE TABLE p (a int) PARTITION BY foo (a) garbage`  
  ERROR 22023 'unrecognized partitioning strategy "foo"' at position 37, raised when PartitionSpec reduces right after ')', before the syntax error at "garbage".
- **T-04-013** · accept · `CREATE TABLE f (a int, b daterange, FOREIGN KEY (a, PERIOD b) REFERENCES p (x, PERIOD y))`  
  optionalPeriodName on both sides: ', PERIOD ColId'.
- **T-04-014** · accept · `CREATE TABLE f (a int, period int, FOREIGN KEY (a, period) REFERENCES p)`  
  PERIOD followed by ')' reduces to a ColId column name (state 5711); PERIOD is also usable as a column definition name.
- **T-04-015** · reject · `CREATE TABLE f (a int REFERENCES p MATCH PARTIAL garbage)`  
  ERROR 0A000 'MATCH PARTIAL not yet implemented' at position 36 (MATCH); fires before the syntax error at "garbage".
- **T-04-016** · reject · `CREATE TABLE f (a int REFERENCES p ON UPDATE SET NULL (a) ON DELETE CASCADE)`  
  ERROR 0A000 'a column list with SET NULL is only supported for ON DELETE actions' at position 36 (the ON of ON UPDATE).
- **T-04-017** · reject · `CREATE TABLE f (a int REFERENCES p ON DELETE CASCADE ON DELETE CASCADE)`  
  syntax error at or near "DELETE" (position 57): after key_delete only ON UPDATE may follow; the second ON is shifted, the error is at the second DELETE.
- **T-04-018** · accept · `CREATE TABLE f (a int REFERENCES p ON DELETE SET DEFAULT (a) ON UPDATE CASCADE)`  
  Column list allowed for ON DELETE; delete-then-update order is allowed.
- **T-04-019** · reject · `ALTER SEQUENCE s NO FOO`  
  syntax error at or near "FOO" (position 21): after NO only CYCLE/MAXVALUE/MINVALUE (AlterSeqStmt) or INHERIT/FORCE (AlterTableStmt) are possible (state 1670).
- **T-04-020** · accept · `ALTER SEQUENCE IF EXISTS s NO CYCLE RESTART WITH 5 OWNED BY NONE`  
  AlterSeqStmt; NONE is a col_name keyword and valid as any_name.
- **T-04-021** · reject · `CREATE SEQUENCE s AS integer[]`  
  syntax error at or near "[" (position 29): SeqOptElem takes SimpleTypename, which has no array bounds.
- **T-04-022** · accept · `CREATE EXTENSION foo WITH`  
  opt_with followed by an empty create_extension_opt_list.
- **T-04-023** · reject · `CREATE EXTENSION foo FROM bar baz`  
  ERROR 0A000 'CREATE EXTENSION ... FROM is no longer supported' at position 22 (FROM); raised before the syntax error at "baz".
- **T-04-024** · accept · `ALTER EXTENSION e ADD OPERATOR class.+ (int4, int4)`  
  CLASS followed by '.' is a schema name in any_operator, not OPERATOR CLASS.
- **T-04-025** · accept · `ALTER FOREIGN DATA WRAPPER w OPTIONS (SET 'x', ADD a 'b', DROP c, SET d 'e')`  
  SET directly followed by a string is an option named set; the other items are SET/ADD/DROP actions.
- **T-04-026** · reject · `ALTER FOREIGN DATA WRAPPER w OPTIONS (DROP a 'b')`  
  syntax error at or near "'b'" (position 46): DROP takes only an option name.
- **T-04-027** · reject · `CREATE TABLE t (a int) WITH OIDS`  
  syntax error at or near "OIDS" (position 29): OptWith WITH requires '(' reloptions; only WITHOUT OIDS remains.
- **T-04-028** · reject · `CREATE GLOBAL TEMP MATERIALIZED VIEW mv AS SELECT 1`  
  WARNING 'GLOBAL is deprecated in temporary table creation' (position 8) is emitted first, then syntax error at or near "MATERIALIZED" (position 20): only UNLOGGED may precede MATERIALIZED.
- **T-04-029** · reject · `CREATE TABLE t (c int, EXCLUDE (c WITH time.=))`  
  syntax error at or near "WITH" (position 35): the filter turns WITH before TIME into WITH_LA, which ExclusionConstraintElem does not accept.
- **T-04-030** · reject · `CREATE TABLE t (a int, UNIQUE (without overlaps))`  
  syntax error at or near "overlaps" (position 40): the first list element is always a columnElem (named without); OVERLAPS cannot follow a column.
- **T-04-031** · reject · `CREATE TABLE p (a int) PARTITION BY RANGE (f(a) OVER ())` · *review R-04-XT-1*  
  syntax error at or near "(" at position 54. OVER is unreserved and becomes the opclass name after the function head, so the error is not at OVER.
- **T-04-032** · accept · `CREATE TABLE t (a int, EXCLUDE (f(a) OVER (w) WITH =))` · *review R-04-XT-2*  
  In index_elem, OVER is the opclass any_name and (w) is its reloption list, so raw_parser accepts the statement.
- **T-04-033** · reject · `CREATE TABLE t (a int, EXCLUDE (f(a) FILTER (WHERE true) WITH =))` · *review R-04-XT-3*  
  syntax error at or near "true" at position 52. FILTER is the opclass, '(' starts the opclass reloptions, and WHERE is accepted as a ColLabel option name.
- **T-04-034** · reject · `CREATE EXTENSION foo FROM nulls 'abc` · *review R-04-XT-4*  
  ERROR 42601 'unterminated quoted string at or near "'abc"' at position 33. The filter lexes the token after NULLS before the FROM item is reduced, so this lexer error comes before the 0A000.
- **T-04-035** · reject · `CREATE EXTENSION foo FROM U&'x' UESCAPE '!' 'abc` · *review R-04-XT-5*  
  ERROR 0A000 'CREATE EXTENSION ... FROM is no longer supported' at position 22. With UESCAPE, parser.c consumes three tokens and clears its lookahead, so 'abc has not been lexed when the item reduces in a consistent state.
- **T-04-036** · reject · `CREATE TABLE p (a int) PARTITION BY RANGE (a.*(b))` · *review R-04-XT-6*  
  check_func_name raises 'syntax error at or near "("' at position 47 when func_name (ColId with '.\*' indirection) is reduced on lookahead '('. Bison's tables alone would accept this input.
- **T-04-037** · reject · `ALTER EXTENSION e ADD OPERATOR + (int4) 'abc` · *review R-04-XT-7*  
  ERROR 42601 'missing argument' (HINT 'Use NONE to denote the missing argument of a unary operator.') at position 39, the ')'. oper_argtypes reduces in a consistent state, so this comes before the lexer error.
- **T-04-038** · reject · `CREATE SEQUENCE s AS float(0)` · *review R-04-XT-8*  
  ERROR 22023 'precision for type float must be at least 1 bit' at position 28, the Iconst. This is the opt_float action, reached through SeqOptElem AS SimpleTypename.
- **T-04-039** · reject · `ALTER STATISTICS s SET STATISTICS -2147483648` · *review R-04-XT-9*  
  syntax error at or near "2147483648" at position 36. 2147483648 overflows int32, so the lexer returns FCONST, and SignedIconst has no '-' FCONST alternative.
- **T-04-040** · reject · `CREATE TABLE t (a int, PRIMARY KEY USING INDEX TABLESPACE ts)` · *review R-04-XT-10*  
  syntax error at or near "ts" at position 59. Directly after PRIMARY KEY, USING INDEX is ExistingIndex, and TABLESPACE is taken as the index name.

## Notes

- **N-04-01:** Token classes on filtered kinds: ColIdTok = IDENT | unreserved_keyword | col_name_keyword; ColLabelTok = IDENT | any keyword. NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA belong to no category. WITH/WITHOUT-introduced clauses here (OptWith, opt_with_data, ExclusionConstraintElem, opt_without_overlaps) accept only the plain tokens; only opt_with (CREATE EXTENSION, START/RESTART) also accepts WITH_LA.
- **N-04-02:** Action-error timing: all four checks reduce in consistent LALR states, so Bison raises them before reading the next token. The RD parser must emit them as soon as the construct's last token is consumed, before peeking or lexing further; a later syntax or lexer error must not win. Exception inherited from parser.c: if that last token is NOT/NULLS/WITH/WITHOUT/FORMAT, or UIDENT/USCONST without UESCAPE, the filter has already lexed the next token, so a lexer error there comes first. With U&'..' UESCAPE 'c', parser.c consumes all three tokens and sets have_lookahead = false, so the token after the escape string has not been lexed and the action error wins (`CREATE EXTENSION foo FROM U&'x' UESCAPE '!' 'abc` gives 0A000 at 22). Errors raised while the U& argument itself is filtered always come first: 'UESCAPE must be followed by a simple string literal', 'invalid Unicode escape character', and str_udeescape errors. *(corrected by R-04-OC-2)*
- **N-04-03:** The grammar accepts duplicate or conflicting items in SeqOptList, create_extension_opt_list, alter_extension_opt_list, fdw_options and generic option lists, in any order. 'conflicting or redundant options' errors come from later stages; the parser must not raise them.
- **N-04-04:** CreateAsStmt is not a schema_stmt (1637) but CreateSeqStmt is. Inside CREATE SCHEMA, 'CREATE TABLE t (a, b)' fails at ','. A schema CreateSeqStmt's option list can be followed by the next element: CREATE and GRANT are in the lookahead of SeqOptElem: RESTART (state 1673).
- **N-04-05:** parsePartitionStrategy compares the ColId value case-insensitively. Unquoted list/RANGE/Hash and quoted "LIST"/"Range" are accepted. The message shows the value: unquoted identifiers downcased (for multibyte encodings, ASCII letters only), quoted ones verbatim for names of up to 63 bytes, keywords in lowercase. Example: PARTITION BY int (a) gives 'unrecognized partitioning strategy "int"'. Identifiers longer than NAMEDATALEN-1 (63 bytes), quoted or not, are truncated by the lexer before parsePartitionStrategy runs. The lexer first emits NOTICE 42622 'identifier "..." will be truncated to "..."', and the 22023 message then shows the truncated value. *(corrected by R-04-OC-6)*
- **N-04-06:** Without HANDLER, CREATE [OR REPLACE] [TRUSTED] [PROCEDURAL] LANGUAGE name builds a CreateExtensionStmt (OR REPLACE becomes if_not_exists; TRUSTED is ignored). The CST should still be a single CreateLanguageStatementSyntax with an optional handler part.
- **N-04-07:** Fixed clause orders (an out-of-order clause is a syntax error at its first token):
  - CreateStmt tail: INHERITS, PARTITION BY, USING, WITH(...)/WITHOUT OIDS, ON COMMIT, TABLESPACE.
  - CTAS target: (cols), USING, WITH/WITHOUT OIDS, ON COMMIT, TABLESPACE, AS.
  - Matview target: (cols), USING, WITH(...), TABLESPACE, AS.
  - CREATE LANGUAGE: HANDLER, INLINE, VALIDATOR.
  - CREATE TABLESPACE: OWNER, LOCATION, WITH.
  - UNIQUE/PK: (cols [WITHOUT OVERLAPS]), INCLUDE, WITH, USING INDEX TABLESPACE, attributes. EXCLUDE adds WHERE (...) before the attributes.
- **N-04-08:** Cross-chunk errors reachable from this chunk: *(corrected by R-04-OC-2, R-04-OC-3)*
  - qualified_name (17607) accepts '[..]' and '.\*' indirection. check_qualified_name then gives 'syntax error' at the token after the name; makeRangeVarFromQualifiedName gives 42601 'improper qualified name (too many dotted names): a.b.c.d' at the name start.
  - func_name (17639) check_func_name gives 'syntax error' at the token after a subscripted or starred name, even when that token is '('.
  - RoleSpec (17800) raises 42939 'role name "none" is reserved' at the role token immediately, also for quoted "none" (e.g. CREATE TABLESPACE t OWNER none LOCATION '/x'). The parser.c exception of N-04-02 applies: after `U&"none"` without UESCAPE the filter has already lexed the next token, so a lexer error there comes first.
  - oper_argtypes (9234), via ALTER EXTENSION ... ADD/DROP OPERATOR op (type): 42601 'missing argument' with HINT 'Use NONE to denote the missing argument of a unary operator.' at @3, the ')'. It reduces in a consistent state, so it fires before the next token is lexed.
  - aggr_arg (8768), via ... AGGREGATE agg(OUT int): 0A000 'aggregates cannot have output arguments' at @1. It is raised after the following ',' / ')' / ORDER has been read, unless the type ends in %TYPE or ARRAY [ Iconst ], which end in consistent states (chunk 06, CHK-06-06).
  - makeOrderedSetArgs (19292), via AGGREGATE agg(VARIADIC t ORDER BY ...) with a non-matching ordered argument: 0A000 'an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type' at the first ordered argument's location.
  - opt_float (14902), via SeqOptElem AS SimpleTypename and every Typename in AlterExtensionContentsStmt (DOMAIN, TYPE, CAST, TRANSFORM FOR): 22023 'precision for type float must be at least 1 bit' or '... must be less than 54 bits' at @2, the Iconst. It reduces in a consistent state.
  - function_with_argtypes' own 'ColId indirection' alternative (8614) calls check_func_name for FUNCTION/PROCEDURE/ROUTINE members. Example: `ALTER EXTENSION e ADD FUNCTION a.*` gives 'syntax error at end of input'.
- **N-04-09:** Element heads (part_elem, stats_param, index_elem) are not a_expr positions. 'operator(a)' and 'left(a)' are function calls there; 'a::text' and 'f(a)[1]' are syntax errors at '::' and '[' in all three contexts, and 'a COLLATE x' (in stats) at 'COLLATE'. 'f(a) OVER ()' is a syntax error at OVER only for stats_param. In part_elem, OVER, FILTER and WITHIN (all unreserved) become the opclass, so `PARTITION BY RANGE (f(a) OVER ())` fails at '(' (54). In index_elem the opclass may carry '(' reloptions: `EXCLUDE (f(a) OVER () WITH =)` fails at ')' (44), and `EXCLUDE (f(a) OVER (w) WITH =)` is accepted. Only inside the element's own parentheses do full a_expr rules apply. *(corrected by R-04-OC-1)*
- **N-04-10:** CTAS details: the target column list holds names only and must be non-empty. ON COMMIT is accepted syntactically for non-temp tables. The AS body may start with SELECT, VALUES, TABLE, WITH, WITH_LA (a CTE named time/ordinality), '(' or EXECUTE (ExecuteStmt form, 12397, which reuses create_as_target and opt_with_data).
- **N-04-11:** Bare forms the grammar accepts: CREATE EXTENSION x WITH; ALTER EXTENSION x UPDATE; ALTER EXTENSION x UPDATE TO '1' TO '2'; CREATE FOREIGN DATA WRAPPER w; CREATE STATISTICS ON a FROM t; CREATE STATISTICS (kinds) ON ...; CREATE SEQUENCE s RESTART 5 RESTART.
- **N-04-12:** SignedIconst-only positions (ALTER STATISTICS ... SET STATISTICS) reject FCONST. That includes integers that overflow int32, which the lexer returns as FCONST. NumericOnly accepts both.
- **N-04-13:** CST ownership:
  - PeriodColumnSyntax owns its leading ','.
  - key_actions keeps source order; the semantic update/delete slots do not depend on order.
  - NumericOnly's sign is part of the literal node, not a unary expression.
  - handler_name and any_name are dotted names whose later parts are ColLabels.
  - Generic option names are single ColLabel tokens (any keyword, including reserved ones).
  - OptNoLog, opt_trusted, opt_procedural and opt_by are optional tokens.
- **N-04-14:** Callers outside the chunk: *(corrected by R-04-OC-5)*
  - CreateStmt (3692): OptInherit .. OptTableSpace.
  - ColConstraintElem (4025): opt_no_inherit, opt_column_list, key_match, key_actions, OptConsTableSpace, OptParenthesizedSeqOptList.
  - ConstraintElem (4282): columnList, opt_without_overlaps, opt_c_include, OptConsTableSpace, ExistingIndex, ExclusionConstraintList, OptWhereClause, optionalPeriodName, opt_column_and_period_list; its FOREIGN KEY alternative (4399-4400) also uses key_match and key_actions.
  - CreateForeignTableStmt (5754, 5775): OptInherit.
  - IndexStmt (8331, 8363): OptTableSpace.
  - alter_identity_column_option (3180): SET SeqOptElem.
  - alter_table_cmd ALTER COLUMN ... ADD GENERATED ... AS IDENTITY (2620): OptParenthesizedSeqOptList.
  - CREATE [OR REPLACE] RECURSIVE VIEW (11554, 11573): columnList.
  - CreateAmStmt (6073): handler_name.
  - columnDef and foreign server/table/user-mapping/import statements: create_generic_options.
  - alter_table_cmd and ALTER SERVER/USER MAPPING: alter_generic_options.
  - privilege_target: NumericOnly_list.
  - NumericOnly is also used by utility_option_arg (1190), var_value (1888), zone_value (1952), copy_generic_opt_arg (3661), def_arg (6645), COST/ROWS (8915/8919), operator_def_arg (10504), createdb_opt_item (11646) and the LARGE OBJECT forms (7402/7515/10596). In def_arg and operator_def_arg a leading '+'/'-' competes with qual_all_Op/all_Op, so the NumericOnly entry must not assume that a sign always starts a number.
  - COPY, privilege, ViewStmt and publications: opt_column_list / OptWhereClause. PublicationObjSpec uses opt_column_list followed by OptWhereClause in four forms (10819-10879).
- **N-04-15:** Verification: all syntax-level outcomes in decisionPoints and tests were checked by simulating Bison's REL_19 LALR tables (bison 3.8.2, --report=states,lookaheads on the git-show gram.y) over hand-tokenized inputs. Cited state numbers refer to that report. Action-error outcomes follow from the consistent-state analysis.
- **N-04-16:** Error token text: 'at or near' prints the offending token's source text. Quoted identifiers and strings keep their quotes, keywords appear as typed, and \*_LA tokens show the original word. At end of input the message is 'syntax error at end of input', with the cursor at the end of the string.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- ColId (17930)
- name (17625)
- any_name (7206)
- attrs (7210; attr_name = ColLabel 17953)
- qualified_name (17607; makeRangeVarFromQualifiedName / check_qualified_name)
- qualified_name_list (17595)
- opt_qualified_name (1138)
- opt_collate (8472)
- index_elem (8444) / index_elem_options (8410)
- any_operator (9251)
- a_expr (15215)
- func_expr_windowless (16074) -> func_application (15928), func_expr_common_subexpr (16083), json_aggregate_func (17491), func_name (17639, check_func_name)
- reloptions (3139)
- opt_reloptions (3143)
- opt_name_list (12268)
- from_list (13873)
- set_statistics_value (3206)
- OptTemp (3829; GLOBAL WARNING at 3835/3842)
- SelectStmt (13088)
- opt_concurrently (1143)
- SimpleTypename (14774)
- SignedIconst (17753)
- opt_with (1228; accepts WITH and WITH_LA)
- opt_or_replace (8559)
- Sconst (17751)
- RoleSpec (17800; 'none' reserved check)
- NonReservedWord_or_Sconst (1963)
- add_drop (1556)
- object_type_name (7175) / drop_type_name (7183)
- object_type_any_name (7153)
- aggregate_with_argtypes (8834)
- Typename (14729)
- function_with_argtypes (8579)
- operator_with_argtypes (9264)
- generic_option_elem (5641)
- generic_option_name (5648; ColLabel)

## Review items

Every item of the adversarial review ([verify 4](../planning/workflows/gram19-rd-spec/agents/19-verify-4-opt-no-inherit.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable. I simulated the REL_19 Bison 3.8.2 tables with the parser.c token filter and lazy lexing, and they reproduce all 30 tests, every decision-point example, all four in-chunk action checks (including their consistent-state timing) and the precedence claims. The one real error is the rule that WITHIN, FILTER and OVER cannot follow a function head: it holds only for stats_param, not for part_elem or index_elem. The notes on the UESCAPE timing exception, cross-chunk errors, callers and the element-key node type are incomplete.

### Refuted decision procedures

#### R-04-REF-1 · part_elem / stats_param / index_elem (in ExclusionConstraintElem): head classification (DP at line 4707), final sentence 'No WITHIN GROUP/FILTER/OVER/'::'/subscript may follow a function head.'

- **Why:** FILTER, OVER, WITHIN, IGNORE and RESPECT are UNRESERVED keywords (kwlist.h), so they are ColId tokens. In part_elem, the suffix 'opt_collate opt_qualified_name' takes any ColId after the head as the operator-class name. In index_elem, index_elem_options takes it as the opclass any_name, which may be followed by '(' reloption_list ')'. Reloption names are ColLabels, so even WHERE is accepted. Bison therefore shifts these words as an opclass and fails at a later token, or accepts the input. Only stats_param has no opclass suffix and rejects them at once (CREATE STATISTICS s ON f(a) OVER () FROM t fails at OVER, 29). An RD that applies the stated rule reports the error too early in part_elem and index_elem, and rejects valid index_elem input.
- **Counterexample:** (1) CREATE TABLE p (a int) PARTITION BY RANGE (f(a) OVER ()): PostgreSQL reports 'syntax error at or near "("' at position 54, not at OVER (49). (2) PARTITION BY RANGE (f(a) WITHIN GROUP (ORDER BY a)) fails at "GROUP" (56). (3) PARTITION BY RANGE (f(a) FILTER (WHERE a > 0)) fails at "(" (56). (4) CREATE TABLE t (a int, EXCLUDE (f(a) OVER (w) WITH =)) is ACCEPTED. (5) EXCLUDE (f(a) OVER () WITH =) fails at ")" (44). (6) EXCLUDE (f(a) FILTER (WHERE true) WITH =) fails at "true" (52). Verified by simulating the REL_19 Bison tables.
- **Fixed procedure:** Drop the WITHIN/FILTER/OVER special case. After any head (ColId, function, or '(' a_expr ')'): stats_param: the next token must be ',' or FROM, otherwise syntax error at that token (WITHIN, FILTER, OVER, '::', '[' and COLLATE all fail here). part_elem: [COLLATE any_name]; then, if the next token is a ColIdTok (IDENT, unreserved or col_name keyword, including FILTER, OVER, WITHIN, IGNORE, RESPECT, and NULLS when not followed by FIRST/LAST), parse it as the opclass any_name; then require ',' or ')'. index_elem: [COLLATE any_name]; optional opclass any_name (same ColIdTok rule), optionally followed by '(' reloption_list ')' with ColLabel names; [ASC|DESC]; [NULLS_LA FIRST|LAST]; then plain WITH. Directly after a head, only tokens that are neither a ColIdTok nor a suffix keyword fail immediately ('::', '[', GROUP, other reserved words).
- **Applied:** DP-04-04. The final sentence of the procedure is replaced by the fixed per-element suffix rules (no WITHIN/FILTER/OVER special case), and three counterexamples are added as examples; the same claim in N-04-09 is corrected by R-04-OC-1.

### Missing decision procedures

- **R-04-MDP-1:** added verbatim as DP-04-29.

### Missing action checks

None.


### Extra tests

R-04-XT-1 … R-04-XT-10 are added verbatim as T-04-031 … T-04-040.

### Other corrections

#### R-04-OC-1

> Notes, 'Element heads' item: the example ''f(a) OVER ()' is a syntax error at OVER' holds only for stats_param. In part_elem, OVER, FILTER and WITHIN (all unreserved) become the opclass, so PARTITION BY RANGE (f(a) OVER ()) fails at '(' (54). In index_elem the opclass may carry '(' reloptions: EXCLUDE (f(a) OVER () WITH =) fails at ')' (44), and EXCLUDE (f(a) OVER (w) WITH =) is accepted. 'a::text' and 'f(a)[1]' are correct in all three contexts.

- **Applied:** N-04-09. The OVER example is restricted to stats_param, and the part_elem and index_elem outcomes are stated.

#### R-04-OC-2

> Notes, action-error timing exception: the UIDENT/USCONST case holds only without UESCAPE. With U&'..' UESCAPE 'c', parser.c consumes all three tokens and sets have_lookahead = false, so the token after the escape string has not been lexed and the FROM 0A000 wins (CREATE EXTENSION foo FROM U&'x' UESCAPE '!' 'abc gives 0A000 at 22). Errors raised while the U& argument itself is filtered always come first: 'UESCAPE must be followed by a simple string literal', 'invalid Unicode escape character', and str_udeescape errors.

- **Applied:** N-04-02, CHK-04-04, N-04-08. The UIDENT/USCONST exception now holds only without UESCAPE, the UESCAPE case and the always-first U& filter errors are added, and CHK-04-04's timing and the RoleSpec item of N-04-08 point to the exception.

#### R-04-OC-3

> Notes, 'Cross-chunk errors reachable from this chunk' is incomplete. Checks in shared sub-rules that this chunk's statements reach directly:
> (a) oper_argtypes (9234), via ALTER EXTENSION ... ADD/DROP OPERATOR op (type): 42601 'missing argument' with HINT 'Use NONE to denote the missing argument of a unary operator.' at @3, the ')'. It reduces in a consistent state, so it fires before the next token is lexed.
> (b) aggr_arg (8768), via ... AGGREGATE agg(OUT int): 0A000 'aggregates cannot have output arguments' at @1. It is raised after the following ',' / ')' / ORDER has been read.
> (c) makeOrderedSetArgs (19292), via AGGREGATE agg(VARIADIC t ORDER BY ...) with a non-matching ordered argument: 0A000 'an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type' at the first ordered argument's location.
> (d) opt_float (14902), via SeqOptElem AS SimpleTypename and every Typename in AlterExtensionContentsStmt (DOMAIN, TYPE, CAST, TRANSFORM FOR): 22023 'precision for type float must be at least 1 bit' or '... must be less than 54 bits' at @2, the Iconst. It reduces in a consistent state.
> (e) function_with_argtypes' own 'ColId indirection' alternative (8614) calls check_func_name for FUNCTION/PROCEDURE/ROUTINE members. Example: ALTER EXTENSION e ADD FUNCTION a.\* gives 'syntax error at end of input'.

- **Applied:** N-04-08. Items (a) to (e) are added as sub-bullets; the aggr_arg item also notes the %TYPE / ARRAY [ Iconst ] exception that chunk 06 (R-06-OC-4, CHK-06-06) records.

#### R-04-OC-4

> proposedSyntax for part_elem and stats_param: a key typed as FunctionCallExpressionSyntax is too narrow. func_expr_windowless also covers func_expr_common_subexpr: CAST, COALESCE, EXTRACT, TRIM, NULLIF, GREATEST/LEAST, POSITION, SUBSTRING, OVERLAY, NORMALIZE, TREAT, XML\*, JSON\*, MERGE_ACTION, the CURRENT_\*/USER value functions, COLLATION FOR and CURRENT_SCHEMA. It also covers json_aggregate_func: JSON_OBJECTAGG and JSON_ARRAYAGG. Type the key as the shared ExpressionSyntax hierarchy, restricted at parse time to the func_expr_windowless subset, the same way index_elem does.

- **Applied:** nonterminals part_elem and stats_param. Their node mappings type the key as ExpressionSyntax restricted at parse time to the func_expr_windowless subset (with the covered forms listed), and their summaries say func_expr_windowless instead of function-call expression.

#### R-04-OC-5

> Callers note is incomplete:
> - ConstraintElem FOREIGN KEY (4399-4400) also uses key_match and key_actions.
> - CreateForeignTableStmt uses OptInherit (5754, 5775).
> - IndexStmt uses OptTableSpace (8331, 8363).
> - alter_table_cmd ALTER COLUMN ... ADD GENERATED ... AS IDENTITY uses OptParenthesizedSeqOptList (2620).
> - CREATE [OR REPLACE] RECURSIVE VIEW uses columnList (11554, 11573).
> - PublicationObjSpec uses opt_column_list followed by OptWhereClause in four forms (10819-10879).
> - NumericOnly is also used by utility_option_arg (1190), var_value (1888), zone_value (1952), copy_generic_opt_arg (3661), def_arg (6645), COST/ROWS (8915/8919), operator_def_arg (10504), createdb_opt_item (11646) and the LARGE OBJECT forms (7402/7515/10596). In def_arg and operator_def_arg a leading '+'/'-' competes with qual_all_Op/all_Op, so the NumericOnly entry must not assume that a sign always starts a number.

- **Applied:** N-04-14, DP-04-17. The missing callers and NumericOnly uses are added to N-04-14, and DP-04-17 states that in def_arg and operator_def_arg a sign does not always start a number.

#### R-04-OC-6

> PartitionSpec message detail: identifiers longer than NAMEDATALEN-1 (63 bytes), quoted or not, are truncated by the lexer before parsePartitionStrategy runs. The lexer first emits NOTICE 42622 'identifier "..." will be truncated to "..."', and the 22023 message then shows the truncated value. So 'quoted ones verbatim' holds only for names of up to 63 bytes. For multibyte encodings, unquoted downcasing affects ASCII letters only.

- **Applied:** N-04-05, CHK-04-03. Both state the lexer's truncation to 63 bytes (NOTICE 42622 first, then the 22023 message with the truncated value) and the ASCII-only downcasing.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
