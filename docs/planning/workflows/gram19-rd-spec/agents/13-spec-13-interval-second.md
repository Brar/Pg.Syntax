# gram19-rd-spec / spec 13: interval_second…

> Verbatim rendering of agent `a7374e9714916d752` (phase: Spec) from workflow run `wf_3ad0fb3a-362`.
> Raw result: [`13-spec-13-interval-second.json`](13-spec-13-interval-second.json). Review fixes from later agents are NOT applied here.

### nonterminals (9)

#### nonterminals [1]

**name**: interval_second

**line**: 15167

**role**: option

**summary**:

SECOND field of an interval qualifier with optional fractional-seconds precision '(' Iconst ')'; reached only via opt_interval (15108).

**proposedSyntax**: inline in IntervalQualifierSyntax: SecondKeyword token + optional IntervalPrecisionSyntax ('(' ICONST ')')

**first**: SECOND_P

#### nonterminals [2]

**name**: JsonType

**line**: 15179

**role**: type

**summary**: Keyword JSON as the built-in type name json inside SimpleTypename and ConstTypename; no type modifiers.

**proposedSyntax**: JsonTypeNameSyntax : TypeNameSyntax (single JSON token)

**first**: JSON

#### nonterminals [3]

**name**: a_expr

**line**: 15215

**role**: expression

**summary**:

Unrestricted expression: c_expr plus prefix/infix/postfix operators, IS/IN/BETWEEN/LIKE/quantified predicates, row OVERLAPS row, UNIQUE, DEFAULT, under Bison precedence.

**proposedSyntax**:

ExpressionSyntax family: BinaryExpressionSyntax, PrefixUnaryExpressionSyntax, TypeCastExpressionSyntax('::'), CollateExpressionSyntax, AtTimeZoneExpressionSyntax, AtLocalExpressionSyntax, LikeExpressionSyntax(+EscapeClauseSyntax), BetweenExpressionSyntax, InExpressionSyntax, QuantifiedComparisonExpressionSyntax, IsExpressionSyntax/IsJsonExpressionSyntax/IsNormalizedExpressionSyntax, IsDistinctFromExpressionSyntax, PostfixNullTestExpressionSyntax(ISNULL/NOTNULL), OverlapsExpressionSyntax, UniquePredicateExpressionSyntax, DefaultExpressionSyntax

**first**: FIRST(c_expr) + '+' '-' Op OPERATOR NOT NOT_LA UNIQUE DEFAULT

#### nonterminals [4]

**name**: b_expr

**line**: 15726

**role**: expression

**summary**:

Restricted expression without boolean keywords: c_expr with ::, unary +/-, arithmetic, comparisons, qual_Op, IS [NOT] DISTINCT FROM, IS [NOT] DOCUMENT.

**proposedSyntax**: no own node: same ExpressionSyntax classes, produced by ParseExpression(mode: Restricted)

**first**: FIRST(c_expr) + '+' '-' Op OPERATOR

#### nonterminals [5]

**name**: c_expr

**line**: 15791

**role**: expression

**summary**:

Primary expression shared by a_expr/b_expr: column refs, constants, $n, parentheses, CASE, function forms, subqueries, EXISTS, ARRAY, rows, GROUPING.

**proposedSyntax**:

ColumnReferenceSyntax, LiteralExpressionSyntax, TypedLiteralExpressionSyntax, ParameterReferenceSyntax, ParenthesizedExpressionSyntax, IndirectionExpressionSyntax(Expression + SyntaxList<IndirectionElementSyntax>), CaseExpressionSyntax, ScalarSubqueryExpressionSyntax, ExistsExpressionSyntax, ArraySubqueryExpressionSyntax, ArrayExpressionSyntax, RowExpressionSyntax(ROW? '(' SeparatedSyntaxList<ExpressionSyntax> ')'), GroupingExpressionSyntax, + func_expr nodes

**first**:

IDENT; all unreserved and col_name keywords; type_func_name keywords (only as func_name '(' / typed literal, COLLATION FOR, CURRENT_SCHEMA); ICONST FCONST SCONST BCONST XCONST PARAM TRUE FALSE NULL '(' CASE CAST ARRAY CURRENT_CATALOG CURRENT_DATE CURRENT_ROLE CURRENT_TIME CURRENT_TIMESTAMP CURRENT_USER LOCALTIME LOCALTIMESTAMP SESSION_USER SYSTEM_USER USER

#### nonterminals [6]

**name**: func_application

**line**: 15928

**role**: expression

**summary**:

Generic call func_name '(' [ALL|DISTINCT|VARIADIC] args [ORDER BY] ')' or name(*), without aggregate/window decorations; also the CALL target.

**proposedSyntax**:

FunctionCallExpressionSyntax (Name: QualifiedNameSyntax, ArgumentList: FunctionArgumentListSyntax {'(' , ALL|DISTINCT?, SeparatedSyntaxList<FunctionArgumentSyntax>, VariadicArgumentSyntax?, OrderByClauseSyntax?, '*'?, ')'}) with all decoration slots absent

**first**: IDENT, unreserved kw, type_func_name kw; or ColId (incl. col_name kw) followed by '.'/'[' indirection

#### nonterminals [7]

**name**: func_expr

**line**: 16017

**role**: expression

**summary**:

Call with optional WITHIN GROUP, FILTER, IGNORE/RESPECT NULLS, OVER in fixed order; JSON aggregates with FILTER/OVER; or special SQL function syntax.

**proposedSyntax**:

FunctionCallExpressionSyntax with WithinGroupClauseSyntax?, FilterClauseSyntax?, NullTreatmentClauseSyntax?, OverClauseSyntax?; JsonObjectAggExpressionSyntax/JsonArrayAggExpressionSyntax with FilterClauseSyntax?, OverClauseSyntax?; or a func_expr_common_subexpr node

**first**: FIRST(func_application) + JSON_OBJECTAGG JSON_ARRAYAGG + FIRST(func_expr_common_subexpr)

#### nonterminals [8]

**name**: func_expr_windowless

**line**: 16074

**role**: expression

**summary**:

Function-like expression without decorations; used by FROM-clause functions, ROWS FROM items, index/statistics/partition expression elements.

**proposedSyntax**:

no own node: same FunctionCallExpressionSyntax / JSON aggregate / special-form nodes with decoration slots absent (parser flag allowDecorations=false)

**first**: same as func_expr

#### nonterminals [9]

**name**: func_expr_common_subexpr

**line**: 16083

**role**: expression

**summary**:

SQL special function syntaxes: SQL value functions, CAST/TREAT, EXTRACT, OVERLAY, POSITION, SUBSTRING, TRIM, NULLIF, COALESCE, GREATEST/LEAST, XML*, JSON*, MERGE_ACTION, COLLATION FOR.

**proposedSyntax**:

SqlValueFunctionExpressionSyntax(+optional precision), CollationForExpressionSyntax, CastFunctionExpressionSyntax(CAST|TREAT), ExtractExpressionSyntax, NormalizeExpressionSyntax, OverlayExpressionSyntax, PositionExpressionSyntax, SubstringExpressionSyntax, TrimExpressionSyntax, NullIfExpressionSyntax, KeywordListFunctionExpressionSyntax(COALESCE/GREATEST/LEAST/XMLCONCAT), XmlElementExpressionSyntax, XmlExistsExpressionSyntax, XmlForestExpressionSyntax, XmlParseExpressionSyntax, XmlPiExpressionSyntax, XmlRootExpressionSyntax, XmlSerializeExpressionSyntax, JsonObjectExpressionSyntax, JsonArrayExpressionSyntax, JsonArrayQueryExpressionSyntax, JsonParseExpressionSyntax, JsonScalarExpressionSyntax, JsonSerializeExpressionSyntax, MergeActionExpressionSyntax, JsonQueryFunctionExpressionSyntax(JSON_QUERY/JSON_EXISTS/JSON_VALUE); OVERLAY/SUBSTRING plain-call fallbacks -> FunctionCallExpressionSyntax

**first**:

COLLATION CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP LOCALTIME LOCALTIMESTAMP CURRENT_ROLE CURRENT_USER SESSION_USER SYSTEM_USER USER CURRENT_CATALOG CURRENT_SCHEMA CAST EXTRACT NORMALIZE OVERLAY POSITION SUBSTRING TREAT TRIM NULLIF COALESCE GREATEST LEAST XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON_OBJECT JSON_ARRAY JSON JSON_SCALAR JSON_SERIALIZE MERGE_ACTION JSON_QUERY JSON_EXISTS JSON_VALUE (col_name ones only when next is '(')


