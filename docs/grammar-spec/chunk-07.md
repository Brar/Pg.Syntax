# Grammar spec, chunk 07: `grantee_list` … `operator_with_argtypes`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 7](../planning/workflows/gram19-rd-spec/agents/07-spec-7-grantee-list.md) and its adversarial review [verify 7](../planning/workflows/gram19-rd-spec/agents/22-verify-7-grantee-list.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `4a80214270a76316d2967ed1275b969914fa0267`. IDs (`DP-07-nn`, `PREC-07-nn`, `CHK-07-nn`, `T-07-nnn`, `N-07-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **67 nonterminals** (gram.y lines 8123–9264), 31 decision procedures, 0 precedence entries, 11 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `grantee_list`

gram.y 8123 · role: list

- **Summary:** Comma-separated grantees used by object GRANT/REVOKE (chunk 6) and ALTER DEFAULT PRIVILEGES actions.
- **Node mapping:** SeparatedSyntaxList\<GranteeSyntax>
- **FIRST:** GROUP_P | NonReservedWord (IDENT, unreserved, col_name, type_func_name kw) | CURRENT_ROLE | CURRENT_USER | SESSION_USER

### `grantee`

gram.y 8128 · role: name

- **Summary:** RoleSpec, optionally preceded by the noise keyword GROUP.
- **Node mapping:** GranteeSyntax (GroupKeyword?, RoleSpecSyntax Role)
- **FIRST:** GROUP_P | FIRST(RoleSpec)

### `opt_grant_grant_option`

gram.y 8134 · role: clause

- **Summary:** Optional WITH GRANT OPTION.
- **Node mapping:** WithGrantOptionClauseSyntax (optional child)
- **FIRST:** WITH (raw kind; WITH_LA never matches) | empty

### `GrantRoleStmt`

gram.y 8145 · role: statement

- **Summary:** GRANT role names (parsed as privilege_list) TO role_list [WITH option list] [GRANTED BY RoleSpec].
- **Node mapping:** GrantRoleStatementSyntax
- **FIRST:** GRANT

### `RevokeRoleStmt`

gram.y 8170 · role: statement

- **Summary:** REVOKE [ColId OPTION FOR] roles FROM role_list [GRANTED BY RoleSpec] [CASCADE|RESTRICT].
- **Node mapping:** RevokeRoleStatementSyntax (+ RevokeRoleOptionForClauseSyntax: ColId OPTION FOR)
- **FIRST:** REVOKE

### `grant_role_opt_list`

gram.y 8200 · role: list

- **Summary:** Comma-separated role-grant options after WITH.
- **Node mapping:** SeparatedSyntaxList\<GrantRoleOptionSyntax>
- **FIRST:** ColLabel

### `grant_role_opt`

gram.y 8205 · role: option

- **Summary:** Option name (any ColLabel, reserved keywords included) followed by OPTION, TRUE or FALSE.
- **Node mapping:** GrantRoleOptionSyntax (NameToken, ValueToken)
- **FIRST:** IDENT | any keyword token (never \*_LA kinds)

### `grant_role_opt_value`

gram.y 8212 · role: option

- **Summary:** OPTION (means true), TRUE or FALSE.
- **Node mapping:** token
- **FIRST:** OPTION | TRUE_P | FALSE_P

### `opt_granted_by`

gram.y 8218 · role: clause

- **Summary:** Optional GRANTED BY RoleSpec.
- **Node mapping:** GrantedByClauseSyntax (optional child)
- **FIRST:** GRANTED | empty

### `AlterDefaultPrivilegesStmt`

gram.y 8228 · role: statement

- **Summary:** ALTER DEFAULT PRIVILEGES, zero or more IN SCHEMA/FOR ROLE/FOR USER options, then one GRANT or REVOKE action.
- **Node mapping:** AlterDefaultPrivilegesStatementSyntax
- **FIRST:** ALTER (then DEFAULT PRIVILEGES)

### `DefACLOptionList`

gram.y 8239 · role: list

- **Summary:** Possibly empty sequence of DefACLOption, any order, repeats allowed, no separators.
- **Node mapping:** SyntaxList\<DefaultPrivilegesOptionSyntax>
- **FIRST:** IN_P | FOR | empty

### `DefACLOption`

gram.y 8244 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26).*

- **Summary:** IN SCHEMA name_list | FOR ROLE role_list | FOR USER role_list.
- **Node mapping:** DefaultPrivilegesOptionSyntax (closed: DefaultPrivilegesInSchemaOptionSyntax, DefaultPrivilegesForRoleOptionSyntax)
- **FIRST:** IN_P | FOR

### `DefACLAction`

gram.y 8263 · role: clause

- **Summary:** GRANT privileges ON target TO grantees [WITH GRANT OPTION] | REVOKE [GRANT OPTION FOR] privileges ON target FROM grantees [behavior].
- **Node mapping:** DefaultPrivilegesActionSyntax (closed: DefaultPrivilegesGrantActionSyntax, DefaultPrivilegesRevokeActionSyntax)
- **FIRST:** GRANT | REVOKE

### `defacl_privilege_target`

gram.y 8310 · role: keyword-category

- **Summary:** Plural object-class keywords TABLES, FUNCTIONS, ROUTINES, SEQUENCES, TYPES, SCHEMAS, LARGE OBJECTS.
- **Node mapping:** DefaultPrivilegesObjectTypeSyntax (1 or 2 keyword tokens)
- **FIRST:** TABLES | FUNCTIONS | ROUTINES | SEQUENCES | TYPES_P | SCHEMAS | LARGE_P

### `IndexStmt`

gram.y 8329 · role: statement

- **Summary:** CREATE [UNIQUE] INDEX [CONCURRENTLY] [[IF NOT EXISTS] name] ON relation_expr [USING am] (elems) then fixed-order optional tail clauses.
- **Node mapping:** CreateIndexStatementSyntax
- **FIRST:** CREATE (then UNIQUE | INDEX)

### `opt_unique`

gram.y 8395 · role: option

- **Summary:** Optional UNIQUE keyword.
- **Node mapping:** token
- **FIRST:** UNIQUE | empty

### `access_method_clause`

gram.y 8400 · role: clause

- **Summary:** Optional USING access-method name.
- **Node mapping:** AccessMethodClauseSyntax (USING, name)
- **FIRST:** USING | empty

### `index_params`

gram.y 8405 · role: list

- **Summary:** Comma-separated index elements; also used by ON CONFLICT inference (opt_conf_expr 12619).
- **Node mapping:** SeparatedSyntaxList\<IndexElementSyntax>
- **FIRST:** FIRST(index_elem)

### `index_elem_options`

gram.y 8410 · role: clause

- **Summary:** [COLLATE any_name] [opclass any_name [reloptions]] [ASC|DESC] [NULLS FIRST|LAST]; reloptions only after an opclass.
- **Node mapping:** inline in IndexElementSyntax (CollateClauseSyntax?, IndexOperatorClassSyntax?, OrderingToken?, NullsOrderingSyntax?)
- **FIRST:** COLLATE | ColId (incl. NULLS_P) | ASC | DESC | NULLS_LA | empty

### `index_elem`

gram.y 8444 · role: other

- **Summary:** Bare ColId column, windowless function call (func_expr_windowless), or parenthesized a_expr, each followed by index_elem_options.
- **Node mapping:** IndexElementSyntax (Target closed: IndexColumnTargetSyntax | IndexFunctionTargetSyntax | IndexExpressionTargetSyntax with own parens)
- **FIRST:** '(' | ColId | type_func_name kw | reserved func starters CAST CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG

### `opt_include`

gram.y 8464 · role: clause

- **Summary:** Optional INCLUDE ( index_elem, ... ).
- **Node mapping:** IndexIncludeClauseSyntax
- **FIRST:** INCLUDE | empty

### `index_including_params`

gram.y 8468 · role: list

- **Summary:** Full index_elem list inside INCLUDE; grammar accepts opclass/ordering there (rejected later).
- **Node mapping:** SeparatedSyntaxList\<IndexElementSyntax>
- **FIRST:** FIRST(index_elem)

### `opt_collate`

gram.y 8472 · role: clause

- **Summary:** Optional COLLATE any_name; also used by part_elem.
- **Node mapping:** CollateClauseSyntax (COLLATE, QualifiedNameSyntax)
- **FIRST:** COLLATE | empty

### `opt_asc_desc`

gram.y 8477 · role: option

- **Summary:** ASC, DESC or empty; shared with sortby.
- **Node mapping:** token
- **FIRST:** ASC | DESC | empty

### `opt_nulls_order`

gram.y 8482 · role: option

- **Summary:** NULLS FIRST | NULLS LAST (filtered NULLS_LA) | empty; shared with sortby.
- **Node mapping:** NullsOrderingSyntax (NullsKeyword, FirstOrLastKeyword)
- **FIRST:** NULLS_LA | empty

### `CreateFunctionStmt`

gram.y 8499 · role: statement

- **Summary:** CREATE [OR REPLACE] FUNCTION|PROCEDURE name(params) [RETURNS type | RETURNS TABLE(cols)] options\* [SQL body]; all tail parts optional.
- **Node mapping:** CreateFunctionStatementSyntax (+ ReturnsClauseSyntax closed: ReturnsTypeClauseSyntax | ReturnsTableClauseSyntax)
- **FIRST:** CREATE

### `opt_or_replace`

gram.y 8559 · role: option

- **Summary:** Optional OR REPLACE; shared with LANGUAGE, TRIGGER, AGGREGATE, TRANSFORM, RULE statements.
- **Node mapping:** OrReplaceClauseSyntax (OR, REPLACE)
- **FIRST:** OR | empty

### `func_args`

gram.y 8564 · role: clause

- **Summary:** Parenthesized parameter list without defaults; may be empty ().
- **Node mapping:** FunctionParameterListSyntax
- **FIRST:** '('

### `func_args_list`

gram.y 8568 · role: list

- **Summary:** Comma-separated func_arg.
- **Node mapping:** SeparatedSyntaxList\<FunctionParameterSyntax>
- **FIRST:** FIRST(func_arg)

### `function_with_argtypes_list`

gram.y 8573 · role: list

- **Summary:** Comma-separated function signatures (DROP FUNCTION, GRANT ON FUNCTION, ...).
- **Node mapping:** SeparatedSyntaxList\<FunctionSignatureSyntax>
- **FIRST:** IDENT | unreserved | col_name | type_func_name

### `function_with_argtypes`

gram.y 8579 · role: name

- **Summary:** func_name func_args, or a bare name without parens (args unspecified); qualified bare names pass check_func_name.
- **Node mapping:** FunctionSignatureSyntax (QualifiedNameSyntax Name, FunctionParameterListSyntax? Parameters)
- **FIRST:** IDENT | unreserved | col_name | type_func_name

