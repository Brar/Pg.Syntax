# Editable two-layer syntax tree: merged design (architecture + editing/IDE)

> **Not normative for v1.** This documents a *potential* v2 (plan: "v2 (potential, not scheduled)"). v1 must not block it; nothing here is scheduled.
>
> Source: workflow results [03-synthesize](../planning/workflows/editable-tree-design/agents/03-synthesize.md), [04-review-api-usecases](../planning/workflows/editable-tree-design/agents/04-review-api-usecases.md), [05-review-perf-stability-compat](../planning/workflows/editable-tree-design/agents/05-review-perf-stability-compat.md), [06-apply-fixes](../planning/workflows/editable-tree-design/agents/06-apply-fixes.md). The fixes of the workflow's apply-fixes step and both reviews are applied and listed under [Review items](#review-items).

## Status

- **Design status.** Workflow `editable-tree-design` produced designs A and E, their merge (§1–§22), two adversarial reviews and an apply-fixes step.
  - Both reviews concluded "not ready to freeze yet". ER1 found 2 critical, 7 major and 8 minor defects; ER2 found 1 critical, 7 major and 8 minor.
  - The apply-fixes step applied 19 fixes (EF-A1–EF-A19) and rejected 13 with reasons (EF-R1–EF-R13), but only in its plan section. M0 step 2 applied the 19 fixes to the design text here; [Review items](#review-items) says where. Nobody has reviewed the fixed text again.
- **What v1 already does for v2.** v1's tree is source-backed and read-only. Its "v2-readiness constraints" and its "API shape decisions taken now so v2 stays non-breaking" are in [syntax-tree.md](syntax-tree.md) and are not repeated here. Several of those decisions come from this design and its reviews: the contextual-keyword model (`LexicalKind`, `NameCategory` slot metadata), the text layer, no library recursion over the tree, and closed categories frozen per major.
  - Where this design and v1's public API differ, v1's API stands, because the readiness constraints exist so that a v2 can be added without breaking v1 users (P). Known differences:
    - §11.8's `[Flags] SyntaxEquivalence` (default `Structural`) versus v1's `IsEquivalentTo(other, EquivalenceMode.Exact | Semantic)`;
    - §1 #21's `object? Value` versus the plan's `TokenValue` union (P, unconfirmed);
    - §7.7's `Diagnostic` fields versus v1's record in the Abstractions stable tier (`Location`, `PostgresPosition`, `Layer`, `Phase`);
    - `SyntaxList.AsSpan`, which §3 drops, if v1 ships it;
    - the `RoleId` name category (§12.2), which v1's `NameCategory` list lacks.
- **v1 baseline.** v1's benchmark results (plan: Verification 6) are recorded as the v2 baseline: the same harness, workloads, and allocation and retained-memory columns would later measure what an editable tree costs. M9 updates this document with the measured v1 numbers. Not measured yet.
- **Open conflict, to settle at the M2 API review** (plan: "The review also settles the `ExtensionSyntaxNode` question"): this design's `ExtensionSyntaxNode` seam (§8.6, §15.4) versus the separate embedded trees of the PL design ([pl-plugins.md](pl-plugins.md)).
  - A closed `SyntaxNode` cannot gain the seam within 19.x. Either v1 reserves the member, or v2 commits to separate trees.
  - EF-A19 has the seam ship `[Experimental]` with core v1. It was written when this tree was planned for v1, and it is an input to that review, not a decision.
- **Milestones.** The milestone labels in this document (M0–M11; the plan is in §21) come from when this tree was planned for v1. v2 is not scheduled, so they only give the order of the work.
- **Provenance** ([decisions.md](../planning/decisions.md)).
  - User decisions (U): v1 is source-backed and read-only, and the editable tree is documented as a potential v2; clear boundaries and documentation if two tree APIs ever exist (§24); benchmarks that report allocations as well as speed.
  - Everything else is a proposal (P: the designs, the merge, the apply-fixes step's triage, the two-outputs architecture of §23, and the rules and criteria of §24) or comes from the reviews (R).
  - Two user decisions of 2026-10-02 were reversed the same day: one editable tree for every use in v1 (the Driver below), and "one parser, two tree outputs", both public, which moved here as an option (§23).

## Origin and conventions

Driver: when this design was written, the user had decided (2026-10-02) that one tree must serve the formatter, the linter, refactorings, SQL generation and IDE features (LSP, incremental reparse, navigation). The user later switched v1 back to the source-backed, read-only tree and had this design kept as a potential v2 (Status). This document merges design **A** (architecture, performance, stability) and design **E** (editing, SQL generation, formatter/linter foundations, IDE). Written for v1, it would have replaced the plan's source-backed tree; as a v2 it must leave v1's public API intact.

Target files when it was planned for v1: `docs/design/syntax-tree.md` (§3–§10, §16–§20) and `docs/design/editing-and-ide.md` (§11–§15). As a v2 design, all of it stays in this document.

Tags:
- **[roslyn]** taken from Roslyn (file named);
- **[pg]** forced by PostgreSQL;
- **[design]** our own decision;
- **[measure]** an estimate that the M2 benchmark confirms or replaces;
- **[fix]** a defect of A or E that this merge corrects.

**Re-verified for the merge** (read-only):
- Roslyn core syntax:
  - `GreenNode.cs`: ushort kind, 16-bit flags plus slot count, int width. `GetLeadingTriviaWidth` descends to the first terminal. Annotations and diagnostics live in `ConditionalWeakTable`s.
  - `InternalSyntax/SyntaxList.cs`: `WithLotsOfChildren` from 10 children.
  - `InternalSyntax/SyntaxNodeCache.cs`: 2^16 entries, at most 3 children, and only nodes without missing tokens, diagnostics, annotations, skipped text or structured trivia.
  - `SyntaxNode.cs`: `GetRed` with compare-and-swap (CAS), and weak lists.
- Roslyn C# parser and syntax:
  - `Parser/Blender.cs`: `ExtendToAffectedRange` moves back to `token.Position − 1`, plus one more token.
  - `Parser/Blender.Reader.cs`: `CanReuse` rejects annotations, diagnostics, zero width, and missing or incomplete nodes.
  - `Parser/QuickScanner.cs`: `MaxCachedTokenSize = 42`.
  - `Syntax/SyntaxReplacer.cs`: `ShouldVisit` tests every target span at each visited node, which is O(n·k).
  - `Syntax/SyntaxNormalizer.cs`: `GetDeclarationDepth` is recursive.
  - `CSharpSyntaxRewriter.cs`: `StackGuard.EnsureSufficientExecutionStack` throws.
  - `Errors/ErrorCode.cs`: closed types are implicitly abstract, and `ERR_ClosedBaseTypeBaseFromOtherAssembly` forbids only direct derivation from another assembly.
- PostgreSQL REL_19:
  - gram.y 834–912 (precedence) and 923–989 (`parse_toplevel` and `stmtmulti`: no checks in the `stmtmulti` actions; the LR base is 1, then 3).
  - gram.y 17800–17821 (RoleSpec compares the dequoted value against `public` and `none`) and 17930–17965 (the name hierarchy).
  - `parser.c` `base_yylex`: look-ahead only after FORMAT, NOT, NULLS_P, WITH, WITHOUT, UIDENT and USCONST.
  - `scan.l` 204–235: `--` comments are whitespace; quote continuation needs a newline; `quotecontinuefail` reads `{whitespace}*"-"?`.
  - `scan.l` 328–329 (identifier characters) and 362–363 (`self` and `op_chars`).
  - `kwlist.h`: 13 unreserved keywords are AS_LABEL (day, filter, hour, ignore, minute, month, over, respect, second, varying, within, without, year).
  - `ruleutils.c`: `quote_identifier`, and the `$function$` → `$functionx$` tag rule.
  - `fe_utils/string_utils.c`: `appendStringLiteralDQ`.
  - `scansup.c`: `downcase_identifier` folds ASCII only for multibyte encodings.

---

## 1. Conflicts and how they are resolved

| # | Topic | A | E | Decision and reason |
|---|---|---|---|---|
| 1 | Where diagnostics live | `StatementParseInfo` inline in the green RawStatement or root, with statement-relative keys | anchored on green tokens (`GreenTokenWithDiagnostics`), ordered by anchor position | **A.** Each statement green stays a pure function of its own tokens and LR base, which reuse and the `S_bad; S_ok` property need. Tokens stay cacheable; E's variant could never be shared. No diagnostic is carried into a context where it is wrong. The keys are the plan's keys, made statement-relative. |
| 2 | Diagnostics of edited trees | unchanged statements "keep exact info" | carried diagnostics that may be stale (`IsParsed = false`) | **Lazily reparsed diagnostics (§7.5) [fix].** Both are inexact in three cases: a statement without a present `;` spills diagnostics onto its successor's first token; bracket partners can cross a `;`; and the LR base changes at index 0. An edited tree's `Diagnostics` and `FirstError` are those of its lazily cached incremental `Reparse()`, so they are exact for every tree. A public rule that trusts statements by their green kinds is unsound, because edited trivia can turn a "present `;`" into comment text. |
| 3 | Trivia representation | itemized green trivia with singletons | one `GreenTriviaRun` per gap, itemized lazily | **A.** The editing APIs (`ReplaceTrivia`, `Insert*Trivia`, the remover) need items. Common gaps are singletons (0 B). Lazy runs save a few bytes per comment but cost a second representation and an extra CAS. |
| 4 | Parser input and gap data | windowed, pooled, transient `TokenData` | eager `TokenData[]` plus a `TriviaData` gap table; incremental windows with "Unknown" bracket partners | **A, extended.** One windowed mechanism serves full and incremental parses. There is no gap table: the `TokenBuilder` scans each gap once with the exact trivia scanner, and most gaps are one space. Windows end only where the bracket stack is empty, so partners are always complete and "Unknown" never arises. |
| 5 | Incremental restart point | the statement containing the change start, then back over predecessors without `;` | two tokens before the change, widened to the statement and back to a boundary after a present `;` | **Merged [fix].** Start from the statement containing `max(0, c − 2)`, then go back to a *clean join* (§5.2): after a present top-level `;` **with an empty lexer bracket stack and no block comment left open**, ending a self-contained statement whose recorded look-ahead is unchanged. The `−2` is needed because the trailing-trivia scan after a `;` reads two characters past the boundary: in `;-x`, inserting `-` creates a comment; A missed this. Both designs missed that an inserted `)` can re-match an earlier `(` across a `;`. E's two-token look-back is not needed, because a present `;` is a lexical barrier (§10.3 L2). |
| 6 | Splice | reuse the whole old suffix after the first aligned boundary | stop before annotated statements | **Merged [fix].** Splice maximal runs of *reusable* statements that start at clean joins and end at clean boundaries, and resume parsing after each run. EOF is pseudo-statement m and follows the same rule. A's whole-suffix reuse kept unverified and annotated statements behind the first one, which breaks incremental ≡ full. |
| 7 | Large lists and the root list | `ListChunked` (≥ 4096 elements, two-level directory) for all lists | a B+-tree (fan-out 32) for the root list only; flat lists with offsets above 32 | **One 256-way chunked B+-tree for every list of ≥ 4096 elements** (statements, VALUES rows, IN lists), and `ListLots` from 10 children [roslyn threshold]. Offsets and splices are O(log n), with no LOH arrays. |
| 8 | Statement offsets | a lazily cached `int[]` of statement full starts per tree | list offsets | **E.** An O(m) array per tree version makes every keystroke O(m). The list's own offsets and cumulative widths give O(1) or O(log m). |
| 9 | Text API | `string` text and `WithChangedText(string)` | `SourceText` (rope `ChangedText`, change ranges, incremental line map) | **E**, plus a `TextWindow` for the lexer: a zero-copy span for `StringText`, chunk refill and token restart for ropes. A's string overloads remain as conveniences. Copying an O(n) string per keystroke would miss the latency target. |
| 10 | Name tokens | the keyword kind as lexed | `Kind = IdentifierToken` in name slots; `LexicalKind` keeps the keyword | **E** [roslyn contextual kinds], stored only for names spelled like keywords (`ContextualIdentifierToken`, 56 B). Formatters, classifiers and renames must not treat a column named `action` as a keyword. |
| 11 | Equivalence | `SqlEquivalence {Default, Text, Full}` | `[Flags] SyntaxEquivalence` with default `Exact` | **E's flags.** The default argument is the new combination `Structural` (IgnoreTrivia + IgnoreKeywordCase): Roslyn's `IsEquivalentTo` ignores trivia, and SQL keywords are case-insensitive. |
| 12 | Default identifier quoting | `quote_identifier`, claimed "valid in every name position" | `Minimal` by the slot's `NameCategory` | **`PostgresCompatible` (`quote_identifier` plus whatever quoting the slot's `NameCategory` requires) is the default; `Minimal` and `Always` are opt-in; factories validate the slot's `NameCategory` [fix].** A's claim is false: the 13 AS_LABEL unreserved keywords are invalid as bare labels, and RoleSpec rejects `public` and `none`. E's `Minimal` relies on per-slot acceptance that is not context-complete (col_name keywords in type contexts), and it breaks when a refactoring moves a token between slots. The builder always emits `AS`. |
| 13 | Lexical safety of printing | `IsLexicallySafe` pair table plus a per-pair re-lex | `NeedsSeparator` table plus re-lex verification of synthesized regions, with fix-ups | **Both, split by use.** The generated, exhaustively tested separator table (keyed by lexeme classes, §12.6) drives the formatter, `NormalizeWhitespace` and `Finalize`. `Finalize`, which `ToSql`, `SyntaxEditor` and every fix run, also re-lexes the *edited* regions with the lexer and filter, and repairs `_LA` and UESCAPE hazards by quoting a name [fix]. Pairwise checks cannot see filter hazards that span three tokens. |
| 14 | Finding "new" regions | `ContainsElastic` / `ContainsUnverified` | a `ContainsSynthesized` flag | **No `ContainsSynthesized`.** Statements without parse info (`ContainsUnverified`) and unclean joins (§5.2) already mark every place whose text or adjacency may be new; swapping two parsed statements can produce `…1SELECT` without any synthesized token. Flag bits are scarce. |
| 15 | Formatter vs normalizer | iterative normalizer with `[Format]` slot hints | rule engine with presets | **One engine**: E's API, options and hard constraints, implemented iteratively with A's frame stack. Generated slot hints are the default rules. `NormalizeWhitespace` rewrites all gaps; `ToSql` rewrites elastic gaps only. |
| 16 | Replace and remove algorithm | iterative path copying | Roslyn replacer and remover semantics | **A's algorithm with E's semantics**: Roslyn's `compute(original, rewritten)` and its separator and trivia rules, plus E's SQL rules (`MinCount`, required slots, `KeepComments`), generated slot validators on every changed slot and a `TriviaTransfer` option [fix]. Roslyn's replacer is O(n·k). |
| 17 | Tree status | `TreeStatus {Parsed, PartiallyVerified}` | `IsParsed` | **`IsVerified`**, decided structurally: the root carries tail info, contains no unverified statement, and every parse info's options fingerprint equals the tree's options [fix]. Text-preserving rebuilds (annotations, tracking) keep it. |
| 18 | Diagnostic caps | in the tree view | per statement and in the view | **E, keeping every NOTICE/WARNING [fix].** A per-statement storage cap keeps every PostgreSQL NOTICE/WARNING and everything keyed up to that statement's first Error; it drops only later Errors and library-only diagnostics. It is deterministic, so statements stay reusable. The view applies NOTICE reachability and `MaxDiagnostics`, which keeps everything up to `FirstError` and every reachable NOTICE/WARNING. |
| 19 | EOF diagnostics | "root-relative" offsets | (not covered) | **EOF-relative** [fix]. Root-relative offsets are wrong once an old EOF is spliced after an edit with δ ≠ 0. |
| 20 | Walker | generated | hand-written over `ChildNodesAndTokens` | **Generated**, as the plan already does. Plugin extension mode needs it too. |
| 21 | `SyntaxToken.Value` | `object?` plus typed accessors | `object?` | **`object?` plus non-boxing accessors.** The plan's unconfirmed `TokenValue` union is dropped; if v1 ships it, v2 keeps it (Status). |
| 22 | Token cache scope | local 2K table backed by a shared 64K table | per-parse cache | **A.** The shared table also deduplicates across incremental versions and trees. An `AppContext` switch disables sharing. |
| 23 | Milestones | M0/M2/M9 | M0/M2/M9/M10/M11 | **Merged in §21** (labels from the v1-era schedule, see Status): core, edits, Finalize, generation and incremental parsing in M2; formatter presets, linter, IDE services, chunked lists and script-mode incremental parsing in M9 [fix]; embedded editing in M6 and M10b; the full psql entry state (variables, `\if`, SINGLELINE) in M11. |

---

## 2. Guarantees

Each guarantee has a gate in §20.

- **G1 Round trip.** `tree.GetRoot().ToFullString() == text` for every parse: any input, mode and recovery, including U+0000 and lone surrogates.
- **G2 Exact diagnostics, for every tree [fix].**
  - Every tree reports PostgreSQL's FirstError (message, SQLSTATE, cursor, detail, hint), its ordering, and the reachable NOTICE/WARNING list, as the oracle contract requires.
  - Verified trees read them from their parse info. Edited (unverified) trees report those of their lazily cached incremental `Reparse()` (§7.5), so `FirstError` is always authoritative.
- **G3 Incremental ≡ full.** `WithChangedText` and `Reparse` produce a green tree that is structurally equal to `Parse(text)` (trivia, flags and parse info included), with identical `Diagnostics` and `FirstError`.
- **G4 Bounded complexity.** Parsing is O(n). Every API stays within the contract in §8.5. Nothing is quadratic, including on 1M-deep chains, 1M-element lists and 500k-statement scripts.
- **G5 No crashes.**
  - No code path in the library can overflow the stack.
  - Parsing never throws because of its input.
  - APIs throw only for misuse, cancellation or out-of-memory. The one exception: on platforms without threads, user-recursive visitors may throw `InsufficientExecutionStackException`.
- **G6 Thread safety and determinism.**
  - Trees are deeply immutable, and all lazy state is published with CAS.
  - Caches are lock-free and bounded.
  - The same text and options give structurally equal greens and identical diagnostics on every thread and stack path.
- **G7 Valid SQL generation, after Finalize [fix].** A tree built or edited through `SyntaxFactory`, `Sql` or the editing APIs, once finalized (§12.6; `ToSql()` finalizes):
  - re-lexes token for token (kinds, values, `_LA` and UESCAPE);
  - reparses without new diagnostics into a `Semantic`-equivalent tree;
  - is sampled against the oracle's location-stripped `nodeToString`.
- **G8 Embedded edits round-trip.**
  - The re-encoded host literal decodes exactly to the new embedded text.
  - Host changes stay inside the literal, plus at most one separator space.
  - The changes are minimal when the quoting style is kept.
- **G9 Formatting is safe.** For the formatter and `NormalizeWhitespace`:
  - `Parse(Format(x))` is `Semantic`-equivalent to `Parse(x)`; where a plugin formatter reformats a routine body (the only way bodies are formatted), the embedded trees are compared instead of the literal values [fix];
  - the multiset of comments is unchanged;
  - formatting is idempotent.

---

## 3. Pipeline and ownership

```
SourceText ─► TextWindow ─► Lexer (scan.l-exact; resumable in INITIAL at every token start)
  ─► TokenWindow: pooled TokenData[] (16 B, 1:1 with core_yylex; Aux = bracket partner / int value / UESCAPE char)
  ─► Filter (_LA bit, UESCAPE merge) ─► RD parser (LR accounting, recovery, checks, ordering keys)
       Eat/Skip   ─► TokenBuilder ─► GreenToken + trivia items (tier 0 / tier 1 / create)
       node done  ─► generated GreenFactory (node cache) ─► nonterminal or list (pooled value stack)
       statement  ─► green RawStatement + StatementParseInfo
  ─► green root + TailParseInfo ─► SyntaxTree { SourceText, options, mode, root }
  ─► red root (CAS, once) ─► red children (lazy, CAS) ─► SyntaxToken / SyntaxTrivia structs on demand
```

- **Greens** own their text and trivia. They hold no position, parent, tree, options or source reference, so they can be shared across trees, incremental versions, threads and the deduplication caches.
- **Source text.** A tree whose text is known (from `Parse`, `WithChangedText` or `Reparse`) keeps its `SourceText`, and `ToFullString` on its nodes is a substring. Edited trees write their text lazily with an iterative `WriteTo` and cache it.
- **Not used by this design.** These are mechanisms of v1's source-backed tree ([syntax-tree.md](syntax-tree.md)):
  - the source-backed token table;
  - the per-tree position tables;
  - the missing-token side table;
  - lazy gap trivia;
  - the handle-based `SyntaxToken`;
  - `SyntaxList.AsSpan`.

  Under the "one parser, two tree outputs" option (§23), the source-backed storage stays as the fast tree's arena.

---

## 4. Green layer (internal; `Syntax/InternalSyntax/` in `Pg.Syntax`)

### 4.1 Base type: 24 bytes [roslyn GreenNode, NodeFlagsAndSlotCount]

```csharp
internal closed partial class GreenNode       // implicitly abstract; direct cases: GreenToken | GreenTrivia | GreenNonTerminal
{
    private readonly ushort _rawKind;        // SyntaxKind, or a plugin raw kind (§15.4)
    private ushort _flagsAndSlotCount;       // 12 flag bits + 4-bit slot count (15 = computed by the subclass)
    private int _fullWidth;                  // UTF-16 units including trivia → 16 B header + 8 B = 24 B on x64
    public abstract int LeadingTriviaWidth { get; }    // O(1) in every subclass (§4.2)
    public abstract int TrailingTriviaWidth { get; }
    internal abstract GreenNode? GetSlot(int index);
    internal abstract SyntaxNode CreateRed(SyntaxNode? parent, int position);
    internal abstract GreenNode WithSlots(ReadOnlySpan<GreenNode?> slots, bool textPreserving = false); // generated
    internal abstract GreenNode SetAnnotations(SyntaxAnnotation[]? annotations);                        // clone
    // No member recurses: GetFirstTerminal/GetLastTerminal are loops; WriteTo and Equivalent use pooled explicit stacks.
}
```

`WithSlots` behaviour:
- It keeps annotations.
- It drops the statement's or root's parse info unless `textPreserving` is set. That flag is used only by annotation and tracking rebuilds, which change no text.
- `SetAnnotations` always keeps parse info.

### 4.2 Nonterminals: 32 bytes, with cached trivia widths [design]

- `GreenNonTerminal` adds `_leadingTriviaWidth` and `_trailingTriviaWidth`. They are copied in O(1) at construction from the first and last non-null slot, using a generated `?:` chain over the optional slots.
- **Why.** Roslyn's `GetLeadingTriviaWidth` descends to the first terminal.
  - On a left-associative chain such as `1+1+…+1`, the CST is O(n) deep while the LR depth stays tiny.
  - Computing `Span` for every node then costs O(n²).
  - With the cache, `Span`, `SpanStart` and `Width` are O(1), and red nodes need no extra fields.

### 4.3 Flags (12 bits; inherited unless noted)

- `IsNotMissing` (inverted encoding [roslyn]);
- `ContainsMissing`, `ContainsSkippedText`, `ContainsStructuredTrivia`;
- `ContainsDiagnostics`: set only by statement or root greens whose parse info holds diagnostics;
- `ContainsAnnotations`, and `HasAnnotationsDirectly` (not inherited);
- `ContainsUnverified`: a statement or root green without parse info;
- `ContainsElastic`;
- two spelling bits: for tokens, Canonical/Upper/Lower/Text; for trivia, the first bit means elastic;
- one spare bit.

E's other proposed flags are not needed:
- `ContainsErrors` comes from parse info.
- The UESCAPE clause is a property of its token.
- Synthesized regions are covered by statements without parse info, unclean joins (§5.2) and Finalize's re-lex (§12.6) [fix].
- Invisible text exists only on EOF.

### 4.4 Lists [roslyn shapes, plus chunking]

| Elements | Green shape | Size (x64) |
|---|---|---|
| 0 | `null` slot | 0 |
| 1 | the element itself (separated lists too) | 0 |
| 2 / 3 | `List2` / `List3` (node-cacheable) | 48 / 56 B |
| 4–9 | `ListMany(ArrayElement<GreenNode>[])` | 40 + 24 + 8n |
| 10–4095 | `ListLots`: `int[]` offsets, O(1) `GetSlotOffset`, binary-search `FindSlotIndexContainingOffset` | + 24 + 4n |
| ≥ 4096 | `ListChunked`: a 256-way B+-tree; leaves are `ListLots` with ≤ 256 children; inner nodes hold child references, cumulative slot counts, cumulative widths and statement aggregates (counts of unverified and non-self-contained statements, for the blender's reuse checks, §7.5 and §10.1); parser-built root-list chunks also carry a joins-verified bit (§5.2) [fix] | O(log n) indexing; a splice copies one leaf (2 KB) and one inner node per level |

- Separated lists interleave elements and separators. SQL never has a trailing separator; recovery inserts a missing element instead.
- Every algorithm goes through `SlotCount`, `GetSlot`, `GetSlotOffset` and `FindSlotIndexContainingOffset` only.
- CI also runs the whole suite with the chunk threshold set to 8 and leaves of 4.

### 4.5 Tokens (`GreenToken`, closed)

Token text never allocates on access.

| Class | Size | Used for |
|---|---|---|
| `FixedToken(kind, spelling)` | 24 B, global singletons | punctuation, EOF, and keywords spelled exactly in UPPER or lower case |
| `FixedTokenWithTrivia` | 40 B | the same with trivia; singleton table for the trailing trivia `" "`, LF, CRLF and elastic |
| `TextToken` | 48 B | identifiers equal to their value, operators, FCONST, `$n`, `{other}`, psql variables, mixed-case keywords |
| `ContextualIdentifierToken` | 56 B | a name spelled like a keyword: `Kind = IdentifierToken`; the field `LexicalKind` holds the keyword [roslyn SyntaxIdentifierExtended] |
| `IdentifierToken` | 56 B | + cached `ValueText` (downcased, dequoted or U&-decoded, truncated to 63 bytes; NAMEDATALEN is fixed at 64) |
| `IntegerToken` | 56 B | + an `int` value from `Aux` (ICONST, `$n`) |
| `StringToken` | 56 B | + cached decoded value for every string form: standard, E, U&, B, X, dollar, continuation segments |
| `MissingToken(kind)` | 24 B singleton (40 B with trivia after edits) | recovery; zero width |

- **Kind and LexicalKind.**
  - `Kind` is the syntactic role. Name slots (ColId, ColLabel, BareColLabel, …) always hold `IdentifierToken`; `LexicalKind` is what the lexer produced, for example `ActionKeyword`.
  - Keywords in keyword positions have `Kind == LexicalKind`.
  - `_LA` forms never appear in the tree.
- **`N'…'` is two tokens [fix]**, as scan.l produces them ({xnstart}: `yyless(1)`): the NCHAR keyword spelled `N` or `n`, without trailing trivia, then the string token. gram.y parses the pair as `ConstTypename Sconst` (two shifts, `CoreTokenCount` 2). A must-not-separate pair keeps them adjacent (§13.2): `N 'abc'` would be the identifier `n` followed by a string.
- **Value caches** are written with benign races (`Volatile.Write`): every writer stores the same immutable string.
- **`U&'…' UESCAPE '!'`** is one token with text `U&'…'`.
  - Its trailing trivia is the trivia up to `UESCAPE`, followed by structured `UescapeClauseTrivia(UescapeKeyword, EscapeString)`.
  - The clause is *semantic*: the trivia APIs, the remover and the formatter keep it attached.
  - A failed merge keeps the clause with a `MissingToken` string, and the following token stays in the stream (the review's three-token shape). An invalid escape character keeps the string, and the error is reported through parse info.

### 4.6 Trivia

- **`GreenTrivia(kind, text)`** (32 B) has these kinds:
  - `WhitespaceTrivia` (`[ \t\f\v]+`);
  - `EndOfLineTrivia` (CRLF as one item, LF or CR);
  - `SingleLineCommentTrivia` (`--…`, without its EOL);
  - `MultiLineCommentTrivia` (nested, possibly unterminated up to the end of the text);
  - `InvisibleTextTrivia` (from U+0000 to the end);
  - `SkippedTextTrivia`;
  - elastic markers (zero width).
- **Singletons:** runs of up to 32 spaces, `\t`, `\t\t`, LF, CRLF, CR, and the elastic space, marker and EOL. Other whitespace runs of at most 32 characters go through the trivia cache. Comments allocate.
- **Structured trivia:**
  - `SkippedTokensTriviaSyntax(SyntaxTokenList)`: one item per skipped run, each skipped token with its own trivia [roslyn];
  - `UescapeClauseTriviaSyntax`.
- **Trivia lists** are green lists: `null`, a single trivia, `List2`/`List3`, or `ListMany`.

### 4.7 Validator (runs after every test parse and every test edit)

1. Concatenating all token full texts reproduces the text (G1).
2. Widths, flags, cached trivia widths and chunk aggregates equal their recomputation.
3. There are no empty or single-element list nodes, and chunk shapes are valid.
4. Separated lists have an odd slot count with separators in the odd slots.
5. Every parsed statement and root carries parse info; exactly the edited or factory-built ones lack it.
6. No green node references a red node, a tree or source text.
7. In parsed trees, the trivia split rule (§5.3) holds at every gap.

---

## 5. From text to green tokens

### 5.1 TextWindow, lexer and TokenWindow [design]

- **TextWindow.**
  - It hands the lexer contiguous `ReadOnlySpan<char>` chunks: the whole string for `StringText` (zero copy), or pooled copies of at least 16 KB for a rope `ChangedText`.
  - A scanning loop that reaches a chunk end before the end of the text returns `NeedMore`. The window then refills, doubling the chunk, and the token restarts.
  - The lexer is in INITIAL at every token start, so restarting is exact.
- **TokenWindow.**
  - It appends `TokenData` to a rented array until at least 16 KB have been lexed and it reaches a `;` with an empty bracket stack, or EOF. There is no psql begin-depth condition: the core parser sees psql segments only as sent buffers, and psql's begin heuristic could otherwise keep every later window open to EOF [fix].
  - In incremental parses the window is sized to the dirty run instead of 16 KB [fix].
  - `EnsureAvailable(k)` extends it: for missing-`;` recovery, unbalanced brackets, `Peek` beyond the window, and the filter's UESCAPE look-ahead.
  - Bracket partners (`Aux`) inside a window are always complete, because windows end only where the stack is empty. An unmatched `(` extends the window to EOF.
  - `Compact()` drops completed statements' entries, amortized: it moves the live suffix only when the dead prefix is at least as large [fix].
- **Memory.** Transient memory is O(largest run + 16 KB) (runs: §5.2), and nothing is retained. That is about 250 MB less than eager `TokenData` for a 100 MB dump [measure]. An unmatched `(` makes the run reach EOF, so that case is benchmarked for memory as well as time [fix].
- **Large-stack preselection** (bracket or prefix-operator depth > 200) is decided per window.
- **Gate:** windowed lexing equals eager lexing (tokens, flags, `Aux`, lexer diagnostics) on all corpora and fuzz inputs, including with a chunk size of 3.

### 5.2 Clean boundaries [design, fix]

- **Definition.** A *clean boundary* is either offset 0, or the full end (after its trailing trivia) of a present `;` that terminates a top-level RawStatement, **where the lexer's bracket stack is empty after that `;`** and **the `;`'s trailing trivia leaves no block comment open** (unterminated, or cut by U+0000) [fix].
  - An open comment absorbs the rest of the text, and scan.l reports it at the outermost comment start, quoting everything from there to the end. A boundary after it would hide that dependency, and an old EOF could be spliced in with a stale, spurious or missing FirstError.
- **What holds there:**
  - the lexer is in INITIAL with an empty bracket stack;
  - the filter holds no look-ahead;
  - the parser state is canonical (I1, §6.4).

  Text after a clean boundary cannot change bracket partners before it, and vice versa.
- **Parse-info flags.** `StatementParseInfo` records:
  - `EntryClean`: the boundary before the statement is clean;
  - `ExitClean`: the boundary after it is clean, which implies `EndsWithSemicolon`;
  - the look-ahead of its `;`'s trailing scan: the at most two characters, or the end of the text, that the scan examined past the trailing trivia (§5.3) [fix].

  A statement with both flags is **self-contained**.
- **Clean join [fix].** A clean join is offset 0, or the boundary after a self-contained statement whose recorded look-ahead is unchanged in the current text.
  - Restarts and splices happen only at clean joins (§10.1).
  - In a tree from `Parse`, `WithChangedText` or `Reparse`, the look-ahead always matches. In an edited tree it changes when a statement gets a new neighbour (a reorder, an insertion, new leading trivia), when an edit merges a CR with an LF, or when text follows a `--` comment that ended at the old end of the text. The join is then unclean, and the statement after it is reparsed, so the trivia split stays canonical.
  - Parser-built root-list chunks carry a joins-verified bit (§4.4), so edited trees check joins only in rebuilt chunks (G4).
- **Unit of independence.** The unit is a *run*: the statements between two consecutive clean boundaries. A run has more than one statement only after missing-`;` recovery or inside unbalanced brackets.

### 5.3 Trivia split (exact; Roslyn's rule plus SQL cases)

- **The rule.**
  - `Trailing(P)` takes the whitespace and comments after a present token P, including a multi-line `/* */`. It stops after the first `EndOfLine`, or before the next token.
  - `Leading(R)` takes the rest of the gap.
- **S1 Skipped tokens.**
  - P's trailing trivia stops before a skipped token.
  - Each skipped token gets its own trivia by the same rule.
  - The run of skipped tokens becomes `SkippedTokensTrivia` at the start of the next present token's leading trivia.
- **S2 U& with UESCAPE**: see §4.5.
- **S3 First token and EOF.** The first token's leading trivia starts at offset 0. EOF's leading trivia is whatever remains. EOF sits at the end of the text, which is PostgreSQL's end-of-input position after trailing comments.
- **S4 U+0000.** EOF sits at the NUL, and its trailing trivia is `InvisibleTextTrivia`.
- **S5 Missing tokens** have zero width and no trivia. Their position is the next token's full start [roslyn].
- **S6** The merged U& triple advances three core tokens and pushes LR once.
- **Look-back consequence.** The trailing scan of P reads at most two characters past the point where it stops, to recognize `--` and `/*`. This determines the incremental look-back in §10.1. For a `;`, parse info records those characters (§5.2), which makes joins checkable in edited trees [fix].

### 5.4 Deduplication [roslyn QuickScanner, LexerCache, TextKeyedCache, StringTable]

```csharp
[MethodImpl(MethodImplOptions.AggressiveInlining)]
public GreenToken Present(ref readonly TokenData t, int nextRawStart)
{
    int fullStart = _fullStart, start = t.Start;
    int trailingEnd = ScanTrailing(start + t.Length, nextRawStart, out TrailingShape shape, out int hash);
    _fullStart = trailingEnd;
    if (_pendingSkipped.Count == 0 && start == fullStart && shape <= TrailingShape.CrLf &&
        SyntaxFacts.TryGetFixedSpelling(t.Kind, _text.Slice(start, t.Length), out Spelling sp))
        return FixedToken.Get(t.Kind, sp, shape);                   // tier 0: no hashing, no allocation
    return PresentSlow(in t, fullStart, trailingEnd, shape, hash);   // tiers 1–2 (NoInlining)
}
```

- **Tier 0.** Fixed-text tokens with no leading trivia and trailing trivia in {none, `" "`, LF, CRLF} return a singleton.
- **Tier 1.**
  - Applies when the full span is at most 42 characters [roslyn MaxCachedTokenSize] and its trivia is only whitespace and EOLs.
  - The key is (kind, lexical kind, full text). The FNV-1a hash is computed during `ScanTrailing`.
  - Lookup goes to a local 2K direct-mapped table first, then to a shared 64K table with 16-way probing.
  - Hits are verified. Writes are lossy `Volatile.Write`s.
- **Tier 2.** Trivia comes from singletons or the trivia cache. Text comes from `StringTable` (strings of at most 64 characters) or a fresh string. The token class is chosen by kind.
- **What the caches do not depend on.** Lexer errors and options change diagnostics, never token identity, because diagnostics live in parse info. Plugin keyword tables use their own cache namespace.
- **Bounds.** The shared tables hold about 6–8 MB at most. An `AppContext` switch disables sharing for benchmarks and isolation.

### 5.5 Node cache [roslyn SyntaxNodeCache]

- A global, lossy `GreenNode[65536]`.
- It covers plain kinds with at most 3 slots, plus `List2`/`List3`, when all children are tokens or are themselves cached nodes.
- The key is the kind, the flags and the children compared by reference.
- Excluded: RawStatement, roots, structured trivia, missing nodes, extension nodes and annotated nodes.
- The cache stays only if the M2 A/B benchmark shows a net gain.

### 5.6 Allocation profile (x64) [measure]

| Object | Bytes | Frequency |
|---|---|---|
| `FixedToken`, singletons, `MissingToken` | 24 | 0 (global) |
| `FixedTokenWithTrivia` | 40 | tier-1 misses with uncommon trivia |
| `TextToken` + string | 48 + (24 + 2·len) | tier-1 misses; strings shared through `StringTable` |
| Identifier, Integer, String and ContextualIdentifier tokens | 56 + strings | misses and distinct literals |
| `GreenTrivia` | 32 + string | comments and long whitespace runs |
| nonterminal with s slots | 32 + 8s | about 0.9 per token, minus node-cache hits |
| lists | 48 / 56 / 64 + 8n / + 28 + 4n | about 0.12 per token |
| RawStatement with inline info | 64 (+ a diagnostics array if any) | per statement |
| `TokenData` | 16 per core token | 0 retained |

- **Expected:** about 65 B per token.
- **Budgets are per token [fix].** The earlier per-character ceilings (12 B/char allocated, 10 B/char retained) assumed about 6.5 characters per token, but typical DML has 3–5, trivia included. M1 measures characters per token for each corpus, the per-character budgets are derived from it per corpus, and all budgets are re-based at M2. The source text is excluded.
- **Red layer**, on demand: 48 B plus 8 B per node slot for each node. Tokens and trivia are structs.

---

## 6. Parser integration (LR accounting and recovery unchanged)

### 6.1 Eat and Skip

```csharp
private GreenToken EatToken()
{ ref readonly var t = ref _w[_pos]; var g = _tb.Present(in t, _w.NextRawStart(_pos)); Advance(); LrPush(); return g; }
private GreenToken Expect(SyntaxKind k) => _cur == k ? EatToken() : ExpectSlow(k);  // diagnostic + MissingToken.Get(k)
private GreenToken EatName(NameCategory c);   // IdentifierToken / ContextualIdentifierToken; records c in completion mode
private void SkipToken() { _tb.Skip(in _w[_pos], _w.NextRawStart(_pos)); Advance(); }   // ends up in SkippedTokensTrivia
```

- `Current`, `Peek(n)` and the predicates read `TokenData` only. Green tokens are created exactly once, at Eat or Skip.
- There are no reset points in grammar code. If a whitelisted speculation is ever added, its reset point saves `_tb._fullStart` and the length of the pending skipped run.

### 6.2 Pooled builders

- One `GreenNode?[]` value stack with marks is used. Nested lists push above their parent's elements, and a debug mark stack asserts this LIFO discipline.
- `PopList(mark)` chooses the shape from §4.4 and clears the vacated entries, so no stale reference stays alive.

### 6.3 Locations for gram.y checks

- Before parsing a construct whose location a check might need, a parse method captures `int fullStart = _tb.NextFullStart`.
- `PgLocation.RelativeOffset(green)` is the iterative port of `exprLocation`: an exhaustive switch over the closed green categories. It returns the offset of the chosen token's span start inside the node.
- The PostgreSQL position is `fullStart + offset`. This also works for greens shared through the node cache.
- Checks stay gated only on missing or skipped tokens in their own production's RHS.

### 6.4 Statement completion and the independence invariants

```csharp
private RawStatementGreen CompleteStatement(StatementGreen? stmt, GreenToken? semi, in StatementStart s) =>
    GreenFactory.RawStatement(stmt, semi, new StatementParseInfo(
        coreTokenCount: _w.CoreIndex(_pos) - s.CoreIndex, lrBase: s.LrBase,
        maxLrAboveBase: (ushort)Math.Min(_maxLr - s.LrBase, YyMaxDepth),       // saturates; never checked arithmetic
        flags: InfoFlags(semi, entryClean: s.Clean,
                         exitClean: semi is { IsMissing: false } && _w.BracketStackEmptyAfter(_pos - 1)
                                    && !_tb.TrailingCommentOpen, _hitLrLimit),  // no block comment left open
        lookahead: _tb.TrailingLookahead,           // ≤ 2 chars past the ';' trailing trivia, or end of text (§5.2)
        options: _options.ResultFingerprint,        // result-affecting options (§7.1)
        diagnostics: _diags.DrainStatement(s.CoreIndex, s.FullStart, _options.MaxDiagnosticsPerStatement)));
```

- **Saturation [fix].** Recovery keeps parsing nesting beyond YYMAXDEPTH on the large stack (70,000 parentheses reach a depth of about 70,000), so `MaxLrAboveBase` saturates at YYMAXDEPTH. A checked cast would throw out of `Parse` and break G5; no arithmetic on input-derived quantities is checked.

- **I1 Canonical state at every clean boundary:**
  - empty terminator counters, no virtual EOF, suppression off;
  - speculation memo cleared, or keyed statement-relative;
  - diagnostic `Sequence` reset;
  - psql resync tracker reset;
  - LR depth re-based (1 at index 0, otherwise 3);
  - no pending skipped tokens.
- **I2** No decision and no filter read looks past the `;` that ends the current statement. Bison reduces the statement on that `;`.
- **I3** Diagnostics are recorded statement-relative, with per-statement sequence numbers and a per-statement cap.
- **Consequence:** the parse of a run between clean boundaries is a function of its tokens and its LR base.
- **Gate:** every run of every corpus, parsed standalone with an LR base override of 1 and of 3, equals the in-context greens and parse info. This replaces the plan's `S_bad; S_ok` gate.

### 6.5 Stack safety while parsing

`EnterRecursion`, the hard depth cap and the large-stack worker contract are unchanged. The retry unit is now the statement. On insufficient stack the parser:
1. unwinds with a virtual EOF;
2. discards the statement's greens and diagnostics;
3. rewinds the window and the `TokenBuilder` to the statement start;
4. re-runs `ParseTopLevelStatement` on the worker, passing the parser instance explicitly;
5. continues on the caller thread.

Building greens adds no recursion.

### 6.6 StopAtFirstError

The cut happens at the earliest key among lexer and parser diagnostics. The rest of the input becomes one `SkippedTextTrivia` in EOF's leading trivia, and no tokens are built for it.

### 6.7 Completion mode

- `GetCompletionContext(position)` re-parses the prefix of the enclosing statement with a virtual EOF at the position.
- It records:
  - the expected tokens, collected at every decision point that read the virtual EOF [fix]. `Diagnostic.Expected` alone is not enough: an accepted prefix such as `SELECT a FROM t WHERE x = 1` has no Bison error state;
  - the `(NameCategory, role)` of every `EatName` reached at the virtual EOF;
  - the replacement span and the filter prefix [fix].
- This is a library feature, not PostgreSQL-defined behaviour.

---

## 7. Diagnostics

### 7.1 Per-statement parse info

```csharp
internal readonly struct StatementParseInfo        // inline in the green RawStatement (MODE roots: inline in the root)
{
    public readonly int CoreTokenCount;            // core tokens owned (the UESCAPE triple counts 3, N'…' 2; ';' included)
    public readonly ushort MaxLrAboveBase;         // saturates at YYMAXDEPTH (10 000)
    public readonly byte LrBase;                   // 1 or 3 (+1 in MODE parses)
    public readonly ParseInfoFlags Flags;          // HasInfo | EndsWithSemicolon | EntryClean | ExitClean | HitLrLimit
    public readonly TrailingLookahead Lookahead;   // what the ';' trailing scan examined: ≤ 2 chars or end of text (§5.2)
    public readonly OptionsFingerprint Options;    // BackslashQuote, StopAtFirstError, MaxDiagnosticsPerStatement, …
    public readonly ParseDiagnostic[]? Diagnostics;// sorted by (RelCoreIndex, Phase, Sequence); null if none; capped (§7.3)
}
internal sealed record ParseDiagnostic(DiagnosticId Id, DiagnosticSeverity Severity, SqlState SqlState,
    string Message, string? Detail, string? Hint, int RelCoreIndex, DiagnosticPhase Phase, int Sequence,
    int RelLocation /* from the statement's full start; -1 = no position */, int RelSpanStart, int SpanLength,
    bool IsPostgresCompatible, string? Expected);
```

Messages are position-independent: `at or near "x"` carries the token's text.

The options fingerprint covers the options that change results: `BackslashQuote` changes the E'' errors, `StopAtFirstError` the tail, and `MaxDiagnosticsPerStatement` the stored lists. `IsVerified` and every reuse require it to equal the tree's options [fix].

### 7.2 Tail info

- The root holds `TailParseInfo` for the diagnostics that EOF owns (§7.3): lexer and library diagnostics whose text lies in EOF's full span, such as an unterminated `/*` that opens in EOF's leading trivia, or the U+0000 warning. Like statements, it records the options fingerprint [fix].
- Its positions are relative to **EOF's full start** [fix], so an old EOF can be spliced after an edit.

### 7.3 Ownership and keys

- **Ownership [fix].**
  - A lexer diagnostic, including a library warning such as a lone surrogate, belongs to the statement, or to the EOF tail, whose full span holds its text. `unterminated /* comment` belongs to the statement or tail where the comment opens; a lone surrogate in a `;`'s trailing comment belongs to that statement.
  - A parser diagnostic belongs to the statement whose parse raised it. `syntax error at end of input` is located at EOF but stays with the last statement, so EOF's reuse never depends on that statement's parse.
  - `horizon(k)` is unchanged. A key may point past its owner's span; the view normalizes it (§7.4).
- `RelCoreIndex = RaiseIndex − first core index`. It can be ≥ `CoreTokenCount` (read-ahead past a missing `;`, or a lexer diagnostic in the `;`'s trailing trivia, raised while Bison reads the next token) or −1 (MODE horizon).
- **Per-statement cap [fix].** It keeps every PostgreSQL NOTICE/WARNING (their number is bounded by the token count) and everything keyed up to the statement's first Error. Past that Error it keeps at most N further Errors and library-only diagnostics. NOTICE reachability depends on earlier statements, so a cap that dropped NOTICEs could break G2. The cap is deterministic per statement.

### 7.4 Tree view (lazy, CAS-published on `SyntaxTree`)

1. Visit the statements that have `ContainsDiagnostics`. Chunk aggregates prune the walk, and no red nodes are created.
2. Give each diagnostic the key `(k, RelCoreIndex, Phase, Sequence, origin)`.
   - While the index lies past the end of statement k, move it into statement k + 1. EOF counts as pseudo-statement m.
   - Negative indices of non-MODE statements move into statement k − 1.
3. Stable-merge the keys. Equal keys break ties by origin, because the earlier statement's parse ran first.
4. Compute positions:
   - absolute position = the statement's red position + `RelLocation` (for the tail: EOF's full start + offset);
   - `PgCursorPosition` comes from the `SourceText` code-point index.
5. Derive the results:
   - `FirstError` is the first Error;
   - NOTICE and WARNING entries keyed after it get `IsReachedByPostgres = false`;
   - `MaxDiagnostics` is applied last. It keeps everything keyed up to `FirstError` and every reachable NOTICE/WARNING; when there is no Error, it keeps all of them [fix].

- **Cost:** O(#statements with diagnostics × log m + d log d).
- The keys depend only on statement order, so reused statements need no adjustment.

### 7.5 Edited trees: verification status and lazily reparsed diagnostics [design, fix]

- **`IsVerified`.** `SyntaxTree.IsVerified` is true exactly when the root carries `TailParseInfo`, has no `ContainsUnverified`, and every parse info's options fingerprint equals the tree's options [fix].
  - Verified: trees from `Parse`, `WithChangedText` and `Reparse`, and text-preserving rebuilds (annotations, `TrackNodes`).
  - Unverified: `WithSlots`, `Update` and the factories create statements and roots without parse info. `SyntaxTree.Create` and `WithRoot` with options other than the parse's also give unverified trees [fix].
- **Diagnostics of edited trees [fix].** An unverified tree's `Diagnostics` and `FirstError` are those of its incremental `Reparse()` (§7.6), computed on first access and cached (CAS). They are exact by G3, so G2 holds for every tree and `FirstError` is always authoritative. The cost is that of the reparse: O(text of the dirty runs + log m per splice).
- **The reuse predicate.** "Trusted" exists only inside the blender (§10.1). A statement of an edited tree is reused only if:
  - **(a) Self-contained:** its info has `EntryClean ∧ ExitClean`.
  - **(b) Same options:** its options fingerprint equals the tree's.
  - **(c) No annotations.**
  - **(d) LR base still fits:** `base(k) == LrBase`, or `¬HitLrLimit` and `base(k) + MaxLrAboveBase < YYMAXDEPTH`, Bison's exhaustion point [fix]. Only index 0 has base 1.
  - **(e) Clean join before it** (§5.2): its predecessor is self-contained and that predecessor's recorded look-ahead is unchanged in the current text.

  Chunk aggregates (§4.4) skip chunks whose statements all pass.
- **Why reuse is exact.** A reused statement starts in the canonical state, with the same tokens and the same base as in its original parse (L1–L3, §10.3), and the clean join makes the trivia split before it canonical.
- **Why not a public trust rule.** A rule that reports only "trusted" statements' stored diagnostics decides on green kinds. Edited trivia can make the text disagree with the tree: a `--` comment placed directly before the next token, or an unterminated comment or U+0000 copied from another tree, turns a "present `;`", or a whole statement, into comment text. A lexical walk cannot decide it either, because it cannot tell a top-level `;` from one inside a BEGIN ATOMIC body, and recovery boundaries depend on the parse.

### 7.6 Verify and Reparse

- **`Reparse()`** runs the statement blender (§10) on the current text. The dirty statements are those that fail the reuse predicate (§7.5): statements without valid self-contained info, annotated statements (annotations do not survive reparsing, as in Roslyn), and statements after an unclean join. EOF is dirty when the root lacks tail info, which happens after any root rebuild that changes text [fix]. The result is verified and equals `Parse(text)` (G3). An edited tree caches its `Reparse()` result, and its `Diagnostics` and `FirstError` come from it.
- **`Verify(SyntaxEquivalence roundTrip = Structural)`** returns `VerificationResult(SyntaxTree Reparsed, ImmutableArray<Diagnostic> Diagnostics, Diagnostic? FirstError, bool RoundTrips, ImmutableArray<TextSpan> Mismatches)`. It shares the cached reparse. `RoundTrips` compares each reparsed statement with the edited one, ignoring elastic trivia.
- **`SyntaxNode.VerifyRoundTrip(mode)`** checks a fragment through its category's entry point:
  - a statement through `Parse`;
  - a type name through TYPE_NAME mode;
  - an expression through the library's `ParseExpression` (a_expr, then EOF).

### 7.7 Node-level queries and the public record

- `node.GetDiagnostics()`, `ContainsDiagnostics` and `ContainsErrors` find the enclosing statement with `FindSlotIndexContainingOffset` (O(log m)) and filter its diagnostics by span (O(log d)). In an edited tree they filter the cached reparse's diagnostics by span instead, since the text is the same [fix].
- The public `Diagnostic` record is v1's, in the Abstractions stable tier (Status); this design needs these fields from it:
  - Id, Severity, SqlState, Message, Detail, Hint, Span;
  - PgCursorPosition (1-based code points; 0 = none);
  - IsPostgresCompatible, IsReachedByPostgres, Expected.

---

## 8. Red layer and `SyntaxTree` (public; `Syntax/` in `Pg.Syntax`)

### 8.1 `SyntaxNode` (48 B) [roslyn layout]

- **Fields:** `Green`, `_parent`, `_syntaxTree` (set on the root and cached lazily elsewhere by an iterative upward walk) and `Position`. Category bases are `closed`.
- **Versioning [fix].** Closed categories and their subtypes are frozen per library major, which equals the PostgreSQL major (the plan's versioning policy). Fixes within a major add optional slots and factory overloads, never subtypes, and the generator rejects new subtypes of shipped closed categories (§17). Compiled consumers' exhaustive switches therefore stay complete, including plugins pinned to `[19.0, 20.0)`. The documentation tells libraries to use visitors (`DefaultVisit`) or `_` arms where they must survive a new major.
- **Identity and spans:** `Kind`, `RawKind`, `Parent`, `SyntaxTree`, `FullSpan`, `Span` (O(1)), `SpanStart`, `IsMissing`.
- **Flags:** `ContainsMissing`, `ContainsSkippedText`, `ContainsDiagnostics`, `ContainsErrors`, `ContainsAnnotations`, `ContainsUnverified`.
- **Navigation, all iterative:**
  - `ChildNodesAndTokens()` (flattens list slots [roslyn]);
  - `Ancestors`;
  - `DescendantNodes`, `DescendantTokens` and `DescendantTrivia`, with a span filter, `descendInto` and trivia descent;
  - `Traverse()`, which yields Enter/Exit events;
  - `FindToken`, `FindTrivia`, `FindNode`;
  - `GetFirstToken` and `GetLastToken` (`includeZeroWidth`, `includeSkipped`);
  - `GetLeadingTrivia`, `GetTrailingTrivia`.
- **Diagnostics and comparison:** `GetDiagnostics`, `IsEquivalentTo(other, mode = Structural)`, `IsIncrementallyIdenticalTo` (same green instance).
- **Annotations:** `HasAnnotation`, `GetAnnotations`, `GetAnnotatedNodesAndTokens`.
- **Text:** `ToString()` (the exact span text), `ToFullString()`, `WriteTo(TextWriter)`.
- **Visitors:** `Accept` overloads.

### 8.2 Child creation and lists

- **Red children.**
  - `GetRed` and `GetRedAtZero` create children with `Interlocked.CompareExchange`, so every thread sees the same red child.
  - Red children of list elements report the list's parent as their parent [roslyn].
- **Positions.**
  - `GetChildPosition` sums green widths back to the nearest cached sibling.
  - `ListLots` and `ListChunked` give O(1) and O(log n) positions and `ChildThatContainsPosition`.
- **Weak red children** [roslyn WithManyWeakChildren]:
  - apply to `[WeakRedList]` slots (statement lists, BEGIN ATOMIC bodies) and to every list of ≥ 4096 elements;
  - chunked lists allocate their weak arrays per chunk, lazily.
- **List types.** `SyntaxList<T>`, `SeparatedSyntaxList<T>` (with `GetSeparator` and `GetWithSeparators`), `SyntaxTokenList`, `SyntaxTriviaList` and `SyntaxNodeOrTokenList` are structs with `Count`, an indexer and struct enumerators, so list patterns work.

### 8.3 Tokens, trivia and the union

```csharp
public readonly struct SyntaxToken : IEquatable<SyntaxToken>     // (parent, green, position, index): 24 B [roslyn]
{
    public SyntaxKind Kind { get; }  public SyntaxKind LexicalKind { get; }  public KeywordCategory KeywordCategory { get; }
    public bool IsBareLabel { get; }  public bool IsQuoted { get; }  public bool IsMissing { get; }
    public string Text { get; }          // never allocates
    public string ValueText { get; }     // keyword: kwlist name; identifier: downcased/dequoted/truncated; string: decoded
    public object? Value { get; }        // boxes; prefer TryGetInt32Value(out int), ValueTextEquals(ReadOnlySpan<char>)
    public StringLiteralForm StringForm { get; }  public string? DollarTag { get; }  public UescapeClauseSyntax? UescapeClause { get; }
    public StringSegmentList GetStringSegments();          // continuation segments and the gaps (with comments) between them
    public TextSpan Span { get; }  public TextSpan FullSpan { get; }
    public SyntaxTriviaList LeadingTrivia { get; }  public SyntaxTriviaList TrailingTrivia { get; }
    public SyntaxNode? Parent { get; }
    public SyntaxToken GetNextToken(bool includeZeroWidth = false, bool includeSkipped = false);     // amortized O(1)
    public SyntaxToken GetPreviousToken(bool includeZeroWidth = false, bool includeSkipped = false);
    public SyntaxToken WithLeadingTrivia(params ReadOnlySpan<SyntaxTrivia> t);
    public SyntaxToken WithTrailingTrivia(params ReadOnlySpan<SyntaxTrivia> t);   // keeps a UESCAPE clause attached
    public bool IsEquivalentTo(SyntaxToken other, SyntaxEquivalence mode = SyntaxEquivalence.Structural);
}
public readonly struct SyntaxTrivia   // token (24) + green + position + index = 40 B: Kind, Span, FullSpan, IsComment,
                                      // IsElastic, IsSemantic, HasStructure, GetStructure() (cached in a
                                      // ConditionalWeakTable [roslyn]), GetCommentContent()
[System.Runtime.CompilerServices.Union]
public readonly struct SyntaxNodeOrToken : System.Runtime.CompilerServices.IUnion, IEquatable<SyntaxNodeOrToken>   // 24 B
{
    public SyntaxNodeOrToken(SyntaxNode node);  public SyntaxNodeOrToken(SyntaxToken token);   // the only 1-arg ctors
    public bool HasValue { get; }  public object? Value { get; }                              // union protocol; boxes tokens
    public bool TryGetValue([NotNullWhen(true)] out SyntaxNode? node);  public bool TryGetValue(out SyntaxToken token);
}
```

`child switch { SyntaxToken t => …, ExpressionSyntax e => …, SyntaxNode n => … }` is exhaustive and never boxes.

### 8.4 `SyntaxTree`

```csharp
public sealed class SyntaxTree
{
    public static SyntaxTree Parse(SourceText text, ParseOptions? options = null, CancellationToken ct = default);
    public static SyntaxTree Parse(string text, ParseOptions? options = null, CancellationToken ct = default);
    public static SyntaxTree Parse(SourceText text, RawParseMode mode, ParseOptions? options = null, CancellationToken ct = default);
    public static SyntaxTree Create(SyntaxNode root, ParseOptions? options = null);   // verified only for a parsed root with matching options
    public ParseOptions Options { get; }  public RawParseMode Mode { get; }  public bool IsVerified { get; }
    public bool IsFinalized { get; }   // parsed or finalized (§12.6); text-preserving rebuilds keep it; GetChanges requires it
    public RootSyntax GetRoot(CancellationToken ct = default);
    public SourceText GetText(CancellationToken ct = default);       // parsed: the input; edited: written lazily, cached
    public ImmutableArray<Diagnostic> Diagnostics { get; }  public Diagnostic? FirstError { get; }   // edited: from the cached Reparse() (§7.5)
    public SyntaxTree WithChangedText(SourceText newText, CancellationToken ct = default);   // §10
    public SyntaxTree WithChangedText(string newText, CancellationToken ct = default);       // vectorized common prefix/suffix
    public SyntaxTree WithRoot(SyntaxNode root);
    public SyntaxTree Reparse(CancellationToken ct = default);
    public VerificationResult Verify(SyntaxEquivalence roundTrip = SyntaxEquivalence.Structural, CancellationToken ct = default);
    public GreenTokenStream EnumerateTokens(TextSpan span = default);   // (kind, slot role, span, flags), no red nodes
    public ImmutableArray<TextChange> GetChanges(SyntaxTree oldTree);
    public ImmutableArray<TextChangeRange> GetChangedSpans(SyntaxTree oldTree);
    public CompletionContext GetCompletionContext(int position, CancellationToken ct = default);
    public IncrementalParseInfo? IncrementalInfo { get; }   // origin (weak reference) + change range, for embedded reparses
}
```

- An edit on a root that belongs to a tree attaches the result to a new tree with the same options and mode.
- A parentless factory node lazily gets a detached tree with default options [roslyn].

### 8.5 Complexity contract (G4)

Each line has a doubling test that uses deterministic operation counters.

| API | Cost |
|---|---|
| `Kind`, `Parent`, `Span`, `FullSpan`, `Width`, flags | O(1) |
| `SyntaxTree` of a node (first call) | O(depth), then O(1) |
| child access, token properties | O(slots); O(log n) in big lists |
| `FindToken`, `FindNode`, `FindTrivia`, `ChildThatContainsPosition` | O(depth × log fan-out) |
| `GetFirstToken` / `GetLastToken` | O(length of the spine); documented; prefer `DescendantTokens` on deep chains |
| `GetNextToken` in a loop | amortized O(1) per token |
| `Descendant*`, `Traverse`, `EnumerateTokens`, `ToFullString`, `IsEquivalentTo`, formatter, `NormalizeWhitespace`, `ToSql` | O(n) |
| `Diagnostics` (verified tree) | O(#statements with diagnostics × log m + d log d) |
| `Diagnostics` (edited tree, first access) | one incremental `Reparse()` (below), then as for a verified tree [fix] |
| `GetDiagnostics(node)` | O(log m + log d) |
| `Verify`, `Reparse`, the reuse and join checks | O(text of the dirty runs + log m per splice); joins are checked only in rebuilt chunks; flat root lists (< 4096 statements) add O(m) |
| `ReplaceNode(s)` with k targets | O(k·depth + copied slots), slot validation included; for one list element, O(leaf + height) |
| `GetChanges` between versions | O(changed region × depth) |
| `WithChangedText` | O(relexed + reparsed text + log m per splice), plus O(changed text + log n) per version for the rope, the line map and the code-point index (§9) [fix] |

### 8.6 The extension seam for plugins [design]

```csharp
public abstract class ExtensionSyntaxNode : SyntaxNode        // open, in the core assembly; `closed` permits this
{
    protected ExtensionSyntaxNode(in ExtensionNodeContext context);   // opaque (green, parent, position)
    protected TNode? GetRedSlot<TNode>(ref TNode? cache, int slot) where TNode : SyntaxNode;
    protected SyntaxToken GetTokenSlot(int slot);  protected SyntaxToken? GetOptionalTokenSlot(int slot);
}
```

- It is backed by an internal `GreenExtensionNode(rawKind, ExtensionNodeType, GreenNode?[] slots)`.
- `ExtensionNodeType` is a static descriptor per plugin kind: slot shapes and the red factory.
- Core switches stay exhaustive, with one `ExtensionSyntaxNode` arm.
- `GreenNode` stays internal.
- Whether this member can exist at all is the open conflict in Status: a closed `SyntaxNode` cannot gain it within 19.x unless v1 reserves it.

---

## 9. Text and positions (public types in `Pg.Syntax.Abstractions`, `Text/`)

The public `SourceText`, `ChangedText` and `TextChange` types live in the Abstractions stable tier, where the plan already puts text; the core keeps internal helpers such as `TextWindow` and the chunked indices [fix].

```csharp
public abstract class SourceText
{
    public static SourceText From(string text);  public static SourceText From(TextReader reader, int lengthHint = -1);
    public abstract int Length { get; }  public abstract char this[int position] { get; }
    public abstract void CopyTo(int sourceIndex, Span<char> destination);
    public virtual bool TryGetSpan(TextSpan span, out ReadOnlySpan<char> chars);  // zero-copy for StringText; public,
                                                   // because the core cannot see Abstractions internals (no InternalsVisibleTo)
    public TextLineCollection Lines { get; }       // breaks: CRLF (one break), CR, LF only
    public int FirstNulPosition { get; }           // -1 if none: PostgreSQL's C-string boundary
    public virtual SourceText WithChanges(params ReadOnlySpan<TextChange> changes);   // ChangedText: rope (segment reduction) + change chain
    public virtual IReadOnlyList<TextChangeRange> GetChangeRanges(SourceText oldText);
    public bool ContentEquals(SourceText other);
}
public enum PositionEncoding { Utf16, Utf8, Utf32 }   // LSP 3.17 positionEncoding
```

- **Line terminators.** Only CRLF, CR and LF end a line: they are LSP's terminators and the only newlines PostgreSQL knows. Unlike Roslyn, U+2028, U+2029 and U+0085 are not line breaks.
- **Rope [fix].** `ChangedText` reduces its segment count as Roslyn's `CompositeText` does (above 64 segments it combines them down to 32), so indexing and `CopyTo` do not degrade to O(#edits) after thousands of edits.
- **Line map [fix].** The line map is chunked and incremental: an edit recomputes the lines of the chunks it touches and updates cumulative offsets, so a version costs O(changed text + log n), not O(lines).
- **LSP positions.**
  - `GetLinePosition` and `GetOffset` follow LSP clamping: a character past the end of the line clamps to the line end, and a UTF-16 position inside a surrogate pair clamps to the start of the pair.
  - UTF-8 and UTF-32 columns are computed per line.
- **PostgreSQL cursor positions.**
  - A position is 1-based, in code points of the sent buffer, counted from the segment start.
  - Conversion uses a chunked incremental code-point index, maintained like the line map: O(changed text + log n) per version and O(log n) per query [fix]. A per-4K-block prefix count would cost O(n) per version, because block alignment shifts after every insertion.
  - `GetOffsetFromPgCursorPosition` inverts the mapping. It is used for server ERROR positions, and for PL/pgSQL internal positions through the embedded map.
- **Script segments** map sent-buffer offsets back to the document with `ScriptSegment.MapToDocument`.

---

## 10. Incremental reparse: the statement blender [design]

**Why not Roslyn's token and node blender.**
- Exact Bison emulation makes sub-statement reuse unsound. It depends on:
  - default reductions that depend on the lookahead;
  - the 181 %nonassoc error entries;
  - the absolute LR depth;
  - read-ahead timing.
- Roslyn also refuses to reuse nodes that carry diagnostics. Here, statements with diagnostics are reused, because their independence is proven.

### 10.1 Algorithm

```text
Blend(old, newText, changes, extraDirty):
  if old.Mode ≠ Default ∨ old.Options.Recovery = StopAtFirstError ∨ options differ: return Parse(newText)
  r := the changes collapsed into one range, as Roslyn's Blender does (may be empty)
  δ := r.NewLength − r.Span.Length;  Map/Unmap shift offsets after the change by δ
  statements S_0 … S_m−1, plus EOF as pseudo-statement S_m (its full span closed at the end of the text)
  reusable(S) := HasInfo(S) ∧ S.Options = options ∧ ¬S.ContainsAnnotations ∧ (old.IsVerified ∨ SelfContained(S))  // §7.5
  dirty := { S_i, i ≤ m : the full span of S_i meets [max(0, r.Start − 2), r.Span.End] } ∪ extraDirty
           ∪ { S : ¬reusable(S) } ∪ { S : ¬old.IsVerified ∧ ¬CleanJoin(S) }     // the join before S, §5.2
           ∪ { S_m : the root lacks TailParseInfo }
  for each maximal dirty run, left to right:
     k := first statement of the run;  while k > 0 ∧ ¬CleanJoin(k): k −= 1
     position window and lexer at Map(FullStart(S_k)) with fresh lexer/filter/bracket state; LR base = (k = 0 ? 1 : 3)
     loop: parse one top-level statement into `fresh`
        if the new position b is a clean boundary ∧ b ≥ Map(end of the dirty run):
           j := old statement or EOF with FullStart(S_j) = Unmap(b)  (O(log m))
           if found ∧ CleanBefore_old(j) ∧ reusable(S_j) ∧ LrOk(S_j, its index in the new list):
              append the maximal reusable run S_j … S_u−1 with clean joins inside, ending at a clean boundary
              (EOF and its TailParseInfo are reused like a statement); continue with the next dirty run
  at EOF: append the new EOF and TailParseInfo
  new root := old prefix + fresh runs + reused runs   (chunked splices, O(log m) each)
```

- **EOF is pseudo-statement m [fix]** for dirtiness and reuse. Its leading trivia holds the blank lines and comments after the last statement, and its trailing trivia the text after U+0000, so an edit confined to them must make it dirty. Its tail diagnostics depend only on its own full span (§7.3), so it follows the same clean-join rule as every statement.
- **Dirty sets by entry point:**
  - `WithChangedText` on a verified tree: the change (EOF included when its span meets it).
  - `WithChangedText` on an unverified tree: the change, plus the statements that fail the reuse predicate or follow an unclean join, plus EOF when the root lacks tail info.
  - `Reparse()`: no change; the same non-reusable statements, including the annotated ones, and EOF when the root lacks tail info [fix].
- **Why `r.Start − 2`.** The trailing-trivia scan after a `;` reads two characters past a boundary: inserting `-` into `;-x` creates a comment. Roslyn's `ExtendToAffectedRange` similarly moves back to the previous token's `Position − 1`. A present `;` is otherwise a lexical barrier (L2), so E's two-token look-back is not needed. The look-ahead recorded in parse info (§5.2) is exactly those characters, which lets edited trees check the same condition without a text change.
- **Several changes** (an LSP `didChange` with edits at both ends of a file) are collapsed into one range first [fix].

### 10.2 Reusability and alignment

- A reused statement keeps its green, its parse info and its leading trivia. The alignment `b − δ = old full start` guarantees that the new parse's trivia split before it equals the old one. Inside a reused run, the clean joins (§5.2) guarantee the same for every later statement [fix].
- Only the first statement of a reused run can change its LR base, between index 0 and index ≥ 1; `LrOk` checks it, using Bison's exhaustion point: the new base + `MaxLrAboveBase` < YYMAXDEPTH [fix]. Later statements keep base 3.
- A boundary created by missing-`;` recovery is never a restart or splice point, because it is not clean. Spill-over diagnostics are therefore never lost or duplicated.
- **Large tokens keep their greens [fix].** While it reparses a dirty run, the `TokenBuilder` reuses the old green of a token longer than the tier-1 limit (§5.4) whose text is unchanged; it compares the text of the old token at `Unmap(start)`, at O(token) cost. A routine body therefore keeps its identity across edits of the routine's header, which the embedded cache relies on (§15.1).

### 10.3 Proof sketch: incremental ≡ full

- **L0 NUL.** Text after the first U+0000 is invisible.
  - If the new text has a NUL before a boundary b, no boundary b exists past it, so no splice happens there.
  - Removing a NUL exposes text that held no old statements, so that text is lexed fresh.
- **L1 Restart.** Lexing from a clean boundary β with the initial state reproduces the suffix of the full lex: tokens, flags, `Aux`, lexer diagnostics and trivia. Reasons:
  - flex is in INITIAL at every token start and re-initializes its per-token state there;
  - the filter holds no look-ahead at a `;`;
  - the bracket stack is empty;
  - the options are constant;
  - the trivia split depends only on the gap text.
- **L2 Lexical barrier.** The tokens up to and including a present `;` depend only on the text up to that `;`.
  - No scan.l rule's look-ahead crosses a `;`: operator runs, numbers and the junk rules, identifiers, `quotecontinuefail`, parameters and dollar delimiters all stop at it.
  - The filter's look-ahead after FORMAT, NOT, NULLS, WITH, WITHOUT, UIDENT and USCONST reads at most the `;` itself.
  - The `;`'s trailing trivia depends on at most two characters past its end, unless it leaves a block comment open; then the boundary is not clean (§5.2) [fix].
- **L3 Independence.** By I1–I3, the parse of a run between clean boundaries is a function of its tokens and its base. It depends on the base only through `MaxLrAboveBase` and `HitLrLimit`.
- **L4 Order.** The view's key order (§7.4) equals the plan's `(RaiseIndex, Phase, Sequence)` order.
- **Theorem.** The blender's result equals `Parse(T_new)`.
  - *Prefix:* the prefix statements end at a clean join before `r.Start − 2`. By L2 their tokens and trivia are those of the full parse, and by L3 the full parse reaches the same canonical state there.
  - *Middle:* the new parse from that boundary is the full parse (L1).
  - *Splice:* the splice point b is clean in the new parse and b ≥ the new change end. q = b − δ is a clean old boundary with `T_new[b..] = T_old[q..]`. So the token streams agree (L1), and so do all reused runs (L3, with `LrOk` for the first statement and clean joins inside the run). EOF, reused as pseudo-statement m, owns only diagnostics whose text lies in its own full span (§7.3), so its tail info agrees as well [fix].
  - *Rest:* positions are recomputed from widths, and diagnostics agree by L4. ∎

### 10.4 Cost and degenerate cases

- **Cost:** O(relexed + reparsed text of the dirty runs + log m per splice). A keystroke in a 10 MB script with statements of at most 4 KB relexes and reparses at most about 8 KB (about 0.15 ms) plus the splice [measure].
- **Degenerate cases** (all still exact):
  - An edit that opens a quote, comment or dollar quote costs O(rest of the text), because the text really changed meaning.
  - An unmatched `(` before the edit leaves no clean boundary until it is closed, so the cost is O(text after the bracket). A possible later mitigation is monoid bracket summaries in the parse info, aggregated per chunk.
  - An edit inside a huge statement costs O(statement). Sub-statement reuse would need its own proof of Bison exactness.
- **Gate:**
  - random edits over every corpus: characters, plus inserting and deleting `;`, quotes, `$$`, `$a$`, `/*`, `*/`, `--`, newlines, brackets, BEGIN, END, CASE, ATOMIC, NOT, WITH, NULLS, U&, UESCAPE, E and NUL;
  - keystroke replays;
  - statements at the YYMAXDEPTH boundary, with both bases;
  - an unterminated `/*` opened in the last `;`'s trailing trivia, with `*/` inserted or deleted there: `SELECT 1; /* a SELECT 2;` with `*/` inserted at 15 must lose its error, and `SELECT 1; /* a */ SELECT 2; /* b */ SELECT 3;` with the first `*/` deleted must gain one [fix];
  - edits confined to EOF's trivia: appending below blank lines, editing a trailing comment, editing after U+0000 [fix];
  - U+0000 inserted into or deleted from trailing comments [fix];
  - multi-range changes [fix].

  Every result must be structurally equal to a full parse, with identical diagnostics, and reuse must actually happen for edits in the middle of a file.

### 10.5 Script mode (M9; full entry state in M11) [fix]

- Script segments are separate `SyntaxTree`s (the sent buffer plus an offset map) inside a `SqlScript` container. Each segment is its own raw_parser call: base 1, with the scanner reset after sending.
- **`SqlScript.WithChangedText`** (M9; the editor-default mode needs it, §14):
  - it re-runs the psql splitter from the segment containing `r.Start − 2`;
  - it continues until an aligned segment start with an equal psql entry state, and reuses the old segments from there;
  - it runs the statement blender inside the changed segments.
- **Entry state.** In M9 it is the psql lexer state, including COPY data. From M11 it is (lexer/COPY state, `\if` stack, SINGLELINE/SINGLESTEP, the values of the variables the segment reads), with the variable reads recorded per segment, so a `\set` or `\if` edit invalidates exactly the dependent segments [fix].
- Transformed segments (variable interpolation) are reparsed from their sent buffer.
- `FilePath`, `GetLocation`/`GetLineSpan` and `GetChanges` work in document coordinates; edits that overlap interpolated text are rejected.
- The keystroke targets (§19) hold in Default and in script mode.

---

## 11. Editing (`Syntax/Editing`)

### 11.1 Generated members [roslyn SourceWriter]

- `Update(all slots)` returns `this` when every argument is reference-equal (nodes) or `==` (tokens). Otherwise it calls the factory and copies annotations, but never parse info.
- `WithX` for every slot.
- `AddX(params ReadOnlySpan<T>)` for list slots.
- `With{Flag}(bool)` for `[Flag]` slots, e.g. `BetweenExpressionSyntax.WithIsNegated`.

### 11.2 Tree-wide operations (C# extension blocks)

```csharp
public static class SyntaxEditing
{
    extension<TRoot>(TRoot root) where TRoot : SyntaxNode
    {
        public TRoot ReplaceNode(SyntaxNode oldNode, SyntaxNode newNode, TriviaTransfer trivia = TriviaTransfer.Auto);
        public TRoot ReplaceNode(SyntaxNode oldNodeInList, IEnumerable<SyntaxNode> newNodes);
        public TRoot ReplaceNodes<TNode>(IEnumerable<TNode> nodes, Func<TNode, TNode, SyntaxNode> compute) where TNode : SyntaxNode;
        public TRoot ReplaceToken(SyntaxToken oldToken, SyntaxToken newToken, TriviaTransfer trivia = TriviaTransfer.Auto);
        public TRoot ReplaceToken(SyntaxToken oldName, SyntaxToken newName, QuotingPolicy requote);   // re-quotes for the target slot
        public TRoot ReplaceTokens(IEnumerable<SyntaxToken> tokens, Func<SyntaxToken, SyntaxToken, SyntaxToken> compute);
        public TRoot ReplaceTrivia(SyntaxTrivia oldTrivia, SyntaxTrivia newTrivia);
        public TRoot ReplaceSyntax(/* nodes, tokens, trivia with callbacks */);
        public TRoot InsertNodesBefore(SyntaxNode nodeInList, IEnumerable<SyntaxNode> newNodes);   // + After, Tokens, Trivia
        public TRoot? RemoveNode(SyntaxNode node, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
        public TRoot? RemoveNodes(IEnumerable<SyntaxNode> nodes, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
        public bool TryRemoveNode(SyntaxNode node, SyntaxRemoveOptions options, [NotNullWhen(true)] out TRoot? result);
        public TRoot NormalizeWhitespace(SqlFormattingOptions? options = null);
        public TRoot Finalize(SqlFormattingOptions? options = null, CancellationToken ct = default);   // §12.6
        public TRoot WithAdditionalAnnotations(params ReadOnlySpan<SyntaxAnnotation> a);  public TRoot WithoutAnnotations(string kind);
        public TRoot WithLeadingTrivia(params ReadOnlySpan<SyntaxTrivia> t);  public TRoot WithTrailingTrivia(params ReadOnlySpan<SyntaxTrivia> t);
        public TRoot WithTriviaFrom(SyntaxNode other);  public TRoot WithoutTrivia();
        public TRoot WithoutLeadingTrivia();  public TRoot WithoutTrailingTrivia();
        public TRoot TrackNodes(IEnumerable<SyntaxNode> nodes);
        public TNode? GetCurrentNode<TNode>(TNode original) where TNode : SyntaxNode;
        public IEnumerable<TNode> GetCurrentNodes<TNode>(TNode original) where TNode : SyntaxNode;
    }
}
[Flags] public enum SyntaxRemoveOptions { KeepNoTrivia = 0, KeepLeadingTrivia = 1, KeepTrailingTrivia = 2, KeepExteriorTrivia = 3,
    KeepEndOfLine = 0x10, AddElasticMarker = 0x20, KeepComments = 0x40 }
public enum TriviaTransfer { Auto, KeepReplacementTrivia, KeepExteriorTrivia }
```

- **`TriviaTransfer` [fix].** Builder and factory nodes carry only elastic trivia, so Roslyn's rule (the replacement's trivia wins) would silently delete the comments and line breaks around a replaced node, for example a `-- legacy check` after `x = NULL` when a lint fix replaces it with `x IS NULL`. `Auto`, the default for `ReplaceNode`, `ReplaceToken` and `SyntaxEditor.Replace`, keeps the replaced node's exterior trivia when the replacement's edge trivia is elastic-only, and the replacement's trivia otherwise.
- `WithTriviaFrom`, `WithoutTrivia`, `WithoutLeadingTrivia`/`WithoutTrailingTrivia` and `GetCurrentNodes` follow Roslyn [fix].
- The re-quoting `ReplaceToken` overload replaces a name token with `Identifier(newName.ValueText, targetCategory, requote)`, so a name moved between slots stays valid there [fix].

### 11.3 Algorithm: iterative path copying [design; Roslyn semantics]

1. Collect the targets' ancestor chains with parent loops into a map `red ancestor → changed slots`.
2. Process deepest first, so that `compute(original, rewritten)` sees rewritten descendants (Roslyn's meaning).
3. Run the generated slot validators on every changed slot (§11.4) [fix], then rebuild each affected ancestor with the generated `WithSlots`. List edits splice green lists and choose the shape again; chunked lists copy one leaf per level.
4. Handle separators and residual trivia as Roslyn's `SyntaxNodeRemover` does:
   - remove the following separator, or the preceding one for the last element;
   - move the kept trivia to the next token;
   - inserting into a separated list creates elastic `,` separators.
5. Return a new red root on a new tree with the same options. Rebuilt statements are unverified; annotation and tracking rebuilds are text-preserving. A tree whose text changed is not finalized until `Finalize` runs (§12.6).

Roslyn's `SyntaxReplacer` tests every target span at every visited node, which is O(n·k). This algorithm is O(k·depth + copied slots).

### 11.4 SQL-specific rules

- **Node-catalogue rule (MUST).** Every unit that can be inserted or removed as a whole (a clause, an option, `IF [NOT] EXISTS`, an alias, `WITH ORDINALITY`) is a node or an optional slot that owns its introducing keywords.
- **Conditional requiredness and cross-slot rules (MUST) [fix].** A slot that is required only in some forms (the qualification of a JOIN that is neither NATURAL nor CROSS) becomes distinct node types or a SlotInfo constraint, and so does a rule across slots (WITH TIES requires ORDER BY). Both are checked at the edit. With them and the node-catalogue rule, `RemoveNode` and `With…(null)` leave grammatical text; the remaining gram.y action checks run in Finalize's reparse (§12.6).
- **Slot validation (MUST) [fix].** Generated validators run on every changed slot during path copying, at O(changed slots): node category, token kinds, `NameCategory`, `MinCount`, SlotInfo constraints, and a statement without `;` only in the last position. A violation throws `ArgumentException` at the edit call, never later as an `InvalidCastException` in a typed getter or as unparseable text.
- **Removal rules:**
  - removing a node from an optional slot sets the slot to null;
  - removing it from a required slot throws `InvalidOperationException`;
  - removing the last element of a `[MinCount(1)]` list throws `InvalidOperationException`, and `TryRemoveNode` returns false instead;
  - removing a RawStatement also removes its `;`.
- **`KeepComments`** keeps the comment trivia of the removed span, plus the EOL that ends a `--` comment. SQL files often carry `--` documentation that must survive the deletion of the code it sits on.

### 11.5 Annotations, tracking and `SyntaxEditor`

- **Annotations** follow Roslyn:
  - `SyntaxAnnotation(kind, data)` with reference equality;
  - stored in a `ConditionalWeakTable<GreenNode, SyntaxAnnotation[]>`, with `HasAnnotationsDirectly` and `ContainsAnnotations`;
  - annotated greens never come from caches.
- **Queries.** `GetAnnotatedNodesAndTokens`, `TrackNodes` and `GetCurrentNode(s)` [roslyn SyntaxNodeExtensions_Tracking] descend through greens, pruned by `ContainsAnnotations`.
- **Well-known annotations:** `Elastic`, `Formatter.Annotation`, `DoNotFormat`, `RenameAnnotation` and tracking ids. They survive `With*`, `Update` and rewrites, but never reparsing.
- **`SyntaxEditor(originalRoot)`** batches Replace (with a `TriviaTransfer`), InsertBefore, InsertAfter and Remove; callbacks receive the current version. `GetChangedRoot(finalize: true)` produces the result, finalized by default (§12.6) [fix].

### 11.6 Visitors, walkers, rewriters and the transformer

- **Generated:**
  - `SqlSyntaxVisitor`, `SqlSyntaxVisitor<TResult>`, `SqlSyntaxVisitor<TArg, TResult>`;
  - `SqlSyntaxWalker(SyntaxWalkerDepth)`;
  - `SqlSyntaxRewriter`: `VisitX ⇒ node.Update(Visit(children)…)`, plus `VisitList` for plain and separated lists, which throws on a dropped required element [roslyn].
- **Stack guard.** The walker and rewriter recurse by API design. Past 32 levels they call `RuntimeHelpers.TryEnsureSufficientExecutionStack()`, and on failure continue the subtree via `StackGuard.RunOnLargeStack`. Roslyn throws `InsufficientExecutionStackException` instead.
- **Iterative alternatives**, used by all library code:
  - `Traverse()`, which yields Enter/Exit events;
  - `SqlSyntaxTransformer`: `ShouldDescend`, post-order `TransformNode(original, rewritten)` and `TransformToken`. It creates red nodes only for the subtrees it visits.

### 11.7 `GetChanges` and `GetChangedSpans`

The algorithm walks both green trees in parallel, with positions:
- reference-equal greens are skipped;
- nodes with the same kind and slot count are compared slot by slot;
- list children are aligned by green identity, using a bounded Myers diff;
- the fallback is a token-level `(kind, text)` diff within a budget, then one replacement of the differing middle;
- changes are trimmed to their common character prefix and suffix, snapped to code-point boundaries and never between a CR and its LF [fix]. Trimming in UTF-16 alone could split a surrogate pair (`'😀'` → `'😁'` shares the high surrogate), and LSP clamping would then corrupt the client's edit.

The output is sorted and non-overlapping. Applying it to the old text yields the new text; this is a gate.

`GetChanges` throws on a tree that is not finalized (`IsFinalized`) [fix]. Finalizing implicitly would hide a reparse, and would hide the finalized tree and its tracking annotations from the caller.

### 11.8 Equivalence

```csharp
[Flags] public enum SyntaxEquivalence
{
    Exact = 0, IgnoreTrivia = 1, IgnoreKeywordCase = 2, IgnoreIdentifierSpelling = 4, IgnoreLiteralSpelling = 8,
    Structural = IgnoreTrivia | IgnoreKeywordCase,                                 // the default argument
    Semantic = Structural | IgnoreIdentifierSpelling | IgnoreLiteralSpelling,
}
```

- v1 already has `IsEquivalentTo(other, EquivalenceMode.Exact | Semantic)` (plan). A v2 extends v1's type instead of adding this one, and keeps v1's default (Status).
- Parentheses are structure in every mode.
- FCONST compares by text in all modes, because PostgreSQL keeps its text (`1.50` ≢ `1.5`).
- Under `IgnoreLiteralSpelling`:
  - ICONST compares by value (`1_000` ≡ `0x3E8`);
  - strings compare by decoded value (`'a'` ≡ `$$a$$` ≡ `E'a'` ≡ `U&'\0061'`).
- Under `IgnoreIdentifierSpelling`, identifiers compare by `ValueText`: `"foo"` ≡ `foo`, but `"Foo"` ≢ `foo`.
- The comparison is iterative and skips identical greens.

---

## 12. SQL generation (`Syntax/Factory`, `Building`)

### 12.1 Trivia and tokens

- **Trivia factories:**
  - `Space`, `LineFeed`, `CarriageReturnLineFeed`, and their elastic variants;
  - `Whitespace(text)` and `EndOfLine(text)`;
  - `LineComment(text)`, which may not contain CR or LF;
  - `BlockComment(text)`, whose nesting must balance per scan.l's xc rules;
  - `TriviaList`.
- **Token factories:**
  - `Token(kind)` uses elastic markers and upper-case keyword text by default;
  - `Keyword(kind, KeywordCase)`;
  - `MissingToken(kind)`.
- `ToFullString()` of a factory tree is exact, and therefore unformatted.
- `ToString().Length == Span.Length` always holds; `ToString()` is never "helpfully" formatted.

### 12.2 Identifiers

```csharp
public enum NameCategory { ColId, TypeFunctionName, NonReservedWord, ColLabel, BareColLabel, RoleSpec, RoleId }
public enum QuotingPolicy { PostgresCompatible, Minimal, Always }
public enum NameLengthPolicy { Throw, Truncate, Allow }
public static SyntaxToken Identifier(string name, NameCategory category = NameCategory.ColId,
    QuotingPolicy policy = QuotingPolicy.PostgresCompatible, NameLengthPolicy length = NameLengthPolicy.Throw);
public static SyntaxToken QuotedIdentifier(string name);
public static SyntaxToken IdentifierToken(string text);   // raw: must lex as exactly one IDENT
```

- **What each category accepts unquoted** (gram.y 17930–17965; RoleSpec and RoleId 17759–17821):

  | NameCategory | Accepts unquoted |
  |---|---|
  | ColId | IDENT, unreserved, col_name |
  | TypeFunctionName | IDENT, unreserved, type_func_name |
  | NonReservedWord | IDENT, unreserved, col_name, type_func_name |
  | ColLabel | every keyword |
  | BareColLabel | IDENT and BARE_LABEL keywords |
  | RoleSpec | NonReservedWord minus `public` and `none` |
  | RoleId [fix] | as RoleSpec, but `public`, quoted or not, is an error here |

  gram.y compares the dequoted RoleSpec value, so `"public"` cannot be quoted away; use the PUBLIC pseudo-role node. `none` throws. In RoleId positions (`CREATE ROLE`, for example), gram.y rejects the PUBLIC role spec (`role name "public" is reserved`), so RoleId throws for `public` and `none` [fix].
- **Qualification-dependent categories.** A slot's category can depend on qualification: an unqualified function name is a TypeFunctionName, but the first part of a qualified one is a ColId (gram.y `func_name`), and later parts are ColLabels. GrammarTools cross-checks every slot's NameCategory against gram.y's uses of ColId, type_function_name, NonReservedWord, ColLabel, BareColLabel, RoleId and RoleSpec, and reports context-dependent name positions [fix].
- **Rejected:**
  - an empty name;
  - U+0000 or lone surrogates;
  - names of 64 or more UTF-8 bytes, per `NameLengthPolicy` (PostgreSQL would truncate them and emit NOTICE 42622).
- **`PostgresCompatible`** (the default) is `quote_identifier` plus whatever quoting the slot's category requires [fix]: a name stays plain iff it matches `[a-z_][a-z0-9_]*`, is not a keyword other than an unreserved one, and the slot's category accepts it unquoted.
  - Plain `quote_identifier` output is valid in ColId, TypeFunctionName, NonReservedWord and ColLabel slots.
  - It is **not** always valid in BareColLabel slots: it leaves the 13 AS_LABEL unreserved keywords unquoted. PostgresCompatible quotes them there, so `Identifier("year", BareColLabel)` gives `"year"`.
  - Factories still validate the slot, and the builder always emits `AS`.
- **`Minimal`** (opt-in):
  - plain per scan.l's identifier characters (a start of `[a-z_]` or ≥ U+0080; continuation also `[0-9$]`), assuming UTF-8, where `downcase_identifier` folds ASCII only;
  - quoted iff the slot's category rejects the keyword;
  - context-dependent restrictions, such as col_name keywords in type contexts, are caught by Finalize's reparse (§12.6).
- **`Always`** quotes every name, with `""` doubling.
- **Filter hazards** are names that the filter turns into an `_LA` form, or into part of a UESCAPE merge, where the slot does not accept that form. GrammarTools derives them from per-slot grammar acceptance: the slots where a name after WITH, FORMAT, NOT, NULLS or WITHOUT is not accepted in its filtered form [fix]. Examples: a column `format` of type `json` (`format json` becomes FORMAT_LA), `nulls first`, `without time`, an alias `uescape` after a U& literal. `WITH ordinality AS (…)` is not a hazard, because `with_clause` accepts `WITH_LA cte_list` (gram.y 13284). Finalize fixes hazards (§12.6); the builder avoids them up front where it knows the slot.

### 12.3 Literals, parameters and operators

- **String literals.** PostgreSQL 19 forces `standard_conforming_strings`, and no value can contain U+0000. So **Standard** can represent every value, and E'' is never required.

  | Style | Encoding |
  |---|---|
  | Standard (default) | `'…'` with `''` doubling |
  | Escape | `\\` for a backslash; `''` for a quote, never `\'` (`backslash_quote` may be off); `\b \f \n \r \t`; other C0 characters and DEL as `\xHH`, always two digits |
  | AsciiOnly | `U&'…'` with `\XXXX` and `\+XXXXXX` for non-ASCII characters |
  | Dollar | `$t$…$t$`, using the tag rules below |
  | Auto | Dollar for code-like values (a newline and a `'`); otherwise Escape if the value has control characters other than TAB, LF or CR; otherwise Standard |

- **Dollar-quote validity (exact).** With D = `$tag$`, a body B is valid iff B does not contain D and does not end with `$tag`. D's only border is `$`, so these are the only ways the lexer's xdolq rules can close the quote early.
- **Fresh tags** use the stricter pg_dump/ruleutils rule: accept t iff B does not contain `$t`.
  - Candidates, in order: the preferred tag; `""` (only when B contains no `$`); the context tag (`function`, `procedure`, `do` or `body`); then the context tag + `x`, `xx`, ….
  - This reproduces `$function$`/`$functionx$`.
  - Tags match `dolq_start dolq_cont*`.
- **Numbers.**
  - `IntegerLiteral(long)` gives ICONST when the value fits in int32 and a numeric token otherwise, as the lexer does.
  - Hex, octal and binary forms and `_` grouping are formatting options.
  - Negative values are a prefix minus applied to the literal, never one token.
  - `double` uses the shortest round-trip text.
  - These token factories produce what the lexer would produce, so the value gets the type PostgreSQL gives an unlabeled literal (int4, int8 or numeric; `make_const`). Typed values go through `Sql.Lit` (§12.5), which labels them [fix].
- **`Parameter(n)`** requires n ≥ 1.
- **`Operator(symbol)`** enforces the CREATE OPERATOR naming rules, then verifies that the symbol lexes as exactly one operator token:
  - only `op_chars`;
  - shorter than NAMEDATALEN;
  - no `--` and no `/*`;
  - a trailing `+` or `-` only if the name contains one of ``~ ! @ # % ^ & | ` ?``.

  Schema-qualified operators use the `OPERATOR(schema.op)` node.

### 12.4 Generated node factories (exact tier)

- **Validation only; nothing is rewritten.** The factories check, throwing `ArgumentException` on failure:
  - token kinds, from `[TokenKinds]` or inferred;
  - that required slots are non-null;
  - the node types of slots;
  - `[MinCount]`;
  - separator count = elements − 1;
  - `NameCategory.Accepts(token)` for name slots;
  - `NeedsParentheses` for expression slots (§12.5): the factory throws an `ArgumentException` naming the required `ParenthesizedExpression` and never adds parentheses itself, because the tree is authoritative [fix];
  - SlotInfo constraints: conditional requiredness and cross-slot rules (§11.4) [fix].

  The same generated validators run on every slot that a path-copying edit changes (§11.4).
- **Overloads:**
  - the full one;
  - a convenience one, which creates single-kind required tokens, defaults optional slots, and accepts `string` for name slots via `Identifier(name, slotCategory)`.

### 12.5 The `Sql` builder (valid by construction)

```csharp
var q = Sql.Select(Sql.Col("u", "id"), Sql.Col("u", "name").As("n"))
           .From(Sql.Table("public", "users").As("u"))
           .Where(Sql.Col("u", "age").Ge(Sql.Param(1)).And(Sql.Col("u", "deleted").IsNull()))
           .OrderBy(Sql.Col("n").Asc().NullsLast()).Limit(10);
string text = q.ToSql(SqlFormattingOptions.Compact);
```

- **API surface:**
  - names: `Name`, `Col`, `Table`, and `Type(SqlType)` with typed descriptors (`SqlType.Integer`, `VarChar(n)`, `TimestampTz`, `Named(schema, name)`, …) that never quote SQL-standard type keywords [fix]: `Type("integer")` would print `"integer"`, which does not exist, and `"char"` is the internal one-byte type;
  - values: `Lit(…)` (labeled, below), `Null`, `Param`;
  - expressions: `Binary`, `And`, `Or`, `Not`, `Call`, `Cast`, `Row`, and dedicated builders for functions with special syntax (`Coalesce`, `Greatest`, `Least`, `NullIf`, `Extract`, `Trim` and others). `Call` rejects col_name and reserved keywords that have dedicated syntax and points to the dedicated builder, because `"coalesce"(a, b)` does not exist [fix];
  - statement builders: `Select`, `InsertInto`, `Update`, `DeleteFrom`, `With`, and `OrderByPosition` for explicit positional sorting [fix];
  - extension members: `Eq`, `Ne`, `Lt`, `Le`, `Gt`, `Ge`, `IsNull`, `IsNotNull`, `In`, `Between`, `Like`, and `As` (always emits AS).
- **Values keep their type and meaning [fix].**
  - Constants are labeled where ruleutils' `get_const_expr` would label them: an unlabeled literal only where PostgreSQL types it as the C# type, otherwise a cast (`5::bigint`, `7::double precision`, and a label on a negative int4, `'-5'::integer`). Unlabeled, `7.0 / 2.0` would print as the integer division `7 / 2`, `0.1` would be numeric instead of float8, and the sum of two `long` values that fit in int32 would overflow int4. NaN and ±Infinity become quoted, labeled literals such as `'NaN'::double precision`.
  - ORDER BY, GROUP BY and DISTINCT ON items: constants are labeled, so they are never output-column positions or "non-integer constant" errors; GROUP BY items that would read as grouping sets (`cube(x)`, `rollup(x)`) are parenthesized; bare names that collide with output aliases are table-qualified.
  - `Row` emits `ROW(…)` below two elements, because `(x)` is not a row (`UPDATE t SET (a) = (1)` fails).
- **Separation [fix].** Builder tokens carry elastic spaces wherever `NeedsSeparator` (§12.6) requires a separator, so even the exact text of an unfinalized builder tree is lexically separated. `ToString()` stays the exact span text.
- **Parenthesization [fix].** A generated `NeedsParentheses(parentSlot, child)` decides it. GrammarTools derives its inputs from gram.y 834–904: precedence, associativity and %nonassoc; the ExprContext of b_expr and c_expr slots; the indirection-operand rule; and bare-label absorption. From low to high precedence:

  OR < AND < NOT < IS/ISNULL/NOTNULL < comparison < BETWEEN/IN/LIKE/ILIKE/SIMILAR/NOT_LA < ESCAPE < Op/OPERATOR < `+ -` < `* / %` < `^` < AT < COLLATE < UMINUS < TYPECAST

  Subscripts and field selection are not operators in gram.y, although `[ ]`, `( )` and `.` appear in its precedence list to resolve conflicts. Indirection attaches only to `columnref`, `PARAM`, `'(' a_expr ')'` and `select_with_parens` (`c_expr`), and a typecast's Typename absorbs a following `[ ]` (`opt_array_bounds`). They follow the indirection-operand rule instead.

  Parentheses are inserted by role:

  | Role | Needs parentheses when |
  |---|---|
  | left operand | c < p, or c = p and the operator is not left-associative |
  | right operand | c < p, or c = p and the operator is not right-associative |
  | prefix operand | c < p |
  | fixed-tail postfix (IS NULL, `::`, COLLATE, …) | c < p |
  | trailing operand of a %nonassoc form | c ≤ p |
  | `ExprContext.BExpr` slot | the child is not b_expr-representable |
  | `ExprContext.CExpr` slot | the child is not primary |
  | indirection operand (`[…]`, `.field`, `.*`) [fix] | the child is not a PARAM, a parenthesized expression or a scalar subquery; a column ref is left plain only before a subscript, never before `.field` or `.*` |

  This reproduces the plan's cases: `x IS NULL IS NULL` is legal, `a<b<c` gets parentheses, `-2 ^ 2` parses as `(-2)^2`, and `@ a + b` parses as `@ (a+b)`. It also gives `(c).f` (`c.f` would be column f of table c), `(x::text[])[1]` (`x::text[][1]` is a cast to `text[][1]`), `(f(x))[1]` and `(ROW(1,2)).f`.
- **Bare labels.** Where a bare label would be absorbed by the preceding expression or rejected (`SELECT 1+2 at FROM t`), Finalize adds `AS`; the builder always emits `AS`.
- **Where it applies.** Exact-tier factories enforce `NeedsParentheses` with an `ArgumentException` (§12.4). The `Sql` builder and Finalize add the parentheses, with a removable annotation [fix].
- **Set operations and joins.** UNION/EXCEPT bind looser than INTERSECT. Operands with ORDER BY, LIMIT, FOR or WITH are parenthesized. Right-nested joins are parenthesized.
- **Exhaustiveness.** `ExpressionPrecedence.Of(ExpressionSyntax)` is an exhaustive switch over the closed category, so a new expression node does not compile without a precedence entry.
- **Operators.** Opt-in extension operators live in their own namespace under `Building/`. `==` and `!=` are never overloaded.

### 12.6 Finalize and printing: `ToFullString` vs `ToSql` [fix]

- **`ToFullString()` / `WriteTo`** produce the exact text of the tree. They never finalize.
- **Finalize is mandatory** before edited or generated syntax is emitted or applied. Factory and builder tokens carry elastic markers, and edits synthesize or delete gaps, so the exact text can fuse tokens (`bASc`), turn code into a comment (`a--1` drops the rest of the line), or ship a filter hazard (`format json`). `root.Finalize(options)` (§11.2) returns a finalized tree (`IsFinalized`) and runs, in order:
  1. Parenthesize per the generated `NeedsParentheses` (§12.5), and add `AS` before bare labels that would be absorbed or rejected. The inserted tokens carry a removable annotation.
  2. Resolve elastic gaps with the formatter rules (default `Compact`) under the hard constraints (§13.2): a line break after a `--` comment, also where one is followed by a token on the same line; the must-not-separate pairs; opaque psql lines in script mode.
  3. Apply the separator table (`NeedsSeparator`, below).
  4. Re-lex the edited regions (statements without parse info and their joins), plus two tokens on each side, with the real lexer and filter, and compare kinds, values, `_LA` rewrites and UESCAPE merges.
     - A filter hazard is fixed by quoting the nearest name token.
     - Any other mismatch is fixed by inserting a space, after which the region is re-checked.
     - A mismatch that remains is a bug: `InvalidOperationException` carrying the mismatch.
  5. Reparse the edited statements incrementally (§10). There must be no new Error, and the result must be `Semantic`-equivalent to the edited tree; otherwise Finalize throws a `FinalizeException`. This step runs the parser's real gram.y action checks, with exact messages and positions. Builder output may opt out of it.
- **Where Finalize runs.** It is required by `ToSql`, lint fixes and FixAll (§13.3), code actions and `RenameLocal` (§14), and the embedded `HostUpdate` (§15.3), and it is the default in `SyntaxEditor.GetChangedRoot` (§11.5). `GetChanges` (§11.7) refuses unfinalized trees. Parsed trees and text-preserving rebuilds count as finalized.
- **`ToSql(SqlFormattingOptions? o = null)`** (streaming `SqlWriter`) is Finalize followed by writing. It applies its options to every tree, verified or not (for example `Comments.Strip`), and throws on Error diagnostics unless `allowErrors: true` is passed. Missing tokens throw unless `allowIncomplete: true` is passed. A verified tree whose options change nothing is written as `ToFullString`.
- **`NeedsSeparator(left, right)`** is generated, total and conservative. It is keyed by the class of the left lexeme's last character and the class of the right lexeme's first two characters, with comments counted as lexemes, and it is tested exhaustively over lexeme-class pairs × representative texts per character class against the real lexer and filter [fix]. A space is needed when:
  1. a word-like left token is followed by a word character or `$`;
  2. `e`/`b`/`x`/`n` is followed by `'`, or `u` by `&`;
  3. an operator character is followed by an operator character (`--`, `/*`, `<>`, `@-`), including an operator ending in `-` before a `--` comment (`a - -- note` would lose the `-`; an `@-` before a `--` comment would become `@`) [fix];
  4. the pair is `::`, `:=`, `=>`, `..`, `.` followed by a digit, or a number followed by `.`, or a number ending in `.` followed by a word character (`1.` and `e5` would lex as `1.e5`) [fix];
  5. `'` is followed by `'`. This separator must never contain a newline, because that would be quote continuation;
  6. `"` is followed by `"`: two quoted identifiers, `U&"…"` included, would merge into one through scan.l's xddouble rule (`"a""b"` is `a"b`) [fix];
  7. in psql script output, `:` is followed by a variable character, `'`, `"` or `{`, which psql would interpolate [fix].

  `_LA` hazards are not pairwise; they come from per-slot grammar acceptance (§12.2) [fix].

### 12.7 Validity strategy (G7)

1. Tokens are lexically self-consistent by construction.
2. Local structure is valid by construction: slot validators, SlotInfo constraints and `NeedsParentheses` in the exact tier, in edits and in the builder [fix].
3. Adjacency is made valid by Finalize's separator table and re-lex (§12.6).
4. Finalize's reparse runs the real gram.y action checks; there is no second implementation of the 94 check sites outside the oracle-gated parser [fix]. G7 holds after Finalize.
5. On demand, `Verify()` and `VerifyRoundTrip()` check the result.
6. Corpus property tests, with the oracle `nodeToString` stratum, guard against errors that our printer and our parser share. Parsed trees already contain every needed parenthesis, so the strip-and-rebuild and random-edit strata (§20.6) test what they cannot [fix].

---

## 13. Formatter and linter foundations

### 13.1 Trivia and token facts

- **The leading/trailing split is fixed** (§5.3), because the incremental proof relies on it.
- **Semantic trivia** (the UESCAPE clause) is never dropped, moved or reflowed.
- **Comments inside continuation segments** belong to the token's text and are exposed through `GetStringSegments()`.
- **`SyntaxFacts`** provides `GetKeywordCategory`, `IsBareLabel`, `IsReservedFor(kind, NameCategory)`, `IsOperator`, `IsLiteral`, `GetText(kind)` and `TryGetMatchingTokenKind`.

### 13.2 The formatter engine

**Options and API:**
- `SqlFormattingOptions` covers:
  - Indentation, EndOfLine;
  - KeywordCase (Upper, Lower or Preserve; keyword tokens only, never `ContextualIdentifierToken`; ordinal [fix]);
  - IdentifierCase (Preserve, or Lower for unquoted identifiers, folding A–Z only, as `downcase_identifier` does in UTF-8 [fix]);
  - CommaStyle, MaxLineLength, AlignAliases, MaxPreservedBlankLines;
  - Comments (Preserve, or Strip for generated SQL only);
  - FormatErroneousStatements (default false);
  - FormatEmbeddedBodies: bodies are formatted only by the plugin's formatter (§15.4), never as text [fix].
- Presets: `Default`, `PostgresDocs`, `RuleUtils` (the `pg_get_viewdef(pretty)` layout) and `Compact`.
- `SqlFormatter.Format(root, span?, options)` returns minimal `TextChange`s. `FormatNode` returns a node, and `FormatOnType` serves editors.
- Rules implement `IFormattingRule.GetSpacing(pair)` and `GetIndentation(node)`. Generated `[Format]` slot hints are the default rules.

**Implementation.** It is iterative (§16): a green pre-order frame stack yields `(token, indentDepth, breakBefore)`. There is no per-token ancestor walk; Roslyn's `GetDeclarationDepth` recurses per token.

**Hard constraints** (no rule can override them):
1. The separator is at least what `NeedsSeparator` requires.
2. No line break between a quote literal and a following `'`-initial token.
3. At least one line break after a `--` comment.
4. Token text never changes, except keyword case and unquoted-identifier case when the options ask for it.
5. The interiors of literals, semantic trivia, skipped tokens and invisible text are never touched.
6. Comments are never dropped, unless `Strip` is set for generated SQL.
7. Pairs from a generated must-not-separate table are never separated, starting with the NCHAR keyword spelled `N`/`n` before its string (§4.5) [fix].
8. Case mapping is ordinal and ASCII-only, whatever the current culture: under tr-TR, a culture-sensitive upper-casing turns `limit` into `LİMİT`, which is not a keyword, and lower-casing `ÄRGER` must not give `ärger`, a different column [fix].
9. In psql script mode, meta-command lines and COPY data are opaque, a line break is forced after a meta-command, and `:` before a variable character, `'`, `"` or `{` needs a separator, because psql would interpolate it (`a[1: n]` must not become `a[1:n]`) [fix].

**Variants of the engine:**
- `NormalizeWhitespace` is the engine applied to all gaps of the whole tree.
- Finalize, and so `ToSql`, is the engine applied to elastic gaps only (§12.6).

### 13.3 The linter

- **Rules.** `SqlLintRule` has a `LintRuleDescriptor` (Id `PGL…`, Title, DefaultSeverity, Category, HelpUri) and registers actions through `LintRegistration`:
  - `RegisterNodeAction<TNode>`, dispatched through a generated kind table;
  - `RegisterTokenAction(kinds)`;
  - `RegisterTriviaAction`, `RegisterTreeAction`;
  - `RegisterEmbeddedTreeAction(language)`.
- **Driver.** `LintDriver.Run` performs one walk per tree. Rules never mutate state, so trees can be linted in parallel.
- **Fixes.**
  - A fix is a tree edit. It is finalized (§12.6) and then converted to minimal `TextChange`s by `GetChanges`, which refuses unfinalized trees [fix].
  - FixAll batches edits through `SyntaxEditor`, finalizes once, and drops fixes whose spans overlap.
- **Suppression comments** use a configurable prefix (default `pglint`):
  - `-- pglint-disable-next-statement`, `-- pglint-disable-line`;
  - `/* pglint-disable … */ … /* pglint-enable … */`;
  - `-- pglint-disable-file`.

  They are parsed lazily from trivia and cached per green RawStatement, so a new version recomputes only changed statements (lookups O(log n)) [fix]. A line suppression is anchored to the tokens of the line it was written on, so reformatting does not move it to other code [fix]. Unused suppressions are reported as PGL9999 (info).

---

## 14. IDE services (`Ide/`)

- **Find helpers:**
  - `FindToken`, `FindTrivia` and `FindNode` follow Roslyn semantics; a position equal to `FullSpan.End` returns EOF.
  - `FindTokenOnLeftOfPosition`, `FindTouchingToken`, `GetSelectionRanges`, `TryGetMatchingToken` (`()`, `[]`, CASE…END, BEGIN…END) and `FindEmbeddedDocument`.
- **Classification.** `SyntaxClassifier.Classify(root, span, results)` runs on the green token stream with `SlotInfo` roles, so it needs no red nodes.
  - Classes: Keyword, Identifier, QuotedIdentifier, FunctionName, TypeName, SchemaName, ColumnName, Parameter, StringLiteral, StringEscape, NumericLiteral, BitStringLiteral, Operator, Punctuation, Comment, SkippedText, InvisibleText, PsqlMetaCommand, PsqlVariable and EmbeddedCode.
  - Names in declaration slots carry a Declaration modifier.
  - Escape sequences inside E'' and U&'' literals are split out through the `EmbeddedSource` unit map.
  - Embedded bodies are delegated to the plugin's classifier.
  - LSP semantic tokens use a fixed legend, with full and delta requests; deltas come from `GetChangedSpans`.
- **Outline.** `DocumentOutline` is built from generated `[DeclaresObject]` facts (CREATE/ALTER/DROP of every object kind). Its children are CTEs and table elements, plus the plugin's outline for embedded bodies.
- **Per-statement caches [fix].** Outline and folding results are cached per green RawStatement, so a new version recomputes only the changed statements instead of O(n) per tree.
- **Folding.** `Folding` covers:
  - statements longer than one line;
  - parenthesized subqueries and CTE bodies;
  - CASE…END and BEGIN ATOMIC…END;
  - dollar-quoted bodies;
  - runs of `--` lines;
  - `--region` / `--endregion` markers.
- **Completion.** `CompletionContext` (§6.7) reports the expected tokens, the name roles, the replacement span and the filter prefix [fix]; a catalog-aware host supplies the actual items.
- **Navigation.** `SyntacticScopes` provides `FindDefinition`, `FindReferences` and `RenameLocal` for:
  - CTEs and FROM aliases, including lateral and nested scopes;
  - window names;
  - output aliases in ORDER BY and GROUP BY;
  - PREPARE, EXECUTE and DEALLOCATE;
  - DECLARE, FETCH and CLOSE cursors;
  - SAVEPOINT, ROLLBACK TO and RELEASE.

  `RenameLocal` quotes each site by its own NameCategory, and its result is finalized (§12.6) [fix].
- **LSP mapping:**
  - `didChange` → `SourceText.WithChanges` → `WithChangedText`, or `SqlScript.WithChangedText` in script mode (§10.5) [fix];
  - `publishDiagnostics` → `Diagnostics`, per segment in script mode; code = SQLSTATE or rule id; the PG cursor goes in `data`;
  - `semanticTokens` → the classifier;
  - `documentSymbol` → the outline;
  - `foldingRange`, `selectionRange` → folding and selection ranges;
  - `formatting`, `rangeFormatting`, `onTypeFormatting` → `SqlFormatter`;
  - `codeAction` → fixes and refactorings through Finalize and `GetChanges` [fix];
  - `completion` → `CompletionContext`;
  - `definition`, `references`, `rename` → `SyntacticScopes`.
- **Document mode.** The default for `.sql` editors is psql script mode, with one FirstError per segment. Its keystroke latency matches Default mode's, through segment-granular reuse (§10.5, §19) [fix].

---

## 15. Embedded PL trees and the plugin contract (`Embedded/`, `Languages/`)

### 15.1 Model and cache

- **`EmbeddedDocument`** consists of:
  - the host tree and host token, and the language;
  - a position-independent child `SyntaxTree` whose `SourceText` is the decoded body;
  - its `EmbeddedSource` map;
  - `MapToHost`, `TryMapFromHost`, `MapSpanToHost` (which widens to whole escape units);
  - `WithNewEmbeddedRoot`.
- **Cache [fix].** `ConditionalWeakTable<GreenToken, EmbeddedCacheEntry>` is keyed by the green body token's identity plus (language, options, routine-context fingerprint).
  - A PL/pgSQL compile depends on the routine context: the namespace from the signature and the trigger kind, OUT parameters and polymorphic substitution, and SET items such as `plpgsql.variable_conflict`. The body green survives a signature edit, so a key without the context would return a tree computed for another signature (renaming parameter `a` to `b` must produce `"a" is not a known variable`).
  - The fingerprint is computed from the host statement's signature greens: parameter names, modes and types; the return clause; trigger-ness; the relevant SET items.
  - Unchanged bodies with unchanged contexts are not reparsed across incremental versions and edits: the blender keeps the green of a large token whose text is unchanged (§10.2), so the body keeps its identity across header edits.
  - Identical bodies in different routines share one parse only when tier-1 deduplication makes them the same token and their contexts are equal.
- **Language resolution.** The language comes from the LANGUAGE clause. DO defaults to plpgsql; `LANGUAGE sql` uses the core `sql` language; C and internal bodies are not parsed. Providers come from the PL host's immutable registry, never from `ParseOptions` (§15.4) [fix].
- **Diagnostics.** Embedded diagnostics are separate from host diagnostics and are mapped to host positions.
- **psql segments.** The same host + map + child-tree mechanism models transformed psql segments.

### 15.2 The `EmbeddedSource` unit map

- **One mechanism [fix].** The unit map is the plan's `SourceMap` ([pl-plugins.md](pl-plugins.md)), not a second mapping.
- **Segments.** A literal's raw text is `Seg₀ Gap₁ Seg₁ …`.
  - Each segment is the opening quote (with an E, U& or `$tag$` prefix), the content, and the closing quote.
  - Gaps are continuation whitespace and `--` comments.
- **Units.** Content is split into units:
  - verbatim runs;
  - `''`;
  - E'' escapes: `\b`…, `\\`, `\'`, 1–3 digit octal, 1–2 digit `\x`, `\u` + 4 digits, `\U` + 8 digits, and `\` before any other character, which decodes to that character (xeescape), so `\x` without a hex digit is `x`;
  - U& escapes `\XXXX` and `\+XXXXXX`, or the same with a custom escape character c, plus `cc`. A U& escape can span continuation gaps, because `str_udeescape` runs on the concatenated value (`U&'\00'`, a line break, then `'61'` decodes to `a`); such a unit has several raw ranges [fix].
- **Map.** A sorted `(rawStart, rawLength, decodedStart, decodedLength)` array with binary search in both directions; a multi-range unit lists each raw range [fix]. Positions inside a unit snap to unit boundaries according to a bias. Dollar bodies use an identity map offset by the length of the opening delimiter.

### 15.3 Re-encoding edits into the host literal

`WithNewEmbeddedRoot(newRoot, BodyEncodingOptions)` is implemented by the core `BodyEncoder`, so plugins never implement quoting:

1. **Compute the edit.** B' = `newRoot.ToFullString()`, and Δ = `GetChanges(oldEmbedded, newRoot)` in decoded coordinates. Δ is minimal because the green trees are shared. B' is validated up front: a value with U+0000 or a lone surrogate cannot be represented by any literal and throws `ArgumentException` [fix].
2. **Encode, keeping the original form** (policy `PreserveStyle`):
   - **Dollar `$t$`.** If B' is still valid for `$t$`, the raw changes are Δ shifted by the delimiter length. Otherwise choose a fresh tag (§12.3) and replace both delimiters as well.
   - **Standard `'…'`.** Map each change to raw coordinates, widening to unit boundaries, and encode the new text with `''`. A change that crosses a continuation gap replaces everything from the left segment's content to the right segment's content. Gaps strictly inside the change disappear together with their comments, since those were part of the deleted literal text.
   - **Escape `E'…'`.** As Standard, plus the extension hazard: if an insertion or deletion places an octal digit after an octal unit with fewer than 3 digits, a hex digit after a 1-digit `\x`, or a hex digit after a zero-digit `\x` unit [fix], widen the change to that unit and re-encode it canonically. (`E'\xg'` decodes to `xg`; inserting `1` after the `x` must not produce `\x1g`, which is U+0001 followed by `g`.)
   - **Unicode `U&'…'`.** The escape character c becomes cc and `'` becomes `''`. The literal and its UESCAPE clause form one unit [fix]: the clause is kept while the U& style is kept, and dropped when the style changes, because UESCAPE is consumed only after a U& literal (parser.c). Left behind in the trailing trivia of `$f$…$f$`, it would be a syntax error.
   - **Other policies.** `Dollar` re-encodes the whole literal as a dollar quote (the "convert to dollar quoting" refactoring); `Standard` re-encodes it as a standard literal. Both drop a UESCAPE clause.
3. **Verify [fix].** Re-lex the host context with the real lexer and filter: the previous token, the literal, its clause and the next token. The literal must be exactly one SCONST (or a USCONST + UESCAPE merge) whose decoded value equals B', and its neighbours must lex as before. Lexing the token in isolation cannot see a UESCAPE problem.
   - On failure, re-encode the whole affected segment and verify again.
   - Then fall back to a full dollar re-encode with a fresh tag.
   - Failure after that is an internal error.
4. **Adjacency.** If the literal's first character changes, apply the boundary check of §12.6 against the previous token: `AS$f$` would lex as an identifier, so a space is inserted.
5. **Apply the result.** It is a `HostUpdate(TextChanges, NewHostToken, GetNewHostRoot)`, and it passes through Finalize (§12.6) [fix]. Two paths are equivalent, and a gate checks that:
   - **Structural:** `ReplaceToken` with `StringLiteralToken(newText)`. This is sound because the literal and its clause are replaced as one unit and the host-context re-lex confirms the classification: replacing a string constant can change base_yylex classification only through UESCAPE, which is consumed only after U& literals [fix].
   - **IDE:** TextChanges → `WithChangedText`, which reparses only the routine statement.

### 15.4 Plugin contract for editable embedded trees

- **Two plugin tiers [fix]** reconcile the seam with the storage-free kernel of `Pg.Syntax.Abstractions` ([pl-plugins.md](pl-plugins.md)):
  - **Tier 1:** Abstractions-only providers, with the PL design's read-only kernel trees (SemVer 1.x).
  - **Tier 2:** core-referencing providers with editable trees, as described below. They are pinned to `[19.0, 20.0)`, which is safe under the per-major freeze of closed categories (§8.1). PL/pgSQL is tier 2.
- **Registration [fix].** Explicit and immutable, through the PL host's registry, never `ParseOptions`: the plan keeps languages out of `ParseOptions`. AOT-safe.
  - Plugin kinds have a stable identity, `(LanguageId, LocalKind)`. Persisted lint configuration, semantic-token legends and comparisons across trees use it.
  - RawKind blocks (32 blocks of 1024 kinds: `0x8000 | block << 10 | local`) are assigned per registry, with reserved blocks for first-party PLs, and are never persisted. Hash-derived blocks would collide across third-party plugins.
  - Collisions are registration errors.
- **`IProceduralLanguage`** (the tier-2 entry point, in this design's names; the plan's provider contract is `ProceduralLanguageProvider`):
  - `Name`, `Aliases`;
  - `Parse(EmbeddedSource, IEmbeddedParseHost, CancellationToken)`.
- **Optional `IIncrementalProceduralLanguage.ParseIncremental(oldTree, newSource, decodedChange, host, ct)`.**
- **Optional `IEmbeddedLanguageServices`:** classifier, outline, formatting rules (the only way bodies are formatted, §13.2) and lint registrations.
- **Node types.** Plugin nodes derive from `ExtensionSyntaxNode`. The same source generator emits them in extension mode from partial-property declarations: red facades, `Update`/`With*`, factories, the plugin's `(LanguageId, LocalKind)` kinds, visitors and a rewriter.
- **Green building.** Greens are built through a handle-based `EmbeddedSyntaxBuilder`, obtained from `IEmbeddedParseHost`, over `GreenExtensionNode`. Tokens come from the core `TokenBuilder` with the plugin's keyword table and cache namespace.
- **Host services:**
  - the core lexer with a custom keyword table;
  - SQL fragment parsing in the PL/pgSQL expression and assignment modes, returning core green subtrees;
  - type-name parsing;
  - the recursion guard and `StackGuard`, which plugins must use.
- **Containment.** Plugin trees may contain core nodes; core trees never contain plugin nodes.
- **Stability.** Plugin exceptions become diagnostics. The seam is public API. The apply-fixes step had it ship `[Experimental]` with core v1 and be finalized in M10b, which keeps PL work off the critical path. With v1 now source-backed, whether v1 reserves the seam is the open conflict in Status [fix].

### 15.5 Incremental embedded reparse

- A tree from `WithChangedText` keeps its origin: a weak reference to the old tree plus the change range.
- When the host change lies inside the old body's content, it is mapped through the old and new `EmbeddedSource` into a decoded change.
- `ParseIncremental` is called only if the plugin supports it and the routine-context fingerprint (§15.1) is unchanged; otherwise the body is fully reparsed [fix].
- Nested embeddings compose their maps.

---

## 16. Stack-safety catalogue

| Operation | Technique |
|---|---|
| Lexing, filtering, token building | iterative |
| Parsing | `EnterRecursion`, hard cap, statement-level large-stack retry (§6.5) |
| Green construction, flags, widths | O(1) per node, bottom-up |
| `WriteTo`, `ToFullString`, `ToString` | pooled explicit stack; substring fast path for verified trees |
| `GetFirstTerminal`/`GetLastTerminal`, trivia widths | loops / cached values |
| `Equivalent` (green and red), `GetChanges` | explicit stack of pairs; Roslyn's green `IsEquivalentTo` recurses |
| `PgLocation`, validator, reuse and join checks | iterative |
| red child creation | lazy, one level per call |
| `SyntaxTree` lookup, `Ancestors`, `FindToken`/`FindNode`/`FindTrivia` | loops [roslyn] |
| `Descendant*`, `ChildNodesAndTokens`, annotation search, `GetNextToken`/`GetPreviousToken` | pooled enumerator stacks [roslyn SyntaxNode.Iterators, SyntaxNavigator] |
| Replace/Insert/Remove (slot validators included), Finalize, formatter, `NormalizeWhitespace`, `ToSql`, `Verify`, classifier | explicit stacks |
| `LintDriver`; `SyntacticScopes` (`FindDefinition`, `FindReferences`, `RenameLocal`); `DocumentOutline` and `Folding`; `GetSelectionRanges` and `TryGetMatchingToken`; completion; `EmbeddedSource`/`BodyEncoder` composition [fix] | explicit stacks, tested on a 1 MB-stack thread: scope nesting reaches about 3,300–10,000 levels, and left-associative chains 1M |
| public `SqlSyntaxWalker`/`SqlSyntaxRewriter`, user recursion | depth counter → `TryEnsureSufficientExecutionStack` → `StackGuard.RunOnLargeStack` |

**`StackGuard.RunOnLargeStack` contract:**
- It runs on a new thread with `ParseOptions.LargeStackSize`: 256 MB on 64-bit, 64 MB on 32-bit.
- It catches everything, captures it with `ExceptionDispatchInfo`, joins, and rethrows on the caller.
- A cancellable semaphore caps hops at `ProcessorCount`. An `AsyncLocal` "on a large stack" marker flows into tasks, so a nested hop is recognized even from thread-pool work that a hopped callback started. Code never waits for a permit while it holds one; it falls back to an unbounded hop or to the iterative alternative, so 32 waiting outer hops cannot deadlock a 32-core machine [fix].
- If no thread can be started (WASM, sandbox), it throws `InsufficientExecutionStackException`. This is documented and is the only such exception.
- Callbacks may therefore run on another thread; the iterative alternatives exist for thread-affine code.

---

## 17. Source generator and kind manifest

**Inputs** (incremental generator, netstandard2.0; Roslyn pinned to the SDK's compiler):
- `[SyntaxNode]` and `[SyntaxCategory]` partial classes with C# partial properties. A nullable type means an optional slot, and slot order is declaration order.
- Property attributes:
  - `[TokenKinds]`, `[NameSlot(NameCategory, WhenAbsent, Otherwise)]`, `[ExprSlot(ExprContext)]`;
  - `[MinCount]`, `[Flag]`;
  - constraints for conditional requiredness and cross-slot rules (§11.4) [fix];
  - `[WeakRedList]`, `[Format(...)]`, `[NotCacheable]`.
- Node attributes: `[DeclaresObject]`, and `[SyntaxNode(HasParseInfo = true)]` for RawStatement and the roots.
- `SyntaxKinds.manifest` plus `SyntaxKinds.Shipped.txt`.
- The vendored `kwlist.h`.
- The models are equatable and read nullability through `NullableAnnotation`. Aggregates are fed only projected `(Name, Kinds, Base, IsCategory)` models, so editing a slot does not regenerate them.

**Per-node outputs:**
- the green class with fields, constructor (`Adopt`, trivia widths), `GetSlot`, `CreateRed`, `WithSlots` and `SetAnnotations`;
- the internal green factory, which uses the node cache for plain nodes with at most 3 slots;
- the red implementation of the partial properties: lazy node fields via `GetRed`/`GetRedAtZero`, token structs built on demand, `GetNodeSlot`/`GetCachedSlot`, `Accept`, `Update`, `With*`, `Add*` and `With{Flag}`;
- the public `SyntaxFactory` overloads (full and validated; convenience);
- the slot validators that factories and path-copying edits run (§11.4) [fix];
- visitor entries.

**Per category** (a `closed partial class` at both layers): `private protected` constructors and the generated `Missing{Category}Syntax`.

**Aggregates:**
- the `SyntaxKind : ushort` enum, taken only from the manifest;
- `SyntaxFacts`: canonical, upper and lower texts; keyword categories and bare-label flags; the allocation-free keyword lookup; predicate bitmasks; the `NeedsSeparator` table over lexeme classes and the must-not-separate table [fix];
- `NeedsParentheses`, from GrammarTools' precedence, ExprContext, indirection-operand and bare-label data [fix];
- `SlotInfo` tables (name, shape, optional, token kinds, NameCategory, ExprContext, MinCount, constraints, weak, format hints);
- visitors, walker and rewriter;
- a test-only `FactoryRebuilder` behind a build constant: a rewriter that rebuilds every node through the full factory, recreating tokens from their values.

**Extension mode:** the same outputs for plugin assemblies (`ExtensionSyntaxNode` facades, the plugin's `(LanguageId, LocalKind)` kinds, the plugin's visitors).

**Kind manifest:**
- Append-only, with explicit numbers: 1 = List; 2–999 tokens and trivia; 1000–2999 keywords (stable, independent of kwlist order); 3000+ nodes.
- Generator errors are raised for a missing entry, renumbering or reuse. Deleted kinds stay as `[Obsolete]`.
- The generator also rejects a new subtype of a closed category that `Shipped.txt` records as shipped, because closed categories are frozen per major (§8.1) [fix].
- Tests compare the manifest with `Shipped.txt`, and the keyword entries with the REL_19 `kwlist.h`.

**Generator tests:** snapshots of the emitted code; incrementality (other nodes stay cached after a slot edit); warnings-as-errors compilation; `WithSlots`/`GetSlot` round trips for every kind.

---

## 18. Thread safety

- **Greens** are immutable after construction. Their value caches are benign races written with `Volatile.Write`.
- **Red children** are created with `Interlocked.CompareExchange`, so there is exactly one red child per slot. Weak slots use Roslyn's CAS loop.
- **`SyntaxTree` lazy members** (text, line map, diagnostics view, code-point index, and an edited tree's cached `Reparse()`) are CAS-published through `field`.
- **Global caches** (singletons, the shared token table, `StringTable`, the node cache) are lock-free and lossy, and every hit is verified. The local first-level tables belong to the pooled parser.
- **Parsers** are pooled per thread and never shared. The large-stack worker receives its parser instance explicitly.
- **Determinism:** the same text and options give green trees that are structurally equal (object sharing may differ) and identical diagnostics, on every thread and stack path.

---

## 19. Performance targets and benchmarks

All targets are [measure] and are re-based at M2. Budgets and throughput are stated per token; the per-character figures for each corpus are derived from the characters per token that M1 measures [fix]. The earlier per-character targets (50 MB/s, 12 B/char) assumed about 6.5 characters per token, and at the 3–5 of typical DML they contradicted the per-token costs.

| Metric | Target |
|---|---|
| Lex to `TokenData` | ≥ 300 MB/s |
| Parse to green (warm, one thread) | about 130 ns per token; ≥ 1× `raw_parser`; per-corpus MB/s derived [fix] |
| Allocated / retained (green; source text excluded) | budgets per token, about 65 B per token allocated expected; per-corpus B/char derived [fix] |
| Allocation-free tokens (tier 0 + tier-1 hits) | ≥ 75 % (asserted in the `PGPARSER_STATS` build) |
| Red materialization | ≥ 25 M nodes/s; bytes per node as in §5.6 |
| Incremental one-character edit (10 MB script, statements ≤ 4 KB) | p50 < 0.5 ms, p99 < 2 ms, in Default and in script mode (met at M9, once lists are chunked and segments reused) [fix] |
| `ToFullString` (verified / edited) | ≥ 2 GB/s / ≥ 300 MB/s |
| `NormalizeWhitespace` / `ToSql` | targets per token [fix] (the earlier ≥ 25 / ≥ 150 MB/s assumed about 6.5 characters per token) |
| Deep inputs (1M-term left chain, 9,993 nested parentheses, 1M-element IN list, 500k statements) | every operation in §8.5 is linear; doubling ratio ≤ 2.3; no stack overflow |
| Parallel parsing (32 cores, independent files) | ≥ 20× |

**Per-token budget** for parse to green, about 130 ns:
- lexing: 22 ns;
- dispatch, cursor and LR accounting: 30 ns;
- token building: 12 ns (4 ns on the fast path);
- nodes: 0.9 × 25 ns;
- lists: 8 ns;
- margin.

**Benchmarks** (BenchmarkDotNet with `[MemoryDiagnoser]`):
- **Custom columns:** MB/s, tokens/s, B/char, B/token, retained B/char, Gen2 and LOH counts.
- **Micro:**
  - `TokenBuilder` cost per tier, with hit rates;
  - node cache A/B; shared cache A/B;
  - red child creation;
  - `Span` on a 1M-deep chain;
  - `FindToken`; a `GetNextToken` loop;
  - `NeedsSeparator`.
- **Macro:**
  - `Parse`; `Parse + EnumerateTokens`; `Parse + DescendantNodesAndTokens`;
  - `ToFullString` (verified and edited); `NormalizeWhitespace`; `ToSql`; Finalize with and without reparse verification [fix];
  - `ReplaceNode` at depth 1, 100 and 1M; `RemoveNodes(1000)`; `IsEquivalentTo`; `GetChangedSpans`;
  - `WithChangedText` keystroke streams (p50/p99) on 1, 10 and 50 MB scripts, in Default and in script mode, including an unbalanced-bracket stream measured for time and memory [fix];
  - per-version costs after 10k edits: rope depth, line map, code-point index [fix];
  - `Verify` after edits;
  - parallel parsing; cold start.
- **Corpora:** regress, contrib, a pg_dump of the regression database, TPC-H/DS (kept out of the repository until their EULA is checked), a generated 10 MB DML script, a 50 MB schema dump, and the pathological generators.
- **Baselines:**
  - `pgo_bench` (`raw_parser`) on identical batches;
  - Roslyn's `CSharpSyntaxTree.ParseText` over `refs/roslyn/src/Compilers/CSharp/Portable`, on the same machine and configuration, as a reference point, not a gate.

  Both are recorded in `docs/perf.md` and the README.
- **v1 baseline.** v1's recorded results (Status) are the baseline for what the editable tree costs: the same harness, workloads, and allocation and retained-memory columns.
- **CI gate:** ±10 % in time and allocation against stored results; cache hit-rate floors are asserted.

---

## 20. Tests and gates (100 % unless noted)

1. **G1 round trip** on every corpus record, mutant, fuzz input and mode, including recovery trees, U+0000 and lone surrogates. The green validator (§4.7) runs after every parse and edit.
2. **Statement independence** (§6.4): standalone runs with base 1 and 3 equal the in-context ones. This replaces `S_bad; S_ok`.
3. **Windowed lexing equals eager lexing**, including with 3-character chunks.
4. **Incremental parity** (§10.4), with the reuse-happened performance guard, including the open-comment, EOF-trivia, U+0000 and multi-range cases [fix].
   - Script mode: random edits through `SqlScript.WithChangedText` equal a full split and parse; from M11 they include `\set` and `\if` lines [fix].
5. **Edited-tree exactness:**
   - after random tree edits, including leading-trivia changes at statement starts and statement reorders, `Reparse()`/`Verify()` equal `Parse(ToFullString())` structurally [fix];
   - an edited tree's `Diagnostics` and `FirstError` equal those of `Parse(ToFullString())` [fix].
6. **Factory round trip:**
   - `FactoryRebuilder` runs over every error-free corpus statement, rotating quoting policies, literal styles and keyword case;
   - then `NormalizeWhitespace` with random options, then `Parse`;
   - the result must have no diagnostics, be `Semantic`-equivalent, and re-lex token for token;
   - an **oracle stratum** compares the location-stripped `nodeToString` of the original and of the regenerated SQL;
   - a **strip-and-rebuild stratum** removes every `ParenthesizedExpression` from each corpus expression, runs Finalize, and compares the parenthesis-agnostic oracle `nodeToString` [fix];
   - a **random-edit stratum** applies random edits through Finalize: no new diagnostics, `Semantic`-equal to the edited tree [fix].

   These strata need the oracle's location-stripped `nodeToString` output, which v1's plan keeps optional.
7. **`Sql` builder fuzz:** operator form × slot role (the indirection operand included [fix]) × child form, set operations and joins; checked by our parser and sampled against the oracle, plus `pg_typeof` checks of the literal builders on the oracle server [fix].
8. **Quoting and literal fuzz:**
   - all keywords × NameCategory (RoleId included [fix]) × policy;
   - names of 63 and 64 bytes; U+0000 rejection;
   - dollar-tag look-alikes and a trailing `$tag`;
   - E'' extension hazards, the zero-digit `\x` unit included [fix];
   - non-BMP characters.
9. **Separator table:** every lexeme-class pair × representative texts per character class × {no space, one space}, comments included, checked against the real lexer and filter: quoted-identifier pairs, `1.` + `e5`, an operator ending in `-` before `--`, NCHAR + string (must not separate), and psql `:` adjacency [fix].
10. **Edits:**
    - remover, inserter and replacer semantics: separators, `MinCount`, optional slots, `KeepComments`;
    - slot validators reject invalid edits at the call [fix];
    - tracking survives rewrites;
    - `GetChanges` applies correctly, stays within the minimality bound, and never splits a surrogate pair or a CRLF [fix];
    - every lint fix and refactoring test is applied to the text through Finalize and `GetChanges` and reparsed: no new diagnostics, `Semantic`-equal to the edited tree, and the comment multiset outside the replaced spans unchanged [fix].
11. **Formatter:** for every preset, idempotence, `Semantic` preservation (embedded trees compared [fix]), comment-multiset preservation, and range formatting that edits only inside the range. Erroneous statements are left untouched by default. Strata run under the tr-TR culture with non-ASCII identifiers [fix].
12. **Embedded edits:**
    - decode(encode(s)) = s for every style;
    - host changes lie inside the literal (± one space);
    - the structural and text paths are equivalent;
    - the style is kept unless a dollar collision occurs.
13. **LSP positions:**
    - CRLF, lone CR, U+2028 (not a break);
    - surrogates and clamping in UTF-8, UTF-16 and UTF-32;
    - non-BMP edits under all three encodings [fix];
    - PostgreSQL cursor round trip, including transformed segments.
14. **Doubling tests** with deterministic operation counters, for every API in §8.5, on 1M-deep chains, 1M-element lists and 500k-statement scripts, including the per-version line-map and code-point-index costs [fix].
15. **Stack tests** on a 1 MB-stack thread:
    - every library operation on 1M-deep trees completes, the linter, scopes, outline, folding, selection, completion and the encoder included (3,329 nested scalar subqueries) [fix];
    - walker hops and exception marshalling work;
    - nested hops with parallel work inside them do not deadlock [fix];
    - SELECT with 70,000 nested parentheses parses without an exception (saturating `MaxLrAboveBase`) [fix].
16. **Concurrency:** 32 threads race red creation, `Diagnostics` (an edited tree's lazy reparse included) and `EnumerateTokens` on one tree, with identical results.
17. **Shape tests:** the whole suite runs with the chunk threshold at 8.

---

## 21. File layout and milestones

**Directories under `src/Pg.Syntax`:**

| Directory | Contents |
|---|---|
| `Text/` | internal helpers: TextWindow, the chunked line and code-point indices, PositionMapping; the public SourceText, ChangedText and TextChange live in `Pg.Syntax.Abstractions` (`Text/`) [fix] |
| `Syntax/` | red types, SyntaxTree, annotations, equivalence |
| `Syntax/InternalSyntax/` | greens, caches, chunked lists |
| `Syntax/Editing/` | replacer, remover, list editors, slot validators, SyntaxEditor, tracking, Finalize [fix] |
| `Syntax/Factory/` | tokens, names and quoting, literals and the encoder, trivia |
| `Building/` | Sql, SqlType, Parenthesizer (over the generated `NeedsParentheses`), ExpressionPrecedence, opt-in Operators |
| `Formatting/` | options, engine, rules, separators, SqlWriter and verifier |
| `Linting/` | rules, driver, suppressions, fixes |
| `Ide/` | classification, outline, folding, navigation, completion, scopes |
| `Incremental/` | statement blender, TokenWindow integration, `SqlScript` segment reuse |
| `Embedded/` | EmbeddedSource (on the plan's SourceMap), EmbeddedDocument, cache, BodyEncoder |
| `Diff/` | `GetChanges` |

The existing `Lexing/`, `Parsing/`, `Diagnostics/`, `Languages/` and `Scripting/` stay. `src/Pg.Syntax.LanguageServer/` is an optional reference host.

**Milestones.** The labels are from when this tree was planned for v1 (Status); v2 is not scheduled, so they give only the order of the work.
- **M0:**
  - green/red infrastructure;
  - the generator emitting both layers, `WithSlots`, `Update`/`With*`, factories, slot validators [fix], visitors, walker, rewriter and `SlotInfo`;
  - the kind manifest ranges and `Shipped.txt`, with the closed-category shape check [fix];
  - the `StackGuard` and `SourceText`/`TextWindow` skeletons;
  - a C# 15 smoke test of a closed base with an open same-assembly seam derived from another assembly.
- **M1:**
  - `TextWindow` lexing with `NeedMore`;
  - `TokenWindow` with bracket-stack recording and the trailing-scan look-ahead record [fix];
  - the trivia scanner and split rules;
  - `TokenBuilder` tiers and caches; green tokens and trivia;
  - characters per token, measured per corpus [fix];
  - gates: windowed ≡ eager lexing; token-level round trip.
- **M2:**
  - the vertical slice built as green/red trees;
  - `StatementParseInfo` (look-ahead record, options fingerprint), location-based ownership of lexer diagnostics, the diagnostics view, `IsVerified` and the lazily reparsed diagnostics of edited trees [fix];
  - `WithChangedText` with the parity gate; `Verify`/`Reparse`;
  - the editing APIs with slot validators and `TriviaTransfer`, `WithTriviaFrom`/`Without*Trivia`, annotations, tracking (`GetCurrentNodes`), `SyntaxEditor` and `GetChanges` [fix];
  - the Finalize pipeline: `NeedsParentheses` for the slice, the separator and must-not-separate tables, re-lex fix-ups, reparse verification, `IsFinalized` [fix];
  - validated factories and the `Sql` builder for the slice;
  - `ToSql` on Finalize; `NormalizeWhitespace` with basic rules;
  - the `FactoryRebuilder`, strip-and-rebuild and oracle `nodeToString` gates [fix];
  - benchmarks re-based.

  The API review then freezes the editable public API. Its checklist [fix]:
  - public `SyntaxFactory.ParseExpression`/`ParseStatement`/`ParseTypeName` for template-based generation;
  - `SyntaxTree.FilePath` with `GetLocation`/`GetLineSpan` in document coordinates;
  - `Parenthesize`/`RemoveRedundantParentheses`;
  - `SyntaxList`/`SeparatedSyntaxList` `Add`/`Insert`/`RemoveAt`/`Replace`;
  - comment-association helpers, such as a statement's leading doc comment;
  - the lint severity model: PostgreSQL levels versus lint levels, per-rule configuration, diagnostic properties for fixes;
  - completion replacement spans and filter prefixes;
  - `ToSql` applies its options on every tree and throws on Error diagnostics unless `allowErrors`;
  - the closed-hierarchy versioning policy.
- **M3–M8:** each area adds its node metadata (NameCategory, ExprContext, MinCount, constraints, DeclaresObject, Format hints), the node-catalogue audit, `NeedsParentheses` and `Sql` builder coverage, and factory round-trip, strip-and-rebuild and incremental strata [fix]. M6 also delivers the `BodyEncoder` on the `SourceMap` and the `EmbeddedDocument` plumbing for literal edits, which core refactorings such as convert-to-dollar-quoting use [fix]. The plugin seam is the open conflict in Status.
- **M9:**
  - `ListChunked` and chunked weak red lists; the large-script latency targets are met here;
  - `SqlScript` segment-granular incremental reparse with the M9 entry state, so the latency targets also hold in the editor-default script mode [fix];
  - cache tuning;
  - the formatter engine and presets, including the script-mode rules [fix];
  - the linter: driver, Finalize-based fixes, token-anchored suppressions [fix];
  - IDE services and the LSP mapping, with per-RawStatement result caches [fix];
  - the optional reference LSP host;
  - the Roslyn baseline;
  - samples for every use case.
- **M10b:** editable embedded PL/pgSQL trees (re-encoding through the BodyEncoder), incremental embedded reparse (only while the routine-context fingerprint is unchanged), and PL/pgSQL classifier, outline and formatter hooks [fix].
- **M11:** psql meta-commands; the segment entry state gains the `\if` stack, SINGLELINE/SINGLESTEP and variable-read dependencies, and `\set` and `\if` edits join the script parity gate [fix].

---

## 22. Risks

1. **Allocation and throughput.** The green tree allocates more than the source-backed design. Mitigations: tier-0 singletons, A/B switches, token-only leaves in the node catalogue, and re-baselining at M2.
2. **Cache hit rates** may be low on comment- or literal-heavy inputs. They are measured per corpus, and the tiers are tuned.
3. **Shared-cache contention** at 32 cores could undermine the scaling target. Mitigations: local first-level tables, shared writes only on misses, and an `AppContext` switch.
4. **I1–I3 fragility.** Any parser state that survives a clean boundary silently breaks incremental parity, statement reuse and `Reparse`. Mitigations: the standalone-vs-in-context gate from M2 on, and differential fuzzing.
5. **L2 completeness.** An unknown flex look-ahead across `;`, or a trailing-trivia dependency beyond two characters, would break G3. Mitigation: dedicated relex fuzz at random boundaries.
6. **Unbalanced brackets** make incremental parsing O(text after the bracket) until the bracket closes, which is noticeable while typing in large files. Mitigations: benchmark it for time and memory [fix]; bracket-summary monoids later if needed.
7. **Huge single statements** reparse in O(statement) per keystroke, because sub-statement reuse is deferred.
8. **Diagnostics of edited trees cost a reparse** [fix]: the first access to an edited tree's `Diagnostics` runs an incremental `Reparse()`, and Finalize reparses edited statements. Mitigations: the blender's reuse, the cached result, `IsVerified` to tell which trees pay, and documentation.
9. **Printer and factory bugs** (quoting, dollar tags, the separator table, the precedence table, filter hazards) could produce invalid SQL or injection. Mitigations: property tests, exhaustive pair tests, and the oracle `nodeToString` stratum against common-mode errors.
10. **`Minimal` quoting** assumes UTF-8 and context-free name acceptance; it is opt-in and checked by Finalize's reparse.
11. **Large-stack hops** run user callbacks on other threads; on thread-less platforms they throw. Mitigation: iterative alternatives.
12. **Chunked lists** and chunked weak red lists add indexing complexity. Mitigations: the whole suite at threshold 8, and the narrow slot abstraction.
13. **The plugin seam** (`ExtensionSyntaxNode`, `EmbeddedSyntaxBuilder`, kind blocks) becomes public API, and the generic green node is slower than generated core greens. It also conflicts with the PL design's separate embedded trees (Status: open conflict).
14. **Owned token strings** duplicate large literals such as multi-MB function bodies (2× memory, LOH).
15. **Annotations** stored in a `ConditionalWeakTable` have performance cliffs under heavy `TrackNodes` use.
16. **Windowed and rope-backed lexing** must equal eager lexing exactly; `NeedMore` restarts are a new bug surface. Mitigation: the chunk-size-3 gate.
17. **The large generated API surface** (factories, `With*` and `Update` for about a thousand node kinds) costs assembly size and IntelliSense noise; it is validated under trimming and AOT.
18. **C# 15 closed classes, unions and a two-layer incremental generator** carry compiler and tooling maturity risk. Snapshot and incrementality tests are pinned to the SDK compiler.

---

## 23. Option: one parser, two tree outputs

**Provenance.** The user asked whether two parsers could be had cheaply, one without per-token allocations and one with a Roslyn-style two-layer tree. Claude proposed one parser with two tree outputs (P). The user adopted it ("Yes, both public", 2026-10-02) and, when switching v1 back to the source-backed tree, moved it here as a v2 option ([decisions.md](../planning/decisions.md), superseded decisions). It is an option, not a decision. §23.1, §23.3 and §24 follow the plan's text from that time, and §23.2 relates it to the rest of this design and to v1. That text's schedule (both outputs built end to end in M2, the justification checkpoint at the end of M2, published numbers in M9) is superseded, because v2 is not scheduled.

### 23.1 Architecture

- **The parser writes a pooled post-order arena**: the token table (`TokenData`, 1:1 with core tokens) plus node records in post-order.
  - A node record holds the kind, a slot range into a child-reference array with exactly SlotCount slots (absent optional slots as None), the first and last token, the parent (set when the parent finishes) and flags.
  - Children finish before their parents, so left-recursive constructs need no "precede" trick.
  - Nothing is allocated per token or per node. Diagnostics carry PostgreSQL-time ordering keys.
  - The arena's internals are the source-backed design, which v1 implements ([syntax-tree.md](syntax-tree.md)); the original text called it "the earlier source-backed design, still valid for the arena".
- **Output A, the fast read-only tree** (working title `FastSyntaxTree`; public; maximum throughput):
  - the arena plus generated `readonly struct` views per node kind (`BetweenExpressionView`), with the same property names as the editable classes;
  - trivia comes lazily from the text gaps, and the position tables are built lazily;
  - pattern matching switches on `Kind`;
  - for validation, analysis and linting at scale.
- **Output B, the editable tree** (working title `SyntaxTree`; public; Roslyn-style two layers, §4–§15):
  - a generated converter turns the arena into green nodes in one linear, iterative post-order pass, with the token and trivia deduplication caches (§5.4); red nodes are created lazily (§8);
  - SyntaxFactory, `With*`/`Update`, `ReplaceNode`/`InsertNodes`/`RemoveNode`, rewriters, annotations, `NormalizeWhitespace`, the closed category classes and the `[Union] SyntaxNodeOrToken`;
  - available as `SyntaxTree.Parse(...)` or as `fast.ToEditable()`, which can convert lazily, per statement;
  - incremental reparse runs the fast path on the changed statements only and converts just those.
- **One node model, many outputs.** The partial-property node declarations feed the generator, which emits the arena slot schemas, the struct views, the green and red classes, the factory, the converter, and the visitors, walkers and rewriter.
- **Equivalence tests.** For every corpus input, `ToEditable()` is equivalent to the fast tree (the same kinds, slots, tokens, trivia and diagnostics), and both round-trip exactly.

### 23.2 Relation to this design and to v1

- **Pipeline.** §3–§6 build greens directly while parsing (the `TokenBuilder` at Eat and Skip) and keep `TokenData` transient (§5.1). Under this option the parser writes the arena, the fast tree keeps it, and the greens come from the converter, which then hosts the token building of §5.4. The statement blender (§10) keeps its statement granularity: it parses the dirty runs into an arena and converts just those. Which pipeline a v2 would use is open.
- **v1.** v1's public tree is source-backed and read-only, with node classes rather than struct views. Its storage corresponds to the arena, and its node classes have the shape of a red layer (v2-readiness). If a v2 adopts this option, it decides which public type each output becomes; v1's `SyntaxTree` and its public API stay intact (Status).

### 23.3 Cost estimate [measure]

- The lexer, the parser and all compatibility logic are shared.
- The extra work is the arena, the views and the converter, mostly generated: about 10–15 % of the project.
- The editable path pays one extra linear pass: about 10–20 %.
- Throughput estimates from the same proposal: the fast parse at least 1× PostgreSQL's `raw_parser`; the editable tree within 2–3× of the fast one. Measurements replace them (§24.5).

---

## 24. Choosing a tree: boundaries, use cases, documentation and benchmark criteria

**Provenance.** The user required (U, 2026-10-02): "We'd need to cut clear boundaries and use cases and provide good documentation on when to use which one", and "good benchmarks (including allocations) to justify the two APIs". The decision log keeps the first as "clear boundaries and documentation if two tree APIs ever exist (now part of the v2 document)" and the second as "benchmarks that report allocations as well as speed". That requirement holds whenever two tree APIs exist. The rule, the table, the default, the documentation plan and the 2×/⅕ criteria below are Claude's proposals (P), written for the option of §23 to meet it.

### 24.1 The boundary rule: inspect or change?

- **The fast tree is an immutable snapshot for inspecting and reporting.** It answers "what is in this SQL?" and can compute `TextChange`s from spans. It never creates or modifies nodes.
- **The editable tree is for creating, changing and maintaining SQL over time**: the factory, rewriting, formatting, incremental editing, annotations.
- **Conversion is one-way**: `fast.ToEditable()`, lazily, per statement. The way back is printing the text and reparsing.
- **No implicit conversions and no mixing**: views and nodes are distinct types in distinct namespaces.
- **The same guarantees**: both trees produce identical diagnostics, the PostgreSQL-equivalent `FirstError` and the round-trip guarantee.

### 24.2 Use cases

| Use case | Tree | Why |
|---|---|---|
| Syntax validation (CI, migrations), first-error checks | Fast | throughput, no allocations per token |
| Analysis: referenced tables/columns, statement type, read/write routing, lineage, audits | Fast | read-only hot path |
| Query-log fingerprinting/normalization; tokenization/highlighting; statement splitting | Fast | token-level, high volume |
| Linters (report diagnostics; simple fixes as span `TextChange`s) | Fast | read-only walkers |
| Formatters (whitespace/comment rewriting, `NormalizeWhitespace`) | Editable | trivia editing |
| Refactorings and structural code fixes (rename, extract CTE, rewrite joins) | Editable | rewriters, annotations |
| SQL generation from typed nodes | Editable | SyntaxFactory |
| IDE/LSP: long-lived documents, incremental reparse | Editable | structural sharing, incremental reuse |
| Hot-path middleware edits (inject a LIMIT or tenant filter, a few local replacements) | Fast + `TextChange`s | no tree build |
| The same with structural composition | Editable | correctness over speed |

### 24.3 Default recommendation

- Start with the editable tree (the richest: idiomatic classes with exhaustive pattern matching), unless the workload is high-volume, or read-only on a hot path; then use the fast tree.
- The names are working titles. The original text had them decided at the API review that closes M2. v1 has since given the name `SyntaxTree` to its read-only tree, so a v2 would choose names that keep v1's API intact.

### 24.4 Documentation plan

- `docs/choosing-a-tree.md`: a decision flowchart, the use-case table, a capability matrix, a performance comparison from the benchmarks (§24.5), conversion rules and pitfalls.
- The same task implemented with both trees side by side, for example "list referenced tables" and "add a LIMIT".
- XML doc `<remarks>` on every `Parse*` entry point saying when to use it, with a `<seealso>` to the other tree.
- A README section, "Which tree do I need?".
- A `samples/` project with one sample per use-case row.

### 24.5 Benchmark justification criteria

- **Variants**, run on the same inputs and tasks: the fast tree; the editable tree parsed directly; the fast tree followed by `ToEditable()`; StopAtFirstError.
- **Measurements**, as in v1's suite (plan: Verification 6):
  - `MemoryDiagnoser`: allocated bytes per operation and Gen0/1/2 collections;
  - custom columns: MB/s, statements/s, ns/token, B/token, B/node;
  - retained heap per KB of SQL, from a harness that keeps N trees alive and compares heap sizes after forced collections, in three variants: the fast tree, the editable tree with green nodes only, and the editable tree with all red nodes materialized;
  - Workstation and Server GC; JIT and Native AOT; cold start (the first parse, JIT included).
- **Tasks:**
  - parse only;
  - parse plus full traversal (struct views versus red nodes); a trivia scan (formatter-like);
  - end-to-end tasks: validate, extract referenced tables, fingerprint, a linter rule set;
  - editable-only workloads: a single-character edit (incremental versus full reparse), `ReplaceNode`/rewriter passes, `NormalizeWhitespace`, SyntaxFactory construction of N statements, `ToFullString()`;
  - parallel parsing on all cores, to show GC pressure.
- **Corpora:** short OLTP statements of about 100 bytes (the middleware hot path); regress, per statement and whole; TPC-H/TPC-DS (kept out of the repository until their EULA is checked); a DDL-heavy pg_dump; a generated 10 MB script; pathological inputs (deep nesting, 10 MB literals).
- **Baselines:** PostgreSQL's `raw_parser` via `pgo_bench` on identical batches; v1's recorded numbers (Status); optionally other .NET PostgreSQL parsers, such as libpg_query wrappers.
- **Allocation budgets as unit tests**, since allocations are deterministic (`GC.GetAllocatedBytesForCurrentThread()`): the fast parse allocates O(1) objects per parse, independent of the token count (output arrays only); the editable parse stays under a B/token budget.
- **Justification checkpoint.** Two public tree APIs are justified only if, on parse-plus-analysis workloads, the fast tree is at least **2× faster** and allocates at most **⅕ of the editable tree's bytes**, with **lower retained memory**.
  - Otherwise the split stays internal: the fast tree does not become public, the arena remains the parser's intermediate, and the documentation changes accordingly.
  - The measured numbers are published in `docs/choosing-a-tree.md` and the README, with the machine specification and the reproduction command (`dotnet run -c Release --project benchmarks/… -- --filter …`).
  - The original plan ran the checkpoint at the end of M2, when both outputs were to be built for v1. As a v2 option it runs once both outputs exist end to end, before their public API is frozen.

---

## Review items

Every item of the review(s), verbatim, with the place it is applied.

### Review [04-review-api-usecases](../planning/workflows/editable-tree-design/agents/04-review-api-usecases.md)

**Verdict:** Not ready to freeze at the M2 API review. The parsing and incremental core holds up for IDE reparse: clean boundaries, per-statement parse info and the trust rule. The editing and SQL-generation contract does not. There are two critical gaps. (1) Nothing forces a finalize step between a tree edit and text. Lint fixes, code actions and renames all turn into text through GetChanges on the exact ToFullString, so zero-width elastic gaps fuse tokens or turn code into comments. (2) The design claims G7 for exact-tier factories and for edits, but checks structure nowhere: not precedence, b_expr/c_expr slots, bare labels, cross-slot requirements or the gram.y action checks. ToSql only verifies lexing. There are seven major issues: indirection treated as precedence; builder literals and names that change type or meaning; replace APIs that drop comments; path-copy edits with no slot validation; formatter constraints that miss N'', case folding and psql script mode; closed-hierarchy versioning against a [19.0, 20.0) plugin range; and no incremental reparse in the default editor mode until M11. Most fixes are additive and fit M2: a generated NeedsParentheses table and slot validators, one mandatory Finalize pipeline modeled on Roslyn's CodeAction cleanup, typed builder descriptors with ruleutils-style literal labels, and a written versioning policy.

#### ER1-D1 · critical

- **Issue:** Edits reach text without a required finalize step. §4.6/§12.1: factory and builder tokens carry zero-width elastic markers. ToFullString, ToString and GetText are exact. Only ToSql resolves elastic gaps, applies NeedsSeparator and re-lexes for _LA/UESCAPE hazards; SyntaxEditor.GetChangedRoot(ensureLexicalSafety: true) re-lexes too, but it is optional. The documented consumer paths skip both: §13.3 says 'a fix is a tree edit, converted to minimal TextChanges by GetChanges'; §14 sends codeAction and rename through GetChanges; and the generated With{Flag}, Insert\*, InsertTrivia\* and RemoveNode(KeepNoTrivia) all synthesize or delete gaps. GetChanges diffs the exact text, so synthesized tokens fuse, comments swallow code and filter hazards ship unfixed. Roslyn avoids this: CodeAction_Cleanup.cs:56-72 formats elastic trivia and runs the Simplifier before it computes document changes.
- **Counterexample:** 1) SELECT a FROM t + InsertNodesAfter(a, Sql.Col("b").As("c")) produces the GetChanges text 'SELECT a,bASc FROM t'. That is valid SQL selecting column basc. 2) A fix replaces 'a - b' with Sql.Col("a").Sub(Sql.Lit(-1)); the tokens a,-,-,1 print as 'a--1'. The rest of the line becomes a comment, e.g. 'WHERE x = a--1 AND tenant_id = 5' drops the tenant filter. The same happens with $"... WHERE {expr} AND ..." via expr.ToString(). 3) The lint fix between.WithIsNegated(true) produces 'x NOTBETWEEN a AND b'. 4) A lint fix that changes the column type in 'CREATE TABLE t (format text)' to json yields 'format json'. FORMAT followed by JSON becomes FORMAT_LA, and the result is a syntax error that only ToSql's re-lex would have fixed. 5) InsertTriviaBefore(selectToken, LineComment("-- TODO")) without an EOL comments out the statement.
- **Fix:** Add one public Finalize/CleanupForApply(root, options) step. It runs, in order: slot validation; structural checks (see the next two defects); formatter rules on elastic and synthesized gaps only; the hard constraints, including an EOL after '--'; the separator table; and a re-lex of edited regions with _LA/UESCAPE fix-ups. Make it mandatory in LintDriver fixes and FixAll, code actions, RenameLocal and the BodyEncoder HostUpdate. Turn it on by default in SyntaxEditor.GetChangedRoot. GetChanges should throw, or finalize implicitly, when the new tree still has an unresolved elastic boundary that NeedsSeparator flags. Builder output should use width-1 elastic spaces (Roslyn's ElasticSpace) between word-like tokens, or return a SqlFragment whose ToString() is ToSql(); DebuggerDisplay should use ToSql. Gate: apply every fix and refactoring test to the text via GetChanges and reparse. The result must have no new diagnostics and be Semantic-equal to the edited tree.
- **Applied:** via EF-A9, §2 (G7), §11.2, §11.5, §11.7, §12.5, §12.6, §13.3, §14, §15.3, §20.10. A `SqlFragment` result and a `ToSql`-based DebuggerDisplay were rejected as EF-R6 and EF-R7; of "throw or finalize implicitly", `GetChanges` throws (EF-R8).

#### ER1-D2 · critical

- **Issue:** G7 promises that SQL built through SyntaxFactory, Sql or edits 'reparses without diagnostics into a Semantic-equivalent tree'. Nothing enforces structure. The exact tier is 'validation only' (§12.4): token kinds, required slots, slot node types, MinCount, separators and NameCategory. ToSql verification is lexical (§12.6). Nothing checks precedence or associativity, ExprContext (b_expr/c_expr) slots, bare-label validity (which depends on the preceding expression: 'SELECT 1+2 at FROM t' errors), conditional requiredness, or the 96 gram.y action checks. ReplaceNode into parsed templates and RemoveNode have the same hole. The FactoryRebuilder gate rebuilds parsed trees, which already contain every needed parenthesis and pass every check, so no gate can detect any of this.
- **Counterexample:** 1) SyntaxFactory.BinaryExpression(Multiply, x, BinaryExpression(Add, b, c)).ToSql() gives 'x \* b + c', which reparses as (x\*b)+c. 2) Template 'SELECT \* FROM t WHERE x = $1' with ReplaceNode($1, Sql.Or(a, b)) gives 'WHERE x = a OR b', i.e. (x = a) OR b. 3) A column DEFAULT (a b_expr slot) holding NOT b gives 'DEFAULT NOT b', a syntax error. 4) TargetElement(1 + 2, bare label at) gives 'SELECT 1 + 2 at FROM t', a syntax error. 5) RemoveNode(orderBy) on '... ORDER BY a FETCH FIRST 1 ROW WITH TIES' raises 'WITH TIES cannot be specified without ORDER BY clause' (gram.y 17967, 19466). RemoveNode(joinQual) on 'a JOIN b ON p' gives 'a JOIN b', a syntax error, which contradicts §11.4's claim that removal always leaves grammatical text.
- **Fix:** Generate NeedsParentheses(parentSlot, child) from gram.y: precedence, associativity and %nonassoc; ExprContext; the indirection-operand rules from the next defect; and the bare-label 'ends in an operand at the keyword's level' rule. The exact-tier factory throws an ArgumentException naming the required ParenthesizedExpression, or offers an auto-parenthesizing mode. Edits auto-parenthesize with a removable annotation, like Roslyn's Parenthesize() plus Simplifier.Annotation, or throw. Model conditional requiredness as separate node types (QualifiedJoin, NaturalJoin, CrossJoin) or as SlotInfo constraints. Run the parser's gram.y action-check implementations over greens in the factories and in Finalize. Restate G7 as holding after Finalize. Add a strip-and-rebuild gate stratum: rebuild every corpus expression with all ParenthesizedExpressions removed, auto-parenthesize, and compare the parenthesis-agnostic oracle nodeToString. Add a random-edit stratum through Finalize.
- **Applied:** via EF-A10 (with EF-A9's Finalize), §2 (G7), §11.4, §12.4, §12.5, §12.6, §12.7, §17, §20.6. Running gram.y action checks over greens was rejected as EF-R9 (Finalize's reparse runs the real checks), and an auto-parenthesizing exact tier as EF-R10 (exact-tier factories throw).

#### ER1-D3 · major

- **Issue:** The Parenthesizer models indirection ('[ ]', '.') as precedence levels ('[ ] \< ( ) \< TYPECAST \< .', plus 'CExpr slot: child not primary'). In gram.y, subscripts and field selection are not operators. Indirection attaches only to columnref (where '.name' merges into the qualified name), PARAM, '(' a_expr ')' and select_with_parens (gram.y 15880-15952, 17315-17366). A Typename absorbs any following '[ ]' or '[Iconst]' (opt_array_bounds, 14854-14861). Function calls, constants, ARRAY[...], CASE, ROW and typecasts are all 'primary', or rank higher than '[', so they are never parenthesized.
- **Counterexample:** FieldAccess(Col("c"), "f") prints 'c.f', which is ColumnRef(c,f) (table c, column f) instead of '(c).f'. ruleutils.c 9685-9688 says 'it would be WRONG to not parenthesize a Var argument'. Subscript(Cast(x, text[]), 1) prints 'x::text[][1]', which silently becomes a cast to text[][1] with no subscript. FieldAccess(Cast(x, comp), "f") prints 'x::comp.f', a cast to type comp.f. Subscript(Call(f, x), 1) prints 'f(x)[1]'; 'ARRAY[1,2][1]' and 'ROW(1,2).f' fail the same way, all with syntax errors.
- **Fix:** Add a separate IndirectionOperand rule. Leave unparenthesized only PARAM, ParenthesizedExpression, a scalar subquery, and a ColumnRef followed by a subscript. Parenthesize everything else, and always parenthesize a ColumnRef before '.field' or '.\*'. Add an 'indirection operand' slot role crossed with every expression form to the builder fuzz, compared against the oracle.
- **Applied:** via EF-A11, §12.5, §20.7.

#### ER1-D4 · major

- **Issue:** The Sql builder maps C# values and names to SQL that has a different type or meaning. §12.3 prints a long that fits int32 as ICONST (int4) and a double as its shortest round-trip text with no cast. Names go through quote_identifier, and ORDER BY/GROUP BY items print verbatim. ruleutils get_const_expr (11552-11637) labels such constants for exactly this reason. make_const (parse_node.c 380-413) types unlabeled numbers as int4, int8 or numeric.
- **Counterexample:** Sql.Lit(7.0).Div(Sql.Lit(2.0)) prints '7 / 2', which is integer division and returns 3. Sql.Lit(0.1) is numeric, not float8. Sql.Lit(2_000_000_000L).Add(Sql.Lit(2_000_000_000L)) fails with 'integer out of range'. Sql.Call("coalesce", a, b) prints '"coalesce"(a, b)', and the function does not exist; greatest, least and nullif behave the same. Sql.Type("integer") prints '"integer"', and the type does not exist. Sql.Type("char") prints '"char"', the internal 1-byte type, not character(1). .OrderBy(Sql.Lit(1)) sorts by output column 1, and .OrderBy(Sql.Lit("x")) fails with 'non-integer constant in ORDER BY' (parse_clause.c 2116-2150). .GroupBy(Sql.Call("cube", x)) becomes a CUBE grouping set (gram.y 13756-13789; ruleutils.c 6587-6591 adds parentheses to prevent this). OrderBy(Col("a")) binds to an output alias a under the SQL92 rule. A one-element Sql.Row(x) prints '(x)', so 'UPDATE t SET (a) = (1)' fails.
- **Fix:** Port get_const_expr's labeling: emit an unlabeled literal only when it has the C# type, otherwise add a cast (7::double precision, 5::bigint, 1::numeric). Sql.Call rejects col_name and reserved keywords that have dedicated syntax and points to dedicated builders (Coalesce, Greatest, Least, NullIf, Extract, Trim, ...). Sql.Type takes a typed descriptor (SqlType.Integer, VarChar(n), TimestampTz, Named(schema, name)) and never quotes SQL-standard type keywords. For ORDER BY, GROUP BY and DISTINCT ON items: label constants, parenthesize non-ColumnRef GROUP BY expressions, and table-qualify bare names that collide with output aliases. Row() emits ROW(...) when it has fewer than 2 elements. Add a gate that checks pg_typeof of literal builders on the oracle server.
- **Applied:** via EF-A12, §12.3, §12.5, §20.7. DISTINCT ON, named in this fix but not in EF-A12, was added to §12.5 with ORDER BY and GROUP BY.

#### ER1-D5 · major

- **Issue:** The replace APIs drop the exterior trivia, including comments, of the node they replace, and Roslyn's trivia-transfer helpers are missing. ReplaceNode, ReplaceToken, With\* and Update follow Roslyn semantics: the replacement's trivia wins. Builder and factory nodes carry only elastic trivia, so the leading and trailing comments and line breaks of the replaced node vanish. KeepComments exists only for RemoveNode; WithTriviaFrom, WithoutTrivia and GetCurrentNodes are absent from §11.2; G9's comment guarantee covers only the formatter.
- **Counterexample:** 'WHERE x = NULL -- legacy check, see #123\\n  AND y > 0'. The lint fix 'use IS NULL' calls ReplaceNode(eq, Sql.Col("x").IsNull()). The comment and newline live in the trailing trivia of NULL, so after finalize the text is 'WHERE x IS NULL AND y > 0' and the comment is silently deleted. Likewise 'SELECT a /\* keep \*/ FROM t' with ReplaceNode(a, Sql.Col("b")) loses '/\* keep \*/'.
- **Fix:** Add WithTriviaFrom, WithoutTrivia, WithoutLeadingTrivia/WithoutTrailingTrivia and GetCurrentNodes. Give ReplaceNode, ReplaceToken and SyntaxEditor.Replace a TriviaTransfer option, defaulting to KeepExterior when the replacement's edge trivia is elastic-only. Gate: for every fix and refactoring test, the multiset of comments outside the replaced spans is unchanged.
- **Applied:** via EF-A13, §11.2, §11.5, §20.10.

#### ER1-D6 · major

- **Issue:** Path-copying edits bypass slot validation. Replace, Insert and Remove rebuild through the untyped WithSlots(ReadOnlySpan\<GreenNode?>); only the generated Update and the factories validate. Wrong node categories, wrong token kinds, NameCategory violations and list-position constraints are accepted. The failure shows up later, as an InvalidCastException in a typed property getter (including inside library walkers, which breaks G5) or as unparseable text. Roslyn's rewriter-based replacer fails at the call through its cast.
- **Counterexample:** root.ReplaceNode(someExpression, someSelectStatement) puts a statement green in an expression slot, and parent.Right throws later. ReplaceToken(tableAliasToken /\*ColId\*/, the 'select' token from 'SELECT 1 AS select') gives 'FROM t AS select', a syntax error; ToSql's lexical re-lex passes because SELECT re-lexes as SELECT. Inserting a RawStatement without ';' before another statement gives 'SELECT 1 SELECT 2'.
- **Fix:** Generate per-slot validators from SlotInfo: node category, token kinds, NameCategory, MinCount, and 'a statement without ;' only last. Run them on every changed slot during path copying, which costs O(changed slots), and throw an ArgumentException at the edit call. Add a ReplaceToken overload that re-quotes for the target slot: Identifier(token.ValueText, targetCategory).
- **Applied:** via EF-A14, §11.2, §11.3, §11.4, §12.4, §17, §20.10.

#### ER1-D7 · major

- **Issue:** The formatter and NormalizeWhitespace hard constraints (§13.2) miss real lexical and psql hazards. (a) A 'must not separate' pair: N'...' lexes as NCHAR (a 1-char token via yyless(1)) followed by SCONST (scan.l 515-539); the regress corpus has no N'' literal, so the G9 gates never exercise it. (b) Case mapping: IdentifierCase.Lower must fold ASCII only, as downcase_identifier does in UTF-8 (scansup.c); KeywordCase must be ordinal. (c) psql script mode, the editor default: meta-command arguments run to the end of the line, COPY FROM STDIN data is verbatim, and ':name', ':'name'' and ':"name"' are interpolated (psqlscan.l 717-771). (d) G9's Semantic check conflicts with FormatEmbeddedBodies, which changes the literal's value. (e) '-- pglint-disable-line' suppressions move to other lines under reflow.
- **Counterexample:** (a) N'abc' with a gap becomes "N 'abc'": IDENT n plus a string, a typed literal of type n that fails with 'type n does not exist'. (b) ToLowerInvariant turns ÄRGER (value Ärger) into ärger, a different column. With culture-sensitive ToUpper() under tr-TR, limit becomes LİMİT, which is not a keyword: 'FROM t LİMİT 5' becomes an alias plus a syntax error. (c) Joining '\\set x 1' with the next line feeds 'SELECT ...' to \\set as arguments. 'a[1: n]' compacted to 'a[1:n]' is replaced by psql when n is set. (d) A plpgsql body reformatted under FormatEmbeddedBodies is not Semantic-equivalent, and a PL/Python body loses meaning.
- **Fix:** Add a generated MustNotSeparate table, starting with the NCHAR token from xnstart plus its string. Use ordinal ASCII-only case mapping and add a gate stratum with tr-TR culture and non-ASCII uppercase identifiers. Add script-mode rules: meta-command lines and COPY data are opaque, a line break is forced after a meta-command, and ':' followed by an identifier or quote needs a separator. Restate G9 as comparing embedded trees, and allow body formatting only through a plugin formatter. Anchor line suppressions to tokens.
- **Applied:** via EF-A15, §2 (G9), §4.5, §13.2, §13.3, §20.11.

#### ER1-D8 · major

- **Issue:** Closed hierarchies turn every added node type into a runtime break for compiled consumers, while plugins accept any 19.x core. C# closed types record their derived types in metadata (IsClosedTypeAttribute.DerivedTypes; ERR_ClosedBadDerivedTypesProperty, ErrorCode.cs 2507). Consumers write exhaustive switches without '_'. The plan pins providers to [19.0, 20.0). After 1.0, any node-catalogue fix or node split that adds a subtype to a closed category means old binaries throw SwitchExpressionException from switch expressions, and switch statements silently skip the node: linters miss findings and rewriters lose handling.
- **Counterexample:** The PL/pgSQL plugin, built against core 19.0, contains 'expr switch { ..., ExtensionSyntaxNode e => ... }' over core ExpressionSyntax for embedded SQL fragments. Core 19.2 splits a node to satisfy the node-catalogue rule. The plugin passes the version check and then throws inside the host on the first such fragment.
- **Fix:** Write the policy down: closed categories and their DerivedTypes are frozen per library major, which is aligned with the PostgreSQL major. Additive fixes use new optional slots plus new factory overloads, never new subtypes. Configure package validation/ApiCompat to flag new derived types of closed classes. Either pin plugins to a minor, or record a 'syntax shape version' in the core that is checked at plugin registration. Document that libraries use visitors (DefaultVisit) or '_' arms.
- **Applied:** via EF-A16, §8.1, §17, §21 (M2 checklist). Pinning plugins to a minor or checking a syntax shape version was rejected as EF-R11 (not needed under the per-major freeze); the generator's check against the shipped manifest takes the place of the suggested ApiCompat rule.

#### ER1-D9 · major

- **Issue:** The IDE's default mode has no incremental reparse until M11. §14 makes psql script mode the default for .sql editors, and M9 ships the LSP host and claims the keystroke targets are 'met at M9'. But §10.1 returns Parse(newText) whenever Mode is not Default, and segment-level reuse is deferred to M11 (§10.5).
- **Counterexample:** A 10 MB migration script in the M9 reference LSP host: every keystroke re-runs the psql splitter (about 30 ms at 300 MB/s) and a full parse (about 200 ms at 50 MB/s), against a p50 target of 0.5 ms.
- **Fix:** Move segment-granular reuse to M9. Resume the psql splitter at the last segment boundary before the change whose psql state is normal, reuse segment trees whose sent buffer and entry state are unchanged, and call WithChangedText inside the edited segment. Alternatively, make the M9 host default to Default mode until M11 and state the latency targets per mode.
- **Applied:** via EF-A7, §10.5, §14, §19, §21 (M9). Making Default mode the editor default until M11 was rejected as EF-R4 (segment reuse moves into M9 instead).

#### ER1-D10 · minor

- **Issue:** The NeedsSeparator rule list (§12.6) is incomplete, and its kind-based representative texts miss text-dependent fusions. Hazard detection is also keyed on token pairs rather than on what the grammar accepts in each slot.
- **Counterexample:** 1) SELECT "a" "b" (a quoted bare alias) compacts to '"a""b"', one identifier a"b (xddouble, scan.l 794); rule 5 covers only '. 2) In 'a - -- note\\n b', closing the gap gives '--- note': the comment rule beats the operator rule and the '-' disappears. '@-' followed by a '--' comment becomes '@' (operator cut, scan.l 868-881). 3) FCONST '1.' followed by IDENT 'e5' (SELECT 1. e5) becomes '1.e5' = 100000. 4) In script mode, ':' followed by a name is interpolated by psql. 5) 'WITH ordinality AS (...)' is listed as a hazard but is valid through 'with_clause: WITH_LA cte_list' (gram.y 13285-13301), so the verifier rewrites valid SQL, while 'CREATE TABLE t (format json)' is a real hazard.
- **Fix:** Key the table by the last-character class of the left lexeme and the first-two-character class of the right lexeme, with comments counted as lexemes. Add '"'+'"' and 'operator ending in -' + '--'. Generate representatives per character class, not per kind. Derive _LA hazards from per-slot acceptance of the filtered kind.
- **Applied:** via EF-A18 (EF-A15 for the psql `:` rule), §12.2, §12.6, §20.9.

#### ER1-D11 · minor

- **Issue:** Identifier(name, category) under PostgresCompatible ignores the category (§12.2), and there is no RoleId category. Bare-label sites therefore get an unquoted AS_LABEL keyword that the node factory itself rejects. RoleId positions reject public (gram.y 17857-17862).
- **Counterexample:** FactoryRebuilder on 'SELECT 1 "year"': Identifier("year", BareColLabel) returns a bare 'year', the factory throws, and the gate crashes. RenameLocal of output alias x to year in 'SELECT a x FROM t ORDER BY x' gives 'SELECT a year ...', a syntax error. 'CREATE ROLE "public"' fails at parse time even when quoted.
- **Fix:** Define PostgresCompatible as quote_identifier plus any quoting the category requires. Add RoleId, which throws for public and none. Document qualification-dependent categories, e.g. the first part of func_name is ColId.
- **Applied:** via EF-A18, §1 (#12), §12.2, §20.8.

#### ER1-D12 · minor

- **Issue:** BodyEncoder gaps (§15.3). First, the claim 'replacing one string constant with another never changes base_yylex classification' is false: UESCAPE is consumed only after USCONST/UIDENT (parser.c 253-319). Second, the E'' hazard list misses the zero-digit '\\x' unit (xeescape). Third, U& escapes can span continuation gaps, because str_udeescape runs on the concatenated value. Fourth, B' values containing U+0000 or lone surrogates cannot be represented, yet are reported as an 'internal error'. Isolated-token verification cannot see the first problem.
- **Counterexample:** A U& body with "UESCAPE '!'" under the Dollar policy, or the dollar fallback, gives "$f$...$f$ UESCAPE '!'", a syntax error, because the clause stays in the trailing trivia. In E'\\xg' (decoded 'xg'), inserting '1' at decoded position 1 gives raw '\\x1g' = U+0001 followed by g. U&'\\00'\\n'61' decodes to 'a', so its units are not contiguous raw ranges.
- **Fix:** Encode the token and its clause as one unit, dropping or keeping the clause by output style. Verify by re-lexing the host context: previous token, literal, clause, next token. Add the '\\x' + hex-digit hazard. Allow multi-range units for U&. Validate B' up front with an ArgumentException.
- **Applied:** via EF-A18, §15.2, §15.3, §20.8.

#### ER1-D13 · minor

- **Issue:** GetChanges trims each change to the common character prefix and suffix in UTF-16 (§11.7), which can split surrogate pairs or a CR from its LF. LSP position conversion then clamps to the start of the pair (§9), so the client applies a corrupt edit.
- **Counterexample:** Changing the literal '😀' to '😁' shares the high surrogate. The TextChange replaces only the low surrogate. In UTF-8 or UTF-32 position encoding the range clamps, and the client inserts a lone surrogate or duplicates the character.
- **Fix:** Snap trimmed boundaries to code-point boundaries and never between CR and LF. Gate with non-BMP edits under all three PositionEncodings.
- **Applied:** via EF-A18, §11.7, §20.10, §20.13.

#### ER1-D14 · minor

- **Issue:** Two statement-blender edge cases (§10.1). First, a change that lies only inside EOF's leading trivia, more than two characters after the last statement, yields an empty dirty set, so EOF and TailParseInfo are never re-lexed. Second, multiple change ranges are not collapsed; Roslyn collapses them at Blender.cs:56.
- **Counterexample:** Typing '/\*' in the middle of 100 trailing comment lines must produce 'unterminated /\* comment' and new trivia, but the old EOF is kept and G1/G3 fail. An LSP didChange with edits at the start and end of the file arrives as two ranges.
- **Fix:** Treat EOF as pseudo-statement m when computing dirtiness. Collapse change ranges before blending.
- **Applied:** via EF-A2, §10.1, §10.4, §20.4.

#### ER1-D15 · minor

- **Issue:** The embedded cache is keyed by the identity of the green body token (§15.1). Any edit in a CREATE FUNCTION statement reparses that statement and creates a new StringToken, so the PL body is fully reparsed. This contradicts 'Unchanged bodies are never reparsed' and 'identical bodies share one parse': only tier-1 tokens of at most 42 characters are deduplicated.
- **Counterexample:** Renaming a parameter in the header of a function with a 1 MB plpgsql body triggers a full plpgsql reparse on every keystroke.
- **Fix:** Add a content-keyed secondary cache (hash plus ordinal comparison of raw text, language and options), or reuse the old body token green when its raw text is unchanged during the statement reparse.
- **Applied:** via EF-A5, §10.2, §15.1. The content-keyed secondary cache was replaced by reusing the old greens of large tokens (EF-R12).

#### ER1-D16 · minor

- **Issue:** Plugin raw-kind blocks are 'assigned at registration' (§15.4), so a plugin's RawKind changes between processes and between ParseOptions with a different registration order.
- **Counterexample:** Persisted lint configuration, LSP semantic-token legends and cross-tree IsEquivalentTo all key on RawKind. The same PL/pgSQL node gets 0x8400|k in one host and 0x8800|k in another.
- **Fix:** Have plugins declare a stable language id and derive the block from it, or expose kinds as (LanguageId, LocalKind).
- **Applied:** via EF-A18, §15.4, §17. Deriving the block from the language id was rejected as EF-R13 (32 hash-derived blocks would collide).

#### ER1-D17 · minor

- **Issue:** Missing or inconsistent APIs for the five use cases.
- **Counterexample:** 1) There is no public SyntaxFactory.ParseExpression/ParseStatement/ParseTypeName for template-based generation; §7.6 uses ParseExpression only internally. 2) There is no SyntaxTree.FilePath and no GetLocation/GetLineSpan mapped to document coordinates for script segments, and GetChanges is not expressed in document coordinates; edits that overlap interpolated text should be rejected. 3) There is no Parenthesize() or RemoveRedundantParentheses(); Roslyn has ExpressionSyntaxExtensions.Parenthesize plus Simplifier.Annotation. 4) SyntaxList and SeparatedSyntaxList have no Add/Insert/RemoveAt/Replace. 5) The lint severity model mixes PostgreSQL levels (Error/Warning/Notice) with Info (PGL9999), and there is no per-rule configuration and no diagnostic properties for fixes. 6) There are no comment-association helpers, e.g. a statement's leading doc comment. 7) Completion has no replacement span or filter prefix. Expected tokens must be collected at every decision point that read the virtual EOF, because an accepted prefix such as 'SELECT a FROM t WHERE x = 1' has no Bison error state. 8) ToSql ignores its options (Comments.Strip) and Error diagnostics on verified trees, but throws on missing tokens in unverified trees.
- **Fix:** Add these to the M2 API review checklist. In particular, make ToSql consistent: apply the options for every tree, and throw on Error diagnostics unless allowErrors is passed.
- **Applied:** via EF-A18, §6.7, §10.5, §12.6, §14, §21 (M2 API-review checklist).