### decisionPoints (30)

#### decisionPoints [1]

**nonterminal**: a_expr

**line**: 15215

**problem**:

Infix/postfix continuation after an operand: which pending rule receives the operand (Bison %left/%right/%nonassoc incl. %prec).

**procedure**:

Pratt loop ParseA(minBp): lhs=ParseAUnaryOrPrimary(); repeat: classify cur (lbp/assoc/right bp): '::' 21 postfix Typename | COLLATE 17 postfix any_name | AT 16: AT TIME ZONE rbp17, AT LOCAL postfix | '^' 15 L rbp16 | '*' '/' '%' 14 L rbp15 | '+' '-' 13 L rbp14 | Op, OPERATOR(any_operator) 12 L rbp13 | [NOT_LA] LIKE, [NOT_LA] ILIKE, [NOT_LA] SIMILAR TO 8 nonassoc rbp9 (+ESCAPE rbp9) | [NOT_LA] BETWEEN 8 nonassoc | [NOT_LA] IN_P 8 postfix | < > = <= >= <> 7 nonassoc rbp8 | IS [NOT] DISTINCT FROM 6 nonassoc rbp7 | other IS forms, ISNULL, NOTNULL 6 postfix | AND 4 L rbp5 | OR 3 L rbp4 | quantified op ANY/SOME/ALL: lbp of op's first token, postfix. Stop if cur is no continuation or lbp<minBp. Immediately after building a NONASSOC binary node of level L: if cur is a continuation token of level L (7: comparison tokens; 8: BETWEEN IN_P LIKE ILIKE SIMILAR NOT_LA; 6: IS ISNULL NOTNULL) -> syntax error at cur (takes priority over any bare-label reading). Postfix results are never checked, so they chain.

**lookahead**: 1 token (+1 for quantified, IS NOT, AT and label tests)

##### examples (3)

- SELECT 1 = 2 = 3 -> error at 2nd '='
- SELECT 1 IS NULL IS NULL -> accepted
- SELECT 1 IN (1) IN (true) -> accepted

#### decisionPoints [2]

**nonterminal**: a_expr

**line**: 15250

**problem**: Prefix operators: extent of the operand.

**procedure**:

In ParseAUnaryOrPrimary: '+'|'-' -> operand ParseA(19) (only '::' binds inside); prefix qual_Op (Op or OPERATOR(any_operator)) -> ParseA(13); NOT|NOT_LA -> ParseA(6) (absorbs everything except AND/OR). Operand bp is independent of the caller's minBp; the result re-enters the caller's loop. Prefix NOT_LA only arises from NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR: NOT between -> NOT of column 'between'; NOT like(x) -> NOT of function call; NOT IN ... -> error at IN.

**lookahead**: 1

##### examples (3)

- SELECT -2 ^ 2 -> (-2)^2; -x COLLATE c -> (-x) COLLATE c; -1::text -> -(1::text)
- SELECT 1 < NOT 2 = 3 -> accepted as 1 < (NOT (2 = 3))
- SELECT @ -5 + 1 -> @((-5)+1)

#### decisionPoints [3]

**nonterminal**: a_expr

**line**: 15588

**problem**: Binary operator vs quantified comparison (a_expr subquery_Op sub_type ...).

**procedure**:

If cur is a MathOp token ('+' '-' '*' '/' '%' '^' '<' '>' '=' LESS_EQUALS GREATER_EQUALS NOT_EQUALS), Op, LIKE, ILIKE, NOT_LA LIKE or NOT_LA ILIKE, and the token after the operator (after the closing ')' for OPERATOR(any_operator)) is ANY|SOME|ALL -> quantified form with lbp = precedence of the operator's first token (pending same-level nonassoc rule therefore errors first); it is postfix (no nonassoc check afterwards). Then require '(' and ParseParen(QuantArg): outer-level select_with_parens -> subquery form, else exactly one a_expr then ')'. SIMILAR TO / BETWEEN / IN followed by ANY -> syntax error at ANY.

**lookahead**: 2 (operator, then ANY/SOME/ALL)

##### examples (3)

- SELECT 1 = ANY (ARRAY[1]) = true -> accepted
- SELECT x = ANY ((SELECT ARRAY[1])) FROM t -> subquery form
- SELECT 'a' LIKE 'b' NOT LIKE ANY (ARRAY['x']) -> error at NOT

#### decisionPoints [4]

**nonterminal**: a_expr

**line**: 15298

**problem**: Optional ESCAPE after LIKE/ILIKE/SIMILAR TO pattern; ESCAPE is also a bare label keyword.

**procedure**:

After the pattern operand ParseA(9): if cur==ESCAPE always consume it (ESCAPE 9 > rule prec 8, also in target lists) and parse ParseA(9); then apply the level-8 nonassoc check. ESCAPE is not a loop continuation: after a complete LIKE..ESCAPE node a further ESCAPE ends the expression (becomes BareColLabel in target_el, otherwise syntax error at ESCAPE).

**lookahead**: 1

##### examples (3)

- SELECT 'a' LIKE 'b' ESCAPE -> error at end of input
- SELECT 'a' LIKE 'b' ESCAPE '#' ESCAPE w -> error at "w" (2nd ESCAPE = alias)
- SELECT 1 FROM t WHERE x LIKE y ESCAPE z ESCAPE w -> error at 2nd ESCAPE

#### decisionPoints [5]

**nonterminal**: a_expr

**line**: 15511

**problem**: BETWEEN [ASYMMETRIC|SYMMETRIC] b_expr AND a_expr.

**procedure**:

After [NOT_LA] BETWEEN: optional ASYMMETRIC or SYMMETRIC (both reserved; ASYMMETRIC SYMMETRIC -> error at SYMMETRIC); lower bound = ParseB(0) (stops at any non-b_expr token, then AND is required, so COLLATE, IS NULL, LIKE, NOT, DEFAULT there are syntax errors at that token); expect AND; upper bound = ParseA(9) (absorbs + - * / % ^ Op OPERATOR AT COLLATE ::, stops at comparisons, IS, AND, OR); then level-8 nonassoc check.

**lookahead**: 1

##### examples (3)

- SELECT 1 BETWEEN 0 AND 2 = true -> (BETWEEN) = true
- SELECT 'b' BETWEEN 'a' COLLATE "C" AND 'c' -> error at COLLATE
- SELECT 1 BETWEEN 0 AND 2 BETWEEN 0 AND 1 -> error at 2nd BETWEEN

#### decisionPoints [6]

**nonterminal**: a_expr

**line**: 15396

**problem**: Dispatch after IS / IS NOT.

**procedure**:

Consume IS; optional plain NOT (NOT_LA, i.e. NOT before LIKE/ILIKE/IN/BETWEEN/SIMILAR, is a syntax error at NOT); then NULL_P | TRUE_P | FALSE_P | UNKNOWN | DOCUMENT_P | NORMALIZED | NFC|NFD|NFKC|NFKD NORMALIZED (postfix) | DISTINCT FROM a_expr (rbp7, nonassoc 6) | JSON [VALUE_P|ARRAY|OBJECT_P|SCALAR] [WITH|WITHOUT UNIQUE [KEYS]] (postfix; each optional part is consumed whenever its token is present: VALUE/OBJECT/SCALAR/KEYS are never bare labels here and WITH/WITHOUT always start the uniqueness clause, %prec UNBOUNDED at 17433/17447-17450); any other token -> syntax error at it.

**lookahead**: 1-2

##### examples (3)

- SELECT x IS JSON value FROM t -> VALUE is the type constraint
- CREATE VIEW v AS SELECT * FROM t WHERE x IS JSON WITH CHECK OPTION -> error at CHECK
- SELECT 1 IS NOT LIKE 'a' -> error at NOT

#### decisionPoints [7]

**nonterminal**: a_expr

**line**: 15227

**problem**: AT TIME ZONE vs AT LOCAL vs AT as bare label.

**procedure**:

cur==AT: next==TIME -> consume AT TIME, expect ZONE, operand ParseA(17) (so '::' and COLLATE bind into the zone operand; AT is left-assoc); next==LOCAL -> postfix AT LOCAL; otherwise, in the outermost loop of a target_el expression stop (AT is the alias), else consume AT and report syntax error at the next token.

**lookahead**: 2

##### examples (3)

