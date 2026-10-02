# gram19-rd-spec / spec 1: parse_toplevel…

> Verbatim rendering of agent `a6654949b298905fa` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`01-spec-1-parse-toplevel.json`](01-spec-1-parse-toplevel.json). Review fixes from later agents are NOT applied here.

### nonterminals (50)

#### nonterminals [1]

**name**: parse_toplevel

**line**: 923

**role**: other

**summary**:

Start symbol: stmtmulti, or after a synthetic MODE_* token (raw_parser mode) a Typename, PLpgSQL_Expr, or PLAssignStmt with nnames 1/2/3.

**proposedSyntax**:

SqlScriptSyntax (default mode); TypeNameRootSyntax / PlpgsqlExpressionRootSyntax / PlpgsqlAssignmentRootSyntax(NNames) entry points; MODE_* tokens are synthetic and not stored

**first**:

FIRST(stmtmulti) incl. ';' and EOF (nullable); MODE_TYPE_NAME, MODE_PLPGSQL_EXPR, MODE_PLPGSQL_ASSIGN1..3 (injected by raw_parser, never lexed)

#### nonterminals [2]

**name**: stmtmulti

**line**: 970

**role**: list

**summary**:

Left-recursive ';'-separated toplevel_stmt list; empty statements dropped; others wrapped in RawStmt(location of first token, length set at next ';').

**proposedSyntax**: SeparatedSyntaxList<StatementSyntax> (separator ';', EmptyStatementSyntax in empty slots), inline in SqlScriptSyntax

**first**: FIRST(stmt) + BEGIN_P END_P; nullable (';' / EOF follow)

#### nonterminals [3]

**name**: toplevel_stmt

**line**: 995

**role**: statement

**summary**: stmt or TransactionStmtLegacy (BEGIN/END forms), which exist only at top level, not inside BEGIN ATOMIC bodies.

**proposedSyntax**: inline (StatementSyntax)

**first**: FIRST(stmt) + BEGIN_P END_P; nullable

#### nonterminals [4]

**name**: stmt

**line**: 1000

**role**: statement

**summary**: Choice among 125 statement nonterminals or EMPTY; also reused by routine_body_stmt inside BEGIN ATOMIC ... END.

**proposedSyntax**: StatementSyntax (closed base) + EmptyStatementSyntax (zero tokens)

**first**:

ABORT_P ALTER ANALYSE ANALYZE CALL CHECKPOINT CLOSE CLUSTER COMMENT COMMIT COPY CREATE DEALLOCATE DECLARE DELETE_P DISCARD DO DROP EXECUTE EXPLAIN FETCH GRANT IMPORT_P INSERT LISTEN LOAD LOCK_P MERGE MOVE NOTIFY PREPARE REASSIGN REFRESH REINDEX RELEASE REPACK RESET REVOKE ROLLBACK SAVEPOINT SECURITY SELECT SET SHOW START TABLE TRUNCATE UNLISTEN UPDATE VACUUM VALUES WAIT WITH WITH_LA '('; nullable

#### nonterminals [5]

**name**: opt_single_name

**line**: 1133

**role**: name

**summary**: Optional ColId; used by CREATE SCHEMA, CREATE INDEX and REINDEX SYSTEM/DATABASE.

**proposedSyntax**: token (optional ColId token)

**first**: ColId (IDENT|unreserved|col_name); nullable

#### nonterminals [6]

**name**: opt_qualified_name

**line**: 1138

**role**: name

**summary**: Optional any_name (ColId ('.' ColLabel)*): CREATE STATISTICS name, opclass in index_elem_options and part_elem.

**proposedSyntax**: inline in parent: AnyNameSyntax?

**first**: ColId; nullable

#### nonterminals [7]

**name**: opt_concurrently

**line**: 1143

**role**: option

**summary**: Optional CONCURRENTLY; a type_func_name keyword, so never confused with a following ColId name.

**proposedSyntax**: token (optional)

**first**: CONCURRENTLY; nullable

#### nonterminals [8]

**name**: opt_usingindex

**line**: 1148

**role**: option

**summary**: Optional USING INDEX pair (REPACK).

**proposedSyntax**: inline in parent: UsingIndexClauseSyntax? (UsingKeyword, IndexKeyword)

**first**: USING; nullable

#### nonterminals [9]

**name**: opt_drop_behavior

**line**: 1153

**role**: option

**summary**: Optional CASCADE or RESTRICT; empty means RESTRICT.

**proposedSyntax**: token (optional CASCADE|RESTRICT)

**first**: CASCADE RESTRICT; nullable

#### nonterminals [10]

**name**: opt_utility_option_list

**line**: 1159

**role**: clause

**summary**: Optional '(' utility_option_list ')' for CHECKPOINT, REINDEX, REPACK, CLUSTER, ANALYZE.

**proposedSyntax**: UtilityOptionListSyntax? (OpenParen, SeparatedSyntaxList<UtilityOptionSyntax>, CloseParen)

**first**: '('; nullable

#### nonterminals [11]

**name**: utility_option_list

**line**: 1164

**role**: list

**summary**: Non-empty comma-separated utility_option_elem list; also used directly by VACUUM, EXPLAIN, CLUSTER and WAIT ... WITH.

**proposedSyntax**: SeparatedSyntaxList<UtilityOptionSyntax>

**first**: IDENT unreserved col_name type_func_name ANALYZE ANALYSE FORMAT_LA

#### nonterminals [12]

**name**: utility_option_elem

**line**: 1175

**role**: option

**summary**: utility_option_name followed by optional utility_option_arg; becomes DefElem(name, arg, @1).

**proposedSyntax**: UtilityOptionSyntax (NameToken, OptionValueSyntax? Value)

**first**: IDENT unreserved col_name type_func_name ANALYZE ANALYSE FORMAT_LA

#### nonterminals [13]

**name**: utility_option_name

**line**: 1182

**role**: name

**summary**: NonReservedWord, analyze_keyword (normalized to "analyze") or FORMAT_LA (FORMAT followed by JSON).

**proposedSyntax**: token

**first**: IDENT unreserved col_name type_func_name ANALYZE ANALYSE FORMAT_LA

#### nonterminals [14]

**name**: utility_option_arg

**line**: 1188

**role**: option

**summary**: Optional value: opt_boolean_or_string (string) or NumericOnly; empty when ',' or ')' follows.

**proposedSyntax**: OptionValueSyntax? (closed: WordOptionValueSyntax | NumericOptionValueSyntax)

**first**: TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-'; nullable

#### nonterminals [15]

**name**: CallStmt

**line**: 1200

**role**: statement

**summary**:

CALL func_application: full function-call syntax (named args, VARIADIC, ORDER BY, *, ALL/DISTINCT accepted by the grammar).

**proposedSyntax**: CallStatementSyntax (CallKeyword, FunctionCallSyntax)

**first**: CALL

#### nonterminals [16]

**name**: CreateRoleStmt

**line**: 1215

**role**: statement

**summary**: CREATE ROLE RoleId [WITH] OptRoleList.

**proposedSyntax**:

CreateRoleStatementSyntax (CreateKeyword, KindKeyword=ROLE, RoleSpecSyntax Name, WithKeyword?, SyntaxList<RoleOptionSyntax>)

**first**: CREATE (then ROLE)

#### nonterminals [17]

**name**: opt_with

**line**: 1228

**role**: option

**summary**: Optional noise WITH; WITH_LA alternative exists because WITH before TIME/ORDINALITY is filtered to WITH_LA.

**proposedSyntax**: token (optional; kind WITH or WITH_LA)

**first**: WITH WITH_LA; nullable

#### nonterminals [18]

**name**: OptRoleList

**line**: 1238

**role**: list

**summary**: Possibly empty juxtaposed (no separators) CreateOptRoleElem list for CREATE ROLE/USER/GROUP.

**proposedSyntax**: SyntaxList<RoleOptionSyntax>

