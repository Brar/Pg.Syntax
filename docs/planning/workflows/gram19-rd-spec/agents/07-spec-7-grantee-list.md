# gram19-rd-spec / spec 7: grantee_list…

> Verbatim rendering of agent `aeae512db7ac9676a` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`07-spec-7-grantee-list.json`](07-spec-7-grantee-list.json). Review fixes from later agents are NOT applied here.

### nonterminals (67)

#### nonterminals [1]

**name**: grantee_list

**line**: 8123

**role**: list

**summary**: Comma-separated grantees used by object GRANT/REVOKE (chunk 6) and ALTER DEFAULT PRIVILEGES actions.

**proposedSyntax**: SeparatedSyntaxList<GranteeSyntax>

**first**: GROUP_P | NonReservedWord (IDENT, unreserved, col_name, type_func_name kw) | CURRENT_ROLE | CURRENT_USER | SESSION_USER

#### nonterminals [2]

**name**: grantee

**line**: 8128

**role**: name

**summary**: RoleSpec, optionally preceded by the noise keyword GROUP.

**proposedSyntax**: GranteeSyntax (GroupKeyword?, RoleSpecSyntax Role)

**first**: GROUP_P | FIRST(RoleSpec)

#### nonterminals [3]

**name**: opt_grant_grant_option

**line**: 8134

**role**: clause

**summary**: Optional WITH GRANT OPTION.

**proposedSyntax**: WithGrantOptionClauseSyntax (optional child)

**first**: WITH (raw kind; WITH_LA never matches) | empty

#### nonterminals [4]

**name**: GrantRoleStmt

**line**: 8145

**role**: statement

**summary**: GRANT role names (parsed as privilege_list) TO role_list [WITH option list] [GRANTED BY RoleSpec].

**proposedSyntax**: GrantRoleStatementSyntax

**first**: GRANT

#### nonterminals [5]

**name**: RevokeRoleStmt

**line**: 8170

**role**: statement

**summary**: REVOKE [ColId OPTION FOR] roles FROM role_list [GRANTED BY RoleSpec] [CASCADE|RESTRICT].

**proposedSyntax**: RevokeRoleStatementSyntax (+ RevokeRoleOptionForClauseSyntax: ColId OPTION FOR)

**first**: REVOKE

#### nonterminals [6]

**name**: grant_role_opt_list

**line**: 8200

**role**: list

**summary**: Comma-separated role-grant options after WITH.

**proposedSyntax**: SeparatedSyntaxList<GrantRoleOptionSyntax>

**first**: ColLabel

#### nonterminals [7]

**name**: grant_role_opt

**line**: 8205

**role**: option

**summary**: Option name (any ColLabel, reserved keywords included) followed by OPTION, TRUE or FALSE.

**proposedSyntax**: GrantRoleOptionSyntax (NameToken, ValueToken)

**first**: IDENT | any keyword token (never *_LA kinds)

#### nonterminals [8]

**name**: grant_role_opt_value

**line**: 8212

**role**: option

**summary**: OPTION (means true), TRUE or FALSE.

**proposedSyntax**: token

**first**: OPTION | TRUE_P | FALSE_P

#### nonterminals [9]

**name**: opt_granted_by

**line**: 8218

**role**: clause

**summary**: Optional GRANTED BY RoleSpec.

**proposedSyntax**: GrantedByClauseSyntax (optional child)

**first**: GRANTED | empty

#### nonterminals [10]

**name**: AlterDefaultPrivilegesStmt

**line**: 8228

**role**: statement

**summary**: ALTER DEFAULT PRIVILEGES, zero or more IN SCHEMA/FOR ROLE/FOR USER options, then one GRANT or REVOKE action.

**proposedSyntax**: AlterDefaultPrivilegesStatementSyntax

**first**: ALTER (then DEFAULT PRIVILEGES)

#### nonterminals [11]

**name**: DefACLOptionList

**line**: 8239

**role**: list

**summary**: Possibly empty sequence of DefACLOption, any order, repeats allowed, no separators.

**proposedSyntax**: SyntaxList<DefaultPrivilegesOptionSyntax>

**first**: IN_P | FOR | empty

#### nonterminals [12]

**name**: DefACLOption

**line**: 8244

**role**: option

**summary**: IN SCHEMA name_list | FOR ROLE role_list | FOR USER role_list.

**proposedSyntax**: DefaultPrivilegesOptionSyntax (closed: DefaultPrivilegesInSchemaOptionSyntax, DefaultPrivilegesForRoleOptionSyntax)

**first**: IN_P | FOR

#### nonterminals [13]

**name**: DefACLAction

**line**: 8263

**role**: clause

**summary**:

GRANT privileges ON target TO grantees [WITH GRANT OPTION] | REVOKE [GRANT OPTION FOR] privileges ON target FROM grantees [behavior].

**proposedSyntax**: DefaultPrivilegesActionSyntax (closed: DefaultPrivilegesGrantActionSyntax, DefaultPrivilegesRevokeActionSyntax)

**first**: GRANT | REVOKE

#### nonterminals [14]

**name**: defacl_privilege_target

**line**: 8310

**role**: keyword-category

**summary**: Plural object-class keywords TABLES, FUNCTIONS, ROUTINES, SEQUENCES, TYPES, SCHEMAS, LARGE OBJECTS.

**proposedSyntax**: DefaultPrivilegesObjectTypeSyntax (1 or 2 keyword tokens)

**first**: TABLES | FUNCTIONS | ROUTINES | SEQUENCES | TYPES_P | SCHEMAS | LARGE_P

#### nonterminals [15]

**name**: IndexStmt

**line**: 8329

**role**: statement

**summary**:

CREATE [UNIQUE] INDEX [CONCURRENTLY] [[IF NOT EXISTS] name] ON relation_expr [USING am] (elems) then fixed-order optional tail clauses.

**proposedSyntax**: CreateIndexStatementSyntax

**first**: CREATE (then UNIQUE | INDEX)

#### nonterminals [16]

**name**: opt_unique

**line**: 8395

**role**: option

**summary**: Optional UNIQUE keyword.

**proposedSyntax**: token

**first**: UNIQUE | empty

#### nonterminals [17]

**name**: access_method_clause

**line**: 8400

**role**: clause

**summary**: Optional USING access-method name.

**proposedSyntax**: AccessMethodClauseSyntax (USING, name)

**first**: USING | empty

#### nonterminals [18]

**name**: index_params

**line**: 8405

**role**: list

**summary**: Comma-separated index elements; also used by ON CONFLICT inference (opt_conf_expr 12619).

**proposedSyntax**: SeparatedSyntaxList<IndexElementSyntax>

**first**: FIRST(index_elem)

#### nonterminals [19]

**name**: index_elem_options

**line**: 8410

**role**: clause

**summary**: [COLLATE any_name] [opclass any_name [reloptions]] [ASC|DESC] [NULLS FIRST|LAST]; reloptions only after an opclass.

**proposedSyntax**: inline in IndexElementSyntax (CollateClauseSyntax?, IndexOperatorClassSyntax?, OrderingToken?, NullsOrderingSyntax?)

**first**: COLLATE | ColId (incl. NULLS_P) | ASC | DESC | NULLS_LA | empty

#### nonterminals [20]

**name**: index_elem

**line**: 8444

**role**: other

**summary**:

Bare ColId column, windowless function call (func_expr_windowless), or parenthesized a_expr, each followed by index_elem_options.

**proposedSyntax**:

IndexElementSyntax (Target closed: IndexColumnTargetSyntax | IndexFunctionTargetSyntax | IndexExpressionTargetSyntax with own parens)

**first**:

'(' | ColId | type_func_name kw | reserved func starters CAST CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG

#### nonterminals [21]

**name**: opt_include

**line**: 8464

**role**: clause

**summary**: Optional INCLUDE ( index_elem, ... ).

**proposedSyntax**: IndexIncludeClauseSyntax

**first**: INCLUDE | empty

#### nonterminals [22]

**name**: index_including_params

**line**: 8468

**role**: list

**summary**: Full index_elem list inside INCLUDE; grammar accepts opclass/ordering there (rejected later).

**proposedSyntax**: SeparatedSyntaxList<IndexElementSyntax>

**first**: FIRST(index_elem)

#### nonterminals [23]

**name**: opt_collate

**line**: 8472

**role**: clause

**summary**: Optional COLLATE any_name; also used by part_elem.

**proposedSyntax**: CollateClauseSyntax (COLLATE, QualifiedNameSyntax)

**first**: COLLATE | empty

#### nonterminals [24]

**name**: opt_asc_desc

**line**: 8477

**role**: option