- SELECT ts AT TIME ZONE 'a' AT LOCAL FROM t -> accepted
- SELECT 1::int at -> alias at
- SELECT 1 + 2 at -> error at end of input

#### decisionPoints [8]

**nonterminal**: a_expr

**line**: 15543

**problem**: [NOT] IN: subquery vs value list.

**procedure**:

After [NOT_LA] IN_P require '(' and ParseParen(InList): outer-level select_with_parens (SELECT/VALUES '('/TABLE/WITH, or nested parens that close as a select, see c_expr paren DP) -> IN subquery; otherwise expr_list (>=1 a_expr) ')'. Postfix node: no indirection afterwards, no nonassoc check afterwards.

**lookahead**: k (paren nesting)

##### examples (3)

- SELECT 1 IN ((SELECT 1)) -> IN subquery
- SELECT 1 IN ((SELECT 1), 2) -> value list
- SELECT 1 IN () -> error at ')'

#### decisionPoints [9]

**nonterminal**: a_expr

**line**: 15432

**problem**: row OVERLAPS row vs explicit_row/implicit_row (decided by OVERLAPS after the row's ')').

**procedure**:

Only in a_expr mode, at the start of any a_expr operand (top level, binary right operands, prefix operands, BETWEEN upper bound, parenthesized a_expr...): if the primary just parsed is a bare ROW(...) or implicit row (2+ elements, no extra parens, nothing applied yet) and cur==OVERLAPS: consume it, parse the second row, which must be ROW '(' [expr_list] ')' or '(' expr_list ',' a_expr ')' (a lone '(' x ')' errors at its ')'), then immediately run the left/right count checks; the result is a primary for the loop. Never in b_expr or c_expr-only contexts.

**lookahead**: 1 (token after the row's ')')

##### examples (3)

- SELECT 1 + (1,2) OVERLAPS (3,4) -> accepted, 1 + (overlaps)
- SELECT ((1,2)) OVERLAPS ((3,4)) -> error at OVERLAPS
- SELECT (1,2) OVERLAPS (3) -> error at ')'

#### decisionPoints [10]

**nonterminal**: a_expr

**line**: 15607

**problem**: a_expr-only primaries UNIQUE and DEFAULT.

**procedure**:

UNIQUE -> optional NULLS_P DISTINCT | NULLS_P NOT DISTINCT, then ParseParen(SelectOnly), then raise the 0A000 error at UNIQUE at once (before inspecting the next token). DEFAULT -> DefaultExpression primary. Both are invalid in b_expr (error at the keyword).

**lookahead**: 1

##### examples (3)

- SELECT UNIQUE (SELECT 1) + -> 0A000 at UNIQUE
- SELECT UNIQUE NULLS NOT DISTINCT (SELECT 1) -> 0A000
- SELECT 1 BETWEEN DEFAULT AND 2 -> error at DEFAULT

#### decisionPoints [11]

**nonterminal**: a_expr

**line**: 15215

**problem**: Operator keyword vs BareColLabel (target_el: a_expr BareColLabel, 17557).

**procedure**:

Only in the OUTERMOST loop of a target_el expression (no pending operator) and only after the nonassoc check passed, these bare-label keywords are operators only if the next token fits: AND/OR (next in FIRST(a_expr)), LIKE/ILIKE (FIRST(a_expr)+ANY/SOME/ALL), IS (NULL NOT TRUE FALSE UNKNOWN DISTINCT DOCUMENT NORMALIZED NFC NFD NFKC NFKD JSON), BETWEEN (FIRST(b_expr)+ASYMMETRIC/SYMMETRIC), IN_P ('('), SIMILAR (TO), AT (TIME/LOCAL), COLLATE (ColId token), OPERATOR ('('); otherwise stop and let target_el take it as alias. In every nested loop they are unconditional operators (bad next token -> error at that token). Plain NOT after a complete target expression is always an alias.

**lookahead**: 2

##### examples (3)

- SELECT 2 between -> alias between
- SELECT 1 = 2 between -> error at end of input
- SELECT 1 NOT NULL -> error at NULL (NOT is the alias)

#### decisionPoints [12]

**nonterminal**: a_expr

**line**: 16213

**problem**: SIMILAR inside the first SUBSTRING argument (substr_list a_expr SIMILAR a_expr ESCAPE a_expr, 17130).

**procedure**:

Parse the first SUBSTRING argument with ParseA(0, stopAtSimilarWithoutTo): in that outermost loop SIMILAR followed by TO is the operator, otherwise stop and let substr_list consume SIMILAR a_expr ESCAPE a_expr. In nested loops SIMILAR always requires TO.

**lookahead**: 2

##### examples (3)

- SELECT substring('abc' SIMILAR 'a' ESCAPE '#') -> substr_list
- SELECT substring('abc' SIMILAR TO 'a') -> plain call with boolean arg
- SELECT substring(NOT true SIMILAR 'a' ESCAPE '#') -> error at 'a'

#### decisionPoints [13]

**nonterminal**: b_expr

**line**: 15726

**problem**: Restricted operator loop.

**procedure**:

ParseB(minBp), same Pratt scheme with only: '::' 21 postfix; '^' 15; '*' '/' '%' 14; '+' '-' 13; Op/OPERATOR(...) 12 (all L); < > = <= >= <> 7 nonassoc rbp8 (error on same-level token); IS 6: after IS only DISTINCT FROM b_expr (nonassoc, rbp7, error on following IS), DOCUMENT, NOT DISTINCT FROM b_expr, NOT DOCUMENT; IS is always consumed, any other token after IS / IS NOT is an error at it. Prefix '+'/'-' rbp19, qual_Op rbp13. NOT, AND, OR, LIKE, IN, BETWEEN, ISNULL, COLLATE, AT, OVERLAPS, DEFAULT, UNIQUE, quantified forms end the b_expr (callers: BETWEEN lower bound, POSITION, column DEFAULT, XMLTABLE/XMLNAMESPACES options).

**lookahead**: 1

##### examples (3)

- SELECT 1 BETWEEN 0 IS NULL AND 2 -> error at NULL
- SELECT position(a = b IN c) FROM t -> accepted ((a = b) IN c)
- CREATE TABLE t (c int DEFAULT 1 IS NULL) -> error at NULL

#### decisionPoints [14]

**nonterminal**: c_expr

**line**: 15810

**problem**:

'(' at a primary: parenthesized a_expr vs implicit row vs select_with_parens [indirection] (shared prefix, unbounded paren nesting).

**procedure**:

ParseParen(Primary): consume '('. (1) cur in {SELECT,TABLE,WITH} or (VALUES and next=='(') -> select_no_parens ')' => SubqueryParen. (2) cur=='(' -> inner=recursive ParseParen; if inner is a bare SubqueryParen: cur==')' -> consume, wrap (select_with_parens '(' select_with_parens ')', Bison shift via %prec UMINUS<')'); cur in {UNION,INTERSECT,EXCEPT,ORDER,LIMIT,OFFSET,FETCH,FOR} -> continue a select_no_parens whose first select_clause is inner, then ')' => SubqueryParen; else inner becomes a scalar-subquery primary (+indirection on '.'/'[') seeding (3). (3) parse a_expr (seeded); ',' -> implicit row (more a_exprs) ')'; else ')' -> ParenthesizedExpression + opt_indirection. A top-level SubqueryParen: '.'/'[' -> indirection, else ScalarSubquery. Modes InList/QuantArg: outer select -> subquery form, else expr_list / one a_expr, no row/indirection. Mode SelectOnly (EXISTS, ARRAY, UNIQUE): only selects at every nesting level, anything else is an error at that token.

**lookahead**: unbounded paren nesting; decided at the token after each inner ')'

##### examples (3)

- SELECT ((SELECT 1)) -> doubly parenthesized subquery
- SELECT ((SELECT 1) UNION SELECT 2) -> subquery of a union
- SELECT EXISTS ((SELECT 1) + 1) -> error at '+'

#### decisionPoints [15]

**nonterminal**: c_expr

**line**: 15791

**problem**: Keyword-led primaries vs identifiers (keyword categories).

**procedure**:

col_name keywords with special forms (EXISTS ROW GROUPING EXTRACT NORMALIZE OVERLAY POSITION SUBSTRING TREAT TRIM NULLIF COALESCE GREATEST LEAST XMLCONCAT XMLELEMENT XMLEXISTS XMLFOREST XMLPARSE XMLPI XMLROOT XMLSERIALIZE JSON_OBJECT JSON_ARRAY JSON_SCALAR JSON_SERIALIZE MERGE_ACTION JSON_QUERY JSON_EXISTS JSON_VALUE JSON_OBJECTAGG JSON_ARRAYAGG JSON) take the special form iff next=='(' (JSON also: next==SCONST -> typed literal); otherwise ColId path (SELECT row, SELECT coalesce.x(1)). Reserved CASE CAST ARRAY CURRENT_* LOCALTIME[STAMP] SESSION_USER SYSTEM_USER USER CURRENT_CATALOG: only their forms (ARRAY: '(' select or '[' array_expr). COLLATION: next FOR -> COLLATION FOR, else func_name path; CURRENT_SCHEMA: next '(' or SCONST (or := / => as argument name) -> func_name path, else SQLValueFunction. OPERATOR (unreserved): next '(' -> prefix OPERATOR(any_operator) (never a call 'operator(...)'), else ColId. DOUBLE: next PRECISION -> typed literal.

**lookahead**: 2

##### examples (3)

- SELECT operator(1) -> error at 1
- SELECT current_schema 'x' -> typed literal of type current_schema
- SELECT collation -> error at end of input

#### decisionPoints [16]

**nonterminal**: c_expr

**line**: 15791

**problem**: Name-led primaries: columnref vs func_application vs typed literal (func_name Sconst / func_name '(' args ')' Sconst).

**procedure**:

name token (ColId: IDENT/unreserved/col_name; type_func_name only before '(' or SCONST) then, for ColId, indirection while cur in {'.','['}. Then '(' -> func_application (with indirection: check_func_name, any '.*' or subscript element -> parser_yyerror syntax error at '('; bare non-type col_name kw -> syntax error at '('); SCONST -> typed literal (same check, error at the SCONST); else columnref (makeColumnRef: '.*' not last -> improper use of "*" at cur). After func_application's ')': SCONST -> AexprConst typmod literal, only for the plain func_arg_list [ORDER BY] form (named arg -> 'type modifier cannot have parameter name' @arg; ORDER BY -> 'type modifier cannot have ORDER BY' @ORDER), other forms -> syntax error at the SCONST; else func_expr decorations.

**lookahead**: unbounded (indirection), then 1

##### examples (3)

- SELECT foo(a := 1) 'x' -> type modifier cannot have parameter name
- SELECT a.b[1]('x') -> syntax error at '('
- SELECT foo() 'x' -> syntax error at 'x'

#### decisionPoints [17]

**nonterminal**: c_expr

**line**: 15793

**problem**: Which primaries take indirection ('.' attr_name, '.*', [i], [i:j]).

**procedure**:

Only PARAM, '(' a_expr ')', select_with_parens (and columnref) loop on '.'/'['; after the loop run check_indirection ('.*' must be last; error at the first token after the list). Rows, ARRAY[...], ARRAY(subquery), EXISTS, CASE, constants, GROUPING, function calls and special forms take none: '.' or '[' right after them is a syntax error at that token.

**lookahead**: 1

##### examples (3)

- SELECT (1,2).f1 -> error at '.'
- SELECT ARRAY[1,2][1] -> error at '['
- SELECT now().x -> error at '.'

#### decisionPoints [18]

**nonterminal**: func_application

**line**: 15928

**problem**: Argument list shape after func_name '('.

**procedure**:

')' -> no args; '*' -> expect ')' (error at any other token); VARIADIC -> func_arg_expr [ORDER BY sortby_list] ')' (no further ','); ALL|DISTINCT -> plain func_arg_list (VARIADIC not allowed) [ORDER BY] ')'; else func_arg_list where VARIADIC after a ',' starts the final argument (then only [ORDER BY] ')'). func_arg_expr: cur in type_function_name (IDENT, unreserved, type_func_name; NOT col_name) and next in {COLON_EQUALS, EQUALS_GREATER} -> named arg, else a_expr.

**lookahead**: 2 (named-argument test)

##### examples (3)

- SELECT count(*, 1) -> error at ','
- SELECT f(a, VARIADIC b, c) -> error at 2nd ','
- SELECT f(json => 1) -> error at '=>'

#### decisionPoints [19]

**nonterminal**: func_expr

**line**: 16017

**problem**: Optional decorations after func_application / json_aggregate_func; windowless contexts.

**procedure**:

Expression context: after func_application parse in fixed order [WITHIN GROUP_P '(' sort_clause ')'] [FILTER '(' WHERE a_expr ')'] [IGNORE_P|RESPECT_P NULLS_P] [OVER (window_specification | ColId)]; each introducer is consumed whenever present (AS_LABEL keywords, never otherwise valid after an operand); wrong order -> syntax error at the misplaced keyword; then run the WITHIN GROUP checks. After json_aggregate_func only [FILTER] [OVER]. func_expr_windowless callers (FROM function, ROWS FROM, index/statistics/partition elements) and CALL parse no decorations; such tokens belong to the caller.

**lookahead**: 1

##### examples (3)

- SELECT lag(1) IGNORE NULLS OVER () -> accepted
- SELECT json_arrayagg(1) IGNORE NULLS -> error at IGNORE
- SELECT * FROM generate_series(1,2) over -> accepted, alias over

#### decisionPoints [20]

**nonterminal**: func_expr_common_subexpr

**line**: 16099

**problem**: Optional precision of CURRENT_TIME, CURRENT_TIMESTAMP, LOCALTIME, LOCALTIMESTAMP.

**procedure**:

If cur=='(' always consume it, then require ICONST (unsigned; an integer overflowing int32 lexes as FCONST -> error) and ')'. CURRENT_DATE, CURRENT_ROLE, CURRENT_USER, SESSION_USER, SYSTEM_USER, USER, CURRENT_CATALOG never take '(' -> syntax error at '('.

**lookahead**: 1

##### examples (2)

- SELECT current_time(-1) -> error at '-'
- SELECT current_date() -> error at '('

#### decisionPoints [21]

**nonterminal**: func_expr_common_subexpr

**line**: 16181

**problem**: OVERLAY / SUBSTRING: special list vs plain call (func_arg_list_opt).

**procedure**:

After '(': ')' -> plain call without args; type_function_name + ':='/'=>' -> plain func_arg_list; else parse first a_expr (SUBSTRING: stopAtSimilarWithoutTo). OVERLAY: PLACING -> a PLACING b FROM c [FOR d]. SUBSTRING: FROM -> a FROM b [FOR c]; FOR -> a FOR b [FROM c]; SIMILAR -> a SIMILAR b ESCAPE c. Otherwise continue as plain func_arg_list (',' ...) ')' (no VARIADIC, no ORDER BY).

**lookahead**: 1 after first argument

##### examples (3)

- SELECT overlay('abc' PLACING 'x' FROM 2)
- SELECT overlay('abc', 'x', 2) -> plain call overlay(...)
- SELECT substring(x FROM 1 FOR 2 FOR 3) FROM t -> error at 2nd FOR

#### decisionPoints [22]

**nonterminal**: func_expr_common_subexpr

**line**: 16250

**problem**: TRIM argument forms.

**procedure**:

After '(': optional BOTH|LEADING|TRAILING (reserved); then FROM expr_list | a_expr then (FROM expr_list | {',' a_expr}) ; then ')'. Empty list -> error at ')'.

**lookahead**: 1

##### examples (3)

- SELECT trim(BOTH 'x' FROM 'xax')
- SELECT trim(LEADING FROM 'x')
- SELECT trim() -> error at ')'

#### decisionPoints [23]

**nonterminal**: func_expr_common_subexpr

**line**: 16160

**problem**: Fixed-shape forms (no plain-call fallback).

**procedure**:

EXTRACT: field must be IDENT | YEAR_P | MONTH_P | DAY_P | HOUR_P | MINUTE_P | SECOND_P | SCONST (other keywords error) then FROM a_expr; NORMALIZE: a_expr [',' NFC|NFD|NFKC|NFKD]; POSITION: b_expr IN_P b_expr; NULLIF: exactly two a_exprs; CAST/TREAT: a_expr AS Typename (full Typename incl. SETOF and array bounds); COALESCE/GREATEST/LEAST/XMLCONCAT/GROUPING: expr_list (>=1, no named args); MERGE_ACTION: '(' ')'.

**lookahead**: 1

##### examples (3)

- SELECT extract(value FROM now()) -> error at value
- SELECT position('a', 'abc') -> error at ','
- SELECT normalize('a', 'nfc') -> error at 'nfc'

