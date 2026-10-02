export const meta = {
  name: 'pl-plugin-design',
  description: 'Design a pluggable procedural-language (PL) architecture for the C# PostgreSQL parser, judged and adversarially reviewed',
  whenToUse: 'Designing the embedded-language plugin contract',
  phases: [
    { title: 'Design', detail: 'two independent designs from different angles' },
    { title: 'Synthesize', detail: 'judge picks and merges the best design' },
    { title: 'Review', detail: 'adversarial review of the merged design' },
  ],
}

const ROOT = 'C:\\Users\\brar\\dev\\PostgreSQL.Parser'
const PG = `${ROOT}\\refs\\postgresql`
const PLAN = 'C:\\Users\\brar\\.claude\\plans\\crystalline-puzzling-crab.md'

const CONTEXT = `CONTEXT: We are planning a hand-written recursive-descent parser in C# 15 / .NET 11 for PostgreSQL 19 SQL (100% compatible with raw_parser(); full-fidelity typed immutable Roslyn-style syntax tree with closed category base classes; tokens are readonly structs indexing a TokenData[] table; Roslyn-style recovery; AOT/trim-safe, no reflection; high performance). Read the current draft plan first: ${PLAN}.
NEW REQUIREMENT from the user: make the parser pluggable so procedural languages (PL/pgSQL, PL/Python, PL/Perl, PL/Tcl, PL/R, PL/v8, and possibly Oracle-style PL/SQL from extensions) can be supported by separate assemblies implementing them. PL/pgSQL is our own planned later phase (port of src/pl/plpgsql/src/pl_gram.y and pl_scanner.c) and should become the first plugin, built strictly against the public contract.
Facts to verify yourself in the PostgreSQL source (read-only; working tree ${PG}, REL_19 via git -C "${PG}" show origin/REL_19_STABLE:<path>):
- Where code bodies appear in gram.y: CREATE FUNCTION/PROCEDURE (createfunc_opt_list: AS func_as (Sconst | Sconst ',' Sconst), LANGUAGE NonReservedWord_or_Sconst, opt_routine_body for SQL-standard BEGIN ATOMIC/RETURN bodies), DO (dostmt_opt_list: Sconst | LANGUAGE ...; default language plpgsql), and any others you find (e.g. CREATE TRANSFORM, CREATE LANGUAGE handlers are names, not code).
- How PostgreSQL itself treats bodies: raw_parser only sees string literals; validation happens in language validator functions at CREATE time (check_function_bodies) — see src/backend/commands/functioncmds.c, src/pl/plpgsql/src/pl_handler.c (plpgsql_validator, plpgsql_inline_handler), src/pl/plpython (how the body is wrapped into a Python function), src/pl/plperl (wrapping into a sub), src/pl/tcl.
- PL/pgSQL's scanner (src/pl/plpgsql/src/pl_scanner.c) reuses the CORE lexer (core_yylex) with PL/pgSQL keyword lists and calls raw_parser in RAW_PARSE_PLPGSQL_EXPR / PLPGSQL_ASSIGN1..3 modes for embedded SQL (see pl_gram.y read_sql_construct/check_sql_expr, and parser.c mode tokens).
- String bodies may be dollar-quoted (verbatim) or ordinary/E'' strings with escapes and continuation segments, so decoded body offsets differ from source offsets.
Read-only: never modify files; return the design as your final answer.`

const DESIGN_SCHEMA = {
  type: 'object',
  properties: {
    design: { type: 'string', description: 'Complete design in Markdown incl. C# API sketches' },
    keyDecisions: { type: 'array', items: { type: 'string' } },
    risks: { type: 'array', items: { type: 'string' } },
  },
  required: ['design', 'keyDecisions', 'risks'],
}
const SYNTH_SCHEMA = {
  type: 'object',
  properties: {
    winner: { type: 'string' },
    rationale: { type: 'string' },
    mergedDesign: { type: 'string', description: 'Final merged design in Markdown incl. C# API sketches' },
    planText: { type: 'string', description: 'A concise plan section (<= 60 lines of Markdown) to insert into the project plan' },
  },
  required: ['winner', 'rationale', 'mergedDesign', 'planText'],
}
const REVIEW_SCHEMA = {
  type: 'object',
  properties: {
    defects: { type: 'array', items: { type: 'object', properties: {
      severity: { type: 'string', enum: ['critical', 'major', 'minor'] }, issue: { type: 'string' }, fix: { type: 'string' } },
      required: ['severity', 'issue', 'fix'] } },
    revisedPlanText: { type: 'string', description: 'The plan section with all critical/major fixes applied (<= 70 lines)' },
    verdict: { type: 'string' },
  },
  required: ['defects', 'revisedPlanText', 'verdict'],
}