### `func_args_with_defaults`

gram.y 8625 · role: clause

- **Summary:** Parenthesized parameter list allowing DEFAULT/= defaults (CREATE FUNCTION/PROCEDURE only); may be empty.
- **Node mapping:** FunctionParameterListSyntax
- **FIRST:** '('

### `func_args_with_defaults_list`

gram.y 8630 · role: list

- **Summary:** Comma-separated func_arg_with_default.
- **Node mapping:** SeparatedSyntaxList\<FunctionParameterSyntax>
- **FIRST:** FIRST(func_arg)

### `func_arg`

gram.y 8646 · role: other

*Corrected by review item R-07-OC-2.*

- **Summary:** Parameter: [mode] [name] type or name mode type; name is type_function_name, mode arg_class.
- **Node mapping:** FunctionParameterSyntax (LeadingMode?, Name?, TrailingMode?, TypeNameSyntax, ParameterDefaultSyntax?), with separate LeadingMode?/Name?/TrailingMode? slots so that 'param_name arg_class func_type' (e.g. 'b OUT text', 'e IN OUT int') is held in source order, which full-fidelity round-tripping needs. A mode slot holds one arg_class: one keyword, or two for IN OUT. The slot order (ModeKeyword?, SecondModeKeyword?, NameToken?, Type, Default?) cannot hold that form.
- **FIRST:** IN_P OUT_P INOUT VARIADIC | IDENT unreserved type_func_name | SETOF | BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR

### `arg_class`

gram.y 8705 · role: option

*Corrected by review item R-07-OC-2.*

- **Summary:** Parameter mode IN, OUT, INOUT, IN OUT (=INOUT) or VARIADIC.
- **Node mapping:** inline in FunctionParameterSyntax, in its LeadingMode? slot (before the name) or TrailingMode? slot (after the name); one keyword, or two for IN OUT
- **FIRST:** IN_P | OUT_P | INOUT | VARIADIC

### `param_name`

gram.y 8715 · role: name

- **Summary:** Parameter or TABLE column name; type_function_name only (col_name keywords excluded).
- **Node mapping:** token
- **FIRST:** IDENT | unreserved | type_func_name

### `func_return`

gram.y 8718 · role: type

- **Summary:** Function result type; just func_type.
- **Node mapping:** inline in ReturnsTypeClauseSyntax (TypeNameSyntax)
- **FIRST:** FIRST(func_type)

### `func_type`

gram.y 8734 · role: type

- **Summary:** Typename, or [SETOF] type_function_name attrs %TYPE column-type reference (needs at least one attr).
- **Node mapping:** TypeNameSyntax (closed hierarchy incl. PercentTypeNameSyntax: Setof?, name parts, '%', TYPE)
- **FIRST:** SETOF | IDENT unreserved type_func_name | col_name type keywords (INT_P, TIME, JSON, ...)

### `func_arg_with_default`

gram.y 8750 · role: other

- **Summary:** func_arg optionally followed by DEFAULT a_expr or = a_expr.
- **Node mapping:** FunctionParameterSyntax with ParameterDefaultSyntax (DEFAULT|'=' token, ExpressionSyntax)
- **FIRST:** FIRST(func_arg)

### `aggr_arg`

gram.y 8768 · role: other

- **Summary:** func_arg restricted (by action) to default, IN or VARIADIC mode.
- **Node mapping:** FunctionParameterSyntax
- **FIRST:** FIRST(func_arg)

### `aggr_args`

gram.y 8810 · role: clause

- **Summary:** (\*) | (args) | (ORDER BY args) | (args ORDER BY args); empty () not allowed.
- **Node mapping:** AggregateArgumentListSyntax (OpenParen, StarToken? | Direct list?, OrderKeyword?, ByKeyword?, Ordered list?, CloseParen)
- **FIRST:** '('

### `aggr_args_list`

gram.y 8829 · role: list

- **Summary:** Comma-separated aggr_arg.
- **Node mapping:** SeparatedSyntaxList\<FunctionParameterSyntax>
- **FIRST:** FIRST(func_arg)

### `aggregate_with_argtypes`

gram.y 8834 · role: name

- **Summary:** func_name followed by mandatory aggr_args.
- **Node mapping:** AggregateSignatureSyntax (QualifiedNameSyntax, AggregateArgumentListSyntax)
- **FIRST:** IDENT | unreserved | type_func_name | col_name (only when qualified)

### `aggregate_with_argtypes_list`

gram.y 8846 · role: list

- **Summary:** Comma-separated aggregate signatures.
- **Node mapping:** SeparatedSyntaxList\<AggregateSignatureSyntax>
- **FIRST:** FIRST(aggregate_with_argtypes)

### `opt_createfunc_opt_list`

gram.y 8852 · role: list

- **Summary:** Zero or more createfunc_opt_item without separators.
- **Node mapping:** SyntaxList\<FunctionOptionSyntax> (may be empty)
- **FIRST:** FIRST(createfunc_opt_item) | empty

### `createfunc_opt_list`

gram.y 8857 · role: list

- **Summary:** One or more createfunc_opt_item.
- **Node mapping:** SyntaxList\<FunctionOptionSyntax>
- **FIRST:** AS LANGUAGE TRANSFORM WINDOW CALLED RETURNS STRICT_P IMMUTABLE STABLE VOLATILE EXTERNAL SECURITY LEAKPROOF NOT COST ROWS SUPPORT SET RESET PARALLEL

### `common_func_opt_item`

gram.y 8866 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26). For function and DO options the plan's M6 fixes the shape: an ordered option list that keeps duplicates, with the LANGUAGE name and the AS strings kept as raw tokens.*

- **Summary:** Options shared by CREATE/ALTER FUNCTION: null-input behavior, volatility, security, leakproof, cost, rows, support, SET/RESET, parallel.
- **Node mapping:** FunctionOptionSyntax subclasses (NullInputOption, VolatilityOption, SecurityOption, LeakproofOption, CostOption, RowsOption, SupportOption, SetResetOption, ParallelOption)
- **FIRST:** CALLED RETURNS STRICT_P IMMUTABLE STABLE VOLATILE EXTERNAL SECURITY LEAKPROOF NOT COST ROWS SUPPORT SET RESET PARALLEL

### `createfunc_opt_item`

gram.y 8938 · role: option

*Plan alignment (M0 step 2): a DefElem-style option-list element. Per the plan's versioning policy it is one generic node kind (keyword tokens plus an optional value), never per-option subtypes; the subtype names in the node mapping name the alternatives to recognize (README, rule 26). For function and DO options the plan's M6 fixes the shape: an ordered option list that keeps duplicates, with the LANGUAGE name and the AS strings kept as raw tokens.*

- **Summary:** AS func_as | LANGUAGE name-or-string | TRANSFORM type list | WINDOW | common_func_opt_item.
- **Node mapping:** FunctionOptionSyntax subclasses (AsFunctionOptionSyntax, LanguageFunctionOptionSyntax, TransformFunctionOptionSyntax, WindowFunctionOptionSyntax + common)
- **FIRST:** AS | LANGUAGE | TRANSFORM | WINDOW | FIRST(common_func_opt_item)

### `func_as`

gram.y 8961 · role: other

- **Summary:** One string (definition) or two comma-separated strings (object file, link symbol).
- **Node mapping:** inline in AsFunctionOptionSyntax (StringToken, CommaToken?, SymbolStringToken?)
- **FIRST:** SCONST (incl. filtered USCONST)

### `ReturnStmt`

gram.y 8968 · role: statement

- **Summary:** RETURN a_expr; only valid as SQL-standard function body or inside BEGIN ATOMIC.
- **Node mapping:** ReturnStatementSyntax
- **FIRST:** RETURN

### `opt_routine_body`

gram.y 8977 · role: clause

- **Summary:** SQL-standard body: RETURN a_expr | BEGIN ATOMIC statements END | empty.
- **Node mapping:** RoutineBodySyntax (closed: ReturnRoutineBodySyntax wrapping ReturnStatementSyntax, AtomicRoutineBodySyntax)
- **FIRST:** RETURN | BEGIN_P | empty

### `routine_body_stmt_list`

gram.y 8998 · role: list

- **Summary:** Statements inside BEGIN ATOMIC, each terminated by ';'; empty statements allowed and dropped.
- **Node mapping:** SyntaxList\<RoutineBodyStatementSyntax> (StatementSyntax? Statement, SemicolonToken)
- **FIRST:** FIRST(stmt) | RETURN | ';' | empty

### `routine_body_stmt`

gram.y 9013 · role: other

- **Summary:** Any stmt (BEGIN/END legacy transaction statements excluded) or ReturnStmt; may be empty.
- **Node mapping:** inline in RoutineBodyStatementSyntax (StatementSyntax?)
- **FIRST:** FIRST(stmt) | RETURN | empty

### `transform_type_list`

gram.y 9018 · role: list

- **Summary:** FOR TYPE Typename, repeated with commas (each element repeats FOR TYPE).
- **Node mapping:** SeparatedSyntaxList\<TransformForTypeSyntax>
- **FIRST:** FOR

### `opt_definition`

gram.y 9023 · role: clause

- **Summary:** Optional WITH (def_list); used by constraints, publications, subscriptions, not by CREATE FUNCTION.
- **Node mapping:** WithDefinitionClauseSyntax (WITH, DefinitionListSyntax)
- **FIRST:** WITH | empty

### `table_func_column`

gram.y 9028 · role: other

- **Summary:** RETURNS TABLE column: param_name func_type (mode TABLE).
- **Node mapping:** TableFunctionColumnSyntax (NameToken, TypeNameSyntax)
- **FIRST:** IDENT | unreserved | type_func_name

### `table_func_column_list`

gram.y 9041 · role: list

- **Summary:** Comma-separated table_func_column.
- **Node mapping:** SeparatedSyntaxList\<TableFunctionColumnSyntax>
- **FIRST:** IDENT | unreserved | type_func_name

### `AlterFunctionStmt`

gram.y 9060 · role: statement

- **Summary:** ALTER FUNCTION|PROCEDURE|ROUTINE signature, one or more common options, optional ignored RESTRICT.
- **Node mapping:** AlterFunctionStatementSyntax (ObjectKindKeyword, FunctionSignatureSyntax, SyntaxList\<FunctionOptionSyntax>, RestrictKeyword?)
- **FIRST:** ALTER

### `alterfunc_opt_list`

gram.y 9090 · role: list

- **Summary:** One or more common_func_opt_item.
- **Node mapping:** SyntaxList\<FunctionOptionSyntax> (non-empty)
- **FIRST:** FIRST(common_func_opt_item)

### `opt_restrict`

gram.y 9097 · role: option

