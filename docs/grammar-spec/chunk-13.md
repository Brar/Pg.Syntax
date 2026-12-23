# Grammar spec, chunk 13: `interval_second` … `func_expr_common_subexpr`

> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec 13](../planning/workflows/gram19-rd-spec/agents/13-spec-13-interval-second.md) and its adversarial review [verify 13](../planning/workflows/gram19-rd-spec/agents/28-verify-13-interval-second.md). Where they disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.
>
> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the oracle disagrees, the oracle wins and this file is corrected in the same change.
>
> gram.y line numbers refer to `5c839a2a08b9b87a349be97371fac6c5a2873b10`. IDs (`DP-13-nn`, `PREC-13-nn`, `CHK-13-nn`, `T-13-nnn`, `N-13-nn`) are stable: items are never renumbered, and additions get the next free number.

Covers **9 nonterminals** (gram.y lines 15167–16083), 31 decision procedures, 25 precedence entries, 9 action checks and 40 tests.

Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · [Precedence](#precedence) · [Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · [Cross-references](#cross-references) · [Review items](#review-items)

## Nonterminals

### `interval_second`

gram.y 15167 · role: option

- **Summary:** SECOND field of an interval qualifier with optional fractional-seconds precision '(' Iconst ')'; reached only via opt_interval (15108).
- **Node mapping:** inline in IntervalQualifierSyntax: SecondKeyword token + optional IntervalPrecisionSyntax ('(' ICONST ')')
- **FIRST:** SECOND_P

### `JsonType`

gram.y 15179 · role: type

- **Summary:** Keyword JSON as the built-in type name json inside SimpleTypename and ConstTypename; no type modifiers.
- **Node mapping:** JsonTypeNameSyntax : TypeNameSyntax (single JSON token)
- **FIRST:** JSON

### `a_expr`

gram.y 15215 · role: expression

- **Summary:** Unrestricted expression: c_expr plus prefix/infix/postfix operators, IS/IN/BETWEEN/LIKE/quantified predicates, row OVERLAPS row, UNIQUE, DEFAULT, under Bison precedence.
- **Node mapping:** ExpressionSyntax family: BinaryExpressionSyntax, PrefixUnaryExpressionSyntax, TypeCastExpressionSyntax('::'), CollateExpressionSyntax, AtTimeZoneExpressionSyntax, AtLocalExpressionSyntax, LikeExpressionSyntax(+EscapeClauseSyntax), BetweenExpressionSyntax, InExpressionSyntax, QuantifiedComparisonExpressionSyntax (sub_type '(' a_expr ')'; the parentheses are its own), QuantifiedSubqueryComparisonExpressionSyntax (sub_type select_with_parens), IsExpressionSyntax/IsJsonExpressionSyntax/IsNormalizedExpressionSyntax, IsDistinctFromExpressionSyntax, PostfixNullTestExpressionSyntax(ISNULL/NOTNULL), OverlapsExpressionSyntax, UniquePredicateExpressionSyntax, DefaultExpressionSyntax
- **FIRST:** FIRST(c_expr) + '+' '-' Op OPERATOR NOT NOT_LA UNIQUE DEFAULT

### `b_expr`

gram.y 15726 · role: expression

- **Summary:** Restricted expression without boolean keywords: c_expr with ::, unary +/-, arithmetic, comparisons, qual_Op, IS [NOT] DISTINCT FROM, IS [NOT] DOCUMENT.
- **Node mapping:** no own node: same ExpressionSyntax classes, produced by ParseExpression(mode: Restricted)
- **FIRST:** FIRST(c_expr) + '+' '-' Op OPERATOR

### `c_expr`

gram.y 15791 · role: expression

- **Summary:** Primary expression shared by a_expr/b_expr: column refs, constants, $n, parentheses, CASE, function forms, subqueries, EXISTS, ARRAY, rows, GROUPING.
- **Node mapping:** ColumnReferenceSyntax, LiteralExpressionSyntax, TypedLiteralExpressionSyntax, ParameterReferenceSyntax, ParenthesizedExpressionSyntax, IndirectionExpressionSyntax(Expression + SyntaxList\<IndirectionElementSyntax>), CaseExpressionSyntax, ScalarSubqueryExpressionSyntax, ExistsExpressionSyntax, ArraySubqueryExpressionSyntax, ArrayExpressionSyntax, RowExpressionSyntax(ROW? '(' SeparatedSyntaxList\<ExpressionSyntax> ')'), GroupingExpressionSyntax, + func_expr nodes
- **FIRST:** IDENT; all unreserved and col_name keywords; type_func_name keywords (only as func_name '(' / typed literal, COLLATION FOR, CURRENT_SCHEMA); ICONST FCONST SCONST BCONST XCONST PARAM TRUE FALSE NULL '(' CASE CAST ARRAY CURRENT_CATALOG CURRENT_DATE CURRENT_ROLE CURRENT_TIME CURRENT_TIMESTAMP CURRENT_USER LOCALTIME LOCALTIMESTAMP SESSION_USER SYSTEM_USER USER

### `func_application`

gram.y 15928 · role: expression

*Corrected by review item R-13-OC-8.*

- **Summary:** Generic call func_name '(' [ALL|DISTINCT|VARIADIC] args [ORDER BY] ')' or name(\*), without aggregate/window decorations; also the CALL target.
- **Node mapping:** FunctionCallExpressionSyntax (Function: FunctionNameSyntax, ArgumentList: FunctionArgumentListSyntax {'(' , ALL|DISTINCT?, SeparatedSyntaxList\<FunctionArgumentSyntax>, OrderByClauseSyntax?, '\*'?, ')'}) with all decoration slots absent. VARIADIC is an optional keyword on the last FunctionArgumentSyntax, not a separate VariadicArgumentSyntax? slot: such a slot would leave the ',' before VARIADIC in `f(a, VARIADIC b)` with no owner unless the separated list could end in a separator.
- **FIRST:** IDENT, unreserved kw, type_func_name kw; or ColId (incl. col_name kw) followed by '.'/'[' indirection

### `func_expr`

gram.y 16017 · role: expression

- **Summary:** Call with optional WITHIN GROUP, FILTER, IGNORE/RESPECT NULLS, OVER in fixed order; JSON aggregates with FILTER/OVER; or special SQL function syntax.
- **Node mapping:** FunctionCallExpressionSyntax with WithinGroupClauseSyntax?, FilterClauseSyntax?, NullTreatmentClauseSyntax?, OverClauseSyntax?; JsonObjectAggExpressionSyntax/JsonArrayAggExpressionSyntax with FilterClauseSyntax?, OverClauseSyntax?; or a func_expr_common_subexpr node
- **FIRST:** FIRST(func_application) + JSON_OBJECTAGG JSON_ARRAYAGG + FIRST(func_expr_common_subexpr)

### `func_expr_windowless`

gram.y 16074 · role: expression

- **Summary:** Function-like expression without decorations; used by FROM-clause functions, ROWS FROM items, index/statistics/partition expression elements.
- **Node mapping:** no own node: same FunctionCallExpressionSyntax / JSON aggregate / special-form nodes with decoration slots absent (parser flag allowDecorations=false)
- **FIRST:** same as func_expr

### `func_expr_common_subexpr`

gram.y 16083 · role: expression

- **Summary:** SQL special function syntaxes: SQL value functions, CAST/TREAT, EXTRACT, OVERLAY, POSITION, SUBSTRING, TRIM, NULLIF, COALESCE, GREATEST/LEAST, XML\*, JSON\*, MERGE_ACTION, COLLATION FOR.
- **Node mapping:** SqlValueFunctionExpressionSyntax(+optional precision), CollationForExpressionSyntax, CastFunctionExpressionSyntax(CAST|TREAT), ExtractExpressionSyntax, NormalizeExpressionSyntax, OverlayExpressionSyntax, PositionExpressionSyntax, SubstringExpressionSyntax, TrimExpressionSyntax, NullIfExpressionSyntax, KeywordListFunctionExpressionSyntax(COALESCE/GREATEST/LEAST/XMLCONCAT), XmlElementExpressionSyntax, XmlExistsExpressionSyntax, XmlForestExpressionSyntax, XmlParseExpressionSyntax, XmlPiExpressionSyntax, XmlRootExpressionSyntax, XmlSerializeExpressionSyntax, JsonObjectExpressionSyntax, JsonArrayExpressionSyntax, JsonArrayQueryExpressionSyntax, JsonParseExpressionSyntax, JsonScalarExpressionSyntax, JsonSerializeExpressionSyntax, MergeActionExpressionSyntax, JsonPathFunctionExpressionSyntax(JSON_QUERY/JSON_EXISTS/JSON_VALUE); OVERLAY/SUBSTRING plain-call fallbacks -> FunctionCallExpressionSyntax
- **FIRST:** COLLATION CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG CURRENT_SCHEMA CAST EXTRACT NORMALIZE OVERLAY POSITION SUBSTRING TREAT TRIM NULLIF COALESCE GREATEST LEAST XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON_OBJECT JSON_ARRAY JSON JSON_SCALAR JSON_SERIALIZE MERGE_ACTION JSON_QUERY JSON_EXISTS JSON_VALUE (col_name ones only when next is '(')

## Decision procedures

### DP-13-01 · a_expr · gram.y 15215

- **Problem:** Infix/postfix continuation after an operand: which pending rule receives the operand (Bison %left/%right/%nonassoc incl. %prec).
- **Lookahead:** 1 token (+1 for quantified, IS NOT, AT and label tests)
- **Procedure:** Pratt loop ParseA(minBp): lhs=ParseAUnaryOrPrimary(); repeat: classify cur (lbp/assoc/right bp): '::' 21 postfix Typename | COLLATE 17 postfix any_name | AT 16: AT TIME ZONE rbp17, AT LOCAL postfix | '^' 15 L rbp16 | '\*' '/' '%' 14 L rbp15 | '+' '-' 13 L rbp14 | Op, OPERATOR(any_operator) 12 L rbp13 | [NOT_LA] LIKE, [NOT_LA] ILIKE, [NOT_LA] SIMILAR TO 8 nonassoc rbp9 (+ESCAPE rbp9) | [NOT_LA] BETWEEN 8 nonassoc | [NOT_LA] IN_P 8 postfix | \< > = \<= >= \<> 7 nonassoc rbp8 | IS [NOT] DISTINCT FROM 6 nonassoc rbp7 | other IS forms, ISNULL, NOTNULL 6 postfix | AND 4 L rbp5 | OR 3 L rbp4 | quantified op ANY/SOME/ALL: lbp of op's first token, postfix. Stop if cur is no continuation or lbp\<minBp. Immediately after building a NONASSOC binary node of level L: if cur is a continuation token of level L (7: comparison tokens; 8: BETWEEN IN_P LIKE ILIKE SIMILAR NOT_LA; 6: IS ISNULL NOTNULL) -> syntax error at cur (takes priority over any bare-label reading). Postfix results are never checked, so they chain.
- **Examples:**
  - SELECT 1 = 2 = 3 -> error at 2nd '='
  - SELECT 1 IS NULL IS NULL -> accepted
  - SELECT 1 IN (1) IN (true) -> accepted

### DP-13-02 · a_expr · gram.y 15250

- **Problem:** Prefix operators: extent of the operand.
- **Lookahead:** 1
- **Procedure:** In ParseAUnaryOrPrimary: '+'|'-' -> operand ParseA(19) (only '::' binds inside); prefix qual_Op (Op or OPERATOR(any_operator)) -> ParseA(13); NOT|NOT_LA -> ParseA(6) (absorbs everything except AND/OR). Operand bp is independent of the caller's minBp; the result re-enters the caller's loop. Prefix NOT_LA only arises from NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR: NOT between -> NOT of column 'between'; NOT like(x) -> NOT of function call; NOT IN ... -> error at IN.
- **Examples:**
  - SELECT -2 ^ 2 -> (-2)^2; -x COLLATE c -> (-x) COLLATE c; -1::text -> -(1::text)
  - SELECT 1 \< NOT 2 = 3 -> accepted as 1 \< (NOT (2 = 3))
  - SELECT @ -5 + 1 -> @((-5)+1)

### DP-13-03 · a_expr · gram.y 15588

- **Problem:** Binary operator vs quantified comparison (a_expr subquery_Op sub_type ...).
- **Lookahead:** 2 (operator, then ANY/SOME/ALL)
- **Procedure:** If cur is a MathOp token ('+' '-' '\*' '/' '%' '^' '\<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS), Op, LIKE, ILIKE, NOT_LA LIKE or NOT_LA ILIKE, and the token after the operator (after the closing ')' for OPERATOR(any_operator)) is ANY|SOME|ALL -> quantified form with lbp = precedence of the operator's first token (pending same-level nonassoc rule therefore errors first); it is postfix (no nonassoc check afterwards). Then require '(' and ParseParen(QuantArg): outer-level select_with_parens -> subquery form, else exactly one a_expr then ')'. SIMILAR TO / BETWEEN / IN followed by ANY -> syntax error at ANY.
- **Examples:**
  - SELECT 1 = ANY (ARRAY[1]) = true -> accepted
  - SELECT x = ANY ((SELECT ARRAY[1])) FROM t -> subquery form
  - SELECT 'a' LIKE 'b' NOT LIKE ANY (ARRAY['x']) -> error at NOT

### DP-13-04 · a_expr · gram.y 15298

- **Problem:** Optional ESCAPE after LIKE/ILIKE/SIMILAR TO pattern; ESCAPE is also a bare label keyword.
- **Lookahead:** 1
- **Procedure:** After the pattern operand ParseA(9): if cur==ESCAPE always consume it (ESCAPE 9 > rule prec 8, also in target lists) and parse ParseA(9); then apply the level-8 nonassoc check. ESCAPE is not a loop continuation: after a complete LIKE..ESCAPE node a further ESCAPE ends the expression (becomes BareColLabel in target_el, otherwise syntax error at ESCAPE).
- **Examples:**
  - SELECT 'a' LIKE 'b' ESCAPE -> error at end of input
  - SELECT 'a' LIKE 'b' ESCAPE '#' ESCAPE w -> error at "w" (2nd ESCAPE = alias)
  - SELECT 1 FROM t WHERE x LIKE y ESCAPE z ESCAPE w -> error at 2nd ESCAPE

### DP-13-05 · a_expr · gram.y 15511

- **Problem:** BETWEEN [ASYMMETRIC|SYMMETRIC] b_expr AND a_expr.
- **Lookahead:** 1
- **Procedure:** After [NOT_LA] BETWEEN: optional ASYMMETRIC or SYMMETRIC (both reserved; ASYMMETRIC SYMMETRIC -> error at SYMMETRIC); lower bound = ParseB(0) (stops at any non-b_expr token, then AND is required, so COLLATE, IS NULL, LIKE, NOT, DEFAULT there are syntax errors at that token); expect AND; upper bound = ParseA(9) (absorbs + - \* / % ^ Op OPERATOR AT COLLATE ::, stops at comparisons, IS, AND, OR); then level-8 nonassoc check.
- **Examples:**
  - SELECT 1 BETWEEN 0 AND 2 = true -> (BETWEEN) = true
  - SELECT 'b' BETWEEN 'a' COLLATE "C" AND 'c' -> error at COLLATE
  - SELECT 1 BETWEEN 0 AND 2 BETWEEN 0 AND 1 -> error at 2nd BETWEEN

### DP-13-06 · a_expr · gram.y 15396

- **Problem:** Dispatch after IS / IS NOT.
- **Lookahead:** 1-2
- **Procedure:** Consume IS; optional plain NOT (NOT_LA, i.e. NOT before LIKE/ILIKE/IN/BETWEEN/SIMILAR, is a syntax error at NOT); then NULL_P | TRUE_P | FALSE_P | UNKNOWN | DOCUMENT_P | NORMALIZED | NFC|NFD|NFKC|NFKD NORMALIZED (postfix) | DISTINCT FROM a_expr (rbp7, nonassoc 6) | JSON [VALUE_P|ARRAY|OBJECT_P|SCALAR] [WITH|WITHOUT UNIQUE [KEYS]] (postfix; each optional part is consumed whenever its token is present: VALUE/OBJECT/SCALAR/KEYS are never bare labels here and WITH/WITHOUT always start the uniqueness clause, %prec UNBOUNDED at 17433/17447-17450); any other token -> syntax error at it.
- **Examples:**
  - SELECT x IS JSON value FROM t -> VALUE is the type constraint
  - CREATE VIEW v AS SELECT \* FROM t WHERE x IS JSON WITH CHECK OPTION -> error at CHECK
  - SELECT 1 IS NOT LIKE 'a' -> error at NOT

### DP-13-07 · a_expr · gram.y 15227

- **Problem:** AT TIME ZONE vs AT LOCAL vs AT as bare label.
- **Lookahead:** 2
- **Procedure:** cur==AT: next==TIME -> consume AT TIME, expect ZONE, operand ParseA(17) (so '::' and COLLATE bind into the zone operand; AT is left-assoc); next==LOCAL -> postfix AT LOCAL; otherwise, in the outermost loop of a target_el expression stop (AT is the alias), else consume AT and report syntax error at the next token.
- **Examples:**
  - SELECT ts AT TIME ZONE 'a' AT LOCAL FROM t -> accepted
  - SELECT 1::int at -> alias at
  - SELECT 1 + 2 at -> error at end of input

### DP-13-08 · a_expr · gram.y 15543

- **Problem:** [NOT] IN: subquery vs value list.
- **Lookahead:** k (paren nesting)
- **Procedure:** After [NOT_LA] IN_P require '(' and ParseParen(InList): outer-level select_with_parens (SELECT/VALUES '('/TABLE/WITH, or nested parens that close as a select, see c_expr paren DP) -> IN subquery; otherwise expr_list (>=1 a_expr) ')'. Postfix node: no indirection afterwards, no nonassoc check afterwards.
- **Examples:**
  - SELECT 1 IN ((SELECT 1)) -> IN subquery
  - SELECT 1 IN ((SELECT 1), 2) -> value list
  - SELECT 1 IN () -> error at ')'

### DP-13-09 · a_expr · gram.y 15432

- **Problem:** row OVERLAPS row vs explicit_row/implicit_row (decided by OVERLAPS after the row's ')').
- **Lookahead:** 1 (token after the row's ')')
- **Procedure:** Only in a_expr mode, at the start of any a_expr operand (top level, binary right operands, prefix operands, BETWEEN upper bound, parenthesized a_expr...): if the primary just parsed is a bare ROW(...) or implicit row (2+ elements, no extra parens, nothing applied yet) and cur==OVERLAPS: consume it, parse the second row, which must be ROW '(' [expr_list] ')' or '(' expr_list ',' a_expr ')' (a lone '(' x ')' errors at its ')'), then immediately run the left/right count checks; the result is a primary for the loop. Never in b_expr or c_expr-only contexts.
- **Examples:**
  - SELECT 1 + (1,2) OVERLAPS (3,4) -> accepted, 1 + (overlaps)
  - SELECT ((1,2)) OVERLAPS ((3,4)) -> error at OVERLAPS
  - SELECT (1,2) OVERLAPS (3) -> error at ')'

### DP-13-10 · a_expr · gram.y 15607

- **Problem:** a_expr-only primaries UNIQUE and DEFAULT.
- **Lookahead:** 1
- **Procedure:** UNIQUE -> optional NULLS_P DISTINCT | NULLS_P NOT DISTINCT, then ParseParen(SelectOnly), then raise the 0A000 error at UNIQUE at once (before inspecting the next token). DEFAULT -> DefaultExpression primary. Both are invalid in b_expr (error at the keyword).
- **Examples:**
  - SELECT UNIQUE (SELECT 1) + -> 0A000 at UNIQUE
  - SELECT UNIQUE NULLS NOT DISTINCT (SELECT 1) -> 0A000
  - SELECT 1 BETWEEN DEFAULT AND 2 -> error at DEFAULT

### DP-13-11 · a_expr · gram.y 15215

- **Problem:** Operator keyword vs BareColLabel (target_el: a_expr BareColLabel, 17557).
- **Lookahead:** 2
- **Procedure:** Only in the OUTERMOST loop of a target_el expression (no pending operator) and only after the nonassoc check passed, these bare-label keywords are operators only if the next token fits: AND/OR (next in FIRST(a_expr)), LIKE/ILIKE (FIRST(a_expr)+ANY/SOME/ALL), IS (NULL NOT TRUE FALSE UNKNOWN DISTINCT DOCUMENT NORMALIZED NFC NFD NFKC NFKD JSON), BETWEEN (FIRST(b_expr)+ASYMMETRIC/SYMMETRIC), IN_P ('('), SIMILAR (TO), AT (TIME/LOCAL), COLLATE (ColId token), OPERATOR ('('); otherwise stop and let target_el take it as alias. In every nested loop they are unconditional operators (bad next token -> error at that token). Plain NOT after a complete target expression is always an alias.
- **Examples:**
  - SELECT 2 between -> alias between
  - SELECT 1 = 2 between -> error at end of input
  - SELECT 1 NOT NULL -> error at NULL (NOT is the alias)

### DP-13-12 · a_expr · gram.y 16213

*Corrected by review item R-14-REF-1.*

- **Problem:** SIMILAR inside the first SUBSTRING argument (substr_list a_expr SIMILAR a_expr ESCAPE a_expr, 17130).
- **Lookahead:** 2
- **Procedure:** Parse the first SUBSTRING argument with ParseA(0, stopAtSimilarWithoutTo). In every operator loop of the first argument, outermost included, apply the %nonassoc check first when cur==SIMILAR. The check fires if the left operand was just completed by a level-8 (Bison 841) rule that ends in an a_expr: [NOT] LIKE, [NOT] ILIKE or [NOT] SIMILAR TO (with or without ESCAPE), or [NOT] BETWEEN [SYMMETRIC] b_expr AND a_expr. In that case report 'syntax error at or near "SIMILAR"', whatever LA2 is. The check does not fire after [NOT] IN (...), after the subquery forms (x LIKE ANY (...)), or after postfix IS/ISNULL/NOTNULL forms. For example, substring('a' IN ('b') SIMILAR 'c' ESCAPE 'd') is accepted. Only after the check passes: in the outermost loop, SIMILAR followed by TO is the operator; when LA2 != TO, stop at SIMILAR and let substr_list consume 'SIMILAR a_expr ESCAPE a_expr'. In a nested loop where SIMILAR binds tighter than the pending operator (under NOT, AND, '=', '\<', IS DISTINCT FROM, ...), consume SIMILAR as SIMILAR TO and report the error at LA2 if it is not TO.
- **Examples:**
  - SELECT substring('abc' SIMILAR 'a' ESCAPE '#') -> substr_list
  - SELECT substring('abc' SIMILAR TO 'a') -> plain call with boolean arg
  - SELECT substring(NOT true SIMILAR 'a' ESCAPE '#') -> error at 'a'
  - SELECT substring('a' LIKE 'b' SIMILAR 'c' ESCAPE 'd') -> error at SIMILAR (%nonassoc), not the substr_list form

### DP-13-13 · b_expr · gram.y 15726

*Corrected by review item R-13-REF-1, R-03-REF-2 (chunk 03).*

- **Problem:** Restricted operator loop.
- **Lookahead:** 1
- **Procedure:** ParseB(minBp), same Pratt scheme with only: '::' 21 postfix; '^' 15; '\*' '/' '%' 14; '+' '-' 13; Op/OPERATOR(...) 12 (all L); \< > = \<= >= \<> 7 nonassoc rbp8; IS 6: after IS [NOT] only DISTINCT FROM b_expr (infix, nonassoc, rbp7) or DOCUMENT (postfix); IS is always consumed, any other token after IS / IS NOT is an error at it. IS [NOT] DOCUMENT is a postfix operator at IS precedence. It wraps the current left operand and clears any pending non-associativity state, and the loop then continues with any operator of sufficient precedence (IS, comparisons, + - \* / % ^, Op/qual_Op, TYPECAST). Raise non-associativity errors only in two cases. (a) The right operand of an infix comparison (\< > = \<= >= \<>/!=) is complete and the next token is another comparison: error at that token. (b) The right operand of an infix IS [NOT] DISTINCT FROM is complete and the next token is IS: error at IS. Higher-precedence operators after IS DISTINCT FROM's right operand bind into it: 'DEFAULT 1 IS DISTINCT FROM 2 = 3' is accepted. Prefix '+'/'-' rbp19, qual_Op rbp13. NOT, AND, OR, LIKE, IN, BETWEEN, ISNULL, COLLATE, AT, OVERLAPS, DEFAULT, UNIQUE end the b_expr (callers: BETWEEN lower bound, POSITION, column DEFAULT, XMLTABLE/XMLNAMESPACES options). Quantified forms: ParseB never looks ahead for ANY, SOME or ALL. It always consumes '+' '-' '\*' '/' '%' '^', the comparison operators, Op and OPERATOR(any_operator) as left-associative or nonassoc binary operators. The right operand ParseB(rbp) then raises the syntax error at ANY, SOME or ALL. Only quantified forms that start with LIKE, ILIKE or NOT_LA end the b_expr, because those tokens are not b_expr continuations, and the caller then errors at LIKE, ILIKE or NOT.
- **Examples:**
  - SELECT 1 BETWEEN 0 IS NULL AND 2 -> error at NULL
  - SELECT position(a = b IN c) FROM t -> accepted ((a = b) IN c)
  - CREATE TABLE t (c int DEFAULT 1 IS NULL) -> error at NULL
  - SELECT 1 BETWEEN 0 = ANY (ARRAY[1]) AND 2 -> error at ANY, not at '='
  - CREATE TABLE t (a int DEFAULT 1 = 2 IS DOCUMENT = 3) and CREATE TABLE t (a int DEFAULT 1 IS DOCUMENT IS DOCUMENT) -> both accepted; CREATE TABLE t (a int DEFAULT 1 IS DISTINCT FROM 2 IS DOCUMENT) -> error at the 2nd IS (T-03-033 … T-03-035)

### DP-13-14 · c_expr · gram.y 15810

- **Problem:** '(' at a primary: parenthesized a_expr vs implicit row vs select_with_parens [indirection] (shared prefix, unbounded paren nesting).
- **Lookahead:** unbounded paren nesting; decided at the token after each inner ')'
- **Procedure:** ParseParen(Primary): consume '('. (1) cur in {SELECT,TABLE,WITH} or (VALUES and next=='(') -> select_no_parens ')' => SubqueryParen. (2) cur=='(' -> inner=recursive ParseParen; if inner is a bare SubqueryParen: cur==')' -> consume, wrap (select_with_parens '(' select_with_parens ')', Bison shift via %prec UMINUS\<')'); cur in {UNION,INTERSECT,EXCEPT,ORDER,LIMIT,OFFSET,FETCH,FOR} -> continue a select_no_parens whose first select_clause is inner, then ')' => SubqueryParen; else inner becomes a scalar-subquery primary (+indirection on '.'/'[') seeding (3). (3) parse a_expr (seeded); ',' -> implicit row (more a_exprs) ')'; else ')' -> ParenthesizedExpression + opt_indirection. A top-level SubqueryParen: '.'/'[' -> indirection, else ScalarSubquery. Modes InList/QuantArg: outer select -> subquery form, else expr_list / one a_expr, no row/indirection. Mode SelectOnly (EXISTS, ARRAY, UNIQUE): only selects at every nesting level, anything else is an error at that token.
- **Examples:**
  - SELECT ((SELECT 1)) -> doubly parenthesized subquery
  - SELECT ((SELECT 1) UNION SELECT 2) -> subquery of a union
  - SELECT EXISTS ((SELECT 1) + 1) -> error at '+'

### DP-13-15 · c_expr · gram.y 15791

*Corrected by review item R-14-OC-3.*

- **Problem:** Keyword-led primaries vs identifiers (keyword categories).
- **Lookahead:** 2
- **Procedure:** col_name keywords with special forms (EXISTS ROW GROUPING EXTRACT NORMALIZE OVERLAY POSITION SUBSTRING TREAT TRIM NULLIF COALESCE GREATEST LEAST XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON_OBJECT JSON_ARRAY JSON_SCALAR JSON_SERIALIZE MERGE_ACTION JSON_QUERY JSON_EXISTS JSON_VALUE JSON_OBJECTAGG JSON_ARRAYAGG JSON) take the special form iff next=='(' (JSON also: next==SCONST -> typed literal); otherwise ColId path (SELECT row, SELECT coalesce.x(1)). Reserved CASE CAST ARRAY CURRENT_\* LOCALTIME[STAMP] SESSION_USER SYSTEM_USER USER CURRENT_CATALOG: only their forms (ARRAY: '(' select or '[' array_expr). COLLATION: next FOR -> COLLATION FOR, else func_name path; CURRENT_SCHEMA: next '(' or SCONST (or := / => as argument name) -> func_name path, else SQLValueFunction. OPERATOR (unreserved): next '(' -> prefix OPERATOR(any_operator) where a prefix qual_Op can start, i.e. at a_expr/b_expr primaries (never a call 'operator(...)' there); in c_expr-only and func_expr_windowless positions operator(...) is an ordinary call (SELECT xmlexists(operator(1) PASSING x) is accepted); else ColId. DOUBLE: next PRECISION -> typed literal.
- **Examples:**
  - SELECT operator(1) -> error at 1
  - SELECT current_schema 'x' -> typed literal of type current_schema
  - SELECT collation -> error at end of input

### DP-13-16 · c_expr · gram.y 15791

- **Problem:** Name-led primaries: columnref vs func_application vs typed literal (func_name Sconst / func_name '(' args ')' Sconst).
- **Lookahead:** unbounded (indirection), then 1
- **Procedure:** name token (ColId: IDENT/unreserved/col_name; type_func_name only before '(' or SCONST) then, for ColId, indirection while cur in {'.','['}. Then '(' -> func_application (with indirection: check_func_name, any '.\*' or subscript element -> parser_yyerror syntax error at '('; bare non-type col_name kw -> syntax error at '('); SCONST -> typed literal (same check, error at the SCONST); else columnref (makeColumnRef: '.\*' not last -> improper use of "\*" at cur). After func_application's ')': SCONST -> AexprConst typmod literal, only for the plain func_arg_list [ORDER BY] form (named arg -> 'type modifier cannot have parameter name' @arg; ORDER BY -> 'type modifier cannot have ORDER BY' @ORDER), other forms -> syntax error at the SCONST; else func_expr decorations.
- **Examples:**
  - SELECT foo(a := 1) 'x' -> type modifier cannot have parameter name
  - SELECT a.b[1]('x') -> syntax error at '('
  - SELECT foo() 'x' -> syntax error at 'x'

