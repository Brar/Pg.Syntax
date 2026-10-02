# Decisions and their provenance

This file records **who decided what, when, and why** during planning (2026-10-01 to 2026-10-02).
The binding plan is [`../plan.md`](../plan.md); this file explains how it came about.

**Source legend**
- **U**: decided by the user.
- **R**: introduced by an adversarial review.
- **P**: Claude's proposal, not yet confirmed by the user.

Only U items are user decisions. Never present an R or P item as decided by the user. Raise it with the user if it
matters.

## Current decision log

| Decision | Source | When |
|---|---|---|
| Hand-written recursive descent in idiomatic C#; no generated LALR tables and no flex/bison emulation in the product | U | 2026-10-01 |
| Full-fidelity typed syntax tree (every character round-trips) | U | 2026-10-01 |
| Roslyn-style error recovery; the first diagnostic equals PostgreSQL's error | U | 2026-10-01 |
| Target PostgreSQL 19 (REL_19_STABLE), pinned to `4a80214270a76316d2967ed1275b969914fa0267`; per-milestone drift check; re-pin to `REL_19_0` | U (target) / R (pinning) | 2026-10-01 / 2026-10-02 |
| PL/pgSQL as a later phase, as the first procedural-language plugin; psql meta-commands after it | U | 2026-10-01 |
| Pluggable procedural languages via separate assemblies | U | 2026-10-01 |
| v1 tree: source-backed and read-only, with no per-token allocations; an editable Roslyn-style tree is documented as a potential v2 | U | 2026-10-02 |
| Linear time, no stack overflow, no exception escapes except `OperationCanceledException` on caller cancellation | U | 2026-10-01 / 2026-10-02 |
| Benchmarks that report allocations as well as speed | U | 2026-10-02 |
| Clear boundaries and documentation if two tree APIs ever exist (now part of the v2 document) | U | 2026-10-02 |
| PostgreSQL License, with copyright held by the user | U | 2026-10-02 |
| `git init` (branch `main`, `refs/` ignored); GitHub + GitHub Actions; self-hosted runner for oracle, nightly and perf jobs | U | 2026-10-02 |
| Neutral name **Pg.Syntax** (packages `Pg.Syntax`, `Pg.Syntax.Abstractions`, `Pg.Syntax.PlPgSql`); PostgreSQL's trademark policy requires approval for names using the mark | U | 2026-10-02 |
| First implementation step: persist the plan and all planning knowledge in the repository and commit it | U | 2026-10-02 |
| Pause for a computer restart after that step (the .NET SDK was installed just before the session) | U | 2026-10-02 |
| Node classes with closed category bases; partial-property declarations plus a source generator | P (initial design) | 2026-10-01 |
| `SyntaxNodeOrToken` as a C# 15 custom `[Union]` with non-boxing `TryGetValue` | P (initial design) | 2026-10-01 |
| `SyntaxToken.Value` as a `TokenValue` union (int / numeric text / string / bit string) | P (unconfirmed) | 2026-10-02 |
| Append-only SyntaxKind manifest with explicit values | R (tree review) | 2026-10-02 |
| PostgreSQL-time diagnostic ordering keys; Diagnostic fields; no-position as a first-class value | R (lexer/tree reviews) | 2026-10-02 |
| Exact YYMAXDEPTH reproduction via stack-depth accounting; iterative exprLocation; %nonassoc errors reported at detection | R (plan critique, tree review) | 2026-10-01 / 2026-10-02 |
| v2-readiness constraints (no storage exposed in the public API) | P (follows from the v1/v2 decision) | 2026-10-02 |
| Separate `Pg.Syntax.Abstractions` (SemVer 1.x; stable + experimental tiers; storage-free kernel) | P/R (pl-plugin design + review) | 2026-10-02 |
| The PL host is opt-in and post-parse; CreateFunction-level Utility checks and server-position transposition in M10a | P/R (pl-plugin design + review) | 2026-10-02 |
| PL host work moved off the core v1 critical path (M10a/M10b) | R (pl-plugin review) | 2026-10-02 |
| Contextual-keyword model (`Kind == IdentifierToken` in name slots, `LexicalKind`) plus NameCategory slot metadata | P (from the v2 design, adopted for v1 API stability) | 2026-10-02 |
| Text layer: CRLF/CR/LF only; UTF-16 positions with UTF-8/UTF-32 conversions | P (v2 design) | 2026-10-02 |
| No library recursion over trees; `EquivalenceMode`; package major tied to the PostgreSQL major, with closed categories frozen per major | P/R (v2 design + reviews) | 2026-10-02 |
| M2 begins with a spike (expressions, parens, minimal SELECT) with a stop-and-ask exit; the capture build is the M0 corpus source | R (final review) | 2026-10-02 |

## Superseded decisions (kept for the record)

