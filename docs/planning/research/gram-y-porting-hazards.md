# gram.y porting-hazard inventory

> Verbatim final report of the `Explore` agent "Inventory gram.y porting hazards" (agent `afc24cb0456611567`), produced during planning on 2026-10-01.
> Line numbers refer to the working-tree checkout at that time (master = 20devel) unless stated otherwise.

The inventory is below. Paths: `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\parser\gram.y` (rules 925–19079, about 754 nonterminals and 3,500 alternatives) and the lookahead filter in `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\parser\parser.c` (lines 110–280).

**Precedence table (844–923), lowest to highest:** UNION/EXCEPT (L) < INTERSECT (L) < OR (L) < AND (L) < NOT (R) < IS ISNULL NOTNULL (N) < `< > = <= >= <>` (N) < BETWEEN IN LIKE ILIKE SIMILAR NOT_LA (N) < ESCAPE (N) < UNBOUNDED NESTED (N) < IDENT PARTITION RANGE ROWS GROUPS PRECEDING FOLLOWING CUBE ROLLUP SET KEYS OBJECT_P SCALAR VALUE_P WITH WITHOUT PATH (N) < Op OPERATOR (L) < `+ -` < `* / %` < `^` < AT < COLLATE < UMINUS (R) < `[ ]` < `( )` < TYPECAST < `.` < JOIN CROSS LEFT FULL RIGHT INNER NATURAL (L).

## 1. `%prec` uses (61 in rules; 2 sit in commented-out code)
- **UMINUS:** 13099 `SelectStmt: select_no_parens`; 13100 `SelectStmt: select_with_parens`; 14257 `relation_expr_opt_alias: relation_expr`; 15339/15341 `a_expr: '+'|'-' a_expr`; 15819/15821 the same for b_expr; 15916 `c_expr: select_with_parens`.
- **AT:** 15316 `a_expr AT TIME ZONE a_expr`; 15323 `a_expr AT LOCAL`.
- **Op:** 15368 `a_expr qual_Op a_expr`; 15370 `qual_Op a_expr`; 15677 `a_expr subquery_Op sub_type select_with_parens`; 15689 `… sub_type '(' a_expr ')'`; 15847/15849 the b_expr forms; 16833 `opt_existing_window_name: /*EMPTY*/`.
- **NOT:** 15379 `NOT_LA a_expr`.
- **LIKE / ILIKE / SIMILAR:** 15387 `LIKE … ESCAPE`; 15415 `ILIKE … ESCAPE`; 15439 `SIMILAR TO`; 15448 `SIMILAR TO … ESCAPE`.
- **NOT_LA:** 15396/15401 NOT LIKE [ESCAPE]; 15424/15429 NOT ILIKE [ESCAPE]; 15457/15466 NOT SIMILAR TO [ESCAPE]; 15608 NOT BETWEEN; 15624 NOT BETWEEN SYMMETRIC; 15654 NOT IN select_with_parens.
- **BETWEEN:** 15600, 15616.
- **IS, in a_expr:**
  - 15485/15503 IS [NOT] NULL
  - 15538/15547/15556/15565/15574/15583 IS [NOT] TRUE/FALSE/UNKNOWN
  - 15592/15596 IS [NOT] DISTINCT FROM
  - 15712/15717 IS [NOT] DOCUMENT
  - 15723/15730/15737/15745 IS [NOT] [form] NORMALIZED
  - 15754/15772 IS [NOT] JSON (commented-out variants at 15765 and 15784)
- **IS, in b_expr:** 15851/15855 IS [NOT] DISTINCT FROM; 15859/15864 IS [NOT] DOCUMENT.
- **UNBOUNDED:** 17522 `json_predicate_type_constraint: JSON`; 17536 `WITH UNIQUE`, 17538 `WITHOUT UNIQUE`, 17539 empty (all in json_key_uniqueness_constraint_opt).

A rule with no `%prec` takes the precedence of its last terminal (explained at 15298–15302). For example, 15645 and 15668 (`[NOT] IN '(' expr_list ')'`) get `')'`'s precedence.

## 2. Comments about conflicts and precedence hacks
**Global**
- **817–827 with parser.c 195–251:** the lexer filter rewrites a token based on the next one, giving a 2-token lookahead:
  - FORMAT becomes FORMAT_LA before JSON.
  - NOT becomes NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR, which also gives NOT LIKE etc. the precedence of LIKE.
  - NULLS becomes NULLS_LA before FIRST/LAST.
  - WITH becomes WITH_LA before TIME/ORDINALITY.
  - WITHOUT becomes WITHOUT_LA before TIME.
  - Keep this filter in your C# token stream.
