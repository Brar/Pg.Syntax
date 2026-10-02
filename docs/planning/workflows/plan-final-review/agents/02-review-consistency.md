# plan-final-review / review:consistency

> Verbatim rendering of agent `ac899777a26c50e69` (phase: Review) from workflow run `wf_d78eddb4-3f7`.
> Raw result: [`02-review-consistency.json`](02-review-consistency.json). Review fixes from later agents are NOT applied here.

### verdict

The plan is mostly consistent, but 9 major and 22 minor fixes are needed before approval. Several things check out against REL_19: the milestone references (M10a, M10b, M11, the M2 freeze); 499 keywords; 20,077 lines; 96 error sites (89 ereport(ERROR) plus 7 parser_yyerror); and 61 %prec uses (63 matches, 2 of them in comments). The major problems are these. TokenData's fields add up to 18 bytes (20 after padding), not the stated 16. In three places, P/R text reads as if it contradicts a U decision: the "DECIDED" heading sits over P items, the parser section is called "Bison stack emulation", and the worker "rethrows on the caller" despite "no exception escapes". The Diagnostic model differs between the core section and the PL section. Two v2/versioning conflicts must be settled before the M2 freeze: the ExtensionSyntaxNode seam, and M11 adding nodes within a major. The rule "never peek a token Bison has not read" contradicts the plan's own Peek(1) design. The minor items are stale or duplicated text and small fixes to numbers and milestones. Only the cancellation carve-out needs the user.

### findings (31)

#### findings [1]

**severity**: major

**issue**:

TokenData's size does not match its fields. int Start + int Length + ushort Kind + uint Flags + int Aux = 18 bytes, which pads to 20, not the stated 16. This error carries into the B/token budget and the per-token memory claims.

**edit**:

Replace "- **`TokenData`** is 16 bytes: `Start`, `Length`, `ushort Kind`, `uint Flags`, `int Aux`." with "- **`TokenData`** is 16 bytes: `int Start`, `int Length`, `ushort Kind`, `ushort Flags`, `int Aux`." (If more than 16 flag bits are really needed, keep `uint Flags` and change "16 bytes" to "20 bytes".)

**needsUserDecision**: false

#### findings [2]

**severity**: major

**issue**:

The heading "(DECIDED, user 2026-10-02)" covers the whole v1 tree section, but the user decided only the scope. The section also holds P/R items (TokenValue, contextual keywords, the text layer, versioning, all marked P in the decision log), so the heading invites treating P as U. "- **Design** (the original source-backed design):" is leftover revision history and an empty parent bullet.

**edit**:

Replace "(DECIDED, user 2026-10-02)" with "(scope decided by the user 2026-10-02; design items are P/R, see the decision log)". Delete the line "- **Design** (the original source-backed design):". The bullets below it are already top-level.

**needsUserDecision**: false

#### findings [3]

**severity**: major

**issue**:

The U decision says "No LALR tables or flex/bison emulation" (decision-log row "no generated tables or bison emulation"). The body's "Bison stack emulation" and the R row "Exact Bison YYMAXDEPTH emulation" use the same word, so they read as contradicting U. The mechanism is only stack-depth accounting that reproduces the limit U requires.

**edit**:

Replace "- **Bison stack emulation**: `LrPush`/`LrMark`/`LrReduce` accounting at every recursive construct. Its rules:" with "- **Bison stack-depth accounting** (reproduces YYMAXDEPTH; no automaton emulation): `LrPush`/`LrMark`/`LrReduce` at every recursive construct. Its rules:". In the decision log, replace "| Exact Bison YYMAXDEPTH emulation;" with "| Exact YYMAXDEPTH reproduction via stack-depth accounting;".

**needsUserDecision**: false

#### findings [4]

**severity**: major

**issue**:

The U decision says "no exception escapes", but the worker contract says "catch everything, rethrow on the caller via ExceptionDispatchInfo". As written, an internal exception escapes Parse.

**edit**:

Replace "catch everything, rethrow on the caller via ExceptionDispatchInfo," with "catch everything and rethrow it on the caller via ExceptionDispatchInfo into Parse's top-level guard, which turns it into an internal-error diagnostic;".

**needsUserDecision**: false

#### findings [5]

**severity**: major

**issue**:

The PL section says "`SyntaxTree.Diagnostics` stays exactly raw_parser-equivalent". raw_parser stops at its first error, but Diagnostics also holds Roslyn-style recovery errors and library warnings (U+0000, lone surrogates). The core section promises only that FirstError matches PostgreSQL. The intended rule is that languages add nothing to Diagnostics.

**edit**:

Replace "`SyntaxTree.Diagnostics` stays exactly raw_parser-equivalent." with "`SyntaxTree.Diagnostics` is unaffected by languages (PL diagnostics live only in the opt-in model)."

**needsUserDecision**: false

#### findings [6]

**severity**: major

**issue**:

There are two Diagnostic models. The core "Diagnostic record" has `Span` and "PgCursorPosition (1-based code points; 0 = none)". The Abstractions stable tier, frozen at M2, defines a layered `Diagnostic`/`Location`/`PostgresPosition(Kind None|Cursor|Internal, ...)` with Layer and Phase. The decision-log row "no-position as a first-class value" also contradicts a 0 sentinel.

**edit**:

Replace the two-line bullet that starts "- **Diagnostic record**: Id, Severity" with "- **Diagnostic record** (the Abstractions stable-tier type): Id, Severity (Error/Warning/Notice), SqlState, Message, Detail, Hint, Location (span), `PostgresPosition` (Kind None|Cursor|Internal; 1-based code points), Layer, Phase, IsPostgresCompatible, Expected."

**needsUserDecision**: false

#### findings [7]

**severity**: major

**issue**:

"Open conflict to resolve in v2" (the ExtensionSyntaxNode seam vs. separate embedded trees) cannot wait for v2. SyntaxNode is closed, and the versioning policy freezes closed-category membership within a major. Adding the node in a 19.x v2 would therefore break the policy, and U requires that v1 (frozen at M2) not block v2.

**edit**:

Replace "Open conflict to resolve in v2: the design's `ExtensionSyntaxNode` seam versus the PL design's separate embedded trees." (spans lines 183-184) with "Open conflict, to settle before the M2 API freeze: the design's `ExtensionSyntaxNode` seam versus the PL design's separate embedded trees (adding that node later changes closed `SyntaxNode` membership, which needs a new major)."

**needsUserDecision**: false

#### findings [8]

**severity**: major

**issue**:

M11 comes after core ships in M9 and adds argument grammars for about 80 meta-commands plus `\if` blocks. If these become syntax nodes in the closed hierarchy, they break the versioning policy ("New syntax nodes arrive only with a new major").

**edit**:

After "`\if` blocks and variable placeholders." in the M11 bullet, append: " Results are a separate model over the v1 `PsqlMetaCommandSyntax` nodes (like `EmbeddedCodeModel`), since no new syntax nodes may ship within a major." (Alternative: M11 ships with the next major.)

**needsUserDecision**: false

#### findings [9]

**severity**: major

**issue**:

The grammar lesson "never peek a token Bison has not read" contradicts the Cursor API (Peek) and "Keyword vs name: decided on Current plus Peek(1)". Lexing is eager and raises are keyed by RaiseIndex, so peeking cannot change which diagnostic is raised or when. The real rule is that no decision may depend on a token beyond Bison's read horizon.

**edit**:

Replace "**Lexer-read timing matters for positions**: never peek a token Bison has not read. Example: func_alias_clause only peeks t2 when t1 is a ColId." (lines 543-544) with "**Bison's read horizon bounds decisions**: no decision may depend on a token Bison has not read (peeking is harmless, since lexing is eager and raises are keyed by RaiseIndex). Example: func_alias_clause consults t2 only when t1 is a ColId."

**needsUserDecision**: false

#### findings [10]

**severity**: minor

**issue**:

Caller cancellation is implied in two places: the worker's "cancellable semaphore" and the PL host's "caller-cancelled runs are not cached". Both suggest an OperationCanceledException can escape. The U rule "no exception escapes" has no carve-out for this, and the plan does not say which behavior applies.

**edit**:

Ask the user. If an OCE on caller cancellation is acceptable, replace "and no" + "exception escapes." (lines 22-23) with "and no exception escapes except `OperationCanceledException` when the caller cancels." Otherwise, add to the Worker contract: "cancellation ends the parse with a partial tree and a cancellation diagnostic".

**needsUserDecision**: true

#### findings [11]

**severity**: minor

**issue**:

"Phase" names two different things: the internal ordering-key component in (RaiseIndex, Phase, Sequence) and the public diagnostic Phase (Validation | InlineCompilation | FirstCall | Execution).

**edit**:

Replace "`(RaiseIndex, Phase, Sequence)`" with "`(RaiseIndex, Stage, Sequence)`". The ordering representation is internal, so the rename costs nothing.

**needsUserDecision**: false

#### findings [12]

**severity**: minor

**issue**:

The UESCAPE representation is described inconsistently. "Trivia is computed lazily from the gaps between tokens" cannot produce UescapeClauseTrivia, whose tokens "stay in the table". The Token filter's "`check_uescapechar` counts bytes" is also wrong: parser.c:277 counts bytes with `strlen(escstr) != 1`, and check_uescapechar only checks the character class. The Input domain bullet ("the UESCAPE `strlen`") and Porting hazards already state the byte and position rules correctly.

**edit**:

(a) Replace "Trivia is computed lazily from the gaps between tokens," with "Trivia is computed lazily from the gaps between parser tokens (the UESCAPE clause below is the one structured exception),". (b) Replace "- **Token filter**: the `_LA` forms and UESCAPE processing (`check_uescapechar` counts bytes; `str_udeescape` computes positions from the decoded value)." (lines 206-207) with "- **Token filter**: the `_LA` forms and UESCAPE processing."

**needsUserDecision**: false

#### findings [13]

**severity**: minor

**issue**:

The tree-validator's "speculation budgets" is stale. The parser section says "There is no ResetPoint in grammar code", and recovery uses no speculation.

**edit**: Replace "recursion and speculation budgets." with "recursion and lookahead (Peek distance) budgets."

**needsUserDecision**: false

#### findings [14]

**severity**: minor

**issue**:

Counts disagree between sections. The grammar-spec totals say "74 precedence uses", but the facts say 61 `%prec` uses (verified: 63 matches in REL_19 gram.y, 2 of them in comments). "134 in-chunk action checks" (+6) also reads as conflicting with "96 error sites", because the two count different units.

**edit**:

Replace "74 precedence uses, 134 in-chunk action checks" with "74 precedence entries (gram.y has 61 `%prec` uses; reconcile when writing `docs/`), 134 in-chunk action checks (per production; gram.y has 96 error sites)".

**needsUserDecision**: false

#### findings [15]

**severity**: minor

**issue**:

M6 says "LANGUAGE and AS left as SCONST tokens". LANGUAGE takes NonReservedWord_or_Sconst, and the PL resolution rules themselves say "Identifiers are normalized; `Sconst` is taken verbatim".

**edit**:

Replace "with LANGUAGE and AS left as SCONST tokens." (lines 498-499) with "with the LANGUAGE name (NonReservedWord_or_Sconst) and the AS strings kept as raw tokens."

**needsUserDecision**: false

#### findings [16]

**severity**: minor

**issue**:

The milestone lists disagree with each other and with "all 743 nonterminals covered". DO appears in both M6 and M8. TruncateStmt and the event-trigger statements (CreateEventTrigStmt, AlterEventTrigStmt) appear in no milestone.

**edit**:

In M8, replace "LISTEN/NOTIFY, DO, CALL," with "LISTEN/NOTIFY, CALL," and "LOCK, PREPARE/EXECUTE" with "LOCK, TRUNCATE, PREPARE/EXECUTE". In M7, replace "rules, triggers, publications/" with "rules, triggers, event triggers, publications/".

**needsUserDecision**: false

#### findings [17]

**severity**: minor

**issue**:

The detailed-designs intro calls every listed doc "normative for implementation", including the v2 doc, which is "Documented only; not part of v1" and "not ready to freeze". It also says the fixes are already applied, but the grammar-spec fixes are applied only "when the spec is written to docs/". And no doc is said to hold the v1 API-shape decisions taken from the v2 review.

**edit**:

(a) Replace "each adversarially reviewed and with the review fixes applied, are" + "materialized into `docs/` in M0 and are normative for implementation:" (lines 50-51) with "each adversarially reviewed, are materialized into `docs/` in M0 with all review fixes applied (including the grammar-spec corrections below); all but the v2 document are normative:". (b) Replace "tree, parser infrastructure, recovery, stability and performance." with "the v1 tree (including the v2-readiness constraints and API shape decisions), parser infrastructure, recovery, stability and performance."

