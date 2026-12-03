# Grammar spec, chunk 15: `Iconst` … `bare_label_keyword`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 15](../planning/workflows/gram19-rd-spec/agents/15-spec-15-iconst.md) and its adversarial review [verify 15](../planning/workflows/gram19-rd-spec/agents/30-verify-15-iconst.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-15-nn`, `PREC-15-nn`, `CHK-15-nn`, `T-15-nnn`, `N-15-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **20 nonterminals** (gram.y lines 17750–18529), 16 decision procedures, 6 precedence entries, 7 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `Iconst`

gram.y 17750 · role: other

- **Summary:** Integer literal ICONST. The value must fit int32; larger integers (e.g. 2147483648) are lexed as FCONST and never match.
- **Node mapping:** token (ICONST)
- **FIRST:** ICONST

### `Sconst`

gram.y 17751 · role: other

*Corrected by review item R-15-OC-8.*

- **Summary:** String literal SCONST: '..', E'..', $$..$$, plus U&'..' [UESCAPE 'c'] after the filter converts USCONST.
- **Node mapping:** token (SCONST; one composite token when the filter merged USCONST UESCAPE SCONST, and one token for the segments the core lexer merges by SQL-standard string continuation ('a' \<newline> 'b', likewise for E'' and U&''), with the whitespace and comments between the segments inside the token)
- **FIRST:** SCONST

### `SignedIconst`

gram.y 17753 · role: other

- **Summary:** Optionally signed int32 literal. '+'/'-' is a separate token and '-' negates the value.
- **Node mapping:** SignedIntegerLiteralSyntax (SignToken?, IntegerToken)
- **FIRST:** ICONST | '+' | '-'

### `RoleId`

gram.y 17759 · role: name

- **Summary:** A RoleSpec that must name an ordinary role. PUBLIC, SESSION_USER, CURRENT_USER and CURRENT_ROLE raise 42939 at the name.
- **Node mapping:** RoleSpecSyntax (same node as RoleSpec; RoleId is only a validation context)
- **FIRST:** IDENT | unreserved | col_name | type_func_name keyword | CURRENT_ROLE | CURRENT_USER | SESSION_USER

### `RoleSpec`

gram.y 17800 · role: name

- **Summary:** Role reference: a NonReservedWord ('public' becomes PUBLIC, 'none' is an immediate 42939 error) or CURRENT_ROLE/CURRENT_USER/SESSION_USER.
- **Node mapping:** RoleSpecSyntax (one token; computed Kind: Name|Public|CurrentRole|CurrentUser|SessionUser)
- **FIRST:** IDENT | unreserved | col_name | type_func_name keyword | CURRENT_ROLE | CURRENT_USER | SESSION_USER

### `role_list`

gram.y 17842 · role: list

- **Summary:** Non-empty, comma-separated list of RoleSpec (left-recursive).
- **Node mapping:** SeparatedSyntaxList\<RoleSpecSyntax>
- **FIRST:** same as RoleSpec

### `PLpgSQL_Expr`

gram.y 17858 · role: expression

- **Summary:** MODE_PLPGSQL_EXPR body: SELECT clauses with no SELECT keyword, WITH, INTO or set operations. Every part is optional. Includes a WITH TIES check.
- **Node mapping:** PlpgsqlExpressionSyntax (DistinctClause?, SeparatedSyntaxList\<TargetElementSyntax>, FromClause?, WhereClause?, GroupByClause?, HavingClause?, WindowClause?, OrderByClause?, LimitClause?, LockingClause?)
- **FIRST:** nullable; DISTINCT | ALL | '\*' | FIRST(a_expr) | FROM | WHERE | GROUP_P | HAVING | WINDOW | ORDER | LIMIT | OFFSET | FETCH | FOR

### `PLAssignStmt`

gram.y 17895 · role: statement

- **Summary:** MODE_PLPGSQL_ASSIGN1/2/3 body: target [indirection] (:= | =) PLpgSQL_Expr. check_indirection runs after the whole expression.
- **Node mapping:** PlpgsqlAssignmentStatementSyntax (TargetToken, SyntaxList\<IndirectionElementSyntax>, AssignmentToken, PlpgsqlExpressionSyntax Value)
- **FIRST:** PARAM | IDENT | unreserved | col_name keyword

### `plassign_target`

gram.y 17908 · role: name

- **Summary:** Assignment target: a ColId or PARAM ($n, whose name string becomes "$n").
- **Node mapping:** token (inline in PlpgsqlAssignmentStatementSyntax)
- **FIRST:** PARAM | IDENT | unreserved | col_name keyword

### `plassign_equals`

gram.y 17912 · role: other

- **Summary:** Assignment operator: COLON_EQUALS (:=) or '='.
- **Node mapping:** token (inline in PlpgsqlAssignmentStatementSyntax)
- **FIRST:** COLON_EQUALS | '='

### `ColId`

gram.y 17930 · role: name

- **Summary:** Column, table or schema identifier: IDENT, an unreserved keyword or a col_name keyword.
- **Node mapping:** token
- **FIRST:** IDENT | 335 unreserved | 63 col_name keywords

### `type_function_name`

gram.y 17937 · role: name

- **Summary:** Unqualified type or function name: IDENT, an unreserved keyword or a type_func_name keyword. col_name keywords are excluded.
- **Node mapping:** token
- **FIRST:** IDENT | 335 unreserved | 23 type_func_name keywords

### `NonReservedWord`

gram.y 17944 · role: name

- **Summary:** Any non-reserved word (roles, utility option names, hash partition bounds): IDENT or an unreserved, col_name or type_func_name keyword.
- **Node mapping:** token
- **FIRST:** IDENT | 421 non-reserved keywords

### `ColLabel`

gram.y 17953 · role: name

- **Summary:** Label after AS, and attribute name after '.': IDENT or any of the 499 keywords.
- **Node mapping:** token
- **FIRST:** IDENT | all 499 keywords (never \*_LA or MODE_\* tokens)

### `BareColLabel`

gram.y 17963 · role: name

- **Summary:** Output-column alias without AS: IDENT or a bare_label_keyword (every keyword except the 41 AS_LABEL ones).
- **Node mapping:** token
- **FIRST:** IDENT | 458 bare-label keywords

### `unreserved_keyword`

gram.y 17983 · role: keyword-category

- **Summary:** 335 keywords usable as any kind of name (ABORT_P .. ZONE).
- **Node mapping:** token (keyword SyntaxKind; SyntaxFacts category Unreserved)
- **FIRST:** 335 keyword tokens

### `col_name_keyword`

gram.y 18331 · role: keyword-category

- **Summary:** 63 keywords usable as ColId but not as an unqualified function or generic type name (BETWEEN .. XMLTABLE).
- **Node mapping:** token (category ColName)
- **FIRST:** 63 keyword tokens

### `type_func_name_keyword`

gram.y 18407 · role: keyword-category

- **Summary:** 23 keywords usable as function or type names but not as ColId (AUTHORIZATION .. VERBOSE).
- **Node mapping:** token (category TypeFuncName)
- **FIRST:** 23 keyword tokens

### `reserved_keyword`

gram.y 18439 · role: keyword-category

*Corrected by review item R-15-OC-6.*

- **Summary:** 78 fully reserved keywords (ALL .. WITH); as names they are valid as ColLabel, and 56 of the 78 are also bare labels (SELECT 1 select). reserved_keyword is also used directly by def_arg (6643) and operator_def_arg (10502).
- **Node mapping:** token (category Reserved)
- **FIRST:** 78 keyword tokens

### `bare_label_keyword`

gram.y 18529 · role: keyword-category

- **Summary:** 458 keywords allowed as a bare column label. Orthogonal to the four categories; excludes the 41 AS_LABEL keywords.
- **Node mapping:** token (flag IsBareLabel)
- **FIRST:** 458 keyword tokens

## Decision procedures

### DP-15-01 · ColId / type_function_name / NonReservedWord / ColLabel / BareColLabel · gram.y 17930

- **Problem:** Keywords double as names, and whether one is accepted depends on its category. The filter-made NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA tokens and the MODE_\* tokens belong to no category, so a word that is normally a legal name or label is rejected once the filter has renamed it.
- **Lookahead:** 1 (the lexer filter has already peeked 1 more token)
- **Procedure:** Test the FILTERED token kind against a static 499-entry table generated from kwlist.h (REL_19). ColId = IDENT|U|C; type_function_name = IDENT|U|T; NonReservedWord = IDENT|U|C|T; ColLabel = IDENT|U|C|T|R; BareColLabel = IDENT|bare (all except the 41 AS_LABEL words). Quoted identifiers, and UIDENT after conversion, are IDENT. If the test fails, the syntax error is at this token. Name text is the IDENT value (downcased unless quoted) or the lowercase kwlist spelling.
- **Examples:**
  - SELECT t.not BETWEEN 1 AND 2 FROM t -> syntax error at "not" (NOT_LA is not a ColLabel)
  - SELECT nulls first -> syntax error at "nulls" (NULLS_LA)
  - SELECT 1 AS with -> accepted (a reserved keyword is a ColLabel)

