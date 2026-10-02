# gram19-rd-spec / spec 11: set_clause…

> Verbatim rendering of agent `aa462dd6396996193` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`11-spec-11-set-clause.json`](11-spec-11-set-clause.json). Review fixes from later agents are NOT applied here.

### nonterminals (69)

#### nonterminals [1]

**name**: set_clause

**line**: 12785

**role**: clause

**summary**:

One SET item: set_target '=' a_expr, or '(' set_target_list ')' '=' a_expr (multi-assign; any a_expr incl. DEFAULT, ROW(), sub-SELECT).

**proposedSyntax**: SetClauseSyntax (abstract): SingleSetClauseSyntax | MultipleColumnSetClauseSyntax

**first**: ColId tokens (IDENT, unreserved, col_name keywords) | '('

#### nonterminals [2]

**name**: set_target

**line**: 12814

**role**: name

**summary**: ColId opt_indirection (.attr, .*, [i], [a:b]); check_indirection rejects a non-final '.*'.

**proposedSyntax**: SetTargetSyntax (name token + SyntaxList<IndirectionSyntax>)

**first**: ColId tokens

#### nonterminals [3]

**name**: set_target_list

**line**: 12825

**role**: list

**summary**: Comma list of set_target inside the parentheses of a multi-column SET.

**proposedSyntax**: SeparatedSyntaxList<SetTargetSyntax>

**first**: ColId tokens

#### nonterminals [4]

**name**: MergeStmt

**line**: 12838

**role**: statement

**summary**: [with_clause] MERGE INTO relation_expr_opt_alias USING table_ref ON a_expr merge_when_list returning_clause.

**proposedSyntax**: MergeStatementSyntax

**first**: WITH | WITH_LA | MERGE

#### nonterminals [5]

**name**: merge_when_list

**line**: 12858

**role**: list

**summary**: One or more WHEN clauses, any order and mix of kinds.

**proposedSyntax**: SyntaxList<MergeWhenClauseSyntax>

**first**: WHEN

#### nonterminals [6]

**name**: merge_when_clause

**line**: 12869

**role**: clause

**summary**:

WHEN kind [AND cond] THEN action; matched kinds take UPDATE/DELETE/DO NOTHING, not-matched-by-target takes INSERT/DO NOTHING.

**proposedSyntax**:

MergeWhenClauseSyntax (Action: MergeActionSyntax = MergeUpdateActionSyntax | MergeDeleteActionSyntax | MergeInsertActionSyntax | MergeDoNothingActionSyntax)

**first**: WHEN

#### nonterminals [7]

**name**: merge_when_tgt_matched

**line**: 12913

**role**: other

**summary**: WHEN MATCHED | WHEN NOT MATCHED BY SOURCE.

**proposedSyntax**: inline in MergeWhenClauseSyntax (WHEN, NOT?, MATCHED, BY?, SOURCE|TARGET? tokens)

**first**: WHEN

#### nonterminals [8]

**name**: merge_when_tgt_not_matched

**line**: 12918

**role**: other

**summary**: WHEN NOT MATCHED [BY TARGET].

**proposedSyntax**: inline in MergeWhenClauseSyntax

**first**: WHEN

#### nonterminals [9]

**name**: opt_merge_when_condition

**line**: 12923

**role**: option

**summary**: Optional AND a_expr guard before THEN.

**proposedSyntax**: inline in MergeWhenClauseSyntax (AndKeyword? + Condition ExpressionSyntax?)

**first**: AND | empty

#### nonterminals [10]

**name**: merge_update

**line**: 12928

**role**: clause

**summary**: UPDATE SET set_clause_list (no FROM/WHERE).

**proposedSyntax**: MergeUpdateActionSyntax : MergeActionSyntax

**first**: UPDATE

#### nonterminals [11]

**name**: merge_delete

**line**: 12941

**role**: clause

**summary**: Bare DELETE.

**proposedSyntax**: MergeDeleteActionSyntax : MergeActionSyntax

**first**: DELETE_P

#### nonterminals [12]

**name**: merge_insert

**line**: 12954

**role**: clause

**summary**: INSERT ['(' insert_column_list ')'] [OVERRIDING USER|SYSTEM VALUE] merge_values_clause | INSERT DEFAULT VALUES.

**proposedSyntax**: MergeInsertActionSyntax : MergeActionSyntax

**first**: INSERT

#### nonterminals [13]

**name**: merge_values_clause

**line**: 13002

**role**: clause

**summary**: Exactly one row: VALUES '(' expr_list ')'.

**proposedSyntax**: inline in MergeInsertActionSyntax (VALUES token + ValuesRowSyntax)

**first**: VALUES

#### nonterminals [14]

**name**: DeclareCursorStmt

**line**: 13015

**role**: statement

**summary**: DECLARE cursor_name cursor_options CURSOR opt_hold FOR SelectStmt.

**proposedSyntax**: DeclareCursorStatementSyntax

**first**: DECLARE

#### nonterminals [15]

**name**: cursor_name

**line**: 13027

**role**: name

**summary**: name = ColId; may be an option keyword such as scroll, no, cursor.

**proposedSyntax**: token

**first**: ColId tokens

#### nonterminals [16]

**name**: cursor_options

**line**: 13030

**role**: list

**summary**: Zero or more NO SCROLL | SCROLL | BINARY | ASENSITIVE | INSENSITIVE; repeats/conflicts not checked by grammar.

**proposedSyntax**: SyntaxList<CursorOptionSyntax>

**first**: NO | SCROLL | BINARY | ASENSITIVE | INSENSITIVE | empty

#### nonterminals [17]

**name**: opt_hold

**line**: 13038

**role**: option

**summary**: WITH HOLD | WITHOUT HOLD | empty.

**proposedSyntax**: CursorHoldSyntax? (WITH|WITHOUT + HOLD)

**first**: WITH | WITHOUT | empty

#### nonterminals [18]

**name**: SelectStmt

**line**: 13088

**role**: statement

**summary**: select_no_parens or select_with_parens, both %prec UMINUS so ')' is shifted and parens are absorbed into the SELECT.

**proposedSyntax**: SelectStatementSyntax (statement) wrapping QueryExpressionSyntax

**first**: SELECT | VALUES | TABLE | WITH | WITH_LA | '('

#### nonterminals [19]

**name**: select_with_parens

**line**: 13092

**role**: other

**summary**: '(' select_no_parens ')' | '(' select_with_parens ')'; returns the same SelectStmt node.

**proposedSyntax**: ParenthesizedQuerySyntax : QueryExpressionSyntax (one node per paren level)

**first**: '('

#### nonterminals [20]

**name**: select_no_parens

**line**: 13108

**role**: other

**summary**:

simple_select, or [with_clause] select_clause + ORDER BY/locking/limit tail (two orders); tail merged by insertSelectOptions.

**proposedSyntax**:

QueryWithClausesSyntax : QueryExpressionSyntax (With?, Body, OrderBy?, SyntaxList<QueryTailClauseSyntax> in source order); bare simple_select needs no wrapper

**first**: SELECT | VALUES | TABLE | WITH | WITH_LA | '(' (only when set-op/tail follows the parenthesized select)

#### nonterminals [21]

**name**: select_clause

**line**: 13167

**role**: other

**summary**: simple_select or select_with_parens: set-op operand and host of the tail clauses.

**proposedSyntax**: inline (QueryExpressionSyntax)

**first**: SELECT | VALUES | TABLE | '('

#### nonterminals [22]

**name**: simple_select

**line**: 13200

**role**: other

**summary**:

SELECT [ALL|DISTINCT..] targets [INTO][FROM][WHERE][GROUP BY][HAVING][WINDOW] | values_clause | TABLE relation_expr | set operation.

**proposedSyntax**: SimpleSelectSyntax | ValuesQuerySyntax | TableQuerySyntax | SetOperationQuerySyntax (all : QueryExpressionSyntax)

**first**: SELECT | VALUES | TABLE | '(' (left set-op operand)

