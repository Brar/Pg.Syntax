# gram19-rd-spec / spec 15: Iconst…

> Verbatim rendering of agent `a3be1e41bed70f3f6` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`15-spec-15-iconst.json`](15-spec-15-iconst.json). Review fixes from later agents are NOT applied here.

### nonterminals (20)

#### nonterminals [1]

**name**: Iconst

**line**: 17750

**role**: other

**summary**: Integer literal ICONST. The value must fit int32; larger integers (e.g. 2147483648) are lexed as FCONST and never match.

**proposedSyntax**: token (ICONST)

**first**: ICONST

#### nonterminals [2]

**name**: Sconst

**line**: 17751

**role**: other

**summary**: String literal SCONST: '..', E'..', $$..$$, plus U&'..' [UESCAPE 'c'] after the filter converts USCONST.

**proposedSyntax**: token (SCONST; one composite token when the filter merged USCONST UESCAPE SCONST)

**first**: SCONST

#### nonterminals [3]

**name**: SignedIconst

**line**: 17753

**role**: other

**summary**: Optionally signed int32 literal. '+'/'-' is a separate token and '-' negates the value.

**proposedSyntax**: SignedIntegerLiteralSyntax (SignToken?, IntegerToken)

**first**: ICONST | '+' | '-'

#### nonterminals [4]

**name**: RoleId

**line**: 17759

**role**: name

**summary**: A RoleSpec that must name an ordinary role. PUBLIC, SESSION_USER, CURRENT_USER and CURRENT_ROLE raise 42939 at the name.

**proposedSyntax**: RoleSpecSyntax (same node as RoleSpec; RoleId is only a validation context)

**first**: IDENT | unreserved | col_name | type_func_name keyword | CURRENT_ROLE | CURRENT_USER | SESSION_USER

#### nonterminals [5]

**name**: RoleSpec

**line**: 17800

**role**: name

**summary**:

Role reference: a NonReservedWord ('public' becomes PUBLIC, 'none' is an immediate 42939 error) or CURRENT_ROLE/CURRENT_USER/SESSION_USER.

**proposedSyntax**: RoleSpecSyntax (one token; computed Kind: Name|Public|CurrentRole|CurrentUser|SessionUser)

**first**: IDENT | unreserved | col_name | type_func_name keyword | CURRENT_ROLE | CURRENT_USER | SESSION_USER

#### nonterminals [6]

**name**: role_list

**line**: 17842

**role**: list

**summary**: Non-empty, comma-separated list of RoleSpec (left-recursive).

**proposedSyntax**: SeparatedSyntaxList<RoleSpecSyntax>

**first**: same as RoleSpec

#### nonterminals [7]

**name**: PLpgSQL_Expr

**line**: 17858

**role**: expression

**summary**:

MODE_PLPGSQL_EXPR body: SELECT clauses with no SELECT keyword, WITH, INTO or set operations. Every part is optional. Includes a WITH TIES check.

**proposedSyntax**:

PlpgsqlExpressionSyntax (DistinctClause?, SeparatedSyntaxList<TargetElementSyntax>, FromClause?, WhereClause?, GroupByClause?, HavingClause?, WindowClause?, OrderByClause?, LimitClause?, LockingClause?)

**first**:

nullable; DISTINCT | ALL | '*' | FIRST(a_expr) | FROM | WHERE | GROUP_P | HAVING | WINDOW | ORDER | LIMIT | OFFSET | FETCH | FOR

#### nonterminals [8]

**name**: PLAssignStmt

**line**: 17895

**role**: statement

**summary**:

MODE_PLPGSQL_ASSIGN1/2/3 body: target [indirection] (:= | =) PLpgSQL_Expr. check_indirection runs after the whole expression.

**proposedSyntax**:

PlpgsqlAssignmentStatementSyntax (TargetToken, SyntaxList<IndirectionElementSyntax>, AssignmentToken, PlpgsqlExpressionSyntax Value)

**first**: PARAM | IDENT | unreserved | col_name keyword

#### nonterminals [9]

**name**: plassign_target

**line**: 17908

**role**: name

**summary**: Assignment target: a ColId or PARAM ($n, whose name string becomes "$n").

**proposedSyntax**: token (inline in PlpgsqlAssignmentStatementSyntax)

**first**: PARAM | IDENT | unreserved | col_name keyword

#### nonterminals [10]

**name**: plassign_equals

**line**: 17912

**role**: other

**summary**: Assignment operator: COLON_EQUALS (:=) or '='.

**proposedSyntax**: token (inline in PlpgsqlAssignmentStatementSyntax)

**first**: COLON_EQUALS | '='

#### nonterminals [11]

**name**: ColId

**line**: 17930

**role**: name

**summary**: Column, table or schema identifier: IDENT, an unreserved keyword or a col_name keyword.

**proposedSyntax**: token

**first**: IDENT | 335 unreserved | 63 col_name keywords

#### nonterminals [12]

**name**: type_function_name

**line**: 17937

**role**: name

**summary**:

Unqualified type or function name: IDENT, an unreserved keyword or a type_func_name keyword. col_name keywords are excluded.

**proposedSyntax**: token

**first**: IDENT | 335 unreserved | 23 type_func_name keywords

#### nonterminals [13]

**name**: NonReservedWord

**line**: 17944

**role**: name

**summary**:

Any non-reserved word (roles, utility option names, hash partition bounds): IDENT or an unreserved, col_name or type_func_name keyword.

**proposedSyntax**: token

**first**: IDENT | 421 non-reserved keywords

#### nonterminals [14]

**name**: ColLabel

**line**: 17953

**role**: name

**summary**: Label after AS, and attribute name after '.': IDENT or any of the 499 keywords.

**proposedSyntax**: token

**first**: IDENT | all 499 keywords (never *_LA or MODE_* tokens)

#### nonterminals [15]

**name**: BareColLabel

**line**: 17963

**role**: name

**summary**: Output-column alias without AS: IDENT or a bare_label_keyword (every keyword except the 41 AS_LABEL ones).

**proposedSyntax**: token

**first**: IDENT | 458 bare-label keywords

#### nonterminals [16]

**name**: unreserved_keyword

**line**: 17983

**role**: keyword-category

**summary**: 335 keywords usable as any kind of name (ABORT_P .. ZONE).

**proposedSyntax**: token (keyword SyntaxKind; SyntaxFacts category Unreserved)

**first**: 335 keyword tokens

#### nonterminals [17]

**name**: col_name_keyword

**line**: 18331

**role**: keyword-category

**summary**: 63 keywords usable as ColId but not as an unqualified function or generic type name (BETWEEN .. XMLTABLE).

**proposedSyntax**: token (category ColName)

**first**: 63 keyword tokens

#### nonterminals [18]

**name**: type_func_name_keyword

**line**: 18407

**role**: keyword-category

**summary**: 23 keywords usable as function or type names but not as ColId (AUTHORIZATION .. VERBOSE).

**proposedSyntax**: token (category TypeFuncName)

**first**: 23 keyword tokens

#### nonterminals [19]

**name**: reserved_keyword

**line**: 18439

**role**: keyword-category

**summary**: 78 fully reserved keywords; as names they are valid only as ColLabel (ALL .. WITH).

**proposedSyntax**: token (category Reserved)

**first**: 78 keyword tokens

#### nonterminals [20]

**name**: bare_label_keyword

**line**: 18529

**role**: keyword-category

**summary**: 458 keywords allowed as a bare column label. Orthogonal to the four categories; excludes the 41 AS_LABEL keywords.

**proposedSyntax**: token (flag IsBareLabel)

**first**: 458 keyword tokens


### decisionPoints (13)

#### decisionPoints [1]

**nonterminal**: ColId / type_function_name / NonReservedWord / ColLabel / BareColLabel

**line**: 17930

**problem**:

Keywords double as names, and whether one is accepted depends on its category. The filter-made NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA tokens and the MODE_* tokens belong to no category, so a word that is normally a legal name or label is rejected once the filter has renamed it.

**procedure**:

Test the FILTERED token kind against a static 499-entry table generated from kwlist.h (REL_19). ColId = IDENT|U|C; type_function_name = IDENT|U|T; NonReservedWord = IDENT|U|C|T; ColLabel = IDENT|U|C|T|R; BareColLabel = IDENT|bare (all except the 41 AS_LABEL words). Quoted identifiers, and UIDENT after conversion, are IDENT. If the test fails, the syntax error is at this token. Name text is the IDENT value (downcased unless quoted) or the lowercase kwlist spelling.

**lookahead**: 1 (the lexer filter has already peeked 1 more token)

##### examples (3)

- SELECT t.not BETWEEN 1 AND 2 FROM t -> syntax error at "not" (NOT_LA is not a ColLabel)
- SELECT nulls first -> syntax error at "nulls" (NULLS_LA)
- SELECT 1 AS with -> accepted (a reserved keyword is a ColLabel)

#### decisionPoints [2]

**nonterminal**: BareColLabel in target_el (a_expr BareColLabel, line 17557)

**line**: 17963

**problem**:

Eleven bare-label keywords can also continue an a_expr: AND, AT, BETWEEN, COLLATE, ILIKE, IN_P, IS, LIKE, OPERATOR, OR, SIMILAR. Bison shifts K into a merged state (no precedence involved) and decides on the token after K.

**procedure**:

Apply this only in the outermost operator loop of a target_el's a_expr. An inner loop that binds K more tightly consumes K as an operator with no label test (e.g. COLLATE or AT after '+', IS inside the operand of NOT). (1) If the operand just finished was the right-hand side of a nonassociative infix at K's level (LIKE after 'x LIKE y', IS after 'x IS DISTINCT FROM y'), report a syntax error at K. (2) Otherwise peek N. If N is in L = {EOF, ';', ',', ')', CREATE, EXCEPT, FETCH, FOR, FROM, GRANT, GROUP_P, HAVING, INTERSECT, INTO, LIMIT, OFFSET, ON, ORDER, RETURNING, UNION, WHERE, WINDOW, WITH, FORMAT_LA}, K is the label. Otherwise K is the operator; any error then lands on N in both readings. IDENT and every other bare keyword after a complete target a_expr is a label, including NOT and ESCAPE, with two exceptions: ESCAPE right after a LIKE/ILIKE/SIMILAR TO pattern is shifted by precedence, and IS JSON consumes VALUE/OBJECT/SCALAR/ARRAY and WITH|WITHOUT UNIQUE KEYS. Non-bare keywords are never labels.

**lookahead**: 2

##### examples (3)

