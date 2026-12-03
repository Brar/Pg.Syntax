# Grammar spec, chunk 01: `parse_toplevel` … `VariableShowStmt`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 1](../planning/workflows/gram19-rd-spec/agents/01-spec-1-parse-toplevel.md) and its adversarial review [verify 1](../planning/workflows/gram19-rd-spec/agents/16-verify-1-parse-toplevel.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-01-nn`, `PREC-01-nn`, `CHK-01-nn`, `T-01-nnn`, `N-01-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **50 nonterminals** (gram.y lines 923–2036), 28 decision procedures, 5 precedence entries, 12 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `parse_toplevel`

gram.y 923 · role: other

- **Summary:** Start symbol: stmtmulti, or after a synthetic MODE_\* token (raw_parser mode) a Typename, PLpgSQL_Expr, or PLAssignStmt with nnames 1/2/3.
- **Node mapping:** SqlScriptSyntax (default mode); TypeNameRootSyntax / PlpgsqlExpressionRootSyntax / PlpgsqlAssignmentRootSyntax(NNames) entry points; MODE_\* tokens are synthetic and not stored
- **FIRST:** FIRST(stmtmulti) incl. ';' and EOF (nullable); MODE_TYPE_NAME, MODE_PLPGSQL_EXPR, MODE_PLPGSQL_ASSIGN1..3 (injected by raw_parser, never lexed)

### `stmtmulti`

gram.y 970 · role: list

- **Summary:** Left-recursive ';'-separated toplevel_stmt list; empty statements dropped; others wrapped in RawStmt(location of first token, length set at next ';').
- **Node mapping:** SeparatedSyntaxList\<StatementSyntax> (separator ';', EmptyStatementSyntax in empty slots), inline in SqlScriptSyntax
- **FIRST:** FIRST(stmt) + BEGIN_P END_P; nullable (';' / EOF follow)

### `toplevel_stmt`

gram.y 995 · role: statement

- **Summary:** stmt or TransactionStmtLegacy (BEGIN/END forms), which exist only at top level, not inside BEGIN ATOMIC bodies.
- **Node mapping:** inline (StatementSyntax)
- **FIRST:** FIRST(stmt) + BEGIN_P END_P; nullable

### `stmt`

gram.y 1000 · role: statement

- **Summary:** Choice among 125 statement nonterminals or EMPTY; also reused by routine_body_stmt inside BEGIN ATOMIC ... END.
- **Node mapping:** StatementSyntax (closed base) + EmptyStatementSyntax (zero tokens)
- **FIRST:** ABORT_P ALTER ANALYSE ANALYZE CALL CHECKPOINT CLOSE CLUSTER COMMENT COMMIT COPY CREATE DEALLOCATE DECLARE DELETE_P DISCARD DO DROP EXECUTE EXPLAIN FETCH GRANT IMPORT_P INSERT LISTEN LOAD LOCK_P MERGE MOVE NOTIFY PREPARE REASSIGN REFRESH REINDEX RELEASE REPACK RESET REVOKE ROLLBACK SAVEPOINT SECURITY SELECT SET SHOW START TABLE TRUNCATE UNLISTEN UPDATE VACUUM VALUES WAIT WITH WITH_LA '('; nullable

### `opt_single_name`

gram.y 1133 · role: name

- **Summary:** Optional ColId; used by CREATE SCHEMA, CREATE INDEX and REINDEX SYSTEM/DATABASE.
- **Node mapping:** token (optional ColId token)
- **FIRST:** ColId (IDENT|unreserved|col_name); nullable

### `opt_qualified_name`

gram.y 1138 · role: name

- **Summary:** Optional any_name (ColId ('.' ColLabel)\*): CREATE STATISTICS name, opclass in index_elem_options and part_elem.
- **Node mapping:** inline in parent: AnyNameSyntax?
- **FIRST:** ColId; nullable

### `opt_concurrently`

gram.y 1143 · role: option

- **Summary:** Optional CONCURRENTLY; a type_func_name keyword, so never confused with a following ColId name.
- **Node mapping:** token (optional)
- **FIRST:** CONCURRENTLY; nullable

### `opt_usingindex`

gram.y 1148 · role: option

- **Summary:** Optional USING INDEX pair (REPACK).
- **Node mapping:** inline in parent: UsingIndexClauseSyntax? (UsingKeyword, IndexKeyword)
- **FIRST:** USING; nullable

### `opt_drop_behavior`

gram.y 1153 · role: option

- **Summary:** Optional CASCADE or RESTRICT; empty means RESTRICT.
- **Node mapping:** token (optional CASCADE|RESTRICT)
- **FIRST:** CASCADE RESTRICT; nullable

### `opt_utility_option_list`

gram.y 1159 · role: clause

- **Summary:** Optional '(' utility_option_list ')' for CHECKPOINT, REINDEX, REPACK, CLUSTER, ANALYZE.
- **Node mapping:** UtilityOptionListSyntax? (OpenParen, SeparatedSyntaxList\<UtilityOptionSyntax>, CloseParen)
- **FIRST:** '('; nullable

### `utility_option_list`

gram.y 1164 · role: list

- **Summary:** Non-empty comma-separated utility_option_elem list; also used directly by VACUUM, EXPLAIN, CLUSTER and WAIT ... WITH.
- **Node mapping:** SeparatedSyntaxList\<UtilityOptionSyntax>
- **FIRST:** IDENT unreserved col_name type_func_name ANALYZE ANALYSE FORMAT_LA

### `utility_option_elem`

gram.y 1175 · role: option

- **Summary:** utility_option_name followed by optional utility_option_arg; becomes DefElem(name, arg, @1).
- **Node mapping:** UtilityOptionSyntax (NameToken, OptionValueSyntax? Value)
- **FIRST:** IDENT unreserved col_name type_func_name ANALYZE ANALYSE FORMAT_LA

### `utility_option_name`

gram.y 1182 · role: name

- **Summary:** NonReservedWord, analyze_keyword (normalized to "analyze") or FORMAT_LA (FORMAT followed by JSON).
- **Node mapping:** token
- **FIRST:** IDENT unreserved col_name type_func_name ANALYZE ANALYSE FORMAT_LA

### `utility_option_arg`

gram.y 1188 · role: option

- **Summary:** Optional value: opt_boolean_or_string (string) or NumericOnly; empty when ',' or ')' follows.
- **Node mapping:** OptionValueSyntax? (closed: WordOptionValueSyntax | NumericOptionValueSyntax)
- **FIRST:** TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-'; nullable

### `CallStmt`

gram.y 1200 · role: statement

- **Summary:** CALL func_application: full function-call syntax (named args, VARIADIC, ORDER BY, \*, ALL/DISTINCT accepted by the grammar).
- **Node mapping:** CallStatementSyntax (CallKeyword, FunctionCallSyntax)
- **FIRST:** CALL

### `CreateRoleStmt`

gram.y 1215 · role: statement

- **Summary:** CREATE ROLE RoleId [WITH] OptRoleList.
- **Node mapping:** CreateRoleStatementSyntax (CreateKeyword, KindKeyword=ROLE, RoleSpecSyntax Name, WithKeyword?, SyntaxList\<RoleOptionSyntax>)
- **FIRST:** CREATE (then ROLE)

### `opt_with`

gram.y 1228 · role: option

- **Summary:** Optional noise WITH; WITH_LA alternative exists because WITH before TIME/ORDINALITY is filtered to WITH_LA.
- **Node mapping:** token (optional; kind WITH or WITH_LA)
- **FIRST:** WITH WITH_LA; nullable

### `OptRoleList`

gram.y 1238 · role: list

- **Summary:** Possibly empty juxtaposed (no separators) CreateOptRoleElem list for CREATE ROLE/USER/GROUP.
- **Node mapping:** SyntaxList\<RoleOptionSyntax>
- **FIRST:** PASSWORD ENCRYPTED UNENCRYPTED INHERIT CONNECTION VALID USER IDENT SYSID ADMIN ROLE IN_P; nullable

### `AlterOptRoleList`

gram.y 1243 · role: list

- **Summary:** Possibly empty juxtaposed AlterOptRoleElem list for ALTER ROLE/USER.
- **Node mapping:** SyntaxList\<RoleOptionSyntax>
- **FIRST:** PASSWORD ENCRYPTED UNENCRYPTED INHERIT CONNECTION VALID USER IDENT; nullable

### `AlterOptRoleElem`

gram.y 1248 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** PASSWORD 'x'|NULL, ENCRYPTED PASSWORD 'x', UNENCRYPTED PASSWORD 'x' (error), INHERIT, CONNECTION LIMIT n, VALID UNTIL 'x', USER roles, IDENT flag (checked).
- **Node mapping:** RoleOptionSyntax (closed): PasswordRoleOptionSyntax, FlagRoleOptionSyntax (INHERIT|IDENT), ConnectionLimitRoleOptionSyntax, ValidUntilRoleOptionSyntax, RoleMembersRoleOptionSyntax
- **FIRST:** PASSWORD ENCRYPTED UNENCRYPTED INHERIT CONNECTION VALID USER IDENT

### `CreateOptRoleElem`

gram.y 1340 · role: option

- **Summary:** AlterOptRoleElem or CREATE-only SYSID Iconst, ADMIN roles, ROLE roles, IN ROLE roles, IN GROUP roles.
- **Node mapping:** RoleOptionSyntax (adds SysIdRoleOptionSyntax; RoleMembersRoleOptionSyntax with 1-2 keyword tokens)
- **FIRST:** FIRST(AlterOptRoleElem) + SYSID ADMIN ROLE IN_P

### `CreateUserStmt`

gram.y 1372 · role: statement

- **Summary:** CREATE USER RoleId [WITH] OptRoleList (stmt_type USER); shares prefix with CREATE USER MAPPING.
- **Node mapping:** CreateRoleStatementSyntax (KindKeyword=USER)
- **FIRST:** CREATE (then USER)

### `AlterRoleStmt`

gram.y 1391 · role: statement

- **Summary:** ALTER ROLE|USER RoleSpec [WITH] AlterOptRoleList; option list may be empty.
- **Node mapping:** AlterRoleStatementSyntax (AlterKeyword, KindKeyword ROLE|USER, RoleSpecSyntax, WithKeyword?, SyntaxList\<RoleOptionSyntax>)
- **FIRST:** ALTER (then ROLE|USER)

### `opt_in_database`

gram.y 1412 · role: clause

- **Summary:** Optional IN DATABASE name preceding SET/RESET in ALTER ROLE/USER.
- **Node mapping:** InDatabaseClauseSyntax? (InKeyword, DatabaseKeyword, NameToken)
- **FIRST:** IN_P; nullable

### `AlterRoleSetStmt`

gram.y 1417 · role: statement

- **Summary:** ALTER ROLE|USER (RoleSpec | ALL) [IN DATABASE name] SetResetClause.
- **Node mapping:** AlterRoleSetStatementSyntax (AlterKeyword, KindKeyword, RoleSpecSyntax? Role or AllKeyword?, InDatabaseClauseSyntax?, SetResetClauseSyntax)
- **FIRST:** ALTER (then ROLE|USER)

### `DropRoleStmt`

gram.y 1466 · role: statement