### DP-15-02 · BareColLabel in target_el (a_expr BareColLabel, line 17557) · gram.y 17963

*Corrected by review item R-15-REF-1, R-15-OC-9.*

- **Problem:** Eleven bare-label keywords can also continue an a_expr: AND, AT, BETWEEN, COLLATE, ILIKE, IN_P, IS, LIKE, OPERATOR, OR, SIMILAR. Bison shifts K into a merged state (no precedence involved) and decides on the token after K.
- **Lookahead:** 2
- **Procedure:** Apply this only in the outermost operator loop of a target_el's a_expr. An inner loop that binds K more tightly consumes K as an operator with no label test (e.g. COLLATE or AT after '+', IS inside the operand of NOT). (1) Apply this step only when the construct just completed at the outermost level ends in an a_expr operand and has K's precedence level: x [NOT_LA] LIKE|ILIKE y [ESCAPE z], x [NOT_LA] SIMILAR TO y [ESCAPE z] or x [NOT_LA] BETWEEN [SYMMETRIC|ASYMMETRIC] b AND y, with K in {BETWEEN, IN_P, LIKE, ILIKE, SIMILAR}; or x IS [NOT] DISTINCT FROM y, with K = IS. Then report a syntax error at K. Skip step (1) and go to step (2) after IN/NOT IN lists or subqueries, after quantified forms (LIKE ANY (...), = ALL (...)), and after IS [NOT] NULL/TRUE/FALSE/UNKNOWN/DOCUMENT/[NFx] NORMALIZED/JSON. The precedence climber in general needs the same rule, because 1 IN (1) IN (true) and 1 IS NULL IS NULL are valid. (2) Otherwise peek N. If N is in L = {EOF, ';', ',', ')', CREATE, EXCEPT, FETCH, FOR, FROM, GRANT, GROUP_P, HAVING, INTERSECT, INTO, LIMIT, OFFSET, ON, ORDER, RETURNING, UNION, WHERE, WINDOW, WITH, FORMAT_LA}, K is the label. Otherwise K is the operator; any error then lands on N in both readings. In the BETWEEN merged state (2168) the default action is opt_asymmetric → ε (the operator reading), and in the LIKE/ILIKE states ALL/ANY/SOME reduce subquery_Op. Garbage after K therefore follows the operator path, although the error position is the same. IDENT and every other bare keyword after a complete target a_expr is a label, including NOT and ESCAPE, with two exceptions: ESCAPE right after a LIKE/ILIKE/SIMILAR TO pattern is shifted by precedence, and IS JSON consumes VALUE/OBJECT/SCALAR/ARRAY and WITH|WITHOUT UNIQUE KEYS. Non-bare keywords are never labels.
- **Examples:**
  - SELECT 1 AND -> accepted, column named "and"
  - SELECT 1 + 2 COLLATE FROM t -> syntax error at "FROM"
  - SELECT 'a' LIKE 'b' like -> syntax error at "like" (%nonassoc beats the label)
  - SELECT 1 IN (1) in -> accepted, column named "in" (no %nonassoc check after an IN list)

### DP-15-03 · RoleId vs RoleSpec after ALTER GROUP/ROLE/USER (AlterRoleStmt 1391, AlterRoleSetStmt 1417, AlterGroupStmt 1543 vs RenameStmt 9601/10004/10014) · gram.y 17759

*Corrected by review item R-15-OC-3.*

- **Problem:** ALTER {GROUP|ROLE|USER} RoleSpec ... shares a prefix with RenameStmt ALTER ... RoleId RENAME TO RoleId. Bison reduces RoleId, running its reserved-name checks, on 1-token lookahead. After ALTER GROUP RoleSpec, the RoleId reduction is the DEFAULT action.
- **Lookahead:** 1 after RoleSpec
- **Procedure:** Parse RoleSpec and apply the 'none' check at once. ALTER GROUP: if the next token is ADD_P or DROP, this is AlterGroupStmt. For any other token, even EOF or garbage, run the RoleId checks (error at the RoleSpec), then require RENAME TO RoleId. ALTER ROLE/USER: RENAME -> RoleId checks, then RENAME TO RoleId; IN_P, SET or RESET -> AlterRoleSetStmt; anything else (WITH, WITH_LA, option words, EOF) -> AlterRoleStmt with no RoleId check. CREATE ROLE/USER/GROUP RoleId: check immediately, before lexing the next token (consistent LALR states). Exception to these laziness claims: when the name token itself makes parser.c peek (UIDENT such as U&"none"/U&"public", or the unreserved keywords FORMAT, NULLS_P and WITHOUT used as role names), the following token is lexed first, so a lexer error in it is reported before the 42939 error (T-15-039).
- **Examples:**
  - ALTER GROUP public -> role name "public" is reserved (42939), not 'syntax error at end of input'
  - ALTER GROUP current_user ADD USER bob -> accepted
  - ALTER ROLE public -> accepted (AlterRoleStmt with an empty option list)

### DP-15-04 · RoleSpec / ColId vs keyword-led sibling branches (DropRoleStmt 1466, CreateUserMappingStmt 5895, DropUserMappingStmt 5931, AlterUserMappingStmt 5958, CreateSchemaStmt 1567, set_rest 1680, fetch_args 7581) · gram.y 17800

*Corrected by review item R-15-REF-2.*

- **Problem:** An unreserved keyword that starts one branch of the parent can also be the role, schema, variable or cursor name of a sibling branch. Bison shifts it and decides on the next token.
- **Lookahead:** 2
- **Procedure:** Peek the token after the keyword. DROP ROLE|USER|GROUP IF: IF EXISTS only if the next token is EXISTS, otherwise a role named "if". MAPPING is a user mapping when followed by FOR or IF_P (CREATE USER, DROP USER) or by FOR (ALTER USER); otherwise it is the RoleSpec. CREATE SCHEMA IF: IF NOT EXISTS only if the next token is NOT, otherwise a schema named "if". Top-level SET SESSION (VariableSetStmt 1656): CHARACTERISTICS → SESSION CHARACTERISTICS AS TRANSACTION ... (only when AS follows CHARACTERISTICS; otherwise SESSION is the scope keyword and characteristics starts the var_name, as in DP-01-11 and T-01-018); AUTHORIZATION → SESSION AUTHORIZATION ...; TO, '=', FROM or '.' → var_name starting with the word session; any other token that can start set_rest (IDENT, ColId keywords, TIME, TRANSACTION, ROLE, NAMES, SCHEMA, CATALOG_P, XML_P, LOCAL, SESSION) → SESSION is the scope keyword and set_rest follows. Any other token is a syntax error at that token. SET LOCAL works the same way: LOCAL is the scope keyword unless TO, '=', FROM or '.' follows. In SetResetClause (ALTER ROLE|DATABASE ... SET), SESSION is a keyword only before CHARACTERISTICS or AUTHORIZATION; in FunctionSetResetClause, only before AUTHORIZATION. Otherwise it is a variable name, so ALTER ROLE r SET session work_mem = 1 fails at "work_mem" (position 26). FETCH/MOVE ABSOLUTE|RELATIVE: a direction if the next token is ICONST, '+' or '-', otherwise the cursor name. FORWARD|BACKWARD: the cursor name only if the next token is EOF or ';'.
- **Examples:**
  - DROP ROLE if, bob -> roles "if" and "bob"
  - CREATE USER mapping IN ROLE r -> CREATE ROLE-style statement for role "mapping"
  - FETCH absolute -> cursor named "absolute"
  - SET SESSION work_mem = '64kB' -> SESSION is the scope keyword; ALTER ROLE r SET session work_mem = 1 -> syntax error at "work_mem"

### DP-15-05 · SignedIconst (NumericOnly 5155, fetch_args 7581, set_statistics_value 3206, CONNECTION LIMIT 1280) · gram.y 17753

*Corrected by review item R-15-REF-3.*