**needsUserDecision**: false

#### findings [18]

**severity**: minor

**issue**:

Version naming drifts. "Core v1" (M9, the stable tier) sits next to a policy that ties the package major to PostgreSQL (19.x), and next to "Abstractions 1.0", which is a real package version. M10b also says the PL/pgSQL plugin "ships as Abstractions 1.1", but it is a separate package.

**edit**:

(a) Replace "**Versioning policy**: the package major is tied to the PostgreSQL major (19.x)." with "**Versioning policy**: the package major is tied to the PostgreSQL major (19.x); \"v1\"/\"v2\" name tree generations, not package versions." (b) Replace "It ships as Abstractions 1.1" with "It ships with Abstractions 1.1".

**needsUserDecision**: false

#### findings [19]

**severity**: minor

**issue**:

`SourceMap` is in the stable tier, which is "frozen at M2", but it is built only in M6 ("`StringConstantDecoder` plus `SourceMap`"). M1 also says the sink is "used later for ... `SourceMap`".

**edit**:

Replace "(frozen at M2; 1.0 ships with core v1)" with "(frozen at M2, except `SourceMap`, which freezes once M6 builds it; 1.0 ships with core v1)".

**needsUserDecision**: false

#### findings [20]

**severity**: minor

**issue**:

Stale revision text remains. The v2 bullet "Its content is the result of the `editable-tree-design` workflow ..." repeats "Design status". The PL heading carries workflow history ("Design B won ...; review fixes for 1 critical and 7 major defects applied"). "no arena or table types" in the v1 readiness constraints names the storage from the two-outputs option, which v1 does not have.

**edit**:

(a) Delete the bullet "Its content is the result of the `editable-tree-design` workflow (designs, merge, two adversarial reviews, fixes)." (lines 160-161). (b) Shorten the heading starting "### Pluggable procedural languages (spec:" to "### Pluggable procedural languages (spec: `docs/design/pl-plugins.md`)"; the decision log already cites the pl-plugin design and review. (c) Replace "no arena or table" + "types." (lines 124-125) with "no table types."

**needsUserDecision**: false

#### findings [21]

**severity**: minor

**issue**:

Two places claim the psql-19 emulator: tools/OracleRunner and the product's Scripting/. Recovery's "Statement resync that replays psql's tracker" (M2) needs it in the product, not in a tool.

**edit**:

(a) Replace "psql-19 emulator, corpus extraction, recording, reporting" with "corpus extraction (via the product's psql-19 emulator), recording, reporting". (b) Replace "The psql emulator, corpus extraction," with "The psql-19 emulator (product `Scripting/`; also used by recovery resync), corpus extraction,".

**needsUserDecision**: false

#### findings [22]

**severity**: minor

**issue**:

The Script API says `PsqlMetaCommandSyntax` exists "from day one", but the script API ships in M9. The Roots list also has no root that can hold these nodes.

**edit**:

(a) Replace "from day one." with "in v1." (b) Replace "PL/pgSQL expression and PL/pgSQL assignment roots." with "PL/pgSQL expression and PL/pgSQL assignment roots; the psql-script root that holds statements and `PsqlMetaCommandSyntax`."

**needsUserDecision**: false

#### findings [23]

**severity**: minor

**issue**:

The SyntaxToken shape drifts. The PL section says the core keeps "`SyntaxTree`/`SyntaxNode`/`SyntaxToken`/`SyntaxKind` (closed; sealed covariant overrides ...)", but SyntaxToken is a readonly struct, which can be neither closed nor covariantly overridden. The member list also omits `LexicalKind` (contextual-keyword model) and the `TokenValue` union that the decision log records.

**edit**:

(a) Replace "The core keeps `SyntaxTree`/`SyntaxNode`/`SyntaxToken`/`SyntaxKind` (closed; sealed covariant overrides keep typed access non-virtual)." (lines 285-286) with "The core keeps `SyntaxTree`, the closed `SyntaxNode` (sealed covariant overrides keep typed access non-virtual), the `SyntaxToken` struct and `SyntaxKind`." (b) Replace "Members: Kind, Text, ValueText (normalized identifier or decoded literal), lazy Value, Span, FullSpan," with "Members: Kind, LexicalKind, Text, ValueText (normalized identifier or decoded literal), lazy `Value` (`TokenValue` union, P), Span, FullSpan,".