phase('Design')
const ANGLES = [
  { key: 'api', angle: 'ANGLE: API and extensibility first. Optimise for a clean, idiomatic, versionable public contract that third parties can implement (PL/Python, PL/Perl, PL/R, PL/SQL-like), the host services plugins need (core lexer with custom keyword tables, SQL fragment parsing in PL/pgSQL modes, type-name parsing), how plugin syntax trees relate to the core tree (core SyntaxNode hierarchy is closed; plugins need their own trees but tooling needs a common surface: navigation, classification/highlighting, diagnostics, position mapping), language resolution (LANGUAGE clause before/after AS, string vs identifier names, aliases like plpython3u, DO default plpgsql, SQL-standard bodies, LANGUAGE sql string bodies parsed by the core parser, C/internal object-file bodies), registration (explicit, immutable registry via options; optional dynamic loading helper), and packaging (separate NuGet packages).' },
  { key: 'runtime', angle: 'ANGLE: correctness, performance, stability and compatibility first. Optimise for: zero cost when no plugin is registered or when bodies are not inspected (lazy parsing), exact separation of PostgreSQL-equivalent raw_parser diagnostics from embedded-language diagnostics, precise bidirectional position mapping for every string form (dollar quotes verbatim; \'\' doubling; E\'\' escapes incl. multi-char escapes; U&\'\' with UESCAPE; continuation segments with comments), how PostgreSQL wraps bodies (PL/Python def wrapper with indentation, PL/Perl sub wrapper, PL/Tcl proc) and how plugins should model that, thread-safety/immutability of embedded trees, error isolation (a faulty plugin must never break core parsing: exceptions caught and surfaced as diagnostics), AOT/trim compatibility, and verification strategy (PL/pgSQL against plpgsql_validator/inline handler in the WSL oracle; other PLs against their own language toolchains).' },
]
const designs = await parallel(ANGLES.map(a => () =>
  agent(`${CONTEXT}\n\n${a.angle}\n\nProduce a complete design with C# API sketches (interfaces/classes/records, registration, host services, mapping, embedded tree surface), key decisions and risks.`,
    { label: `design:${a.key}`, phase: 'Design', schema: DESIGN_SCHEMA })))

phase('Synthesize')
const synth = await agent(`${CONTEXT}\n\nTwo independent designs for the pluggable procedural-language architecture follow. Judge them on correctness, compatibility (core diagnostics must stay raw_parser-equivalent), idiomatic modern C#, performance (zero cost when unused), extensibility for third-party PLs, and implementability. Pick a winner, then merge in the best ideas from the other. Produce the merged design and a concise plan section (<= 60 lines Markdown) to insert into the project plan, including where it lands in the milestones (core contract + LANGUAGE sql/plain-string handling with the CREATE FUNCTION/DO milestone; PL/pgSQL as first plugin in its own assembly in the later PL/pgSQL phase).\n\nDESIGN A (api-first):\n${JSON.stringify(designs[0])}\n\nDESIGN B (runtime-first):\n${JSON.stringify(designs[1])}`,
  { label: 'judge+merge', phase: 'Synthesize', schema: SYNTH_SCHEMA })

phase('Review')
const review = await agent(`${CONTEXT}\n\nYou are an adversarial reviewer. Find defects in this merged plugin design: incorrect claims about PostgreSQL behaviour (verify in the source), position-mapping holes, API designs that will not version well or are not AOT-safe, places where plugin behaviour could alter core raw_parser-equivalent diagnostics, performance costs when no plugin is used, thread-safety issues, missing host services (e.g. PL/pgSQL needs the core lexer with its own keyword lists and raw_parser modes), and misplacement in the milestones. Then return the plan section revised with all critical/major fixes applied.\n\nMERGED DESIGN:\n${JSON.stringify(synth)}`,
  { label: 'adversarial-review', phase: 'Review', schema: REVIEW_SCHEMA })

return {
  winner: synth && synth.winner,
  rationale: synth && synth.rationale,
  keyDecisions: designs.filter(Boolean).map(d => d.keyDecisions),
  defects: review ? review.defects.map(d => `[${d.severity}] ${d.issue} -> ${d.fix}`) : [],
  verdict: review && review.verdict,
  planText: review ? review.revisedPlanText : (synth && synth.planText),
}
