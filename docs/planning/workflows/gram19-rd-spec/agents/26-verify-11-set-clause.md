# gram19-rd-spec / verify 11: set_clause…

> Verbatim rendering of agent `a7809ce5e257b06bc` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`26-verify-11-set-clause.json`](26-verify-11-set-clause.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**: table_ref (name / keyword dispatch)

**counterexample**:

SELECT * FROM current_schema()  and  SELECT * FROM current_schema(1, 2) AS s  -> Bison accepts both (reduced via func_application). SELECT * FROM xmlattributes(1) -> Bison: syntax error at or near "(" (position 28), while SELECT * FROM xmlattributes.f(1) and SELECT * FROM xmlnamespaces are accepted.

**why**:

CURRENT_SCHEMA is a TYPE_FUNC_NAME keyword. Besides its bare SQL-value form (func_expr_common_subexpr), it is a type_function_name, so when '(' follows, Bison shifts into func_application. There is no conflict, because '(' is not in the follow set of the bare form. The procedure puts CURRENT_SCHEMA in the same group as CURRENT_DATE and USER, where '(' is an error (FROM current_date(1) fails at '('). That also removes it from the rule 'other type_func_name keyword -> function name'. An RD parser built from the procedure therefore rejects current_schema() at '(', but PostgreSQL accepts it. Separately, the 'XML* + '(' -> func_table' rule includes too much: XMLATTRIBUTES and XMLNAMESPACES start no func_expr_common_subexpr production. Bison treats them as ordinary col_name ColIds (relation or qualified function names) and reports the error at the following '('. Sending them to func_table gives a different error token or position. Verified on the REL_19 LALR tables.

**fixedProcedure**:

Dispatch at the start of table_ref:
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


### missingDecisionPoints (2)

#### missingDecisionPoints [1]

**nonterminal**:

select_no_parens / select_with_parens as used by json_array (JSON_ARRAY '(' select_no_parens json_format_clause_opt json_returning_clause_opt ')')

**line**: 16424

**problem**:

select_no_parens is also a direct child of JSON_ARRAY(...). The spec's notes on consumers mention PLpgSQL_Expr, ON CONFLICT DO SELECT and c_expr, but not this one. Inside JSON_ARRAY( a leading '(' can open a select that continues as select_no_parens, or a scalar sublink that starts a json_value_expr (an a_expr that may continue with operators or ','). VALUES can be a values_clause or a column. Verified: JSON_ARRAY((SELECT 1)), JSON_ARRAY((SELECT 1) + 1) and JSON_ARRAY((SELECT 1), 2) are value lists; JSON_ARRAY((SELECT 1) UNION SELECT 2), JSON_ARRAY((SELECT 1) ORDER BY 1), JSON_ARRAY(((SELECT 1)) LIMIT 1 FORMAT JSON) and JSON_ARRAY(VALUES (1)) are select_no_parens.

**procedure**:

After JSON_ARRAY '(':
1. SELECT, TABLE, WITH, WITH_LA, or VALUES followed by '(' -> ParseSelectNoParens, then optional FORMAT_LA JSON ..., optional RETURNING ..., then ')'.
2. If '(' opens a parenthesized select (ParseSelectWithParens): when the token after its ')' is one of UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR, continue as select_no_parens with it as the first operand. Otherwise wrap it as a c_expr sublink and resume a_expr parsing with it as the left operand of the first json_value_expr (then optional FORMAT, then ',' list, null clause, RETURNING).
3. Anything else -> json_value_expr_list.

#### missingDecisionPoints [2]

**nonterminal**: SelectStmt (%prec UMINUS) as used by RuleActionList '(' RuleActionMulti ')'

**line**: 11229

**problem**:

The precedence entry names RuleActionList but gives no RD consequence. Conflict states 6425/6426 reduce SelectStmt only on ';', so a single SELECT directly followed by ')' takes the parentheses as its own (select_with_parens), and select tail or set-operation clauses may then follow. Verified: CREATE RULE r AS ON INSERT TO t DO INSTEAD (SELECT 1) UNION SELECT 2 and ... DO INSTEAD (SELECT 1) ORDER BY 1 are accepted. ... DO INSTEAD (SELECT 1; SELECT 2) UNION SELECT 3 fails at UNION (position 65). ... DO INSTEAD ((SELECT 1); SELECT 2) is accepted.

**procedure**:

After DO [ALSO|INSTEAD] '(':
1. Parse RuleActionStmtOrEmpty.
2. If it is a SelectStmt and the token is ')', consume ')' as the select's own parenthesis (the result is a select_with_parens). Then continue as select_no_parens if the next token is UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH or FOR. The action is a single RuleActionStmt.
3. Otherwise, require ';' or ')' and treat the parentheses as RuleActionMulti: loop on ';' (empty statements allowed), then require ')'. Nothing may follow that ')'.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: (SELECT 1 ORDER BY 1) ORDER BY x AT TIME ZONE 'UTC'

**expect**: reject

**reason**:

multiple ORDER BY clauses not allowed (42601) at position 34 (AT), not 32 (x). AT TIME ZONE builds FuncCall timezone('UTC', x) located at AT (gram.y 15227-15232). exprLocation(FuncCall) = leftmostLoc(funcname loc, location of the FIRST argument in list order that has one) = min(AT, 'UTC') = AT.

#### extraTests [2]

**sql**: SELECT * FROM current_schema()

**expect**: accept

**reason**:

CURRENT_SCHEMA is type_func_name, so with '(' it is an ordinary func_application inside func_table. Contrast FROM current_date(1), which fails at '('.

#### extraTests [3]

**sql**: SELECT * FROM xmlattributes(1)

**expect**: reject

**reason**:

syntax error at or near "(" (position 28): XMLATTRIBUTES is a plain col_name ColId (relation name) at the start of table_ref. Only XMLCONCAT, XMLELEMENT, XMLEXISTS, XMLFOREST, XMLPARSE, XMLPI, XMLROOT and XMLSERIALIZE start table functions.

#### extraTests [4]

**sql**: (SELECT 1 FOR UPDATE SKIP LOCKED) ORDER BY 1 FETCH FIRST 1 ROW WITH TIES

**expect**: reject

**reason**:

SKIP LOCKED and WITH TIES options cannot be used together (42601) at position 64 (WITH). The outer ORDER BY satisfies the first WITH TIES check, and the inner SKIP LOCKED item is already in the merged lockingClause.

#### extraTests [5]

**sql**: (SELECT 1 ORDER BY 1 FETCH FIRST 1 ROW WITH TIES) FOR UPDATE SKIP LOCKED

**expect**: accept

**reason**:

The outer insertSelectOptions call has limitClause = NULL, so neither WITH TIES check runs. The raw parser accepts it, so an RD must not report a false positive here.

#### extraTests [6]

**sql**: WITH a AS (SELECT 1) (WITH b AS (SELECT 2) SELECT 3) UNION SELECT 4

**expect**: accept

**reason**:

The select_clause is the UNION, so the outer with_clause goes onto the new set-operation node, whose withClause is NULL. No 'multiple WITH clauses' error.

#### extraTests [7]

**sql**: SELECT 1 LIMIT 1, 2 x

**expect**: reject

**reason**:

LIMIT #,# syntax is not supported (42601, hint 'Use separate LIMIT and OFFSET clauses.') at position 10. limit_clause is reduced by default reduction with lookahead x before the syntax error at x (position 21) is detected.

#### extraTests [8]

**sql**: UPDATE t SET (a.*.b, c) = (1, 2)

**expect**: reject

**reason**:

improper use of "*" at or near "," (42601, position 20): set_target reduces with ',' as the lookahead, and check_indirection calls parser_yyerror.

#### extraTests [9]

**sql**: (SELECT 1 ORDER BY 1) ORDER BY a[1]

**expect**: reject

**reason**:

multiple ORDER BY clauses not allowed with no cursor position. The only sort key is A_Indirection, for which exprLocation returns -1, so parser_errposition(-1) attaches no position.

#### extraTests [10]

**sql**: SELECT 1 INTO GLOBAL TEMP t x

**expect**: reject

**reason**:

First a WARNING 'GLOBAL is deprecated in temporary table creation' (01000, position 15), emitted when OptTempTableName reduces with lookahead x. Then ERROR syntax error at or near "x" (position 29).


### otherCorrections (5)

- Note on the exprLocation rules: 'FuncCall uses the leftmost of name and args' is wrong for FuncCalls built from infix syntax. exprLocation(FuncCall) = leftmostLoc(fc->location, location of the first argument in list order that has one). For x AT TIME ZONE z the grammar builds timezone(z, x) located at AT, so the cursor goes to AT. Likewise a SubLink with a test expression (x IN (SELECT ...), x = ANY (SELECT ...)) points at x. Only a bare scalar sub-select points at its '('.
- Decision point common_table_expr (SEARCH/CYCLE): the stated reason 'nothing following a CTE is a ColId' is false. The statement-body keywords INSERT, UPDATE, DELETE_P and MERGE are unreserved and VALUES is col_name, so all are ColId tokens. The decision is still LL(1), but only because the SEARCH and CYCLE tokens cannot start a statement body and cannot follow a CTE in any other way.
- into_clause summary 'legal in every simple_select' is imprecise. Only the two SELECT alternatives carry into_clause. VALUES (1) INTO t (position 12) and TABLE t INTO x are syntax errors at INTO.
- Decision point table_ref (suffixes and joins): 'nothing may follow [TABLESAMPLE]' should read 'no alias may follow'. Joins, ',' and WHERE still follow: SELECT * FROM t TABLESAMPLE system (1) JOIN u ON true is accepted. REPEATABLE (...) is part of tablesample_clause.
- Reason text of the test 'DECLARE no SCROLL CURSOR WITH HOLD FOR (SELECT 1) UNION SELECT 2 ORDER BY 1' is wrong: a WITH HOLD cursor does not need a transaction block (portalcmds.c calls RequireTransactionBlock only when CURSOR_OPT_HOLD is absent). The expected 'accept' is correct.

### verdict

The spec is highly reliable: all 30 tests, every decision-point example, all 8 precedence uses and all action-check orderings agree with the REL_19 bison 3.8.2 LALR tables, which I replayed read-only without building a server. The one behavioural defect is the table_ref keyword dispatch (current_schema() with '(' and the over-broad XML* rule). The other findings are minor: wording and rationale errors, the FuncCall exprLocation rule for AT TIME ZONE, and two cross-chunk consumers that are not mentioned (JSON_ARRAY select_no_parens and RuleActionList parentheses).