- **Summary:** DROP ROLE|USER|GROUP [IF EXISTS] role_list; no CASCADE/RESTRICT.
- **Node mapping:** DropRoleStatementSyntax (DropKeyword, KindKeyword, IfExistsClauseSyntax?, SeparatedSyntaxList\<RoleSpecSyntax>)
- **FIRST:** DROP (then ROLE|USER|GROUP_P)

### `CreateGroupStmt`

gram.y 1524 · role: statement

- **Summary:** CREATE GROUP RoleId [WITH] OptRoleList (stmt_type GROUP).
- **Node mapping:** CreateRoleStatementSyntax (KindKeyword=GROUP)
- **FIRST:** CREATE (then GROUP_P)

### `AlterGroupStmt`

gram.y 1543 · role: statement

- **Summary:** ALTER GROUP RoleSpec ADD|DROP USER role_list (rolemembers DefElem at @6).
- **Node mapping:** AlterGroupStatementSyntax (AlterKeyword, GroupKeyword, RoleSpecSyntax, AddOrDropKeyword, UserKeyword, SeparatedSyntaxList\<RoleSpecSyntax>)
- **FIRST:** ALTER (then GROUP_P)

### `add_drop`

gram.y 1556 · role: option

- **Summary:** ADD (+1) or DROP (-1).
- **Node mapping:** token
- **FIRST:** ADD_P DROP

### `CreateSchemaStmt`

gram.y 1567 · role: statement

- **Summary:** CREATE SCHEMA [IF NOT EXISTS] (ColId | [ColId] AUTHORIZATION RoleSpec) OptSchemaEltList; IF NOT EXISTS forbids elements.
- **Node mapping:** CreateSchemaStatementSyntax (CreateKeyword, SchemaKeyword, IfNotExistsClauseSyntax?, NameToken?, SchemaAuthorizationClauseSyntax?, SyntaxList\<StatementSyntax> Elements)
- **FIRST:** CREATE (then SCHEMA)

### `OptSchemaEltList`

gram.y 1624 · role: list

- **Summary:** Possibly empty juxtaposed schema_stmt list (no ';' between elements).
- **Node mapping:** SyntaxList\<StatementSyntax>
- **FIRST:** CREATE GRANT; nullable

### `schema_stmt`

gram.y 1637 · role: statement

- **Summary:** CreateStmt, IndexStmt, CreateSeqStmt, CreateTrigStmt, GrantStmt or ViewStmt only (no CREATE TABLE AS, GRANT role, materialized view).
- **Node mapping:** inline (restricted StatementSyntax subset)
- **FIRST:** CREATE GRANT

### `VariableSetStmt`

gram.y 1656 · role: statement

- **Summary:** SET [LOCAL|SESSION] set_rest; LOCAL/SESSION may also be the first word of set_rest.
- **Node mapping:** SetStatementSyntax (SetKeyword, ScopeKeyword? LOCAL|SESSION, SetActionSyntax)
- **FIRST:** SET

### `set_rest`

gram.y 1680 · role: clause

- **Summary:** TRANSACTION transaction_mode_list | SESSION CHARACTERISTICS AS TRANSACTION transaction_mode_list | set_rest_more.
- **Node mapping:** SetActionSyntax (closed): SetTransactionModesSyntax, SetSessionCharacteristicsSyntax, or a set_rest_more subclass
- **FIRST:** ColId (IDENT|unreserved|col_name; includes TRANSACTION SESSION TIME CATALOG_P SCHEMA NAMES ROLE XML_P)

### `generic_set`

gram.y 1706 · role: clause

- **Summary:** var_name (TO | '=') (var_list | NULL | DEFAULT).
- **Node mapping:** SetVariableSyntax (VariableNameSyntax, OperatorToken TO|'=', SeparatedSyntaxList\<OptionValueSyntax> Values or single NULL/DEFAULT token)
- **FIRST:** ColId

### `set_rest_more`

gram.y 1767 · role: clause

- **Summary:** generic_set, var_name FROM CURRENT, TIME ZONE, CATALOG 's', SCHEMA 's', NAMES, ROLE, SESSION AUTHORIZATION, XML OPTION, TRANSACTION SNAPSHOT 's'.
- **Node mapping:** SetActionSyntax subclasses: SetVariableSyntax, SetFromCurrentSyntax, SetTimeZoneSyntax, SetCatalogSyntax, SetSchemaSyntax, SetNamesSyntax, SetRoleSyntax, SetSessionAuthorizationSyntax, SetXmlOptionSyntax, SetTransactionSnapshotSyntax
- **FIRST:** ColId

### `var_name`

gram.y 1877 · role: name

- **Summary:** ColId ('.' ColId)\*, joined with dots into a GUC name.
- **Node mapping:** VariableNameSyntax (SeparatedSyntaxList\<SyntaxToken>, separator '.')
- **FIRST:** ColId

### `var_list`

gram.y 1882 · role: list

- **Summary:** Comma-separated var_value list.
- **Node mapping:** SeparatedSyntaxList\<OptionValueSyntax>
- **FIRST:** TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-'

### `var_value`

gram.y 1886 · role: expression

- **Summary:** opt_boolean_or_string (string A_Const) or NumericOnly (numeric A_Const).
- **Node mapping:** OptionValueSyntax (WordOptionValueSyntax | NumericOptionValueSyntax(SignToken?, NumberToken))
- **FIRST:** TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-'

### `iso_level`

gram.y 1892 · role: option

- **Summary:** READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE (used by transaction_mode_item).
- **Node mapping:** IsolationLevelSyntax (1-2 keyword tokens)
- **FIRST:** READ REPEATABLE SERIALIZABLE

### `opt_boolean_or_string`

gram.y 1898 · role: keyword-category

- **Summary:** TRUE, FALSE, ON, or NonReservedWord_or_Sconst (OFF arrives as NonReservedWord); all yield a string.
- **Node mapping:** token (inside WordOptionValueSyntax)
- **FIRST:** TRUE_P FALSE_P ON IDENT unreserved col_name type_func_name SCONST

### `zone_value`

gram.y 1918 · role: expression

- **Summary:** Sconst | IDENT (keywords excluded) | INTERVAL Sconst [fields] | INTERVAL '(' n ')' Sconst | NumericOnly | DEFAULT | LOCAL.
- **Node mapping:** TimeZoneValueSyntax (closed): TimeZoneNameSyntax (SCONST|IDENT), TimeZoneIntervalSyntax (Interval, PrecisionClause?, String, IntervalFieldsSyntax?), TimeZoneNumericSyntax, TimeZoneKeywordSyntax (DEFAULT|LOCAL)
- **FIRST:** SCONST IDENT INTERVAL ICONST FCONST '+' '-' DEFAULT LOCAL

### `opt_encoding`

gram.y 1957 · role: option

- **Summary:** Optional Sconst or DEFAULT after SET NAMES; empty or DEFAULT gives VAR_SET_DEFAULT.
- **Node mapping:** token (optional SCONST|DEFAULT)
- **FIRST:** SCONST DEFAULT; nullable

### `NonReservedWord_or_Sconst`

gram.y 1963 · role: keyword-category

- **Summary:** NonReservedWord or string literal.
- **Node mapping:** token
- **FIRST:** IDENT unreserved col_name type_func_name SCONST

### `VariableResetStmt`

gram.y 1968 · role: statement

- **Summary:** RESET reset_rest; also the RESET branch of SetResetClause/FunctionSetResetClause.
- **Node mapping:** ResetStatementSyntax (ResetKeyword, ResetTargetSyntax)
- **FIRST:** RESET

### `reset_rest`

gram.y 1972 · role: clause

- **Summary:** generic_reset | TIME ZONE | TRANSACTION ISOLATION LEVEL | SESSION AUTHORIZATION.
- **Node mapping:** ResetTargetSyntax (closed): ResetVariableSyntax (VariableNameSyntax), ResetAllSyntax, ResetSpecialSyntax (keyword token sequence)
- **FIRST:** ColId ALL

### `generic_reset`

gram.y 2003 · role: clause

- **Summary:** var_name (VAR_RESET) or ALL (VAR_RESET_ALL).
- **Node mapping:** inline in ResetTargetSyntax
- **FIRST:** ColId ALL

### `SetResetClause`

gram.y 2024 · role: clause

- **Summary:** SET set_rest | VariableResetStmt; used by ALTER ROLE/USER ... SET/RESET and ALTER DATABASE; no LOCAL/SESSION scope modifier.
- **Node mapping:** SetResetClauseSyntax (closed): SetClauseSyntax (SetKeyword, SetActionSyntax) | ResetClauseSyntax (ResetKeyword, ResetTargetSyntax)
- **FIRST:** SET RESET

### `FunctionSetResetClause`

gram.y 2030 · role: clause

- **Summary:** SET set_rest_more | VariableResetStmt; function/procedure option, so no transaction modes or SESSION CHARACTERISTICS.
- **Node mapping:** SetResetClauseSyntax (SET action restricted to set_rest_more forms)
- **FIRST:** SET RESET

### `VariableShowStmt`

gram.y 2036 · role: statement

- **Summary:** SHOW var_name | TIME ZONE | TRANSACTION ISOLATION LEVEL | SESSION AUTHORIZATION | ALL.
- **Node mapping:** ShowStatementSyntax (ShowKeyword, ShowTargetSyntax: VariableNameSyntax | special keyword tokens | AllKeyword)
- **FIRST:** SHOW

## Decision procedures

### DP-01-01 · stmtmulti / stmt (EMPTY) · gram.y 970

*Corrected by review item R-01-REF-1.*

- **Problem:** stmt is nullable; statements are ';'-separated and each statement's end comes from its own grammar; tokens that start no statement.
- **Lookahead:** LL(1)
- **Procedure:** Loop: if tok in {';',EOF} -> EmptyStatement; else dispatch on tok (FIRST(stmt) + BEGIN_P/END_P at top level); no match -> syntax error at tok. Parse the statement as far as its own grammar allows; target lists take bare-label keywords such as SELECT, END, BEGIN, VALUES and TABLE as aliases. Run the pending action checks, then require ';' (consume and repeat) or EOF, else syntax error at tok. Bison first reduces empty stmt/opt_with_clause in state 0 but errors at the same token.
- **Examples:**
  - SELECT 1;;SELECT 2
  - ; ;
  - `SELECT 1 SELECT 2` -> error at "2" (17)
  - `SELECT 1 FROM t SELECT 2` -> error at SELECT (17), a real cross-statement case

### DP-01-02 · parse_toplevel · gram.y 923

*Corrected by review item R-01-REF-4.*

- **Problem:** Start symbol is chosen by a synthetic MODE_\* token, not by input text.
- **Lookahead:** none (mode)
- **Procedure:** Choose entry point from RawParseMode (no token test). In non-default modes parse the mode construct: Typename / PLpgSQL_Expr (may be completely empty) / PLAssignStmt. When it ends (the next token is already lexed but not yet validated), run PLpgSQL_Expr's WITH TIES check and PLAssignStmt's check_indirection (which reports via parser_yyerror at the current lookahead or 'at end of input'). Only then require EOF and report a syntax error at any other token, ';' included. The first real token still passes the lookahead filter.
- **Examples:**
  - TYPE_NAME mode: int4[]
  - PLPGSQL_ASSIGN2 mode: a.b := 1
  - PLPGSQL_ASSIGN1 mode: `a.*.b := 1;` -> `improper use of "*" at or near ";"` (42601, position 11), not a syntax error at ';'
  - PLPGSQL_EXPR mode: `1 FETCH FIRST 1 ROW WITH TIES;` -> `WITH TIES cannot be specified without ORDER BY clause` at position 21, not an error at ';'