- **Problem:** The '+'/'-' prefix is shared with NumericOnly's '+' FCONST | '-' FCONST. In def_arg (6642) and operator_def_arg (10500) it is also shared with qual_all_Op, because all_Op includes MathOp '+' and '-'. Integers beyond int32 are lexed as FCONST, so SignedIconst can never spell -2147483648.
- **Lookahead:** 2 (sign, number)
- **Procedure:** In def_arg and operator_def_arg: '+' or '-' followed by ICONST → SignedIconst; followed by FCONST → NumericOnly float; otherwise the sign by itself is the argument (MathOp → all_Op → qual_all_Op). In all other parents (fetch_args, set_statistics_value, CONNECTION LIMIT, SeqOptElem, var_value, createdb options) keep the rule: consume an optional '+'/'-', then the sign must be followed by ICONST -> SignedIconst (or FCONST -> the float alternative, but only where the parent is NumericOnly; elsewhere it is a syntax error at the FCONST). Any other token -> syntax error at that token. Parents use {ICONST, '+', '-'} as the FIRST set, e.g. fetch_args count vs cursor name.
- **Examples:**
  - ALTER TABLE t ALTER COLUMN a SET STATISTICS -1 -> accepted
  - FETCH -2147483648 FROM c -> syntax error at "2147483648"
  - ALTER SEQUENCE s INCREMENT BY -2147483648 -> accepted via NumericOnly '-' FCONST
  - CREATE OPERATOR @@@ (NEGATOR = -) -> accepted ('-' alone is a qual_all_Op argument)

### DP-15-06 · PLpgSQL_Expr · gram.y 17858

- **Problem:** Ten consecutive optional parts, any or all of which may be empty (empty input is valid). Bison reduces the empty parts by default reductions.
- **Lookahead:** 1
- **Procedure:** The order is fixed, and each part is chosen by its first token: DISTINCT/ALL -> opt_distinct_clause; '\*' or FIRST(a_expr) -> target_list; FROM; WHERE; GROUP_P; HAVING; WINDOW; ORDER; LIMIT/OFFSET/FETCH -> select_limit; FOR -> locking clause. All starters are reserved and disjoint from FIRST(a_expr). After the locking clause, run the WITH TIES check, then require EOF (syntax error at any leftover token). WITH, INTO, set operations and VALUES/TABLE are not allowed, and the locking clause may only come after LIMIT/OFFSET/FETCH.
- **Examples:**
  - (MODE_PLPGSQL_EXPR) empty input -> accepted
  - (EXPR) x FROM t FOR UPDATE LIMIT 1 -> syntax error at "LIMIT"
  - (EXPR) x UNION SELECT 1 -> syntax error at "UNION"

### DP-15-07 · PLAssignStmt / plassign_target / plassign_equals · gram.y 17895

*Corrected by review item R-15-REF-4.*

- **Problem:** The indirection loop ends at ':=' or '='. check_indirection's error must be raised only after the whole PLpgSQL_Expr, even though the indirection is parsed first.
- **Lookahead:** 1
- **Procedure:** The target must be PARAM or a ColId-class token; anything else is a syntax error there. While the token is '.' or '[', parse an indirection_el ('.' ColLabel | '.' '\*' | '[' a_expr ']' | slice). Require COLON_EQUALS or '='. Parse PLpgSQL_Expr, including its WITH TIES check. Then, if some '.\*' element is not the last one, raise 'improper use of "\*"'. When the indirection check fails, report the error at the last token the lexer returned. If PLpgSQL_Expr ended with FOR READ ONLY, that token is ONLY, and the following token must not be lexed. Otherwise it is the lookahead token that ended the expression: EOF gives 'at end of input'; a leftover token gives 'at or near' that token. Finally require EOF.
- **Examples:**
  - (ASSIGN1) a[1:2] := b -> accepted
  - (ASSIGN2) r.\*.f := 1 -> improper use of "\*" at end of input
  - (ASSIGN2) r.\*.f := 1 + -> syntax error at end of input (the expression error wins)
  - (ASSIGN2) r.\*.f := 1 FOR READ ONLY -> improper use of "\*" at or near "ONLY" (no lookahead is read after ONLY)

### DP-15-08 · col_name_keyword BETWEEN after RANGE|ROWS|GROUPS (frame_extent 16791) · gram.y 18332

- **Problem:** BETWEEN is either the frame keyword (BETWEEN bound AND bound) or the column "between" that starts a single frame_bound. Bison decides on the next token, using %nonassoc BETWEEN precedence.
- **Lookahead:** 2
- **Procedure:** On BETWEEN, peek N. If N is BETWEEN, LIKE, ILIKE, SIMILAR or NOT_LA: syntax error at N. If N is IS, ISNULL, NOTNULL, or any token that cannot start a frame_bound: BETWEEN is a columnref; parse an a_expr starting with it, then PRECEDING|FOLLOWING (a single bound). Otherwise it is the keyword, and frame_bound AND frame_bound follows. That covers UNBOUNDED, CURRENT_P and every a_expr start, including Op, OPERATOR, AT, '+', '-', PRECEDING, FOLLOWING, IDENT and constants.
- **Examples:**
  - ... OVER (ROWS BETWEEN between PRECEDING AND CURRENT ROW) -> syntax error at the second "between"
  - ... OVER (ROWS between IS NULL PRECEDING) -> accepted (column between)
  - ... OVER (ROWS between - 1 PRECEDING) -> keyword path, syntax error at ")"

### DP-15-09 · unreserved_keyword CUBE/ROLLUP at group_by_item start (13745) · gram.y 18037

- **Problem:** CUBE/ROLLUP can start cube_clause/rollup_clause, or be a column or function name inside an a_expr.
- **Lookahead:** 2
- **Procedure:** At the start of a group_by_item, CUBE or ROLLUP followed by '(' is cube_clause/rollup_clause: '(' expr_list ')', and expr_list may not be empty. Otherwise parse an a_expr in which the word is a name. Anywhere else they are ordinary names.
- **Examples:**
  - SELECT 1 GROUP BY cube() -> syntax error at ")"
  - SELECT cube FROM (VALUES (1)) AS t(cube) GROUP BY cube -> accepted
  - GROUP BY rollup + 1 -> a_expr

### DP-15-10 · unreserved_keyword OPERATOR at operand start (qual_Op 16956) and in def_arg (6642, qual_all_Op 16962) · gram.y 18171

- **Problem:** OPERATOR can begin the OPERATOR(op) syntax or be a name (function, column or type 'operator').
- **Lookahead:** 2
- **Procedure:** Where a prefix qual_Op (start of an a_expr/b_expr operand) or a qual_all_Op (def_arg/operator_def_arg) is possible, OPERATOR followed by '(' is OPERATOR '(' any_operator ')'. Otherwise OPERATOR is a name. Where neither is possible (FROM item, CREATE TABLE operator ...), OPERATOR '(' is an ordinary function call or name.
- **Examples:**
  - SELECT operator(1) -> syntax error at "1"
  - SELECT OPERATOR(pg_catalog.-) 1 -> accepted
  - SELECT \* FROM operator(1) -> accepted (function call)

### DP-15-11 · unreserved_keyword UNBOUNDED at frame_bound start (16854) · gram.y 18288

- **Problem:** UNBOUNDED PRECEDING|FOLLOWING is the keyword bound, but "unbounded" can also be a column used as an offset expression.
- **Lookahead:** 2
- **Procedure:** At a frame_bound start, UNBOUNDED followed by PRECEDING or FOLLOWING is the keyword bound. Otherwise UNBOUNDED is a name that starts an a_expr offset.
- **Examples:**
  - OVER (ROWS unbounded FOLLOWING) -> frame start cannot be UNBOUNDED FOLLOWING (42P20)
  - OVER (ROWS "unbounded" FOLLOWING) -> frame starting from following row cannot end with current row
  - OVER (ROWS unbounded + 1 PRECEDING) -> offset expression

### DP-15-12 · unreserved_keyword NESTED at json_table_column_definition start (14613) · gram.y 18151

- **Problem:** NESTED [PATH] 'path' COLUMNS (...) competes with a column named nested.
- **Lookahead:** 2
- **Procedure:** At the start of a JSON_TABLE column: NESTED + PATH is a nested column with an explicit PATH, and an SCONST must follow; NESTED + SCONST is a nested column without PATH; NESTED + anything else is a ColId column definition.
- **Examples:**
  - COLUMNS (nested path PATH '$.a') -> syntax error at "PATH"
  - COLUMNS (nested int PATH '$.a') -> ordinary column "nested"
  - COLUMNS (nested '$.a' COLUMNS (b int)) -> nested path

### DP-15-13 · type_function_name vs ColId indirection (func_name 17639, c_expr 15791, GenericType 14820) · gram.y 17937

*Corrected by review item R-15-REF-5.*

