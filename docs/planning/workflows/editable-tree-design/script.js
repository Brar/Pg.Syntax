export const meta = {
  name: 'editable-tree-design',
  description: 'Design the Roslyn-style editable two-layer syntax tree (green/red, factory, rewriting, incremental reparse) for the C# PostgreSQL parser',
  whenToUse: 'Re-architecting the syntax tree for formatter/linter/refactoring/SQL-generation/IDE use cases',
  phases: [
    { title: 'Design', detail: 'architecture/perf design and editing/IDE API design in parallel' },
    { title: 'Synthesize', detail: 'merge both into one coherent design and plan section' },
    { title: 'Review', detail: 'two adversarial reviewers with different lenses' },
    { title: 'Fix', detail: 'apply all critical/major review fixes to the plan section' },
  ],
}

const ROOT = 'C:\\Users\\brar\\dev\\PostgreSQL.Parser'
const RS = `${ROOT}\\refs\\roslyn`
const PG = `${ROOT}\\refs\\postgresql`
const PLAN = 'C:\\Users\\brar\\.claude\\plans\\crystalline-puzzling-crab.md'
const OLD = 'C:\\Users\\brar\\.claude\\projects\\C--Users-brar-dev-PostgreSQL-Parser\\ac014b82-b19b-4513-9116-af6a969819be\\subagents\\workflows\\wf_15eeea19-233\\journal.jsonl'

const CONTEXT = `CONTEXT: We are planning a hand-written recursive-descent parser in C# 15 / .NET 11 for PostgreSQL 19 SQL (100% compatible with raw_parser(): same accept/reject; the first Error diagnostic equals PostgreSQL's incl. message/SQLSTATE/position; PostgreSQL-time diagnostic ordering keys; exact emulation of Bison's YYMAXDEPTH via LR-depth accounting; Roslyn-style error recovery; stability: no stack overflow, no escaping exceptions, linear time). Read the current plan first: ${PLAN}.
DECISION just made by the user: the parser must serve ALL of these use cases: formatter, linter, refactorings, SQL generation (building SQL programmatically from typed nodes), IDE features (LSP, incremental reparse, navigation). Therefore the source-backed token-table tree in the plan is replaced by a Roslyn-style EDITABLE TWO-LAYER tree (internal position-independent green nodes + lazily created public red nodes; SyntaxFactory; With*/Update; ReplaceNode/InsertNodes/RemoveNode; rewriters; annotations; NormalizeWhitespace; structural sharing; incremental reparse; token/trivia dedup caches). The fast lexer token stream (TokenData[] 1:1 with core_yylex, with PostgreSQL-time diagnostic ordering keys) may remain the parser's input.
Reference implementation to study (read-only): Roslyn ${RS} — src/Compilers/Core/Portable/Syntax/{GreenNode.cs,SyntaxNode.cs,SyntaxToken.cs,SyntaxTrivia.cs,SyntaxNodeOrToken.cs,InternalSyntax/*,SyntaxAnnotation.cs,SyntaxNodeExtensions.cs}, src/Compilers/CSharp/Portable/Syntax/{InternalSyntax/SyntaxToken*.cs,SyntaxNodeRemover.cs,SyntaxReplacer.cs,SyntaxNormalizer.cs,CSharpSyntaxRewriter.cs}, src/Compilers/CSharp/Portable/Parser/{Blender*.cs,Lexer.cs,LexerCache.cs,QuickScanner.cs}, src/Tools/CompilerGeneratorTools/Source/CSharpSyntaxGenerator (what is generated). PostgreSQL source (read-only): ${PG}. Optional background: the previous (source-backed) tree design and its adversarial review are the 'design:tree' and 'review:tree' result lines in ${OLD} (large JSONL; use grep/targeted reads, do not load it whole).
Other constraints: C# 15 is the default LangVersion (closed classes for category bases; custom [Union] SyntaxNodeOrToken with non-boxing TryGetValue; extension members; field keyword; with(...) collection args). Node declarations use C# partial properties + an in-repo incremental source generator (netstandard2.0) as the model language instead of Syntax.xml. SyntaxKind values come from a checked-in append-only manifest. Pluggable procedural languages: function bodies are string-literal tokens whose embedded PL trees (PL/pgSQL first, others via plugin assemblies) are parsed lazily; edits inside embedded trees must be re-encoded into the host literal. Read-only: never modify files; return your design as the final answer.`

