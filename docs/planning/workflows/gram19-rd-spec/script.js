export const meta = {
  name: 'gram19-rd-spec',
  description: 'Per-chunk recursive-descent porting spec of PostgreSQL 19 gram.y, adversarially verified',
  whenToUse: 'Planning a hand-written RD port of PostgreSQL gram.y',
  phases: [
    { title: 'Spec', detail: 'one agent per gram.y chunk: nonterminals, decision points, precedence, action checks, tests' },
    { title: 'Verify', detail: 'adversarial reviewer per chunk: counterexamples, omissions, wrong expectations' },
  ],
}

const REPO = 'C:\\Users\\brar\\dev\\PostgreSQL.Parser\\refs\\postgresql'
const SHOW = `git -C "${REPO}" show origin/REL_19_STABLE:src/backend/parser/gram.y`

const CONTEXT = `PROJECT CONTEXT (read carefully):
We are planning a hand-written recursive-descent (RD) parser in C# 15/.NET 11 for PostgreSQL 19 SQL that must be 100% syntax-compatible with PostgreSQL REL_19_STABLE raw_parser().
Specification sources (all read-only; never modify files): gram.y of REL_19_STABLE (view with: ${SHOW} | sed -n 'A,Bp'), and in the working tree ${REPO}\\src\\backend\\parser\\scan.l (lexer), parser.c (base_yylex lookahead filter), ${REPO}\\src\\backend\\nodes\\nodeFuncs.c (exprLocation). The REL_19 grammar differs from the working tree gram.y only in master's JSON_TABLE PLAN clause, so ALWAYS use the git show command for gram.y line numbers.
Facts: Bison LALR(1) with %expect 0 and default reductions. The token filter (parser.c base_yylex) rewrites: NOT->NOT_LA before BETWEEN/IN/LIKE/ILIKE/SIMILAR; NULLS->NULLS_LA before FIRST/LAST; WITH->WITH_LA before TIME/ORDINALITY; WITHOUT->WITHOUT_LA before TIME; FORMAT->FORMAT_LA before JSON; UIDENT/USCONST (+ optional UESCAPE 'c') become IDENT/SCONST. The RD parser sees these filtered token kinds too.
Keyword categories: ColId = IDENT|unreserved|col_name; type_function_name = IDENT|unreserved|type_func_name; NonReservedWord = IDENT|unreserved|col_name|type_func_name; ColLabel = IDENT|all keywords; BareColLabel = IDENT|bare_label_keyword (all keywords except 41: ARRAY AS CHAR CHARACTER CREATE DAY EXCEPT FETCH FILTER FOR FROM GRANT GROUP HAVING HOUR IGNORE INTERSECT INTO ISNULL LIMIT MINUTE MONTH NOTNULL OFFSET ON ORDER OVER OVERLAPS PRECISION RESPECT RETURNING SECOND TO UNION VARYING WHERE WINDOW WITH WITHIN WITHOUT YEAR).
Expressions (a_expr/b_expr/c_expr) will be parsed by precedence climbing reproducing Bison's %left/%right/%nonassoc/%prec resolution exactly (precedence declarations near the top of gram.y, before the first %%).
The syntax tree is a full-fidelity, typed, immutable CST (Roslyn style): every token belongs to exactly one node; category base classes (ExpressionSyntax, StatementSyntax, TableReferenceSyntax, TypeNameSyntax, ...) are C# closed classes; lists are SyntaxList<T>/SeparatedSyntaxList<T>; optional tokens are absent tokens.
Error behaviour: Roslyn-style recovery, but the FIRST diagnostic must equal PostgreSQL's error exactly (message, SQLSTATE, cursor position). Bison reports a syntax error at the first token where the input stops being a viable prefix: message 'syntax error at or near "<token text>"' or 'syntax error at end of input'. Errors raised inside grammar actions/helpers (ereport/parser_yyerror) must be reproduced: parser_errposition(@n) = start of the first token of RHS symbol n; parser_yyerror(msg) inside an action reports '<msg> at or near "<lookahead token>"' at the current lookahead token, i.e. the token after the reduced construct (or 'at end of input'); exprLocation() follows nodeFuncs.c (e.g. A_Expr = leftmost of operator and left operand; parentheses have no location).`