**summary**: ASC, DESC or empty; shared with sortby.

**proposedSyntax**: token

**first**: ASC | DESC | empty

#### nonterminals [25]

**name**: opt_nulls_order

**line**: 8482

**role**: option

**summary**: NULLS FIRST | NULLS LAST (filtered NULLS_LA) | empty; shared with sortby.

**proposedSyntax**: NullsOrderingSyntax (NullsKeyword, FirstOrLastKeyword)

**first**: NULLS_LA | empty

#### nonterminals [26]

**name**: CreateFunctionStmt

**line**: 8499

**role**: statement

**summary**:

CREATE [OR REPLACE] FUNCTION|PROCEDURE name(params) [RETURNS type | RETURNS TABLE(cols)] options* [SQL body]; all tail parts optional.

**proposedSyntax**: CreateFunctionStatementSyntax (+ ReturnsClauseSyntax closed: ReturnsTypeClauseSyntax | ReturnsTableClauseSyntax)

**first**: CREATE

#### nonterminals [27]

**name**: opt_or_replace

**line**: 8559

**role**: option

**summary**: Optional OR REPLACE; shared with LANGUAGE, TRIGGER, AGGREGATE, TRANSFORM, RULE statements.

**proposedSyntax**: OrReplaceClauseSyntax (OR, REPLACE)

**first**: OR | empty

#### nonterminals [28]

**name**: func_args

**line**: 8564

**role**: clause

**summary**: Parenthesized parameter list without defaults; may be empty ().

**proposedSyntax**: FunctionParameterListSyntax

**first**: '('

#### nonterminals [29]

**name**: func_args_list

**line**: 8568

**role**: list

**summary**: Comma-separated func_arg.

**proposedSyntax**: SeparatedSyntaxList<FunctionParameterSyntax>

**first**: FIRST(func_arg)

#### nonterminals [30]

**name**: function_with_argtypes_list

**line**: 8573

**role**: list

**summary**: Comma-separated function signatures (DROP FUNCTION, GRANT ON FUNCTION, ...).

**proposedSyntax**: SeparatedSyntaxList<FunctionSignatureSyntax>

**first**: IDENT | unreserved | col_name | type_func_name

#### nonterminals [31]

**name**: function_with_argtypes

**line**: 8579

**role**: name

**summary**: func_name func_args, or a bare name without parens (args unspecified); qualified bare names pass check_func_name.

**proposedSyntax**: FunctionSignatureSyntax (QualifiedNameSyntax Name, FunctionParameterListSyntax? Parameters)

**first**: IDENT | unreserved | col_name | type_func_name

#### nonterminals [32]

**name**: func_args_with_defaults

**line**: 8625

**role**: clause

**summary**: Parenthesized parameter list allowing DEFAULT/= defaults (CREATE FUNCTION/PROCEDURE only); may be empty.

**proposedSyntax**: FunctionParameterListSyntax

**first**: '('

#### nonterminals [33]

**name**: func_args_with_defaults_list

**line**: 8630

**role**: list

**summary**: Comma-separated func_arg_with_default.

**proposedSyntax**: SeparatedSyntaxList<FunctionParameterSyntax>

**first**: FIRST(func_arg)

#### nonterminals [34]

**name**: func_arg

**line**: 8646

**role**: other

**summary**: Parameter: [mode] [name] type or name mode type; name is type_function_name, mode arg_class.

**proposedSyntax**: FunctionParameterSyntax (ModeKeyword?, SecondModeKeyword?, NameToken?, TypeNameSyntax, ParameterDefaultSyntax?)

**first**:

IN_P OUT_P INOUT VARIADIC | IDENT unreserved type_func_name | SETOF | BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR

#### nonterminals [35]

**name**: arg_class

**line**: 8705

**role**: option

**summary**: Parameter mode IN, OUT, INOUT, IN OUT (=INOUT) or VARIADIC.

**proposedSyntax**: inline in FunctionParameterSyntax (ModeKeyword, SecondModeKeyword for IN OUT)

**first**: IN_P | OUT_P | INOUT | VARIADIC

#### nonterminals [36]

**name**: param_name

**line**: 8715

**role**: name

**summary**: Parameter or TABLE column name; type_function_name only (col_name keywords excluded).

**proposedSyntax**: token

**first**: IDENT | unreserved | type_func_name

#### nonterminals [37]

**name**: func_return

**line**: 8718

**role**: type

**summary**: Function result type; just func_type.

**proposedSyntax**: inline in ReturnsTypeClauseSyntax (TypeNameSyntax)

**first**: FIRST(func_type)

#### nonterminals [38]

**name**: func_type

**line**: 8734

**role**: type

**summary**: Typename, or [SETOF] type_function_name attrs %TYPE column-type reference (needs at least one attr).

**proposedSyntax**: TypeNameSyntax (closed hierarchy incl. PercentTypeNameSyntax: Setof?, name parts, '%', TYPE)

**first**: SETOF | IDENT unreserved type_func_name | col_name type keywords (INT_P, TIME, JSON, ...)

#### nonterminals [39]

**name**: func_arg_with_default

**line**: 8750

**role**: other

**summary**: func_arg optionally followed by DEFAULT a_expr or = a_expr.

**proposedSyntax**: FunctionParameterSyntax with ParameterDefaultSyntax (DEFAULT|'=' token, ExpressionSyntax)

**first**: FIRST(func_arg)

#### nonterminals [40]

**name**: aggr_arg

**line**: 8768

**role**: other

**summary**: func_arg restricted (by action) to default, IN or VARIADIC mode.

**proposedSyntax**: FunctionParameterSyntax

**first**: FIRST(func_arg)

#### nonterminals [41]

**name**: aggr_args

**line**: 8810

**role**: clause

**summary**: (*) | (args) | (ORDER BY args) | (args ORDER BY args); empty () not allowed.

**proposedSyntax**: AggregateArgumentListSyntax (OpenParen, StarToken? | Direct list?, OrderKeyword?, ByKeyword?, Ordered list?, CloseParen)

**first**: '('

#### nonterminals [42]

**name**: aggr_args_list

**line**: 8829

**role**: list

**summary**: Comma-separated aggr_arg.

**proposedSyntax**: SeparatedSyntaxList<FunctionParameterSyntax>

**first**: FIRST(func_arg)

#### nonterminals [43]

**name**: aggregate_with_argtypes

**line**: 8834

**role**: name

**summary**: func_name followed by mandatory aggr_args.

**proposedSyntax**: AggregateSignatureSyntax (QualifiedNameSyntax, AggregateArgumentListSyntax)

**first**: IDENT | unreserved | type_func_name | col_name (only when qualified)

#### nonterminals [44]

**name**: aggregate_with_argtypes_list

**line**: 8846

**role**: list

**summary**: Comma-separated aggregate signatures.

**proposedSyntax**: SeparatedSyntaxList<AggregateSignatureSyntax>

**first**: FIRST(aggregate_with_argtypes)

#### nonterminals [45]

**name**: opt_createfunc_opt_list

**line**: 8852

**role**: list

**summary**: Zero or more createfunc_opt_item without separators.

**proposedSyntax**: SyntaxList<FunctionOptionSyntax> (may be empty)

**first**: FIRST(createfunc_opt_item) | empty

#### nonterminals [46]

**name**: createfunc_opt_list

**line**: 8857

**role**: list

**summary**: One or more createfunc_opt_item.

**proposedSyntax**: SyntaxList<FunctionOptionSyntax>

**first**:

AS LANGUAGE TRANSFORM WINDOW CALLED RETURNS STRICT_P IMMUTABLE STABLE VOLATILE EXTERNAL SECURITY LEAKPROOF NOT COST ROWS SUPPORT SET RESET PARALLEL

#### nonterminals [47]

**name**: common_func_opt_item

**line**: 8866

**role**: option

**summary**:

Options shared by CREATE/ALTER FUNCTION: null-input behavior, volatility, security, leakproof, cost, rows, support, SET/RESET, parallel.

**proposedSyntax**:

FunctionOptionSyntax subclasses (NullInputOption, VolatilityOption, SecurityOption, LeakproofOption, CostOption, RowsOption, SupportOption, SetResetOption, ParallelOption)

**first**: CALLED RETURNS STRICT_P IMMUTABLE STABLE VOLATILE EXTERNAL SECURITY LEAKPROOF NOT COST ROWS SUPPORT SET RESET PARALLEL

#### nonterminals [48]

**name**: createfunc_opt_item

**line**: 8938

**role**: option

**summary**: AS func_as | LANGUAGE name-or-string | TRANSFORM type list | WINDOW | common_func_opt_item.

