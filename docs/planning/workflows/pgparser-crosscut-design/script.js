export const meta = {
  name: 'pgparser-crosscut-design',
  description: 'Cross-cutting design specs (lexer, tree/recovery/perf, oracle/test harness) with adversarial review',
  whenToUse: 'Planning the PostgreSQL C# parser architecture',
  phases: [
    { title: 'Design', detail: 'one designer per cross-cutting topic' },
    { title: 'Review', detail: 'adversarial reviewer per design' },
  ],
}

const ROOT = 'C:\\Users\\brar\\dev\\PostgreSQL.Parser'
const PG = `${ROOT}\\refs\\postgresql`
const RS = `${ROOT}\\refs\\roslyn`
const PLAN = 'C:\\Users\\brar\\.claude\\plans\\crystalline-puzzling-crab.md'

const CONTEXT = `PROJECT CONTEXT: We are planning a hand-written recursive-descent parser in C# 15 / .NET 11 (SDK 11.0.100-rc.1; C# 15 is the default LangVersion: union types, closed classes, collection-expression with(...) args, extension indexers, labeled break/continue) for PostgreSQL 19 SQL, 100% syntax-compatible with PostgreSQL REL_19_STABLE raw_parser(): same accept/reject, and the FIRST diagnostic equals PostgreSQL's (message, SQLSTATE, cursor position, hint). Full-fidelity typed immutable syntax tree (Roslyn style) with Roslyn-style error recovery (missing tokens, skipped tokens, multiple diagnostics, always a complete tree). Extremely stable (no stack overflow, no exception escapes, linear time) and high-performance. PL/pgSQL is a later phase. The current draft plan is at ${PLAN} — read it first.
References (read-only): PostgreSQL source ${PG} (working tree is master; for REL_19 files use: git -C "${PG}" show origin/REL_19_STABLE:<path>; scan.l, parser.c, scansup.c, kwlist.h and psqlscan.l are identical between REL_19 and master); Roslyn ${RS} (src/Compilers/CSharp/Portable/Parser/*, src/Compilers/Core/Portable/Syntax/*). Environment: Windows 11 with Git Bash; WSL Ubuntu-26.04 with bison 3.8.2, flex 2.6.4, gcc 15, make, perl, pkg-config, readline/zlib/ICU dev headers; 32 cores. Never modify any file — this is read-only design work; return your design as your final answer.`

const DESIGN_SCHEMA = {
  type: 'object',
  properties: {
    title: { type: 'string' },
    design: { type: 'string', description: 'The complete design/specification in Markdown' },
    risks: { type: 'array', items: { type: 'string' } },
    testVectors: { type: 'array', items: { type: 'object', properties: {
      input: { type: 'string' }, expected: { type: 'string' } }, required: ['input', 'expected'] } },
    planChanges: { type: 'array', items: { type: 'string' }, description: 'Concrete changes recommended for the plan' },
  },
  required: ['title', 'design', 'risks', 'testVectors', 'planChanges'],
}

const REVIEW_SCHEMA = {
  type: 'object',
  properties: {
    defects: { type: 'array', items: { type: 'object', properties: {
      severity: { type: 'string', enum: ['critical', 'major', 'minor'] }, issue: { type: 'string' },
      counterexample: { type: 'string' }, fix: { type: 'string' } }, required: ['severity', 'issue', 'fix'] } },
    wrongTestVectors: { type: 'array', items: { type: 'object', properties: {
      input: { type: 'string' }, correctExpected: { type: 'string' }, why: { type: 'string' } }, required: ['input', 'correctExpected', 'why'] } },
    missing: { type: 'array', items: { type: 'string' } },
    planChanges: { type: 'array', items: { type: 'string' } },
    verdict: { type: 'string' },
  },
  required: ['defects', 'wrongTestVectors', 'missing', 'planChanges', 'verdict'],
}

