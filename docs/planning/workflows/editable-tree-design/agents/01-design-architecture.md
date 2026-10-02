# editable-tree-design / design:architecture

> Verbatim rendering of agent `a9b1fe84723aee2a4` (phase: Design) from workflow run `wf_a2b954c0-e7d`.
> Raw result: [`01-design-architecture.json`](01-design-architecture.json). Review fixes from later agents are NOT applied here.

### design

# Editable two-layer syntax tree: architecture, performance and stability

Tags: **[roslyn]** = copied from Roslyn (file named); **[pg]** = required by PostgreSQL semantics; **[design]** = our own decision; **[measure]** = an estimate that the M2 benchmark will confirm or replace.

**Sources read** (read-only):
- Roslyn core syntax, under `refs/roslyn/src/Compilers/Core/Portable/Syntax/`:
  - `GreenNode.cs`, `GreenNode.NodeFlagsAndSlotCount.cs`
  - `SyntaxNode.cs`, `SyntaxNode.Iterators.cs`, `SyntaxToken.cs`, `SyntaxTrivia.cs`, `SyntaxNodeOrToken.cs`
  - `ChildSyntaxList.cs`, `SyntaxNavigator.cs`, `SyntaxList.WithManyWeakChildren.cs`
  - `InternalSyntax/SyntaxNodeCache.cs`, `InternalSyntax/SyntaxList*.cs`
- Roslyn C# syntax, under `refs/roslyn/src/Compilers/CSharp/Portable/Syntax/`:
  - `InternalSyntax/SyntaxToken*.cs`, `InternalSyntax/SyntaxTrivia.cs`, `InternalSyntax/CSharpSyntaxNode.cs`
  - `CSharpSyntaxRewriter.cs`, `SyntaxReplacer.cs`, `SyntaxNodeRemover.cs`, `SyntaxNormalizer.cs`, `SyntaxEquivalence.cs`
- Roslyn parser: `Parser/{Blender.cs, Blender.Reader.cs, Blender.Cursor.cs, LexerCache.cs, QuickScanner.cs}`.
- Roslyn utilities: `InternalUtilities/{TextKeyedCache.cs, StackGuard.cs}`.
- Roslyn generator: `src/Tools/CompilerGeneratorTools/Source/CSharpSyntaxGenerator/SourceWriter.cs`.
- PostgreSQL:
  - `parser.c`: the lookahead triggers are NOT, NULLS_P, WITH, WITHOUT, FORMAT, UIDENT and USCONST.
  - `gram.y` `stmtmulti`.
  - `scan.l`: the classes `space`, `non_newline_space`, `newline`, `comment` and `xc*`.
- The earlier `design:tree` and `review:tree` journal entries.

---

## 0. Summary and guarantees

We adopt Roslyn's architecture:
- internal, position-independent **green** nodes that own their text and trivia;
- lazily created public **red** nodes (parent and absolute position), with `SyntaxToken`, `SyntaxTrivia` and `SyntaxNodeOrToken` as structs;
- `SyntaxFactory`, `Update`/`With*`, Replace/Insert/Remove, rewriters, annotations and `NormalizeWhitespace`;
- token and trivia deduplication, and a cache for small nodes.

The scan.l-exact `TokenData` stream stays the parser's input. It becomes **transient**: windowed, pooled and never retained. The source-backed token table, position tables, missing-token side table and lazy gap trivia from the old plan are removed.

**Where we deviate from Roslyn, and why:**
1. **Green nonterminals cache their leading and trailing trivia widths** (+8 B per node). Roslyn re-descends to the first or last terminal on every `Span` call. Left-associative chains such as `1+1+…+1` are O(n) deep while their LR depth stays tiny, so Roslyn's approach makes "Span of every node" O(n²).
2. **Diagnostics are not attached to nodes.**
   - Each top-level statement's green node carries a `StatementParseInfo`: its diagnostics with statement-relative PostgreSQL ordering keys and positions, its core-token count, its LR base and maximum LR height, and whether it ends with `;`.
   - Edited statements lose that info and become *unverified*. `Verify()` and `Reparse()` restore exact PostgreSQL diagnostics at the cost of reparsing only those statements.
3. **Incremental reparse works per top-level statement**, not through Roslyn's token and node blender. Exact Bison emulation makes statements the only reuse unit that is provably safe (§8).
4. **Very large green lists are chunked** (≥ 4096 elements). This avoids LOH churn and O(n) copies when editing 100k-statement scripts or 1M-row VALUES lists.
5. **No library algorithm recurses.**
   - Roslyn's green `IsEquivalentTo` and `SyntaxNormalizer.GetDeclarationDepth` recurse.
   - Roslyn's walker and rewriter throw `InsufficientExecutionStackException`.
   - Public recursive visitors here hop to a large-stack thread instead (§9).
6. **`SyntaxFactory` validates and encodes token text.** Identifiers are auto-quoted like PostgreSQL's `quote_identifier`, and literals are escaped. A lexical-safety predicate guarantees that any generated tree prints as SQL that re-lexes into the same tokens (§7.2–7.3). Roslyn does neither.
7. **There is one open extension seam** (`ExtensionSyntaxNode`) under the `closed` core hierarchies, for procedural-language plugin assemblies (§6.7).

**Guarantees** (each one is backed by a test gate):
- **G1 Round trip.** For every parse (any input, mode or recovery), `root.ToFullString() == text`.
- **G2 Exact diagnostics.**
  - Parsed and incrementally reparsed trees report PostgreSQL's diagnostics: the same FirstError, ordering and NOTICE/WARNING list as the plan's oracle contract.
  - In edited trees, statements that are still verified keep their exact diagnostics.
  - Unverified statements report nothing until `Verify` or `Reparse`.
- **G3 Incremental parsing equals a full parse.** `WithChangedText` produces a green tree that is equivalent to a full parse of the new text, trivia included, with an identical diagnostic list.
- **G4 Bounded complexity.**
  - Parsing is O(n).
  - Every public API is O(1), O(log n), O(depth), O(output) or O(n) as listed in §6.6.
  - No API is quadratic, even on 1M-deep chains.
- **G5 No crashes.**
  - No library code can overflow the stack.
  - Parsing never throws on content.
  - Tree APIs throw only for API misuse, cancellation or out-of-memory. The single exception is user-recursive visitors on platforms without threads, which may throw `InsufficientExecutionStackException`.
- **G6 Thread safety.** Trees are deeply immutable. All lazy state is published with compare-and-swap (CAS), and global caches are lock-free and bounded.
- **G7 Safe SQL generation.** Any tree built through `SyntaxFactory` and printed with `SqlWriter` or `NormalizeWhitespace` re-lexes token for token. `Verify()` reports both grammar validity and structural round trip.

---

## 1. Pipeline and ownership

```
string text ─► Lexer (scan.l-exact, resumable at INITIAL) ─► TokenWindow: TokenData[] (pooled, statement-chunked)
           ─► TokenFilter (_LA bit, UESCAPE merge, Aux)  ─► Parser (RD, LR accounting, recovery, checks, ordering keys)
                 EatToken ─► TokenBuilder ─► GreenToken          (fast-path singletons, text-keyed cache, StringTable)
                 node done ─► GreenFactory ─► GreenNonTerminal    (node cache for ≤3-slot plain nodes)
                 stmt done ─► RawStatement green + StatementParseInfo (relative keys, positions)
           ─► green root (+ root parse info) ─► SyntaxTree{text?, options, mode, green root}
           ─► red root (lazy, once) ─► red children (lazy, CAS) ─► SyntaxToken/SyntaxTrivia structs (on demand)
```

**Ownership:**
- A green node owns its children and texts. It holds no references to source text, positions, parents, options or trees, so it can be shared across trees, threads, incremental versions and through the dedup caches.
- `SyntaxTree` keeps the original `string` only as a fast path (`GetText()` and pristine `ToFullString`). Edited trees have no source and write their text lazily.

---

## 2. Green layer (internal, `PostgreSQL.Parser.Syntax.InternalSyntax`)

### 2.1 Base type: 24 bytes, the Roslyn layout

```csharp
internal closed partial class GreenNode            // C# 15 closed: GreenToken | GreenTrivia | GreenNonTerminal
{
    internal const ushort ListKind = 1;
    private const int SlotCountTooLarge = 15;
    private readonly ushort _rawKind;               // SyntaxKind, or a plugin raw kind (§6.7)
    private ushort _flagsAndSlotCount;              // [roslyn NodeFlagsAndSlotCount]: 12 flag bits | 4 slot-count bits
    private int _fullWidth;                         // UTF-16 units including trivia
    // x64 object: 16 B header + 8 B fields = 24 B

    private protected GreenNode(ushort rawKind) => _rawKind = rawKind;
    public ushort RawKind => _rawKind;
    public SyntaxKind Kind => (SyntaxKind)_rawKind;
    public int FullWidth => _fullWidth;
    public int SlotCount { get { int n = _flagsAndSlotCount & 0xF; return n == SlotCountTooLarge ? GetLargeSlotCount() : n; } }
    internal abstract GreenNode? GetSlot(int index);
    private protected virtual int GetLargeSlotCount() => throw Unreachable();   // overridden only by >14-slot nodes and lists
    public abstract int LeadingTriviaWidth { get; }   // O(1) for every subclass
    public abstract int TrailingTriviaWidth { get; }
    public int Width => _fullWidth - LeadingTriviaWidth - TrailingTriviaWidth;
    internal NodeFlags Flags => (NodeFlags)(_flagsAndSlotCount >> 4);
    public bool IsMissing => (Flags & NodeFlags.IsNotMissing) == 0;

    private protected void Adopt(GreenNode child)   // ≙ Roslyn AdjustFlagsAndWidth
    { SetFlags(child.Flags & NodeFlags.InheritMask); _fullWidth += child._fullWidth; }

    internal abstract SyntaxNode CreateRed(SyntaxNode? parent, int position);
    internal abstract GreenNode WithSlots(ReadOnlySpan<GreenNode?> slots);        // generated; keeps annotations; drops parse info
    internal abstract GreenNode SetAnnotations(SyntaxAnnotation[]? annotations); // clone + ConditionalWeakTable side table [roslyn]

    // No member of GreenNode recurses:
    internal GreenNode? GetFirstTerminal();                       // loop
    internal GreenNode? GetLastTerminal();                        // loop
    internal void WriteTo(TextWriter w, bool leading, bool trailing);   // explicit pooled stack [roslyn GreenNode.WriteTo]
    internal static bool Equivalent(GreenNode a, GreenNode b, SqlEquivalence mode);  // explicit stack of pairs
}

[Flags] internal enum NodeFlags : ushort       // 12 usable bits
{
    IsNotMissing = 1, ContainsMissing = 2, ContainsSkippedText = 4, ContainsStructuredTrivia = 8,
    ContainsDiagnostics = 16,      // set only by RawStatement/root greens whose parse info has diagnostics
    ContainsAnnotations = 32, HasAnnotationsDirectly = 64 /* not inherited */,
    ContainsUnverified = 128,      // RawStatement/root green without parse info (factory-built or edited)
    ContainsElastic = 256,
    Spelling0 = 512, Spelling1 = 1024,   // tokens: Canonical/Upper/Lower/Text. Trivia: bit 512 = IsElastic
    InheritMask = IsNotMissing | ContainsMissing | ContainsSkippedText | ContainsStructuredTrivia
                | ContainsDiagnostics | ContainsAnnotations | ContainsUnverified | ContainsElastic,
}
```

