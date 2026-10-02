# gram19-rd-spec / verify 12: joined_table…

> Verbatim rendering of agent `a8e7e3deeb5086ca8` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`27-verify-12-joined-table.json`](27-verify-12-joined-table.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**: func_alias_clause

**counterexample**: SELECT * FROM f() AS x(1 'abc

**why**:

The procedure says to peek t1 and t2 before deciding. In Bison's state after AS ColId '(' there is no reduction, so a non-ColId t1 (here ICONST 1) is diagnosed at once: syntax error at or near "1", position 24. Bison never asks for t2. An RD that peeks t2 eagerly lexes the unterminated literal and reports 'unterminated quoted string' at position 26 instead. The same applies to an unterminated /* comment after t1. All the other 2-token lookaheads in the spec (VALUES '(', ROWS FROM, CURRENT OF, XMLNAMESPACES '(', NESTED PATH/SCONST, DOUBLE PRECISION, ConstTypename keyword+next) are safe, because Bison shifts the first token and reads the second anyway.

**fixedProcedure**:

After '(' (with or without the ColId alias) look only at t1. If t1 is not a ColId, take the TableFuncElementList path and report a syntax error at t1. Only when t1 is a ColId, peek t2, which is exactly when Bison reads it: t2 in {',', ')'} means name_list; otherwise TableFuncElementList (ColId Typename [COLLATE any_name] {, ...}). In general the RD lexer must be on-demand and never scan a token that Bison would not have requested.


### missingDecisionPoints (2)

#### missingDecisionPoints [1]

**nonterminal**: table_ref LATERAL '(' (boundary of joined_table DP1)

**line**: 13921

**problem**:

DP1's ParseParen applies only to a bare '(' at table_ref level. After LATERAL_P, '(' may start only select_with_parens. A parenthesised join and an aliased inner subquery are both errors there. If an RD reuses ParseParen after LATERAL, it accepts or mis-locates errors. Bison gives: 'FROM LATERAL (a JOIN b ON true)' -> syntax error at "a" (position 24); 'FROM LATERAL ((SELECT 1) x JOIN t ON true)' -> syntax error at "x" (position 35).

**procedure**:

After LATERAL_P: if cur=='(' parse select_with_parens only. Eat '('. If cur=='(' recurse (select_with_parens only). Elif cur in {SELECT, TABLE, WITH, WITH_LA}, or cur==VALUES (then '(' is mandatory), parse select_no_parens. Else report a syntax error at cur. After an inner select_with_parens accept only ')' or the continuation set {UNION, INTERSECT, EXCEPT, ORDER, LIMIT, OFFSET, FETCH, FOR}; anything else (alias, join keyword) is an error at that token. Then opt_alias_clause (name list only). Otherwise LATERAL must be followed by func_table, xmltable or json_table.

#### missingDecisionPoints [2]

**nonterminal**: tablesample_clause (method func_name)

**line**: 14272

**problem**:

The DP only says 'TABLESAMPLE func_name'. The keyword-category rules of func_name decide where the error lands, and check_func_name raises parser_yyerror at the '(' lookahead. Bison results: 'TABLESAMPLE int (1)' -> error at '(' (position 33); 'TABLESAMPLE left (1)' accepted; 'TABLESAMPLE left.x (1)' -> error at '.'; 'TABLESAMPLE int.x (1)' accepted; 'TABLESAMPLE s.* (1)' -> syntax error at or near "(" from check_func_name.

**procedure**:

After TABLESAMPLE: if cur is a type_function_name (IDENT/unreserved/type_func_name) and next=='(', the method is a single name. Elif cur is a ColId (IDENT/unreserved/col_name) and next in {'.', '['}, parse ColId indirection, then run check_func_name: any non-String element gives 'syntax error at or near' the current token, i.e. the '('. Otherwise report a syntax error at the first token that fits neither form. Then '(' expr_list (>=1) ')' [REPEATABLE '(' a_expr ')'].


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: SELECT * FROM JSON_TABLE(j, '$' COLUMNS ("nested" path))

**expect**: accept

**reason**:

Only the unquoted keyword pair NESTED PATH is forced into a nested column. Quoting either word, or writing nested pg_catalog.path, gives a regular column named nested of type path.

#### extraTests [2]

**sql**: SELECT * FROM LATERAL (a JOIN b ON true)

**expect**: reject

**reason**: LATERAL '(' admits only select_with_parens: syntax error at or near "a", position 24.

#### extraTests [3]

**sql**: SELECT * FROM ((SELECT 1) UNION SELECT 2 JOIN t ON true)

**expect**: reject

**reason**:

JOIN is a bare column label, so it becomes the alias of 2 in the second SELECT's target list: syntax error at or near "t", position 47 (not at JOIN).

#### extraTests [4]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int PATH 'a' PATH 'b' NOT IN)

**expect**: reject

**reason**:

NOT before IN becomes NOT_LA, which ends the option list. The column is default-reduced on that token: 42601 only one PATH value per column is allowed, position 62, before the syntax error at NOT.

#### extraTests [5]

**sql**: SELECT * FROM XMLTABLE('/r' PASSING x COLUMNS a int PATH 'a' PATH 'b' NOT x)

**expect**: reject

**reason**:

A plain NOT keeps the option list open, so the column checks never run: syntax error at or near "x", position 75. An RD that checks duplicates eagerly would report the PATH error instead.

#### extraTests [6]

**sql**: SELECT * FROM a.b.c.d 1

**expect**: reject

**reason**:

qualified_name is default-reduced on the invalid lookahead, so makeRangeVarFromQualifiedName fires first: 42601 improper qualified name (too many dotted names): a.b.c.d, position 15.

#### extraTests [7]

**sql**: SELECT * FROM f() AS x(1 'abc

**expect**: reject

**reason**:

Bison fails at t1 without lexing further: syntax error at or near "1", position 24, not an unterminated-literal lexer error.

#### extraTests [8]

**sql**: SELECT * FROM t TABLESAMPLE int (1)

**expect**: reject

**reason**:

A col_name keyword cannot be an unqualified func_name: syntax error at or near "(", position 33. TABLESAMPLE left (1) is accepted.

#### extraTests [9]

**sql**: SELECT * FROM JSON_TABLE(j, '$' COLUMNS (a jsonb FORMAT JSON ENCODING foo x))

**expect**: reject

**reason**:

json_format_clause reduces in consistent states right after the encoding name, before x is read: 22023 unrecognized JSON encoding: foo, position 71.

#### extraTests [10]

**sql**: SELECT * FROM t TABLESAMPLE s.* (1)

**expect**: reject

**reason**:

func_name ColId indirection contains A_Star, so check_func_name calls parser_yyerror at the '(' lookahead: syntax error at or near "(", position 33.


### otherCorrections (6)

- precedenceUses[0]: %right UMINUS is on line 900, not 899 (899 is COLLATE). SET sits on line 892, the continuation of the %nonassoc IDENT declaration that starts at 891.
- precedenceUses[3]: %nonassoc UNBOUNDED NESTED is on line 890, not 889. The effect 'a column named nested of type path is impossible' is overstated. Only the unquoted keyword sequence NESTED PATH is forced into the nested-column form. ("nested" path), (nested "path") and (nested pg_catalog.path) are all accepted as a regular column named nested of type path.
- decisionPoints 'join_qual / opt_alias_clause_for_join_using': the parenthetical 'else no alias (caller then fails at that token)' is wrong in general. After USING (...) the next token is often valid (JOIN, CROSS, ',', ')', WHERE, ...). Only a bare ColId fails there.
- ConstInterval summary and crossRefs omit zone_value (lines 1927 and 1944: SET TIME ZONE INTERVAL Sconst opt_interval and INTERVAL '(' Iconst ')' Sconst). It reuses ConstInterval and opt_interval and adds its own check: 42601 'time zone interval must be HOUR or HOUR TO MINUTE' at @3.
- Typename is also the whole body of parse_toplevel's MODE_TYPE_NAME alternative (line 929, raw_parser RAW_PARSE_TYPE_NAME). The RD needs a Typename-only entry point that then requires end of input.
- Timing note for cross-chunk helpers reached through this chunk. qualified_name (makeRangeVarFromQualifiedName/check_qualified_name) and func_name (check_func_name) are reduced by default reduction on whatever token follows, even an invalid one, so their errors beat a syntax error at that token. json_format_clause's encoding check (reached from json_table_column_definition and json_value_expr) runs in consistent states before the next token is lexed, so the RD must not peek there either. This is the same rule the spec already states for opt_float and json_table.

### verdict

The spec is highly reliable. I re-derived it with a separate bison 3.8.2 table-driven simulation, and every decision procedure, precedence claim, LALR state number (1514, 3485, 3510, 4287, 4891, 5361, 5365, 5659, 6441, 6537), test outcome and position, action check and timing claim checked out. The remaining issues are one peek-order hazard in func_alias_clause, an overstated NESTED/PATH claim, two off-by-one precedence line numbers, and a few missing boundary notes (LATERAL '(', TABLESAMPLE method name, zone_value, MODE_TYPE_NAME).