### Review [05-review-perf-stability-compat](../planning/workflows/editable-tree-design/agents/05-review-perf-stability-compat.md)

**Verdict:** Not ready to freeze: fix the critical defect and the seven majors before the M2 API review. The statement-granular architecture itself holds.

\*\*Confirmed sound\*\*, by read-only checks against scan.l, parser.c, gram.y, psqlscan.l and Roslyn:
- \*\*Lexical barrier:\*\* no flex rule crosses a ';'. The base_yylex look-ahead (FORMAT, NOT, NULLS, WITH, WITHOUT, UIDENT, USCONST) reads at most the ';' itself.
- \*\*Look-back:\*\* Trailing(';') reads at most 2 characters past its stop, so the r.Start-2 look-back is enough, CRLF merges included.
- \*\*Unterminated tokens:\*\* unterminated strings, quoted identifiers and dollar quotes are tokens, so they leave no clean boundary after them.
- \*\*BEGIN ATOMIC:\*\* exact. Clean boundaries are parser-level top-level ';', and a routine_body_stmt_list ';' never ends a RawStatement. An edit that opens or closes a body is reparsed until an aligned boundary.
- \*\*LR bases:\*\* 1 for the first statement and 3 after it, matching parse_toplevel/stmtmulti, whose actions contain no checks.
- \*\*LrOk:\*\* correct if 'fits' means base + MaxLrAboveBase \<= YYMAXDEPTH - 1, because Bison exhausts when the 10,000th state is pushed.
- \*\*Other facts:\*\* the 13 AS_LABEL keywords, the RoleSpec rule and the precedence table are correct.
- \*\*Concurrency:\*\* red creation, weak lists, value caches and the lossy shared caches are race-free and bounded as specified.