#### nonterminals [23]

**name**: with_clause

**line**: 13276

**role**: clause

**summary**: WITH cte_list | WITH_LA cte_list (CTE named time/ordinality) | WITH RECURSIVE cte_list; location @1.

**proposedSyntax**: WithClauseSyntax

**first**: WITH | WITH_LA

#### nonterminals [24]

**name**: cte_list

**line**: 13300

**role**: list

**summary**: Comma list of common_table_expr.

**proposedSyntax**: SeparatedSyntaxList<CommonTableExpressionSyntax>

**first**: ColId tokens

#### nonterminals [25]

**name**: common_table_expr

**line**: 13305

**role**: clause

**summary**: name [(names)] AS [[NOT] MATERIALIZED] '(' PreparableStmt ')' [SEARCH ...] [CYCLE ...].

**proposedSyntax**: CommonTableExpressionSyntax

**first**: ColId tokens

#### nonterminals [26]

**name**: opt_materialized

**line**: 13320

**role**: option

**summary**: MATERIALIZED | NOT MATERIALIZED | empty.

**proposedSyntax**: inline tokens in CommonTableExpressionSyntax

**first**: MATERIALIZED | NOT | empty

#### nonterminals [27]

**name**: opt_search_clause

**line**: 13326

**role**: option

**summary**: SEARCH DEPTH|BREADTH FIRST BY columnList SET ColId, or empty.

**proposedSyntax**: CteSearchClauseSyntax?

**first**: SEARCH | empty

#### nonterminals [28]

**name**: opt_cycle_clause

**line**: 13353

**role**: option

**summary**: CYCLE columnList SET ColId [TO AexprConst DEFAULT AexprConst] USING ColId, or empty.

**proposedSyntax**: CteCycleClauseSyntax?

**first**: CYCLE | empty

#### nonterminals [29]

**name**: opt_with_clause

**line**: 13384

**role**: option

**summary**: Optional with_clause prefix of INSERT/UPDATE/DELETE/MERGE.

**proposedSyntax**: inline optional WithClauseSyntax

**first**: WITH | WITH_LA | empty

#### nonterminals [30]

**name**: into_clause

**line**: 13389

**role**: clause

**summary**: INTO OptTempTableName (SELECT INTO) or empty; legal in every simple_select.

**proposedSyntax**: IntoClauseSyntax?

**first**: INTO | empty

#### nonterminals [31]

**name**: OptTempTableName

**line**: 13409

**role**: name

**summary**:

[TEMP|TEMPORARY|LOCAL TEMP..|GLOBAL TEMP..|UNLOGGED] [TABLE] qualified_name | TABLE qualified_name | qualified_name; GLOBAL warns.

**proposedSyntax**: inline in IntoClauseSyntax (persistence tokens, TABLE?, QualifiedNameSyntax)

**first**: TEMPORARY | TEMP | LOCAL | GLOBAL | UNLOGGED | TABLE | ColId tokens

#### nonterminals [32]

**name**: opt_table

**line**: 13463

**role**: option

**summary**: Noise TABLE or empty.

**proposedSyntax**: token (optional)

**first**: TABLE | empty

#### nonterminals [33]

**name**: set_quantifier

**line**: 13467

**role**: option

**summary**: ALL | DISTINCT | empty, after UNION/INTERSECT/EXCEPT and after GROUP BY.

**proposedSyntax**: token (optional)

**first**: ALL | DISTINCT | empty

#### nonterminals [34]

**name**: distinct_clause

**line**: 13476

**role**: clause

**summary**: DISTINCT | DISTINCT ON '(' expr_list ')'.

**proposedSyntax**: DistinctClauseSyntax

**first**: DISTINCT

#### nonterminals [35]

**name**: opt_all_clause

**line**: 13481

**role**: option

**summary**: ALL or empty.

**proposedSyntax**: token (optional)

**first**: ALL | empty

#### nonterminals [36]

**name**: opt_distinct_clause

**line**: 13486

**role**: option

**summary**: distinct_clause or opt_all_clause; used only by PLpgSQL_Expr (17858).

**proposedSyntax**: inline (DistinctClauseSyntax? or ALL token)

**first**: DISTINCT | ALL | empty

#### nonterminals [37]

**name**: opt_sort_clause

**line**: 13491

**role**: option

**summary**: sort_clause or empty.

**proposedSyntax**: inline optional OrderByClauseSyntax

**first**: ORDER | empty

#### nonterminals [38]

**name**: sort_clause

**line**: 13496

**role**: clause

**summary**: ORDER BY sortby_list.

**proposedSyntax**: OrderByClauseSyntax

**first**: ORDER

#### nonterminals [39]

**name**: sortby_list

**line**: 13500

**role**: list

**summary**: Comma list of sortby.

**proposedSyntax**: SeparatedSyntaxList<SortItemSyntax>

**first**: FIRST(a_expr)

#### nonterminals [40]

**name**: sortby

**line**: 13505

**role**: clause

**summary**: a_expr USING qual_all_Op [NULLS FIRST|LAST] | a_expr [ASC|DESC] [NULLS FIRST|LAST]; SortBy location = operator or -1.

**proposedSyntax**: SortItemSyntax

**first**: FIRST(a_expr)

#### nonterminals [41]

**name**: select_limit

**line**: 13526

**role**: clause

**summary**: limit_clause [offset_clause] | offset_clause [limit_clause]; records offsetLoc.

**proposedSyntax**: inline: LimitClauseSyntax/FetchClauseSyntax and OffsetClauseSyntax kept in source order in the tail list

**first**: LIMIT | FETCH | OFFSET

#### nonterminals [42]

**name**: opt_select_limit

**line**: 13557

**role**: option

**summary**: select_limit or empty.

**proposedSyntax**: inline optional

**first**: LIMIT | FETCH | OFFSET | empty

#### nonterminals [43]

**name**: limit_clause

**line**: 13562

**role**: clause

**summary**: LIMIT value | LIMIT v ',' v (always an error) | FETCH FIRST|NEXT [value] ROW|ROWS ONLY | ... WITH TIES.

**proposedSyntax**: LimitClauseSyntax (optional comma + second expr for the error form) | FetchClauseSyntax

**first**: LIMIT | FETCH

#### nonterminals [44]

**name**: offset_clause

**line**: 13641

**role**: clause

**summary**: OFFSET a_expr | OFFSET select_fetch_first_value ROW|ROWS.

**proposedSyntax**: OffsetClauseSyntax (row/rows token optional)

**first**: OFFSET

#### nonterminals [45]

**name**: select_limit_value

**line**: 13649

**role**: expression

**summary**: a_expr, or ALL = NULL constant located at ALL.

**proposedSyntax**: inline in LimitClauseSyntax (ExpressionSyntax or ALL token)

**first**: FIRST(a_expr) | ALL

#### nonterminals [46]

**name**: select_offset_value

**line**: 13658

**role**: expression

**summary**: a_expr.

**proposedSyntax**: inline ExpressionSyntax

**first**: FIRST(a_expr)

#### nonterminals [47]

**name**: select_fetch_first_value

**line**: 13678

**role**: expression

**summary**: c_expr only (no operators, casts) or '+'/'-' I_or_F_const.

**proposedSyntax**: inline ExpressionSyntax (primary node, or PrefixUnaryExpressionSyntax over a numeric literal)

**first**: FIRST(c_expr) | '+' | '-'

#### nonterminals [48]

**name**: I_or_F_const

**line**: 13686

**role**: expression

**summary**: ICONST or FCONST after a sign.

**proposedSyntax**: token (numeric literal)

**first**: ICONST | FCONST

#### nonterminals [49]

**name**: row_or_rows

**line**: 13692

**role**: other

**summary**: Noise ROW | ROWS.

**proposedSyntax**: token

**first**: ROW | ROWS

#### nonterminals [50]

**name**: first_or_next

**line**: 13696

**role**: other

**summary**: Noise FIRST | NEXT.

**proposedSyntax**: token

