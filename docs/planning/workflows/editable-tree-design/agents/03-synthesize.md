# editable-tree-design / synthesize

> Verbatim rendering of agent `a204bcf5266863283` (phase: Synthesize) from workflow run `wf_a2b954c0-e7d`.
> Raw result: [`03-synthesize.json`](03-synthesize.json). Review fixes from later agents are NOT applied here.

### mergedDesign

# Editable two-layer syntax tree: merged design (architecture + editing/IDE)

Driver: the user decided (2026-10-02) that one tree must serve the formatter, the linter, refactorings, SQL generation and IDE features (LSP, incremental reparse, navigation). This document merges design **A** (architecture, performance, stability) and design **E** (editing, SQL generation, formatter/linter foundations, IDE). It replaces the plan's source-backed v1 tree and the v2 document.

Target files: `docs/design/syntax-tree.md` (§3–§10, §16–§20) and `docs/design/editing-and-ide.md` (§11–§15).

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
  - gram.y 845–923 (precedence) and 934–1000 (`parse_toplevel` and `stmtmulti`: no checks in the `stmtmulti` actions; the LR base is 1, then 3).
  - gram.y 17890–17910 (RoleSpec compares the dequoted value against `public` and `none`) and 18019–18055 (the name hierarchy).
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
| 2 | Diagnostics of edited trees | unchanged statements "keep exact info" | carried diagnostics that may be stale (`IsParsed = false`) | **New trust rule (§7.5) [fix].** Both are inexact in three cases: a statement without a present `;` spills diagnostics onto its successor's first token; bracket partners can cross a `;`; and the LR base changes at index 0. Edited trees report only *trusted* statements. `Verify()` and `Reparse()` give exact results by reparsing the rest. |
| 3 | Trivia representation | itemized green trivia with singletons | one `GreenTriviaRun` per gap, itemized lazily | **A.** The editing APIs (`ReplaceTrivia`, `Insert*Trivia`, the remover) need items. Common gaps are singletons (0 B). Lazy runs save a few bytes per comment but cost a second representation and an extra CAS. |
| 4 | Parser input and gap data | windowed, pooled, transient `TokenData` | eager `TokenData[]` plus a `TriviaData` gap table; incremental windows with "Unknown" bracket partners | **A, extended.** One windowed mechanism serves full and incremental parses. There is no gap table: the `TokenBuilder` scans each gap once with the exact trivia scanner, and most gaps are one space. Windows end only where the bracket stack is empty, so partners are always complete and "Unknown" never arises. |
| 5 | Incremental restart point | the statement containing the change start, then back over predecessors without `;` | two tokens before the change, widened to the statement and back to a boundary after a present `;` | **Merged [fix].** Start from the statement containing `max(0, c − 2)`, then go back to a *clean boundary*: after a present top-level `;` **with an empty lexer bracket stack**. The `−2` is needed because the trailing-trivia scan after a `;` reads two characters past the boundary: in `;-x`, inserting `-` creates a comment; A missed this. Both designs missed that an inserted `)` can re-match an earlier `(` across a `;`. E's two-token look-back is not needed, because a present `;` is a lexical barrier (§10.3 L2). |
| 6 | Splice | reuse the whole old suffix after the first aligned boundary | stop before annotated statements | **Merged [fix].** Splice maximal runs of *reusable* statements that end at clean boundaries, and resume parsing after each run. A's whole-suffix reuse kept unverified and annotated statements behind the first one, which breaks incremental ≡ full. |
| 7 | Large lists and the root list | `ListChunked` (≥ 4096 elements, two-level directory) for all lists | a B+-tree (fan-out 32) for the root list only; flat lists with offsets above 32 | **One 256-way chunked B+-tree for every list of ≥ 4096 elements** (statements, VALUES rows, IN lists), and `ListLots` from 10 children [roslyn threshold]. Offsets and splices are O(log n), with no LOH arrays. |
| 8 | Statement offsets | a lazily cached `int[]` of statement full starts per tree | list offsets | **E.** An O(m) array per tree version makes every keystroke O(m). The list's own offsets and cumulative widths give O(1) or O(log m). |
| 9 | Text API | `string` text and `WithChangedText(string)` | `SourceText` (rope `ChangedText`, change ranges, incremental line map) | **E**, plus a `TextWindow` for the lexer: a zero-copy span for `StringText`, chunk refill and token restart for ropes. A's string overloads remain as conveniences. Copying an O(n) string per keystroke would miss the latency target. |
| 10 | Name tokens | the keyword kind as lexed | `Kind = IdentifierToken` in name slots; `LexicalKind` keeps the keyword | **E** [roslyn contextual kinds], stored only for names spelled like keywords (`ContextualIdentifierToken`, 56 B). Formatters, classifiers and renames must not treat a column named `action` as a keyword. |
| 11 | Equivalence | `SqlEquivalence {Default, Text, Full}` | `[Flags] SyntaxEquivalence` with default `Exact` | **E's flags.** The default argument is the new combination `Structural` (IgnoreTrivia + IgnoreKeywordCase): Roslyn's `IsEquivalentTo` ignores trivia, and SQL keywords are case-insensitive. |
| 12 | Default identifier quoting | `quote_identifier`, claimed "valid in every name position" | `Minimal` by the slot's `NameCategory` | **`PostgresCompatible` (= `quote_identifier`) is the default; `Minimal` and `Always` are opt-in; factories validate the slot's `NameCategory` [fix].** A's claim is false: the 13 AS_LABEL unreserved keywords are invalid as bare labels, and RoleSpec rejects `public` and `none`. E's `Minimal` relies on per-slot acceptance that is not context-complete (col_name keywords in type contexts), and it breaks when a refactoring moves a token between slots. The builder always emits `AS`. |
| 13 | Lexical safety of printing | `IsLexicallySafe` pair table plus a per-pair re-lex | `NeedsSeparator` table plus re-lex verification of synthesized regions, with fix-ups | **Both, split by use.** The generated, exhaustively tested separator table drives the formatter, `NormalizeWhitespace` and `ToSql`. `ToSql` and `SyntaxEditor` also re-lex the *untrusted* regions with the lexer and filter, and repair `_LA` and UESCAPE hazards by quoting a name. Pairwise checks cannot see filter hazards that span three tokens. |
| 14 | Finding "new" regions | `ContainsElastic` / `ContainsUnverified` | a `ContainsSynthesized` flag | **No `ContainsSynthesized`.** The trust rule already marks every statement whose text or adjacency may be new; swapping two parsed statements can produce `…1SELECT` without any synthesized token. Flag bits are scarce. |
| 15 | Formatter vs normalizer | iterative normalizer with `[Format]` slot hints | rule engine with presets | **One engine**: E's API, options and hard constraints, implemented iteratively with A's frame stack. Generated slot hints are the default rules. `NormalizeWhitespace` rewrites all gaps; `ToSql` rewrites elastic gaps only. |
| 16 | Replace and remove algorithm | iterative path copying | Roslyn replacer and remover semantics | **A's algorithm with E's semantics**: Roslyn's `compute(original, rewritten)` and its separator and trivia rules, plus E's SQL rules (`MinCount`, required slots, `KeepComments`). Roslyn's replacer is O(n·k). |
| 17 | Tree status | `TreeStatus {Parsed, PartiallyVerified}` | `IsParsed` | **`IsVerified`**, decided structurally: the root carries tail info and contains no unverified statement. Text-preserving rebuilds (annotations, tracking) keep it. |
| 18 | Diagnostic caps | in the tree view | per statement and in the view | **E.** A per-statement storage cap never drops anything keyed at or before that statement's first Error; it is deterministic, so statements stay reusable. The view applies `MaxDiagnostics` and NOTICE reachability. |
| 19 | EOF diagnostics | "root-relative" offsets | (not covered) | **EOF-relative** [fix]. Root-relative offsets are wrong once an old EOF is spliced after an edit with δ ≠ 0. |
| 20 | Walker | generated | hand-written over `ChildNodesAndTokens` | **Generated**, as the plan already does. Plugin extension mode needs it too. |
| 21 | `SyntaxToken.Value` | `object?` plus typed accessors | `object?` | **`object?` plus non-boxing accessors.** The plan's unconfirmed `TokenValue` union is dropped. |
| 22 | Token cache scope | local 2K table backed by a shared 64K table | per-parse cache | **A.** The shared table also deduplicates across incremental versions and trees. An `AppContext` switch disables sharing. |
| 23 | Milestones | M0/M2/M9 | M0/M2/M9/M10/M11 | **Merged in §21**: core, edits, generation and incremental parsing in M2; formatter presets, linter, IDE services and chunked lists in M9; embedded editing in M6 and M10; script-mode incremental parsing in M11. |

---

## 2. Guarantees

Each guarantee has a gate in §20.

- **G1 Round trip.** `tree.GetRoot().ToFullString() == text` for every parse: any input, mode and recovery, including U+0000 and lone surrogates.
- **G2 Exact diagnostics.**
  - Verified trees report PostgreSQL's FirstError (message, SQLSTATE, cursor, detail, hint), its ordering, and the reachable NOTICE/WARNING list, as the oracle contract requires.
  - Unverified trees report exactly the diagnostics of their trusted statements.
  - `Verify()` restores G2 for the whole tree.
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
- **G7 Valid SQL generation.** A tree built through `SyntaxFactory` or `Sql` and printed with `ToSql()`:
  - re-lexes token for token (kinds, values, `_LA` and UESCAPE);
  - reparses without diagnostics into a `Semantic`-equivalent tree;
  - is sampled against the oracle's location-stripped `nodeToString`.
- **G8 Embedded edits round-trip.**
  - The re-encoded host literal decodes exactly to the new embedded text.
  - Host changes stay inside the literal, plus at most one separator space.
  - The changes are minimal when the quoting style is kept.
- **G9 Formatting is safe.** For the formatter and `NormalizeWhitespace`:
  - `Parse(Format(x))` is `Semantic`-equivalent to `Parse(x)`;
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
- **Removed from the plan:**
  - the source-backed token table;
  - the per-tree position tables;
  - the missing-token side table;
  - lazy gap trivia;
  - the handle-based `SyntaxToken`;
  - `SyntaxList.AsSpan`;
  - the v2 document and its "two tree outputs" option.

---

## 4. Green layer (internal, `PostgreSQL.Parser.Syntax.InternalSyntax`)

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
- Synthesized regions are covered by the trust rule.
- Invisible text exists only on EOF.

### 4.4 Lists [roslyn shapes, plus chunking]

| Elements | Green shape | Size (x64) |
|---|---|---|
| 0 | `null` slot | 0 |
| 1 | the element itself (separated lists too) | 0 |
| 2 / 3 | `List2` / `List3` (node-cacheable) | 48 / 56 B |
| 4–9 | `ListMany(ArrayElement<GreenNode>[])` | 40 + 24 + 8n |
| 10–4095 | `ListLots`: `int[]` offsets, O(1) `GetSlotOffset`, binary-search `FindSlotIndexContainingOffset` | + 24 + 4n |
| ≥ 4096 | `ListChunked`: a 256-way B+-tree; leaves are `ListLots` with ≤ 256 children; inner nodes hold child references, cumulative slot counts, cumulative widths and statement aggregates (counts of unverified and non-self-contained statements, for §7.5) | O(log n) indexing; a splice copies one leaf (2 KB) and one inner node per level |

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
| `StringToken` | 56 B | + cached decoded value for every string form: standard, E, U&, B, X, N, dollar, continuation segments |
| `MissingToken(kind)` | 24 B singleton (40 B with trivia after edits) | recovery; zero width |

