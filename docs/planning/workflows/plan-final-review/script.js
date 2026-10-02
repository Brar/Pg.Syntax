export const meta = {
  name: 'plan-final-review',
  description: 'Final consistency, completeness and risk review of the PostgreSQL parser plan',
  whenToUse: 'Before submitting a large implementation plan for approval',
  phases: [
    { title: 'Review', detail: 'three independent lenses over the full plan' },
  ],
}

const PLAN = 'C:\\Users\\brar\\.claude\\plans\\crystalline-puzzling-crab.md'
const ROOT = 'C:\\Users\\brar\\dev\\PostgreSQL.Parser'

const BASE = `You are reviewing an implementation plan before it is submitted to the user for approval. Read the full plan: ${PLAN}. The repository is ${ROOT} (currently empty except refs/postgresql and refs/roslyn reference clones; it is NOT a git repository yet). The plan's "Decision log" marks what the user decided (U) vs. reviews (R) vs. proposals (P); never treat P items as user decisions, and never propose reversing a U decision. Read-only: do not modify any file. Return concrete, minimal edits (exact text to replace and the replacement, or text to insert and where), not essays. Keep the plan scannable: prefer tightening over adding.`

const SCHEMA = {
  type: 'object',
  properties: {
    findings: { type: 'array', items: { type: 'object', properties: {
      severity: { type: 'string', enum: ['blocker', 'major', 'minor'] },
      issue: { type: 'string' },
      edit: { type: 'string', description: 'Concrete edit: quote the exact plan text to replace (or the anchor to insert after) and give the new text' },
      needsUserDecision: { type: 'boolean', description: 'True if this cannot be resolved without asking the user' } },
      required: ['severity', 'issue', 'edit', 'needsUserDecision'] } },
    verdict: { type: 'string' },
  },
  required: ['findings', 'verdict'],
}

phase('Review')
const lenses = [
  { key: 'consistency', prompt: `${BASE}

LENS: INTERNAL CONSISTENCY. The plan went through several revisions (a two-tree design was adopted and then moved to a "potential v2"; a PL plugin design was merged; counts were corrected, e.g. 499 keywords). Find contradictions and stale text: statements that still assume the editable tree or two outputs inside v1 sections; numbers that disagree between sections; milestone references that no longer exist or moved (M6 vs M10a/M10b, M10 vs M11); terminology drift (Diagnostics[0] vs FirstError, TokenData field layouts, SyntaxToken shape, "no per-token allocations" vs actual design); decision-log rows that do not match the body; duplicated or conflicting rules (e.g. UESCAPE representation, read horizon vs ordering keys, ResetPoint usage). Report each with an exact edit.` },
  { key: 'completeness', prompt: `${BASE}

LENS: COMPLETENESS FOR EXECUTION. What is missing that an implementer needs to execute M0 onward without guessing? Consider: repository bootstrap (git init? .gitignore, .editorconfig, analyzers, Directory.Build settings), CI (where the oracle runs — WSL locally, native Linux in CI — and which gates run on every push), project licensing and third-party notices (PostgreSQL License for derived specs/test data, Roslyn MIT if any code is adapted), NuGet packaging/versioning of the several assemblies, how the large design outputs from the planning workflows are materialized into docs/ (the journals live under C:\\Users\\brar\\.claude\\projects\\C--Users-brar-dev-PostgreSQL-Parser\\ac014b82-b19b-4513-9116-af6a969819be\\subagents\\workflows\\*\\journal.jsonl), golden-file size management, test runtime budgets, CLAUDE.md content, developer prerequisites, and anything else concretely missing. Flag items that require a user decision (needsUserDecision=true), e.g. license choice or whether to initialise git.` },
  { key: 'risk', prompt: `${BASE}

LENS: RISK, SEQUENCING AND FEASIBILITY. Identify the riskiest assumptions and whether the milestone order de-risks them early enough (e.g. 100% first-diagnostic equality incl. PostgreSQL-time ordering and Bison stack emulation; the source generator and closed-hierarchy versioning; C# 15 features on an RC SDK; WSL oracle reliability; performance targets; the size of the hand-written port of 743 nonterminals). Propose concrete sequencing changes, early spikes, explicit exit criteria or fallback strategies where the plan lacks them, and point out anything infeasible as stated. Keep proposals minimal and concrete.` },
]
const results = await parallel(lenses.map(l => () => agent(l.prompt, { label: `review:${l.key}`, phase: 'Review', schema: SCHEMA })))
return lenses.map((l, i) => ({ lens: l.key, verdict: results[i] && results[i].verdict, findings: results[i] ? results[i].findings : [] }))