const DESIGN = {
  type: 'object',
  properties: {
    design: { type: 'string', description: 'Complete design in Markdown with C# API sketches' },
    keyDecisions: { type: 'array', items: { type: 'string' } },
    risks: { type: 'array', items: { type: 'string' } },
  },
  required: ['design', 'keyDecisions', 'risks'],
}
const SYNTH = {
  type: 'object',
  properties: {
    mergedDesign: { type: 'string' },
    planSection: { type: 'string', description: 'Replacement for the plan\'s "Syntax tree" section (<= 80 lines Markdown)' },
    planChanges: { type: 'array', items: { type: 'string' }, description: 'Other concrete edits needed elsewhere in the plan (lexer, diagnostics, parser, PL plugins, verification, milestones, benchmarks)' },
  },
  required: ['mergedDesign', 'planSection', 'planChanges'],
}
const REVIEW = {
  type: 'object',
  properties: {
    defects: { type: 'array', items: { type: 'object', properties: {
      severity: { type: 'string', enum: ['critical', 'major', 'minor'] }, issue: { type: 'string' },
      counterexample: { type: 'string' }, fix: { type: 'string' } }, required: ['severity', 'issue', 'fix'] } },
    verdict: { type: 'string' },
  },
  required: ['defects', 'verdict'],
}
const FIXED = {
  type: 'object',
  properties: {
    planSection: { type: 'string', description: 'Final replacement for the plan\'s Syntax tree section (<= 90 lines Markdown)' },
    planChanges: { type: 'array', items: { type: 'string' } },
    appliedFixes: { type: 'array', items: { type: 'string' } },
    rejectedFixes: { type: 'array', items: { type: 'string' }, description: 'Review items not applied, each with a reason' },
  },
  required: ['planSection', 'planChanges', 'appliedFixes', 'rejectedFixes'],
}

phase('Design')
const [arch, api] = await parallel([
  () => agent(`${CONTEXT}

YOUR ANGLE: ARCHITECTURE, PERFORMANCE AND STABILITY. Design the two-layer tree concretely:
- Green layer: node and token classes (fields, flags, width, slot count), green token shapes (with/without trivia, value-carrying literals, keyword/punctuation singletons), green trivia (whitespace, newline, -- and nested /* */ comments, skipped tokens, the UESCAPE clause), list nodes, missing tokens; how the parser creates green tokens from the TokenData stream and source text with dedup caches (Roslyn LexerCache/QuickScanner analogues; identifier interning; whitespace trivia cache; node cache for small nodes) and the expected allocation profile per token/node.
- Red layer: SyntaxNode (closed category bases), lazy child creation (Roslyn GetRed/GetRedAtZero, weak lists for big lists), SyntaxToken/SyntaxTrivia/SyntaxNodeOrToken as structs (SyntaxNodeOrToken as a custom [Union] with non-boxing TryGetValue), positions, parents, SyntaxTree object.
- Diagnostics: PostgreSQL-time ordering keys must survive: store parse diagnostics per statement with statement-relative keys plus tree-level FirstError; also Roslyn-style per-node diagnostics for factory/edited trees (or explicitly none) — decide and justify.
- Parser integration: green construction in the RD parser, pooled builders, LR-depth accounting and recovery unchanged; recursion/stack safety for parsing AND for tree operations on deep trees (red creation, ToFullString, equivalence, rewriters, NormalizeWhitespace) — Roslyn uses explicit stacks/StackGuard in places; specify.
- Generator outputs for both layers + factory + Update/With* + visitor/walker/rewriter, kind manifest, closed bases.
- Performance targets with justification vs Roslyn (MB/s, bytes/token) and the benchmark plan; thread safety.
Produce a complete design with C# sketches, key decisions and risks.`, { label: 'design:architecture', phase: 'Design', schema: DESIGN }),
  () => agent(`${CONTEXT}

YOUR ANGLE: EDITING AND IDE API FOR THE FIVE USE CASES. Design the public surface concretely:
- SQL generation: an ergonomic but full-fidelity SyntaxFactory (auto-inserted required keywords/punctuation; identifier helpers that quote exactly when PostgreSQL requires it — reserved/col_name/type_func_name keyword categories, case, special chars; literal helpers with correct escaping (standard strings, E'' only when needed, dollar quoting with non-colliding tags); NormalizeWhitespace with configurable PostgreSQL-style formatting), plus a validity guarantee strategy (factory output must reparse to an equivalent tree; property tests over the whole corpus: decompose → rebuild via factory → print → reparse → IsEquivalentTo).
- Refactoring/rewriting: With*/Update, ReplaceNode/ReplaceToken/ReplaceTrivia, InsertNodesBefore/After, RemoveNode with trivia-keeping options, SyntaxRewriter, annotations to track nodes across edits, GetChanges(oldTree,newTree) -> TextChange list.
- Formatter and linter foundations: trivia API (leading/trailing split, comments preserved), token classification, walker, diagnostic suppression comments (optional), fix-it support via text changes.
- IDE: SourceText with changes, incremental reparse (statement-level green reuse with lexer resynchronisation across the edit — strings/comments/dollar quotes can swallow text — and a proof sketch that the result equals a full reparse incl. diagnostics and their PostgreSQL-time order), FindToken/FindNode/FindTrivia by position, classification/semantic-free outline/folding, LSP mapping (UTF-16 positions, line/column, PostgreSQL 1-based code-point cursor positions).
- Embedded PL trees: how edits inside an embedded PL tree are re-encoded into the host string literal (prefer dollar quoting with a fresh tag; preserve original quoting style when possible) and how the host tree is updated.
Produce a complete design with C# sketches, key decisions and risks.`, { label: 'design:editing-ide', phase: 'Design', schema: DESIGN }),
])

