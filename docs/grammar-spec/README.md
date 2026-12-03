# Grammar spec: gram.y as recursive descent

**Normative** for the parser (plan: "Detailed designs", "Parser", milestones M2–M8). It specifies, for each of the
**743 nonterminals** of REL_19 `gram.y` at `5c839a2a08b9b87a349be97371fac6c5a2873b10` (REL_19_0), the node mapping, the
recursive-descent decision procedures, `%prec` effects, action checks (message, SQLSTATE, position rule) and tests.

Which source wins:
1. The real PostgreSQL oracle (M0 step 5 onwards). Where it disagrees with a chunk, the oracle wins and the chunk is
   corrected in the same change.
2. [`docs/plan.md`](../plan.md) wins over these files.
3. Within a chunk, the adversarial review wins over the original spec. Every review item has been applied; each
   chunk's "Review items" appendix records where.

**Status of the expectations**: all tests, positions and LALR-state claims come from the planning workflow
`gram19-rd-spec`, whose reviewers re-checked them against a Bison 3.8.2 simulation of the REL_19 tables with a
simplified lexer and approximate positions. **M0 step 6 re-records every test on the real oracle before the docs are
used** (plan, M0).

**Done on 2026-12-03** against PostgreSQL 19.0 (`REL_19_0`): `OracleRunner vectors` recorded all 600 tests into
`tests/Pg.Syntax.Tests/Oracle/vectors.pgo` and compared each expectation with PostgreSQL's answer.
- All 600 outcomes (162 accept, 438 reject) are PostgreSQL's.
- Where a test's reason names the message, the SQLSTATE or the position, they are PostgreSQL's too. The tool reads
  them out of the sentence; in 597 tests it found the message or the position, and the other three were checked by
  hand (two now state their position).
- No test had to be corrected. From now on the recorded answer in `vectors.pgo` is the expectation that tests use;
  the reason text explains it. Run `OracleRunner vectors` again after editing a test.

## Files

| File | Content |
|---|---|
| `chunk-01.md` … `chunk-15.md` | The spec, one slice of gram.y each (in gram.y order). |
| [`reconciliation.md`](reconciliation.md) | Generated: per-chunk counts, the 61 `%prec` uses and the gram.y error sites mapped to entries, completeness checks. |
| [`../../tools/planning/m0_step2.py`](../../tools/planning/m0_step2.py) | `render` produced the verbatim baselines from the planning results; `check` verifies completeness and writes `reconciliation.md`. |

Sources: the 15 spec and 15 review results under
[`../planning/workflows/gram19-rd-spec/`](../planning/workflows/gram19-rd-spec/README.md).

## Reading a chunk

Each chunk has these sections:
- **Nonterminals**: `### \`name\``, its gram.y line and role (statement, clause, option, list, expression, name,
  type, keyword-category, other), then Summary, Node mapping (the proposed syntax-node shape) and FIRST.
- **Decision procedures** (`DP-cc-nn`): the problem, the lookahead needed, the procedure, and examples. A procedure
  may span several nonterminals; its heading names them.
- **Precedence** (`PREC-cc-nn`): a rule, the precedence it gets (via `%prec` or implicitly from its last terminal),
  and the effect on the RD procedure.
- **Action checks** (`CHK-cc-nn`): the exact message and SQLSTATE, the position rule, the condition and the timing
  (whether the check fires before or after the next token is read).
- **Notices and warnings** (`NW-cc-nn`): the NOTICE and WARNING diagnostics raw parsing emits, which the plan
  compares as an ordered list.
- **Tests** (`T-cc-nnn`): `accept` or `reject`, the exact input, and the reason (for a reject, the expected error and
  cursor position).
- **Notes** (`N-cc-nn`) and **Cross-references** to nonterminals of other chunks.
- **Review items**: every item of the chunk's adversarial review, verbatim, with an **Applied** line saying where it
  was applied. Items changed by a review carry `*Corrected by review item R-cc-…*` under their heading (a review of
  another chunk is named with its chunk); items a review added carry `*Source: review item R-cc-…*`. Corrections
  made while writing these docs, rather than by a review, say `*Corrected: … (M0 step 2 …)*` and give their reason.