**proposedSyntax**:

FunctionOptionSyntax subclasses (AsFunctionOptionSyntax, LanguageFunctionOptionSyntax, TransformFunctionOptionSyntax, WindowFunctionOptionSyntax + common)

**first**: AS | LANGUAGE | TRANSFORM | WINDOW | FIRST(common_func_opt_item)

#### nonterminals [49]

**name**: func_as

**line**: 8961

**role**: other

**summary**: One string (definition) or two comma-separated strings (object file, link symbol).

**proposedSyntax**: inline in AsFunctionOptionSyntax (StringToken, CommaToken?, SymbolStringToken?)

**first**: SCONST (incl. filtered USCONST)

#### nonterminals [50]

**name**: ReturnStmt

**line**: 8968

**role**: statement

**summary**: RETURN a_expr; only valid as SQL-standard function body or inside BEGIN ATOMIC.

**proposedSyntax**: ReturnStatementSyntax

**first**: RETURN

#### nonterminals [51]

**name**: opt_routine_body

**line**: 8977

**role**: clause

**summary**: SQL-standard body: RETURN a_expr | BEGIN ATOMIC statements END | empty.

**proposedSyntax**: RoutineBodySyntax (closed: ReturnRoutineBodySyntax wrapping ReturnStatementSyntax, AtomicRoutineBodySyntax)

**first**: RETURN | BEGIN_P | empty

#### nonterminals [52]

**name**: routine_body_stmt_list

**line**: 8998

**role**: list

**summary**: Statements inside BEGIN ATOMIC, each terminated by ';'; empty statements allowed and dropped.

**proposedSyntax**: SyntaxList<RoutineBodyStatementSyntax> (StatementSyntax? Statement, SemicolonToken)

**first**: FIRST(stmt) | RETURN | ';' | empty

#### nonterminals [53]

**name**: routine_body_stmt

**line**: 9013

**role**: other

**summary**: Any stmt (BEGIN/END legacy transaction statements excluded) or ReturnStmt; may be empty.

**proposedSyntax**: inline in RoutineBodyStatementSyntax (StatementSyntax?)

**first**: FIRST(stmt) | RETURN | empty

#### nonterminals [54]

**name**: transform_type_list

**line**: 9018

**role**: list

**summary**: FOR TYPE Typename, repeated with commas (each element repeats FOR TYPE).

**proposedSyntax**: SeparatedSyntaxList<TransformForTypeSyntax>

**first**: FOR

#### nonterminals [55]

**name**: opt_definition

**line**: 9023

**role**: clause

**summary**: Optional WITH (def_list); used by constraints, publications, subscriptions, not by CREATE FUNCTION.

**proposedSyntax**: WithDefinitionClauseSyntax (WITH, DefinitionListSyntax)

**first**: WITH | empty

#### nonterminals [56]

**name**: table_func_column

**line**: 9028

**role**: other

**summary**: RETURNS TABLE column: param_name func_type (mode TABLE).

**proposedSyntax**: TableFunctionColumnSyntax (NameToken, TypeNameSyntax)

**first**: IDENT | unreserved | type_func_name

#### nonterminals [57]

**name**: table_func_column_list

**line**: 9041

**role**: list

**summary**: Comma-separated table_func_column.

**proposedSyntax**: SeparatedSyntaxList<TableFunctionColumnSyntax>

**first**: IDENT | unreserved | type_func_name

#### nonterminals [58]

**name**: AlterFunctionStmt

**line**: 9060

**role**: statement

**summary**: ALTER FUNCTION|PROCEDURE|ROUTINE signature, one or more common options, optional ignored RESTRICT.

**proposedSyntax**:

AlterFunctionStatementSyntax (ObjectKindKeyword, FunctionSignatureSyntax, SyntaxList<FunctionOptionSyntax>, RestrictKeyword?)

**first**: ALTER

#### nonterminals [59]

**name**: alterfunc_opt_list

**line**: 9090

**role**: list

**summary**: One or more common_func_opt_item.

**proposedSyntax**: SyntaxList<FunctionOptionSyntax> (non-empty)

**first**: FIRST(common_func_opt_item)

#### nonterminals [60]

**name**: opt_restrict

**line**: 9097

**role**: option

**summary**: Optional RESTRICT, ignored (SQL compliance).

**proposedSyntax**: token

**first**: RESTRICT | empty

#### nonterminals [61]

**name**: RemoveFuncStmt

**line**: 9115

**role**: statement

**summary**: DROP FUNCTION|PROCEDURE|ROUTINE [IF EXISTS] signature list [CASCADE|RESTRICT].

**proposedSyntax**:

DropFunctionStatementSyntax (ObjectKindKeyword, IfExistsClauseSyntax?, SeparatedSyntaxList<FunctionSignatureSyntax>, BehaviorToken?)

**first**: DROP

#### nonterminals [62]

**name**: RemoveAggrStmt

**line**: 9184

**role**: statement

**summary**: DROP AGGREGATE [IF EXISTS] aggregate signature list [CASCADE|RESTRICT].

**proposedSyntax**: DropAggregateStatementSyntax

**first**: DROP

#### nonterminals [63]

**name**: RemoveOperStmt

**line**: 9209

**role**: statement

**summary**: DROP OPERATOR [IF EXISTS] operator signature list [CASCADE|RESTRICT].

**proposedSyntax**: DropOperatorStatementSyntax

**first**: DROP

#### nonterminals [64]

**name**: oper_argtypes

**line**: 9234

**role**: clause

**summary**: (left, right) operand types, NONE for a missing side; a single type raises missing argument.

**proposedSyntax**:

OperatorArgumentTypesSyntax (OpenParen, Left: TypeNameSyntax|NONE token, Comma, Right: TypeNameSyntax|NONE token, CloseParen)

**first**: '('

#### nonterminals [65]

**name**: any_operator

**line**: 9251

**role**: name

**summary**: Optionally schema-qualified operator name: (ColId '.')* all_Op.

**proposedSyntax**: QualifiedOperatorNameSyntax (SyntaxList<OperatorQualifierSyntax: ColId, Dot>, OperatorToken)

**first**: Op | '+' '-' '*' '/' '%' '^' '<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS | ColId

#### nonterminals [66]

**name**: operator_with_argtypes_list

**line**: 9258

**role**: list

**summary**: Comma-separated operator signatures.

**proposedSyntax**: SeparatedSyntaxList<OperatorSignatureSyntax>

**first**: FIRST(any_operator)

#### nonterminals [67]

**name**: operator_with_argtypes

**line**: 9264

**role**: name

**summary**: any_operator followed by oper_argtypes.

**proposedSyntax**: OperatorSignatureSyntax (QualifiedOperatorNameSyntax, OperatorArgumentTypesSyntax)

**first**: FIRST(any_operator)


### decisionPoints (29)

#### decisionPoints [1]

**nonterminal**: GrantRoleStmt vs GrantStmt(7774)

**line**: 8145

**problem**:

Both start GRANT privilege_list; Bison decides only at the token after the list (state 814: TO shifts GrantRoleStmt, ',' continues the list, default reduces to privileges for ON).

**procedure**:

After GRANT: if tok==ALL parse ALL [PRIVILEGES] ['(' columnList ')'] and require ON (GrantStmt). Else loop privilege: SELECT|REFERENCES|CREATE ['(' columnList ')']; ALTER with peek==SYSTEM_P -> 'alter system'; other ColId ['(' columnList ')']; continue on ','. Then TO -> GrantRoleStmt, ON -> GrantStmt, anything else -> syntax error at tok.

**lookahead**: 1 token after the list; 2 tokens for ALTER SYSTEM

##### examples (3)

- GRANT SELECT (c) TO r  -- GrantRoleStmt, accepted by raw parser
- GRANT ALL TO r  -- syntax error at "TO"
- GRANT ALTER SYSTEM, alter TO r  -- accepted

#### decisionPoints [2]

**nonterminal**: RevokeRoleStmt vs RevokeStmt(7791)

**line**: 8170

**problem**:

REVOKE ColId may start privilege_list or the 'ColId OPTION FOR' form (state 844: OPTION shifts, '(' starts a column list, default reduces privilege). REVOKE GRANT OPTION FOR belongs only to RevokeStmt.

**procedure**:

After REVOKE: if tok==GRANT -> RevokeStmt: GRANT OPTION FOR privileges ON ... (FROM instead of ON is an error). Else if tok in ColId and peek(1)==OPTION -> RevokeRoleStmt alt2: ColId OPTION FOR privilege_list FROM role_list [GRANTED BY RoleSpec] [CASCADE|RESTRICT]. Else parse privileges as for GRANT; ON -> RevokeStmt; FROM (privilege_list form only) -> RevokeRoleStmt alt1; else error at tok.