- **Kind and LexicalKind.**
  - `Kind` is the syntactic role. Name slots (ColId, ColLabel, BareColLabel, …) always hold `IdentifierToken`; `LexicalKind` is what the lexer produced, for example `ActionKeyword`.
  - Keywords in keyword positions have `Kind == LexicalKind`.
  - `_LA` forms never appear in the tree.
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
  - It appends `TokenData` to a rented array until at least 16 KB have been lexed and it reaches a `;` with an empty bracket stack and psql begin-depth 0, or EOF.
  - `EnsureAvailable(k)` extends it: for missing-`;` recovery, unbalanced brackets, `Peek` beyond the window, and the filter's UESCAPE look-ahead.
  - Bracket partners (`Aux`) inside a window are always complete, because windows end only where the stack is empty. An unmatched `(` extends the window to EOF.
  - `Compact()` drops a completed statement's entries.
- **Memory.** Transient memory is O(largest statement + 16 KB), and nothing is retained. That is about 250 MB less than eager `TokenData` for a 100 MB dump [measure].
- **Large-stack preselection** (bracket or prefix-operator depth > 200) is decided per window.
- **Gate:** windowed lexing equals eager lexing (tokens, flags, `Aux`, lexer diagnostics) on all corpora and fuzz inputs, including with a chunk size of 3.

### 5.2 Clean boundaries [design, fix]

- **Definition.** A *clean boundary* is either offset 0, or the full end (after its trailing trivia) of a present `;` that terminates a top-level RawStatement, **where the lexer's bracket stack is empty after that `;`**.
- **What holds there:**
  - the lexer is in INITIAL with an empty bracket stack;
  - the filter holds no look-ahead;
  - the parser state is canonical (I1, §6.4).

  Text after a clean boundary cannot change bracket partners before it, and vice versa.
- **Parse-info flags.** `StatementParseInfo` records:
  - `EntryClean`: the boundary before the statement is clean;
  - `ExitClean`: the boundary after it is clean, which implies `EndsWithSemicolon`.

  A statement with both flags is **self-contained**.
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
- **Look-back consequence.** The trailing scan of P reads at most two characters past the point where it stops, to recognize `--` and `/*`. This determines the incremental look-back in §10.1.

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

- **Expected:** about 65 B per token, about 10 B per character.
- **Ceilings:** 12 B/char allocated and 10 B/char retained, excluding the source text. Both are re-based at M2.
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
        maxLrAboveBase: checked((ushort)(_maxLr - s.LrBase)),
        flags: InfoFlags(semi, entryClean: s.Clean,
                         exitClean: semi is { IsMissing: false } && _w.BracketStackEmptyAfter(_pos - 1), _hitLrLimit),
        diagnostics: _diags.DrainStatement(s.CoreIndex, s.FullStart, _options.MaxDiagnosticsPerStatement)));
```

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
  - the expected sets, as computed for `Diagnostic.Expected`;
  - the `(NameCategory, role)` of every `EatName` reached at the virtual EOF.
- This is a library feature, not PostgreSQL-defined behaviour.

---

## 7. Diagnostics

### 7.1 Per-statement parse info

```csharp
internal readonly struct StatementParseInfo        // inline in the green RawStatement (MODE roots: inline in the root)
{
    public readonly int CoreTokenCount;            // core tokens owned (the UESCAPE triple counts 3; ';' included)
    public readonly ushort MaxLrAboveBase;         // ≤ 10 000
    public readonly byte LrBase;                   // 1 or 3 (+1 in MODE parses)
    public readonly ParseInfoFlags Flags;          // HasInfo | EndsWithSemicolon | EntryClean | ExitClean | HitLrLimit
    public readonly ParseDiagnostic[]? Diagnostics;// sorted by (RelCoreIndex, Phase, Sequence); null if none; capped
}
internal sealed record ParseDiagnostic(DiagnosticId Id, DiagnosticSeverity Severity, SqlState SqlState,
    string Message, string? Detail, string? Hint, int RelCoreIndex, DiagnosticPhase Phase, int Sequence,
    int RelLocation /* from the statement's full start; -1 = no position */, int RelSpanStart, int SpanLength,
    bool IsPostgresCompatible, string? Expected);