IDs are stable. Items are never renumbered or deleted; additions get the next free number. Code and tests cite them
(for example a test named after `T-11-031`).

Formatting: SQL, messages and SQLSTATEs are exact code spans. In the surrounding prose, `\`, `*`, `<` and `~` are
backslash-escaped Markdown.

## Implementation markers (citation test)

Every parse method's doc comment starts with `gram.y: <nonterminal>` (plan: "Parser", Citations). The citation test
fails unless each of the 743 nonterminals is cited by a parse method or marked here. A nonterminal that no method
cites gets one line in its chunk entry, added when the procedure is written (M2–M8):
- `- **Implementation:** inlined into <Type.Method>`, or
- `- **Implementation:** unused (<reason>)`.

This marker format is introduced here to implement the plan's rule (P).

## Counting reconciliation

The plan's planning totals and gram.y's own counts differ in places. [`reconciliation.md`](reconciliation.md)
checks them against gram.y at the pinned commit:

- **Nonterminals**: 743 in gram.y and 743 in the chunks, each in exactly one chunk, with matching line numbers.
- **`%prec`**: gram.y's rules contain **59** live `%prec` uses. The string occurs 63 times: once in a comment in the declarations,
  and three times inside comments in the rules section (15213 in prose; 15676 and 15695 in commented-out SQL/JSON
  alternatives). The plan's planning figure of 61 counted those two commented-out lines. The chunks have **74**
  precedence entries, because they are counted differently: one entry may cover several `%prec` lines (for example
  the `IS` family), and entries also record implicit precedence (a rule without `%prec` takes its last terminal's)
  and tokens whose precedence matters outside their chunk. Every live `%prec` use is cited by an entry.
- **Error sites**: the plan's "96 error sites (89 `ereport(ERROR)` plus 7 `parser_yyerror`)" counts textual
  occurrences. Of the 7 `parser_yyerror` occurrences, one is its `#define` (gram.y 150) and one is `base_yyerror`
  (19000), the generic syntax error. That leaves **94 check sites**: 89 `ereport(ERROR)` and 5 `parser_yyerror`
  calls (6189 "duplicate trigger events specified"; `makeColumnRef` 19073, `check_qualified_name` 19211,
  `check_func_name` 19228, `check_indirection` 19248, all "improper use of \"\*\"" or "syntax error"). The chunks
  count action checks per production that reaches a site (helpers such as `check_qualified_name` are reached from
  many productions), so there are more checks than sites. Every site is matched by at least one check.
- **NOTICE/WARNING sites**: four `ereport(WARNING)`, all "GLOBAL is deprecated in temporary table creation"
  (`OptTemp` 3835/3842, `OptTempTableName` 13432/13440), and no `ereport(NOTICE)`. The lexer's NOTICE 42622
  (identifier truncation) is specified in [`../design/lexer.md`](../design/lexer.md). Every site is cited by an
  `NW` entry.
- **Tests**: 450 from the specs plus 150 from the reviews. No review found a wrong test expectation or a missing
  nonterminal.
- **Decision procedures**: 380 from the specs, 23 added by the reviews and 1 added while applying a review
  (DP-09-26), so 404. The 22 refuted procedures were corrected in place.

## Cross-cutting rules

Rules that hold across chunks. The plan's "Grammar spec results" section lists the lessons from planning; the
reviews added the following. Each chunk applies them to its own procedures.

### Vocabulary: "reads", "fetches", "lexes", "peeks"

In the chunks these words describe **Bison's read horizon**: which token Bison has read when it runs a check or raises
an error. They do not prescribe when the C# lexer runs. The lexer is eager, and every diagnostic carries an ordering
key whose `RaiseIndex` is the core token Bison was reading (plan: "Diagnostics and error ordering"). So "the check
fires before the next token is lexed" means its diagnostic is ordered before any lexer error in the next token, and
"lex lazily" or "fetch a token exactly when the Bison state is not consistent" means "order diagnostics as if". The
plan's rule stands: no decision may depend on a token Bison has not read, while peeking itself is harmless.