const SPEC_SCHEMA = {
  type: 'object',
  properties: {
    nonterminals: { type: 'array', items: { type: 'object', properties: {
      name: { type: 'string' }, line: { type: 'integer' }, role: { type: 'string' }, summary: { type: 'string' },
      proposedSyntax: { type: 'string' }, first: { type: 'string' } },
      required: ['name', 'line', 'role', 'summary', 'proposedSyntax', 'first'] } },
    decisionPoints: { type: 'array', items: { type: 'object', properties: {
      nonterminal: { type: 'string' }, line: { type: 'integer' }, problem: { type: 'string' }, procedure: { type: 'string' },
      lookahead: { type: 'string' }, examples: { type: 'array', items: { type: 'string' } } },
      required: ['nonterminal', 'line', 'problem', 'procedure', 'lookahead', 'examples'] } },
    precedenceUses: { type: 'array', items: { type: 'object', properties: {
      line: { type: 'integer' }, rule: { type: 'string' }, prec: { type: 'string' }, effect: { type: 'string' } },
      required: ['line', 'rule', 'prec', 'effect'] } },
    actionChecks: { type: 'array', items: { type: 'object', properties: {
      line: { type: 'integer' }, nonterminal: { type: 'string' }, message: { type: 'string' }, sqlstate: { type: 'string' },
      position: { type: 'string' }, hint: { type: 'string' }, condition: { type: 'string' } },
      required: ['line', 'nonterminal', 'message', 'sqlstate', 'position', 'condition'] } },
    notices: { type: 'array', items: { type: 'object', properties: {
      line: { type: 'integer' }, message: { type: 'string' }, level: { type: 'string' } }, required: ['message', 'level'] } },
    crossRefs: { type: 'array', items: { type: 'string' } },
    tests: { type: 'array', items: { type: 'object', properties: {
      sql: { type: 'string' }, expect: { type: 'string', enum: ['accept', 'reject'] }, reason: { type: 'string' } },
      required: ['sql', 'expect', 'reason'] } },
    notes: { type: 'array', items: { type: 'string' } },
  },
  required: ['nonterminals', 'decisionPoints', 'precedenceUses', 'actionChecks', 'notices', 'crossRefs', 'tests', 'notes'],
}

const REVIEW_SCHEMA = {
  type: 'object',
  properties: {
    missingNonterminals: { type: 'array', items: { type: 'string' } },
    refutedDecisionPoints: { type: 'array', items: { type: 'object', properties: {
      nonterminal: { type: 'string' }, counterexample: { type: 'string' }, why: { type: 'string' }, fixedProcedure: { type: 'string' } },
      required: ['nonterminal', 'counterexample', 'why', 'fixedProcedure'] } },
    missingDecisionPoints: { type: 'array', items: { type: 'object', properties: {
      nonterminal: { type: 'string' }, line: { type: 'integer' }, problem: { type: 'string' }, procedure: { type: 'string' } },
      required: ['nonterminal', 'problem', 'procedure'] } },
    missingActionChecks: { type: 'array', items: { type: 'object', properties: {
      line: { type: 'integer' }, nonterminal: { type: 'string' }, message: { type: 'string' }, sqlstate: { type: 'string' },
      position: { type: 'string' }, condition: { type: 'string' } },
      required: ['nonterminal', 'message', 'position', 'condition'] } },
    wrongTests: { type: 'array', items: { type: 'object', properties: {
      sql: { type: 'string' }, correctExpect: { type: 'string' }, why: { type: 'string' } },
      required: ['sql', 'correctExpect', 'why'] } },
    extraTests: { type: 'array', items: { type: 'object', properties: {
      sql: { type: 'string' }, expect: { type: 'string', enum: ['accept', 'reject'] }, reason: { type: 'string' } },
      required: ['sql', 'expect', 'reason'] } },
    otherCorrections: { type: 'array', items: { type: 'string' } },
    verdict: { type: 'string' },
  },
  required: ['missingNonterminals', 'refutedDecisionPoints', 'missingDecisionPoints', 'missingActionChecks', 'wrongTests', 'extraTests', 'otherCorrections', 'verdict'],
}

function specPrompt(c) {
  return `${CONTEXT}

TASK: Produce the RD porting specification for chunk ${c.id} of REL_19 gram.y, lines ${c.start}-${c.end}.
Read the chunk with Bash: ${SHOW} | sed -n '${c.start},${c.end}p'   (read in pieces of ~400 lines; read every line).
For nonterminals referenced here but defined elsewhere, look them up in the full file (e.g. ${SHOW} | grep -n '^name:').
Nonterminals defined in this chunk — EVERY one must appear in your output: ${c.names.join(', ')}

Produce (keep text fields short and precise, cite REL_19 line numbers):
1. nonterminals: for every nonterminal above: name, line, role (statement|clause|list|option|expression|name|type|keyword-category|other), summary (<=25 words), proposedSyntax (C# CST node class name(s) to represent it, e.g. 'CreateTableStatementSyntax', or 'token' if it is a single token, 'inline in <Parent>' if it should not be its own node, 'SeparatedSyntaxList<X>' / 'SyntaxList<X>' for lists), first (leading tokens / FIRST set summary).
2. decisionPoints: every place where an RD parser cannot choose between alternatives (of one nonterminal, or between optional/sibling elements of a parent rule) by the current token alone: shared prefixes where Bison defers the decision, keywords that can also be identifiers (category rules), %prec-resolved conflicts, optional elements followed by something that can also start them, empty alternatives, lists whose terminator can start an element. For each give an exact RD procedure (tests on filtered token kinds and keyword categories, k-token lookahead, matching-paren scan, or speculation) that accepts EXACTLY the same language as Bison AND reports the first syntax error at the same token; plus lookahead needed and 1-3 example inputs.
3. precedenceUses: every %prec in this chunk and every conflict here that is resolved by token precedence, with its effect on parsing.
4. actionChecks: EVERY ereport(ERROR ...), parser_yyerror(...), and call to an error-raising helper (makeColumnRef, check_qualified_name, check_func_name, check_indirection, insertSelectOptions, processCASbits, SplitColQualList, makeRangeVarFromAnyName, makeRangeVarFromQualifiedName, mergeTableFuncParameters, makeOrderedSetArgs, parsePartitionStrategy, preprocess_pub_all_objtype_list, preprocess_pubobj_list, makeRecursiveViewSelect, etc.; the helpers are defined after the second %% near line 19000) in this chunk's actions: exact message text/format, sqlstate (errcode; parser_yyerror => 42601 syntax error), position rule (@n / exprLocation(x) / lookahead token / none), hint if any, triggering condition.
5. notices: WARNING/NOTICE-level ereports.
6. crossRefs: nonterminals used here but defined in other chunks.
7. tests: 12-30 complete SQL statements (no trailing semicolon) exercising this chunk's decision points, quirks and action checks, both accepted and rejected, with the outcome you expect from careful reading (they will be verified against real PostgreSQL 19 later).
8. notes: anything else an implementer must know (surprising acceptances/rejections, ordering of optional clauses, interactions with the lookahead filter).
Read-only: do not create or modify any files.`
}

