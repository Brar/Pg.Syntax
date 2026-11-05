# Grammar spec, chunk 11: `set_clause` … `table_ref`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 11](../planning/workflows/gram19-rd-spec/agents/11-spec-11-set-clause.md) and its adversarial review [verify 11](../planning/workflows/gram19-rd-spec/agents/26-verify-11-set-clause.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `4a80214270a76316d2967ed1275b969914fa0267`. IDs (`DP-11-nn`, `PREC-11-nn`, `CHK-11-nn`, `T-11-nnn`, `N-11-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **69 nonterminals** (gram.y lines 12785–13881), 23 decision procedures, 9 precedence entries, 8 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `set_clause`

gram.y 12785 · role: clause

- **Summary:** One SET item: set_target '=' a_expr, or '(' set_target_list ')' '=' a_expr (multi-assign; any a_expr incl. DEFAULT, ROW(), sub-SELECT).
- **Node mapping:** SetClauseSyntax (abstract): SingleSetClauseSyntax | MultipleColumnSetClauseSyntax
- **FIRST:** ColId tokens (IDENT, unreserved, col_name keywords) | '('

### `set_target`

gram.y 12814 · role: name

- **Summary:** ColId opt_indirection (.attr, .\*, [i], [a:b]); check_indirection rejects a non-final '.\*'.
- **Node mapping:** SetTargetSyntax (name token + SyntaxList\<IndirectionSyntax>)
- **FIRST:** ColId tokens

### `set_target_list`

gram.y 12825 · role: list

- **Summary:** Comma list of set_target inside the parentheses of a multi-column SET.
- **Node mapping:** SeparatedSyntaxList\<SetTargetSyntax>
- **FIRST:** ColId tokens

### `MergeStmt`

gram.y 12838 · role: statement

- **Summary:** [with_clause] MERGE INTO relation_expr_opt_alias USING table_ref ON a_expr merge_when_list returning_clause.
- **Node mapping:** MergeStatementSyntax
- **FIRST:** WITH | WITH_LA | MERGE

### `merge_when_list`

gram.y 12858 · role: list

- **Summary:** One or more WHEN clauses, any order and mix of kinds.
- **Node mapping:** SyntaxList\<MergeWhenClauseSyntax>
- **FIRST:** WHEN

### `merge_when_clause`

gram.y 12869 · role: clause

- **Summary:** WHEN kind [AND cond] THEN action; matched kinds take UPDATE/DELETE/DO NOTHING, not-matched-by-target takes INSERT/DO NOTHING.
- **Node mapping:** MergeWhenClauseSyntax (Action: MergeActionSyntax = MergeUpdateActionSyntax | MergeDeleteActionSyntax | MergeInsertActionSyntax | MergeDoNothingActionSyntax)
- **FIRST:** WHEN

### `merge_when_tgt_matched`

gram.y 12913 · role: other

- **Summary:** WHEN MATCHED | WHEN NOT MATCHED BY SOURCE.
- **Node mapping:** inline in MergeWhenClauseSyntax (WHEN, NOT?, MATCHED, BY?, SOURCE|TARGET? tokens)
- **FIRST:** WHEN

### `merge_when_tgt_not_matched`

gram.y 12918 · role: other

- **Summary:** WHEN NOT MATCHED [BY TARGET].
- **Node mapping:** inline in MergeWhenClauseSyntax
- **FIRST:** WHEN

### `opt_merge_when_condition`

gram.y 12923 · role: option

- **Summary:** Optional AND a_expr guard before THEN.
- **Node mapping:** inline in MergeWhenClauseSyntax (AndKeyword? + Condition ExpressionSyntax?)
- **FIRST:** AND | empty

### `merge_update`

gram.y 12928 · role: clause

- **Summary:** UPDATE SET set_clause_list (no FROM/WHERE).
- **Node mapping:** MergeUpdateActionSyntax : MergeActionSyntax
- **FIRST:** UPDATE

### `merge_delete`

gram.y 12941 · role: clause

- **Summary:** Bare DELETE.
- **Node mapping:** MergeDeleteActionSyntax : MergeActionSyntax
- **FIRST:** DELETE_P

### `merge_insert`

gram.y 12954 · role: clause

- **Summary:** INSERT ['(' insert_column_list ')'] [OVERRIDING USER|SYSTEM VALUE] merge_values_clause | INSERT DEFAULT VALUES.
- **Node mapping:** MergeInsertActionSyntax : MergeActionSyntax
- **FIRST:** INSERT

### `merge_values_clause`

gram.y 13002 · role: clause

- **Summary:** Exactly one row: VALUES '(' expr_list ')'.
- **Node mapping:** inline in MergeInsertActionSyntax (VALUES token + ValuesRowSyntax)
- **FIRST:** VALUES

### `DeclareCursorStmt`

gram.y 13015 · role: statement

- **Summary:** DECLARE cursor_name cursor_options CURSOR opt_hold FOR SelectStmt.
- **Node mapping:** DeclareCursorStatementSyntax
- **FIRST:** DECLARE

### `cursor_name`

gram.y 13027 · role: name

- **Summary:** name = ColId; may be an option keyword such as scroll, no, cursor.
- **Node mapping:** token
- **FIRST:** ColId tokens

### `cursor_options`

gram.y 13030 · role: list

- **Summary:** Zero or more NO SCROLL | SCROLL | BINARY | ASENSITIVE | INSENSITIVE; repeats/conflicts not checked by grammar.
- **Node mapping:** SyntaxList\<CursorOptionSyntax>
- **FIRST:** NO | SCROLL | BINARY | ASENSITIVE | INSENSITIVE | empty

### `opt_hold`

gram.y 13038 · role: option

- **Summary:** WITH HOLD | WITHOUT HOLD | empty.
- **Node mapping:** CursorHoldSyntax? (WITH|WITHOUT + HOLD)
- **FIRST:** WITH | WITHOUT | empty

### `SelectStmt`

gram.y 13088 · role: statement

- **Summary:** select_no_parens or select_with_parens, both %prec UMINUS so ')' is shifted and parens are absorbed into the SELECT.
- **Node mapping:** SelectStatementSyntax (statement) wrapping QueryExpressionSyntax
- **FIRST:** SELECT | VALUES | TABLE | WITH | WITH_LA | '('

### `select_with_parens`

gram.y 13092 · role: other

- **Summary:** '(' select_no_parens ')' | '(' select_with_parens ')'; returns the same SelectStmt node.
- **Node mapping:** ParenthesizedQuerySyntax : QueryExpressionSyntax (one node per paren level)
- **FIRST:** '('

### `select_no_parens`

gram.y 13108 · role: other

- **Summary:** simple_select, or [with_clause] select_clause + ORDER BY/locking/limit tail (two orders); tail merged by insertSelectOptions.
- **Node mapping:** QueryWithClausesSyntax : QueryExpressionSyntax (With?, Body, OrderBy?, SyntaxList\<QueryTailClauseSyntax> in source order); bare simple_select needs no wrapper
- **FIRST:** SELECT | VALUES | TABLE | WITH | WITH_LA | '(' (only when set-op/tail follows the parenthesized select)

### `select_clause`

gram.y 13167 · role: other

- **Summary:** simple_select or select_with_parens: set-op operand and host of the tail clauses.
- **Node mapping:** inline (QueryExpressionSyntax)
- **FIRST:** SELECT | VALUES | TABLE | '('

### `simple_select`

gram.y 13200 · role: other

- **Summary:** SELECT [ALL|DISTINCT..] targets [INTO][FROM][WHERE][GROUP BY][HAVING][WINDOW] | values_clause | TABLE relation_expr | set operation.
- **Node mapping:** SimpleSelectSyntax | ValuesQuerySyntax | TableQuerySyntax | SetOperationQuerySyntax (all : QueryExpressionSyntax)
- **FIRST:** SELECT | VALUES | TABLE | '(' (left set-op operand)

### `with_clause`

gram.y 13276 · role: clause

- **Summary:** WITH cte_list | WITH_LA cte_list (CTE named time/ordinality) | WITH RECURSIVE cte_list; location @1.
- **Node mapping:** WithClauseSyntax
- **FIRST:** WITH | WITH_LA

### `cte_list`

gram.y 13300 · role: list

- **Summary:** Comma list of common_table_expr.
- **Node mapping:** SeparatedSyntaxList\<CommonTableExpressionSyntax>
- **FIRST:** ColId tokens

### `common_table_expr`

gram.y 13305 · role: clause

- **Summary:** name [(names)] AS [[NOT] MATERIALIZED] '(' PreparableStmt ')' [SEARCH ...] [CYCLE ...].
- **Node mapping:** CommonTableExpressionSyntax
- **FIRST:** ColId tokens

### `opt_materialized`

gram.y 13320 · role: option

- **Summary:** MATERIALIZED | NOT MATERIALIZED | empty.
- **Node mapping:** inline tokens in CommonTableExpressionSyntax
- **FIRST:** MATERIALIZED | NOT | empty

### `opt_search_clause`

gram.y 13326 · role: option

- **Summary:** SEARCH DEPTH|BREADTH FIRST BY columnList SET ColId, or empty.
- **Node mapping:** CteSearchClauseSyntax?
- **FIRST:** SEARCH | empty

### `opt_cycle_clause`

gram.y 13353 · role: option

- **Summary:** CYCLE columnList SET ColId [TO AexprConst DEFAULT AexprConst] USING ColId, or empty.
- **Node mapping:** CteCycleClauseSyntax?
- **FIRST:** CYCLE | empty

### `opt_with_clause`

gram.y 13384 · role: option

- **Summary:** Optional with_clause prefix of INSERT/UPDATE/DELETE/MERGE.
- **Node mapping:** inline optional WithClauseSyntax
- **FIRST:** WITH | WITH_LA | empty

### `into_clause`

gram.y 13389 · role: clause

*Corrected by review item R-11-OC-3.*

- **Summary:** INTO OptTempTableName (SELECT INTO) or empty. Only the two SELECT alternatives of simple_select carry into_clause: VALUES (1) INTO t (position 12) and TABLE t INTO x are syntax errors at INTO.
- **Node mapping:** IntoClauseSyntax?
- **FIRST:** INTO | empty