**first**: PASSWORD ENCRYPTED UNENCRYPTED INHERIT CONNECTION VALID USER IDENT SYSID ADMIN ROLE IN_P; nullable

#### nonterminals [19]

**name**: AlterOptRoleList

**line**: 1243

**role**: list

**summary**: Possibly empty juxtaposed AlterOptRoleElem list for ALTER ROLE/USER.

**proposedSyntax**: SyntaxList<RoleOptionSyntax>

**first**: PASSWORD ENCRYPTED UNENCRYPTED INHERIT CONNECTION VALID USER IDENT; nullable

#### nonterminals [20]

**name**: AlterOptRoleElem

**line**: 1248

**role**: option

**summary**:

PASSWORD 'x'|NULL, ENCRYPTED PASSWORD 'x', UNENCRYPTED PASSWORD 'x' (error), INHERIT, CONNECTION LIMIT n, VALID UNTIL 'x', USER roles, IDENT flag (checked).

**proposedSyntax**:

RoleOptionSyntax (closed): PasswordRoleOptionSyntax, FlagRoleOptionSyntax (INHERIT|IDENT), ConnectionLimitRoleOptionSyntax, ValidUntilRoleOptionSyntax, RoleMembersRoleOptionSyntax

**first**: PASSWORD ENCRYPTED UNENCRYPTED INHERIT CONNECTION VALID USER IDENT

#### nonterminals [21]

**name**: CreateOptRoleElem

**line**: 1340

**role**: option

**summary**: AlterOptRoleElem or CREATE-only SYSID Iconst, ADMIN roles, ROLE roles, IN ROLE roles, IN GROUP roles.

**proposedSyntax**: RoleOptionSyntax (adds SysIdRoleOptionSyntax; RoleMembersRoleOptionSyntax with 1-2 keyword tokens)

**first**: FIRST(AlterOptRoleElem) + SYSID ADMIN ROLE IN_P

#### nonterminals [22]

**name**: CreateUserStmt

**line**: 1372

**role**: statement

**summary**: CREATE USER RoleId [WITH] OptRoleList (stmt_type USER); shares prefix with CREATE USER MAPPING.

**proposedSyntax**: CreateRoleStatementSyntax (KindKeyword=USER)

**first**: CREATE (then USER)

#### nonterminals [23]

**name**: AlterRoleStmt

**line**: 1391

**role**: statement

**summary**: ALTER ROLE|USER RoleSpec [WITH] AlterOptRoleList; option list may be empty.

**proposedSyntax**:

AlterRoleStatementSyntax (AlterKeyword, KindKeyword ROLE|USER, RoleSpecSyntax, WithKeyword?, SyntaxList<RoleOptionSyntax>)

**first**: ALTER (then ROLE|USER)

#### nonterminals [24]

**name**: opt_in_database

**line**: 1412

**role**: clause

**summary**: Optional IN DATABASE name preceding SET/RESET in ALTER ROLE/USER.

**proposedSyntax**: InDatabaseClauseSyntax? (InKeyword, DatabaseKeyword, NameToken)

**first**: IN_P; nullable

#### nonterminals [25]

**name**: AlterRoleSetStmt

**line**: 1417

**role**: statement

**summary**: ALTER ROLE|USER (RoleSpec | ALL) [IN DATABASE name] SetResetClause.

**proposedSyntax**:

AlterRoleSetStatementSyntax (AlterKeyword, KindKeyword, RoleSpecSyntax? Role or AllKeyword?, InDatabaseClauseSyntax?, SetResetClauseSyntax)

**first**: ALTER (then ROLE|USER)

#### nonterminals [26]

**name**: DropRoleStmt

**line**: 1466

**role**: statement

**summary**: DROP ROLE|USER|GROUP [IF EXISTS] role_list; no CASCADE/RESTRICT.

**proposedSyntax**: DropRoleStatementSyntax (DropKeyword, KindKeyword, IfExistsClauseSyntax?, SeparatedSyntaxList<RoleSpecSyntax>)

**first**: DROP (then ROLE|USER|GROUP_P)

#### nonterminals [27]

**name**: CreateGroupStmt

**line**: 1524

**role**: statement

**summary**: CREATE GROUP RoleId [WITH] OptRoleList (stmt_type GROUP).

**proposedSyntax**: CreateRoleStatementSyntax (KindKeyword=GROUP)

**first**: CREATE (then GROUP_P)

#### nonterminals [28]

**name**: AlterGroupStmt

**line**: 1543

**role**: statement

**summary**: ALTER GROUP RoleSpec ADD|DROP USER role_list (rolemembers DefElem at @6).

**proposedSyntax**:

AlterGroupStatementSyntax (AlterKeyword, GroupKeyword, RoleSpecSyntax, AddOrDropKeyword, UserKeyword, SeparatedSyntaxList<RoleSpecSyntax>)

**first**: ALTER (then GROUP_P)

#### nonterminals [29]

**name**: add_drop

**line**: 1556

**role**: option

**summary**: ADD (+1) or DROP (-1).

**proposedSyntax**: token

**first**: ADD_P DROP

#### nonterminals [30]

**name**: CreateSchemaStmt

**line**: 1567

**role**: statement

**summary**: CREATE SCHEMA [IF NOT EXISTS] (ColId | [ColId] AUTHORIZATION RoleSpec) OptSchemaEltList; IF NOT EXISTS forbids elements.

**proposedSyntax**:

CreateSchemaStatementSyntax (CreateKeyword, SchemaKeyword, IfNotExistsClauseSyntax?, NameToken?, SchemaAuthorizationClauseSyntax?, SyntaxList<StatementSyntax> Elements)

**first**: CREATE (then SCHEMA)

#### nonterminals [31]

**name**: OptSchemaEltList

**line**: 1624

**role**: list

**summary**: Possibly empty juxtaposed schema_stmt list (no ';' between elements).

**proposedSyntax**: SyntaxList<StatementSyntax>

**first**: CREATE GRANT; nullable

#### nonterminals [32]

**name**: schema_stmt

**line**: 1637

**role**: statement

**summary**:

CreateStmt, IndexStmt, CreateSeqStmt, CreateTrigStmt, GrantStmt or ViewStmt only (no CREATE TABLE AS, GRANT role, materialized view).

**proposedSyntax**: inline (restricted StatementSyntax subset)

**first**: CREATE GRANT

#### nonterminals [33]

**name**: VariableSetStmt

**line**: 1656

**role**: statement

**summary**: SET [LOCAL|SESSION] set_rest; LOCAL/SESSION may also be the first word of set_rest.

**proposedSyntax**: SetStatementSyntax (SetKeyword, ScopeKeyword? LOCAL|SESSION, SetActionSyntax)

**first**: SET

#### nonterminals [34]

**name**: set_rest

**line**: 1680

**role**: clause

**summary**: TRANSACTION transaction_mode_list | SESSION CHARACTERISTICS AS TRANSACTION transaction_mode_list | set_rest_more.

**proposedSyntax**: SetActionSyntax (closed): SetTransactionModesSyntax, SetSessionCharacteristicsSyntax, or a set_rest_more subclass

**first**: ColId (IDENT|unreserved|col_name; includes TRANSACTION SESSION TIME CATALOG_P SCHEMA NAMES ROLE XML_P)

#### nonterminals [35]

**name**: generic_set

**line**: 1706

**role**: clause

**summary**: var_name (TO | '=') (var_list | NULL | DEFAULT).

**proposedSyntax**:

SetVariableSyntax (VariableNameSyntax, OperatorToken TO|'=', SeparatedSyntaxList<OptionValueSyntax> Values or single NULL/DEFAULT token)

**first**: ColId

#### nonterminals [36]

**name**: set_rest_more

**line**: 1767

**role**: clause

**summary**:

generic_set, var_name FROM CURRENT, TIME ZONE, CATALOG 's', SCHEMA 's', NAMES, ROLE, SESSION AUTHORIZATION, XML OPTION, TRANSACTION SNAPSHOT 's'.