### DP-13-17 · c_expr · gram.y 15793

- **Problem:** Which primaries take indirection ('.' attr_name, '.\*', [i], [i:j]).
- **Lookahead:** 1
- **Procedure:** Only PARAM, '(' a_expr ')', select_with_parens (and columnref) loop on '.'/'['; after the loop run check_indirection ('.\*' must be last; error at the first token after the list). Rows, ARRAY[...], ARRAY(subquery), EXISTS, CASE, constants, GROUPING, function calls and special forms take none: '.' or '[' right after them is a syntax error at that token.
- **Examples:**
  - SELECT (1,2).f1 -> error at '.'
  - SELECT ARRAY[1,2][1] -> error at '['
  - SELECT now().x -> error at '.'

### DP-13-18 · func_application · gram.y 15928

- **Problem:** Argument list shape after func_name '('.
- **Lookahead:** 2 (named-argument test)
- **Procedure:** ')' -> no args; '\*' -> expect ')' (error at any other token); VARIADIC -> func_arg_expr [ORDER BY sortby_list] ')' (no further ','); ALL|DISTINCT -> plain func_arg_list (VARIADIC not allowed) [ORDER BY] ')'; else func_arg_list where VARIADIC after a ',' starts the final argument (then only [ORDER BY] ')'). func_arg_expr: cur in type_function_name (IDENT, unreserved, type_func_name; NOT col_name) and next in {COLON_EQUALS, EQUALS_GREATER} -> named arg, else a_expr.
- **Examples:**
  - SELECT count(\*, 1) -> error at ','
  - SELECT f(a, VARIADIC b, c) -> error at 2nd ','
  - SELECT f(json => 1) -> error at '=>'

