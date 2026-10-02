# plan-final-review / review:risk

> Verbatim rendering of agent `a0bb18bbd858a08d9` (phase: Review) from workflow run `wf_d78eddb4-3f7`.
> Raw result: [`03-review-risk.json`](03-review-risk.json). Review fixes from later agents are NOT applied here.

### verdict

The plan is workable overall, but the risk lands late in the schedule. The central bet is that a hand-written recursive-descent (RD) parser reproduces Bison's first-error timing and YYMAXDEPTH exactly. That bet is first tested inside an overloaded M2 with no go/no-go point. The normative grammar spec has been checked only against Python simulations, and it still lives only in planning transcripts that cleanup will delete. The target grammar is not pinned, although REL_19 dropped about 900 gram.y lines to reverts during beta. Several things freeze before anything outside the core has used them: the Abstractions kernel, closed categories with no way to absorb back-patched syntax, and the ExtensionSyntaxNode question. M0 and M3–M8 have no exit criteria. A read-only bison 3.8.2 run confirmed the plan's automaton numbers (6,574 states, 2,948 consistent, 181 explicit errors, 34 consistent ε-states, 3,476 rules plus $accept). The same run showed that keying trigger policies by production alone is wrong for 4 rules.

### findings (14)

#### findings [1]

**severity**: major

**issue**:

The riskiest claim is that hand-written RD reproduces Bison's LALR behaviour exactly: first-error timing, the 181 %nonassoc entries, merged-state lookahead and YYMAXDEPTH. It is first tested inside M2, which also carries set operations, recovery, benchmarks and the API freeze, and nothing says what happens if it fails. M2's “full expression grammar” also needs Typename (gram.y 15216 `a_expr TYPECAST Typename`, 16158 `CAST '(' a_expr AS Typename ')'`, 17717 `ConstTypename Sconst`), but type names are scheduled in M3.

**edit**:

(1) Insert as the first bullet under “- **M2, vertical slice**:”: “  - **Spike first** (may start once M1 passes the lexer-spec vectors): a_expr/b_expr/c_expr, ParseParen and a minimal SELECT, with LR accounting, ordering keys and trigger policies. Exit: 100% on those nonterminals' LR-state probes, spec tests and YYMAXDEPTH boundary sentences. Nothing is frozen before it passes. If a probe class cannot be matched by hand-written procedures, stop and take the evidence to the user, because using tables would need a new U decision.” (2) Replace “expression grammar; the paren procedure.” with “expression grammar, including Typename (casts and typed literals need it); the paren procedure.” (3) In M3, delete “and type names” so the line ends “…JSON_TABLE, XMLTABLE).”

**needsUserDecision**: false

#### findings [2]

**severity**: major

**issue**:

The designs that M0 is supposed to “materialize” exist only in planning transcripts. The `gram19-rd-spec` workflow returned only `{summary, uncovered, refuted, missingChecks}`. The cross-cut workflow returned only design sizes, risks and defect lists. The full chunk specs, designs, extra tests and corrections are only in `subagents/workflows/*/journal.jsonl`. Claude Code's transcript cleanup deletes those files (`cleanupPeriodDays`, default 30, not overridden in ~/.claude/settings.json). The review fixes have not been applied yet; they are applied only on export.

**edit**:

(1) Insert as the first M0 bullet: “  - **Day 1, before anything else**: export the full specs and reviews from `~/.claude/projects/C--Users-brar-dev-PostgreSQL-Parser/ac014b82-b19b-4513-9116-af6a969819be/subagents/workflows/*/journal.jsonl` into `docs/` and apply the review fixes. Check completeness: 743 nonterminals, 22 corrected procedures, 6 cross-chunk checks, 450 + 150 tests. If the journals are gone, re-run `gram19-rd-spec` with a step that writes `docs/grammar-spec/`.” (2) Replace “each adversarially reviewed and with the review fixes applied, are” with “each adversarially reviewed (the fixes are applied on export, M0 day 1), are”.

**needsUserDecision**: false

#### findings [3]

**severity**: major