- SELECT 1 AND -> accepted, column named "and"
- SELECT 1 + 2 COLLATE FROM t -> syntax error at "FROM"
- SELECT 'a' LIKE 'b' like -> syntax error at "like" (%nonassoc beats the label)

#### decisionPoints [3]

**nonterminal**:

RoleId vs RoleSpec after ALTER GROUP/ROLE/USER (AlterRoleStmt 1391, AlterRoleSetStmt 1417, AlterGroupStmt 1543 vs RenameStmt 9601/10004/10014)

**line**: 17759

**problem**:

ALTER {GROUP|ROLE|USER} RoleSpec ... shares a prefix with RenameStmt ALTER ... RoleId RENAME TO RoleId. Bison reduces RoleId, running its reserved-name checks, on 1-token lookahead. After ALTER GROUP RoleSpec, the RoleId reduction is the DEFAULT action.

**procedure**:

Parse RoleSpec and apply the 'none' check at once. ALTER GROUP: if the next token is ADD_P or DROP, this is AlterGroupStmt. For any other token, even EOF or garbage, run the RoleId checks (error at the RoleSpec), then require RENAME TO RoleId. ALTER ROLE/USER: RENAME -> RoleId checks, then RENAME TO RoleId; IN_P, SET or RESET -> AlterRoleSetStmt; anything else (WITH, WITH_LA, option words, EOF) -> AlterRoleStmt with no RoleId check. CREATE ROLE/USER/GROUP RoleId: check immediately, before lexing the next token (consistent LALR states).

**lookahead**: 1 after RoleSpec

##### examples (3)

- ALTER GROUP public -> role name "public" is reserved (42939), not 'syntax error at end of input'
- ALTER GROUP current_user ADD USER bob -> accepted
- ALTER ROLE public -> accepted (AlterRoleStmt with an empty option list)

#### decisionPoints [4]

**nonterminal**:

RoleSpec / ColId vs keyword-led sibling branches (DropRoleStmt 1466, CreateUserMappingStmt 5895, DropUserMappingStmt 5931, AlterUserMappingStmt 5958, CreateSchemaStmt 1567, set_rest 1680, fetch_args 7581)

**line**: 17800

**problem**:

An unreserved keyword that starts one branch of the parent can also be the role, schema, variable or cursor name of a sibling branch. Bison shifts it and decides on the next token.

**procedure**:

Peek the token after the keyword. DROP ROLE|USER|GROUP IF: IF EXISTS only if the next token is EXISTS, otherwise a role named "if". MAPPING is a user mapping when followed by FOR or IF_P (CREATE USER, DROP USER) or by FOR (ALTER USER); otherwise it is the RoleSpec. CREATE SCHEMA IF: IF NOT EXISTS only if the next token is NOT, otherwise a schema named "if". SET SESSION: keyword form if the next token is AUTHORIZATION or CHARACTERISTICS, otherwise a variable name. FETCH/MOVE ABSOLUTE|RELATIVE: a direction if the next token is ICONST, '+' or '-', otherwise the cursor name. FORWARD|BACKWARD: the cursor name only if the next token is EOF or ';'.

**lookahead**: 2

##### examples (3)

- DROP ROLE if, bob -> roles "if" and "bob"
- CREATE USER mapping IN ROLE r -> CREATE ROLE-style statement for role "mapping"
- FETCH absolute -> cursor named "absolute"

#### decisionPoints [5]

**nonterminal**: SignedIconst (NumericOnly 5155, fetch_args 7581, set_statistics_value 3206, CONNECTION LIMIT 1280)

**line**: 17753

**problem**:

The '+'/'-' prefix is shared with NumericOnly's '+' FCONST | '-' FCONST. Integers beyond int32 are lexed as FCONST, so SignedIconst can never spell -2147483648.

**procedure**:

Consume an optional '+'/'-'. Then ICONST -> SignedIconst. FCONST -> the float alternative, but only where the parent is NumericOnly; elsewhere it is a syntax error at the FCONST. Any other token -> syntax error at that token. Parents use {ICONST, '+', '-'} as the FIRST set, e.g. fetch_args count vs cursor name.

**lookahead**: 2 (sign, number)

##### examples (3)

- ALTER TABLE t ALTER COLUMN a SET STATISTICS -1 -> accepted
- FETCH -2147483648 FROM c -> syntax error at "2147483648"
- ALTER SEQUENCE s INCREMENT BY -2147483648 -> accepted via NumericOnly '-' FCONST

#### decisionPoints [6]

**nonterminal**: PLpgSQL_Expr

**line**: 17858

**problem**:

Ten consecutive optional parts, any or all of which may be empty (empty input is valid). Bison reduces the empty parts by default reductions.

**procedure**:

The order is fixed, and each part is chosen by its first token: DISTINCT/ALL -> opt_distinct_clause; '*' or FIRST(a_expr) -> target_list; FROM; WHERE; GROUP_P; HAVING; WINDOW; ORDER; LIMIT/OFFSET/FETCH -> select_limit; FOR -> locking clause. All starters are reserved and disjoint from FIRST(a_expr). After the locking clause, run the WITH TIES check, then require EOF (syntax error at any leftover token). WITH, INTO, set operations and VALUES/TABLE are not allowed, and the locking clause may only come after LIMIT/OFFSET/FETCH.

**lookahead**: 1