### DP-13-19 · func_expr · gram.y 16017

- **Problem:** Optional decorations after func_application / json_aggregate_func; windowless contexts.
- **Lookahead:** 1
- **Procedure:** Expression context: after func_application parse in fixed order [WITHIN GROUP_P '(' sort_clause ')'] [FILTER '(' WHERE a_expr ')'] [IGNORE_P|RESPECT_P NULLS_P] [OVER (window_specification | ColId)]; each introducer is consumed whenever present (AS_LABEL keywords, never otherwise valid after an operand); wrong order -> syntax error at the misplaced keyword; then run the WITHIN GROUP checks. After json_aggregate_func only [FILTER] [OVER]. func_expr_windowless callers (FROM function, ROWS FROM, index/statistics/partition elements) and CALL parse no decorations; such tokens belong to the caller.
- **Examples:**
  - SELECT lag(1) IGNORE NULLS OVER () -> accepted
  - SELECT json_arrayagg(1) IGNORE NULLS -> error at IGNORE
  - SELECT \* FROM generate_series(1,2) over -> accepted, alias over

### DP-13-20 · func_expr_common_subexpr · gram.y 16099

- **Problem:** Optional precision of CURRENT_TIME, CURRENT_TIMESTAMP, LOCALTIME, LOCALTIMESTAMP.
- **Lookahead:** 1
- **Procedure:** If cur=='(' always consume it, then require ICONST (unsigned; an integer overflowing int32 lexes as FCONST -> error) and ')'. CURRENT_DATE, CURRENT_ROLE, CURRENT_USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG never take '(' -> syntax error at '('.
- **Examples:**
  - SELECT current_time(-1) -> error at '-'
  - SELECT current_date() -> error at '('