- **Problem:** IDENT and unreserved words can start either an unqualified type_function_name or a qualified ColId indirection. col_name and type_func_name keywords are each allowed in only one of the two. Type-name contexts differ: GenericType is type_function_name [attrs] opt_type_modifiers and never uses ColId or indirection.
- **Lookahead:** 2
- **Procedure:** Make the rule depend on the context. In c_expr and func_name: IDENT/unreserved: if the next token is '.' or '[', parse ColId indirection; otherwise type_function_name. In c_expr, after the name: '(' -> call, SCONST -> typed literal, anything else -> columnref. col_name keyword: only ColId [indirection]; unqualified and followed by '(' is an error at '(' unless the keyword has its own production. type_func_name keyword: only type_function_name. In func_name a following '.' is an error at '.'. In type-name contexts (Typename/GenericType, func_type, casts), the first name must be IDENT, an unreserved keyword or a type_func_name keyword, or a col_name keyword that starts its own type production. A col_name keyword without one (BETWEEN, EXISTS, VALUES, ROW, NONE, ...) is a syntax error at the keyword itself, even when '.' follows. After the name, '.' starts attrs ('.' ColLabel)+, '(' starts the type modifiers, and '[' or ARRAY starts array bounds, never subscripts.
- **Examples:**
  - SELECT left.x(1) -> syntax error at "."
  - CREATE FUNCTION between() RETURNS int LANGUAGE sql AS 'select 1' -> syntax error at "("
  - SELECT 1::left.x -> accepted by raw_parser
  - SELECT 1::foo[] -> accepted (array bounds, not a subscript)
  - SELECT 1::between.x -> syntax error at "between"

### DP-15-14 · unreserved_keyword NEXT / PRIOR / FIRST_P / LAST_P in fetch_args · gram.y 7581

*Source: added from review item R-15-MDP-1.*

- **Problem:** These direction keywords are also valid cursor names (FETCH next opens a cursor named "next"). The spec covers only ABSOLUTE, RELATIVE, FORWARD and BACKWARD. States 793, 797, 798 and 799 reduce the keyword to a name only for lookahead $end or ';'; their default action is opt_from_in → ε.
- **Procedure:** After FETCH or MOVE, NEXT|PRIOR|FIRST_P|LAST_P is the cursor name only if the next token is EOF or ';'. Otherwise it is the direction: FROM or IN_P → from_in; a ColId-class token → cursor name after an empty opt_from_in; anything else → syntax error at that token.

### DP-15-15 · unreserved_keyword LOCAL / ROLE after SET (VariableSetStmt 1656, set_rest_more 1767) · gram.y 1656

*Source: added from review item R-15-MDP-2.*

- **Problem:** SET LOCAL (state 855) and SET ROLE (state 857) have the same choice between a keyword and a variable name as SET SESSION. Examples: SET local = 1 and SET role TO x are variable assignments, while SET LOCAL work_mem = 1 and SET ROLE bob are keyword forms.
- **Procedure:** Peek the token after LOCAL or ROLE. If it is TO, '=', FROM or '.', the word is the start of var_name. Otherwise LOCAL is the scope keyword (set_rest follows) and ROLE starts SET ROLE NonReservedWord_or_Sconst. A token that fits neither reading is a syntax error at that token.

### DP-15-16 · unreserved_keyword OPERATOR in ExclusionConstraintElem · gram.y 4554

*Source: added from review item R-15-MDP-3.*

- **Problem:** After index_elem WITH, OPERATOR is either OPERATOR '(' any_operator ')' or a schema name in any_operator: ColId '.' any_operator (state 5706). This state has no conflict, so the spec's OPERATOR decision point (which lists only the two precedence-resolved states) does not cover it.
- **Procedure:** In EXCLUDE (... WITH ...), OPERATOR followed by '(' → OPERATOR(any_operator). Followed by '.' → OPERATOR is a schema ColId and a qualified operator follows (WITH operator.&&). Anything else → syntax error at that token.

## Precedence

### PREC-15-01 · gram.y 18332

- **Rule:** col_name_keyword: BETWEEN (LALR state after RANGE|ROWS|GROUPS BETWEEN in frame_extent 16791)
- **Precedence:** Rule precedence is BETWEEN (%nonassoc BETWEEN IN_P LIKE ILIKE SIMILAR NOT_LA). 15 S/R conflicts.
- **Effect:** Next token Op, AT, OPERATOR, PRECEDING, FOLLOWING, '+' or '-': shift, so BETWEEN is the frame keyword. IS, ISNULL or NOTNULL: reduce, so BETWEEN is the column "between" in a single bound. BETWEEN, LIKE, ILIKE, SIMILAR or NOT_LA: explicit syntax error at that token. Other tokens shift if they start a frame_bound; otherwise the default reduce (column) applies.

### PREC-15-02 · gram.y 18037

- **Rule:** unreserved_keyword: CUBE (group_by_item start; cube_clause 13773)
- **Precedence:** CUBE (%nonassoc, IDENT level) \< '(' (%left)
- **Effect:** Shift: at a GROUP BY item start, CUBE '(' always begins cube_clause, so a function named cube cannot be called there unqualified and cube() is an error at ')'. CUBE not followed by '(' reduces to a name.

### PREC-15-03 · gram.y 18229

- **Rule:** unreserved_keyword: ROLLUP (group_by_item start; rollup_clause 13766)
- **Precedence:** ROLLUP (%nonassoc, IDENT level) \< '('
- **Effect:** Shift: at a GROUP BY item start, ROLLUP '(' is always rollup_clause; otherwise ROLLUP is a name.

### PREC-15-04 · gram.y 18171

- **Rule:** unreserved_keyword: OPERATOR (2 states: a_expr/b_expr operand start with qual_Op 16956; def_arg/operator_def_arg with qual_all_Op 16962)
- **Precedence:** OPERATOR (%left Op OPERATOR) \< '('
- **Effect:** Shift: OPERATOR '(' is always the OPERATOR(any_operator) syntax at an operand start, so operator(1) is an error at '1'. In definition arguments it is qual_all_Op, never a type named operator with typmods.

### PREC-15-05 · gram.y 18288

- **Rule:** unreserved_keyword: UNBOUNDED (frame_bound start 16854)
- **Precedence:** UNBOUNDED (%nonassoc UNBOUNDED NESTED, below IDENT) \< PRECEDING, FOLLOWING (IDENT level)
- **Effect:** Shift: UNBOUNDED PRECEDING|FOLLOWING is always the keyword bound. A column named unbounded can be an offset only when quoted or followed by an operator.

### PREC-15-06 · gram.y 18151

*Corrected by review item R-15-OC-5.*

- **Rule:** unreserved_keyword: NESTED (json_table_column_definition start 14613)
- **Precedence:** NESTED (%nonassoc UNBOUNDED NESTED) \< PATH (IDENT level)
- **Effect:** Shift: NESTED PATH always starts a nested-path column (an SCONST must follow), so a column named nested of the unqualified type path needs quoting. A qualified type name works: COLUMNS (nested pg_catalog.path PATH '$.a') is accepted, because NESTED followed by IDENT reduces to ColId.

## Action checks

### CHK-15-01 · RoleId · gram.y 17769

*Corrected by review item R-15-OC-2.*

- **Message:** `role name "public" is reserved`
- **SQLSTATE:** `42939`
- **Position:** parser_errposition(@1): start of the RoleSpec token
- **Condition:** RoleSpec is ROLESPEC_PUBLIC: the NonReservedWord value equals "public" (public, PUBLIC, "public", U&"public"). Contexts (also for CHK-15-02 to CHK-15-04): CREATE ROLE/USER/GROUP, ALTER ROLE|USER|GROUP ... RENAME TO (both RoleIds), and ALTER GROUP \<PUBLIC/CURRENT_\*/SESSION_USER> followed by any token other than ADD or DROP, because of the default reduction in state 984 (for example `ALTER GROUP public )` gives 42939 at 13). It is not limited to RENAME TO.

### CHK-15-02 · RoleId · gram.y 17776

- **Message:** `SESSION_USER cannot be used as a role name here`
- **SQLSTATE:** `42939`
- **Position:** parser_errposition(@1): the SESSION_USER token
- **Condition:** RoleSpec is the SESSION_USER keyword.

### CHK-15-03 · RoleId · gram.y 17783

- **Message:** `CURRENT_USER cannot be used as a role name here`
- **SQLSTATE:** `42939`
- **Position:** parser_errposition(@1): the CURRENT_USER token
- **Condition:** RoleSpec is the CURRENT_USER keyword.

### CHK-15-04 · RoleId · gram.y 17790

- **Message:** `CURRENT_ROLE cannot be used as a role name here`
- **SQLSTATE:** `42939`
- **Position:** parser_errposition(@1): the CURRENT_ROLE token
- **Condition:** RoleSpec is the CURRENT_ROLE keyword.