const TOPICS = [
  {
    key: 'lexer',
    design: `TOPIC: Exact specification of a hand-written C# lexer equivalent to PostgreSQL's scan.l (${PG}\\src\\backend\\parser\\scan.l), the base_yylex lookahead filter and UESCAPE handling (${PG}\\src\\backend\\parser\\parser.c), identifier downcasing/truncation (${PG}\\src\\backend\\parser\\scansup.c), keyword lookup (${PG}\\src\\include\\parser\\kwlist.h, ${PG}\\src\\common\\keywords.c, kwlookup.c). Input is a .NET UTF-16 string; PostgreSQL works on UTF-8 bytes (bytes \\200-\\377 are identifier characters => every char >= U+0080 is an identifier char; error cursor positions are 1-based code-point indexes).
Deliver: (1) token kinds; (2) a first-character dispatch table where each entry gives the exact longest-match/first-rule decision procedure flex would apply (cover: whitespace and -- comments, nested /* */ comments incl. xcstart absorbing op_chars, operators incl. the embedded /* and -- cut, trailing +/- stripping rule and the self-char / => >= <= <> != re-mapping, '::' ':=' '..' etc., all numeric forms incl. underscores, 0x/0o/0b, *fail rules, numericfail, real/realfail, integer/numeric/real/param junk, int32 overflow -> FCONST, '$' forms (params, dollar quotes incl. tag mismatch handling and dolqfailed), all string forms ('' xq, E'' xe with every escape kind incl. octal/hex/unicode/surrogates and backslash_quote, U&'' xus, B'' xb, X'' xh, N'' -> NCHAR keyword + string), string continuation across newlines (xqs/quotecontinue incl. comments), quoted identifiers incl. U&"" and zero-length errors, u&/U& fallback, the {other} rule, NUL characters); (3) every error: exact message, SQLSTATE, cursor position rule and the 'at or near' text PostgreSQL prints (note flex NUL-terminates the current token so 'at or near' prints the current token text; for EOF-state errors the text runs to end of input); (4) value decoding rules (identifier normalization and NAMEDATALEN truncation NOTICE, string unescaping incl. UTF-8 validation of E'' escapes 'invalid byte sequence for encoding "UTF8"', integer parsing semantics of pg_strtoint32_safe); (5) the lookahead filter and UESCAPE processing incl. check_uescapechar and str_udeescape errors and their positions; (6) when deferred lexer errors must surface relative to parser errors so the FIRST diagnostic matches PostgreSQL (Bison reads a lookahead only when needed; base_yylex reads one extra token after NOT/WITH/WITHOUT/NULLS/FORMAT/UIDENT/USCONST); (7) a performant C# implementation outline (span-based, SearchValues, zero allocations per token, eager tokenization into a struct array) using C# 15 idioms where natural; (8) at least 80 test vectors: input -> exact token sequence (kind + text) or exact error (message + position).`,
    review: 'You are an adversarial reviewer of a lexer specification that claims to be exactly equivalent to PostgreSQL scan.l + parser.c base_yylex. Read scan.l, parser.c and scansup.c yourself. For every rule in the spec try to construct inputs where the specified procedure differs from flex longest-match/first-rule semantics or from the C code (token boundaries, kinds, errors, messages, positions, at-or-near text, error ordering). Check every test vector carefully.',
  },
  {
    key: 'tree',
    design: `TOPIC: Detailed architecture of the syntax tree, parser infrastructure, error recovery, stability and performance.
Deliver: (1) concrete type design: TokenData struct layout, SyntaxTree, SyntaxToken (readonly struct) API, trivia (lazy re-scan of gaps; leading/trailing split; nested comments; skipped-token trivia), missing tokens (side table, negative indices) and skipped tokens, SyntaxNode base (fields: tree, parent, first/last token, kind), list types, SyntaxNodeOrToken as a C# 15 custom [Union] struct with the non-boxing access pattern, closed category bases; (2) the source generator contract: how a node is declared with C# partial properties + an attribute, what is generated (fields, constructor with parent wiring and first/last token computation, property bodies, ordered child enumeration, Accept/visitors/walker), incremental generator implementation notes (ForAttributeWithMetadataName, netstandard2.0, equatable models), and how missing tokens/optional nodes are represented; (3) parser infrastructure: token cursor, Eat/Expect/TryEat, lookahead predicates, reset points interplay with diagnostics/missing tokens/node allocation, pooled builders, keyword-category predicates, recursion guard with RuntimeHelpers.TryEnsureSufficientExecutionStack and a large-stack-thread fallback (check how Roslyn does it: StackGuard, ParseWithStackGuard); (4) Roslyn-style error recovery strategies adapted to SQL (statement resync at ';' honoring BEGIN ATOMIC bodies, list recovery, missing tokens, cascading-diagnostic suppression, BadStatementSyntax) and the invariant that the first diagnostic equals PostgreSQL's; diagnostic ordering model; (5) performance plan: allocation budget per token/node, hot-path techniques, benchmark design (BenchmarkDotNet), expected throughput targets with justification; (6) thread-safety and immutability guarantees, lazy caches with the C# field keyword; (7) public API sketch (Parse entry points for each RawParseMode, options incl. NAMEDATALEN and backslash_quote, diagnostics type with SQLSTATE/hint/cursor position) using idiomatic modern C#; (8) at least 30 test vectors describing expected tree/diagnostic behaviour (e.g. round-trip, recovery outcomes).`,
    review: 'You are an adversarial reviewer of a syntax-tree/recovery/performance architecture for a C# PostgreSQL parser. Look for correctness holes (full-fidelity round-trip violations, parent/span inconsistencies, missing-token representation gaps, reset-point leaks, thread-safety races, stack overflows, quadratic behaviour), performance anti-patterns, API design problems, generator pitfalls (incremental caching, netstandard2.0 constraints, C# 15 syntax in node declarations), and places where recovery could change the FIRST diagnostic away from PostgreSQL. Compare with how Roslyn solves the same problems.',
  },
  {
    key: 'oracle',
    design: `TOPIC: Differential-testing oracle and test harness against real PostgreSQL REL_19_STABLE built in WSL Ubuntu-26.04.
Deliver: (1) WSL build script steps (extract REL_19_STABLE via git archive from the Windows repo into the Linux filesystem, configure flags, make -j32, install into a private prefix, initdb, start on a private unix socket/port, stop); (2) a C module (in-tree under contrib/ so it can include backend parser headers such as parser/scanner.h, gramparse.h and gram.h) — give actual C source — with SQL functions: batch raw_parser over a file of length-prefixed UTF-8 records for a given RawParseMode returning (id, ok, sqlstate, message, detail, hint, cursorpos, optional nodeToString of the raw parse tree), using correct PG_TRY/PG_CATCH + MemoryContext + CopyErrorData/FlushErrorState patterns; batch lexer dump using core_yylex (and base_yylex) returning token codes, names (map via gram.h), byte offsets converted to code-point offsets; an optional raw_parser throughput benchmark function; also capture NOTICE-level messages (identifier truncation) via emit_log_hook if feasible; (3) the driver: how the C# OracleRunner (Windows) invokes WSL (wsl.exe -d Ubuntu-26.04 -- psql ... COPY (...) TO STDOUT), file exchange paths (/mnt/c or \\\\wsl$), output format and parsing; (4) corpus extraction from the PostgreSQL tree with psql semantics (statement splitting per psqlscan.l incl. BEGIN ATOMIC tracking, backslash meta-commands and the \\g family as terminators, \\; joining, :var interpolation handling, COPY FROM stdin data blocks, isolation spec blocks, doc programlisting blocks, func-doc expression examples); (5) recorded-expectation file format committed to the test project (compact, diff-friendly, keyed by content hash) and how tests consume it without WSL; (6) grammar-coverage sentence generation from gram.y (test-only tool: parse Bison rules ignoring actions, shortest-derivation tables, one minimal sentence per production, concrete realizations of terminals incl. filtered tokens like NOT_LA/WITH_LA, depth limits) and mutation fuzzing (token-level edits) with oracle validation; (7) statistics/reporting of agreement (accept/reject, message, position, sqlstate) and triage workflow; (8) a test vector list: 25 tricky statements whose PostgreSQL outcome you are confident about.`,
    review: 'You are an adversarial reviewer of a PostgreSQL differential-testing oracle design. Scrutinise the C module for correctness (error handling in PG_TRY/PG_CATCH, memory contexts, ErrorData fields incl. cursorpos semantics, encoding/position conversion, use of internal headers and symbols that are not exported or not installed), the WSL build steps (PATH pollution from Windows, pkg-config, permissions, sockets), the psql-semantics corpus extraction (cases where splitting differs from psql), recorded-expectation integrity, coverage-sentence generation pitfalls (precedence/%prec, filtered tokens, keyword categories), and anything that would make agreement statistics misleading. Check the test vectors.',
  },
]