\*\*Refuted:\*\*
- \*\*Incremental ≡ full\*\* fails in three cases:
  - an unterminated /\* in the last ';' trailing trivia gives a stale, spurious or missing FirstError (critical);
  - edits confined to EOF trivia;
  - Reparse on edited trees, whose trivia split is not canonical.
- \*\*Trust-rule exactness\*\* fails for edited trivia.
- \*\*NOTICE equality\*\* fails under the per-statement cap.
- \*\*Embedded-cache correctness\*\* fails after signature edits.
- \*\*Script mode\*\*, the editor default, has neither the latency nor the correctness story: no incremental reparse before M11, and its planned entry state ignores psql variables and \\if.

The minor defects can be folded into M1/M2 work.

#### ER2-D1 · critical

- **Issue:** The design claims incremental ≡ full (§10.3 L2/L3, §7.2 tail info, §10.1 EOF reuse). This is false when an unterminated block comment starts in the trailing trivia of the last top-level ';'.
  - Trailing(';') absorbs that comment up to the end of the text. By §5.2 the boundary after that ';' is therefore 'clean', and it coincides with EOF's full start.
  - scan.l reports 'unterminated /\* comment' at the OUTER comment start: SET_YYLLOC appears only in the INITIAL {xcstart} rule (scan.l:443-479). scanner_yyerror quotes scanbuf+yylloc, i.e. everything from the comment start to the end of the text.
  - So the diagnostic depends on text BEFORE EOF's full start. Yet it is stored in TailParseInfo and reused whenever a new clean boundary b at end-of-text aligns with the old EOF.
  - Result: a stale, spurious or missing FirstError, which is the guarantee the whole project is built around.
  - Requester-based ownership (§7.3) has the same flaw. Library warnings raised in a ';' trailing comment (lone surrogates) are stored in the NEXT statement, with offsets before its full start. They go stale when only the previous statement is reparsed.
