# gram19-rd-spec / verify 14: xml_root_version…

> Verbatim rendering of agent `afcdba76084ebd428` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`29-verify-14-xml-root-version.json`](29-verify-14-xml-root-version.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (2)

#### refutedDecisionPoints [1]

**nonterminal**: substr_list

**counterexample**:

SELECT substring('a' LIKE 'b' SIMILAR 'c' ESCAPE 'd'). Bison: syntax error at or near "SIMILAR" (pos 31). Related cases: SELECT substring(NOT 'a' LIKE 'b' SIMILAR 'c' ESCAPE 'd') fails at SIMILAR (pos 35), not at 'c'. SELECT substring('a' LIKE 'b' ESCAPE 'x' SIMILAR 'c' ESCAPE 'd') fails at SIMILAR (pos 42). SELECT substring('a' NOT BETWEEN 'b' AND 'c' SIMILAR 'd' ESCAPE 'e') fails at SIMILAR.

**why**:

After 'a' LIKE 'b', the lookahead SIMILAR could either reduce the level-841 %nonassoc rule a_expr LIKE a_expr or be shifted into that rule's right operand. Bison resolves this conflict as an explicit error (states 3421, 4849, 4240, 3403, 4234, 5326 and their siblings), so the substring SIMILAR item is never reached. The spec says the outermost loop 'stops at SIMILAR when LA2 is not TO'. Taken literally, that returns 'a' LIKE 'b' as the first argument and accepts the SIMILAR form. Its rule that nested loops 'treat SIMILAR as SIMILAR TO and fail at LA2' reports the error at 'c' instead of SIMILAR. The ESCAPE variants are declared %prec LIKE/ILIKE/SIMILAR, so they produce the same error. This was checked by simulating the REL_19 Bison 3.8.2 tables.

**fixedProcedure**:

In every operator loop of the first argument, outermost included, apply the %nonassoc check first when cur==SIMILAR. The check fires if the left operand was just completed by a level-841 rule that ends in an a_expr: [NOT] LIKE, [NOT] ILIKE or [NOT] SIMILAR TO (with or without ESCAPE), or [NOT] BETWEEN [SYMMETRIC] b_expr AND a_expr. In that case report 'syntax error at or near "SIMILAR"', whatever LA2 is. The check does not fire after [NOT] IN (...), after the subquery forms (x LIKE ANY (...)), or after postfix IS/ISNULL/NOTNULL forms. For example, substring('a' IN ('b') SIMILAR 'c' ESCAPE 'd') is accepted. Only after the check passes: in the outermost loop, stop at SIMILAR when LA2 != TO and parse 'SIMILAR a_expr ESCAPE a_expr'. In a nested loop where SIMILAR binds tighter than the pending operator (under NOT, AND, '=', '<', IS DISTINCT FROM, ...), consume SIMILAR as SIMILAR TO and report the error at LA2 if it is not TO.

#### refutedDecisionPoints [2]

**nonterminal**: position_list

**counterexample**:

SELECT position('a' IS NULL IN 'b'). Bison: syntax error at or near "NULL" (pos 24), not at IS. Likewise IS NOT NULL fails at NULL, IS TRUE at TRUE, IS JSON at JSON and IS NORMALIZED at NORMALIZED. position('a' IS DOCUMENT IN 'b') and position('a' IS NOT DISTINCT FROM 'b' IN 'c') are accepted.

**why**:

b_expr has the rules b_expr IS [NOT] DISTINCT FROM b_expr and b_expr IS [NOT] DOCUMENT_P, so IS and IS NOT are shifted inside POSITION's b_expr. The syntax error only shows up at the token after IS or IS NOT. The spec's rule 'An a_expr-only operator in either operand is a syntax error at that operator' therefore gives the wrong cursor for every IS-based a_expr predicate.

**fixedProcedure**:

After POSITION '(', parse b_expr, then IN_P, then b_expr, then ')'. Inside b_expr, IS starts an operator. After IS [NOT], only DISTINCT FROM b_expr or DOCUMENT_P is valid, so any other IS form fails at the token after IS or IS NOT. Operators that b_expr lacks entirely fail at the operator token itself: AND, OR, prefix NOT, NOT_LA, LIKE, ILIKE, SIMILAR, BETWEEN, a second IN, ISNULL, NOTNULL, COLLATE, AT, and row OVERLAPS.


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**: within_group_clause / filter_clause / null_treatment / over_clause (func_expr_windowless callers)

**line**: 16654

**problem**:

The suffix procedure names only JSON_OBJECTAGG/JSON_ARRAYAGG and func_expr_common_subexpr as callers that allow fewer suffixes. func_expr_windowless (gram.y 16074) is missing. It is used for FROM-clause function items, including ROWS FROM, and for CREATE INDEX index_elem. It takes func_application and json_aggregate_func with no suffix at all, and there the unreserved words OVER, FILTER, WITHIN, IGNORE and RESPECT are ordinary names. Examples: SELECT * FROM generate_series(1,2) over (x) and ... filter (x) are accepted as a table alias with column aliases. ... within group (order by x) fails at '(' (alias 'within', then GROUP BY). ... ignore nulls fails at 'nulls'. CREATE INDEX ON t (f(x) over) uses 'over' as the opclass name.

**procedure**:

Give the call parser a windowless mode. In that mode, after the closing ')' of func_application or json_aggregate_func, do not check for WITHIN, FILTER, IGNORE, RESPECT or OVER. Return to the caller, whose alias_clause, func_alias_clause or opclass logic treats these words as ColId. Only func_expr reached through c_expr parses the four optional suffixes.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: SELECT substring('a' LIKE 'b' SIMILAR 'c' ESCAPE 'd')

**expect**: reject

**reason**:

syntax error at or near "SIMILAR" (pos 31). The %nonassoc conflict between a_expr LIKE a_expr and SIMILAR resolves to an error before the substring SIMILAR form is reached.

#### extraTests [2]

**sql**: SELECT substring(NOT 'a' LIKE 'b' SIMILAR 'c' ESCAPE 'd')

**expect**: reject

**reason**:

syntax error at or near "SIMILAR" (pos 35), not at 'c'. The nonassoc check comes before treating SIMILAR as SIMILAR TO in a nested loop.

#### extraTests [3]

**sql**: SELECT substring('a' LIKE 'b' ESCAPE 'x' SIMILAR 'c' ESCAPE 'd')

**expect**: reject

**reason**:

syntax error at or near "SIMILAR" (pos 42). a_expr LIKE a_expr ESCAPE a_expr is declared %prec LIKE, so it is still nonassoc with SIMILAR.

#### extraTests [4]

**sql**: SELECT substring('a' IN ('b') SIMILAR 'c' ESCAPE 'd')

**expect**: accept

**reason**:

IN's right operand is parenthesized, so no shift/reduce conflict arises. The outermost loop stops at SIMILAR (LA2 is not TO) and takes the substring SIMILAR form.

#### extraTests [5]

**sql**: SELECT position('a' IS NULL IN 'b')

**expect**: reject

**reason**:

syntax error at or near "NULL" (pos 24). IS is a b_expr operator (IS [NOT] DISTINCT FROM, IS [NOT] DOCUMENT), so the error is at the token after IS.

#### extraTests [6]

**sql**: SELECT * FROM generate_series(1,2) over (x)

**expect**: accept

**reason**:

func_expr_windowless takes no OVER suffix. 'over' is an unreserved ColId used as a table alias with the column alias list (x).

#### extraTests [7]

**sql**: SELECT 1 = ANY (1, 2)

**expect**: reject

**reason**:

syntax error at or near "," (pos 18). After sub_type, only '(' a_expr ')' or select_with_parens is allowed. The c_expr implicit-row paren rule must not be reused here.

#### extraTests [8]

**sql**: SELECT 1 = ANY (ARRAY[1,2])[1]

**expect**: reject

**reason**:

syntax error at or near "[" (pos 28). The subquery a_expr is reduced in consistent state 5335, and neither it nor '(' a_expr ')' takes indirection.

#### extraTests [9]

**sql**: CREATE VIEW v AS SELECT '{}' IS NOT JSON WITH CHECK OPTION

**expect**: reject

**reason**:

syntax error at or near "CHECK" (pos 47). State 4229 (IS NOT JSON, which the spec omits) shifts WITH into json_key_uniqueness_constraint_opt by %prec UNBOUNDED, so WITH CHECK OPTION is unreachable.

#### extraTests [10]

**sql**: SELECT xmlexists(operator(1) PASSING x)

**expect**: accept

**reason**:

This is a c_expr-only position with no qual_Op item, so OPERATOR reduces to type_function_name and operator(1) is an ordinary function call. The OPERATOR '(' shift preference applies only in a_expr/b_expr starts (state 1342) and def_arg (state 4583).


### otherCorrections (8)

- Notes/evidence and precedenceUses 17450: the list of precedence-resolved conflict states omits state 4229. That state is a_expr IS NOT json_predicate_type_constraint . json_key_uniqueness_constraint_opt, where rule 2436 against WITH/WITHOUT is resolved as shift, the same as state 3420 for IS JSON. Both IS JSON and IS NOT JSON therefore swallow a following WITH/WITHOUT: SELECT x IS NOT JSON WITH DATA fails at DATA.
- precedenceUses 15298 is incomplete. The ESCAPE variants (a_expr [NOT_LA] LIKE|ILIKE a_expr ESCAPE a_expr, SIMILAR TO ... ESCAPE) are declared %prec LIKE/ILIKE/SIMILAR, so a completed 'a LIKE b ESCAPE c' is still at the nonassoc level 841: SELECT 1 LIKE 'a' ESCAPE 'b' LIKE 'c' fails at the second LIKE. In the other direction, Bison reports nonassoc errors only when the pending level-841 rule ends in an a_expr. SELECT 1 IN (1) IN (true), SELECT 1 IN (1) LIKE 'x', SELECT 'a' LIKE ANY (ARRAY['x']) LIKE 'y' and SELECT 1 in (1) in are all accepted. The precedence-climbing loop has to model this exactly.
- precedenceUses 16956 overstates the case with 'A function named operator cannot be called unqualified'. That holds only where qual_Op or qual_all_Op can start, which is a_expr/b_expr primaries and def_arg. In c_expr-only and func_expr_windowless positions, operator(...) is an ordinary call: SELECT xmlexists(operator(1) PASSING x), SELECT * FROM operator(1) and CREATE INDEX ON t (operator(x)) are all accepted.
- func_arg_expr decision: the sentence 'col_name and reserved keywords ... become columnrefs, and the arrow is then a syntax error' is wrong for reserved keywords, which never become columnrefs. SELECT f(from => 1) and SELECT f(select := 1) fail at the keyword itself (pos 10). Only reserved words that start an expression (NULL, TRUE, USER, CURRENT_DATE, DEFAULT, ...) and VARIADIC reach the arrow, as in f(null => 1) and f(variadic => 1). The procedure itself ('otherwise parse an a_expr') still gives the right result.
- Notes, 'ColId versus ColLabel': an unqualified func_name is type_function_name, not ColId. It accepts type_func_name keywords (left(...), is(...), similar 'x' as a typed literal) and rejects col_name keywords. Only the head of a dotted func_name is ColId, which is why left.x fails at '.'.
- c_expr-start decision ('col_name keyword: if LA2=='(', its special form'): many col_name keywords have no expression-level '(' form and are not type continuations. These are BETWEEN, BIGINT, BOOLEAN_P, INOUT, INT_P, INTEGER, NATIONAL, NONE, OUT_P, PRECISION, REAL, SETOF, SMALLINT, VALUES, XMLATTRIBUTES (outside XMLELEMENT), XMLNAMESPACES, XMLTABLE and JSON_TABLE. With LA2 '(' they are a syntax error at '(': SELECT int(1), SELECT values(1), SELECT xmltable(1), SELECT between(1) and SELECT inout(1) all fail at '('.
- Action-timing note ('a later syntax error never wins'): this holds for parser errors. But when the last token of a checked construct is UIDENT or USCONST (FORMAT JSON ENCODING U&"x", or a typmod literal f(x := 1) U&'lit'), base_yylex lexes the following token while fetching it, to look for UESCAPE. A lexer error in that following token, such as an unterminated literal, is then raised before the grammar action's ereport. The frame_extent and OVERLAPS checks are unaffected because their last token (FOLLOWING, PRECEDING, ROW, ')') is not a filtered token.
- Verification method, for the reader: no PostgreSQL 19 build was available in this read-only session. Every accept/reject and error-token claim above was checked with a table-driven LALR simulation of the REL_19 automaton (bison 3.8.2 --report=state,lookaheads,solved, with default reductions and the parser.c token filter). All 30 spec tests and every cited state number (4251, 6096, 6098, 6101, 6434, 1342, 4583, 3409, 3420, 4768, 4769, 2601, 2624, 3057, 3331, 3349, 4186, 4243, 5335, 4877, 5347, 5597, 5603, 5308, 5320, 4824-4826, 5313, 5315, 4183, 4838, 3388, 4795, 4865, 1434, 4312, 1057) and the FOLLOW_T set of state 1384 checked out.

### verdict

The spec is largely reliable: all 30 tests, the full action-check inventory (positions, SQLSTATEs, timing), FOLLOW_T and the cited Bison states match a simulation of the REL_19 automaton. However, the substr_list SIMILAR procedure misses the %nonassoc error at SIMILAR, the position_list error-position rule is wrong for IS-forms, func_expr_windowless callers are missing from the suffix rule, and a few explanatory claims (state 4229, ESCAPE %prec, unqualified operator(), reserved-keyword parameter names, col_name '(' forms) are over-generalized.