### 2.2 Nonterminals: a 32-byte base with cached trivia widths [design]

```csharp
internal closed partial class GreenNonTerminal : GreenNode   // generated nodes, lists, structured trivia
{
    private int _leadingTriviaWidth;    // = LeadingTriviaWidth of the first non-null slot (zero-width included, as in Roslyn)
    private int _trailingTriviaWidth;   // = TrailingTriviaWidth of the last non-null slot
    public sealed override int LeadingTriviaWidth => _leadingTriviaWidth;
    public sealed override int TrailingTriviaWidth => _trailingTriviaWidth;
    private protected void SetTriviaWidths(GreenNode? first, GreenNode? last)
    { _leadingTriviaWidth = first?.LeadingTriviaWidth ?? 0; _trailingTriviaWidth = last?.TrailingTriviaWidth ?? 0; }
}
```

- The values are computed in O(1) at construction, because the children are already built (bottom-up).
- The generator knows which slots are required, so it emits the shortest `?:` chain to the first and last non-null slot.
- Consequences:
  - `Span`, `SpanStart`, `Width` and `GetLeadingTriviaWidth` are O(1) everywhere.
  - The red layer needs no extra fields (§6.1).

### 2.3 Lists [roslyn shapes, plus chunking]

| Elements | Green shape | Size (x64) | Notes |
|---|---|---|---|
| 0 | `null` slot | 0 | lists are never empty nodes |
| 1 | the element itself | 0 | Roslyn's single-element collapse; separated lists too |
| 2 / 3 | `List2` / `List3` | 48 / 56 B | node-cached when the children are cacheable |
| 4–9 | `ListMany(ArrayElement<GreenNode>[])` | 40 + 24 + 8n | `ArrayElement` avoids covariant store checks [roslyn] |
| 10–4095 | `ListLots(…, int[] offsets)` | + 24 + 4n | O(1) `GetSlotOffset`; binary-search `FindSlotIndexContainingOffset` [roslyn WithLotsOfChildren] |
| ≥ 4096 | `ListChunked` [design] | directory + 256-element chunks | see below |

- Separated lists interleave elements and separators (`e0, ',', e1, …`). SQL never has a trailing separator: recovery inserts a missing element instead.
- `ListChunked` holds chunks of `ListLots` with 256 children each, plus a directory of three arrays: chunk references, cumulative slot counts and cumulative widths.
  - `GetSlot(i)` and `FindSlotIndexContainingOffset` cost O(log c).
  - Replacing one element copies one chunk (2 KB) and the directory, never 8n bytes.
  - The directory stays below the 85 KB LOH threshold up to about 1.3M elements; beyond that a second level is used.
  - Only `GreenList` code knows about chunks. Every algorithm goes through `SlotCount`, `GetSlot`, `GetSlotOffset` and `FindSlotIndexContainingOffset`.
  - CI also runs the whole suite with the chunk threshold set to 8 to flush out indexing bugs.

### 2.4 Tokens

`GreenToken` is a closed abstract class. A token's text never allocates on access. The token classes:

| Class | Size | Used for |
|---|---|---|
| `FixedToken(kind, spelling)` | 24 B, **global singletons** | punctuation, EOF, and keywords spelled exactly as canonical UPPER or lower case |
| `FixedTokenWithTrivia` | 40 B | the same with leading/trailing trivia; a singleton table covers the trailing trivia `" "`, `"\n"` and `"\r\n"` |
| `TextToken(kind, text, lead, trail)` | 48 B | identifiers whose text equals their value (lowercase, simple, < NAMEDATALEN); operators (`Op`, `!=`); numeric FCONST; `$n`; `{other}`; psql variables; mixed-case keywords |
| `IdentifierToken` | 56 B | + a lazily cached `ValueText` (downcased, dequoted or U&-decoded), computed for the default NAMEDATALEN 64; other options compute it on demand |
| `IntegerToken` | 56 B | + an `int` value taken from `TokenData.Aux` (ICONST, `$n`) |
| `StringToken` | 56 B | + a lazily decoded value for every string form: standard, E, U&, B, X, N, dollar-quoted, continuation segments, and U& with UESCAPE |
| `MissingToken(kind)` | 24 B singleton (40 B with trivia after edits) | recovery; zero width; `IsNotMissing` cleared |

- **Keyword spelling** ([pg] SQL is case-insensitive): two flag bits record Canonical, Upper, Lower or Text.
  - `Text` is the source spelling.
  - `ValueText` of a keyword is its kwlist name, the string PostgreSQL's lexer returns as `yylval->keyword`.
- **`U&'…' UESCAPE '!'`** is one logical token: a `StringToken` or `IdentifierToken` with text `U&'…'`.
  - Its trailing trivia is: every trivia item up to `UESCAPE`, newlines included, followed by `UescapeClauseTrivia(UescapeKeyword, EscapeStringToken)`.
  - The escape string carries the normal trailing split. The decoded value reads the escape character from that clause.
- **Value-text caches** in shared tokens are written with a benign race (`Volatile.Write`): every writer stores the same immutable string.

### 2.5 Trivia

- **`GreenTrivia(kind, text)`** (32 B) has these kinds:
  - `WhitespaceTrivia` (`[ \t\f\v]+`);
  - `EndOfLineTrivia` (`\r\n` as one item, `\n` or `\r`);
  - `SingleLineCommentTrivia` (`--…`, without its newline);
  - `MultiLineCommentTrivia` (nested `/* */`, possibly unterminated up to the end);
  - `InvisibleTextTrivia` (from U+0000 to the end; [pg] C-string semantics);
  - `SkippedTextTrivia` (the unparsed remainder in `StopAtFirstError`);
  - `ElasticMarker` (zero width).
- **Elastic** trivia is a flag bit on `GreenTrivia`, not a ConditionalWeakTable annotation as in Roslyn. Its upward counterpart is `ContainsElastic`.
- **Singletons:** `" "` up to 32 spaces, `"\t"`, `"\t\t"`, `"\n"`, `"\r\n"`, `"\r"`, and the elastic `ElasticSpace`/`ElasticMarker`/`ElasticEndOfLine`. Other whitespace runs go through the whitespace cache.
- **Structured trivia** (nonterminals with `ContainsStructuredTrivia`):
  - `SkippedTokensTriviaSyntax(SyntaxTokenList Tokens)`: one item per skipped run, each skipped token with its own trivia [roslyn];
  - `UescapeClauseTriviaSyntax(UescapeKeyword, EscapeString)`.
- **Trivia lists** are green list nodes (`null`, a single trivia, `List2`/`List3`, or `ListMany`).

### 2.6 Green invariants (validator; runs after every test parse)

1. Concatenating all token full texts reproduces the text exactly (G1).
2. Widths, flags and the cached trivia widths equal their recomputation.
3. No empty list nodes, and no single-element list nodes.
4. Separated lists have an odd slot count with tokens in the odd slots.
5. Every parse-produced RawStatement and root has parse info. Exactly the factory- or edit-produced ones lack it (`ContainsUnverified`).
6. No green node references a red node, a tree or source text.

---

## 3. Green tokens from `TokenData`

### 3.1 `TokenWindow`: windowed, pooled `TokenData` [design]

- The lexer can resume at any position where flex is in INITIAL; token boundaries are such positions.
- It appends tokens to a rented `TokenData[]` until it has lexed at least 16 KB and reached a `;` at raw bracket depth 0 and psql begin-depth 0 (or EOF).
- `EnsureAvailable(k)` extends the window on demand. This happens for missing-`;` recovery, unbalanced brackets, `Peek` beyond the window and the filter's two-token UESCAPE lookahead.
- `Aux` bracket partners are always complete, because a window only ends at depth 0. An unmatched `(` makes the window extend to EOF, which is psql's behaviour too.
- When a top-level statement completes, `Compact()` drops its consumed entries.
  - Parser state refers only to the current statement.
  - Ordering keys are converted to statement-relative ones at completion (§4.4).
- Transient memory is O(largest statement + 16 KB), not 16 B × all tokens. That is about 270 MB less for a 100 MB dump.
- A test asserts that the token stream and lexer diagnostics are identical to eager lexing on every corpus.
- Large-stack preselection (bracket or prefix-operator depth > 200) is decided per window.

### 3.2 The trivia split rule (exact; Roslyn's rule plus SQL special cases)

The gap between a present token P and the next raw token R contains only trivia items; the lexer guarantees this. The split:
- **`Trailing(P)`** takes items from `end(P)` onward: whitespace and comments of both kinds, including a multi-line `/* */` that spans lines. On the **first `EndOfLine`** it takes that EOL and stops; otherwise it stops before R.
- **`Leading(R)`** is the rest of the gap.
- **S1 Skipped tokens.**
  - When R is skipped, P's trailing trivia still stops before R.
  - Each skipped token gets its own leading and trailing trivia by the same rule, and they collect in a pending run.
  - The next present token N gets `[SkippedTokensTrivia(run)] + Leading(N)`.
- **S2 `U&…UESCAPE`**: the special trailing shape of §2.4.
- **S3** The first token's leading trivia starts at the start of the document or window. EOF's leading trivia is the rest. EOF sits at the end of the text, which is PostgreSQL's position after trailing comments.
- **S4 U+0000.** EOF sits at the NUL, and its trailing trivia is `InvisibleTextTrivia(NUL…end)`.
- **S5 Missing tokens** are zero-width with no trivia. Their position equals the next token's full start [roslyn].
- **S6 Merged parser tokens** (the U& triple) advance three core tokens but push LR once.

### 3.3 Fast paths and caches (Roslyn `QuickScanner`/`LexerCache` analogues)