**issue**:

The grammar spec is declared normative, but its 450 + 150 tests and 22 corrections were checked only against the reviewers' Python LALR simulations. The chunk-1 reviewer wrote: “I could not build PostgreSQL because plan mode forbids it”. Chunk 3's harness used a simplified lexer: for U&'' UESCAPE it keeps only the U&'' text, it models few lexer errors, and it produces no NOTICEs. Wrong expectations in the spec would pull the implementation away from PostgreSQL, and the plan does not say which source wins when they disagree.

**edit**:

(1) Replace “materialized into `docs/` in M0 and are normative for implementation:” with “materialized into `docs/` in M0 and are normative for implementation, except where the real oracle disagrees: then the oracle wins and the doc is corrected in the same change:”. (2) Replace “No expected test outcome was wrong.” with “No expected test outcome was wrong in that simulation, which had a simplified lexer and approximate positions. M0 re-records every spec test and lexer vector on the real oracle before the docs are used.”

**needsUserDecision**: false

#### findings [4]

**severity**: major

**issue**:

The target is a moving branch with no pinned commit. Between REL_19_BETA1 and today's REL_19_STABLE head, gram.y lost about 900 lines to reverts as late as 2026-09-15: SQL/PGQ, FOR PORTION OF, CREATE SCHEMA object types, MERGE/SPLIT PARTITION and GROUP BY ALL. (No parser files changed after BETA4.) Minor releases after GA also change the grammar: REL_16 added `SeqOptElem: LOGGED | UNLOGGED` and re-forbade `_` in `$n` after 16.0. The worktree tracks `origin/REL_19_STABLE`, and the oracle stamp covers only the commit, not the tool versions. `wsl.exe` is called without a distro, and the machine also has Ubuntu-24.04 and docker-desktop installed.

**edit**:

(1) Under “- **100% syntax-compatible with PostgreSQL 19** (`origin/REL_19_STABLE`, 19beta4).” add: “  - **Pinned**: one recorded commit (`refs/REL_19.commit`) feeds the worktree, the oracle, GrammarTools and the vendored files. At each milestone start, a drift check diffs gram.y, scan.l, parser.c, kwlist.h and psqlscan.l against origin. Any change re-runs GrammarTools (which asserts the Established facts), re-records the oracle and updates the affected spec chunks before work continues. Re-pin to `REL_19_0` when it is tagged.” (2) Replace “worktree add ../postgresql-19 origin/REL_19_STABLE” with “worktree add ../postgresql-19 <pinned commit>”. (3) Replace “A stamp tracks the build;” with “A stamp tracks the commit, the bison/flex/gcc versions, the configure flags and the patches, and a mismatch fails until the build is re-stamped deliberately;”. (4) Replace “`wsl.exe --exec`” with “`wsl.exe -d Ubuntu-26.04 --exec`”.

**needsUserDecision**: false

#### findings [5]

**severity**: major

**issue**:

The rule “New syntax nodes arrive only with a new major” conflicts with following REL_19_STABLE, because PostgreSQL minor releases do add syntax. For example, commit b8b175a4c89 added two `SeqOptElem` alternatives after 16.0. With a closed `SyntaxNode` and frozen categories, such a back-patch cannot be represented without a breaking change unless the node model plans for it.

**edit**:

After “with a new major, because exhaustive switches in consumer code break otherwise.” append: “Within a major, fixes and back-patched syntax add optional slots, tokens or alternatives inside existing node types, never subtypes. Option-list elements (DefElem-style alternatives) are therefore modeled generically, as keyword tokens plus an optional value. Each release records the REL_19_STABLE commit it matches.”

**needsUserDecision**: false

#### findings [6]

**severity**: major

**issue**:

The Abstractions stable tier freezes at M2 and ships as 1.0 at M9. It includes the storage-free kernel that the core's public tree types build on, but no implementation outside the core exists until M10a/M10b. If a kernel flaw shows up then, it forces Abstractions 2.0 and a breaking change in the core. The rule that the package major equals the PostgreSQL major forbids that within 19.x. `SourceMap` would also freeze before M6 implements it.