#### decisionPoints [24]

**nonterminal**: func_expr_common_subexpr

**line**: 16319

**problem**: XMLELEMENT: xml_attributes vs content expr_list after NAME ColLabel ','.

**procedure**:

After ',': XMLATTRIBUTES with next=='(' -> xml_attributes, then optional ',' expr_list; otherwise expr_list (XMLATTRIBUTES not followed by '(' is a column reference).

**lookahead**: 2

##### examples (2)

- SELECT xmlelement(name foo, xmlattributes(1 AS a), 'x')
- SELECT xmlelement(name foo, xmlattributes) FROM t -> column ref

#### decisionPoints [25]

**nonterminal**: func_expr_common_subexpr

**line**: 16331

**problem**: XMLEXISTS / XMLPARSE / XMLROOT / XMLSERIALIZE / XMLPI shapes and keyword-vs-identifier choices.

**procedure**:

XMLEXISTS: first arg is a c_expr only (any operator after it -> error), then PASSING [BY REF|BY VALUE] c_expr [BY REF|BY VALUE]; BY followed by REF/VALUE is the mechanism, else BY is a ColId. XMLPARSE: DOCUMENT|CONTENT a_expr [PRESERVE|STRIP WHITESPACE]. XMLSERIALIZE: DOCUMENT|CONTENT a_expr AS SimpleTypename (no array bounds/SETOF) [INDENT | NO INDENT]. XMLROOT: a_expr ',' VERSION_P (NO VALUE_P when NO is followed by VALUE, else a_expr) [',' STANDALONE_P (YES_P | NO [VALUE_P])]. XMLPI: NAME_P ColLabel [',' a_expr].

**lookahead**: 2

##### examples (3)

- SELECT xmlexists('//a' || 'b' PASSING '<a/>') -> error at '||'
- SELECT xmlroot(x, version no value, standalone no value) FROM t
- SELECT xmlserialize(document x AS text[]) FROM t -> error at '['

#### decisionPoints [26]

**nonterminal**: func_expr_common_subexpr

**line**: 16378

**problem**: JSON_OBJECT: legacy func_arg_list vs key/value list vs empty/RETURNING-only.

**procedure**:

After '(': ')' or RETURNING -> form 3. Else if cur in type_function_name and next in {':=','=>'} -> legacy func_arg_list (no VARIADIC/ORDER BY). Else parse a primary p; if cur==VALUE_P (and p is a bare c_expr) -> key/value form; else continue the a_expr loop from p; then ':' -> key/value form, ',' or ')' -> legacy list. Key/value form: (c_expr VALUE | a_expr ':') json_value_expr {',' same} [NULL ON NULL | ABSENT ON NULL] [WITH|WITHOUT UNIQUE [KEYS]] [RETURNING Typename [FORMAT JSON [ENCODING name]]] ')'. Mixing forms -> error at the offending token.

**lookahead**: 2

##### examples (3)

- SELECT json_object(1::text VALUE 1) -> error at VALUE
- SELECT json_object('a': 1, 'b', 2) -> error at 2nd ','
- SELECT json_object() -> accepted

#### decisionPoints [27]

**nonterminal**: func_expr_common_subexpr

**line**: 16409

**problem**: JSON_ARRAY: query form vs value list vs empty.

**procedure**:

After '(': ')' or RETURNING -> empty form. cur in {SELECT,TABLE,WITH} or (VALUES and next=='(') -> query form: select_no_parens [FORMAT_LA JSON [ENCODING name]] [RETURNING ...] ')' (no NULL/ABSENT clause; NULL/ABSENT after the query is a target alias). cur=='(' -> inner=ParseParen(Primary): bare subquery followed by UNION/INTERSECT/EXCEPT/ORDER/LIMIT/OFFSET/FETCH/FOR -> query form continuing from it; otherwise value form seeded with inner. Value form: json_value_expr {',' json_value_expr} [NULL ON NULL | ABSENT ON NULL] [RETURNING ...] ')'.

**lookahead**: k (paren nesting)

##### examples (3)

- SELECT json_array((SELECT 1) ORDER BY 1) -> query form
- SELECT json_array((SELECT 1)) -> value form
- SELECT json_array(SELECT 1 NULL ON NULL) -> error at ON

#### decisionPoints [28]

**nonterminal**: func_expr_common_subexpr

**line**: 16487

**problem**: JSON_QUERY / JSON_EXISTS / JSON_VALUE clause sequence; JSON(), JSON_SCALAR, JSON_SERIALIZE.

**procedure**:

json_value_expr ',' a_expr, then in order: [PASSING json_value_expr AS ColLabel {',' ...}] [RETURNING Typename [FORMAT JSON ...]] (not JSON_EXISTS) [WITH [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER | WITHOUT [ARRAY] WRAPPER] (JSON_QUERY only) [KEEP|OMIT QUOTES [ON SCALAR STRING]] (JSON_QUERY only) [behavior ON EMPTY [behavior ON ERROR] | behavior ON ERROR] (JSON_EXISTS: behavior ON ERROR only) ')', behavior = DEFAULT a_expr | ERROR | NULL | TRUE | FALSE | UNKNOWN | EMPTY [ARRAY|OBJECT]. Out-of-order clause -> error at its first token. JSON '(' json_value_expr [WITH|WITHOUT UNIQUE [KEYS]] ')'; JSON_SCALAR '(' a_expr ')'; JSON_SERIALIZE '(' json_value_expr [RETURNING ...] ')'.

**lookahead**: 1

##### examples (3)

- SELECT json_query(js, '$' KEEP QUOTES WITH WRAPPER) FROM t -> error at WITH
- SELECT json_value(js, '$' NULL ON ERROR NULL ON EMPTY) FROM t -> error at 2nd NULL
- SELECT json_exists(js, '$' TRUE ON EMPTY) FROM t -> error at EMPTY

#### decisionPoints [29]

**nonterminal**: interval_second

**line**: 15172

**problem**: SECOND vs SECOND '(' Iconst ')'.

**procedure**:

After SECOND_P: if cur=='(' always consume (no conflict) and require ICONST ')'; else plain SECOND. SECOND is AS_LABEL, never an alias.

**lookahead**: 1

##### examples (3)

- SELECT interval '1' day to second(3) -> accepted
- SELECT interval '1' second (x) -> error at x
- SELECT 1 second -> error at second

#### decisionPoints [30]

**nonterminal**: JsonType

**line**: 15179

**problem**: JSON as type name vs other uses of the JSON keyword.

**procedure**:

In Typename contexts JSON is JsonType (no typmods: '::json(1)' -> error at '('). In c_expr position: next '(' -> JSON(...) parse expression; next SCONST -> typed literal; else ColId (columnref or qualified name). After IS [NOT] it is json_predicate_type_constraint.

**lookahead**: 1

##### examples (3)

- SELECT json 'x' -> typed literal
- SELECT 1::json(1) -> error at '('
- SELECT json.x FROM t -> column reference


### precedenceUses (25)

#### precedenceUses [1]

**line**: 15216

**rule**: a_expr TYPECAST Typename (implicit, b_expr 15728 same)

**prec**: TYPECAST 21 (token)

**effect**:

Every pending a_expr/b_expr rule shifts '::' (incl. unary minus): -1::text = -(1::text), a + b::t = a + (b::t). Postfix, so it never conflicts on its right.

#### precedenceUses [2]

**line**: 15218

**rule**: a_expr COLLATE any_name (implicit)

**prec**: COLLATE 17 (token)

**effect**:

Shifted over binary ops and AT TIME ZONE (x AT TIME ZONE y COLLATE c binds into y), reduced after unary +/- (UMINUS 18): -x COLLATE c = (-x) COLLATE c.

#### precedenceUses [3]

**line**: 15227

**rule**: a_expr AT TIME ZONE a_expr %prec AT

**prec**: AT 16 %left

**effect**:

Last terminal ZONE has no precedence, so %prec is required. Zone operand absorbs only '::' and COLLATE; reduce on AT (left-assoc chain) and all lower tokens.

#### precedenceUses [4]

**line**: 15234

**rule**: a_expr AT LOCAL %prec AT

**prec**: AT 16

**effect**:

No observable effect (rule ends in a terminal). Binding to the left operand uses token AT 16 (shifted inside + - * / % ^ Op operands).

#### precedenceUses [5]

**line**: 15250

**rule**: '+' a_expr / '-' a_expr %prec UMINUS (b_expr 15730/15732 same)

**prec**: UMINUS 18 %right

**effect**: Operand absorbs only '::'; all binaries, COLLATE and AT reduce first: -2^2 = (-2)^2.

#### precedenceUses [6]

**line**: 15254

**rule**: a_expr '+'|'-'|'*'|'/'|'%'|'^' a_expr (implicit; b_expr 15734-15744)

**prec**: + - 13, * / % 14, ^ 15, all %left

**effect**: Standard arithmetic; each shifts higher levels plus AT, COLLATE, '::' and reduces on equal/lower levels.

#### precedenceUses [7]

**line**: 15266

**rule**: a_expr '<'|'>'|'='|LESS_EQUALS|GREATER_EQUALS|NOT_EQUALS a_expr (implicit; b_expr 15746-15756)

**prec**: 7 %nonassoc

**effect**:

Error action on any comparison token after the right operand (a = b = c, a = b = ANY(...)); reduce on IS ISNULL NOTNULL AND OR; shift level-8 predicates (a = b IN (1) = a = (b IN (1))).

#### precedenceUses [8]

**line**: 15279

**rule**: a_expr qual_Op a_expr %prec Op (b_expr 15758)

**prec**: Op 12 %left

**effect**:

RHS has no terminal, so %prec is required. Binds looser than + - * / % ^ AT COLLATE ::, tighter than predicates/comparisons/AND/OR; left-assoc with Op and OPERATOR.

#### precedenceUses [9]

**line**: 15281

**rule**: qual_Op a_expr %prec Op (b_expr 15760)

**prec**: Op 12

**effect**: Prefix user operator operand runs to the next token of prec <= 12: @ x + 1 = @(x + 1); @ x = 1 = (@x) = 1.

#### precedenceUses [10]

**line**: 15284

**rule**: a_expr AND a_expr / a_expr OR a_expr (implicit)

**prec**: AND 4 %left, OR 3 %left

**effect**: AND binds tighter than OR; both shift every other continuation token.

#### precedenceUses [11]

**line**: 15288

**rule**: NOT a_expr (implicit)

**prec**: NOT 5 %right

**effect**: Operand absorbs everything except AND/OR: NOT a = b IS NULL = NOT ((a = b) IS NULL).

#### precedenceUses [12]

**line**: 15290

**rule**: NOT_LA a_expr %prec NOT

**prec**: NOT 5

**effect**: Prefix NOT_LA (NOT before BETWEEN/IN/LIKE/ILIKE/SIMILAR used as names) behaves like NOT instead of NOT_LA's 8.

#### precedenceUses [13]

**line**: 15293

**rule**: a_expr LIKE a_expr / a_expr ILIKE a_expr (implicit)

**prec**: LIKE/ILIKE 8 %nonassoc

**effect**:

Shift ESCAPE (9) and + - * / % ^ Op OPERATOR AT COLLATE ::; error on BETWEEN IN_P LIKE ILIKE SIMILAR NOT_LA; reduce on comparisons IS ISNULL NOTNULL AND OR.

#### precedenceUses [14]

**line**: 15298

**rule**: a_expr LIKE a_expr ESCAPE a_expr %prec LIKE (ILIKE 15326 %prec ILIKE)

**prec**: 8 instead of ESCAPE's 9

**effect**:

Keeps the level-8 nonassoc errors after the escape operand (a LIKE b ESCAPE c LIKE d -> error at LIKE); no ESCAPE shift possible after it.

#### precedenceUses [15]

**line**: 15307

**rule**: a_expr NOT_LA LIKE|ILIKE a_expr [ESCAPE a_expr] %prec NOT_LA (15307,15312,15335,15340)

**prec**: NOT_LA 8 %nonassoc

**effect**: Same as LIKE; the ESCAPE variants get 8 instead of 9.

#### precedenceUses [16]

**line**: 15350

**rule**: a_expr [NOT_LA] SIMILAR TO a_expr [ESCAPE a_expr] %prec SIMILAR/NOT_LA (15350,15359,15368,15377)

**prec**: 8 %nonassoc

**effect**: Required: last terminal TO/ESCAPE would give none/9. Same behaviour as LIKE.

#### precedenceUses [17]

**line**: 15396

**rule**:

a_expr IS [NOT] NULL/TRUE/FALSE/UNKNOWN %prec IS; IS [NOT] DOCUMENT/NORMALIZED/JSON %prec IS (15396-15494, 15623-15681); ISNULL/NOTNULL implicit

**prec**: IS 6

**effect**:

No observable effect on the right (rules end in a terminal or closed nonterminal), so x IS NULL IS NULL chains. Left binding uses tokens IS/ISNULL/NOTNULL 6: a = b IS NULL = (a = b) IS NULL; NOT a IS NULL = NOT (a IS NULL).

#### precedenceUses [18]

**line**: 15503

**rule**: a_expr IS [NOT] DISTINCT FROM a_expr %prec IS (b_expr 15762/15766)

**prec**: IS 6 %nonassoc

**effect**:

Required (last terminal FROM has none). Error on IS ISNULL NOTNULL after the right operand (b_expr: IS only); reduce on AND OR; shift comparisons and higher.

#### precedenceUses [19]

**line**: 15511

**rule**: a_expr [NOT_LA] BETWEEN [SYMMETRIC|opt_asymmetric] b_expr AND a_expr %prec BETWEEN/NOT_LA (15511-15535)

**prec**: 8 instead of AND's 4

**effect**:

Upper bound absorbs only + - * / % ^ Op OPERATOR AT COLLATE ::; comparisons/IS/AND/OR reduce: x BETWEEN 1 AND 2 = true = (BETWEEN) = true; level-8 tokens -> error.

#### precedenceUses [20]

**line**: 15543

**rule**: a_expr [NOT_LA] IN_P select_with_parens | '(' expr_list ')' (implicit IN_P or ')', 15565 %prec NOT_LA)

**prec**: 8 / ')' 20

**effect**: No observable effect (closed right end; x IN (1) IN (true) accepted). Left binding uses token IN_P/NOT_LA 8.

#### precedenceUses [21]

**line**: 15588

**rule**: a_expr subquery_Op sub_type select_with_parens | '(' a_expr ')' %prec Op

**prec**: Op 12

**effect**:

No observable effect (closed right end). Left binding uses the precedence of subquery_Op's first token (MathOp char, Op/OPERATOR 12, LIKE/ILIKE/NOT_LA 8).

#### precedenceUses [22]

**line**: 15827

**rule**: c_expr: select_with_parens %prec UMINUS

**prec**: UMINUS 18 < ')' 20

**effect**:

Shift ')' after an inner select_with_parens: ((SELECT 1)) is a doubly parenthesized select, so x IN ((SELECT 1)) and = ANY ((SELECT ..)) are subquery forms.

#### precedenceUses [23]

**line**: 18171

**rule**: unreserved_keyword: OPERATOR (outside chunk; affects qual_Op prefix vs func_name)

**prec**: OPERATOR 12 < '(' 20

**effect**: At a primary, OPERATOR '(' always starts OPERATOR(any_operator); a function named operator cannot be called unquoted.

#### precedenceUses [24]

**line**: 17433

**rule**: json_predicate_type_constraint: JSON %prec UNBOUNDED (outside chunk; used by a_expr IS JSON)

**prec**: UNBOUNDED 10 < VALUE/OBJECT/SCALAR 11

**effect**: After IS [NOT] JSON, VALUE/OBJECT/SCALAR are always consumed as type constraint (never a bare alias).

#### precedenceUses [25]

**line**: 17447

**rule**: json_key_uniqueness_constraint_opt: WITH UNIQUE / WITHOUT UNIQUE / EMPTY %prec UNBOUNDED (outside chunk)

**prec**: UNBOUNDED 10 < KEYS/WITH/WITHOUT 11

**effect**:

KEYS always consumed; WITH/WITHOUT after IS JSON (and in JSON_OBJECT/JSON()) always start the clause, breaking ... IS JSON WITH CHECK OPTION / WITH [NO] DATA.


### actionChecks (9)

#### actionChecks [1]

**line**: 15435

**nonterminal**: a_expr

**message**: wrong number of parameters on left side of OVERLAPS expression

**sqlstate**: 42601

**position**: @1 = first token of the left row ('(' or ROW)

**condition**:

row OVERLAPS row where the left row has != 2 elements (ROW() = 0, ROW(a) = 1, (a,b,c) = 3). Checked first. Fires as soon as the right row's ')' is consumed (default reductions), before the next token is examined.