**proposedSyntax**:

SetActionSyntax subclasses: SetVariableSyntax, SetFromCurrentSyntax, SetTimeZoneSyntax, SetCatalogSyntax, SetSchemaSyntax, SetNamesSyntax, SetRoleSyntax, SetSessionAuthorizationSyntax, SetXmlOptionSyntax, SetTransactionSnapshotSyntax

**first**: ColId

#### nonterminals [37]

**name**: var_name

**line**: 1877

**role**: name

**summary**: ColId ('.' ColId)*, joined with dots into a GUC name.

**proposedSyntax**: VariableNameSyntax (SeparatedSyntaxList<SyntaxToken>, separator '.')

**first**: ColId

#### nonterminals [38]

**name**: var_list

**line**: 1882

**role**: list

**summary**: Comma-separated var_value list.

**proposedSyntax**: SeparatedSyntaxList<OptionValueSyntax>

**first**: TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-'

#### nonterminals [39]

**name**: var_value

**line**: 1886

**role**: expression

**summary**: opt_boolean_or_string (string A_Const) or NumericOnly (numeric A_Const).

**proposedSyntax**: OptionValueSyntax (WordOptionValueSyntax | NumericOptionValueSyntax(SignToken?, NumberToken))

**first**: TRUE_P FALSE_P ON NonReservedWord SCONST ICONST FCONST '+' '-'

#### nonterminals [40]

**name**: iso_level

**line**: 1892

**role**: option

**summary**: READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE (used by transaction_mode_item).

**proposedSyntax**: IsolationLevelSyntax (1-2 keyword tokens)

**first**: READ REPEATABLE SERIALIZABLE

#### nonterminals [41]

**name**: opt_boolean_or_string

**line**: 1898

**role**: keyword-category

**summary**: TRUE, FALSE, ON, or NonReservedWord_or_Sconst (OFF arrives as NonReservedWord); all yield a string.

**proposedSyntax**: token (inside WordOptionValueSyntax)

**first**: TRUE_P FALSE_P ON IDENT unreserved col_name type_func_name SCONST

#### nonterminals [42]

**name**: zone_value

**line**: 1918

**role**: expression

**summary**:

Sconst | IDENT (keywords excluded) | INTERVAL Sconst [fields] | INTERVAL '(' n ')' Sconst | NumericOnly | DEFAULT | LOCAL.

**proposedSyntax**:

TimeZoneValueSyntax (closed): TimeZoneNameSyntax (SCONST|IDENT), TimeZoneIntervalSyntax (Interval, PrecisionClause?, String, IntervalFieldsSyntax?), TimeZoneNumericSyntax, TimeZoneKeywordSyntax (DEFAULT|LOCAL)

**first**: SCONST IDENT INTERVAL ICONST FCONST '+' '-' DEFAULT LOCAL

#### nonterminals [43]

**name**: opt_encoding

**line**: 1957

**role**: option

**summary**: Optional Sconst or DEFAULT after SET NAMES; empty or DEFAULT gives VAR_SET_DEFAULT.

**proposedSyntax**: token (optional SCONST|DEFAULT)

**first**: SCONST DEFAULT; nullable

#### nonterminals [44]

**name**: NonReservedWord_or_Sconst

**line**: 1963

**role**: keyword-category

**summary**: NonReservedWord or string literal.

**proposedSyntax**: token

**first**: IDENT unreserved col_name type_func_name SCONST

#### nonterminals [45]

**name**: VariableResetStmt

**line**: 1968

**role**: statement

**summary**: RESET reset_rest; also the RESET branch of SetResetClause/FunctionSetResetClause.

**proposedSyntax**: ResetStatementSyntax (ResetKeyword, ResetTargetSyntax)

**first**: RESET

#### nonterminals [46]

**name**: reset_rest

**line**: 1972

**role**: clause

**summary**: generic_reset | TIME ZONE | TRANSACTION ISOLATION LEVEL | SESSION AUTHORIZATION.

**proposedSyntax**:

ResetTargetSyntax (closed): ResetVariableSyntax (VariableNameSyntax), ResetAllSyntax, ResetSpecialSyntax (keyword token sequence)

**first**: ColId ALL

#### nonterminals [47]

**name**: generic_reset

**line**: 2003

**role**: clause

**summary**: var_name (VAR_RESET) or ALL (VAR_RESET_ALL).

**proposedSyntax**: inline in ResetTargetSyntax

**first**: ColId ALL

#### nonterminals [48]

**name**: SetResetClause

**line**: 2024

**role**: clause

**summary**:

SET set_rest | VariableResetStmt; used by ALTER ROLE/USER ... SET/RESET and ALTER DATABASE; no LOCAL/SESSION scope modifier.

**proposedSyntax**:

SetResetClauseSyntax (closed): SetClauseSyntax (SetKeyword, SetActionSyntax) | ResetClauseSyntax (ResetKeyword, ResetTargetSyntax)

**first**: SET RESET

#### nonterminals [49]

**name**: FunctionSetResetClause

**line**: 2030

**role**: clause

**summary**: SET set_rest_more | VariableResetStmt; function/procedure option, so no transaction modes or SESSION CHARACTERISTICS.

**proposedSyntax**: SetResetClauseSyntax (SET action restricted to set_rest_more forms)

**first**: SET RESET

#### nonterminals [50]

**name**: VariableShowStmt

**line**: 2036

**role**: statement

**summary**: SHOW var_name | TIME ZONE | TRANSACTION ISOLATION LEVEL | SESSION AUTHORIZATION | ALL.

**proposedSyntax**: ShowStatementSyntax (ShowKeyword, ShowTargetSyntax: VariableNameSyntax | special keyword tokens | AllKeyword)

**first**: SHOW


### decisionPoints (26)

#### decisionPoints [1]

**nonterminal**: stmtmulti / stmt (EMPTY)

**line**: 970

**problem**:

stmt is nullable; statements are ';'-separated and each statement's end comes from its own grammar; tokens that start no statement.

**procedure**:

Loop: if tok in {';',EOF} -> EmptyStatement; else dispatch on tok (FIRST(stmt) + BEGIN_P/END_P at top level); no match -> syntax error at tok. After the statement and its action checks: ';' -> consume and repeat; EOF -> stop; any other token -> syntax error at tok. Bison first reduces empty stmt/opt_with_clause in state 0 but errors at the same token.

**lookahead**: LL(1)

##### examples (3)

- SELECT 1;;SELECT 2
- ; ;
- SELECT 1 SELECT 2 -> error at second SELECT

#### decisionPoints [2]

**nonterminal**: parse_toplevel

**line**: 923

**problem**: Start symbol is chosen by a synthetic MODE_* token, not by input text.

**procedure**:

Choose entry point from RawParseMode (no token test). In non-default modes parse Typename / PLpgSQL_Expr (may be completely empty) / PLAssignStmt, then require EOF; ';' or any extra token is a syntax error at that token. The first real token still passes the lookahead filter.

**lookahead**: none (mode)

##### examples (2)

- TYPE_NAME mode: int4[]
- PLPGSQL_ASSIGN2 mode: a.b := 1

#### decisionPoints [3]

**nonterminal**: stmt dispatch for this chunk's statements

**line**: 1000

**problem**: CREATE/ALTER/DROP/SET prefixes are shared with many statements.

**procedure**:

CREATE: ROLE -> CreateRoleStmt; GROUP_P -> CreateGroupStmt; SCHEMA -> CreateSchemaStmt; USER -> see CreateUserStmt rule. ALTER: ROLE|USER -> AlterRole* rule; GROUP_P -> AlterGroup rule. DROP: ROLE|USER|GROUP_P -> DropRoleStmt rule. SET -> VariableSetStmt/ConstraintsSetStmt rule. RESET -> VariableResetStmt; SHOW -> VariableShowStmt; CALL -> CallStmt.

**lookahead**: LL(2)

##### examples (2)