- **Counterexample:** (A) Spurious error.
  - Old text 'SELECT 1; /\* a SELECT 2;' (24 chars). The tail holds 42601 'unterminated /\* comment at or near "/\* a SELECT 2;"', cursor 11, offset -14 relative to EOF.
  - Insert '\*/' at 15, giving 'SELECT 1; /\* a \*/SELECT 2;'.
  - Blender: dirty={S0}. S0' ends at 17, which is \< Map(24)=26. S1' ends at b=26, a clean boundary. Unmap(26)=24 is the old EOF full start, and CleanBefore_old(EOF) holds.
  - So the old EOF and TailParseInfo are spliced in, and FirstError 42601 is reported at offset 12. Parse(new text) has no error.
  
  (B) Missing error.
  - Old text 'SELECT 1; /\* a \*/ SELECT 2; /\* b \*/ SELECT 3;' (45 chars, no diagnostics).
  - Delete the first '\*/' (offsets 15-16). The nested '/\* b \*/' now keeps the outer comment open to EOF. PostgreSQL reports 'unterminated /\* comment at or near "/\* a  SELECT 2; /\* b \*/ SELECT 3;"' at cursor 11.
  - The blender reparses only S0 (b=43, Unmap(43)=45 = old EOF full start) and reuses the old empty TailParseInfo, so FirstError = null.