| Decision | Status | Why |
|---|---|---|
| Generate LALR tables from gram.y and drive them from C# | Rejected by the user (2026-10-01) | "The syntax should be idiomatic C# and a modern parser implementation (e.g. recursive descent) and not some kind of lex/bison emulation in C#!" |
| "Non-goals for v1: factory/With*/rewriter APIs and incremental reparse" | Introduced from a design review without asking; marked open (2026-10-02) | The user asked when this was decided. It had been copied from a review as if decided, so it was turned into an open question. |
| Roslyn-style editable two-layer tree in v1 | Decided after "probably all of it" (formatter, linter, refactorings, SQL generation, IDE); later superseded | The user later chose to switch back to the source-backed design for v1 and document the editable tree as v2. |
| "One parser, two tree outputs", both public | Chosen (2026-10-02), then moved to v2 | The same reversal: kept as the main v2 option in `docs/design/v2-editable-tree.md`. |
| Docker container as the PostgreSQL oracle | Replaced (2026-10-01) | The user installed bison, flex and gcc (later readline, zlib, ICU and pkg-config) in WSL Ubuntu-26.04. |

## Questions asked of the user, with the answers chosen

### 2026-10-01: initial scope
| Question | Options offered | Answer |
|---|---|---|
| What should the parser produce? | Full-fidelity syntax tree (recommended) · PostgreSQL node AST · Both | **Full-fidelity syntax tree** |
| How should the parser behave on syntax errors? | First error, like PostgreSQL (recommended) · Roslyn-style recovery | **Roslyn-style recovery** |
| Which PostgreSQL version(s) must be matched 100%? | PostgreSQL 19 (REL_19_STABLE) · master (20devel) · Selectable versions | **PostgreSQL 19 (REL_19_STABLE)** |
| Should PL/pgSQL function bodies be parsed too? | No, SQL only (recommended) · Yes, as a later phase | **Yes, as a later phase** |

### 2026-10-01: later phases
| Question | Options offered | Answer |
|---|---|---|
| In which order should the two later phases follow? | PL/pgSQL first (recommended) · psql meta-commands first · Decide later | **PL/pgSQL first** |

Other user requests that shaped the plan on 2026-10-01:
- "You have the PostgreSQL (syntax reference) and the Roslyn (C# parser) repositories as locally searchable
  references."
- "The syntax should be idiomatic C# and a modern parser implementation (e.g. recursive descent) and not some kind of
  lex/bison emulation in C#!" and "If there are more modern styles of writing high-perf C# parsers out there, that's
  ok too."
- WSL setup: bison, flex and gcc were installed, then readline, zlib and ICU headers, then libreadline-dev and
  pkg-config. The oracle therefore runs in WSL Ubuntu-26.04.
- "Can we add parsing of psql meta-commands later?" Yes: `PsqlMetaCommandSyntax` nodes exist in v1, and full parsing
  comes in M11.
- "PostgreSQL also supports other PLs (PL/SQL, PL/Python, PL/Perl, PL/R). Can we make our compiler pluggable so that we
  can potentially support the same PLs via assemblies implementing them?" This led to the pluggable PL architecture
  (workflow `pl-plugin-design`).

### 2026-10-02: tree editing and API shape
- The user asked when the "non-goals for v1" had been decided (it hadn't; see above) and what the use cases for
  factory, rewriting and incremental reparse are.
- Answer to "what you plan to build (formatter, linter, refactorings, SQL generation, IDE features)": "Probably all of
  it."
- "Can we cheaply have two parsers, one with no per-token allocations and one with a Roslyn-style two-layer tree?"
  Answer: one parser with two tree outputs. Asked whether to adopt it: **"Yes, both public"**.
- "We'd need to cut clear boundaries and use cases and provide good documentation on when to use which one."
- "We should also have good benchmarks (including allocations) to justify the two APIs."
- "I'm still not sure if 'Non-goals for v1 …' was actually the better idea. Can we document the new design for a
  potential v2 and switch back to the initial design?" This led to **v1 source-backed and read-only, with v2
  documented**.
- "Was 'nodes are classes, … don't depend on storage' part of the initial design already? What about the unions?"
  Answered with provenance; this decision log was introduced as a result.

### 2026-10-02: final-review decisions
| Question | Options offered | Answer |
|---|---|---|
| License | PostgreSQL License (recommended) · MIT · Apache-2.0 | **PostgreSQL License** |
| Version control, hosting, CI | git + GitHub + Actions (recommended) · Local git only · Azure DevOps | **git + GitHub + Actions** |
| Name (trademark policy) | Neutral name now (recommended) · PostgreSQL.Parser with approval · Decide before publishing | **Neutral name now** |
| Cancellation | Throw OperationCanceledException (recommended) · Partial tree + diagnostic | **Throw OperationCanceledException** |
| Which neutral name? | PgSql.Parser · Pg.Syntax · Tusk.Sql | **Pg.Syntax** |

Then:
- "The first step should be to persist the plan itself and all the other knowledge … and commit it to git."
- "I just installed the .NET SDK … it needs a computer restart … we should pause the implementation at some point."

## Working-style lessons from planning
- Every design item carries its source (U/R/P). Never present a review's or Claude's proposal as the user's
  decision.
- When a review proposes scoping something out (a non-goal), ask the user before writing it into the plan.
- The user prefers to clarify in conversation when a multiple-choice question does not fit. Rejected
  `AskUserQuestion` prompts meant "let me explain first", not "no".