### DP-01-03 · stmt dispatch for this chunk's statements · gram.y 1000

- **Problem:** CREATE/ALTER/DROP/SET prefixes are shared with many statements.
- **Lookahead:** LL(2)
- **Procedure:** CREATE: ROLE -> CreateRoleStmt; GROUP_P -> CreateGroupStmt; SCHEMA -> CreateSchemaStmt; USER -> see CreateUserStmt rule. ALTER: ROLE|USER -> AlterRole\* rule; GROUP_P -> AlterGroup rule. DROP: ROLE|USER|GROUP_P -> DropRoleStmt rule. SET -> VariableSetStmt/ConstraintsSetStmt rule. RESET -> VariableResetStmt; SHOW -> VariableShowStmt; CALL -> CallStmt.
- **Examples:**
  - CREATE GROUP g WITH USER a
  - DROP GROUP IF EXISTS g

### DP-01-04 · toplevel_stmt / routine_body_stmt use of stmt · gram.y 995

*Corrected by review item R-01-REF-2.*

- **Problem:** BEGIN_P/END_P start TransactionStmtLegacy only at top level; stmt is reused inside BEGIN ATOMIC where END_P ends the body.
- **Lookahead:** LL(1)
- **Procedure:** Top level: BEGIN_P/END_P -> TransactionStmtLegacy. Inside BEGIN ATOMIC, loop: if tok==END_P, consume it and end the body; if tok==';', it is an empty stmt; otherwise parse routine_body_stmt (stmt without the BEGIN/END legacy forms, or ReturnStmt; BEGIN_P is a syntax error at BEGIN) and let its grammar consume END_P wherever END is a valid bare column label. Then require ';' at the current token, else syntax error there. Only statements that cannot absorb END fail at it.
- **Examples:**
  - BEGIN; END
  - CREATE FUNCTION f() RETURNS int BEGIN ATOMIC ; SELECT 1; END
  - `CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1 END` -> error at end of input (58): END is the alias of 1, so the body stays open
  - `CREATE PROCEDURE p() BEGIN ATOMIC SELECT 1 END END` -> error at the second END (48)
  - `... BEGIN ATOMIC INSERT INTO t VALUES (1) END` -> error at END (71)

### DP-01-05 · CreateUserStmt vs CreateUserMappingStmt · gram.y 1372

- **Problem:** MAPPING is unreserved, so a role may be named mapping.
- **Lookahead:** LL(2) after USER
- **Procedure:** After CREATE USER: if tok==MAPPING and tok2 in {FOR, IF_P} -> CreateUserMappingStmt; else RoleId (RoleId checks run immediately, before peeking further) + opt_with + OptRoleList. Peek tok2 only when tok==MAPPING.
- **Examples:**
  - CREATE USER MAPPING IF NOT EXISTS FOR u SERVER s
  - CREATE USER mapping LOGIN
  - CREATE USER mapping garbage -> unrecognized role option "garbage"

### DP-01-06 · AlterRoleStmt / AlterRoleSetStmt / RenameStmt / AlterUserMappingStmt · gram.y 1391

- **Problem:** Shared prefix ALTER ROLE|USER RoleSpec. Bison state 1020/1042: RENAME reduces RoleId, SET/RESET reduce opt_in_database to empty, every other token (incl. errors) default-reduces opt_with to empty.
- **Lookahead:** LL(2)
- **Procedure:** After ALTER ROLE|USER: if USER and tok==MAPPING and tok2==FOR -> AlterUserMappingStmt. If tok==ALL -> consume; optional IN DATABASE name; then SET|RESET required (error at tok). Else RoleSpec (error at tok if not NonReservedWord/CURRENT_ROLE/CURRENT_USER/SESSION_USER; 'none' check fires here). Then: SET|RESET -> AlterRoleSetStmt; IN_P -> IN DATABASE name then SET|RESET; RENAME -> run RoleId check on the RoleSpec (42939) then RENAME TO RoleId; anything else -> AlterRoleStmt: optional WITH|WITH_LA, then AlterOptRoleElem while tok in {PASSWORD, ENCRYPTED, UNENCRYPTED, INHERIT, CONNECTION, VALID, USER, IDENT}; return on any other token.
- **Examples:**
  - ALTER ROLE r IN DATABASE d SET x = 1
  - ALTER ROLE current_user RENAME TO x -> 42939
  - ALTER ROLE current_user 1 -> syntax error at "1"

### DP-01-07 · AlterGroupStmt vs RenameStmt (ALTER GROUP RoleId RENAME) · gram.y 1543

- **Problem:** State 984 after ALTER GROUP RoleSpec has only shifts on ADD_P/DROP and the reduction RoleId->RoleSpec as $default, so RoleId's checks run on ANY other token, even EOF or an invalid token.
- **Lookahead:** LL(1)
- **Procedure:** After RoleSpec: ADD_P|DROP -> consume, require USER, role_list. Otherwise first apply RoleId check (public -> 'role name "public" is reserved', CURRENT_ROLE/CURRENT_USER/SESSION_USER -> '\<X> cannot be used as a role name here', 42939 at RoleSpec), then require RENAME (syntax error at tok).
- **Examples:**
  - ALTER GROUP g ADD USER a, b
  - ALTER GROUP public -> 42939
  - ALTER GROUP g garbage -> syntax error at "garbage"

### DP-01-08 · DropRoleStmt (+ DropUserMappingStmt) · gram.y 1466

- **Problem:** IF_P and MAPPING are unreserved and valid role names.
- **Lookahead:** LL(2)
- **Procedure:** After DROP ROLE|USER|GROUP: if USER and tok==MAPPING and tok2 in {FOR, IF_P} -> DropUserMappingStmt; else if tok==IF_P and tok2==EXISTS -> consume IF EXISTS; then role_list = RoleSpec (',' RoleSpec)\*. Statement ends at the first non-',' token (CASCADE etc. is then a syntax error).
- **Examples:**
  - DROP ROLE if
  - DROP USER IF EXISTS a, b
  - DROP USER MAPPING IF EXISTS FOR u SERVER s

### DP-01-09 · CreateSchemaStmt (opt_single_name) · gram.y 1567

- **Problem:** IF_P is a ColId; name optional only when AUTHORIZATION follows; ColId then AUTHORIZATION vs element list (state 1125: AUTHORIZATION reduces opt_single_name, else empty OptSchemaEltList).
- **Lookahead:** LL(2)
- **Procedure:** After CREATE SCHEMA: if tok==IF_P and tok2==NOT -> consume IF NOT, require EXISTS. Then if tok==AUTHORIZATION -> no name; elif tok in ColId -> consume name; else syntax error at tok. If tok==AUTHORIZATION -> consume, RoleSpec. Then OptSchemaEltList.
- **Examples:**
  - CREATE SCHEMA if
  - CREATE SCHEMA IF NOT EXISTS AUTHORIZATION joe
  - CREATE SCHEMA authorization -> error at end of input

### DP-01-10 · OptSchemaEltList / schema_stmt · gram.y 1624

*Corrected by review item R-01-REF-3.*

- **Problem:** Juxtaposed elements; restricted statement set; IF NOT EXISTS element check runs when the list ends (states 4633/5536 default-reduce CreateSchemaStmt on any non-CREATE/GRANT token).
- **Lookahead:** LL(1) loop; element dispatch LL(\<=4)
- **Procedure:** While tok in {CREATE, GRANT}: GRANT -> GrantStmt only (after privileges require ON, else error at tok); CREATE -> the element dispatch below. On exit (any token), if IF NOT EXISTS and >=1 element -> 0A000 at first element before validating tok. Do not use top-level speculation (CreateStmt vs CreateAsStmt). The prefixes are not freely combinable. After CREATE in an element:
  - TABLE -> CreateStmt (no AS form).
  - SEQUENCE -> CreateSeqStmt.
  - VIEW or RECURSIVE -> ViewStmt.
  - INDEX -> IndexStmt.
  - UNIQUE -> require INDEX.
  - TRIGGER or CONSTRAINT -> CreateTrigStmt.
  - OptTemp (TEMP, TEMPORARY, UNLOGGED, LOCAL TEMP[ORARY], GLOBAL TEMP[ORARY]; LOCAL and GLOBAL must be followed by TEMP or TEMPORARY) -> require TABLE, SEQUENCE, VIEW or RECURSIVE.
  - OR -> require REPLACE, then TRIGGER, CONSTRAINT, VIEW, RECURSIVE, or OptTemp followed by VIEW or RECURSIVE.
  - Any other token is a syntax error at that token.
- **Examples:**
  - CREATE SCHEMA s CREATE TABLE t (a int) CREATE VIEW v AS SELECT \* FROM t
  - CREATE SCHEMA s GRANT r TO u -> error at TO
  - CREATE SCHEMA s CREATE TABLE t AS SELECT 1 -> error at AS
  - `CREATE SCHEMA s CREATE OR REPLACE TABLE t (a int)` -> error at TABLE (35)
  - `CREATE SCHEMA s CREATE UNIQUE TABLE t (a int)` -> error at TABLE (31); `CREATE SCHEMA s CREATE TEMP INDEX i ON t (a)` -> error at INDEX (29); `CREATE SCHEMA s CREATE TEMP TRIGGER tr` -> error at TRIGGER (29); `CREATE SCHEMA s CREATE OR REPLACE TEMP TRIGGER tr` -> error at TRIGGER (40); `CREATE SCHEMA s CREATE LOCAL TABLE t ()` -> error at TABLE (30)

### DP-01-11 · VariableSetStmt vs ConstraintsSetStmt; LOCAL/SESSION scope · gram.y 1656

- **Problem:** CONSTRAINTS, LOCAL, SESSION, CHARACTERISTICS are unreserved and can start var_name (state 42/855/859/1418).
- **Lookahead:** LL(3)
- **Procedure:** After statement-level SET, let V={TO,'=','.',FROM}. CONSTRAINTS: tok2 in V -> var_name, else ConstraintsSetStmt. LOCAL: tok2 in V -> var_name 'local', else consume as scope then set_rest. SESSION: tok2 in V -> var_name; tok2==AUTHORIZATION -> SESSION AUTHORIZATION (no scope); tok2==CHARACTERISTICS and tok3==AS -> SESSION CHARACTERISTICS (no scope); else consume SESSION as scope then set_rest. Otherwise set_rest. Scope is consumed at most once.
- **Examples:**
  - SET LOCAL TO 1 (variable local)
  - SET SESSION CHARACTERISTICS TO 'x' (scope SESSION, variable characteristics)
  - SET SESSION SESSION AUTHORIZATION joe

### DP-01-12 · set_rest / set_rest_more keyword forms vs var_name · gram.y 1680