##### examples (3)

- (MODE_PLPGSQL_EXPR) empty input -> accepted
- (EXPR) x FROM t FOR UPDATE LIMIT 1 -> syntax error at "LIMIT"
- (EXPR) x UNION SELECT 1 -> syntax error at "UNION"

#### decisionPoints [7]

**nonterminal**: PLAssignStmt / plassign_target / plassign_equals

**line**: 17895

**problem**:

The indirection loop ends at ':=' or '='. check_indirection's error must be raised only after the whole PLpgSQL_Expr, even though the indirection is parsed first.

**procedure**:

The target must be PARAM or a ColId-class token; anything else is a syntax error there. While the token is '.' or '[', parse an indirection_el ('.' ColLabel | '.' '*' | '[' a_expr ']' | slice). Require COLON_EQUALS or '='. Parse PLpgSQL_Expr, including its WITH TIES check. Then, if some '.*' element is not the last one, raise 'improper use of "*"' at the current token (normally end of input). Finally require EOF.

**lookahead**: 1

##### examples (3)

- (ASSIGN1) a[1:2] := b -> accepted
- (ASSIGN2) r.*.f := 1 -> improper use of "*" at end of input
- (ASSIGN2) r.*.f := 1 + -> syntax error at end of input (the expression error wins)

#### decisionPoints [8]

**nonterminal**: col_name_keyword BETWEEN after RANGE|ROWS|GROUPS (frame_extent 16791)

**line**: 18332

**problem**:

BETWEEN is either the frame keyword (BETWEEN bound AND bound) or the column "between" that starts a single frame_bound. Bison decides on the next token, using %nonassoc BETWEEN precedence.

**procedure**:

On BETWEEN, peek N. If N is BETWEEN, LIKE, ILIKE, SIMILAR or NOT_LA: syntax error at N. If N is IS, ISNULL, NOTNULL, or any token that cannot start a frame_bound: BETWEEN is a columnref; parse an a_expr starting with it, then PRECEDING|FOLLOWING (a single bound). Otherwise it is the keyword, and frame_bound AND frame_bound follows. That covers UNBOUNDED, CURRENT_P and every a_expr start, including Op, OPERATOR, AT, '+', '-', PRECEDING, FOLLOWING, IDENT and constants.

**lookahead**: 2

##### examples (3)

- ... OVER (ROWS BETWEEN between PRECEDING AND CURRENT ROW) -> syntax error at the second "between"
- ... OVER (ROWS between IS NULL PRECEDING) -> accepted (column between)
- ... OVER (ROWS between - 1 PRECEDING) -> keyword path, syntax error at ")"

#### decisionPoints [9]

**nonterminal**: unreserved_keyword CUBE/ROLLUP at group_by_item start (13745)

**line**: 18037

**problem**: CUBE/ROLLUP can start cube_clause/rollup_clause, or be a column or function name inside an a_expr.

**procedure**:

At the start of a group_by_item, CUBE or ROLLUP followed by '(' is cube_clause/rollup_clause: '(' expr_list ')', and expr_list may not be empty. Otherwise parse an a_expr in which the word is a name. Anywhere else they are ordinary names.

**lookahead**: 2

##### examples (3)

- SELECT 1 GROUP BY cube() -> syntax error at ")"
- SELECT cube FROM (VALUES (1)) AS t(cube) GROUP BY cube -> accepted
- GROUP BY rollup + 1 -> a_expr

#### decisionPoints [10]

**nonterminal**: unreserved_keyword OPERATOR at operand start (qual_Op 16956) and in def_arg (6642, qual_all_Op 16962)

**line**: 18171

**problem**: OPERATOR can begin the OPERATOR(op) syntax or be a name (function, column or type 'operator').

**procedure**:

Where a prefix qual_Op (start of an a_expr/b_expr operand) or a qual_all_Op (def_arg/operator_def_arg) is possible, OPERATOR followed by '(' is OPERATOR '(' any_operator ')'. Otherwise OPERATOR is a name. Where neither is possible (FROM item, CREATE TABLE operator ...), OPERATOR '(' is an ordinary function call or name.

**lookahead**: 2

##### examples (3)

- SELECT operator(1) -> syntax error at "1"
- SELECT OPERATOR(pg_catalog.-) 1 -> accepted
- SELECT * FROM operator(1) -> accepted (function call)

#### decisionPoints [11]

**nonterminal**: unreserved_keyword UNBOUNDED at frame_bound start (16854)

**line**: 18288

**problem**: UNBOUNDED PRECEDING|FOLLOWING is the keyword bound, but "unbounded" can also be a column used as an offset expression.

**procedure**:

At a frame_bound start, UNBOUNDED followed by PRECEDING or FOLLOWING is the keyword bound. Otherwise UNBOUNDED is a name that starts an a_expr offset.

**lookahead**: 2

##### examples (3)

- OVER (ROWS unbounded FOLLOWING) -> frame start cannot be UNBOUNDED FOLLOWING (42P20)
- OVER (ROWS "unbounded" FOLLOWING) -> frame starting from following row cannot end with current row
- OVER (ROWS unbounded + 1 PRECEDING) -> offset expression

#### decisionPoints [12]

**nonterminal**: unreserved_keyword NESTED at json_table_column_definition start (14613)

**line**: 18151

**problem**: NESTED [PATH] 'path' COLUMNS (...) competes with a column named nested.