- **Summary:** Optional RESTRICT, ignored (SQL compliance).
- **Node mapping:** token
- **FIRST:** RESTRICT | empty

### `RemoveFuncStmt`

gram.y 9115 · role: statement

- **Summary:** DROP FUNCTION|PROCEDURE|ROUTINE [IF EXISTS] signature list [CASCADE|RESTRICT].
- **Node mapping:** DropFunctionStatementSyntax (ObjectKindKeyword, IfExistsClauseSyntax?, SeparatedSyntaxList\<FunctionSignatureSyntax>, BehaviorToken?)
- **FIRST:** DROP

### `RemoveAggrStmt`

gram.y 9184 · role: statement

- **Summary:** DROP AGGREGATE [IF EXISTS] aggregate signature list [CASCADE|RESTRICT].
- **Node mapping:** DropAggregateStatementSyntax
- **FIRST:** DROP

### `RemoveOperStmt`

gram.y 9209 · role: statement

- **Summary:** DROP OPERATOR [IF EXISTS] operator signature list [CASCADE|RESTRICT].
- **Node mapping:** DropOperatorStatementSyntax
- **FIRST:** DROP

### `oper_argtypes`

gram.y 9234 · role: clause

*Corrected by review item R-07-OC-4.*

- **Summary:** (left, right) operand types, NONE for a missing side; a single type raises missing argument.
- **Node mapping:** OperatorArgumentTypesSyntax (OpenParen, Left: OperatorArgumentSyntax, Comma?, Right: OperatorArgumentSyntax?, CloseParen). One slot cannot be either a TypeNameSyntax or a NONE token without a wrapper, so each side is a closed OperatorArgumentSyntax: TypeArgument | NoneArgument. Comma and Right are optional, to represent the grammatical single-argument alternative '(' Typename ')' that raises 'missing argument'.
- **FIRST:** '('

### `any_operator`

gram.y 9251 · role: name

- **Summary:** Optionally schema-qualified operator name: (ColId '.')\* all_Op.
- **Node mapping:** QualifiedOperatorNameSyntax (SyntaxList\<OperatorQualifierSyntax: ColId, Dot>, OperatorToken)
- **FIRST:** Op | '+' '-' '\*' '/' '%' '^' '\<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS | ColId

### `operator_with_argtypes_list`

gram.y 9258 · role: list

- **Summary:** Comma-separated operator signatures.
- **Node mapping:** SeparatedSyntaxList\<OperatorSignatureSyntax>
- **FIRST:** FIRST(any_operator)

### `operator_with_argtypes`

gram.y 9264 · role: name

- **Summary:** any_operator followed by oper_argtypes.
- **Node mapping:** OperatorSignatureSyntax (QualifiedOperatorNameSyntax, OperatorArgumentTypesSyntax)
- **FIRST:** FIRST(any_operator)

## Decision procedures

### DP-07-01 · GrantRoleStmt vs GrantStmt(7774) · gram.y 8145

- **Problem:** Both start GRANT privilege_list; Bison decides only at the token after the list (state 814: TO shifts GrantRoleStmt, ',' continues the list, default reduces to privileges for ON).
- **Lookahead:** 1 token after the list; 2 tokens for ALTER SYSTEM
- **Procedure:** After GRANT: if tok==ALL parse ALL [PRIVILEGES] ['(' columnList ')'] and require ON (GrantStmt). Else loop privilege: SELECT|REFERENCES|CREATE ['(' columnList ')']; ALTER with peek==SYSTEM_P -> 'alter system'; other ColId ['(' columnList ')']; continue on ','. Then TO -> GrantRoleStmt, ON -> GrantStmt, anything else -> syntax error at tok.
- **Examples:**
  - GRANT SELECT (c) TO r  -- GrantRoleStmt, accepted by raw parser
  - GRANT ALL TO r  -- syntax error at "TO"
  - GRANT ALTER SYSTEM, alter TO r  -- accepted

### DP-07-02 · RevokeRoleStmt vs RevokeStmt(7791) · gram.y 8170

- **Problem:** REVOKE ColId may start privilege_list or the 'ColId OPTION FOR' form (state 844: OPTION shifts, '(' starts a column list, default reduces privilege). REVOKE GRANT OPTION FOR belongs only to RevokeStmt.
- **Lookahead:** 2 tokens (ColId, OPTION)
- **Procedure:** After REVOKE: if tok==GRANT -> RevokeStmt: GRANT OPTION FOR privileges ON ... (FROM instead of ON is an error). Else if tok in ColId and peek(1)==OPTION -> RevokeRoleStmt alt2: ColId OPTION FOR privilege_list FROM role_list [GRANTED BY RoleSpec] [CASCADE|RESTRICT]. Else parse privileges as for GRANT; ON -> RevokeStmt; FROM (privilege_list form only) -> RevokeRoleStmt alt1; else error at tok.
- **Examples:**
  - REVOKE option OPTION FOR r FROM u  -- ColId 'option', accepted
  - REVOKE GRANT OPTION FOR r FROM u  -- syntax error at "FROM"
  - REVOKE ALL FROM x  -- syntax error at "FROM"

### DP-07-03 · GrantRoleStmt (WITH / GRANTED tail) · gram.y 8157

- **Problem:** After role_list: WITH starts grant_role_opt_list, GRANTED starts opt_granted_by. WITH followed by TIME/ORDINALITY arrives as WITH_LA and matches nothing.
- **Lookahead:** 1 (filtered kinds)
- **Procedure:** After role_list: if tok==WITH (raw kind) parse grant_role_opt (',' grant_role_opt)\* then optional GRANTED BY RoleSpec; else if tok==GRANTED parse GRANTED BY RoleSpec; then statement end. WITH_LA or a second WITH -> syntax error at that token.
- **Examples:**
  - GRANT a TO b WITH ADMIN OPTION, INHERIT FALSE GRANTED BY c
  - GRANT a TO b WITH ordinality TRUE  -- syntax error at "WITH"
  - GRANT r TO u WITH ADMIN OPTION GRANTED BY v WITH INHERIT TRUE  -- error at second WITH

### DP-07-04 · grant_role_opt · gram.y 8205

- **Problem:** Option name is ColLabel: IDENT or any keyword including reserved ones (GRANT, ON, ...); filtered \*_LA kinds are not keywords.
- **Lookahead:** 1 (after filter)
- **Procedure:** Accept tok if IDENT or any keyword kind of the four categories; NOT_LA/NULLS_LA/WITH_LA/WITHOUT_LA/FORMAT_LA -> syntax error at that token. Then require OPTION|TRUE_P|FALSE_P else error at tok.
- **Examples:**
  - GRANT r TO u WITH GRANT OPTION  -- accepted, role option 'grant'
  - GRANT a TO b WITH ADMIN OPTION, nulls first TRUE  -- error at "nulls" (NULLS_LA)
  - GRANT a TO b WITH ADMIN 1  -- error at "1"

### DP-07-05 · DefACLOptionList · gram.y 8239

- **Problem:** Left-recursive possibly-empty option list terminated by DefACLAction; lists inside options continue only on ','.
- **Lookahead:** 1
- **Procedure:** Loop: IN_P -> require SCHEMA, name_list; FOR -> require ROLE|USER, role_list; GRANT|REVOKE -> stop and parse DefACLAction; anything else -> syntax error at tok.
- **Examples:**
  - ALTER DEFAULT PRIVILEGES FOR ROLE a, b IN SCHEMA s FOR USER c GRANT SELECT ON TABLES TO u
  - ALTER DEFAULT PRIVILEGES IN s GRANT SELECT ON TABLES TO u  -- error at "s"
  - ALTER DEFAULT PRIVILEGES  -- error at end of input

### DP-07-06 · DefACLAction · gram.y 8278

- **Problem:** REVOKE [GRANT OPTION FOR]; unlike role REVOKE there is no 'ColId OPTION FOR' form, and no GRANTED BY anywhere; targets are plural keywords.
- **Lookahead:** 1
- **Procedure:** GRANT privileges ON target TO grantee_list [WITH GRANT OPTION]. REVOKE: if tok==GRANT -> GRANT OPTION FOR privileges; else privileges; then ON target FROM grantee_list [CASCADE|RESTRICT]. target: TABLES|FUNCTIONS|ROUTINES|SEQUENCES|TYPES|SCHEMAS|LARGE OBJECTS.
- **Examples:**
  - ALTER DEFAULT PRIVILEGES REVOKE GRANT OPTION FOR ALL PRIVILEGES ON LARGE OBJECTS FROM u CASCADE
  - ALTER DEFAULT PRIVILEGES REVOKE admin OPTION FOR SELECT ON TABLES FROM u  -- error at "OPTION"
  - ALTER DEFAULT PRIVILEGES GRANT SELECT ON LARGE OBJECT TO u  -- error at "OBJECT"

### DP-07-07 · IndexStmt (name / IF NOT EXISTS) · gram.y 8361

- **Problem:** IF_P is unreserved, so it can be the index name; Bison shifts NOT (state 3160) else reduces IF to ColId (only ON may follow).
- **Lookahead:** 2
- **Procedure:** After INDEX: optional CONCURRENTLY (type_func_name kw, never a name). If tok==IF_P and peek(1)==NOT (raw NOT; NOT_LA does not count) -> IF NOT EXISTS then required name (ColId). Else if tok in ColId -> name. Then require ON.
- **Examples:**
  - CREATE INDEX if ON t (a)  -- index named if
  - CREATE INDEX IF NOT EXISTS ON t (a)  -- error at "ON"
  - CREATE INDEX concurrently concurrently ON t (a)  -- error at second "concurrently"

### DP-07-08 · index_elem · gram.y 8444

- **Problem:** ColId column vs func_expr_windowless (function name may be IDENT/unreserved, qualified ColId, type_func_name kw, or a special keyword) vs '(' a_expr ')'.
- **Lookahead:** 2 + keyword category
- **Procedure:** tok=='(' -> '(' a_expr ')' (parens owned by the element). tok IDENT/unreserved: peek in {'(', '.', '['} -> func_expr_windowless (qualified func_name must then see '('), else column. tok col_name kw: if it is COALESCE EXTRACT GREATEST LEAST NULLIF NORMALIZE OVERLAY POSITION SUBSTRING TREAT TRIM XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON JSON_ARRAY JSON_OBJECT JSON_SCALAR JSON_SERIALIZE JSON_QUERY JSON_EXISTS JSON_VALUE MERGE_ACTION JSON_ARRAYAGG JSON_OBJECTAGG and peek=='(' -> that construct; peek in {'.','['} -> qualified func_name; else column. tok type_func_name kw: COLLATION+FOR -> COLLATION FOR(..); CURRENT_SCHEMA not followed by '(' -> SQL value function; else func_application (requires '('). Reserved starters CAST, CURRENT_DATE/TIME/TIMESTAMP, LOCALTIME[STAMP], CURRENT_ROLE/USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG -> func_expr_common_subexpr. Else error at tok.
- **Examples:**
  - CREATE INDEX ON t (t.a)  -- error at ")"
  - CREATE INDEX ON t (coalesce, coalesce(a, b), int, left(a, 2), current_schema)  -- accepted
  - CREATE INDEX ON t (row(a, b))  -- error at "("