- **Problem:** TRANSACTION, SESSION, TIME (col_name), CATALOG_P, SCHEMA, NAMES, ROLE, XML_P are also ColIds; Bison reduces them to var_name only on TO/'='/'.'/FROM.
- **Lookahead:** LL(2)
- **Procedure:** If tok2 in V={TO,'=','.',FROM} -> var_name path. Else TRANSACTION: SNAPSHOT -> snapshot form, otherwise transaction_mode_list (set_rest only; in set_rest_more-only contexts take var_name path). SESSION (not statement level): CHARACTERISTICS -> commit to SESSION CHARACTERISTICS AS TRANSACTION (set_rest only); AUTHORIZATION -> session authorization. TIME: ZONE -> zone_value. CATALOG_P/SCHEMA: SCONST -> literal form. NAMES: SCONST|DEFAULT -> encoding, else empty encoding. ROLE: NonReservedWord|SCONST -> value. XML_P: OPTION -> DOCUMENT|CONTENT. Unmatched -> var_name path (error at tok2).
- **Examples:**
  - SET SCHEMA 'a' vs SET schema TO a
  - SET SCHEMA public -> error at "public"
  - SET LOCAL SESSION CHARACTERISTICS TO 'x' -> error at TO

### DP-01-13 · generic_set (value) / set_rest_more FROM CURRENT · gram.y 1706

- **Problem:** NULL/DEFAULT single-token forms vs value list; FROM CURRENT only outside ALTER SYSTEM.
- **Lookahead:** LL(1)
- **Procedure:** After var_name: TO|'=' then tok==NULL_P or DEFAULT -> single token (a following ',' is an error at ','); else var_value (',' var_value)\*. FROM -> require CURRENT_P (set_rest_more contexts only; ALTER SYSTEM SET uses generic_set, so FROM is an error there).
- **Examples:**
  - SET x = a, 'b', 1.5, -2
  - SET x TO DEFAULT
  - SET x TO DEFAULT, 1 -> error at ','

### DP-01-14 · var_value / opt_boolean_or_string / NumericOnly · gram.y 1886

- **Problem:** Word vs numeric; filtered \*_LA tokens are not words.
- **Lookahead:** LL(1)
- **Procedure:** TRUE_P|FALSE_P|ON|NonReservedWord|SCONST -> word; ICONST|FCONST -> number; '+'|'-' -> require ICONST|FCONST next (error there); else syntax error at tok. FORMAT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, NOT_LA are never NonReservedWord.
- **Examples:**
  - SET x TO off
  - SET x TO -1.5
  - SET x TO format json -> error at "format"

### DP-01-15 · zone_value + opt_interval · gram.y 1918

- **Problem:** INTERVAL variants; bare names only IDENT; optional interval fields with TO.
- **Lookahead:** LL(2)
- **Procedure:** SCONST|IDENT -> name. INTERVAL: tok2 SCONST -> consume, opt_interval (YEAR [TO MONTH] | MONTH | DAY [TO HOUR|MINUTE|interval_second] | HOUR [TO MINUTE|interval_second] | MINUTE [TO interval_second] | SECOND ['(' ICONST ')'] | empty), then run the interval check; tok2 '(' -> '(' ICONST ')' SCONST; else error at tok2. ICONST|FCONST|'+'|'-' -> NumericOnly; DEFAULT|LOCAL -> keyword; anything else -> syntax error at tok (state 1420 has no default reduction).
- **Examples:**
  - SET TIME ZONE INTERVAL '-08:00' HOUR TO MINUTE
  - SET TIME ZONE INTERVAL(2) '1:00'
  - SET TIME ZONE zone -> error at "zone"

### DP-01-16 · opt_encoding · gram.y 1957

- **Problem:** Nullable after NAMES; NAMES itself may be a var_name.
- **Lookahead:** LL(1)
- **Procedure:** After SET NAMES: tok in V -> var_name 'names'; SCONST|DEFAULT -> consume; else empty (return; caller validates tok).
- **Examples:**
  - SET NAMES
  - SET NAMES 'UTF8'
  - SET NAMES utf8 -> error at "utf8"

### DP-01-17 · reset_rest / generic_reset / VariableShowStmt · gram.y 1972

- **Problem:** TIME, TRANSACTION, SESSION start special sequences or a var_name.
- **Lookahead:** LL(2)
- **Procedure:** After RESET or SHOW: TIME and tok2==ZONE -> TIME ZONE; TRANSACTION and tok2==ISOLATION -> TRANSACTION ISOLATION LEVEL (LEVEL required); SESSION and tok2==AUTHORIZATION -> SESSION AUTHORIZATION; ALL -> all; tok in ColId -> var_name ('.' ColId)\*; else syntax error at tok.
- **Examples:**
  - RESET time.zone (variable)
  - SHOW TRANSACTION ISOLATION LEVEL
  - RESET session

### DP-01-18 · SetResetClause / FunctionSetResetClause contexts · gram.y 2024

- **Problem:** Restricted SET actions per context; sibling statements share the SET prefix.
- **Lookahead:** LL(2)
- **Procedure:** SET|RESET chooses the branch. SetResetClause SET -> set_rest without scope (LOCAL/SESSION only as var_name starts; SESSION CHARACTERISTICS/AUTHORIZATION still allowed). FunctionSetResetClause SET -> set_rest_more only. ALTER FUNCTION/PROCEDURE/ROUTINE ... SET SCHEMA: tok2 SCONST -> SCHEMA Sconst, tok2 in V -> var_name, tok2 in ColId -> AlterObjectSchemaStmt. ALTER DATABASE d SET TABLESPACE: tok2 in ColId -> AlterDatabaseStmt, else var_name.
- **Examples:**
  - ALTER ROLE r SET LOCAL x = 1 -> error at "x"
  - ALTER FUNCTION f() SET SCHEMA 'x'
  - ALTER DATABASE d SET TABLESPACE ts

### DP-01-19 · utility_option_elem / utility_option_arg · gram.y 1175

- **Problem:** Optional argument; option-name categories.
- **Lookahead:** LL(1)
- **Procedure:** Name: NonReservedWord | ANALYZE | ANALYSE | FORMAT_LA, else syntax error at tok. Arg: tok in {',', ')'} -> none; tok in FIRST(var_value) -> parse as var_value; else none (the list then fails at tok because it is not ',' or ')').
- **Examples:**
  - EXPLAIN (FORMAT JSON, ANALYZE) SELECT 1
  - VACUUM (VERBOSE false, PARALLEL 2) t
  - EXPLAIN (ANALYZE ALL) SELECT 1 -> error at ALL

### DP-01-20 · opt_utility_option_list · gram.y 1159

- **Problem:** Presence decided by '('; CLUSTER also has its own '(' utility_option_list ')' qualified_name alternative.
- **Lookahead:** LL(1)
- **Procedure:** tok=='(' -> parse list. CLUSTER only: after '(' list ')', tok in ColId -> CLUSTER (opts) qualified_name cluster_index_specification; else it was opt_utility_option_list (state 1854).
- **Examples:**
  - CHECKPOINT
  - REINDEX (VERBOSE) TABLE t
  - CLUSTER (VERBOSE) t USING i

### DP-01-21 · opt_with + OptRoleList / AlterOptRoleList / role_list · gram.y 1228

*Corrected by review item R-01-OC-6.*

- **Problem:** Optional noise word; juxtaposed options; comma-separated role lists whose names may be option keywords.
- **Lookahead:** LL(1)
- **Procedure:** WITH|WITH_LA -> consume. Loop while tok in FIRST(elem) (CREATE adds SYSID ADMIN ROLE IN_P). PASSWORD -> SCONST|NULL_P; ENCRYPTED/UNENCRYPTED -> PASSWORD SCONST; CONNECTION LIMIT SignedIconst; VALID UNTIL SCONST; IN_P -> ROLE|GROUP_P. role_list: RoleSpec then while ',' RoleSpec (any NonReservedWord, incl. ROLE/ADMIN/PASSWORD). Run IDENT-option and UNENCRYPTED checks right after the element's last token. The only CREATE ROLE/USER/GROUP check that needs a lookahead is the MAPPING name after CREATE USER (`CREATE USER mapping 'abc` -> lexer error at 21, while `CREATE USER current_user 'abc` -> 42939 at 13).
- **Examples:**
  - CREATE ROLE r WITH
  - CREATE ROLE r ADMIN a, ROLE b -> roles a, role; then b is an unrecognized option
  - CREATE ROLE r WITH TIME -> error at TIME

### DP-01-22 · opt_single_name / opt_concurrently in IndexStmt, REINDEX · gram.y 1133

*Corrected by review item R-01-OC-5.*

- **Problem:** IF_P is a ColId; CONCURRENTLY is not.
- **Lookahead:** LL(2)
- **Procedure:** CREATE [UNIQUE] INDEX [CONCURRENTLY]: IF_P and tok2==NOT -> IF NOT EXISTS name; tok in ColId -> name; ON -> no name (the 'ON -> empty opt_single_name' decision is made in state 1935, default reduction 138; state 3160 is the post-IF_P state: IndexStmt ... IF_P . NOT EXISTS / unreserved_keyword: IF_P .). REINDEX SYSTEM|DATABASE [CONCURRENTLY] [ColId].
- **Examples:**
  - CREATE INDEX if ON t (a)
  - CREATE INDEX CONCURRENTLY ON t (a)
  - CREATE INDEX IF NOT EXISTS i ON t (a)

### DP-01-23 · opt_qualified_name contexts · gram.y 1138

- **Problem:** Nullable any_name; IF_P ColId in CREATE STATISTICS; any_name followed by '(' in index_elem_options.
- **Lookahead:** LL(2)
- **Procedure:** CREATE STATISTICS: IF_P and tok2==NOT -> IF NOT EXISTS any_name; tok in ColId -> any_name; else empty ('(' or ON). index_elem_options: after any_name, '(' -> reloptions alternative, else plain opclass. part_elem: any_name or empty before ',' / ')'.
- **Examples:**
  - CREATE STATISTICS if ON a, b FROM t
  - CREATE INDEX ON t (a text_ops (siglen=8))

### DP-01-24 · opt_usingindex (REPACK) · gram.y 1148

- **Problem:** USING INDEX optionally followed by an index name in another alternative.
- **Lookahead:** LL(1)
- **Procedure:** After REPACK [opts] qualified_name [name_list] USING INDEX: tok in ColId -> 'USING INDEX name' alternative; else opt_usingindex (state 4089). REPACK [opts] USING INDEX without table takes no name.
- **Examples:**
  - REPACK t USING INDEX
  - REPACK t USING INDEX i

### DP-01-25 · CallStmt (func_name) · gram.y 1200

- **Problem:** Unqualified name must be type_function_name; qualified name must start with ColId.
- **Lookahead:** LL(2)
- **Procedure:** tok in ColId and tok2 in {'.','['} -> ColId indirection (check_func_name at the following token); else tok in type_function_name -> consume, require '('; else tok is col_name keyword -> consume, require '.'/'[' (error at tok2); else error at tok.
- **Examples:**
  - CALL coalesce(1) -> error at '('
  - CALL left.x() -> error at '.'
  - CALL s.p(1, b => 2)

### DP-01-26 · iso_level · gram.y 1892

- **Problem:** READ prefix shared by two alternatives (and by READ ONLY/WRITE items after it).
- **Lookahead:** LL(2)
- **Procedure:** READ -> UNCOMMITTED|COMMITTED else error at tok2; REPEATABLE -> READ; SERIALIZABLE. After iso_level, another READ starts a new transaction mode item.
- **Examples:**
  - SET TRANSACTION ISOLATION LEVEL READ COMMITTED READ ONLY
  - SET TRANSACTION ISOLATION LEVEL READ ONLY -> error at ONLY