- **Fix:** - Strengthen §5.2: a ';' whose trailing trivia contains an unterminated block comment is never a clean boundary (ExitClean=false). The same applies when the comment ends at a U+0000.
  - With that rule, such an old EOF is never CleanBefore_old, and a new b at such a ';' is never a splice point. The run is then reparsed through EOF.
  - Reuse the old EOF and TailParseInfo only together with a reused statement immediately before it.
  - Make diagnostic ownership location-based. Store each diagnostic in the statement (or tail) whose full span contains the text that produced it. Its key may still point past that span; §7.4 normalizes it.
  - Add both counterexamples to the §10.4 gate, plus 'insert or delete a U+0000 inside a trailing comment'.
- **Applied:** via EF-A1, §5.2, §6.4, §7.2, §7.3, §10.3, §10.4, §20.4. Location-based ownership for parser diagnostics was rejected as EF-R1 (only lexer diagnostics move), and reusing EOF only together with a reused predecessor as EF-R2 (EOF follows the clean-join rule).

#### ER2-D2 · major

- **Issue:** §10.1 builds the dirty set only from RawStatements, so EOF is never dirty. EOF's leading trivia holds the blank lines and comments after the last statement, and its trailing trivia holds the text after U+0000.
  - An edit that lies entirely in EOF's trivia, more than 2 characters past the last statement's full end, produces no dirty run. The 'new root' is then the old root, and ToFullString no longer equals the new text (G1) or Parse (G3).
  - The same gap affects Reparse() and WithChangedText on unverified trees. WithSlots dropped the root's TailParseInfo, and these paths never rebuild it, so their results are not verified. That contradicts §7.5 and §8.4.
  - Roslyn avoids this: ExtendToAffectedRange clamps the change into the tree, and FindToken returns the EOF token (Blender.cs:111-143).