```

Messages are position-independent: `at or near "x"` carries the token's text.

### 7.2 Tail info

- The root holds `TailParseInfo` for diagnostics keyed to EOF or past the last statement, such as an unterminated `/*` or the NUL warning.
- Its positions are relative to **EOF's full start** [fix], so an old EOF can be spliced after an edit.

### 7.3 Ownership and keys

- A diagnostic belongs to the statement whose parse first *requested* its RaiseIndex token. This includes lexer diagnostics; `horizon(k)` is unchanged.
- `RelCoreIndex = RaiseIndex − first core index`. It can be ≥ `CoreTokenCount` (read-ahead past a missing `;`) or −1 (MODE horizon).
- **Per-statement cap:** the first N diagnostics by key, never dropping anything keyed at or before the statement's first Error. The cap is deterministic per statement.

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
   - `MaxDiagnostics` is applied last and never drops anything keyed at or before `FirstError`.

- **Cost:** O(#statements with diagnostics × log m + d log d).
- The keys depend only on statement order, so reused statements need no adjustment.

### 7.5 Edited trees: verification status and the trust rule [design, fix]

- **`IsVerified`.** `SyntaxTree.IsVerified` is true exactly when the root carries `TailParseInfo` and has no `ContainsUnverified`.
  - Verified: trees from `Parse`, `WithChangedText` and `Reparse`, and text-preserving rebuilds (annotations, `TrackNodes`).
  - Unverified: `WithSlots`, `Update` and the factories create statements and roots without parse info.
- **Trust rule.** In an unverified tree, statement k is **trusted** if all of these hold:
  - **(a) Self-contained:** its info has `EntryClean ∧ ExitClean`.
  - **(b) Clean boundary before it in the current tree:**
    - either k = 0, or statement k − 1 ends with a present `;` and the bracket stack is empty there;
    - this is decided by a walk in statement order that simulates the bracket stack only over untrusted statements, because trusted ones leave it unchanged;
    - chunk aggregates skip chunks whose statements are all trusted.
  - **(c) LR base still fits:** `base(k) == LrBase`, or `¬HitLrLimit` and `base(k) + MaxLrAboveBase` stays within YYMAXDEPTH. Only index 0 has base 1.
- **What unverified trees report.** Exactly the trusted statements' diagnostics. A self-contained statement's keys all lie inside the statement. `FirstError` is authoritative only when `IsVerified`, and tail diagnostics are reported only by verified trees.
- **Why the rule is exact.** A trusted statement starts in the canonical state, with the same tokens and the same base as in its original parse (L1–L3, §10.3).

### 7.6 Verify and Reparse

- **`Reparse()`** runs the statement blender (§10) on the current text. The dirty statements are the untrusted and the annotated ones; annotations do not survive reparsing, as in Roslyn. The result is verified and equals `Parse(text)` (G3).
- **`Verify(SyntaxEquivalence roundTrip = Structural)`** returns `VerificationResult(SyntaxTree Reparsed, ImmutableArray<Diagnostic> Diagnostics, Diagnostic? FirstError, bool RoundTrips, ImmutableArray<TextSpan> Mismatches)`. `RoundTrips` compares each reparsed statement with the edited one, ignoring elastic trivia.
- **`SyntaxNode.VerifyRoundTrip(mode)`** checks a fragment through its category's entry point:
  - a statement through `Parse`;
  - a type name through TYPE_NAME mode;
  - an expression through the library's `ParseExpression` (a_expr, then EOF).

### 7.7 Node-level queries and the public record

- `node.GetDiagnostics()`, `ContainsDiagnostics` and `ContainsErrors` find the enclosing statement with `FindSlotIndexContainingOffset` (O(log m)) and filter its diagnostics by span (O(log d)).
- The public `Diagnostic` record has these fields:
  - Id, Severity, SqlState, Message, Detail, Hint, Span;
  - PgCursorPosition (1-based code points; 0 = none);
  - IsPostgresCompatible, IsReachedByPostgres, Expected.

---

## 8. Red layer and `SyntaxTree` (`PostgreSQL.Parser.Syntax`)

### 8.1 `SyntaxNode` (48 B) [roslyn layout]

- **Fields:** `Green`, `_parent`, `_syntaxTree` (set on the root and cached lazily elsewhere by an iterative upward walk) and `Position`. Category bases are `closed`.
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
    public static SyntaxTree Create(SyntaxNode root, ParseOptions? options = null);   // verified only if the root is a parsed root
    public ParseOptions Options { get; }  public RawParseMode Mode { get; }  public bool IsVerified { get; }
    public RootSyntax GetRoot(CancellationToken ct = default);
    public SourceText GetText(CancellationToken ct = default);       // parsed: the input; edited: written lazily, cached
    public ImmutableArray<Diagnostic> Diagnostics { get; }  public Diagnostic? FirstError { get; }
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
| `GetDiagnostics(node)` | O(log m + log d) |
| trust walk, `Verify`, `Reparse` | O(untrusted text + log m per splice); flat root lists (< 4096 statements) add O(m) |
| `ReplaceNode(s)` with k targets | O(k·depth + copied slots); for one list element, O(leaf + height) |
| `GetChanges` between versions | O(changed region × depth) |
| `WithChangedText` | O(relexed + reparsed text + log m per splice) |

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

---

## 9. Text and positions (`PostgreSQL.Parser.Text`)

```csharp
public abstract class SourceText
{
    public static SourceText From(string text);  public static SourceText From(TextReader reader, int lengthHint = -1);
    public abstract int Length { get; }  public abstract char this[int position] { get; }
    public abstract void CopyTo(int sourceIndex, Span<char> destination);
    internal abstract bool TryGetSpan(TextSpan span, out ReadOnlySpan<char> chars);  // zero-copy for StringText
    public TextLineCollection Lines { get; }       // breaks: CRLF (one break), CR, LF only
    public int FirstNulPosition { get; }           // -1 if none: PostgreSQL's C-string boundary
    public virtual SourceText WithChanges(params ReadOnlySpan<TextChange> changes);   // ChangedText: rope + change chain
    public virtual IReadOnlyList<TextChangeRange> GetChangeRanges(SourceText oldText);
    public bool ContentEquals(SourceText other);
}
public enum PositionEncoding { Utf16, Utf8, Utf32 }   // LSP 3.17 positionEncoding
```

- **Line terminators.** Only CRLF, CR and LF end a line: they are LSP's terminators and the only newlines PostgreSQL knows. Unlike Roslyn, U+2028, U+2029 and U+0085 are not line breaks.
- **Line map.** `ChangedText` updates line starts incrementally: lines before the change are copied, lines inside it are recomputed, and lines after it are shifted with a vectorized add.
- **LSP positions.**
  - `GetLinePosition` and `GetOffset` follow LSP clamping: a character past the end of the line clamps to the line end, and a UTF-16 position inside a surrogate pair clamps to the start of the pair.
  - UTF-8 and UTF-32 columns are computed per line.
- **PostgreSQL cursor positions.**
  - A position is 1-based, in code points of the sent buffer, counted from the segment start.
  - Conversion is O(1) after an O(n) per-4K-block surrogate prefix count.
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
Blend(old, newText, change r (may be empty), extraDirty):
  if old.Mode ≠ Default ∨ old.Options.Recovery = StopAtFirstError ∨ options differ: return Parse(newText)
  δ := r.NewLength − r.Span.Length;  Map/Unmap shift offsets after the change by δ
  reusable(S) := ¬S.ContainsAnnotations ∧ (old.IsVerified ? HasInfo(S) : Trusted(S))          // §7.5
  dirty := statements whose full span meets [max(0, r.Start − 2), r.Span.End] ∪ extraDirty ∪ { S : ¬reusable(S) }
  for each maximal dirty run, left to right:
     k := first statement of the run;  while k > 0 ∧ ¬CleanBefore(k): k −= 1
     position window and lexer at Map(FullStart(S_k)) with fresh lexer/filter/bracket state; LR base = (k = 0 ? 1 : 3)
     loop: parse one top-level statement into `fresh`
        if the new position b is a clean boundary ∧ b ≥ Map(end of the dirty run):
           j := old statement with FullStart(S_j) = Unmap(b)  (O(log m)), or the old EOF
           if found ∧ CleanBefore_old(j) ∧ reusable(S_j) ∧ LrOk(S_j, its index in the new list):
              append the maximal reusable run S_j … S_u−1 that ends at a clean boundary
              (if it reaches the old EOF: also reuse EOF and TailParseInfo); continue with the next dirty run
  at EOF: append the new EOF and TailParseInfo
  new root := old prefix + fresh runs + reused runs   (chunked splices, O(log m) each)
```

- **Dirty sets by entry point:**
  - `WithChangedText` on a verified tree: only the change.
  - `WithChangedText` on an unverified tree: the change plus the untrusted statements.
  - `Reparse()`: no change; the untrusted and annotated statements.
- **Why `r.Start − 2`.** The trailing-trivia scan after a `;` reads two characters past a boundary: inserting `-` into `;-x` creates a comment. Roslyn's `ExtendToAffectedRange` similarly moves back to the previous token's `Position − 1`. A present `;` is otherwise a lexical barrier (L2), so E's two-token look-back is not needed.

### 10.2 Reusability and alignment

- A reused statement keeps its green, its parse info and its leading trivia. The alignment `b − δ = old full start` guarantees that the new parse's trivia split before it equals the old one.
- Only the first statement of a reused run can change its LR base, between index 0 and index ≥ 1; `LrOk` checks it. Later statements keep base 3.
- A boundary created by missing-`;` recovery is never a restart or splice point, because it is not clean. Spill-over diagnostics are therefore never lost or duplicated.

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
  - The `;`'s trailing trivia depends on at most two characters past its end.
- **L3 Independence.** By I1–I3, the parse of a run between clean boundaries is a function of its tokens and its base. It depends on the base only through `MaxLrAboveBase` and `HitLrLimit`.
- **L4 Order.** The view's key order (§7.4) equals the plan's `(RaiseIndex, Phase, Sequence)` order.
- **Theorem.** The blender's result equals `Parse(T_new)`.
  - *Prefix:* the prefix statements end at a clean boundary before `r.Start − 2`. By L2 their tokens and trivia are those of the full parse, and by L3 the full parse reaches the same canonical state there.
  - *Middle:* the new parse from that boundary is the full parse (L1).
  - *Splice:* the splice point b is clean in the new parse and b ≥ the new change end. q = b − δ is a clean old boundary with `T_new[b..] = T_old[q..]`. So the token streams agree (L1), and so do all reused runs (L3, with `LrOk` for the first statement).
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
  - statements at the YYMAXDEPTH boundary, with both bases.

  Every result must be structurally equal to a full parse, with identical diagnostics, and reuse must actually happen for edits in the middle of a file.

### 10.5 Script mode (M11)

- Each psql segment is its own raw_parser call: base 1, with the scanner reset after sending.
- The script blender reuses segments at aligned segment starts that have an equal psql entry state (normal or COPY data).
- Transformed segments (variable interpolation) are reparsed from their sent buffer.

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
        public TRoot ReplaceNode(SyntaxNode oldNode, SyntaxNode newNode);
        public TRoot ReplaceNode(SyntaxNode oldNodeInList, IEnumerable<SyntaxNode> newNodes);
        public TRoot ReplaceNodes<TNode>(IEnumerable<TNode> nodes, Func<TNode, TNode, SyntaxNode> compute) where TNode : SyntaxNode;
        public TRoot ReplaceToken(SyntaxToken oldToken, SyntaxToken newToken);
        public TRoot ReplaceTokens(IEnumerable<SyntaxToken> tokens, Func<SyntaxToken, SyntaxToken, SyntaxToken> compute);
        public TRoot ReplaceTrivia(SyntaxTrivia oldTrivia, SyntaxTrivia newTrivia);
        public TRoot ReplaceSyntax(/* nodes, tokens, trivia with callbacks */);
        public TRoot InsertNodesBefore(SyntaxNode nodeInList, IEnumerable<SyntaxNode> newNodes);   // + After, Tokens, Trivia
        public TRoot? RemoveNode(SyntaxNode node, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
        public TRoot? RemoveNodes(IEnumerable<SyntaxNode> nodes, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
        public bool TryRemoveNode(SyntaxNode node, SyntaxRemoveOptions options, [NotNullWhen(true)] out TRoot? result);
        public TRoot NormalizeWhitespace(SqlFormattingOptions? options = null);
        public TRoot WithAdditionalAnnotations(params ReadOnlySpan<SyntaxAnnotation> a);  public TRoot WithoutAnnotations(string kind);
        public TRoot WithLeadingTrivia(params ReadOnlySpan<SyntaxTrivia> t);  public TRoot WithTrailingTrivia(params ReadOnlySpan<SyntaxTrivia> t);
        public TRoot TrackNodes(IEnumerable<SyntaxNode> nodes);
        public TNode? GetCurrentNode<TNode>(TNode original) where TNode : SyntaxNode;
    }
}
[Flags] public enum SyntaxRemoveOptions { KeepNoTrivia = 0, KeepLeadingTrivia = 1, KeepTrailingTrivia = 2, KeepExteriorTrivia = 3,
    KeepEndOfLine = 0x10, AddElasticMarker = 0x20, KeepComments = 0x40 }
```

### 11.3 Algorithm: iterative path copying [design; Roslyn semantics]

1. Collect the targets' ancestor chains with parent loops into a map `red ancestor → changed slots`.
2. Process deepest first, so that `compute(original, rewritten)` sees rewritten descendants (Roslyn's meaning).
3. Rebuild each affected ancestor with the generated `WithSlots`. List edits splice green lists and choose the shape again; chunked lists copy one leaf per level.
4. Handle separators and residual trivia as Roslyn's `SyntaxNodeRemover` does:
   - remove the following separator, or the preceding one for the last element;
   - move the kept trivia to the next token;
   - inserting into a separated list creates elastic `,` separators.
5. Return a new red root on a new tree with the same options. Rebuilt statements are unverified; annotation and tracking rebuilds are text-preserving.

Roslyn's `SyntaxReplacer` tests every target span at every visited node, which is O(n·k). This algorithm is O(k·depth + copied slots).

### 11.4 SQL-specific rules

- **Node-catalogue rule (MUST).** Every unit that can be inserted or removed as a whole (a clause, an option, `IF [NOT] EXISTS`, an alias, `WITH ORDINALITY`) is a node or an optional slot that owns its introducing keywords. `RemoveNode` and `With…(null)` therefore always leave grammatical text.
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
- **`SyntaxEditor(originalRoot)`** batches Replace, InsertBefore, InsertAfter and Remove; callbacks receive the current version. `GetChangedRoot(ensureLexicalSafety: true)` produces the result.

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
- changes are trimmed to their common character prefix and suffix.

The output is sorted and non-overlapping. Applying it to the old text yields the new text; this is a gate.

### 11.8 Equivalence

```csharp
[Flags] public enum SyntaxEquivalence
{
    Exact = 0, IgnoreTrivia = 1, IgnoreKeywordCase = 2, IgnoreIdentifierSpelling = 4, IgnoreLiteralSpelling = 8,
    Structural = IgnoreTrivia | IgnoreKeywordCase,                                 // the default argument
    Semantic = Structural | IgnoreIdentifierSpelling | IgnoreLiteralSpelling,
}
```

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
public enum NameCategory { ColId, TypeFunctionName, NonReservedWord, ColLabel, BareColLabel, RoleSpec }
public enum QuotingPolicy { PostgresCompatible, Minimal, Always }
public enum NameLengthPolicy { Throw, Truncate, Allow }
public static SyntaxToken Identifier(string name, NameCategory category = NameCategory.ColId,
    QuotingPolicy policy = QuotingPolicy.PostgresCompatible, NameLengthPolicy length = NameLengthPolicy.Throw);
public static SyntaxToken QuotedIdentifier(string name);
public static SyntaxToken IdentifierToken(string text);   // raw: must lex as exactly one IDENT
```

- **What each category accepts unquoted** (gram.y 18019–18055):

  | NameCategory | Accepts unquoted |
  |---|---|
  | ColId | IDENT, unreserved, col_name |
  | TypeFunctionName | IDENT, unreserved, type_func_name |
  | NonReservedWord | IDENT, unreserved, col_name, type_func_name |
  | ColLabel | every keyword |
  | BareColLabel | IDENT and BARE_LABEL keywords |
  | RoleSpec | NonReservedWord minus `public` and `none` |

  gram.y compares the dequoted RoleSpec value, so `"public"` cannot be quoted away; use the PUBLIC pseudo-role node. `none` throws.
- **Rejected:**
  - an empty name;
  - U+0000 or lone surrogates;
  - names of 64 or more UTF-8 bytes, per `NameLengthPolicy` (PostgreSQL would truncate them and emit NOTICE 42622).
- **`PostgresCompatible`** (the default) is `quote_identifier`: a name stays plain iff it matches `[a-z_][a-z0-9_]*` and is not a keyword other than an unreserved one.
  - Its output is valid in ColId, TypeFunctionName, NonReservedWord and ColLabel slots.
  - It is **not** always valid in BareColLabel slots: the 13 AS_LABEL unreserved keywords are left unquoted.
  - So factories validate the slot, and the builder always emits `AS`.
- **`Minimal`** (opt-in):
  - plain per scan.l's identifier characters (a start of `[a-z_]` or ≥ U+0080; continuation also `[0-9$]`), assuming UTF-8, where `downcase_identifier` folds ASCII only;
  - quoted iff the slot's category rejects the keyword;
  - context-dependent restrictions, such as col_name keywords in type contexts, are caught by `Verify`.