### DP-13-21 · func_expr_common_subexpr · gram.y 16181

- **Problem:** OVERLAY / SUBSTRING: special list vs plain call (func_arg_list_opt).
- **Lookahead:** 1 after first argument
- **Procedure:** After '(': ')' -> plain call without args; type_function_name + ':='/'=>' -> plain func_arg_list; else parse first a_expr (SUBSTRING: stopAtSimilarWithoutTo). OVERLAY: PLACING -> a PLACING b FROM c [FOR d]. SUBSTRING: FROM -> a FROM b [FOR c]; FOR -> a FOR b [FROM c]; SIMILAR -> a SIMILAR b ESCAPE c. Otherwise continue as plain func_arg_list (',' ...) ')' (no VARIADIC, no ORDER BY).
- **Examples:**
  - SELECT overlay('abc' PLACING 'x' FROM 2)
  - SELECT overlay('abc', 'x', 2) -> plain call overlay(...)
  - SELECT substring(x FROM 1 FOR 2 FOR 3) FROM t -> error at 2nd FOR

### DP-13-22 · func_expr_common_subexpr · gram.y 16250

- **Problem:** TRIM argument forms.
- **Lookahead:** 1
- **Procedure:** After '(': optional BOTH|LEADING|TRAILING (reserved); then FROM expr_list | a_expr then (FROM expr_list | {',' a_expr}) ; then ')'. Empty list -> error at ')'.
- **Examples:**
  - SELECT trim(BOTH 'x' FROM 'xax')
  - SELECT trim(LEADING FROM 'x')
  - SELECT trim() -> error at ')'

### DP-13-23 · func_expr_common_subexpr · gram.y 16160

- **Problem:** Fixed-shape forms (no plain-call fallback).
- **Lookahead:** 1
- **Procedure:** EXTRACT: field must be IDENT | YEAR_P | MONTH_P | DAY_P | HOUR_P | MINUTE_P | SECOND_P | SCONST (other keywords error) then FROM a_expr; NORMALIZE: a_expr [',' NFC|NFD|NFKC|NFKD]; POSITION: b_expr IN_P b_expr; NULLIF: exactly two a_exprs; CAST/TREAT: a_expr AS Typename (full Typename incl. SETOF and array bounds); COALESCE/GREATEST/LEAST/XMLCONCAT/GROUPING: expr_list (>=1, no named args); MERGE_ACTION: '(' ')'.
- **Examples:**
  - SELECT extract(value FROM now()) -> error at value
  - SELECT position('a', 'abc') -> error at ','
  - SELECT normalize('a', 'nfc') -> error at 'nfc'

### DP-13-24 · func_expr_common_subexpr · gram.y 16319

- **Problem:** XMLELEMENT: xml_attributes vs content expr_list after NAME ColLabel ','.
- **Lookahead:** 2
- **Procedure:** After ',': XMLATTRIBUTES with next=='(' -> xml_attributes, then optional ',' expr_list; otherwise expr_list (XMLATTRIBUTES not followed by '(' is a column reference).
- **Examples:**
  - SELECT xmlelement(name foo, xmlattributes(1 AS a), 'x')
  - SELECT xmlelement(name foo, xmlattributes) FROM t -> column ref

### DP-13-25 · func_expr_common_subexpr · gram.y 16331

- **Problem:** XMLEXISTS / XMLPARSE / XMLROOT / XMLSERIALIZE / XMLPI shapes and keyword-vs-identifier choices.
- **Lookahead:** 2
- **Procedure:** XMLEXISTS: first arg is a c_expr only (any operator after it -> error), then PASSING [BY REF|BY VALUE] c_expr [BY REF|BY VALUE]; BY followed by REF/VALUE is the mechanism, else BY is a ColId. XMLPARSE: DOCUMENT|CONTENT a_expr [PRESERVE|STRIP WHITESPACE]. XMLSERIALIZE: DOCUMENT|CONTENT a_expr AS SimpleTypename (no array bounds/SETOF) [INDENT | NO INDENT]. XMLROOT: a_expr ',' VERSION_P (NO VALUE_P when NO is followed by VALUE, else a_expr) [',' STANDALONE_P (YES_P | NO [VALUE_P])]. XMLPI: NAME_P ColLabel [',' a_expr].
- **Examples:**
  - SELECT xmlexists('//a' || 'b' PASSING '\<a/>') -> error at '||'
  - SELECT xmlroot(x, version no value, standalone no value) FROM t
  - SELECT xmlserialize(document x AS text[]) FROM t -> error at '['

### DP-13-26 · func_expr_common_subexpr · gram.y 16378

- **Problem:** JSON_OBJECT: legacy func_arg_list vs key/value list vs empty/RETURNING-only.
- **Lookahead:** 2
- **Procedure:** After '(': ')' or RETURNING -> form 3. Else if cur in type_function_name and next in {':=','=>'} -> legacy func_arg_list (no VARIADIC/ORDER BY). Else parse a primary p; if cur==VALUE_P (and p is a bare c_expr) -> key/value form; else continue the a_expr loop from p; then ':' -> key/value form, ',' or ')' -> legacy list. Key/value form: (c_expr VALUE | a_expr ':') json_value_expr {',' same} [NULL ON NULL | ABSENT ON NULL] [WITH|WITHOUT UNIQUE [KEYS]] [RETURNING Typename [FORMAT JSON [ENCODING name]]] ')'. Mixing forms -> error at the offending token.
- **Examples:**
  - SELECT json_object(1::text VALUE 1) -> error at VALUE
  - SELECT json_object('a': 1, 'b', 2) -> error at 2nd ','
  - SELECT json_object() -> accepted

### DP-13-27 · func_expr_common_subexpr · gram.y 16409

- **Problem:** JSON_ARRAY: query form vs value list vs empty.
- **Lookahead:** k (paren nesting)
- **Procedure:** After '(': ')' or RETURNING -> empty form. cur in {SELECT,TABLE,WITH} or (VALUES and next=='(') -> query form: select_no_parens [FORMAT_LA JSON [ENCODING name]] [RETURNING ...] ')' (no NULL/ABSENT clause; NULL/ABSENT after the query is a target alias). cur=='(' -> inner=ParseParen(Primary): bare subquery followed by UNION/INTERSECT/EXCEPT/ORDER/LIMIT/OFFSET/FETCH/FOR -> query form continuing from it; otherwise value form seeded with inner. Value form: json_value_expr {',' json_value_expr} [NULL ON NULL | ABSENT ON NULL] [RETURNING ...] ')'.
- **Examples:**
  - SELECT json_array((SELECT 1) ORDER BY 1) -> query form
  - SELECT json_array((SELECT 1)) -> value form
  - SELECT json_array(SELECT 1 NULL ON NULL) -> error at ON

### DP-13-28 · func_expr_common_subexpr · gram.y 16487