- **Counterexample:** - Text: 'SELECT 1;' followed by three LFs. The first LF is the ';' trailing trivia. EOF's full start is 10, and its leading trivia is the other two LFs.
  - Type 'S' at offset 12. The dirty set is the statements meeting [10,12], which is empty.
  - The result keeps the old EOF. The typed text is missing, and so is its 'syntax error at or near "S"'.
  - Typing inside a final '-- note' line, or anywhere after a U+0000, behaves the same way.
- **Fix:** - Treat EOF as pseudo-statement m in §10.1.
  - EOF is dirty when any of these holds:
    - its full span (closed at the text end) meets [r.Start-2, r.End];
    - the root lacks TailParseInfo;
    - in an unverified tree, the last statement is untrusted.
  - Restart from the last clean boundary before EOF.
  - Add three cases to the parity gate: appending below blank lines, editing a trailing comment, and editing after U+0000.
- **Applied:** via EF-A2, §7.6, §10.1, §10.4, §20.4.

#### ER2-D3 · major

- **Issue:** Reparse(), Verify() and WithChangedText on unverified trees (§7.6, §10.1) restart a dirty run at FullStart(S_k) of the current tree. Their dirty set is 'untrusted ∪ annotated', so a trusted predecessor's ';' keeps the trailing trivia it was given against its ORIGINAL successor.
  - §5.3 Trailing(';') takes whitespace and comments, including /\* \*/, up to the first EOL or the next token.
  - If an edit gives S_k leading trivia that this rule would absorb, the 'reparsed' tree splits the gap differently from Parse(text). G3 and validator rule 7 then fail.
  - Every later incremental version inherits the non-canonical split.
  - The r.Start-2 rule covers this case only for text changes on verified trees.