- **855–900:** keyword precedence hacks (window name, UNBOUNDED, CUBE/ROLLUP, SET, JSON words, NESTED/PATH); details in §4.
- **917–922:** JOIN keywords get high left-associative precedence.

**Per rule (line, nonterminal: problem, then how it's resolved)**
- 1926 zone_value: ColId gives reduce/reduce against ConstInterval and LOCAL, so it accepts IDENT only.
- 3829 OptTemp and 13416 OptTempTableName: TEMP/LOCAL/GLOBAL are unreserved, so the alternatives are spelled out instead of factored.
- 4021–4035 ColConstraintElem: `DEFAULT` takes b_expr, because NOT could start a following NOT NULL (or a NOT LIKE).
- 4127–4132 GENERATED: the ALWAYS-only check is done in the action, not the grammar.
- 4178–4192 ConstraintAttr: DEFERRABLE / NOT DEFERRABLE / INITIALLY / ENFORCED are parsed as stand-alone list items and attached later.
- 5228 handler_name: uses name/attrs instead of func_name (reduce/reduce).
- 6668 old_aggr_elem: requires `IDENT '='`, to tell it apart from aggr_args.
- 7350–7353 `COMMENT ON CONSTRAINT … ON DOMAIN`: uses any_name instead of Typename, fixed up in the action.
- 7838–7844 privilege: privileges are plain names because they collide with role lists.
- 7939 privilege_target: `TABLE` must not be folded into opt_table.
- 8336 IndexStmt: TABLESPACE cannot follow WHERE without reserving TABLESPACE.
- 8600–8604 function_with_argtypes: the argument-less forms are written out by hand.
- 8650 func_arg: arg_class cannot have an empty alternative.
- 8724 param_name is type_function_name, not ColId.
- 8741 func_type `%TYPE`: uses type_function_name, not ColId.
- 8869 createfunc_opt_list: must have at least one item.
- 10510 operator_def_arg: must mirror def_arg.
- 11671–11681 createdb_opt_name: IDENT plus a hand-picked keyword list.
- 12514–12519 insert_target: an alias needs AS, because of VALUES.
- 13061–13097 select_with_parens: who owns extra parentheses; a select absorbs as many as possible, and the competing rules get UMINUS precedence (below `')'`).
- 13108–13111 select_no_parens: duplicated productions are deliberate.
- 13192–13195 simple_select: `SELECT DISTINCT` needs a non-empty target list (conflict with INSERT…SELECT…ON CONFLICT).
- 13285 with_clause: WITH_LA lets a CTE be named TIME or ORDINALITY.
- 13595–13600 and 13673–13688 FETCH FIRST: the reserved ONLY decides whether ROW/ROWS is the count; the count is limited to c_expr or a signed constant.
- 13712–13727 group_clause: `(a,b)` is ambiguous, so it's parsed as a_expr and unpacked later.
- 13771–13774 CUBE/ROLLUP: precedence below `'('`, so they shift.
- 13848–13851 values_clause: `ROW(...)` would require reserving VALUES.
- 13983–13990 joined_table: kept separate from table_ref, and `JOIN` vs `join_type JOIN` are separate rules.
- 14248–14256 relation_expr_opt_alias: `UPDATE foo set set …`.
- 14883–14892 and 14905: the generic `type 'literal'` is handled in AexprConst; type modifiers are an expr_list.
- 15698 UNIQUE predicate: requires parentheses.
- 15760–15788: `FORMAT JSON IS JSON` is left out.
- 15811–15813 b_expr: excludes boolean keyword operators.
- 15929–15938: `select_with_parens indirection` is needed because selects absorb parentheses.
- 16157–16162 func_expr_windowless: no OVER, for disambiguation.
- 16822–16831 opt_existing_window_name.
- 17004–17009 row: the ROW keyword allows 1-element rows; an implicit row needs at least 2.
- 17071–17078 subquery_Op: no SIMILAR TO.
- 17197 position_list: uses b_expr (IN conflict).
- 17511–17533: JSON predicate pieces.
- 17550: `KEY … VALUE` is not supported.
- 17689–17695 and 17720–17727: qualified_name and func_name must mirror columnref.
- 17780–17785: typed-literal typmods.
- 6255–6262: transition ROW is required.
- 18057–18068 and 18410–18418: rationale for the keyword categories.

## 3. Expression grammar (`[p:X]` means `%prec X`)
**a_expr (15304–15804)**
- 15304 c_expr
- 15305 `a_expr TYPECAST Typename`; 15307 `a_expr COLLATE any_name`
- 15316 `AT TIME ZONE a_expr` [p:AT]; 15323 `AT LOCAL` [p:AT]
- 15339/15341 `'+'|'-' a_expr` [p:UMINUS]
- 15343–15365 `a_expr op a_expr` for `+ - * / % ^ < > = <= >= <>`
- 15368 `a_expr qual_Op a_expr` [p:Op]; 15370 `qual_Op a_expr` [p:Op]
- 15373 AND; 15375 OR; 15377 `NOT a_expr`; 15379 `NOT_LA a_expr` [p:NOT]
- 15382 LIKE; 15387 LIKE…ESCAPE [p:LIKE]; 15396/15401 NOT_LA LIKE [ESCAPE] [p:NOT_LA]
- 15410/15415/15424/15429: the same four for ILIKE
- 15439/15448 SIMILAR TO [ESCAPE] [p:SIMILAR]; 15457/15466 NOT_LA forms [p:NOT_LA]
- 15485 IS NULL_P [p:IS]; 15494 ISNULL; 15503 IS NOT NULL_P [p:IS]; 15512 NOTNULL
- 15521 `row OVERLAPS row`
- 15538–15583 IS [NOT] TRUE/FALSE/UNKNOWN [p:IS]
- 15592/15596 IS [NOT] DISTINCT FROM a_expr [p:IS]
- 15600 `BETWEEN opt_asymmetric b_expr AND a_expr` [p:BETWEEN]; 15608 NOT_LA form; 15616 `BETWEEN SYMMETRIC b_expr AND a_expr`; 15624 NOT_LA form
- 15632 `IN_P select_with_parens`; 15645 `IN_P '(' expr_list ')'`; 15654/15668 NOT_LA forms
- 15677 `subquery_Op sub_type select_with_parens` [p:Op]; 15689 `subquery_Op sub_type '(' a_expr ')'` [p:Op]
- 15696 `UNIQUE opt_unique_null_treatment select_with_parens` (always errors)
- 15712/15717 IS [NOT] DOCUMENT; 15723/15730/15737/15745 IS [NOT] [unicode_normal_form] NORMALIZED
- 15753/15770 `IS [NOT] json_predicate_type_constraint json_key_uniqueness_constraint_opt` [p:IS]
- 15789 DEFAULT

**b_expr (15815–15870)**
- 15815 c_expr; 15817 TYPECAST; 15819/15821 unary `+ -` [p:UMINUS]
- 15823–15845 the same 12 binary operators
- 15847/15849 qual_Op forms [p:Op]
- 15851/15855 IS [NOT] DISTINCT FROM; 15859/15864 IS [NOT] DOCUMENT
- There is no COLLATE or AT in b_expr: a COLLATE after a column DEFAULT belongs to the column.

**c_expr (15880–16015)**
- 15880 columnref; 15881 AexprConst; 15882 `PARAM opt_indirection`; 15899 `'(' a_expr ')' opt_indirection`
- 15912 case_expr; 15914 func_expr
- 15916 select_with_parens [p:UMINUS]; 15928 `select_with_parens indirection`
- 15953 `EXISTS select_with_parens`; 15965 `ARRAY select_with_parens`; 15977 `ARRAY array_expr`
- 15985 explicit_row; 15996 implicit_row; 16007 `GROUPING '(' expr_list ')'`

**Helpers**
- **in_expr does not exist in this version;** IN is written inline at 15632–15676.
- sub_type 17022: ANY | SOME | ALL
- all_Op 17027: Op | MathOp
- MathOp 17031: the 12 symbols above
- qual_Op 17045: Op | `OPERATOR '(' any_operator ')'`
- qual_all_Op 17051: all_Op | `OPERATOR(...)`
- subquery_Op 17058: all_Op | `OPERATOR(...)` | LIKE | NOT_LA LIKE | ILIKE | NOT_LA ILIKE
- any_operator 9262: all_Op | `ColId '.' any_operator`
- json_predicate_type_constraint 17521: JSON [p:UNBOUNDED] | JSON VALUE_P | JSON ARRAY | JSON OBJECT_P | JSON SCALAR
- json_key_uniqueness_constraint_opt 17534: WITH UNIQUE KEYS | WITH UNIQUE [p:UNBOUNDED] | WITHOUT UNIQUE KEYS | WITHOUT UNIQUE [p:UNBOUNDED] | empty [p:UNBOUNDED]
- unicode_normal_form 17176: NFC | NFD | NFKC | NFKD

**Notes for precedence climbing (my reading of LALR behaviour, not tested)**
- `%nonassoc` only rejects input when the left rule ends in an a_expr. So `a<b<c`, `a LIKE b LIKE c` and `a IS DISTINCT FROM b IS NULL` should be errors, while `a IS NULL IS NULL` and `a IN (1) IN (2)` should be accepted.
- A prefix qual_Op binds at Op level: `@ a + b` means `@ (a + b)`.
- `-2 ^ 2` means `(-2) ^ 2`.

## 4. Same leading tokens, decision deferred
**Parentheses**
- In c_expr, `'('` can start `'(' a_expr ')'` (15899), select_with_parens (15916/15928) or implicit_row (15996). A select absorbs as many parentheses as possible (see 13073–13077).
- The same choice appears after IN (15632/15645) and after ANY/ALL (15677/15689): `= ANY((SELECT …))` is a subquery, not an array.
- JSON_ARRAY's value list vs a select: 16498 vs 16512.
- insert_rest: a select vs a parenthesised column list (12532–12558).
- EXPLAIN option list vs a parenthesised select: 12340.
- table_ref: a subquery with alias (13938) vs `'(' joined_table ')' alias` (13960) vs joined_table in parentheses (14001). `((SELECT 1) x JOIN y ON true)` needs nested decisions.
- `row OVERLAPS row` (15521, `row` defined at 17010) vs implicit_row.
- VALUES is a col_name keyword (18471): `(values)` is a column, `(VALUES (1))` is a select (13245, 13853).

**Name-led constructs**
- A name can start:
  - a columnref (17315);
  - a function call `func_name '('` (16017);
  - a typed literal `func_name Sconst` (17766);
  - a call that turns into a literal when followed by a string, `func_name(...) Sconst` (17774);
  - a typed literal with a type keyword, ConstTypename/ConstInterval (17806–17824);
  - `JSON(` (16540).
- In FROM, a name can start a relation (14203), a table function (14313), `ROWS FROM` (14324), xmltable (13923) or json_table (13965).
- index_elem: ColId vs a function call (8455–8466).
- Named arguments `param :=` / `param =>` (17106/17116).
- func_arg: `param_name func_type` vs `func_type` (8657–8713).
- `%TYPE` (8746).
- Old vs new CREATE AGGREGATE syntax (6467/6479).

**Keyword-or-identifier decisions**
- target_el `a_expr BareColLabel` (17646): AND/OR/NOT/IS/IN/LIKE/ILIKE/SIMILAR/BETWEEN/COLLATE/AT/ESCAPE are all bare labels. `SELECT x IS` gives a column labelled "is", but `x IS NULL` is a test; the token after the keyword decides.
- opt_existing_window_name (16832).
- UNBOUNDED/CURRENT ROW in frame_bound (16943–16988).
- `CUBE(` / `ROLLUP(` / `GROUPING SETS` / `()` in GROUP BY (13756–13796).
- SET after an UPDATE target is never an alias (14257).
- `NESTED [PATH]` vs a column named nested (14695 vs 14637).
- IS JSON suffix words (17521–17540).
- FETCH FIRST ROW ONLY and `OFFSET n ROWS` (13602–13658).
- `IF [NOT] EXISTS` (IF is unreserved), and TEMP/LOCAL/GLOBAL (3840, 13420).
- SET LOCAL/SESSION/TIME ZONE/TRANSACTION vs a variable name (1667–1886).
- CREATE USER MAPPING (5906) vs CREATE USER (1383).
- CREATE OPERATOR CLASS/FAMILY (6790/6878) vs `CREATE OPERATOR class.+` (6492).
- `ADD EXCLUDE` (4390) vs ADD column (2468).
- `COMMENT … ON DOMAIN` (7345); TABLE/SEQUENCE in privilege_target (7942).

**Statement level**
- GRANT (7785) vs grant-role (8157/8168): decided by ON vs TO after the privilege list.
- REVOKE (7803/7819) vs revoke-role (8182/8194): `GRANT OPTION FOR` / `ColId OPTION FOR` / ON vs FROM.
- CREATE TABLE (3703/3723) vs CREATE TABLE AS (4898/4912, target at 4928) vs CREATE TABLE AS EXECUTE (12408/12426): `'(' ColId (','|')')` means a column-name list.
- WITH-prefixed statements: 12503, 12703, 12773, 12850 vs 13144–13168.
- MERGE `WHEN NOT MATCHED [BY SOURCE|TARGET]` (12924–12932).
- `RETURNS type` vs `RETURNS NULL ON NULL INPUT` (8511/8540/8882).
- `ALTER <object>` prefixes are shared between 2176, 9532, 10134, 10208 and 10544.

**Special function argument syntax (decided after the first argument)**
- OVERLAY: 16270 vs 16277.
- SUBSTRING: 16302 vs 16312; substr_list's `SIMILAR … ESCAPE` (17257) vs `SIMILAR TO`.
- TRIM: 16339–16369, trim_list at 17263.
- JSON_OBJECT: 16467 / 16473 / 16487; key/value `c_expr VALUE` vs `a_expr ':'` (17555/17558).
- XMLELEMENT: attributes vs expressions (16408–16419).

## 5. Keyword categories
| Nonterminal | Accepts | Lines |
|---|---|---|
| ColId | IDENT, unreserved, col_name | 18019 |
| type_function_name | IDENT, unreserved, type_func_name | 18026 |
| NonReservedWord | IDENT, unreserved, col_name, type_func_name | 18033 |
| ColLabel | all of the above plus reserved | 18042 |
| BareColLabel | IDENT, bare_label_keyword | 18052 |

| Keyword list | Lines | Count |
|---|---|---|
| unreserved_keyword | 18072–18408 | about 335 |
| col_name_keyword | 18420–18484 | 63 |
| type_func_name_keyword | 18496–18520 | 23 |
| reserved_keyword | 18528–18607 | 78 |
| bare_label_keyword | 18618–19077 | 458 |

bare_label_keyword covers every keyword except these 41: ARRAY AS CHAR CHARACTER CREATE DAY EXCEPT FETCH FILTER FOR FROM GRANT GROUP HAVING HOUR IGNORE INTERSECT INTO ISNULL LIMIT MINUTE MONTH NOTNULL OFFSET ON ORDER OVER OVERLAPS PRECISION RESPECT RETURNING SECOND TO UNION VARYING WHERE WINDOW WITH WITHIN WITHOUT YEAR.

Places that require a bare IDENT (keywords rejected): 1304, 1934, 6047, 6673, 11683, 14539, 17166.

## 6. Right recursion
- Right-recursive: 9265 `any_operator: ColId '.' any_operator`, plus the prefix operators at 15339, 15341, 15370, 15377, 15379, 15819, 15821 and 15849.
- Nested on both sides: 13105 `select_with_parens: '(' select_with_parens ')'` and 14001 `joined_table: '(' joined_table ')'`.
- 49 binary rules are both left- and right-recursive (15316–15624 and 15823–15855); use precedence climbing.
- Indirect left recursion:
  - set operations through simple_select/select_clause (13178, 13265–13276);
  - joins through table_ref/joined_table (13956, 14005–14088).
- 113 list nonterminals are directly left-recursive and become loops; opt_indirection (17364) and opt_array_bounds (14854) have an empty base case.

## 7. Size breakdown
| Lines | Content |
|---|---|
| 925–1204 | top level, statement dispatch |
| 1205–2167 | roles, schema, SET/SHOW/RESET, DISCARD |
| 2168–3417 | ALTER TABLE / ALTER TYPE commands |
| 3418–3695 | CLOSE, COPY |
| 3696–4886 | CREATE TABLE, statistics |
| 4887–5182 | CREATE TABLE AS, materialized views, sequences |
| 5183–6458 | language, extension, FDW/foreign tables, policy, triggers |
| 6459–7778 | CREATE AGGREGATE/OPERATOR/TYPE, operator classes, DROP, COMMENT, SECURITY LABEL, FETCH |
| 7779–8331 | GRANT/REVOKE, default privileges |
| 8332–8498 | CREATE INDEX |
| 8499–9438 | functions, procedures, aggregates, DO, CAST, TRANSFORM |
| 9439–10762 | REINDEX, ALTER … RENAME / OWNER / SET SCHEMA |
| 10763–12078 | publications, subscriptions, rules, transactions, views, databases, domains, text search, conversions |
| 12079–12494 | VACUUM, ANALYZE, EXPLAIN, PREPARE/EXECUTE |
| 12495–13019 | INSERT, DELETE, LOCK, UPDATE, MERGE |
| 13020–13870 | cursors, SELECT core |
| 13871–14807 | FROM / JOIN, XMLTABLE, JSON_TABLE |
| 14808–15275 | types |
| 15276–16717 | expressions and special functions (WAIT FOR LSN sits at 16718–16739) |
| 16740–17622 | window clauses, expression helpers, JSON clauses |
| 17623–17937 | target list, names, constants |
| 17938–18005 | PL/pgSQL entry points |
| 18006–19078 | keyword lists (could be generated from kwlist.h) |