### DP-07-09 · index_elem_options · gram.y 8424

- **Problem:** Optional opclass; alternative with reloptions decided only after any_name by '('; unreserved keywords (NULLS_P, FIRST_P, FILTER, OVER...) are valid opclass names.
- **Lookahead:** 1 (after filter)
- **Procedure:** Optional COLLATE any_name. If tok in ColId (NULLS_P yes, NULLS_LA no) -> any_name opclass; then if tok=='(' -> reloptions. Then optional ASC|DESC, then optional NULLS_LA (FIRST_P|LAST_P). A '(' without a preceding opclass is a syntax error at '('.
- **Examples:**
  - CREATE INDEX ON t (a nulls, b first)  -- opclasses nulls, first
  - CREATE INDEX ON t (a COLLATE "C" (x=1))  -- error at "("
  - CREATE INDEX ON t (f(a) FILTER (WHERE true))  -- FILTER opclass, error at "true"

### DP-07-10 · IndexStmt (tail clauses) · gram.y 8331

- **Problem:** Optional clauses in fixed order; NULLS FIRST after ')' is NULLS_LA and cannot start opt_unique_null_treatment.
- **Lookahead:** 1
- **Procedure:** After ')': [INCLUDE '(' index_elem list ')'] [NULLS_P [NOT] DISTINCT] [WITH reloptions] [TABLESPACE name] [WHERE a_expr], each at most once in this order, then statement end.
- **Examples:**
  - CREATE INDEX ON t (a) NULLS FIRST  -- error at "NULLS"
  - CREATE INDEX ON t (a) WHERE a > 0 TABLESPACE x  -- error at "TABLESPACE"
  - CREATE INDEX ON t (a) INCLUDE (b) WITH (x=1) NULLS DISTINCT  -- error at "NULLS"

### DP-07-11 · CreateFunctionStmt (RETURNS) · gram.y 8499

- **Problem:** RETURNS after the parameter list starts func_return, RETURNS TABLE, or the option RETURNS NULL ON NULL INPUT (state 4007).
- **Lookahead:** 2
- **Procedure:** FUNCTION only: if tok==RETURNS: peek(1)==TABLE -> RETURNS TABLE '(' table_func_column_list ')'; peek(1)==NULL_P -> no return clause (option loop consumes it); else RETURNS func_type (error at peek(1) if it starts no type). PROCEDURE: no return clause; RETURNS only as the option. After the first option, RETURNS is always the option.
- **Examples:**
  - CREATE FUNCTION f() RETURNS NULL ON NULL INPUT LANGUAGE sql AS 'select 1'
  - CREATE PROCEDURE p() RETURNS int AS ''  -- error at "int"
  - CREATE FUNCTION f() RETURNS NULL ON NULL INPUT RETURNS int  -- error at "int"

### DP-07-12 · func_name (17639) in CreateFunctionStmt / aggregate_with_argtypes · gram.y 8500

- **Problem:** func_name = type_function_name | ColId indirection: col_name keywords only with indirection, type_func_name keywords never qualified.
- **Lookahead:** 2
- **Procedure:** tok IDENT/unreserved: peek in {'.','['} -> ColId indirection else single name. col_name kw: indirection required (else error at the next token). type_func_name kw: single name. After an indirection containing '.\*' or a subscript: 'syntax error' at the current token (the one after the indirection, normally '(').
- **Examples:**
  - CREATE FUNCTION coalesce(int) RETURNS int AS ''  -- error at "("
  - CREATE FUNCTION public.coalesce(int) RETURNS int AS ''  -- accepted
  - CREATE FUNCTION a.\* () RETURNS int  -- syntax error at "(" (check_func_name)

### DP-07-13 · func_arg · gram.y 8646

*Corrected by review item R-07-REF-1.*

*Corrected: M0 step 2 consistency fix (step 2, DOUBLE PRECISION). Read literally, the fixed procedure took `double` before `precision` as a parameter name, which contradicts the review's own example `f(double precision precision)` and the plan's lesson "DOUBLE is a type only before PRECISION".*

- **Problem:** A leading type_function_name may be the parameter name or the start of the type. State 2771 is reached after a type_function_name in the first position and also after arg_class (same LR(0) kernel). It holds the items param_name: type_function_name •, GenericType: type_function_name • [attrs] opt_type_modifiers and func_type: type_function_name • attrs '%' TYPE_P. It shifts only '(' and '.'. It reduces the empty opt_type_modifiers only on ARRAY, DEFAULT, ORDER, '=', '[', ')' and ','. Its action is '$default reduce param_name', so on any other lookahead the identifier becomes the parameter name. After arg_class, on a lookahead that cannot start func_type (EOF, ';', operators, constants, reserved words, IN/OUT/INOUT/VARIADIC, ...), Bison then fails in 'func_arg: arg_class param_name • func_type' at that same token, and the argument is never completed. FIRST(func_type) = IDENT, unreserved, type_func_name, SETOF, BIGINT BIT BOOLEAN_P CHAR_P CHARACTER DEC DECIMAL_P FLOAT_P INT_P INTEGER INTERVAL JSON NATIONAL NCHAR NUMERIC REAL SMALLINT TIME TIMESTAMP VARCHAR (DOUBLE_P is unreserved).
- **Lookahead:** 2
- **Procedure:** 1. Parse an optional arg_class: IN [OUT] | OUT | INOUT | VARIADIC.
  2. If tok is not a type_function_name, or tok is DOUBLE_P and peek(1) is PRECISION, parse func_type and stop. Bison shifts DOUBLE_P into a state that also holds `Numeric: DOUBLE_P • PRECISION` and shifts PRECISION there, so `double precision` is always the type DOUBLE PRECISION, never a parameter name followed by a type.
  3. If tok is a type_function_name, decide by peek(1):
     (a) peek(1) is '(' or '.': tok starts the type (GenericType with typmods or attrs, or the %TYPE form).
     (b) peek(1) is one of ',', ')', '[', ARRAY, ORDER, DEFAULT, '=' (the LALR-merged set, valid in every func_arg context): tok is the whole GenericType name.
     (c) any other peek(1): tok is param_name (this matches the $default reduction). If no arg_class was parsed yet and the current token is IN_P, OUT_P, INOUT or VARIADIC, parse arg_class. func_type is then required. If the current token cannot start func_type, report the syntax error at that token before the argument counts as complete.
  4. Run the aggr_arg mode check only on a func_arg that was fully parsed.