**procedure**:

At the start of a JSON_TABLE column: NESTED + PATH is a nested column with an explicit PATH, and an SCONST must follow; NESTED + SCONST is a nested column without PATH; NESTED + anything else is a ColId column definition.

**lookahead**: 2

##### examples (3)

- COLUMNS (nested path PATH '$.a') -> syntax error at "PATH"
- COLUMNS (nested int PATH '$.a') -> ordinary column "nested"
- COLUMNS (nested '$.a' COLUMNS (b int)) -> nested path

#### decisionPoints [13]

**nonterminal**: type_function_name vs ColId indirection (func_name 17639, c_expr 15791, GenericType 14820)

**line**: 17937

**problem**:

IDENT and unreserved words can start either an unqualified type_function_name or a qualified ColId indirection. col_name and type_func_name keywords are each allowed in only one of the two.

**procedure**:

IDENT/unreserved: if the next token is '.' or '[', parse ColId indirection; otherwise type_function_name. In c_expr, after the name: '(' -> call, SCONST -> typed literal, anything else -> columnref. col_name keyword: only ColId [indirection]; unqualified and followed by '(' is an error at '(' unless the keyword has its own production. type_func_name keyword: only type_function_name. In func_name a following '.' is an error at '.', but GenericType still allows attrs ('.' ColLabel).

**lookahead**: 2

##### examples (3)

- SELECT left.x(1) -> syntax error at "."
- CREATE FUNCTION between() RETURNS int LANGUAGE sql AS 'select 1' -> syntax error at "("
- SELECT 1::left.x -> accepted by raw_parser


### precedenceUses (6)

#### precedenceUses [1]

**line**: 18332

**rule**: col_name_keyword: BETWEEN (LALR state after RANGE|ROWS|GROUPS BETWEEN in frame_extent 16791)

**prec**: Rule precedence is BETWEEN (%nonassoc BETWEEN IN_P LIKE ILIKE SIMILAR NOT_LA). 15 S/R conflicts.

**effect**:

Next token Op, AT, OPERATOR, PRECEDING, FOLLOWING, '+' or '-': shift, so BETWEEN is the frame keyword. IS, ISNULL or NOTNULL: reduce, so BETWEEN is the column "between" in a single bound. BETWEEN, LIKE, ILIKE, SIMILAR or NOT_LA: explicit syntax error at that token. Other tokens shift if they start a frame_bound; otherwise the default reduce (column) applies.

#### precedenceUses [2]

**line**: 18037

**rule**: unreserved_keyword: CUBE (group_by_item start; cube_clause 13773)

**prec**: CUBE (%nonassoc, IDENT level) < '(' (%left)

**effect**:

Shift: at a GROUP BY item start, CUBE '(' always begins cube_clause, so a function named cube cannot be called there unqualified and cube() is an error at ')'. CUBE not followed by '(' reduces to a name.

#### precedenceUses [3]

**line**: 18229

**rule**: unreserved_keyword: ROLLUP (group_by_item start; rollup_clause 13766)

**prec**: ROLLUP (%nonassoc, IDENT level) < '('

**effect**: Shift: at a GROUP BY item start, ROLLUP '(' is always rollup_clause; otherwise ROLLUP is a name.

#### precedenceUses [4]

**line**: 18171

**rule**:

unreserved_keyword: OPERATOR (2 states: a_expr/b_expr operand start with qual_Op 16956; def_arg/operator_def_arg with qual_all_Op 16962)

**prec**: OPERATOR (%left Op OPERATOR) < '('

**effect**:

Shift: OPERATOR '(' is always the OPERATOR(any_operator) syntax at an operand start, so operator(1) is an error at '1'. In definition arguments it is qual_all_Op, never a type named operator with typmods.

#### precedenceUses [5]

**line**: 18288

**rule**: unreserved_keyword: UNBOUNDED (frame_bound start 16854)

**prec**: UNBOUNDED (%nonassoc UNBOUNDED NESTED, below IDENT) < PRECEDING, FOLLOWING (IDENT level)

**effect**:

Shift: UNBOUNDED PRECEDING|FOLLOWING is always the keyword bound. A column named unbounded can be an offset only when quoted or followed by an operator.

#### precedenceUses [6]

**line**: 18151

**rule**: unreserved_keyword: NESTED (json_table_column_definition start 14613)

**prec**: NESTED (%nonassoc UNBOUNDED NESTED) < PATH (IDENT level)

**effect**:

Shift: NESTED PATH always starts a nested-path column (an SCONST must follow), so a column named nested of type path is impossible without quoting.


### actionChecks (7)

#### actionChecks [1]

**line**: 17769

**nonterminal**: RoleId

**message**: role name "public" is reserved

**sqlstate**: 42939

**position**: parser_errposition(@1): start of the RoleSpec token

**condition**:

RoleSpec is ROLESPEC_PUBLIC: the NonReservedWord value equals "public" (public, PUBLIC, "public", U&"public"). Contexts: CREATE ROLE/USER/GROUP, and ALTER ROLE|USER|GROUP ... RENAME TO (both RoleIds).

#### actionChecks [2]

**line**: 17776

**nonterminal**: RoleId

**message**: SESSION_USER cannot be used as a role name here

**sqlstate**: 42939

**position**: parser_errposition(@1): the SESSION_USER token