```csharp
internal sealed class TokenBuilder
{
    private string _text; private int _fullStart;               // leading-trivia start of the next present token
    private TokenTextCache _tokens;                              // local 2K direct-mapped → shared 64K, 16-way quadratic probing [roslyn TextKeyedCache]
    private TriviaCache _trivia; private StringTable _strings;   // [roslyn StringTable]: local table + shared table; ≤ 64 chars
    private ArrayBuilder<GreenToken> _pendingSkipped;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GreenToken Present(ref readonly TokenData t, int nextRawStart)
    {
        int fullStart = _fullStart, start = t.Start;
        int trailingEnd = ScanTrailing(start + t.Length, nextRawStart, out TrailingShape shape, out int hash);
        _fullStart = trailingEnd;
        if (_pendingSkipped.Count == 0 && start == fullStart && shape <= TrailingShape.CrLf &&
            SyntaxFacts.TryGetFixedSpelling(t.Kind, _text.AsSpan(start, t.Length), out Spelling sp))
            return FixedToken.Get(t.Kind, sp, shape);   // tier 0: no hashing, no allocation
        return PresentSlow(in t, fullStart, trailingEnd, shape, hash);   // NoInlining
    }
}
```

- **Tier 0 (fast-path singletons).**
  - Applies to fixed-text tokens (punctuation and keywords spelled exactly in UPPER or lower case) with no leading trivia and trailing trivia ∈ {none, `" "`, `"\n"`, `"\r\n"`, unless a skipped run is pending}.
  - It returns a lazily populated singleton from `[kind × spelling × shape]`.
  - Expected to cover most keywords and punctuation in SQL [measure].
- **Tier 1 (text-keyed token cache).**
  - Applies when the full span is ≤ 42 characters and contains only whitespace and EOLs.
  - The key is `kind` plus the full text. The FNV-1a hash is computed in the same pass as `ScanTrailing`.
  - A hit is verified on kind and text. A miss creates the token and inserts it into both tables.
  - The kind is part of the key, so the same text under the PL/pgSQL keyword table, or `:var` in script mode, never collides.
  - Lexer errors and options (`backslash_quote`) change diagnostics but not token identity, and diagnostics live in parse info (§5).
- **Tier 2 (creation).**
  - Trivia comes from `TriviaCache`: singletons, cached whitespace runs ≤ 32 characters, and allocated comment strings.
  - Text comes from `StringTable` for identifiers and operators ≤ 64 characters, otherwise from a fresh string.
  - The token subclass is chosen by kind.
- **Bounded memory:** the shared tables hold 64K tokens plus 64K strings (about 6–8 MB at most). Writes use `Volatile.Write`; misses are lossy.

### 3.4 Node cache [roslyn SyntaxNodeCache]

- A global lossy `GreenNode[65536]`.
- Generated green factories for **plain** kinds with ≤ 3 slots use it, and so do `List2`/`List3`.
- A node is looked up only if all its children are tokens or are themselves found in the cache. The key compares kind, flags and children by reference.
- Excluded kinds: RawStatement, roots, structured trivia, `Missing*`, extension nodes, and anything annotated (annotated nodes are created by cloning and never pass through a factory).
- Expected to deduplicate `ColumnRef(a)`, `Literal(1)`, `a.b` and `x = 1` [measure]. It is kept only if the A/B benchmark shows a net gain.

### 3.5 Allocation profile (x64)

| Object | Bytes | Per-parse frequency |
|---|---|---|
| `FixedToken`/singletons, `MissingToken` | 24 | 0 (global) |
| `FixedTokenWithTrivia` | 40 | tier-1 misses with uncommon trivia |
| `TextToken` + interned string | 48 + (24 + 2·len) | tier-1 misses; strings shared via `StringTable` |
| `Identifier`/`Integer`/`StringToken` | 56 + strings | misses / per distinct literal |
| `GreenTrivia` (comment, or whitespace run > 32) | 32 + string | per comment |
| nonterminal with s slots | 32 + 8s (40–72 typical) | about 0.9 per token, minus node-cache hits |
| `List2`/`List3`/`ListMany`/`ListLots` | 48 / 56 / 64 + 8n / +28 + 4n | about 0.12 per token |
| RawStatement (inline parse info) | 64 (+ a diagnostics array only if non-empty) | per statement |
| `TokenData` | 16 per core token | **0 retained** (pooled window) |

- **Estimate per token [measure]:** tokens ≈ 20 B, nodes ≈ 30 B, lists ≈ 8 B, trivia ≈ 3 B, statements ≈ 4 B, i.e. **≈ 65 B/token ≈ 10 B/char** at about 6.5 characters per token.
- **Ceiling** (to be confirmed or replaced by the M2 benchmark): 12 B/char allocated and 10 B/char retained.
- **Red layer** (§6), on demand: 48 B + 8 B per node slot for each node; tokens and trivia are structs (0 B).

---

## 4. Parser integration (LR accounting and recovery unchanged)

### 4.1 Cursor

```csharp
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private GreenToken EatToken()
{ ref readonly var t = ref _w[_pos]; var g = _tb.Present(in t, _w.NextRawStart(_pos)); Advance(); LrPush(); return g; }
private GreenToken Expect(SyntaxKind k) => _cur == k ? EatToken() : ExpectSlow(k);   // NoInlining: diagnostic + MissingToken.Get(k)
private void SkipToken() { _tb.Skip(in _w[_pos], _w.NextRawStart(_pos)); Advance(); } // ends up in SkippedTokensTrivia
```

- `Current`, `Peek(n)` and the predicates read `TokenData` only. Green tokens are created exactly once, at Eat or Skip.
- There are no reset points in grammar code. If a whitelisted speculation is ever added, its reset point saves `_tb._fullStart` and the length of the pending skipped run; discarded greens are just garbage.

### 4.2 Pooled builders

- A single `GreenNode?[]` value stack with marks is used, owned by the pooled parser.
- Nested lists push above their parent's elements (LIFO). A debug mark stack asserts the discipline.
- `PopList(mark)` produces the shape from §2.3 and clears the vacated entries, so no stale reference stays alive.

```csharp
int mark = _stack.Count;
do { _stack.Push(ParseTargetEl()); if (_cur != SyntaxKind.CommaToken) break; _stack.Push(EatToken()); }
while (IsMakingProgress(ref last));
GreenNode? targets = _stack.PopList(mark);
```

### 4.3 Locations for gram.y checks on position-independent greens

- Before parsing a construct whose location a check might need, a parse method captures `int fullStart = _tb.NextFullStart`.
- `PgLocation.RelativeOffset(green)` is the iterative port of `exprLocation`, an exhaustive switch over the closed green categories. It returns the offset of the chosen token's span start inside the node, or −1.
- The PostgreSQL position is `fullStart + offset`. This works even when the node is shared through the node cache.
- Checks remain gated only on missing or skipped tokens in the production's RHS; the parser knows these locally.

### 4.4 Statement completion and the statement-independence invariant [design]

```csharp
private InternalSyntax.RawStatementSyntax CompleteStatement(StatementSyntax? stmt, GreenToken? semi, in StatementStart s)
{
    var info = new StatementParseInfo(
        coreTokenCount: _w.CoreIndex(_pos) - s.CoreIndex, lrBase: s.LrBase,
        maxLrAboveBase: checked((ushort)(_maxLrInStatement - s.LrBase)),
        flags: semi is { IsMissing: false } ? ParseInfoFlags.EndsWithSemicolon : 0,
        diagnostics: _diags.DrainRelative(s.CoreIndex, s.FullStart));   // null when there are none
    return GreenFactory.RawStatement(stmt, semi, info);                  // sets ContainsDiagnostics or nothing
}
```

- **Invariant:** a top-level statement that begins after a present `;` is parsed as a pure function of three things only:
  - its tokens, up to and including its terminating `;`;
  - the LR base (1 for the first statement, otherwise 3);
  - the options.
- Every other piece of parser state is reset at the statement start: the terminator stack, `_lastErrorPos`, suppression flags, the speculation budget and diagnostic sequence numbers.
- A test parses each statement both standalone with a base override and in context, and asserts equal greens and parse info. Incremental reuse (§8) depends on this.

### 4.5 Stack safety during parsing

`EnterRecursion`, the hard depth cap and the large-stack worker contract are unchanged.

**Refinement:** the retry unit is the statement. On insufficient stack the parser:
1. unwinds the statement with virtual EOF;
2. discards that statement's diagnostics and greens;
3. rewinds the window to the statement start;
4. re-runs `ParseTopLevelStatement` on the large-stack worker, passing the parser instance explicitly;
5. continues on the caller thread.

This works because statements are independent (§4.4). Building greens adds no recursion: each node is O(1).

### 4.6 `StopAtFirstError`

- After the cut, the rest of the input becomes **one** `SkippedTextTrivia` in EOF's leading trivia. No tokens are created for it, and the window means it is not lexed beyond what the ordering-key rule needs.
- Cost is O(prefix) plus one substring copy.

---

## 5. Diagnostics

### 5.1 Per-statement parse info (stored inline in the green RawStatement or root)

```csharp
internal readonly struct StatementParseInfo        // 8 B inline + 8 B reference
{
    public readonly int CoreTokenCount;             // core tokens owned, including the UESCAPE triple and ';'
    public readonly ushort MaxLrAboveBase;          // ≤ 10 000
    public readonly byte LrBase;                    // 1 or 3 (+1 in MODE parses)
    public readonly ParseInfoFlags Flags;           // EndsWithSemicolon | HitLrLimit | HasParseInfo
    public readonly ParseDiagnostic[]? Diagnostics; // sorted by (RelCoreIndex, Phase, Sequence)
}
internal sealed record ParseDiagnostic(DiagnosticId Id, DiagnosticSeverity Severity, SqlState SqlState,
    string Message, string? Detail, string? Hint,
    int RelCoreIndex, DiagnosticPhase Phase, int Sequence,     // the plan's key, relative to the statement's first core token
    int RelLocation,                                           // UTF-16 offset from the statement's full start; −1 = none
    int RelSpanStart, int SpanLength, bool IsPostgresCompatible, string? Expected);
```

- Messages are position-independent: `at or near "x"` uses token text that belongs to the statement.
- **Root parse info** holds the diagnostics keyed to EOF or past the last statement, with root-relative offsets:
  - unterminated `/*` (keyed to the next token, i.e. EOF);
  - trailing junk in MODE parses;
  - `StatementTooDeep`;
  - library warnings.

### 5.2 Tree-level view (lazy, CAS-published, cached on `SyntaxTree`)