const results = await pipeline(TOPICS,
  (t) => agent(`${CONTEXT}\n\n${t.design}\n\nReturn: title, design (complete Markdown), risks, testVectors, planChanges (concrete changes to the draft plan).`,
    { label: `design:${t.key}`, phase: 'Design', schema: DESIGN_SCHEMA }),
  (d, t) => d
    ? agent(`${CONTEXT}\n\n${t.review}\n\nDESIGN UNDER REVIEW (JSON):\n${JSON.stringify(d)}\n\nReturn defects (with counterexamples and fixes), wrongTestVectors, missing items, planChanges and a one-sentence verdict. Be rigorous and concrete; no padding.`,
        { label: `review:${t.key}`, phase: 'Review', schema: REVIEW_SCHEMA }).then(r => ({ key: t.key, design: d, review: r }))
    : { key: t.key, design: null, review: null }
)

return results.map(r => r && ({
  key: r.key,
  designTitle: r.design && r.design.title,
  designChars: r.design ? r.design.design.length : 0,
  risks: r.design ? r.design.risks : [],
  planChanges: r.design ? r.design.planChanges : [],
  reviewVerdict: r.review && r.review.verdict,
  defects: r.review ? r.review.defects.map(x => `[${x.severity}] ${x.issue} -> ${x.fix}`) : [],
  reviewPlanChanges: r.review ? r.review.planChanges : [],
  missing: r.review ? r.review.missing : [],
}))
