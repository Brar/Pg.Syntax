# gram19-rd-spec / verify 13: interval_second…

> Verbatim rendering of agent `a36787296e74cce9b` (phase: Verify) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`28-verify-13-interval-second.json`](28-verify-13-interval-second.json). Review fixes from later agents are NOT applied here.

### missingNonterminals (0)


### refutedDecisionPoints (1)

#### refutedDecisionPoints [1]

**nonterminal**: b_expr

**counterexample**:

SELECT 1 BETWEEN 0 = ANY (ARRAY[1]) AND 2  (also: CREATE TABLE t (c int DEFAULT 1 = ANY ('{1}')) and SELECT position('a' = ANY ('{a}') IN 'b'))

**why**:

There is no b_expr subquery_Op rule, but '=' (like every other MathOp, Op and OPERATOR(...)) is an ordinary b_expr binary operator. Bison therefore shifts it unconditionally and only fails afterwards, because ANY, SOME and ALL cannot start a b_expr. The result is syntax error at or near "ANY" (positions 22, 35 and 23). The DP says that quantified forms end the b_expr, which makes ParseB stop before the operator, for example by reusing the a_expr loop's two-token ANY/SOME/ALL test. The caller then reports the error at '=' (positions 20, 33 and 21). This was verified against emulated REL_19 tables.

**fixedProcedure**:

ParseB never looks ahead for ANY, SOME or ALL. It always consumes '+' '-' '*' '/' '%' '^', the comparison operators, Op and OPERATOR(any_operator) as left-associative or nonassoc binary operators. The right operand ParseB(rbp) then raises the syntax error at ANY, SOME or ALL. Only quantified forms that start with LIKE, ILIKE or NOT_LA end the b_expr, because those tokens are not b_expr continuations, and the caller then errors at LIKE, ILIKE or NOT. The same correction applies to the notes bullet that lists 'quantified forms' among the things b_expr omits.


### missingDecisionPoints (1)

#### missingDecisionPoints [1]

**nonterminal**: c_expr

**line**: 15792

**problem**:

Type-name keywords at a primary: a typed literal (AexprConst via ConstTypename or ConstInterval, then Sconst) versus a ColId column reference. The keyword-led DP covers only JSON and DOUBLE PRECISION. The name-led DP covers only bare non-type col_name keywords. Nothing says what happens to INT, INTEGER, SMALLINT, BIGINT, REAL, BOOLEAN, FLOAT, DECIMAL, DEC, NUMERIC, BIT, CHARACTER, CHAR, VARCHAR, NATIONAL, NCHAR, TIME, TIMESTAMP and INTERVAL. These are all col_name keywords that can never be function names.

**procedure**:

At a primary:
- INT, INTEGER, SMALLINT, BIGINT, REAL, BOOLEAN: if next is SCONST, parse a typed literal. Otherwise take the ColId path; a following '(' is then a syntax error at '('.
- FLOAT: SCONST gives a literal. '(' means parse '(' ICONST ')' and raise the opt_float 22023 checks as soon as ')' is consumed, before the next token is read; then require SCONST.
- DECIMAL, DEC, NUMERIC: '(' expr_list ')' then SCONST.
- BIT: [VARYING] ['(' expr_list ')'] then SCONST.
- CHARACTER, CHAR, NCHAR, NATIONAL CHARACTER|CHAR: [VARYING] ['(' ICONST ')'] then SCONST. VARCHAR: ['(' ICONST ')'] then SCONST.
- TIME, TIMESTAMP: ['(' ICONST ')'] [WITH_LA|WITHOUT_LA TIME ZONE] then SCONST.
- INTERVAL: SCONST opt_interval, or '(' ICONST ')' SCONST with no opt_interval.
Any of these continuations commits to the literal: '(', VARYING, CHARACTER or CHAR after NATIONAL, WITH_LA or WITHOUT_LA, PRECISION after DOUBLE. After that, a missing piece is a syntax error at that token. Without a continuation the keyword is a ColId (column reference, '.' and '[' indirection allowed). Verified examples:
- SELECT int is a column, and SELECT int.x FROM t is a column reference.
- SELECT int(1) is an error at '(' (position 11).
- SELECT numeric(10,2) is an error at end of input (21). SELECT char(3) is an error at end of input (15).
- SELECT float(0) raises 22023 'precision for type float must be at least 1 bit' at 14. SELECT float(1) is an error at end of input (16).
- SELECT interval(3) '1' day is an error at "day" (24).
- SELECT bit varying(3) 'x' and SELECT national char varying(3) 'x' are accepted.


### missingActionChecks (0)


### wrongTests (0)


### extraTests (10)

#### extraTests [1]

**sql**: SELECT 1 BETWEEN 0 = ANY (ARRAY[1]) AND 2

**expect**: reject

**reason**:

The b_expr lower bound consumes '=' as a comparison, and ANY cannot start a b_expr: 42601 syntax error at or near "ANY", position 22 (not '=' at 20).

#### extraTests [2]

**sql**: CREATE TABLE t (c int DEFAULT 1 = ANY ('{1}'))

**expect**: reject

**reason**: Column DEFAULT takes a b_expr: syntax error at or near "ANY", position 35.

#### extraTests [3]

**sql**: SELECT numeric(10,2)

**expect**: reject

**reason**:

NUMERIC '(' is a ConstTypename typmod list (NUMERIC cannot be a function name) and must be followed by Sconst: syntax error at end of input, position 21.

#### extraTests [4]

**sql**: SELECT int(1)

**expect**: reject