### `OptTempTableName`

gram.y 13409 · role: name

- **Summary:** [TEMP|TEMPORARY|LOCAL TEMP..|GLOBAL TEMP..|UNLOGGED] [TABLE] qualified_name | TABLE qualified_name | qualified_name; GLOBAL warns.
- **Node mapping:** inline in IntoClauseSyntax (persistence tokens, TABLE?, QualifiedNameSyntax)
- **FIRST:** TEMPORARY | TEMP | LOCAL | GLOBAL | UNLOGGED | TABLE | ColId tokens

### `opt_table`

gram.y 13463 · role: option

- **Summary:** Noise TABLE or empty.
- **Node mapping:** token (optional)
- **FIRST:** TABLE | empty

### `set_quantifier`

gram.y 13467 · role: option

- **Summary:** ALL | DISTINCT | empty, after UNION/INTERSECT/EXCEPT and after GROUP BY.
- **Node mapping:** token (optional)
- **FIRST:** ALL | DISTINCT | empty

### `distinct_clause`

gram.y 13476 · role: clause

- **Summary:** DISTINCT | DISTINCT ON '(' expr_list ')'.
- **Node mapping:** DistinctClauseSyntax
- **FIRST:** DISTINCT

### `opt_all_clause`

gram.y 13481 · role: option

- **Summary:** ALL or empty.
- **Node mapping:** token (optional)
- **FIRST:** ALL | empty

### `opt_distinct_clause`

gram.y 13486 · role: option

- **Summary:** distinct_clause or opt_all_clause; used only by PLpgSQL_Expr (17858).
- **Node mapping:** inline (DistinctClauseSyntax? or ALL token)
- **FIRST:** DISTINCT | ALL | empty

### `opt_sort_clause`

gram.y 13491 · role: option

- **Summary:** sort_clause or empty.
- **Node mapping:** inline optional OrderByClauseSyntax
- **FIRST:** ORDER | empty

### `sort_clause`

gram.y 13496 · role: clause

- **Summary:** ORDER BY sortby_list.
- **Node mapping:** OrderByClauseSyntax
- **FIRST:** ORDER

### `sortby_list`

gram.y 13500 · role: list

- **Summary:** Comma list of sortby.
- **Node mapping:** SeparatedSyntaxList\<SortItemSyntax>
- **FIRST:** FIRST(a_expr)

### `sortby`

gram.y 13505 · role: clause

- **Summary:** a_expr USING qual_all_Op [NULLS FIRST|LAST] | a_expr [ASC|DESC] [NULLS FIRST|LAST]; SortBy location = operator or -1.
- **Node mapping:** SortItemSyntax
- **FIRST:** FIRST(a_expr)

### `select_limit`

gram.y 13526 · role: clause

- **Summary:** limit_clause [offset_clause] | offset_clause [limit_clause]; records offsetLoc.
- **Node mapping:** inline: LimitClauseSyntax/FetchClauseSyntax and OffsetClauseSyntax kept in source order in the tail list
- **FIRST:** LIMIT | FETCH | OFFSET

### `opt_select_limit`

gram.y 13557 · role: option

- **Summary:** select_limit or empty.
- **Node mapping:** inline optional
- **FIRST:** LIMIT | FETCH | OFFSET | empty

### `limit_clause`

gram.y 13562 · role: clause

- **Summary:** LIMIT value | LIMIT v ',' v (always an error) | FETCH FIRST|NEXT [value] ROW|ROWS ONLY | ... WITH TIES.
- **Node mapping:** LimitClauseSyntax (optional comma + second expr for the error form) | FetchClauseSyntax
- **FIRST:** LIMIT | FETCH

### `offset_clause`

gram.y 13641 · role: clause

- **Summary:** OFFSET a_expr | OFFSET select_fetch_first_value ROW|ROWS.
- **Node mapping:** OffsetClauseSyntax (row/rows token optional)
- **FIRST:** OFFSET

### `select_limit_value`

gram.y 13649 · role: expression

- **Summary:** a_expr, or ALL = NULL constant located at ALL.
- **Node mapping:** inline in LimitClauseSyntax (ExpressionSyntax or ALL token)
- **FIRST:** FIRST(a_expr) | ALL

### `select_offset_value`

gram.y 13658 · role: expression

- **Summary:** a_expr.
- **Node mapping:** inline ExpressionSyntax
- **FIRST:** FIRST(a_expr)

### `select_fetch_first_value`

gram.y 13678 · role: expression

- **Summary:** c_expr only (no operators, casts) or '+'/'-' I_or_F_const.
- **Node mapping:** inline ExpressionSyntax (primary node, or PrefixUnaryExpressionSyntax over a numeric literal)
- **FIRST:** FIRST(c_expr) | '+' | '-'

### `I_or_F_const`

gram.y 13686 · role: expression

- **Summary:** ICONST or FCONST after a sign.
- **Node mapping:** token (numeric literal)
- **FIRST:** ICONST | FCONST

### `row_or_rows`

gram.y 13692 · role: other

- **Summary:** Noise ROW | ROWS.
- **Node mapping:** token
- **FIRST:** ROW | ROWS

### `first_or_next`

gram.y 13696 · role: other

- **Summary:** Noise FIRST | NEXT.
- **Node mapping:** token
- **FIRST:** FIRST_P | NEXT

### `group_clause`

gram.y 13721 · role: clause

- **Summary:** GROUP BY set_quantifier group_by_list, or empty; no bare GROUP BY ALL in 19 (reverted).
- **Node mapping:** GroupByClauseSyntax?
- **FIRST:** GROUP_P | empty

### `group_by_list`

gram.y 13740 · role: list

- **Summary:** Comma list of group_by_item.
- **Node mapping:** SeparatedSyntaxList\<GroupingElementSyntax>
- **FIRST:** FIRST(a_expr) | '(' | CUBE | ROLLUP | GROUPING

### `group_by_item`

gram.y 13745 · role: clause

- **Summary:** a_expr | '(' ')' | CUBE(...) | ROLLUP(...) | GROUPING SETS(...).
- **Node mapping:** GroupingElementSyntax (abstract): ExpressionGroupingElementSyntax | EmptyGroupingSetSyntax | CubeGroupingElementSyntax | RollupGroupingElementSyntax | GroupingSetsElementSyntax
- **FIRST:** FIRST(a_expr) | '(' | CUBE | ROLLUP | GROUPING

### `empty_grouping_set`

gram.y 13753 · role: clause

- **Summary:** '(' ')' = empty grouping set at @1.
- **Node mapping:** EmptyGroupingSetSyntax
- **FIRST:** '('

### `rollup_clause`

gram.y 13766 · role: clause

- **Summary:** ROLLUP '(' expr_list ')'; wins over function call rollup(...) by precedence.
- **Node mapping:** RollupGroupingElementSyntax
- **FIRST:** ROLLUP

### `cube_clause`

gram.y 13773 · role: clause

- **Summary:** CUBE '(' expr_list ')'; wins over function call cube(...) by precedence.
- **Node mapping:** CubeGroupingElementSyntax
- **FIRST:** CUBE

### `grouping_sets_clause`

gram.y 13780 · role: clause

- **Summary:** GROUPING SETS '(' group_by_list ')' (nested items allowed).
- **Node mapping:** GroupingSetsElementSyntax
- **FIRST:** GROUPING

### `having_clause`

gram.y 13787 · role: clause

- **Summary:** HAVING a_expr or empty.
- **Node mapping:** HavingClauseSyntax?
- **FIRST:** HAVING | empty

### `for_locking_clause`

gram.y 13792 · role: clause

- **Summary:** for_locking_items, or FOR READ ONLY (alone, yields NIL).
- **Node mapping:** SyntaxList\<LockingClauseSyntax> | ForReadOnlyClauseSyntax
- **FIRST:** FOR

### `opt_for_locking_clause`

gram.y 13797 · role: option

- **Summary:** for_locking_clause or empty.
- **Node mapping:** inline optional
- **FIRST:** FOR | empty

### `for_locking_items`

gram.y 13802 · role: list

- **Summary:** One or more for_locking_item.
- **Node mapping:** SyntaxList\<LockingClauseSyntax>
- **FIRST:** FOR

### `for_locking_item`

gram.y 13807 · role: clause

- **Summary:** for_locking_strength [OF qualified_name_list] [NOWAIT | SKIP LOCKED].
- **Node mapping:** LockingClauseSyntax
- **FIRST:** FOR

### `for_locking_strength`

gram.y 13819 · role: other

- **Summary:** FOR UPDATE | FOR NO KEY UPDATE | FOR SHARE | FOR KEY SHARE.
- **Node mapping:** inline tokens (in LockingClauseSyntax / OnConflictDoSelect)
- **FIRST:** FOR

### `opt_for_locking_strength`

gram.y 13826 · role: option

- **Summary:** for_locking_strength or empty; only used by ON CONFLICT DO SELECT (12580, new in 19).
- **Node mapping:** inline optional tokens
- **FIRST:** FOR | empty

### `locked_rels_list`

gram.y 13831 · role: option

- **Summary:** OF qualified_name_list or empty.
- **Node mapping:** LockedRelationsSyntax? (OF + SeparatedSyntaxList\<QualifiedNameSyntax>)
- **FIRST:** OF | empty

### `values_clause`

gram.y 13842 · role: other

- **Summary:** VALUES '(' expr_list ')' {',' '(' expr_list ')'}.
- **Node mapping:** ValuesQuerySyntax (VALUES + SeparatedSyntaxList\<ValuesRowSyntax>)
- **FIRST:** VALUES

### `from_clause`

gram.y 13868 · role: clause

- **Summary:** FROM from_list or empty.
- **Node mapping:** FromClauseSyntax?
- **FIRST:** FROM | empty

### `from_list`

gram.y 13873 · role: list

- **Summary:** Comma list of table_ref.
- **Node mapping:** SeparatedSyntaxList\<TableReferenceSyntax>
- **FIRST:** FIRST(table_ref)