- CREATE GROUP g WITH USER a
- DROP GROUP IF EXISTS g

#### decisionPoints [4]

**nonterminal**: toplevel_stmt / routine_body_stmt use of stmt

**line**: 995

**problem**:

BEGIN_P/END_P start TransactionStmtLegacy only at top level; stmt is reused inside BEGIN ATOMIC where END_P ends the body.

**procedure**:

Top level: BEGIN_P/END_P -> TransactionStmtLegacy. Inside BEGIN ATOMIC: END_P ends the body; BEGIN_P is a syntax error at BEGIN; every routine_body_stmt (empty allowed) must be followed by ';', so a missing ';' before END is an error at END.

**lookahead**: LL(1)

##### examples (3)

- BEGIN; END
- CREATE FUNCTION f() RETURNS int BEGIN ATOMIC ; SELECT 1; END
- ... BEGIN ATOMIC SELECT 1 END -> error at END

#### decisionPoints [5]

**nonterminal**: CreateUserStmt vs CreateUserMappingStmt

**line**: 1372

**problem**: MAPPING is unreserved, so a role may be named mapping.

**procedure**:

After CREATE USER: if tok==MAPPING and tok2 in {FOR, IF_P} -> CreateUserMappingStmt; else RoleId (RoleId checks run immediately, before peeking further) + opt_with + OptRoleList. Peek tok2 only when tok==MAPPING.

**lookahead**: LL(2) after USER

##### examples (3)

- CREATE USER MAPPING IF NOT EXISTS FOR u SERVER s
- CREATE USER mapping LOGIN
- CREATE USER mapping garbage -> unrecognized role option "garbage"

#### decisionPoints [6]

**nonterminal**: AlterRoleStmt / AlterRoleSetStmt / RenameStmt / AlterUserMappingStmt

**line**: 1391

**problem**:

Shared prefix ALTER ROLE|USER RoleSpec. Bison state 1020/1042: RENAME reduces RoleId, SET/RESET reduce opt_in_database to empty, every other token (incl. errors) default-reduces opt_with to empty.

**procedure**:

After ALTER ROLE|USER: if USER and tok==MAPPING and tok2==FOR -> AlterUserMappingStmt. If tok==ALL -> consume; optional IN DATABASE name; then SET|RESET required (error at tok). Else RoleSpec (error at tok if not NonReservedWord/CURRENT_ROLE/CURRENT_USER/SESSION_USER; 'none' check fires here). Then: SET|RESET -> AlterRoleSetStmt; IN_P -> IN DATABASE name then SET|RESET; RENAME -> run RoleId check on the RoleSpec (42939) then RENAME TO RoleId; anything else -> AlterRoleStmt: optional WITH|WITH_LA, then AlterOptRoleElem while tok in {PASSWORD, ENCRYPTED, UNENCRYPTED, INHERIT, CONNECTION, VALID, USER, IDENT}; return on any other token.

**lookahead**: LL(2)

##### examples (3)

- ALTER ROLE r IN DATABASE d SET x = 1
- ALTER ROLE current_user RENAME TO x -> 42939
- ALTER ROLE current_user 1 -> syntax error at "1"

#### decisionPoints [7]

**nonterminal**: AlterGroupStmt vs RenameStmt (ALTER GROUP RoleId RENAME)

**line**: 1543

**problem**:

State 984 after ALTER GROUP RoleSpec has only shifts on ADD_P/DROP and the reduction RoleId->RoleSpec as $default, so RoleId's checks run on ANY other token, even EOF or an invalid token.

**procedure**:

After RoleSpec: ADD_P|DROP -> consume, require USER, role_list. Otherwise first apply RoleId check (public -> 'role name "public" is reserved', CURRENT_ROLE/CURRENT_USER/SESSION_USER -> '<X> cannot be used as a role name here', 42939 at RoleSpec), then require RENAME (syntax error at tok).

**lookahead**: LL(1)

##### examples (3)

- ALTER GROUP g ADD USER a, b
- ALTER GROUP public -> 42939
- ALTER GROUP g garbage -> syntax error at "garbage"

#### decisionPoints [8]

**nonterminal**: DropRoleStmt (+ DropUserMappingStmt)

**line**: 1466

**problem**: IF_P and MAPPING are unreserved and valid role names.

**procedure**:

After DROP ROLE|USER|GROUP: if USER and tok==MAPPING and tok2 in {FOR, IF_P} -> DropUserMappingStmt; else if tok==IF_P and tok2==EXISTS -> consume IF EXISTS; then role_list = RoleSpec (',' RoleSpec)*. Statement ends at the first non-',' token (CASCADE etc. is then a syntax error).

**lookahead**: LL(2)

##### examples (3)

- DROP ROLE if
- DROP USER IF EXISTS a, b
- DROP USER MAPPING IF EXISTS FOR u SERVER s

#### decisionPoints [9]

**nonterminal**: CreateSchemaStmt (opt_single_name)

**line**: 1567

**problem**:

IF_P is a ColId; name optional only when AUTHORIZATION follows; ColId then AUTHORIZATION vs element list (state 1125: AUTHORIZATION reduces opt_single_name, else empty OptSchemaEltList).

**procedure**:

After CREATE SCHEMA: if tok==IF_P and tok2==NOT -> consume IF NOT, require EXISTS. Then if tok==AUTHORIZATION -> no name; elif tok in ColId -> consume name; else syntax error at tok. If tok==AUTHORIZATION -> consume, RoleSpec. Then OptSchemaEltList.

**lookahead**: LL(2)

##### examples (3)

- CREATE SCHEMA if
- CREATE SCHEMA IF NOT EXISTS AUTHORIZATION joe
- CREATE SCHEMA authorization -> error at end of input

#### decisionPoints [10]

**nonterminal**: OptSchemaEltList / schema_stmt

**line**: 1624

**problem**:

Juxtaposed elements; restricted statement set; IF NOT EXISTS element check runs when the list ends (states 4633/5536 default-reduce CreateSchemaStmt on any non-CREATE/GRANT token).

**procedure**:

While tok in {CREATE, GRANT}: GRANT -> GrantStmt only (after privileges require ON, else error at tok); CREATE -> [OR REPLACE] [OptTemp] [UNIQUE] then TABLE -> CreateStmt (no AS form), INDEX -> IndexStmt, SEQUENCE -> CreateSeqStmt, [CONSTRAINT] TRIGGER -> CreateTrigStmt, [RECURSIVE] VIEW -> ViewStmt; other tokens -> syntax error there. On exit (any token), if IF NOT EXISTS and >=1 element -> 0A000 at first element before validating tok. Do not use top-level speculation (CreateStmt vs CreateAsStmt).

**lookahead**: LL(1) loop; element dispatch LL(<=4)

##### examples (3)

- CREATE SCHEMA s CREATE TABLE t (a int) CREATE VIEW v AS SELECT * FROM t
- CREATE SCHEMA s GRANT r TO u -> error at TO
- CREATE SCHEMA s CREATE TABLE t AS SELECT 1 -> error at AS

#### decisionPoints [11]

**nonterminal**: VariableSetStmt vs ConstraintsSetStmt; LOCAL/SESSION scope

**line**: 1656

**problem**: CONSTRAINTS, LOCAL, SESSION, CHARACTERISTICS are unreserved and can start var_name (state 42/855/859/1418).

**procedure**:

After statement-level SET, let V={TO,'=','.',FROM}. CONSTRAINTS: tok2 in V -> var_name, else ConstraintsSetStmt. LOCAL: tok2 in V -> var_name 'local', else consume as scope then set_rest. SESSION: tok2 in V -> var_name; tok2==AUTHORIZATION -> SESSION AUTHORIZATION (no scope); tok2==CHARACTERISTICS and tok3==AS -> SESSION CHARACTERISTICS (no scope); else consume SESSION as scope then set_rest. Otherwise set_rest. Scope is consumed at most once.

**lookahead**: LL(3)

##### examples (3)