**condition**: RoleSpec is the SESSION_USER keyword.

#### actionChecks [3]

**line**: 17783

**nonterminal**: RoleId

**message**: CURRENT_USER cannot be used as a role name here

**sqlstate**: 42939

**position**: parser_errposition(@1): the CURRENT_USER token

**condition**: RoleSpec is the CURRENT_USER keyword.

#### actionChecks [4]

**line**: 17790

**nonterminal**: RoleId

**message**: CURRENT_ROLE cannot be used as a role name here

**sqlstate**: 42939

**position**: parser_errposition(@1): the CURRENT_ROLE token

**condition**: RoleSpec is the CURRENT_ROLE keyword.

#### actionChecks [5]

**line**: 17815

**nonterminal**: RoleSpec

**message**: role name "none" is reserved

**sqlstate**: 42939

**position**: parser_errposition(@1): the name token

**condition**:

The NonReservedWord value equals "none": the keyword NONE in any case, or a quoted/Unicode identifier exactly none. It fires in every RoleSpec context (role_list, grantee, OWNER TO, auth_ident, GRANTED BY, CREATE SCHEMA AUTHORIZATION, ALTER ROLE ...) when the name is reduced, before the next token is examined.

#### actionChecks [6]

**line**: 17880

**nonterminal**: PLpgSQL_Expr

**message**: WITH TIES cannot be specified without ORDER BY clause

**sqlstate**: 42601

**position**:

parser_errposition($9->optionLoc): the WITH token of FETCH FIRST|NEXT [n] ROW|ROWS WITH TIES (@5 of limit_clause, or @4 when the count is omitted)

**condition**:

opt_sort_clause is empty and opt_select_limit has limitOption WITH_TIES. It is checked when PLpgSQL_Expr is reduced: after the optional locking clause, before EOF is verified. There is no SKIP LOCKED / WITH TIES check here, unlike insertSelectOptions.

#### actionChecks [7]

**line**: 17900

**nonterminal**: PLAssignStmt

**message**:

improper use of "*" (raised by parser_yyerror, so the full text is 'improper use of "*" at or near "<token>"' or 'improper use of "*" at end of input')

**sqlstate**: 42601

**position**:

The current lookahead: the first token after the complete statement (Bison reads no new token). Normally EOF, giving a cursor at input length + 1.

**condition**:

check_indirection (helper at line 19239) finds an A_Star ('.*') indirection element that is not the last element of opt_indirection. It is evaluated only after PLpgSQL_Expr has been fully parsed and reduced, including the WITH TIES check.


### notices (0)


### crossRefs (11)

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

### tests (30)

#### tests [1]

**sql**: CREATE ROLE none

**expect**: reject

**reason**: RoleSpec action: role name "none" is reserved, 42939, position 13.

#### tests [2]

**sql**: CREATE ROLE none 'oops

**expect**: reject

**reason**:

Same 42939 error at 13. The consistent LALR states reduce RoleSpec without lexing the unterminated string, so the lexer must be lazy.

#### tests [3]

**sql**: DROP ROLE IF EXISTS "NONE", "Public"

**expect**: accept

**reason**: The public/none checks are case-sensitive string compares; quoted "NONE" and "Public" are ordinary names.

#### tests [4]

**sql**: CREATE ROLE public

**expect**: reject

**reason**: RoleId: role name "public" is reserved, 42939, position 13.

#### tests [5]

**sql**: CREATE USER current_user

**expect**: reject

**reason**: RoleId: CURRENT_USER cannot be used as a role name here, 42939, position 13.

#### tests [6]

**sql**: ALTER GROUP public

**expect**: reject

**reason**:

After ALTER GROUP RoleSpec, the RoleId reduction is the default action, so the result is role name "public" is reserved (42939, position 13), not a syntax error at end of input.

#### tests [7]

**sql**: ALTER ROLE public

**expect**: accept

**reason**: AlterRoleStmt with RoleSpec PUBLIC and an empty option list; RoleId is not involved (parse-level acceptance).

#### tests [8]

**sql**: ALTER ROLE current_role RENAME TO bob

**expect**: reject

**reason**: RENAME triggers the RoleId reduction: CURRENT_ROLE cannot be used as a role name here, 42939, position 12.

#### tests [9]

**sql**: GRANT SELECT ON TABLE no_such_table TO none

**expect**: reject

**reason**: grantee RoleSpec: role name "none" is reserved, 42939, position 40.

#### tests [10]

**sql**: SELECT 1 AND, 2 IS, 3 COLLATE, 4 OPERATOR, 5 AT, 6 SIMILAR, 7 BETWEEN, 8 IN, 9 LIKE, 10 ILIKE, 11 OR

**expect**: accept

**reason**: Each operator-capable bare keyword followed by ',' or EOF (set L) reduces to BareColLabel.

#### tests [11]

**sql**: SELECT 'a' = 'b' escape, 1 not, 2 select

**expect**: accept

**reason**: ESCAPE, NOT (not NOT_LA, since ',' follows) and the reserved SELECT are bare labels after a complete expression.

#### tests [12]

**sql**: SELECT 1 + 2 COLLATE FROM t

**expect**: reject

**reason**:

COLLATE binds tighter than '+', so it is shifted in the inner state with no label option: syntax error at or near "FROM", position 22.

#### tests [13]