### `table_ref`

gram.y 13881 · role: other

- **Summary:** relation [alias][TABLESAMPLE] | [LATERAL] function/XMLTABLE/JSON_TABLE/subquery [alias] | joined_table | '(' joined_table ')' alias.
- **Node mapping:** TableReferenceSyntax (abstract): RelationTableReferenceSyntax | FunctionTableReferenceSyntax | XmlTableReferenceSyntax | JsonTableReferenceSyntax | SubqueryTableReferenceSyntax | ParenthesizedJoinTableReferenceSyntax | JoinedTableSyntax
- **FIRST:** ColId tokens, type_func_name keywords (as function names), keyword-function starters (CURRENT_DATE, CAST, USER, COALESCE, ...), ONLY, LATERAL, ROWS, XMLTABLE, JSON_TABLE, '('

## Decision procedures

### DP-11-01 · MergeStmt / select_no_parens (opt_with_clause vs with_clause) · gram.y 12838

- **Problem:** WITH/WITH_LA starts SELECT (select_no_parens alts 13133-13157), INSERT, UPDATE, DELETE and MERGE (opt_with_clause), at top level and in CTE bodies (PreparableStmt); the kind is known only after the whole cte_list.
- **Lookahead:** entire with_clause, then 1
- **Procedure:** If token is WITH or WITH_LA: parse with_clause completely. Then dispatch on the current token: SELECT/VALUES/TABLE/'(' -> select_no_parens using this with_clause (body = full set-op expression, then tail); INSERT -> InsertStmt; UPDATE -> UpdateStmt; DELETE_P -> DeleteStmt; MERGE -> MergeStmt; else syntax error at that token. Inside select_with_parens only the select continuation is allowed (DML after WITH there is an error at the DML keyword).
- **Examples:**
  - WITH x AS (SELECT 1) MERGE INTO t USING x ON true WHEN MATCHED THEN DELETE
  - WITH x AS (SELECT 1) (SELECT \* FROM x) ORDER BY 1
  - WITH x AS (SELECT 1)   -> syntax error at end of input

### DP-11-02 · with_clause · gram.y 13291

- **Problem:** RECURSIVE is unreserved and may itself be the first CTE name.
- **Lookahead:** 2
- **Procedure:** After WITH (never after WITH_LA): if token == RECURSIVE and the next token is a ColId token (IDENT, unreserved, col_name keyword), consume RECURSIVE as keyword; otherwise RECURSIVE is the CTE name (must be followed by '(' or AS). For bad input both readings fail at the same next token.
- **Examples:**
  - WITH recursive AS (SELECT 1) SELECT \* FROM recursive
  - WITH recursive(n) AS (SELECT 1) SELECT 1
  - WITH RECURSIVE recursive AS (SELECT 1) SELECT 1

### DP-11-03 · SelectStmt / select_with_parens / select_no_parens · gram.y 13088

- **Problem:** A leading '(' may be the whole query (select_with_parens) or the first select_clause of a select_no_parens (set-op operand or host of ORDER BY/LIMIT/OFFSET/FETCH/FOR); content may itself be parenthesized. Bison defers by absorbing parens (%prec UMINUS).
- **Lookahead:** 1 after each closing ')'
- **Procedure:** ParseSelectWithParens(): consume '('; if token=='(' { inner=ParseSelectWithParens(); body = token in {UNION,INTERSECT,EXCEPT,ORDER,LIMIT,OFFSET,FETCH,FOR} ? ContinueSelectNoParens(firstOperand=inner) : inner } else if token in {SELECT,VALUES,TABLE,WITH,WITH_LA} body=ParseSelectNoParens() else syntax error at token; expect ')' (error at current token). SelectStmt: if '(' then s=ParseSelectWithParens() and continue as select_no_parens iff the next token is in the continuation set above; else ParseSelectNoParens(). VALUES here is always values_clause (needs '(').
- **Examples:**
  - ((SELECT 1))
  - ((SELECT 1) UNION SELECT 2) ORDER BY 1
  - (SELECT 1) x   -> syntax error at or near "x"

### DP-11-04 · select_no_parens · gram.y 13108

