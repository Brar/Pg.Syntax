# Critique of the draft plan and designs for the hard parts

> Verbatim final report of the `Plan` agent "Critique parser plan, design hard parts" (agent `a2e6d285ca82aa52b`), produced during planning on 2026-10-01.
> Line numbers refer to the working-tree checkout at that time (master = 20devel) unless stated otherwise.

I read the plan and checked the risky parts against gram.y, parser.c, scan.l and nodeFuncs.c. Claims marked "verify" come from reading the LALR automaton by hand, not from running the oracle.

## 1. Critique: gaps and fixes

1. **Nothing checks the shape of the tree.** The gates are accept/reject plus the first diagnostic. A wrong precedence (`a = b IS NULL`), a misplaced ORDER BY/LIMIT, or wrong join associativity passes all of them.
   - Fix: return `nodeToString` from the oracle and diff it against a C# projection onto raw nodes. Start with expressions and SelectStmt in the skeleton.
2. **About 25 action errors take their position from `exprLocation()`** (nodeFuncs.c:1395-1822), not from the first token.
   - A_Expr reports the leftmost of the operator and the left operand; parentheses disappear.
   - `int4 '1'` reports the position of the string.
   - A_Indirection and JsonFuncExpr return −1, so the error has no cursor. In a list, the next element's location wins instead (this affects "multiple ORDER BY", gram.y:19433-19439).
   - Fix: make "no position" a first-class value in `Diagnostic`, and port `ExprLocation` onto the projection from item 1.
3. **`parser_yyerror` reports at the last token Bison lexed**, which depends on default reductions in states that need no lookahead.
   - `UPDATE OR UPDATE OF a ON` reports at "ON" (regress triggers.out:429).
   - `INSERT OR INSERT ON` should report at the second INSERT (gram.y:6189-6224, verify).
   - Fix: track a read horizon (see 2e).
4. **Bison's stack limit (YYMAXDEPTH) applies.** gram.y does not override it, so the LR stack is capped at 10000 entries. Around 10k nested parentheses PostgreSQL fails with `memory exhausted at or near "("` (SQLSTATE 42601).
   - A nesting cap "at least PostgreSQL's limit" breaks exact accept/reject.
   - Fix: either keep a virtual LR-depth counter, calibrated per recursive construct by bisection against the oracle, or document this as a deviation.
5. **LALR state merging spreads precedence decisions to other statements.**
   - relation_expr_opt_alias (14248-14277) has the same item set after DELETE FROM, UPDATE and MERGE INTO (12703, 12773, 12850). The "SET is not an alias" decision probably rejects `DELETE FROM t set` too (verify).
   - The `bison -v` conflict list is per state, so the tool must list every context that reaches each conflict state, with an example prefix.
6. **Build the hazard inventory mechanically** instead of "from exploration".
   - LL(1) conflicts computed from gram.y, with keyword categories expanded.
   - The conflict states from item 5.
   - Rules with error-raising actions that are the default reduction in states with other actions. Bison runs these even when the next token is invalid. Example: "multiple COLLATE clauses not allowed" (SplitColQualList, called from columnDef at 3922) wins over the syntax error on the next token.
7. **Non-associativity only applies to rules that end in an expression.** These should be accepted (verify): `x IS NULL IS NULL`, `x IN (1) IN (2)`, `x = ANY(y) = z`. `x = y = ANY(z)` fails at the second `=`. Comparing the levels of adjacent operators gets this wrong.
8. **Oracle setup.**
   - PG_TRY only catches errors. Capture NOTICE/WARNING with `emit_log_hook`: the identifier-truncation NOTICE and "GLOBAL is deprecated" (3846, 13443).
   - Use `initdb -E UTF8 --no-locale` and `PGCLIENTENCODING=UTF8`; `backslash_quote` depends on the client encoding (scan.l:687-693).
   - Compare errdetail as well (3 sites), and keep any "expected …" text out of the Detail field.