**first**: FIRST_P | NEXT

#### nonterminals [51]

**name**: group_clause

**line**: 13721

**role**: clause

**summary**: GROUP BY set_quantifier group_by_list, or empty; no bare GROUP BY ALL in 19 (reverted).

**proposedSyntax**: GroupByClauseSyntax?

**first**: GROUP_P | empty

#### nonterminals [52]

**name**: group_by_list

**line**: 13740

**role**: list

**summary**: Comma list of group_by_item.

**proposedSyntax**: SeparatedSyntaxList<GroupingElementSyntax>

**first**: FIRST(a_expr) | '(' | CUBE | ROLLUP | GROUPING

#### nonterminals [53]

**name**: group_by_item

**line**: 13745

**role**: clause

**summary**: a_expr | '(' ')' | CUBE(...) | ROLLUP(...) | GROUPING SETS(...).

**proposedSyntax**:

GroupingElementSyntax (abstract): ExpressionGroupingElementSyntax | EmptyGroupingSetSyntax | CubeGroupingElementSyntax | RollupGroupingElementSyntax | GroupingSetsElementSyntax

**first**: FIRST(a_expr) | '(' | CUBE | ROLLUP | GROUPING

#### nonterminals [54]

**name**: empty_grouping_set

**line**: 13753

**role**: clause

**summary**: '(' ')' = empty grouping set at @1.

**proposedSyntax**: EmptyGroupingSetSyntax

**first**: '('

#### nonterminals [55]

**name**: rollup_clause

**line**: 13766

**role**: clause

**summary**: ROLLUP '(' expr_list ')'; wins over function call rollup(...) by precedence.

**proposedSyntax**: RollupGroupingElementSyntax

**first**: ROLLUP

#### nonterminals [56]

**name**: cube_clause

**line**: 13773

**role**: clause

**summary**: CUBE '(' expr_list ')'; wins over function call cube(...) by precedence.

**proposedSyntax**: CubeGroupingElementSyntax

**first**: CUBE

#### nonterminals [57]

**name**: grouping_sets_clause

**line**: 13780

**role**: clause

**summary**: GROUPING SETS '(' group_by_list ')' (nested items allowed).

**proposedSyntax**: GroupingSetsElementSyntax

**first**: GROUPING

#### nonterminals [58]

**name**: having_clause

**line**: 13787

**role**: clause

**summary**: HAVING a_expr or empty.

**proposedSyntax**: HavingClauseSyntax?

**first**: HAVING | empty

#### nonterminals [59]

**name**: for_locking_clause

**line**: 13792

**role**: clause

**summary**: for_locking_items, or FOR READ ONLY (alone, yields NIL).

**proposedSyntax**: SyntaxList<LockingClauseSyntax> | ForReadOnlyClauseSyntax

**first**: FOR

#### nonterminals [60]

**name**: opt_for_locking_clause

**line**: 13797

**role**: option

**summary**: for_locking_clause or empty.

**proposedSyntax**: inline optional

**first**: FOR | empty

#### nonterminals [61]

**name**: for_locking_items

**line**: 13802

**role**: list

**summary**: One or more for_locking_item.

**proposedSyntax**: SyntaxList<LockingClauseSyntax>

**first**: FOR

#### nonterminals [62]

**name**: for_locking_item

**line**: 13807

**role**: clause

**summary**: for_locking_strength [OF qualified_name_list] [NOWAIT | SKIP LOCKED].

**proposedSyntax**: LockingClauseSyntax

**first**: FOR

#### nonterminals [63]

**name**: for_locking_strength

**line**: 13819

**role**: other

**summary**: FOR UPDATE | FOR NO KEY UPDATE | FOR SHARE | FOR KEY SHARE.

**proposedSyntax**: inline tokens (in LockingClauseSyntax / OnConflictDoSelect)

**first**: FOR

#### nonterminals [64]

**name**: opt_for_locking_strength

**line**: 13826

**role**: option

**summary**: for_locking_strength or empty; only used by ON CONFLICT DO SELECT (12580, new in 19).

**proposedSyntax**: inline optional tokens

**first**: FOR | empty

#### nonterminals [65]

**name**: locked_rels_list

**line**: 13831

**role**: option

**summary**: OF qualified_name_list or empty.

**proposedSyntax**: LockedRelationsSyntax? (OF + SeparatedSyntaxList<QualifiedNameSyntax>)

**first**: OF | empty

#### nonterminals [66]

**name**: values_clause

**line**: 13842

**role**: other

**summary**: VALUES '(' expr_list ')' {',' '(' expr_list ')'}.

**proposedSyntax**: ValuesQuerySyntax (VALUES + SeparatedSyntaxList<ValuesRowSyntax>)

**first**: VALUES

#### nonterminals [67]

**name**: from_clause

**line**: 13868

**role**: clause

**summary**: FROM from_list or empty.

**proposedSyntax**: FromClauseSyntax?

**first**: FROM | empty

#### nonterminals [68]

**name**: from_list

**line**: 13873

**role**: list

**summary**: Comma list of table_ref.

**proposedSyntax**: SeparatedSyntaxList<TableReferenceSyntax>

**first**: FIRST(table_ref)

#### nonterminals [69]

**name**: table_ref

**line**: 13881

**role**: other

**summary**:

relation [alias][TABLESAMPLE] | [LATERAL] function/XMLTABLE/JSON_TABLE/subquery [alias] | joined_table | '(' joined_table ')' alias.

**proposedSyntax**:

TableReferenceSyntax (abstract): RelationTableReferenceSyntax | FunctionTableReferenceSyntax | XmlTableReferenceSyntax | JsonTableReferenceSyntax | SubqueryTableReferenceSyntax | ParenthesizedJoinTableReferenceSyntax | JoinedTableSyntax

**first**:

ColId tokens, type_func_name keywords (as function names), keyword-function starters (CURRENT_DATE, CAST, USER, COALESCE, ...), ONLY, LATERAL, ROWS, XMLTABLE, JSON_TABLE, '('


### decisionPoints (21)

#### decisionPoints [1]

**nonterminal**: MergeStmt / select_no_parens (opt_with_clause vs with_clause)

**line**: 12838

**problem**:

WITH/WITH_LA starts SELECT (select_no_parens alts 13133-13157), INSERT, UPDATE, DELETE and MERGE (opt_with_clause), at top level and in CTE bodies (PreparableStmt); the kind is known only after the whole cte_list.

**procedure**:

If token is WITH or WITH_LA: parse with_clause completely. Then dispatch on the current token: SELECT/VALUES/TABLE/'(' -> select_no_parens using this with_clause (body = full set-op expression, then tail); INSERT -> InsertStmt; UPDATE -> UpdateStmt; DELETE_P -> DeleteStmt; MERGE -> MergeStmt; else syntax error at that token. Inside select_with_parens only the select continuation is allowed (DML after WITH there is an error at the DML keyword).

**lookahead**: entire with_clause, then 1

##### examples (3)

- WITH x AS (SELECT 1) MERGE INTO t USING x ON true WHEN MATCHED THEN DELETE
- WITH x AS (SELECT 1) (SELECT * FROM x) ORDER BY 1
- WITH x AS (SELECT 1)   -> syntax error at end of input

#### decisionPoints [2]

**nonterminal**: with_clause

**line**: 13291

**problem**: RECURSIVE is unreserved and may itself be the first CTE name.

**procedure**:

After WITH (never after WITH_LA): if token == RECURSIVE and the next token is a ColId token (IDENT, unreserved, col_name keyword), consume RECURSIVE as keyword; otherwise RECURSIVE is the CTE name (must be followed by '(' or AS). For bad input both readings fail at the same next token.

**lookahead**: 2

##### examples (3)

- WITH recursive AS (SELECT 1) SELECT * FROM recursive
- WITH recursive(n) AS (SELECT 1) SELECT 1
- WITH RECURSIVE recursive AS (SELECT 1) SELECT 1

#### decisionPoints [3]

