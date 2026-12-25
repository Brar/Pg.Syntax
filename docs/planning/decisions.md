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
| Re-pin to the tag `REL_19_0` (`5c839a2a08b9b87a349be97371fac6c5a2873b10`) now, before anything is recorded | U | 2026-12-03 |
| The nonterminal-to-milestone map for the gate sets is drafted by Claude and committed as a proposal for review | U | 2026-12-03 |
| The drafted nonterminal-to-milestone map (`milestone-seeds.tsv`) is approved as it stands | U | 2026-12-04 |
| PL/pgSQL as a later phase, as the first procedural-language plugin; psql meta-commands after it | U | 2026-10-01 |
| Pluggable procedural languages via separate assemblies | U | 2026-10-01 |
| v1 tree: source-backed and read-only, with no per-token allocations; an editable Roslyn-style tree is documented as a potential v2 | U | 2026-10-02 |
| Linear time, no stack overflow, no exception escapes except `OperationCanceledException` on caller cancellation | U | 2026-10-01 / 2026-10-02 |
| Benchmarks that report allocations as well as speed | U | 2026-10-02 |
| Clear boundaries and documentation if two tree APIs ever exist (now part of the v2 document) | U | 2026-10-02 |
| PostgreSQL License, with copyright held by the user | U | 2026-10-02 |
| `git init` (branch `main`, `refs/` ignored); GitHub + GitHub Actions; self-hosted runner for oracle, nightly and perf jobs (the runner was dropped on 2026-12-04, see "2026-12-04, after M1") | U | 2026-10-02 |
| Neutral name **Pg.Syntax** (packages `Pg.Syntax`, `Pg.Syntax.Abstractions`, `Pg.Syntax.PlPgSql`); PostgreSQL's trademark policy requires approval for names using the mark | U | 2026-10-02 |
| First implementation step: persist the plan and all planning knowledge in the repository and commit it | U | 2026-10-02 |
| Pause for a computer restart after that step (the .NET SDK was installed just before the session) | U | 2026-10-02 |
| Node classes with closed category bases; partial-property declarations plus a source generator | P (initial design) | 2026-10-01 |
| `SyntaxNodeOrToken` as a C# 15 custom `[Union]` with non-boxing `TryGetValue` | P (initial design) | 2026-10-01 |
| `SyntaxToken.Value` as a `TokenValue` union (int / numeric text / string / bit string) | P, confirmed by the user (U) | 2026-10-02 / 2026-12-24 |
| Append-only SyntaxKind manifest with explicit values | R (tree review) | 2026-10-02 |
| PostgreSQL-time diagnostic ordering keys; Diagnostic fields; no-position as a first-class value | R (lexer/tree reviews) | 2026-10-02 |
| Exact YYMAXDEPTH reproduction via stack-depth accounting; iterative exprLocation; %nonassoc errors reported at detection | R (plan critique, tree review) | 2026-10-01 / 2026-10-02 |
| v2-readiness constraints (no storage exposed in the public API) | P (follows from the v1/v2 decision) | 2026-10-02 |
| Separate `Pg.Syntax.Abstractions` (SemVer 1.x; stable + experimental tiers; storage-free kernel) | P/R (pl-plugin design + review) | 2026-10-02 |
| The PL host is opt-in and post-parse; CreateFunction-level Utility checks and server-position transposition in M10a | P/R (pl-plugin design + review) | 2026-10-02 |
| PL host work moved off the core v1 critical path (M10a/M10b) | R (pl-plugin review) | 2026-10-02 |
| Contextual-keyword model (`Kind == IdentifierToken` in name slots, `LexicalKind`) plus NameCategory slot metadata | P (from the v2 design, adopted for v1 API stability) | 2026-10-02 |
| Text layer: CRLF/CR/LF only; UTF-16 positions with UTF-8/UTF-32 conversions | P (v2 design) | 2026-10-02 |
| No library recursion over trees; `EquivalenceMode` | P/R (v2 design + reviews) | 2026-10-02 |
| The version policy: the major of `Pg.Syntax` is PostgreSQL's, no new node classes within a major, `Pg.Syntax.Abstractions` has its own 1.x | P/R, confirmed by the user (U) | 2026-10-02 / 2026-12-24 |
| M2 begins with a spike (expressions, parens, minimal SELECT) with a stop-and-ask exit; the capture build is the M0 corpus source | R (final review) | 2026-10-02 |
| Huge inputs: a literal whose buffered bytes reach 512 MiB fails as in PostgreSQL (literal-buffer limit); queries of 1 GiB or more are outside the input domain | U | 2026-11-05 |
| (Two limits since 2026-12-25, U: `OutOfMemoryException` if there is not even memory for the diagnostic, and a walker without a thread.) "No exception escapes" covers all SQL text and all tree navigation; API misuse (null arguments, out-of-range spans, invalid registrations, a core-version mismatch) throws the standard argument exceptions before any work; out-of-memory inside `Parse` becomes a diagnostic through the top-level guard | U | 2026-11-05 |
| PL non-goals: no code execution, I/O or live-catalog access by default; no semantic analysis beyond what validators check syntactically; no sandboxing of providers (trusted in-process code, best-effort containment) | U | 2026-11-05 |
| Oracle corpus: pg_dump of the regression database only, no pg_dumpall | U | 2026-11-05 |
| Fuzz data: the fixed-seed token mutants (about 20k) are committed in full; larger campaigns as seeds plus minimized findings | U | 2026-11-05 |
| The M9 script gate and the `reportErrorPosition` `.out` comparison run in the nightly oracle tier | U | 2026-11-05 |
| Diagnostic severities stay Error/Warning/Notice; library advice is marked by Layer = Advisory and `IsPostgresCompatible = false` | U | 2026-11-05 |
| Whether the PL conformance kit (`Pg.Syntax.Testing`) ships for third-party authors: decided at M10b | U (deferral) | 2026-11-05 |
| The types of the tree are in the namespace `Pg.Syntax`; `Pg.Syntax.Syntax` goes away | U | 2026-12-24 |
| `Diagnostic.Expected` is removed for now | U | 2026-12-24 |
| `ParseTypeName` and its like, `GetRoot<TRoot>`, `SyntaxTree.GetText`, `IsBareLabel` and the extension members stay out | U | 2026-12-24 |
| Embedded languages have trees of their own; v1 reserves no `ExtensionSyntaxNode` | U | 2026-12-24 |
| Recovery knows no forms of other SQL dialects | U | 2026-12-24 |
| Reductions over no tokens do not count for a gate set | P, confirmed by the user (U) | 2026-12-03 / 2026-12-24 |
| The M2 API review: a guide in the repository first, then the open points one by one | U | 2026-12-24 |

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

### 2026-11-05: questions from M0 step 2
| Question | Options offered | Answer |
|---|---|---|
| Q1: literals of 512 MiB or more and queries of 1 GiB or more, which PostgreSQL cannot handle | Emulate the literal limit (recommended) · Emulate neither · Emulate both | **Emulate the literal limit**; queries of 1 GiB or more are outside the input domain |
| Q2: does "no exception escapes" cover API misuse and out-of-memory? | Misuse may throw (recommended) · Nothing escapes, ever · Misuse and OOM may throw | **Misuse may throw** |
| Q3: the PL design's proposed non-goals | Multiple choice: no execution/I/O/catalog · no deep semantic analysis · no provider sandboxing | First "What do you suggest?"; Claude recommended confirming all three, and the user then **selected all three** |
| Q4: replay pg_dumpall in the oracle corpus? | pg_dump only (recommended) · Add pg_dumpall too | **pg_dump only** |
| Q5: committed fuzz data | Mutants in full, campaigns as seeds (recommended) · Seeds only, everywhere | **Mutants in full, campaigns as seeds** |
| Q6: where the checks that need `refs/` run | Nightly oracle tier (recommended) · Commit the scripts only · Commit scripts and `.out` files | **Nightly oracle tier** |
| Q7: ship the PL conformance kit for third-party authors? | Decide at M10b (recommended) · Ship it with M10b · Keep it internal | **Decide at M10b** |
| Q8: severities for library-only diagnostics | Keep the plan's three (recommended) · Add a Suggestion severity · Decide at the M2 API review | **Keep Error/Warning/Notice** |