9. **Quirks to reproduce.**
   - The "at or near" text for `U&'…' UESCAPE 'x'` covers all three tokens, including whitespace and comments between them. Model it as three tree tokens forming one logical token, not one merged token.
   - str_udeescape computes positions inside the decoded value (parser.c:409-410, 524), so they are off after `''` or continuation lines.
   - `strlen(escstr)` counts UTF-8 bytes, not characters.
10. **Ordering.**
    - "M10: all action checks" contradicts the per-area 100% gates. Move each check into its area milestone.
    - Corpus extraction in M0 needs the psql splitter, so move the splitter to M0.
    - Start fuzzing and probes at the skeleton, not in M11.
    - "One or two tokens of lookahead" is not enough for GRANT … ON vs. TO, ALTER … RENAME/OWNER, or CREATE TABLE (cols) AS. Parse the common prefix once, then branch; don't scan ahead.
    - Avoid ResetPoint in grammar code. If it stays, it must also roll back the read horizon.

## 2a. The '(' ambiguity

After a '(' Bison keeps every reading of the parenthesised text open at once: select_with_parens, `'(' a_expr ')'`, an implicit row, and `'(' joined_table ')'`. It decides at the first token inside that isn't '(' and at the token after each inner ')'. The parser below does the same: each '(' is consumed once, there is no scanning ahead, and the bracket table is used only for recovery.

```
ParseParen(allow ⊆ {Select,Expr,Row,List,Join}):
  Eat('(')
  if Current=='(':  r = ParseParen(inner(allow))   // Expr/Row/List→{Select,Expr,Row}; Join→{Select,Join}; Select→{Select}
  elif Current∈{SELECT,VALUES,TABLE,WITH,WITH_LA} && Select∈allow: s=ParseSelectNoParens(); Expect(')'); return Select
  else r = none
  r=Select:
    ')' && Select∈allow → Eat; return Select       // 13105; ')' beats c_expr:swp %prec UMINUS (15916)
    UNION|INTERSECT|EXCEPT|ORDER|LIMIT|OFFSET|FETCH|FOR && Select∈allow
                        → ContinueSelectNoParens(r); Expect(')'); return Select
    Expr∈allow          → e=SubLink(r)+indirection (15928); ContinueExpr(e,0); ','→row/list; Expect(')')
    Join∈allow          → table_ref(r)+alias; join operator required; Expect(')')
  r=Join: ')'→Join (14001); an alias or JOIN continues it as a table_ref
  r=Expr/Row: ContinueExpr …;  r=none: parse according to allow
```

Allowed readings per context:

| Context | allow |
|---|---|
| c_expr | {Select, Expr, Row} |
| IN (15632/15645) | {Select, List} |
| ANY/SOME/ALL (15677/15689) | {Select, Expr}, so `= ANY((SELECT 1),2)` fails at ',' |
| EXISTS, ARRAY, LATERAL, statement level | {Select} |
| FROM item | {Select, Join}, so `FROM (t)` fails at ')' |
| JSON_ARRAY (16498-16527) | {SelectNoParens, values} |

How the examples resolve:
- `((SELECT 1)) + 1`: the outer paren is absorbed into the subquery, which then becomes an operand.
- `(SELECT 1)[1]`: rule 15928 (subquery with indirection).
- `((SELECT 1) UNION (SELECT 2))`: UNION after the inner ')' continues a set operation inside the outer paren.

Select structure (13119-13176):
- ParseSelectNoParens = [WITH] set-operation tree (UNION/EXCEPT bind looser than INTERSECT, both left-associative), then ORDER BY, then locking and LIMIT in either order.
- insertSelectOptions (19421-19498) modifies the node *inside* the parentheses. So look through parenthesised-select wrappers, stopping at set-operation nodes. `((SELECT 1) ORDER BY 1) ORDER BY 2` must fail.
- Keep its check order: ORDER BY, OFFSET, LIMIT, WITH TIES, SKIP LOCKED, WITH.

## 2b. Matching Bison's error token

An LALR(1) parser never shifts a token that cannot continue a valid prefix. Default reductions only delay detection; the error is still reported at that same token. The RD parser therefore has to report at the same token under these rules:
- Decide at the same token Bison decides on. Parse shared prefixes once, and use Peek only where the LL(1) report shows Bison keeps both options alive.
- Don't parse a looser grammar and validate afterwards, except where gram.y does the same (check_qualified_name, check_func_name, check_indirection). In those cases, report at the read horizon.
- Run each action check exactly where Bison reduces the rule, never earlier.
- When a required token is missing, report at Current.

Validate this with prefix probes. For every prefix p of the corpus and coverage sentences, parse `p + T` in the oracle for each token class T. That is about 500 keywords and 35 other classes, plus two-token variants for the lookahead-filtered tokens. Diff "error at T" vs. "end of input" against C#.

Most likely places to diverge:
- Keywords that can also be identifiers in the same position.
- Positions restricted to b_expr or c_expr (15600, 13689, 17555, 17199).
- Merged conflict states.
- Optional tails after type names.
- Error-raising actions that Bison runs as default reductions.

## 2c. Precedence climbing (gram.y 845-923)

| Level | Tokens | Assoc |
|---|---|---|
| 3 | OR | left |
| 4 | AND | left |
| 5 | NOT | right |
| 6 | IS, ISNULL, NOTNULL | nonassoc |
| 7 | < > = <= >= <> | nonassoc |
| 8 | BETWEEN, IN, LIKE, ILIKE, SIMILAR, NOT_LA | nonassoc |
| 9 | ESCAPE | nonassoc |
| 12 | Op, OPERATOR | left |
| 13 | + - | left |
| 14 | * / % | left |
| 15 | ^ | left |
| 16 | AT | left |
| 17 | COLLATE | left |
| 18 | UMINUS | right |
| 21 | TYPECAST | left |

```
ParseA(r, ctx):             // r = precedence of the enclosing rule that ends in an expression; 0 = none
  left = NOT|NOT_LA→ParseA(5) | '+'|'-'→ParseA(18) | qual_Op→ParseA(12)
       | c_expr | DEFAULT | UNIQUE… | row [OVERLAPS row]        // row decided after ')' (15521)
  loop t=Current.ContextualKind; if !Cont(t,mode) break
    if r==0 && ctx.TargetEl && BareLabel(t) && Peek(1)∉Next(t) break   // column alias
    if r==0 && ctx.SubstrArg1 && t==SIMILAR && Peek(1)!=TO break       // 17257
    p=Prec(t); if r>0: p<r→break; p==r→ left:break | nonassoc:error@t | right:continue
    left=Form(t,left)
```

- **Forms with a trailing operand** recurse with the rule's own precedence:
  - binary operators: their own level
  - LIKE/ILIKE/SIMILAR TO: `ParseA(8)`, then optional ESCAPE `ParseA(8)`
  - BETWEEN [A]SYMMETRIC: `ParseB(0)`, AND, `ParseA(8)`
  - IS [NOT] DISTINCT FROM: `ParseA(6)`
  - AT TIME ZONE: `ParseA(16)`
- **Forms ending in a fixed token** keep r and continue the loop: `::`, COLLATE, AT LOCAL, the IS forms, ISNULL, IN(…). The same goes for `op ANY/SOME/ALL` (Op, OPERATOR(), MathOp, [NOT] LIKE/ILIKE), which is decided using the operator token's own precedence.
- **IS JSON tails** (17521-17540): a following WITH or WITHOUT is always taken as the UNIQUE clause, so `CREATE VIEW … WHERE x IS JSON WITH CHECK OPTION` fails at CHECK.
- **b_expr mode** allows only `::`, arithmetic, comparisons, qual_Op, and IS [NOT] DISTINCT FROM / DOCUMENT. It always consumes IS, so `BETWEEN b IS NULL` fails at NULL, not at IS.
- **Next(t), tokens that make t an operator rather than an alias** (target_el 17638-17661):
  - AT: TIME, LOCAL
  - COLLATE: any ColId
  - IS: NULL, NOT, TRUE, FALSE, UNKNOWN, DISTINCT, DOCUMENT, NORMALIZED, NFC/NFD/NFKC/NFKD, JSON
  - IN, OPERATOR: '('
  - SIMILAR: TO
  - BETWEEN: SYMMETRIC, ASYMMETRIC, or a b_expr start
  - LIKE, ILIKE, AND, OR: an a_expr start, or ANY/SOME/ALL

  Consequence: `SELECT 1+2 at FROM t` is an error, but `SELECT -1 at FROM t` is a valid alias.

## 2d. Keyword categories

Store each keyword's category plus a bare-label bit. The name predicates (ColId etc.) must test the filtered token kind, so NOT_LA, WITH_LA and the other filtered tokens are never names: `SELECT nulls first FROM t` fails at "nulls".

Positions where a keyword and a name compete, decided on Current plus Peek(1):
- UNBOUNDED followed by PRECEDING or FOLLOWING (16943, 901).
- An existing window name is never PARTITION, RANGE, ROWS or GROUPS (16822-16833).
- CUBE or ROLLUP followed by '(' is always a grouping set (13771).
- SET is never a relation alias, in all three statements (14248).
- NESTED followed by PATH or a string (14695).
- IF followed by EXISTS.
- VALUES followed by '(' in an INSERT column list (12546).
- `FETCH FIRST ROW|ROWS` followed by ONLY or WITH means no count (13596).
- EXCLUDE followed by '(' or USING.
- Function parameter name vs. type name (8657).
- `OFFSET c_expr ROWS` and the JSON key `c_expr VALUE` (17555): parse a primary first, then continue as an expression if needed.

## 2e. When lexer errors surface

- **When a token is lexed:** core token j is lexed when Bison reads token j.
- **Exception 1:** it is lexed one token earlier if token j−1 is NOT, WITH, WITHOUT, NULLS, FORMAT or a `U&` token (parser.c:138-192).
- **Exception 2:** the string after UESCAPE is lexed two tokens earlier.
- **`U&` escape errors and truncation NOTICEs** fire when the `U&` token is read, after its lookahead token has been lexed.
- **What counts as a read:** consuming a token, or the first Current access at that index. Peek(n≥1) never reads.
- **Order at token k:** lexer diagnostics of k, then action errors reduced with k as lookahead, then the syntax error at k.
- **Checks before the lookahead:** checks in states that need no lookahead run before token k is read. Likely examples: frame_extent, OVERLAPS arity, typed-literal checks after the string, the UNIQUE predicate (confirm each against gram.output).
- **"unterminated /\* comment"** belongs to the next token.

Implementation:
- Keep a `_readHorizon` and flush deferred diagnostics as it advances.
- `CheckBeforeLookahead()` asserts that Current is still unread.
- `parser_yyerror` reports at `token[_readHorizon]`.
- No later diagnostic may sort before the first error.
- Probe every check by placing an unterminated string right after its construct.

## 3. Milestones and walking skeleton

- **M0:**
  - The oracle with `emit_log_hook`, `nodeToString` and a rule trace.
  - The psql splitter.
  - GrammarTools reports: LL(1) conflicts, conflict-state contexts, no-lookahead states, default-reduced error actions.
- **M1:** the lexer, gated on the token stream only.
- **M2, the walking skeleton.**
  - Scope:
    - stmtmulti
    - SELECT, VALUES and TABLE with FROM, joins and subqueries
    - set operations with ORDER BY and LIMIT
    - the full a/b/c_expr including function calls, casts and typed literals
    - the paren procedure from 2a
    - insertSelectOptions and the makeColumnRef checks
    - read-horizon diagnostics and missing-token recovery
    - minimal hand-written nodes
  - Gates:
    - 100% on corpus statements inside that subset, selected by the oracle's rule trace
    - prefix probes and mutation fuzzing
    - `nodeToString` equality for expressions
    - nesting-depth calibration
    - a throughput and allocation benchmark
- **Then:** freeze the generator and tree API, and add statement areas one at a time, each together with its action checks.

### Critical Files for Implementation
- C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\parser\gram.y
- C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\parser\parser.c
- C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\parser\scan.l
- C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\nodes\nodeFuncs.c
- C:\Users\brar\.claude\plans\crystalline-puzzling-crab.md