**lookahead**: 2 tokens (ColId, OPTION)

##### examples (3)

- REVOKE option OPTION FOR r FROM u  -- ColId 'option', accepted
- REVOKE GRANT OPTION FOR r FROM u  -- syntax error at "FROM"
- REVOKE ALL FROM x  -- syntax error at "FROM"

#### decisionPoints [3]

**nonterminal**: GrantRoleStmt (WITH / GRANTED tail)

**line**: 8157

**problem**:

After role_list: WITH starts grant_role_opt_list, GRANTED starts opt_granted_by. WITH followed by TIME/ORDINALITY arrives as WITH_LA and matches nothing.

**procedure**:

After role_list: if tok==WITH (raw kind) parse grant_role_opt (',' grant_role_opt)* then optional GRANTED BY RoleSpec; else if tok==GRANTED parse GRANTED BY RoleSpec; then statement end. WITH_LA or a second WITH -> syntax error at that token.

**lookahead**: 1 (filtered kinds)

##### examples (3)

- GRANT a TO b WITH ADMIN OPTION, INHERIT FALSE GRANTED BY c
- GRANT a TO b WITH ordinality TRUE  -- syntax error at "WITH"
- GRANT r TO u WITH ADMIN OPTION GRANTED BY v WITH INHERIT TRUE  -- error at second WITH

#### decisionPoints [4]

**nonterminal**: grant_role_opt

**line**: 8205

**problem**:

Option name is ColLabel: IDENT or any keyword including reserved ones (GRANT, ON, ...); filtered *_LA kinds are not keywords.

**procedure**:

Accept tok if IDENT or any keyword kind of the four categories; NOT_LA/NULLS_LA/WITH_LA/WITHOUT_LA/FORMAT_LA -> syntax error at that token. Then require OPTION|TRUE_P|FALSE_P else error at tok.

**lookahead**: 1 (after filter)

##### examples (3)

- GRANT r TO u WITH GRANT OPTION  -- accepted, role option 'grant'
- GRANT a TO b WITH ADMIN OPTION, nulls first TRUE  -- error at "nulls" (NULLS_LA)
- GRANT a TO b WITH ADMIN 1  -- error at "1"

#### decisionPoints [5]

**nonterminal**: DefACLOptionList

**line**: 8239

**problem**: Left-recursive possibly-empty option list terminated by DefACLAction; lists inside options continue only on ','.

**procedure**:

Loop: IN_P -> require SCHEMA, name_list; FOR -> require ROLE|USER, role_list; GRANT|REVOKE -> stop and parse DefACLAction; anything else -> syntax error at tok.

**lookahead**: 1

##### examples (3)

- ALTER DEFAULT PRIVILEGES FOR ROLE a, b IN SCHEMA s FOR USER c GRANT SELECT ON TABLES TO u
- ALTER DEFAULT PRIVILEGES IN s GRANT SELECT ON TABLES TO u  -- error at "s"
- ALTER DEFAULT PRIVILEGES  -- error at end of input

#### decisionPoints [6]

**nonterminal**: DefACLAction

**line**: 8278

**problem**:

REVOKE [GRANT OPTION FOR]; unlike role REVOKE there is no 'ColId OPTION FOR' form, and no GRANTED BY anywhere; targets are plural keywords.

**procedure**:

GRANT privileges ON target TO grantee_list [WITH GRANT OPTION]. REVOKE: if tok==GRANT -> GRANT OPTION FOR privileges; else privileges; then ON target FROM grantee_list [CASCADE|RESTRICT]. target: TABLES|FUNCTIONS|ROUTINES|SEQUENCES|TYPES|SCHEMAS|LARGE OBJECTS.

**lookahead**: 1

##### examples (3)

- ALTER DEFAULT PRIVILEGES REVOKE GRANT OPTION FOR ALL PRIVILEGES ON LARGE OBJECTS FROM u CASCADE
- ALTER DEFAULT PRIVILEGES REVOKE admin OPTION FOR SELECT ON TABLES FROM u  -- error at "OPTION"
- ALTER DEFAULT PRIVILEGES GRANT SELECT ON LARGE OBJECT TO u  -- error at "OBJECT"

#### decisionPoints [7]

**nonterminal**: IndexStmt (name / IF NOT EXISTS)

**line**: 8361

**problem**:

IF_P is unreserved, so it can be the index name; Bison shifts NOT (state 3160) else reduces IF to ColId (only ON may follow).

**procedure**:

After INDEX: optional CONCURRENTLY (type_func_name kw, never a name). If tok==IF_P and peek(1)==NOT (raw NOT; NOT_LA does not count) -> IF NOT EXISTS then required name (ColId). Else if tok in ColId -> name. Then require ON.

**lookahead**: 2

##### examples (3)

- CREATE INDEX if ON t (a)  -- index named if
- CREATE INDEX IF NOT EXISTS ON t (a)  -- error at "ON"
- CREATE INDEX concurrently concurrently ON t (a)  -- error at second "concurrently"

#### decisionPoints [8]

**nonterminal**: index_elem

**line**: 8444

**problem**:

ColId column vs func_expr_windowless (function name may be IDENT/unreserved, qualified ColId, type_func_name kw, or a special keyword) vs '(' a_expr ')'.

**procedure**:

tok=='(' -> '(' a_expr ')' (parens owned by the element). tok IDENT/unreserved: peek in {'(', '.', '['} -> func_expr_windowless (qualified func_name must then see '('), else column. tok col_name kw: if it is COALESCE EXTRACT GREATEST LEAST NULLIF NORMALIZE OVERLAY POSITION SUBSTRING TREAT TRIM XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON JSON_ARRAY JSON_OBJECT JSON_SCALAR JSON_SERIALIZE JSON_QUERY JSON_EXISTS JSON_VALUE MERGE_ACTION JSON_ARRAYAGG JSON_OBJECTAGG and peek=='(' -> that construct; peek in {'.','['} -> qualified func_name; else column. tok type_func_name kw: COLLATION+FOR -> COLLATION FOR(..); CURRENT_SCHEMA not followed by '(' -> SQL value function; else func_application (requires '('). Reserved starters CAST, CURRENT_DATE/TIME/TIMESTAMP, LOCALTIME[STAMP], CURRENT_ROLE/USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG -> func_expr_common_subexpr. Else error at tok.

**lookahead**: 2 + keyword category

##### examples (3)

- CREATE INDEX ON t (t.a)  -- error at ")"
- CREATE INDEX ON t (coalesce, coalesce(a, b), int, left(a, 2), current_schema)  -- accepted
- CREATE INDEX ON t (row(a, b))  -- error at "("

#### decisionPoints [9]

**nonterminal**: index_elem_options

**line**: 8424

**problem**:

Optional opclass; alternative with reloptions decided only after any_name by '('; unreserved keywords (NULLS_P, FIRST_P, FILTER, OVER...) are valid opclass names.

**procedure**:

Optional COLLATE any_name. If tok in ColId (NULLS_P yes, NULLS_LA no) -> any_name opclass; then if tok=='(' -> reloptions. Then optional ASC|DESC, then optional NULLS_LA (FIRST_P|LAST_P). A '(' without a preceding opclass is a syntax error at '('.

**lookahead**: 1 (after filter)

##### examples (3)

- CREATE INDEX ON t (a nulls, b first)  -- opclasses nulls, first
- CREATE INDEX ON t (a COLLATE "C" (x=1))  -- error at "("
- CREATE INDEX ON t (f(a) FILTER (WHERE true))  -- FILTER opclass, error at "true"

#### decisionPoints [10]

**nonterminal**: IndexStmt (tail clauses)

**line**: 8331

**problem**: Optional clauses in fixed order; NULLS FIRST after ')' is NULLS_LA and cannot start opt_unique_null_treatment.

**procedure**:

After ')': [INCLUDE '(' index_elem list ')'] [NULLS_P [NOT] DISTINCT] [WITH reloptions] [TABLESPACE name] [WHERE a_expr], each at most once in this order, then statement end.

**lookahead**: 1

##### examples (3)

- CREATE INDEX ON t (a) NULLS FIRST  -- error at "NULLS"
- CREATE INDEX ON t (a) WHERE a > 0 TABLESPACE x  -- error at "TABLESPACE"
- CREATE INDEX ON t (a) INCLUDE (b) WITH (x=1) NULLS DISTINCT  -- error at "NULLS"

#### decisionPoints [11]

**nonterminal**: CreateFunctionStmt (RETURNS)

**line**: 8499