- **Counterexample:** - t = Parse('SELECT 1;SELECT 2;').
  - Edit: give S1's first token the leading trivia BlockComment('/\* c \*/') + Space. The text becomes 'SELECT 1;/\* c \*/ SELECT 2;'.
  - Reparse(): dirty = {S1}, CleanBefore(1) holds, and the restart is at offset 9. Result: S1'.Leading = '/\* c \*/ ', while S0's ';' keeps Trailing = ''.
  - Parse(text): S0's ';' has Trailing = '/\* c \*/ ' and S1.Leading = ''.
  - The two trees are not structurally equal.
- **Fix:** - Whenever a dirty run starts at k > 0 in a tree that is not a fresh parse, also mark S_{k-1} dirty, unless its last token's trailing trivia ends with an EndOfLine. This is the same conservative behaviour the -2 look-back gives text edits.
  - Equivalent alternative: restart at the start of S_{k-1}'s ';' and rebuild that token.
  - Add tree-edit cases that insert or remove leading trivia at statement starts to the Reparse parity gate.
- **Applied:** via EF-A3, §4.4, §5.2, §5.3, §6.4, §7.1, §10.1, §10.2, §20.5. The recorded look-ahead and clean joins take the place of the suggested rule that also marks `S_{k-1}` dirty.

#### ER2-D4 · major

- **Issue:** The trust rule (§7.5) is decided on green kinds. Condition (b) needs the predecessor to end with a present ';', with a bracket stack that is 'simulated only over untrusted statements' from green tokens.
  - Edited trees can hold trivia or tokens that do not re-lex the way the tree says. For example:
    - a LineComment placed directly before the next token (the factory forbids CR/LF, but nothing forces an EOL after the comment);
    - an unterminated MultiLineCommentTrivia, InvisibleTextTrivia (U+0000) or SkippedTextTrivia copied in from another tree.
  - In the actual text, the 'present ;' or the whole trusted statement is then comment text or invisible. The statement's stored diagnostics are still reported as exact. This contradicts 'Why the rule is exact' and the §20.5 gate.
  - ToSql has the mirror problem. Its re-lex finds the mismatch, but inserting a space cannot repair a '--' comment, so it throws InvalidOperationException on an ordinary edit.
- **Counterexample:** - Parse('SELECT 1;' LF 'SELECT 1/;' LF). S1 carries 42601 'syntax error at or near ";"'.
  - Edit: root.ReplaceToken(S0.Semicolon, semi.WithTrailingTrivia(SyntaxFactory.LineComment("-- c"))). The text becomes 'SELECT 1;-- cSELECT 1/;' LF.
  - S0 is untrusted, but it ends with a present ';' and an empty simulated stack. S1 is self-contained and its base is unchanged, so S1 is trusted and its 42601 is reported.
  - Parse(text) has no diagnostics, because S1 is comment text.
- **Fix:** Make the trust walk lexical.
  - For each maximal untrusted run, write its text and re-lex it with the real lexer and filter, starting from the preceding trusted boundary. This costs O(untrusted text), the same as the current simulation.
  - The next statement is trusted only if the re-lex meets all of these:
    - it ends exactly at that statement's full start;
    - it is in INITIAL with an empty bracket stack;
    - it ends right after a present ';' token;
    - no U+0000 and no unterminated comment occurred.
  - Give ToSql and SyntaxEditor(ensureLexicalSafety) one more fix-up before they throw: insert an EndOfLine after a '--' comment that is followed by a token on the same line.