**needsUserDecision**: false

#### findings [24]

**severity**: minor

**issue**:

"Equivalence ... defined semantically" clashes with `EquivalenceMode.Exact | Semantic`, which makes Semantic only one of the modes.

**edit**: Replace "semantically, not by storage identity." with "by content, not by storage identity."

**needsUserDecision**: false

#### findings [25]

**severity**: minor

**issue**:

The no-recursion rule is stated three times. The walker's large-stack hop appears in lines 108-109 and again in 143-144. PgLocation is listed as iterative in line 142 and again in lines 247-248.

**edit**:

(a) Delete "The walker hops to a large stack with a guard." (lines 108-109). (b) Delete the sub-bullet "The `exprLocation` port (`PgLocation`) is **iterative**. Recursion over CST nodes is banned in parser and check code, enforced by a test." (lines 247-248). Replace "**No library algorithm recurses over the tree**:" with "**No library algorithm recurses over the tree** (a test enforces it in parser and check code):".

**needsUserDecision**: false

#### findings [26]

**severity**: minor

**issue**:

M2 says the benchmark suite is "recorded as the v2 baseline". The Results bullet and M9 ("updated with the measured v1 baseline") make the full v1 the baseline, and a vertical-slice number is not one.

**edit**: Replace "allocation-budget tests (recorded as the v2 baseline), and" with "allocation-budget tests, and".

**needsUserDecision**: false

#### findings [27]

**severity**: minor

**issue**:

The benchmark section disagrees with the PL verification, which requires JIT, R2R and NativeAOT, while the benchmarks list only JIT and Native AOT. A ±10% throughput gate also sits under "Allocation budgets as deterministic unit tests", but throughput is not deterministic.

**edit**:

(a) Replace "JIT and Native AOT; cold start." with "JIT, R2R and Native AOT; cold start." (b) Remove "CI gates: ±10% throughput, and any allocation regression fails." from that sub-list. Add a sibling bullet: "- **CI gates**: ±10% throughput (benchmark job); any allocation regression fails (unit tests)."

**needsUserDecision**: false

#### findings [28]

**severity**: minor

**issue**:

The Utility checks say "Catalog and GUC steps are assumed to succeed and are excluded from the gates", yet the same bullet lists "SET-item GUC validation" as a check.

**edit**:

Replace "Catalog and GUC steps are assumed to" + "succeed and are excluded from the gates." (lines 317-318) with "Catalog lookups and GUC checks that need server state are assumed to succeed and are excluded from the gates."

**needsUserDecision**: false

#### findings [29]

**severity**: minor

**issue**:

The decision log and the Context's U list do not match. The U goals "linear time, no stack overflow, no exception escapes" (Context) have no U row. The U row "Benchmarks with allocations" has no counterpart in the Context's U list.

**edit**:

Insert after "| v1 tree: source-backed, read-only, no per-token allocations; editable tree documented as potential v2 | U |" the row "| Linear time, no stack overflow, no exception escapes | U |". In the Context, after "exception escapes." (line 23), append " Benchmarks report allocations as well as speed."

**needsUserDecision**: false

#### findings [30]

**severity**: minor

**issue**:

The gates require "the NOTICE/WARNING list" to equal the oracle, but the lexer adds library warnings (U+0000, lone surrogates) that PostgreSQL never emits. The record has `IsPostgresCompatible` for exactly this case.

**edit**:

Replace "the first Error and the NOTICE/WARNING list" with "the first Error and the `IsPostgresCompatible` NOTICE/WARNING list".

**needsUserDecision**: false

#### findings [31]

**severity**: minor

**issue**:

The oracle build exports `gram.output`, and GrammarTools needs its "resolved as" lines (the 181 explicit-error entries). The established facts say this requires `--report=state,solved`, but a default PostgreSQL build produces no report. `make BISONFLAGS=...` would also override gram.c's target-specific `-d`; Makefile.global appends `$(YFLAGS)`, so YFLAGS is the right knob.

**edit**:

Replace "with readline/ICU/zlib and a sanitized PATH." with "with readline/ICU/zlib and a sanitized PATH, then `make YFLAGS='--report=state,solved'` (YFLAGS keeps gram.c's `-d`)."

**needsUserDecision**: false