- **Problem:** Optional ORDER BY, locking and limit clauses with two permitted orders; a stray clause is a syntax error only after the select_no_parens action (insertSelectOptions) has run.
- **Lookahead:** 1
- **Procedure:** After select_clause: if ORDER -> sort_clause. Then if FOR -> for_locking_clause, then if LIMIT/OFFSET/FETCH -> select_limit; elif LIMIT/OFFSET/FETCH -> select_limit, then if FOR -> for_locking_clause. select_limit = (LIMIT|FETCH clause [OFFSET clause]) | (OFFSET clause [LIMIT|FETCH clause]). When a tail or with_clause exists, run the insertSelectOptions checks BEFORE returning; the caller then reports any syntax error at the following token (Bison's default reductions reach the action first).
- **Examples:**
  - SELECT 1 FOR UPDATE LIMIT 1
  - SELECT 1 LIMIT 1 FOR UPDATE LIMIT 2   -> syntax error at second LIMIT
  - (SELECT 1 ORDER BY 1) ORDER BY 2 OFFSET 1 OFFSET 2   -> multiple ORDER BY clauses not allowed

### DP-11-05 · simple_select · gram.y 13200

- **Problem:** SELECT DISTINCT requires a non-empty target_list (avoids DISTINCT ON vs INSERT...ON CONFLICT conflict) while SELECT [ALL] has an optional one.
- **Lookahead:** 1
- **Procedure:** After SELECT: if DISTINCT -> consume; if ON -> ON '(' expr_list ')' (ON never ends the clause here); then target_list is mandatory (syntax error at the token if it cannot start target_el). Else optional ALL, then parse target_list iff token in FIRST(a_expr) or '\*', else empty. Then INTO, FROM, WHERE, GROUP BY, HAVING, WINDOW in this fixed order, each optional and introduced by a reserved keyword.
- **Examples:**
  - SELECT ALL FROM t
  - SELECT DISTINCT FROM t   -> syntax error at or near "FROM"
  - INSERT INTO t SELECT DISTINCT ON CONFLICT DO NOTHING   -> error at "CONFLICT"

### DP-11-06 · simple_select (set operations) · gram.y 13254

- **Problem:** Left-recursive select_clause UNION|INTERSECT|EXCEPT set_quantifier select_clause resolved by token precedence.
- **Lookahead:** 1
- **Procedure:** Precedence climbing: ParseSetOp(min): left=ParseSelectPrimary() (SELECT..., VALUES..., TABLE relation_expr, or select_with_parens); while token is UNION/EXCEPT (level 1) or INTERSECT (level 2) with level>=min: consume, optional ALL|DISTINCT, right=ParseSetOp(level+1); left=SetOp(left,right). Right operand must start with SELECT/VALUES/TABLE/'(' (WITH or other -> syntax error there). ORDER BY/LIMIT/FOR/WITH bind only to the whole expression.
- **Examples:**
  - SELECT 1 UNION SELECT 2 INTERSECT SELECT 3   -> 1 UNION (2 INTERSECT 3)
  - SELECT 1 EXCEPT SELECT 2 UNION SELECT 3   -> (1 EXCEPT 2) UNION 3
  - SELECT 1 UNION WITH x AS (SELECT 1) SELECT 2   -> error at "WITH"

### DP-11-07 · OptTempTableName · gram.y 13409

- **Problem:** TEMP, TEMPORARY, LOCAL, GLOBAL, UNLOGGED are unreserved: they may be the persistence keyword or the (first part of the) table name.
- **Lookahead:** 2
- **Procedure:** After INTO: TEMP|TEMPORARY|UNLOGGED is the keyword iff next token is TABLE or a ColId token; then optional TABLE, qualified_name. LOCAL|GLOBAL is the keyword iff next is TEMP|TEMPORARY; then optional TABLE, qualified_name (GLOBAL: WARNING after qualified_name completes). TABLE -> TABLE qualified_name. Otherwise qualified_name beginning with the token as ColId. Error positions agree with Bison in both readings.
- **Examples:**
  - SELECT \* INTO temp FROM t   (table named temp)
  - SELECT 1 INTO global x   -> syntax error at or near "x"
  - SELECT 1 INTO local temp.x   -> syntax error at or near "."

### DP-11-08 · sortby · gram.y 13505

- **Problem:** End of the sort key and its modifiers; NULLS is unreserved but the filter makes it NULLS_LA before FIRST/LAST.
- **Lookahead:** 1 (filtered)
- **Procedure:** Parse a_expr (stops at USING, ASC, DESC, NULLS_LA, ',' and non-operators). Then USING -> qual_all_Op (Op | MathOp | OPERATOR '(' any_operator ')'); else optional ASC|DESC; then optional NULLS_LA FIRST_P|LAST_P. A key beginning with NULLS_LA (column nulls followed by first/last) is a syntax error at that token.
- **Examples:**
  - SELECT 1 ORDER BY a USING \< NULLS LAST
  - SELECT 1 ORDER BY nulls NULLS FIRST
  - SELECT 1 ORDER BY nulls first   -> syntax error at or near "nulls"

### DP-11-09 · limit_clause (LIMIT) · gram.y 13575

- **Problem:** LIMIT value may be followed by ',' value (MySQL form) which is parsed and then rejected by the action.
- **Lookahead:** 1
- **Procedure:** LIMIT: ALL -> ALL value, else a_expr. If next is ',': consume, parse a_expr; immediately when that a_expr is complete raise LIMIT #,# (position LIMIT, with hint), before looking at the following token.
- **Examples:**
  - SELECT 1 LIMIT ALL
  - SELECT 1 LIMIT 1, 2   -> LIMIT #,# syntax is not supported
  - SELECT 1 LIMIT 1,   -> syntax error at end of input

### DP-11-10 · limit_clause (FETCH) · gram.y 13591

- **Problem:** The count is optional and ROW/ROWS may be the noise word or the start of a c_expr (columns row/rows, ROW(...)); the count is c_expr only.
- **Lookahead:** 2
- **Procedure:** FETCH, require FIRST_P|NEXT. If token in {ROW,ROWS} and next in {ONLY, WITH} -> no count. Elif token is '+'|'-' -> require ICONST|FCONST (error at that token otherwise). Else parse a c_expr (primary only: no infix/prefix operators, '::', COLLATE, IS...). Then require ROW|ROWS (error at current token, e.g. '+' or '::'), then ONLY or WITH TIES (plain WITH; WITH_LA errors at WITH).
- **Examples:**
  - SELECT 1 FETCH FIRST ROW ONLY
  - SELECT 1 FETCH FIRST rows ROWS ONLY   (count = column rows)
  - SELECT 1 FETCH FIRST 1 + 1 ROWS ONLY   -> syntax error at or near "+"

### DP-11-11 · offset_clause · gram.y 13641

- **Problem:** OFFSET a_expr vs OFFSET select_fetch_first_value row_or_rows: Bison reduces c_expr (or '+'/'-' constant) to select_fetch_first_value only when ROW/ROWS follows.
- **Lookahead:** 1 after the expression
- **Procedure:** Parse a_expr while recording whether the result is (a) a bare c_expr with no a_expr-level operator/postfix applied, or (b) '+'/'-' applied directly to one ICONST/FCONST token. If the next token is ROW|ROWS: accept it if (a) or (b), otherwise syntax error at ROW/ROWS. Else plain OFFSET a_expr.
- **Examples:**
  - SELECT 1 OFFSET -1 ROWS
  - SELECT 1 OFFSET (1 + 1) ROWS
  - SELECT 1 OFFSET 1 + 1 ROWS   -> syntax error at or near "ROWS"

### DP-11-12 · group_by_item · gram.y 13745

- **Problem:** '(' may start an empty grouping set or an a_expr; CUBE/ROLLUP (unreserved) may be function or column names; GROUPING (col_name) may be GROUPING SETS, GROUPING(...) or a column.
- **Lookahead:** 2
- **Procedure:** '(' followed by ')' -> empty_grouping_set. CUBE|ROLLUP followed by '(' -> cube/rollup clause (precedence; never a function call at item start; the item ends at its ')', so a following operator is a syntax error). GROUPING followed by SETS -> grouping_sets_clause (recursive group_by_list). Otherwise a_expr (CUBE/ROLLUP/GROUPING not followed by '('/SETS are column refs; GROUPING '(' is the GROUPING() function).
- **Examples:**
  - SELECT a FROM t GROUP BY GROUPING SETS ((), (a), CUBE (a))
  - SELECT a FROM t GROUP BY cube   (column)
  - SELECT a FROM t GROUP BY cube(a) + 1   -> syntax error at or near "+"

### DP-11-13 · for_locking_clause · gram.y 13792

- **Problem:** FOR READ ONLY and locking items share FOR; items repeat while FOR follows.
- **Lookahead:** 2
- **Procedure:** At FOR: if next is READ -> FOR READ ONLY (complete; any further FOR is a syntax error at that FOR). Else loop: FOR then UPDATE | NO KEY UPDATE | SHARE | KEY SHARE (syntax error at the token otherwise, e.g. READ), optional OF qualified_name_list, optional NOWAIT | SKIP LOCKED; repeat while token == FOR.
- **Examples:**
  - SELECT 1 FOR UPDATE OF a, b NOWAIT FOR SHARE SKIP LOCKED
  - SELECT 1 FOR READ ONLY FOR UPDATE   -> error at second "FOR"
  - SELECT 1 FOR UPDATE FOR READ ONLY   -> error at "READ"

### DP-11-14 · table_ref (leading '(') · gram.y 13927

- **Problem:** '(' at a FROM item may open a subquery (select_with_parens, possibly nested or with set-op/tail inside) or a parenthesized joined_table (alt 9 / alt 10 with alias); the left join operand may itself be a parenthesized subquery or join.
- **Lookahead:** 1 (2 for VALUES), recursive bottom-up classification, no backtracking
- **Procedure:** ParseParenItem(): consume '('. (a) token in {SELECT,TABLE,WITH,WITH_LA} or (VALUES and next '(') -> select_no_parens, expect ')' -> Subquery. (b) token '(' -> inner=ParseParenItem(); if inner is Subquery: continuation token {UNION,INTERSECT,EXCEPT,ORDER,LIMIT,OFFSET,FETCH,FOR} -> continue select_no_parens, expect ')' -> Subquery; ')' -> consume -> Subquery; else left = inner + opt_alias_clause. If inner is ParenJoin: AS/ColId token -> left = inner + alias_clause; join keyword -> left = inner; ')' -> consume -> ParenJoin; else syntax error at token. (c) else left = non-paren table primary. For (b)-left and (c): require >=1 join step (else syntax error at token), join loop, expect ')' -> ParenJoin. Caller: Subquery -> + opt_alias_clause; ParenJoin -> AS/ColId follows ? alias_clause (alt 10) : joined_table (alt 9); then join loop. After LATERAL only select_with_parens is allowed.
- **Examples:**
  - SELECT \* FROM ((SELECT 1) s JOIN t ON true)
  - SELECT \* FROM ((SELECT 1)) AS s
  - SELECT \* FROM (t)   -> syntax error at or near ")"

### DP-11-15 · table_ref (name / keyword dispatch) · gram.y 13881

*Corrected by review item R-11-REF-1.*

- **Problem:** relation_expr, func_table, xmltable, json_table and ROWS FROM share leading names; keyword categories decide which readings exist.
- **Lookahead:** 2
- **Procedure:** Dispatch at the start of table_ref:
  - LATERAL -> select_with_parens | XMLTABLE '(' | JSON_TABLE '(' | func_table.
  - ONLY -> relation_expr.
  - ROWS followed by FROM -> ROWS FROM.
  - XMLTABLE or JSON_TABLE followed by '(' -> xmltable or json_table.
  - CURRENT_DATE, CURRENT_TIME['(' Iconst ')'], CURRENT_TIMESTAMP[...], LOCALTIME[...], LOCALTIMESTAMP[...], CURRENT_ROLE, CURRENT_USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG, CAST '(' -> func_expr_common_subexpr.
  - CURRENT_SCHEMA -> if the next token is '(', a generic func_application named current_schema (full argument syntax); otherwise the SQL-value form.
  - COLLATION -> next FOR: COLLATION FOR '(' a_expr ')'; next '(': func_application named collation; anything else: syntax error at the next token.
  - A col_name keyword followed by '(' starts a function form only for exactly: COALESCE, EXTRACT, GREATEST, LEAST, NULLIF, NORMALIZE, OVERLAY, POSITION, SUBSTRING, TREAT, TRIM, XMLCONCAT, XMLELEMENT, XMLEXISTS, XMLFOREST, XMLPARSE, XMLPI, XMLROOT, XMLSERIALIZE, JSON, JSON_ARRAY, JSON_ARRAYAGG, JSON_EXISTS, JSON_OBJECT, JSON_OBJECTAGG, JSON_QUERY, JSON_SCALAR, JSON_SERIALIZE, JSON_VALUE, MERGE_ACTION.
  - Every other col_name keyword (XMLATTRIBUTES, XMLNAMESPACES, EXISTS, GROUPING, ROW, VALUES, TIME, INT, ...) is a ColId. As a single-part name followed by '(' it is a syntax error at '('. With indirection it is a qualified relation or function name.
  - Remaining type_func_name keywords (LEFT, JOIN, ...) -> func_name; '(' is required (error at the next token otherwise).
  - IDENT or unreserved keyword (and a col_name keyword with indirection) -> ColId [indirection]; then '(' -> func_application; else relation_expr (optional '\*'). qualified_name/func_name checks per their chunks.
- **Examples:**
  - SELECT \* FROM current_date
  - SELECT \* FROM current_schema()   (generic func_application)
  - SELECT \* FROM values   (relation named values)
  - SELECT \* FROM xmlattributes(1)   -> syntax error at or near "("
  - SELECT \* FROM left   -> syntax error at end of input

### DP-11-16 · table_ref (suffixes and joins) · gram.y 13886

*Corrected by review item R-11-OC-4.*

- **Problem:** Optional alias/TABLESAMPLE after a primary, then left-recursive joined_table with %left join precedence.
- **Lookahead:** 1
- **Procedure:** relation_expr -> optional alias ([AS] ColId ['(' name_list ')']) then optional TABLESAMPLE clause (TABLESAMPLE is type_func_name, never an alias; REPEATABLE (...) is part of tablesample_clause; no alias may follow it, but joins, ',' and WHERE still follow: SELECT \* FROM t TABLESAMPLE system (1) JOIN u ON true is accepted). func_table -> func_alias_clause; subquery/XMLTABLE/JSON_TABLE -> opt_alias_clause. Bare alias = any ColId token (no follower of table_ref is a ColId). Join loop: CROSS JOIN -> right = single primary; NATURAL [join_type] JOIN -> right = single primary; [FULL|LEFT|RIGHT [OUTER] | INNER] JOIN -> right = full table_ref with its own join loop, then ON a_expr | USING (...) mandatory (syntax error at the token otherwise).
- **Examples:**
  - SELECT \* FROM t AS x TABLESAMPLE system (1)
  - SELECT \* FROM t TABLESAMPLE system (1) AS x   -> error at "AS"
  - SELECT \* FROM a JOIN b JOIN c ON true   -> syntax error at end of input

### DP-11-17 · merge_when_clause · gram.y 12869

- **Problem:** Match kind needs up to 5 tokens (WHEN NOT MATCHED BY SOURCE) and restricts the allowed actions.
- **Lookahead:** incremental, up to 5
- **Procedure:** WHEN; MATCHED -> matched; NOT MATCHED then BY SOURCE -> matched (by source), BY TARGET or no BY -> not-matched (BY + other -> error at that token). Optional AND a_expr, THEN. Matched: UPDATE SET set_clause_list | DELETE | DO NOTHING. Not-matched: INSERT ... | DO NOTHING. Any other token, incl. the other kind's action keyword, -> syntax error at it. merge_insert after INSERT: '(' cols ')' then [OVERRIDING ... VALUE] VALUES; OVERRIDING USER|SYSTEM VALUE VALUES; VALUES; DEFAULT VALUES. One VALUES row only; then WHEN, RETURNING or end.
- **Examples:**
  - ... WHEN NOT MATCHED BY SOURCE THEN DELETE
  - MERGE INTO t USING s ON true WHEN MATCHED THEN INSERT VALUES (1)   -> error at "INSERT"
  - ... WHEN NOT MATCHED THEN INSERT VALUES (1), (2)   -> error at ","

### DP-11-18 · MergeStmt (target alias) · gram.y 12838

- **Problem:** relation_expr_opt_alias (14246) is shared with UPDATE/DELETE; its %prec UMINUS makes SET never a bare alias.
- **Lookahead:** 1
- **Procedure:** After the target relation_expr: AS -> AS ColId; ColId token other than SET -> bare alias; SET or anything else -> no alias (then USING required: 'MERGE INTO t set USING' fails at set).
- **Examples:**
  - MERGE INTO t AS set USING s ON true WHEN MATCHED THEN DELETE
  - MERGE INTO t x USING s ON true WHEN MATCHED THEN DELETE
  - MERGE INTO t set USING s ON true WHEN MATCHED THEN DELETE   -> error at "set"

### DP-11-19 · MergeStmt (USING table_ref ON) · gram.y 12838

- **Problem:** MERGE's ON follows a full table_ref whose qualified joins consume their own ON/USING.
- **Lookahead:** 1
- **Procedure:** Parse USING table_ref with the complete join loop; then require ON a_expr; then require at least one WHEN clause.
- **Examples:**
  - MERGE INTO t USING a JOIN b ON a.x = b.x ON t.x = a.x WHEN MATCHED THEN DELETE
  - MERGE INTO t USING a JOIN b ON true WHEN MATCHED THEN DELETE   -> error at "WHEN"
  - MERGE INTO t USING a, b ON true WHEN MATCHED THEN DELETE   -> error at ","

### DP-11-20 · DeclareCursorStmt · gram.y 13015

- **Problem:** Cursor options are unreserved keywords that can also be the cursor name.
- **Lookahead:** 1
- **Procedure:** Token after DECLARE is always cursor_name (ColId: scroll, no, insensitive, asensitive, cursor, hold are valid names; BINARY is type_func_name -> error). Then loop: NO (must be followed by SCROLL), SCROLL, BINARY, ASENSITIVE, INSENSITIVE; require CURSOR; optional WITH HOLD | WITHOUT HOLD; FOR; SelectStmt.
- **Examples:**
  - DECLARE scroll CURSOR FOR SELECT 1   (cursor named scroll)
  - DECLARE c NO CURSOR FOR SELECT 1   -> error at "CURSOR"
  - DECLARE binary CURSOR FOR SELECT 1   -> error at "binary"

### DP-11-21 · common_table_expr (SEARCH/CYCLE) · gram.y 13305

*Corrected by review item R-11-OC-2.*

- **Problem:** SEARCH/CYCLE are unreserved; CYCLE has a short and a long form; marker values are AexprConst.
- **Lookahead:** 1
- **Procedure:** After the body ')': SEARCH -> DEPTH|BREADTH FIRST BY columnList SET ColId; then CYCLE -> columnList SET ColId, then TO AexprConst DEFAULT AexprConst USING ColId, or USING ColId. The decision is LL(1), but only because the SEARCH and CYCLE tokens cannot start a statement body and cannot follow a CTE in any other way. It is not because nothing following a CTE is a ColId: the statement-body keywords INSERT, UPDATE, DELETE_P and MERGE are unreserved and VALUES is col_name, so all are ColId tokens. AexprConst has no sign or expression: '-' there is a syntax error.
- **Examples:**
  - WITH RECURSIVE x(n) AS (SELECT 1) SEARCH BREADTH FIRST BY n SET o SELECT \* FROM x
  - WITH RECURSIVE x(n) AS (SELECT 1) CYCLE n SET c USING p SELECT \* FROM x
  - WITH x AS (SELECT 1) CYCLE a SET c TO -1 DEFAULT 0 USING p SELECT 1   -> error at "-"

### DP-11-22 · select_no_parens / select_with_parens as used by json_array (JSON_ARRAY '(' select_no_parens json_format_clause_opt json_returning_clause_opt ')') · gram.y 16424

*Source: added from review item R-11-MDP-1.*

- **Problem:** select_no_parens is also a direct child of JSON_ARRAY(...). The spec's notes on consumers mention PLpgSQL_Expr, ON CONFLICT DO SELECT and c_expr, but not this one. Inside JSON_ARRAY( a leading '(' can open a select that continues as select_no_parens, or a scalar sublink that starts a json_value_expr (an a_expr that may continue with operators or ','). VALUES can be a values_clause or a column. Verified: JSON_ARRAY((SELECT 1)), JSON_ARRAY((SELECT 1) + 1) and JSON_ARRAY((SELECT 1), 2) are value lists; JSON_ARRAY((SELECT 1) UNION SELECT 2), JSON_ARRAY((SELECT 1) ORDER BY 1), JSON_ARRAY(((SELECT 1)) LIMIT 1 FORMAT JSON) and JSON_ARRAY(VALUES (1)) are select_no_parens.
- **Procedure:** After JSON_ARRAY '(':
  1. SELECT, TABLE, WITH, WITH_LA, or VALUES followed by '(' -> ParseSelectNoParens, then optional FORMAT_LA JSON ..., optional RETURNING ..., then ')'.
  2. If '(' opens a parenthesized select (ParseSelectWithParens): when the token after its ')' is one of UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR, continue as select_no_parens with it as the first operand. Otherwise wrap it as a c_expr sublink and resume a_expr parsing with it as the left operand of the first json_value_expr (then optional FORMAT, then ',' list, null clause, RETURNING).
  3. Anything else -> json_value_expr_list.

### DP-11-23 · SelectStmt (%prec UMINUS) as used by RuleActionList '(' RuleActionMulti ')' · gram.y 11229

*Source: added from review item R-11-MDP-2.*

- **Problem:** The precedence entry names RuleActionList but gives no RD consequence. Conflict states 6425/6426 reduce SelectStmt only on ';', so a single SELECT directly followed by ')' takes the parentheses as its own (select_with_parens), and select tail or set-operation clauses may then follow. Verified: CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1) UNION SELECT 2 and ... DO INSTEAD (SELECT 1) ORDER BY 1 are accepted. ... DO INSTEAD (SELECT 1; SELECT 2) UNION SELECT 3 fails at UNION (position 65). ... DO INSTEAD ((SELECT 1); SELECT 2) is accepted.
- **Procedure:** After DO [ALSO|INSTEAD] '(':
  1. Parse RuleActionStmtOrEmpty.
  2. If it is a SelectStmt and the token is ')', consume ')' as the select's own parenthesis (the result is a select_with_parens). Then continue as select_no_parens if the next token is UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH or FOR. The action is a single RuleActionStmt.
  3. Otherwise, require ';' or ')' and treat the parentheses as RuleActionMulti: loop on ';' (empty statements allowed), then require ')'. Nothing may follow that ')'.

## Precedence

### PREC-11-01 · gram.y 13088

- **Rule:** SelectStmt: select_no_parens %prec UMINUS
- **Precedence:** UMINUS (%right, 900) \< ')' (%left, 902)
- **Effect:** S/R with '(' select_no_parens . ')' where an enclosing '(' could also open select_with_parens (e.g. RuleActionList DO ( ... )): shift ')', i.e. the parenthesis belongs to the SELECT.

### PREC-11-02 · gram.y 13089

- **Rule:** SelectStmt: select_with_parens %prec UMINUS
- **Precedence:** UMINUS \< ')'
- **Effect:** Same for '(' select_with_parens . ')': extra parentheses are always absorbed into nested select_with_parens.

### PREC-11-03 · gram.y 13254

- **Rule:** simple_select: select_clause UNION set_quantifier select_clause
- **Precedence:** UNION (%left, 834; same level as EXCEPT)
- **Effect:** After a complete UNION, lookahead UNION/EXCEPT -> reduce (left-assoc); lookahead INTERSECT -> shift (INTERSECT binds tighter).

### PREC-11-04 · gram.y 13258

- **Rule:** simple_select: select_clause INTERSECT set_quantifier select_clause
- **Precedence:** INTERSECT (%left, 835)
- **Effect:** Lookahead UNION/EXCEPT/INTERSECT -> reduce: INTERSECT is left-assoc and higher than UNION/EXCEPT.

### PREC-11-05 · gram.y 13262

- **Rule:** simple_select: select_clause EXCEPT set_quantifier select_clause
- **Precedence:** EXCEPT (%left, 834)
- **Effect:** Like UNION: (a EXCEPT b) UNION c, a EXCEPT (b INTERSECT c).

### PREC-11-06 · gram.y 13766

- **Rule:** rollup_clause: ROLLUP '(' expr_list ')'
- **Precedence:** ROLLUP (%nonassoc IDENT level, 891) \< '(' (902)
- **Effect:** S/R between reducing unreserved_keyword: ROLLUP (function/column name) and shifting '(' -> shift: ROLLUP( at a group_by_item start is always a grouping set; rollup(...) is a function only inside an a_expr.

### PREC-11-07 · gram.y 13773

- **Rule:** cube_clause: CUBE '(' expr_list ')'
- **Precedence:** CUBE (891) \< '('
- **Effect:** Same as ROLLUP: GROUP BY cube(a) + 1 is a syntax error at '+'.

### PREC-11-08 · gram.y 12838

- **Rule:** MergeStmt via relation_expr_opt_alias: relation_expr %prec UMINUS (14246)
*Corrected: line citations (M0 step 2, checked against gram.y).*

- **Precedence:** UMINUS (line 900) > SET (line 892, the continuation of the %nonassoc IDENT declaration that starts at 891)
- **Effect:** LALR state shared by UPDATE/DELETE/MERGE: after the target relation SET is never a bare alias (reduce); MERGE INTO t set USING ... fails at set; AS set works.

### PREC-11-09 · gram.y 13945

- **Rule:** table_ref: joined_table (joined_table rules 13989-14075)
- **Precedence:** %left JOIN CROSS LEFT FULL RIGHT INNER_P NATURAL (912)
- **Effect:** After table_ref CROSS JOIN table_ref or NATURAL [join_type] JOIN table_ref with a join-keyword lookahead -> reduce (left-assoc, single-primary right operand); qualified [join_type] JOIN cannot reduce before join_qual, so its right operand absorbs following joins and each join needs its own ON/USING.

## Action checks

### CHK-11-01 · set_target · gram.y 12819

- **Message:** `improper use of "*" at or near "<lookahead text>"  (or: improper use of "*" at end of input)`
- **SQLSTATE:** `42601`
- **Position:** current lookahead = token following the set_target (a lookahead is read because '.'/'[' are shiftable): normally '=', ',' or ')', but any token, since the reduction is the default
- **Condition:** check_indirection(opt_indirection): an A_Star ('.\*') that is not the last indirection element, e.g. SET a.\*.b = 1 (a final .\* is accepted)

### CHK-11-02 · select_no_parens (alts 13110-13164 via insertSelectOptions) · gram.y 19349

*Corrected by review items R-13-OC-1, R-13-OC-2 (chunk 13).*

- **Message:** `multiple ORDER BY clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** exprLocation(this level's sort list): first sort key with a known location (SortBy -> its expression; A_Indirection gives -1 so the next key is used; a CollateClause takes its argument's location; raw JSON function nodes give -1; none -> no cursor; see N-11-05)
- **Condition:** this level adds sort_clause and the target SelectStmt (inner parenthesized select, all paren levels merged) already has sortClause; checked first

### CHK-11-03 · select_no_parens (via insertSelectOptions) · gram.y 19360

- **Message:** `multiple OFFSET clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** offsetLoc = OFFSET keyword of this level's select_limit
- **Condition:** this level has an OFFSET and the target already has limitOffset; checked after ORDER BY, before LIMIT even if LIMIT is written first

### CHK-11-04 · select_no_parens (via insertSelectOptions) · gram.y 19369

- **Message:** `multiple LIMIT clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** countLoc = LIMIT or FETCH keyword of this level's limit_clause
- **Condition:** this level has a count (LIMIT n, LIMIT ALL = NULL const, FETCH with or without count = const 1) and the target already has limitCount

### CHK-11-05 · select_no_parens (via insertSelectOptions) · gram.y 19380

- **Message:** `WITH TIES cannot be specified without ORDER BY clause`
- **SQLSTATE:** `42601`
- **Position:** optionLoc = the WITH of WITH TIES (@5 or @4 of limit_clause)
- **Condition:** this level's FETCH uses WITH TIES and the target has no sortClause after merging this level's ORDER BY

### CHK-11-06 · select_no_parens (via insertSelectOptions) · gram.y 19393

- **Message:** `SKIP LOCKED and WITH TIES options cannot be used together`
- **SQLSTATE:** `42601`
- **Position:** optionLoc = the WITH of WITH TIES
- **Condition:** WITH TIES at this level and any item of the merged locking list (inner levels + this level) has SKIP LOCKED; checked after the ORDER BY test

### CHK-11-07 · select_no_parens (alts 13133-13157 via insertSelectOptions) · gram.y 19405

- **Message:** `multiple WITH clauses not allowed`
- **SQLSTATE:** `42601`
- **Position:** exprLocation(withClause) = WITH/WITH_LA keyword of this level's with_clause
- **Condition:** with_clause select_clause where select_clause is a parenthesized select whose SelectStmt already has a withClause; checked last

### CHK-11-08 · limit_clause · gram.y 13578

- **Message:** `LIMIT #,# syntax is not supported`
- **SQLSTATE:** `42601`
- **Position:** @1 = LIMIT keyword
- **Hint:** Use separate LIMIT and OFFSET clauses.
- **Condition:** LIMIT select_limit_value ',' select_offset_value; raised on reduction right after the second a_expr completes (syntax errors inside either value come first)

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

### NW-11-01 · WARNING · gram.y 13432

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** GLOBAL is deprecated in temporary table creation -- SQLSTATE 01000, position @1 (GLOBAL); OptTempTableName: GLOBAL TEMPORARY opt_table qualified_name; emitted when the rule reduces (after qualified_name, before any later error); parsing continues

### NW-11-02 · WARNING · gram.y 13440

*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*

- **Text:** GLOBAL is deprecated in temporary table creation -- same for GLOBAL TEMP opt_table qualified_name

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-11-001** · accept · `WITH recursive AS (SELECT 1) SELECT * FROM recursive`  
  RECURSIVE followed by AS reduces to the CTE name (ColId), not the RECURSIVE keyword
- **T-11-002** · accept · `WITH time AS (SELECT 1 AS a) SELECT a FROM time`  
  WITH before TIME is filtered to WITH_LA; with_clause has a WITH_LA cte_list alternative
- **T-11-003** · accept · `SELECT * FROM (values JOIN b ON true)`  
  VALUES not followed by '(' is a col_name ColId (relation named values) inside a parenthesized joined_table; analysis fails later
- **T-11-004** · accept · `SELECT * FROM ((SELECT 1) AS s JOIN (SELECT 2) u ON true) AS j`  
  inner select_with_parens plus alias becomes the left join operand; '(' joined_table ')' alias_clause
- **T-11-005** · reject · `SELECT * FROM (t)`  
  syntax error at or near ")" (position 17): a parenthesized table_ref must contain a join
- **T-11-006** · reject · `SELECT * FROM ((a JOIN b ON true) AS x)`  
  syntax error at or near ")" (final one, position 39): an aliased parenthesized join is a table_ref, not a joined_table, and needs a further join
- **T-11-007** · reject · `SELECT 1 ORDER BY 1 UNION SELECT 2`  
  syntax error at or near "UNION" (position 21): set operations cannot follow the ORDER BY tail without parentheses
- **T-11-008** · accept · `SELECT 1 OFFSET -1 ROWS FETCH FIRST ROWS ONLY`  
  '-' I_or_F_const row_or_rows OFFSET form; FETCH with no count because ROWS is followed by ONLY
- **T-11-009** · accept · `SELECT 1 FETCH FIRST rows ROWS ONLY`  
  raw parser accepts: first ROWS is a c_expr (column rows) because the next token is ROWS, not ONLY/WITH (analysis then fails)
- **T-11-010** · reject · `SELECT 1 OFFSET 1 + 1 ROWS`  
  syntax error at or near "ROWS" (position 23): only a bare c_expr or signed constant may precede ROW/ROWS
- **T-11-011** · reject · `SELECT 1 FETCH FIRST 1 + 1 ROWS ONLY`  
  syntax error at or near "+" (position 24): select_fetch_first_value is c_expr only
- **T-11-012** · reject · `SELECT 1 LIMIT 1, 2`  
  ERROR 42601 LIMIT #,# syntax is not supported, HINT Use separate LIMIT and OFFSET clauses., position 10 (LIMIT)
- **T-11-013** · reject · `(SELECT 1 ORDER BY 1) ORDER BY 2`  
  multiple ORDER BY clauses not allowed (42601), position 32 (the 2)
- **T-11-014** · reject · `(SELECT 1 ORDER BY 1) ORDER BY 2 OFFSET 1 OFFSET 2`  
  multiple ORDER BY clauses not allowed at position 32: the select_no_parens action runs by default reduction before the syntax error at the second OFFSET
- **T-11-015** · reject · `(SELECT 1 OFFSET 1 LIMIT 1) LIMIT 2 OFFSET 2`  
  multiple OFFSET clauses not allowed at position 37 (outer OFFSET); OFFSET is checked before LIMIT
- **T-11-016** · reject · `(SELECT 1 LIMIT ALL) LIMIT 1`  
  multiple LIMIT clauses not allowed at position 22: LIMIT ALL stores a NULL constant, so it counts as a LIMIT
- **T-11-017** · reject · `SELECT 1 FETCH FIRST 1 ROW WITH TIES`  
  WITH TIES cannot be specified without ORDER BY clause (42601), position 28 (WITH)
- **T-11-018** · reject · `SELECT 1 ORDER BY 1 FETCH FIRST 1 ROW WITH TIES FOR UPDATE SKIP LOCKED`  
  SKIP LOCKED and WITH TIES options cannot be used together (42601), position 39 (WITH)
- **T-11-019** · reject · `WITH a AS (SELECT 1) (WITH b AS (SELECT 2) SELECT 3)`  
  multiple WITH clauses not allowed (42601), position 1 (outer WITH)
- **T-11-020** · reject · `UPDATE t SET a.*.b = 1`  
  improper use of "\*" at or near "=" (42601, position 20): check_indirection in set_target, reported at the lookahead
- **T-11-021** · reject · `MERGE INTO t set USING s ON true WHEN MATCHED THEN DELETE`  
  syntax error at or near "set" (position 14): relation_expr_opt_alias %prec UMINUS never takes SET as a bare alias
- **T-11-022** · reject · `MERGE INTO t USING s ON true WHEN MATCHED THEN INSERT VALUES (1)`  
  syntax error at or near "INSERT" (position 48): MATCHED clauses allow only UPDATE/DELETE/DO NOTHING
- **T-11-023** · accept · `MERGE INTO t USING s ON t.a = s.a WHEN MATCHED AND s.b > 0 THEN UPDATE SET (b, c) = (s.b, s.c) WHEN NOT MATCHED BY SOURCE THEN DO NOTHING WHEN NOT MATCHED BY TARGET THEN INSERT (a) OVERRIDING USER VALUE VALUES (DEFAULT) RETURNING *`  
  all MERGE WHEN kinds, condition, multi-column SET, OVERRIDING, DEFAULT in VALUES, RETURNING
- **T-11-024** · accept · `SELECT a FROM t GROUP BY DISTINCT GROUPING SETS ((), (a), ROLLUP (a), CUBE (a, b)), cube`  
  set_quantifier DISTINCT, nested grouping elements, empty set; trailing cube without '(' is a column reference
- **T-11-025** · reject · `SELECT a FROM t GROUP BY cube(a) + 1`  
  syntax error at or near "+" (position 34): CUBE '(' is always a cube_clause at item start (precedence), which cannot be an operand
- **T-11-026** · reject · `SELECT 1 ORDER BY nulls first`  
  syntax error at or near "nulls" (position 19): NULLS before FIRST becomes NULLS_LA, which cannot start an a_expr
- **T-11-027** · accept · `SELECT 1 INTO GLOBAL TEMP t`  
  accepted with WARNING GLOBAL is deprecated in temporary table creation at position 15 (GLOBAL)
- **T-11-028** · reject · `SELECT 1 INTO global x`  
  syntax error at or near "x" (position 22): GLOBAL not followed by TEMP/TEMPORARY is the table name
- **T-11-029** · accept · `DECLARE no SCROLL CURSOR WITH HOLD FOR (SELECT 1) UNION SELECT 2 ORDER BY 1`  
  cursor named no (ColId), SCROLL option, WITH HOLD, SelectStmt starting with a parenthesized set-op operand plus ORDER BY (raw parse; a WITH HOLD cursor does not need a transaction block, because portalcmds.c calls RequireTransactionBlock only when CURSOR_OPT_HOLD is absent) *(corrected by R-11-OC-5)*
- **T-11-030** · reject · `SELECT DISTINCT FROM t`  
  syntax error at or near "FROM" (position 17): SELECT DISTINCT requires a non-empty target_list
- **T-11-031** · reject · `(SELECT 1 ORDER BY 1) ORDER BY x AT TIME ZONE 'UTC'` · *review R-11-XT-1*  
  multiple ORDER BY clauses not allowed (42601) at position 34 (AT), not 32 (x). AT TIME ZONE builds FuncCall timezone('UTC', x) located at AT (gram.y 15227-15232). exprLocation(FuncCall) = leftmostLoc(funcname loc, location of the FIRST argument in list order that has one) = min(AT, 'UTC') = AT.
- **T-11-032** · accept · `SELECT * FROM current_schema()` · *review R-11-XT-2*  
  CURRENT_SCHEMA is type_func_name, so with '(' it is an ordinary func_application inside func_table. Contrast FROM current_date(1), which fails at '('.
- **T-11-033** · reject · `SELECT * FROM xmlattributes(1)` · *review R-11-XT-3*  
  syntax error at or near "(" (position 28): XMLATTRIBUTES is a plain col_name ColId (relation name) at the start of table_ref. Only XMLCONCAT, XMLELEMENT, XMLEXISTS, XMLFOREST, XMLPARSE, XMLPI, XMLROOT and XMLSERIALIZE start table functions.
- **T-11-034** · reject · `(SELECT 1 FOR UPDATE SKIP LOCKED) ORDER BY 1 FETCH FIRST 1 ROW WITH TIES` · *review R-11-XT-4*  
  SKIP LOCKED and WITH TIES options cannot be used together (42601) at position 64 (WITH). The outer ORDER BY satisfies the first WITH TIES check, and the inner SKIP LOCKED item is already in the merged lockingClause.
- **T-11-035** · accept · `(SELECT 1 ORDER BY 1 FETCH FIRST 1 ROW WITH TIES) FOR UPDATE SKIP LOCKED` · *review R-11-XT-5*  
  The outer insertSelectOptions call has limitClause = NULL, so neither WITH TIES check runs. The raw parser accepts it, so an RD must not report a false positive here.
- **T-11-036** · accept · `WITH a AS (SELECT 1) (WITH b AS (SELECT 2) SELECT 3) UNION SELECT 4` · *review R-11-XT-6*  
  The select_clause is the UNION, so the outer with_clause goes onto the new set-operation node, whose withClause is NULL. No 'multiple WITH clauses' error.
- **T-11-037** · reject · `SELECT 1 LIMIT 1, 2 x` · *review R-11-XT-7*  
  LIMIT #,# syntax is not supported (42601, hint 'Use separate LIMIT and OFFSET clauses.') at position 10. limit_clause is reduced by default reduction with lookahead x before the syntax error at x (position 21) is detected.
- **T-11-038** · reject · `UPDATE t SET (a.*.b, c) = (1, 2)` · *review R-11-XT-8*  
  improper use of "\*" at or near "," (42601, position 20): set_target reduces with ',' as the lookahead, and check_indirection calls parser_yyerror.
- **T-11-039** · reject · `(SELECT 1 ORDER BY 1) ORDER BY a[1]` · *review R-11-XT-9*  
  multiple ORDER BY clauses not allowed with no cursor position. The only sort key is A_Indirection, for which exprLocation returns -1, so parser_errposition(-1) attaches no position.
- **T-11-040** · reject · `SELECT 1 INTO GLOBAL TEMP t x` · *review R-11-XT-10*  
  First a WARNING 'GLOBAL is deprecated in temporary table creation' (01000, position 15), emitted when OptTempTableName reduces with lookahead x. Then ERROR syntax error at or near "x" (position 29).

## Notes

- **N-11-01:** Default reductions: on an erroneous lookahead, Bison reduces every construct that can be complete before it detects the error. So action errors (insertSelectOptions, LIMIT #,#, set_target check_indirection) and the GLOBAL WARNING come before a syntax error at the next token. I checked that each of these reductions is the default reduction of its state; for select_clause sort_clause, FOLLOW(select_no_parens) has 6 tokens vs 4 for opt_sort_clause. RD rule: run each construct's checks when it completes, before the caller looks at the next token. Never pre-validate followers inside optional-clause sequences.
- **N-11-02:** parser_yyerror (check_indirection) reports at the current lookahead, i.e. the token after the construct, or 'at end of input'. ereport positions use parser_errposition, which is a 1-based character offset; -1 gives no cursor.
- **N-11-03:** insertSelectOptions writes into the innermost SelectStmt node, because select_with_parens returns $2. Conflict checks must use the state accumulated over all paren levels: sortClause, limitOffset, limitCount, limitOption, the concatenated locking list and withClause. A set-operation node only carries clauses attached at its own level. Check order: ORDER BY, OFFSET, LIMIT, WITH TIES without ORDER BY, SKIP LOCKED with WITH TIES, WITH.
- **N-11-04:** Assert hazard: '(SELECT 1 ORDER BY 1 FETCH FIRST 1 ROW WITH TIES) OFFSET 1' fails Assert(!stmt->limitOption) in cassert builds. There is no ereport, so release builds accept it and silently drop WITH TIES. RD: accept with no diagnostic, and keep this case out of conformance tests.
- **N-11-05:** exprLocation for 'multiple ORDER BY': ColumnRef and A_Const point at their token. A negated constant points at '-'. A_Expr uses the leftmost of operator and left operand. exprLocation(FuncCall) = leftmostLoc(fc->location, location of the first argument in list order that has one); for FuncCalls built from infix syntax this is not the leftmost token: x AT TIME ZONE z builds timezone(z, x) located at AT, so the cursor goes to AT (T-11-031). Likewise a SubLink with a test expression (x IN (SELECT ...), x = ANY (SELECT ...)) points at x; only a bare scalar sub-select points at its '('. A_Indirection (a[1], (x).f) is -1, so the next sort key is used. Parentheses have no location. CollateClause is located by its argument only (exprLocation(arg); the COLLATE position is never used), so it is -1 when the argument has none: `(SELECT 1 ORDER BY 1) ORDER BY $1[1] COLLATE "C"` raises 'multiple ORDER BY clauses not allowed' with no cursor. The raw JSON function nodes (JsonParseExpr, JsonScalarExpr, JsonSerializeExpr, JsonFuncExpr) are locationless, so the next sort key is used: `(SELECT 1 ORDER BY 1) ORDER BY json_scalar(1), x` puts the cursor at x. *(corrected by R-11-OC-1; R-13-OC-1 and R-13-OC-2 (chunk 13))*
- **N-11-06:** Clause order: WITH, then the set-op body, then ORDER BY, then the FOR-locking group and the LIMIT/OFFSET/FETCH group in either relative order, each group once. A second LIMIT/OFFSET, or FOR after a FOR...LIMIT sequence, is a plain syntax error. A duplicate is reported by insertSelectOptions only across paren levels. Inside simple_select the order is targets, INTO, FROM, WHERE, GROUP BY, HAVING, WINDOW. INTO is accepted in any SELECT set-op operand (not after VALUES or TABLE, which carry no into_clause); analysis rejects misplaced ones. *(corrected by R-11-OC-3)*
- **N-11-07:** Lexer-filter interplay: WITH TIES, WITH HOLD and WITH RECURSIVE stay WITH. 'WITH time|ordinality' becomes WITH_LA, so with_clause has a WITH_LA alternative; WITH_LA in a FETCH or opt_hold position is an error at WITH. NOT MATERIALIZED and NOT MATCHED stay NOT. WITHOUT HOLD stays WITHOUT. NULLS before FIRST/LAST is NULLS_LA.
- **N-11-08:** Surprising acceptances (raw parser): SELECT; SELECT ALL; FROM values|xmltable|json_table|coalesce|time|row as relation names; FROM current_date|user|current_schema as functions; FROM t\*; TABLE ONLY t; SET a.\* = 1; SET (a) = 1; DECLARE c SCROLL NO SCROLL CURSOR (conflict rejected by analysis); OFFSET ROWS (column rows); FETCH FIRST row ROW ONLY; 'SELECT 1 INTO temp' creates a table named temp.
- **N-11-09:** Surprising rejections: FROM (t); FROM ((a JOIN b ON true) AS x); FROM VALUES (1) fails at '(' because VALUES at table_ref start is a relation name; FROM left and LATERAL t fail at the token after the name, which is taken as a function name; TABLESAMPLE before alias; FETCH FIRST x::int ROWS ONLY fails at '::'; OFFSET x::int ROWS fails at ROWS; CYCLE ... TO -1; multi-row VALUES in MERGE INSERT; GROUP BY ALL with no list (GROUP BY ALL was reverted for 19); (WITH ... DELETE ...) inside select parentheses.
- **N-11-10:** I_or_F_const includes FCONST because integers that overflow int32 lex as FCONST. FETCH without a count gets makeIntConst(1,-1). LIMIT ALL gets a NULL A_Const at ALL. Both are non-NULL for the multiple-LIMIT check.
- **N-11-11:** opt_distinct_clause, opt_select_limit and opt_for_locking_clause are also used by PLpgSQL_Expr (17858). There the order is fixed (sort, limit, locking) and DISTINCT may have an empty target list. opt_for_locking_strength is used only by ON CONFLICT ... DO SELECT (12580, new in 19). select_with_parens in expressions has its own %prec UMINUS in c_expr (15827, another chunk).
- **N-11-12:** CST: keep the tail clauses in source order (SyntaxList), keep the noise tokens (ROW/ROWS, FIRST/NEXT, TABLE, OUTER, BY), and give each paren level its own ParenthesizedQuerySyntax. Represent the LIMIT x, y form as a node so recovery can continue after the first diagnostic.
- **N-11-13:** Expected outcomes come from reading REL_19 gram.y and its LALR behaviour. Nothing was executed: there is no PG 19 server here (only a stopped PG 18 install), and the run was read-only.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- a_expr (15215)
- c_expr (15791)
- expr_list (16992)
- ColId (17930)
- name (17625)
- opt_indirection (17275) / indirection_el (17236)
- set_clause_list (12780)
- relation_expr_opt_alias (14246)
- returning_clause (12642)
- override_kind (12556)
- insert_column_list (12561)
- opt_name_list (12268)
- PreparableStmt (12374)
- columnList (4501)
- AexprConst (17652)
- qualified_name (17607)
- qualified_name_list (17595)
- opt_target_list (17540)
- target_list (17544)
- where_clause (14344)
- window_clause (16674)
- relation_expr (14192)
- opt_asc_desc (8477)
- opt_nulls_order (8482)
- qual_all_Op (16962)
- Iconst (17750)
- opt_nowait_or_skip (12748)
- opt_alias_clause (14105)
- alias_clause (14080)
- tablesample_clause (14271)
- func_table (14302)
- func_alias_clause (14129)
- xmltable (14405)
- json_table (14573)
- joined_table (13989)

## Review items

Every item of the adversarial review ([verify 11](../planning/workflows/gram19-rd-spec/agents/26-verify-11-set-clause.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable: all 30 tests, every decision-point example, all 8 precedence uses and all action-check orderings agree with the REL_19 bison 3.8.2 LALR tables, which I replayed read-only without building a server. The one behavioural defect is the table_ref keyword dispatch (current_schema() with '(' and the over-broad XML\* rule). The other findings are minor: wording and rationale errors, the FuncCall exprLocation rule for AT TIME ZONE, and two cross-chunk consumers that are not mentioned (JSON_ARRAY select_no_parens and RuleActionList parentheses).

### Refuted decision procedures

#### R-11-REF-1 · table_ref (name / keyword dispatch)

- **Why:** CURRENT_SCHEMA is a TYPE_FUNC_NAME keyword. Besides its bare SQL-value form (func_expr_common_subexpr), it is a type_function_name, so when '(' follows, Bison shifts into func_application. There is no conflict, because '(' is not in the follow set of the bare form. The procedure puts CURRENT_SCHEMA in the same group as CURRENT_DATE and USER, where '(' is an error (FROM current_date(1) fails at '('). That also removes it from the rule 'other type_func_name keyword -> function name'. An RD parser built from the procedure therefore rejects current_schema() at '(', but PostgreSQL accepts it. Separately, the 'XML\* + '(' -> func_table' rule includes too much: XMLATTRIBUTES and XMLNAMESPACES start no func_expr_common_subexpr production. Bison treats them as ordinary col_name ColIds (relation or qualified function names) and reports the error at the following '('. Sending them to func_table gives a different error token or position. Verified on the REL_19 LALR tables.
- **Counterexample:** SELECT \* FROM current_schema()  and  SELECT \* FROM current_schema(1, 2) AS s  -> Bison accepts both (reduced via func_application). SELECT \* FROM xmlattributes(1) -> Bison: syntax error at or near "(" (position 28), while SELECT \* FROM xmlattributes.f(1) and SELECT \* FROM xmlnamespaces are accepted.
- **Fixed procedure:** Dispatch at the start of table_ref:
  - LATERAL -> select_with_parens | XMLTABLE '(' | JSON_TABLE '(' | func_table.
  - ONLY -> relation_expr.
  - ROWS followed by FROM -> ROWS FROM.
  - XMLTABLE or JSON_TABLE followed by '(' -> xmltable or json_table.
  - CURRENT_DATE, CURRENT_TIME['(' Iconst ')'], CURRENT_TIMESTAMP[...], LOCALTIME[...], LOCALTIMESTAMP[...], CURRENT_ROLE, CURRENT_USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG, CAST '(' -> func_expr_common_subexpr.
  - CURRENT_SCHEMA -> if the next token is '(', a generic func_application named current_schema (full argument syntax); otherwise the SQL-value form.
  - COLLATION -> next FOR: COLLATION FOR '(' a_expr ')'; next '(': func_application named collation; anything else: syntax error at the next token.
  - A col_name keyword followed by '(' starts a function form only for exactly: COALESCE, EXTRACT, GREATEST, LEAST, NULLIF, NORMALIZE, OVERLAY, POSITION, SUBSTRING, TREAT, TRIM, XMLCONCAT, XMLELEMENT, XMLEXISTS, XMLFOREST, XMLPARSE, XMLPI, XMLROOT, XMLSERIALIZE, JSON, JSON_ARRAY, JSON_ARRAYAGG, JSON_EXISTS, JSON_OBJECT, JSON_OBJECTAGG, JSON_QUERY, JSON_SCALAR, JSON_SERIALIZE, JSON_VALUE, MERGE_ACTION.
  - Every other col_name keyword (XMLATTRIBUTES, XMLNAMESPACES, EXISTS, GROUPING, ROW, VALUES, TIME, INT, ...) is a ColId. As a single-part name followed by '(' it is a syntax error at '('. With indirection it is a qualified relation or function name.
  - Remaining type_func_name keywords -> func_name; '(' is required (error at the next token otherwise).
- **Applied:** DP-11-15. The procedure is replaced by the review's dispatch list (CURRENT_SCHEMA '(' is a generic func_application, COLLATION FOR versus collation(, the exact list of col_name keywords that start a function form, every other col_name keyword a ColId that fails at a single-part '('), keeping the original's unrefuted IDENT/unreserved rule, and the counterexamples current_schema() and xmlattributes(1) were added as examples.

### Missing decision procedures

- **R-11-MDP-1:** added verbatim as DP-11-22.
- **R-11-MDP-2:** added verbatim as DP-11-23.

### Missing action checks

None.


### Extra tests

R-11-XT-1 … R-11-XT-10 are added verbatim as T-11-031 … T-11-040.

### Other corrections

#### R-11-OC-1

> Note on the exprLocation rules: 'FuncCall uses the leftmost of name and args' is wrong for FuncCalls built from infix syntax. exprLocation(FuncCall) = leftmostLoc(fc->location, location of the first argument in list order that has one). For x AT TIME ZONE z the grammar builds timezone(z, x) located at AT, so the cursor goes to AT. Likewise a SubLink with a test expression (x IN (SELECT ...), x = ANY (SELECT ...)) points at x. Only a bare scalar sub-select points at its '('.

- **Applied:** N-11-05. The FuncCall rule now gives leftmostLoc(fc->location, first argument with a location), so x AT TIME ZONE z points at AT, and a SubLink with a test expression points at that expression, only a bare scalar sub-select at its '('.

#### R-11-OC-2

> Decision point common_table_expr (SEARCH/CYCLE): the stated reason 'nothing following a CTE is a ColId' is false. The statement-body keywords INSERT, UPDATE, DELETE_P and MERGE are unreserved and VALUES is col_name, so all are ColId tokens. The decision is still LL(1), but only because the SEARCH and CYCLE tokens cannot start a statement body and cannot follow a CTE in any other way.

- **Applied:** DP-11-21. The procedure now says the decision is LL(1) only because SEARCH and CYCLE cannot start a statement body or follow a CTE otherwise, not because no follower of a CTE is a ColId.

#### R-11-OC-3

> into_clause summary 'legal in every simple_select' is imprecise. Only the two SELECT alternatives carry into_clause. VALUES (1) INTO t (position 12) and TABLE t INTO x are syntax errors at INTO.

- **Applied:** into_clause (summary), N-11-06. The summary now says only the two SELECT alternatives carry into_clause (VALUES (1) INTO t and TABLE t INTO x fail at INTO), and N-11-06 restricts 'INTO is accepted in any set-op operand' to SELECT operands.

#### R-11-OC-4

> Decision point table_ref (suffixes and joins): 'nothing may follow [TABLESAMPLE]' should read 'no alias may follow'. Joins, ',' and WHERE still follow: SELECT \* FROM t TABLESAMPLE system (1) JOIN u ON true is accepted. REPEATABLE (...) is part of tablesample_clause.

- **Applied:** DP-11-16. 'nothing may follow it' now reads 'no alias may follow it', with joins, ',' and WHERE still allowed after TABLESAMPLE and REPEATABLE (...) counted as part of tablesample_clause.

#### R-11-OC-5

> Reason text of the test 'DECLARE no SCROLL CURSOR WITH HOLD FOR (SELECT 1) UNION SELECT 2 ORDER BY 1' is wrong: a WITH HOLD cursor does not need a transaction block (portalcmds.c calls RequireTransactionBlock only when CURSOR_OPT_HOLD is absent). The expected 'accept' is correct.

- **Applied:** T-11-029. The reason now says a WITH HOLD cursor does not need a transaction block (RequireTransactionBlock only without CURSOR_OPT_HOLD); the expected accept is unchanged.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