- **Problem:** JSON_QUERY / JSON_EXISTS / JSON_VALUE clause sequence; JSON(), JSON_SCALAR, JSON_SERIALIZE.
- **Lookahead:** 1
- **Procedure:** json_value_expr ',' a_expr, then in order: [PASSING json_value_expr AS ColLabel {',' ...}] [RETURNING Typename [FORMAT JSON ...]] (not JSON_EXISTS) [WITH [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER | WITHOUT [ARRAY] WRAPPER] (JSON_QUERY only) [KEEP|OMIT QUOTES [ON SCALAR STRING]] (JSON_QUERY only) [behavior ON EMPTY [behavior ON ERROR] | behavior ON ERROR] (JSON_EXISTS: behavior ON ERROR only) ')', behavior = DEFAULT a_expr | ERROR | NULL | TRUE | FALSE | UNKNOWN | EMPTY [ARRAY|OBJECT]. Out-of-order clause -> error at its first token. JSON '(' json_value_expr [WITH|WITHOUT UNIQUE [KEYS]] ')'; JSON_SCALAR '(' a_expr ')'; JSON_SERIALIZE '(' json_value_expr [RETURNING ...] ')'.
- **Examples:**
  - SELECT json_query(js, '$' KEEP QUOTES WITH WRAPPER) FROM t -> error at WITH
  - SELECT json_value(js, '$' NULL ON ERROR NULL ON EMPTY) FROM t -> error at 2nd NULL
  - SELECT json_exists(js, '$' TRUE ON EMPTY) FROM t -> error at EMPTY

### DP-13-29 · interval_second · gram.y 15172

- **Problem:** SECOND vs SECOND '(' Iconst ')'.
- **Lookahead:** 1
- **Procedure:** After SECOND_P: if cur=='(' always consume (no conflict) and require ICONST ')'; else plain SECOND. SECOND is AS_LABEL, never an alias.
- **Examples:**
  - SELECT interval '1' day to second(3) -> accepted
  - SELECT interval '1' second (x) -> error at x
  - SELECT 1 second -> error at second

### DP-13-30 · JsonType · gram.y 15179

- **Problem:** JSON as type name vs other uses of the JSON keyword.
- **Lookahead:** 1
- **Procedure:** In Typename contexts JSON is JsonType (no typmods: '::json(1)' -> error at '('). In c_expr position: next '(' -> JSON(...) parse expression; next SCONST -> typed literal; else ColId (columnref or qualified name). After IS [NOT] it is json_predicate_type_constraint.
- **Examples:**
  - SELECT json 'x' -> typed literal
  - SELECT 1::json(1) -> error at '('
  - SELECT json.x FROM t -> column reference

### DP-13-31 · c_expr · gram.y 15792

*Source: added from review item R-13-MDP-1.*

- **Problem:** Type-name keywords at a primary: a typed literal (AexprConst via ConstTypename or ConstInterval, then Sconst) versus a ColId column reference. The keyword-led DP covers only JSON and DOUBLE PRECISION. The name-led DP covers only bare non-type col_name keywords. Nothing says what happens to INT, INTEGER, SMALLINT, BIGINT, REAL, BOOLEAN, FLOAT, DECIMAL, DEC, NUMERIC, BIT, CHARACTER, CHAR, VARCHAR, NATIONAL, NCHAR, TIME, TIMESTAMP and INTERVAL. These are all col_name keywords that can never be function names.
- **Procedure:** At a primary:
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

## Precedence

### PREC-13-01 · gram.y 15216

- **Rule:** a_expr TYPECAST Typename (implicit, b_expr 15728 same)
- **Precedence:** TYPECAST 21 (token)
- **Effect:** Every pending a_expr/b_expr rule shifts '::' (incl. unary minus): -1::text = -(1::text), a + b::t = a + (b::t). Postfix, so it never conflicts on its right.

### PREC-13-02 · gram.y 15218

- **Rule:** a_expr COLLATE any_name (implicit)
- **Precedence:** COLLATE 17 (token)
- **Effect:** Shifted over binary ops and AT TIME ZONE (x AT TIME ZONE y COLLATE c binds into y), reduced after unary +/- (UMINUS 18): -x COLLATE c = (-x) COLLATE c.

### PREC-13-03 · gram.y 15227

- **Rule:** a_expr AT TIME ZONE a_expr %prec AT
- **Precedence:** AT 16 %left
- **Effect:** Last terminal ZONE has no precedence, so %prec is required. Zone operand absorbs only '::' and COLLATE; reduce on AT (left-assoc chain) and all lower tokens.

### PREC-13-04 · gram.y 15234

- **Rule:** a_expr AT LOCAL %prec AT
- **Precedence:** AT 16
- **Effect:** No observable effect (rule ends in a terminal). Binding to the left operand uses token AT 16 (shifted inside + - \* / % ^ Op operands).

### PREC-13-05 · gram.y 15250

- **Rule:** '+' a_expr / '-' a_expr %prec UMINUS (b_expr 15730/15732 same)
- **Precedence:** UMINUS 18 %right
- **Effect:** Operand absorbs only '::'; all binaries, COLLATE and AT reduce first: -2^2 = (-2)^2.

### PREC-13-06 · gram.y 15254

- **Rule:** a_expr '+'|'-'|'\*'|'/'|'%'|'^' a_expr (implicit; b_expr 15734-15744)
- **Precedence:** + - 13, \* / % 14, ^ 15, all %left
- **Effect:** Standard arithmetic; each shifts higher levels plus AT, COLLATE, '::' and reduces on equal/lower levels.

### PREC-13-07 · gram.y 15266

- **Rule:** a_expr '\<'|'>'|'='|LESS_EQUALS|GREATER_EQUALS|NOT_EQUALS a_expr (implicit; b_expr 15746-15756)
- **Precedence:** 7 %nonassoc
- **Effect:** Error action on any comparison token after the right operand (a = b = c, a = b = ANY(...)); reduce on IS ISNULL NOTNULL AND OR; shift level-8 predicates (a = b IN (1) = a = (b IN (1))).

### PREC-13-08 · gram.y 15279

- **Rule:** a_expr qual_Op a_expr %prec Op (b_expr 15758)
- **Precedence:** Op 12 %left
- **Effect:** RHS has no terminal, so %prec is required. Binds looser than + - \* / % ^ AT COLLATE ::, tighter than predicates/comparisons/AND/OR; left-assoc with Op and OPERATOR.

### PREC-13-09 · gram.y 15281

- **Rule:** qual_Op a_expr %prec Op (b_expr 15760)
- **Precedence:** Op 12
- **Effect:** Prefix user operator operand runs to the next token of prec \<= 12: @ x + 1 = @(x + 1); @ x = 1 = (@x) = 1.

### PREC-13-10 · gram.y 15284

- **Rule:** a_expr AND a_expr / a_expr OR a_expr (implicit)
- **Precedence:** AND 4 %left, OR 3 %left
- **Effect:** AND binds tighter than OR; both shift every other continuation token.

### PREC-13-11 · gram.y 15288

- **Rule:** NOT a_expr (implicit)
- **Precedence:** NOT 5 %right
- **Effect:** Operand absorbs everything except AND/OR: NOT a = b IS NULL = NOT ((a = b) IS NULL).

### PREC-13-12 · gram.y 15290

- **Rule:** NOT_LA a_expr %prec NOT
- **Precedence:** NOT 5
- **Effect:** Prefix NOT_LA (NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR used as names) behaves like NOT instead of NOT_LA's 8.

### PREC-13-13 · gram.y 15293

- **Rule:** a_expr LIKE a_expr / a_expr ILIKE a_expr (implicit)
- **Precedence:** LIKE/ILIKE 8 %nonassoc
- **Effect:** Shift ESCAPE (9) and + - \* / % ^ Op OPERATOR AT COLLATE ::; error on BETWEEN IN_P LIKE ILIKE SIMILAR NOT_LA; reduce on comparisons IS ISNULL NOTNULL AND OR.

### PREC-13-14 · gram.y 15298

- **Rule:** a_expr LIKE a_expr ESCAPE a_expr %prec LIKE (ILIKE 15326 %prec ILIKE)
- **Precedence:** 8 instead of ESCAPE's 9
- **Effect:** Keeps the level-8 nonassoc errors after the escape operand (a LIKE b ESCAPE c LIKE d -> error at LIKE); no ESCAPE shift possible after it.

### PREC-13-15 · gram.y 15307

- **Rule:** a_expr NOT_LA LIKE|ILIKE a_expr [ESCAPE a_expr] %prec NOT_LA (15307,15312,15335,15340)
- **Precedence:** NOT_LA 8 %nonassoc
- **Effect:** Same as LIKE; the ESCAPE variants get 8 instead of 9.

### PREC-13-16 · gram.y 15350

- **Rule:** a_expr [NOT_LA] SIMILAR TO a_expr [ESCAPE a_expr] %prec SIMILAR/NOT_LA (15350,15359,15368,15377)
- **Precedence:** 8 %nonassoc
- **Effect:** Required: last terminal TO/ESCAPE would give none/9. Same behaviour as LIKE.

### PREC-13-17 · gram.y 15396

*Corrected: line citations completed (M0 step 2 reconciliation).*

*Corrected by review item R-03-REF-2 (chunk 03).*

- **Rule:** a_expr IS [NOT] NULL/TRUE/FALSE/UNKNOWN %prec IS; IS [NOT] DOCUMENT/NORMALIZED/JSON %prec IS (15396-15494, 15623-15695; the uses at 15676 and 15695 sit in commented-out SQL/JSON alternatives); b_expr IS [NOT] DOCUMENT_P %prec IS (15770, 15775: the state after DOCUMENT_P is consistent, so Bison reduces without consulting the lookahead and this %prec is never consulted); ISNULL/NOTNULL implicit
- **Precedence:** IS 6
- **Effect:** No observable effect on the right (rules end in a terminal or closed nonterminal), so x IS NULL IS NULL chains. Left binding uses tokens IS/ISNULL/NOTNULL 6: a = b IS NULL = (a = b) IS NULL; NOT a IS NULL = NOT (a IS NULL).

### PREC-13-18 · gram.y 15503

*Corrected: line citations completed (M0 step 2 reconciliation).*

- **Rule:** a_expr IS [NOT] DISTINCT FROM a_expr %prec IS (15503, 15507; b_expr 15762/15766)
- **Precedence:** IS 6 %nonassoc
- **Effect:** Required (last terminal FROM has none). Error on IS ISNULL NOTNULL after the right operand (b_expr: IS only); reduce on AND OR; shift comparisons and higher.

### PREC-13-19 · gram.y 15511

- **Rule:** a_expr [NOT_LA] BETWEEN [SYMMETRIC|opt_asymmetric] b_expr AND a_expr %prec BETWEEN/NOT_LA (15511-15535)
- **Precedence:** 8 instead of AND's 4
- **Effect:** Upper bound absorbs only + - \* / % ^ Op OPERATOR AT COLLATE ::; comparisons/IS/AND/OR reduce: x BETWEEN 1 AND 2 = true = (BETWEEN) = true; level-8 tokens -> error.

### PREC-13-20 · gram.y 15543

- **Rule:** a_expr [NOT_LA] IN_P select_with_parens | '(' expr_list ')' (implicit IN_P or ')', 15565 %prec NOT_LA)
- **Precedence:** 8 / ')' 20
- **Effect:** No observable effect (closed right end; x IN (1) IN (true) accepted). Left binding uses token IN_P/NOT_LA 8.

### PREC-13-21 · gram.y 15588

- **Rule:** a_expr subquery_Op sub_type select_with_parens | '(' a_expr ')' %prec Op
- **Precedence:** Op 12
- **Effect:** No observable effect (closed right end). Left binding uses the precedence of subquery_Op's first token (MathOp char, Op/OPERATOR 12, LIKE/ILIKE/NOT_LA 8).

### PREC-13-22 · gram.y 15827

- **Rule:** c_expr: select_with_parens %prec UMINUS
- **Precedence:** UMINUS 18 \< ')' 20
- **Effect:** Shift ')' after an inner select_with_parens: ((SELECT 1)) is a doubly parenthesized select, so x IN ((SELECT 1)) and = ANY ((SELECT ..)) are subquery forms.

### PREC-13-23 · gram.y 18171

*Corrected by review item R-14-OC-3.*

- **Rule:** unreserved_keyword: OPERATOR (outside chunk; affects qual_Op prefix vs func_name)
- **Precedence:** OPERATOR 12 \< '(' 20
- **Effect:** At an a_expr/b_expr primary (and in def_arg), OPERATOR '(' always starts OPERATOR(any_operator); a function named operator cannot be called unquoted there. That holds only where qual_Op or qual_all_Op can start. In c_expr-only and func_expr_windowless positions, operator(...) is an ordinary call: SELECT xmlexists(operator(1) PASSING x), SELECT \* FROM operator(1) and CREATE INDEX ON t (operator(x)) are all accepted.

### PREC-13-24 · gram.y 17433

- **Rule:** json_predicate_type_constraint: JSON %prec UNBOUNDED (outside chunk; used by a_expr IS JSON)
- **Precedence:** UNBOUNDED 10 \< VALUE/OBJECT/SCALAR 11
- **Effect:** After IS [NOT] JSON, VALUE/OBJECT/SCALAR are always consumed as type constraint (never a bare alias).

### PREC-13-25 · gram.y 17447

*Corrected by review item R-14-OC-1.*

- **Rule:** json_key_uniqueness_constraint_opt: WITH UNIQUE / WITHOUT UNIQUE / EMPTY %prec UNBOUNDED (outside chunk)
- **Precedence:** UNBOUNDED 10 \< KEYS/WITH/WITHOUT 11
- **Effect:** KEYS always consumed; WITH/WITHOUT after IS JSON and after IS NOT JSON (and in JSON_OBJECT/JSON()) always start the clause, breaking ... IS [NOT] JSON WITH CHECK OPTION / WITH [NO] DATA.

## Action checks

### CHK-13-01 · a_expr · gram.y 15435

- **Message:** `wrong number of parameters on left side of OVERLAPS expression`
- **SQLSTATE:** `42601`
- **Position:** @1 = first token of the left row ('(' or ROW)
- **Condition:** row OVERLAPS row where the left row has != 2 elements (ROW() = 0, ROW(a) = 1, (a,b,c) = 3). Checked first. Fires as soon as the right row's ')' is consumed (default reductions), before the next token is examined.