- SET LOCAL TO 1 (variable local)
- SET SESSION CHARACTERISTICS TO 'x' (scope SESSION, variable characteristics)
- SET SESSION SESSION AUTHORIZATION joe

#### decisionPoints [12]

**nonterminal**: set_rest / set_rest_more keyword forms vs var_name

**line**: 1680

**problem**:

TRANSACTION, SESSION, TIME (col_name), CATALOG_P, SCHEMA, NAMES, ROLE, XML_P are also ColIds; Bison reduces them to var_name only on TO/'='/'.'/FROM.

**procedure**:

If tok2 in V={TO,'=','.',FROM} -> var_name path. Else TRANSACTION: SNAPSHOT -> snapshot form, otherwise transaction_mode_list (set_rest only; in set_rest_more-only contexts take var_name path). SESSION (not statement level): CHARACTERISTICS -> commit to SESSION CHARACTERISTICS AS TRANSACTION (set_rest only); AUTHORIZATION -> session authorization. TIME: ZONE -> zone_value. CATALOG_P/SCHEMA: SCONST -> literal form. NAMES: SCONST|DEFAULT -> encoding, else empty encoding. ROLE: NonReservedWord|SCONST -> value. XML_P: OPTION -> DOCUMENT|CONTENT. Unmatched -> var_name path (error at tok2).

**lookahead**: LL(2)

##### examples (3)

- SET SCHEMA 'a' vs SET schema TO a
- SET SCHEMA public -> error at "public"
- SET LOCAL SESSION CHARACTERISTICS TO 'x' -> error at TO

#### decisionPoints [13]

**nonterminal**: generic_set (value) / set_rest_more FROM CURRENT

**line**: 1706

**problem**: NULL/DEFAULT single-token forms vs value list; FROM CURRENT only outside ALTER SYSTEM.

**procedure**:

After var_name: TO|'=' then tok==NULL_P or DEFAULT -> single token (a following ',' is an error at ','); else var_value (',' var_value)*. FROM -> require CURRENT_P (set_rest_more contexts only; ALTER SYSTEM SET uses generic_set, so FROM is an error there).

**lookahead**: LL(1)

##### examples (3)

- SET x = a, 'b', 1.5, -2
- SET x TO DEFAULT
- SET x TO DEFAULT, 1 -> error at ','

#### decisionPoints [14]

**nonterminal**: var_value / opt_boolean_or_string / NumericOnly

**line**: 1886

**problem**: Word vs numeric; filtered *_LA tokens are not words.

**procedure**:

TRUE_P|FALSE_P|ON|NonReservedWord|SCONST -> word; ICONST|FCONST -> number; '+'|'-' -> require ICONST|FCONST next (error there); else syntax error at tok. FORMAT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, NOT_LA are never NonReservedWord.

**lookahead**: LL(1)

##### examples (3)

- SET x TO off
- SET x TO -1.5
- SET x TO format json -> error at "format"

#### decisionPoints [15]

**nonterminal**: zone_value + opt_interval

**line**: 1918

**problem**: INTERVAL variants; bare names only IDENT; optional interval fields with TO.

**procedure**:

SCONST|IDENT -> name. INTERVAL: tok2 SCONST -> consume, opt_interval (YEAR [TO MONTH] | MONTH | DAY [TO HOUR|MINUTE|interval_second] | HOUR [TO MINUTE|interval_second] | MINUTE [TO interval_second] | SECOND ['(' ICONST ')'] | empty), then run the interval check; tok2 '(' -> '(' ICONST ')' SCONST; else error at tok2. ICONST|FCONST|'+'|'-' -> NumericOnly; DEFAULT|LOCAL -> keyword; anything else -> syntax error at tok (state 1420 has no default reduction).

**lookahead**: LL(2)

##### examples (3)

- SET TIME ZONE INTERVAL '-08:00' HOUR TO MINUTE
- SET TIME ZONE INTERVAL(2) '1:00'
- SET TIME ZONE zone -> error at "zone"

#### decisionPoints [16]

**nonterminal**: opt_encoding

**line**: 1957

**problem**: Nullable after NAMES; NAMES itself may be a var_name.

**procedure**: After SET NAMES: tok in V -> var_name 'names'; SCONST|DEFAULT -> consume; else empty (return; caller validates tok).

**lookahead**: LL(1)

##### examples (3)

- SET NAMES
- SET NAMES 'UTF8'
- SET NAMES utf8 -> error at "utf8"

#### decisionPoints [17]

**nonterminal**: reset_rest / generic_reset / VariableShowStmt

**line**: 1972

**problem**: TIME, TRANSACTION, SESSION start special sequences or a var_name.

**procedure**:

After RESET or SHOW: TIME and tok2==ZONE -> TIME ZONE; TRANSACTION and tok2==ISOLATION -> TRANSACTION ISOLATION LEVEL (LEVEL required); SESSION and tok2==AUTHORIZATION -> SESSION AUTHORIZATION; ALL -> all; tok in ColId -> var_name ('.' ColId)*; else syntax error at tok.

**lookahead**: LL(2)

##### examples (3)

- RESET time.zone (variable)
- SHOW TRANSACTION ISOLATION LEVEL
- RESET session

#### decisionPoints [18]

**nonterminal**: SetResetClause / FunctionSetResetClause contexts

**line**: 2024

**problem**: Restricted SET actions per context; sibling statements share the SET prefix.

**procedure**:

SET|RESET chooses the branch. SetResetClause SET -> set_rest without scope (LOCAL/SESSION only as var_name starts; SESSION CHARACTERISTICS/AUTHORIZATION still allowed). FunctionSetResetClause SET -> set_rest_more only. ALTER FUNCTION/PROCEDURE/ROUTINE ... SET SCHEMA: tok2 SCONST -> SCHEMA Sconst, tok2 in V -> var_name, tok2 in ColId -> AlterObjectSchemaStmt. ALTER DATABASE d SET TABLESPACE: tok2 in ColId -> AlterDatabaseStmt, else var_name.

**lookahead**: LL(2)

##### examples (3)

- ALTER ROLE r SET LOCAL x = 1 -> error at "x"
- ALTER FUNCTION f() SET SCHEMA 'x'
- ALTER DATABASE d SET TABLESPACE ts

#### decisionPoints [19]

**nonterminal**: utility_option_elem / utility_option_arg

**line**: 1175

**problem**: Optional argument; option-name categories.

**procedure**:

Name: NonReservedWord | ANALYZE | ANALYSE | FORMAT_LA, else syntax error at tok. Arg: tok in {',', ')'} -> none; tok in FIRST(var_value) -> parse as var_value; else none (the list then fails at tok because it is not ',' or ')').

**lookahead**: LL(1)

##### examples (3)

- EXPLAIN (FORMAT JSON, ANALYZE) SELECT 1
- VACUUM (VERBOSE false, PARALLEL 2) t
- EXPLAIN (ANALYZE ALL) SELECT 1 -> error at ALL

#### decisionPoints [20]

**nonterminal**: opt_utility_option_list

**line**: 1159

**problem**: Presence decided by '('; CLUSTER also has its own '(' utility_option_list ')' qualified_name alternative.

**procedure**:

tok=='(' -> parse list. CLUSTER only: after '(' list ')', tok in ColId -> CLUSTER (opts) qualified_name cluster_index_specification; else it was opt_utility_option_list (state 1854).

**lookahead**: LL(1)

##### examples (3)

- CHECKPOINT
- REINDEX (VERBOSE) TABLE t
- CLUSTER (VERBOSE) t USING i

#### decisionPoints [21]

**nonterminal**: opt_with + OptRoleList / AlterOptRoleList / role_list

**line**: 1228

**problem**: Optional noise word; juxtaposed options; comma-separated role lists whose names may be option keywords.

**procedure**:

WITH|WITH_LA -> consume. Loop while tok in FIRST(elem) (CREATE adds SYSID ADMIN ROLE IN_P). PASSWORD -> SCONST|NULL_P; ENCRYPTED/UNENCRYPTED -> PASSWORD SCONST; CONNECTION LIMIT SignedIconst; VALID UNTIL SCONST; IN_P -> ROLE|GROUP_P. role_list: RoleSpec then while ',' RoleSpec (any NonReservedWord, incl. ROLE/ADMIN/PASSWORD). Run IDENT-option and UNENCRYPTED checks right after the element's last token.

**lookahead**: LL(1)

##### examples (3)

- CREATE ROLE r WITH
- CREATE ROLE r ADMIN a, ROLE b -> roles a, role; then b is an unrecognized option
- CREATE ROLE r WITH TIME -> error at TIME

#### decisionPoints [22]

**nonterminal**: opt_single_name / opt_concurrently in IndexStmt, REINDEX

**line**: 1133

**problem**: IF_P is a ColId; CONCURRENTLY is not.

**procedure**:

CREATE [UNIQUE] INDEX [CONCURRENTLY]: IF_P and tok2==NOT -> IF NOT EXISTS name; tok in ColId -> name; ON -> no name (state 3160). REINDEX SYSTEM|DATABASE [CONCURRENTLY] [ColId].

**lookahead**: LL(2)

##### examples (3)

- CREATE INDEX if ON t (a)
- CREATE INDEX CONCURRENTLY ON t (a)
- CREATE INDEX IF NOT EXISTS i ON t (a)

#### decisionPoints [23]

**nonterminal**: opt_qualified_name contexts

**line**: 1138

**problem**: Nullable any_name; IF_P ColId in CREATE STATISTICS; any_name followed by '(' in index_elem_options.

**procedure**:

CREATE STATISTICS: IF_P and tok2==NOT -> IF NOT EXISTS any_name; tok in ColId -> any_name; else empty ('(' or ON). index_elem_options: after any_name, '(' -> reloptions alternative, else plain opclass. part_elem: any_name or empty before ',' / ')'.

**lookahead**: LL(2)

##### examples (2)

- CREATE STATISTICS if ON a, b FROM t
- CREATE INDEX ON t (a text_ops (siglen=8))

#### decisionPoints [24]

**nonterminal**: opt_usingindex (REPACK)

**line**: 1148

**problem**: USING INDEX optionally followed by an index name in another alternative.

**procedure**:

After REPACK [opts] qualified_name [name_list] USING INDEX: tok in ColId -> 'USING INDEX name' alternative; else opt_usingindex (state 4089). REPACK [opts] USING INDEX without table takes no name.

**lookahead**: LL(1)

##### examples (2)

- REPACK t USING INDEX
- REPACK t USING INDEX i

#### decisionPoints [25]

**nonterminal**: CallStmt (func_name)

**line**: 1200

**problem**: Unqualified name must be type_function_name; qualified name must start with ColId.

**procedure**:

tok in ColId and tok2 in {'.','['} -> ColId indirection (check_func_name at the following token); else tok in type_function_name -> consume, require '('; else tok is col_name keyword -> consume, require '.'/'[' (error at tok2); else error at tok.

**lookahead**: LL(2)

##### examples (3)

- CALL coalesce(1) -> error at '('
- CALL left.x() -> error at '.'
- CALL s.p(1, b => 2)

#### decisionPoints [26]

**nonterminal**: iso_level

**line**: 1892

**problem**: READ prefix shared by two alternatives (and by READ ONLY/WRITE items after it).

**procedure**:

READ -> UNCOMMITTED|COMMITTED else error at tok2; REPEATABLE -> READ; SERIALIZABLE. After iso_level, another READ starts a new transaction mode item.

**lookahead**: LL(2)

##### examples (2)

- SET TRANSACTION ISOLATION LEVEL READ COMMITTED READ ONLY
- SET TRANSACTION ISOLATION LEVEL READ ONLY -> error at ONLY


### precedenceUses (5)

#### precedenceUses [1]

**line**: 1657

**rule**: VariableSetStmt: SET set_rest (also SetResetClause 2025, FunctionSetResetClause 2031)

**prec**: SET (%nonassoc, IDENT level, line 891-892)

**effect**:

None in this chunk. bison 3.8.2 --report=solved shows no precedence-resolved conflict for rules 0-278 or in any state whose kernel contains them; SET's precedence only matters for relation_expr_opt_alias.

#### precedenceUses [2]

**line**: 1229

**rule**: opt_with: WITH

**prec**: WITH (IDENT level, line 892)

**effect**: None: state 1650 is consistent; WITH_LA (no precedence) behaves identically.

#### precedenceUses [3]

**line**: 1293

**rule**: AlterOptRoleElem: IDENT; zone_value: IDENT (1923)

**prec**: IDENT (line 891)

**effect**: None: both reductions happen in consistent states.

#### precedenceUses [4]

**line**: 1160

**rule**: opt_utility_option_list: '(' utility_option_list ')'

**prec**: ')' (%left, line 902)

**effect**:

None: CLUSTER '(' list ')' qualified_name vs reduce is a plain LALR lookahead decision (state 1854: ColId shifts, $end/';' reduce).

#### precedenceUses [5]

**line**: 1878

**rule**: var_name: var_name '.' ColId; generic_set: var_name '=' ... (1717)

**prec**: '.' (%left, line 904); '=' (%nonassoc, line 840)

**effect**: None: '.' and '=' are only shifted after var_name; no conflicts. No %prec directives exist in lines 923-2074.


### actionChecks (10)

#### actionChecks [1]

**line**: 1270

**nonterminal**: AlterOptRoleElem

**message**: UNENCRYPTED PASSWORD is no longer supported

**sqlstate**: 0A000

**position**: @1 = start of UNENCRYPTED

**hint**: Remove UNENCRYPTED to store the password in encrypted form instead.

**condition**:

Alternative UNENCRYPTED PASSWORD Sconst (1268), always. Consistent state 5070: fires right after the string literal, before the next token is lexed. Reachable from CREATE ROLE/USER/GROUP and ALTER ROLE/USER option lists.

#### actionChecks [2]

**line**: 1333

**nonterminal**: AlterOptRoleElem

**message**: unrecognized role option "%s" (%s = IDENT value after identifier processing)

**sqlstate**: 42601

**position**: @1 = the IDENT token

**condition**:

IDENT (1293) whose value is not exactly superuser, nosuperuser, createrole, nocreaterole, replication, noreplication, createdb, nocreatedb, login, nologin, bypassrls, nobypassrls or noinherit (case-sensitive strcmp; unquoted identifiers are downcased, quoted keep case, U& decoded, truncated to 63 bytes). Fires immediately after the IDENT (consistent state 3772).

#### actionChecks [3]

**line**: 1598

**nonterminal**: CreateSchemaStmt

**message**: CREATE SCHEMA IF NOT EXISTS cannot include schema elements

**sqlstate**: 0A000

**position**: @9 = first token (CREATE/GRANT) of the first schema element

**condition**:

Form 1590 (IF NOT EXISTS [name] AUTHORIZATION RoleSpec) with at least one element. Fires when CreateSchemaStmt reduces: at the first token after the elements that is not CREATE/GRANT, via default reduction, so before any syntax error at that token.

#### actionChecks [4]

**line**: 1614

**nonterminal**: CreateSchemaStmt

**message**: CREATE SCHEMA IF NOT EXISTS cannot include schema elements

**sqlstate**: 0A000

**position**: @7 = first token of the first schema element

**condition**: Form 1606 (IF NOT EXISTS ColId) with at least one element; same timing as the 1598 check.

#### actionChecks [5]

**line**: 1795

**nonterminal**: set_rest_more

**message**: current database cannot be changed

**sqlstate**: 0A000

**position**: @2 = the string literal after CATALOG

**condition**:

CATALOG_P Sconst (1793), always. Consistent state 1405: fires before the next token is lexed. Reachable through SET [LOCAL|SESSION], SetResetClause and FunctionSetResetClause.

#### actionChecks [6]