- **Examples:**
  - CREATE FUNCTION f(double int, double double precision)  -- params named double
  - CREATE FUNCTION f(double precision precision)  -- error at second "precision"
  - CREATE FUNCTION f(a = 1)  -- unnamed param of type a with default 1
  - DROP AGGREGATE a(OUT foo  -- 'foo' is param_name: syntax error at end of input (position 25), no aggr_arg error
  - DROP AGGREGATE a(OUT foo = 1)  -- '=' completes the argument with type foo: aggr_arg error 0A000 at position 18

### DP-07-14 · arg_class · gram.y 8708

- **Problem:** IN_P followed by OUT_P forms one mode (INOUT).
- **Lookahead:** 1
- **Procedure:** After IN_P, if tok==OUT_P consume it into the same mode. Another mode keyword afterwards is an error (OUT_P/INOUT are col_name, IN_P/VARIADIC reserved: never names or types).
- **Examples:**
  - CREATE FUNCTION f(a in out int)
  - CREATE FUNCTION f(in out out int)  -- error at second "out"

### DP-07-15 · func_type · gram.y 8735

- **Problem:** type_function_name attrs is shared by GenericType and the %TYPE form; '%' decides; %TYPE requires at least one attr.
- **Lookahead:** 2
- **Procedure:** Optional SETOF. If tok in type_function_name and peek(1)=='.': consume name and ('.' ColLabel)+; if tok=='%' -> require TYPE_P (PercentTypeName, no array bounds after); else continue GenericType (opt_type_modifiers, array bounds/ARRAY). Otherwise parse Typename.
- **Examples:**
  - CREATE FUNCTION f(setof a.b%type) RETURNS setof a.b%type
  - CREATE FUNCTION f(x%type)  -- error at "%"
  - CREATE FUNCTION f(a.b%rowtype)  -- error at "rowtype"

### DP-07-16 · function_with_argtypes · gram.y 8579

- **Problem:** Four alternatives (name+args, bare type_func_name kw, bare ColId, ColId indirection); Bison decides by the token after the name (state 1591).
- **Lookahead:** 2
- **Procedure:** tok type_func_name kw: consume; '(' -> func_args else bare. tok ColId: consume; if tok in {'.','['} -> indirection, run check_func_name (syntax error at current token if '.\*'/subscript present), then '(' -> func_args else bare; else if tok=='(' and first token is IDENT/unreserved -> func_args; else bare (a col_name kw followed by '(' leaves '(' to the caller -> error there). Else error at tok.
- **Examples:**
  - DROP FUNCTION coalesce(int)  -- error at "("
  - ALTER FUNCTION left.x STABLE  -- error at "."
  - ALTER ROUTINE a.b[1] STRICT  -- syntax error at "STRICT"

### DP-07-17 · func_arg_with_default · gram.y 8750

- **Problem:** Defaults exist only in func_args_with_defaults (CREATE FUNCTION/PROCEDURE).
- **Lookahead:** 1
- **Procedure:** After func_arg in a with-defaults list: DEFAULT or '=' -> a_expr. In func_args (DROP/ALTER/GRANT/COMMENT ...) the list continues only with ',' or ')'.
- **Examples:**
  - CREATE FUNCTION f(a int = 1, b int DEFAULT 2)
  - DROP FUNCTION f(int = 1)  -- error at "="

### DP-07-18 · aggr_args · gram.y 8810

- **Problem:** Four alternatives after '('; ORDER BY may appear first or after direct args; no empty list.
- **Lookahead:** 1
- **Procedure:** '(' then: '\*' -> ')'; ORDER -> BY aggr_args_list ')'; else aggr_args_list then ORDER BY aggr_args_list ')' or ')'. Run the aggr_arg check as each arg completes, makeOrderedSetArgs right after the final ')'.
- **Examples:**
  - DROP AGGREGATE IF EXISTS a(\*), b(ORDER BY int), c(int, text ORDER BY int)
  - DROP AGGREGATE a()  -- error at ")"
  - DROP AGGREGATE a  -- error at end of input

### DP-07-19 · opt_createfunc_opt_list / opt_routine_body · gram.y 8852

*Corrected by review item R-07-OC-1.*

- **Problem:** Option list (no separators, empty allowed) followed by an optional body; options may not follow the body.
- **Lookahead:** 1
- **Procedure:** Loop while tok in {AS LANGUAGE TRANSFORM WINDOW CALLED RETURNS STRICT_P IMMUTABLE STABLE VOLATILE EXTERNAL SECURITY LEAKPROOF NOT COST ROWS SUPPORT SET RESET PARALLEL}, with NOT as raw kind. The loop is entered on the first token alone: Bison shifts NOT, RETURNS, EXTERNAL, SECURITY, CALLED and the rest on the first token and reports the error at the follower. NOT must then be followed by LEAKPROOF and RETURNS by NULL, but these followers are checked inside the item, not as a loop-entry condition; if the loop is entered only after checking the follower, the error lands one token too early. Then RETURN -> ReturnStmt; BEGIN_P -> require ATOMIC; else no body. ALTER FUNCTION uses the same loop restricted to common items, minimum one.
- **Examples:**
  - CREATE FUNCTION f() RETURNS int RETURN 1 IMMUTABLE  -- error at "IMMUTABLE"
  - CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN END  -- error at "END"
  - CREATE FUNCTION f() RETURNS int WITH (isStrict)  -- error at "WITH"
  - CREATE FUNCTION f() RETURNS int NOT NULL  -- error at "NULL" (37), not at "NOT"
  - CREATE FUNCTION f() RETURNS int RETURNS int  -- error at the second "int" (41)

### DP-07-20 · routine_body_stmt_list · gram.y 8998

- **Problem:** List terminated by END_P; every element needs ';'; empty statements allowed; END is a bare column label so a missing ';' after SELECT swallows END.
- **Lookahead:** 1
- **Procedure:** Loop until tok==END_P: tok==';' -> empty statement; tok==RETURN -> ReturnStmt; else stmt (TransactionStmtLegacy BEGIN/END excluded); then require ';' (error at the token found instead).
- **Examples:**
  - CREATE FUNCTION f() BEGIN ATOMIC ; ; SELECT 1; RETURN 2; END  -- accepted
  - CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1 END  -- error at end of input
  - CREATE PROCEDURE p() BEGIN ATOMIC BEGIN; END  -- error at second "BEGIN"

### DP-07-21 · AlterFunctionStmt vs RenameStmt/AlterOwnerStmt/AlterObjectSchemaStmt/AlterObjectDependsStmt · gram.y 9060

- **Problem:** Shared prefix ALTER FUNCTION|PROCEDURE|ROUTINE function_with_argtypes; SET SCHEMA is shared with FunctionSetResetClause 'SET SCHEMA Sconst' and generic SET schema = ... (state 2845).
- **Lookahead:** 3
- **Procedure:** After the signature: RENAME -> RenameStmt; OWNER -> AlterOwnerStmt; NO|DEPENDS -> AlterObjectDependsStmt; SET with peek(1)==SCHEMA: peek(2)==SCONST or in {TO,'=','.',FROM} -> option; peek(2) in ColId -> AlterObjectSchemaStmt; otherwise treat as option (error at peek(2)). Else >=1 common_func_opt_item (error at tok if none), then optional RESTRICT. After the first option SET SCHEMA is always the option form.
- **Examples:**
  - ALTER FUNCTION f() SET SCHEMA 'x'  -- option (search_path)
  - ALTER FUNCTION f() SET SCHEMA x  -- AlterObjectSchemaStmt
  - ALTER FUNCTION f() IMMUTABLE SET SCHEMA x  -- error at "x"

### DP-07-22 · opt_restrict · gram.y 9097

- **Problem:** RESTRICT may also be the ColId value of PARALLEL; at least one option must precede opt_restrict.
- **Lookahead:** 1
- **Procedure:** PARALLEL consumes exactly one ColId (RESTRICT allowed); after the option loop, optional RESTRICT, then statement end.
- **Examples:**
  - ALTER PROCEDURE p PARALLEL restrict RESTRICT  -- accepted
  - ALTER FUNCTION f() RESTRICT  -- error at "RESTRICT"

### DP-07-23 · RemoveFuncStmt / RemoveAggrStmt / RemoveOperStmt · gram.y 9115

- **Problem:** IF_P is unreserved: IF EXISTS vs an object/schema named if (state 1174).
- **Lookahead:** 2
- **Procedure:** After DROP FUNCTION|PROCEDURE|ROUTINE|AGGREGATE|OPERATOR: if tok==IF_P and peek(1)==EXISTS -> IF EXISTS; else IF starts the first name.
- **Examples:**
  - DROP FUNCTION if  -- function named if
  - DROP FUNCTION if exists  -- error at end of input
  - DROP OPERATOR if.+(int,int)  -- schema if

### DP-07-24 · RemoveOperStmt vs DropOpClassStmt(6928)/DropOpFamilyStmt(6953) · gram.y 9209

- **Problem:** CLASS and FAMILY are unreserved and may be an operator's schema (state 1182: '.' reduces to ColId).
- **Lookahead:** 2
- **Procedure:** After DROP OPERATOR: if tok in {CLASS,FAMILY} and peek(1) != '.' -> DROP OPERATOR CLASS/FAMILY [IF EXISTS] any_name USING name ...; else IF EXISTS check, then operator_with_argtypes_list.
- **Examples:**
  - DROP OPERATOR CLASS c USING btree
  - DROP OPERATOR class.+(int, int)  -- operator in schema class

### DP-07-25 · oper_argtypes · gram.y 9234

- **Problem:** NONE vs Typename on either side; single-argument form is grammatical but raises an error in its action.
- **Lookahead:** 1
- **Procedure:** '(' then: tok==NONE -> ',' Typename ')'; else Typename, then ')' -> raise 'missing argument' immediately (position of ')'), or ',' then NONE or Typename then ')'.
- **Examples:**
  - DROP OPERATOR +(int) garbage  -- missing argument at ")"
  - DROP OPERATOR +(NONE)  -- syntax error at ")"
  - DROP OPERATOR +(NONE, NONE)  -- syntax error at second "NONE"

### DP-07-26 · any_operator · gram.y 9251

- **Problem:** Right-recursive qualified operator; ColId qualifiers must each be followed by '.'.
- **Lookahead:** 1
- **Procedure:** While tok in ColId: consume, require '.'; then require all_Op: Op or one of '+' '-' '\*' '/' '%' '^' '\<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS (EQUALS_GREATER, COLON_EQUALS, TYPECAST are not operators here).
- **Examples:**
  - DROP OPERATOR a.b.\<=(x, y)
  - DROP OPERATOR => (int, int)  -- error at "=>"

### DP-07-27 · table_func_column / param_name · gram.y 9028

- **Problem:** param_name is type_function_name: col_name keywords cannot be parameter or TABLE column names; if they start a type they are taken as the type.
- **Lookahead:** 1
- **Procedure:** At a name position require IDENT|unreserved|type_func_name; a col_name kw there is either a type start (func_arg only; error then lands on the next token) or an immediate syntax error.
- **Examples:**
  - CREATE FUNCTION f() RETURNS TABLE (position int) AS 'x'  -- error at "position"
  - CREATE FUNCTION f(time int)  -- error at "int"
  - CREATE FUNCTION f() RETURNS TABLE (left int, double double precision) AS 'x'  -- accepted

### DP-07-28 · opt_or_replace / CREATE dispatch · gram.y 8559

- **Problem:** CREATE [OR REPLACE] is shared by FUNCTION, PROCEDURE, AGGREGATE, LANGUAGE, TRANSFORM, TRIGGER, RULE; UNIQUE/INDEX only start IndexStmt and do not take OR REPLACE.
- **Lookahead:** 1-2
- **Procedure:** After CREATE: OR -> require REPLACE, then dispatch on next token (FUNCTION|PROCEDURE -> CreateFunctionStmt). UNIQUE|INDEX directly after CREATE -> IndexStmt.
- **Examples:**
  - CREATE OR REPLACE PROCEDURE p() LANGUAGE sql AS ''
  - CREATE OR REPLACE UNIQUE INDEX ON t (a)  -- error at "UNIQUE"

### DP-07-29 · aggr_args vs old_aggr_definition (DefineStmt 6456/6468) · gram.y 8810

- **Problem:** CREATE AGGREGATE name '(' starts either aggr_args or old-style (IDENT = def_arg, ...).
- **Lookahead:** 2
- **Procedure:** After CREATE [OR REPLACE] AGGREGATE func_name '(' : tok==IDENT and peek(1)=='=' -> old_aggr_definition; else aggr_args followed by definition.
- **Examples:**
  - CREATE AGGREGATE a (basetype = int, sfunc = f, stype = int)
  - CREATE AGGREGATE a (x int) (sfunc = f, stype = int)

### DP-07-30 · schema_stmt context (CreateSchemaStmt OptSchemaEltList): GRANT allows GrantStmt only, and IndexStmt can be followed by another element · gram.y 1637

*Source: added from review item R-07-MDP-1.*

- **Problem:** IndexStmt and GrantStmt are also schema_stmt elements, but GrantRoleStmt and CreateFunctionStmt are not. Inside CREATE SCHEMA, the state after GRANT has only GrantStmt items, so the 'TO -> GrantRoleStmt' branch of the GRANT procedure must not apply there. IndexStmt's follow set there includes CREATE and GRANT (the next element), so the tail procedure's 'then statement end' is wrong in this context.
- **Procedure:** In the schema-element loop:
  - GRANT: parse privileges, then ON is required. TO (or anything other than ',' or ON) after the privilege list is a syntax error at that token. Example: 'CREATE SCHEMA s GRANT r TO u' -> error at "TO", position 25.
  - CREATE [UNIQUE] INDEX: parse IndexStmt; the optional tail ends at the first token that starts no later clause, and control returns to the element loop. CREATE or GRANT then starts the next element. Example: 'CREATE SCHEMA s CREATE INDEX ON t (a) WHERE a > 0 CREATE TABLE u (b int)' is accepted.
  - CREATE OR REPLACE is valid only before TRIGGER or VIEW forms. Example: 'CREATE SCHEMA s CREATE OR REPLACE FUNCTION f() RETURN 1' -> error at "FUNCTION", position 35.

### DP-07-31 · createfunc_opt_item arguments vs opt_routine_body (RETURN, BEGIN_P and ATOMIC are unreserved keywords) · gram.y 8938

*Source: added from review item R-07-MDP-2.*

- **Problem:** Several option arguments accept unreserved keywords: LANGUAGE NonReservedWord_or_Sconst, PARALLEL ColId, SUPPORT any_name, the SET var_list after ',' and RESET var_name. In those positions RETURN and BEGIN are plain names. Only RETURN or BEGIN in option-start position begins the SQL body.
- **Procedure:** Parse every option argument with its own nonterminal before the loop looks at RETURN or BEGIN. A var_list that continues after ',' takes RETURN or BEGIN as a var_value. Example: 'CREATE FUNCTION f() RETURNS int SET x = a, RETURN 1' -> syntax error at "1", position 51. Only when the option loop is at a token that starts no option does RETURN start ReturnStmt and BEGIN_P start BEGIN ATOMIC.

## Precedence

None in this chunk.

## Action checks

### CHK-07-01 · aggr_arg · gram.y 8773

*Corrected by review item R-07-REF-1, R-06-OC-4 (chunk 06).*

- **Message:** `aggregates cannot have output arguments`
- **SQLSTATE:** `0A000`
- **Position:** @1 = first token of the func_arg (parameter name if written first, else the mode keyword)
- **Condition:** func_arg mode is OUT, INOUT or IN OUT. Fires as soon as the argument is complete (consistent state 2764), before any syntax error at the following token; earlier arguments first. Bison has already read the token after the argument's type when the check runs (it needs that token to end the Typename), unless the type ends in %TYPE or ARRAY [ Iconst ], which end in consistent states. So a lexer error in that token comes first: `agg(OUT int 'x` reports the lexer error, while `agg(OUT int ARRAY[3] 'x` and `agg(OUT a.b%TYPE 'x` report 0A000 (T-06-040, CHK-06-06). It runs only on a func_arg that was fully parsed (DP-07-13). After arg_class, an identifier followed by anything other than '(', '.', ',', ')', '[', ARRAY, ORDER, DEFAULT or '=' is param_name (state 2771's $default reduction), and func_type is then still required. If that token cannot start func_type, Bison fails there, the argument is never completed and the ereport never runs. 'DROP AGGREGATE a(OUT foo' gives 'syntax error at end of input' at position 25 and no semantic error; 'DROP AGGREGATE a(OUT foo = 1)' does raise the 0A000 error at 18.

### CHK-07-02 · aggr_args -> makeOrderedSetArgs (19292) · gram.y 8825

*Corrected by review item R-06-OC-3 (chunk 06).*

- **Message:** `an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type`
- **SQLSTATE:** `0A000`
- **Position:** parser_errposition(firsto->location) at gram.y 19313, directly, not via exprLocation: @1 of the first ORDER BY argument
- **Condition:** Form '(' args ORDER BY args ')' whose last direct arg is VARIADIC, and (ordered list length != 1 or first ordered arg not VARIADIC or !equal() of the TypeNames). "Same type" means equal() on the TypeName nodes as the grammar builds them: it compares the names list (including the pg_catalog qualification that SystemTypeName adds), typmods, typemod, arrayBounds, setof and pct_type, and ignores locations. So `int` vs `int4` errors, while `int` vs `integer`, `int` vs `pg_catalog.int4` and `"any"` vs `"any"` pass. Fires right after the closing ')' (state 5394, no lookahead read); aggr_arg checks run earlier.

### CHK-07-03 · CreateFunctionStmt (RETURNS TABLE) -> mergeTableFuncParameters (19587) · gram.y 8522

- **Message:** `OUT and INOUT arguments aren't allowed in TABLE functions`
- **SQLSTATE:** `42601`
- **Position:** @1 of the first parameter whose mode is OUT, INOUT or IN OUT
- **Condition:** RETURNS TABLE alternative only. Fires when the whole statement reduces: after options/body have ended, before the statement terminator or a trailing invalid token is checked; syntax errors inside the statement come first.

### CHK-07-04 · function_with_argtypes (ColId indirection) -> check_func_name (19221) · gram.y 8614

- **Message:** `syntax error at or near "%s" | syntax error at end of input (parser_yyerror("syntax error"))`
- **SQLSTATE:** `42601`
- **Position:** current lookahead = first token after the indirection (always fetched in state 1591)
- **Condition:** Bare qualified name whose indirection contains '.\*' or a subscript [..] / [..:..].

### CHK-07-05 · oper_argtypes · gram.y 9237

- **Message:** `missing argument`
- **SQLSTATE:** `42601`
- **Position:** @3 = the closing ')'
- **Hint:** Use NONE to denote the missing argument of a unary operator.
- **Condition:** '(' Typename ')' with a single type; fires immediately after ')' (consistent state 3744), whatever follows. Shared by DROP/ALTER/COMMENT ON OPERATOR and opclass items.

### CHK-07-06 · func_name (cross, reached from CreateFunctionStmt, function_with_argtypes alt 1, aggregate_with_argtypes, index_elem -> func_expr_windowless -> func_application, part_elem 4718) -> check_func_name · gram.y 17643

*Corrected by review item R-07-OC-3.*

- **Message:** `syntax error at or near "%s"`
- **SQLSTATE:** `42601`
- **Position:** lookahead token after the indirection (normally '(')
- **Condition:** Qualified function name with '.\*' or a subscript, e.g. CREATE FUNCTION a.\* () -> at "(". In index_elem -> func_expr_windowless -> func_application -> func_name (and part_elem 4718) the automaton accepts subscripted or '.\*' names, and only this check rejects them, e.g. 'CREATE INDEX ON t (a[1](x))' -> syntax error at "(" (24).

### CHK-07-07 · RoleSpec (cross, via grantee, role_list, opt_granted_by, DefACLOption) · gram.y 17815

*Corrected by review items R-06-XT-9 (chunk 06) and R-15-OC-3 (chunk 15).*

- **Message:** `role name "none" is reserved`
- **SQLSTATE:** `42939`
- **Position:** @1 (the role token)
- **Condition:** NonReservedWord whose value is 'none' (keyword NONE or quoted "none"); fires immediately after that token, except when the token is a UIDENT (`U&"none"`) without UESCAPE: the filter has then already lexed the next token while looking for UESCAPE, so a lexer error in it comes first (T-06-039: `DROP OWNED BY U&"none" 'unterminated` gives unterminated quoted string at 24, while `DROP OWNED BY none 'unterminated` gives 42939 at 15). 'public' maps to ROLESPEC_PUBLIC without error.

### CHK-07-08 · qualified_name in IndexStmt relation_expr -> makeRangeVarFromQualifiedName (cross) · gram.y 19699

- **Message:** `improper qualified name (too many dotted names): %s`
- **SQLSTATE:** `42601`
- **Position:** @1 of the qualified_name
- **Condition:** ON a.b.c.d (4+ parts). If the indirection contains '.\*' or subscripts, check_qualified_name instead raises 'syntax error' at the lookahead token.

### CHK-07-09 · set_rest_more CATALOG_P Sconst (cross, via common_func_opt_item -> FunctionSetResetClause) · gram.y 1795

- **Message:** `current database cannot be changed`
- **SQLSTATE:** `0A000`
- **Position:** @2 (the string constant)
- **Condition:** Function option SET CATALOG 'x' in CREATE or ALTER FUNCTION.

### CHK-07-10 · opt_float (cross, via func_type/Typename/func_return/table_func_column) · gram.y 14909

- **Message:** `precision for type float must be at least 1 bit | precision for type float must be less than 54 bits`
- **SQLSTATE:** `22023`
- **Position:** @2 (the Iconst)
- **Condition:** FLOAT(p) with p \< 1 or p > 53 in any parameter, return or column type.

### CHK-07-11 · zone_value: ConstInterval Sconst opt_interval (cross; reached via common_func_opt_item -> FunctionSetResetClause -> set_rest_more 'TIME ZONE zone_value', in CREATE and ALTER FUNCTION) · gram.y 1936

*Source: added from review item R-07-MCHK-1.*

- **Message:** `time zone interval must be HOUR or HOUR TO MINUTE`
- **SQLSTATE:** `42601`
- **Position:** @3 = first token of opt_interval (e.g. DAY)
- **Condition:** Fires when opt_interval is present and its mask contains any field other than HOUR or MINUTE: YEAR, MONTH, DAY, SECOND, YEAR TO MONTH, DAY TO ..., HOUR TO SECOND, MINUTE TO SECOND. It fires when zone_value reduces (a consistent state), right after opt_interval ends and before the next token is checked. Example: 'ALTER FUNCTION f() SET TIME ZONE INTERVAL '1' DAY' -> position 47. 'HOUR TO MINUTE' is accepted.

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-07-001** · accept · `GRANT admin_role, SELECT (c) TO u1, CURRENT_USER WITH ADMIN OPTION, INHERIT FALSE, SET TRUE GRANTED BY CURRENT_ROLE`  
  GrantRoleStmt: privilege_list items (including SELECT (c)) are role names; ColLabel options including SET; GRANTED BY.
- **T-07-002** · reject · `GRANT a TO b WITH ordinality TRUE`  
  WITH before ORDINALITY is filtered to WITH_LA: syntax error at or near "WITH", position 14.
- **T-07-003** · accept · `GRANT r TO u WITH GRANT OPTION`  
  Raw parser: GrantRoleStmt with role option 'grant' (ColLabel incl. reserved); only execution rejects it.
- **T-07-004** · reject · `GRANT ALL TO r`  
  ALL forms exist only in GrantStmt, which needs ON: syntax error at or near "TO", position 11.
- **T-07-005** · reject · `REVOKE GRANT OPTION FOR r FROM u`  
  GRANT OPTION FOR exists only in RevokeStmt (needs ON): syntax error at or near "FROM", position 27.
- **T-07-006** · accept · `REVOKE option OPTION FOR r FROM u GRANTED BY v CASCADE`  
  ColId 'option' followed by OPTION selects RevokeRoleStmt alt 2; GRANTED BY then CASCADE.
- **T-07-007** · reject · `GRANT r TO none`  
  RoleSpec action: ERROR 42939 role name "none" is reserved, position 12.
- **T-07-008** · accept · `ALTER DEFAULT PRIVILEGES FOR ROLE a, b IN SCHEMA s1, s2 FOR USER c GRANT SELECT, UPDATE ON TABLES TO GROUP g, PUBLIC WITH GRANT OPTION`  
  Repeated DefACLOption in any order, grantee with GROUP, WITH GRANT OPTION.
- **T-07-009** · reject · `ALTER DEFAULT PRIVILEGES REVOKE admin OPTION FOR SELECT ON TABLES FROM u`  
  DefACLAction has no 'ColId OPTION FOR' form: syntax error at or near "OPTION", position 39.
- **T-07-010** · accept · `CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS i ON ONLY s.t USING btree (a COLLATE "C" text_pattern_ops DESC NULLS LAST, lower(b), (a + b) int4_ops (x = 1), current_date) INCLUDE (c) NULLS NOT DISTINCT WITH (fillfactor = 70) TABLESPACE ts WHERE a > 0`  
  All IndexStmt clauses in order; column, function, parenthesized expression with opclass+reloptions, and SQL value function elements.
- **T-07-011** · reject · `CREATE INDEX IF NOT EXISTS ON t (a)`  
  IF NOT EXISTS requires an index name: syntax error at or near "ON", position 28.
- **T-07-012** · accept · `CREATE INDEX if ON t (a nulls, b first)`  
  IF (not followed by NOT) is the index name; NULLS_P (not before FIRST/LAST) and FIRST are opclass names.
- **T-07-013** · reject · `CREATE INDEX ON t (t.a)`  
  Qualified name is parsed as func_name needing '(': syntax error at or near ")", position 23.
- **T-07-014** · reject · `CREATE INDEX ON t (f(a) FILTER (WHERE true))`  
  FILTER is an opclass, (WHERE ...) reloptions with ColLabel WHERE: syntax error at or near "true", position 39.
- **T-07-015** · reject · `CREATE INDEX ON t (a) NULLS FIRST`  
  NULLS before FIRST is NULLS_LA and cannot start opt_unique_null_treatment: syntax error at or near "NULLS", position 23.
- **T-07-016** · accept · `CREATE OR REPLACE FUNCTION s.f(IN a int, b OUT text, INOUT c int = 1, VARIADIC d int[] DEFAULT '{}', double double precision, t.c%TYPE, IN OUT e int) RETURNS SETOF record LANGUAGE sql STRICT IMMUTABLE PARALLEL SAFE COST 10 ROWS 5 SET search_path = public, pg_temp RESET work_mem AS 'select 1'`  
  Every func_arg shape, both default spellings, %TYPE, many options in free order.
- **T-07-017** · accept · `CREATE FUNCTION f()`  
  Alt 3: no RETURNS, no options and no body are required by the grammar.
- **T-07-018** · reject · `CREATE FUNCTION f(position int) RETURNS int AS 'x' LANGUAGE sql`  
  col_name keyword POSITION is neither param_name nor a type start: syntax error at or near "position", position 19.
- **T-07-019** · reject · `CREATE FUNCTION f(OUT a int) RETURNS TABLE (b int) garbage`  
  CreateFunctionStmt is reduced before the trailing token is rejected: ERROR 42601 OUT and INOUT arguments aren't allowed in TABLE functions, position 19.
- **T-07-020** · reject · `CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1 END`  
  END becomes a bare column label of SELECT 1 and ';' is missing: syntax error at end of input, position 71.
- **T-07-021** · reject · `CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC RETURN 1 END`  
  Every body statement needs ';': syntax error at or near "END", position 68.
- **T-07-022** · reject · `CREATE PROCEDURE p() RETURNS int AS ''`  
  Procedures have no return clause; RETURNS must start RETURNS NULL ON NULL INPUT: syntax error at or near "int", position 30.
- **T-07-023** · accept · `ALTER FUNCTION f() SET SCHEMA 'x'`  
  SET SCHEMA Sconst is a FunctionSetResetClause option (search_path), not AlterObjectSchemaStmt.
- **T-07-024** · reject · `ALTER ROUTINE a.b[1] STRICT`  
  check_func_name on 'ColId indirection' with a subscript: syntax error at or near "STRICT", position 22.
- **T-07-025** · reject · `ALTER FUNCTION f() RESTRICT`  
  alterfunc_opt_list needs at least one option: syntax error at or near "RESTRICT", position 20.
- **T-07-026** · reject · `DROP AGGREGATE a(x OUT int)`  
  aggr_arg check: ERROR 0A000 aggregates cannot have output arguments, position 18.
- **T-07-027** · reject · `DROP AGGREGATE a(VARIADIC int ORDER BY VARIADIC int4)`  
  makeOrderedSetArgs: int (pg_catalog.int4) is not equal() to int4: ERROR 0A000 an ordered-set aggregate with a VARIADIC direct argument must have one VARIADIC aggregated argument of the same data type, position 40.
- **T-07-028** · reject · `DROP AGGREGATE a()`  
  aggr_args has no empty form ((\*) is the zero-argument spelling): syntax error at or near ")", position 18.
- **T-07-029** · reject · `DROP OPERATOR +(int) garbage`  
  oper_argtypes alt 1 fires right after ')': ERROR 42601 missing argument, HINT Use NONE to denote the missing argument of a unary operator., position 20.
- **T-07-030** · accept · `DROP OPERATOR IF EXISTS public.+(int, NONE), -(NONE, int), ~~(text, text) CASCADE`  
  Qualified any_operator, both NONE forms, Op token, list plus CASCADE.
- **T-07-031** · reject · `DROP AGGREGATE a(OUT foo` · *review R-07-XT-1*  
  State 2771 makes $default reduce 'foo' to param_name, then hits EOF while func_type is still required. Result: 'syntax error at end of input', position 25. The aggr_arg check must NOT fire.
- **T-07-032** · reject · `DROP AGGREGATE a(OUT foo OUT int)` · *review R-07-XT-2*  
  OUT_P is in param_name's lookahead set, so 'foo' is the name and the second OUT cannot start func_type. Result: syntax error at or near "OUT", position 26, not the aggregate error.
- **T-07-033** · reject · `DROP AGGREGATE a(OUT foo = 1)` · *review R-07-XT-3*  
  '=' is in the LALR-merged opt_type_modifiers lookahead set, so 'foo' is the type and the argument completes. Result: ERROR 0A000 'aggregates cannot have output arguments', position 18 (fires before the syntax error at '=').
- **T-07-034** · reject · `CREATE SCHEMA s GRANT r TO u` · *review R-07-XT-4*  
  Only GrantStmt is a schema_stmt, so TO after the privilege list is invalid. Result: syntax error at or near "TO", position 25.
- **T-07-035** · accept · `CREATE SCHEMA s CREATE INDEX ON t (a) WHERE a > 0 CREATE TABLE u (b int)` · *review R-07-XT-5*  
  IndexStmt as a schema element; its WHERE clause is followed by the next element rather than by ';' or EOF.
- **T-07-036** · reject · `ALTER FUNCTION f() SET TIME ZONE INTERVAL '1' DAY` · *review R-07-XT-6*  
  zone_value action check reached through FunctionSetResetClause. Result: ERROR 42601 'time zone interval must be HOUR or HOUR TO MINUTE', position 47.
- **T-07-037** · reject · `CREATE FUNCTION f() RETURNS int NOT NULL` · *review R-07-XT-7*  
  Raw NOT is shifted as the start of NOT LEAKPROOF, so the error lands on the following token. Result: syntax error at or near "NULL", position 37, not at "NOT".
- **T-07-038** · reject · `CREATE INDEX ON t (a[1](x))` · *review R-07-XT-8*  
  The automaton accepts this as func_application. check_func_name on 'ColId indirection' with a subscript then calls parser_yyerror at the lookahead. Result: syntax error at or near "(", position 24.
- **T-07-039** · reject · `CREATE FUNCTION f() RETURNS int SET x = a, RETURN 1` · *review R-07-XT-9*  
  After ',' the unreserved RETURN is consumed as a var_value (NonReservedWord), not as the start of the body. Result: syntax error at or near "1", position 51.
- **T-07-040** · reject · `CREATE AGGREGATE a (type = int, sfunc = f)` · *review R-07-XT-10*  
  old_aggr_elem requires IDENT and TYPE is a keyword, so the aggr_args path is taken. 'type' becomes the GenericType of a DEFAULT-mode argument (the aggr_arg check passes), and '=' is invalid. Result: syntax error at or near "=", position 26.

## Notes

- **N-07-01:** How this was checked: every test and every example was run through a simulation of the REL_19 LALR(1) automaton. The tables came from bison 3.8.2 --report=state on origin/REL_19_STABLE gram.y, run in WSL Ubuntu-26.04. The simulation follows the base_yylex filter, default reductions, and Bison's rule that a consistent state reduces without fetching a lookahead. Error positions and the timing of action checks come from that simulation. Message texts come from the C actions. No files were created.
- **N-07-02:** There is no %prec in lines 8123-9283. bison --report=solved finds 1455 conflicts resolved by precedence, all in a_expr, b_expr, joined_table, col_name_keyword, simple_select, unreserved_keyword, json_\*, opt_existing_window_name, SelectStmt, relation_expr_opt_alias and c_expr. None is in a state that contains a chunk-7 item. So precedenceUses is empty. Precedence only matters inside the a_expr subtrees: defaults, RETURN, WHERE, index expressions and subscripts.
- **N-07-03:** Timing of checks, needed to get the first diagnostic right: Bison makes default reductions before it detects a syntax error, so a semantic check fires as soon as its construct is complete. The RD parser must run each check when the construct ends and before it validates the next token. Cases: aggr_arg (state 2764); oper_argtypes alt 1 (state 3744, right after ')'); makeOrderedSetArgs (state 5394, right after ')'); mergeTableFuncParameters, when the whole CreateFunctionStmt is reduced, which is after the tail but before the terminator.
- **N-07-04:** check_func_name and check_qualified_name both call parser_yyerror. Bison always fetches the lookahead in those states, so the message is 'syntax error at or near \<next token>' or 'syntax error at end of input'. Example: DROP FUNCTION a.b[1] gives 'syntax error at end of input'.
- **N-07-05:** Keyword-category tests must use the filtered token kinds. NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA belong to no keyword category, so they are never ColId or ColLabel. Examples: GRANT .. WITH format json fails at "format"; GRANT .. WITH ADMIN OPTION, nulls first TRUE fails at "nulls"; in (a nulls) NULLS is an opclass, but in (a nulls first) it is ordering.
- **N-07-06:** TypeName equality for makeOrderedSetArgs must mirror equal() on the TypeName nodes the Typename actions build. SQL type keywords become pg_catalog.\<internal name>: int and integer become int4, float and double precision become float8, char without length gets typmod 1, and varchar and character varying are the same type. Generic names stay as written, so int4 is not equal to int, but pg_catalog.int4 equals int. typmods are compared structurally with locations ignored. Array bounds count: [] and ARRAY are -1, [n] and ARRAY[n] are n. The setof and pct_type flags must also match.
- **N-07-07:** The raw parser accepts these, and they only fail later: CREATE FUNCTION f(); CREATE PROCEDURE p() WINDOW; GRANT SELECT (c) TO r; GRANT ALTER SYSTEM TO r; GRANT r TO u WITH GRANT OPTION; REVOKE foo OPTION FOR r FROM u; INCLUDE (b DESC NULLS LAST, lower(c)); DROP FUNCTION a.b.c.d(int); DROP OPERATOR +(int, NONE); CREATE INDEX ON t\* (a); CREATE INDEX ON ONLY (t) (a).
- **N-07-08:** The raw parser rejects these, which may be surprising: unqualified col_name keywords as function names, e.g. CREATE FUNCTION coalesce(int); col_name keywords as parameter names (position, json, time); CREATE INDEX ON t ((a, b)) fails at ','; CREATE INDEX ON t (row(a,b)) and (timestamp(3)) fail at '('; CREATE FUNCTION ... WITH (isStrict) fails at WITH; options written after a SQL body; GRANT r TO GROUP g fails at GROUP, because GROUP is allowed only in grantee_list.
- **N-07-09:** Clause order is fixed in these places. IndexStmt tail: INCLUDE, NULLS [NOT] DISTINCT, WITH, TABLESPACE, WHERE. CREATE FUNCTION: name, params, [RETURNS clause], options (any order, may repeat), [body]. ALTER FUNCTION: one or more options, then RESTRICT. Role GRANT: role_list, [WITH opts], [GRANTED BY]. Role REVOKE: role_list, [GRANTED BY], [CASCADE|RESTRICT]. DefACLAction never takes GRANTED BY.
- **N-07-10:** CST: index_elem alt 3 consumes the outer parentheses of an expression index element, so they belong to IndexElementSyntax and not to an expression node. IN OUT is two mode tokens. RETURNS NULL ON NULL INPUT is always a FunctionOption and never a return clause. Empty statements in BEGIN ATOMIC are a RoutineBodyStatementSyntax with a missing statement plus its ';'. RETURNS TABLE columns stay TableFunctionColumnSyntax; only the semantic layer merges them into parameters as mode TABLE.
- **N-07-11:** Reuse in other chunks: index_elem in ExclusionConstraintElem (4554), followed by WITH; index_params in opt_conf_expr (12619); opt_asc_desc and opt_nulls_order in sortby (13505); opt_collate in part_elem (4707); param_name in func_arg_expr (17017/17027); func_type in def_arg (6642) and operator_def_arg (10501); function_with_argtypes in privilege_target, COMMENT, SECURITY LABEL, ALTER EXTENSION, CREATE CAST/TRANSFORM and opclass_item; opt_definition in column and table constraints, CREATE/ALTER PUBLICATION and SUBSCRIPTION; opt_or_replace in CreatePLangStmt, CreateTrigStmt, DefineStmt, CreateTransformStmt and RuleStmt; access_method_clause in EXCLUDE constraints (4379); any_operator in CREATE OPERATOR (DefineStmt 6481), ExclusionConstraintElem (4554/4559), opclass_item (6801; operator_with_argtypes at 6814) and OPERATOR '(' any_operator ')' in qual_Op/qual_all_Op/subquery_Op (16956ff). *(corrected by R-07-OC-5)*
- **N-07-12:** Error positions are 1-based character offsets: code points, not bytes and not UTF-16 units. For 'at end of input' the position is the input length + 1. The token text in the message is the source text as typed, so filtered \*_LA tokens print their original spelling.
- **N-07-13:** Environment: WSL Ubuntu-26.04 has bison 3.8.2, flex, gcc, make and pkg-config. With libreadline-dev now installed, a REL_19 build there should be possible for later verification against real PostgreSQL. No build was done here because this task is read-only.

## Cross-references

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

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

## Review items

Every item of the adversarial review ([verify 7](../planning/workflows/gram19-rd-spec/agents/22-verify-7-grantee-list.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** Highly reliable: every test and decision example agrees with a simulation of the REL_19 automaton, but the func_arg procedure ignores state 2771's $default reduction to param_name, so it gives the wrong first diagnostic for malformed OUT/INOUT aggregate arguments; the spec also misses the CREATE SCHEMA element context and the zone_value action check reachable through SET TIME ZONE.

### Refuted decision procedures

#### R-07-REF-1 · func_arg (when an aggr_arg check follows)

- **Why:** State 2771 is reached after a type_function_name in the first position and also after arg_class (same LR(0) kernel). It holds the items param_name: type_function_name •, GenericType: type_function_name • [attrs] opt_type_modifiers and func_type: type_function_name • attrs '%' TYPE_P. It shifts only '(' and '.'. It reduces the empty opt_type_modifiers only on ARRAY, DEFAULT, ORDER, '=', '[', ')' and ','. Its action is '$default reduce param_name'. On any other lookahead (EOF, ';', operators, constants, reserved words, IN/OUT/INOUT/VARIADIC, ...) Bison makes the identifier the parameter name and then fails in 'func_arg: arg_class param_name • func_type' at that same token. The argument is never completed, so the ereport in aggr_arg never runs. The spec's procedure takes the identifier as the type, completes the argument and fires the check too early. If the next token is one of ARRAY, DEFAULT, ORDER, '=', '[', ')' or ',', the argument really is completed: 'DROP AGGREGATE a(OUT foo = 1)' does raise the 0A000 error at 18. I checked this against a bison 3.8.2 --report=itemsets,lookaheads run on REL_19 gram.y and against a simulation of the automaton.
- **Counterexample:** DROP AGGREGATE a(OUT foo -- Bison reports 'syntax error at end of input' at position 25 and no semantic error. The spec procedure goes: after arg_class OUT, 'foo' is followed by EOF, which is not in FIRST(func_type), so 'foo' becomes the type and the argument is complete. The aggr_arg check then reports 'aggregates cannot have output arguments' at position 18. Three more inputs diverge the same way: 'DROP AGGREGATE a(OUT foo OUT int)' (Bison: syntax error at "OUT", position 26), 'DROP AGGREGATE a(OUT foo + 1)' (at "+", 26) and 'DROP AGGREGATE a(INOUT x 1)' (at "1", 26).
- **Fixed procedure:** 1. Parse an optional arg_class: IN [OUT] | OUT | INOUT | VARIADIC.
  2. If tok is not a type_function_name, parse func_type and stop.
  3. If tok is a type_function_name, decide by peek(1):
     (a) peek(1) is '(' or '.': tok starts the type (GenericType with typmods or attrs, or the %TYPE form).
     (b) peek(1) is one of ',', ')', '[', ARRAY, ORDER, DEFAULT, '=' (the LALR-merged set, valid in every func_arg context): tok is the whole GenericType name.
     (c) any other peek(1): tok is param_name (this matches the $default reduction). If no arg_class was parsed yet and the current token is IN_P, OUT_P, INOUT or VARIADIC, parse arg_class. func_type is then required. If the current token cannot start func_type, report the syntax error at that token before the argument counts as complete.
  4. Run the aggr_arg mode check only on a func_arg that was fully parsed.
- **Applied:** DP-07-13, CHK-07-01. DP-07-13's problem now states state 2771's real actions and its procedure is the fixed procedure (the verified examples stay; the counterexample and the review's '=' contrast case are added), and CHK-07-01 fires only on a fully parsed func_arg. M0 step 2 added DOUBLE_P PRECISION to step 2, which the fixed procedure missed (see the marker on DP-07-13).

### Missing decision procedures

- **R-07-MDP-1:** added verbatim as DP-07-30.
- **R-07-MDP-2:** added verbatim as DP-07-31.

### Missing action checks

- **R-07-MCHK-1:** added verbatim as CHK-07-11.

### Extra tests

R-07-XT-1 … R-07-XT-10 are added verbatim as T-07-031 … T-07-040.

### Other corrections

#### R-07-OC-1

> opt_createfunc_opt_list / opt_routine_body: the parenthetical '(NOT as raw kind followed by LEAKPROOF; RETURNS must be followed by NULL)' must not be read as a loop-entry condition. Bison shifts NOT, RETURNS, EXTERNAL, SECURITY, CALLED and the rest on the first token alone and reports the error at the follower. 'CREATE FUNCTION f() RETURNS int NOT NULL' -> error at "NULL" (37). 'CREATE FUNCTION f() RETURNS int RETURNS int' -> error at the second "int" (41). If the loop is entered only after checking the follower, both errors land one token too early.

- **Applied:** DP-07-19. The loop is now entered on the first token alone, the LEAKPROOF/NULL followers are checked inside the item, and the two examples are added.

#### R-07-OC-2

> CST, FunctionParameterSyntax (func_arg/arg_class): the slot order (ModeKeyword?, SecondModeKeyword?, NameToken?, Type, Default?) cannot hold 'param_name arg_class func_type' (e.g. 'b OUT text', 'e IN OUT int') in source order, which breaks full-fidelity round-tripping. It needs separate LeadingMode?/Name?/TrailingMode? slots, or two node kinds.

- **Applied:** func_arg, arg_class. The node mapping now has separate LeadingMode?/Name?/TrailingMode? slots in source order (the review's first option; two node kinds were not chosen).

#### R-07-OC-3

> Action check at 17643 (check_func_name via func_name): the list of paths that reach it omits index_elem -> func_expr_windowless -> func_application -> func_name (and part_elem 4718). There the automaton accepts subscripted or '.\*' names, and only this check rejects them, e.g. 'CREATE INDEX ON t (a[1](x))' -> syntax error at "(" (24).

- **Applied:** CHK-07-06. Its path list now includes index_elem (func_expr_windowless -> func_application) and part_elem 4718, and the condition gives the 'CREATE INDEX ON t (a[1](x))' example.

#### R-07-OC-4

> CST, OperatorArgumentTypesSyntax: one slot cannot be either a TypeNameSyntax or a NONE token without a wrapper (e.g. a closed OperatorArgumentSyntax: TypeArgument | NoneArgument). Comma and Right must also be optional, to represent the grammatical single-argument alternative '(' Typename ')' that raises 'missing argument'.

- **Applied:** oper_argtypes. The node mapping wraps each side in a closed OperatorArgumentSyntax (TypeArgument | NoneArgument) and makes Comma and Right optional.

#### R-07-OC-5

> Reuse notes are incomplete. access_method_clause is also used by EXCLUDE constraints (4379). any_operator is also used by CREATE OPERATOR (DefineStmt 6481), ExclusionConstraintElem (4554/4559), opclass_item (6801; operator_with_argtypes at 6814) and OPERATOR '(' any_operator ')' in qual_Op/qual_all_Op/subquery_Op (16956ff).

- **Applied:** N-07-11. The reuse note now lists access_method_clause in EXCLUDE constraints and the other users of any_operator.

#### R-07-OC-6

> Verification: the 30 spec tests, every decision-point example and the notes' accept/reject lists all match a simulation of the REL_19 bison 3.8.2 tables (filtered tokens and default reductions). The semantic events fire at the claimed times, and the 1455 precedence-resolved conflicts include none in a chunk-7 state, as claimed.

- **Applied:** none. Confirmation only; nothing in the spec changes.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