### Read horizon and the order of diagnostics

1. **Consistent states.** Bison fetches a token exactly when its state is not consistent. A check reduced in a
   consistent state is ordered before any lexer error in the next token; a check whose reduction needs a lookahead
   comes after a lexer error in it (the plan's `LastShifted` vs `Lookahead` trigger policy). Consistency can depend
   on an optional trailing clause: CREATE PUBLICATION with `WITH (...)` runs its checks first, without it the lexer
   error wins. (R-01-OC-1, R-01-OC-2, R-01-OC-6, R-01-MDP-2, R-09-OC-3, R-10-OC-3)
2. **The filter extends the horizon.** `base_yylex` reads one extra token after NOT, NULLS_P, WITH, WITHOUT and
   FORMAT, and after UIDENT/USCONST (the UESCAPE probe). When a construct ends in such a token (role names `format`,
   `nulls` or `without`, `U&"none"`, `ENCODING U&"x"`), a lexer error in the following token comes before a check that
   otherwise fires "before the next token". With a UESCAPE clause the token after the clause is not lexed, so the
   check wins. Errors from filtering the U& token itself always come first. (R-02-OC-3, R-04-OC-2, R-05-OC-5,
   R-06-XT-9, R-14-OC-7, R-15-OC-3)
3. **A Typename at the end of a construct** needs the next token before it reduces, unless the type ends in `%TYPE`
   or `ARRAY [ Iconst ]`. (R-06-OC-4)
4. **Default reductions run on any token.** Checks at default reductions (`qualified_name`, `func_name`) fire on any
   following token, even one that is a syntax error, and so pre-empt that error (`CLUSTER VERBOSE a.b.c.d ON t`).
   (R-10-OC-6, R-12-OC-6)
5. **Inner checks first.** A statement-level check never sees input that an inner check (`check_qualified_name`, too
   many dots) already rejected; positions are documented only for inputs that can reach it. (R-09-OC-2)
6. **Raw-parse modes**: a mode construct's end-of-construct checks run before EOF is validated. (R-01-REF-4)
7. **Decisions stay within the horizon**: consult a further token only when Bison would read it
   (`func_alias_clause` looks at t2 only when t1 is a ColId). (R-12-REF-1; plan)

### Following Bison's actual decisions

8. **Use the state's real actions, not FIRST sets**: its `$default` reduction and its exact (LALR-merged) shift and
   reduce lookahead sets. Run an action check only on a construct Bison actually completes. (R-07-REF-1)
9. **No universal `$default`.** Some states fail at once on an unexpected token; others pick their reduction per
   token. Conversely, a "KEYWORD ." state default-reduces on every token it does not shift, so "reduces only when the
   next token is X" is wrong. Check consistency state by state, not as a range. (R-01-OC-4, R-05-OC-2, R-05-OC-9)
10. **Commit on one token.** Where Bison commits on one token, enter the construct on that token and check the
    required follower inside it; a two-token entry test moves the error one token early. (R-07-OC-1)
11. **"No follower is a ColId" fails for statement bodies**: INSERT, UPDATE, DELETE_P and MERGE are unreserved, and
    VALUES is a col_name keyword. (R-11-OC-2)
12. **Bare-label absorption.** A statement ends where its own grammar ends: target lists take bare-label keywords
    (SELECT, END, BEGIN, VALUES, TABLE) as aliases, so `SELECT 1 SELECT 2` errors at `2` and
    `BEGIN ATOMIC SELECT 1 END` errors at end of input. In merged label/operator states the default action is the
    operator reading, so garbage after a bare-label keyword errors on the operator path, at the same position.
    (R-01-REF-1, R-01-REF-2, R-15-OC-9; plan)
13. **Greedy constructs take WITH**: after IS [NOT] JSON (WITH UNIQUE) and FETCH FIRST|NEXT [n] ROW|ROWS
    (WITH TIES), a following WITH clause loses its WITH. (R-09-OC-4)
14. **Embedded expressions pre-empt enclosing checks.** Once an embedded a_expr fails, a token Bison shifts as its
    continuation pre-empts the enclosing construct's checks; those win only when the next token cannot continue a
    complete a_expr. b_expr consumes every operator it has, and the error lands on the next token (`=` then ANY, IS
    then NULL). (R-03-OC-1, R-13-REF-1, R-14-REF-2; plan)

### Operators and precedence

15. **Non-associativity**: `%nonassoc` errors arise only after the complete right operand of an infix operator (a rule
    ending in an a_expr operand). IN lists, quantified forms and postfix IS forms (such as IS [NOT] DOCUMENT) clear
    the state; ESCAPE variants keep LIKE's level. (R-03-REF-2, R-03-OC-4, R-14-OC-2, R-14-REF-1, R-15-REF-1)
16. **`OPERATOR (`** is the operator syntax only where `qual_Op` or `qual_all_Op` can start; in c_expr-only and
    `func_expr_windowless` positions `operator(...)` is an ordinary call. After SETOF, a type named operator with
    typmods is reachable. (R-14-OC-3, R-05-OC-3)
17. **Sign vs operator**: where `+`/`-` compete with MathOp/all_Op, decide on whether the next token is ICONST/FCONST
    before entering NumericOnly. (R-04-OC-5)

### Names and keywords

18. **Filtered tokens are never names**: NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA and FORMAT_LA never count as ColId,
    ColLabel, NonReservedWord or type_function_name (`format json`, `nulls first`, `without time`;
    `FETCH nulls first` errors at nulls). Nonterminals differ in whether they take WITH_LA: `opt_definition` takes
    only a plain WITH, CREATE DATABASE's `opt_with` takes WITH_LA. (R-03-OC-3, R-06-OC-5, R-09-OC-8; plan)
19. **Clause-like unreserved keywords are names where a ColId can follow**: after an index or partition element
    head, FILTER, OVER, WITHIN, IGNORE and RESPECT (and NULLS not before FIRST/LAST) become the operator class name.
    (R-04-REF-1)
20. **Type-name contexts**: a col_name keyword is valid only through its own type production; `.` starts attrs and
    `[` array bounds. In c_expr, col_name keywords without a `(` form fail at `(`. (R-15-REF-5, R-14-OC-6; plan)
21. **Name checks compare normalized values** (`public`, `none`), not source text. (R-08-OC-3)
22. **Truncation**: quoted and U& identifiers are truncated to 63 bytes too (NOTICE 42622 first; messages show the
    truncated value); only downcasing is skipped, and it affects ASCII letters only. (R-04-OC-6, R-05-OC-6, R-15-OC-7)
23. **Error text after UESCAPE**: "at or near" covers the whole `U&"x" UESCAPE '!'` span, positioned at U&, for
    syntax errors and `parser_yyerror` calls alike. (R-05-OC-7; plan)

### Context and node shapes

24. **Viable sets depend on context after shared prefixes**: pass a context flag rather than assume free
    combination. Examples: CREATE TABLE in `stmt`, `schema_stmt` or `ExplainableStmt`; OR REPLACE with OptTemp only
    before VIEW or RECURSIVE; CREATE SCHEMA element prefixes; RENAME tails per object kind. The GLOBAL WARNING is
    emitted on every path, right after TEMP/TEMPORARY. (R-01-REF-3, R-02-MDP-2, R-02-OC-4, R-03-MDP-1, R-03-OC-2,
    R-03-REF-1, R-10-REF-1)
25. **Shared clause routines** must not assume one statement context: MERGE reuses `insert_column_list`,
    `override_kind`, `set_clause_list` and `returning_clause`; ALTER … ALL IN TABLESPACE reuses `opt_nowait`.
    (R-10-OC-7)
26. **Node shapes**: every grammatical alternative fits the tree in source order, including alternatives whose
    action always raises. That needs source-order slots, a closed wrapper where a slot is either a node or a token,
    optional slots, and a sign token for NumericOnly. A reused nonterminal gets a shared node; keys limited to
    `func_expr_windowless` use the shared expression type, restricted at parse time; VARIADIC is an optional keyword
    on the last function argument. These are node-mapping proposals (P) until the M2 API review. (R-02-OC-5,
    R-04-OC-4, R-07-OC-2, R-07-OC-4, R-09-OC-7, R-13-OC-8)

    **Option lists follow the plan's versioning policy**: a DefElem-style option-list element is one generic node
    kind (keyword tokens plus an optional value), never per-option subtypes, so that back-patched options stay
    non-breaking within a major. Some node mappings name per-option subtypes (role, identity-column, COPY legacy,
    sequence, extension, default-privileges, function, DO and XMLTABLE column options); there the names describe
    the alternatives to recognize, and each such entry carries a "Plan alignment" marker. For function and DO
    options the plan's M6 fixes the shape: an ordered option list that keeps duplicates, with the LANGUAGE name and
    the AS strings kept as raw tokens. (Plan: "Syntax tree, v1", versioning policy; M6.)

### Positions and SQLSTATEs

27. **exprLocation specifics**: a FuncCall is at the leftmost of its own location and its first argument with a
    location (so `x AT TIME ZONE z` is at AT, and a SubLink with a test expression points at that expression);
    a CollateClause uses its argument only; raw JSON function nodes and A_Indirection are -1, and a list skips to its
    next member with a location; doNegate moves a constant's location to the `-`. (R-11-OC-1, R-13-OC-1, R-13-OC-2,
    R-13-OC-4, R-13-OC-5)