**line**: 1936

**nonterminal**: zone_value

**message**: time zone interval must be HOUR or HOUR TO MINUTE

**sqlstate**: 42601

**position**: @3 = first token of opt_interval (e.g. DAY)

**condition**:

INTERVAL Sconst opt_interval (1927) with a non-empty qualifier whose mask has bits outside HOUR|MINUTE. Fails: YEAR, MONTH, DAY, SECOND[(p)], YEAR TO MONTH, DAY TO HOUR/MINUTE/SECOND, HOUR TO SECOND, MINUTE TO SECOND. Passes: no qualifier, HOUR, MINUTE, HOUR TO MINUTE. Fires after opt_interval ends (one lookahead token read to look for TO) and before the statement terminator is checked.

#### actionChecks [7]

**line**: 17771

**nonterminal**: RoleId (cross-chunk; reached from 1216, 1373, 1525 and RENAME forms)

**message**: role name "public" is reserved

**sqlstate**: 42939

**position**: @1 = the role name token

**condition**:

RoleSpec is the identifier public (quoted or not). Immediate in CREATE ROLE/USER/GROUP. In ALTER GROUP it fires on any token other than ADD/DROP. In ALTER ROLE/USER it fires only before RENAME.

#### actionChecks [8]

**line**: 17778

**nonterminal**: RoleId (cross-chunk)

**message**: %s cannot be used as a role name here (%s = SESSION_USER, CURRENT_USER or CURRENT_ROLE, lines 17778/17785/17792)

**sqlstate**: 42939

**position**: @1 = the keyword

**condition**: RoleSpec is the SESSION_USER, CURRENT_USER or CURRENT_ROLE keyword; same timing as the public check.

#### actionChecks [9]

**line**: 17817

**nonterminal**: RoleSpec (cross-chunk; used by AlterRoleStmt, AlterRoleSetStmt, AlterGroupStmt, CREATE SCHEMA AUTHORIZATION, role_list)

**message**: role name "none" is reserved

**sqlstate**: 42939

**position**: @1

**condition**: NonReservedWord value is none (keyword NONE or quoted "none"); fires as soon as the name is reduced (consistent states).

#### actionChecks [10]

**line**: 19228

**nonterminal**: func_name in CallStmt (check_func_name)

**message**: syntax error at or near "<lookahead>" (parser_yyerror("syntax error"))

**sqlstate**: 42601

**position**: lookahead token = token after the qualified name (normally '(')

**condition**: CALL target written as ColId indirection that contains a subscript or .* (e.g. CALL a[1]()).


### notices (0)


### crossRefs (134)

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

### tests (30)

#### tests [1]

**sql**: SELECT 1;;SELECT 2

**expect**: accept

**reason**: Empty statement between ';' separators is discarded (stmt EMPTY).

#### tests [2]

**sql**:

CREATE ROLE r WITH LOGIN NOSUPERUSER CONNECTION LIMIT -1 VALID UNTIL 'infinity' IN ROLE a, b ADMIN c SYSID 7 PASSWORD NULL

**expect**: accept

**reason**: Juxtaposed CREATE options; IDENT flags; SignedIconst; ADMIN after the comma-separated IN ROLE list starts a new option.

#### tests [3]

**sql**: CREATE ROLE r WITH TIME

**expect**: reject

**reason**:

WITH is filtered to WITH_LA, which opt_with accepts, so the error is 'syntax error at or near "TIME"' at position 20, not at WITH.

#### tests [4]

**sql**: CREATE ROLE r UNENCRYPTED PASSWORD 'x' garbage

**expect**: reject

**reason**:

0A000 'UNENCRYPTED PASSWORD is no longer supported' at position 15 with hint. The consistent-state reduction fires before 'garbage' is read.

#### tests [5]

**sql**: CREATE ROLE r "login" "LOGIN"

**expect**: reject

**reason**:

Quoted "login" matches the IDENT option list; "LOGIN" keeps its case and gives 42601 'unrecognized role option "LOGIN"' at position 23.

#### tests [6]

**sql**: CREATE ROLE r ADMIN a, ROLE b

**expect**: reject

**reason**:

ROLE after ',' is an unreserved role name inside role_list, so b starts a new option: 42601 'unrecognized role option "b"' at position 29.

#### tests [7]

**sql**: CREATE ROLE public

**expect**: reject

**reason**: RoleId check: 42939 'role name "public" is reserved' at position 13.

#### tests [8]

**sql**: CREATE USER mapping garbage

**expect**: reject

**reason**:

MAPPING is not followed by FOR/IF, so it is the role name; garbage is an IDENT option: 42601 'unrecognized role option "garbage"' at position 21.

#### tests [9]

**sql**: ALTER ROLE public

**expect**: accept

**reason**: ALTER ROLE takes RoleSpec; state 1020 default-reduces opt_with, so there is no RoleId check (contrast with ALTER GROUP).

#### tests [10]

**sql**: ALTER GROUP public

**expect**: reject

**reason**: State 984 default-reduces RoleId->RoleSpec at EOF: 42939 'role name "public" is reserved' at position 13.

#### tests [11]

**sql**: ALTER ROLE current_user 1

**expect**: reject

**reason**: No RoleId reduction except before RENAME, so the result is 'syntax error at or near "1"' at position 25.

#### tests [12]

**sql**: ALTER ROLE r SYSID 5

**expect**: reject

**reason**: SYSID is a CREATE-only option: 'syntax error at or near "SYSID"' at position 14.

#### tests [13]

**sql**: DROP ROLE IF EXISTS a CASCADE

**expect**: reject

**reason**: DropRoleStmt has no drop behavior: 'syntax error at or near "CASCADE"' at position 23.

#### tests [14]

**sql**: CREATE SCHEMA if

**expect**: accept

**reason**: IF not followed by NOT is an unreserved ColId, so the schema is named "if".

#### tests [15]

**sql**: CREATE SCHEMA IF NOT EXISTS s CREATE SEQUENCE q garbage

**expect**: reject

**reason**:

Default reductions complete the element list; the IF NOT EXISTS check gives 0A000 'CREATE SCHEMA IF NOT EXISTS cannot include schema elements' at position 31 before the syntax error at garbage.

#### tests [16]

**sql**: CREATE SCHEMA AUTHORIZATION joe CREATE TABLE t (a int) CREATE VIEW v AS SELECT * FROM t GRANT SELECT ON t TO u

**expect**: accept

**reason**: Name omitted with AUTHORIZATION; three juxtaposed elements; GRANT/CREATE cannot be bare aliases, so the view ends there.

#### tests [17]

**sql**: CREATE SCHEMA s GRANT r TO u

**expect**: reject

**reason**: Only GrantStmt (requires ON) is a schema element: 'syntax error at or near "TO"' at position 25.

#### tests [18]

**sql**: SET SESSION CHARACTERISTICS TO 'x'

**expect**: accept

**reason**:

CHARACTERISTICS is not followed by AS, so SESSION is the scope modifier and characteristics is the variable name (state 1418).

#### tests [19]

**sql**: SET LOCAL SESSION CHARACTERISTICS TO 'x'

**expect**: reject

**reason**:

After a scope modifier, SESSION CHARACTERISTICS commits to the AS form (state 2630): 'syntax error at or near "TO"' at position 35.

#### tests [20]

**sql**: SET TIME ZONE INTERVAL '1' DAY garbage

**expect**: reject

**reason**:

42601 'time zone interval must be HOUR or HOUR TO MINUTE' at position 28 (DAY). It fires on the default reduction before garbage is validated.

#### tests [21]

**sql**: SET TIME ZONE INTERVAL '-30' MINUTE

**expect**: accept

**reason**: The mask check allows MINUTE (bits within HOUR|MINUTE) despite the message wording.

#### tests [22]

**sql**: SET TIME ZONE zone

**expect**: reject

**reason**: zone_value accepts only IDENT, not keywords: 'syntax error at or near "zone"' at position 15.