### CHK-13-02 · a_expr · gram.y 15440

- **Message:** `wrong number of parameters on right side of OVERLAPS expression`
- **SQLSTATE:** `42601`
- **Position:** @3 = first token of the right row ('(' or ROW)
- **Condition:** Left row has exactly 2 elements and the right row has != 2 (only ROW(...) can have 0/1; implicit rows need >= 2 syntactically).

### CHK-13-03 · a_expr · gram.y 15618

- **Message:** `UNIQUE predicate is not yet implemented`
- **SQLSTATE:** `0A000`
- **Position:** @1 = UNIQUE keyword
- **Condition:** Always, once UNIQUE [NULLS [NOT] DISTINCT] select_with_parens is complete (fires right after its ')', even if garbage follows).

### CHK-13-04 · c_expr · gram.y 15804

- **Message:** `improper use of "*" (via check_indirection -> parser_yyerror: 'improper use of "*" at or near "<tok>"' / 'improper use of "*" at end of input')`
- **SQLSTATE:** `42601`
- **Position:** lookahead token = first token after the indirection list
- **Condition:** PARAM opt_indirection where a '.\*' element is followed by another element ($1.\*.x).

### CHK-13-05 · c_expr · gram.y 15817

- **Message:** `improper use of "*" (check_indirection -> parser_yyerror)`
- **SQLSTATE:** `42601`
- **Position:** lookahead token = first token after the indirection list
- **Condition:** '(' a_expr ')' opt_indirection with a non-final '.\*' ((x).\*.y).

### CHK-13-06 · c_expr · gram.y 15861

- **Message:** `improper use of "*" (check_indirection -> parser_yyerror)`
- **SQLSTATE:** `42601`
- **Position:** lookahead token = first token after the indirection list
- **Condition:** select_with_parens indirection with a non-final '.\*' ((SELECT ..).\*.x).

### CHK-13-07 · func_expr · gram.y 16032

- **Message:** `cannot use multiple ORDER BY clauses with WITHIN GROUP`
- **SQLSTATE:** `42601`
- **Position:** @2 = WITHIN keyword
- **Condition:** WITHIN GROUP present and the argument list has its own ORDER BY. First of three checks; runs only after FILTER / IGNORE|RESPECT NULLS / OVER are fully parsed (syntax errors there win).

### CHK-13-08 · func_expr · gram.y 16037

- **Message:** `cannot use DISTINCT with WITHIN GROUP`
- **SQLSTATE:** `42601`
- **Position:** @2 = WITHIN keyword
- **Condition:** WITHIN GROUP present, no argument ORDER BY, func_name '(' DISTINCT ...).

### CHK-13-09 · func_expr · gram.y 16042

- **Message:** `cannot use VARIADIC with WITHIN GROUP`
- **SQLSTATE:** `42601`
- **Position:** @2 = WITHIN keyword
- **Condition:** WITHIN GROUP present, no argument ORDER BY, not DISTINCT, VARIADIC argument used (both VARIADIC forms).

## Notices and warnings

NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an ordered list (plan: "Diagnostics and error ordering").

No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all `GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 (chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against gram.y.)*

## Tests

Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for a reject states the expected error and cursor position.

- **T-13-001** · accept · `SELECT 1 IS NULL IS NULL`  
  Postfix IS NULL has no right operand, so there is no %nonassoc conflict and the forms chain.
- **T-13-002** · reject · `SELECT 1 = 2 = 3`  
  %nonassoc comparison: 42601 syntax error at or near "=" (2nd '=', position 14).
- **T-13-003** · reject · `SELECT 1 IS DISTINCT FROM 2 IS NULL`  
  IS DISTINCT FROM is %nonassoc at level IS: syntax error at or near "IS" (position 29).
- **T-13-004** · reject · `SELECT 1 = 2 = ANY (ARRAY[1])`  
  2nd '=' gets the error action from the pending '=' rule before ANY is seen: syntax error at or near "=" (position 14).
- **T-13-005** · accept · `SELECT 1 BETWEEN 0 AND 2 = true`  
  %prec BETWEEN (8) > '=' (7): parsed as (1 BETWEEN 0 AND 2) = true.
- **T-13-006** · reject · `SELECT 'b' BETWEEN 'a' COLLATE "C" AND 'c'`  
  Lower bound is b_expr, which has no COLLATE: syntax error at or near "COLLATE" (position 24).
- **T-13-007** · reject · `SELECT 'a' LIKE 'b' ESCAPE '#' ESCAPE w`  
  After a complete LIKE..ESCAPE the 2nd ESCAPE is a bare column label; error at the next token: syntax error at or near "w" (position 39).
- **T-13-008** · reject · `SELECT 'a' LIKE 'b' ESCAPE`  
  ESCAPE after the pattern is always shifted (9 > 8), never an alias: syntax error at end of input (position 27).
- **T-13-009** · accept · `SELECT 2 between`  
  BETWEEN not followed by a b_expr start in the outermost target loop is a BareColLabel (alias between).
- **T-13-010** · reject · `SELECT 1 = 2 between`  
  BETWEEN (8) is shifted inside the pending '=' (7) operand where no label reading exists: syntax error at end of input (position 21).
- **T-13-011** · reject · `SELECT 1 + 2 at`  
  AT (16) binds into the '+' right operand, so it must be AT TIME ZONE/AT LOCAL: syntax error at end of input (position 16). Contrast SELECT 1::int at (alias).
- **T-13-012** · reject · `SELECT 1 NOT NULL`  
  Plain NOT (not NOT_LA) after a target expression is the alias 'not': syntax error at or near "NULL" (position 14).
- **T-13-013** · reject · `SELECT now() filter`  
  FILTER after a func_application is always shifted as filter_clause: syntax error at end of input (position 20); SELECT 1 filter errors at "filter" (position 10).
- **T-13-014** · reject · `SELECT (1,2,3) OVERLAPS (4,5)`  
  42601 wrong number of parameters on left side of OVERLAPS expression, position 8 (first '(').
- **T-13-015** · reject · `SELECT (1,2) OVERLAPS ROW(3)`  
  42601 wrong number of parameters on right side of OVERLAPS expression, position 23 (ROW).
- **T-13-016** · reject · `SELECT ((1,2)) OVERLAPS ((3,4))`  
  Extra parentheses make a ParenthesizedExpression, not a row: syntax error at or near "OVERLAPS" (position 16).
- **T-13-017** · accept · `SELECT true = (DATE '2020-01-01', DATE '2020-02-01') OVERLAPS (DATE '2020-01-15', DATE '2020-03-01')`  
  row OVERLAPS row may start any a_expr operand, here the right operand of '='.
- **T-13-018** · reject · `SELECT (1,2).f1`  
  implicit_row takes no indirection: syntax error at or near "." (position 13).
- **T-13-019** · reject · `SELECT (1).*.a`  
  check_indirection: 42601 improper use of "\*" at end of input (position 15).
- **T-13-020** · reject · `SELECT UNIQUE (SELECT 1) +`  
  0A000 UNIQUE predicate is not yet implemented, position 8; fires before the syntax error at end of input.
- **T-13-021** · reject · `SELECT count(DISTINCT 1) WITHIN GROUP (ORDER BY 1)`  
  42601 cannot use DISTINCT with WITHIN GROUP, position 26 (WITHIN).
- **T-13-022** · reject · `SELECT percentile_cont(0.5 ORDER BY 1) WITHIN GROUP (ORDER BY 1)`  
  42601 cannot use multiple ORDER BY clauses with WITHIN GROUP, position 40 (WITHIN).
- **T-13-023** · reject · `SELECT json_arrayagg(1) IGNORE NULLS`  
  json_aggregate_func takes only FILTER/OVER: syntax error at or near "IGNORE" (position 25).
- **T-13-024** · reject · `SELECT operator(1)`  
  At an a_expr primary, OPERATOR '(' always starts OPERATOR(any_operator) (prec 12 \< '(' 20): syntax error at or near "1" (position 17). *(corrected by R-14-OC-3)*
- **T-13-025** · reject · `SELECT json_object(1::text VALUE 1)`  
  The VALUE form requires a bare c_expr key: syntax error at or near "VALUE" (position 28).
- **T-13-026** · reject · `CREATE VIEW v AS SELECT * FROM t WHERE x IS JSON WITH CHECK OPTION`  
  After IS JSON, WITH is always shifted as uniqueness clause: syntax error at or near "CHECK" (position 55).
- **T-13-027** · reject · `SELECT substring(NOT true SIMILAR 'a' ESCAPE '#')`  
  SIMILAR inside NOT's operand must be SIMILAR TO (substr_list SIMILAR only at the outermost level): syntax error at or near "'a'" (position 35).
- **T-13-028** · reject · `SELECT xmlexists('//a' || 'b' PASSING '<a/>')`  
  First XMLEXISTS argument is c_expr only: syntax error at or near "||" (position 24).
- **T-13-029** · reject · `SELECT interval '1' second (x)`  
  interval_second always shifts '(' and then needs ICONST: syntax error at or near "x" (position 29).
- **T-13-030** · reject · `SELECT EXISTS ((SELECT 1) + 1)`  
  EXISTS takes only select_with_parens at every nesting level: syntax error at or near "+" (position 27).
- **T-13-031** · reject · `SELECT 1 BETWEEN 0 = ANY (ARRAY[1]) AND 2` · *review R-13-XT-1*  
  The b_expr lower bound consumes '=' as a comparison, and ANY cannot start a b_expr: 42601 syntax error at or near "ANY", position 22 (not '=' at 20).
- **T-13-032** · reject · `CREATE TABLE t (c int DEFAULT 1 = ANY ('{1}'))` · *review R-13-XT-2*  
  Column DEFAULT takes a b_expr: syntax error at or near "ANY", position 35.
- **T-13-033** · reject · `SELECT numeric(10,2)` · *review R-13-XT-3*  
  NUMERIC '(' is a ConstTypename typmod list (NUMERIC cannot be a function name) and must be followed by Sconst: syntax error at end of input, position 21.
- **T-13-034** · reject · `SELECT int(1)` · *review R-13-XT-4*  
  INT takes no typmods and col_name keywords are not func_names: syntax error at or near "(", position 11.
- **T-13-035** · reject · `SELECT float(0)` · *review R-13-XT-5*  
  opt_float is reduced right after ')' without reading the next token, so the semantic check wins over the missing Sconst: 22023 precision for type float must be at least 1 bit, position 14.
- **T-13-036** · accept · `SELECT 1 = 2 and` · *review R-13-XT-6*  
  '=' reduces on AND (4 \< 7). In the outermost target loop, AND followed by end of input becomes the bare label 'and'.
- **T-13-037** · reject · `SELECT 1 or 2 and` · *review R-13-XT-7*  
  AND (4) binds inside OR's right operand, where no label reading exists: syntax error at end of input, position 18.
- **T-13-038** · reject · `SELECT (1,2,3) OVERLAPS (4,5) 'abc` · *review R-13-XT-8*  
  The row OVERLAPS row action runs through default reductions before the next token is lexed. So the result is 42601 wrong number of parameters on left side of OVERLAPS expression at position 8, not the lexer's unterminated quoted string error. An RD parser must not lex ahead of this point.