function reviewPrompt(c, spec) {
  return `${CONTEXT}

TASK: You are an adversarial reviewer of the RD porting specification for chunk ${c.id} (REL_19 gram.y lines ${c.start}-${c.end}).
Read the chunk yourself: ${SHOW} | sed -n '${c.start},${c.end}p'  (and the rest of the grammar as needed).
Expected nonterminals in this chunk: ${c.names.join(', ')}

SPECIFICATION UNDER REVIEW (JSON):
${JSON.stringify(spec)}

Find what is wrong or missing — be rigorous and concrete, do not pad with speculation:
1. missingNonterminals: expected names absent from the spec.
2. refutedDecisionPoints: for each decision procedure, try hard to construct an input where the procedure would accept/reject differently than Bison, or report the first syntax error at a different token. Give the counterexample, why, and a corrected procedure. Only list genuine refutations.
3. missingDecisionPoints: decision points the spec overlooked (with a procedure).
4. missingActionChecks: grep the chunk for ereport, errmsg, parser_yyerror and error-raising helper calls and compare with the spec.
5. wrongTests: tests whose expected outcome is wrong per the grammar (consider precedence resolution, the lookahead filter, keyword categories and action checks).
6. extraTests: up to 10 additional high-value tests.
7. otherCorrections: other factual errors in the spec (wrong lines, wrong sqlstate, wrong position rule, wrong node design).
verdict: one sentence on the spec's reliability.
Read-only: do not create or modify any files.`
}

const chunks = args.chunks
log(`Specifying ${chunks.length} chunks covering ${chunks.reduce((a, c) => a + c.names.length, 0)} nonterminals`)

const results = await pipeline(chunks,
  (c) => agent(specPrompt(c), { label: `spec ${c.id}: ${c.names[0]}…`, phase: 'Spec', schema: SPEC_SCHEMA }),
  (spec, c) => spec
    ? agent(reviewPrompt(c, spec), { label: `verify ${c.id}: ${c.names[0]}…`, phase: 'Verify', schema: REVIEW_SCHEMA })
        .then(review => ({ chunk: c.id, spec, review }))
    : { chunk: c.id, spec: null, review: null }
)

const summary = []
const refuted = []
const missingChecks = []
const uncovered = []
for (let i = 0; i < chunks.length; i++) {
  const c = chunks[i]
  const r = results[i]
  if (!r || !r.spec) { summary.push({ chunk: c.id, failed: true }); uncovered.push(...c.names); continue }
  const got = new Set(r.spec.nonterminals.map(n => n.name))
  const missing = c.names.filter(n => !got.has(n))
  uncovered.push(...missing)
  const rv = r.review
  summary.push({
    chunk: c.id, range: `${c.start}-${c.end}`,
    nonterminals: r.spec.nonterminals.length, missing,
    decisionPoints: r.spec.decisionPoints.length, precedenceUses: r.spec.precedenceUses.length,
    actionChecks: r.spec.actionChecks.length, tests: r.spec.tests.length,
    review: rv ? {
      refuted: rv.refutedDecisionPoints.length, missingDecisionPoints: rv.missingDecisionPoints.length,
      missingActionChecks: rv.missingActionChecks.length, wrongTests: rv.wrongTests.length,
      extraTests: rv.extraTests.length, verdict: rv.verdict,
    } : null,
  })
  if (rv) {
    for (const d of rv.refutedDecisionPoints) refuted.push({ chunk: c.id, nonterminal: d.nonterminal, counterexample: d.counterexample, fixedProcedure: d.fixedProcedure })
    for (const m of rv.missingActionChecks) missingChecks.push({ chunk: c.id, nonterminal: m.nonterminal, message: m.message })
  }
}
if (uncovered.length) log(`WARNING: nonterminals not covered by any spec: ${uncovered.join(', ')}`)
return { summary, uncovered, refuted, missingChecks }
