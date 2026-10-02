# plan-final-review / review:completeness

> Verbatim rendering of agent `a2e8bf49f3acdb140` (phase: Review) from workflow run `wf_d78eddb4-3f7`.
> Raw result: [`01-review-completeness.json`](01-review-completeness.json). Review fixes from later agents are NOT applied here.

### verdict

Not executable without guessing yet. Most serious: the plan says the designs were reviewed "with the review fixes applied" and only need copying into docs/. They do not exist in that form. The journals hold each design and its review as separate results, so copying them as normative docs would bring back defects the plan already fixed. Examples: public TokenData/TokenTable in the PL design, and a v2 design that says it replaces the v1 tree. M0 also lacks an order, exit criteria and a step to archive the planning sources before transcript cleanup. Also missing: repository bootstrap, CI, licensing and packaging specs; a PostgreSQL commit pin; and a defined source for the structural-trace gate. Three items need the user: the project license, git/hosting/CI, and the package name versus the PostgreSQL trademark policy.

### findings (11)

#### findings [1]

**severity**: blocker

**issue**:

The design outputs to be materialized are mis-described, and their sources are not named. The plan says the designs were 'each adversarially reviewed and with the review fixes applied', but no fixed copy exists anywhere. Verified in the journals:
- wf_15eeea19-233 holds design:lexer/tree/oracle and review:lexer/tree/oracle as separate results (4 critical and 15 major defects), with no fix phase.
- In wf_0fa7196a-8da, the judge+merge mergedDesign still declares `public readonly struct TokenData` and `public sealed class TokenTable` in Abstractions. This is the critical defect the review raised and the plan already fixed.
- In wf_a2b954c0-e7d, apply-fixes patched only `planSection`. Its mergedDesign says it 'replaces the plan's source-backed v1 tree and the v2 document' and gives 'Target files: docs/design/syntax-tree.md'.
- The lexer's 168 vectors are in the `testVectors` field, not in `design`.
- The grammar spec is JSON per chunk. Besides the 22 refutations and 6 action checks the plan mentions, its verify results carry 23 missingDecisionPoints and 107 otherCorrections.
The 'two tree outputs' material exists only in the main transcript. An implementer following the plan would write the pre-fix designs into the normative docs.

**edit**:

Replace lines 50–59, from '**Detailed designs** produced during planning, each adversarially reviewed and with the review fixes applied, are' through '  effects, action checks (message, SQLSTATE, position rule) and tests.', with:

**Detailed designs** produced during planning are materialized into `docs/` in M0 step 1 and are normative for
implementation. No fixed copy exists yet: the journals keep each design and its review as separate results, and the
v2 apply-fixes step patched only this plan. Fixes are therefore applied while writing. Sources, by agent label, are under
`~/.claude/projects/C--Users-brar-dev-PostgreSQL-Parser/ac014b82-b19b-4513-9116-af6a969819be/subagents/workflows/`:

| Doc | From (every result field, e.g. `testVectors`) | Apply while writing |
|---|---|---|
| `design/lexer.md` | `wf_15eeea19-233` design:lexer | review:lexer defects, missing |
| `design/syntax-tree.md` | `wf_15eeea19-233` design:tree | review:tree defects, wrongTestVectors, missing |
| `design/oracle.md` | `wf_15eeea19-233` design:oracle | review:oracle defects, missing |
| `design/pl-plugins.md` | `wf_0fa7196a-8da` (pl-plugin-design) judge+merge mergedDesign | adversarial-review defects (e.g. no public `TokenData`/`TokenTable`) |
| `design/v2-editable-tree.md` | `wf_a2b954c0-e7d` (editable-tree-design) synthesize mergedDesign, plus the "two tree outputs" answers in the main transcript (2026-10-01 22:50–22:55 UTC) | apply-fixes appliedFixes and rejectedFixes; reframe as potential v2 (it claims to replace the v1 tree and targets `syntax-tree.md`; neither applies) |
| `grammar-spec/chunk-NN.md` | `wf_3ad0fb3a-362` (gram19-rd-spec) "spec NN" JSON, rendered by a script without paraphrase | "verify NN": refutedDecisionPoints (22), missingDecisionPoints (23), missingActionChecks (6), extraTests (150), otherCorrections (107) |

Then the matching section of this plan is applied; the reviews' planChanges are already in it. On conflict, the plan wins
over a review fix, and a review fix wins over design text. A conflict with a U decision goes to the user. Each doc ends
with an "Applied review items" table (item → section, or rejected with its reason). A check script confirms that each of
the 743 nonterminals has exactly one chunk entry and that the counts above match.