### CHK-15-05 · RoleSpec · gram.y 17815

*Corrected by review item R-15-OC-3.*

- **Message:** `role name "none" is reserved`
- **SQLSTATE:** `42939`
- **Position:** parser_errposition(@1): the name token
- **Condition:** The NonReservedWord value equals "none": the keyword NONE in any case, or a quoted/Unicode identifier exactly none. It fires in every RoleSpec context (role_list, grantee, OWNER TO, auth_ident, GRANTED BY, CREATE SCHEMA AUTHORIZATION, ALTER ROLE ...) when the name is reduced, before the next token is examined. Exception: when the name token itself makes parser.c peek (a UIDENT such as U&"none"), the following token is lexed first, so a lexer error in it is reported before the 42939 error (T-15-039).

### CHK-15-06 · PLpgSQL_Expr · gram.y 17880

- **Message:** `WITH TIES cannot be specified without ORDER BY clause`
- **SQLSTATE:** `42601`
- **Position:** parser_errposition($9->optionLoc): the WITH token of FETCH FIRST|NEXT [n] ROW|ROWS WITH TIES (@5 of limit_clause, or @4 when the count is omitted)
- **Condition:** opt_sort_clause is empty and opt_select_limit has limitOption WITH_TIES. It is checked when PLpgSQL_Expr is reduced: after the optional locking clause, before EOF is verified. There is no SKIP LOCKED / WITH TIES check here, unlike insertSelectOptions.

### CHK-15-07 · PLAssignStmt · gram.y 17900

*Corrected by review item R-15-OC-1, R-15-REF-4.*

- **Message:** `improper use of "*" (raised by parser_yyerror, so the full text is 'improper use of "*" at or near "<token>"' or 'improper use of "*" at end of input')`
- **SQLSTATE:** `42601`
- **Position:** The last token returned by base_yylex (Bison reads no new token). Normally that is the lookahead after the complete statement: EOF, giving a cursor at input length + 1, or a leftover token. When PLpgSQL_Expr ends with FOR READ ONLY, no lookahead has been read, and the message is 'improper use of "\*" at or near "ONLY"' with the cursor on ONLY.
- **Condition:** check_indirection (helper at line 19239) finds an A_Star ('.\*') indirection element that is not the last element of opt_indirection. It is evaluated only after PLpgSQL_Expr has been fully parsed and reduced, including the WITH TIES check.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-15-001** · reject · `CREATE ROLE none`  
  RoleSpec action: role name "none" is reserved, 42939, position 13.
- **T-15-002** · reject · `CREATE ROLE none 'oops`  
  Same 42939 error at position 13. The consistent LALR states reduce RoleSpec without lexing the unterminated string, so the lexer must be lazy.
- **T-15-003** · accept · `DROP ROLE IF EXISTS "NONE", "Public"`  
  The public/none checks are case-sensitive string compares; quoted "NONE" and "Public" are ordinary names.
- **T-15-004** · reject · `CREATE ROLE public`  
  RoleId: role name "public" is reserved, 42939, position 13.
- **T-15-005** · reject · `CREATE USER current_user`  
  RoleId: CURRENT_USER cannot be used as a role name here, 42939, position 13.
- **T-15-006** · reject · `ALTER GROUP public`  
  After ALTER GROUP RoleSpec, the RoleId reduction is the default action, so the result is role name "public" is reserved (42939, position 13), not a syntax error at end of input.
- **T-15-007** · accept · `ALTER ROLE public`  
  AlterRoleStmt with RoleSpec PUBLIC and an empty option list; RoleId is not involved (parse-level acceptance).
- **T-15-008** · reject · `ALTER ROLE current_role RENAME TO bob`  
  RENAME triggers the RoleId reduction: CURRENT_ROLE cannot be used as a role name here, 42939, position 12.
- **T-15-009** · reject · `GRANT SELECT ON TABLE no_such_table TO none`  
  grantee RoleSpec: role name "none" is reserved, 42939, position 40.
- **T-15-010** · accept · `SELECT 1 AND, 2 IS, 3 COLLATE, 4 OPERATOR, 5 AT, 6 SIMILAR, 7 BETWEEN, 8 IN, 9 LIKE, 10 ILIKE, 11 OR`  
  Each operator-capable bare keyword followed by ',' or EOF (set L) reduces to BareColLabel.
- **T-15-011** · accept · `SELECT 'a' = 'b' escape, 1 not, 2 select`  
  ESCAPE, NOT (not NOT_LA, since ',' follows) and the reserved SELECT are bare labels after a complete expression.
- **T-15-012** · reject · `SELECT 1 + 2 COLLATE FROM t`  
  COLLATE binds tighter than '+', so it is shifted in the inner state with no label option: syntax error at or near "FROM", position 22.
- **T-15-013** · reject · `SELECT 'a' LIKE 'b' escape`  
  ESCAPE > LIKE, so it is shifted as LIKE...ESCAPE: syntax error at end of input, position 27.
- **T-15-014** · reject · `SELECT 'a' LIKE 'b' like`  
  %nonassoc gives an explicit error after 'x LIKE y': syntax error at or near "like", position 21, even though LIKE is a bare label.
- **T-15-015** · reject · `SELECT t.not BETWEEN 1 AND 2 FROM t`  
  The filter turns NOT into NOT_LA, which is not a ColLabel: syntax error at or near "not", position 10.
- **T-15-016** · reject · `SELECT nulls first`  
  NULLS followed by FIRST becomes NULLS_LA, which cannot start a target: syntax error at or near "nulls", position 8.
- **T-15-017** · reject · `SELECT U&'x' uescape`  
  The filter consumes UESCAPE after USCONST and needs an SCONST: 'UESCAPE must be followed by a simple string literal at end of input', 42601, position 21.
- **T-15-018** · reject · `SELECT 1 without`  
  WITHOUT is AS_LABEL (not bare): syntax error at or near "without", position 10.
- **T-15-019** · accept · `SELECT 1 AS without, 2 AS with, 3 AS year`  
  ColLabel accepts every keyword. WITH and WITHOUT stay plain because ',' or EOF follows.
- **T-15-020** · reject · `SELECT left FROM t`  
  LEFT is type_func_name, so it can only be a func_name needing '(' or Sconst: syntax error at or near "FROM", position 13.
- **T-15-021** · accept · `SELECT between, left(between, 1) FROM (VALUES ('ab')) AS t(between)`  
  col_name BETWEEN is a valid ColId (column and alias); type_func_name LEFT is a valid function name.
- **T-15-022** · reject · `SELECT 1::between`  
  A col_name keyword is not a type_function_name or a ConstTypename: syntax error at or near "between", position 11.
- **T-15-023** · reject · `CREATE FUNCTION between() RETURNS int LANGUAGE sql AS 'select 1'`  
  func_name with a col_name keyword requires ColId indirection: syntax error at or near "(", position 24.
- **T-15-024** · reject · `SELECT 1 GROUP BY cube()`  
  CUBE '(' is shifted into cube_clause (CUBE \< '('), and expr_list may not be empty: syntax error at or near ")", position 24.
- **T-15-025** · reject · `SELECT operator(1)`  
  OPERATOR '(' is shifted as qual_Op (OPERATOR \< '('): syntax error at or near "1", position 17.
- **T-15-026** · reject · `SELECT sum(1) OVER (ROWS BETWEEN between PRECEDING AND CURRENT ROW)`  
  The %nonassoc BETWEEN conflict in frame_extent gives an explicit error: syntax error at or near "between" (the second one), position 34.
- **T-15-027** · accept · `SELECT sum(1) OVER (ROWS between IS NULL PRECEDING)`  
  IS \< BETWEEN, so BETWEEN reduces to the column "between" and the frame is the single bound (between IS NULL) PRECEDING. raw_parser accepts; parse analysis fails later.
- **T-15-028** · reject · `SELECT sum(1) OVER (ROWS unbounded FOLLOWING)`  
  UNBOUNDED FOLLOWING is shifted as the keyword bound, so frame_extent fails with 'frame start cannot be UNBOUNDED FOLLOWING', 42P20, position 26.
- **T-15-029** · reject · `SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (nested path PATH '$.a'))`  
  NESTED \< PATH, so the first 'path' is shifted as path_opt and an SCONST is required: syntax error at or near "PATH", position 63.
- **T-15-030** · reject · `FETCH -2147483648 FROM c`  
  2147483648 is lexed as FCONST, so SignedIconst's '-' Iconst fails: syntax error at or near "2147483648", position 8.