**problem**:

RETURNS after the parameter list starts func_return, RETURNS TABLE, or the option RETURNS NULL ON NULL INPUT (state 4007).

**procedure**:

FUNCTION only: if tok==RETURNS: peek(1)==TABLE -> RETURNS TABLE '(' table_func_column_list ')'; peek(1)==NULL_P -> no return clause (option loop consumes it); else RETURNS func_type (error at peek(1) if it starts no type). PROCEDURE: no return clause; RETURNS only as the option. After the first option, RETURNS is always the option.

**lookahead**: 2

##### examples (3)

- CREATE FUNCTION f() RETURNS NULL ON NULL INPUT LANGUAGE sql AS 'select 1'
- CREATE PROCEDURE p() RETURNS int AS ''  -- error at "int"
- CREATE FUNCTION f() RETURNS NULL ON NULL INPUT RETURNS int  -- error at "int"

#### decisionPoints [12]

**nonterminal**: func_name (17639) in CreateFunctionStmt / aggregate_with_argtypes

**line**: 8500

**problem**:

func_name = type_function_name | ColId indirection: col_name keywords only with indirection, type_func_name keywords never qualified.

**procedure**:

tok IDENT/unreserved: peek in {'.','['} -> ColId indirection else single name. col_name kw: indirection required (else error at the next token). type_func_name kw: single name. After an indirection containing '.*' or a subscript: 'syntax error' at the current token (the one after the indirection, normally '(').

**lookahead**: 2

##### examples (3)

- CREATE FUNCTION coalesce(int) RETURNS int AS ''  -- error at "("
- CREATE FUNCTION public.coalesce(int) RETURNS int AS ''  -- accepted
- CREATE FUNCTION a.* () RETURNS int  -- syntax error at "(" (check_func_name)

#### decisionPoints [13]

**nonterminal**: func_arg

**line**: 8646

**problem**:

A leading type_function_name may be the parameter name or the start of the type (state 2771: param_name reduce on FIRST(func_type) or arg_class tokens, GenericType otherwise).

**procedure**:

If tok in {IN_P,OUT_P,INOUT,VARIADIC}: arg_class; then if tok in type_function_name and peek(1) in FIRST(func_type) -> name; then func_type. Else if tok in type_function_name: peek(1) in {IN_P,OUT_P,INOUT,VARIADIC} -> name, arg_class, func_type; peek(1) in FIRST(func_type) -> name, func_type; else func_type from tok. Else func_type. FIRST(func_type) = IDENT, unreserved, type_func_name, SETOF, BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR (DOUBLE_P is unreserved).

**lookahead**: 2

##### examples (3)

- CREATE FUNCTION f(double int, double double precision)  -- params named double
- CREATE FUNCTION f(double precision precision)  -- error at second "precision"
- CREATE FUNCTION f(a = 1)  -- unnamed param of type a with default 1

#### decisionPoints [14]

**nonterminal**: arg_class

**line**: 8708

**problem**: IN_P followed by OUT_P forms one mode (INOUT).

**procedure**:

After IN_P, if tok==OUT_P consume it into the same mode. Another mode keyword afterwards is an error (OUT_P/INOUT are col_name, IN_P/VARIADIC reserved: never names or types).

**lookahead**: 1

##### examples (2)

- CREATE FUNCTION f(a in out int)
- CREATE FUNCTION f(in out out int)  -- error at second "out"

#### decisionPoints [15]

**nonterminal**: func_type

**line**: 8735

**problem**: type_function_name attrs is shared by GenericType and the %TYPE form; '%' decides; %TYPE requires at least one attr.

**procedure**:

Optional SETOF. If tok in type_function_name and peek(1)=='.': consume name and ('.' ColLabel)+; if tok=='%' -> require TYPE_P (PercentTypeName, no array bounds after); else continue GenericType (opt_type_modifiers, array bounds/ARRAY). Otherwise parse Typename.

**lookahead**: 2

##### examples (3)

- CREATE FUNCTION f(setof a.b%type) RETURNS setof a.b%type
- CREATE FUNCTION f(x%type)  -- error at "%"
- CREATE FUNCTION f(a.b%rowtype)  -- error at "rowtype"

#### decisionPoints [16]

**nonterminal**: function_with_argtypes

**line**: 8579

**problem**:

Four alternatives (name+args, bare type_func_name kw, bare ColId, ColId indirection); Bison decides by the token after the name (state 1591).

**procedure**:

tok type_func_name kw: consume; '(' -> func_args else bare. tok ColId: consume; if tok in {'.','['} -> indirection, run check_func_name (syntax error at current token if '.*'/subscript present), then '(' -> func_args else bare; else if tok=='(' and first token is IDENT/unreserved -> func_args; else bare (a col_name kw followed by '(' leaves '(' to the caller -> error there). Else error at tok.

**lookahead**: 2

##### examples (3)

- DROP FUNCTION coalesce(int)  -- error at "("
- ALTER FUNCTION left.x STABLE  -- error at "."
- ALTER ROUTINE a.b[1] STRICT  -- syntax error at "STRICT"

#### decisionPoints [17]

**nonterminal**: func_arg_with_default

**line**: 8750

**problem**: Defaults exist only in func_args_with_defaults (CREATE FUNCTION/PROCEDURE).

**procedure**:

After func_arg in a with-defaults list: DEFAULT or '=' -> a_expr. In func_args (DROP/ALTER/GRANT/COMMENT ...) the list continues only with ',' or ')'.

**lookahead**: 1

##### examples (2)

- CREATE FUNCTION f(a int = 1, b int DEFAULT 2)
- DROP FUNCTION f(int = 1)  -- error at "="

#### decisionPoints [18]

**nonterminal**: aggr_args

**line**: 8810

**problem**: Four alternatives after '('; ORDER BY may appear first or after direct args; no empty list.

**procedure**:

'(' then: '*' -> ')'; ORDER -> BY aggr_args_list ')'; else aggr_args_list then ORDER BY aggr_args_list ')' or ')'. Run the aggr_arg check as each arg completes, makeOrderedSetArgs right after the final ')'.

**lookahead**: 1

##### examples (3)

- DROP AGGREGATE IF EXISTS a(*), b(ORDER BY int), c(int, text ORDER BY int)
- DROP AGGREGATE a()  -- error at ")"
- DROP AGGREGATE a  -- error at end of input

#### decisionPoints [19]

**nonterminal**: opt_createfunc_opt_list / opt_routine_body

**line**: 8852

**problem**: Option list (no separators, empty allowed) followed by an optional body; options may not follow the body.

**procedure**:

Loop while tok in {AS LANGUAGE TRANSFORM WINDOW CALLED RETURNS STRICT_P IMMUTABLE STABLE VOLATILE EXTERNAL SECURITY LEAKPROOF NOT COST ROWS SUPPORT SET RESET PARALLEL} (NOT as raw kind followed by LEAKPROOF; RETURNS must be followed by NULL). Then RETURN -> ReturnStmt; BEGIN_P -> require ATOMIC; else no body. ALTER FUNCTION uses the same loop restricted to common items, minimum one.

**lookahead**: 1

##### examples (3)

- CREATE FUNCTION f() RETURNS int RETURN 1 IMMUTABLE  -- error at "IMMUTABLE"
- CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN END  -- error at "END"
- CREATE FUNCTION f() RETURNS int WITH (isStrict)  -- error at "WITH"

#### decisionPoints [20]

**nonterminal**: routine_body_stmt_list

**line**: 8998

**problem**:

List terminated by END_P; every element needs ';'; empty statements allowed; END is a bare column label so a missing ';' after SELECT swallows END.

**procedure**:

Loop until tok==END_P: tok==';' -> empty statement; tok==RETURN -> ReturnStmt; else stmt (TransactionStmtLegacy BEGIN/END excluded); then require ';' (error at the token found instead).

**lookahead**: 1

##### examples (3)

- CREATE FUNCTION f() BEGIN ATOMIC ; ; SELECT 1; RETURN 2; END  -- accepted
- CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1 END  -- error at end of input
- CREATE PROCEDURE p() BEGIN ATOMIC BEGIN; END  -- error at second "BEGIN"

#### decisionPoints [21]

**nonterminal**: AlterFunctionStmt vs RenameStmt/AlterOwnerStmt/AlterObjectSchemaStmt/AlterObjectDependsStmt

**line**: 9060

**problem**:

Shared prefix ALTER FUNCTION|PROCEDURE|ROUTINE function_with_argtypes; SET SCHEMA is shared with FunctionSetResetClause 'SET SCHEMA Sconst' and generic SET schema = ... (state 2845).

