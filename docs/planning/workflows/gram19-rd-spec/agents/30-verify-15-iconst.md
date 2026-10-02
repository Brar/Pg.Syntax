# gram19-rd-spec / verify 15: Iconst…

> Verbatim rendering of agent `a69025bfc62ac437f` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`30-verify-15-iconst.json`](30-verify-15-iconst.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (5)

#### refutedDecisionPoints [1]

**nonterminal**: BareColLabel in target_el (a_expr BareColLabel, line 17557), step (1)

**counterexample**:

SELECT 1 IN (1) in. The same applies to SELECT 1 NOT IN (1) in, SELECT 1 IN (1) between, SELECT 'a' LIKE ANY (ARRAY['a']) like and SELECT 1 IS NULL is. Bison accepts every one of them and uses the keyword as the column label. Step (1) reports a syntax error at the second keyword, because IN/LIKE is a nonassociative infix at K's level whose right-hand side has just been completed.

**why**:

%nonassoc produces explicit error entries only in states that have a shift/reduce conflict, that is, after rules whose last RHS symbol is an a_expr operand. These forms end in ')' or a keyword: a_expr [NOT_LA] IN_P '(' expr_list ')' or select_with_parens (REL_19 inlines in_expr), a_expr subquery_Op sub_type '(' a_expr ')' or select_with_parens, and a_expr IS [NOT] NULL/TRUE/FALSE/UNKNOWN/DOCUMENT/NORMALIZED/JSON. They are reduced by default reduction with no conflict; the bison 'solved' report has no entries for rules 2084-2094 or 2101-2110. K then goes straight to the merged label/operator state (2305, 2354, 2168, 2326). I checked this with a table-driven simulation of the REL_19 yypact/yytable/yydefact tables.

**fixedProcedure**:

Apply step (1) only when the construct just completed at the outermost level ends in an a_expr operand and has K's precedence level: x [NOT_LA] LIKE|ILIKE y [ESCAPE z], x [NOT_LA] SIMILAR TO y [ESCAPE z] or x [NOT_LA] BETWEEN [SYMMETRIC|ASYMMETRIC] b AND y, with K in {BETWEEN, IN_P, LIKE, ILIKE, SIMILAR}; or x IS [NOT] DISTINCT FROM y, with K = IS. Skip step (1) and go to step (2) after IN/NOT IN lists or subqueries, after quantified forms (LIKE ANY (...), = ALL (...)), and after IS [NOT] NULL/TRUE/FALSE/UNKNOWN/DOCUMENT/[NFx] NORMALIZED/JSON. The precedence climber in general needs the same rule, because 1 IN (1) IN (true) and 1 IS NULL IS NULL are valid.

#### refutedDecisionPoints [2]

**nonterminal**: RoleSpec / ColId vs keyword-led sibling branches: SET SESSION (VariableSetStmt 1656, set_rest 1680)

**counterexample**:

SET SESSION work_mem = '64kB'. The same applies to SET SESSION TIME ZONE 'UTC', SET SESSION ROLE bob and SET SESSION SESSION AUTHORIZATION DEFAULT. Bison accepts each one, with SESSION as the scope keyword. The spec's rule makes "session" the variable name and reports syntax error at or near "work_mem" (position 13).

**why**:

VariableSetStmt has SET SESSION set_rest (and SET LOCAL set_rest). In LALR state 859 the reduction unreserved_keyword: SESSION (the variable name) has lookahead {FROM, TO, '=', '.'}. Every token that can start set_rest is shifted, which makes SESSION the scope keyword. The spec's rule is correct only for the SetResetClause and FunctionSetResetClause states (1410, 2846), which have no scope reading.

**fixedProcedure**:

Top-level SET SESSION: CHARACTERISTICS → SESSION CHARACTERISTICS AS TRANSACTION ...; AUTHORIZATION → SESSION AUTHORIZATION ...; TO, '=', FROM or '.' → var_name starting with the word session; any other token that can start set_rest (IDENT, ColId keywords, TIME, TRANSACTION, ROLE, NAMES, SCHEMA, CATALOG_P, XML_P, LOCAL, SESSION) → SESSION is the scope keyword and set_rest follows. Any other token is a syntax error at that token. SET LOCAL works the same way: LOCAL is the scope keyword unless TO, '=', FROM or '.' follows. In SetResetClause (ALTER ROLE|DATABASE ... SET), SESSION is a keyword only before CHARACTERISTICS or AUTHORIZATION; in FunctionSetResetClause, only before AUTHORIZATION. Otherwise it is a variable name, so ALTER ROLE r SET session work_mem = 1 fails at "work_mem" (position 26).

#### refutedDecisionPoints [3]

**nonterminal**: SignedIconst (NumericOnly 5155 used inside def_arg 6642 / operator_def_arg 10500)

**counterexample**:

CREATE OPERATOR @@@ (NEGATOR = -). The same applies to CREATE AGGREGATE a (int) (sfunc = f, stype = int, initcond = -) and ALTER OPERATOR @@@ (int4, int4) SET (RESTRICT = -). Bison accepts each one. The procedure takes '-' as a sign, sees ')', and reports a syntax error at ')'.

**why**:

def_arg and operator_def_arg allow both NumericOnly and qual_all_Op, and all_Op includes MathOp '+' and '-'. After the sign, ICONST and FCONST are shifted into SignedIconst or NumericOnly. Every other token reduces '-' to MathOp, giving an operator-valued argument.

**fixedProcedure**:

In def_arg and operator_def_arg: '+' or '-' followed by ICONST → SignedIconst; followed by FCONST → NumericOnly float; otherwise the sign by itself is the argument (MathOp → all_Op → qual_all_Op). In all other parents (fetch_args, set_statistics_value, CONNECTION LIMIT, SeqOptElem, var_value, createdb options) keep the rule: the sign must be followed by ICONST (or FCONST where NumericOnly is allowed), otherwise it is a syntax error at that token.

#### refutedDecisionPoints [4]

**nonterminal**: PLAssignStmt / plassign_target / plassign_equals (check_indirection position)

**counterexample**:

(MODE_PLPGSQL_ASSIGN2) r.*.f := 1 FOR READ ONLY. Bison gives: improper use of "*" at or near "ONLY", 42601, position 21. With a trailing ')' the result is the same, because the ')' is never lexed. The spec reports at the token after the statement: 'at end of input' (position 25) or 'at or near ")"' (position 26).

**why**:

States 3542 (for_locking_clause: FOR READ ONLY •), 2733 (opt_for_locking_clause: for_locking_clause •), 6126 (PLpgSQL_Expr: ... opt_for_locking_clause •) and 3526 (PLAssignStmt: ... PLpgSQL_Expr •) are consistent states. Bison reduces all four without reading a lookahead, and parser_yyerror uses yylloc, which still points at ONLY.

**fixedProcedure**:

When the indirection check fails, report the error at the last token the lexer returned. If PLpgSQL_Expr ended with FOR READ ONLY, that token is ONLY, and the following token must not be lexed. Otherwise it is the lookahead token that ended the expression: EOF gives 'at end of input'; a leftover token gives 'at or near' that token.

#### refutedDecisionPoints [5]

**nonterminal**: type_function_name vs ColId indirection (GenericType 14820)

**counterexample**:

SELECT 1::foo[] is accepted by Bison (GenericType plus opt_array_bounds). The procedure reads IDENT '[' as ColId indirection and fails at ']'. SELECT 1::between.x gets syntax error at or near "between" (position 11) from Bison, but the procedure's rule 'col_name keyword: only ColId [indirection]' would accept it as a qualified type name.

**why**:

GenericType is type_function_name [attrs] opt_type_modifiers and never uses ColId or indirection. A '[' after a type name starts opt_array_bounds. col_name keywords can be types only through their own productions (INT, NUMERIC, CHARACTER, TIME, INTERVAL, JSON, ...).

**fixedProcedure**:

Make the rule depend on the context. In c_expr and func_name, keep the spec's procedure. In type-name contexts (Typename/GenericType, func_type, casts), the first name must be IDENT, an unreserved keyword or a type_func_name keyword, or a col_name keyword that starts its own type production. A col_name keyword without one (BETWEEN, EXISTS, VALUES, ROW, NONE, ...) is a syntax error at the keyword itself, even when '.' follows. After the name, '.' starts attrs ('.' ColLabel)+, '(' starts the type modifiers, and '[' or ARRAY starts array bounds, never subscripts.


### missingDecisionPoints (3)

#### missingDecisionPoints [1]

**nonterminal**: unreserved_keyword NEXT / PRIOR / FIRST_P / LAST_P in fetch_args

**line**: 7581

**problem**:

These direction keywords are also valid cursor names (FETCH next opens a cursor named "next"). The spec covers only ABSOLUTE, RELATIVE, FORWARD and BACKWARD. States 793, 797, 798 and 799 reduce the keyword to a name only for lookahead $end or ';'; their default action is opt_from_in → ε.

**procedure**:

After FETCH or MOVE, NEXT|PRIOR|FIRST_P|LAST_P is the cursor name only if the next token is EOF or ';'. Otherwise it is the direction: FROM or IN_P → from_in; a ColId-class token → cursor name after an empty opt_from_in; anything else → syntax error at that token.

#### missingDecisionPoints [2]

**nonterminal**: unreserved_keyword LOCAL / ROLE after SET (VariableSetStmt 1656, set_rest_more 1767)

**line**: 1656

**problem**:

SET LOCAL (state 855) and SET ROLE (state 857) have the same choice between a keyword and a variable name as SET SESSION. Examples: SET local = 1 and SET role TO x are variable assignments, while SET LOCAL work_mem = 1 and SET ROLE bob are keyword forms.

**procedure**:

Peek the token after LOCAL or ROLE. If it is TO, '=', FROM or '.', the word is the start of var_name. Otherwise LOCAL is the scope keyword (set_rest follows) and ROLE starts SET ROLE NonReservedWord_or_Sconst. A token that fits neither reading is a syntax error at that token.

#### missingDecisionPoints [3]

**nonterminal**: unreserved_keyword OPERATOR in ExclusionConstraintElem

**line**: 4554

**problem**:

After index_elem WITH, OPERATOR is either OPERATOR '(' any_operator ')' or a schema name in any_operator: ColId '.' any_operator (state 5706). This state has no conflict, so the spec's OPERATOR decision point (which lists only the two precedence-resolved states) does not cover it.

**procedure**:

In EXCLUDE (... WITH ...), OPERATOR followed by '(' → OPERATOR(any_operator). Followed by '.' → OPERATOR is a schema ColId and a qualified operator follows (WITH operator.&&). Anything else → syntax error at that token.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: SELECT 1 IN (1) in

**expect**: accept

**reason**:

No %nonassoc conflict follows IN '(' expr_list ')', so IN followed by EOF is the bare label. This refutes DP2 step (1) as written.

#### extraTests [2]

**sql**: SELECT 1 BETWEEN 0 AND 2 in

**expect**: reject

**reason**:

The rule a_expr BETWEEN ... AND a_expr has an explicit %nonassoc error on IN_P: syntax error at or near "in", position 26. This shows where step (1) does apply.

#### extraTests [3]

**sql**: SET SESSION work_mem = '64kB'

**expect**: accept

**reason**:

State 859 treats SESSION as a variable name only before TO, '=', FROM or '.'. Here it is the scope keyword of VariableSetStmt.

#### extraTests [4]

**sql**: ALTER ROLE r SET session work_mem = 1

**expect**: reject

**reason**:

SetResetClause has no scope reading (state 1410): session becomes var_name and the error is syntax error at or near "work_mem", position 26.

#### extraTests [5]

**sql**: CREATE OPERATOR @@@ (NEGATOR = -)

**expect**: accept

**reason**: In def_arg, '-' followed by ')' reduces to MathOp → qual_all_Op. It is not a SignedIconst sign.

#### extraTests [6]

**sql**: SELECT 1::foo[]

**expect**: accept

**reason**: In GenericType, '[' starts opt_array_bounds, not ColId indirection.

#### extraTests [7]

**sql**: SELECT 1::between.x

**expect**: reject

**reason**: A col_name keyword is not a type_function_name, even with attrs: syntax error at or near "between", position 11.

#### extraTests [8]

**sql**: FETCH next

**expect**: accept

**reason**: State 798 reduces NEXT to a cursor name on lookahead $end.

#### extraTests [9]

**sql**: CREATE ROLE U&"none" 'oops

**expect**: reject

**reason**:

For UIDENT the filter peeks ahead for UESCAPE before RoleSpec is reduced. The lexer error wins: unterminated quoted string at or near "'oops", 42601, position 22. Without the trailing string, the error is 42939 at position 13.

#### extraTests [10]

**sql**: (MODE_PLPGSQL_ASSIGN2) r.*.f := 1 FOR READ ONLY

**expect**: reject

**reason**:

The consistent states after FOR READ ONLY read no lookahead, so check_indirection reports improper use of "*" at or near "ONLY", 42601, position 21, not at end of input.


### otherCorrections (9)

- actionChecks PLAssignStmt position: 'the first token after the complete statement' is wrong when PLpgSQL_Expr ends with FOR READ ONLY. In that case no lookahead has been read, and the message is 'improper use of "*" at or near "ONLY"' with the cursor on ONLY. State the rule as 'the last token returned by base_yylex'.
- actionChecks RoleId contexts: the check also fires for ALTER GROUP <PUBLIC/CURRENT_*/SESSION_USER> followed by any token other than ADD or DROP, because of the default reduction in state 984 (for example ALTER GROUP public ) gives 42939 at 13). It is not limited to RENAME TO.
- Laziness claims for RoleSpec/RoleId ('before the next token is examined', 'check immediately, before lexing the next token') have an exception. When the name token itself makes parser.c peek (UIDENT such as U&"none"/U&"public", or the unreserved keywords FORMAT, NULLS_P and WITHOUT used as role names), the following token is lexed first, so a lexer error in it is reported before the 42939 error.
- Notes: 'about 160 LALR states mix a keyword-category reduction with keyword-led items' is an undercount. Parsing the bison report while following '|' continuation lines gives 211 such states: the 11 target_el bare-label states plus 200 others. The missed ones include SET LOCAL (855), SET SESSION (859), SET ROLE (857), WITH RECURSIVE (886), DEALLOCATE PREPARE (720), RELEASE SAVEPOINT (830), privilege_target DATABASE/SCHEMA/... (2028-2041) and frame_extent BETWEEN (6096).
- precedenceUses NESTED effect: 'a column named nested of type path is impossible without quoting' is overstated. COLUMNS (nested pg_catalog.path PATH '$.a') is accepted, because NESTED followed by IDENT reduces to ColId.
- reserved_keyword summary ('as names they are valid only as ColLabel') is incomplete. reserved_keyword is also used directly by def_arg (6643) and operator_def_arg (10502), and 56 of the 78 reserved keywords are bare labels (SELECT 1 select).
- Notes: 'an IDENT value is downcased and truncated unless quoted' is wrong for quoted identifiers. scan.l xdstop calls truncate_identifier, so quoted identifiers are also truncated to NAMEDATALEN-1 (with a NOTICE); only downcasing is skipped. UIDENT is truncated after de-escaping in the filter.
- Sconst CST design: the core lexer also merges SQL-standard string continuation ('a' <newline> 'b', and the same for E'', B'', X'', U&'') into one SCONST/BCONST/XCONST, with whitespace and comments inside the token. The composite-token design must cover this, not only the USCONST UESCAPE SCONST merge.
- DP2 detail worth stating: in the BETWEEN merged state (2168) the default action is opt_asymmetric → ε (the operator reading), and in the LIKE/ILIKE states ALL/ANY/SOME reduce subquery_Op. Garbage after K therefore follows the operator path, although the error position is the same.

### verdict

The spec is mostly reliable. All 30 tests, the 22-conflict census, the keyword counts (335/63/23/78, 458 bare), the label lookahead set L and the RoleId/RoleSpec default-reduction behaviour match a simulation of the REL_19 LALR tables. However, five procedures would mis-parse or misplace errors and must be fixed before porting: DP2 step (1) over-applies %nonassoc, the SET SESSION fallback is backwards for top-level SET, the sign rule in def_arg is too strict, the check_indirection position after FOR READ ONLY is wrong, and the GenericType rules in DP13 are wrong.