- **T-15-031** · accept · `SELECT 1 IN (1) in` · *review R-15-XT-1*  
  No %nonassoc conflict follows IN '(' expr_list ')', so IN followed by EOF is the bare label. This refuted the original step (1) of DP-15-02, which now skips IN lists. *(corrected by R-15-REF-1)*
- **T-15-032** · reject · `SELECT 1 BETWEEN 0 AND 2 in` · *review R-15-XT-2*  
  The rule a_expr BETWEEN ... AND a_expr has an explicit %nonassoc error on IN_P: syntax error at or near "in", position 26. This shows where step (1) does apply.
- **T-15-033** · accept · `SET SESSION work_mem = '64kB'` · *review R-15-XT-3*  
  State 859 treats SESSION as a variable name only before TO, '=', FROM or '.'. Here it is the scope keyword of VariableSetStmt.
- **T-15-034** · reject · `ALTER ROLE r SET session work_mem = 1` · *review R-15-XT-4*  
  SetResetClause has no scope reading (state 1410): session becomes var_name and the error is syntax error at or near "work_mem", position 26.
- **T-15-035** · accept · `CREATE OPERATOR @@@ (NEGATOR = -)` · *review R-15-XT-5*  
  In def_arg, '-' followed by ')' reduces to MathOp → qual_all_Op. It is not a SignedIconst sign.
- **T-15-036** · accept · `SELECT 1::foo[]` · *review R-15-XT-6*  
  In GenericType, '[' starts opt_array_bounds, not ColId indirection.
- **T-15-037** · reject · `SELECT 1::between.x` · *review R-15-XT-7*  
  A col_name keyword is not a type_function_name, even with attrs: syntax error at or near "between", position 11.
- **T-15-038** · accept · `FETCH next` · *review R-15-XT-8*  
  State 798 reduces NEXT to a cursor name on lookahead $end.
- **T-15-039** · reject · `CREATE ROLE U&"none" 'oops` · *review R-15-XT-9*  
  For UIDENT the filter peeks ahead for UESCAPE before RoleSpec is reduced. The lexer error wins: unterminated quoted string at or near "'oops", 42601, position 22. Without the trailing string, the error is 42939 at position 13.
- **T-15-040** · reject · `(MODE_PLPGSQL_ASSIGN2) r.*.f := 1 FOR READ ONLY` · *review R-15-XT-10*  
  The consistent states after FOR READ ONLY read no lookahead, so check_indirection reports improper use of "\*" at or near "ONLY", 42601, position 21, not at end of input.

## Notes

- **N-15-01:** How the facts were checked: Bison 3.8.2 (WSL Ubuntu-26.04) was run on REL_19 gram.y with --report=itemsets,lookaheads,solved, output to stdout only; no PostgreSQL build was done and no files were written. Rules 2485-3476 (this chunk) take part in exactly 22 precedence-resolved conflicts: CUBE 1, ROLLUP 1, OPERATOR 2, UNBOUNDED 2, NESTED 1, BETWEEN 15. The chunk contains no %prec.
- **N-15-02:** Keyword table: gram.y lists match kwlist.h REL_19 exactly. 499 keywords = 335 unreserved + 63 col_name + 23 type_func_name + 78 reserved, each in exactly one list. 458 are BARE_LABEL. The 41 AS_LABEL keywords are: ARRAY AS CHAR CHARACTER CREATE DAY EXCEPT FETCH FILTER FOR FROM GRANT GROUP HAVING HOUR IGNORE INTERSECT INTO ISNULL LIMIT MINUTE MONTH NOTNULL OFFSET ON ORDER OVER OVERLAPS PRECISION RESPECT RETURNING SECOND TO UNION VARYING WHERE WINDOW WITH WITHIN WITHOUT YEAR. Generate the C# table from kwlist.h.
- **N-15-03:** Name text: an IDENT value is downcased unless quoted, and truncated to NAMEDATALEN-1 either way: scan.l xdstop calls truncate_identifier, so quoted identifiers are also truncated (with a NOTICE); only downcasing is skipped. UIDENT is truncated after de-escaping in the filter. A keyword used as a name yields its lowercase kwlist spelling, so AS SELECT gives 'select'. Quoted identifiers are always IDENT and pass every category test, but RoleSpec still compares the text with "public"/"none". In the CST, keep the keyword's own token kind and expose the normalized name. *(corrected by R-15-OC-7)*
- **N-15-04:** The filter tokens NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA are in no category: never ColId, ColLabel or BareColLabel. So 'SELECT format json', 'SELECT nulls first' and 'SELECT t.not IN (1) FROM t' fail at the first word, while 'SELECT 1 AS nulls' works. Classify only after the filter has run.
- **N-15-05:** Bare labels: only AND AT BETWEEN COLLATE ILIKE IN IS LIKE OPERATOR OR SIMILAR overlap with expression continuation (conflict-free LALR(1), no precedence). The label lookahead set L is the same in every target_list context (SELECT, RETURNING, PLpgSQL_Expr) because of LALR merging. The AS_LABEL words exist so that DOUBLE PRECISION, CHARACTER VARYING, INTERVAL .. DAY TO SECOND, TIME WITH/WITHOUT TIME ZONE, ::int ARRAY, FILTER, WITHIN GROUP, OVER, IGNORE/RESPECT NULLS, ISNULL/NOTNULL, OVERLAPS and clause starters are never taken as labels.
- **N-15-06:** Error ordering: Bison uses default reductions. Action errors (RoleSpec 'none', RoleId reserved names, PLpgSQL_Expr WITH TIES, PLAssignStmt check_indirection) therefore fire before any syntax error in the following token. In consistent states the next token is not even lexed, e.g. 'CREATE ROLE none \<lexer error>'. Lex lazily and run these checks before peeking, except where Bison's state needs the lookahead first (the ALTER GROUP|ROLE|USER RoleSpec states). A second exception: when the name token itself makes parser.c peek (UIDENT such as U&"none"/U&"public", or the unreserved keywords FORMAT, NULLS_P and WITHOUT used as role names), the following token is lexed first, so a lexer error in it is reported before the 42939 error (T-15-039). *(corrected by R-15-OC-3)*
- **N-15-07:** RoleSpec details: 'none' is rejected in every RoleSpec context; PUBLIC, CURRENT_\* and SESSION_USER are rejected only where RoleId is required. USER and SYSTEM_USER are not RoleSpecs (syntax error). SET ROLE none and SET SESSION AUTHORIZATION use NonReservedWord_or_Sconst and are not checked. NONE is a col_name keyword, so unquoted none reaches RoleSpec through NonReservedWord.
- **N-15-08:** Other chunks also resolve keyword-vs-name conflicts with keyword token precedence: opt_existing_window_name (empty %prec Op, so PARTITION, RANGE, ROWS and GROUPS are never window names); relation_expr_opt_alias (%prec UMINUS, so SET is never an alias); json_predicate_type_constraint (IS JSON VALUE|OBJECT|SCALAR shift); json_key_uniqueness_constraint_opt (WITH/WITHOUT UNIQUE [KEYS] shift). Beyond these, 211 LALR states mix a keyword-category reduction with keyword-led items (counted by parsing the bison report while following '|' continuation lines): the 11 target_el bare-label states plus 200 others, including SET LOCAL (855), SET SESSION (859), SET ROLE (857), WITH RECURSIVE (886), DEALLOCATE PREPARE (720), RELEASE SAVEPOINT (830), privilege_target DATABASE/SCHEMA/... (2028-2041) and frame_extent BETWEEN (6096). Each parent needs the 2-token rule described in the decision points. *(corrected by R-15-OC-4)*
- **N-15-09:** PL/pgSQL modes: raw_parser injects MODE_PLPGSQL_EXPR or MODE_PLPGSQL_ASSIGN1/2/3 (location 0) as the first token, so provide separate RD entry points; nnames is 1/2/3 by mode. PLpgSQL_Expr has no SELECT keyword and no WITH, INTO, VALUES, TABLE or set operations. FOR locking may only follow LIMIT/OFFSET/FETCH. Empty input is valid, and the RawStmt location is then -1. Unlike SELECT, the SKIP LOCKED + WITH TIES combination is not rejected here.
- **N-15-10:** PLAssignStmt check_indirection runs after every syntax check of the expression and after the WITH TIES check. Its message points at the last token returned by base_yylex: usually the token after the statement ('at end of input'), but ONLY when the expression ends with FOR READ ONLY, because Bison then reads no lookahead. 'a.\*' alone (star last) is accepted. *(corrected by R-15-REF-4, R-15-OC-1)*
- **N-15-11:** Iconst/SignedIconst: ICONST covers decimal, hex (0x), octal (0o), binary (0b) and underscore-separated integers that fit int32; everything else is FCONST. SignedIconst therefore cannot spell -2147483648, while NumericOnly can ('-' FCONST).
- **N-15-12:** CST fidelity: the filter merges U&'..' UESCAPE '!' (three lexemes) into one SCONST, and UIDENT UESCAPE '!' into one IDENT. Represent each as one composite token or node so that every lexeme belongs to exactly one node. The core lexer also merges SQL-standard string continuation ('a' \<newline> 'b', and the same for E'', B'', X'', U&'') into one SCONST/BCONST/XCONST, with whitespace and comments inside the token. The composite-token design must cover this, not only the USCONST UESCAPE SCONST merge. UESCAPE is an unreserved, bare-label keyword: 'SELECT 'x' uescape' labels the column, but after U&'..' it must be followed by a simple string literal (lexer-level 42601 error). *(corrected by R-15-OC-8)*
- **N-15-13:** Category restrictions to port exactly. col_name keywords (INT, BETWEEN, EXISTS, VALUES, ROW, TIME, NONE, ...) are valid ColIds but not unqualified function names, and not generic type names at all: in type-name contexts a col_name keyword without its own type production fails at the keyword even when '.' follows (SELECT 1::between.x fails at between, DP-15-13). type_func_name keywords (LEFT, JOIN, IS, LIKE, ILIKE, SIMILAR, VERBOSE, ...) are function and type names but not ColIds: 'CREATE TABLE left', 'AS t(left)' and 'SELECT left FROM t' all fail. Reserved keywords appear as names via ColLabel (after AS, or after '.'), e.g. t.select, as a BareColLabel for the 56 of them that are bare labels (SELECT 1 select), and directly in def_arg (6643) and operator_def_arg (10502). *(corrected by R-15-REF-5, R-15-OC-6)*
- **N-15-14:** Testing: the PL/pgSQL entry points cannot be reached from plain statements. Exercise them through plpgsql functions/DO blocks or a test hook that calls raw_parser(str, RAW_PARSE_PLPGSQL_\*). Some accept tests (ALTER ROLE public; the ROWS between IS NULL frame) pass raw_parser but fail later in parse analysis or execution.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- opt_distinct_clause (13486)
- opt_target_list (17540)
- from_clause (13868)
- where_clause (14344)
- group_clause (13721)
- having_clause (13787)
- window_clause (16674)
- opt_sort_clause (13491)
- opt_select_limit (13557)
- opt_for_locking_clause (13797)
- opt_indirection (17275)