## Open questions from M0 step 2 (2026-11-05)

Writing the normative docs (`docs/design/`, `docs/grammar-spec/`) surfaced these. Nothing here is decided; the docs
mark each place.

### For the user

All eight were answered on 2026-11-05: see the decision log and "2026-11-05: questions from M0 step 2"
above. Q7 (shipping the PL conformance kit) is deferred to M10b.

### For the M2 API review (recorded, not decided)

(2026-12-24: the user has decided the first item, the union and the namespaces, and moved the node shapes and `RoleId` to their
milestones; see "all open questions" below. The text API is built as one, P.)

- The `ExtensionSyntaxNode` seam versus separate embedded trees (already open in the plan).
- The text API differs between `pl-plugins.md` (`SourceText`, `GetLines`) and `syntax-tree.md` (`string Text`,
  `TextSpan`, `LineMap`); `FindToken` cannot be a covariant override because `SyntaxToken` is a struct.
- v1 API items a v2 would have to keep: `SyntaxList.AsSpan`, the `TokenValue` union (P), the `EquivalenceMode` shape,
  and `RoleId` in `NameCategory` (the v2 design adds it; the plan's v1 list lacks it).
- Namespaces: the plan's folder layout gives `Pg.Syntax.Syntax`.
- Node-shape proposals made while applying reviews: separate optional slots in `func_arg` (R-07-OC-2); END/ABORT as
  keyword variants of COMMIT/ROLLBACK (R-09-OC-1); option lists generic per the plan (grammar-spec README, rule 26).
- The v2 design's `Finalize` collides with `object.Finalize`.

### For the oracle (M0 step 6)
- [`../grammar-spec/README.md`](../grammar-spec/README.md), "Open points for the oracle", and the lexer vectors marked
  "derived in M0 step 2".

### For later milestones
- M0 step 3: resolved on 2026-11-12. The user installed the GA SDK 11.0.100 ("I've just installed .NET SDK 11 which was
  released yesterday"), and `global.json` pins it, as the plan prescribes for GA.
- M0 steps 5–6: measure the committed traces and the LR-state suite (estimated 50–100k inputs) against the 50 MB cap.
  Step 5 measured the suite: 60,985 inputs, 2.1 MB of text (see "M0 step 5" below). The traces follow in step 6.
- M9/M11: if the psql emulator interpolates variables or evaluates `\if` before M11, the script entry state of
  `v2-editable-tree.md` (EF-A8) is incomplete.
- M10b: the PL/pgSQL keyword headers need vendoring too; the plan's vendor list names only `kwlist.h` and
  `errcodes.txt`.

### Corrections made to `plan.md` in M0 step 2 (facts checked against the sources, not decisions)
- gram.y has 59 live `%prec` uses (planning counted 61, including two commented-out lines) and 94 check sites
  (89 `ereport(ERROR)` plus 5 `parser_yyerror` calls; planning counted 96, including the `#define` and
  `base_yyerror`).
- The editable-tree workflow rejected 13 fixes, not 14.
- The commit pin is labelled R, as in the decision log above (it was listed under "User decisions").
- At first call, an SQL function reports body errors as Internal/Body (functions.c `sql_compile_error_callback`);
  the plan's "Cursor/Body, untransposed" holds for PL/pgSQL.
- "Detailed designs" now says the docs are written (M0 step 2) and that the planning journals were deleted by the
  transcript cleanup.

## M0 step 3 (2026-11-12): choices made while bootstrapping

None of these is a user decision. Each is Claude's choice (P) within the plan, open to change.

| Choice | Why |
|---|---|
| BenchmarkDotNet `0.16.0-preview.2` | The stable 0.15.8 fails on .NET 11 ("GetRuntimeVersion not implemented for NotRecognized"). Benchmarks never ship; move to the stable 0.16.0 when it is released. |
| Projects created now: Abstractions, Pg.Syntax, Generators, Tests, Benchmarks, plus the smoke library and its NativeAOT runner | The others in the plan's layout are created with their first content: PlPgSql (M10b), Testing (M10a), GrammarTools and OracleRunner (M0 steps 5–6), samples (M9). An empty shipped package would otherwise be packed. |
| `Pg.Syntax.Generators` is not packed yet | It becomes the development-only package once it has users outside the repository (the PL plugins). |
| The generator adds the marker attributes to each compilation; the conditional symbol is `PGSYNTAX_CODEGEN` | Each language's assembly needs them; the name follows the project name (`syntax-tree.md` §2.1). |
| `LICENSE`: "Copyright (c) 2026, Brar Piening" | The user decided the license and that they hold the copyright (U); the exact wording of the line is Claude's, taken from the git identity. |
| Test culture through `PGSYNTAX_TEST_CULTURE` (a module initializer in the test assembly) | The tr-TR CI leg then works the same on every OS, and a test fails if the culture was not applied. |
| `.editorconfig`: Roslyn's naming (`_field`, `s_staticField`), labels at the indentation of their loop, naming and culture rules fail the build | The plan asks for EnforceCodeStyleInBuild and culture rules as errors; the rest is convention. |
| CI also checks formatting and runs every benchmark once | Cheap guards; throughput itself is gated only on the reference machine (plan). |

Known gap: CA1305 does not flag number formatting inside interpolated strings. Product code that builds
PostgreSQL messages must format numbers with the invariant culture; M1 needs a test or analyzer for it.

## M0 step 4 (2026-11-12): choices made in the kernel and generator skeletons

None of these is a user decision. Each is Claude's choice (P) within the plan and the designs, open to change;
the public API is reviewed and frozen at M2.

| Choice | Why |
|---|---|
| Kernel skeleton scope: navigation only (tree, node, opaque token, node-or-token union, child list, facts, `TextSpan`, minimal `SourceText`) | The plan asks for a skeleton in M0. Diagnostics and text positions belong to M1; lists, trivia and classification to M2; the PL host types to M10a. |
| `FindToken` is non-virtual with a protected `FindTokenCore`; languages add a typed `new FindToken` | A struct return type cannot be a covariant override (the open M2 item). |
| `[assembly: SyntaxLanguage("name", KindEnum = "…", Namespace = …, NodeBase = typeof(…), NodeOrToken = typeof(…))]` | The generated kind enum cannot be referenced by `typeof` in an attribute, so it is named by a string. |
| Manifest format `<number> <Name> [description]`; suffix-based ranges; keyword kinds named from the keyword text | The design fixes the ranges and the append-only rule, not the format. |
| Core token-kind names and numbers (for example `AsteriskToken = 50`, trivia from 500, keywords from 1000 in kwlist order) | lexer.md names most kinds; the rest follows Roslyn's names. Nothing is released, so they can still change. |
| `KeywordCategory` (None, Unreserved, ColumnName, TypeFunctionName, Reserved) as a public enum of the core | The plan gives tokens a keyword category; the names follow kwlist.h. |
| Generator tests on Roslyn 4.12 with direct assertions; no Verify snapshots yet | NuGet has no Roslyn that matches the SDK's compiler (5.12) yet, and the output still changes. Snapshots come at M2. |
| Vendored files are pinned by SHA-256 in `FILES.tsv`, plus a byte comparison with upstream when `refs/` exists | `dotnet test` must not need `refs/` (plan). |
| PublicApiAnalyzers are not added yet | They pay off once the API is frozen (M2). |

For the M2 API review, in addition to the list above: the name clash between the kernel's `SlotCount`/`GetSlot`
and the typed per-node members of `syntax-tree.md` §2.2.

## M0 step 5 (2026-11-12): choices made in the oracle, OracleRunner and GrammarTools

None of these is a user decision. Each is Claude's choice (P) within the plan and `docs/design/oracle.md`, open to
change. Where the real oracle disagreed with the design, the design was corrected (plan: the oracle wins).

| Choice | Why |
|---|---|
| The files under `tools/oracle` are the listings of `oracle.md`, kept equal by `tools/planning/sync_listings.py` (the files win) | The design carries 1,500 lines of code. Two hand-kept copies would drift. |
| `capture.sh` and `deparse.sql` are new files; the capture cluster is created with the OS user as bootstrap superuser and also listens in `/tmp` | The design describes the capture in prose. PostgreSQL's suites assume the bootstrap superuser (privileges, sequence), and dblink and postgres_fdw connect from inside the server with the defaults. With both, every suite passes during the capture. |
| `deparse.tsv` covers views, rules, triggers, the functions outside `pg_catalog` and `pg_catalog`'s functions with an SQL-standard body | The 3,000 internal functions of `pg_catalog` would add nothing but `LANGUAGE internal` lines. |
| `oracle.sh artifact <name>` hands out the build's grammar files | The design read them through `\\wsl.localhost`. A command works the same in WSL and on native Linux. |
| The committed grammar data keeps `pg=… bison=… flex=…` of the build stamp | The module hash changes with every script edit, the tables do not. |
| `elog(ERROR)` in `SplitColQualList` is listed as an `internal` site, not as a check | It guards a state the grammar cannot produce. The plan's 94 check sites are the 89 `ereport(ERROR)` and 5 `parser_yyerror` calls. |
| Coverage sentences: a first-terminal table makes `_LA` tokens get their followers; rules whose shortest sentence violates a check are steered by `coverage-bans.tsv`, which `grammar tune` writes with the real oracle; three rules need hand-written spellings (`coverage-manual.tsv`) | The design names "k-next-shortest expansions" and manual overrides. The trace build tells exactly which action raised, which makes the search mechanical. |
| A rule that only an erroneous input reduces gets an error-path sentence (`opt_with: WITH_LA`); `stmt: CreateAssertionStmt` is recorded as unreachable | The design assumed that every rule is reduced by some accepted sentence. These two are not: the first by the lookahead filter, the second because `CREATE ASSERTION` always raises. |
| LR-state suite: all shifts of a state count as one action; keywords are split by category (and label kind) only where the state treats keywords differently; other tokens share one kind | Taken literally (every shift target its own group, every token its own kind), the suite has 610,380 inputs and 21 MB of text, against the design's estimate of 50–100k. This grouping gives 60,985 inputs (2.1 MB). |
| Keyword matrix: the five name nonterminals (`ColId`, `type_function_name`, `NonReservedWord`, `ColLabel`, `BareColLabel`), each in its three cheapest contexts | The design says "about 8k inputs"; this gives 6,487 (`BareColLabel` has one context). |
| Depth suite: one cycle per (rule, recursive slot); outcomes are checked on the oracle without traces; a cycle that PostgreSQL stops with a check is still part of the suite | A trace of a 30,000-token input is megabytes long. For a cycle the oracle does not confirm, depth 8 goes through the trace build, which shows the check. |
| The action-timing suite (oracle.md 6.5) will be built in step 6 from the recorded spec tests: every recorded input whose error comes from a check site, with junk followers appended | The design generates violating sentences from "action hints" in the action text. The 600 spec tests already violate each check on purpose, and their recorded `~src` says which site fired; a missing site then shows as a gap. |
| Token mutants and the milestone gate sets are not built in step 5 | Mutants need the corpus as seeds, gate sets need recorded traces and a nonterminal-to-milestone map, which does not exist yet (see below). |
| `OracleRunner` holds the direct client (batches, COPY text, parallel calls); the crash protocol with retries and bisection comes with `record` | Step 5 needs calls that either work or fail loudly. The protocol belongs to recording (step 6). |
| Tests reference the `OracleRunner` project for its formats | The formats need tests, and a library for four small types would be one more project. |

Open after step 5:
- **A nonterminal-to-milestone map** (743 nonterminals to M2–M8) is needed before GrammarTools can compute the gate
  sets of the plan's exit rule. The plan describes the milestones by area; nobody has assigned the nonterminals yet.
  (Drafted in step 6 at the user's request; see "M0 step 6" below.)
- The LR-state suite reaches 73,802 of its 75,597 combinations. The rest are (state, token) pairs that bison only
  meets after particular reductions; a second access path per state could reach some of them.
- Measured for the 50 MB cap: LR-state suite 2.1 MB of text, keyword matrix 0.1 MB, coverage 0.1 MB. The depth
  inputs (100 MB as text) are recorded as generator specs, as the design says.

## M0 step 6 (2026-12-03): the re-pin, and choices made in recording, extraction and reporting

### Questions asked of the user, with the answers chosen

| Question | Options offered | Answer |
|---|---|---|
| The gate sets need a map from the 743 nonterminals to milestones M2–M8. How should it come into being? | Claude drafts it (recommended) · Defer to the M2 start · I write it myself | **Claude drafts it**, as a reviewable table marked as a proposal |
| Upstream released 19.0 (`REL_19_0`); the grammar files are identical to the pin. When should the re-pin happen? | Re-pin now (recommended) · After step 6, as its own step · Stay on the current pin | **Re-pin now**, before anything is recorded |

The second question was asked because moving the pin edits `vendor/postgresql`, which the permission system had
blocked.

### Choices (P)

None of these is a user decision. Each is Claude's choice within the plan and `docs/design/oracle.md`, open to
change. Where the real oracle disagreed with the design, the design was corrected (plan: the oracle wins).

| Choice | Why |
|---|---|
| **The nonterminal-to-milestone map** (`milestone-seeds.tsv`): every statement by the plan's milestone lists; WITH, grouping sets, the WINDOW clause, locking, INTO, JSON_TABLE and XMLTABLE to M3; the PL/pgSQL modes to M8; every other nonterminal to the earliest milestone that reaches it | The user asked for a draft. The plan names areas, not nonterminals. Doubtful lines: CREATE TABLE AS in M5, ALTER TYPE … ATTRIBUTE in M6, CREATE ASSERTION in M7, `OVER (…)` in M2 (it is part of an expression) but the WINDOW clause in M3, type-name mode in M2 (it reduces only `Typename`) |
| A record's gate set ignores reductions over no tokens | Every SELECT reduces the empty `into_clause` and `window_clause`; counted, they would put every SELECT into M3. This is a reading of the plan's exit rule, so it is part of the proposal |
| The golden files are read from the repository by the tests, not copied to the output | The design said to copy. The vendored files are read the same way, and a copy per configuration would triple 39 MB |
| `~lex` has one hash when both streams agree; `~tree` is not recorded; the evidence of a crash is printed, not stored | Size, nothing can use a tree hash yet, and a golden file must not hold process ids and times |
| `extract` and `generate` record in the same run; `record` re-records the committed inputs | The design had separate steps with unrecorded inputs in between. The committed files already hold every input, and the capture differs from run to run |
| Capture: one file per test, the sessions of an isolation test in one file, an input owned by the first file in path order, `.seq` for the `pg_regress` tests only | Deterministic and small; the script gate reads only those sequences |
| Capture texts are neutralized: the recording user's name becomes `postgres`, the build's paths `/pg` and `/pgo` | The capture contained the OS user's name about 1,300 times and local paths. The corpus must not depend on who recorded it, and must not carry a machine's names |
| Static sources also take the extension scripts of `src/test/modules` and `src/pl`; `euc_tw.sql` is left out | More scripts for no cost; .NET has no decoder for EUC_TW |
| `vectors` reads the documents' vectors mechanically and compares each expectation with the oracle; `lexer.pgo` is the lexer vectors with full dumps | The plan asks that every vector is recorded before the docs are used. Mining the corpus for further token forms is left to M1 |
| Large vectors are generator specs (`gen:concat`), and the vectors above 4 MB are not recorded | They test this library's limits, not the grammar |
| The structural rule set: the non-unit rules of `a_expr`, `b_expr`, `simple_select`, `select_clause`, `select_no_parens`, `select_with_parens`, `joined_table` and `table_ref` | The design says "operators, set operations, joins and clauses" |
| The trace data is two lines per accepted record of the natural corpus and per coverage sentence (heights at the shifts, structural reductions with spans), gzipped per corpus part | The design fixes the content, not the format |
| The action-timing suite takes every recorded input that reaches a check, plus hand-written inputs for sites nothing reached (`action-seeds.tsv`) | A gap is closed by an input, not by an exception |
| Mutants: nine operators, SplitMix64 with seed 19, seeds of at most 300 characters | The design names the operators; the generator must give the same mutants on every runtime, and the user's 20,000 mutants must fit the size cap |
| `report` gives denominators, and the baseline holds agreement 0 | There is nothing to compare with before M1. The file and its test exist so that the first measurement starts from true numbers |
| `drift` also lists files the designs cite, without failing on them | The plan's five files did not change, but `exprLocation` did after the tag |
| Left for M1 and M2: the comparing tests, screening and larger fuzz campaigns, lexical fuzzing, `regressions.pgo`, `explain`, `minimize`, `adopt`, `bench`, triage, `trend.csv`, `verify --out` | Each needs the C# lexer or parser |

### Open after step 6

- **The milestone map**: approved by the user on 2026-12-04 ("1. Approved.", in answer to "Your review of the milestone map"). **The empty-reduction rule** was a separate proposal, the approval did not name it, and it stays P (`tests/Pg.Syntax.GrammarTools/Data/REL_19/milestone-seeds.tsv`, 143 lines; the derived table is `milestones.tsv`). After a change: `OracleRunner grammar milestones`, `OracleRunner trace`, `OracleRunner report --update-baseline`.
- **Size**: 42.5 MB of the 50 MB cap are used. The LR-state suite is 11 MB, the capture 18 MB. Later additions (minimized findings, more lexer vectors) are small, but another suite of the LR-state suite's size would not fit.
- **One check site is dead code** (gram.y:19785). The plan's "94 check sites" are 93 that an input can reach.
- **19.1**: `REL_19_STABLE` added `check_stack_depth()` to `exprLocation` after the tag. When the pin moves to 19.1, deeply nested expressions in checked positions may report "stack depth limit exceeded" where 19.0 reports the check's error. The plan's iterative `exprLocation` would then need a limit.
- **Between the pins**, files that `pl-plugins.md` cites changed (pg_proc.c, functioncmds.c, extension.c, pl_comp.c). None is parser code; the document's facts need a re-check at M10a.
- **The script gate (M9)**: test names repeat across suites, and the capture does not record the database, so such tests share a sequence (oracle.md 4.7).
- **A statement's location can be −1** (the empty PL/pgSQL expression). The tree design has to allow for it (M8).
- **Never run**: the nightly workflow, the CI workflow and OracleRunner's Linux host. They need the GitHub repository and the runner.

## 2026-12-04: the GitHub repository, and the approval of the milestone map

| Question or event | Options offered | Answer |
|---|---|---|
| "Continue. 1. Approved." (in answer to "Your review of the milestone map") | — | **The milestone map is approved as drafted.** M1 starts. |
| "How should I name the repo?" | Claude recommended `Pg.Syntax`, with `pg-syntax` as the alternative | The user created **`https://github.com/Brar/Pg.Syntax`** (public, SHA-256 object names) |
| GitHub's repository was created with an MIT LICENSE; which license should the repository carry? | PostgreSQL License (recommended) · MIT | **PostgreSQL License**, as decided on 2026-10-02 |
| GitHub's repository uses SHA-256 and has an initial commit; the local one used SHA-1. How to join them? | Convert and replay on top (recommended) · Convert and force-push · Recreate the repo as SHA-1 | **Convert and force-push**: the local history replaces GitHub's initial commit |
| Which author address should the published commits carry? | Keep the address as it is (recommended) · GitHub's noreply address · Do not push yet | **Keep the address as it is** |
| How should later commits reach GitHub? | Push each verified commit (recommended) · Push at the end of a step · Only when asked | **Push each verified commit** |

What was done: the local history was converted with `git fast-export | git fast-import` into a SHA-256 repository.
Authors, dates, messages and every file change are identical; **every commit id changed**. Ids quoted before this
date (in session notes or reports) are SHA-1 ids of the old repository, which is kept in the gitignored
`artifacts/git-sha1-backup-2026-12-04`.

Claude's additions (P): a short `README.md`, because the public repository had none after the force push, and a
guard in `nightly.yml` so that the nightly job only runs once the repository variable `ORACLE_RUNNER` is `true`.

The first CI run failed in two places, and the second (run 47226957927) passed on all six jobs. With that the last
M0 exit condition, "CI runs", is met. The nightly workflow still waits for the self-hosted runner.

## M1 (from 2026-12-04): choices made in the lexer

All of these are Claude's (P) and open to change.

- **The lexer is internal.** `Pg.Syntax.Lexing` has no public type: the plan's public surface is the tree (M2), and
  `KeywordTable` becomes public with the plug-in API (M10a).
- **`src/Pg.Syntax.Testing`** is created now, as the plan's "shared test utilities": the tests, the benchmarks and
  OracleRunner reach the lexer through it (`CanonicalLexerDump`). `Pg.Syntax` grants `InternalsVisibleTo` to it and
  to `Pg.Syntax.Tests`; the architecture test allows exactly these. It is not packed.
- **A malformed number** (L-17, L-18) is a `NumericLiteralToken` with `HasLexError`, not an integer token: an
  integer token carries its value, and such a token has none. lexer.md §5.3 says "the nominal kind".
- **CS1573 is off in `src/`** (a parameter without a `<param>` tag where another has one). CS1591 still demands
  documentation on every public member.
- **scan.l is test data, not a vendored file.** The reference model needs scan.l's patterns where no PostgreSQL
  clone exists (CI). The plan lists `vendor/postgresql` as `PG_COMMIT`, `kwlist.h` and `errcodes.txt`, so scan.l
  goes where the grammar's build artefacts already are: `tests/Pg.Syntax.GrammarTools/Data/REL_19/scan.l.gz`,
  written by `OracleRunner grammar import` from the pinned commit of the clone.
- **The reference model is the core lexer only.** It models scan.l, as the plan says. parser.c's filter has no
  second model; the vectors, the mutants and the differential fuzzing against PostgreSQL cover it.
- **`fuzz/lexer.pgo`**: the first 10,000 inputs of the fixed-seed campaign (9,772 distinct) are committed in
  full, 1.8 MB, so every test run replays them against both the lexer and the model. Larger campaigns are run
  and not stored. The file's records also carry PostgreSQL's parse result, so they join the fuzz stratum of the
  parser's gates.
- **`OracleRunner` references `Pg.Syntax.Testing`**, and through it the product: the fuzzing and (next) the
  report compare the lexer with the oracle.
- **`oracle.sh start` leaked its lock to the server** (found on 2026-12-04; in the script since M0 step 5): a server
  started through `start` inherited the lock's descriptor and held the lock for as long as it ran, so every later
  call waited 300 seconds and failed. Until then every server had been started by a build, which takes another
  path. Fixed with `9>&-`; all three builds were rebuilt (module stamp `aecf3d7026b2c1b8`).

- **Throughput below the estimate.** The plan estimates 300 MB/s or more for the lexer; the natural corpus gives
  257 MB/s after a first tuning pass (lexer.md, "M1 findings"). The estimate is no gate. Claude stopped tuning
  there: the remaining cost of large inputs is the allocation and the copy of the token array, which M2's tree
  design decides. The user accepted this for now on 2026-12-04 ("Ok").
- **No golden files for PL/pgSQL token dumps.** The token oracle for PL/pgSQL's keyword list is the oracle
  function `pgo_lex_pl`, the differential command, and the model over that list in the test run. Storing such
  dumps would add a field to the `.pgo` format; that is left to M10b.
- **The scan.l model lives in GrammarTools** (`Flex/`), beside the grammar oracle: both are test-only models of
  PostgreSQL's generated code, and OracleRunner needs both.
- **`SmokeChecks.UnionDoesNotBox`** (M0 step 3) takes the best of three measurements. It failed once in about
  twenty full runs with an allocation that was not its own.

- **A time limit is a weak test of linear time.** `LexerScalingTests` first used inputs of one megabyte and a limit
  of ten seconds; a quadratic case with vectorized steps passed it locally and failed only on CI. It now uses four
  megabytes and eight seconds. A count of operations would be a stronger test than a clock; none exists yet.

### Open after M1

- **For the user**: the go-ahead for M2 (asked on 2026-12-04: "not today", then "next week"). M1 is confirmed.
  (2026-12-22: see "M2 spike" below for how the work began.)
- **For M2**:
  - Who owns the token array (the lexer copies it once today), and whether the lexer's truncation notices after
    the first error are dropped or kept as recovery information (lexer.md §8.3).
  - The text after U+0000 as trivia of the end token (lexer.md §1.3).
  - Values of tokens that are too large (A-01): `Utf8Sink` cuts a value off at the size of an array.
- **Unchanged from step 6**: the rule that reductions over no tokens do not count for a gate set is still Claude's
  proposal; BenchmarkDotNet is a preview version; `exprLocation` changes with 19.1.
- **Size**: 42.3 MB of the 50 MB cap (file sizes). Step 6 noted 42.5 MB, which was disk usage; by file sizes it
  was 40.4 MB then.

## 2026-12-04, after M1: the user's answers

| Question or event | Answer |
|---|---|
| "Routinely document bugs found on the way in a .gitignored folder (they might be CVEs) with an individual document per bug" | Done: `bugs/`, outside git, with its own rules, template and index. CLAUDE.md has the routine. |
| Claude: some passages of committed files could be removed only by rewriting the pushed history, "so I left it alone" | **"Do that."** The passages were reworded in every commit and the history was force-pushed; every commit id changed again. The repository before that is in the gitignored `artifacts/git-backup-2026-12-04-before-history-rewrite`. |
| Should Claude look up or report what `bugs/` records about other software? | **No.** |
| Is 257 MB/s acceptable for now, or more tuning before M2? | **"Ok."** |
| The self-hosted runner: register it, or drop it and keep the oracle checks manual? | **Drop.** The runner had come into the plan as one clause of the option chosen for "How should version control, hosting and CI be set up?" (2026-10-02) and was never discussed on its own. `nightly.yml` is removed; the oracle tier is run by hand. |
| May M2 begin? | **"not today."** Later that day: **"Next week."** |
| Is M1 done? | **"Yes, I guess."** M1 is confirmed. |
| Should more be done about the history that was replaced (it stays reachable on GitHub for those who have an old commit id)? | **"No. It's probably fine."** |

What follows from the runner decision (P): the oracle tier is a list of commands in CLAUDE.md, to be run after work
on the lexer, the parser, the corpus or `tools/oracle` and before a milestone is reported done. Nothing checks
upstream drift on its own any more; `OracleRunner drift` has to be run.

## M2 spike (from 2026-12-22)

| Question or event | Answer |
|---|---|
| The user, on 2026-12-22: "Let's use up the remaining token budget here so that I can reset it afterwards. This means foreground work only, so that we don't loose anything when the budget ends." | Claude took this as the go-ahead for M2 ("May M2 begin?" had been answered "Next week." on 2026-12-04) and said so before starting. **The message does not name M2: that reading is Claude's (P).** Work is done in the foreground only (no background agents or commands), and each verified part is committed and pushed. |
| The user, on 2026-12-22, while the spike ran: "Pause after M7 is committed." and "...and pushed." | Claude finished the grammar of M7, which was the last part of gram.y, committed and pushed it, and stopped. |

Choices made in the spike. All of them are Claude's (P) and open to change; the plan says that nothing is frozen
before the spike passes.

- **The spike builds no tree.** `Pg.Syntax.Parsing.Parser` decides what PostgreSQL accepts, where its first error
  is, and how high bison's stack is; its procedures return only what later decisions and checks need (whether an
  operand is a row, how many elements it has, its first token). The plan's spike list is "a_expr/b_expr/c_expr,
  ParseParen and a minimal SELECT, with LR accounting, ordering keys and trigger policies"; nodes need the
  generator's node model, which the plan freezes only after the spike. Node construction is added to these
  procedures afterwards.
- **The spike's gate is a list of rules** (`tests/Pg.Syntax.Tests/Parsing/spike-rules.txt`), not a list of
  nonterminals: several nonterminals are implemented in part (a SELECT without FROM). A record of the corpus is in
  the gate if bison reduces only listed rules on it and, where bison stops, the rules it had begun are listed.
  The plan's exit rule is worded for nonterminals; this is its finer form for the spike.
- **"Not implemented" is an outcome of its own.** Where the parser meets grammar it does not have, it says so
  instead of guessing. Inside the gate that counts as a failure. An introducing keyword is shifted first (FROM,
  `::`, GROUP BY), so that an error PostgreSQL finds right after it is still reported.
- **The stack heights compared are those that can decide "memory exhausted"**: the height after every shift, and the
  highest push of an empty rule since the shift before. The design (syntax-tree.md §3.7) compares the highest push
  of any kind between two shifts; a reduction of a rule with symbols never raises the stack above the shift before
  it, so it cannot be the push that exhausts it, and following it would mean closing every one-symbol rule of
  gram.y in the parser.
- **The filter's five token kinds** (NOT_LA and its like) are constants outside the kind manifest
  (`ParserKinds`), so no token of a tree can have them and name tests never accept them.
- **The large-stack retry** is the simple form of syntax-tree.md §5.1: when the stack runs low the parse stops and
  runs again on a thread with 256 MB. Preselection by bracket depth, the worker contract and the hard cap are left
  for M2 proper.
- **An operand carries its PostgreSQL location.** Some checks point at `exprLocation` of an expression (the first
  sort key of a second ORDER BY). Without nodes the parser computes that value while it parses, by the rules of
  nodeFuncs.c and of the gram.y actions that build each node (parentheses leave no node; a subscripted value has
  none; `x AT TIME ZONE z` is at AT). The plan's `PgLocation` over the tree replaces this when nodes exist.
- **Two types are compared by a text that stands for PostgreSQL's node** (`TypeIdentity`), for the one check that
  asks whether two types are equal (an ordered-set aggregate's VARIADIC arguments): INT and INTEGER are the same
  node, INT and INT4 are not. It covers the numeric keyword types and plain names with modifiers and array bounds;
  for the bit, character, time and interval types the parser says "not implemented" unless the tokens are equal.
  With the tree this becomes a comparison of nodes.
- **`LalrSimulator` (GrammarTools) can stop where the lexer failed** and shows its stack, so that the gate can tell
  which rules bison had begun.
- **The spike went on to the whole grammar.** After M2's grammar Claude added, part by part, the statements of
  M3 to M8, until every rule of gram.y was listed (2026-12-22). The user had asked to use up the budget with
  foreground work; that the work was grammar breadth is Claude's choice, because it needs no decision of the
  user and the procedures stay when nodes are added. No milestone is done by it.
- **Statements that share a beginning are parsed once**, and the token after the shared part chooses: CREATE TABLE
  and CREATE TABLE AS; the ALTER statements of a kind, where RENAME, OWNER TO, SET SCHEMA and DEPENDS ON
  EXTENSION (four statements in gram.y, 112 rules) are tails after the object's name.
- **A CREATE statement is parsed with its context** (statement, EXPLAIN, element of CREATE SCHEMA), which decides
  what it can be and where an error lands.
- **The detail of an error is part of the outcome.** `RenderedDiagnostic` got a `Detail`, and the gate compares it.
  Only the errors of a publication's object list have one.

Found on the way: **a check's trigger can depend on how the construct before it ended**, not only on the rule
that holds the check. The checks of a select's tail (insertSelectOptions) and of a PL/pgSQL assignment come after
the next token is read, unless the select ends in a clause that ends in a keyword (FOR READ ONLY; OFFSET n ROWS
or FETCH … ONLY as the second limit clause): then bison reduces all the way without reading, and `r.*.f := 1 FOR
READ ONLY` reports `improper use of "*" at or near "ONLY"`. The procedures that parse such clauses say how they
ended, and the check takes its trigger from that. The plan's trigger policy is keyed by production and
alternative, or by call site; this is the call-site case, found by the action-timing suite.

Found on the way: where bison meets a token it cannot use, it may first reduce empty rules by default, each of which
pushes. At the stack limit such a push reports "memory exhausted" instead of the syntax error. (Open when the spike
ended; done on 2026-12-23, below.)

### 2026-12-22, after the spike: the user's answers

Asked one by one through `AskUserQuestion`, each with its context and Claude's recommendation first. The user
chose the recommended option each time. These four are user decisions (U).

| Question | Answer |
|---|---|
| Has the M2 spike passed? (The plan's exit condition was measured as met; the oracle tier was not run that day; the triggers of the DDL grammar's empty rules are unverified, which is outside the spike's list.) | **"Passed."** M2 proper may begin and its design may be settled step by step. The oracle tier and the triggers are follow-ups, not conditions. |
| What should come next in M2: the tree, recovery, or hardening the recognizer first? | **"The tree."** The node model from the generator and token storage first, then node building in the existing procedures for expressions and SELECT. The three design points open for M2 (who owns the token array, the text after U+0000 as trivia, token values that are too large) go to the user one by one before Claude builds on them. |
| Should the milestone gate sets (`gates.tsv`) be computed from every rule bison had begun on its stack, instead of only from the top state? | **"Change the rule."** A record belongs to the earliest milestone that covers every rule bison had begun anywhere on its stack. 1,207 records move from M2 to later milestones. To do: change OracleRunner, run `OracleRunner trace` and `report --update-baseline`, reword the exit rule in the plan. |
| A test that checks, for every empty rule the parser pushes, whether bison had read the next token? | **"Add it before the tree."** The comparison goes into the gate (the grammar oracle knows it at each empty reduction, the parser records what it assumed), on all corpus records, and every trigger that differs is fixed. |

### 2026-12-23: the two follow-ups

| Question or event | Answer |
|---|---|
| The user, on 2026-12-23: "Resume. Multi-agent background work is possible again." | The go-ahead for the work after the spike. "Foreground work only" of 2026-12-22 no longer holds. |

Two of the decisions of 2026-12-22 are applied. The user wanted the trigger test before the tree; doing the gate-set rule
before it as well was Claude's order (P).

- **The trigger test.** The gate compares, at every push of an empty rule, whether bison had read the next token.
- **The gate-set rule.** `gates.tsv` counts every rule bison had begun anywhere on its stack. 8,670 records
  moved to a later milestone, 3,431 of them out of M2. The question to the user had said 1,207: that number came from
  the spike's rule list, which already held CALL and the PL/pgSQL modes, and those belong to M8 by the map. The M2
  gate set has 57,743 records now.

Choices made on the way, all of them Claude's (P):

- **The gate compares more than the decision named**: every shift and every push of an empty rule in order, also those
  between the last shift and a syntax error, and for an action's error whether bison had read on. 12,119 of the
  180,323 records differed in some step. Nearly all concern only what is reported at bison's stack limit.
- **Random walks over bison's automaton** (`RandomWalks`, `ParserModelTests`), judged by the grammar oracle, in every
  test run. The corpus shows a state in few surroundings; the walks found three wrong outcomes it does not show, one of
  them a statement PostgreSQL accepts and the parser rejected.
- **`OracleRunner fuzz parser`** sends walks and token mutants to PostgreSQL. oracle.md §6.7 had planned such campaigns
  with a screen in front; PostgreSQL answers 20,000 inputs a second, so every input goes there.
- **`regressions.pgo`** (planned in oracle.md §6.7) exists, with the findings of this day and neighbours of them: 221
  inputs.
- **A review by agents** (one of the harness, one of the documents, three that hunted for differences with 100 million
  systematic inputs) followed the first version of all this. It found the two parser mistakes named in syntax-tree.md,
  and 14 confirmed points in the harness and the documents; all are fixed. The most important: a record that fell out of
  the gate had passed silently, and now fails the test.
- **Two types are compared part by part** (`CompareTypes`), no longer by a text (`TypeIdentity`, above). "Not
  implemented" is left only where type modifiers are expressions and written differently.
- **For a record that ends in an action's error, the rules in progress count too**, not only the raising rule. Where
  several rules begin alike, all of them count, as they already did for the state at the top of the stack.
- **The tests judge the corpus once, in parallel**, and take bison's steps from the grammar oracle directly, not from its
  textual trace.

### 2026-12-23, before the tree: the user's answers

Asked one by one through `AskUserQuestion`, each with its context, the measurements and Claude's recommendation first.
The user chose the recommended option each time. These three are user decisions (U).

| Question | Answer |
|---|---|
| Who owns the token array? (Measured: the lexer's one copy costs 1 to 3 ns per token up to 1,000 tokens and 5 to 7 ns from about 10,000 on, beside 20 ns for lexing.) | **"Tree takes the exact array."** One copy, as today; then the tree owns the exact array. Large scripts keep the slower lexing. It is internal and can change later. |
| What happens to the text behind a U+0000? | **"Trivia of the end token."** It hangs on the end-of-file token as `NulTailTrivia`, with the library's warning; it is no error. The tree still gives back the whole input. |
| What value does a literal have that is too large for PostgreSQL (A-01)? | **"Always the whole value."** The best value there is, with the error on the token, like every other faulty token. Done on the same day: values are decoded into UTF-16 and never cut (checked once with a literal of 800 million characters). |

### 2026-12-23: the tree, first part

The user said "Continue" after the three answers above. Choices made since then, all of them Claude's (P) and open at the
M2 API review:

- **The node catalogue** (`src/Pg.Syntax/Syntax/Nodes`, 203 kinds): one set of nodes for the grammar of M2 and M3, made
  from the node mappings of the spec. M3's queries came along, because M2's procedures already parse them; so did the
  PL/pgSQL modes of M8. M3 and M8 are not done by that.
  - `TypeNameSyntax` is a node with a `SimpleTypeNameSyntax` in it, not a category (syntax-tree.md §1.9 had it as one).
  - Every pair of parentheses is a node, around expressions, queries and joins.
  - ORDER BY, LIMIT and the like make a `QueryWithClausesSyntax` around the query. LIMIT, OFFSET, FETCH and the locking
    clauses are one list in the order of the text, because PostgreSQL takes them in several orders.
  - An operator is one of two slots: a token, or `OPERATOR(...)`.
  - `overlay(a, b)`, `json_object(a, b)` and the like without their special syntax are ordinary calls.
- **`UnmodeledStatementSyntax`**: until a statement has nodes of its own, the tree has its tokens.
- **`SqlParseMode`** is the name of the modes, as pl-plugins.md has it; the parser's internal enum is gone.
- **Where the parser cannot decide** (two type modifiers that are expressions and written differently), the tree says so
  with a warning of this library. With `StopAtFirstError` the text is only parsed up to there; with `Full` the parse goes
  on ("recovery", below).
- **Not as the first design had it** (noted when syntax-tree.md was compared with the code): every parse has a parser object
  of its own, and there is no cache of them; a token that was skipped has a flag, and there is no log; a node has one kind;
  the walker is written by hand, though the plan has the generator emit it; the large stack always has 256 MB. The members
  of the API that are still missing are listed in syntax-tree.md, "API not built yet".
- **The shape of every tree is compared with bison's parse** (`TreeShape`), in the gate and on the random walks. The plan
  names structural traces; this uses the reductions of the grammar oracle, which equal PostgreSQL's trace.
- **The tests**: the server GC was never on, because its property was misspelled; it is now, and the deep texts get only
  half of the processors.

### 2026-12-23: recovery

The user said "Continue" after the report that named error recovery as the next step. Choices made for it, all of them
Claude's (P):

- **A statement with an error is parsed twice** (syntax-tree.md §4.3, rewritten): strictly, and then recovering. The design
  had one parse with recovery in it. The first error is then PostgreSQL's whatever recovery does.
- **No stack of terminator sets**, which plan and design had. Matched parentheses and the clause keywords do its work.
- **A missing comma is assumed at anything that can begin an element**, also at a constant. Four test vectors of the
  design (TV-005, TV-013, TV-018, TV-049) had the token skipped, against the design's own rule for lists; they are changed.
- **bison's rule against cascades**: no new syntax error before three tokens fit. The design had "one per position".
- **A word that begins a statement at the start of a line** counts as such behind an error, also where PostgreSQL has taken it
  for an alias.
- **`ParseOptions.Recovery`** (`Full` by default) and **`MaxDiagnostics`** (1,000) as the design has them, but without the heap
  it had for the cap: the errors are found in the order of their keys. `LargeStackSize` and the cancellation are not there
  yet.
- **`Full` also goes on behind a check that the parser cannot decide**, as if PostgreSQL had no objection. The warning then
  says that PostgreSQL may reject this, and the syntax errors behind it are reported. Until recovery came, the text was
  only parsed up to such a check; with `StopAtFirstError` it still is.
- **`Diagnostic.IsPostgresCompatible`** stays true for the errors behind the first one: they are PostgreSQL's messages, though
  PostgreSQL itself stops before them.

### 2026-12-23: the review of the tree and of recovery

Seven reviewers looked at the tree and at recovery, each with one task. What they found is in syntax-tree.md, "M2 tree
findings". Choices made on that, all of them Claude's (P):

- **Corrections are tried with the parser itself** (syntax-tree.md §4.4) instead of more rules for what to skip and to insert.
  Every attempt is a strict parse of the statement from its beginning, so a faulty statement costs up to about a hundred
  parses if it is short and a handful if it is very long; accepted text costs nothing.
  - The costs of the corrections are set by hand and measured on 30 queries with one mistake each
    (`RecoveryQualityTests`, a ratchet) and on 591 queries of PostgreSQL's regression tests. On 1,181 others, which played no
    part in choosing them, the result is the same.
  - The test vectors TV-019 and TV-020 are changed: `SELEC 1` and `) SELECT 1` are queries now, no `BadStatementSyntax`.
  - **Forms of other database systems are not corrected** (`[name]`, backticks, `TOP 10`, `WITH (NOLOCK)`). A reviewer had
    them working. They would put knowledge of other SQL dialects into this parser; open to change.
- **The node model**: the changes for the API review are listed in syntax-tree.md, "The node model was reviewed".
- **A diagnostic without a PostgreSQL position gets the location of the last token that was complete** when it was raised.
- **Open then: a quote that is never closed.** It takes the rest of the script with it (lexer.md §5.3), also while an editor is
  between the two quotes. The reviewer proposed to end such a literal at the end of its line while recovering; the first
  error would stay PostgreSQL's. That changes the lexer's design, so it was a question for the user (below).

### 2026-12-24: a missing quote

- **Decided by the user (U)**: a string whose quote is missing may end at its line while recovering, and the parser looks for
  the right string. The user asked about the consequences and about the performance, and then said: "Yes, build the better
  rule first", which means before the missing parts of the API.
  - What the user was told before that: it applies only if a quote is left over; valid SQL and PostgreSQL's first error do not
    change; the text is lexed once more at most once for each kind of quote; a string of several lines that is being typed can
    have two to four errors instead of one; a warning shows the line where the quote is missing; dollar quotes and comments
    still run to the end.
- **How it is done** (syntax-tree.md §4.9) is Claude's choice (P):
  - Up to five strings are candidates, and the readings of the text are compared by parsing a small part of it. The rule that
    was described to the user took the string at the error, or the next one behind it. An older typo beside a string of
    several lines would then have cut the wrong one.
  - The warnings are called `MissingClosingQuote` and `MissingOpeningQuote` (one `MissingQuote` at first). They are left out where
    PostgreSQL's error already names this string.
  - The other modes (type names, PL/pgSQL) have the rule too.
- **Decided by the user (U), later that day**: a string of several lines without its closing quote may end before the next
  statement instead of at its first line. A review had proposed it, and it goes beyond "ends at its line", so the user was
  asked whether to build it before the missing parts of the API: "Yes."
  - How the end is found (syntax-tree.md §4.9, "Where it ends") is Claude's choice (P): by empty lines and by words that begin
    statements, and by comparing what is wrong with each end. The rules were set with the scripts of two reviews.
- **Decided by the user (U), after that**: two more steps before the missing parts of the API ("Yes, build both before the
  missing API parts"). (1) A line in a string that begins with a word like `set` or `comment` in lower case is tried as a
  statement. (2) Where another string follows on the line of the missing quote, the quote is put into the line, or one that is
  too many is passed over. That goes beyond "at its line" and "before the next statement", so the user was asked. Claude had
  said that each step only stays if it helps on the 112 scripts and on fresh ones, and that nothing more is built after that.
  - How it is done (syntax-tree.md §4.9, "Another literal on the same line") is Claude's choice (P): which quotes touch a word,
    what separates two strings, the order in which the repairs are tried, and that the warning stands at the quote that is
    passed over. Nothing more is built for missing quotes after this; what a review found was mended.

### 2026-12-24: the missing members of the tree's API

The user said "Continue" to the missing API parts of M2. Everything here is Claude's proposal (P) for the M2 API review; the
user has decided none of it. Four reviewers looked at a written proposal before anything was built (48 points). What was
taken from them:

- **One text API** (syntax-tree.md §8): `SourceText.Lines` and the conversions on the line collection. `LineMap`,
  `SyntaxTree.Lines` and `GetLines(LineBreaks)` are gone. Columns follow LSP: one behind the end of the line is its end.
- **`Parse` takes a `SourceText`, also with a span**, and a `CancellationToken`. The kernel's tree has a `Span` too, because its
  `FindToken` checks against it and is not virtual.
- **`SyntaxToken.Value` is a nullable `TokenValue`**, and `NumericText` and `BitString` are types of their own. The union itself is
  still the unconfirmed proposal of the plan. `GetNextToken` and its like say `includeMissing`, as `GetTokens` does.
- **`SyntaxFacts.NeedsQuotes`** is new. Without it the `NameCategory` of a token would have been of no use to a tool that writes
  a name: about thirty words are accepted by their category and are read as something else beside certain neighbours.
- **`RawStatementSyntax.HasErrors`** is new. Two reviewers found that no member said which statement is faulty: an error points at
  the first token that does not fit, and that is often the first one of the next statement.
- **`IsEquivalentTo` with `Semantic` promises something about PostgreSQL**, and PostgreSQL is asked whether that is true
  (`OracleRunner fuzz equivalence`). As the proposal had it, `json_object(a)` and `"json_object"(a)` would have been the same.
- **`Traverse` takes the same function as the other walks** in place of a `SkipChildren` on its enumerator, which `foreach` hides.
- **`DiagnosticCatalog`** is the one source of all messages, and every id has one format. For the review: whether
  `Diagnostic.Expected`, which the plan names, is filled or removed. It is always empty.
- **Left out**, with the reasons in syntax-tree.md §8 and §1.4: `SyntaxTree.GetText`, `GetRoot<TRoot>`, `ParseTypeName` and the
  two like it, the extension members, and `SyntaxToken.IsBareLabel`. The design had them, so the review has to say whether that is right.

### 2026-12-24: all open questions, and the user's answers

The user: "Bring all open questions to me with context and a suggestion via AskUserQuestion." Asked one by one, each with Claude's
recommendation first. The user chose the recommended option ten times, and another one for the compiler bug. These are user
decisions (U).

| Question | Answer |
|---|---|
| In which namespace should the types of the syntax tree live? | **"All in Pg.Syntax."** One `using` is enough. Text and diagnostics keep theirs. |
| What type should `SyntaxToken.Value` have? | **"Keep the union."** |
| `Diagnostic.Expected`: fill or remove? | **"Remove it for now."** The plan names it, so this departs from the plan. It can come back with content. (The question said that nearly 100 tokens can follow `SELECT a`. It is more than 450; the next question corrected that.) |
| Is it right to leave out the members that the design had and that were not built? | **"Leave all out."** |
| Do the nodes of another language get their own tree, or can they hang in the SQL tree? | **"Separate trees."** v1 reserves nothing. A v2 would follow this. |
| Is the policy for the versions of the packages right? | **"Confirm the policy."** |
| Should recovery understand forms of other SQL dialects? | **"Leave them out."** |
| Do reductions over no tokens count for a gate set? | **"Confirm the rule."** They do not. |
| What should happen with the bug in the C# compiler (`bugs/0037`)? | **"Leave it."** It is not looked up and not reported. |
| Decide now what is not due yet? (The default for function bodies in pg_dump output, the layer for extra advice, other procedural languages, shapes of nodes that do not exist yet.) | **"Each with its milestone."** |
| How should the API review be done? | **"A document, then questions."** A guide of the API in the repository: programs for typical uses, the public members, and each unconfirmed choice with its reason. Then what is open, one by one. |

What stays open, for its milestone:

- **M5 to M8**: the shapes of nodes that do not exist yet: END and ABORT as forms of the COMMIT and ROLLBACK nodes (R-09-OC-1), three
  slots for the mode and the name of a function's parameter (R-07-OC-2), option lists as generic nodes, and a `RoleId` in
  `NameCategory` (where `public` is an error, as in CREATE ROLE).
- **M10a**: function bodies in pg_dump output, and whether the layer for extra advice comes with the plugin system.
- **M10b**: other procedural languages, and the conformance kit.
- **M9**: whether a browser (WebAssembly) is supported (see "2026-12-25: five questions").

### 2026-12-24: the stack safety

The user said "Continue" to the stack safety of the plan ("C# stack safety") and of syntax-tree.md §5.1. What it does is there. Choices,
all of them Claude's (P):

- **`StatementTooDeep` and `InternalError` are errors, not warnings**, though PostgreSQL has neither. With a warning `HasErrors` would be
  false for a tree that is not complete, and a program that asks only that would work with half a statement.
- **`StatementTooDeep` is the first error unless PostgreSQL's comes before it.** Behind that statement nobody knows what PostgreSQL says.
  The first version put a later error of PostgreSQL in front.
- **Behind a statement that is too deep the parse goes on.** The design ended the tree there.
- **`InternalError` has no SQLSTATE.** The design had `XX000`, which is PostgreSQL's code for an error in PostgreSQL. The whole text is
  skipped then. The design had one `BadStatementSyntax`, which other modes than the default one do not know.
- **A text starts on the large stack only if it is also long** (16K tokens). The plan says: with more than 200 nested brackets. Measured,
  a normal stack holds about 350 to 1,300 levels, and the thread costs more than parsing a short text twice.
- **A run of prefix operators does not count for that**, though the plan names it. Such a text is parsed twice if the stack is too small.
  The filter would have to look at every sign for it.
- **A walker takes no permit.** The design had one executor for all, whose permits a walker's methods would hold while they run code of the
  user, which can wait for others that need one.
- **`LargeStackSize = 0` forbids threads.** The design's sketch had that ("0 = no fallback"). It is also how the tests get at the case.
- A walker called a method `VisitTooDeep` in place of a visit where there is no thread. (Gone on 2026-12-25: the user chose an exception, below.)
- **In a browser the depth is limited to 400**, and no thread is tried. Nobody has run the library there.
- **Three reviewers attacked it on 2026-12-25**, each with a checker: 27 points, all of them right. Two were bad: statements that
  PostgreSQL accepts were rejected (the limit of the depth was measured with single constructs only), and interrupts could make every
  later deep parse wait forever. CI found a third before them: on Linux a tiny `LargeStackSize` ended the process.
- **One limit of a user decision came out of it.** The user decided on 2026-11-05 that running out of memory inside of `Parse` becomes a
  diagnostic. If there is not even memory for the tree with that diagnostic, the exception escapes. The user was asked (below).

### 2026-12-25: five questions, and the user's answers

The user: "Bring all open questions to me with context and a suggestion via AskUserQuestion." Asked one by one, each with Claude's
recommendation first, which the user chose each time. These are user decisions (U).

| Question | Answer |
|---|---|
| May an exception come out of `Parse` if there is not even memory for the tree with the error? (This limits the decision of 2026-11-05. The alternative was a tree prepared in advance, without the caller's text.) | **"Allow and document it."** |
| Is `StatementTooDeep` an error, and the first one unless PostgreSQL's comes before it? | **"An error, and the first."** |
| What does a `SqlSyntaxWalker` do if the stack is used up and no thread may or can be started? (This limits the decision of 2026-11-05 that walking a tree never throws.) | **"Throw an exception."** `InsufficientExecutionStackException`; `VisitTooDeep` goes away. |
| When does a parse start directly on the large stack? (A departure from the plan.) | **"Keep it as built."** With more than 200 nested brackets, and only if the text is longer than 16K tokens. The plan is changed. |
| Should the library officially run in a browser? | **"Later, before the release."** It is tried before M9 ends, and then the user decides. |

The same day the user asked whether trimming is supported. It was declared (`IsAotCompatible`, with the analyzers' warnings as errors), but no
test had run the library trimmed. It works, and to "Should I add this trimming and AOT test of the real library to CI?" the user said **"Yes"** (U):
`tests/Pg.Syntax.Publishing/check.sh`.

### Open after the spike

- **Not done**: the one "not implemented" case (comparing two type modifiers that are expressions and written
  differently).
- The milestones M3 to M8 are not done by the spike.

## Working-style lessons from planning
- Every design item carries its source (U/R/P). Never present a review's or Claude's proposal as the user's
  decision.
- When a review proposes scoping something out (a non-goal), ask the user before writing it into the plan.
- The user prefers to clarify in conversation when a multiple-choice question does not fit. Rejected
  `AskUserQuestion` prompts meant "let me explain first", not "no".
