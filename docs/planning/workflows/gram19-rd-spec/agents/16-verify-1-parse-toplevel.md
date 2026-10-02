# gram19-rd-spec / verify 1: parse_toplevel…

> Verbatim rendering of agent `a3ba23874cc2052c0` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`16-verify-1-parse-toplevel.json`](16-verify-1-parse-toplevel.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (4)

#### refutedDecisionPoints [1]

**nonterminal**: stmtmulti / stmt (EMPTY)

**counterexample**: SELECT 1 SELECT 2

**why**:

The spec example says the error is at the second SELECT. SELECT is a reserved keyword but a BARE_LABEL, so target_el: a_expr BareColLabel takes it as the column alias of 1. Bison reports 'syntax error at or near "2"' at position 17. A statement ends where its own grammar ends, not at the next statement keyword.

**fixedProcedure**:

Loop: if tok in {';',EOF} -> EmptyStatement; else dispatch on tok. Parse the statement as far as its own grammar allows; target lists take bare-label keywords such as SELECT, END, BEGIN, VALUES and TABLE as aliases. Run the pending action checks, then require ';' (consume and repeat) or EOF, else syntax error at tok. Correct the example to 'SELECT 1 SELECT 2 -> error at "2" (17)'. For a real cross-statement case use 'SELECT 1 FROM t SELECT 2 -> error at SELECT (17)'.

#### refutedDecisionPoints [2]

**nonterminal**: toplevel_stmt / routine_body_stmt use of stmt

**counterexample**: CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1 END

**why**:

The spec says a missing ';' before END is an error at END. END_P is a bare-label keyword, so the SELECT target list takes END as the alias of 1 and the body stays open. Bison reports 'syntax error at end of input' at position 58. 'CREATE PROCEDURE p() BEGIN ATOMIC SELECT 1 END END' fails at the second END (48). Only statements that cannot absorb END fail at it, e.g. '... BEGIN ATOMIC INSERT INTO t VALUES (1) END' -> error at END (71).

**fixedProcedure**:

Inside BEGIN ATOMIC, loop: if tok==END_P, consume it and end the body; if tok==';', it is an empty stmt; otherwise parse routine_body_stmt (stmt without the BEGIN/END legacy forms, or ReturnStmt) and let its grammar consume END_P wherever END is a valid bare column label. Then require ';' at the current token, else syntax error there.

#### refutedDecisionPoints [3]

**nonterminal**: OptSchemaEltList / schema_stmt (CREATE element dispatch)

**counterexample**: CREATE SCHEMA s CREATE OR REPLACE TABLE t (a int)

**why**:

The procedure '[OR REPLACE] [OptTemp] [UNIQUE] then TABLE/INDEX/SEQUENCE/[CONSTRAINT] TRIGGER/[RECURSIVE] VIEW' treats the prefixes as freely combinable, so it would accept this input or fail later. Bison fails at TABLE (35). Other failures: '... CREATE UNIQUE TABLE t (a int)' -> TABLE (31); '... CREATE TEMP INDEX i ON t (a)' -> INDEX (29); '... CREATE TEMP TRIGGER tr' -> TRIGGER (29); '... CREATE OR REPLACE TEMP TRIGGER tr' -> TRIGGER (40); '... CREATE LOCAL TABLE t ()' -> TABLE (30).

**fixedProcedure**:

After CREATE in an element:
- TABLE -> CreateStmt (no AS form).
- SEQUENCE -> CreateSeqStmt.
- VIEW or RECURSIVE -> ViewStmt.
- INDEX -> IndexStmt.
- UNIQUE -> require INDEX.
- TRIGGER or CONSTRAINT -> CreateTrigStmt.
- OptTemp (TEMP, TEMPORARY, UNLOGGED, LOCAL TEMP[ORARY], GLOBAL TEMP[ORARY]; LOCAL and GLOBAL must be followed by TEMP or TEMPORARY) -> require TABLE, SEQUENCE, VIEW or RECURSIVE.
- OR -> require REPLACE, then TRIGGER, CONSTRAINT, VIEW, RECURSIVE, or OptTemp followed by VIEW or RECURSIVE.
Any other token is a syntax error at that token.

#### refutedDecisionPoints [4]

**nonterminal**: parse_toplevel (non-default modes)

**counterexample**: raw_parser mode PLPGSQL_ASSIGN1, input 'a.*.b := 1;'

**why**:

The spec says ';' or any extra token after the construct is a syntax error at that token. Default reductions first reduce PLAssignStmt, whose action calls check_indirection with ';' as the lookahead. PG reports 'improper use of "*" at or near ";"' (42601, position 11). Likewise MODE_PLPGSQL_EXPR '1 FETCH FIRST 1 ROW WITH TIES;' reports 'WITH TIES cannot be specified without ORDER BY clause' at position 21 instead of an error at ';'.

**fixedProcedure**:

Parse the mode construct. When it ends (the next token is already lexed but not yet validated), run PLpgSQL_Expr's WITH TIES check and PLAssignStmt's check_indirection (which reports via parser_yyerror at the current lookahead or 'at end of input'). Only then require EOF and report a syntax error at any other token.


### missingDecisionPoints (2)

#### missingDecisionPoints [1]

**nonterminal**: utility_option_list as used by ExplainStmt (EXPLAIN '(' ...)

**line**: 12329

**problem**:

After EXPLAIN, '(' starts either '(' utility_option_list ')' ExplainableStmt or a parenthesized SelectStmt. VALUES is a col_name keyword, so it is a valid option name, but it also starts a VALUES list. The spec's 'presence decided by (' does not apply here.

**procedure**:

After EXPLAIN with tok=='(': if tok2 is SELECT, TABLE, WITH, WITH_LA or '(', or tok2==VALUES and tok3=='(', parse ExplainableStmt (select_with_parens); otherwise parse the option list. Bison results: 'EXPLAIN (VALUES (1))' accept; 'EXPLAIN (values 1) SELECT 1' accept; 'EXPLAIN (values) SELECT 1' accept; 'EXPLAIN (VALUES (1)) SELECT 1' -> syntax error at SELECT (22).

#### missingDecisionPoints [2]

**nonterminal**: token-fetch timing around this chunk's action checks

**problem**:

The spec's 'never peek past a construct whose check has not run yet' is wrong wherever the check's own reduction depends on the lookahead. In those places a lexer error in the next token beats the check.

**procedure**:

Lex the next token exactly when the Bison state at that point is not consistent.
- No peek, so the check wins over a following lexer error: UNENCRYPTED PASSWORD (state 5070); IDENT role option (3772); SET CATALOG (1405); RoleId in CREATE ROLE/USER/GROUP (except the name MAPPING after CREATE USER); RoleSpec 'none'; zone_value with MONTH, any 'X TO Y' not ending in bare SECOND, or SECOND(p).
- Peek first, so a lexer error wins: ALTER GROUP RoleSpec RoleId check (984); ALTER ROLE/USER RoleId before RENAME (1020/1042); CREATE SCHEMA IF NOT EXISTS (4633/5536); zone_value with bare YEAR, DAY, HOUR, MINUTE, SECOND or '... TO SECOND'.
Examples: "ALTER GROUP public 'abc" -> unterminated quoted string (20); "CREATE ROLE public 'abc" -> 42939 (13).


### missingActionChecks (2)

#### missingActionChecks [1]

**nonterminal**: PLAssignStmt (cross-chunk, reached from parse_toplevel MODE_PLPGSQL_ASSIGN1/2/3) via check_indirection

**line**: 17900

**message**: improper use of "*" at or near "<lookahead>" / improper use of "*" at end of input (parser_yyerror at gram.y 19248)

**sqlstate**: 42601

**position**: the current lookahead token: end of input for a valid call, or the extra token, e.g. ';' (position 11 for 'a.*.b := 1;')

**condition**:

The assignment target's opt_indirection contains '.*' that is not its last element, e.g. 'a.*.b := 1'. It fires when PLAssignStmt reduces, after the token following the expression has been lexed and before EOF is validated.

#### missingActionChecks [2]

**nonterminal**: PLpgSQL_Expr (cross-chunk, reached from parse_toplevel MODE_PLPGSQL_EXPR and via PLAssignStmt)

**line**: 17880

**message**: WITH TIES cannot be specified without ORDER BY clause

**sqlstate**: 42601

**position**: $9->optionLoc = the WITH token of 'WITH TIES' (position 21 for '1 FETCH FIRST 1 ROW WITH TIES')

**condition**:

opt_select_limit uses FETCH FIRST|NEXT ... ROW|ROWS WITH TIES and opt_sort_clause is empty. It fires at the PLpgSQL_Expr reduction, before a trailing ';' or EOF is validated.


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: SELECT 1 SELECT 2

**expect**: reject

**reason**:

SELECT is a BARE_LABEL keyword and becomes the alias of 1, so the error is 'syntax error at or near "2"' at position 17, not at the second SELECT.

#### extraTests [2]

**sql**: CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1 END

**expect**: reject

**reason**:

END_P is a bare label and is taken as the alias of 1, so the body never closes: 'syntax error at end of input' at position 58, not at END.

#### extraTests [3]

**sql**: SET TIME ZONE INTERVAL '1' YEAR TO MONTH 'abc

**expect**: reject

**reason**:

'YEAR TO MONTH' ends in consistent states 3502/4267, so the check fires before the next token is lexed: 42601 'time zone interval must be HOUR or HOUR TO MINUTE' at position 28, not the unterminated-string error.

#### extraTests [4]

**sql**: SET TIME ZONE INTERVAL '1' DAY 'abc

**expect**: reject

**reason**:

After DAY (state 1470) Bison must look for TO, so the next token is lexed first: 42601 'unterminated quoted string at or near "'abc"' at position 32 beats the interval check.

#### extraTests [5]

**sql**: CREATE SCHEMA s CREATE OR REPLACE TABLE t (a int)

**expect**: reject

**reason**:

OR REPLACE is only valid before TRIGGER, CONSTRAINT TRIGGER or [OptTemp] [RECURSIVE] VIEW: 'syntax error at or near "TABLE"' at position 35.

#### extraTests [6]

**sql**: CREATE SCHEMA s CREATE TEMP INDEX i ON t (a)

**expect**: reject

**reason**: OptTemp is only valid before TABLE, SEQUENCE or [RECURSIVE] VIEW: 'syntax error at or near "INDEX"' at position 29.

#### extraTests [7]

**sql**: ALTER GROUP public 'abc

**expect**: reject

**reason**:

State 984 needs a lookahead (ADD/DROP) before the RoleId reduction, so the lexer error 'unterminated quoted string at or near "'abc"' at position 20 wins over 42939.

#### extraTests [8]

**sql**: EXPLAIN (VALUES (1))

**expect**: accept

**reason**:

'(' followed by VALUES '(' is a parenthesized SELECT, not a utility option list, even though VALUES is a valid option name.

#### extraTests [9]

**sql**: EXPLAIN (values 1) SELECT 1

**expect**: accept

**reason**: VALUES not followed by '(' is the option name 'values' with argument 1.

#### extraTests [10]

**sql**: ALTER ROLE r IN ROLE x

**expect**: reject

**reason**:

IN after the RoleSpec starts opt_in_database (state 1020 shifts IN_P), so the error is 'syntax error at or near "ROLE"' at position 17, not at IN.


### otherCorrections (6)

- actionChecks line 1936 (zone_value) and the timing note: 'one lookahead token read to look for TO' / 'fire after one more token is lexed' is only true for bare YEAR, DAY, HOUR, MINUTE, SECOND and for '... TO SECOND' without precision (states 1470-1472, 1474, 1475). MONTH, YEAR TO MONTH, DAY TO HOUR/MINUTE, HOUR TO MINUTE, X TO SECOND(p) and SECOND(p) end in consistent states (1473, 3495-3502, 4279, then 4267), so the check fires before the next token is lexed. Example: "SET TIME ZONE INTERVAL '1' MONTH 'abc" gives 42601 at position 28, not a lexer error.
- Notes, 'Lex lazily: never peek past a construct whose check has not run yet': this contradicts Bison, and the spec's own ALTER GROUP and ALTER ROLE ... RENAME procedures, wherever the reduction that runs the check needs a lookahead (states 984, 1020/1042, 4633/5536, bare-field opt_interval). There the next token is lexed first and its lexer error wins, e.g. "ALTER GROUP public 'abc" -> unterminated quoted string at 20, and "ALTER ROLE public 'abc" -> lexer error at 19. The correct rule is: fetch a token exactly when the Bison state is not consistent.
- Notes, 'CREATE-only options (SYSID, ADMIN, ROLE, IN ROLE, IN GROUP) are syntax errors at that keyword in ALTER ROLE/USER': directly after the RoleSpec, IN_P is shifted as the start of IN DATABASE, so IN ROLE and IN GROUP fail at ROLE or GROUP ('ALTER ROLE r IN ROLE x' -> 17). They fail at IN only after WITH or after another option ('ALTER ROLE r WITH IN ROLE x' -> 19; 'ALTER ROLE r LOGIN IN GROUP x' -> 20).
- Notes, 'In every other state it takes the $default reduction on any token it cannot shift': several relevant states have no $default and fail immediately (42, 1420, 2630, 2952, 3117). Others pick their reduction by token (856 NAMES: TO/=/./FROM reduce to var_name; 1020/1042: RENAME, SET and RESET each have their own reduction).
- Decision 'opt_single_name / opt_concurrently in IndexStmt': state 3160 is the post-IF_P state (IndexStmt ... IF_P . NOT EXISTS / unreserved_keyword: IF_P .). The 'ON -> empty opt_single_name' decision is made in state 1935 (default reduction 138).
- Decision 'opt_with + OptRoleList' and the role notes are correct, but they should also say that the only CREATE ROLE/USER/GROUP check that needs a lookahead is the MAPPING name after CREATE USER ("CREATE USER mapping 'abc" -> lexer error at 21, while "CREATE USER current_user 'abc" -> 42939 at 13).

### verdict

The spec is mostly reliable, but several timing and dispatch rules need fixing. All 50 nonterminals, all six in-chunk ereports and all 30 tests check out against an LALR simulation built on bison 3.8.2's REL_19 tables; I could not build PostgreSQL because plan mode forbids it. Two decision examples ignore bare-label absorption (SELECT 1 SELECT 2 and BEGIN ATOMIC ... SELECT 1 END), the CREATE SCHEMA element dispatch accepts prefix combinations Bison rejects, and the lazy-lexing and interval-check timing claims are partly wrong. The EXPLAIN '(' decision and the PL/pgSQL-mode action checks are missing.