**procedure**:

After the signature: RENAME -> RenameStmt; OWNER -> AlterOwnerStmt; NO|DEPENDS -> AlterObjectDependsStmt; SET with peek(1)==SCHEMA: peek(2)==SCONST or in {TO,'=','.',FROM} -> option; peek(2) in ColId -> AlterObjectSchemaStmt; otherwise treat as option (error at peek(2)). Else >=1 common_func_opt_item (error at tok if none), then optional RESTRICT. After the first option SET SCHEMA is always the option form.

**lookahead**: 3

##### examples (3)

- ALTER FUNCTION f() SET SCHEMA 'x'  -- option (search_path)
- ALTER FUNCTION f() SET SCHEMA x  -- AlterObjectSchemaStmt
- ALTER FUNCTION f() IMMUTABLE SET SCHEMA x  -- error at "x"

#### decisionPoints [22]

**nonterminal**: opt_restrict

**line**: 9097

**problem**: RESTRICT may also be the ColId value of PARALLEL; at least one option must precede opt_restrict.

**procedure**: PARALLEL consumes exactly one ColId (RESTRICT allowed); after the option loop, optional RESTRICT, then statement end.

**lookahead**: 1

##### examples (2)

- ALTER PROCEDURE p PARALLEL restrict RESTRICT  -- accepted
- ALTER FUNCTION f() RESTRICT  -- error at "RESTRICT"

#### decisionPoints [23]

**nonterminal**: RemoveFuncStmt / RemoveAggrStmt / RemoveOperStmt

**line**: 9115

**problem**: IF_P is unreserved: IF EXISTS vs an object/schema named if (state 1174).

**procedure**:

After DROP FUNCTION|PROCEDURE|ROUTINE|AGGREGATE|OPERATOR: if tok==IF_P and peek(1)==EXISTS -> IF EXISTS; else IF starts the first name.

**lookahead**: 2

##### examples (3)

- DROP FUNCTION if  -- function named if
- DROP FUNCTION if exists  -- error at end of input
- DROP OPERATOR if.+(int,int)  -- schema if

#### decisionPoints [24]

**nonterminal**: RemoveOperStmt vs DropOpClassStmt(6928)/DropOpFamilyStmt(6953)

**line**: 9209

**problem**: CLASS and FAMILY are unreserved and may be an operator's schema (state 1182: '.' reduces to ColId).

**procedure**:

After DROP OPERATOR: if tok in {CLASS,FAMILY} and peek(1) != '.' -> DROP OPERATOR CLASS/FAMILY [IF EXISTS] any_name USING name ...; else IF EXISTS check, then operator_with_argtypes_list.

**lookahead**: 2

##### examples (2)

- DROP OPERATOR CLASS c USING btree
- DROP OPERATOR class.+(int, int)  -- operator in schema class

#### decisionPoints [25]

**nonterminal**: oper_argtypes

**line**: 9234

**problem**: NONE vs Typename on either side; single-argument form is grammatical but raises an error in its action.

**procedure**:

'(' then: tok==NONE -> ',' Typename ')'; else Typename, then ')' -> raise 'missing argument' immediately (position of ')'), or ',' then NONE or Typename then ')'.

**lookahead**: 1

##### examples (3)

- DROP OPERATOR +(int) garbage  -- missing argument at ")"
- DROP OPERATOR +(NONE)  -- syntax error at ")"
- DROP OPERATOR +(NONE, NONE)  -- syntax error at second "NONE"

#### decisionPoints [26]

**nonterminal**: any_operator

**line**: 9251

**problem**: Right-recursive qualified operator; ColId qualifiers must each be followed by '.'.

**procedure**:

While tok in ColId: consume, require '.'; then require all_Op: Op or one of '+' '-' '*' '/' '%' '^' '<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS (EQUALS_GREATER, COLON_EQUALS, TYPECAST are not operators here).

**lookahead**: 1

##### examples (2)

- DROP OPERATOR a.b.<=(x, y)
- DROP OPERATOR => (int, int)  -- error at "=>"

#### decisionPoints [27]

**nonterminal**: table_func_column / param_name

**line**: 9028

**problem**:

param_name is type_function_name: col_name keywords cannot be parameter or TABLE column names; if they start a type they are taken as the type.

**procedure**:

At a name position require IDENT|unreserved|type_func_name; a col_name kw there is either a type start (func_arg only; error then lands on the next token) or an immediate syntax error.

**lookahead**: 1

##### examples (3)

- CREATE FUNCTION f() RETURNS TABLE (position int) AS 'x'  -- error at "position"
- CREATE FUNCTION f(time int)  -- error at "int"
- CREATE FUNCTION f() RETURNS TABLE (left int, double double precision) AS 'x'  -- accepted

#### decisionPoints [28]

**nonterminal**: opt_or_replace / CREATE dispatch

**line**: 8559

**problem**:

CREATE [OR REPLACE] is shared by FUNCTION, PROCEDURE, AGGREGATE, LANGUAGE, TRANSFORM, TRIGGER, RULE; UNIQUE/INDEX only start IndexStmt and do not take OR REPLACE.

**procedure**:

After CREATE: OR -> require REPLACE, then dispatch on next token (FUNCTION|PROCEDURE -> CreateFunctionStmt). UNIQUE|INDEX directly after CREATE -> IndexStmt.

**lookahead**: 1-2

##### examples (2)

- CREATE OR REPLACE PROCEDURE p() LANGUAGE sql AS ''
- CREATE OR REPLACE UNIQUE INDEX ON t (a)  -- error at "UNIQUE"

#### decisionPoints [29]

**nonterminal**: aggr_args vs old_aggr_definition (DefineStmt 6456/6468)

**line**: 8810

**problem**: CREATE AGGREGATE name '(' starts either aggr_args or old-style (IDENT = def_arg, ...).

**procedure**:

After CREATE [OR REPLACE] AGGREGATE func_name '(' : tok==IDENT and peek(1)=='=' -> old_aggr_definition; else aggr_args followed by definition.

**lookahead**: 2

##### examples (2)

- CREATE AGGREGATE a (basetype = int, sfunc = f, stype = int)
- CREATE AGGREGATE a (x int) (sfunc = f, stype = int)


### precedenceUses (0)


### actionChecks (10)

#### actionChecks [1]

**line**: 8773

**nonterminal**: aggr_arg

**message**: aggregates cannot have output arguments

**sqlstate**: 0A000

**position**: @1 = first token of the func_arg (parameter name if written first, else the mode keyword)

**condition**:

func_arg mode is OUT, INOUT or IN OUT. Fires as soon as the argument is complete (consistent state 2764), before any syntax error at the following token; earlier arguments first.

#### actionChecks [2]

**line**: 8825

**nonterminal**: aggr_args -> makeOrderedSetArgs (19292)

**message**:

an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type

**sqlstate**: 0A000

**position**: firsto->location = @1 of the first ORDER BY argument

**condition**:

Form '(' args ORDER BY args ')' whose last direct arg is VARIADIC, and (ordered list length != 1 or first ordered arg not VARIADIC or !equal() of the TypeNames). Fires right after the closing ')' (state 5394, no lookahead read); aggr_arg checks run earlier.

#### actionChecks [3]

**line**: 8522

**nonterminal**: CreateFunctionStmt (RETURNS TABLE) -> mergeTableFuncParameters (19587)

**message**: OUT and INOUT arguments aren't allowed in TABLE functions

**sqlstate**: 42601

**position**: @1 of the first parameter whose mode is OUT, INOUT or IN OUT

**condition**:

RETURNS TABLE alternative only. Fires when the whole statement reduces: after options/body have ended, before the statement terminator or a trailing invalid token is checked; syntax errors inside the statement come first.

#### actionChecks [4]

**line**: 8614

**nonterminal**: function_with_argtypes (ColId indirection) -> check_func_name (19221)

**message**: syntax error at or near "%s" | syntax error at end of input (parser_yyerror("syntax error"))

**sqlstate**: 42601

**position**: current lookahead = first token after the indirection (always fetched in state 1591)

**condition**: Bare qualified name whose indirection contains '.*' or a subscript [..] / [..:..].

#### actionChecks [5]

**line**: 9237

**nonterminal**: oper_argtypes

**message**: missing argument

**sqlstate**: 42601

**position**: @3 = the closing ')'

**condition**:

'(' Typename ')' with a single type; fires immediately after ')' (consistent state 3744), whatever follows. Shared by DROP/ALTER/COMMENT ON OPERATOR and opclass items.

**hint**: Use NONE to denote the missing argument of a unary operator.

#### actionChecks [6]

**line**: 17643

**nonterminal**:

func_name (cross, reached from CreateFunctionStmt, function_with_argtypes alt 1, aggregate_with_argtypes) -> check_func_name

**message**: syntax error at or near "%s"

**sqlstate**: 42601

**position**: lookahead token after the indirection (normally '(')

**condition**: Qualified function name with '.*' or a subscript, e.g. CREATE FUNCTION a.* () -> at "(".

#### actionChecks [7]

**line**: 17815

**nonterminal**: RoleSpec (cross, via grantee, role_list, opt_granted_by, DefACLOption)

**message**: role name "none" is reserved

**sqlstate**: 42939

**position**: @1 (the role token)

**condition**:

NonReservedWord whose value is 'none' (keyword NONE or quoted "none"); fires immediately after that token. 'public' maps to ROLESPEC_PUBLIC without error.

#### actionChecks [8]

**line**: 19699

**nonterminal**: qualified_name in IndexStmt relation_expr -> makeRangeVarFromQualifiedName (cross)

**message**: improper qualified name (too many dotted names): %s

**sqlstate**: 42601

**position**: @1 of the qualified_name

**condition**:

ON a.b.c.d (4+ parts). If the indirection contains '.*' or subscripts, check_qualified_name instead raises 'syntax error' at the lookahead token.

#### actionChecks [9]

**line**: 1795

**nonterminal**: set_rest_more CATALOG_P Sconst (cross, via common_func_opt_item -> FunctionSetResetClause)

**message**: current database cannot be changed

**sqlstate**: 0A000

**position**: @2 (the string constant)

**condition**: Function option SET CATALOG 'x' in CREATE or ALTER FUNCTION.

#### actionChecks [10]

**line**: 14909

**nonterminal**: opt_float (cross, via func_type/Typename/func_return/table_func_column)

**message**: precision for type float must be at least 1 bit | precision for type float must be less than 54 bits

**sqlstate**: 22023

**position**: @2 (the Iconst)

**condition**: FLOAT(p) with p < 1 or p > 53 in any parameter, return or column type.


### notices (0)


### crossRefs (39)

- RoleSpec (17800)
- role_list (17842)
- privilege_list (7860) / privilege (7864) / opt_column_list (4496)
- privileges (7836)
- GrantStmt (7774) / RevokeStmt (7791): share the GRANT/REVOKE prefix
- opt_drop_behavior (1153)
- name_list (17618)
- name (17625)
- ColId (17930)
- ColLabel (17953)
- NonReservedWord (17944, via RoleSpec)
- type_function_name (17937)
- type_func_name_keyword (18407)
- opt_concurrently (1143)
- opt_single_name (1133)
- relation_expr (14192) / qualified_name (17607)
- opt_unique_null_treatment (4150)
- opt_reloptions (3143)
- reloptions (3139)
- OptTableSpace (4760)
- where_clause (14344)
- opt_qualified_name (1138)
- any_name (7206)
- attrs (7210)
- func_expr_windowless (16074) / func_application (15928) / func_expr_common_subexpr (16083) / json_aggregate_func (17491)
- a_expr (15215)
- func_name (17639)
- indirection (17270)
- Typename (14729)
- NumericOnly (5155)
- FunctionSetResetClause (2030) / set_rest_more (1767) / VariableResetStmt (1968)
- NonReservedWord_or_Sconst (1963)
- Sconst (17751)
- stmt (1000)
- definition (6624)
- all_Op (16938) / MathOp (16942)
- DropOpClassStmt (6928) / DropOpFamilyStmt (6953): share DROP OPERATOR prefix
- RenameStmt (9591) / AlterObjectDependsStmt (10124) / AlterObjectSchemaStmt (10248) / AlterOwnerStmt (10578): share ALTER FUNCTION|PROCEDURE|ROUTINE prefix
- DefineStmt (6456/6468): CREATE AGGREGATE uses aggr_args vs old_aggr_definition

### tests (30)

#### tests [1]

**sql**: GRANT admin_role, SELECT (c) TO u1, CURRENT_USER WITH ADMIN OPTION, INHERIT FALSE, SET TRUE GRANTED BY CURRENT_ROLE

**expect**: accept

**reason**: GrantRoleStmt: privilege_list items (including SELECT (c)) are role names; ColLabel options including SET; GRANTED BY.

#### tests [2]

**sql**: GRANT a TO b WITH ordinality TRUE

**expect**: reject

**reason**: WITH before ORDINALITY is filtered to WITH_LA: syntax error at or near "WITH", position 14.

#### tests [3]

**sql**: GRANT r TO u WITH GRANT OPTION

**expect**: accept

**reason**: Raw parser: GrantRoleStmt with role option 'grant' (ColLabel incl. reserved); only execution rejects it.

#### tests [4]

**sql**: GRANT ALL TO r

**expect**: reject

**reason**: ALL forms exist only in GrantStmt, which needs ON: syntax error at or near "TO", position 11.

#### tests [5]

**sql**: REVOKE GRANT OPTION FOR r FROM u

**expect**: reject

**reason**: GRANT OPTION FOR exists only in RevokeStmt (needs ON): syntax error at or near "FROM", position 27.

#### tests [6]

**sql**: REVOKE option OPTION FOR r FROM u GRANTED BY v CASCADE

**expect**: accept

**reason**: ColId 'option' followed by OPTION selects RevokeRoleStmt alt 2; GRANTED BY then CASCADE.

#### tests [7]

**sql**: GRANT r TO none

**expect**: reject

**reason**: RoleSpec action: ERROR 42939 role name "none" is reserved, position 12.

#### tests [8]

**sql**:

ALTER DEFAULT PRIVILEGES FOR ROLE a, b IN SCHEMA s1, s2 FOR USER c GRANT SELECT, UPDATE ON TABLES TO GROUP g, PUBLIC WITH GRANT OPTION

**expect**: accept

**reason**: Repeated DefACLOption in any order, grantee with GROUP, WITH GRANT OPTION.

#### tests [9]

**sql**: ALTER DEFAULT PRIVILEGES REVOKE admin OPTION FOR SELECT ON TABLES FROM u

**expect**: reject

**reason**: DefACLAction has no 'ColId OPTION FOR' form: syntax error at or near "OPTION", position 39.

#### tests [10]

**sql**:

CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS i ON ONLY s.t USING btree (a COLLATE "C" text_pattern_ops DESC NULLS LAST, lower(b), (a + b) int4_ops (x = 1), current_date) INCLUDE (c) NULLS NOT DISTINCT WITH (fillfactor = 70) TABLESPACE ts WHERE a > 0

**expect**: accept

**reason**:

All IndexStmt clauses in order; column, function, parenthesized expression with opclass+reloptions, and SQL value function elements.

#### tests [11]

**sql**: CREATE INDEX IF NOT EXISTS ON t (a)

**expect**: reject

**reason**: IF NOT EXISTS requires an index name: syntax error at or near "ON", position 28.

#### tests [12]

**sql**: CREATE INDEX if ON t (a nulls, b first)

**expect**: accept

**reason**: IF (not followed by NOT) is the index name; NULLS_P (not before FIRST/LAST) and FIRST are opclass names.

#### tests [13]

**sql**: CREATE INDEX ON t (t.a)

**expect**: reject

**reason**: Qualified name is parsed as func_name needing '(': syntax error at or near ")", position 23.

#### tests [14]

**sql**: CREATE INDEX ON t (f(a) FILTER (WHERE true))

**expect**: reject

**reason**: FILTER is an opclass, (WHERE ...) reloptions with ColLabel WHERE: syntax error at or near "true", position 39.

#### tests [15]

**sql**: CREATE INDEX ON t (a) NULLS FIRST

**expect**: reject

**reason**: NULLS before FIRST is NULLS_LA and cannot start opt_unique_null_treatment: syntax error at or near "NULLS", position 23.

#### tests [16]

**sql**:

CREATE OR REPLACE FUNCTION s.f(IN a int, b OUT text, INOUT c int = 1, VARIADIC d int[] DEFAULT '{}', double double precision, t.c%TYPE, IN OUT e int) RETURNS SETOF record LANGUAGE sql STRICT IMMUTABLE PARALLEL SAFE COST 10 ROWS 5 SET search_path = public, pg_temp RESET work_mem AS 'select 1'

**expect**: accept

**reason**: Every func_arg shape, both default spellings, %TYPE, many options in free order.

#### tests [17]

**sql**: CREATE FUNCTION f()

**expect**: accept

**reason**: Alt 3: no RETURNS, no options and no body are required by the grammar.

#### tests [18]

**sql**: CREATE FUNCTION f(position int) RETURNS int AS 'x' LANGUAGE sql