**edit**:

(1) Replace “**Stable tier** (frozen at M2; 1.0 ships with core v1)” with “**Stable tier** (frozen at M2 once a test-only toy language in a separate assembly, PlPythonLite's lexer plus a flat tree, passes the core's kernel conformance tests; `SourceMap` freezes only after M6 implements it; 1.0 ships with core v1)”. (2) Replace “Then the generator, the tree API and the stable tier of Abstractions are frozen at an API review.” with “Then the generator, the tree API and the stable tier of Abstractions are frozen at an API review, after the toy-language kernel check. Later changes need an API-review entry, and stay possible until M9 because only previews ship before then.”

**needsUserDecision**: false

#### findings [7]

**severity**: major

**issue**:

The plan defers the conflict between the `ExtensionSyntaxNode` seam and separate embedded trees to v2. But `SyntaxNode` is closed and its membership freezes for 19.x, so a v2 that needs the seam would break v1 users. That contradicts the U constraint that v1's public API must not block v2.

**edit**:

Replace “Open conflict to resolve in v2: the design's `ExtensionSyntaxNode` seam versus the PL design's separate embedded trees.” with “Open conflict, to be resolved at the M2 API review rather than in v2, because a closed `SyntaxNode` cannot gain the seam within 19.x: the design's `ExtensionSyntaxNode` seam versus the PL design's separate embedded trees. Either v1 reserves the member, or v2 commits to separate trees.”

**needsUserDecision**: false

#### findings [8]

**severity**: major

**issue**:

M0 and M3–M8 have no exit criteria. M2's “trace-selected subset” is never defined. The plan does not say whether known diffs are allowed before M9. Nothing re-plans the 743-nonterminal port once a real porting rate is known, and nothing allows M3–M8 to run in parallel.

**edit**:

(1) After “## Milestones (each ships its area's checks, structural traces, probes, mutants and depth suites)” insert: “- **Exit rule (M1–M8)**: 100% on the milestone's gate set, except `known-diffs.tsv` entries, each with an issue (M9 empties the file). GrammarTools computes the gate sets. A record, probe or sentence belongs to the earliest milestone whose nonterminals cover both its oracle trace up to the first error and the items of its error state. A shared nonterminal belongs to the earliest milestone that needs it. After M2, M3–M8 are re-estimated from M2's measured porting rate and may run in parallel on this map.” (2) Replace “100% on the trace-selected subset” with “100% on the M2 gate set”. (3) Append to M0: “  - **Exit**: the smoke tests pass, or a fallback is chosen; the oracle self-test passes; GrammarTools re-derives the Established facts from the oracle build as assertions; every spec test and lexer vector is recorded on the real oracle and the docs agree; the corpus is recorded; and re-recording a sample, also through the native-Linux host (for example a container), is byte-identical.”

**needsUserDecision**: false

#### findings [9]

**severity**: major

**issue**:

M0 builds the full psql-19 emulator only to extract the corpus. That is unnecessary: any split is a valid oracle input. The emulator also cannot reproduce interpolation that happens at run time, such as psql variables set by gset or backquotes. The capture build, currently “optional”, records the exact texts with their settings. It is also the only planned source for the TYPE_NAME and PL/pgSQL-mode corpus that M8 needs. M0 gates everything else, so moving the emulator to M9 shortens the critical path.

**edit**:

(1) Replace “**Optional capture build**” with “**Capture build** (M0; the corpus source; each record carries its mode, `backslash_quote` and client encoding)”. (2) Replace “The psql emulator, corpus extraction, `.pgo` recording and reporting.” with “Corpus extraction from the capture build, plus a simple splitter for the docs and tutorial; `.pgo` recording and reporting.” (3) Replace “tuning; the script API.” with “tuning; the script API, including the exact psql-19 emulator (moved from M0) gated against the capture.”

**needsUserDecision**: false

#### findings [10]

**severity**: minor

**issue**:

Keying trigger policies by (production, alternative) is not enough. A read-only bison 3.8.2 run on REL_19 gram.y shows 183 rules that Bison reduces both in consistent states, where it reads no lookahead, and in states that read one. Four of them matter here: the check-bearing `RoleId: RoleSpec` (1 consistent and 3 lookahead states) and the ε-rules `OptSchemaEltList`, `ColQualList` and `ConstraintAttributeSpec`. For these rules, whether a check fires before or after the next token's lexer errors, NOTICEs and depth pushes depends on the call site.

**edit**:

Replace “`Lookahead` or `LastShifted`, derived from `gram.output`'s consistent states.” with “`Lookahead` or `LastShifted`, derived from `gram.output`'s consistent states. Where Bison reduces a rule in both kinds of state, the policy is keyed per call site. GrammarTools lists these rules and asserts the list; today the check-bearing and ε-rules among them are `RoleId: RoleSpec`, `OptSchemaEltList`, `ColQualList` and `ConstraintAttributeSpec`.”

**needsUserDecision**: false

#### findings [11]

**severity**: minor

**issue**:

The roslyn main branch lists unions, closed hierarchies, extension indexers, labeled break/continue and collection-expression arguments under C# 15, and SDK 11.0.100-rc.1.26425.128 is installed. Still, the plan has no fallback if rc.1 lacks a feature or GA changes one, and no step for moving from the RC to GA. BenchmarkDotNet and xunit.v3 on net11.0 are first used at M2, including the NativeAOT toolchain. “Roslyn pinned to the SDK compiler” may need a prerelease Microsoft.CodeAnalysis package that nuget.org does not have.

**edit**:

(1) Replace “Scaffolding and the C# 15 smoke test (union, closed, `with()`, extension indexer, labeled break).” with “Scaffolding and the C# 15 smoke test (union, closed, `with()`, extension indexer, labeled break), compiled through the generator into a second assembly and run under JIT and NativeAOT, plus xunit.v3 and BenchmarkDotNet (JIT and NativeAOT toolchains) on net11.0. Fallbacks: `[Union]` becomes the same struct without the attribute, `closed` becomes abstract bases with internal constructors plus a generated exhaustiveness test, and labeled break becomes `goto`. global.json moves to the 11.0.100 GA SDK when it ships.” (2) Replace “Roslyn pinned to the SDK compiler” with “referencing the oldest published Microsoft.CodeAnalysis that has partial properties (it reads no C# 15 symbol APIs)”.

**needsUserDecision**: false

#### findings [12]

**severity**: minor

**issue**:

Noise on shared CI runners swamps a ±10% throughput gate, so it will either fail at random or be ignored. Only the allocation and operation-count checks are deterministic.

**edit**:

Replace “CI gates: ±10% throughput, and any allocation regression fails.” with “CI gates: any allocation or operation-count regression fails, since both are deterministic. Throughput (±10%, median of 3 runs) is gated only on the recorded reference machine; shared runners report it without failing.”

**needsUserDecision**: false

#### findings [13]

**severity**: minor

**issue**:

`TokenData` as listed cannot be 16 bytes. int Start + int Length + ushort Kind + uint Flags + int Aux comes to 18 bytes and pads to 20, which makes the token table 25% larger than planned.

**edit**:

Replace “**`TokenData`** is 16 bytes: `Start`, `Length`, `ushort Kind`, `uint Flags`, `int Aux`.” with “**`TokenData`** is 16 bytes: `int Start`, `int Length`, `ushort Kind`, `ushort Flags`, `int Aux` (a size test pins it).”

**needsUserDecision**: false

#### findings [14]

**severity**: minor

**issue**:

M1's “perf gate against a non-generic prototype” means building a throwaway lexer just for comparison. Yet M1 records no lexer throughput number, even though the eager lexer and the TokenData layout are fixed from M1 on. Without one, the first performance data arrives only at M2.

**edit**:

Replace “with a perf gate against a non-generic prototype;” with “measured by the M1 lexer benchmark (MB/s and B/token recorded at M1 exit against the ≥ 300 MB/s estimate);”.

**needsUserDecision**: false