- **T-13-039** · reject · `SELECT f(a ORDER BY b) WITHIN GROUP (ORDER BY 1) FILTER (WHERE true) OVER w x` · *review R-13-XT-9*  
  func_expr is reduced right after OVER w, before x is read: 42601 cannot use multiple ORDER BY clauses with WITHIN GROUP, position 24.
- **T-13-040** · reject · `SELECT substring(a LIKE b SIMILAR 'x' ESCAPE 'y') FROM t` · *review R-13-XT-10*  
  The %nonassoc LIKE-vs-SIMILAR error action applies before substr_list could take SIMILAR: syntax error at or near "SIMILAR", position 27.

## Notes

- **N-13-01:** How this was checked: every accept/reject and error token in decisionPoints, precedenceUses and tests was cross-checked by simulating Bison's REL_19 LALR tables. Tables came from bison 3.8.2 --report=states run on the git-show gram.y, nothing written to disk. The token streams were hand-filtered, and the chunk's semantic checks were emulated. 'accept' means raw_parser succeeds; later analysis errors (missing table t, unknown type) are out of scope. With readline and pkg-config now installed, a PG19 build in WSL could confirm these live. The adversarial review made no PG19 build either: it emulated the yacc.c driver loop (yypact/yydefact/yytable/yycheck, default reductions, explicit nonassoc error entries, lookahead read only in non-default states) on bison 3.8.2 tables generated from origin/REL_19_STABLE gram.y, including the parser.c token filter, REL_19 kwlist.h and the semantic checks of this chunk plus the cross-chunk helpers. All 30 spec tests and every decision-point example reproduced exactly, including the window-frame BETWEEN note (N-13-15). *(corrected by R-13-OC-9)*
- **N-13-02:** First-error rule: Bison reports a syntax error at the first token that cannot extend a viable prefix. Default reductions run actions before that point, so the semantic checks fire at fixed moments. OVERLAPS and UNIQUE fire right after the construct's last ')' without reading the next token. check_indirection, makeColumnRef and check_func_name fire when the token after the name or indirection is read. The WITHIN GROUP checks fire only after FILTER, null treatment and OVER are complete. The RD parser must check at the same moments.
- **N-13-03:** parser_yyerror format: '\<msg> at or near "\<token text as written>"' or '\<msg> at end of input', SQLSTATE 42601. The cursor is the 1-based character offset of the current lookahead token; at end of input it is length+1. A UESCAPE-merged token counts as its first token.
- **N-13-04:** Bare labels: target_el (17557) is the only place where an a_expr is followed by an identifier-like label. The outermost-loop label rule therefore applies only in target lists. The SUBSTRING SIMILAR rule is the only other outermost-loop special case.
- **N-13-05:** Chaining that Bison accepts: x IS NULL IS NULL, x ISNULL ISNULL, x IN (1) IN (true), x = ANY(a) = y, x::a::b, x COLLATE a COLLATE b, (overlaps) IS NULL. Chaining that Bison rejects with %nonassoc: a = b = c, a LIKE b LIKE c, a BETWEEN .. AND .. BETWEEN, a IS DISTINCT FROM b IS NULL, and any same-level token after LIKE..ESCAPE.
- **N-13-06:** b_expr omits these, which become syntax errors at the token or end the b_expr: NOT, AND, OR, LIKE, IN, BETWEEN, ISNULL/NOTNULL, IS NULL/TRUE/... (IS itself is a b_expr operator, so these fail at the token after IS or IS NOT), COLLATE, AT, OVERLAPS, DEFAULT and UNIQUE. b_expr has no quantified forms either, but their operators are ordinary b_expr operators: '=' (like every other MathOp, Op and OPERATOR(...)) is consumed, and the syntax error is at ANY, SOME or ALL. Only quantified forms that start with LIKE, ILIKE or NOT_LA end the b_expr. b_expr is used for the BETWEEN lower bound, POSITION, column DEFAULT (4085) and the XMLTABLE/XMLNAMESPACES options (14528-14563). Inside parentheses the full a_expr is allowed again. *(corrected by R-13-REF-1, R-14-REF-2)*
- **N-13-07:** Lookahead filter interactions: NOT before LIKE/ILIKE/IN/BETWEEN/SIMILAR becomes NOT_LA everywhere. So x IS NOT LIKE .. fails at NOT, SELECT NOT between FROM t is NOT(column between), and SELECT NOT IN (1) fails at IN. NULLS before FIRST/LAST becomes NULLS_LA, so RESPECT NULLS FIRST fails at NULLS. WITH/WITHOUT before TIME become WITH_LA/WITHOUT_LA, which never start a uniqueness or wrapper clause.
- **N-13-08:** func_expr vs func_expr_windowless is chosen by the caller. FROM-clause functions, ROWS FROM, CREATE INDEX, statistics and partition elements, and CALL (func_application) never parse decorations. So FROM generate_series(1,2) over is valid with alias 'over', while SELECT generate_series(1,2) over is a syntax error at end of input.
- **N-13-09:** Keyword-category quirks at a primary: type_func_name keywords (LEFT, IS, LIKE, OVERLAPS, COLLATION, CURRENT_SCHEMA, ...) are valid only as func_name '(' or as a typed literal 'name SCONST'. For example SELECT left 'x' is accepted and SELECT left fails at end of input. col_name keywords without a following '(' are column references (SELECT row, SELECT exists, SELECT merge_action), and SELECT values(1) fails at '('. CURRENT_SCHEMA alone is a SQLValueFunction, while current_schema() and current_schema 'x' are func_name forms.
- **N-13-10:** CAST and TREAT accept a full Typename including SETOF and array bounds at raw level (CAST(1 AS SETOF int) parses). XMLSERIALIZE accepts only SimpleTypename. TREAT becomes a call to the last name component of the type (AST concern).
- **N-13-11:** AST mapping (needed for exprLocation in later chunks, e.g. insertSelectOptions):
  - Binary A_Expr, NullTest, BooleanTest, IN, BETWEEN, IS DISTINCT, IS DOCUMENT/NORMALIZED and SubLink (quantified/IN) are located at the operator (@2). exprLocation then takes the leftmost of that and the left operand.
  - CollateClause stores the COLLATE position (@2), but nodeFuncs.c computes exprLocation(CollateClause) = exprLocation(arg) only; the COLLATE position is never used. If the argument has no location (an A_Indirection such as $1[1] or (x).y, or a raw JSON function node), the result is -1. Example: `(SELECT 1 ORDER BY 1) ORDER BY $1[1] COLLATE "C"` raises 'multiple ORDER BY clauses not allowed' with no cursor position. *(corrected by R-13-OC-1)*
  - TypeCast is located at '::' or at CAST.
  - AT TIME ZONE is FuncCall timezone(zone, ts) located at AT. Its exprLocation is not 'leftmost with the left operand': the FuncCall args are (zone, ts), so exprLocation = leftmost(AT, zone), which is AT. It falls back to ts only when the zone has no location. AT LOCAL has location -1. *(corrected by R-13-OC-5)*
  - IS [NOT] JSON is located at the left operand start (@1).
  - exprLocation has no case for the raw nodes JsonParseExpr (JSON()), JsonScalarExpr, JsonSerializeExpr and JsonFuncExpr (JSON_QUERY, JSON_EXISTS, JSON_VALUE), so they are locationless (-1). exprLocation of a List then skips to the next member that has a location. Example: `(SELECT 1 ORDER BY 1) ORDER BY json_scalar(1), x` puts the cursor at x. *(corrected by R-13-OC-2)*
  - Unary minus on an ICONST/FCONST folds into the A_Const with the '-' location; unary '+' does not fold. doNegate overwrites the location of every A_Const operand (strings, booleans, NULL, bit strings) with the '-' position, not only the ICONST/FCONST it folds. For non-numeric constants it still builds the unary '-' A_Expr on top. *(corrected by R-13-OC-4)*
  - AND/OR flatten only left-nested chains into one BoolExpr.
  - Parentheses produce no node, and A_Indirection has no location (-1).
  - OVERLAY()/SUBSTRING() fallbacks produce unqualified FuncCall names. POSITION swaps its arguments. For TRIM, trim_list 'a_expr FROM expr_list' builds lappend($3, $1), so the FROM list (the source) comes first and the characters argument written before FROM is appended last. SUBSTRING(a FOR b) becomes (a, 1, b::int4). *(corrected by R-13-OC-3)*
- **N-13-12:** The CST must keep tokens that have no node in the raw tree: ParenthesizedExpression, nested select_with_parens, ROW keyword vs implicit row, and noise words such as ARRAY in WITH ARRAY WRAPPER and KEYS. The raw tree differs for x IN ((SELECT 1)), which is ANY_SUBLINK, vs x IN ((SELECT 1), 2), which is an A_Expr IN list.
- **N-13-13:** Cross-chunk errors reached through c_expr: makeColumnRef in columnref (17226) gives improper use of "\*" at the next token. check_func_name in func_name (17641) gives syntax error at the '(' or SCONST. AexprConst (17696-17712) gives 'type modifier cannot have parameter name' at the argument and 'type modifier cannot have ORDER BY' at ORDER. json_format_clause (17365) gives 22023 unrecognized JSON encoding at the name. Float precision errors (22023) come from opt_float, and not only through '::float(n)': they are also reached from a primary typed literal and from CAST/TREAT/RETURNING type names, and they fire right after ')'. For example, SELECT float(0) gives 22023 at 14 even though no Sconst follows (DP-13-31, T-13-035). *(corrected by R-13-OC-6)*
- **N-13-14:** Lexer effects on this chunk: an integer that overflows int32 is FCONST, so CURRENT_TIME(99999999999), SECOND(99999999999) and similar fail at that number. Iconst positions take no sign, so current_time(-1) fails at '-'. DOT_DOT is never valid in the grammar.
- **N-13-15:** Window frame interplay (outside chunk, state after ROWS/RANGE/GROUPS BETWEEN): the conflicts of col_name_keyword: BETWEEN are resolved by token precedence. '+', '-', Op, AT, OPERATOR, PRECEDING and FOLLOWING shift, IS/ISNULL/NOTNULL reduce, and BETWEEN, LIKE, ILIKE, SIMILAR and NOT_LA are errors. A frame-bound a_expr parser must reproduce this when the first token is BETWEEN.