**reason**: INT takes no typmods and col_name keywords are not func_names: syntax error at or near "(", position 11.

#### extraTests [5]

**sql**: SELECT float(0)

**expect**: reject

**reason**:

opt_float is reduced right after ')' without reading the next token, so the semantic check wins over the missing Sconst: 22023 precision for type float must be at least 1 bit, position 14.

#### extraTests [6]

**sql**: SELECT 1 = 2 and

**expect**: accept

**reason**: '=' reduces on AND (4 < 7). In the outermost target loop, AND followed by end of input becomes the bare label 'and'.

#### extraTests [7]

**sql**: SELECT 1 or 2 and

**expect**: reject

**reason**: AND (4) binds inside OR's right operand, where no label reading exists: syntax error at end of input, position 18.

#### extraTests [8]

**sql**: SELECT (1,2,3) OVERLAPS (4,5) 'abc

**expect**: reject

**reason**:

The row OVERLAPS row action runs through default reductions before the next token is lexed. So the result is 42601 wrong number of parameters on left side of OVERLAPS expression at position 8, not the lexer's unterminated quoted string error. An RD parser must not lex ahead of this point.

#### extraTests [9]

**sql**: SELECT f(a ORDER BY b) WITHIN GROUP (ORDER BY 1) FILTER (WHERE true) OVER w x

**expect**: reject

**reason**:

func_expr is reduced right after OVER w, before x is read: 42601 cannot use multiple ORDER BY clauses with WITHIN GROUP, position 24.

#### extraTests [10]

**sql**: SELECT substring(a LIKE b SIMILAR 'x' ESCAPE 'y') FROM t

**expect**: reject

**reason**:

The %nonassoc LIKE-vs-SIMILAR error action applies before substr_list could take SIMILAR: syntax error at or near "SIMILAR", position 27.


### otherCorrections (9)

- AST note, CollateClause: nodeFuncs.c computes exprLocation(CollateClause) = exprLocation(arg) only. The COLLATE position (@2) is never used, so the note's rule (operator location, then leftmost with the left operand) is wrong here. If the argument has no location (an A_Indirection such as $1[1] or (x).y, or a raw JSON function node), the result is -1. Example: '(SELECT 1 ORDER BY 1) ORDER BY $1[1] COLLATE "C"' raises 'multiple ORDER BY clauses not allowed' with no cursor position, while the spec's rule would point at COLLATE.
- AST note, JSON nodes: exprLocation has no case for the raw nodes JsonParseExpr (JSON()), JsonScalarExpr, JsonSerializeExpr and JsonFuncExpr (JSON_QUERY, JSON_EXISTS, JSON_VALUE), so they are locationless (-1). exprLocation of a List then skips to the next member that has a location. Example: '(SELECT 1 ORDER BY 1) ORDER BY json_scalar(1), x' puts the cursor at x.
- AST note, TRIM is reversed: trim_list 'a_expr FROM expr_list' builds lappend($3, $1). The FROM list (the source) comes first and the characters argument written before FROM is appended last. The spec says 'TRIM appends the source to the end', which is backwards.
- AST note, doNegate: it overwrites the location of every A_Const operand (strings, booleans, NULL, bit strings) with the '-' position, not only the ICONST/FCONST it folds. For non-numeric constants it still builds the unary '-' A_Expr on top.
- AST note, AT TIME ZONE: exprLocation is not 'leftmost with the left operand'. The FuncCall args are (zone, ts), so exprLocation = leftmost(AT, zone), which is AT. It falls back to ts only when the zone has no location.
- Cross-chunk note: opt_float's 22023 errors are not only reached through '::float(n)'. They are also reached from a primary typed literal and from CAST/TREAT/RETURNING type names, and they fire right after ')'. For example, SELECT float(0) gives 22023 at 14 even though no Sconst follows.
- crossRefs omit nonterminals the procedures depend on: ConstTypename (14805), opt_float (14902), param_name (8715), any_operator (9251), json_name_and_value (17460), json_format_clause (17365), BareColLabel (17963) and target_el (17549).
- Node design: FunctionArgumentListSyntax {SeparatedSyntaxList<FunctionArgumentSyntax>, VariadicArgumentSyntax?} leaves the ',' before VARIADIC in f(a, VARIADIC b) with no owner unless the separated list may end in a separator. A cleaner model is an optional VARIADIC keyword on the last FunctionArgumentSyntax.
- Verification method: no PG19 build was made, because this review was read-only. Instead I emulated the yacc.c driver loop (yypact/yydefact/yytable/yycheck, default reductions, explicit nonassoc error entries, lookahead read only in non-default states) on bison 3.8.2 tables generated from origin/REL_19_STABLE gram.y. The emulation included the parser.c token filter, REL_19 kwlist.h and the semantic checks of this chunk plus the cross-chunk helpers. All 30 spec tests and every decision-point example reproduce exactly, including the window-frame BETWEEN note: '+', '-', Op, OPERATOR and AT shift, IS and ISNULL reduce, BETWEEN/LIKE/ILIKE/SIMILAR/NOT_LA are errors.

### verdict

The spec is highly reliable. All 30 tests and every decision-point example reproduce exactly against emulated REL_19 Bison tables. I found one genuine defect: b_expr 'quantified forms' are errors at ANY/SOME/ALL, not where the b_expr ends. There is one gap (type-name keyword primaries such as INT, NUMERIC, FLOAT, CHAR, TIME and INTERVAL) and a few exprLocation/AST-mapping inaccuracies (CollateClause, raw JSON nodes, TRIM argument order).