- **`Always`** quotes every name, with `""` doubling.
- **Filter hazards** (`WITH ordinality`, `nulls first`, `format json`, `without time`, an alias `uescape` after a U& literal) are fixed at print time (§12.6). The builder avoids them up front where it knows the context, for example CTE names.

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
  - `double` uses the shortest round-trip text; NaN and ±Infinity become `'NaN'::double precision` through `Sql.Lit`.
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
  - `NameCategory.Accepts(token)` for name slots.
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
  - names: `Name`, `Col`, `Table`, `Type(name, typmods)`;
  - values: `Lit(…)`, `Null`, `Param`;
  - expressions: `Binary`, `And`, `Or`, `Not`, `Call`, `Cast`;
  - statement builders: `Select`, `InsertInto`, `Update`, `DeleteFrom`, `With`;
  - extension members: `Eq`, `Ne`, `Lt`, `Le`, `Gt`, `Ge`, `IsNull`, `IsNotNull`, `In`, `Between`, `Like`, and `As` (always emits AS).
- **Parenthesization.** The `Parenthesizer` follows gram.y 845–915, from low to high precedence:

  OR < AND < NOT < IS/ISNULL/NOTNULL < comparison < BETWEEN/IN/LIKE/ILIKE/SIMILAR/NOT_LA < ESCAPE < Op/OPERATOR < `+ -` < `* / %` < `^` < AT < COLLATE < UMINUS < `[ ]` < `( )` < TYPECAST < `.`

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

  This reproduces the plan's cases: `x IS NULL IS NULL` is legal, `a<b<c` gets parentheses, `-2 ^ 2` parses as `(-2)^2`, and `@ a + b` parses as `@ (a+b)`.
- **Set operations and joins.** UNION/EXCEPT bind looser than INTERSECT. Operands with ORDER BY, LIMIT, FOR or WITH are parenthesized. Right-nested joins are parenthesized.
- **Exhaustiveness.** `ExpressionPrecedence.Of(ExpressionSyntax)` is an exhaustive switch over the closed category, so a new expression node does not compile without a precedence entry.
- **Operators.** Opt-in extension operators live in `PostgreSQL.Parser.Building.Operators`. `==` and `!=` are never overloaded.

### 12.6 Printing: `ToFullString` vs `ToSql`

- **`ToFullString()` / `WriteTo`** produce the exact text of the tree.
- **`ToSql(SqlFormattingOptions? o = null)`** (streaming `SqlWriter`) works in three steps:
  1. Resolve elastic trivia with the formatter rules (default `Compact`).
  2. Apply the separator table.
  3. Re-lex the untrusted regions, plus two tokens on each side, with the real lexer and filter, and compare kinds, values, `_LA` rewrites and UESCAPE merges.
     - A filter hazard is fixed by quoting the nearest name token.
     - Any other mismatch is fixed by inserting a space, after which the region is re-checked.
     - A mismatch that remains is a bug: `InvalidOperationException` carrying the mismatch.

  Verified trees print as `ToFullString` directly. Missing tokens throw unless `allowIncomplete: true` is passed.
- **`NeedsSeparator(left, right)`** is generated, total and conservative, and is tested exhaustively over kind pairs × representative texts against the real lexer and filter. A space is needed when:
  1. a word-like left token is followed by a word character or `$`;
  2. `e`/`b`/`x`/`n` is followed by `'`, or `u` by `&`;
  3. an operator character is followed by an operator character (`--`, `/*`, `<>`, `@-`);
  4. the pair is `::`, `:=`, `=>`, `..`, `.` followed by a digit, or a number followed by `.`;
  5. `'` is followed by `'`. This separator must never contain a newline, because that would be quote continuation.

### 12.7 Validity strategy (G7)

1. Tokens are lexically self-consistent by construction.
2. Structure is valid by construction: the exact tier plus the builder.
3. Adjacency is valid by verification (§12.6).
4. On demand, `Verify()` and `VerifyRoundTrip()` check the result.
5. Corpus property tests, with the oracle `nodeToString` stratum, guard against errors that our printer and our parser share.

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
  - KeywordCase (Upper, Lower or Preserve; keyword tokens only, never `ContextualIdentifierToken`);
  - IdentifierCase (Preserve, or Lower for unquoted identifiers);
  - CommaStyle, MaxLineLength, AlignAliases, MaxPreservedBlankLines;
  - Comments (Preserve, or Strip for generated SQL only);
  - FormatErroneousStatements (default false);
  - FormatEmbeddedBodies.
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

**Variants of the engine:**
- `NormalizeWhitespace` is the engine applied to all gaps of the whole tree.
- `ToSql` is the engine applied to elastic gaps only.

### 13.3 The linter

- **Rules.** `SqlLintRule` has a `LintRuleDescriptor` (Id `PGL…`, Title, DefaultSeverity, Category, HelpUri) and registers actions through `LintRegistration`:
  - `RegisterNodeAction<TNode>`, dispatched through a generated kind table;
  - `RegisterTokenAction(kinds)`;
  - `RegisterTriviaAction`, `RegisterTreeAction`;
  - `RegisterEmbeddedTreeAction(language)`.
- **Driver.** `LintDriver.Run` performs one walk per tree. Rules never mutate state, so trees can be linted in parallel.
- **Fixes.**
  - A fix is a tree edit, converted to minimal `TextChange`s by `GetChanges`.
  - FixAll batches edits through `SyntaxEditor` and drops fixes whose spans overlap.
- **Suppression comments** use a configurable prefix (default `pglint`):
  - `-- pglint-disable-next-statement`, `-- pglint-disable-line`;
  - `/* pglint-disable … */ … /* pglint-enable … */`;
  - `-- pglint-disable-file`.

  They are parsed lazily from trivia into an interval map cached per tree (lookups O(log n)). Unused suppressions are reported as PGL9999 (info).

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
- **Folding.** `Folding` covers:
  - statements longer than one line;
  - parenthesized subqueries and CTE bodies;
  - CASE…END and BEGIN ATOMIC…END;
  - dollar-quoted bodies;
  - runs of `--` lines;
  - `--region` / `--endregion` markers.
- **Completion.** `CompletionContext` (§6.7) reports the expected tokens and name roles; a catalog-aware host supplies the actual items.
- **Navigation.** `SyntacticScopes` provides `FindDefinition`, `FindReferences` and `RenameLocal` for:
  - CTEs and FROM aliases, including lateral and nested scopes;
  - window names;
  - output aliases in ORDER BY and GROUP BY;
  - PREPARE, EXECUTE and DEALLOCATE;
  - DECLARE, FETCH and CLOSE cursors;
  - SAVEPOINT, ROLLBACK TO and RELEASE.

  `RenameLocal` quotes each site by its own NameCategory.
- **LSP mapping:**
  - `didChange` → `SourceText.WithChanges` → `WithChangedText`;
  - `publishDiagnostics` → `Diagnostics`, per segment in script mode; code = SQLSTATE or rule id; the PG cursor goes in `data`;
  - `semanticTokens` → the classifier;
  - `documentSymbol` → the outline;
  - `foldingRange`, `selectionRange` → folding and selection ranges;
  - `formatting`, `rangeFormatting`, `onTypeFormatting` → `SqlFormatter`;
  - `codeAction` → fixes and refactorings through `GetChanges`;
  - `completion` → `CompletionContext`;
  - `definition`, `references`, `rename` → `SyntacticScopes`.
- **Document mode.** The default for `.sql` editors is psql script mode, with one FirstError per segment.

---

## 15. Embedded PL trees and the plugin contract (`Embedded/`, `Languages/`)

### 15.1 Model and cache

- **`EmbeddedDocument`** consists of:
  - the host tree and host token, and the language;
  - a position-independent child `SyntaxTree` whose `SourceText` is the decoded body;
  - its `EmbeddedSource` map;
  - `MapToHost`, `TryMapFromHost`, `MapSpanToHost` (which widens to whole escape units);
  - `WithNewEmbeddedRoot`.
- **Cache.** `ConditionalWeakTable<GreenToken, EmbeddedCacheEntry>` is keyed by the green body token's identity plus (language, options). Unchanged bodies are never reparsed across incremental versions and edits, and identical bodies share one parse.
- **Language resolution.** The language comes from the LANGUAGE clause. DO defaults to plpgsql; `LANGUAGE sql` uses the core `sql` language; C and internal bodies are not parsed.
- **Diagnostics.** Embedded diagnostics are separate from host diagnostics and are mapped to host positions.
- **psql segments.** The same host + map + child-tree mechanism models transformed psql segments.

### 15.2 The `EmbeddedSource` unit map

- **Segments.** A literal's raw text is `Seg₀ Gap₁ Seg₁ …`.
  - Each segment is the opening quote (with an E, U& or `$tag$` prefix), the content, and the closing quote.
  - Gaps are continuation whitespace and `--` comments.
- **Units.** Content is split into units:
  - verbatim runs;
  - `''`;
  - E'' escapes: `\b`…, `\\`, `\'`, 1–3 digit octal, 1–2 digit `\x`, `\u` + 4 digits, `\U` + 8 digits;
  - U& escapes `\XXXX` and `\+XXXXXX`, or the same with a custom escape character c, plus `cc`.
- **Map.** A sorted `(rawStart, rawLength, decodedStart, decodedLength)` array with binary search in both directions. Positions inside a unit snap to unit boundaries according to a bias. Dollar bodies use an identity map offset by the length of the opening delimiter.

### 15.3 Re-encoding edits into the host literal

`WithNewEmbeddedRoot(newRoot, BodyEncodingOptions)` is implemented by the core `BodyEncoder`, so plugins never implement quoting:

1. **Compute the edit.** B' = `newRoot.ToFullString()`, and Δ = `GetChanges(oldEmbedded, newRoot)` in decoded coordinates. Δ is minimal because the green trees are shared.
2. **Encode, keeping the original form** (policy `PreserveStyle`):
   - **Dollar `$t$`.** If B' is still valid for `$t$`, the raw changes are Δ shifted by the delimiter length. Otherwise choose a fresh tag (§12.3) and replace both delimiters as well.
   - **Standard `'…'`.** Map each change to raw coordinates, widening to unit boundaries, and encode the new text with `''`. A change that crosses a continuation gap replaces everything from the left segment's content to the right segment's content. Gaps strictly inside the change disappear together with their comments, since those were part of the deleted literal text.
   - **Escape `E'…'`.** As Standard, plus the extension hazard: if an insertion or deletion places an octal digit after an octal unit with fewer than 3 digits, or a hex digit after a 1-digit `\x`, widen the change to that unit and re-encode it canonically.
   - **Unicode `U&'…'`.** The escape character c becomes cc and `'` becomes `''`. The UESCAPE clause is kept.
   - **Other policies.** `Dollar` re-encodes the whole literal as a dollar quote (the "convert to dollar quoting" refactoring); `Standard` re-encodes it as a standard literal.
3. **Verify.** Lex the new token text in isolation: it must be exactly one SCONST (or a USCONST + UESCAPE merge) whose decoded value equals B'.
   - On failure, re-encode the whole affected segment and verify again.
   - Then fall back to a full dollar re-encode with a fresh tag.
   - Failure after that is an internal error.