#### actionChecks [2]

**line**: 15440

**nonterminal**: a_expr

**message**: wrong number of parameters on right side of OVERLAPS expression

**sqlstate**: 42601

**position**: @3 = first token of the right row ('(' or ROW)

**condition**:

Left row has exactly 2 elements and the right row has != 2 (only ROW(...) can have 0/1; implicit rows need >= 2 syntactically).

#### actionChecks [3]

**line**: 15618

**nonterminal**: a_expr

**message**: UNIQUE predicate is not yet implemented

**sqlstate**: 0A000

**position**: @1 = UNIQUE keyword

**condition**:

Always, once UNIQUE [NULLS [NOT] DISTINCT] select_with_parens is complete (fires right after its ')', even if garbage follows).

#### actionChecks [4]

**line**: 15804

**nonterminal**: c_expr

**message**:

improper use of "*" (via check_indirection -> parser_yyerror: 'improper use of "*" at or near "<tok>"' / 'improper use of "*" at end of input')

**sqlstate**: 42601

**position**: lookahead token = first token after the indirection list

**condition**: PARAM opt_indirection where a '.*' element is followed by another element ($1.*.x).

#### actionChecks [5]

**line**: 15817

**nonterminal**: c_expr

**message**: improper use of "*" (check_indirection -> parser_yyerror)

**sqlstate**: 42601

**position**: lookahead token = first token after the indirection list

**condition**: '(' a_expr ')' opt_indirection with a non-final '.*' ((x).*.y).

#### actionChecks [6]

**line**: 15861

**nonterminal**: c_expr

**message**: improper use of "*" (check_indirection -> parser_yyerror)

**sqlstate**: 42601

**position**: lookahead token = first token after the indirection list

**condition**: select_with_parens indirection with a non-final '.*' ((SELECT ..).*.x).

#### actionChecks [7]

**line**: 16032

**nonterminal**: func_expr

**message**: cannot use multiple ORDER BY clauses with WITHIN GROUP

**sqlstate**: 42601

**position**: @2 = WITHIN keyword

**condition**:

WITHIN GROUP present and the argument list has its own ORDER BY. First of three checks; runs only after FILTER / IGNORE|RESPECT NULLS / OVER are fully parsed (syntax errors there win).

#### actionChecks [8]

**line**: 16037

**nonterminal**: func_expr

**message**: cannot use DISTINCT with WITHIN GROUP

**sqlstate**: 42601

**position**: @2 = WITHIN keyword

**condition**: WITHIN GROUP present, no argument ORDER BY, func_name '(' DISTINCT ...).

#### actionChecks [9]

**line**: 16042

**nonterminal**: func_expr

**message**: cannot use VARIADIC with WITHIN GROUP

**sqlstate**: 42601

**position**: @2 = WITHIN keyword

**condition**: WITHIN GROUP present, no argument ORDER BY, not DISTINCT, VARIADIC argument used (both VARIADIC forms).


### notices (0)


### crossRefs (60)

- Typename (14729)
- SimpleTypename (14774)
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
- json_object_constructor_null_clause_opt (17474)
- json_returning_clause_opt (17409)
- json_value_expr_list (17486)
- json_array_constructor_null_clause_opt (17480)
- json_format_clause_opt (17390)
- json_value_expr (17356)
- json_passing_clause_opt (17285)
- json_wrapper_behavior (17307)
- json_quotes_clause_opt (17401)
- json_behavior_clause_opt (17338)
- json_on_error_clause_opt (17349)

### tests (30)

#### tests [1]

**sql**: SELECT 1 IS NULL IS NULL

**expect**: accept

**reason**: Postfix IS NULL has no right operand, so there is no %nonassoc conflict and the forms chain.

#### tests [2]

**sql**: SELECT 1 = 2 = 3

**expect**: reject

**reason**: %nonassoc comparison: 42601 syntax error at or near "=" (2nd '=', position 14).

#### tests [3]

**sql**: SELECT 1 IS DISTINCT FROM 2 IS NULL

**expect**: reject

**reason**: IS DISTINCT FROM is %nonassoc at level IS: syntax error at or near "IS" (position 29).

#### tests [4]

**sql**: SELECT 1 = 2 = ANY (ARRAY[1])

**expect**: reject

**reason**: 2nd '=' gets the error action from the pending '=' rule before ANY is seen: syntax error at or near "=" (position 14).

#### tests [5]

**sql**: SELECT 1 BETWEEN 0 AND 2 = true

**expect**: accept

**reason**: %prec BETWEEN (8) > '=' (7): parsed as (1 BETWEEN 0 AND 2) = true.

#### tests [6]

**sql**: SELECT 'b' BETWEEN 'a' COLLATE "C" AND 'c'

**expect**: reject

**reason**: Lower bound is b_expr, which has no COLLATE: syntax error at or near "COLLATE" (position 24).

#### tests [7]

**sql**: SELECT 'a' LIKE 'b' ESCAPE '#' ESCAPE w

**expect**: reject

**reason**:

After a complete LIKE..ESCAPE the 2nd ESCAPE is a bare column label; error at the next token: syntax error at or near "w" (position 39).

#### tests [8]

**sql**: SELECT 'a' LIKE 'b' ESCAPE

**expect**: reject

**reason**: ESCAPE after the pattern is always shifted (9 > 8), never an alias: syntax error at end of input (position 27).

#### tests [9]

**sql**: SELECT 2 between

**expect**: accept

**reason**: BETWEEN not followed by a b_expr start in the outermost target loop is a BareColLabel (alias between).

#### tests [10]

**sql**: SELECT 1 = 2 between

**expect**: reject

**reason**:

BETWEEN (8) is shifted inside the pending '=' (7) operand where no label reading exists: syntax error at end of input (position 21).

#### tests [11]

**sql**: SELECT 1 + 2 at

**expect**: reject

**reason**:

AT (16) binds into the '+' right operand, so it must be AT TIME ZONE/AT LOCAL: syntax error at end of input (position 16). Contrast SELECT 1::int at (alias).

#### tests [12]

**sql**: SELECT 1 NOT NULL

**expect**: reject

**reason**: Plain NOT (not NOT_LA) after a target expression is the alias 'not': syntax error at or near "NULL" (position 14).

#### tests [13]

**sql**: SELECT now() filter

**expect**: reject

**reason**:

FILTER after a func_application is always shifted as filter_clause: syntax error at end of input (position 20); SELECT 1 filter errors at "filter" (position 10).

#### tests [14]

**sql**: SELECT (1,2,3) OVERLAPS (4,5)

**expect**: reject

**reason**: 42601 wrong number of parameters on left side of OVERLAPS expression, position 8 (first '(').

#### tests [15]

**sql**: SELECT (1,2) OVERLAPS ROW(3)

**expect**: reject

**reason**: 42601 wrong number of parameters on right side of OVERLAPS expression, position 23 (ROW).

#### tests [16]

**sql**: SELECT ((1,2)) OVERLAPS ((3,4))

**expect**: reject

**reason**: Extra parentheses make a ParenthesizedExpression, not a row: syntax error at or near "OVERLAPS" (position 16).

#### tests [17]

**sql**: SELECT true = (DATE '2020-01-01', DATE '2020-02-01') OVERLAPS (DATE '2020-01-15', DATE '2020-03-01')

**expect**: accept

**reason**: row OVERLAPS row may start any a_expr operand, here the right operand of '='.

#### tests [18]

**sql**: SELECT (1,2).f1

**expect**: reject

**reason**: implicit_row takes no indirection: syntax error at or near "." (position 13).

#### tests [19]

**sql**: SELECT (1).*.a

**expect**: reject

**reason**: check_indirection: 42601 improper use of "*" at end of input (position 15).

#### tests [20]

**sql**: SELECT UNIQUE (SELECT 1) +

**expect**: reject

**reason**: 0A000 UNIQUE predicate is not yet implemented, position 8; fires before the syntax error at end of input.

#### tests [21]

**sql**: SELECT count(DISTINCT 1) WITHIN GROUP (ORDER BY 1)

**expect**: reject

**reason**: 42601 cannot use DISTINCT with WITHIN GROUP, position 26 (WITHIN).

#### tests [22]

**sql**: SELECT percentile_cont(0.5 ORDER BY 1) WITHIN GROUP (ORDER BY 1)

**expect**: reject

**reason**: 42601 cannot use multiple ORDER BY clauses with WITHIN GROUP, position 40 (WITHIN).