**expect**: reject

**reason**: col_name keyword POSITION is neither param_name nor a type start: syntax error at or near "position", position 19.

#### tests [19]

**sql**: CREATE FUNCTION f(OUT a int) RETURNS TABLE (b int) garbage

**expect**: reject

**reason**:

CreateFunctionStmt is reduced before the trailing token is rejected: ERROR 42601 OUT and INOUT arguments aren't allowed in TABLE functions, position 19.

#### tests [20]

**sql**: CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1 END

**expect**: reject

**reason**: END becomes a bare column label of SELECT 1 and ';' is missing: syntax error at end of input, position 71.

#### tests [21]

**sql**: CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC RETURN 1 END

**expect**: reject

**reason**: Every body statement needs ';': syntax error at or near "END", position 68.

#### tests [22]

**sql**: CREATE PROCEDURE p() RETURNS int AS ''

**expect**: reject

**reason**:

Procedures have no return clause; RETURNS must start RETURNS NULL ON NULL INPUT: syntax error at or near "int", position 30.

#### tests [23]

**sql**: ALTER FUNCTION f() SET SCHEMA 'x'

**expect**: accept

**reason**: SET SCHEMA Sconst is a FunctionSetResetClause option (search_path), not AlterObjectSchemaStmt.

#### tests [24]

**sql**: ALTER ROUTINE a.b[1] STRICT

**expect**: reject

**reason**: check_func_name on 'ColId indirection' with a subscript: syntax error at or near "STRICT", position 22.

#### tests [25]

**sql**: ALTER FUNCTION f() RESTRICT

**expect**: reject

**reason**: alterfunc_opt_list needs at least one option: syntax error at or near "RESTRICT", position 20.

#### tests [26]

**sql**: DROP AGGREGATE a(x OUT int)

**expect**: reject

**reason**: aggr_arg check: ERROR 0A000 aggregates cannot have output arguments, position 18.

#### tests [27]

**sql**: DROP AGGREGATE a(VARIADIC int ORDER BY VARIADIC int4)

**expect**: reject

**reason**:

makeOrderedSetArgs: int (pg_catalog.int4) is not equal() to int4: ERROR 0A000 an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type, position 40.

#### tests [28]

**sql**: DROP AGGREGATE a()

**expect**: reject

**reason**: aggr_args has no empty form ((*) is the zero-argument spelling): syntax error at or near ")", position 18.

#### tests [29]

**sql**: DROP OPERATOR +(int) garbage

**expect**: reject

**reason**:

oper_argtypes alt 1 fires right after ')': ERROR 42601 missing argument, HINT Use NONE to denote the missing argument of a unary operator., position 20.

#### tests [30]

**sql**: DROP OPERATOR IF EXISTS public.+(int, NONE), -(NONE, int), ~~(text, text) CASCADE

**expect**: accept

**reason**: Qualified any_operator, both NONE forms, Op token, list plus CASCADE.


### notes (13)

- How this was checked: every test and every example was run through a simulation of the REL_19 LALR(1) automaton. The tables came from bison 3.8.2 --report=state on origin/REL_19_STABLE gram.y, run in WSL Ubuntu-26.04. The simulation follows the base_yylex filter, default reductions, and Bison's rule that a consistent state reduces without fetching a lookahead. Error positions and the timing of action checks come from that simulation. Message texts come from the C actions. No files were created.
- There is no %prec in lines 8123-9283. bison --report=solved finds 1455 conflicts resolved by precedence, all in a_expr, b_expr, joined_table, col_name_keyword, simple_select, unreserved_keyword, json_*, opt_existing_window_name, SelectStmt, relation_expr_opt_alias and c_expr. None is in a state that contains a chunk-7 item. So precedenceUses is empty. Precedence only matters inside the a_expr subtrees: defaults, RETURN, WHERE, index expressions and subscripts.
- Timing of checks, needed to get the first diagnostic right: Bison makes default reductions before it detects a syntax error, so a semantic check fires as soon as its construct is complete. The RD parser must run each check when the construct ends and before it validates the next token. Cases: aggr_arg (state 2764); oper_argtypes alt 1 (state 3744, right after ')'); makeOrderedSetArgs (state 5394, right after ')'); mergeTableFuncParameters, when the whole CreateFunctionStmt is reduced, which is after the tail but before the terminator.
- check_func_name and check_qualified_name both call parser_yyerror. Bison always fetches the lookahead in those states, so the message is 'syntax error at or near <next token>' or 'syntax error at end of input'. Example: DROP FUNCTION a.b[1] gives 'syntax error at end of input'.
- Keyword-category tests must use the filtered token kinds. NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA belong to no keyword category, so they are never ColId or ColLabel. Examples: GRANT .. WITH format json fails at "format"; GRANT .. WITH ADMIN OPTION, nulls first TRUE fails at "nulls"; in (a nulls) NULLS is an opclass, but in (a nulls first) it is ordering.
- TypeName equality for makeOrderedSetArgs must mirror equal() on the TypeName nodes the Typename actions build. SQL type keywords become pg_catalog.<internal name>: int and integer become int4, float and double precision become float8, char without length gets typmod 1, and varchar and character varying are the same type. Generic names stay as written, so int4 is not equal to int, but pg_catalog.int4 equals int. typmods are compared structurally with locations ignored. Array bounds count: [] and ARRAY are -1, [n] and ARRAY[n] are n. The setof and pct_type flags must also match.
- The raw parser accepts these, and they only fail later: CREATE FUNCTION f(); CREATE PROCEDURE p() WINDOW; GRANT SELECT (c) TO r; GRANT ALTER SYSTEM TO r; GRANT r TO u WITH GRANT OPTION; REVOKE foo OPTION FOR r FROM u; INCLUDE (b DESC NULLS LAST, lower(c)); DROP FUNCTION a.b.c.d(int); DROP OPERATOR +(int, NONE); CREATE INDEX ON t* (a); CREATE INDEX ON ONLY (t) (a).
- The raw parser rejects these, which may be surprising: unqualified col_name keywords as function names, e.g. CREATE FUNCTION coalesce(int); col_name keywords as parameter names (position, json, time); CREATE INDEX ON t ((a, b)) fails at ','; CREATE INDEX ON t (row(a,b)) and (timestamp(3)) fail at '('; CREATE FUNCTION ... WITH (isStrict) fails at WITH; options written after a SQL body; GRANT r TO GROUP g fails at GROUP, because GROUP is allowed only in grantee_list.
- Clause order is fixed in these places. IndexStmt tail: INCLUDE, NULLS [NOT] DISTINCT, WITH, TABLESPACE, WHERE. CREATE FUNCTION: name, params, [RETURNS clause], options (any order, may repeat), [body]. ALTER FUNCTION: one or more options, then RESTRICT. Role GRANT: role_list, [WITH opts], [GRANTED BY]. Role REVOKE: role_list, [GRANTED BY], [CASCADE|RESTRICT]. DefACLAction never takes GRANTED BY.
- CST: index_elem alt 3 consumes the outer parentheses of an expression index element, so they belong to IndexElementSyntax and not to an expression node. IN OUT is two mode tokens. RETURNS NULL ON NULL INPUT is always a FunctionOption and never a return clause. Empty statements in BEGIN ATOMIC are a RoutineBodyStatementSyntax with a missing statement plus its ';'. RETURNS TABLE columns stay TableFunctionColumnSyntax; only the semantic layer merges them into parameters as mode TABLE.
- Reuse in other chunks: index_elem in ExclusionConstraintElem (4554), followed by WITH; index_params in opt_conf_expr (12619); opt_asc_desc and opt_nulls_order in sortby (13505); opt_collate in part_elem (4707); param_name in func_arg_expr (17017/17027); func_type in def_arg (6642) and operator_def_arg (10501); function_with_argtypes in privilege_target, COMMENT, SECURITY LABEL, ALTER EXTENSION, CREATE CAST/TRANSFORM and opclass_item; opt_definition in column and table constraints, CREATE/ALTER PUBLICATION and SUBSCRIPTION; opt_or_replace in CreatePLangStmt, CreateTrigStmt, DefineStmt, CreateTransformStmt and RuleStmt.
- Error positions are 1-based character offsets: code points, not bytes and not UTF-16 units. For 'at end of input' the position is the input length + 1. The token text in the message is the source text as typed, so filtered *_LA tokens print their original spelling.
- Environment: WSL Ubuntu-26.04 has bison 3.8.2, flex, gcc, make and pkg-config. With libreadline-dev now installed, a REL_19 build there should be possible for later verification against real PostgreSQL. No build was done here because this task is read-only.