#### tests [23]

**sql**: SET CATALOG 'db' garbage

**expect**: reject

**reason**: 0A000 'current database cannot be changed' at position 13, from a consistent-state reduction before garbage is read.

#### tests [24]

**sql**: SET SCHEMA public

**expect**: reject

**reason**:

SET SCHEMA needs a string literal; SCHEMA is reduced to var_name and then fails with 'syntax error at or near "public"' at position 12.

#### tests [25]

**sql**: SET x TO format json

**expect**: reject

**reason**: FORMAT before JSON becomes FORMAT_LA, which is not a NonReservedWord: 'syntax error at or near "format"' at position 10.

#### tests [26]

**sql**: EXPLAIN (FORMAT JSON, ANALYZE ALL) SELECT 1

**expect**: reject

**reason**:

FORMAT_LA is a valid option name; ALL (reserved) is not an argument, so the arg is empty and the list fails: 'syntax error at or near "ALL"' at position 31.

#### tests [27]

**sql**: CALL coalesce(1)

**expect**: reject

**reason**:

col_name keyword is a ColId but not a type_function_name, so a qualified name is required: 'syntax error at or near "("' at position 14.

#### tests [28]

**sql**: ALTER SYSTEM SET TIME ZONE 'UTC'

**expect**: reject

**reason**: ALTER SYSTEM uses generic_set only, so TIME is a var_name: 'syntax error at or near "ZONE"' at position 23.

#### tests [29]

**sql**: SET ROLE FROM CURRENT

**expect**: accept

**reason**: ROLE followed by FROM is reduced to var_name, giving var_name FROM CURRENT_P.

#### tests [30]

**sql**: ALTER ROLE r SET LOCAL x = 1

**expect**: reject

**reason**: SetResetClause has no LOCAL/SESSION scope, so LOCAL is the variable name: 'syntax error at or near "x"' at position 24.


### notes (15)

- I checked the LR claims by running GNU Bison 3.8.2 on REL_19 gram.y (report to stdout only, no files written). Key states: 0, 42, 702, 855-862, 984, 1020/1042, 1123/1125, 1405, 1410/1418/2630, 1420, 1470, 2952, 3116/3117, 3772, 4633, 5070. No precedence-resolved conflict involves this chunk, and there are no %prec directives in it.
- Action-check timing. Bison reduces a consistent state without reading the next token. In every other state it takes the $default reduction on any token it cannot shift, including invalid ones. So these checks fire right after their last token, before the next token is lexed, and beat any syntax or lexer error in it: UNENCRYPTED PASSWORD, unrecognized role option, SET CATALOG, and RoleId/RoleSpec in CREATE ROLE/USER/GROUP. The zone_value interval check and the CREATE SCHEMA IF NOT EXISTS check fire after one more token is lexed but before that token is validated. RD rule: run a check as soon as its construct ends, before validating the follow token. Lex lazily: never peek past a construct whose check has not run yet (e.g. do not peek past the role name in CREATE USER unless that name is MAPPING).
- Lookahead-filter interactions. opt_with must accept WITH_LA, and utility_option_name must accept FORMAT_LA. FORMAT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and NOT_LA belong to no keyword category. So 'format json', 'nulls first/last', 'with time/ordinality' and 'without time' fail at the first word wherever ColId, NonReservedWord or var_value is expected. Filter peeks (after NOT/WITH/WITHOUT/NULLS/FORMAT/UIDENT/USCONST) can surface lexer errors earlier, exactly as in PostgreSQL.
- Role options. INHERIT is the only keyword option. SUPERUSER, LOGIN, CREATEDB, CREATEROLE, REPLICATION, BYPASSRLS, their NO* forms and NOINHERIT are plain IDENTs, compared by exact string after identifier processing: "login" and U&"login" work, "LOGIN" fails. Unreserved keywords (ROLE, ADMIN, PASSWORD, INHERIT...) are never options in IDENT position, but they are valid role names after ',' in role_list.
- Role names. RoleId (CREATE ROLE/USER/GROUP, RENAME) rejects public, CURRENT_ROLE, CURRENT_USER and SESSION_USER. RoleSpec rejects none everywhere. Both raise 42939 at the name, and both compare the processed identifier, so quoted "public"/"none" also count. PUBLIC is not a keyword; NONE is a col_name keyword. CREATE-only options (SYSID, ADMIN, ROLE, IN ROLE, IN GROUP) are syntax errors at that keyword in ALTER ROLE/USER. Empty option lists are valid (CREATE ROLE r WITH). DROP ROLE has no CASCADE/RESTRICT.
- SET contexts. Statement-level SET is [LOCAL|SESSION] set_rest. SetResetClause (ALTER ROLE/USER/DATABASE) is set_rest without a scope modifier. FunctionSetResetClause is set_rest_more only, with no TRANSACTION modes or SESSION CHARACTERISTICS. ALTER SYSTEM allows only generic_set/generic_reset: no FROM CURRENT, no TIME ZONE/NAMES/SCHEMA forms. LALR merges these contexts' follow sets (e.g. state 834 lookaheads include function options), but error tokens are unchanged.
- Special SET forms. SCHEMA and CATALOG require a string literal. NAMES takes a string, DEFAULT or nothing (nothing means DEFAULT). ROLE takes NonReservedWord or a string, so DEFAULT and current_user are errors. SESSION AUTHORIZATION also takes DEFAULT. zone_value bare names must be IDENT; keyword names such as zone, json, true or on are errors.
- CREATE SCHEMA. Elements are juxtaposed with no ';'. They are limited to CreateStmt (no CREATE TABLE AS), IndexStmt, CreateSeqStmt, CreateTrigStmt, GrantStmt (requires ON) and ViewStmt (no MATERIALIZED). Use committed productions here, not the top-level speculation between CreateStmt and CreateAsStmt (e.g. CREATE SCHEMA s CREATE TABLE t (a) AS ... fails at ')'). Elements can emit OptTemp's WARNING 'GLOBAL is deprecated in temporary table creation' (gram.y 3835/3842, outside this chunk).
- stmt is reused by routine_body_stmt (BEGIN ATOMIC ... END). There each stmt, including an empty one, must be followed by ';', END_P ends the body, and the BEGIN/END legacy forms are not available.
- RawStmt bookkeeping, if mirrored: stmt_location is the first token of each non-empty statement. stmt_len is the offset of the next ';' minus that start, set only once (later ';' of ';;' change nothing). The last statement keeps len 0, meaning 'to end of input'. CST: keep ';' as separators and use zero-width EmptyStatementSyntax for empty slots so every token has exactly one parent.
- Non-default parse modes: MODE_* tokens are synthetic (location 0, never lexed). The rest of the input must be exactly the selected construct followed by EOF.
- Integer literals that overflow int32 are lexed as FCONST. So CONNECTION LIMIT, SYSID and INTERVAL(p) reject them at that token (CONNECTION LIMIT -2147483648 fails at 2147483648), while NumericOnly (SET values, utility option args) accepts them.
- IF and MAPPING are unreserved. IF NOT EXISTS / IF EXISTS are recognized only when IF is followed by NOT/EXISTS, and USER MAPPING only when MAPPING is followed by FOR (or IF for CREATE/DROP). Otherwise they are object or role names (CREATE SCHEMA if, DROP ROLE if, CREATE INDEX if ON ..., CREATE STATISTICS if ...).
- No WARNING/NOTICE ereports exist in lines 923-2074. The only notice reachable through this chunk's tokens comes from the lexer: identifiers of 64+ bytes produce NOTICE 42622 'identifier "%s" will be truncated to "%.*s"' (scansup.c). The truncated value is what the role-option and RoleSpec comparisons see.
- The relayed note that libreadline-dev and pkg-config are available was not acted on, because the computed task was read-only. Bison 3.8.2 is installed in WSL (Ubuntu-26.04) but no built PostgreSQL 19 was found, so the test expectations come from grammar and state analysis, not from execution.