**nonterminal**: SelectStmt / select_with_parens / select_no_parens

**line**: 13088

**problem**:

A leading '(' may be the whole query (select_with_parens) or the first select_clause of a select_no_parens (set-op operand or host of ORDER BY/LIMIT/OFFSET/FETCH/FOR); content may itself be parenthesized. Bison defers by absorbing parens (%prec UMINUS).

**procedure**:

ParseSelectWithParens(): consume '('; if token=='(' { inner=ParseSelectWithParens(); body = token in {UNION,INTERSECT,EXCEPT,ORDER,LIMIT,OFFSET,FETCH,FOR} ? ContinueSelectNoParens(firstOperand=inner) : inner } else if token in {SELECT,VALUES,TABLE,WITH,WITH_LA} body=ParseSelectNoParens() else syntax error at token; expect ')' (error at current token). SelectStmt: if '(' then s=ParseSelectWithParens() and continue as select_no_parens iff the next token is in the continuation set above; else ParseSelectNoParens(). VALUES here is always values_clause (needs '(').

**lookahead**: 1 after each closing ')'

##### examples (3)

- ((SELECT 1))
- ((SELECT 1) UNION SELECT 2) ORDER BY 1
- (SELECT 1) x   -> syntax error at or near "x"

#### decisionPoints [4]

**nonterminal**: select_no_parens

**line**: 13108

**problem**:

Optional ORDER BY, locking and limit clauses with two permitted orders; a stray clause is a syntax error only after the select_no_parens action (insertSelectOptions) has run.

**procedure**:

After select_clause: if ORDER -> sort_clause. Then if FOR -> for_locking_clause, then if LIMIT/OFFSET/FETCH -> select_limit; elif LIMIT/OFFSET/FETCH -> select_limit, then if FOR -> for_locking_clause. select_limit = (LIMIT|FETCH clause [OFFSET clause]) | (OFFSET clause [LIMIT|FETCH clause]). When a tail or with_clause exists, run the insertSelectOptions checks BEFORE returning; the caller then reports any syntax error at the following token (Bison's default reductions reach the action first).

**lookahead**: 1

##### examples (3)

- SELECT 1 FOR UPDATE LIMIT 1
- SELECT 1 LIMIT 1 FOR UPDATE LIMIT 2   -> syntax error at second LIMIT
- (SELECT 1 ORDER BY 1) ORDER BY 2 OFFSET 1 OFFSET 2   -> multiple ORDER BY clauses not allowed

#### decisionPoints [5]

**nonterminal**: simple_select

**line**: 13200

**problem**:

SELECT DISTINCT requires a non-empty target_list (avoids DISTINCT ON vs INSERT...ON CONFLICT conflict) while SELECT [ALL] has an optional one.

**procedure**:

After SELECT: if DISTINCT -> consume; if ON -> ON '(' expr_list ')' (ON never ends the clause here); then target_list is mandatory (syntax error at the token if it cannot start target_el). Else optional ALL, then parse target_list iff token in FIRST(a_expr) or '*', else empty. Then INTO, FROM, WHERE, GROUP BY, HAVING, WINDOW in this fixed order, each optional and introduced by a reserved keyword.

**lookahead**: 1

##### examples (3)

- SELECT ALL FROM t
- SELECT DISTINCT FROM t   -> syntax error at or near "FROM"
- INSERT INTO t SELECT DISTINCT ON CONFLICT DO NOTHING   -> error at "CONFLICT"

#### decisionPoints [6]

**nonterminal**: simple_select (set operations)

**line**: 13254

**problem**: Left-recursive select_clause UNION|INTERSECT|EXCEPT set_quantifier select_clause resolved by token precedence.

**procedure**:

Precedence climbing: ParseSetOp(min): left=ParseSelectPrimary() (SELECT..., VALUES..., TABLE relation_expr, or select_with_parens); while token is UNION/EXCEPT (level 1) or INTERSECT (level 2) with level>=min: consume, optional ALL|DISTINCT, right=ParseSetOp(level+1); left=SetOp(left,right). Right operand must start with SELECT/VALUES/TABLE/'(' (WITH or other -> syntax error there). ORDER BY/LIMIT/FOR/WITH bind only to the whole expression.

**lookahead**: 1

##### examples (3)

- SELECT 1 UNION SELECT 2 INTERSECT SELECT 3   -> 1 UNION (2 INTERSECT 3)
- SELECT 1 EXCEPT SELECT 2 UNION SELECT 3   -> (1 EXCEPT 2) UNION 3
- SELECT 1 UNION WITH x AS (SELECT 1) SELECT 2   -> error at "WITH"

#### decisionPoints [7]

**nonterminal**: OptTempTableName

**line**: 13409

**problem**:

TEMP, TEMPORARY, LOCAL, GLOBAL, UNLOGGED are unreserved: they may be the persistence keyword or the (first part of the) table name.

**procedure**:

After INTO: TEMP|TEMPORARY|UNLOGGED is the keyword iff next token is TABLE or a ColId token; then optional TABLE, qualified_name. LOCAL|GLOBAL is the keyword iff next is TEMP|TEMPORARY; then optional TABLE, qualified_name (GLOBAL: WARNING after qualified_name completes). TABLE -> TABLE qualified_name. Otherwise qualified_name beginning with the token as ColId. Error positions agree with Bison in both readings.

**lookahead**: 2

##### examples (3)

- SELECT * INTO temp FROM t   (table named temp)
- SELECT 1 INTO global x   -> syntax error at or near "x"
- SELECT 1 INTO local temp.x   -> syntax error at or near "."

#### decisionPoints [8]

**nonterminal**: sortby

**line**: 13505

**problem**: End of the sort key and its modifiers; NULLS is unreserved but the filter makes it NULLS_LA before FIRST/LAST.

**procedure**:

Parse a_expr (stops at USING, ASC, DESC, NULLS_LA, ',' and non-operators). Then USING -> qual_all_Op (Op | MathOp | OPERATOR '(' any_operator ')'); else optional ASC|DESC; then optional NULLS_LA FIRST_P|LAST_P. A key beginning with NULLS_LA (column nulls followed by first/last) is a syntax error at that token.

**lookahead**: 1 (filtered)

##### examples (3)

- SELECT 1 ORDER BY a USING < NULLS LAST
- SELECT 1 ORDER BY nulls NULLS FIRST
- SELECT 1 ORDER BY nulls first   -> syntax error at or near "nulls"

#### decisionPoints [9]

**nonterminal**: limit_clause (LIMIT)

**line**: 13575

**problem**: LIMIT value may be followed by ',' value (MySQL form) which is parsed and then rejected by the action.

**procedure**:

LIMIT: ALL -> ALL value, else a_expr. If next is ',': consume, parse a_expr; immediately when that a_expr is complete raise LIMIT #,# (position LIMIT, with hint), before looking at the following token.

**lookahead**: 1

##### examples (3)

- SELECT 1 LIMIT ALL
- SELECT 1 LIMIT 1, 2   -> LIMIT #,# syntax is not supported
- SELECT 1 LIMIT 1,   -> syntax error at end of input

#### decisionPoints [10]

**nonterminal**: limit_clause (FETCH)

**line**: 13591

**problem**:

The count is optional and ROW/ROWS may be the noise word or the start of a c_expr (columns row/rows, ROW(...)); the count is c_expr only.

**procedure**:

FETCH, require FIRST_P|NEXT. If token in {ROW,ROWS} and next in {ONLY, WITH} -> no count. Elif token is '+'|'-' -> require ICONST|FCONST (error at that token otherwise). Else parse a c_expr (primary only: no infix/prefix operators, '::', COLLATE, IS...). Then require ROW|ROWS (error at current token, e.g. '+' or '::'), then ONLY or WITH TIES (plain WITH; WITH_LA errors at WITH).

**lookahead**: 2

##### examples (3)

- SELECT 1 FETCH FIRST ROW ONLY
- SELECT 1 FETCH FIRST rows ROWS ONLY   (count = column rows)
- SELECT 1 FETCH FIRST 1 + 1 ROWS ONLY   -> syntax error at or near "+"

#### decisionPoints [11]

**nonterminal**: offset_clause

**line**: 13641

**problem**:

OFFSET a_expr vs OFFSET select_fetch_first_value row_or_rows: Bison reduces c_expr (or '+'/'-' constant) to select_fetch_first_value only when ROW/ROWS follows.

**procedure**:

Parse a_expr while recording whether the result is (a) a bare c_expr with no a_expr-level operator/postfix applied, or (b) '+'/'-' applied directly to one ICONST/FCONST token. If the next token is ROW|ROWS: accept it if (a) or (b), otherwise syntax error at ROW/ROWS. Else plain OFFSET a_expr.

**lookahead**: 1 after the expression

##### examples (3)

- SELECT 1 OFFSET -1 ROWS
- SELECT 1 OFFSET (1 + 1) ROWS
- SELECT 1 OFFSET 1 + 1 ROWS   -> syntax error at or near "ROWS"

#### decisionPoints [12]

**nonterminal**: group_by_item

**line**: 13745

**problem**:

'(' may start an empty grouping set or an a_expr; CUBE/ROLLUP (unreserved) may be function or column names; GROUPING (col_name) may be GROUPING SETS, GROUPING(...) or a column.

**procedure**:

'(' followed by ')' -> empty_grouping_set. CUBE|ROLLUP followed by '(' -> cube/rollup clause (precedence; never a function call at item start; the item ends at its ')', so a following operator is a syntax error). GROUPING followed by SETS -> grouping_sets_clause (recursive group_by_list). Otherwise a_expr (CUBE/ROLLUP/GROUPING not followed by '('/SETS are column refs; GROUPING '(' is the GROUPING() function).

**lookahead**: 2

##### examples (3)

- SELECT a FROM t GROUP BY GROUPING SETS ((), (a), CUBE (a))
- SELECT a FROM t GROUP BY cube   (column)
- SELECT a FROM t GROUP BY cube(a) + 1   -> syntax error at or near "+"

#### decisionPoints [13]

**nonterminal**: for_locking_clause

**line**: 13792

**problem**: FOR READ ONLY and locking items share FOR; items repeat while FOR follows.

**procedure**:

At FOR: if next is READ -> FOR READ ONLY (complete; any further FOR is a syntax error at that FOR). Else loop: FOR then UPDATE | NO KEY UPDATE | SHARE | KEY SHARE (syntax error at the token otherwise, e.g. READ), optional OF qualified_name_list, optional NOWAIT | SKIP LOCKED; repeat while token == FOR.

**lookahead**: 2

##### examples (3)

- SELECT 1 FOR UPDATE OF a, b NOWAIT FOR SHARE SKIP LOCKED
- SELECT 1 FOR READ ONLY FOR UPDATE   -> error at second "FOR"
- SELECT 1 FOR UPDATE FOR READ ONLY   -> error at "READ"

#### decisionPoints [14]

**nonterminal**: table_ref (leading '(')

**line**: 13927

**problem**:

'(' at a FROM item may open a subquery (select_with_parens, possibly nested or with set-op/tail inside) or a parenthesized joined_table (alt 9 / alt 10 with alias); the left join operand may itself be a parenthesized subquery or join.

**procedure**:

ParseParenItem(): consume '('. (a) token in {SELECT,TABLE,WITH,WITH_LA} or (VALUES and next '(') -> select_no_parens, expect ')' -> Subquery. (b) token '(' -> inner=ParseParenItem(); if inner is Subquery: continuation token {UNION,INTERSECT,EXCEPT,ORDER,LIMIT,OFFSET,FETCH,FOR} -> continue select_no_parens, expect ')' -> Subquery; ')' -> consume -> Subquery; else left = inner + opt_alias_clause. If inner is ParenJoin: AS/ColId token -> left = inner + alias_clause; join keyword -> left = inner; ')' -> consume -> ParenJoin; else syntax error at token. (c) else left = non-paren table primary. For (b)-left and (c): require >=1 join step (else syntax error at token), join loop, expect ')' -> ParenJoin. Caller: Subquery -> + opt_alias_clause; ParenJoin -> AS/ColId follows ? alias_clause (alt 10) : joined_table (alt 9); then join loop. After LATERAL only select_with_parens is allowed.

**lookahead**: 1 (2 for VALUES), recursive bottom-up classification, no backtracking

##### examples (3)

- SELECT * FROM ((SELECT 1) s JOIN t ON true)
- SELECT * FROM ((SELECT 1)) AS s
- SELECT * FROM (t)   -> syntax error at or near ")"

#### decisionPoints [15]

**nonterminal**: table_ref (name / keyword dispatch)

**line**: 13881

**problem**:

relation_expr, func_table, xmltable, json_table and ROWS FROM share leading names; keyword categories decide which readings exist.

**procedure**:

LATERAL -> '(' select_with_parens | XMLTABLE '(' | JSON_TABLE '(' | func_table. ONLY -> relation_expr. ROWS + FROM -> ROWS FROM. XMLTABLE/JSON_TABLE + '(' -> xmltable/json_table. CURRENT_DATE, CURRENT_TIME[STAMP], LOCALTIME[STAMP], CURRENT_ROLE, CURRENT_USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG, CURRENT_SCHEMA, CAST, COLLATION FOR -> func_table. col_name keywords with special syntax (COALESCE, EXTRACT, GREATEST, LEAST, NULLIF, NORMALIZE, OVERLAY, POSITION, SUBSTRING, TREAT, TRIM, XML*, JSON*, MERGE_ACTION) + '(' -> func_table, else ColId. Other type_func_name keyword (LEFT, JOIN, ...) -> function name, '(' required next (error at the following token). IDENT/unreserved/col_name -> ColId [indirection]; '(' -> func_application (a single col_name keyword + '(' errors at '('); else relation_expr (optional '*'). qualified_name/func_name checks per their chunks.

**lookahead**: 2

##### examples (3)

- SELECT * FROM current_date
- SELECT * FROM values   (relation named values)
- SELECT * FROM left   -> syntax error at end of input

#### decisionPoints [16]

**nonterminal**: table_ref (suffixes and joins)

**line**: 13886

**problem**: Optional alias/TABLESAMPLE after a primary, then left-recursive joined_table with %left join precedence.

**procedure**:

relation_expr -> optional alias ([AS] ColId ['(' name_list ')']) then optional TABLESAMPLE clause (TABLESAMPLE is type_func_name, never an alias; nothing may follow it). func_table -> func_alias_clause; subquery/XMLTABLE/JSON_TABLE -> opt_alias_clause. Bare alias = any ColId token (no follower of table_ref is a ColId). Join loop: CROSS JOIN -> right = single primary; NATURAL [join_type] JOIN -> right = single primary; [FULL|LEFT|RIGHT [OUTER] | INNER] JOIN -> right = full table_ref with its own join loop, then ON a_expr | USING (...) mandatory (syntax error at the token otherwise).

**lookahead**: 1

##### examples (3)

- SELECT * FROM t AS x TABLESAMPLE system (1)
- SELECT * FROM t TABLESAMPLE system (1) AS x   -> error at "AS"
- SELECT * FROM a JOIN b JOIN c ON true   -> syntax error at end of input

#### decisionPoints [17]

**nonterminal**: merge_when_clause

**line**: 12869

**problem**: Match kind needs up to 5 tokens (WHEN NOT MATCHED BY SOURCE) and restricts the allowed actions.

**procedure**:

WHEN; MATCHED -> matched; NOT MATCHED then BY SOURCE -> matched (by source), BY TARGET or no BY -> not-matched (BY + other -> error at that token). Optional AND a_expr, THEN. Matched: UPDATE SET set_clause_list | DELETE | DO NOTHING. Not-matched: INSERT ... | DO NOTHING. Any other token, incl. the other kind's action keyword, -> syntax error at it. merge_insert after INSERT: '(' cols ')' then [OVERRIDING ... VALUE] VALUES; OVERRIDING USER|SYSTEM VALUE VALUES; VALUES; DEFAULT VALUES. One VALUES row only; then WHEN, RETURNING or end.

**lookahead**: incremental, up to 5

##### examples (3)

- ... WHEN NOT MATCHED BY SOURCE THEN DELETE
- MERGE INTO t USING s ON true WHEN MATCHED THEN INSERT VALUES (1)   -> error at "INSERT"
- ... WHEN NOT MATCHED THEN INSERT VALUES (1), (2)   -> error at ","

#### decisionPoints [18]

**nonterminal**: MergeStmt (target alias)

**line**: 12838

**problem**: relation_expr_opt_alias (14246) is shared with UPDATE/DELETE; its %prec UMINUS makes SET never a bare alias.

**procedure**:

After the target relation_expr: AS -> AS ColId; ColId token other than SET -> bare alias; SET or anything else -> no alias (then USING required: 'MERGE INTO t set USING' fails at set).

**lookahead**: 1

##### examples (3)

- MERGE INTO t AS set USING s ON true WHEN MATCHED THEN DELETE
- MERGE INTO t x USING s ON true WHEN MATCHED THEN DELETE
- MERGE INTO t set USING s ON true WHEN MATCHED THEN DELETE   -> error at "set"

#### decisionPoints [19]

**nonterminal**: MergeStmt (USING table_ref ON)

**line**: 12838

**problem**: MERGE's ON follows a full table_ref whose qualified joins consume their own ON/USING.

**procedure**: Parse USING table_ref with the complete join loop; then require ON a_expr; then require at least one WHEN clause.

**lookahead**: 1

##### examples (3)

- MERGE INTO t USING a JOIN b ON a.x = b.x ON t.x = a.x WHEN MATCHED THEN DELETE
- MERGE INTO t USING a JOIN b ON true WHEN MATCHED THEN DELETE   -> error at "WHEN"
- MERGE INTO t USING a, b ON true WHEN MATCHED THEN DELETE   -> error at ","

#### decisionPoints [20]

**nonterminal**: DeclareCursorStmt

**line**: 13015

**problem**: Cursor options are unreserved keywords that can also be the cursor name.

**procedure**:

Token after DECLARE is always cursor_name (ColId: scroll, no, insensitive, asensitive, cursor, hold are valid names; BINARY is type_func_name -> error). Then loop: NO (must be followed by SCROLL), SCROLL, BINARY, ASENSITIVE, INSENSITIVE; require CURSOR; optional WITH HOLD | WITHOUT HOLD; FOR; SelectStmt.

**lookahead**: 1

##### examples (3)

- DECLARE scroll CURSOR FOR SELECT 1   (cursor named scroll)
- DECLARE c NO CURSOR FOR SELECT 1   -> error at "CURSOR"
- DECLARE binary CURSOR FOR SELECT 1   -> error at "binary"

#### decisionPoints [21]

**nonterminal**: common_table_expr (SEARCH/CYCLE)

**line**: 13305

**problem**: SEARCH/CYCLE are unreserved; CYCLE has a short and a long form; marker values are AexprConst.

**procedure**:

After the body ')': SEARCH -> DEPTH|BREADTH FIRST BY columnList SET ColId; then CYCLE -> columnList SET ColId, then TO AexprConst DEFAULT AexprConst USING ColId, or USING ColId. LL(1) because nothing following a CTE (',' or a statement-body keyword) is a ColId. AexprConst has no sign or expression: '-' there is a syntax error.

**lookahead**: 1

##### examples (3)

- WITH RECURSIVE x(n) AS (SELECT 1) SEARCH BREADTH FIRST BY n SET o SELECT * FROM x
- WITH RECURSIVE x(n) AS (SELECT 1) CYCLE n SET c USING p SELECT * FROM x
- WITH x AS (SELECT 1) CYCLE a SET c TO -1 DEFAULT 0 USING p SELECT 1   -> error at "-"


### precedenceUses (9)

#### precedenceUses [1]

**line**: 13088

**rule**: SelectStmt: select_no_parens %prec UMINUS

**prec**: UMINUS (%right, 900) < ')' (%left, 902)

**effect**:

S/R with '(' select_no_parens . ')' where an enclosing '(' could also open select_with_parens (e.g. RuleActionList DO ( ... )): shift ')', i.e. the parenthesis belongs to the SELECT.

#### precedenceUses [2]

**line**: 13089

**rule**: SelectStmt: select_with_parens %prec UMINUS

**prec**: UMINUS < ')'

**effect**: Same for '(' select_with_parens . ')': extra parentheses are always absorbed into nested select_with_parens.

#### precedenceUses [3]

**line**: 13254

**rule**: simple_select: select_clause UNION set_quantifier select_clause

**prec**: UNION (%left, 834; same level as EXCEPT)

**effect**:

After a complete UNION, lookahead UNION/EXCEPT -> reduce (left-assoc); lookahead INTERSECT -> shift (INTERSECT binds tighter).

#### precedenceUses [4]

**line**: 13258

**rule**: simple_select: select_clause INTERSECT set_quantifier select_clause

**prec**: INTERSECT (%left, 835)

**effect**: Lookahead UNION/EXCEPT/INTERSECT -> reduce: INTERSECT is left-assoc and higher than UNION/EXCEPT.

#### precedenceUses [5]

**line**: 13262

**rule**: simple_select: select_clause EXCEPT set_quantifier select_clause

**prec**: EXCEPT (%left, 834)

**effect**: Like UNION: (a EXCEPT b) UNION c, a EXCEPT (b INTERSECT c).

#### precedenceUses [6]

**line**: 13766

**rule**: rollup_clause: ROLLUP '(' expr_list ')'

**prec**: ROLLUP (%nonassoc IDENT level, 891) < '(' (902)

**effect**:

S/R between reducing unreserved_keyword: ROLLUP (function/column name) and shifting '(' -> shift: ROLLUP( at a group_by_item start is always a grouping set; rollup(...) is a function only inside an a_expr.

#### precedenceUses [7]

**line**: 13773

**rule**: cube_clause: CUBE '(' expr_list ')'

**prec**: CUBE (891) < '('

**effect**: Same as ROLLUP: GROUP BY cube(a) + 1 is a syntax error at '+'.

#### precedenceUses [8]

**line**: 12838

**rule**: MergeStmt via relation_expr_opt_alias: relation_expr %prec UMINUS (14246)

**prec**: UMINUS > SET (891)

**effect**:

LALR state shared by UPDATE/DELETE/MERGE: after the target relation SET is never a bare alias (reduce); MERGE INTO t set USING ... fails at set; AS set works.

#### precedenceUses [9]

**line**: 13945

**rule**: table_ref: joined_table (joined_table rules 13989-14075)

**prec**: %left JOIN CROSS LEFT FULL RIGHT INNER_P NATURAL (912)

**effect**:

After table_ref CROSS JOIN table_ref or NATURAL [join_type] JOIN table_ref with a join-keyword lookahead -> reduce (left-assoc, single-primary right operand); qualified [join_type] JOIN cannot reduce before join_qual, so its right operand absorbs following joins and each join needs its own ON/USING.


### actionChecks (8)

#### actionChecks [1]

**line**: 12819

**nonterminal**: set_target

**message**: improper use of "*" at or near "<lookahead text>"  (or: improper use of "*" at end of input)

**sqlstate**: 42601

**position**:

current lookahead = token following the set_target (a lookahead is read because '.'/'[' are shiftable): normally '=', ',' or ')', but any token, since the reduction is the default

**condition**:

check_indirection(opt_indirection): an A_Star ('.*') that is not the last indirection element, e.g. SET a.*.b = 1 (a final .* is accepted)

#### actionChecks [2]

**line**: 19349

**nonterminal**: select_no_parens (alts 13110-13164 via insertSelectOptions)

**message**: multiple ORDER BY clauses not allowed

**sqlstate**: 42601

**position**:

exprLocation(this level's sort list): first sort key with a known location (SortBy -> its expression; A_Indirection gives -1 so the next key is used; none -> no cursor)

**condition**:

this level adds sort_clause and the target SelectStmt (inner parenthesized select, all paren levels merged) already has sortClause; checked first

#### actionChecks [3]

**line**: 19360

**nonterminal**: select_no_parens (via insertSelectOptions)

**message**: multiple OFFSET clauses not allowed

**sqlstate**: 42601

**position**: offsetLoc = OFFSET keyword of this level's select_limit

**condition**:

this level has an OFFSET and the target already has limitOffset; checked after ORDER BY, before LIMIT even if LIMIT is written first

#### actionChecks [4]

**line**: 19369

**nonterminal**: select_no_parens (via insertSelectOptions)

**message**: multiple LIMIT clauses not allowed

**sqlstate**: 42601

**position**: countLoc = LIMIT or FETCH keyword of this level's limit_clause

**condition**:

this level has a count (LIMIT n, LIMIT ALL = NULL const, FETCH with or without count = const 1) and the target already has limitCount

#### actionChecks [5]

**line**: 19380

**nonterminal**: select_no_parens (via insertSelectOptions)

**message**: WITH TIES cannot be specified without ORDER BY clause

**sqlstate**: 42601

**position**: optionLoc = the WITH of WITH TIES (@5 or @4 of limit_clause)

**condition**: this level's FETCH uses WITH TIES and the target has no sortClause after merging this level's ORDER BY

#### actionChecks [6]

**line**: 19393

**nonterminal**: select_no_parens (via insertSelectOptions)

**message**: SKIP LOCKED and WITH TIES options cannot be used together

**sqlstate**: 42601

**position**: optionLoc = the WITH of WITH TIES

**condition**:

WITH TIES at this level and any item of the merged locking list (inner levels + this level) has SKIP LOCKED; checked after the ORDER BY test

#### actionChecks [7]

**line**: 19405

**nonterminal**: select_no_parens (alts 13133-13157 via insertSelectOptions)

**message**: multiple WITH clauses not allowed

**sqlstate**: 42601

**position**: exprLocation(withClause) = WITH/WITH_LA keyword of this level's with_clause

**condition**:

with_clause select_clause where select_clause is a parenthesized select whose SelectStmt already has a withClause; checked last

#### actionChecks [8]

**line**: 13578

**nonterminal**: limit_clause

**message**: LIMIT #,# syntax is not supported

**sqlstate**: 42601

**position**: @1 = LIMIT keyword

**hint**: Use separate LIMIT and OFFSET clauses.

**condition**:

LIMIT select_limit_value ',' select_offset_value; raised on reduction right after the second a_expr completes (syntax errors inside either value come first)


### notices (2)

#### notices [1]

**level**: WARNING

**line**: 13432

**message**:

GLOBAL is deprecated in temporary table creation -- SQLSTATE 01000, position @1 (GLOBAL); OptTempTableName: GLOBAL TEMPORARY opt_table qualified_name; emitted when the rule reduces (after qualified_name, before any later error); parsing continues

#### notices [2]

**level**: WARNING

**line**: 13440

**message**: GLOBAL is deprecated in temporary table creation -- same for GLOBAL TEMP opt_table qualified_name


### crossRefs (35)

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

### tests (30)

#### tests [1]

**sql**: WITH recursive AS (SELECT 1) SELECT * FROM recursive

**expect**: accept

**reason**: RECURSIVE followed by AS reduces to the CTE name (ColId), not the RECURSIVE keyword

#### tests [2]

**sql**: WITH time AS (SELECT 1 AS a) SELECT a FROM time

**expect**: accept

**reason**: WITH before TIME is filtered to WITH_LA; with_clause has a WITH_LA cte_list alternative

#### tests [3]

**sql**: SELECT * FROM (values JOIN b ON true)

**expect**: accept

**reason**:

VALUES not followed by '(' is a col_name ColId (relation named values) inside a parenthesized joined_table; analysis fails later

#### tests [4]

**sql**: SELECT * FROM ((SELECT 1) AS s JOIN (SELECT 2) u ON true) AS j

**expect**: accept

**reason**: inner select_with_parens plus alias becomes the left join operand; '(' joined_table ')' alias_clause

#### tests [5]

**sql**: SELECT * FROM (t)

**expect**: reject

**reason**: syntax error at or near ")" (position 17): a parenthesized table_ref must contain a join

#### tests [6]

**sql**: SELECT * FROM ((a JOIN b ON true) AS x)

**expect**: reject

**reason**:

syntax error at or near ")" (final one, position 39): an aliased parenthesized join is a table_ref, not a joined_table, and needs a further join

#### tests [7]

**sql**: SELECT 1 ORDER BY 1 UNION SELECT 2

**expect**: reject

**reason**: syntax error at or near "UNION" (position 21): set operations cannot follow the ORDER BY tail without parentheses

#### tests [8]

**sql**: SELECT 1 OFFSET -1 ROWS FETCH FIRST ROWS ONLY

**expect**: accept

**reason**: '-' I_or_F_const row_or_rows OFFSET form; FETCH with no count because ROWS is followed by ONLY

#### tests [9]

**sql**: SELECT 1 FETCH FIRST rows ROWS ONLY

**expect**: accept

**reason**:

raw parser accepts: first ROWS is a c_expr (column rows) because the next token is ROWS, not ONLY/WITH (analysis then fails)

#### tests [10]

**sql**: SELECT 1 OFFSET 1 + 1 ROWS

**expect**: reject

**reason**: syntax error at or near "ROWS" (position 23): only a bare c_expr or signed constant may precede ROW/ROWS

#### tests [11]

**sql**: SELECT 1 FETCH FIRST 1 + 1 ROWS ONLY

**expect**: reject

**reason**: syntax error at or near "+" (position 24): select_fetch_first_value is c_expr only

#### tests [12]

**sql**: SELECT 1 LIMIT 1, 2

**expect**: reject

**reason**: ERROR 42601 LIMIT #,# syntax is not supported, HINT Use separate LIMIT and OFFSET clauses., position 10 (LIMIT)

#### tests [13]

**sql**: (SELECT 1 ORDER BY 1) ORDER BY 2

**expect**: reject

**reason**: multiple ORDER BY clauses not allowed (42601), position 32 (the 2)

#### tests [14]

**sql**: (SELECT 1 ORDER BY 1) ORDER BY 2 OFFSET 1 OFFSET 2

**expect**: reject

**reason**:

multiple ORDER BY clauses not allowed at position 32: the select_no_parens action runs by default reduction before the syntax error at the second OFFSET

#### tests [15]

**sql**: (SELECT 1 OFFSET 1 LIMIT 1) LIMIT 2 OFFSET 2

**expect**: reject

**reason**: multiple OFFSET clauses not allowed at position 37 (outer OFFSET); OFFSET is checked before LIMIT

#### tests [16]

**sql**: (SELECT 1 LIMIT ALL) LIMIT 1

**expect**: reject

**reason**: multiple LIMIT clauses not allowed at position 22: LIMIT ALL stores a NULL constant, so it counts as a LIMIT

#### tests [17]

**sql**: SELECT 1 FETCH FIRST 1 ROW WITH TIES

**expect**: reject

**reason**: WITH TIES cannot be specified without ORDER BY clause (42601), position 28 (WITH)

#### tests [18]

**sql**: SELECT 1 ORDER BY 1 FETCH FIRST 1 ROW WITH TIES FOR UPDATE SKIP LOCKED

**expect**: reject

**reason**: SKIP LOCKED and WITH TIES options cannot be used together (42601), position 39 (WITH)

#### tests [19]

**sql**: WITH a AS (SELECT 1) (WITH b AS (SELECT 2) SELECT 3)

**expect**: reject

**reason**: multiple WITH clauses not allowed (42601), position 1 (outer WITH)

#### tests [20]

**sql**: UPDATE t SET a.*.b = 1

**expect**: reject

**reason**: improper use of "*" at or near "=" (42601, position 20): check_indirection in set_target, reported at the lookahead

#### tests [21]

**sql**: MERGE INTO t set USING s ON true WHEN MATCHED THEN DELETE

**expect**: reject

**reason**: syntax error at or near "set" (position 14): relation_expr_opt_alias %prec UMINUS never takes SET as a bare alias

#### tests [22]

**sql**: MERGE INTO t USING s ON true WHEN MATCHED THEN INSERT VALUES (1)

**expect**: reject

**reason**: syntax error at or near "INSERT" (position 48): MATCHED clauses allow only UPDATE/DELETE/DO NOTHING

#### tests [23]

**sql**:

MERGE INTO t USING s ON t.a = s.a WHEN MATCHED AND s.b > 0 THEN UPDATE SET (b, c) = (s.b, s.c) WHEN NOT MATCHED BY SOURCE THEN DO NOTHING WHEN NOT MATCHED BY TARGET THEN INSERT (a) OVERRIDING USER VALUE VALUES (DEFAULT) RETURNING *

**expect**: accept

**reason**: all MERGE WHEN kinds, condition, multi-column SET, OVERRIDING, DEFAULT in VALUES, RETURNING

#### tests [24]

**sql**: SELECT a FROM t GROUP BY DISTINCT GROUPING SETS ((), (a), ROLLUP (a), CUBE (a, b)), cube

**expect**: accept

**reason**: set_quantifier DISTINCT, nested grouping elements, empty set; trailing cube without '(' is a column reference

#### tests [25]

**sql**: SELECT a FROM t GROUP BY cube(a) + 1

**expect**: reject

**reason**:

syntax error at or near "+" (position 34): CUBE '(' is always a cube_clause at item start (precedence), which cannot be an operand

#### tests [26]

**sql**: SELECT 1 ORDER BY nulls first

**expect**: reject

**reason**: syntax error at or near "nulls" (position 19): NULLS before FIRST becomes NULLS_LA, which cannot start an a_expr

#### tests [27]

**sql**: SELECT 1 INTO GLOBAL TEMP t

**expect**: accept

**reason**: accepted with WARNING GLOBAL is deprecated in temporary table creation at position 15 (GLOBAL)

#### tests [28]

**sql**: SELECT 1 INTO global x

**expect**: reject

**reason**: syntax error at or near "x" (position 22): GLOBAL not followed by TEMP/TEMPORARY is the table name

#### tests [29]

**sql**: DECLARE no SCROLL CURSOR WITH HOLD FOR (SELECT 1) UNION SELECT 2 ORDER BY 1

**expect**: accept

**reason**:

cursor named no (ColId), SCROLL option, WITH HOLD, SelectStmt starting with a parenthesized set-op operand plus ORDER BY (raw parse; execution needs a transaction block)

#### tests [30]

**sql**: SELECT DISTINCT FROM t

**expect**: reject

**reason**: syntax error at or near "FROM" (position 17): SELECT DISTINCT requires a non-empty target_list


### notes (13)

- Default reductions: on an erroneous lookahead, Bison reduces every construct that can be complete before it detects the error. So action errors (insertSelectOptions, LIMIT #,#, set_target check_indirection) and the GLOBAL WARNING come before a syntax error at the next token. I checked that each of these reductions is the default reduction of its state; for select_clause sort_clause, FOLLOW(select_no_parens) has 6 tokens vs 4 for opt_sort_clause. RD rule: run each construct's checks when it completes, before the caller looks at the next token. Never pre-validate followers inside optional-clause sequences.
- parser_yyerror (check_indirection) reports at the current lookahead, i.e. the token after the construct, or 'at end of input'. ereport positions use parser_errposition, which is a 1-based character offset; -1 gives no cursor.
- insertSelectOptions writes into the innermost SelectStmt node, because select_with_parens returns $2. Conflict checks must use the state accumulated over all paren levels: sortClause, limitOffset, limitCount, limitOption, the concatenated locking list and withClause. A set-operation node only carries clauses attached at its own level. Check order: ORDER BY, OFFSET, LIMIT, WITH TIES without ORDER BY, SKIP LOCKED with WITH TIES, WITH.
- Assert hazard: '(SELECT 1 ORDER BY 1 FETCH FIRST 1 ROW WITH TIES) OFFSET 1' fails Assert(!stmt->limitOption) in cassert builds. There is no ereport, so release builds accept it and silently drop WITH TIES. RD: accept with no diagnostic, and keep this case out of conformance tests.
- exprLocation for 'multiple ORDER BY': ColumnRef and A_Const point at their token. A negated constant points at '-'. A_Expr uses the leftmost of operator and left operand. FuncCall uses the leftmost of name and args. A SubLink points at its '('. A_Indirection (a[1], (x).f) is -1, so the next sort key is used. Parentheses have no location.
- Clause order: WITH, then the set-op body, then ORDER BY, then the FOR-locking group and the LIMIT/OFFSET/FETCH group in either relative order, each group once. A second LIMIT/OFFSET, or FOR after a FOR...LIMIT sequence, is a plain syntax error. A duplicate is reported by insertSelectOptions only across paren levels. Inside simple_select the order is targets, INTO, FROM, WHERE, GROUP BY, HAVING, WINDOW. INTO is accepted in any set-op operand; analysis rejects misplaced ones.
- Lexer-filter interplay: WITH TIES, WITH HOLD and WITH RECURSIVE stay WITH. 'WITH time|ordinality' becomes WITH_LA, so with_clause has a WITH_LA alternative; WITH_LA in a FETCH or opt_hold position is an error at WITH. NOT MATERIALIZED and NOT MATCHED stay NOT. WITHOUT HOLD stays WITHOUT. NULLS before FIRST/LAST is NULLS_LA.
- Surprising acceptances (raw parser): SELECT; SELECT ALL; FROM values|xmltable|json_table|coalesce|time|row as relation names; FROM current_date|user|current_schema as functions; FROM t*; TABLE ONLY t; SET a.* = 1; SET (a) = 1; DECLARE c SCROLL NO SCROLL CURSOR (conflict rejected by analysis); OFFSET ROWS (column rows); FETCH FIRST row ROW ONLY; 'SELECT 1 INTO temp' creates a table named temp.
- Surprising rejections: FROM (t); FROM ((a JOIN b ON true) AS x); FROM VALUES (1) fails at '(' because VALUES at table_ref start is a relation name; FROM left and LATERAL t fail at the token after the name, which is taken as a function name; TABLESAMPLE before alias; FETCH FIRST x::int ROWS ONLY fails at '::'; OFFSET x::int ROWS fails at ROWS; CYCLE ... TO -1; multi-row VALUES in MERGE INSERT; GROUP BY ALL with no list (GROUP BY ALL was reverted for 19); (WITH ... DELETE ...) inside select parentheses.
- I_or_F_const includes FCONST because integers that overflow int32 lex as FCONST. FETCH without a count gets makeIntConst(1,-1). LIMIT ALL gets a NULL A_Const at ALL. Both are non-NULL for the multiple-LIMIT check.
- opt_distinct_clause, opt_select_limit and opt_for_locking_clause are also used by PLpgSQL_Expr (17858). There the order is fixed (sort, limit, locking) and DISTINCT may have an empty target list. opt_for_locking_strength is used only by ON CONFLICT ... DO SELECT (12580, new in 19). select_with_parens in expressions has its own %prec UMINUS in c_expr (15827, another chunk).
- CST: keep the tail clauses in source order (SyntaxList), keep the noise tokens (ROW/ROWS, FIRST/NEXT, TABLE, OUTER, BY), and give each paren level its own ParenthesizedQuerySyntax. Represent the LIMIT x, y form as a node so recovery can continue after the first diagnostic.
- Expected outcomes come from reading REL_19 gram.y and its LALR behaviour. Nothing was executed: there is no PG 19 server here (only a stopped PG 18 install), and the run was read-only.