1. Walk the root statement list in green form. The `ContainsDiagnostics` flag skips clean statements, so this needs no red nodes and is O(#statements).
2. Give each diagnostic `d` of statement k the key `(k, d.RelCoreIndex, d.Phase, d.Sequence, origin k)`.
   - **Boundary normalization:** while `RelCoreIndex ≥ CoreTokenCount(k)` and statement k+1 has parse info, rewrite the key to `(k+1, RelCoreIndex − count(k), …)`.
   - This covers a statement without `;` whose syntax error or read-ahead lexer error falls on the next statement's first token.
   - The phase then orders the lexer error first, as in PostgreSQL time. Equal keys break ties by origin statement.
3. Stable-sort the keys, which is almost a merge.
4. Absolute `Position` is the statement's red position plus `RelLocation`. `CursorPosition` comes from the tree's lazy code-point index.
5. `FirstError` is the first Error. NOTICE and WARNING entries keyed after `FirstError` are flagged `IsReachedByPostgres = false`. The cap never drops anything keyed at or before `FirstError`.

No prefix sums over token counts are needed. The keys depend only on statement order, so they survive statement reuse unchanged.

### 5.3 Edited and factory trees: **no** per-node diagnostics [design decision]

- Green `Update`, `WithSlots` and factory methods create a RawStatement or root **without** parse info. It gets `ContainsUnverified`, which is inherited upward, and it reports no diagnostics.
- Unchanged statements keep their exact parse info, because their green node is reused by reference.
- `SetAnnotations` clones keep the parse info, since the text is unchanged.
- **API:**
  - `tree.Status` is `Parsed` or `PartiallyVerified`.
  - `tree.Verify()` parses each unverified statement's text with the correct LR base, without changing the tree. It returns PostgreSQL-ordered diagnostics plus `RoundTrips`: whether the parsed green is `Equivalent` to the factory green, ignoring trivia and elastic trivia.
  - `tree.Reparse()` returns a fully verified tree. Verified statements are reused and only unverified ones are parsed.
- **Justification:**
  1. PostgreSQL diagnostics depend on context: the lookahead token, %nonassoc entries, default reductions, LR depth, first-error termination and read-ahead timing. A diagnostic carried on a node into a new context can be wrong, which breaks G2.
  2. Diagnostics on greens would exclude those nodes from the token and node caches, as in Roslyn, and would cost a ConditionalWeakTable entry each.
  3. Statement-granular verification is cheap (one statement parse) and exact.
  4. Malformed factory input is a programming error and throws at the factory call (§7.2), so there is no "factory diagnostic".

### 5.4 Node-level queries

- `node.GetDiagnostics()` and `node.ContainsDiagnostics` find the enclosing statement by binary search on the tree's lazily cached `int[]` of statement full starts (chunked for huge lists). They then filter that statement's parse info by span.
- Cost: O(log m + log d). There is no ancestor walk, which matters on 1M-deep chains.

---

## 6. Red layer (public, `PostgreSQL.Parser.Syntax`)

### 6.1 `SyntaxNode` (48 bytes) [roslyn layout]

```csharp
public closed partial class SyntaxNode
{
    internal readonly GreenNode Green;          // 8
    private readonly SyntaxNode? _parent;       // 8
    internal SyntaxTree? _syntaxTree;           // 8: set on the root, cached lazily on others (iterative upward walk) [roslyn]
    internal readonly int Position;             // 4 (+4 padding) → 48 B
    private protected SyntaxNode(GreenNode green, SyntaxNode? parent, int position);

    public SyntaxKind Kind => Green.Kind;       public ushort RawKind => Green.RawKind;
    public SyntaxNode? Parent => _parent;       public SyntaxTree SyntaxTree => _syntaxTree ?? ComputeSyntaxTree(this);
    public TextSpan FullSpan => new(Position, Green.FullWidth);
    public TextSpan Span => new(Position + Green.LeadingTriviaWidth, Green.Width);   // O(1) (§2.2)
    public int SpanStart => Position + Green.LeadingTriviaWidth;
    public bool IsMissing => Green.IsMissing;   public bool ContainsMissing => (Green.Flags & NodeFlags.ContainsMissing) != 0;
    public bool ContainsSkippedText { get; }    public bool ContainsAnnotations { get; } public bool IsVerified { get; }
    public ChildSyntaxList ChildNodesAndTokens();               // struct list, flattens list slots [roslyn]
    // Navigation, all iterative: Ancestors, FirstAncestorOrSelf, Descendant*, FindToken, FindNode, FindTrivia,
    //   GetFirstToken/GetLastToken (pooled enumerator stacks [roslyn SyntaxNavigator]), Traverse() (Enter/Exit events)
    public bool IsEquivalentTo(SyntaxNode? other, SqlEquivalence mode = SqlEquivalence.Default);   // iterative
    public bool IsIncrementallyIdenticalTo(SyntaxNode? other) => other is not null && Green == other.Green;
    public string ToFullString();               // pristine parse: Text.Substring(FullSpan); otherwise green WriteTo
    public override string ToString();          // same idea, over Span
    public abstract void Accept(SqlSyntaxVisitor v);  public abstract TResult Accept<TResult>(SqlSyntaxVisitor<TResult> v);
    internal abstract SyntaxNode? GetNodeSlot(int slot);     // creates the red child
    internal abstract SyntaxNode? GetCachedSlot(int slot);   // does not create it
    internal virtual bool ShouldCreateWeakList(int slot) => false;
}
```

`SqlEquivalence` has these values:
- `Default`: ignores trivia and keyword case, and compares identifiers by `ValueText` and strings by decoded value.
- `Text`: compares token texts.
- `Full`: also compares trivia.

### 6.2 Child creation and positions [roslyn]

- `GetRed(ref field, slot)` and `GetRedAtZero(ref field)` create children with `Interlocked.CompareExchange`, so every thread sees the same red child.
- `GetChildPosition(slot)` walks back to the nearest cached sibling or sums green widths: O(slots).
- Red children of list elements report the list's parent as their parent [roslyn GetRedElement].
- Big lists use `ListLots` offsets for O(1) positions and binary-search `ChildThatContainsPosition`.
- **Weak red lists** [roslyn WithManyWeakChildren] apply to `[WeakRedList]` slots: the root statement list, BEGIN ATOMIC bodies and lists with more than 4096 elements.
  - Element red nodes can then be collected after a walk.
  - Chunked lists create weak-reference arrays per chunk, lazily, and compute positions from the chunk directory, so there are no O(n) eager arrays and no LOH.

### 6.3 Lists (structs)

- `SyntaxList<T>` wraps either the red list node or the single element.
  - `Count`, `this[int]` and a struct enumerator make list patterns like `[var a, .., var z]` work.
  - The old `AsSpan()` goes away, because elements are created lazily.
- `SeparatedSyntaxList<T>` adds `GetSeparator(i)` and `GetWithSeparators()`, which returns a `SyntaxNodeOrTokenList`.
- `SyntaxTokenList` and `SyntaxTriviaList` hold (parent or token, green, position, index).

### 6.4 `SyntaxToken`, `SyntaxTrivia`, `SyntaxNodeOrToken`

```csharp
public readonly struct SyntaxToken : IEquatable<SyntaxToken>          // 24 B [roslyn]
{
    internal SyntaxToken(SyntaxNode? parent, GreenToken? node, int position, int index);
    public SyntaxKind Kind { get; }  public string Text { get; }   // Text never allocates
    public string ValueText { get; }   // keyword: kwlist name. Identifier: per tree NAMEDATALEN. String: decoded. Number: text
    public object? Value { get; }      // boxes int/string; use the typed accessors instead:
    public bool TryGetInt32Value(out int value);  public bool ValueTextEquals(ReadOnlySpan<char> text);   // no allocation
    public TextSpan Span { get; }  public TextSpan FullSpan { get; }  public bool IsMissing { get; }
    public SyntaxTriviaList LeadingTrivia { get; }  public SyntaxTriviaList TrailingTrivia { get; }
    public SyntaxNode? Parent { get; }  public SyntaxToken GetNextToken(bool includeZeroWidth = false);   // iterative navigator
    public KeywordCategory KeywordCategory { get; }  public bool IsBareLabel { get; }
    public SyntaxToken WithLeadingTrivia(SyntaxTriviaList t); public SyntaxToken WithTrailingTrivia(SyntaxTriviaList t);
}
public readonly struct SyntaxTrivia { /* token (24) + green (8) + position + index = 40 B; GetStructure(): lazy red
                                         structured trivia cached in ConditionalWeakTable<SyntaxNode, SmallDictionary> [roslyn] */ }

[System.Runtime.CompilerServices.Union]
public readonly struct SyntaxNodeOrToken : System.Runtime.CompilerServices.IUnion, IEquatable<SyntaxNodeOrToken>
{
    private readonly SyntaxNode? _nodeOrParent; private readonly GreenToken? _token;    // _token == null ⇒ node
    private readonly int _position, _index;                                             // 24 B
    public SyntaxNodeOrToken(SyntaxNode node);        // case type 1
    public SyntaxNodeOrToken(SyntaxToken token);      // case type 2 (no other public one-parameter constructors)
    public bool HasValue => _token is not null || _nodeOrParent is not null;
    public object? Value => _token is not null ? AsToken() : _nodeOrParent;   // union protocol only; boxes tokens
    public bool TryGetValue([NotNullWhen(true)] out SyntaxNode? node);        // non-boxing, used by patterns
    public bool TryGetValue(out SyntaxToken token);                           // non-boxing, used by patterns
}
```

`child switch { SyntaxToken t => …, ExpressionSyntax e => …, SyntaxNode n => … }` is exhaustive and never boxes.

### 6.5 `SyntaxTree`

```csharp
public sealed class SyntaxTree
{
    public static SyntaxTree Parse(string text, ParseOptions? options = null, CancellationToken ct = default);
    public static SyntaxTree Parse(string text, RawParseMode mode, ParseOptions? options = null, CancellationToken ct = default);
    public ParseOptions Options { get; }  public RawParseMode Mode { get; }  public TreeStatus Status { get; }   // Parsed | PartiallyVerified
    public RootSyntax GetRoot();          // red root, created once (CAS)
    public string GetText();              // pristine: the original string; edited: written lazily and cached
    public LineMap Lines => field ?? Init(ref field, this);   // CAS-published, `field` keyword
    public ImmutableArray<Diagnostic> Diagnostics { get; }  public Diagnostic? FirstError { get; }   // §5.2
    public SyntaxTree WithChangedText(string newText, ReadOnlySpan<TextChange> changes, CancellationToken ct = default); // §8
    public SyntaxTree WithChangedText(string newText, CancellationToken ct = default);   // vectorized common prefix/suffix → one change
    public SyntaxTree WithRoot(RootSyntax root);                         // keeps options and mode; unverified parts as they are
    public VerificationResult Verify(CancellationToken ct = default);    // §5.3
    public SyntaxTree Reparse(CancellationToken ct = default);
    public GreenTokenStream EnumerateTokens(TextSpan span = default);    // (Kind, Span, FullSpan, Flags) from green, no red: LSP semantic tokens
    public IReadOnlyList<TextChangeRange> GetChangedSpans(SyntaxTree older);   // iterative diff that skips identical greens by reference
}
```

- Edit APIs called on a root that has a tree attach the result to a new tree with the same options and mode.
- A parentless factory node lazily gets a detached tree with default options, as in Roslyn.
- Script segments are parsed as their own trees with segment-relative positions; the script maps them back.

### 6.6 Complexity contract (G4; each line has a doubling test)

| API | Cost |
|---|---|
| `Kind`, `Parent`, `Span`, `FullSpan`, `Width`, flags, `IsMissing` | O(1) |
| `SyntaxTree` (first call per node) | O(depth), then O(1) |
| child access, token property | O(slots); O(log n) in big lists |
| `FindToken`, `FindNode`, `ChildThatContainsPosition` | O(depth × log fan-out) |
| `GetFirstToken`/`GetLastToken` | O(length of the left/right spine); documented (prefer `DescendantTokens` on deep chains) |
| `GetNextToken` in a loop | amortized O(1) per token |
| `Descendant*`, `Traverse`, `EnumerateTokens`, `ToFullString`, `IsEquivalentTo`, `NormalizeWhitespace`, `Verify` | O(n) |
| `GetDiagnostics(node)` | O(log m + log d) |
| `ReplaceNode` (k targets) | O(k·depth + copied slots); one list element: O(chunk) |
| `WithChangedText` | O(relexed statements + #statements/256 + #chunks) |

### 6.7 Extension seam for procedural-language plugins [design]

`closed` only forbids *direct* derivation from another assembly (`ERR_ClosedBaseTypeBaseFromOtherAssembly`). So the core declares:

```csharp
public abstract class ExtensionSyntaxNode : SyntaxNode   // open; plugin red classes derive from it (generated)
{
    protected ExtensionSyntaxNode(in ExtensionNodeContext context);   // opaque (green, parent, position)
    protected TNode? GetRedSlot<TNode>(ref TNode? cache, int slot) where TNode : SyntaxNode;
    protected SyntaxToken GetTokenSlot(int slot);  protected SyntaxToken? GetOptionalTokenSlot(int slot);
}
// green: internal sealed GreenExtensionNode(ushort rawKind, ExtensionNodeType type, GreenNode?[] slots).
// ExtensionNodeType is a static descriptor per plugin kind: slot shapes and a red factory.
```

- Plugins build greens through a public, handle-based `EmbeddedSyntaxBuilder` obtained from `IEmbeddedParseHost`. Tokens come from the core `TokenBuilder` with plugin raw kinds.
- Plugin trees can contain core SQL nodes (PL/pgSQL expressions); core trees never contain plugin nodes.
- Core internal switches stay exhaustive: `ExtensionSyntaxNode` is one case.
- Plugin raw kinds live at `0x8000 | (block << 10) | local`, i.e. 32 blocks of 1024 kinds each.
- `GreenNode` stays internal.

---

## 7. Editing and SQL generation

### 7.1 Generated `Update`, `With*`, `Add*` [roslyn]

- `Update(…)` returns `this` when every argument is reference-equal to the current value (nodes) or `==` (tokens).
- Otherwise it calls the factory, then copies annotations, but **not** parse info.
- `WithX` calls `Update`; `AddX(params ReadOnlySpan<T>)` exists for list slots.

### 7.2 `SyntaxFactory`: validated and injection-safe

- **Tokens:**
  - `Token(kind[, KeywordCasing])` returns canonical text with **elastic marker** trivia, as Roslyn does.
  - `Identifier(string name)` quotes the name the way `quote_identifier` does: unless it is lowercase-simple and not a non-unreserved keyword, it is quoted with `""` doubling. It throws on U+0000. Its `ValueText` always equals `name`, and it is valid in every name position.
  - `QuotedIdentifier(name)` always quotes.
  - `StringLiteral(value, StringStyle.Auto|Standard|Dollar|Escape)` uses `'…'` with `''` doubling; standard_conforming_strings is ON in PostgreSQL 19. Dollar tags are chosen so that `(value + $tag$).IndexOf($tag$) == value.Length`. It throws on U+0000.
  - `IntegerLiteral`, `NumericLiteral(string)` (validated with the lexer's number rules), `Parameter(n)`.
  - `Operator(string)` is validated with scan.l's operator cut rules: no `--` or `/*`, and the trailing `+`/`-` rule.
  - `Comment(text)`: a `--` comment may not contain an EOL, and `/* */` nesting must balance.
- **Nodes:** the full generated factory validates every token slot's kind (`ArgumentException`). Convenience overloads create the fixed tokens.
  - Example: `BetweenExpression(expr, lower, upper, negated: false, symmetry: SyntaxKind.None)`.
- **Fragments:** `ParseStatement`, `ParseExpression` (PLpgSQL_EXPR mode) and `ParseTypeName` give verified building blocks.

### 7.3 `SqlWriter` and lexical safety

- `SqlWriter.Write(node, TextWriter, SqlWriteOptions)` / `node.ToSql()` writes tokens with their existing trivia.
- Where elastic or empty trivia leaves two tokens adjacent, it inserts the minimal separator such that `IsLexicallySafe(left, separatorText, right)` holds.
  - Fixed-text pairs are answered from a generated table: `(`, `)`, `,`, `;` are self-delimiting, while `:`+`:`, `.`+`.`, `-`+`-`, `/`+`*` and two operator characters are not.
  - Every other pair is relexed, about 30 ns per pair: the concatenation must yield exactly `[left, right]`.
  - This also catches word+word, number+identifier, `$` continuation, two string literals separated only by a newline (continuation!), and `--` comments without a following EOL.
- Parsed regions never need checking, because their trivia is original. This is what gives G7.

### 7.4 Replace, Insert and Remove: iterative path copying [design; Roslyn semantics]

```csharp
public static class SyntaxNodeExtensions
{
    extension<TRoot>(TRoot root) where TRoot : SyntaxNode
    {
        public TRoot ReplaceNode(SyntaxNode oldNode, SyntaxNode newNode);
        public TRoot ReplaceNodes<TNode>(IEnumerable<TNode> nodes, Func<TNode, TNode, SyntaxNode> compute) where TNode : SyntaxNode;
        public TRoot ReplaceToken(SyntaxToken oldToken, SyntaxToken newToken);
        public TRoot ReplaceTrivia(SyntaxTrivia oldTrivia, SyntaxTrivia newTrivia);
        public TRoot InsertNodesBefore(SyntaxNode nodeInList, IEnumerable<SyntaxNode> newNodes);  // and After / Tokens / Trivia
        public TRoot? RemoveNode(SyntaxNode node, SyntaxRemoveOptions options);    // Keep{Leading,Trailing,Exterior}Trivia | KeepEndOfLine | AddElasticMarker
        public TRoot? RemoveNodes(IEnumerable<SyntaxNode> nodes, SyntaxRemoveOptions options);
        public TRoot NormalizeWhitespace(string indentation = "    ", string eol = "\n", CancellationToken ct = default);
        public TRoot WithAdditionalAnnotations(params ReadOnlySpan<SyntaxAnnotation> a);  // + TrackNodes / GetCurrentNode(s)
    }
}
```

**Algorithm.** No recursive rewriter is used. Roslyn's `Replacer` visits every node whose span intersects any target and checks all k spans per node, which is O(n·k).
1. Collect the targets' red ancestor chains with iterative parent walks into a map `red ancestor → set of changed slot indices`.
2. Process in post-order: sort by depth, deepest first, so nested targets are rewritten before their containers. That gives `compute(original, rewritten)` Roslyn's meaning.
3. For each affected ancestor, rebuild with the generated `WithSlots`. List edits splice the green list, choosing the shape again.
4. Separator handling and residual trivia follow Roslyn's `SyntaxNodeRemover`: for a removed list element, remove the following separator, or the preceding one if it was last, and move the kept trivia to the next token.
5. Removing a required slot throws `InvalidOperationException`; an optional slot becomes null.
6. The result is a new red root on a new tree (same options), unverified wherever parse info was dropped.

### 7.5 Annotations

- These follow Roslyn: `SyntaxAnnotation(kind, data)` is stored in a static `ConditionalWeakTable<GreenNode, SyntaxAnnotation[]>`, with `HasAnnotationsDirectly` and `ContainsAnnotations`.
- `GetAnnotatedNodes`, `TrackNodes` and `GetCurrentNode(s)` use green-filtered iterative descent: `ContainsAnnotations` prunes subtrees without creating red nodes.
- Annotated statements are never reused by incremental reparse, as in Roslyn's `CanReuse`.

### 7.6 Visitors, walkers, rewriters, transformer

- **Generated:**
  - `SqlSyntaxVisitor`, `SqlSyntaxVisitor<TResult>`, `SqlSyntaxVisitor<TArg, TResult>`;
  - `SqlSyntaxWalker` (with token and trivia depth options);
  - `SqlSyntaxRewriter` (`VisitX => node.Update(Visit(children)…)`, with `VisitList` overloads [roslyn]).
- The walker and rewriter recurse by API design and are guarded (§9). Each `Visit` increments a depth counter. Past 32 levels it calls `RuntimeHelpers.TryEnsureSufficientExecutionStack()`, and on failure it continues the subtree via `StackGuard.RunOnLargeStack`.
- **Iterative alternatives**, used by all library code and recommended for linters:
  - `node.Traverse()` yields Enter/Exit events.
  - `SqlSyntaxTransformer` provides `ShouldDescend`, post-order `TransformNode(original, rewritten)` and `TransformToken`. It uses an explicit stack and creates red nodes only for subtrees it descends into.

### 7.7 `NormalizeWhitespace` (iterative, O(n))

1. A green pre-order walk with an explicit frame stack `(node, slot, depth, hint)` yields `(token, indentDepth, breakBefore)`. Hints come from generated slot metadata (`[Format(...)]` attributes on the partial properties; the style rules belong to the formatter design). There are no per-token ancestor walks; Roslyn's `GetDeclarationDepth` walks ancestors recursively for every token.
2. For each token pair, choose the separator (EOL + indent, space or none), always subject to `IsLexicallySafe`. Comments are kept, with an EOL forced after `--`.
3. Rebuild the greens bottom-up with `WithSlots`, reusing a green unchanged when all its slots are identical.
4. Create the red root. Statements become unverified; `Verify` or `Reparse` costs one parse.

### 7.8 Embedded PL trees (integration points only; details in `pl-plugin-design`)

- The embedded parse cache is `ConditionalWeakTable<GreenToken, EmbeddedParseCache>`, keyed by the body string token's green identity plus (language, options).
- It holds the green embedded root and its diagnostics, so bodies of reused statements are not reparsed. Identical bodies anywhere share one parse.
- The red embedded root is created per host-token occurrence, with positions mapped through `EmbeddedSource`.
- **Editing:** edit the embedded tree, then `EmbeddedSource.Encode(newBodyText, preferredStyle)`, then `ReplaceToken` on the host.
  - The encoder keeps the original quoting when it can: the dollar tag if it is still safe, `''` doubling for standard strings, `\` and `'` escaping for E''.
  - Otherwise it falls back to a fresh dollar tag. It throws on U+0000.
  - Cost: O(body) + O(depth).
- Property test: decode(encode(s)) == s for every quoting style.

---

## 8. Incremental reparse (statement-granular blender) [design]

**Why statement granularity.** Bison exactness makes sub-statement reuse unsound in general. A subtree's diagnostics and acceptance depend on:
- the lookahead token (default reductions vs explicit errors, 181 %nonassoc entries);
- the absolute LR depth (YYMAXDEPTH);
- read-ahead timing.

Top-level statements are independent by §4.4, with only the LR base and the boundary token as inputs.

```csharp
internal static SyntaxTree ParseIncremental(SyntaxTree old, string newText, TextChangeRange change, CancellationToken ct)
{
    if (old.Mode != RawParseMode.Default || old.Options.Recovery == ErrorRecovery.StopAtFirstError) return FullParse();
    var stmts = old.GreenRoot.Statements;  int m = stmts.Count;  var starts = old.StatementFullStarts;   // lazy, cached
    int a = IndexOfStatementContaining(starts, change.Span.Start);          // m ⇒ inside EOF trivia
    while (a > 0 && (!HasInfo(stmts[a - 1]) || !EndsWithSemicolon(stmts[a - 1]))) a--;   // predecessor depended on what followed
    int delta = change.NewLength - change.Span.Length, newChangeEnd = change.Span.Start + change.NewLength;
    using var p = Parser.Rent(newText, start: a < m ? starts[a] : old.EofFullStart, lrBase: a == 0 ? 1 : 3, old.Options, ct);
    var fresh = ArrayBuilder<GreenNode>.GetInstance();  int b = -1;
    while (p.TryParseTopLevelStatement(out var s))
    {
        fresh.Add(s);
        if (!EndsWithSemicolon(s) || p.NextFullStart < newChangeEnd) continue;
        int j = BinarySearch(starts, p.NextFullStart - delta);             // same text and INITIAL state from here on
        if (j >= 0 && CanReuseFirst(stmts[j], newIndex: a + fresh.Count)) { b = j; break; }
    }
    // new root = stmts[0..a) + fresh + (b ≥ 0 ? stmts[b..m) + old EOF + old root info : parser's EOF + root info)
}
static bool CanReuseFirst(GreenNode s, int newIndex) =>
    HasInfo(s) && !s.ContainsAnnotations &&
    (BaseFor(newIndex) == Info(s).LrBase ||
     (!Info(s).HitLrLimit && Math.Max(BaseFor(newIndex), Info(s).LrBase) + Info(s).MaxLrAboveBase < 10_000));
```

- **Soundness.** The new parse stops at a new statement boundary that:
  - follows a present `;`;
  - lies past the change;
  - maps to an old statement full start.

  From that point the text is identical and flex is in INITIAL. The `_LA` filter never reads ahead across a `;`, and the statements are independent. So every later statement, the EOF and the root info are identical. The only exception is the first reused statement's LR base when its index parity moves between 0 and ≥ 1, which `CanReuseFirst` checks.
- Prefix statements are untouched, because the change lies after them. The backward extension covers predecessors that ended without `;` (missing-`;` recovery, read-ahead, EOF).
- Parse info travels with the reused greens, so G2 and G3 hold, and the diagnostic keys need no adjustment (§5.2).
- **Cost:** O(text of the reparsed statements) plus the list splice. The splice is O(#statements × 8 B), or O(256 + #chunks) once the list is chunked. The new tree's statement-start array is rebuilt lazily.
- Unverified statements (edited trees) are always reparsed. They are never candidates.
- **Tests (gate):** random edits over all corpora, including insert/delete of `;`, quotes, `/*`, `$$`, `U&`, NUL and `UESCAPE`, typing sequences, and statements next to the YYMAXDEPTH boundaries. The incremental result must be `Equivalent(Full)` to a full parse, with an identical diagnostic list.

---

## 9. Stack-safety catalogue

| Operation | Technique |
|---|---|
| Lexing, filtering, token building | iterative |
| Parsing | `EnterRecursion`, hard cap, statement-level large-stack retry (§4.5) |
| Green construction, flags, widths | O(1) per node, bottom-up |
| `WriteTo`, `ToFullString`, `ToString` | pooled explicit stack (Roslyn); pristine fast path is a substring |
| `GetFirstTerminal`/`GetLastTerminal`, trivia widths | loops / cached |
| `Equivalent` (green and red) | explicit pair stack (Roslyn's green `IsEquivalentTo` recurses) |
| `PgLocation`, validator, `GetChangedSpans` | iterative |
| Red child creation | lazy, one level per call |
| `SyntaxTree` lookup, `Ancestors`, `FindToken`/`FindNode`/`FindTrivia` | loops [roslyn] |
| `Descendant*`, `ChildNodesAndTokens`, annotation search | pooled enumerator stacks [roslyn SyntaxNode.Iterators] |
| `GetNextToken`/`GetPreviousToken` | iterative navigator with pooled stacks [roslyn] |
| Replace/Insert/Remove, `NormalizeWhitespace`, `SqlWriter`, `Verify` | explicit stacks (§7.4, §7.7) |
| Public `SqlSyntaxWalker`/`SqlSyntaxRewriter`/user recursion | depth counter → `TryEnsureSufficientExecutionStack` → `StackGuard.RunOnLargeStack` |

**`StackGuard.RunOnLargeStack` contract:**
- It runs on a new thread with `ParseOptions.LargeStackSize`: 256 MB on 64-bit, 64 MB on 32-bit.
- It catches everything, captures it with `ExceptionDispatchInfo`, joins and rethrows on the caller.
- A semaphore caps hops at `ProcessorCount`. Nested hops from a hop thread bypass the semaphore, so there is no deadlock. The semaphore wait is cancellable.
- If no thread can be started (WASM, sandbox), it throws `InsufficientExecutionStackException`. This is documented and is the only exception of its kind.
- Callbacks may run on another thread; this is documented, and the iterative alternatives exist for thread-affine code.

---

## 10. Source generator and kind manifest

**Inputs** (incremental generator, netstandard2.0):
- `[SyntaxNode]`/`[SyntaxCategory]` partial classes with C# partial properties, as in the old design §2.1. Optional means a nullable type, and slot order is declaration order.
- Property attributes: `[TokenKinds]`, `[WeakRedList]`, `[Format(...)]`, `[NotCacheable]`.
- Node attribute: `[SyntaxNode(HasParseInfo = true)]`, for RawStatement and the roots.
- `SyntaxKinds.manifest`, plus `SyntaxKinds.Shipped.txt`.
- The vendored `kwlist.h`.
- The models are equatable and read nullability through `NullableAnnotation`, never from display strings.
- Aggregates are fed only projected `(Name, Kinds, Base, IsCategory)` models, so editing a slot does not regenerate the aggregates.

**Per node** (example `BetweenExpressionSyntax`, slots `Expression, NotKeyword?, BetweenKeyword, SymmetryKeyword?, LowerBound, AndKeyword, UpperBound`):

```csharp
// green
internal sealed partial class BetweenExpressionSyntax : InternalSyntax.ExpressionSyntax
{
    internal readonly ExpressionSyntax expression, lowerBound, upperBound; internal readonly GreenToken? notKeyword, symmetryKeyword;
    internal readonly GreenToken betweenKeyword, andKeyword;
    internal BetweenExpressionSyntax(ExpressionSyntax expression, GreenToken? notKeyword, GreenToken betweenKeyword,
        GreenToken? symmetryKeyword, ExpressionSyntax lowerBound, GreenToken andKeyword, ExpressionSyntax upperBound)
        : base((ushort)SyntaxKind.BetweenExpression)
    {
        SlotCount = 7;
        Adopt(expression); this.expression = expression;
        if (notKeyword is not null) { Adopt(notKeyword); this.notKeyword = notKeyword; }
        /* … */
        SetTriviaWidths(expression, upperBound);           // first and last slots are required: no ?: chain
    }
    internal override GreenNode? GetSlot(int i) => i switch { 0 => expression, 1 => notKeyword, 2 => betweenKeyword,
        3 => symmetryKeyword, 4 => lowerBound, 5 => andKeyword, 6 => upperBound, _ => null };
    internal override SyntaxNode CreateRed(SyntaxNode? parent, int position) => new Syntax.BetweenExpressionSyntax(this, parent, position);
    internal override GreenNode WithSlots(ReadOnlySpan<GreenNode?> s) => KeepAnnotations(GreenFactory.BetweenExpression(
        (ExpressionSyntax)s[0]!, (GreenToken?)s[1], (GreenToken)s[2]!, (GreenToken?)s[3], (ExpressionSyntax)s[4]!, (GreenToken)s[5]!, (ExpressionSyntax)s[6]!));
    internal override GreenNode SetAnnotations(SyntaxAnnotation[]? a) => /* clone with the same fields */;
}
// red (implements the user's partial properties)
partial class BetweenExpressionSyntax
{
    private ExpressionSyntax? _expression, _lowerBound, _upperBound;   // red caches for node slots only
    internal BetweenExpressionSyntax(InternalSyntax.BetweenExpressionSyntax g, SyntaxNode? p, int pos) : base(g, p, pos) { }
    private InternalSyntax.BetweenExpressionSyntax G => Unsafe.As<InternalSyntax.BetweenExpressionSyntax>(Green);
    public partial ExpressionSyntax Expression => GetRedAtZero(ref _expression)!;
    public partial SyntaxToken? NotKeyword => G.notKeyword is { } t ? new SyntaxToken(this, t, GetChildPosition(1), GetChildIndex(1)) : null;
    public partial SyntaxToken BetweenKeyword => new(this, G.betweenKeyword, GetChildPosition(2), GetChildIndex(2));
    /* … */
    internal override SyntaxNode? GetNodeSlot(int i) => i switch { 0 => GetRedAtZero(ref _expression), 4 => GetRed(ref _lowerBound, 4), 6 => GetRed(ref _upperBound, 6), _ => null };
    internal override SyntaxNode? GetCachedSlot(int i) => i switch { 0 => _expression, 4 => _lowerBound, 6 => _upperBound, _ => null };
    public override void Accept(SqlSyntaxVisitor v) => v.VisitBetweenExpression(this);
    public override TResult Accept<TResult>(SqlSyntaxVisitor<TResult> v) => v.VisitBetweenExpression(this);
    public BetweenExpressionSyntax Update(ExpressionSyntax expression, SyntaxToken? notKeyword, SyntaxToken betweenKeyword,
        SyntaxToken? symmetryKeyword, ExpressionSyntax lowerBound, SyntaxToken andKeyword, ExpressionSyntax upperBound);
    public BetweenExpressionSyntax WithExpression(ExpressionSyntax expression) => Update(expression, NotKeyword, BetweenKeyword, SymmetryKeyword, LowerBound, AndKeyword, UpperBound);
    /* With* for every slot */
}
```

**Other outputs:**
- **Per node:** the public `SyntaxFactory` overloads (full and validated; convenience) and the internal `GreenFactory` method, which uses the node cache for ≤ 3-slot cacheable kinds.
- **Per category** (a `closed partial class` at both layers): `private protected` constructors and the generated `Missing{Category}Syntax`.
- **Aggregates:**
  - the `SyntaxKind : ushort` enum, taken only from the manifest;
  - `SyntaxFacts`: canonical, upper and lower texts; keyword categories and bare-label flags from kwlist; the allocation-free keyword lookup; the predicate bitmask table; `IsLexicallySafe` pair tables;
  - `SlotInfo` tables (name, shape, optional, token kinds, weak, format hints) used by generic algorithms and the formatter;
  - visitors, walker and rewriter.
  - In **extension mode**, for plugins: the same model emits `ExtensionSyntaxNode` facades over `GreenExtensionNode`, the plugin's own kind enum in its block, and the plugin's visitors.
- **Kind manifest:**
  - It is append-only, with explicit numbers. 1 is `List`. Tokens and trivia take 2–999, keywords 1000–2999 (stable, independent of kwlist order) and nodes 3000+.
  - Generator errors are raised for a missing entry, renumbering or reuse. Deleted kinds stay as `[Obsolete]`.
  - A test compares the manifest with `Shipped.txt`, and kwlist ↔ keyword entries with REL_19 `kwlist.h` (499 entries).
- **Tests:**
  - snapshot tests of the emitted code;
  - incrementality: other nodes stay `Cached` after a slot edit;
  - compiling the generated code with warnings as errors;
  - `WithSlots`/`GetSlot` round-trip tests for every kind.

---

## 11. Thread safety

- **Greens** are immutable after construction. Their lazy value caches are written with benign races via `Volatile.Write`. They can be shared across trees and threads.
- **Red nodes** create children with `Interlocked.CompareExchange`, so there is exactly one red child per slot. `_syntaxTree` is a benign cached race. Weak slots use the CAS loop from Roslyn's `CreateWeakItem`.
- **`SyntaxTree`** lazy members (`Lines`, `Diagnostics`, statement starts, code-point index, text) are CAS-published through `field`.
- **Global caches** (fast-path singletons, the shared token table, `StringTable`, the node cache) are lock-free and lossy. Readers verify every hit, and writers use `Volatile.Write`.
  - The local first-level tables belong to the pooled parser, so there are no shared writes on a hit.
  - An `AppContext` switch disables the shared tables, for benchmarks and isolation.
- **Parsers** are pooled per thread and never shared. The large-stack worker receives its parser instance explicitly.
- **Determinism:** the same text and options give green trees that are structurally equal (object sharing may differ) and identical diagnostics, on every thread and stack path.

---

## 12. Performance targets and benchmark plan

| Metric | Target [measure] | Justification |
|---|---|---|
| Lex to `TokenData` | ≥ 300 MB/s | from the plan; about 20 ns per token |
| Parse to green (warm, one thread, regress corpus) | floor ≥ 50 MB/s, goal 70; ≥ 1.0× `raw_parser` | per-token budget about 130 ns (below) |
| Allocated / retained (green) | ≤ 12 / ≤ 10 B per char (≈ 65 B per token expected) | §3.5; `TokenData` is pooled |
| Tokens with no allocation (tier 0 + 1 hits) | ≥ 75 % | high keyword and punctuation density in SQL |
| Red materialization | ≤ 10 B per char; ≥ 25 M nodes/s | 48–64 B per node; one CAS per child |
| Incremental 1-char edit (10 MB script, statements ≤ 4 KB) | p50 < 0.5 ms, p99 < 2 ms | relex + parse ≤ 8 KB (≈ 0.15 ms) plus an O(#chunks) splice |
| `ToFullString` (pristine / edited) | ≥ 2 GB/s / ≥ 300 MB/s | substring vs. iterative `WriteTo` |
| `NormalizeWhitespace` / `SqlWriter` | ≥ 25 / ≥ 150 MB/s | one token pass + rebuild / streaming |
| Deep inputs (1M-term left chain, 9,993 nested parens, 1M-element IN list) | every operation in §6.6 is linear; doubling ratio ≤ 2.3; no stack overflow | §2.2, §9 |
| Parallel parsing (32 cores, independent files) | ≥ 20× | no locks; local caches first |

The parse-to-green budget of about 130 ns per token breaks down as:
- lexing: 22 ns;
- dispatch, cursor and LR accounting: 30 ns;
- token building: 12 ns (4 ns on the fast path);
- nodes: 0.9 × 25 ns;
- lists: 8 ns;
- margin.

**Comparison with Roslyn.**
- Roslyn's C# parser uses the same mechanisms: the QuickScanner and text-keyed token cache, the node cache, pooled builders, 24-byte greens and 48-byte reds.
- Per token, we should match or beat it:
  - SQL has more fixed-text tokens, which hit tier 0;
  - no speculative parsing;
  - no preprocessor;
  - a simpler lexical grammar.
- On the other side, Bison emulation adds about 3–5 ns per token (LR counter, nonterminal marks). We also add 8 B per green nonterminal, but need no red-side caches.
- We therefore expect MB/s and B/token in the same range as Roslyn's. This is a **reference point**, not a gate.
- Roslyn's numbers are measured, not quoted: `CSharpSyntaxTree.ParseText` over `refs/roslyn/src/Compilers/CSharp/Portable`, on the same machine, with the same BenchmarkDotNet configuration and columns.

**Benchmarks** (BenchmarkDotNet, `[MemoryDiagnoser]`):
- **Custom columns:** MB/s, tokens/s, B/char, B/token, retained B/char (`GC.GetTotalMemory(true)` delta with the tree kept alive), Gen2 and LOH counts.
- **Micro:**
  - `TokenBuilder` ns per token by tier, with hit rates from a `PGPARSER_STATS` build;
  - node creation with and without the node cache (A/B);
  - red child creation;
  - `Span` on a 1M-deep chain;
  - `FindToken`; a `GetNextToken` loop; `ChildNodesAndTokens`; `IsLexicallySafe`.
- **Macro:**
  - `Parse`, `Parse+EnumerateTokens` (green, for LSP), `Parse+DescendantNodesAndTokens` (red);
  - `ToFullString` pristine and edited, `NormalizeWhitespace`, `SqlWriter`;
  - `ReplaceNode` at depth 1, 100 and 1M; `RemoveNodes(k = 1000)`; `IsEquivalentTo`;
  - `WithChangedText` keystroke streams (p50/p99) on 1 MB, 10 MB and 50 MB scripts; `Verify` after edits;
  - parallel parsing; cold start (separate process).
- **Corpora:** regress, contrib, a pg_dump of the regression database, TPC-H, a generated 10 MB DML script, a 50 MB schema dump (500k statements), and the pathological generators from the plan.
- **Baselines:** `pgo_bench` (`raw_parser`) on identical batches, and Roslyn as above. Both are recorded in `docs/perf.md`.
- **CI gate:** ±10 % in time and allocation against stored BenchmarkDotNet JSON. Cache-hit-rate floors are asserted in the stats build.

---

## 13. Tests added by this design

- **Round trip G1:** every corpus record, mutant, fuzz input and mode, including recovery trees, U+0000 and lone surrogates.
- **Green validator** (§2.6) after every test parse; widths and flags recomputed.
- **Incremental equals full** (§8): random edits over every corpus, and keystroke replays.
- **Statement-independence test** (§4.4).
- **Factory round trip** (G7): random typed trees from `SyntaxFactory` with random identifier and literal payloads (keywords, quotes, `$`, `--`, `*/`, Unicode). They must satisfy `ToSql` → `Parse` → `Equivalent`, with no injection (statement count preserved).
- **Embedded encode/decode** property tests.
- **Doubling tests** for every API in §6.6 on 1M-deep chains, 1M-element lists and 500k-statement scripts.
- **Stack tests** on a 1 MB-stack thread:
  - every library operation on 1M-deep trees completes;
  - walker hops and exception marshalling work.
- **Concurrency:** 32 threads share one tree and race red creation, `Diagnostics` and `EnumerateTokens`, with identical results.
- **Shape tests:** chunked lists with the threshold set to 8 (whole suite); `TokenData` windowing equals eager lexing.

---

## 14. Plan deltas

- **"Syntax tree (Roslyn semantics, lean storage)"** is replaced by this document:
  - `TokenData` stays as the transient, windowed and pooled parser input;
  - `SyntaxToken` becomes `(parent, green, position, index)`;
  - trivia become green objects;
  - the old position tables, missing-token side table and lazy gap trivia are removed;
  - `SyntaxList.AsSpan` is removed.
- **"no per-token heap allocations"** becomes: no allocation for `TokenData`, at least 75 % of tokens allocation-free through deduplication, and ≤ 12 B/char overall (re-baselined at M2).
- **Diagnostics section:** the ordering keys become statement-relative, inside `StatementParseInfo`. Add the boundary normalization (§5.2) and the unverified/`Verify`/`Reparse` model (§5.3).
- **Parser:**
  - green creation at Eat (§4.1);
  - `PgLocation` on greens plus captured full starts (§4.3);
  - the statement-independence invariant (§4.4);
  - statement-level large-stack retry (§4.5);
  - `StopAtFirstError` remainder as a single trivia (§4.6).
- **Generator:** emits both layers, `WithSlots`, factories, `SlotInfo`, extension mode and the shipped-kinds check.
- **Milestones:**
  - M0: green/red infrastructure, the generator for both layers, the caches and `StackGuard` skeleton.
  - M2: incremental reparse, `SqlWriter`, edit APIs, then freeze.
  - M9: chunked lists, cache tuning, and the Roslyn baseline in `docs/perf.md`.
- **Verification:** add the gates of §13.


### keyDecisions (18)

- Adopt Roslyn's two-layer tree. Internal green nodes are position-independent and own their text and trivia, so they can be shared across trees, threads and incremental versions. Public red nodes are created lazily with compare-and-swap. SyntaxToken (24 B), SyntaxTrivia (40 B) and SyntaxNodeOrToken (24 B) are structs. The scan.l-exact TokenData stream stays the parser's input, but only as transient data.
- TokenData is windowed and pooled. The lexer resumes at flex INITIAL boundaries and windows end at a ';' at bracket depth 0 and psql begin-depth 0. Consumed statements are compacted away, so TokenData memory is O(largest statement) and nothing is retained after the parse. A test proves the stream is identical to eager lexing.
- The green base uses Roslyn's 24-byte layout: a ushort kind, 12 flag bits plus a 4-bit slot count, and an int full width. Green nonterminals (32 B) also cache their leading and trailing trivia widths. Span and Width are therefore O(1) even on 1M-deep left-associative chains, where Roslyn's descent to the first terminal would make Span over all nodes O(n²).
- Token shapes: kind-only FixedToken singletons carrying an Upper/Lower keyword-spelling bit (SQL is case-insensitive), FixedTokenWithTrivia, TextToken, and Identifier/Integer/StringToken with lazily cached values. MissingToken is a singleton. U&…UESCAPE is one token whose trailing trivia ends in a structured UescapeClauseTrivia.
- Trivia split follows Roslyn's rule: trailing trivia runs up to and including the first end-of-line. Skipped-token runs become SkippedTokensTrivia in the next present token's leading trivia. Text from U+0000 on becomes InvisibleTextTrivia after EOF. The StopAtFirstError remainder is a single SkippedTextTrivia.
- Deduplication has three tiers. Tier 0: singletons per (kind, spelling, trailing shape) with no hashing, the QuickScanner analogue. Tier 1: a two-level text-keyed token cache (local 2K, shared 64K) keyed by kind plus a full text of at most 42 characters. Tier 2: a whitespace trivia cache and StringTable interning of strings of at most 64 characters. Roslyn's lossy node cache covers plain nodes with up to 3 slots. All caches are lock-free and bounded.
- Lists use Roslyn's shapes: a null slot when empty, the element itself for one element, List2/List3, ListMany, and ListLots with offsets from 10 elements. New: ListChunked from 4096 elements, in 256-element chunks plus a directory. It avoids LOH churn and O(n) copies when editing huge statement lists and VALUES/IN lists. Weak red children are used for statement lists and huge lists.
- Diagnostics live only in per-statement parse info stored inline in the green RawStatement or root. It holds statement-relative ordering keys and positions, the core token count, the LR base and maximum height, and an ends-with-';' flag. The tree merges these lazily in statement order and normalizes keys that fall past a statement's end. FirstError and the PostgreSQL-reachability filter are computed at tree level.
- There are explicitly no per-node diagnostics. Factory-built or edited statements lose their parse info and become unverified; unchanged statements keep exact diagnostics. Verify() reports diagnostics plus a round-trip check without changing the tree, and Reparse() reparses only unverified statements. The reason: PostgreSQL errors depend on context (lookahead, %nonassoc, default reductions, LR depth, first-error stop), and diagnostics on greens would block cache sharing.
- Incremental reparse is per top-level statement. It requires a statement-independence invariant: a statement parse depends only on its tokens through ';', its LR base and the options, and this is tested. Relexing starts at the first affected statement's full start, extended back over predecessors without a ';'. Old statements are reused from the first aligned boundary past the change, with an LR-base parity check (1 vs 3 against YYMAXDEPTH).
- SyntaxNode and the category bases are C# 15 closed classes, and the internal green hierarchy is closed too. Procedural-language plugins get one open seam: ExtensionSyntaxNode, backed by an internal generic GreenExtensionNode and a public handle-based builder, with plugin raw kinds in reserved 1024-kind blocks. This keeps internal switches exhaustive while allowing PL plugin assemblies.
- No library algorithm recurses: WriteTo, Equivalent, navigation, Descendant*, Replace/Insert/Remove, NormalizeWhitespace, SqlWriter, PgLocation, the validator and the diff all use loops or explicit stacks. Public recursive walkers and rewriters guard their depth and continue on a large-stack thread with exceptions marshalled back, instead of throwing InsufficientExecutionStackException as Roslyn does. Iterative Traverse() and SqlSyntaxTransformer are provided.
- Edits use iterative bottom-up path copying through a generated WithSlots, with Roslyn's semantics for ReplaceNodes callbacks, RemoveNodes options and separator handling. This avoids the O(n·k) visit pattern of Roslyn's Replacer. Annotations follow Roslyn (a ConditionalWeakTable plus flags), and annotated statements are never reused incrementally.
- SQL generation is injection-safe. SyntaxFactory validates token kinds and token text: identifiers are auto-quoted like quote_identifier, string literals are encoded safely (including dollar-tag selection), and operators and comments are validated. Tokens default to elastic trivia. SqlWriter and NormalizeWhitespace insert minimal separators using an IsLexicallySafe pair table, with a fallback that relexes the pair, so every generated tree re-lexes token for token.
- Parser integration: green tokens are created exactly once, at Eat or Skip; LR accounting and recovery are unchanged. One pooled value stack builds lists. gram.y check locations are computed as a captured full start plus an iterative PgLocation offset over position-independent greens. The large-stack retry is narrowed to the failing statement.
- The generator emits both layers from C# partial-property declarations plus an append-only kind manifest with a Shipped.txt check. Per node: green class, red implementation, Update/With*/Add*, WithSlots, validated factories, an internal green factory using the node cache, and visitor entries. Aggregates: SlotInfo metadata, SyntaxFacts, visitors, walker and rewriter. An extension mode serves plugins.
- Thread safety: greens are immutable with benign value caches; red children and all lazy SyntaxTree state are published with compare-and-swap; global caches are lossy and verified on every hit; parsers are pooled per thread. The same text and options give structurally equal trees and identical diagnostics on every thread and stack path.
- Performance targets, to be re-based at M2: parse to green at least 50 MB/s floor (70 MB/s goal) and at least 1× raw_parser; at most 12 B/char allocated and 10 B/char retained; at least 75% of tokens allocation-free; incremental keystroke p99 under 2 ms on a 10 MB script; every API linear on 1M-deep inputs. Roslyn's ParseText and raw_parser are measured on the same machine as reference points.

### risks (15)

- The green design allocates more than the old source-backed design: token objects on cache misses, owned strings, and 8 extra bytes per green nonterminal. It may miss the 50 MB/s and 12 B/char targets. Mitigations: tier-0 singletons, A/B switches for the node cache and the trivia-width cache, and re-baselining at M2. The node catalogue can also use token-only leaves.
- Cache hit rates may be lower than assumed on comment-heavy or literal-heavy inputs such as pg_dump data-heavy DDL or generated SQL, which means more allocations. The PGPARSER_STATS build measures per-corpus hit rates, and the 42-character key bound and the tiers will be tuned.
- Shared static caches (token table, StringTable, node cache) can cause cache-line contention and false sharing at 32 cores, undermining the 20× scaling target. Mitigations: local first-level tables, writes to the shared table only on miss, and an AppContext switch to disable shared tables.
- Incremental correctness depends on the statement-independence invariant and the LR-base parity rule. Any parser state that leaks across statements (suppression state, terminator sets, diagnostic sequences) silently breaks the guarantee that incremental parsing equals a full parse. Mitigations: the standalone-versus-in-context statement test and differential random-edit fuzzing over all corpora, including YYMAXDEPTH boundary statements.
- Statement-granular incremental reparse is slow for gigantic single statements, such as a 100 MB INSERT … VALUES, where every keystroke reparses the whole statement. Sub-statement reuse would conflict with exact Bison emulation of lookahead, %nonassoc entries and LR depth, so it is deferred and needs its own proof.
- The unverified-statement model can surprise users. Edited trees report no diagnostics for edited statements until Verify or Reparse, and FirstError may look clean while it is stale. This needs a clear API (TreeStatus, IsVerified), docs, and IDE guidance to verify on save or on idle.
- Bugs in factory validation or the lexical-safety predicate (auto-quoting, dollar-tag choice, operator cutting rules, string continuation across a newline, -- comments without a following newline) could produce SQL that does not round-trip, or an injection. Mitigations: property tests from random trees through ToSql and Parse to Equivalent with adversarial payloads, and statement-count preservation checks.
- Large-stack hops in public walkers and rewriters run user callbacks on other threads, which breaks thread-affine code such as UI or synchronization contexts. On thread-less platforms (WASM) they still throw InsufficientExecutionStackException. Mitigations: documentation, iterative alternatives (Traverse, SqlSyntaxTransformer), and capped concurrency with nested-hop bypass.
- Chunked lists and weak or chunked red children add indexing complexity to core list machinery, risking subtle positional bugs. Mitigation: run the entire test suite with the chunk threshold set to 8, and keep all algorithms on the GetSlot, GetSlotOffset and FindSlotIndexContainingOffset abstraction.
- The plugin extension seam (ExtensionSyntaxNode, the public handle-based builder, plugin raw-kind blocks) becomes public API that must stay stable for third-party PL assemblies. The generic GreenExtensionNode with slot arrays is slower and larger than generated core greens.
- Value texts that depend on options (NAMEDATALEN truncation) are cached in shared green tokens only for the default of 64. A bug that caches a non-default value would leak across trees. Mitigation: compute on demand for non-default options, and test with mixed options in parallel.
- Owned token strings duplicate large literals, such as multi-MB function bodies, which then exist in both the source and the token (2× memory, LOH). This is accepted for position independence. A future streaming parse from a TextReader could drop the retained source.
- Annotations stored in a ConditionalWeakTable have performance cliffs when used heavily, for example TrackNodes on thousands of nodes during large refactorings. Roslyn has the same limitation; benchmark it and document the cost.
- Windowed lexing must reproduce eager lexing exactly, including token stream, lexer diagnostics, bracket partners and large-stack preselection, under window extension for missing ';', unbalanced brackets and UESCAPE read-ahead. Mitigation: an equality gate on every corpus and fuzz input.
- C# 15 closed classes and custom unions, plus a two-layer incremental generator, raise compiler and tooling maturity risk. The generator must stay incremental and deterministic; snapshot and incrementality tests are pinned to the SDK's compiler version.