- **Applied:** via EF-A4, §1 (#2, #14), §2 (G2), §7.5, §7.6, §7.7, §12.6, §20.5. Making the trust walk lexical was rejected as EF-R3; the public trust rule is replaced by lazily reparsed diagnostics, and the `--` fix-up is a Finalize hard constraint.

#### ER2-D5 · major

- **Issue:** §15.1 keys embedded trees by (green body token identity, language, options) and lets 'identical bodies share one parse'. A PL/pgSQL compile, however, depends on the routine context the plan already passes to the plugin:
  - the namespace from RoutineSignature and the trigger kind;
  - OUT parameters and polymorphic substitution;
  - SET items such as plpgsql.variable_conflict.
  Two things make the cache return trees and diagnostics computed for a different signature or a different function:
  - the body green survives signature edits, because ReplaceNode on the parameter list does not touch it;
  - short bodies (≤ 42 chars including trivia) are shared process-wide through the tier-1 token cache.
  ParseIncremental (§15.5) has the same hole.
- **Counterexample:** - CREATE FUNCTION f(a int) RETURNS void LANGUAGE plpgsql AS $$BEGIN a := 1; END$$;
  - Rename the parameter a to b in the signature only. The body token instance is unchanged, so the cache hits.
  - The cached PL/pgSQL tree therefore lacks '"a" is not a known variable'. That error comes from pl_gram.y (stmt_execsql -> word_is_not_variable) and is raised by the validator.
  - Likewise, f(a int) and g(b int) with this identical 21-character body share one tier-1 token and therefore one parse.
  - A RETURN-with-value body under OUT parameters behaves the same way ('RETURN cannot have a parameter in function with OUT parameters').
- **Fix:** - Key embedded entries by (body token, language, options, RoutineContext fingerprint).
  - Compute the fingerprint from the host statement's signature greens: parameter names, modes and types; the return clause; trigger-ness; and the relevant SET items.
  - Alternative: key by the enclosing RawStatement green together with the token.
  - Call ParseIncremental only when the fingerprint is unchanged.
  - Remove 'identical bodies share one parse' unless the contexts are equal.
- **Applied:** via EF-A5, §15.1, §15.5.

#### ER2-D6 · major

- **Issue:** The per-statement cap (§7.3, conflict #18) keeps 'the first N diagnostics by key, never dropping anything keyed at or before the statement's first Error'.
  - Reachability is a global property: it depends on whether an EARLIER statement has an Error.
  - So a statement without an Error can drop NOTICE/WARNINGs that PostgreSQL emits and that the oracle compares (G2).
  - This reintroduces the prior tree review's defect 'MaxDiagnostics cap conflicts with NOTICE/WARNING equality', which the plan had already fixed.
- **Counterexample:** - A generated CREATE TABLE has 200 column names of 64 bytes or more and no error.
  - PostgreSQL emits 200 NOTICE 42622 'identifier ... will be truncated to ...'.
  - With MaxDiagnosticsPerStatement \< 200, fewer are stored, and the NOTICE list no longer equals the oracle's.
- **Fix:** - Never cap NOTICE/WARNING; their number is already bounded by the token count.
  - Cap only Errors after the statement's first Error, and library-only diagnostics after it.
  - Apply the same rule to the view's MaxDiagnostics: it never drops a NOTICE/WARNING keyed before FirstError, and drops none of them when there is no Error.
- **Applied:** via EF-A6, §1 (#18), §7.3, §7.4.

#### ER2-D7 · major

- **Issue:** §14 makes psql script mode the default for .sql editors and maps didChange to SourceText.WithChanges -> WithChangedText. Several parts of the design do not fit that mapping:
  - WithChangedText is defined for a single Default-mode SyntaxTree; §10.1 falls back to Parse for other modes.
  - Script segments are separate SyntaxTrees.
  - Segment-granular incremental reparse is scheduled for M11.
  - M9 already ships the LSP host and claims the keystroke targets.
  In the default editor configuration, therefore, every keystroke from M9 to M11 re-splits and reparses the whole script, and whole-document features re-materialize red nodes.
- **Counterexample:** - A 10 MB .sql file is open in the M9 reference LSP host.
  - Each keystroke costs a full psql split plus a full parse: about 200 ms at 50 MB/s.
  - The stated targets are p50 \< 0.5 ms and p99 \< 2 ms.
- **Fix:** Choose one of two options:
  - make Default mode the LSP default until M11; or
  - move segment-level reuse into M9.
  Segments are independent raw_parser units with base 1, so segment-level reuse means:
  - re-run the psql splitter from the segment containing r.Start-2 until it reaches an aligned segment start whose complete psql state is equal (see the next defect);
  - then run the statement blender inside the changed segments.
  In either case, add a script-level container with WithChangedText to the LSP mapping.
- **Applied:** via EF-A7, §10.5, §14, §19, §21 (M9). Making Default mode the LSP default until M11 was rejected as EF-R4.

#### ER2-D8 · major

- **Issue:** §10.5 reuses a segment at an aligned start whose psql entry state is equal, and defines that state only as 'normal or COPY data'. psql's sent buffers and its splitting also depend on:
  - the variable environment: :var interpolation, fed by \\set, \\unset, \\gset and \\getenv;
  - the \\if/\\elif/\\else conditional stack, because inactive branches are not sent (mainloop.c cond_stack, psql_scan_set_passthrough);
  - SINGLELINE, where a newline terminates the statement (mainloop.c:421).
  Editing a meta-command line therefore changes later segments without touching their text.
- **Counterexample:** - Script: '\\set t foo', then 'SELECT \* FROM :t;'.
  - Change line 1 to '\\set t select'.
  - Segment 2 is aligned and its entry state is 'normal', so it is reused with no diagnostics.
  - psql now sends 'SELECT \* FROM select;', which is a syntax error at or near "select".
  - Toggling '\\if false' to '\\if true' around 'SELECT 1 +;' has the same effect.
- **Fix:** - Define the segment entry state as (lexer/COPY state, conditional stack, SINGLELINE/SINGLESTEP, hash of the values of the variables the segment reads).
  - Record which variables each segment reads.
  - An edit to a state-changing meta-command invalidates every later segment whose dependencies changed.
  - Add random edits of \\set and \\if lines to the script parity gate.
- **Applied:** via EF-A8, §10.5, §20.4, §21 (M11).

#### ER2-D9 · minor

- **Issue:** §5.1 claims transient memory of O(largest statement + 16 KB). A window ends only at a ';' where the bracket stack is empty AND psql begin-depth is 0, which breaks that claim:
  - An unmatched '(' or '[' keeps every later window open to EOF. That is the normal state while typing.
  - psql's begin heuristic (psqlscan_track_identifier) increments begin_depth for any bare 'begin' at paren depth 0 in a CREATE FUNCTION/PROCEDURE statement. This can leave begin-depth > 0 for the rest of a valid file, even in Default mode, where psql semantics do not apply at all.
  - Compact() runs 'per completed statement'. If it shifts the live suffix, each call costs O(window).
- **Counterexample:** - A 100 MB dump has 'CREATE FUNCTION f() RETURNS int LANGUAGE sql SET search_path = begin RETURN 1;' near the top. psql begin_depth stays 1 until a bare END appears, so the window runs to EOF: roughly 16 B x 25M tokens = 400 MB of TokenData.
  - 500k one-line statements in a 16 KB window: shifting about 4k live entries per statement adds up to about 32 GB of memmove.
- **Fix:** - In Default mode, end windows on the bracket stack only.
  - Compact amortized: use a ring buffer, or compact only when the dead prefix is at least as large as the live part.
  - Document memory as O(largest run + 16 KB).
  - Benchmark the unmatched-bracket case for memory as well as time.
- **Applied:** via EF-A17, §5.1, §19, §22 (risk 6).

#### ER2-D10 · minor

- **Issue:** The keystroke contract (§8.5 'O(relexed + reparsed text + log m)'; §19 p50 \< 0.5 ms) leaves out per-version work that the design itself requires:
  - The PG cursor code-point index is an O(n) count per 4K block, per SourceText. Block alignment shifts after every insertion, so it cannot be reused.
  - The line map costs O(lines) per version.
  - The rope has no segment-count reduction. Roslyn's CompositeText reduces from 64 to 32 segments.
  - TokenWindow lexes at least 16 KB ahead, even for a 100-byte dirty statement.
  - The lint suppression map, outline and folding are O(n) per tree.
- **Counterexample:** - A 10 MB script where LSP publishes diagnostics after each change: rebuilding the code-point index scans 20 MB (about 1–2 ms) before a single PgCursorPosition exists.
  - After thousands of edits, an unreduced rope makes the indexer and CopyTo O(#edits).
- **Fix:** - Make the code-point index line- or chunk-based and incremental, like the line map. Alternatively, derive PgCursorPosition lazily from line-level counts.
  - Adopt Roslyn's segment reduction for ChangedText.
  - Size incremental windows to the dirty run.
  - Cache suppression intervals, outline and folding per green RawStatement.
  - Add these costs to the doubling and keystroke benchmarks.
- **Applied:** via EF-A17, §5.1, §8.5, §9, §13.3, §14, §19, §20.14. Deriving `PgCursorPosition` lazily from line-level counts was rejected as EF-R5 (a chunked incremental index instead).

#### ER2-D11 · minor

- **Issue:** §4.5 lists N among the StringToken forms. But core_yylex lexes N'...' as TWO tokens: the NCHAR keyword spelled 'N' or 'n' (scan.l {xnstart}: yyless(1)), then SCONST. gram.y parses the pair as ConstTypename Sconst: 2 shifts and CoreTokenCount 2. Either modelling choice has a problem:
  - As one token, the LR accounting, CoreTokenCount and RaiseIndex keys are off by one.
  - As two tokens (the correct model), the §13.2 hard constraints do not stop the formatter or NormalizeWhitespace from separating them, and that changes meaning.
- **Counterexample:** - SELECT N'abc'; under NormalizeWhitespace's keyword-literal spacing becomes SELECT N 'abc';
  - The lone N now lexes as IDENT n. The typed literal's type becomes n instead of bpchar, so Semantic equivalence and G9 fail.
- **Fix:** - Model N'...' as NcharKeyword (text N or n, no trivia) followed by a string token.
  - Remove N from the StringToken forms.
  - Generate a 'must not separate' pair (NCHAR spelled N/n before a quote).
  - Enforce that pair as a hard constraint in the formatter, NormalizeWhitespace and ToSql.
- **Applied:** via EF-A17 (with EF-A15's must-not-separate table), §4.5, §7.1, §13.2, §20.9.

#### ER2-D12 · minor

- **Issue:** The §12.6 NeedsSeparator rule list, which the generator implements, has gaps, and the formatter has a related one:
  - It omits '"' followed by '"': two adjacent quoted identifiers merge through scan.l's xddouble rule.
  - It has no psql-output rule for ':' followed by a variable_char, a quote, a double quote or '{'. psql interpolates these in script mode.
  - §13.2 IdentifierCase.Lower does not say ASCII-only, while downcase_identifier folds only A-Z in UTF-8.
- **Counterexample:** - SELECT "a" "b" (column a, bare alias b) printed compactly becomes SELECT "a""b": one column named a"b.
  - arr[1 : n] printed as arr[1:n] makes psql interpolate :n.
  - SELECT ÄBC lowered with ToLowerInvariant becomes äbc, which is not the column Äbc.
- **Fix:** - Add the dquote-dquote rule, including U&"..." followed by ".
  - Add a psql-output profile for ':' adjacency.
  - Specify ASCII-only case folding for IdentifierCase.
  - Extend the exhaustive pair test with quoted identifiers and psql variables.
- **Applied:** via EF-A18 (the double-quote rule) and EF-A15 (psql `:` adjacency, ASCII-only case folding), §12.6, §13.2, §20.9. EF-A17, the apply-fixes list for this review's minors, does not name this defect; the other review's items cover it. As this fix asks, the `:` rule includes `{` and the double-quote rule includes `U&"…"`.

#### ER2-D13 · minor

- **Issue:** CompleteStatement computes MaxLrAboveBase as checked((ushort)(_maxLr - s.LrBase)).
  - Nothing in the design caps _maxLr once HitLrLimit is set, and recovery keeps parsing nesting beyond YYMAXDEPTH on the large stack.
  - Unless the hard depth cap is below 65,535 + base, the checked cast throws OverflowException out of Parse.
  - That violates G5: parsing never throws because of its input.
- **Counterexample:** - Input: SELECT followed by 70,000 '(' then 1 then 70,000 ')'.
  - Memory is exhausted at state 10,000, and recovery continues to a depth of about 70,000 on the 256 MB stack.
  - The checked ushort cast then overflows.
- **Fix:** - Saturate MaxLrAboveBase at YYMAXDEPTH, or stop LR accounting after HitLrLimit.
  - Never use checked arithmetic on input-derived quantities.
  - Add this input to the depth suite.
- **Applied:** via EF-A17, §6.4, §7.1, §20.15.

#### ER2-D14 · minor

- **Issue:** Parse info depends on options:
  - BackslashQuote changes the E'' errors;
  - StopAtFirstError changes the tail;
  - MaxDiagnosticsPerStatement changes the stored lists.
  Yet IsVerified is 'decided structurally':
  - SyntaxTree.Create(root, options) and WithRoot call any parsed root verified;
  - the trust rule reuses statements moved between trees that were parsed with different options.
- **Counterexample:** - Parse the text SELECT E'\\'' with BackslashQuote = Off. scan.l raises 22P06 'unsafe use of \\' in a string literal'.
  - SyntaxTree.Create(thatRoot) with default options reports this error as exact.
  - Parse(text) with default options (SafeEncoding, UTF-8) reports nothing.
- **Fix:** - Store a fingerprint of the result-affecting options in StatementParseInfo and TailParseInfo.
  - IsVerified and the trust rule both require that fingerprint to equal the tree's options.
  - Create and WithRoot with different options produce unverified trees.
- **Applied:** via EF-A17, §1 (#17), §7.1, §7.2, §7.5, §8.4.

#### ER2-D15 · minor

- **Issue:** §16 omits these algorithms:
  - LintDriver;
  - SyntacticScopes (FindDefinition, FindReferences, RenameLocal);
  - DocumentOutline and Folding;
  - GetSelectionRanges and TryGetMatchingToken;
  - completion;
  - EmbeddedSource/BodyEncoder composition.
  All of them walk scope or node nesting that can reach about 3,300–10,000 levels, or 1M for left-associative chains.
  Separately, 'nested hops bypass the semaphore' needs a nesting marker that flows into tasks:
  - a hopped callback can block on thread-pool work that itself hops, and that work needs fresh permits;
  - once all ProcessorCount permits are held by waiting hops, the process deadlocks.
- **Counterexample:** - A recursive FindReferences over 3,329 nested scalar subqueries (the measured maximum), with frames of about 300 B, uses about 1 MB of stack. It overflows the §20.15 1 MB test thread.
  - A lint rule that runs Parallel.ForEach over subtrees inside a walker hop deadlocks on a 32-core machine once 32 outer hops are waiting.
- **Fix:** - Add these algorithms to §16 as explicit-stack implementations, with 1 MB-thread tests.
  - Carry the 'already on a large stack' marker in an AsyncLocal.
  - Never block on a permit while holding one; fall back to an unbounded hop or to the iterative alternative.
- **Applied:** via EF-A17, §16, §20.15.

#### ER2-D16 · minor

- **Issue:** Two budgets rest on the same assumption of about 6.5 characters per token:
  - the 10 B/char allocation estimate (65 B per token);
  - the 50 MB/s throughput floor (130 ns per token).
  Typical DML runs at 3–5 characters per token, trivia included. At that density the same per-token costs give:
  - 13–22 B/char, above the 12 B/char ceiling;
  - 23–38 MB/s, below the floor.
  The targets contradict each other before anything is measured.
- **Counterexample:** - 'SELECT a.b, c FROM t WHERE x = 1;' is 33 characters and 13 tokens (2.5 chars/token).
  - At 65 B/token that is about 26 B/char; at 130 ns/token it is about 20 MB/s.
- **Fix:** - Measure characters per token for each corpus at M1.
  - State the budgets per token, and derive the per-character targets per corpus.
  - Then either re-derive the 12 B/char ceiling and the 50 MB/s floor consistently, or reduce the per-token cost (node-cache hit rate, nonterminals per token).
- **Applied:** via EF-A17, §5.6, §19, §21 (M1).

### Apply-fixes step [06-apply-fixes](../planning/workflows/editable-tree-design/agents/06-apply-fixes.md)

The workflow applied these fixes to its plan section only, not to the merged design above. M0 step 2 applied them to the design text; each item's Applied line says where. The step names the reviews in the opposite order: its "R1" is ER2 (05-review-perf-stability-compat) and its "R2" is ER1 (04-review-api-usecases).

#### EF-A1 · applied fix

> R1 critical: stale, spurious or missing FirstError from an unterminated '/\*' in the last ';' trailing trivia.
> - A ';' whose trailing trivia leaves a block comment open (unterminated or cut by U+0000) is no longer a clean boundary (ExitClean = false). Old EOF reuse and splices therefore cannot happen there.
> - Lexer diagnostics are owned by location: the statement, or the EOF tail, whose full span holds their text. This also stops lone-surrogate warnings in ';' trailing comments from going stale.
> - Both counterexamples, plus U+0000 edits inside trailing comments, join the parity gate.

- **Applied:** §1 (#5), §5.2, §6.4, §7.2, §7.3, §10.3, §10.4, §20.4. A `;` whose trailing trivia leaves a block comment open is no longer a clean boundary, lexer diagnostics belong to the statement or tail whose span holds their text, and both counterexamples plus U+0000 edits join the parity gate.

#### EF-A2 · applied fix

> R1 major + R2 minor: EOF was never dirty.
> - EOF is pseudo-statement m for dirtiness and reuse.
> - It is dirty when its full span (closed at the end of the text) plus look-ahead meets the change, or when the root lacks tail info, which happens after any root rebuild that changes text.
> - Change ranges are collapsed first, as in Roslyn's Blender.
> - New gate cases: appending below blank lines, editing a trailing comment, editing after U+0000.

- **Applied:** §1 (#6), §7.6, §10.1, §10.4, §20.4. EOF is pseudo-statement m for dirtiness and reuse (dirty when its closed span meets the change or the root lacks tail info), change ranges are collapsed first, and the EOF-trivia cases join the gate.

#### EF-A3 · applied fix

> R1 major: Reparse of edited trees could produce a non-canonical trivia split.
> - StatementParseInfo records the at most 2 characters (or end of text) that its ';' trailing scan examined.
> - Restarts and splices happen only at clean joins: a self-contained predecessor whose recorded look-ahead is unchanged in the current text.
> - A statement after an unclean join is dirty, so the restart moves before its predecessor. This also covers CR+LF merges, '--' comments left open at the old end of text, and statement reorders.
> - Parser-built root-list chunks carry a joins-verified bit, so edited trees check joins only in rebuilt chunks (G4).

- **Applied:** §1 (#5), §4.4, §5.2, §5.3, §6.4, §7.1, §8.5, §10.1, §10.2, §10.3, §20.5, §21 (M1). Parse info records the `;` trailing look-ahead, restarts and splices happen only at clean joins, and parser-built root-list chunks carry a joins-verified bit.

#### EF-A4 · applied fix

> R1 major: the trust rule was unsound for edited trivia.
> - The public trust rule is removed. An edited tree's Diagnostics and FirstError are those of its lazily cached incremental Reparse(), which is exact by G3.
> - G2 therefore holds for every tree, and FirstError is always authoritative.
> - 'Trusted' survives only as the blender's internal reuse predicate: self-contained, matching options fingerprint, no annotations, LR base fits, clean join.
> - The reviewer's fix-up for a '--' comment followed by a token on the same line is adopted as a Finalize hard constraint.

- **Applied:** §1 (#2, #13, #14), §2 (G2), §4.3, §7.5, §7.6, §7.7, §8.4, §8.5, §10.1, §12.6, §16, §18, §20.5, §20.16, §21 (M2), §22 (risks 4, 8). An edited tree's diagnostics come from its lazily cached incremental `Reparse()` instead of a public trust rule, "trusted" survives only as the blender's reuse predicate, and the `--` fix-up is a Finalize hard constraint.

#### EF-A5 · applied fix

> R1 major: the embedded cache ignored the routine context.
> - The cache key is (body token green, language, options, routine-context fingerprint). The fingerprint covers parameter names, modes and types, the return clause, trigger-ness and relevant SET items.
> - ParseIncremental runs only when the fingerprint is unchanged.
> - Identical bodies share a parse only when their contexts are equal.
> - R2's related minor (body identity lost after header edits) is fixed by reusing old greens for large tokens whose text is unchanged during incremental reparse.

- **Applied:** §10.2, §15.1, §15.5. The embedded cache key includes the routine-context fingerprint, `ParseIncremental` runs only while it is unchanged, and large tokens with unchanged text keep their greens during incremental reparse.

#### EF-A6 · applied fix

> R1 major: the per-statement cap could drop NOTICEs.
> - Statement caps keep every PostgreSQL NOTICE/WARNING and everything up to the statement's first Error.
> - The view's MaxDiagnostics keeps everything up to FirstError and every reachable NOTICE/WARNING; when there is no Error, it keeps all of them.

- **Applied:** §1 (#18), §7.3, §7.4. Statement caps keep every PostgreSQL NOTICE/WARNING and everything up to the statement's first Error, and the view's `MaxDiagnostics` keeps everything up to `FirstError` and every reachable NOTICE/WARNING.

#### EF-A7 · applied fix

> R1 major + R2 major: the editor-default script mode had no incremental reparse before M11.
> - SqlScript.WithChangedText with segment-granular reuse moves into M9. It re-splits from the segment containing the change, splices old segments at an aligned start with an equal psql entry state, and blends inside changed segments.
> - The keystroke targets now hold in both Default and script mode.

- **Applied:** §1 (#23), §10.5, §14, §19, §21 (M9). `SqlScript.WithChangedText` with segment-granular reuse is in M9, so the keystroke targets hold in Default and in script mode.

#### EF-A8 · applied fix

> R1 major: the psql entry state ignored variables, \\if and SINGLELINE.
> - From M11 the segment entry state is (lexer/COPY state, \\if stack, SINGLELINE/SINGLESTEP, values of the variables the segment reads), with the variable reads recorded per segment.
> - A \\set or \\if edit therefore invalidates exactly the dependent segments.
> - \\set and \\if edits join the script parity gate.

- **Applied:** §10.5, §20.4, §21 (M11). From M11 the segment entry state includes the `\if` stack, SINGLELINE/SINGLESTEP and the values of the variables each segment reads, and `\set` and `\if` edits join the script parity gate.

#### EF-A9 · applied fix

> R2 critical: there was no finalize step between edits and text.
> - A mandatory Finalize pipeline runs:
>   - NeedsParentheses and AS fix-ups, with removable annotations;
>   - elastic gaps resolved by formatter rules under hard constraints (EOL after '--', must-not-separate pairs, opaque psql lines);
>   - the separator table;
>   - a re-lex with _LA/UESCAPE fix-ups;
>   - incremental reparse verification.
> - It is required for ToSql, lint fixes and FixAll, code actions, rename and HostUpdate, and is the default in SyntaxEditor.GetChangedRoot.
> - GetChanges throws on unfinalized trees (IsFinalized).
> - Builder tokens carry elastic spaces where NeedsSeparator requires a separator.
> - Gate: every fix and refactoring is applied through GetChanges and reparsed.

- **Applied:** §1 (#13), §2 (G7), §8.4, §11.2, §11.3, §11.5, §11.7, §12.5, §12.6, §13.2, §13.3, §14, §15.3, §16, §19, §20.10, §21 (M2). Finalize is a mandatory pipeline before edited or generated syntax is emitted or applied, `GetChanges` refuses unfinalized trees, and builder output carries elastic spaces wherever a separator is needed.

#### EF-A10 · applied fix

> R2 critical: structure was never checked.
> - A generated NeedsParentheses covers precedence, associativity, %nonassoc, b_expr/c_expr contexts, indirection operands and bare-label absorption. Exact-tier factories enforce it (ArgumentException); the Sql builder and Finalize apply it.
> - Conditional requiredness and cross-slot rules (JOIN qualification, WITH TIES needs ORDER BY) become node types or SlotInfo constraints, checked at the edit.
> - Finalize's reparse catches every remaining gram.y action check.
> - G7 is restated as holding after Finalize.
> - Strip-and-rebuild and random-edit strata are added.

- **Applied:** §2 (G7), §11.4, §12.4, §12.5, §12.6, §12.7, §17, §20.6, §21 (M2, M3–M8). A generated `NeedsParentheses` and SlotInfo constraints are enforced by the exact tier and applied by the builder and Finalize, Finalize's reparse runs the remaining action checks, and G7 holds after Finalize.

#### EF-A11 · applied fix

> R2 major: indirection was modeled as a precedence level.
> - Indirection applies unparenthesized only to PARAM, parenthesized expressions, scalar subqueries and subscripted column refs.
> - Everything else is parenthesized, including a column ref before '.field' or '.\*'.
> - The builder fuzz gains an indirection-operand role.

- **Applied:** §12.5, §20.7. Indirection is an operand rule instead of a precedence level, and the builder fuzz gains the indirection-operand role.

#### EF-A12 · applied fix

> R2 major: builder literals and names could change type or meaning.
> - Constants are labeled as ruleutils' get_const_expr does: 5::bigint, 7::double precision, and a label on negative int4.
> - Typed SqlType descriptors never quote SQL-standard type keywords.
> - Sql.Call rejects special-syntax names and points to dedicated builders (COALESCE, GREATEST, LEAST, NULLIF, EXTRACT, TRIM and others).
> - ORDER BY and GROUP BY constants are labeled; positional sorting uses an explicit OrderByPosition. GROUP BY items that read as grouping sets are parenthesized, and output-alias collisions are qualified.
> - ROW(...) is emitted below two elements.
> - A pg_typeof gate runs on the oracle.

- **Applied:** §12.3, §12.5, §20.7, §21. Builder constants are labeled where `get_const_expr` would label them, types are typed `SqlType` descriptors, special-syntax functions get dedicated builders, ORDER BY, GROUP BY and DISTINCT ON items are disambiguated, and `ROW(…)` is used below two elements.

#### EF-A13 · applied fix

> R2 major: the replace APIs dropped comments.
> - ReplaceNode, ReplaceToken and SyntaxEditor.Replace get a TriviaTransfer option. By default it keeps the replaced node's exterior trivia when the replacement's edge trivia is elastic-only.
> - Added WithTriviaFrom, WithoutTrivia, WithoutLeadingTrivia/WithoutTrailingTrivia and GetCurrentNodes.
> - Gate: the comment multiset outside replaced spans is unchanged.

- **Applied:** §1 (#16), §11.2, §11.5, §20.10, §21 (M2). The replace APIs take a `TriviaTransfer` option that by default keeps the replaced node's exterior trivia when the replacement's edge trivia is elastic-only, and the trivia helpers and `GetCurrentNodes` are added.

#### EF-A14 · applied fix

> R2 major: path copying bypassed slot validation.
> - Generated slot validators run on every changed slot, at O(changed slots). They check the category, token kinds, NameCategory, MinCount and constraints, and that a statement without ';' comes only last.
> - A violation throws ArgumentException at the edit call.
> - A ReplaceToken overload re-quotes names for the target slot.

- **Applied:** §1 (#16), §11.2, §11.3, §11.4, §12.4, §16, §17, §20.10, §21 (M0, M2). Generated slot validators run on every changed slot and throw at the edit call, and a `ReplaceToken` overload re-quotes names for the target slot.

#### EF-A15 · applied fix

> R2 major: the formatter's hard constraints were incomplete.
> - A generated must-not-separate table, starting with NCHAR + string.
> - Ordinal, ASCII-only case mapping, with a tr-TR stratum.
> - Script-mode rules: meta-command lines and COPY data are opaque, a line break is forced after a meta-command, and ':' before a variable character or a quote needs a separator.
> - G9 compares embedded trees, and bodies are formatted only by plugin formatters.
> - Line suppressions anchor to tokens.

- **Applied:** §2 (G9), §4.5, §13.2, §13.3, §20.9, §20.11, §21 (M9). The formatter's hard constraints gain the must-not-separate table, ordinal ASCII-only case mapping and the script-mode rules, bodies are formatted only by plugin formatters, and line suppressions anchor to tokens.

#### EF-A16 · applied fix

> R2 major: closed hierarchies conflicted with [19.0, 20.0) plugins.
> - Closed categories and their subtypes are frozen per library major, which equals the PostgreSQL major.
> - Additive fixes use optional slots and new overloads.
> - The generator rejects new subtypes of shipped closed categories, checked against the shipped manifest.
> - Documentation tells libraries to use visitors (DefaultVisit) or '_' arms.

- **Applied:** §8.1, §15.4, §17, §21 (M0, M2 checklist). Closed categories and their subtypes are frozen per major, fixes add optional slots and overloads, and the generator rejects new subtypes of shipped closed categories.

#### EF-A17 · applied fix

> R1 minors:
> - N'...' is modeled as NCHAR (N/n) + string, with a must-not-separate pair.
> - The TokenWindow ends windows on the bracket stack only, compacts amortized and sizes incremental windows to the dirty run.
> - Rope segment reduction, plus a chunked incremental line map and code-point index.
> - Per-RawStatement caches for suppressions, outline and folding.
> - MaxLrAboveBase saturates.
> - An options fingerprint in the parse info gates IsVerified and reuse.
> - §16 extends to the linter and IDE algorithms, with 1 MB-thread tests, an AsyncLocal large-stack marker, and no waiting for a permit while holding one.
> - Budgets are restated per token, with per-corpus B/char and MB/s derived from the measured characters per token.

- **Applied:** §1 (#17), §4.5, §5.1, §5.6, §6.4, §7.1, §7.2, §7.5, §8.4, §8.5, §9, §13.3, §14, §16, §19, §20.14, §20.15, §21 (M1, M9), §22 (risk 6). All of it is applied: `N'…'` as NCHAR plus a string, the bracket-only and amortized TokenWindow, rope segment reduction and chunked indices, per-statement caches, a saturating `MaxLrAboveBase`, the options fingerprint, the extended stack catalogue, and per-token budgets.

#### EF-A18 · applied fix

> R2 minors:
> - The separator table is keyed by lexeme classes, with comments as lexemes. It covers a double quote followed by a double quote, an operator ending in '-' before '--', and '1.' before 'e5'.
> - _LA hazards are derived from per-slot grammar acceptance. This drops the false 'WITH ordinality' CTE hazard and adds 'format json'.
> - PostgresCompatible adds whatever quoting the slot's NameCategory requires, and a RoleId category is added.
> - BodyEncoder: the literal and its UESCAPE clause form one unit; the zero-digit '\\x' hazard; multi-range U& units; up-front B' validation; a host-context re-lex.
> - GetChanges trims on code-point boundaries and never splits CRLF.
> - Plugin kinds have a stable identity (LanguageId, LocalKind).
> - The missing APIs go on the M2 API-review checklist; ToSql applies its options on every tree and throws on Error diagnostics unless allowErrors.

- **Applied:** §1 (#12), §6.7, §10.5, §11.7, §12.2, §12.6, §14, §15.2, §15.3, §15.4, §17, §20.8, §20.9, §20.13, §21 (M2 checklist). All of it is applied, from the lexeme-class separator table and the grammar-derived `_LA` hazards to stable plugin kinds and the M2 API-review checklist.

#### EF-A19 · applied fix

> Own consistency fixes:
> - Languages come from the PL host's registry, never ParseOptions. The merged §15.4 contradicted the plan's 'ParseOptions has no languages'.
> - Two plugin tiers reconcile ExtensionSyntaxNode with the Abstractions storage-free kernel.
> - EmbeddedSource's unit map is the plan's SourceMap.
> - The seam ships [Experimental] with core v1 and is finalized in M10b, which keeps PL work off the critical path.
> - The public SourceText types live in Abstractions/Text.
> - LrOk uses Bison's exhaustion point (base + peak \< YYMAXDEPTH), as Review 1 confirmed.

- **Applied:** Status, §7.5, §8.6, §9, §10.2, §15.1, §15.2, §15.4, §21. Languages come from the PL host's registry, two plugin tiers reconcile the seam with the storage-free kernel, the unit map is the `SourceMap`, `SourceText` lives in Abstractions, and `LrOk` uses Bison's exhaustion point, while the seam shipping `[Experimental]` with core v1 is recorded as an input to the open conflict rather than applied, because v1 is now source-backed.

#### EF-R1 · rejected fix (recorded, not applied)

> R1 critical: 'make diagnostic ownership location-based' for all diagnostics. Applied only to lexer diagnostics; parser diagnostics stay with the statement that raised them. 'syntax error at end of input' is located at EOF but is produced by the last statement's parse. Storing it in the tail would make EOF reuse depend on that statement.

#### EF-R2 · rejected fix (recorded, not applied)

> R1 critical: 'reuse the old EOF and TailParseInfo only together with a reused statement immediately before it'. Not needed. With ExitClean excluding open comments, the recorded look-ahead (end of text) and location-based ownership, tail diagnostics depend only on EOF's own full span. EOF therefore follows the same clean-join rule as every statement; the extra restriction would only force needless relexing of trailing comments.

#### EF-R3 · rejected fix (recorded, not applied)

> R1 major: 'make the trust walk lexical'. Not applied. A lexer cannot tell a top-level ';' from one inside a BEGIN ATOMIC body (gram.y routine_body_stmt_list ';' at bracket depth 0). Recovery boundaries also depend on the parse, so a lexical walk can still misattribute statements, for example after an edit that leaves END missing. Replaced by the exact, lazily cached incremental reparse, which costs the same order, O(untrusted text).

#### EF-R4 · rejected fix (recorded, not applied)

> R1 major / R2 major alternative: 'make Default mode the LSP default until M11'. Not chosen. Segment-granular script reuse moves into M9 instead, so .sql files with psql meta-commands keep working in editors.

#### EF-R5 · rejected fix (recorded, not applied)

> R1 minor alternative: 'derive PgCursorPosition lazily from line-level counts'. Not chosen. A chunked incremental code-point index gives the same per-edit cost with O(log n) queries.

#### EF-R6 · rejected fix (recorded, not applied)

> R2 critical: 'return a SqlFragment whose ToString() is ToSql()'. Rejected. Builder results must stay typed nodes so they compose, and ToString() must stay the exact span text. Elastic spaces in builder output plus the mandatory Finalize cover the hazard.

#### EF-R7 · rejected fix (recorded, not applied)

> R2 critical: 'DebuggerDisplay should use ToSql'. Rejected. ToSql runs Finalize, which reparses and may throw; a debugger display must do neither. DebuggerDisplay shows the exact text, and builder output is already separated by elastic spaces.

#### EF-R8 · rejected fix (recorded, not applied)

> R2 critical: 'GetChanges should throw, or finalize implicitly'. The throwing variant was chosen. Implicit finalization would hide a reparse, and would hide the finalized tree and its tracking annotations from the caller.

#### EF-R9 · rejected fix (recorded, not applied)

> R2 critical: 'run the parser's gram.y action-check implementations over greens in the factories and in Finalize'. Rejected, because it would be a second implementation of the 96 checks outside the oracle-gated parser. Finalize's incremental reparse runs the real checks with exact messages and positions. Rules that are local to one node's slots become SlotInfo constraints enforced at the edit.

#### EF-R10 · rejected fix (recorded, not applied)

> R2 critical: 'exact-tier factories may offer an auto-parenthesizing mode'. Not adopted. Exact-tier factories throw, because the tree is authoritative; auto-parenthesizing lives in the Sql builder and in Finalize, with removable annotations.

#### EF-R11 · rejected fix (recorded, not applied)

> R2 major alternatives: 'pin plugins to a minor' or 'check a syntax shape version at registration'. Not needed. The per-major freeze of closed categories, enforced by the generator against the shipped manifest, makes the existing [19.0, 20.0) pin safe.

#### EF-R12 · rejected fix (recorded, not applied)

> R2 minor: 'content-keyed secondary embedded cache'. Replaced by reusing old greens for large tokens whose text is unchanged during incremental reparse. Body identity then survives header edits at O(token) cost, and no second, separately bounded cache is needed. Identical bodies in different routines share a parse only when tier-1 deduplication makes them the same token and their contexts are equal.

#### EF-R13 · rejected fix (recorded, not applied)

> R2 minor: 'derive the plugin kind block from the language id'. Not chosen. With only 32 blocks, hash-derived blocks would collide across third-party plugins. The stable identity is (LanguageId, LocalKind); RawKind blocks are assigned per registry and never persisted.

### Plan alignment

Places changed so that this document agrees with the plan, which is newer than the design (M0 step 2):

- **Status** (new, after the banner): design status, what v1 already does for v2, the v1 baseline, the open `ExtensionSyntaxNode` conflict, the milestone labels and provenance (plan: "v2 (potential, not scheduled)").
- **Origin and conventions:** the Driver and Target-files paragraphs say that the v1-era decision behind this design was superseded and that the design stays here as a potential v2 (decisions.md).
- **§3:** "Removed from the plan" became "Not used by this design", because those mechanisms are v1's; the bullet "the v2 document and its 'two tree outputs' option" became a pointer to §23.
- **§23 and §24** (new): the "one parser, two tree outputs" option, the choosing-a-tree guidance and the benchmark justification criteria, from the plan text of 2026-10-02 (plan: Detailed designs). The M2 and M9 schedule of that text is marked superseded.
- **Names:** `PostgreSQL.Parser` became `Pg.Syntax` (§4, §8, §9, §12.5, §21), with folder references instead of guessed namespaces (plan: Project identity).
- **gram.y line numbers** were re-based to REL_19 at `PG_COMMIT`; the design had cited master's lines. 845–923 → 834–912 and 934–1000 → 923–989 (Origin), 17890–17910 → 17800–17821 and 18019–18055 → 17930–17965 (Origin, §12.2), 845–915 → 834–904 (§12.5).
- **Milestones:** the labels stay as in the v1-era schedule and are marked as order only (Status, §21); M10 became M10b, the plan's PL/pgSQL milestone (§1 #23, §21).
- **v1's API stands** where it differs (Status): §1 #21 (`TokenValue`, if v1 ships it), §7.7 (the public `Diagnostic` record is v1's, in the Abstractions stable tier) and §11.8 (v1's `EquivalenceMode`).
- **§9:** `SourceText.TryGetSpan` became public. EF-A19 moves `SourceText` into Abstractions, and the plan allows no `InternalsVisibleTo` outside test assemblies, so an internal member would be out of the core's reach.
- **§15.4:** `IProceduralLanguage` is marked as this design's tier-2 name, next to the plan's `ProceduralLanguageProvider`.
- **§19:** v1's recorded results are named as the baseline for what the editable tree costs (plan: Verification 6, M9).
- **§20.6:** the oracle strata need the location-stripped `nodeToString`, which the plan keeps optional for v1.
- **§19 and §24.5:** TPC-H/TPC-DS stay out of the repository until their EULA is checked (plan: Licensing).
- **§12.7:** "the 96 checks" (EF-R9's count) became "the 94 check sites", the count the plan was corrected to in M0 step 2.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