## Review items

Every item of the adversarial review ([verify 15](../planning/workflows/gram19-rd-spec/agents/30-verify-15-iconst.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is mostly reliable. All 30 tests, the 22-conflict census, the keyword counts (335/63/23/78, 458 bare), the label lookahead set L and the RoleId/RoleSpec default-reduction behaviour match a simulation of the REL_19 LALR tables. However, five procedures would mis-parse or misplace errors and must be fixed before porting: DP2 step (1) over-applies %nonassoc, the SET SESSION fallback is backwards for top-level SET, the sign rule in def_arg is too strict, the check_indirection position after FOR READ ONLY is wrong, and the GenericType rules in DP13 are wrong.

### Refuted decision procedures

#### R-15-REF-1 · BareColLabel in target_el (a_expr BareColLabel, line 17557), step (1)

- **Why:** %nonassoc produces explicit error entries only in states that have a shift/reduce conflict, that is, after rules whose last RHS symbol is an a_expr operand. These forms end in ')' or a keyword: a_expr [NOT_LA] IN_P '(' expr_list ')' or select_with_parens (REL_19 inlines in_expr), a_expr subquery_Op sub_type '(' a_expr ')' or select_with_parens, and a_expr IS [NOT] NULL/TRUE/FALSE/UNKNOWN/DOCUMENT/NORMALIZED/JSON. They are reduced by default reduction with no conflict; the bison 'solved' report has no entries for rules 2084-2094 or 2101-2110. K then goes straight to the merged label/operator state (2305, 2354, 2168, 2326). I checked this with a table-driven simulation of the REL_19 yypact/yytable/yydefact tables.
- **Counterexample:** SELECT 1 IN (1) in. The same applies to SELECT 1 NOT IN (1) in, SELECT 1 IN (1) between, SELECT 'a' LIKE ANY (ARRAY['a']) like and SELECT 1 IS NULL is. Bison accepts every one of them and uses the keyword as the column label. Step (1) reports a syntax error at the second keyword, because IN/LIKE is a nonassociative infix at K's level whose right-hand side has just been completed.
- **Fixed procedure:** Apply step (1) only when the construct just completed at the outermost level ends in an a_expr operand and has K's precedence level: x [NOT_LA] LIKE|ILIKE y [ESCAPE z], x [NOT_LA] SIMILAR TO y [ESCAPE z] or x [NOT_LA] BETWEEN [SYMMETRIC|ASYMMETRIC] b AND y, with K in {BETWEEN, IN_P, LIKE, ILIKE, SIMILAR}; or x IS [NOT] DISTINCT FROM y, with K = IS. Skip step (1) and go to step (2) after IN/NOT IN lists or subqueries, after quantified forms (LIKE ANY (...), = ALL (...)), and after IS [NOT] NULL/TRUE/FALSE/UNKNOWN/DOCUMENT/[NFx] NORMALIZED/JSON. The precedence climber in general needs the same rule, because 1 IN (1) IN (true) and 1 IS NULL IS NULL are valid.
- **Applied:** DP-15-02, T-15-031. Step (1) now fires only after constructs at K's level that end in an a_expr operand (LIKE/ILIKE/SIMILAR TO/BETWEEN with K in {BETWEEN, IN_P, LIKE, ILIKE, SIMILAR}, IS [NOT] DISTINCT FROM with K = IS) and is skipped after IN lists, quantified forms and postfix IS forms, with SELECT 1 IN (1) in added as an example.

#### R-15-REF-2 · RoleSpec / ColId vs keyword-led sibling branches: SET SESSION (VariableSetStmt 1656, set_rest 1680)

- **Why:** VariableSetStmt has SET SESSION set_rest (and SET LOCAL set_rest). In LALR state 859 the reduction unreserved_keyword: SESSION (the variable name) has lookahead {FROM, TO, '=', '.'}. Every token that can start set_rest is shifted, which makes SESSION the scope keyword. The spec's rule is correct only for the SetResetClause and FunctionSetResetClause states (1410, 2846), which have no scope reading.
- **Counterexample:** SET SESSION work_mem = '64kB'. The same applies to SET SESSION TIME ZONE 'UTC', SET SESSION ROLE bob and SET SESSION SESSION AUTHORIZATION DEFAULT. Bison accepts each one, with SESSION as the scope keyword. The spec's rule makes "session" the variable name and reports syntax error at or near "work_mem" (position 13).
- **Fixed procedure:** Top-level SET SESSION: CHARACTERISTICS → SESSION CHARACTERISTICS AS TRANSACTION ...; AUTHORIZATION → SESSION AUTHORIZATION ...; TO, '=', FROM or '.' → var_name starting with the word session; any other token that can start set_rest (IDENT, ColId keywords, TIME, TRANSACTION, ROLE, NAMES, SCHEMA, CATALOG_P, XML_P, LOCAL, SESSION) → SESSION is the scope keyword and set_rest follows. Any other token is a syntax error at that token. SET LOCAL works the same way: LOCAL is the scope keyword unless TO, '=', FROM or '.' follows. In SetResetClause (ALTER ROLE|DATABASE ... SET), SESSION is a keyword only before CHARACTERISTICS or AUTHORIZATION; in FunctionSetResetClause, only before AUTHORIZATION. Otherwise it is a variable name, so ALTER ROLE r SET session work_mem = 1 fails at "work_mem" (position 26).
- **Applied:** DP-15-04. The SET SESSION rule is replaced by the fixed procedure (scope keyword before any set_rest start, var_name only before TO, '=', FROM or '.', the SetResetClause and FunctionSetResetClause variants), except that CHARACTERISTICS commits to the SESSION CHARACTERISTICS form only when AS follows, as chunk 01 (DP-01-11, T-01-018) states; this conflict is reported.

#### R-15-REF-3 · SignedIconst (NumericOnly 5155 used inside def_arg 6642 / operator_def_arg 10500)

- **Why:** def_arg and operator_def_arg allow both NumericOnly and qual_all_Op, and all_Op includes MathOp '+' and '-'. After the sign, ICONST and FCONST are shifted into SignedIconst or NumericOnly. Every other token reduces '-' to MathOp, giving an operator-valued argument.
- **Counterexample:** CREATE OPERATOR @@@ (NEGATOR = -). The same applies to CREATE AGGREGATE a (int) (sfunc = f, stype = int, initcond = -) and ALTER OPERATOR @@@ (int4, int4) SET (RESTRICT = -). Bison accepts each one. The procedure takes '-' as a sign, sees ')', and reports a syntax error at ')'.
- **Fixed procedure:** In def_arg and operator_def_arg: '+' or '-' followed by ICONST → SignedIconst; followed by FCONST → NumericOnly float; otherwise the sign by itself is the argument (MathOp → all_Op → qual_all_Op). In all other parents (fetch_args, set_statistics_value, CONNECTION LIMIT, SeqOptElem, var_value, createdb options) keep the rule: the sign must be followed by ICONST (or FCONST where NumericOnly is allowed), otherwise it is a syntax error at that token.
- **Applied:** DP-15-05. In def_arg and operator_def_arg a sign not followed by ICONST or FCONST is now the operator argument itself (qual_all_Op), the strict rule is kept for the other parents, and CREATE OPERATOR @@@ (NEGATOR = -) is added as an example.

#### R-15-REF-4 · PLAssignStmt / plassign_target / plassign_equals (check_indirection position)

- **Why:** States 3542 (for_locking_clause: FOR READ ONLY •), 2733 (opt_for_locking_clause: for_locking_clause •), 6126 (PLpgSQL_Expr: ... opt_for_locking_clause •) and 3526 (PLAssignStmt: ... PLpgSQL_Expr •) are consistent states. Bison reduces all four without reading a lookahead, and parser_yyerror uses yylloc, which still points at ONLY.
- **Counterexample:** (MODE_PLPGSQL_ASSIGN2) r.\*.f := 1 FOR READ ONLY. Bison gives: improper use of "\*" at or near "ONLY", 42601, position 21. With a trailing ')' the result is the same, because the ')' is never lexed. The spec reports at the token after the statement: 'at end of input' (position 25) or 'at or near ")"' (position 26).
- **Fixed procedure:** When the indirection check fails, report the error at the last token the lexer returned. If PLpgSQL_Expr ended with FOR READ ONLY, that token is ONLY, and the following token must not be lexed. Otherwise it is the lookahead token that ended the expression: EOF gives 'at end of input'; a leftover token gives 'at or near' that token.
- **Applied:** DP-15-07, CHK-15-07, N-15-10. The check_indirection error is now reported at the last token the lexer returned (ONLY after FOR READ ONLY), with the counterexample added as an example.

#### R-15-REF-5 · type_function_name vs ColId indirection (GenericType 14820)

- **Why:** GenericType is type_function_name [attrs] opt_type_modifiers and never uses ColId or indirection. A '[' after a type name starts opt_array_bounds. col_name keywords can be types only through their own productions (INT, NUMERIC, CHARACTER, TIME, INTERVAL, JSON, ...).
- **Counterexample:** SELECT 1::foo[] is accepted by Bison (GenericType plus opt_array_bounds). The procedure reads IDENT '[' as ColId indirection and fails at ']'. SELECT 1::between.x gets syntax error at or near "between" (position 11) from Bison, but the procedure's rule 'col_name keyword: only ColId [indirection]' would accept it as a qualified type name.
- **Fixed procedure:** Make the rule depend on the context. In c_expr and func_name, keep the spec's procedure. In type-name contexts (Typename/GenericType, func_type, casts), the first name must be IDENT, an unreserved keyword or a type_func_name keyword, or a col_name keyword that starts its own type production. A col_name keyword without one (BETWEEN, EXISTS, VALUES, ROW, NONE, ...) is a syntax error at the keyword itself, even when '.' follows. After the name, '.' starts attrs ('.' ColLabel)+, '(' starts the type modifiers, and '[' or ARRAY starts array bounds, never subscripts.
- **Applied:** DP-15-13, N-15-13. The procedure now distinguishes c_expr/func_name from type-name contexts, where col_name keywords without their own type production fail at the keyword and '[' starts array bounds, and both counterexamples are added as examples.

### Missing decision procedures

- **R-15-MDP-1:** added verbatim as DP-15-14.
- **R-15-MDP-2:** added verbatim as DP-15-15.
- **R-15-MDP-3:** added verbatim as DP-15-16.

### Missing action checks

None.


### Extra tests

R-15-XT-1 … R-15-XT-10 are added verbatim as T-15-031 … T-15-040.

### Other corrections

#### R-15-OC-1

> actionChecks PLAssignStmt position: 'the first token after the complete statement' is wrong when PLpgSQL_Expr ends with FOR READ ONLY. In that case no lookahead has been read, and the message is 'improper use of "\*" at or near "ONLY"' with the cursor on ONLY. State the rule as 'the last token returned by base_yylex'.

- **Applied:** CHK-15-07, N-15-10. The position is now stated as the last token returned by base_yylex, which is ONLY after FOR READ ONLY.

#### R-15-OC-2

> actionChecks RoleId contexts: the check also fires for ALTER GROUP \<PUBLIC/CURRENT_\*/SESSION_USER> followed by any token other than ADD or DROP, because of the default reduction in state 984 (for example ALTER GROUP public ) gives 42939 at 13). It is not limited to RENAME TO.

- **Applied:** CHK-15-01. The RoleId contexts (for all four RoleId checks) now include ALTER GROUP followed by any token other than ADD or DROP.

#### R-15-OC-3

> Laziness claims for RoleSpec/RoleId ('before the next token is examined', 'check immediately, before lexing the next token') have an exception. When the name token itself makes parser.c peek (UIDENT such as U&"none"/U&"public", or the unreserved keywords FORMAT, NULLS_P and WITHOUT used as role names), the following token is lexed first, so a lexer error in it is reported before the 42939 error.

- **Applied:** DP-15-03, CHK-15-05, N-15-06. The laziness claims now carry the exception for name tokens that make parser.c peek (UIDENT, and FORMAT, NULLS_P, WITHOUT as role names).

#### R-15-OC-4

> Notes: 'about 160 LALR states mix a keyword-category reduction with keyword-led items' is an undercount. Parsing the bison report while following '|' continuation lines gives 211 such states: the 11 target_el bare-label states plus 200 others. The missed ones include SET LOCAL (855), SET SESSION (859), SET ROLE (857), WITH RECURSIVE (886), DEALLOCATE PREPARE (720), RELEASE SAVEPOINT (830), privilege_target DATABASE/SCHEMA/... (2028-2041) and frame_extent BETWEEN (6096).

- **Applied:** N-15-08. "About 160" is replaced by the review's count of 211 states, with the missed examples.

#### R-15-OC-5

> precedenceUses NESTED effect: 'a column named nested of type path is impossible without quoting' is overstated. COLUMNS (nested pg_catalog.path PATH '$.a') is accepted, because NESTED followed by IDENT reduces to ColId.

- **Applied:** PREC-15-06. The effect now limits the restriction to the unqualified type path and gives the accepted qualified form.

#### R-15-OC-6

> reserved_keyword summary ('as names they are valid only as ColLabel') is incomplete. reserved_keyword is also used directly by def_arg (6643) and operator_def_arg (10502), and 56 of the 78 reserved keywords are bare labels (SELECT 1 select).

- **Applied:** `reserved_keyword` summary, N-15-13. Both now mention the 56 bare-label reserved keywords and the direct uses in def_arg and operator_def_arg.

#### R-15-OC-7

> Notes: 'an IDENT value is downcased and truncated unless quoted' is wrong for quoted identifiers. scan.l xdstop calls truncate_identifier, so quoted identifiers are also truncated to NAMEDATALEN-1 (with a NOTICE); only downcasing is skipped. UIDENT is truncated after de-escaping in the filter.

- **Applied:** N-15-03. Quoted identifiers are now stated to be truncated too; only downcasing is skipped.

#### R-15-OC-8

> Sconst CST design: the core lexer also merges SQL-standard string continuation ('a' \<newline> 'b', and the same for E'', B'', X'', U&'') into one SCONST/BCONST/XCONST, with whitespace and comments inside the token. The composite-token design must cover this, not only the USCONST UESCAPE SCONST merge.

- **Applied:** `Sconst` node mapping, N-15-12. The composite-token rule now covers SQL-standard string continuation segments as well as the USCONST UESCAPE SCONST merge.

#### R-15-OC-9

> DP2 detail worth stating: in the BETWEEN merged state (2168) the default action is opt_asymmetric → ε (the operator reading), and in the LIKE/ILIKE states ALL/ANY/SOME reduce subquery_Op. Garbage after K therefore follows the operator path, although the error position is the same.

- **Applied:** DP-15-02. Step (2) now states the default operator readings of the BETWEEN (2168) and LIKE/ILIKE merged states.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