### DP-01-27 · utility_option_list as used by ExplainStmt (EXPLAIN '(' ...) · gram.y 12329

*Source: added from review item R-01-MDP-1.*

- **Problem:** After EXPLAIN, '(' starts either '(' utility_option_list ')' ExplainableStmt or a parenthesized SelectStmt. VALUES is a col_name keyword, so it is a valid option name, but it also starts a VALUES list. The spec's 'presence decided by (' does not apply here.
- **Procedure:** After EXPLAIN with tok=='(': if tok2 is SELECT, TABLE, WITH, WITH_LA or '(', or tok2==VALUES and tok3=='(', parse ExplainableStmt (select_with_parens); otherwise parse the option list. Bison results: 'EXPLAIN (VALUES (1))' accept; 'EXPLAIN (values 1) SELECT 1' accept; 'EXPLAIN (values) SELECT 1' accept; 'EXPLAIN (VALUES (1)) SELECT 1' -> syntax error at SELECT (22).

### DP-01-28 · token-fetch timing around this chunk's action checks

*Source: added from review item R-01-MDP-2.*

- **Problem:** The spec's 'never peek past a construct whose check has not run yet' is wrong wherever the check's own reduction depends on the lookahead. In those places a lexer error in the next token beats the check.
- **Procedure:** Lex the next token exactly when the Bison state at that point is not consistent.
  - No peek, so the check wins over a following lexer error: UNENCRYPTED PASSWORD (state 5070); IDENT role option (3772); SET CATALOG (1405); RoleId in CREATE ROLE/USER/GROUP (except the name MAPPING after CREATE USER); RoleSpec 'none'; zone_value with MONTH, any 'X TO Y' not ending in bare SECOND, or SECOND(p).
  - Peek first, so a lexer error wins: ALTER GROUP RoleSpec RoleId check (984); ALTER ROLE/USER RoleId before RENAME (1020/1042); CREATE SCHEMA IF NOT EXISTS (4633/5536); zone_value with bare YEAR, DAY, HOUR, MINUTE, SECOND or '... TO SECOND'.
  Examples: "ALTER GROUP public 'abc" -> unterminated quoted string (20); "CREATE ROLE public 'abc" -> 42939 (13).

## Precedence

### PREC-01-01 · gram.y 1657

- **Rule:** VariableSetStmt: SET set_rest (also SetResetClause 2025, FunctionSetResetClause 2031)
- **Precedence:** SET (%nonassoc, IDENT level, line 891-892)
- **Effect:** None in this chunk. bison 3.8.2 --report=solved shows no precedence-resolved conflict for rules 0-278 or in any state whose kernel contains them; SET's precedence only matters for relation_expr_opt_alias.

### PREC-01-02 · gram.y 1229

- **Rule:** opt_with: WITH
- **Precedence:** WITH (IDENT level, line 892)
- **Effect:** None: state 1650 is consistent; WITH_LA (no precedence) behaves identically.

### PREC-01-03 · gram.y 1293

- **Rule:** AlterOptRoleElem: IDENT; zone_value: IDENT (1923)
- **Precedence:** IDENT (line 891)
- **Effect:** None: both reductions happen in consistent states.

### PREC-01-04 · gram.y 1160

- **Rule:** opt_utility_option_list: '(' utility_option_list ')'
- **Precedence:** ')' (%left, line 902)
- **Effect:** None: CLUSTER '(' list ')' qualified_name vs reduce is a plain LALR lookahead decision (state 1854: ColId shifts, $end/';' reduce).

### PREC-01-05 · gram.y 1878

- **Rule:** var_name: var_name '.' ColId; generic_set: var_name '=' ... (1717)
- **Precedence:** '.' (%left, line 904); '=' (%nonassoc, line 840)
- **Effect:** None: '.' and '=' are only shifted after var_name; no conflicts. No %prec directives exist in lines 923-2074.

## Action checks

### CHK-01-01 · AlterOptRoleElem · gram.y 1270

- **Message:** `UNENCRYPTED PASSWORD is no longer supported`
- **SQLSTATE:** `0A000`
- **Position:** @1 = start of UNENCRYPTED
- **Hint:** Remove UNENCRYPTED to store the password in encrypted form instead.
- **Condition:** Alternative UNENCRYPTED PASSWORD Sconst (1268), always. Consistent state 5070: fires right after the string literal, before the next token is lexed. Reachable from CREATE ROLE/USER/GROUP and ALTER ROLE/USER option lists.

### CHK-01-02 · AlterOptRoleElem · gram.y 1333

- **Message:** `unrecognized role option "%s" (%s = IDENT value after identifier processing)`
- **SQLSTATE:** `42601`
- **Position:** @1 = the IDENT token
- **Condition:** IDENT (1293) whose value is not exactly superuser, nosuperuser, createrole, nocreaterole, replication, noreplication, createdb, nocreatedb, login, nologin, bypassrls, nobypassrls or noinherit (case-sensitive strcmp; unquoted identifiers are downcased, quoted keep case, U& decoded, truncated to 63 bytes). Fires immediately after the IDENT (consistent state 3772).

### CHK-01-03 · CreateSchemaStmt · gram.y 1598

- **Message:** `CREATE SCHEMA IF NOT EXISTS cannot include schema elements`
- **SQLSTATE:** `0A000`
- **Position:** @9 = first token (CREATE/GRANT) of the first schema element
- **Condition:** Form 1590 (IF NOT EXISTS [name] AUTHORIZATION RoleSpec) with at least one element. Fires when CreateSchemaStmt reduces: at the first token after the elements that is not CREATE/GRANT, via default reduction, so before any syntax error at that token.

### CHK-01-04 · CreateSchemaStmt · gram.y 1614

- **Message:** `CREATE SCHEMA IF NOT EXISTS cannot include schema elements`
- **SQLSTATE:** `0A000`
- **Position:** @7 = first token of the first schema element
- **Condition:** Form 1606 (IF NOT EXISTS ColId) with at least one element; same timing as the 1598 check.

### CHK-01-05 · set_rest_more · gram.y 1795

- **Message:** `current database cannot be changed`
- **SQLSTATE:** `0A000`
- **Position:** @2 = the string literal after CATALOG
- **Condition:** CATALOG_P Sconst (1793), always. Consistent state 1405: fires before the next token is lexed. Reachable through SET [LOCAL|SESSION], SetResetClause and FunctionSetResetClause.

### CHK-01-06 · zone_value · gram.y 1936

*Corrected by review item R-01-OC-1.*

- **Message:** `time zone interval must be HOUR or HOUR TO MINUTE`
- **SQLSTATE:** `42601`
- **Position:** @3 = first token of opt_interval (e.g. DAY)
- **Condition:** INTERVAL Sconst opt_interval (1927) with a non-empty qualifier whose mask has bits outside HOUR|MINUTE. Fails: YEAR, MONTH, DAY, SECOND[(p)], YEAR TO MONTH, DAY TO HOUR/MINUTE/SECOND, HOUR TO SECOND, MINUTE TO SECOND. Passes: no qualifier, HOUR, MINUTE, HOUR TO MINUTE. Fires after opt_interval ends and before the statement terminator is checked. One lookahead token is read first only for bare YEAR, DAY, HOUR, MINUTE, SECOND and for '... TO SECOND' without precision (states 1470-1472, 1474, 1475). MONTH, YEAR TO MONTH, DAY TO HOUR/MINUTE, HOUR TO MINUTE, X TO SECOND(p) and SECOND(p) end in consistent states (1473, 3495-3502, 4279, then 4267), so the check fires before the next token is lexed: `SET TIME ZONE INTERVAL '1' MONTH 'abc` gives 42601 at position 28, not a lexer error.

### CHK-01-07 · RoleId (cross-chunk; reached from 1216, 1373, 1525 and RENAME forms) · gram.y 17771

- **Message:** `role name "public" is reserved`
- **SQLSTATE:** `42939`
- **Position:** @1 = the role name token
- **Condition:** RoleSpec is the identifier public (quoted or not). Immediate in CREATE ROLE/USER/GROUP. In ALTER GROUP it fires on any token other than ADD/DROP. In ALTER ROLE/USER it fires only before RENAME.

### CHK-01-08 · RoleId (cross-chunk) · gram.y 17778

- **Message:** `%s cannot be used as a role name here (%s = SESSION_USER, CURRENT_USER or CURRENT_ROLE, lines 17778/17785/17792)`
- **SQLSTATE:** `42939`
- **Position:** @1 = the keyword
- **Condition:** RoleSpec is the SESSION_USER, CURRENT_USER or CURRENT_ROLE keyword; same timing as the public check.

### CHK-01-09 · RoleSpec (cross-chunk; used by AlterRoleStmt, AlterRoleSetStmt, AlterGroupStmt, CREATE SCHEMA AUTHORIZATION, role_list) · gram.y 17817

- **Message:** `role name "none" is reserved`
- **SQLSTATE:** `42939`
- **Position:** @1
- **Condition:** NonReservedWord value is none (keyword NONE or quoted "none"); fires as soon as the name is reduced (consistent states).

### CHK-01-10 · func_name in CallStmt (check_func_name) · gram.y 19228

- **Message:** `syntax error at or near "<lookahead>" (parser_yyerror("syntax error"))`
- **SQLSTATE:** `42601`
- **Position:** lookahead token = token after the qualified name (normally '(')
- **Condition:** CALL target written as ColId indirection that contains a subscript or .\* (e.g. CALL a[1]()).

### CHK-01-11 · PLAssignStmt (cross-chunk, reached from parse_toplevel MODE_PLPGSQL_ASSIGN1/2/3) via check_indirection · gram.y 17900

*Source: added from review item R-01-MCHK-1.*

- **Message:** `improper use of "*" at or near "<lookahead>" / improper use of "*" at end of input (parser_yyerror at gram.y 19248)`
- **SQLSTATE:** `42601`
- **Position:** the current lookahead token: end of input for a valid call, or the extra token, e.g. ';' (position 11 for 'a.\*.b := 1;')
- **Condition:** The assignment target's opt_indirection contains '.\*' that is not its last element, e.g. 'a.\*.b := 1'. It fires when PLAssignStmt reduces, after the token following the expression has been lexed and before EOF is validated.

### CHK-01-12 · PLpgSQL_Expr (cross-chunk, reached from parse_toplevel MODE_PLPGSQL_EXPR and via PLAssignStmt) · gram.y 17880

*Source: added from review item R-01-MCHK-2.*

- **Message:** `WITH TIES cannot be specified without ORDER BY clause`
- **SQLSTATE:** `42601`
- **Position:** $9->optionLoc = the WITH token of 'WITH TIES' (position 21 for '1 FETCH FIRST 1 ROW WITH TIES')
- **Condition:** opt_select_limit uses FETCH FIRST|NEXT ... ROW|ROWS WITH TIES and opt_sort_clause is empty. It fires at the PLpgSQL_Expr reduction, before a trailing ';' or EOF is validated.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-01-001** · accept · `SELECT 1;;SELECT 2`  
  Empty statement between ';' separators is discarded (stmt EMPTY).
- **T-01-002** · accept · `CREATE ROLE r WITH LOGIN NOSUPERUSER CONNECTION LIMIT -1 VALID UNTIL 'infinity' IN ROLE a, b ADMIN c SYSID 7 PASSWORD NULL`  
  Juxtaposed CREATE options; IDENT flags; SignedIconst; ADMIN after the comma-separated IN ROLE list starts a new option.
- **T-01-003** · reject · `CREATE ROLE r WITH TIME`  
  WITH is filtered to WITH_LA, which opt_with accepts, so the error is 'syntax error at or near "TIME"' at position 20, not at WITH.
- **T-01-004** · reject · `CREATE ROLE r UNENCRYPTED PASSWORD 'x' garbage`  
  0A000 'UNENCRYPTED PASSWORD is no longer supported' at position 15 with hint. The consistent-state reduction fires before 'garbage' is read.
- **T-01-005** · reject · `CREATE ROLE r "login" "LOGIN"`  
  Quoted "login" matches the IDENT option list; "LOGIN" keeps its case and gives 42601 'unrecognized role option "LOGIN"' at position 23.
- **T-01-006** · reject · `CREATE ROLE r ADMIN a, ROLE b`  
  ROLE after ',' is an unreserved role name inside role_list, so b starts a new option: 42601 'unrecognized role option "b"' at position 29.
- **T-01-007** · reject · `CREATE ROLE public`  
  RoleId check: 42939 'role name "public" is reserved' at position 13.
- **T-01-008** · reject · `CREATE USER mapping garbage`  
  MAPPING is not followed by FOR/IF, so it is the role name; garbage is an IDENT option: 42601 'unrecognized role option "garbage"' at position 21.
- **T-01-009** · accept · `ALTER ROLE public`  
  ALTER ROLE takes RoleSpec; state 1020 default-reduces opt_with, so there is no RoleId check (contrast with ALTER GROUP).
- **T-01-010** · reject · `ALTER GROUP public`  
  State 984 default-reduces RoleId->RoleSpec at EOF: 42939 'role name "public" is reserved' at position 13.
- **T-01-011** · reject · `ALTER ROLE current_user 1`  
  No RoleId reduction except before RENAME, so the result is 'syntax error at or near "1"' at position 25.
- **T-01-012** · reject · `ALTER ROLE r SYSID 5`  
  SYSID is a CREATE-only option: 'syntax error at or near "SYSID"' at position 14.
- **T-01-013** · reject · `DROP ROLE IF EXISTS a CASCADE`  
  DropRoleStmt has no drop behavior: 'syntax error at or near "CASCADE"' at position 23.
- **T-01-014** · accept · `CREATE SCHEMA if`  
  IF not followed by NOT is an unreserved ColId, so the schema is named "if".
- **T-01-015** · reject · `CREATE SCHEMA IF NOT EXISTS s CREATE SEQUENCE q garbage`  
  Default reductions complete the element list; the IF NOT EXISTS check gives 0A000 'CREATE SCHEMA IF NOT EXISTS cannot include schema elements' at position 31 before the syntax error at garbage.
- **T-01-016** · accept · `CREATE SCHEMA AUTHORIZATION joe CREATE TABLE t (a int) CREATE VIEW v AS SELECT * FROM t GRANT SELECT ON t TO u`  
  Name omitted with AUTHORIZATION; three juxtaposed elements; GRANT/CREATE cannot be bare aliases, so the view ends there.
- **T-01-017** · reject · `CREATE SCHEMA s GRANT r TO u`  
  Only GrantStmt (requires ON) is a schema element: 'syntax error at or near "TO"' at position 25.
- **T-01-018** · accept · `SET SESSION CHARACTERISTICS TO 'x'`  
  CHARACTERISTICS is not followed by AS, so SESSION is the scope modifier and characteristics is the variable name (state 1418).
- **T-01-019** · reject · `SET LOCAL SESSION CHARACTERISTICS TO 'x'`  
  After a scope modifier, SESSION CHARACTERISTICS commits to the AS form (state 2630): 'syntax error at or near "TO"' at position 35.
- **T-01-020** · reject · `SET TIME ZONE INTERVAL '1' DAY garbage`  
  42601 'time zone interval must be HOUR or HOUR TO MINUTE' at position 28 (DAY). It fires on the default reduction before garbage is validated.
- **T-01-021** · accept · `SET TIME ZONE INTERVAL '-30' MINUTE`  
  The mask check allows MINUTE (bits within HOUR|MINUTE) despite the message wording.
- **T-01-022** · reject · `SET TIME ZONE zone`  
  zone_value accepts only IDENT, not keywords: 'syntax error at or near "zone"' at position 15.
- **T-01-023** · reject · `SET CATALOG 'db' garbage`  
  0A000 'current database cannot be changed' at position 13, from a consistent-state reduction before garbage is read.
- **T-01-024** · reject · `SET SCHEMA public`  
  SET SCHEMA needs a string literal; SCHEMA is reduced to var_name and then fails with 'syntax error at or near "public"' at position 12.
- **T-01-025** · reject · `SET x TO format json`  
  FORMAT before JSON becomes FORMAT_LA, which is not a NonReservedWord: 'syntax error at or near "format"' at position 10.
- **T-01-026** · reject · `EXPLAIN (FORMAT JSON, ANALYZE ALL) SELECT 1`  
  FORMAT_LA is a valid option name; ALL (reserved) is not an argument, so the arg is empty and the list fails: 'syntax error at or near "ALL"' at position 31.
- **T-01-027** · reject · `CALL coalesce(1)`  
  col_name keyword is a ColId but not a type_function_name, so a qualified name is required: 'syntax error at or near "("' at position 14.
- **T-01-028** · reject · `ALTER SYSTEM SET TIME ZONE 'UTC'`  
  ALTER SYSTEM uses generic_set only, so TIME is a var_name: 'syntax error at or near "ZONE"' at position 23.
- **T-01-029** · accept · `SET ROLE FROM CURRENT`  
  ROLE followed by FROM is reduced to var_name, giving var_name FROM CURRENT_P.
- **T-01-030** · reject · `ALTER ROLE r SET LOCAL x = 1`  
  SetResetClause has no LOCAL/SESSION scope, so LOCAL is the variable name: 'syntax error at or near "x"' at position 24.
- **T-01-031** · reject · `SELECT 1 SELECT 2` · *review R-01-XT-1*  
  SELECT is a BARE_LABEL keyword and becomes the alias of 1, so the error is 'syntax error at or near "2"' at position 17, not at the second SELECT.
- **T-01-032** · reject · `CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1 END` · *review R-01-XT-2*  
  END_P is a bare label and is taken as the alias of 1, so the body never closes: 'syntax error at end of input' at position 58, not at END.
- **T-01-033** · reject · `SET TIME ZONE INTERVAL '1' YEAR TO MONTH 'abc` · *review R-01-XT-3*  
  'YEAR TO MONTH' ends in consistent states 3502/4267, so the check fires before the next token is lexed: 42601 'time zone interval must be HOUR or HOUR TO MINUTE' at position 28, not the unterminated-string error.
- **T-01-034** · reject · `SET TIME ZONE INTERVAL '1' DAY 'abc` · *review R-01-XT-4*  
  After DAY (state 1470) Bison must look for TO, so the next token is lexed first: 42601 'unterminated quoted string at or near "'abc"' at position 32 beats the interval check.
- **T-01-035** · reject · `CREATE SCHEMA s CREATE OR REPLACE TABLE t (a int)` · *review R-01-XT-5*  
  OR REPLACE is only valid before TRIGGER, CONSTRAINT TRIGGER or [OptTemp] [RECURSIVE] VIEW: 'syntax error at or near "TABLE"' at position 35.
- **T-01-036** · reject · `CREATE SCHEMA s CREATE TEMP INDEX i ON t (a)` · *review R-01-XT-6*  
  OptTemp is only valid before TABLE, SEQUENCE or [RECURSIVE] VIEW: 'syntax error at or near "INDEX"' at position 29.
- **T-01-037** · reject · `ALTER GROUP public 'abc` · *review R-01-XT-7*  
  State 984 needs a lookahead (ADD/DROP) before the RoleId reduction, so the lexer error 'unterminated quoted string at or near "'abc"' at position 20 wins over 42939.
- **T-01-038** · accept · `EXPLAIN (VALUES (1))` · *review R-01-XT-8*  
  '(' followed by VALUES '(' is a parenthesized SELECT, not a utility option list, even though VALUES is a valid option name.
- **T-01-039** · accept · `EXPLAIN (values 1) SELECT 1` · *review R-01-XT-9*  
  VALUES not followed by '(' is the option name 'values' with argument 1.
- **T-01-040** · reject · `ALTER ROLE r IN ROLE x` · *review R-01-XT-10*  
  IN after the RoleSpec starts opt_in_database (state 1020 shifts IN_P), so the error is 'syntax error at or near "ROLE"' at position 17, not at IN.

## Notes

- **N-01-01:** I checked the LR claims by running GNU Bison 3.8.2 on REL_19 gram.y (report to stdout only, no files written). Key states: 0, 42, 702, 855-862, 984, 1020/1042, 1123/1125, 1405, 1410/1418/2630, 1420, 1470, 2952, 3116/3117, 3772, 4633, 5070. No precedence-resolved conflict involves this chunk, and there are no %prec directives in it.
- **N-01-02:** Action-check timing. Bison reduces a consistent state without reading the next token. A state with a $default reduction takes it on any token it cannot shift, including invalid ones. Several relevant states have no $default and fail immediately (42, 1420, 2630, 2952, 3117). Others pick their reduction by token (856 NAMES: TO/=/./FROM reduce to var_name; 1020/1042: RENAME, SET and RESET each have their own reduction). These checks fire right after their last token, before the next token is lexed, and beat any syntax or lexer error in it: UNENCRYPTED PASSWORD, unrecognized role option, SET CATALOG, RoleId/RoleSpec in CREATE ROLE/USER/GROUP, and the zone_value interval check after MONTH, YEAR TO MONTH, DAY TO HOUR/MINUTE, HOUR TO MINUTE, X TO SECOND(p) and SECOND(p) (consistent states 1473, 3495-3502, 4279, then 4267; `SET TIME ZONE INTERVAL '1' MONTH 'abc` gives 42601 at position 28, not a lexer error). The only CREATE ROLE/USER/GROUP check that needs a lookahead is the MAPPING name after CREATE USER (`CREATE USER mapping 'abc` -> lexer error at 21, while `CREATE USER current_user 'abc` -> 42939 at 13). Wherever the reduction that runs the check needs a lookahead, the next token is lexed first and its lexer error wins; the check then fires before that token is validated: the zone_value interval check after bare YEAR, DAY, HOUR, MINUTE, SECOND and after '... TO SECOND' without precision (states 1470-1472, 1474, 1475), the CREATE SCHEMA IF NOT EXISTS check (4633/5536), the RoleId check in ALTER GROUP (984) and before RENAME in ALTER ROLE/USER (1020/1042). E.g. `ALTER GROUP public 'abc` -> unterminated quoted string at 20, and `ALTER ROLE public 'abc` -> lexer error at 19. RD rule: run a check as soon as its construct ends, before validating the follow token. The correct rule for the next token is: fetch a token exactly when the Bison state is not consistent (DP-01-28). *(corrected by R-01-OC-1, R-01-OC-2, R-01-OC-4, R-01-OC-6)*
- **N-01-03:** Lookahead-filter interactions. opt_with must accept WITH_LA, and utility_option_name must accept FORMAT_LA. FORMAT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and NOT_LA belong to no keyword category. So 'format json', 'nulls first/last', 'with time/ordinality' and 'without time' fail at the first word wherever ColId, NonReservedWord or var_value is expected. Filter peeks (after NOT/WITH/WITHOUT/NULLS/FORMAT/UIDENT/USCONST) can surface lexer errors earlier, exactly as in PostgreSQL.
- **N-01-04:** Role options. INHERIT is the only keyword option. SUPERUSER, LOGIN, CREATEDB, CREATEROLE, REPLICATION, BYPASSRLS, their NO\* forms and NOINHERIT are plain IDENTs, compared by exact string after identifier processing: "login" and U&"login" work, "LOGIN" fails. Unreserved keywords (ROLE, ADMIN, PASSWORD, INHERIT...) are never options in IDENT position, but they are valid role names after ',' in role_list.
- **N-01-05:** Role names. RoleId (CREATE ROLE/USER/GROUP, RENAME) rejects public, CURRENT_ROLE, CURRENT_USER and SESSION_USER. RoleSpec rejects none everywhere. Both raise 42939 at the name, and both compare the processed identifier, so quoted "public"/"none" also count. The only CREATE ROLE/USER/GROUP check that needs a lookahead is the MAPPING name after CREATE USER (`CREATE USER mapping 'abc` -> lexer error at 21, while `CREATE USER current_user 'abc` -> 42939 at 13). PUBLIC is not a keyword; NONE is a col_name keyword. CREATE-only options (SYSID, ADMIN, ROLE, IN ROLE, IN GROUP) are syntax errors at that keyword in ALTER ROLE/USER, with one exception: directly after the RoleSpec, IN_P is shifted as the start of IN DATABASE, so IN ROLE and IN GROUP fail at ROLE or GROUP (`ALTER ROLE r IN ROLE x` -> 17). They fail at IN only after WITH or after another option (`ALTER ROLE r WITH IN ROLE x` -> 19; `ALTER ROLE r LOGIN IN GROUP x` -> 20). Empty option lists are valid (CREATE ROLE r WITH). DROP ROLE has no CASCADE/RESTRICT. *(corrected by R-01-OC-3, R-01-OC-6)*
- **N-01-06:** SET contexts. Statement-level SET is [LOCAL|SESSION] set_rest. SetResetClause (ALTER ROLE/USER/DATABASE) is set_rest without a scope modifier. FunctionSetResetClause is set_rest_more only, with no TRANSACTION modes or SESSION CHARACTERISTICS. ALTER SYSTEM allows only generic_set/generic_reset: no FROM CURRENT, no TIME ZONE/NAMES/SCHEMA forms. LALR merges these contexts' follow sets (e.g. state 834 lookaheads include function options), but error tokens are unchanged.
- **N-01-07:** Special SET forms. SCHEMA and CATALOG require a string literal. NAMES takes a string, DEFAULT or nothing (nothing means DEFAULT). ROLE takes NonReservedWord or a string, so DEFAULT and current_user are errors. SESSION AUTHORIZATION also takes DEFAULT. zone_value bare names must be IDENT; keyword names such as zone, json, true or on are errors.
- **N-01-08:** CREATE SCHEMA. Elements are juxtaposed with no ';'. They are limited to CreateStmt (no CREATE TABLE AS), IndexStmt, CreateSeqStmt, CreateTrigStmt, GrantStmt (requires ON) and ViewStmt (no MATERIALIZED). Use committed productions here, not the top-level speculation between CreateStmt and CreateAsStmt (e.g. CREATE SCHEMA s CREATE TABLE t (a) AS ... fails at ')'). Elements can emit OptTemp's WARNING 'GLOBAL is deprecated in temporary table creation' (gram.y 3835/3842, outside this chunk).
- **N-01-09:** stmt is reused by routine_body_stmt (BEGIN ATOMIC ... END). There each stmt, including an empty one, must be followed by ';', END_P ends the body, and the BEGIN/END legacy forms are not available. END_P is a bare-label keyword, so a statement whose grammar can take END as a bare column label absorbs it: in `CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1 END` the SELECT target list takes END as the alias of 1 and the body stays open, so the error is 'syntax error at end of input' at position 58, not at END. Only statements that cannot absorb END fail at it (DP-01-04). *(corrected by R-01-REF-2)*
- **N-01-10:** RawStmt bookkeeping, if mirrored: stmt_location is the first token of each non-empty statement. stmt_len is the offset of the next ';' minus that start, set only once (later ';' of ';;' change nothing). The last statement keeps len 0, meaning 'to end of input'. CST: keep ';' as separators and use zero-width EmptyStatementSyntax for empty slots so every token has exactly one parent.
- **N-01-11:** Non-default parse modes: MODE_\* tokens are synthetic (location 0, never lexed). The rest of the input must be exactly the selected construct followed by EOF. When the construct ends (the next token is already lexed but not yet validated), PLpgSQL_Expr's WITH TIES check and PLAssignStmt's check_indirection run first; only then is EOF required, so `a.*.b := 1;` in PLPGSQL_ASSIGN1 mode reports `improper use of "*" at or near ";"` (position 11), not a syntax error at ';' (DP-01-02). *(corrected by R-01-REF-4)*
- **N-01-12:** Integer literals that overflow int32 are lexed as FCONST. So CONNECTION LIMIT, SYSID and INTERVAL(p) reject them at that token (CONNECTION LIMIT -2147483648 fails at 2147483648), while NumericOnly (SET values, utility option args) accepts them.
- **N-01-13:** IF and MAPPING are unreserved. IF NOT EXISTS / IF EXISTS are recognized only when IF is followed by NOT/EXISTS, and USER MAPPING only when MAPPING is followed by FOR (or IF for CREATE/DROP). Otherwise they are object or role names (CREATE SCHEMA if, DROP ROLE if, CREATE INDEX if ON ..., CREATE STATISTICS if ...).
- **N-01-14:** No WARNING/NOTICE ereports exist in lines 923-2074. The only notice reachable through this chunk's tokens comes from the lexer: identifiers of 64+ bytes produce NOTICE 42622 'identifier "%s" will be truncated to "%.\*s"' (scansup.c). The truncated value is what the role-option and RoleSpec comparisons see.
- **N-01-15:** The relayed note that libreadline-dev and pkg-config are available was not acted on, because the computed task was read-only. Bison 3.8.2 is installed in WSL (Ubuntu-26.04) but no built PostgreSQL 19 was found, so the test expectations come from grammar and state analysis, not from execution.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- Typename (14729)
- PLpgSQL_Expr (17858)
- PLAssignStmt (17895)
- TransactionStmtLegacy (11450)
- ColId (17930)
- NonReservedWord (17944)
- any_name (7206)
- name (17625)
- analyze_keyword (12245)
- NumericOnly (5155)
- func_application (15928)
- RoleId (17759)
- RoleSpec (17800)
- role_list (17842)
- Sconst (17751)
- Iconst (17750)
- SignedIconst (17753)
- transaction_mode_list (11496)
- document_or_content (16590)
- ConstInterval (15094)
- opt_interval (15108)
- ConstraintsSetStmt (2075)
- CreateUserMappingStmt (5895)
- DropUserMappingStmt (5931)
- AlterUserMappingStmt (5958)
- RenameStmt (9521)
- CreateStmt (3692)
- IndexStmt (8329)
- CreateSeqStmt (5026)
- CreateTrigStmt (6096)
- GrantStmt (7774)
- ViewStmt (11526)
- AlterEventTrigStmt (6410)
- AlterCollationStmt (11816)
- AlterDatabaseStmt (11696)
- AlterDatabaseSetStmt (11731)
- AlterDefaultPrivilegesStmt (8228)
- AlterDomainStmt (11870)
- AlterEnumStmt (6685)
- AlterExtensionStmt (5360)
- AlterExtensionContentsStmt (5390)
- AlterFdwStmt (5567)
- AlterForeignServerStmt (5715)
- AlterFunctionStmt (9060)
- AlterObjectDependsStmt (10123)
- AlterObjectSchemaStmt (10197)
- AlterOwnerStmt (10533)
- AlterOperatorStmt (10476)
- AlterTypeStmt (10516)
- AlterPolicyStmt (6000)
- AlterSeqStmt (5051)
- AlterSystemStmt (11833)
- AlterTableStmt (2165)
- AlterTblSpcStmt (9492)
- AlterCompositeTypeStmt (3336)
- AlterPublicationStmt (10971)
- AlterSubscriptionStmt (11063)
- AlterStatsStmt (4855)
- AlterTSConfigurationStmt (11967)
- AlterTSDictionaryStmt (11956)
- AnalyzeStmt (12225)
- CheckPointStmt (2100)
- ClosePortalStmt (3414)
- CommentStmt (7252)
- CopyStmt (3456)
- CreateAmStmt (6073)
- CreateAsStmt (4886)
- CreateAssertionStmt (6435)
- CreateCastStmt (9315)
- CreateConversionStmt (12053)
- CreateDomainStmt (11857)
- CreateExtensionStmt (5305)
- CreateFdwStmt (5530)
- CreateForeignServerStmt (5664)
- CreateForeignTableStmt (5751)
- CreateFunctionStmt (8499)
- CreateMatViewStmt (4947)
- CreateOpClassStmt (6779)
- CreateOpFamilyStmt (6867)
- CreatePublicationStmt (10772)
- AlterOpFamilyStmt (6878)
- CreatePolicyStmt (5982)
- CreatePLangStmt (5180)
- CreateSubscriptionStmt (11034)
- CreateStatsStmt (4787)
- CreateTableSpaceStmt (5253)
- CreateTransformStmt (9383)
- CreateEventTrigStmt (6365)
- CreatedbStmt (11624)
- DeallocateStmt (12446)
- DeclareCursorStmt (13015)
- DefineStmt (6455)
- DeleteStmt (12692)
- DiscardStmt (2117)
- DoStmt (9284)
- DropCastStmt (9359)
- DropOpClassStmt (6928)
- DropOpFamilyStmt (6953)
- DropOwnedStmt (6987)
- DropStmt (7018)
- DropSubscriptionStmt (11186)
- DropTableSpaceStmt (5279)
- DropTransformStmt (9415)
- DropdbStmt (11750)
- ExecuteStmt (12389)
- ExplainStmt (12301)
- FetchStmt (7565)
- GrantRoleStmt (8145)
- ImportForeignSchemaStmt (5849)
- InsertStmt (12491)
- ListenStmt (11300)
- RefreshMatViewStmt (5005)
- LoadStmt (11608)
- LockStmt (12719)
- MergeStmt (12838)
- NotifyStmt (11285)
- PrepareStmt (12359)
- ReassignOwnedStmt (6998)
- ReindexStmt (9436)
- RemoveAggrStmt (9184)
- RemoveFuncStmt (9115)
- RemoveOperStmt (9209)
- RepackStmt (12080)
- RevokeStmt (7791)
- RevokeRoleStmt (8170)
- RuleStmt (11212)
- SecLabelStmt (7437)
- SelectStmt (13088)
- TransactionStmt (11336)
- TruncateStmt (7228)
- UnlistenStmt (11309)
- UpdateStmt (12762)
- VacuumStmt (12193)
- WaitStmt (16635)

## Review items

Every item of the adversarial review ([verify 1](../planning/workflows/gram19-rd-spec/agents/16-verify-1-parse-toplevel.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is mostly reliable, but several timing and dispatch rules need fixing. All 50 nonterminals, all six in-chunk ereports and all 30 tests check out against an LALR simulation built on bison 3.8.2's REL_19 tables; I could not build PostgreSQL because plan mode forbids it. Two decision examples ignore bare-label absorption (SELECT 1 SELECT 2 and BEGIN ATOMIC ... SELECT 1 END), the CREATE SCHEMA element dispatch accepts prefix combinations Bison rejects, and the lazy-lexing and interval-check timing claims are partly wrong. The EXPLAIN '(' decision and the PL/pgSQL-mode action checks are missing.

### Refuted decision procedures

#### R-01-REF-1 · stmtmulti / stmt (EMPTY)

- **Why:** The spec example says the error is at the second SELECT. SELECT is a reserved keyword but a BARE_LABEL, so target_el: a_expr BareColLabel takes it as the column alias of 1. Bison reports 'syntax error at or near "2"' at position 17. A statement ends where its own grammar ends, not at the next statement keyword.
- **Counterexample:** SELECT 1 SELECT 2
- **Fixed procedure:** Loop: if tok in {';',EOF} -> EmptyStatement; else dispatch on tok. Parse the statement as far as its own grammar allows; target lists take bare-label keywords such as SELECT, END, BEGIN, VALUES and TABLE as aliases. Run the pending action checks, then require ';' (consume and repeat) or EOF, else syntax error at tok. Correct the example to 'SELECT 1 SELECT 2 -> error at "2" (17)'. For a real cross-statement case use 'SELECT 1 FROM t SELECT 2 -> error at SELECT (17)'.
- **Applied:** DP-01-01. The procedure now parses each statement as far as its own grammar allows (bare-label keywords become target-list aliases), and the wrong example is corrected to `SELECT 1 SELECT 2` -> error at "2" (17), with `SELECT 1 FROM t SELECT 2` -> error at SELECT (17) added as the real cross-statement case.

#### R-01-REF-2 · toplevel_stmt / routine_body_stmt use of stmt

- **Why:** The spec says a missing ';' before END is an error at END. END_P is a bare-label keyword, so the SELECT target list takes END as the alias of 1 and the body stays open. Bison reports 'syntax error at end of input' at position 58. 'CREATE PROCEDURE p() BEGIN ATOMIC SELECT 1 END END' fails at the second END (48). Only statements that cannot absorb END fail at it, e.g. '... BEGIN ATOMIC INSERT INTO t VALUES (1) END' -> error at END (71).
- **Counterexample:** CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1 END
- **Fixed procedure:** Inside BEGIN ATOMIC, loop: if tok==END_P, consume it and end the body; if tok==';', it is an empty stmt; otherwise parse routine_body_stmt (stmt without the BEGIN/END legacy forms, or ReturnStmt) and let its grammar consume END_P wherever END is a valid bare column label. Then require ';' at the current token, else syntax error there.
- **Applied:** DP-01-04, N-01-09. The BEGIN ATOMIC part of the procedure is replaced by the fixed procedure (the body statement's grammar consumes END_P wherever END is a valid bare column label), the wrong 'error at END' example is replaced by the review's three examples, and the note now says END can be absorbed.

#### R-01-REF-3 · OptSchemaEltList / schema_stmt (CREATE element dispatch)

- **Why:** The procedure '[OR REPLACE] [OptTemp] [UNIQUE] then TABLE/INDEX/SEQUENCE/[CONSTRAINT] TRIGGER/[RECURSIVE] VIEW' treats the prefixes as freely combinable, so it would accept this input or fail later. Bison fails at TABLE (35). Other failures: '... CREATE UNIQUE TABLE t (a int)' -> TABLE (31); '... CREATE TEMP INDEX i ON t (a)' -> INDEX (29); '... CREATE TEMP TRIGGER tr' -> TRIGGER (29); '... CREATE OR REPLACE TEMP TRIGGER tr' -> TRIGGER (40); '... CREATE LOCAL TABLE t ()' -> TABLE (30).
- **Counterexample:** CREATE SCHEMA s CREATE OR REPLACE TABLE t (a int)
- **Fixed procedure:** After CREATE in an element:
  - TABLE -> CreateStmt (no AS form).
  - SEQUENCE -> CreateSeqStmt.
  - VIEW or RECURSIVE -> ViewStmt.
  - INDEX -> IndexStmt.
  - UNIQUE -> require INDEX.
  - TRIGGER or CONSTRAINT -> CreateTrigStmt.
  - OptTemp (TEMP, TEMPORARY, UNLOGGED, LOCAL TEMP[ORARY], GLOBAL TEMP[ORARY]; LOCAL and GLOBAL must be followed by TEMP or TEMPORARY) -> require TABLE, SEQUENCE, VIEW or RECURSIVE.
  - OR -> require REPLACE, then TRIGGER, CONSTRAINT, VIEW, RECURSIVE, or OptTemp followed by VIEW or RECURSIVE.
  Any other token is a syntax error at that token.
- **Applied:** DP-01-10. The freely combinable '[OR REPLACE] [OptTemp] [UNIQUE]' prefix rule is replaced by the review's element dispatch list, and the counterexample and the other listed failures are added as examples.

#### R-01-REF-4 · parse_toplevel (non-default modes)

- **Why:** The spec says ';' or any extra token after the construct is a syntax error at that token. Default reductions first reduce PLAssignStmt, whose action calls check_indirection with ';' as the lookahead. PG reports 'improper use of "\*" at or near ";"' (42601, position 11). Likewise MODE_PLPGSQL_EXPR '1 FETCH FIRST 1 ROW WITH TIES;' reports 'WITH TIES cannot be specified without ORDER BY clause' at position 21 instead of an error at ';'.
- **Counterexample:** raw_parser mode PLPGSQL_ASSIGN1, input 'a.\*.b := 1;'
- **Fixed procedure:** Parse the mode construct. When it ends (the next token is already lexed but not yet validated), run PLpgSQL_Expr's WITH TIES check and PLAssignStmt's check_indirection (which reports via parser_yyerror at the current lookahead or 'at end of input'). Only then require EOF and report a syntax error at any other token.
- **Applied:** DP-01-02, N-01-11. In non-default modes the WITH TIES check and check_indirection now run when the mode construct ends, before EOF is required, and both counterexamples are added as examples.

### Missing decision procedures

- **R-01-MDP-1:** added verbatim as DP-01-27.
- **R-01-MDP-2:** added verbatim as DP-01-28.

### Missing action checks

- **R-01-MCHK-1:** added verbatim as CHK-01-11.
- **R-01-MCHK-2:** added verbatim as CHK-01-12.

### Extra tests

R-01-XT-1 … R-01-XT-10 are added verbatim as T-01-031 … T-01-040.

### Other corrections

#### R-01-OC-1

> actionChecks line 1936 (zone_value) and the timing note: 'one lookahead token read to look for TO' / 'fire after one more token is lexed' is only true for bare YEAR, DAY, HOUR, MINUTE, SECOND and for '... TO SECOND' without precision (states 1470-1472, 1474, 1475). MONTH, YEAR TO MONTH, DAY TO HOUR/MINUTE, HOUR TO MINUTE, X TO SECOND(p) and SECOND(p) end in consistent states (1473, 3495-3502, 4279, then 4267), so the check fires before the next token is lexed. Example: "SET TIME ZONE INTERVAL '1' MONTH 'abc" gives 42601 at position 28, not a lexer error.

- **Applied:** CHK-01-06, N-01-02. The 'one lookahead token read' timing now applies only to bare YEAR, DAY, HOUR, MINUTE, SECOND and '... TO SECOND' without precision; the other qualifiers end in consistent states and the check fires before the next token is lexed.

#### R-01-OC-2

> Notes, 'Lex lazily: never peek past a construct whose check has not run yet': this contradicts Bison, and the spec's own ALTER GROUP and ALTER ROLE ... RENAME procedures, wherever the reduction that runs the check needs a lookahead (states 984, 1020/1042, 4633/5536, bare-field opt_interval). There the next token is lexed first and its lexer error wins, e.g. "ALTER GROUP public 'abc" -> unterminated quoted string at 20, and "ALTER ROLE public 'abc" -> lexer error at 19. The correct rule is: fetch a token exactly when the Bison state is not consistent.

- **Applied:** N-01-02. The wrong 'Lex lazily: never peek past a construct whose check has not run yet' rule is replaced by 'fetch a token exactly when the Bison state is not consistent', with the lookahead-needing states (984, 1020/1042, 4633/5536, bare-field opt_interval) and the review's examples.

#### R-01-OC-3

> Notes, 'CREATE-only options (SYSID, ADMIN, ROLE, IN ROLE, IN GROUP) are syntax errors at that keyword in ALTER ROLE/USER': directly after the RoleSpec, IN_P is shifted as the start of IN DATABASE, so IN ROLE and IN GROUP fail at ROLE or GROUP ('ALTER ROLE r IN ROLE x' -> 17). They fail at IN only after WITH or after another option ('ALTER ROLE r WITH IN ROLE x' -> 19; 'ALTER ROLE r LOGIN IN GROUP x' -> 20).

- **Applied:** N-01-05. IN ROLE and IN GROUP directly after the RoleSpec now fail at ROLE or GROUP (IN_P is shifted as the start of IN DATABASE), and at IN only after WITH or after another option.

#### R-01-OC-4

> Notes, 'In every other state it takes the $default reduction on any token it cannot shift': several relevant states have no $default and fail immediately (42, 1420, 2630, 2952, 3117). Others pick their reduction by token (856 NAMES: TO/=/./FROM reduce to var_name; 1020/1042: RENAME, SET and RESET each have their own reduction).

- **Applied:** N-01-02. The claim that every other state takes the $default reduction now names the states without $default (42, 1420, 2630, 2952, 3117) and those that pick their reduction by token (856, 1020/1042).

#### R-01-OC-5

> Decision 'opt_single_name / opt_concurrently in IndexStmt': state 3160 is the post-IF_P state (IndexStmt ... IF_P . NOT EXISTS / unreserved_keyword: IF_P .). The 'ON -> empty opt_single_name' decision is made in state 1935 (default reduction 138).

- **Applied:** DP-01-22. The 'ON -> no name' decision now cites state 1935 (default reduction 138), and state 3160 is identified as the post-IF_P state.

#### R-01-OC-6

> Decision 'opt_with + OptRoleList' and the role notes are correct, but they should also say that the only CREATE ROLE/USER/GROUP check that needs a lookahead is the MAPPING name after CREATE USER ("CREATE USER mapping 'abc" -> lexer error at 21, while "CREATE USER current_user 'abc" -> 42939 at 13).

- **Applied:** DP-01-21, N-01-02, N-01-05. Each now states that the only CREATE ROLE/USER/GROUP check that needs a lookahead is the MAPPING name after CREATE USER, with the review's two examples.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