4. **Adjacency.** If the literal's first character changes, apply the boundary check of §12.6 against the previous token: `AS$f$` would lex as an identifier, so a space is inserted.
5. **Apply the result.** It is a `HostUpdate(TextChanges, NewHostToken, GetNewHostRoot)`. Two paths are equivalent, and a gate checks that:
   - **Structural:** `ReplaceToken` with `StringLiteralToken(newText)`. This is sound because replacing one string constant with another never changes base_yylex classification.
   - **IDE:** TextChanges → `WithChangedText`, which reparses only the routine statement.

### 15.4 Plugin contract for editable embedded trees

- **Registration.** Explicit and immutable, through `ParseOptions.Languages`; AOT-safe.
  - Each registration gets one of 32 raw-kind blocks of 1024 kinds: `0x8000 | block << 10 | local`.
  - Collisions are registration errors.
- **`IProceduralLanguage`:**
  - `Name`, `Aliases`;
  - `Parse(EmbeddedSource, IEmbeddedParseHost, CancellationToken)`.
- **Optional `IIncrementalProceduralLanguage.ParseIncremental(oldTree, newSource, decodedChange, host, ct)`.**
- **Optional `IEmbeddedLanguageServices`:** classifier, outline, formatting rules and lint registrations.
- **Node types.** Plugin nodes derive from `ExtensionSyntaxNode`. The same source generator emits them in extension mode from partial-property declarations: red facades, `Update`/`With*`, factories, the plugin kind enum, visitors and a rewriter.
- **Green building.** Greens are built through a handle-based `EmbeddedSyntaxBuilder`, obtained from `IEmbeddedParseHost`, over `GreenExtensionNode`. Tokens come from the core `TokenBuilder` with the plugin's keyword table and cache namespace.
- **Host services:**
  - the core lexer with a custom keyword table;
  - SQL fragment parsing in the PL/pgSQL expression and assignment modes, returning core green subtrees;
  - type-name parsing;
  - the recursion guard and `StackGuard`, which plugins must use.
- **Containment.** Plugin trees may contain core nodes; core trees never contain plugin nodes.
- **Stability.** Plugin exceptions become diagnostics. The seam is public API and gets its own API review in M6.

### 15.5 Incremental embedded reparse

- A tree from `WithChangedText` keeps its origin: a weak reference to the old tree plus the change range.
- When the host change lies inside the old body's content, it is mapped through the old and new `EmbeddedSource` into a decoded change.
- `ParseIncremental` is called if the plugin supports it; otherwise the body is fully reparsed.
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
| `PgLocation`, validator, trust walk | iterative |
| red child creation | lazy, one level per call |
| `SyntaxTree` lookup, `Ancestors`, `FindToken`/`FindNode`/`FindTrivia` | loops [roslyn] |
| `Descendant*`, `ChildNodesAndTokens`, annotation search, `GetNextToken`/`GetPreviousToken` | pooled enumerator stacks [roslyn SyntaxNode.Iterators, SyntaxNavigator] |
| Replace/Insert/Remove, formatter, `NormalizeWhitespace`, `ToSql`, `Verify`, classifier | explicit stacks |
| public `SqlSyntaxWalker`/`SqlSyntaxRewriter`, user recursion | depth counter → `TryEnsureSufficientExecutionStack` → `StackGuard.RunOnLargeStack` |

**`StackGuard.RunOnLargeStack` contract:**
- It runs on a new thread with `ParseOptions.LargeStackSize`: 256 MB on 64-bit, 64 MB on 32-bit.
- It catches everything, captures it with `ExceptionDispatchInfo`, joins, and rethrows on the caller.
- A cancellable semaphore caps hops at `ProcessorCount`. Nested hops bypass the semaphore, so there is no deadlock.
- If no thread can be started (WASM, sandbox), it throws `InsufficientExecutionStackException`. This is documented and is the only such exception.
- Callbacks may therefore run on another thread; the iterative alternatives exist for thread-affine code.

---

## 17. Source generator and kind manifest