#### tests [23]

**sql**: SELECT json_arrayagg(1) IGNORE NULLS

**expect**: reject

**reason**: json_aggregate_func takes only FILTER/OVER: syntax error at or near "IGNORE" (position 25).

#### tests [24]

**sql**: SELECT operator(1)

**expect**: reject

**reason**: OPERATOR '(' always starts OPERATOR(any_operator) (prec 12 < '(' 20): syntax error at or near "1" (position 17).

#### tests [25]

**sql**: SELECT json_object(1::text VALUE 1)

**expect**: reject

**reason**: The VALUE form requires a bare c_expr key: syntax error at or near "VALUE" (position 28).

#### tests [26]

**sql**: CREATE VIEW v AS SELECT * FROM t WHERE x IS JSON WITH CHECK OPTION

**expect**: reject

**reason**: After IS JSON, WITH is always shifted as uniqueness clause: syntax error at or near "CHECK" (position 55).

#### tests [27]

**sql**: SELECT substring(NOT true SIMILAR 'a' ESCAPE '#')

**expect**: reject

**reason**:

SIMILAR inside NOT's operand must be SIMILAR TO (substr_list SIMILAR only at the outermost level): syntax error at or near "'a'" (position 35).

#### tests [28]

**sql**: SELECT xmlexists('//a' || 'b' PASSING '<a/>')

**expect**: reject

**reason**: First XMLEXISTS argument is c_expr only: syntax error at or near "||" (position 24).

#### tests [29]

**sql**: SELECT interval '1' second (x)

**expect**: reject

**reason**: interval_second always shifts '(' and then needs ICONST: syntax error at or near "x" (position 29).

#### tests [30]

**sql**: SELECT EXISTS ((SELECT 1) + 1)

**expect**: reject

**reason**: EXISTS takes only select_with_parens at every nesting level: syntax error at or near "+" (position 27).


### notes (15)

- How this was checked: every accept/reject and error token in decisionPoints, precedenceUses and tests was cross-checked by simulating Bison's REL_19 LALR tables. Tables came from bison 3.8.2 --report=states run on the git-show gram.y, nothing written to disk. The token streams were hand-filtered, and the chunk's semantic checks were emulated. 'accept' means raw_parser succeeds; later analysis errors (missing table t, unknown type) are out of scope. With readline and pkg-config now installed, a PG19 build in WSL could confirm these live.
- First-error rule: Bison reports a syntax error at the first token that cannot extend a viable prefix. Default reductions run actions before that point, so the semantic checks fire at fixed moments. OVERLAPS and UNIQUE fire right after the construct's last ')' without reading the next token. check_indirection, makeColumnRef and check_func_name fire when the token after the name or indirection is read. The WITHIN GROUP checks fire only after FILTER, null treatment and OVER are complete. The RD parser must check at the same moments.
- parser_yyerror format: '<msg> at or near "<token text as written>"' or '<msg> at end of input', SQLSTATE 42601. The cursor is the 1-based character offset of the current lookahead token; at end of input it is length+1. A UESCAPE-merged token counts as its first token.
- Bare labels: target_el (17557) is the only place where an a_expr is followed by an identifier-like label. The outermost-loop label rule therefore applies only in target lists. The SUBSTRING SIMILAR rule is the only other outermost-loop special case.
- Chaining that Bison accepts: x IS NULL IS NULL, x ISNULL ISNULL, x IN (1) IN (true), x = ANY(a) = y, x::a::b, x COLLATE a COLLATE b, (overlaps) IS NULL. Chaining that Bison rejects with %nonassoc: a = b = c, a LIKE b LIKE c, a BETWEEN .. AND .. BETWEEN, a IS DISTINCT FROM b IS NULL, and any same-level token after LIKE..ESCAPE.
- b_expr omits these, which become syntax errors at the token or end the b_expr: NOT, AND, OR, LIKE, IN, BETWEEN, ISNULL/NOTNULL, IS NULL/TRUE/..., COLLATE, AT, OVERLAPS, DEFAULT, UNIQUE and quantified forms. b_expr is used for the BETWEEN lower bound, POSITION, column DEFAULT (4085) and the XMLTABLE/XMLNAMESPACES options (14528-14563). Inside parentheses the full a_expr is allowed again.
- Lookahead filter interactions: NOT before LIKE/ILIKE/IN/BETWEEN/SIMILAR becomes NOT_LA everywhere. So x IS NOT LIKE .. fails at NOT, SELECT NOT between FROM t is NOT(column between), and SELECT NOT IN (1) fails at IN. NULLS before FIRST/LAST becomes NULLS_LA, so RESPECT NULLS FIRST fails at NULLS. WITH/WITHOUT before TIME become WITH_LA/WITHOUT_LA, which never start a uniqueness or wrapper clause.
- func_expr vs func_expr_windowless is chosen by the caller. FROM-clause functions, ROWS FROM, CREATE INDEX, statistics and partition elements, and CALL (func_application) never parse decorations. So FROM generate_series(1,2) over is valid with alias 'over', while SELECT generate_series(1,2) over is a syntax error at end of input.
- Keyword-category quirks at a primary: type_func_name keywords (LEFT, IS, LIKE, OVERLAPS, COLLATION, CURRENT_SCHEMA, ...) are valid only as func_name '(' or as a typed literal 'name SCONST'. For example SELECT left 'x' is accepted and SELECT left fails at end of input. col_name keywords without a following '(' are column references (SELECT row, SELECT exists, SELECT merge_action), and SELECT values(1) fails at '('. CURRENT_SCHEMA alone is a SQLValueFunction, while current_schema() and current_schema 'x' are func_name forms.
- CAST and TREAT accept a full Typename including SETOF and array bounds at raw level (CAST(1 AS SETOF int) parses). XMLSERIALIZE accepts only SimpleTypename. TREAT becomes a call to the last name component of the type (AST concern).
- AST mapping (needed for exprLocation in later chunks, e.g. insertSelectOptions):
  - Binary A_Expr, NullTest, BooleanTest, IN, BETWEEN, IS DISTINCT, IS DOCUMENT/NORMALIZED, SubLink (quantified/IN) and CollateClause are located at the operator (@2). exprLocation then takes the leftmost of that and the left operand.
  - TypeCast is located at '::' or at CAST.
  - AT TIME ZONE is FuncCall timezone(zone, ts) located at AT. AT LOCAL has location -1.
  - IS [NOT] JSON is located at the left operand start (@1).
  - Unary minus on an ICONST/FCONST folds into the A_Const with the '-' location; unary '+' does not fold.
  - AND/OR flatten only left-nested chains into one BoolExpr.
  - Parentheses produce no node, and A_Indirection has no location (-1).
  - OVERLAY()/SUBSTRING() fallbacks produce unqualified FuncCall names. POSITION swaps its arguments, TRIM appends the source to the end, and SUBSTRING(a FOR b) becomes (a, 1, b::int4).
- The CST must keep tokens that have no node in the raw tree: ParenthesizedExpression, nested select_with_parens, ROW keyword vs implicit row, and noise words such as ARRAY in WITH ARRAY WRAPPER and KEYS. The raw tree differs for x IN ((SELECT 1)), which is ANY_SUBLINK, vs x IN ((SELECT 1), 2), which is an A_Expr IN list.
- Cross-chunk errors reached through c_expr: makeColumnRef in columnref (17226) gives improper use of "*" at the next token. check_func_name in func_name (17641) gives syntax error at the '(' or SCONST. AexprConst (17696-17712) gives 'type modifier cannot have parameter name' at the argument and 'type modifier cannot have ORDER BY' at ORDER. json_format_clause (17365) gives 22023 unrecognized JSON encoding at the name. Float precision errors come from opt_float via '::float(n)'.
- Lexer effects on this chunk: an integer that overflows int32 is FCONST, so CURRENT_TIME(99999999999), SECOND(99999999999) and similar fail at that number. Iconst positions take no sign, so current_time(-1) fails at '-'. DOT_DOT is never valid in the grammar.
- Window frame interplay (outside chunk, state after ROWS/RANGE/GROUPS BETWEEN): the conflicts of col_name_keyword: BETWEEN are resolved by token precedence. '+', '-', Op, AT, OPERATOR, PRECEDING and FOLLOWING shift, IS/ISNULL/NOTNULL reduce, and BETWEEN, LIKE, ILIKE, SIMILAR and NOT_LA are errors. A frame-bound a_expr parser must reproduce this when the first token is BETWEEN.