## Cross-references

*Corrected by review item R-13-OC-7.*

Nonterminals of other chunks that this chunk uses or is used by (gram.y line).

- Typename (14729)
- SimpleTypename (14774)
- ConstTypename (14805)
- opt_float (14902)
- param_name (8715)
- any_operator (9251)
- BareColLabel (17963)
- target_el (17549)
- any_name (7206)
- Iconst (17750)
- ColLabel (17953)
- qual_Op (16956)
- subquery_Op (16969)
- sub_type (16933)
- row (16921)
- explicit_row (16926)
- implicit_row (16930)
- expr_list (16992)
- opt_asymmetric (17280)
- opt_unique_null_treatment (4150)
- unicode_normal_form (17087)
- json_predicate_type_constraint (17432)
- json_key_uniqueness_constraint_opt (17445)
- select_with_parens (13092)
- select_no_parens (13108)
- columnref (17226)
- AexprConst (17652)
- opt_indirection (17275)
- indirection (17270)
- case_expr (17186)
- array_expr (17047)
- func_name (17639)
- func_arg_list (17003)
- func_arg_expr (17013)
- func_arg_list_opt (17039)
- opt_sort_clause (13491)
- within_group_clause (16654)
- filter_clause (16659)
- null_treatment (16668)
- over_clause (16695)
- json_aggregate_func (17491)
- extract_list (17066)
- overlay_list (17095)
- position_list (17109)
- substr_list (17130)
- trim_list (17174)
- xml_attributes (16565)
- xmlexists_argument (16605)
- labeled_expr_list (16568)
- document_or_content (16590)
- xml_whitespace_option (16599)
- xml_root_version (16549)
- opt_xml_root_standalone (16555)
- xml_indent_option (16594)
- json_name_and_value_list (17453)
- json_name_and_value (17460)
- json_object_constructor_null_clause_opt (17474)
- json_returning_clause_opt (17409)
- json_value_expr_list (17486)
- json_array_constructor_null_clause_opt (17480)
- json_format_clause_opt (17390)
- json_format_clause (17365)
- json_value_expr (17356)
- json_passing_clause_opt (17285)
- json_wrapper_behavior (17307)
- json_quotes_clause_opt (17401)
- json_behavior_clause_opt (17338)
- json_on_error_clause_opt (17349)

## Review items

Every item of the adversarial review ([verify 13](../planning/workflows/gram19-rd-spec/agents/28-verify-13-interval-second.md)), verbatim, with the place it is applied. Items marked "added" were added verbatim by the baseline render.

**Verdict:** The spec is highly reliable. All 30 tests and every decision-point example reproduce exactly against emulated REL_19 Bison tables. I found one genuine defect: b_expr 'quantified forms' are errors at ANY/SOME/ALL, not where the b_expr ends. There is one gap (type-name keyword primaries such as INT, NUMERIC, FLOAT, CHAR, TIME and INTERVAL) and a few exprLocation/AST-mapping inaccuracies (CollateClause, raw JSON nodes, TRIM argument order).

### Refuted decision procedures

#### R-13-REF-1 · b_expr

- **Why:** There is no b_expr subquery_Op rule, but '=' (like every other MathOp, Op and OPERATOR(...)) is an ordinary b_expr binary operator. Bison therefore shifts it unconditionally and only fails afterwards, because ANY, SOME and ALL cannot start a b_expr. The result is syntax error at or near "ANY" (positions 22, 35 and 23). The DP says that quantified forms end the b_expr, which makes ParseB stop before the operator, for example by reusing the a_expr loop's two-token ANY/SOME/ALL test. The caller then reports the error at '=' (positions 20, 33 and 21). This was verified against emulated REL_19 tables.
- **Counterexample:** SELECT 1 BETWEEN 0 = ANY (ARRAY[1]) AND 2  (also: CREATE TABLE t (c int DEFAULT 1 = ANY ('{1}')) and SELECT position('a' = ANY ('{a}') IN 'b'))
- **Fixed procedure:** ParseB never looks ahead for ANY, SOME or ALL. It always consumes '+' '-' '\*' '/' '%' '^', the comparison operators, Op and OPERATOR(any_operator) as left-associative or nonassoc binary operators. The right operand ParseB(rbp) then raises the syntax error at ANY, SOME or ALL. Only quantified forms that start with LIKE, ILIKE or NOT_LA end the b_expr, because those tokens are not b_expr continuations, and the caller then errors at LIKE, ILIKE or NOT. The same correction applies to the notes bullet that lists 'quantified forms' among the things b_expr omits.
- **Applied:** DP-13-13, N-13-06 (also DP-14-20 in chunk 14). The b_expr loop now consumes MathOp, Op and OPERATOR operators unconditionally and reports the error at ANY/SOME/ALL, only LIKE/ILIKE/NOT_LA quantified forms end the b_expr, and the counterexample is added as a DP-13-13 example.

### Missing decision procedures

- **R-13-MDP-1:** added verbatim as DP-13-31.

### Missing action checks

None.


### Extra tests

R-13-XT-1 … R-13-XT-10 are added verbatim as T-13-031 … T-13-040.

### Other corrections

#### R-13-OC-1

> AST note, CollateClause: nodeFuncs.c computes exprLocation(CollateClause) = exprLocation(arg) only. The COLLATE position (@2) is never used, so the note's rule (operator location, then leftmost with the left operand) is wrong here. If the argument has no location (an A_Indirection such as $1[1] or (x).y, or a raw JSON function node), the result is -1. Example: '(SELECT 1 ORDER BY 1) ORDER BY $1[1] COLLATE "C"' raises 'multiple ORDER BY clauses not allowed' with no cursor position, while the spec's rule would point at COLLATE.

- **Applied:** N-13-11. CollateClause is removed from the operator-located list and gets its own bullet: exprLocation(arg) only, -1 when the argument has no location.

#### R-13-OC-2

> AST note, JSON nodes: exprLocation has no case for the raw nodes JsonParseExpr (JSON()), JsonScalarExpr, JsonSerializeExpr and JsonFuncExpr (JSON_QUERY, JSON_EXISTS, JSON_VALUE), so they are locationless (-1). exprLocation of a List then skips to the next member that has a location. Example: '(SELECT 1 ORDER BY 1) ORDER BY json_scalar(1), x' puts the cursor at x.

- **Applied:** N-13-11. A new bullet states that the raw JSON function nodes are locationless and that exprLocation of a List skips to the next member with a location.

#### R-13-OC-3

> AST note, TRIM is reversed: trim_list 'a_expr FROM expr_list' builds lappend($3, $1). The FROM list (the source) comes first and the characters argument written before FROM is appended last. The spec says 'TRIM appends the source to the end', which is backwards.

- **Applied:** N-13-11. The TRIM sentence now says that the FROM list (the source) comes first and the characters argument is appended last.

#### R-13-OC-4

> AST note, doNegate: it overwrites the location of every A_Const operand (strings, booleans, NULL, bit strings) with the '-' position, not only the ICONST/FCONST it folds. For non-numeric constants it still builds the unary '-' A_Expr on top.

- **Applied:** N-13-11. The unary-minus bullet now says that doNegate moves the location of every A_Const operand to '-' and still builds the unary A_Expr for non-numeric constants.

#### R-13-OC-5

> AST note, AT TIME ZONE: exprLocation is not 'leftmost with the left operand'. The FuncCall args are (zone, ts), so exprLocation = leftmost(AT, zone), which is AT. It falls back to ts only when the zone has no location.

- **Applied:** N-13-11. The AT TIME ZONE bullet now gives exprLocation = leftmost(AT, zone), which is AT, with ts used only when the zone has no location.

#### R-13-OC-6

> Cross-chunk note: opt_float's 22023 errors are not only reached through '::float(n)'. They are also reached from a primary typed literal and from CAST/TREAT/RETURNING type names, and they fire right after ')'. For example, SELECT float(0) gives 22023 at 14 even though no Sconst follows.

- **Applied:** N-13-13. The note now says that opt_float's 22023 errors are also reached from typed literals and CAST/TREAT/RETURNING type names and fire right after ')'.

#### R-13-OC-7

> crossRefs omit nonterminals the procedures depend on: ConstTypename (14805), opt_float (14902), param_name (8715), any_operator (9251), json_name_and_value (17460), json_format_clause (17365), BareColLabel (17963) and target_el (17549).

- **Applied:** Cross-references. ConstTypename, opt_float, param_name, any_operator, json_name_and_value, json_format_clause, BareColLabel and target_el are added with their gram.y lines.

#### R-13-OC-8

> Node design: FunctionArgumentListSyntax {SeparatedSyntaxList\<FunctionArgumentSyntax>, VariadicArgumentSyntax?} leaves the ',' before VARIADIC in f(a, VARIADIC b) with no owner unless the separated list may end in a separator. A cleaner model is an optional VARIADIC keyword on the last FunctionArgumentSyntax.

- **Applied:** `func_application` node mapping (also the `func_arg_expr` node mapping in chunk 14). VARIADIC is now an optional keyword on the last FunctionArgumentSyntax instead of a separate VariadicArgumentSyntax slot.

#### R-13-OC-9

> Verification method: no PG19 build was made, because this review was read-only. Instead I emulated the yacc.c driver loop (yypact/yydefact/yytable/yycheck, default reductions, explicit nonassoc error entries, lookahead read only in non-default states) on bison 3.8.2 tables generated from origin/REL_19_STABLE gram.y. The emulation included the parser.c token filter, REL_19 kwlist.h and the semantic checks of this chunk plus the cross-chunk helpers. All 30 spec tests and every decision-point example reproduce exactly, including the window-frame BETWEEN note: '+', '-', Op, OPERATOR and AT shift, IS and ISNULL reduce, BETWEEN/LIKE/ILIKE/SIMILAR/NOT_LA are errors.

- **Applied:** N-13-01. The review's verification method (an emulated yacc.c driver on bison 3.8.2 REL_19 tables, with the token filter and the chunk's checks) is recorded next to the spec's own.

### Missing nonterminals

None.

### Wrong tests

None.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