**sql**: SELECT 'a' LIKE 'b' escape

**expect**: reject

**reason**: ESCAPE > LIKE, so it is shifted as LIKE...ESCAPE: syntax error at end of input, position 27.

#### tests [14]

**sql**: SELECT 'a' LIKE 'b' like

**expect**: reject

**reason**:

%nonassoc gives an explicit error after 'x LIKE y': syntax error at or near "like", position 21, even though LIKE is a bare label.

#### tests [15]

**sql**: SELECT t.not BETWEEN 1 AND 2 FROM t

**expect**: reject

**reason**: The filter turns NOT into NOT_LA, which is not a ColLabel: syntax error at or near "not", position 10.

#### tests [16]

**sql**: SELECT nulls first

**expect**: reject

**reason**: NULLS followed by FIRST becomes NULLS_LA, which cannot start a target: syntax error at or near "nulls", position 8.

#### tests [17]

**sql**: SELECT U&'x' uescape

**expect**: reject

**reason**:

The filter consumes UESCAPE after USCONST and needs an SCONST: 'UESCAPE must be followed by a simple string literal at end of input', 42601, position 21.

#### tests [18]

**sql**: SELECT 1 without

**expect**: reject

**reason**: WITHOUT is AS_LABEL (not bare): syntax error at or near "without", position 10.

#### tests [19]

**sql**: SELECT 1 AS without, 2 AS with, 3 AS year

**expect**: accept

**reason**: ColLabel accepts every keyword. WITH and WITHOUT stay plain because ',' or EOF follows.

#### tests [20]

**sql**: SELECT left FROM t

**expect**: reject

**reason**:

LEFT is type_func_name, so it can only be a func_name needing '(' or Sconst: syntax error at or near "FROM", position 13.

#### tests [21]

**sql**: SELECT between, left(between, 1) FROM (VALUES ('ab')) AS t(between)

**expect**: accept

**reason**: col_name BETWEEN is a valid ColId (column and alias); type_func_name LEFT is a valid function name.

#### tests [22]

**sql**: SELECT 1::between

**expect**: reject

**reason**: A col_name keyword is not a type_function_name or a ConstTypename: syntax error at or near "between", position 11.

#### tests [23]

**sql**: CREATE FUNCTION between() RETURNS int LANGUAGE sql AS 'select 1'

**expect**: reject

**reason**: func_name with a col_name keyword requires ColId indirection: syntax error at or near "(", position 24.

#### tests [24]

**sql**: SELECT 1 GROUP BY cube()

**expect**: reject

**reason**:

CUBE '(' is shifted into cube_clause (CUBE < '('), and expr_list may not be empty: syntax error at or near ")", position 24.

#### tests [25]

**sql**: SELECT operator(1)

**expect**: reject

**reason**: OPERATOR '(' is shifted as qual_Op (OPERATOR < '('): syntax error at or near "1", position 17.

#### tests [26]

**sql**: SELECT sum(1) OVER (ROWS BETWEEN between PRECEDING AND CURRENT ROW)

**expect**: reject

**reason**:

The %nonassoc BETWEEN conflict in frame_extent gives an explicit error: syntax error at or near "between" (the second one), position 34.

#### tests [27]

**sql**: SELECT sum(1) OVER (ROWS between IS NULL PRECEDING)

**expect**: accept

**reason**:

IS < BETWEEN, so BETWEEN reduces to the column "between" and the frame is the single bound (between IS NULL) PRECEDING. raw_parser accepts; parse analysis fails later.

#### tests [28]

**sql**: SELECT sum(1) OVER (ROWS unbounded FOLLOWING)

**expect**: reject

**reason**:

UNBOUNDED FOLLOWING is shifted as the keyword bound, so frame_extent fails with 'frame start cannot be UNBOUNDED FOLLOWING', 42P20, position 26.

#### tests [29]

**sql**: SELECT * FROM JSON_TABLE(jsonb '{}', '$' COLUMNS (nested path PATH '$.a'))

**expect**: reject

**reason**:

NESTED < PATH, so the first 'path' is shifted as path_opt and an SCONST is required: syntax error at or near "PATH", position 63.

#### tests [30]

**sql**: FETCH -2147483648 FROM c

**expect**: reject

**reason**: 2147483648 is lexed as FCONST, so SignedIconst's '-' Iconst fails: syntax error at or near "2147483648", position 8.


### notes (14)