**needsUserDecision**: false

#### findings [2]

**severity**: major

**issue**:

M0 is an unordered list with no exit criteria, and its normative docs come last even though every other step depends on them. The planning sources exist only in this session's folder, and Claude Code deletes session transcripts after `cleanupPeriodDays`. The default is 30 days, and ~/.claude/settings.json does not set it. The plan file itself is outside the repo. There is also no rule for what happens if the rc.1 compiler fails the C# 15 smoke test, although the closed-hierarchy and union design depends on it.

**edit**:

Replace lines 470–477, from '- **M0, infrastructure**:' through '  - The `docs/` designs and grammar spec; `CLAUDE.md`.', with:

- **M0, infrastructure** (in this order):
  1. Archive the planning sources outside `~/.claude`: the session transcript `ac014b82-….jsonl`, its `subagents/`
     folder and this plan. Claude Code deletes session transcripts after `cleanupPeriodDays` (default 30; not set here).
     Then copy this plan to `docs/plan.md`, materialize `docs/` (see Detailed designs) and rewrite `CLAUDE.md`.
  2. Bootstrap (git per the decision log, root files, LICENSE and notices), scaffolding, and the C# 15 smoke test (union,
     closed, `with()`, extension indexer, labeled break). If rc.1 lacks a feature, stop and ask the user.
  3. The generator skeleton and kind manifest; the pinned `refs/postgresql-19` worktree.
  4. The Abstractions skeleton (storage-free kernel), a cross-assembly `closed`/covariant smoke test, and architecture
     tests (no storage in the public API, no InternalsVisibleTo except to test assemblies).
  5. The oracle (build, self-test, module, trace build) and GrammarTools reports.
  6. The psql emulator, corpus extraction, `.pgo` recording and reporting.
  - **Exit**:
    - A clean clone (no WSL, no `refs/`) builds and passes `dotnet test` on Windows and Linux.
    - The oracle self-test passes.
    - GrammarTools reproduces every Established fact: 6,574 states, 2,948/3,626, 643/631/181 resolutions, 34
      ε-reductions, 3,477 rules, 499 keywords and the nesting maxima.
    - All corpora are recorded with a report baseline, and the docs check passes.

**needsUserDecision**: false

#### findings [3]

**severity**: major

**issue**:

Three decisions the plan presupposes are not recorded:
- **Git and CI**: the plan relies on git (.gitattributes, `.pgo` git-diff reviews, CI gates), but the directory is not a repository, and the plan never says to create one, where it is hosted, or which CI runs.
- **License**: no project license or copyright holder is chosen, yet the first commit already contains PostgreSQL-derived code and data.
- **Name**: the id `PostgreSQL.Parser` is unused on nuget.org (checked). However, PostgreSQL's trademark policy asks for prior approval of product names that use the mark, and M0 fixes the root namespace and assembly names.

**edit**:

1) Replace '## Decision log (source: U = user, R = adversarial review, P = Claude's proposal, not yet confirmed)' with '## Decision log (source: U = user, R = adversarial review, P = Claude's proposal, not yet confirmed; open = user decision needed before M0)'.
2) Insert after the row '| No library recursion over trees; `EquivalenceMode`; package major tied to PG major, with closed categories frozen per major | P/R (v2 design + reviews) |':
| Project license and copyright holder (suggested: the PostgreSQL License, the terms of the code it ports) | open |
| `git init` in M0 (branch `main`, `refs/` ignored); hosting and visibility; CI provider (the CI section assumes GitHub Actions) and a self-hosted perf runner | open |
| Package and root-namespace name: PostgreSQL's trademark policy asks for prior approval of product names that use the mark, and M0 fixes the names | open |

**needsUserDecision**: true

#### findings [4]

**severity**: major

**issue**:

CLAUDE.md already exists and is loaded into every session, including subagents that never read the plan. Line 13 says `refs/postgresql` master (post REL_19_BETA1) 'is the authoritative definition of the SQL dialect being parsed'. That contradicts the REL_19_STABLE target, because master adds JSON_TABLE … PLAN. The plan only says CLAUDE.md 'is updated with commands and architecture', with no content defined.

**edit**:

Replace '`CLAUDE.md` is updated with commands and architecture.' with:
'`CLAUDE.md` (loaded into every session) is rewritten in M0 step 1. Its current line calling `refs/postgresql` master "the authoritative definition of the SQL dialect" is wrong for this plan, because master adds JSON_TABLE … PLAN; the rewrite names the pinned `refs/postgresql-19` instead. Contents:
- prerequisites;
- build, test, single-test and fast-tier commands;
- the OracleRunner commands `record`/`verify`/`explain`/`minimize`/`adopt`/`report`;
- the invariants: cite the nonterminal; no CST recursion in parser/check code; no per-token allocations; no escaping exceptions; no storage in the public API; `.pgo` files are written only by OracleRunner;
- pointers to `docs/plan.md`, `docs/design/`, `docs/grammar-spec/` and the current milestone status.'

**needsUserDecision**: false

#### findings [5]

**severity**: major

**issue**:

The repository bootstrap is underspecified. Concrete pitfalls:
- **Line endings**: the system gitconfig sets core.autocrlf=input, and WSL runs the oracle scripts from /mnt/c, where CRLF breaks bash. Only *.pgo is protected.
- **Nested clones**: without a .gitignore, the clones under refs/ would be added as embedded repositories.
- **SDK pin**: global.json names '11.0.100-rc.1', but the installed SDK is 11.0.100-rc.1.26425.128, and .NET 11 GA is weeks away.
- **Missing settings**: no analyzer, packability, feed or test-runner settings are given.
- **Culture**: this machine runs de-DE with a decimal comma, so culture-sensitive `Parse`/`ToString`/`ToLower` calls (e.g. COST/ROWS float4) behave differently per machine.
- **Generator version**: 'Roslyn pinned to the SDK compiler' cannot be met from nuget.org. The SDK compiler is 5.11.0-1.26425.128, the newest Microsoft.CodeAnalysis.CSharp on nuget.org is 5.9.0, and a newer reference fails with CS9057.

**edit**:

1) In the layout block, replace the two lines 'PostgreSQL.Parser.slnx · global.json (11.0.100-rc.1) · Directory.Build.props (net11.0, LangVersion 15, nullable,' / '  TreatWarningsAsErrors, AOT/trim-safe) · Directory.Packages.props · .gitattributes (*.pgo -text)' with:
PostgreSQL.Parser.slnx · global.json (sdk 11.0.100-rc.1.26425.128, rollForward latestFeature, allowPrerelease, test
  runner Microsoft.Testing.Platform; bump at .NET 11 GA) · Directory.Build.props (net11.0, LangVersion 15, nullable,
  TreatWarningsAsErrors, AOT/trim-safe, pinned AnalysisLevel, EnforceCodeStyleInBuild, CA1304/1305/1307/1309/1310/1311
  as errors, IsPackable=false unless opted in) · Directory.Packages.props · nuget.config (nuget.org only)
  · .editorconfig · .gitignore (refs/, artifacts/, bin/, obj/, TestResults/, BenchmarkDotNet.Artifacts/)
  · .gitattributes (*.pgo -text diff linguist-generated; *.sh and tools/oracle/** text eol=lf; *.gz binary)
  · LICENSE · THIRD-PARTY-NOTICES.md · README.md
vendor/postgresql/  PG_COMMIT, kwlist.h, gram.y (later errcodes.txt), under the PostgreSQL License
2) Replace '(netstandard2.0, Roslyn pinned to the SDK compiler; dev-only package)' with '(netstandard2.0; Microsoft.CodeAnalysis.CSharp 5.9.0, the newest on nuget.org and older than the rc.1 compiler 5.11.0-1, as CS9057 requires; dev-only package)'.

**needsUserDecision**: false

#### findings [6]

**severity**: major

**issue**:

CI is referenced ('CI gates', 'native Linux CI' via IOracleHost) but never defined. Gaps:
- **Jobs**: there is no job list and no split between per-push gates and the oracle, fuzz and benchmark work.
- **Red suite**: nothing says how `dotnet test` stays green while most areas are unimplemented. known-diffs.tsv cannot list about 150k records, and oracle.md's ratchet against report-baseline.json is not in the plan.
- **Throughput gate**: a '±10% throughput' CI gate is not reproducible on shared runners.
- **32-bit stack**: the 64 MB 32-bit stack claim has no 32-bit test run.
- **Budgets**: there are no test-time budgets or a fast inner loop.

**edit**:

1) Replace '     - CI gates: ±10% throughput, and any allocation regression fails.' with '     - Any allocation regression fails on every CI run. The ±10% throughput gate runs only nightly on the fixed perf
       machine, never on shared runners.'
2) Insert after '   - Absolute targets are set from the M2 measurement. Estimates: lex ≥ 300 MB/s; parse plus tree at least 1×' / '     PostgreSQL raw_parser.':
7. **CI and test tiers** (provider per the decision log):
   - **Every push**:
     - build and `dotnet test` (no WSL, no `refs/`) on Windows and Linux x64, plus one leg under the tr-TR culture;
     - the depth suite also on win-x86 and linux-arm64, because frame sizes differ;
     - allocation budgets;
     - `dotnet pack` with package validation.
   - **Before M9**: areas whose milestone is done gate at 100%, with an empty `known-diffs.tsv` for the area. All other
     records ratchet against the committed `report-baseline.json` (oracle.md §7.3), so CI is green from M0 on.
   - **Nightly or manual, native Linux**: the oracle build at `PG_COMMIT`, self-test, `OracleRunner verify` (fails on
     any `.pgo` drift), a time-boxed fuzz campaign against the oracle (minimized findings adopted by hand), and the
     benchmarks on the perf machine.
   - **Budgets**: the default `dotnet test` takes ≤ 3 min on 4 cores, with oracle comparisons ≤ 15 s. Depth and doubling
     suites carry a `Slow` trait for a fast inner loop. In-test fuzzing uses fixed seeds and counts, and a failure prints
     its seed.

**needsUserDecision**: false

#### findings [7]

**severity**: major

**issue**:

The plan does not say what `dotnet test` reads or what gets committed:
- **No refs/ in CI**: §4 says `dotnet test` needs no WSL, but CI will not have `refs/` either, and the plan does not list what is committed.
- **No storage for structural gates**: the structural gate compares against 'the oracle's traces', and the LR accounting against YYDEBUG stack heights. The `.pgo` v1 format (oracle.md §5.1) has no field for either.
- **Cost of committing them**: traces for about 150k records would bloat the repo, and any change to the projected rule set would force a WSL re-record.
- **Existing alternative**: oracle.md already uses the in-process LALR grammar oracle for traces and validates it against the real oracle on every import.

**edit**:

1) Replace '   - `dotnet test` needs no WSL.' with:
   - `dotnet test` needs neither WSL nor `refs/`. Committed:
     - `.pgo` files, `known-diffs.tsv` and `report-baseline.json`;
     - `vendor/postgresql/` with `PG_COMMIT`;
     - `gram.tables.json.gz` and `gram.output.gz` under `tests/PostgreSQL.Parser.GrammarTools/Data/REL_19/`.
     Oracle builds, YYDEBUG traces and triage stay in the gitignored `artifacts/`.
   - Size: lexer streams and long messages are stored as hashes (full dumps only in `lexer.pgo`), huge inputs as generator
     specs, and fuzz corpora as seeds plus minimized findings. Committed test data stays ≤ 50 MB (oracle.md estimates
     12–15 MB for the static corpora).
2) Replace '   - **Structural**: projected reduction traces with token spans equal the oracle's traces for operators, set' / '     operations, joins and clauses. A `nodeToString` projection is optional later.' with:
   - **Structural**: projected reduction traces with token spans, and the LR stack heights, equal those of the in-process
     LALR grammar oracle (GrammarTools over the committed tables) for operators, set operations, joins and clauses.
     `OracleRunner verify` checks that oracle at 100% against the YYDEBUG build on every table import. It is therefore
     validated, not trusted, and no traces are committed. A `nodeToString` projection is optional later.

**needsUserDecision**: false

#### findings [8]

**severity**: major

**issue**:

The target is the moving branch `origin/REL_19_STABLE`, and PostgreSQL 19 GA (REL_19_0) should follow beta4 soon. The worktree command checks out whatever the branch is at that moment. Nothing pins the commit that every design and the oracle design's `#pg` header cite (4a80214270a76316d2967ed1275b969914fa0267, verified as the current REL_19_STABLE at 19beta4). Nothing says how to bump it either. A later `git pull` plus rebuild would make `record` refuse to mix stamps, with no defined procedure.

**edit**:

Replace 'The reference copy comes from `git -C refs/postgresql worktree add ../postgresql-19 origin/REL_19_STABLE`, which
creates `refs/postgresql-19`.' with:
'The reference copy is `git -C refs/postgresql worktree add --detach ../postgresql-19 4a80214270a76316d2967ed1275b969914fa0267`
(REL_19_STABLE at 19beta4, the commit every design was checked against). `vendor/postgresql/PG_COMMIT` holds that SHA, and
the oracle, its STAMP, the `.pgo` headers and the vendored files are checked against it. A bump (e.g. to the REL_19_0 tag)
is one deliberate commit: rebuild, run `OracleRunner record`, review the `.pgo` diff and the gram.y/scan.l/parser.c/kwlist.h
diff, and update the affected docs.'

**needsUserDecision**: false

#### findings [9]

**severity**: major

**issue**:

There are no third-party notice rules and no packaging rules.
Notices:
- The product ports PostgreSQL logic (lexer, parser, psql, libpq `reportErrorPosition`, `function_parse_error_transpose`) and copies its messages.
- It vendors kwlist.h, errcodes.txt and gram.y, and commits PostgreSQL-derived corpora.
- The PostgreSQL License requires its notice 'in all copies'; oracle.md covers only the Oracle folder.
- Roslyn (refs/roslyn) is MIT, so adapted files need attribution.
- TPC-H/TPC-DS query texts have their own EULA and fair-use rules.
Packaging:
- Only the major-version rule exists. There is no packable list, version source, prerelease scheme, symbols or SourceLink setting, and no public-API tracking for the M2 freeze.
- `Testing` mixes a shipped conformance kit with internal test helpers.

**edit**:

Insert before '### Syntax tree, v1: source-backed and read-only (DECIDED, user 2026-10-02)':

### Licensing and packages
- **Notices**:
  - `LICENSE` follows the decision log.
  - `THIRD-PARTY-NOTICES.md` carries PostgreSQL's `COPYRIGHT` text. It covers the ported lexer, parser, psql and libpq
    logic and messages, the vendored files and the committed corpora (`.pgo`).
  - Files adapted from `refs/roslyn` start with `// Adapted from dotnet/roslyn <path> @ <sha> (MIT)`, and the notices
    file adds Roslyn's MIT text.
  - Every package packs the notices file.
  - TPC-H/TPC-DS query texts stay out of the repo until their EULA is checked. Results that use them say they are
    derived from TPC-H/DS, not TPC results.
- **Packages**:
  - Shipped: Abstractions (1.x), PostgreSQL.Parser (19.x), Generators (dev-only, versioned with Abstractions), Testing
    (the conformance kit only; shared test helpers stay internal) and PlPgSql (19.x, M10b). Everything else is
    `IsPackable=false`.
  - Versions live in `eng/Versions.props`. CI builds are `-alpha.<run>` until M9.
  - Packages carry SourceLink and a `.snupkg`.
  - The public API is tracked in `PublicAPI.*.txt` (PublicApiAnalyzers) from the M2 freeze.
  - Nothing is pushed to nuget.org without the user's go-ahead.

**needsUserDecision**: false

#### findings [10]

**severity**: minor

**issue**:

Developer and CI prerequisites are scattered across the Established facts, and the build does not pin its toolchain. State numbers, the 2,948/3,626 split and the committed tables depend on bison 3.8.2. This machine has both an Ubuntu-24.04 and an Ubuntu-26.04 distro, so relying on the default distro is fragile.

**edit**:

Replace '   - **Build** (`build.sh`): `git archive` of REL_19 into the Linux filesystem, then `./configure --enable-debug`' / '     with readline/ICU/zlib and a sanitized PATH.' with:
   - **Build** (`build.sh`): `git archive` of `PG_COMMIT` into the Linux filesystem, then `./configure --enable-debug`
     with readline/ICU/zlib and a sanitized PATH. It asserts bison 3.8.2 and flex 2.6.4, because state numbers and the
     committed tables depend on them.
     - Prerequisites (documented in README and CLAUDE.md): WSL2 `Ubuntu-26.04`, named by `PGO_WSL_DISTRO` because this
       machine also has Ubuntu-24.04, or native Linux.
     - Packages: bison, flex, gcc, make, perl, pkg-config, libreadline-dev, libicu-dev, zlib1g-dev and util-linux (`flock`).

**needsUserDecision**: false

#### findings [11]

**severity**: minor

**issue**:

'Every parse method cites the nonterminal it implements' has no defined format and no check, so coverage of all 743 nonterminals cannot be gated or tracked per milestone.

**edit**:

Insert after '  - Cascade suppression applies only to recovery errors.':
- **Citations**: each parse method's doc comment starts with `gram.y: <nonterminal>`, listing several names when
  nonterminals are inlined. A source-scanning test fails unless each of the 743 nonterminals is cited or marked
  inlined/unused in `docs/grammar-spec`.

**needsUserDecision**: false