**Inputs** (incremental generator, netstandard2.0; Roslyn pinned to the SDK's compiler):
- `[SyntaxNode]` and `[SyntaxCategory]` partial classes with C# partial properties. A nullable type means an optional slot, and slot order is declaration order.
- Property attributes:
  - `[TokenKinds]`, `[NameSlot(NameCategory, WhenAbsent, Otherwise)]`, `[ExprSlot(ExprContext)]`;
  - `[MinCount]`, `[Flag]`;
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
- visitor entries.

**Per category** (a `closed partial class` at both layers): `private protected` constructors and the generated `Missing{Category}Syntax`.

**Aggregates:**
- the `SyntaxKind : ushort` enum, taken only from the manifest;
- `SyntaxFacts`: canonical, upper and lower texts; keyword categories and bare-label flags; the allocation-free keyword lookup; predicate bitmasks; and the `NeedsSeparator` tables;
- `SlotInfo` tables (name, shape, optional, token kinds, NameCategory, ExprContext, MinCount, weak, format hints);
- visitors, walker and rewriter;
- a test-only `FactoryRebuilder` behind a build constant: a rewriter that rebuilds every node through the full factory, recreating tokens from their values.

**Extension mode:** the same outputs for plugin assemblies (`ExtensionSyntaxNode` facades, the plugin's kind enum in its block, the plugin's visitors).

**Kind manifest:**
- Append-only, with explicit numbers: 1 = List; 2–999 tokens and trivia; 1000–2999 keywords (stable, independent of kwlist order); 3000+ nodes.
- Generator errors are raised for a missing entry, renumbering or reuse. Deleted kinds stay as `[Obsolete]`.
- Tests compare the manifest with `Shipped.txt`, and the keyword entries with the REL_19 `kwlist.h`.

**Generator tests:** snapshots of the emitted code; incrementality (other nodes stay cached after a slot edit); warnings-as-errors compilation; `WithSlots`/`GetSlot` round trips for every kind.

---

## 18. Thread safety

- **Greens** are immutable after construction. Their value caches are benign races written with `Volatile.Write`.
- **Red children** are created with `Interlocked.CompareExchange`, so there is exactly one red child per slot. Weak slots use Roslyn's CAS loop.
- **`SyntaxTree` lazy members** (text, line map, diagnostics view, code-point index, trust walk) are CAS-published through `field`.
- **Global caches** (singletons, the shared token table, `StringTable`, the node cache) are lock-free and lossy, and every hit is verified. The local first-level tables belong to the pooled parser.
- **Parsers** are pooled per thread and never shared. The large-stack worker receives its parser instance explicitly.
- **Determinism:** the same text and options give green trees that are structurally equal (object sharing may differ) and identical diagnostics, on every thread and stack path.

---

## 19. Performance targets and benchmarks

All targets are [measure] and are re-based at M2.

| Metric | Target |
|---|---|
| Lex to `TokenData` | ≥ 300 MB/s |
| Parse to green (warm, one thread, regress corpus) | ≥ 50 MB/s floor, 70 MB/s goal; ≥ 1× `raw_parser` |
| Allocated / retained (green; source text excluded) | ≤ 12 / ≤ 10 B per character (about 65 B per token expected) |
| Allocation-free tokens (tier 0 + tier-1 hits) | ≥ 75 % (asserted in the `PGPARSER_STATS` build) |
| Red materialization | ≤ 10 B per character; ≥ 25 M nodes/s |
| Incremental one-character edit (10 MB script, statements ≤ 4 KB) | p50 < 0.5 ms, p99 < 2 ms (met at M9, once lists are chunked) |
| `ToFullString` (verified / edited) | ≥ 2 GB/s / ≥ 300 MB/s |
| `NormalizeWhitespace` / `ToSql` | ≥ 25 / ≥ 150 MB/s |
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
  - `ToFullString` (verified and edited); `NormalizeWhitespace`; `ToSql`;
  - `ReplaceNode` at depth 1, 100 and 1M; `RemoveNodes(1000)`; `IsEquivalentTo`; `GetChangedSpans`;
  - `WithChangedText` keystroke streams (p50/p99) on 1, 10 and 50 MB scripts, including an unbalanced-bracket stream;
  - `Verify` after edits;
  - parallel parsing; cold start.
- **Corpora:** regress, contrib, a pg_dump of the regression database, TPC-H/DS, a generated 10 MB DML script, a 50 MB schema dump, and the pathological generators.
- **Baselines:**
  - `pgo_bench` (`raw_parser`) on identical batches;
  - Roslyn's `CSharpSyntaxTree.ParseText` over `refs/roslyn/src/Compilers/CSharp/Portable`, on the same machine and configuration, as a reference point, not a gate.

  Both are recorded in `docs/perf.md` and the README.
- **CI gate:** ±10 % in time and allocation against stored results; cache hit-rate floors are asserted.

---

## 20. Tests and gates (100 % unless noted)

1. **G1 round trip** on every corpus record, mutant, fuzz input and mode, including recovery trees, U+0000 and lone surrogates. The green validator (§4.7) runs after every parse and edit.
2. **Statement independence** (§6.4): standalone runs with base 1 and 3 equal the in-context ones. This replaces `S_bad; S_ok`.
3. **Windowed lexing equals eager lexing**, including with 3-character chunks.
4. **Incremental parity** (§10.4), with the reuse-happened performance guard.
5. **Edited-tree exactness:**
   - after random tree edits, `Reparse()`/`Verify()` equal `Parse(ToFullString())`;
   - the trust rule never reports a diagnostic that the full parse lacks, nor with a different key or position.
6. **Factory round trip:**
   - `FactoryRebuilder` runs over every error-free corpus statement, rotating quoting policies, literal styles and keyword case;
   - then `NormalizeWhitespace` with random options, then `Parse`;
   - the result must have no diagnostics, be `Semantic`-equivalent, and re-lex token for token;
   - an **oracle stratum** compares the location-stripped `nodeToString` of the original and of the regenerated SQL.
7. **`Sql` builder fuzz:** operator form × slot role × child form, set operations and joins; checked by our parser and sampled against the oracle.
8. **Quoting and literal fuzz:**
   - all keywords × NameCategory × policy;
   - names of 63 and 64 bytes; U+0000 rejection;
   - dollar-tag look-alikes and a trailing `$tag`;
   - E'' extension hazards;
   - non-BMP characters.
9. **Separator table:** every kind pair × representative texts × {no space, one space}, checked against the real lexer and filter.
10. **Edits:**
    - remover, inserter and replacer semantics: separators, `MinCount`, optional slots, `KeepComments`;
    - tracking survives rewrites;
    - `GetChanges` applies correctly and stays within the minimality bound.
11. **Formatter:** for every preset, idempotence, `Semantic` preservation, comment-multiset preservation, and range formatting that edits only inside the range. Erroneous statements are left untouched by default.
12. **Embedded edits:**
    - decode(encode(s)) = s for every style;
    - host changes lie inside the literal (± one space);
    - the structural and text paths are equivalent;
    - the style is kept unless a dollar collision occurs.
13. **LSP positions:**
    - CRLF, lone CR, U+2028 (not a break);
    - surrogates and clamping in UTF-8, UTF-16 and UTF-32;
    - PostgreSQL cursor round trip, including transformed segments.
14. **Doubling tests** with deterministic operation counters, for every API in §8.5, on 1M-deep chains, 1M-element lists and 500k-statement scripts.
15. **Stack tests** on a 1 MB-stack thread:
    - every library operation on 1M-deep trees completes;
    - walker hops and exception marshalling work.
16. **Concurrency:** 32 threads race red creation, `Diagnostics`, the trust walk and `EnumerateTokens` on one tree, with identical results.
17. **Shape tests:** the whole suite runs with the chunk threshold at 8.

---

## 21. File layout and milestones

**Directories under `src/PostgreSQL.Parser`:**

| Directory | Contents |
|---|---|
| `Text/` | SourceText, ChangedText, LineMap, PositionMapping |
| `Syntax/` | red types, SyntaxTree, annotations, equivalence |
| `Syntax/InternalSyntax/` | greens, caches, chunked lists |
| `Syntax/Editing/` | replacer, remover, list editors, SyntaxEditor, tracking |
| `Syntax/Factory/` | tokens, names and quoting, literals and the encoder, trivia |
| `Building/` | Sql, Parenthesizer, ExpressionPrecedence, opt-in Operators |
| `Formatting/` | options, engine, rules, separators, SqlWriter and verifier |
| `Linting/` | rules, driver, suppressions, fixes |
| `Ide/` | classification, outline, folding, navigation, completion, scopes |
| `Incremental/` | statement blender, TokenWindow integration |
| `Embedded/` | EmbeddedSource, EmbeddedDocument, cache, BodyEncoder |
| `Diff/` | `GetChanges` |

The existing `Lexing/`, `Parsing/`, `Diagnostics/`, `Languages/` and `Scripting/` stay. `src/PostgreSQL.Parser.LanguageServer/` is an optional reference host.

**Milestones:**
- **M0:**
  - green/red infrastructure;
  - the generator emitting both layers, `WithSlots`, `Update`/`With*`, factories, visitors, walker, rewriter and `SlotInfo`;
  - the kind manifest ranges and `Shipped.txt`;
  - the `StackGuard` and `SourceText`/`TextWindow` skeletons;
  - a C# 15 smoke test of a closed base with an open same-assembly seam derived from another assembly.
- **M1:**
  - `TextWindow` lexing with `NeedMore`;
  - `TokenWindow` with bracket-stack recording;
  - the trivia scanner and split rules;
  - `TokenBuilder` tiers and caches; green tokens and trivia;
  - gates: windowed ≡ eager lexing; token-level round trip.
- **M2:**
  - the vertical slice built as green/red trees;
  - `StatementParseInfo`, the diagnostics view, `IsVerified` and the trust rule;
  - `WithChangedText` with the parity gate; `Verify`/`Reparse`;
  - the editing APIs, annotations, tracking, `SyntaxEditor` and `GetChanges`;
  - validated factories and the `Sql` builder for the slice;
  - `ToSql` with the separator table and verifier; `NormalizeWhitespace` with basic rules;
  - the `FactoryRebuilder` and oracle `nodeToString` gates;
  - benchmarks re-based.

  The API review then freezes the editable public API.
- **M3–M8:** each area adds its node metadata (NameCategory, ExprContext, MinCount, DeclaresObject, Format hints), the node-catalogue audit, `Sql` builder coverage, and factory round-trip and incremental strata. M6 also delivers the plugin seam, the `EmbeddedSource` unit map, the `BodyEncoder` and `EmbeddedDocument`.
- **M9:**
  - `ListChunked` and chunked weak red lists; the large-script latency targets are met here;
  - cache tuning;
  - the formatter engine and presets;
  - the linter;
  - IDE services and the LSP mapping;
  - the optional reference LSP host;
  - the Roslyn baseline;
  - samples for every use case.
- **M10:** editable embedded PL/pgSQL trees, incremental embedded reparse, and PL/pgSQL classifier, outline and formatting hooks.
- **M11:** psql meta-commands and segment-granular incremental reparse in script mode.

---

## 22. Risks

1. **Allocation and throughput.** The green tree allocates more than the source-backed design. Mitigations: tier-0 singletons, A/B switches, token-only leaves in the node catalogue, and re-baselining at M2.
2. **Cache hit rates** may be low on comment- or literal-heavy inputs. They are measured per corpus, and the tiers are tuned.
3. **Shared-cache contention** at 32 cores could undermine the scaling target. Mitigations: local first-level tables, shared writes only on misses, and an `AppContext` switch.
4. **I1–I3 fragility.** Any parser state that survives a clean boundary silently breaks incremental parity, the trust rule and `Reparse`. Mitigations: the standalone-vs-in-context gate from M2 on, and differential fuzzing.
5. **L2 completeness.** An unknown flex look-ahead across `;`, or a trailing-trivia dependency beyond two characters, would break G3. Mitigation: dedicated relex fuzz at random boundaries.
6. **Unbalanced brackets** make incremental parsing O(text after the bracket) until the bracket closes, which is noticeable while typing in large files. Mitigations: benchmark it; bracket-summary monoids later if needed.
7. **Huge single statements** reparse in O(statement) per keystroke, because sub-statement reuse is deferred.
8. **Unverified-tree semantics may surprise users**: edited trees report only trusted statements, and `FirstError` is not authoritative. Mitigations: `IsVerified`, documentation and IDE guidance.
9. **Printer and factory bugs** (quoting, dollar tags, the separator table, the precedence table, filter hazards) could produce invalid SQL or injection. Mitigations: property tests, exhaustive pair tests, and the oracle `nodeToString` stratum against common-mode errors.
10. **`Minimal` quoting** assumes UTF-8 and context-free name acceptance; it is opt-in and checked by `Verify`.
11. **Large-stack hops** run user callbacks on other threads; on thread-less platforms they throw. Mitigation: iterative alternatives.
12. **Chunked lists** and chunked weak red lists add indexing complexity. Mitigations: the whole suite at threshold 8, and the narrow slot abstraction.
13. **The plugin seam** (`ExtensionSyntaxNode`, `EmbeddedSyntaxBuilder`, kind blocks) becomes public API, and the generic green node is slower than generated core greens.
14. **Owned token strings** duplicate large literals such as multi-MB function bodies (2× memory, LOH).
15. **Annotations** stored in a `ConditionalWeakTable` have performance cliffs under heavy `TrackNodes` use.
16. **Windowed and rope-backed lexing** must equal eager lexing exactly; `NeedMore` restarts are a new bug surface. Mitigation: the chunk-size-3 gate.
17. **The large generated API surface** (factories, `With*` and `Update` for about a thousand node kinds) costs assembly size and IntelliSense noise; it is validated under trimming and AOT.
18. **C# 15 closed classes, unions and a two-layer incremental generator** carry compiler and tooling maturity risk. Snapshot and incrementality tests are pinned to the SDK compiler.


### planSection

### Syntax tree: Roslyn-style editable two-layer tree (DECIDED, user 2026-10-02)
Specs: `docs/design/syntax-tree.md` (layers, diagnostics, incremental reparse) and `docs/design/editing-and-ide.md`
(factory, editing, SQL generation, formatter/linter/IDE foundations). One tree serves validation, analysis, formatter,
linter with fixes, refactorings, SQL generation and IDE/LSP. Supersedes the source-backed v1 tree and the v2 document.
- **Pipeline**: `SourceText` → `TextWindow` → lexer (resumable in INITIAL) → `TokenWindow` (pooled, transient
  `TokenData`, never retained) → filter → RD parser → `TokenBuilder` + generated green factories → green root →
  `SyntaxTree` → lazily created red nodes.
- **Green layer** (internal, position-independent; shared across trees, incremental versions and threads):
  - `GreenNode` 24 B [Roslyn]: ushort kind, 12 flag bits + 4-bit slot count, int full width. Nonterminals (32 B) also
    cache their leading/trailing trivia widths, so `Span` stays O(1) on 1M-deep left-associative chains.
  - Tokens own text and trivia: `FixedToken` singletons (punctuation; keywords spelled UPPER or lower), `TextToken`,
    `Identifier`/`Integer`/`StringToken` (lazy `ValueText`), `ContextualIdentifierToken` (a name spelled like a
    keyword: `Kind = IdentifierToken`, `LexicalKind` = the keyword), `MissingToken`. `U&… UESCAPE 'c'` is one token
    whose trailing trivia ends in protected structured `UescapeClauseTrivia` (failed merge: clause, missing string).
  - Trivia items [Roslyn]: whitespace, EOL, `--` and nested block comments, `InvisibleTextTrivia` (after U+0000),
    `SkippedTokensTrivia`, `SkippedTextTrivia` (StopAtFirstError remainder), elastic markers. Trailing trivia ends
    after the first EOL; skipped runs open the next present token's leading trivia.
  - Lists [Roslyn shapes]: null, the element, List2/3, ListMany, ListLots (≥ 10, offsets), ListChunked (≥ 4096:
    256-way B+-tree with cumulative widths; O(log n) lookup and splice; no LOH arrays).
  - Dedup [Roslyn QuickScanner/LexerCache/SyntaxNodeCache]: tier-0 singletons per (kind, spelling, trailing shape),
    tier-1 text-keyed token cache (kind + full text ≤ 42 chars; local 2K, shared 64K, lossy), trivia cache,
    `StringTable`, node cache for plain ≤ 3-slot nodes. Bounded, lock-free, switchable for benchmarks.
- **Red layer** (public): `SyntaxNode` 48 B (green, parent, tree, position), children created lazily with CAS;
  structs `SyntaxToken` (24 B), `SyntaxTrivia` (40 B), `[Union] SyntaxNodeOrToken` (non-boxing `TryGetValue`);
  struct lists; weak red children for statement lists, BEGIN ATOMIC bodies and lists ≥ 4096. Category bases are
  `closed` in both layers; one open seam, `ExtensionSyntaxNode`, lets PL plugin assemblies add node types.
- **Diagnostics** live neither on nodes nor on tokens. Each green `RawStatement` stores `StatementParseInfo` inline:
  core-token count, LR base and peak, flags (EndsWithSemicolon, EntryClean, ExitClean, HitLrLimit) and its
  diagnostics keyed `(RelCoreIndex, Phase, Sequence)` with positions relative to its full start (per-statement cap).
  EOF diagnostics sit in the root's tail info, EOF-relative. The tree view merges in statement order, moves keys
  that fall outside their statement into the neighbour (EOF = pseudo-statement m), then derives FirstError,
  NOTICE/WARNING reachability and `MaxDiagnostics`.
- **Verified vs edited trees**: `Parse`, `WithChangedText` and `Reparse` give verified trees (exact PG diagnostics).
  Edits rebuild greens without parse info (`IsVerified = false`); such trees report only *trusted* statements
  (self-contained in their original parse, clean entry in the current tree, LR base still fits). `Verify()` reparses
  the rest and checks the round trip. Text-preserving rebuilds (annotations, tracking) keep parse info.
- **Incremental reparse** (statement-granular, exact; not Roslyn's token blender): a *clean boundary* is the input
  start or a present top-level `;` after which the lexer's bracket stack is empty. Restart at the clean boundary
  before the statement containing `change.Start − 2`; parse until a clean boundary past the change aligns with an
  old statement start; splice maximal runs of reusable statements (parse info, no annotations, LR base fits
  YYMAXDEPTH); resume after them; reuse the old EOF and tail info when reached. Proof: lexical-barrier and
  statement-independence lemmas (invariants I1–I3). Gate: incremental ≡ full parse for random edits on all corpora.
- **Text**: `SourceText` (`StringText`, rope `ChangedText`, change ranges, incremental line map; breaks CRLF/CR/LF
  only); UTF-16 positions with UTF-8/UTF-32 LSP mapping; PG cursor = 1-based code points in the sent buffer.
- **Editing** [Roslyn semantics, iterative implementation]: generated `Update`/`With*`/`Add*`/`With{Flag}`/
  `WithSlots`; `ReplaceNode(s)`/`ReplaceToken(s)`/`ReplaceTrivia`, `Insert*Before/After`, `RemoveNode(s)`
  (+ `KeepComments`), annotations (ConditionalWeakTable + flags), `TrackNodes`, `SyntaxEditor`, `GetChanges`/
  `GetChangedSpans` (green-identity diff). Bottom-up path copying, O(k·depth). Node-catalogue rule: an optional unit
  owns its introducing keywords.
- **SQL generation**: validated `SyntaxFactory` (token kinds, slot types, `NameCategory`, `MinCount`); identifiers
  quoted `PostgresCompatible` (= `quote_identifier`) by default, `Minimal`/`Always` opt-in, NAMEDATALEN overflow and
  U+0000 rejected; string styles Standard (default), Escape, Dollar (exact tag rule), AsciiOnly (U&), Auto;
  validated numbers, operators and comments. `Sql` builder with gram.y precedence parenthesization and b_expr/c_expr
  slot contexts. `ToSql()`: elastic trivia resolved by formatter rules, generated separator table, then a
  lexer+filter re-lex of untrusted regions with fix-ups (quote a name for `_LA`/UESCAPE hazards). `ToFullString()`
  stays exact.
- **Formatter/linter/IDE foundations**: one iterative formatter engine (token-pair spacing and indentation rules,
  hard lexical constraints, presets, minimal TextChanges); `NormalizeWhitespace` = the engine over all gaps; linter
  driver with fixes and suppression comments; classification, outline, folding, selection ranges, completion
  context, syntactic scopes, LSP mapping. Editors default to psql script mode.
- **Embedded PL trees**: child trees cached by green body token; `EmbeddedDocument` with an `EmbeddedSource` unit
  map; edits re-encode into the host literal keeping its quoting style (fresh dollar tag on collision, E'' escape
  widening, single-token re-lex check) and reach the host via `ReplaceToken` or TextChanges.
- **Stack safety**: no library algorithm recurses (WriteTo, equivalence, navigation, edits, formatter, writer, diff,
  PgLocation); public walkers/rewriters guard depth and hop to a large-stack thread with exception marshalling.
- **Generator** (partial-property model): both layers, `WithSlots`, `Update`/`With*`, validated and convenience
  factories, internal green factories (node cache), visitors/walker/rewriter, `SlotInfo` (NameCategory,
  ExprContext, MinCount, TokenKinds, DeclaresObject, Format, WeakRedList), `SyntaxFacts`, separator tables,
  extension mode for plugins, test-only `FactoryRebuilder`. Kinds: append-only manifest (1 List; 2–999
  tokens/trivia; 1000–2999 keywords; 3000+ nodes; plugins in 32 blocks of 1024 from 0x8000) checked against
  `SyntaxKinds.Shipped.txt`.
- **Guarantees (gated)**: G1 round trip; G2 exact diagnostics on verified trees; G3 incremental ≡ full; G4
  complexity contract (nothing quadratic on 1M-deep inputs); G5 no crash or stack overflow; G6 thread safety and
  determinism; G7 generated SQL re-lexes token for token and reparses equivalent; G8 embedded edits round-trip; G9
  formatting preserves meaning and comments and is idempotent.
- **Deliberate deviations from Roslyn**: cached trivia widths; statement parse info instead of node diagnostics
  (statements are reused even with diagnostics because their independence is proven); statement-granular blender;
  chunked lists; quoting, validating factories; lexer-verified printing; iterative edits; no library recursion.

### planChanges (32)

- Context, user decisions: replace the sub-bullets 'v1 is source-backed and read-only, with no per-token allocations' and 'An editable Roslyn-style tree ... is documented as a potential v2' with one bullet: 'Editable Roslyn-style two-layer syntax tree (internal green + lazily created red; SyntaxFactory; With*/Update; Replace/Insert/Remove; rewriters; annotations; NormalizeWhitespace; incremental reparse). It serves the formatter, linter, refactorings, SQL generation and IDE/LSP features (user decision 2026-10-02) and supersedes the v1/v2 split.' In 'High-performance and extremely stable', replace 'no per-token heap allocations' with 'no retained TokenData; at least 75% of green tokens allocation-free through deduplication; allocation and retention budgets in B/char, set at M2'.
- Detailed designs list: rewrite docs/design/syntax-tree.md for the two-layer tree: green/red layers, token building, parser integration, StatementParseInfo, the trust rule, the red API, text, incremental reparse with its proof, stack safety, generator, thread safety, performance. Add docs/design/editing-and-ide.md: editing, SQL generation, formatter/linter foundations, IDE services, embedded editing. Delete docs/design/v2-editable-tree.md together with the 'one parser, two tree outputs' option and the choosing-a-tree guidance. Extend docs/design/lexer.md (TextWindow, resumability, TokenWindow, bracket-stack recording, trivia scanner) and docs/design/pl-plugins.md (editable embedded trees).
- Solution layout: src/PostgreSQL.Parser/ becomes Text/ Syntax/ Syntax/InternalSyntax/ Syntax/Editing/ Syntax/Factory/ Building/ Formatting/ Linting/ Ide/ Incremental/ Embedded/ Diff/ Lexing/ Parsing/ Diagnostics/ Languages/ Scripting/. Add an optional src/PostgreSQL.Parser.LanguageServer/ (reference LSP host, M9). The generator emits both layers and has an extension mode used by plugin assemblies. samples/ covers validation, analysis, SQL generation with the Sql builder, a rename refactoring with SyntaxEditor, formatting, lint with fixes, script splitting and the LSP host. Drop '(incl. v2-editable-tree.md)' from docs/design/.
- Architecture: replace both 'Syntax tree, v1: source-backed and read-only (DECIDED ...)' and 'v2 (potential, not scheduled): editable tree ...' with the new 'Syntax tree' section. Delete the v2-readiness constraints and every 'v2 baseline' mention in Verification 6, M2 and M9.
- Lexer section: replace 'Eager tokenization with span scanning and SearchValues, zero allocations per token' with the following.
  - The lexer reads through a TextWindow: a zero-copy span for StringText, pooled chunk copies for a rope ChangedText. A chunk edge inside a token returns NeedMore, and the token restarts after a refill. The lexer is resumable in INITIAL at every token start.
  - A TokenWindow holds pooled, transient 16-byte TokenData in windows of at least 16 KB. A window ends after a ';' with an empty bracket stack and psql begin-depth 0, or at EOF. EnsureAvailable extends it on demand, and it is compacted per completed statement. TokenData memory is therefore O(largest statement), and nothing is retained.
  - The Aux bracket-partner pass records whether the stack is empty after each ';' (clean boundaries).
  - The exact trivia scanner (whitespace, CRLF/CR/LF, -- and nested block comments, NUL tail) is shared with the TokenBuilder.
  - Large-stack preselection is decided per window.
  Add the gate: windowed lexing equals eager lexing (tokens, flags, Aux, lexer diagnostics) on all corpora and fuzz inputs, also with 3-character chunks.
- Diagnostics section, storage and ordering:
  - Diagnostics are stored per top-level statement in StatementParseInfo, inline in the green RawStatement.
  - Keys are (RelCoreIndex, Phase, Sequence), relative to the statement whose parse first requested the RaiseIndex token. Sequence resets per statement.
  - Positions are relative to the statement's full start. EOF-keyed diagnostics go in the root's tail info, relative to EOF. MODE roots keep one inline info.
  - The tree view merges in statement order with boundary normalization: keys past a statement's end move into the next statement, and EOF is pseudo-statement m.
- Diagnostics section, caps, edited trees and the record:
  - Replace 'a bounded heap that never drops anything keyed at or before the FirstError' with a per-statement cap that never drops anything keyed at or before that statement's first Error. Add view-level MaxDiagnostics and NOTICE/WARNING reachability.
  - Add IsVerified, the trust rule for edited trees, Verify() and Reparse().
  - Node-level GetDiagnostics uses an O(log m) statement lookup plus a span filter.
  - The Diagnostic record gains IsReachedByPostgres.
- Parser section, green-tree construction and invariants:
  - Green tokens are created exactly once, at Eat/Skip, by the TokenBuilder. Trivia split rules S1-S6 apply; the U& triple advances three core tokens and pushes LR once.
  - One pooled value stack builds lists; PopList chooses the list shape and clears vacated entries.
  - Nodes come from generated internal green factories, which use the node cache.
  - PgLocation is a captured full start plus an iterative relative offset over position-independent greens.
  - Name slots eat IdentifierToken or ContextualIdentifierToken (Kind vs LexicalKind).
  - Statement-independence invariants:
    - I1: canonical parser state at every clean boundary (terminator counters, suppression, speculation memo, diagnostic Sequence, psql resync tracker, LR base 1 then 3, no pending skipped tokens).
    - I2: no Peek and no filter read past the ';' that ends the statement.
    - I3: statement-relative diagnostics.
  - A completion mode parses a statement prefix to a virtual EOF and records expected sets and EatName categories.
- Parser section, stack safety and StopAtFirstError:
  - The large-stack retry unit becomes the failing statement: discard its greens and diagnostics, rewind the window and TokenBuilder, re-run on the worker, then continue on the caller.
  - 'A pristine token table on retry' becomes 'a pristine statement window'.
  - With StopAtFirstError, the remainder becomes one SkippedTextTrivia in EOF's leading trivia.
- Recovery bullet:
  - Bracket partners (Aux) must stay a deterministic function of the lexer bracket stack, so that a top-level ';' with an empty stack is a restart point.
  - Document that an unmatched '(' leaves no clean boundary until it is closed; incremental cost is then O(text after it), and this case is benchmarked.
  - Failed UESCAPE merges keep a UescapeClauseTrivia with a missing string token.
- Pluggable procedural languages, editable embedded trees (finalize in pl-plugins.md):
  - Plugin node types derive from the open ExtensionSyntaxNode; the core SyntaxNode stays closed. The same generator emits them in extension mode: red facades, With*/Update, factories, visitors.
  - Greens are built through a handle-based EmbeddedSyntaxBuilder, obtained from IEmbeddedParseHost, over an internal GreenExtensionNode.
  - Plugin raw kinds live in 32 blocks of 1024 from 0x8000, assigned at registration; collisions are registration errors.
  - Tokens come from the core TokenBuilder with the plugin keyword table and their own cache namespace.
  - Host services return core green subtrees for SQL fragments (PL/pgSQL expression and assignment modes). Plugin trees may contain core nodes; core trees never contain plugin nodes.
  - Embedded trees are position-independent child SyntaxTrees, cached per green body token and (language, options).
  - Optional: IIncrementalProceduralLanguage.ParseIncremental(oldTree, newSource, decodedChange).
- Pluggable procedural languages, editing, diagnostics and API review:
  - Edits go through EmbeddedDocument.WithNewEmbeddedRoot. It uses the core BodyEncoder: style-preserving re-encoding, a fresh dollar tag on collision, E'' escape-extension widening, single-token re-lex verification and an adjacency check.
  - It returns a HostUpdate (TextChanges, new host token, new host root).
  - Plugin diagnostics stay separate and are mapped through EmbeddedSource.
  - Plugins must use the host's recursion guard and StackGuard.
  - Optional language services: classifier, outline, formatting rules, lint registration.
  - The seam gets its own API review in M6.
- Script API:
  - Segments become separate SyntaxTrees (sent buffer plus offset map).
  - Transformed segments reuse the host/map/child-tree mechanism of embedded documents.
  - Editors default to script mode, with one FirstError per segment.
  - Each segment records its psql entry and exit state (normal or COPY data) for segment-granular incremental reparse in M11.
- Verification test gates, replacements:
  - Replace the round-trip and tree-validator bullet with: G1 round trip on every corpus record, mutant, fuzz input and mode (including recovery trees, U+0000 and lone surrogates), plus the green validator after every parse and edit. The validator checks widths, flags, cached trivia widths, list shapes and chunk invariants, separated-list parity, parse-info presence and the trivia split, and that no green references a red node, tree or source. Keep the recursion and speculation budgets.
  - Replace the 'S_bad; S_ok' recovery gate with the statement-independence gate: every run between clean boundaries, parsed standalone with LR base 1 and 3, equals the in-context greens and parse info.
- Verification test gates, incremental and edited-tree additions:
  - Incremental equals full. Run random edits and keystroke replays over every corpus, inserting and deleting:
    - ';', quotes, dollar quotes, comment openers and closers, '--', newlines and brackets;
    - BEGIN, END, CASE, ATOMIC, NOT, WITH, NULLS, U&, UESCAPE, E and NUL;
    - plus statements at the YYMAXDEPTH boundary with both bases.
  - Require structural equality (trivia and parse info included), identical Diagnostics and FirstError, and that reuse actually happens.
  - After random tree edits, Reparse and Verify equal Parse(ToFullString()), and the trust rule never reports a diagnostic the full parse lacks.
  - Windowed lexing equals eager lexing.
- Verification test gates, SQL generation additions:
  - Factory round trip: FactoryRebuilder over every error-free corpus statement, with rotating quoting policies, literal styles and keyword case, then NormalizeWhitespace with random options, then Parse. The result must have no diagnostics, be Semantic-equivalent and re-lex token for token.
  - An oracle stratum compares the location-stripped nodeToString of the original and of the regenerated SQL.
  - Sql builder precedence fuzz (operator form x slot role x child form, set operations, joins), sampled against the oracle.
  - Quoting and literal fuzz: all keywords x NameCategory x policy, dollar-tag look-alikes, E'' escape hazards, 63/64-byte names.
  - An exhaustive separator-table check against the real lexer and filter.
- Verification test gates, tooling and scale additions:
  - Formatter idempotence, Semantic preservation and comment-multiset preservation for every preset.
  - GetChanges applies correctly and stays minimal.
  - Embedded encode/decode and host-change containment.
  - LSP position mapping: CRLF, CR, U+2028 is not a break, surrogates and clamping, UTF-8/16/32, PG cursor round trip.
  - Doubling tests with deterministic operation counters for every API in the complexity contract, on 1M-deep chains, 1M-element lists and 500k-statement scripts.
  - Stack tests on a 1 MB thread.
  - 32-thread concurrency on one tree.
  - The whole suite with the chunk threshold at 8.
- Oracle (Verification 1): make the location-stripped nodeToString output required from M2 instead of optional later: a module flag, a golden-file field, a comparator and provenance. The factory round-trip and Sql builder strata compare against it.
- Grammar spec and GrammarTools:
  - Audit every node mapping in docs/grammar-spec against the node-catalogue rule: optional clauses, options, IF [NOT] EXISTS, aliases and WITH ORDINALITY own their introducing keywords.
  - Annotate slots with NameCategory, ExprContext, MinCount, TokenKinds, DeclaresObject and Format hints.
  - GrammarTools cross-checks NameCategory against gram.y's uses of ColId, type_function_name, NonReservedWord, ColLabel and BareColLabel, and reports name positions whose acceptance is context-dependent.
- Benchmarks (Verification 6), budgets and cases:
  - Replace 'no per-token heap objects' and 'per-node bytes within a B/node budget fixed at M2' with:
    - zero retained TokenData;
    - tier hit-rate floors asserted in a PGPARSER_STATS build (at least 75% of tokens allocation-free);
    - at most 12 B/char allocated and 10 B/char retained, excluding the source text, re-based at M2.
  - Add cases:
    - parse to green, and parse plus red materialization;
    - EnumerateTokens; ToFullString pristine and edited; ToSql; NormalizeWhitespace;
    - ReplaceNode at depth 1, 100 and 1M; RemoveNodes(1000); IsEquivalentTo; GetChangedSpans;
    - WithChangedText keystroke streams (p50/p99) on 1, 10 and 50 MB scripts, including an unbalanced-bracket stream;
    - Verify after edits;
    - node-cache and shared-cache A/B;
    - Roslyn CSharpSyntaxTree.ParseText over refs/roslyn/src/Compilers/CSharp/Portable as a reference point.
- Benchmarks (Verification 6), targets, re-based at M2:
  - parse to green at least 50 MB/s (goal 70) and at least 1x raw_parser;
  - red materialization at least 25M nodes/s;
  - keystroke p50 below 0.5 ms and p99 below 2 ms on a 10 MB script with statements up to 4 KB (met at M9);
  - ToFullString at least 2 GB/s pristine and 300 MB/s edited;
  - NormalizeWhitespace at least 25 MB/s; ToSql at least 150 MB/s;
  - 32-core parallel parsing at least 20x;
  - every deep-input operation linear (doubling ratio at most 2.3).
  Publish results in the README and docs/perf.md, and drop 'recorded as the v2 baseline'.
- Milestone M0 adds:
  - green/red infrastructure;
  - the generator emitting both layers: green classes, red facades, WithSlots, Update/With*, factories, visitors, walker, rewriter, SlotInfo;
  - kind manifest ranges with SyntaxKinds.Shipped.txt;
  - StackGuard and the SourceText/TextWindow skeleton.
  The C# 15 smoke test also compiles a closed base with an open same-assembly seam, and a derivation of that seam in another assembly.
- Milestone M1 adds: TextWindow lexing with NeedMore; TokenWindow and bracket-stack recording; the trivia scanner and split rules; TokenBuilder tiers and caches; green tokens and trivia. Gates: windowed equals eager lexing, and a token-level round trip.
- Milestone M2 adds:
  - the vertical slice built as green/red trees;
  - StatementParseInfo and the diagnostics view;
  - IsVerified and the trust rule;
  - WithChangedText with the incremental parity gate; Verify/Reparse;
  - editing APIs: Replace/Insert/Remove, annotations, TrackNodes, SyntaxEditor, GetChanges;
  - validated factories and the Sql builder for the slice;
  - ToSql with the separator table and verifier; NormalizeWhitespace with a basic rule set;
  - the FactoryRebuilder and oracle nodeToString gates;
  - benchmarks re-based to the new targets.
  The API review then freezes the editable public API, replacing the v2-readiness review.
- Milestones M3-M8: each area also ships its node metadata (NameCategory, ExprContext, MinCount, DeclaresObject, Format hints), the node-catalogue audit, Sql builder coverage, and factory round-trip and incremental-parity strata for its statements. M6 additionally delivers the editable PL seam (ExtensionSyntaxNode, EmbeddedSyntaxBuilder, raw-kind blocks), the EmbeddedSource unit map, the BodyEncoder and EmbeddedDocument, together with the plugin contract.
- Milestone M9 adds:
  - ListChunked and chunked weak red lists, which meet the large-script keystroke targets (whole suite with chunk threshold 8);
  - cache tuning;
  - the formatter engine with presets;
  - the linter: driver, fixes, suppressions;
  - IDE services: classification and semantic tokens, outline, folding, selection ranges, completion context, syntactic scopes, LSP mapping;
  - the optional reference LSP host;
  - the Roslyn baseline in docs/perf.md;
  - samples for every use case.
  Delete 'docs/design/v2-editable-tree.md is updated with the measured v1 baseline'.
- Milestones M10 and M11: M10 adds editable embedded PL/pgSQL trees (re-encoding through the BodyEncoder), incremental embedded reparse (ParseIncremental) and PL/pgSQL classifier, outline and formatting hooks. M11 adds segment-granular incremental reparse in script mode (psql entry/exit states, transformed segments) next to the meta-command grammar.
- Decision log, replaced rows:
  - Replace the row 'v1 tree: source-backed, read-only, no per-token allocations; editable tree documented as potential v2 | U' with 'Editable Roslyn-style two-layer tree serving formatter, linter, refactorings, SQL generation and IDE (2026-10-02) | U'.
  - Replace the 'v2-readiness constraints' row with 'Statement-level parse info (no node or token diagnostics); IsVerified plus trust rule; Verify/Reparse | P'.
  - Mark the 'TokenValue union' row as superseded: Value is object? plus non-boxing accessors.
- Decision log, new rows (P):
  - statement-granular incremental reparse with clean boundaries (present top-level ';' and an empty bracket stack) and the change.Start - 2 look-back;
  - cached trivia widths in green nonterminals;
  - chunked B+-tree lists from 4096 elements;
  - Kind vs LexicalKind (contextual identifiers);
  - PostgresCompatible default quoting with NameCategory validation;
  - lexer-verified ToSql;
  - the ExtensionSyntaxNode seam for PL plugins;
  - SourceText with rope ChangedText and TextWindow lexing.
- Other modern C# bullet: add extension blocks hosting the tree-wide editing API (ReplaceNode, RemoveNodes, NormalizeWhitespace, TrackNodes), closed hierarchies with one open same-assembly seam, opt-in extension operators for the Sql builder (never == or !=), and field plus CAS for lazy SyntaxTree state.
- Porting hazards: add a bullet on lexing and trivia at statement boundaries.
  - Trailing trivia ends at the first EOL.
  - The trailing scan after ';' reads two characters (the -- and /* openers).
  - Quote continuation crosses -- comments but not block comments.
  - 13 unreserved keywords are AS_LABEL (day, filter, hour, ignore, minute, month, over, respect, second, varying, within, without, year), so quote_identifier output is not always a valid bare column label.
  - RoleSpec compares the dequoted value, so public cannot be quoted away.
- CLAUDE.md: record the two-layer rules as must-not-break invariants.
  - Greens never hold positions, parents, trees or diagnostics.
  - Any parser state that survives a clean boundary breaks incremental parity (I1-I3).
  - No library recursion.
  - IsVerified and trust-rule semantics.
  - Every edit API goes through generated WithSlots path copying.