- How the facts were checked: Bison 3.8.2 (WSL Ubuntu-26.04) was run on REL_19 gram.y with --report=itemsets,lookaheads,solved, output to stdout only; no PostgreSQL build was done and no files were written. Rules 2485-3476 (this chunk) take part in exactly 22 precedence-resolved conflicts: CUBE 1, ROLLUP 1, OPERATOR 2, UNBOUNDED 2, NESTED 1, BETWEEN 15. The chunk contains no %prec.
- Keyword table: gram.y lists match kwlist.h REL_19 exactly. 499 keywords = 335 unreserved + 63 col_name + 23 type_func_name + 78 reserved, each in exactly one list. 458 are BARE_LABEL. The 41 AS_LABEL keywords are: ARRAY AS CHAR CHARACTER CREATE DAY EXCEPT FETCH FILTER FOR FROM GRANT GROUP HAVING HOUR IGNORE INTERSECT INTO ISNULL LIMIT MINUTE MONTH NOTNULL OFFSET ON ORDER OVER OVERLAPS PRECISION RESPECT RETURNING SECOND TO UNION VARYING WHERE WINDOW WITH WITHIN WITHOUT YEAR. Generate the C# table from kwlist.h.
- Name text: an IDENT value is downcased and truncated unless quoted. A keyword used as a name yields its lowercase kwlist spelling, so AS SELECT gives 'select'. Quoted identifiers are always IDENT and pass every category test, but RoleSpec still compares the text with "public"/"none". In the CST, keep the keyword's own token kind and expose the normalized name.
- The filter tokens NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA are in no category: never ColId, ColLabel or BareColLabel. So 'SELECT format json', 'SELECT nulls first' and 'SELECT t.not IN (1) FROM t' fail at the first word, while 'SELECT 1 AS nulls' works. Classify only after the filter has run.
- Bare labels: only AND AT BETWEEN COLLATE ILIKE IN IS LIKE OPERATOR OR SIMILAR overlap with expression continuation (conflict-free LALR(1), no precedence). The label lookahead set L is the same in every target_list context (SELECT, RETURNING, PLpgSQL_Expr) because of LALR merging. The AS_LABEL words exist so that DOUBLE PRECISION, CHARACTER VARYING, INTERVAL .. DAY TO SECOND, TIME WITH/WITHOUT TIME ZONE, ::int ARRAY, FILTER, WITHIN GROUP, OVER, IGNORE/RESPECT NULLS, ISNULL/NOTNULL, OVERLAPS and clause starters are never taken as labels.
- Error ordering: Bison uses default reductions. Action errors (RoleSpec 'none', RoleId reserved names, PLpgSQL_Expr WITH TIES, PLAssignStmt check_indirection) therefore fire before any syntax error in the following token. In consistent states the next token is not even lexed, e.g. 'CREATE ROLE none <lexer error>'. Lex lazily and run these checks before peeking, except where Bison's state needs the lookahead first (the ALTER GROUP|ROLE|USER RoleSpec states).
- RoleSpec details: 'none' is rejected in every RoleSpec context; PUBLIC, CURRENT_* and SESSION_USER are rejected only where RoleId is required. USER and SYSTEM_USER are not RoleSpecs (syntax error). SET ROLE none and SET SESSION AUTHORIZATION use NonReservedWord_or_Sconst and are not checked. NONE is a col_name keyword, so unquoted none reaches RoleSpec through NonReservedWord.
- Other chunks also resolve keyword-vs-name conflicts with keyword token precedence: opt_existing_window_name (empty %prec Op, so PARTITION, RANGE, ROWS and GROUPS are never window names); relation_expr_opt_alias (%prec UMINUS, so SET is never an alias); json_predicate_type_constraint (IS JSON VALUE|OBJECT|SCALAR shift); json_key_uniqueness_constraint_opt (WITH/WITHOUT UNIQUE [KEYS] shift). Beyond these, about 160 LALR states mix a keyword-category reduction with keyword-led items, and each parent needs the 2-token rule described in the decision points.
- PL/pgSQL modes: raw_parser injects MODE_PLPGSQL_EXPR or MODE_PLPGSQL_ASSIGN1/2/3 (location 0) as the first token, so provide separate RD entry points; nnames is 1/2/3 by mode. PLpgSQL_Expr has no SELECT keyword and no WITH, INTO, VALUES, TABLE or set operations. FOR locking may only follow LIMIT/OFFSET/FETCH. Empty input is valid, and the RawStmt location is then -1. Unlike SELECT, the SKIP LOCKED + WITH TIES combination is not rejected here.
- PLAssignStmt check_indirection runs after every syntax check of the expression and after the WITH TIES check. Its message points at the token after the statement, usually 'at end of input'. 'a.*' alone (star last) is accepted.
- Iconst/SignedIconst: ICONST covers decimal, hex (0x), octal (0o), binary (0b) and underscore-separated integers that fit int32; everything else is FCONST. SignedIconst therefore cannot spell -2147483648, while NumericOnly can ('-' FCONST).
- CST fidelity: the filter merges U&'..' UESCAPE '!' (three lexemes) into one SCONST, and UIDENT UESCAPE '!' into one IDENT. Represent each as one composite token or node so that every lexeme belongs to exactly one node. UESCAPE is an unreserved, bare-label keyword: 'SELECT 'x' uescape' labels the column, but after U&'..' it must be followed by a simple string literal (lexer-level 42601 error).
- Category restrictions to port exactly. col_name keywords (INT, BETWEEN, EXISTS, VALUES, ROW, TIME, NONE, ...) are valid ColIds but not unqualified function or generic type names. type_func_name keywords (LEFT, JOIN, IS, LIKE, ILIKE, SIMILAR, VERBOSE, ...) are function and type names but not ColIds: 'CREATE TABLE left', 'AS t(left)' and 'SELECT left FROM t' all fail. Reserved keywords appear as names only via ColLabel (after AS, or after '.'), e.g. t.select.
- Testing: the PL/pgSQL entry points cannot be reached from plain statements. Exercise them through plpgsql functions/DO blocks or a test hook that calls raw_parser(str, RAW_PARSE_PLPGSQL_*). Some accept tests (ALTER ROLE public; the ROWS between IS NULL frame) pass raw_parser but fail later in parse analysis or execution.