phase('Synthesize')
const synth = await agent(`${CONTEXT}

Merge the two designs below into one coherent design for the editable two-layer syntax tree. Resolve conflicts explicitly (state which choice and why). Then write (a) a replacement for the plan's "Syntax tree" section (<= 80 lines Markdown, dense, concrete), and (b) a list of other concrete plan edits required (lexer/TokenData role, diagnostics storage and ordering, parser construction, PL plugin contract for editable embedded trees, verification incl. factory round-trip and incremental-equals-full properties, milestones — e.g. factory/rewriter/incremental pieces placed in M2/M9 — and benchmark targets).

ARCHITECTURE DESIGN:
${JSON.stringify(arch)}

EDITING/IDE DESIGN:
${JSON.stringify(api)}`, { label: 'synthesize', phase: 'Synthesize', schema: SYNTH })

phase('Review')
const reviews = await parallel([
  () => agent(`${CONTEXT}

You are an adversarial reviewer with the lens PERFORMANCE, STABILITY AND POSTGRESQL COMPATIBILITY. Find defects in the merged design below: allocation/caching assumptions that will not hold, quadratic behaviours, unbounded caches, recursion over deep trees (stack overflow in red creation, ToFullString, equivalence, rewriters, normalizer), thread-safety races in lazy red creation/caches, anything that breaks PostgreSQL-time diagnostic ordering, first-diagnostic equality, LR-depth accounting, the YYMAXDEPTH emulation or recovery, and incremental-reparse correctness (prove or refute 'equals full reparse' incl. lexer state that spans statements: unterminated strings/comments/dollar quotes, BEGIN ATOMIC bodies, psql splitting). Give concrete counterexamples and fixes.

MERGED DESIGN:
${JSON.stringify(synth)}`, { label: 'review:perf-stability-compat', phase: 'Review', schema: REVIEW }),
  () => agent(`${CONTEXT}

You are an adversarial reviewer with the lens API USABILITY AND CORRECTNESS FOR THE FIVE USE CASES (formatter, linter, refactorings, SQL generation, IDE). Find defects in the merged design below: factory APIs that can produce unparseable or semantically different SQL (identifier quoting by keyword category, literal escaping, operator spacing such as '- -1' vs '--1' turning into a comment, '/*' formation, adjacent tokens fusing e.g. '<' '>' or '1' '.5', keyword-as-alias absorption changing meaning, precedence requiring parentheses when composing expressions), edit APIs that lose comments/whitespace, annotation semantics, NormalizeWhitespace producing text that reparses differently, GetChanges minimality, incremental reparse edge cases, embedded PL re-encoding errors, missing APIs a formatter/linter/IDE would need, and versioning hazards of closed hierarchies for consumers. Compare with Roslyn's lessons. Give concrete counterexamples and fixes.

MERGED DESIGN:
${JSON.stringify(synth)}`, { label: 'review:api-usecases', phase: 'Review', schema: REVIEW }),
])

phase('Fix')
const fixed = await agent(`${CONTEXT}

Apply all critical and major defects from the two reviews below to the merged design's plan section (minor ones at your discretion). Return the final plan section (<= 90 lines Markdown, dense and concrete), the final list of other plan edits, the fixes you applied, and any review items you rejected with reasons.

MERGED DESIGN:
${JSON.stringify(synth)}

REVIEW 1 (performance/stability/compat):
${JSON.stringify(reviews[0])}

REVIEW 2 (API/use cases):
${JSON.stringify(reviews[1])}`, { label: 'apply-fixes', phase: 'Fix', schema: FIXED })

return {
  archKeyDecisions: arch && arch.keyDecisions,
  apiKeyDecisions: api && api.keyDecisions,
  risks: [...((arch && arch.risks) || []), ...((api && api.risks) || [])],
  review1: reviews[0] && { verdict: reviews[0].verdict, defects: reviews[0].defects.map(d => `[${d.severity}] ${d.issue}`) },
  review2: reviews[1] && { verdict: reviews[1].verdict, defects: reviews[1].defects.map(d => `[${d.severity}] ${d.issue}`) },
  final: fixed,
}
