# gram19-rd-spec / verify 7: grantee_list…

> Verbatim rendering of agent `a1301c3ba3559e1e8` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`22-verify-7-grantee-list.json`](22-verify-7-grantee-list.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**: func_arg (when an aggr_arg check follows)

**counterexample**:

DROP AGGREGATE a(OUT foo -- Bison reports 'syntax error at end of input' at position 25 and no semantic error. The spec procedure goes: after arg_class OUT, 'foo' is followed by EOF, which is not in FIRST(func_type), so 'foo' becomes the type and the argument is complete. The aggr_arg check then reports 'aggregates cannot have output arguments' at position 18. Three more inputs diverge the same way: 'DROP AGGREGATE a(OUT foo OUT int)' (Bison: syntax error at "OUT", position 26), 'DROP AGGREGATE a(OUT foo + 1)' (at "+", 26) and 'DROP AGGREGATE a(INOUT x 1)' (at "1", 26).

**why**:

State 2771 is reached after a type_function_name in the first position and also after arg_class (same LR(0) kernel). It holds the items param_name: type_function_name •, GenericType: type_function_name • [attrs] opt_type_modifiers and func_type: type_function_name • attrs '%' TYPE_P. It shifts only '(' and '.'. It reduces the empty opt_type_modifiers only on ARRAY, DEFAULT, ORDER, '=', '[', ')' and ','. Its action is '$default reduce param_name'. On any other lookahead (EOF, ';', operators, constants, reserved words, IN/OUT/INOUT/VARIADIC, ...) Bison makes the identifier the parameter name and then fails in 'func_arg: arg_class param_name • func_type' at that same token. The argument is never completed, so the ereport in aggr_arg never runs. The spec's procedure takes the identifier as the type, completes the argument and fires the check too early. If the next token is one of ARRAY, DEFAULT, ORDER, '=', '[', ')' or ',', the argument really is completed: 'DROP AGGREGATE a(OUT foo = 1)' does raise the 0A000 error at 18. I checked this against a bison 3.8.2 --report=itemsets,lookaheads run on REL_19 gram.y and against a simulation of the automaton.

**fixedProcedure**:

1. Parse an optional arg_class: IN [OUT] | OUT | INOUT | VARIADIC.
2. If tok is not a type_function_name, parse func_type and stop.
3. If tok is a type_function_name, decide by peek(1):
   (a) peek(1) is '(' or '.': tok starts the type (GenericType with typmods or attrs, or the %TYPE form).
   (b) peek(1) is one of ',', ')', '[', ARRAY, ORDER, DEFAULT, '=' (the LALR-merged set, valid in every func_arg context): tok is the whole GenericType name.
   (c) any other peek(1): tok is param_name (this matches the $default reduction). If no arg_class was parsed yet and the current token is IN_P, OUT_P, INOUT or VARIADIC, parse arg_class. func_type is then required. If the current token cannot start func_type, report the syntax error at that token before the argument counts as complete.
4. Run the aggr_arg mode check only on a func_arg that was fully parsed.


### missingDecisionPoints (2)

#### missingDecisionPoints [1]

**nonterminal**:

schema_stmt context (CreateSchemaStmt OptSchemaEltList): GRANT allows GrantStmt only, and IndexStmt can be followed by another element

**line**: 1637

**problem**:

IndexStmt and GrantStmt are also schema_stmt elements, but GrantRoleStmt and CreateFunctionStmt are not. Inside CREATE SCHEMA, the state after GRANT has only GrantStmt items, so the 'TO -> GrantRoleStmt' branch of the GRANT procedure must not apply there. IndexStmt's follow set there includes CREATE and GRANT (the next element), so the tail procedure's 'then statement end' is wrong in this context.

**procedure**:

In the schema-element loop:
- GRANT: parse privileges, then ON is required. TO (or anything other than ',' or ON) after the privilege list is a syntax error at that token. Example: 'CREATE SCHEMA s GRANT r TO u' -> error at "TO", position 25.
- CREATE [UNIQUE] INDEX: parse IndexStmt; the optional tail ends at the first token that starts no later clause, and control returns to the element loop. CREATE or GRANT then starts the next element. Example: 'CREATE SCHEMA s CREATE INDEX ON t (a) WHERE a > 0 CREATE TABLE u (b int)' is accepted.
- CREATE OR REPLACE is valid only before TRIGGER or VIEW forms. Example: 'CREATE SCHEMA s CREATE OR REPLACE FUNCTION f() RETURN 1' -> error at "FUNCTION", position 35.

#### missingDecisionPoints [2]

**nonterminal**: createfunc_opt_item arguments vs opt_routine_body (RETURN, BEGIN_P and ATOMIC are unreserved keywords)

**line**: 8938

**problem**:

Several option arguments accept unreserved keywords: LANGUAGE NonReservedWord_or_Sconst, PARALLEL ColId, SUPPORT any_name, the SET var_list after ',' and RESET var_name. In those positions RETURN and BEGIN are plain names. Only RETURN or BEGIN in option-start position begins the SQL body.

**procedure**:

Parse every option argument with its own nonterminal before the loop looks at RETURN or BEGIN. A var_list that continues after ',' takes RETURN or BEGIN as a var_value. Example: 'CREATE FUNCTION f() RETURNS int SET x = a, RETURN 1' -> syntax error at "1", position 51. Only when the option loop is at a token that starts no option does RETURN start ReturnStmt and BEGIN_P start BEGIN ATOMIC.


### missingActionChecks (1)

#### missingActionChecks [1]

**nonterminal**:

zone_value: ConstInterval Sconst opt_interval (cross; reached via common_func_opt_item -> FunctionSetResetClause -> set_rest_more 'TIME ZONE zone_value', in CREATE and ALTER FUNCTION)

**line**: 1936

**message**: time zone interval must be HOUR or HOUR TO MINUTE

**sqlstate**: 42601

**position**: @3 = first token of opt_interval (e.g. DAY)

**condition**:

Fires when opt_interval is present and its mask contains any field other than HOUR or MINUTE: YEAR, MONTH, DAY, SECOND, YEAR TO MONTH, DAY TO ..., HOUR TO SECOND, MINUTE TO SECOND. It fires when zone_value reduces (a consistent state), right after opt_interval ends and before the next token is checked. Example: 'ALTER FUNCTION f() SET TIME ZONE INTERVAL '1' DAY' -> position 47. 'HOUR TO MINUTE' is accepted.


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: DROP AGGREGATE a(OUT foo

**expect**: reject

**reason**:

State 2771 makes $default reduce 'foo' to param_name, then hits EOF while func_type is still required. Result: 'syntax error at end of input', position 25. The aggr_arg check must NOT fire.

#### extraTests [2]

**sql**: DROP AGGREGATE a(OUT foo OUT int)

**expect**: reject

**reason**:

OUT_P is in param_name's lookahead set, so 'foo' is the name and the second OUT cannot start func_type. Result: syntax error at or near "OUT", position 26, not the aggregate error.

#### extraTests [3]

**sql**: DROP AGGREGATE a(OUT foo = 1)

**expect**: reject

**reason**:

'=' is in the LALR-merged opt_type_modifiers lookahead set, so 'foo' is the type and the argument completes. Result: ERROR 0A000 'aggregates cannot have output arguments', position 18 (fires before the syntax error at '=').

#### extraTests [4]

**sql**: CREATE SCHEMA s GRANT r TO u

**expect**: reject

**reason**:

Only GrantStmt is a schema_stmt, so TO after the privilege list is invalid. Result: syntax error at or near "TO", position 25.

#### extraTests [5]

**sql**: CREATE SCHEMA s CREATE INDEX ON t (a) WHERE a > 0 CREATE TABLE u (b int)

**expect**: accept

**reason**: IndexStmt as a schema element; its WHERE clause is followed by the next element rather than by ';' or EOF.

#### extraTests [6]

**sql**: ALTER FUNCTION f() SET TIME ZONE INTERVAL '1' DAY

**expect**: reject

**reason**:

zone_value action check reached through FunctionSetResetClause. Result: ERROR 42601 'time zone interval must be HOUR or HOUR TO MINUTE', position 47.

#### extraTests [7]

**sql**: CREATE FUNCTION f() RETURNS int NOT NULL

**expect**: reject

**reason**:

Raw NOT is shifted as the start of NOT LEAKPROOF, so the error lands on the following token. Result: syntax error at or near "NULL", position 37, not at "NOT".

#### extraTests [8]

**sql**: CREATE INDEX ON t (a[1](x))

**expect**: reject

**reason**:

The automaton accepts this as func_application. check_func_name on 'ColId indirection' with a subscript then calls parser_yyerror at the lookahead. Result: syntax error at or near "(", position 24.

#### extraTests [9]

**sql**: CREATE FUNCTION f() RETURNS int SET x = a, RETURN 1

**expect**: reject

**reason**:

After ',' the unreserved RETURN is consumed as a var_value (NonReservedWord), not as the start of the body. Result: syntax error at or near "1", position 51.

#### extraTests [10]

**sql**: CREATE AGGREGATE a (type = int, sfunc = f)

**expect**: reject

**reason**:

old_aggr_elem requires IDENT and TYPE is a keyword, so the aggr_args path is taken. 'type' becomes the GenericType of a DEFAULT-mode argument (the aggr_arg check passes), and '=' is invalid. Result: syntax error at or near "=", position 26.


### otherCorrections (6)

- opt_createfunc_opt_list / opt_routine_body: the parenthetical '(NOT as raw kind followed by LEAKPROOF; RETURNS must be followed by NULL)' must not be read as a loop-entry condition. Bison shifts NOT, RETURNS, EXTERNAL, SECURITY, CALLED and the rest on the first token alone and reports the error at the follower. 'CREATE FUNCTION f() RETURNS int NOT NULL' -> error at "NULL" (37). 'CREATE FUNCTION f() RETURNS int RETURNS int' -> error at the second "int" (41). If the loop is entered only after checking the follower, both errors land one token too early.
- CST, FunctionParameterSyntax (func_arg/arg_class): the slot order (ModeKeyword?, SecondModeKeyword?, NameToken?, Type, Default?) cannot hold 'param_name arg_class func_type' (e.g. 'b OUT text', 'e IN OUT int') in source order, which breaks full-fidelity round-tripping. It needs separate LeadingMode?/Name?/TrailingMode? slots, or two node kinds.
- Action check at 17643 (check_func_name via func_name): the list of paths that reach it omits index_elem -> func_expr_windowless -> func_application -> func_name (and part_elem 4718). There the automaton accepts subscripted or '.*' names, and only this check rejects them, e.g. 'CREATE INDEX ON t (a[1](x))' -> syntax error at "(" (24).
- CST, OperatorArgumentTypesSyntax: one slot cannot be either a TypeNameSyntax or a NONE token without a wrapper (e.g. a closed OperatorArgumentSyntax: TypeArgument | NoneArgument). Comma and Right must also be optional, to represent the grammatical single-argument alternative '(' Typename ')' that raises 'missing argument'.
- Reuse notes are incomplete. access_method_clause is also used by EXCLUDE constraints (4379). any_operator is also used by CREATE OPERATOR (DefineStmt 6481), ExclusionConstraintElem (4554/4559), opclass_item (6801; operator_with_argtypes at 6814) and OPERATOR '(' any_operator ')' in qual_Op/qual_all_Op/subquery_Op (16956ff).
- Verification: the 30 spec tests, every decision-point example and the notes' accept/reject lists all match a simulation of the REL_19 bison 3.8.2 tables (filtered tokens and default reductions). The semantic events fire at the claimed times, and the 1455 precedence-resolved conflicts include none in a chunk-7 state, as claimed.

### verdict

Highly reliable: every test and decision example agrees with a simulation of the REL_19 automaton, but the func_arg procedure ignores state 2771's $default reduction to param_name, so it gives the wrong first diagnostic for malformed OUT/INOUT aggregate arguments; the spec also misses the CREATE SCHEMA element context and the zone_value action check reachable through SET TIME ZONE.