28. **`ereport(WARNING)` without an errcode has SQLSTATE 01000.** (R-10-OC-8)

## Open points for the oracle (M0 step 6)

Places where two sources disagreed, or where an expectation was written in M0 step 2 rather than by a review. The
oracle decides; the affected entries say so.

**Decided by the oracle on 2026-12-03** (PostgreSQL 19.0, `REL_19_0`). The first three points were asked directly;
in each the chunks are right as they stand:

- **`SET SESSION CHARACTERISTICS`**: R-15-REF-2 says CHARACTERISTICS after SET SESSION commits to
  SESSION CHARACTERISTICS AS TRANSACTION, while DP-01-11 and T-01-018 accept `SET SESSION CHARACTERISTICS TO 'x'`
  (state 1418). DP-15-04 applies the review only when AS follows.
  - Oracle: `SET SESSION CHARACTERISTICS TO 'x'` and `SET SESSION CHARACTERISTICS = 1` are accepted;
    `SET SESSION CHARACTERISTICS AS x` is a syntax error at `x` (position 32). DP-01-11, T-01-018 and DP-15-04 hold.
- **CTAS after `(`**: R-10-REF-1's parenthetical "')' … means CTAS" contradicts DP-03-03 and DP-04-01, where `'(' ')'`
  is the empty element list and `CREATE TABLE t () AS SELECT 1` errors at AS. DP-10-16 applies the review without
  the `')'` part.
  - Oracle: `CREATE TABLE t () AS SELECT 1` is a syntax error at `AS` (position 19); `CREATE TABLE t (a) AS SELECT 1`
    is CREATE TABLE AS; `CREATE TABLE t () WITH (fillfactor=10)` is accepted. DP-03-03, DP-04-01 and DP-10-16 hold.
- **DOUBLE PRECISION in `func_arg`**: DP-07-13's step 2 handles `DOUBLE_P PRECISION`, which R-07-REF-1's fixed
  procedure missed (it contradicted the review's own example).
  - Oracle: `f(double precision)`, `f(IN double precision)`, `f(double double precision)` (a parameter named
    `double`) and `f(double int)` are all accepted in CREATE FUNCTION. DP-07-13 holds.

The two remaining points are about wording, not about behaviour:

- **State-rationale wording** in DP-04-01, DP-04-02, DP-04-04, DP-04-06 and DP-06-24 ("reduce … on X") is of the
  kind R-05-OC-9 corrects but was not flagged by a review; the procedures give the same results either way (rule 9).
- **Lazy-lexing wording**: some entries (for example DP-12-06, DP-12-19, N-10-02, N-12-04, N-15-06, DP-15-07) say
  "lex lazily", "must not peek" or "must not be lexed". Read them as the observable rule of the vocabulary section
  above; the plan's eager lexer with RaiseIndex ordering stays.
