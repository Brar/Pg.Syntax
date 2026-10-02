# pgparser-crosscut-design / design:tree

> Verbatim rendering of agent `a7c026f4d3c3edf62` (phase: Design) from workflow run `wf_15eeea19-233`.
> Raw result: [`03-design-tree.json`](03-design-tree.json). Review fixes from later agents are NOT applied here.

**title**: PostgreSQL 19 SQL parser in C# 15: syntax tree, parser infrastructure, error recovery, stability and performance

### design

# Syntax tree, parser infrastructure, error recovery, stability and performance — detailed design

Status tags used below:
- **[regress]**: confirmed by a PostgreSQL regress `expected/*.out` file.
- **[bison]**: derived from bison/LALR semantics and gram.y. It must be confirmed by the oracle; these items are listed in §11.
- **[design]**: our own decision.

Sources:
- PostgreSQL REL_19 (`origin/REL_19_STABLE`): `parser.c`, `scan.l`, `gram.y` (prologue, `parse_toplevel`, `stmtmulti`, `simple_select`, `opt_float`, `TriggerEvents`, `check_*`, `insertSelectOptions`), `scansup.c`, `nodeFuncs.c` (`exprLocation`), `psqlscan.l` (BEGIN/CASE/END tracking), and libpq's `reportErrorPosition`.
- Roslyn main:
  - `SyntaxParser.cs` and `SyntaxParser.ResetPoint.cs`.
  - `LanguageParser.cs`: `TerminatorState`, `ParseWithStackGuard`, `CreateForGlobalFailure`, `ParseCommaSeparatedSyntaxList`, `SkipBad*`, `IsMakingProgress`.
  - `StackGuard.cs`, `Lexer.LexSyntaxTrivia`, and the CSharpSyntaxGenerator `SourceGenerator.cs`.
  - The C# 15 compiler sources and tests for unions, closed classes, labeled break/continue and extension indexers.
- .NET 11 rc.1 reference pack: `System.Runtime` contains `UnionAttribute`, `IUnion` and `IsClosedTypeAttribute`.

---

## 0. New facts that shape this design

1. **Bison's stack limit is the only depth limit in `raw_parser`** [bison]
   - gram.y does not define `YYMAXDEPTH`, so the bison default is **10 000**. Bison's own initial depth is 200, and the stack is grown by doubling (`YYSTACK_RELOCATE` with `YYMALLOC=palloc`).
   - The stack holds one entry for state 0 plus one per symbol of the viable prefix.
   - After a state is stored, if the stack is full and `yystacksize == YYMAXDEPTH`, bison calls `yyerror("memory exhausted")`. `base_yyerror` then raises **`memory exhausted at or near "<tok>"`**, SQLSTATE 42601, at `yylloc`. So the push of the 10 000th entry fails.
   - Neither raw_parser nor the grammar calls `check_stack_depth()`.
   - Consequences:
     - Accept/reject for deeply nested input is decided by bison's LR stack height, not by a nesting count.
     - Reproducing it exactly needs **LR-depth accounting** (§3.7).
     - The same accounting gives a *provable* bound on our recursion depth (§5).
2. **Default reductions** [bison]
   - Bison's default `lr.default-reduction=most` reduces in consistent states (`yypact == YYPACT_NINF`) **without reading the lookahead**.
   - So an action check in such a reduction fires *before the next token is lexed*. It therefore beats a lexer error on that token.
   - `parser_yyerror` inside such an action reports at the **last shifted** token.
   - The regress suite shows the lookahead case: `BEFORE UPDATE OR UPDATE OF a ON …` gives `duplicate trigger events specified at or near "ON"` [regress].
   - By the same analysis, `BEFORE INSERT OR INSERT ON …` should report `at or near "INSERT"` [bison].
3. **Where the syntax error lands** [bison]
   - The syntax-error token is the first token at which the token prefix stops being a viable prefix of the language.
   - This holds because of LALR's correct-prefix property. `%nonassoc` errors are explicit table entries and are honoured before default reductions.
   - This gives the RD parser a precise target that is independent of the automaton.
4. **`base_yylex` reads ahead for some tokens**
   - For `NOT`, `NULLS_P`, `WITH`, `WITHOUT`, `FORMAT`, `UIDENT` and `USCONST`, it reads one more core token. For `U&… UESCAPE` it reads two more.
   - A lexer error in a read-ahead token is raised **before** the trigger token reaches the grammar.
5. **The "at or near" text is `scanbuf[yylloc…]` up to flex's NUL.** That means:
   - for parser errors, the offending token's own text (base_yylex re-truncates after lookahead);
   - for the merged token, the whole `U&'…' UESCAPE '…'` span;
   - for an unterminated construct, the rest of the input;
   - for errors inside literals, a partial match.
6. **Raw parsing emits notices and warnings too**
   - NOTICE `identifier "…" will be truncated to "…"`: SQLSTATE 42622, no position. Truncation is by UTF-8 bytes via `pg_mbcliplen`.
   - WARNING `GLOBAL is deprecated in temporary table creation`: SQLSTATE 01000, with a position (four sites in gram.y).
7. **PG 19 always turns standard_conforming_strings ON** (commit `45762084545`, 2026-01-21).
   - scan.l has neither `standard_conforming_strings` nor `escape_string_warning`.
   - Only `backslash_quote` remains as a GUC.
8. **psql's statement splitting**
   - psql never sends leading whitespace or `--` comments.
   - It counts BEGIN/CASE/END only after `CREATE [OR REPLACE] FUNCTION|PROCEDURE`, and only at paren depth 0.
   - It ends a statement at `;` only when both paren depth and begin depth are 0.
9. **Roslyn's stack guard**
   - It increments `_recursionDepth` at `ParseSubExpression`, `ParseStatementCore`, `ParseMemberDeclaration*` and `ParseNamespaceDeclaration`.
   - `StackGuard.EnsureSufficientExecutionStack` throws once the depth exceeds 20.
   - `ParseWithStackGuard` catches the exception and turns the **whole file into one skipped BadToken** with `ERR_InsufficientStack`.
   - We cannot do that, because we must accept everything PG accepts. Hence the large-stack retry (§5).
10. **C# 15 rules confirmed in Roslyn main and the .NET 11 rc.1 reference pack**
    - **Custom union**: a class or struct marked `[System.Runtime.CompilerServices.Union]`.
      - Its public one-parameter constructors define the case types.
      - It needs a public `object? Value`. `bool HasValue` is optional.
      - `bool TryGetValue(out T)` per case type is optional. When present, the compiler uses it for non-boxing pattern matching.
      - Implicit union conversions from the case types are built in.
      - A switch is exhaustive over non-nullable case types.
    - **`closed` class**:
      - It is implicitly abstract. It may not be marked `abstract`, `sealed` or `static`.
      - It may declare abstract members and may be `partial`.
      - Closed classes may derive from closed classes.
      - Another assembly cannot derive from it.
      - The compiler needs `IsClosedTypeAttribute`, which is present in .NET 11 rc.1.

---

## 1. Syntax tree

### 1.1 Layers and invariants

Everything is owned by one `SyntaxTree` [design]:

| Layer | Content | Lifetime |
|---|---|---|
| Text | `string Text` plus the parsed `TextSpan Span` (a segment of a script, or the whole string) | immutable |
| Token table | `TokenData[]` (base_yylex view after the UESCAPE merge; last entry is EOF), `MissingToken[]`, sorted `int[] Skipped`, lexer-diagnostic index | written during parse, frozen at publication |
| Nodes | typed sealed classes created bottom-up by the parser, each with a parent pointer and first/last token handles. This is a single "red-only" layer with no green layer. | immutable after publication |

Validator invariants, checked in tests after every parse:
1. `Root.ToFullString() == Text[Span]`.
2. Every raw token is either referenced by exactly one node slot or token list, or flagged `Skipped`. Every missing token is referenced exactly once.
3. Within every node, child tokens are in strictly increasing tree order. Key: raw `r → (r,1,0)`, missing `m → (Before_m,0,m)`.
4. Every node has ≥ 1 token (present or missing). `Span` and `FullSpan` contain the children's spans.
5. `child.Parent == node` for every child, and the root's parent is null.
6. The diagnostics are sorted by `DiagnosticKey` (§4.2). `FirstError` is the first entry with Severity Error.
7. Speculation budget: tokens re-examined after resets ≤ 4·n + 1000.
8. RD recursion depth ≤ `F_max` · LR depth + 64, where `F_max` is measured per recursive cycle.

### 1.2 `TokenData` (16 bytes)

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct TokenData            // one per base_yylex token; last = EndOfFile
{
    public int Start;                // absolute UTF-16 offset of the token text
    public int Length;               // UTF-16 length (0 for EOF; whole span for merged U&…UESCAPE '…')
    public SyntaxKind Kind;          // ushort, CST kind (IntegerLiteralToken, SelectKeyword, OpenParenToken…)
    public TokenFlags Flags;         // ushort
    public int Aux;                  // kind-dependent payload
}
```

This replaces the draft's `ContextualKind` with `Aux`. The `_LA` rewrite only needs a single bit. `Aux` removes three side tables: bracket partners, integer values and the UESCAPE character.

| `TokenFlags` bit | Set by | Meaning |
|---|---|---|
| 0 `Lookahead` | TokenFilter | parser sees `NOT_LA`/`NULLS_LA`/`WITH_LA`/`WITHOUT_LA`/`FORMAT_LA` |
| 1 `LexError` | Lexer | produced by a lexer error rule (unterminated literal, junk numeric…) |
| 2 `HasLexDiagnostic` | Lexer/Filter | ≥ 1 lexer/filter diagnostic is keyed to this token |
| 3 `Quoted` | Lexer | `"…"` or `U&"…"` identifier |
| 4 `NeedsDecoding` | Lexer | `ValueText != Text` |
| 5 `Truncated` | Lexer | identifier ≥ NAMEDATALEN bytes |
| 6 `Uescape` | Filter | merged `U&… UESCAPE 'c'`; `Aux` = c |
| 7 `Continued` | Lexer | multi-segment string (newline continuation) |
| 8–10 `StringForm` | Lexer | Standard, Extended(E), Dollar, Unicode(U&), Bit(B), Hex(X), National (after NCHAR) |
| 11 `Skipped` | Parser | recovery skipped it; undone on reset |
| 12–15 | – | reserved |

| `Kind` | `Aux` |
|---|---|
| `(` `)` `[` `]` | raw index of the matching bracket, −1 if unmatched. The lexer computes it with a stack, plus `MaxBracketDepth` for the large-stack heuristic. |
| `IntegerLiteralToken` (ICONST) | int32 value (`process_integer_literal` guarantees it fits) |
| `ParameterToken` (`$n`) | n |
| string with `Uescape` | escape character |
| otherwise | 0 |

The parser's kind view is `Flags.Lookahead ? Kind.ToLaVariant() : Kind`.
- The five `_LA` kinds are **internal** `SyntaxKind` values outside the public range, so they never appear in the CST.
- Optionally the TokenFilter also writes a transient pooled `ushort[] parseKinds` (2 B/token) for cache density in the hot loop.

### 1.3 Token handles, missing and skipped tokens

```csharp
internal static class TokenHandle
{
    public const int None = int.MinValue;           // absent optional token
    public const int NodeMarker = int.MinValue + 1; // used inside SyntaxNodeOrToken
    public static bool IsMissing(int h) => h < 0 && h > NodeMarker;   // missing index = ~h
}
internal readonly record struct MissingToken(SyntaxKind Kind, int Before);   // index = creation sequence
```

**Missing tokens**
- They live in a side table and are addressed by `~index`.
- `Before` is the raw index of the parser's current token when the missing token was created.
- The table is naturally sorted by `(Before, sequence)`, because the parser only moves forward; resets truncate it.
- A missing token has zero width, no trivia, and position `FullStart(Before)`. That equals the previous present token's `FullSpan.End`, as in Roslyn.
- Its **diagnostic is never placed on the missing token**. It goes on the offending current token, which is PG's semantics (§4).
- The adopting node's generated constructor records the token's parent in a lazily created `SyntaxNode?[]` (a rare path).

**Skipped tokens**
- The parser sets the `Skipped` flag and appends the index to a skip log, which is naturally sorted. Reset clears the flags of the log tail and truncates it.
- A skipped token is never referenced by a node. It appears only as trivia: one `SkippedTokensTrivia` item per skipped token, in the **leading** trivia of the next present token (or EOF).
- Roslyn sometimes attaches skipped tokens as trailing trivia. We always use leading trivia, which keeps trivia lazily computable.
- `BadStatementSyntax` is different: it *owns* real tokens (§1.10).

### 1.4 `SyntaxToken` (readonly struct, 16 bytes)

```csharp
public readonly struct SyntaxToken : IEquatable<SyntaxToken>
{
    private readonly SyntaxNode? _parent;   // owning node (structured-trivia node for skipped tokens)
    private readonly int _handle;           // ≥0 raw, <0 missing
    internal SyntaxToken(SyntaxNode parent, int handle);

    public SyntaxNode? Parent { get; }                 public SyntaxTree? SyntaxTree { get; }
    public SyntaxKind Kind { get; }                    public bool IsMissing { get; }
    public bool IsKeyword { get; }                     public KeywordCategory KeywordCategory { get; }
    public bool IsBareLabel { get; }                   public int SpanStart { get; }
    public TextSpan Span { get; }                      public TextSpan FullSpan { get; }   // lazy trivia scan
    public string Text { get; }                        // "" for missing/EOF; whole span for merged U& token
    public ReadOnlySpan<char> TextAsSpan { get; }
    public string ValueText { get; }                   // exactly PG's yylval string (see below)
    public object? Value { get; }                      // int for ICONST/PARAM, string otherwise, null for punctuation
    public bool ValueTextEquals(ReadOnlySpan<char> text);       // allocation-free (ASCII fold rules of PG)
    public bool HasLeadingTrivia { get; }              public bool HasTrailingTrivia { get; }
    public SyntaxTriviaList LeadingTrivia { get; }     public SyntaxTriviaList TrailingTrivia { get; }
    public bool ContainsDiagnostics { get; }           public ImmutableArray<Diagnostic> GetDiagnostics();
    public SyntaxToken GetNextToken(bool includeZeroWidth = false);
    public SyntaxToken GetPreviousToken(bool includeZeroWidth = false);
    public bool IsEquivalentTo(SyntaxToken other);     public override string ToString(); public string ToFullString();
}
```

- **Why (parent, handle) instead of the draft's (tree, index)** [design]:
  - `Parent` is O(1) for every token obtained from a node, which is the overwhelmingly common path.
  - The tree is one extra load away (`parent.SyntaxTree`).
  - Purely positional APIs (`FindToken`, `GetNextToken`, `tree.GetTokens()`) use a **lazily built token→parent table**. It costs 8 B/token, is built once in O(n), and is published with `Interlocked`.
- **`ValueText` is the string PostgreSQL's lexer produces**, so `lex_file` can verify it:
  - keywords: the lowercase keyword name (PG's `yylval->keyword`);
  - identifiers: ASCII-downcased and truncated, or dequoted and truncated;
  - strings: decoded, with UESCAPE applied using `Aux`;
  - FCONST: the literal text;
  - BCONST/XCONST: PG's `b…`/`x…` strings;
  - ICONST/PARAM: the source text, with `Value` holding the int.
- The `Value` of string tokens is computed on demand. A per-tree lazily allocated `string?[]` caches it, filled with `Interlocked.CompareExchange`.

### 1.5 Trivia (lazy re-scan of gaps)

Nothing is allocated or stored for trivia during parsing. The lexer guarantees that the text between consecutive raw tokens contains only whitespace and comments. The trivia scanner reproduces scan.l exactly:
- **Whitespace** is a maximal run of `[ \t\f\v]`.
- **EndOfLine** is `\r\n` (one item), `\n` or `\r`. PG treats `\r` and `\n` alike for lexing, so this affects presentation only.
- **SingleLineComment** is `--` up to, but excluding, the newline. It may run to the end of the segment.
- **MultiLineComment** is `/* … */` with nesting.
  - Scanning goes left to right: `/*` increments the depth and `*/` decrements it. Each is two characters, and the two can never both match at the same position.
  - This is equivalent to the xc state's `xcstart`/`xcstop`/`yyless(2)` rules.
  - If it is unterminated, the comment runs to the segment end. The lexer has already recorded the error (§4.2).
- **SkippedTokensTrivia** is one item per skipped raw token. Its bounds come from `TokenData`, never from re-scanning, so `'--'` inside a skipped string stays safe.

The split follows Roslyn's `LexSyntaxTrivia(isTrailing)`:
- **Trailing trivia of present token P** runs from `P.End` over whitespace and comments (a multi-line comment is included even if it spans lines). It ends after the **first EndOfLine**, or **before the next raw token** whether that token is skipped or present.
- **Leading trivia of present token T** is everything from the end of the previous present token's trailing trivia up to `T.Start`. That covers the remaining whitespace, comments and newlines, plus every skipped token between them as `SkippedTokensTrivia`.
- The first present token starts its leading trivia at `Span.Start`. EOF's leading trivia is the rest of the segment.

`SyntaxTrivia` is a 32-byte readonly struct: owner `SyntaxToken`, start, length, kind.
- `GetStructure()` lazily creates a `SkippedTokensTriviaSyntax` (structured trivia).
  - Its `ParentTrivia` is the trivia item, its `Parent` is null, and its `Tokens` holds the one skipped token.
  - It is cached per tree (rare path).
- `SyntaxTriviaList` is a struct `(owner, start, end, trailing)` with a struct enumerator. `Count` and the indexer scan, which is O(gap).

### 1.6 `SyntaxNode` base

```csharp
public closed partial class SyntaxNode
{
    private readonly SyntaxTree _tree;      // 8
    private SyntaxNode? _parent;            // 8  write-once during parse (last writer wins), frozen at publication
    private readonly int _first, _last;     // 8  token handles (never None)
    private readonly SyntaxKind _kind;      // 2
    private readonly NodeFlags _flags;      // 2  IsMissing | ContainsMissing | IsStructuredTrivia
    // object header 16 → 44 bytes → 48 bytes allocated
    private protected SyntaxNode(SyntaxTree tree, SyntaxKind kind, int first, int last, NodeFlags flags);

    public SyntaxKind Kind { get; }   public SyntaxTree SyntaxTree { get; }   public SyntaxNode? Parent { get; }
    public TextSpan Span { get; }     public TextSpan FullSpan { get; }      public int SpanStart { get; }
    public bool IsMissing { get; }    public bool ContainsMissing { get; }
    public bool ContainsSkippedText { get; }     // binary search in Skipped
    public bool ContainsDiagnostics { get; }     // binary search in a position-sorted diagnostics index
    public SyntaxToken GetFirstToken(); public SyntaxToken GetLastToken();
    public ChildSyntaxList ChildNodesAndTokens();                 // struct list, struct enumerator, flattens lists
    public ChildNodeEnumerable ChildNodes(); public ChildTokenEnumerable ChildTokens();   // struct enumerables
    public IEnumerable<SyntaxNode> Ancestors(); public IEnumerable<SyntaxNode> AncestorsAndSelf();
    public T? FirstAncestorOrSelf<T>(Func<T, bool>? predicate = null) where T : SyntaxNode;
    public IEnumerable<SyntaxNode> DescendantNodes(Func<SyntaxNode, bool>? descendIntoChildren = null);   // iterative
    public IEnumerable<SyntaxNode> DescendantNodesAndSelf(Func<SyntaxNode, bool>? descendIntoChildren = null);
    public IEnumerable<SyntaxNodeOrToken> DescendantNodesAndTokens(Func<SyntaxNode, bool>? descendIntoChildren = null);
    public IEnumerable<SyntaxToken> DescendantTokens(); public IEnumerable<SyntaxTrivia> DescendantTrivia();
    public TraversalEnumerable Traverse();       // iterative Enter/Exit events for arbitrarily deep trees
    public SyntaxToken FindToken(int position); public SyntaxNode FindNode(TextSpan span, bool getInnermostNodeForTie = false);
    public SyntaxTriviaList GetLeadingTrivia(); public SyntaxTriviaList GetTrailingTrivia();
    public ImmutableArray<Diagnostic> GetDiagnostics();
    public bool IsEquivalentTo(SyntaxNode? other, bool topLevel = false);   // iterative token/kind comparison
    public override string ToString();   // Text[Span] (a substring; interior trivia incl. skipped tokens)
    public string ToFullString();        // Text[FullSpan]
    public void WriteTo(TextWriter writer);
    public abstract void Accept(SqlSyntaxVisitor visitor);
    public abstract TResult Accept<TResult>(SqlSyntaxVisitor<TResult> visitor);
    internal abstract int SlotCount { get; }
    internal abstract Slot GetSlot(int index);   // generated
}
```

- `Span` is O(1) from `_first`/`_last`. `FullSpan` re-scans one trailing-trivia run.
- `ChildNodesAndTokens` is built on `GetSlot`. A `Slot` is a 32-byte struct: node | token handle | `SyntaxNode[]` (a covariant read of `T[]`) | separator/token-list `int[]`.
- There is no node factory, `With*` or rewriter API. Tokens are source-backed, and editing means editing text and reparsing. This is a documented non-goal.

### 1.7 Lists

```csharp
public readonly struct SyntaxList<T> : IReadOnlyList<T> where T : SyntaxNode
{   private readonly T[] _items;                 // exact size; static empty array when empty
    public int Count; public T this[int i]; public ReadOnlySpan<T> AsSpan(); public Enumerator GetEnumerator(); }

public readonly struct SeparatedSyntaxList<T> : IReadOnlyList<T> where T : SyntaxNode
{   private readonly T[] _nodes; private readonly int[] _separators;   // separators.Length == nodes.Length − 1
    public SyntaxToken GetSeparator(int i);      // parent = _nodes[0].Parent
    public ReadOnlySpan<T> AsSpan(); public SyntaxNodeOrTokenList GetWithSeparators(); }

public readonly struct SyntaxTokenList : IReadOnlyList<SyntaxToken>
{   private readonly SyntaxNode? _parent; private readonly int[] _handles; }
```

- SQL never allows a trailing separator. Recovery inserts a missing element instead, so `separators == n − 1` always holds.
- `AsSpan()` makes list patterns (`[var first, .., var last]`) work with no allocation.
- Single-element lists still allocate a one-element array (32 B). Bounded-arity shapes such as 1–3-part names should be fixed-shape nodes, not lists. This is guidance for the node catalogue.

### 1.8 `SyntaxNodeOrToken`: a C# 15 custom union

```csharp
[Union]                                         // System.Runtime.CompilerServices.UnionAttribute
public readonly struct SyntaxNodeOrToken : IUnion, IEquatable<SyntaxNodeOrToken>
{
    private readonly SyntaxNode? _node;         // the node, or the token's parent
    private readonly int _token;                // TokenHandle.NodeMarker when this wraps a node

    public SyntaxNodeOrToken(SyntaxNode node)   { _node = node; _token = TokenHandle.NodeMarker; }   // case type 1
    public SyntaxNodeOrToken(SyntaxToken token) { _node = token.Parent; _token = token.Handle; }      // case type 2

    public bool HasValue => _node is not null;                         // `x is null` lowers to !HasValue
    public object? Value => !HasValue ? null : IsNode ? _node : AsToken();   // union contract; boxes tokens
    public bool TryGetValue([MaybeNullWhen(false)] out SyntaxNode node);    // non-boxing path used by patterns
    public bool TryGetValue(out SyntaxToken token);                         // non-boxing path used by patterns

    public bool IsNode { get; } public bool IsToken { get; } public SyntaxNode? AsNode(); public SyntaxToken AsToken();
    public SyntaxKind Kind { get; } public TextSpan Span { get; } public TextSpan FullSpan { get; }
    public SyntaxNode? Parent { get; } public bool IsMissing { get; }
}
```

- Exhaustive and boxing-free:
  ```csharp
  child switch { SyntaxToken t => …, ExpressionSyntax e => …, SyntaxNode n => … }
  ```
  - For `ExpressionSyntax e` the compiler picks `TryGetValue(out SyntaxNode)`, which is selected by implicit reference conversion, and then type-tests.
- Conversions use the built-in union conversions; we declare no user-defined operators, because those would take precedence.
- There must be no other public one-parameter constructors, since each would add a case type.
- `default` has `HasValue == false`. Switching over it throws, which is the compiler's `InvalidOperationException` path. This is documented.

### 1.9 Closed categories, missing nodes, bad statements, roots

```csharp
[SyntaxCategory] public closed partial class RootSyntax : SyntaxNode;            // (no Missing node)
[SyntaxCategory] public closed partial class StatementSyntax : SyntaxNode;
[SyntaxCategory] public closed partial class ExpressionSyntax : SyntaxNode;
[SyntaxCategory] public closed partial class TypeNameSyntax : SyntaxNode;
[SyntaxCategory] public closed partial class TableReferenceSyntax : SyntaxNode;
// … TableElement, ColumnConstraint, TableConstraint, AlterTableAction, SelectQuery (simple/setop/parens/values/table),
//   GroupingElement, WindowFrameBound, DefinitionArgument (def_arg), RoleSpec, PrivilegeTarget, ObjectReference,
//   SequenceOption, GenericOption, PartitionBoundSpec, JsonTableColumn, XmlTableColumn, TransactionMode, …
```

- **`SyntaxNode` itself is `closed`** [design].
  - This blocks external derivation, the same effect as Roslyn's internal constructor.
  - It also lets internal helpers switch exhaustively.
  - An example is the port of `exprLocation` (`PgLocation`). The compiler then forces every expression type to be handled.
- **`Missing{Category}Syntax` is generated for each category** (opt-out per category).
  - It holds one missing `Placeholder` token whose kind is the expected token if exactly one was expected, else `IdentifierToken`.
  - Every exhaustive switch over a category must therefore handle "missing" explicitly.
  - This replaces Roslyn's `IdentifierName(missing)` convention, which does not fit statements, table elements or ALTER actions.
- **`BadStatementSyntax : StatementSyntax`** has `SyntaxTokenList Tokens` (≥ 1 real token). It represents junk at statement start, up to the resync point.
- **Roots** (closed `RootSyntax`):

```csharp
[SyntaxNode] public sealed partial class StatementListSyntax : RootSyntax        // RAW_PARSE_DEFAULT
{   public partial SyntaxList<RawStatementSyntax> Statements { get; }
    public partial SyntaxToken EndOfFileToken { get; } }
[SyntaxNode] public sealed partial class RawStatementSyntax : SyntaxNode          // ↔ PG RawStmt; ≥ 1 of the two present
{   public partial StatementSyntax? Statement { get; }     // null = empty statement (";;")
    public partial SyntaxToken? SemicolonToken { get; } }  // null = last statement without ';'
[SyntaxNode] public sealed partial class TypeNameRootSyntax : RootSyntax          // RAW_PARSE_TYPE_NAME
{   public partial TypeNameSyntax TypeName { get; } public partial SyntaxToken EndOfFileToken { get; } }
[SyntaxNode] public sealed partial class PlpgsqlExpressionRootSyntax : RootSyntax // RAW_PARSE_PLPGSQL_EXPR
{   public partial PlpgsqlExpressionSyntax Expression { get; } public partial SyntaxToken EndOfFileToken { get; } }
[SyntaxNode] public sealed partial class PlpgsqlAssignmentRootSyntax : RootSyntax // RAW_PARSE_PLPGSQL_ASSIGN1..3
{   public partial PlpgsqlAssignmentSyntax Assignment { get; } public partial SyntaxToken EndOfFileToken { get; } }
```

`stmtmulti` semantics map onto this shape:
- `SELECT 1;;` becomes `[Raw(Select, ;), Raw(null, ;)]`.
- The trailing empty `toplevel_stmt` after the last `;` is implicit.

### 1.10 Positions

- `Diagnostic.Position` is an absolute UTF-16 offset.
- `CursorPosition` (PG's `errposition`) is `1 + code points in Text[Span.Start .. Position)`. It is 0 when there is no position.
  - The lexer records `HasSurrogates` per tree. Without surrogates the value is simply `Position − Span.Start + 1`.
  - Otherwise the code points are counted with a vectorized surrogate count.
- EOF is located at `Span.End`, matching flex's `<<EOF>>` with `SET_YYLLOC`, which runs after trailing whitespace and comments.
- **Out-of-domain input** that PostgreSQL can never receive is handled as defined behaviour, not oracle-tested, and marked `IsPostgresCompatible = false`:
  - **U+0000** is lexed as a one-character `BadToken` with `22021 invalid byte sequence for encoding "UTF8": 0x00`.
  - **Lone surrogates** are lexed as identifier characters (≥ U+0080) with `22021 invalid byte sequence for encoding "UTF8"`.

---

## 2. Source-generator contract

### 2.1 Declaring a node

```csharp
/// <summary><c>a_expr [NOT] BETWEEN [ASYMMETRIC|SYMMETRIC] b_expr AND a_expr</c> — gram.y a_expr (%prec BETWEEN)</summary>
[SyntaxNode]                                           // kind = class name minus "Syntax" → BetweenExpression
public sealed partial class BetweenExpressionSyntax : ExpressionSyntax
{
    public partial ExpressionSyntax Expression { get; }
    public partial SyntaxToken? NotKeyword { get; }                       // optional ⇔ nullable; kind inferred from name
    public partial SyntaxToken BetweenKeyword { get; }
    [TokenKinds("AsymmetricKeyword", "SymmetricKeyword")]
    public partial SyntaxToken? SymmetryKeyword { get; }
    public partial ExpressionSyntax LowerBound { get; }
    public partial SyntaxToken AndKeyword { get; }
    public partial ExpressionSyntax UpperBound { get; }

    public bool IsNegated => NotKeyword is not null;                      // hand-written members are allowed
}
```

**Rules**, each enforced by a generator diagnostic `PGSG001–PGSG010`:
- The type is a `sealed partial class` deriving from `SyntaxNode` through categories.
- Exactly one part carries `[SyntaxNode(params string[] kinds)]`. Several kinds means a multi-kind node, which receives the kind as a constructor argument.
- **Slots** are the `partial` property declarations in that part, in **declaration order** (= child order). Allowed slot types:
  - `SyntaxToken`, `SyntaxToken?`
  - `T` or `T?` where `T : SyntaxNode`
  - `SyntaxList<T>`, `SeparatedSyntaxList<T>`, `SyntaxTokenList`
- **Optional** means nullable: `SyntaxToken?` (value-type nullable) or `T?` (NRT annotation; nullable is enabled project-wide).
  - Required tokens may be **missing** (`IsMissing`) after recovery.
  - Required nodes may be `Missing{Category}Syntax`, or nodes whose tokens are all missing.
  - Lists are never null.
- **Token kinds**:
  - `[TokenKinds(...)]` lists them as **strings**.
  - Otherwise they are inferred when the property name equals a `SyntaxKind` name (`NotKeyword`, `OpenParenToken`).
  - Strings are used because attribute arguments must not reference generated symbols: the generator cannot see its own output, and `SyntaxKind.X` would bind as an error constant.
- Attributes are `internal` and `[Conditional("PGPARSER_CODEGEN")]`. They are visible to `ForAttributeWithMetadataName`, but no metadata is emitted.
- Each `[SyntaxCategory(GenerateMissingNode = true)]` on a `closed partial class` produces:
  - the category's `private protected` constructor;
  - `Missing{Category}Syntax`.

### 2.2 What is generated per node

```csharp
partial class BetweenExpressionSyntax
{
    private readonly ExpressionSyntax _expression, _lowerBound, _upperBound;
    private readonly int _notKeyword, _betweenKeyword, _symmetryKeyword, _andKeyword;     // token handles

    internal BetweenExpressionSyntax(SyntaxTree tree, ExpressionSyntax expression, int notKeyword, int betweenKeyword,
        int symmetryKeyword, ExpressionSyntax lowerBound, int andKeyword, ExpressionSyntax upperBound)
        : base(tree, SyntaxKind.BetweenExpression,
               first: expression.FirstHandle,            // first slot required ⇒ direct; else a ?: chain to the first required slot
               last: upperBound.LastHandle,
               flags: Flags.Of(expression) | Flags.OfToken(notKeyword) | Flags.OfToken(betweenKeyword) | …)
    {
        Validate.Token(tree, betweenKeyword, SyntaxKind.BetweenKeyword);                    // [Conditional("DEBUG")]
        Validate.OptionalToken(tree, symmetryKeyword, SyntaxKind.AsymmetricKeyword, SyntaxKind.SymmetricKeyword);
        _expression = Adopt(expression);  _notKeyword = AdoptToken(notKeyword);  …        // Adopt sets child._parent = this;
        _upperBound = Adopt(upperBound);                                                  // AdoptToken records missing parents
    }

    public partial ExpressionSyntax Expression => _expression;
    public partial SyntaxToken? NotKeyword => _notKeyword == TokenHandle.None ? null : new SyntaxToken(this, _notKeyword);
    public partial SyntaxToken BetweenKeyword => new(this, _betweenKeyword);
    // …
    internal override int SlotCount => 7;
    internal override Slot GetSlot(int i) => i switch
    { 0 => Slot.Node(_expression), 1 => Slot.Token(_notKeyword), 2 => Slot.Token(_betweenKeyword),
      3 => Slot.Token(_symmetryKeyword), 4 => Slot.Node(_lowerBound), 5 => Slot.Token(_andKeyword),
      6 => Slot.Node(_upperBound), _ => default };
    public override void Accept(SqlSyntaxVisitor v) => v.VisitBetweenExpression(this);
    public override TResult Accept<TResult>(SqlSyntaxVisitor<TResult> v) => v.VisitBetweenExpression(this);
}
```

Generated code for lists:
- `T[] _x` (+ `int[] _xSeparators`) fields.
- A constructor loop that adopts the elements.
- `first`/`last` computed as `x.Length > 0 ? x[0].FirstHandle : <next>`.

### 2.3 Aggregated outputs

1. **The whole `SyntaxKind` enum** (`ushort`). C# enums cannot be partial, so the generator owns it. Value ranges:
   - `None = 0`;
   - token/trivia kinds 1–999 from `TokenKinds.txt` (AdditionalFiles);
   - keyword kinds `1000 + kwlist index`, from a **vendored copy of REL_19 `kwlist.h`** (AdditionalFiles; a test asserts it is byte-identical to `origin/REL_19_STABLE`);
   - node kinds 2000+ in name order.
   - Internal `_LA` values above the public range are hand-written constants.
2. `SyntaxFacts`:
   - `GetText(kind)`;
   - `GetKeywordCategory(kind)` and `IsBareLabel(kind)` from kwlist;
   - the keyword lookup (perfect hash over lowercase ASCII with ≤ 17 characters, matching `ScanKeywordLookup`'s ASCII-only folding);
   - the category bitmask table used by the parser predicates (§3.3);
   - `GetNodeType(kind)`.
3. Visitors:
   - `SqlSyntaxVisitor` (void) and `SqlSyntaxVisitor<TResult>`, with one `Visit{Node}` per concrete node and `DefaultVisit`.
   - The hand-written `SqlSyntaxWalker` (§5.4) uses `ChildNodesAndTokens`, so it needs nothing per node.

### 2.4 Incremental generator implementation notes

```csharp
[Generator] public sealed class SyntaxGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext ctx)
    {
        var nodes = ctx.SyntaxProvider.ForAttributeWithMetadataName("PostgreSQL.Parser.Syntax.SyntaxNodeAttribute",
                        static (n, _) => n is ClassDeclarationSyntax, static (c, ct) => NodeModel.Build(c, ct))
                    .WithTrackingName("Nodes");
        var categories = ctx.SyntaxProvider.ForAttributeWithMetadataName("PostgreSQL.Parser.Syntax.SyntaxCategoryAttribute",
                        static (n, _) => n is ClassDeclarationSyntax, static (c, ct) => CategoryModel.Build(c, ct));
        var keywords = ctx.AdditionalTextsProvider.Where(static f => f.Path.EndsWith("kwlist.h"))
                        .Select(static (f, ct) => KeywordModel.Parse(f.GetText(ct)!));
        var tokenKinds = ctx.AdditionalTextsProvider.Where(static f => f.Path.EndsWith("TokenKinds.txt"))
                        .Select(static (f, ct) => TokenKindModel.Parse(f.GetText(ct)!));
        ctx.RegisterSourceOutput(nodes, Emit.Node);                 // {Name}.g.cs per node
        ctx.RegisterSourceOutput(categories, Emit.Category);        // ctor + Missing{Category}Syntax
        ctx.RegisterSourceOutput(nodes.Collect().Combine(categories.Collect()).Combine(keywords.Collect())
                                     .Combine(tokenKinds.Collect()), Emit.Aggregates);   // SyntaxKind, facts, visitors
    }
}
```

- **Project setup**:
  - The generator targets `netstandard2.0`, with `IsRoslynComponent` and `EnforceExtendedAnalyzerRules`.
  - It references `Microsoft.CodeAnalysis.CSharp` 4.14+, or the newest version not newer than the SDK's compiler. 4.12 is the minimum for `IPropertySymbol.IsPartialDefinition`.
  - Polyfills: `IsExternalInit` and a hash combiner.
- **Models are equatable records** of strings and `EquatableArray<T>`. Examples: `NodeModel(Namespace, Name, BaseName, Kinds, Slots, Diagnostics)` and `SlotModel(Name, Shape, ElementType, Optional, TokenKinds)`.
  - No `ISymbol`, `SyntaxNode` or `Location` is stored.
  - Diagnostics carry an equatable `LocationInfo` (path, TextSpan, LinePositionSpan) that is converted at output time.
- Slot order comes from the attributed `ClassDeclarationSyntax` member order. Types come from `ToDisplayString(FullyQualifiedFormat)` including nullability.
- Output is emitted with an indented `StringBuilder`, never with `SyntaxFactory`. Output is deterministic: aggregates are sorted by name.
- **Tests**:
  - snapshot tests (Verify.SourceGenerators);
  - an incrementality test: run twice with `trackIncrementalGeneratorSteps: true`, edit one node, and assert that the other nodes' steps are `Cached`/`Unchanged`;
  - a compile test of the generated code with `TreatWarningsAsErrors`.

---

## 3. Parser infrastructure

### 3.1 State

```csharp
internal sealed partial class Parser
{
    SyntaxTree _tree; TokenData[] _tokens; int _pos, _limit;   // _limit = EOF index, or "virtual EOF" (§5.2)
    SyntaxKind _cur;                                           // parser kind at _pos (EOF if _pos >= _limit)
    ValueStack<SyntaxNode> _nodeStack; ValueStack<int> _handleStack;   // list building (§3.6)
    ValueStack<int> _skipLog; List<MissingToken>? _missing; DiagnosticBag _diags;
    int _lr = 1, _maxLr = 10_000;                              // bison stack emulation (§3.7)
    int _depth;                                                // RD recursion depth (§5.1)
    TerminatorStack _terms; int _lastErrorPos = -1; bool _suppressAll; RetryReason _retry;
}
```

- Parsers are rented from a `[ThreadStatic]` single-slot cache. It keeps warm buffers, and the caps (e.g. 64K entries) prevent unbounded retention.
- All tokens are pre-lexed. So, unlike Roslyn, there is no sliding token window, and reset points do not pin anything.

### 3.2 Cursor, Eat, Expect, TryEat

```csharp
internal SyntaxKind Current => _cur;
internal SyntaxKind Peek(int n);                               // parser kind at _pos+n, EOF beyond _limit
[MethodImpl(MethodImplOptions.AggressiveInlining)]
internal int EatToken() { int h = _pos; Advance(); LrPush(); return h; }                // handle of the eaten token
internal int Expect(SyntaxKind k) => _cur == k ? EatToken() : ExpectSlow(k);            // missing token + diagnostic
[MethodImpl(MethodImplOptions.NoInlining)]
int ExpectSlow(SyntaxKind k) { ReportSyntaxErrorAtCurrent(expected: k); LrPush(); return CreateMissing(k); }
internal int EatOptional(SyntaxKind k) => _cur == k ? EatToken() : TokenHandle.None;
internal bool TryEat(SyntaxKind k, out int handle);
internal int ExpectColId();  internal int ExpectColLabel();  internal int ExpectBareColLabel(); …
internal int EatTokenAsKind(SyntaxKind k);                     // Roslyn-style: skip the wrong token, return missing k
```

- Handles are plain `int`. `SyntaxToken` structs exist only on the public API side.
- Error and recovery paths are `NoInlining` methods, which keeps the hot methods small.

### 3.3 Keyword-category predicates

The generated table `ushort s_tokenClass[]` is indexed by `(int)kind`, including the internal `_LA` kinds, which are never in any category. Each predicate is a single AND:

| Predicate | gram.y |
|---|---|
| `IsColId` | `IDENT \| unreserved_keyword \| col_name_keyword` |
| `IsTypeFunctionName` | `IDENT \| unreserved_keyword \| type_func_name_keyword` |
| `IsNonReservedWord` | `IDENT \| unreserved \| col_name \| type_func_name` |
| `IsColLabel` | `IDENT \| all four categories` |
| `IsBareColLabel` | `IDENT \| bare_label_keyword` |

`IDENT` includes UIDENT and merged `U&"…"`. The FIRST sets used by dispatch (`IsAExprStart`, `IsSelectStart`, `IsStatementStart`, …) are hand-written `KindSet` constants. A **test compares each one with the FIRST sets that GrammarTools computes from gram.y**.

### 3.4 Lookahead and linear time

- **Lookahead uses `Peek(n)` and FIRST sets.** Bracket-group decisions jump over a group in O(1) via `Aux`. An example is a type with typmods followed by `Sconst`, as opposed to a function call: look at the token after the matching `)`.
- A decision that must look *into* nested groups is memoized per bracket index (a tri-state `byte[]`). An example is whether `((…` begins a `select_with_parens`. Memoization makes the total cost O(n).
- **Speculation (`ResetPoint`) is a documented whitelist.** Each entry is bounded by a constant number of tokens or by a bracket group that is never re-speculated. The validator counts the tokens re-examined after resets (§1.1 invariant 7).
- Left-recursive gram.y lists become loops. Right-recursive rules become recursion; GrammarTools enumerates the right-recursive cycles. RD never recurses without consuming a token, and every loop is guarded by `IsMakingProgress(ref last)`, as in Roslyn.

### 3.5 Reset points

```csharp
private readonly record struct ResetPoint(int Pos, int Limit, int Lr, int Diags, int Missing, int SkipLog,
                                          int NodeStack, int HandleStack, int Terms, int LastErrorPos, bool SuppressAll);
```

`Reset`:
- restores every counter;
- clears the `Skipped` flags of the skip-log tail;
- truncates the diagnostics, missing tokens and value stacks;
- adds `(furthest position reached − Pos)` to the speculation budget.

Nodes built during speculation become garbage. A pre-existing node adopted by a discarded speculative parent is re-adopted by its final parent. Parent wiring is **last-writer-wins**, and the validator checks parent consistency on the final tree, not at assignment time. No release step is needed.

### 3.6 Pooled builders

- Lists are built on two shared **value stacks with marks**: `SyntaxNode[]` for elements and `int[]` for separator and token handles.
- Recursive descent completes inner lists before outer ones (LIFO), so nested lists simply push above their parent's elements.

```csharp
int nm = _nodeStack.Count, hm = _handleStack.Count;
do { _nodeStack.Push(ParseTargetEl()); if (_cur != SyntaxKind.CommaToken) break; _handleStack.Push(EatToken()); }
while (IsMakingProgress(ref last));
var targets = new SeparatedSyntaxList<TargetSyntax>(_nodeStack.PopToArray<TargetSyntax>(nm), _handleStack.PopToArray(hm));
```

- `PopToArray<T>` allocates an exact `T[]`, copying with a cast; a static empty array is returned when the list is empty.
- A debug mark stack asserts the LIFO discipline.
- Diagnostics and missing lists are created lazily, because they are rare.

### 3.7 LR-depth accounting (YYMAXDEPTH emulation) [bison]

The counter `_lr` mirrors bison's stack entry count. It starts at 1 for state 0; non-default modes add 1 for the shifted `MODE_*` token.

```csharp
[MethodImpl(AggressiveInlining)] void LrPush()          { if (++_lr >= _maxLr) OnLrOverflow(atShiftedToken: true); }
[MethodImpl(AggressiveInlining)] int  LrMark()          => _lr;
[MethodImpl(AggressiveInlining)] void LrReduce(int m)   { _lr = m + 1; if (_lr >= _maxLr) OnLrOverflow(atShiftedToken: false); }
```

**Discipline**: every gram.y nonterminal boundary that the RD code implements is wrapped in `m = LrMark() … LrReduce(m)`. This applies whether the nonterminal is its own method or is inlined.
- Tokens push +1 through `EatToken`/`Expect`.
- An ε-nonterminal still costs +1. For example `opt_all_clause` gives `LrReduce(m)` with nothing consumed.
- gram.y alternatives that *duplicate* productions, such as `TABLE IF_P NOT EXISTS …` versus `TABLE …`, need no reduce. They differ only in the number of tokens.
- In a left-recursive list, each element after the first is parsed at base `m+2` (list, `','`), followed by `LrReduce(m)`.
- Precedence climbing matches bison automatically. The right operand is parsed in a nested call at `left + op`, and the reduction happens on return.

**Overflow**:
- Report `memory exhausted at or near "<tok>"` (42601). For a shift, `<tok>` is the shifted token; for a goto push it is the current lookahead.
- Then unwind via *virtual EOF* (§5.2) and resync the statement.

**Worked examples** [bison]:
- `SELECT` + `(`×N: the stack is `[0, SELECT, opt_all_clause]` (3) before the first `(`, so the k-th `(` makes 3+k entries. Exhaustion happens at **k = 9 997**.
- In the second statement of `SELECT 1; SELECT ((((…`, the prefix is `[0, stmtmulti, ';', SELECT, opt_all_clause]` (5), so exhaustion happens at **k = 9 995**.

**Verification**:
- GrammarTools enumerates every recursive cycle of gram.y, and for each production that contains a recursive slot it generates prefix + nest(N) + suffix sentences.
- The oracle binary-searches the exact failing token, and the test asserts our position.
- An oracle variant built with `YYDEBUG` dumps the stack height per token, so that mismatches can be compared directly against our trace.

### 3.8 Porting gram.y action checks

```csharp
// opt_float: '(' Iconst ')' { if ($2 < 1) ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
//            errmsg("precision for type float must be at least 1 bit"), parser_errposition(@2))); }
if (value < 1) Check(DiagnosticId.FloatPrecisionTooSmall, location: iconst, trigger: Trigger.LastShifted);
```

**Location** follows PG:
- `@n` is the first token of the n-th symbol, or no position if that symbol is ε. Our `PgLocation(node)` is the first present token's start, or −1.
- `exprLocation(x)` is a port of nodeFuncs.c on our CST: an exhaustive switch over the closed categories. Examples: the leftmost of operator and left operand for A_Expr; a List uses its first located member; SortBy uses its expression.
- `parser_yyerror(msg)` reports `"%s at or near \"%s\""` with the token at the trigger.

**Trigger**:
- `Lookahead` is the default.
- `LastShifted` applies when bison reduces the production in a consistent state without reading the lookahead.
- GrammarTools derives the policy per production from `gram.output` (`$default reduce` as the state's only action, followed along the goto chain). It flags context-dependent cases.
- For every ported check, the test suite generates `<construct><unterminated string>` and asserts the order of the two diagnostics against the oracle.

There are only seven `parser_yyerror` sites:
- `TriggerEvents`;
- the two `check_indirection` sites;
- `makeColumnRef`;
- `check_qualified_name`;
- `check_func_name`;
- `base_yyerror`.

**Checks are skipped for nodes that `ContainsMissing`.** Such a node can only exist after an earlier error, so its checks would only be cascades.

**Porting checklist per production**:
1. The FIRST-set or decision predicate.
2. `LrMark`/`LrReduce`.
3. `EnterRecursion` if the nonterminal lies on a grammar cycle (the GrammarTools list).
4. Node construction.
5. Checks, with their location and trigger.
6. The terminator set it pushes.
7. Unit tests plus oracle sentences.

---

## 4. Error recovery and diagnostics

### 4.1 Contract

For every input s and mode m:
1. `tree.FirstError is null` ⇔ `raw_parser(s, m)` succeeds.
2. Otherwise `FirstError` equals PG's error in message, SQLSTATE, cursor position, hint and detail.
3. The NOTICE and WARNING diagnostics that precede `FirstError` equal those PG emitted before the error, or all of them on success.

Everything after the first error is best-effort, Roslyn-quality recovery that still uses PostgreSQL wording. Library-only extras go in `Diagnostic.Expected`, never in Message, Detail or Hint.

### 4.2 Diagnostic ordering model (replaces "publish on first touch")

Every diagnostic has the key `(TriggerIndex, Phase, Sequence)`. "Publish when the parser first touches the token" is wrong for no-lookahead reductions; vector `SELECT 1::float(0) 'abc` (expected result 8) shows this.

- **Lexer and filter diagnostics** (Phase 0) carry the parser-token index whose base_yylex fetch scans them:
  - `p(j) = j − 1` if parser token `j − 1` is a lookahead trigger (`NOT`, `NULLS_P`, `WITH`, `WITHOUT`, `FORMAT`, `UIDENT`, `USCONST`); otherwise `p(j) = j`.
  - Parts of a merged UESCAPE token map to the merged index.
  - The TokenFilter assigns sequence numbers in exact base_yylex event order:
    1. the lexer error of token i;
    2. the lexer error of the read-ahead token i+1 (and i+2 for UESCAPE);
    3. `UESCAPE must be followed…` and `invalid Unicode escape character` (third token);
    4. `str_udeescape` errors (inside the U& token);
    5. the UIDENT truncation NOTICE.
  - Unterminated-comment errors are keyed to the next token (usually EOF).
- **Parser diagnostics** (Phase 1) carry the lookahead index at detection (`Trigger.Lookahead`), or the last shifted index (`Trigger.LastShifted`). Within one index they are ordered by RD detection sequence.
  - At the same lookahead, RD naturally runs a completed construct's checks before the caller sees the unexpected token. This matches bison's default reductions.
  - After the first parser error, parser keys are clamped to be monotone.
- `Diagnostics` is the stable sort by key, then capped by `MaxDiagnostics` (default 1000; the cap adds one library diagnostic and never drops the first). `FirstError` is the first entry with Severity Error.

### 4.3 Token level

- `Expect(k)`: on a mismatch, report `syntax error at or near "<cur>"` (or `at end of input`) at the current token, and return a missing `k` without consuming anything.
- `EatTokenAsKind(k)`: used when `Peek(1)` is what the construct expects after `k` (single-token deletion). It skips the current token and returns a missing `k`.
- A required node that cannot start produces `Missing{Category}Syntax`. A dangling separator before `)` or a terminator produces a missing element.

### 4.4 Lists (generic `ParseSeparatedList<TElem, TStrategy>`; a struct strategy, no delegates)

After each element:
1. On a separator, continue.
2. On a list terminator or **any active terminator**, end the list. **Terminator wins**: for example, `LANGUAGE` after a parameter list ends the list with a missing `)`, instead of starting another parameter.
3. If `IsElementStart(cur)`, report and insert a missing separator, then continue.
4. Otherwise report and skip, bracket-balanced, until a separator, a terminator or an element start.

Progress is guarded by `IsMakingProgress`.

### 4.5 Clause level: the terminator stack

- Constructs push static `KindSet` follow sets. Examples:
  - SELECT clause keywords plus `UNION/INTERSECT/EXCEPT`, `)`, `;`;
  - CREATE FUNCTION options;
  - ALTER TABLE action starts.
- `SkipUntil(stop)` marks tokens as skipped. It jumps over a balanced group in O(1) using `Aux`, and never consumes a closer whose partner lies before the skip start.
- It is written with labeled `break scan` and `continue scan` (C# 15).

### 4.6 Statement level

- **Missing `;`**: after a complete statement, if the current token is a statement-start keyword, report it and begin the next statement without consuming anything.
- **Junk at statement start**: report it, then collect tokens up to the resync point into `BadStatementSyntax`.
- **Junk after a partial statement**: report it, then skip to the resync point. The tokens become leading trivia of the `;`.
- **Resync point** = the first `;` with paren depth 0 and begin depth 0. psql's tracker is replayed from the statement start:
  - unquoted identifiers and keywords at depth 0 fill `init_idents`;
  - after `CREATE [OR REPLACE] FUNCTION|PROCEDURE`, `BEGIN` increments, `CASE` increments when depth ≥ 1, and `END` decrements.
  - One deliberate difference: **only matched parentheses count**, using `Aux`. An unmatched `(` would otherwise swallow the rest of the script.
- **BEGIN ATOMIC bodies**: `routine_body_stmt_list` uses the same loop. It stops at `END` at relative begin depth 0, so errors inside the body resync at the body's own `;`.
- Non-default modes do not resync. Trailing junk becomes skipped trivia on EOF with one diagnostic.

### 4.7 Cascading-diagnostic suppression

1. The parser reports at most one diagnostic per raw position (`_lastErrorPos`).
2. Missing tokens created at an already-reported position are silent.
3. A skipped region produces no diagnostics beyond the one at its start.
4. No syntax error is reported at a token flagged `LexError`, nor at EOF directly after an error token that reaches EOF. This avoids "unterminated string" followed by "at end of input".
5. Checks are skipped in nodes that `ContainsMissing`.
6. During virtual-EOF unwinding (`_suppressAll`), nothing is reported.

### 4.8 `StopAtFirstError` mode

- After the first error, `_limit = _pos` and `_suppressAll = true`. Every method unwinds naturally, building nodes with silent missing tokens.
- The remaining raw tokens become skipped trivia of the real EOF.
- The tree stays complete and round-trips, and parsing costs O(prefix).

---

## 5. Stability

### 5.1 Recursion guard and large-stack fallback

```csharp
[MethodImpl(AggressiveInlining)]
bool EnterRecursion() => ++_depth <= 32 || RuntimeHelpers.TryEnsureSufficientExecutionStack() || OnInsufficientStack();
void ExitRecursion() => _depth--;
```

`EnterRecursion` is called only at grammar-cycle entry points: a_expr/b_expr/c_expr levels, select_with_parens, stmt in routine bodies, table_ref, json/xml constructs, and so on. A test asserts that every method on a GrammarTools cycle calls it.

`OnInsufficientStack()` handles stack exhaustion without throwing:
- It sets `_retry = InsufficientStack`, then virtual EOF and `_suppressAll`, and returns false.
- The caller returns a missing node, so the parse unwinds without exceptions.
- The driver discards the result and **re-runs the parse on a dedicated thread** with `new Thread(start, maxStackSize)` (`IsBackground = true`).
- **Stack size**:
  - The default is 256 MB on 64-bit and 64 MB on 32-bit (`ParseOptions.LargeStackSize`).
  - A test checks the bound `YYMAXDEPTH × F_max (RD frames per LR symbol, ≈ 5) × frame size (≤ 1 KB in Debug)` ≈ 50 MB with ≥ 4× margin. Exceeding the LR limit is a PG error that stops descent, so this bound is a proof, not a hope.
- Concurrent large-stack parses are limited by a semaphore (`Environment.ProcessorCount`).
- **Preselection**: if the lexer's `MaxBracketDepth` exceeds 200, or its longest run of prefix operators or `NOT` does, the parse starts directly on the large-stack thread.
- If a thread cannot be created (WASM, sandbox), the parser returns a complete tree with `StatementTooDeep` (library-only) instead of throwing.

How this differs from Roslyn, which throws and degrades the whole file: we must accept everything PG accepts, so we retry rather than degrade. Exceptions are not used for control flow.

### 5.2 Virtual EOF

- `_limit = _pos` makes `Current` return EOF. Every loop already terminates on EOF, so unwinding costs O(depth), allocates nothing, and throws nothing.
- It is used for:
  - LR overflow, which unwinds to the statement level; `_limit` is then restored, the tokens are skipped up to the resync point, and parsing continues;
  - insufficient stack;
  - `StopAtFirstError`;
  - future sub-range parsing (PL/pgSQL).

### 5.3 No exceptions, linear time, bounded memory

- The parser never throws on content.
- A top-level `catch` acts as a safety net in Release. It converts an unexpected internal exception into a degraded tree (all tokens in one `BadStatementSyntax`) plus `XX000 internal parser error`. Tests run with `ThrowOnInternalError = true`.
- The only exceptions that escape are:
  - `ArgumentNullException` and `ArgumentOutOfRangeException` for API misuse;
  - `OperationCanceledException` when the caller's token is cancelled (checked every 64K tokens or 1K statements);
  - `OutOfMemoryException`.
- **Linear time**:
  - single-pass lexer;
  - O(1) bracket jumps;
  - memoized nested decisions;
  - speculation budget;
  - progress guards;
  - lazy trivia that is O(gap).
- **Doubling tests** assert `t(2n)/t(n) ≤ 2.3` for every pathological generator: deep nesting, long lists, many statements, huge literals, many errors, long operator runs and long comments.
- **Memory**: O(n) tables, plus the diagnostics cap.

### 5.4 Deep trees after parsing

- Library algorithms are iterative: Descendant*, `Traverse`, `IsEquivalentTo`, the validator, and `ToString`, which is a substring.
- `SqlSyntaxWalker` (recursive by design) uses a `StackGuard`, modelled on `System.Linq.Expressions`:
  - when `TryEnsureSufficientExecutionStack()` fails, it continues the current subtree on the large-stack thread;
  - nested hops are bounded;
  - visitor callbacks may therefore run on another thread, which is documented.

---

## 6. Performance plan

### 6.1 Allocation budget (valid input)

| Item | Budget |
|---|---|
| Lexer and cursor per token | **0** (pooled lexing buffer) + 16 B in the final exact `TokenData[]` |
| Node | 48 B base + 8 B per node slot and 4 B per token slot; typical 64–96 B, about 0.6 nodes/token |
| List | 24 + 8n (`T[]`) + 24 + 4(n−1) (`int[]`), about 0.15 lists/token |
| Trivia, values, keyword lookup, lookahead, predicates | **0** |
| Tree object, root, empty diagnostics | constant |
| **Total target** | **≤ 64 B/token on average** (≈ ≤ 12 B per input char) on the regress corpus |
| Error paths | about 200 B per diagnostic and 8 B per missing token; not budgeted |

### 6.2 Hot-path techniques

- Eager lexing into structs; `ref` access; the parser kind cached in `_cur`; optionally the compact `ushort[]` kinds.
- `switch` on `SyntaxKind`, which compiles to jump tables. Predicates are one AND on a static table.
- `int` handles; `SyntaxToken` is only created on the public API side.
- Direct `new` with generated constructors: no virtual calls, LINQ, closures, `params`, or delegates during the parse. Struct strategies are used for lists.
- `AggressiveInlining` on the cursor; `NoInlining` on cold error and recovery paths.
- All node classes are sealed.
- Allocation-free identifier comparisons (`Ascii.EqualsIgnoreCase` on spans).
- Lexer: `SearchValues<char>` and `IndexOfAnyExcept` for runs, plus a perfect-hash keyword lookup over a lowercase buffer of ≤ 17 characters.
- Exact arrays are created once. A diagnostics sort happens only when there are diagnostics.
- `[ThreadStatic]` parser reuse.

### 6.3 Throughput targets and justification

These are hypotheses to be validated by the M2 vertical-slice benchmark:
- **Lexer: ≥ 300 MB/s.** About 15–20 ns/token at ~6 chars/token, using vectorized runs and a ~4 ns keyword hash.
- **Parse plus full tree: ≥ 60 MB/s single-threaded.** That is a budget of ≤ 100 ns/token, split as:
  - ~25 ns dispatch and cursor;
  - ~0.6 × 60 ns node construction;
  - ~10 ns lists;
  - a margin.
- **Relative target: ≥ 1.0× PostgreSQL `raw_parser`** on the same corpus, measured with the oracle's `bench()`. Bison does several table lookups per token, and its actions call `palloc`/`lappend`. RD avoids the table lookups, and .NET bump allocation is comparable to `palloc`.
- **Latency**: < 5 µs for a 200-byte statement (warm).
- **Cold start**: first parse < 150 ms under tiered JIT, documented with ReadyToRun or Native AOT guidance.
- **Scaling**: no shared mutable state, so expect > 20× on 32 cores when parsing per file.

### 6.4 Benchmark design (BenchmarkDotNet)

- **Project**: `benchmarks/PostgreSQL.Parser.Benchmarks`, Release, x64, `[MemoryDiagnoser]`, with `[DisassemblyDiagnoser]` on demand and `EventPipeProfiler` for allocation investigations.
- **Custom columns**: MB/s, tokens/s, B/token and B/char.
- **Corpora** (`[Params]`):
  - regress, concatenated and per statement;
  - contrib;
  - `pg_dump` of the oracle regression database (DDL-heavy);
  - TPC-H queries;
  - a generated 10 MB mixed DML script;
  - pathological inputs: 9 000-deep parentheses (large-stack path), a 1M-element `IN` list, a 10 MB literal, 10⁶ statements, a mutated corpus with many errors.
- **Benchmarks**:
  - `Lex`, `Parse`, `ParseStopAtFirstError`;
  - `Parse+DescendantTokens`, `Parse+Visitor`, `Parse+Trivia`, `ToFullString`;
  - `ParseParallel` (`Parallel.ForEach` per file);
  - `ColdStart`, as a separate process job.
- **Baseline**: PG `raw_parser` numbers from the oracle `bench()` on the same files, recorded in `docs/perf.md`.
- **CI gate**: compare BDN JSON exports and fail on more than 10% regression in time or allocation.

---

## 7. Thread safety and immutability

- `SyntaxTree`, nodes, tokens, trivia and lists are **deeply immutable after `Parse` returns**. All public members are safe for concurrent reads.
  - `_parent` and the token table are written only before publication.
  - Publication is a release: the tree reference is returned after construction, plus `Thread.Join` on the large-stack path.
- **Lazy caches use the `field` keyword with `Interlocked`, so every reader gets the same instance:**

```csharp
public LineMap Lines
{
    get
    {
        return field ?? Init(ref field, this);
        static LineMap Init(ref LineMap? slot, SyntaxTree t)
        { Interlocked.CompareExchange(ref slot, LineMap.Create(t.Text, t.Span), null); return slot!; }
    }
}
```

  The same pattern covers:
  - the token→parent table;
  - the `string?[]` value cache (per-slot `CompareExchange`);
  - the position-sorted diagnostics index;
  - the structured-trivia cache.
- Parser instances are never shared. `ParseOptions` is an immutable sealed record. Static tables are `readonly` and initialized at type initialization. No locks are taken on hot paths.
- **Determinism**: the same input and options give an identical tree and diagnostics, whichever thread and stack path is used. A test compares the trees from a direct parse and from a large-stack parse.

---

## 8. Public API sketch

```csharp
namespace PostgreSQL.Parser;

public enum RawParseMode { Default, TypeName, PlpgsqlExpression, PlpgsqlAssignment1, PlpgsqlAssignment2, PlpgsqlAssignment3 }
public enum BackslashQuote { Off, On, SafeEncoding }
public enum ErrorRecovery { Full, StopAtFirstError }

public sealed record ParseOptions
{
    public static ParseOptions Default { get; } = new();
    public int NamedataLen { get; init; } = 64;                      // identifier truncation (NAMEDATALEN-1 UTF-8 bytes), "operator too long"
    public BackslashQuote BackslashQuote { get; init; } = BackslashQuote.SafeEncoding;
    public bool ClientEncodingIsClientOnly { get; init; }            // SafeEncoding rejects \' only for SJIS/BIG5/GBK/UHC/GB18030
    public ErrorRecovery Recovery { get; init; } = ErrorRecovery.Full;
    public int MaxDiagnostics { get; init; } = 1000;
    public int LargeStackSize { get; init; } = Environment.Is64BitProcess ? 256 << 20 : 64 << 20;   // 0 = no fallback
    // NB: no standard_conforming_strings option — forced ON in PostgreSQL 19.
}

public sealed class SyntaxTree
{
    public static SyntaxTree Parse(string text, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree Parse(string text, RawParseMode mode, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree Parse(string text, TextSpan span, RawParseMode mode = RawParseMode.Default,
                                   ParseOptions? options = null, CancellationToken cancellationToken = default);   // script segments, no copy
    public static SyntaxTree ParseTypeName(string text, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree ParsePlpgsqlExpression(string text, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree ParsePlpgsqlAssignment(string text, int dottedNameCount /* 1..3 */, ParseOptions? options = null,
                                                    CancellationToken cancellationToken = default);

    public string Text { get; }                 public TextSpan Span { get; }
    public RawParseMode Mode { get; }           public ParseOptions Options { get; }
    public RootSyntax Root { get; }             public TRoot GetRoot<TRoot>() where TRoot : RootSyntax;
    public ImmutableArray<Diagnostic> Diagnostics { get; }      // PostgreSQL event order (§4.2)
    public Diagnostic? FirstError { get; }                      // == PostgreSQL's error
    public bool HasErrors => FirstError is not null;
    public LineMap Lines { get; }                               // lazy
    public SyntaxToken FindToken(int position);
    public TokenEnumerable GetTokens();                         // all tree tokens incl. EOF (struct enumerable)
}

public enum DiagnosticSeverity { Error, Warning, Notice }

public readonly record struct SqlState(string Code)
{
    public static SqlState SyntaxError => new("42601");          public static SqlState FeatureNotSupported => new("0A000");
    public static SqlState InvalidParameterValue => new("22023"); public static SqlState WindowingError => new("42P20");
    public static SqlState ReservedName => new("42939");         public static SqlState DuplicateObject => new("42710");
    public static SqlState NameTooLong => new("42622");          public static SqlState Warning => new("01000");
    public static SqlState NonstandardUseOfEscapeCharacter => new("22P06");
    public static SqlState CharacterNotInRepertoire => new("22021"); public static SqlState InternalError => new("XX000");
    public string Class => Code[..2];  public override string ToString() => Code;
}

public sealed record Diagnostic
{
    public required DiagnosticId Id { get; init; }               // stable template id (SyntaxError, MemoryExhausted, FloatPrecisionTooSmall …)
    public required DiagnosticSeverity Severity { get; init; }
    public required SqlState SqlState { get; init; }
    public required string Message { get; init; }                // exact PostgreSQL errmsg (C locale)
    public string? Detail { get; init; }                         // errdetail
    public string? Hint { get; init; }                           // errhint
    public int? Position { get; init; }                          // absolute UTF-16 offset of the PG location
    public int CursorPosition { get; init; }                     // PG errposition: 1-based code points from Span.Start; 0 = none
    public TextSpan Span { get; init; }                          // squiggle range (token/node), for tools
    public bool IsPostgresCompatible { get; init; } = true;      // false for library-only diagnostics
    public string? Expected { get; init; }                       // library extra for secondary errors; never part of PG fields
    public override string ToString();                          // "ERROR:  syntax error at or near \"x\"" (psql style)
}
```

Supporting namespaces:
- `PostgreSQL.Parser.Syntax`: the nodes, `SyntaxToken`, `SyntaxTrivia`, lists, `SyntaxNodeOrToken`, `SyntaxKind`, `SyntaxFacts`, the visitors and `SqlSyntaxWalker`.
- `PostgreSQL.Parser.Text`: `TextSpan`, `LinePosition`, `LineMap`.
- `PostgreSQL.Parser.Scripting`: `SqlScript.Split/Parse`. Segments start where psql would start sending, i.e. after leading whitespace and `--` comments. Each segment is parsed with `Parse(text, span)`.

C# 14/15 conveniences:

```csharp
public static class SyntaxKindExtensions
{
    extension(SyntaxKind kind)                       // C# 14 extension members
    {
        public bool IsKeyword => SyntaxFacts.IsKeyword(kind);
        public KeywordCategory KeywordCategory => SyntaxFacts.GetKeywordCategory(kind);
    }
    extension(string text)                           // C# 15 extension indexer
    {
        public ReadOnlySpan<char> this[TextSpan span] => text.AsSpan(span.Start, span.Length);
    }
}
// collection-expression arguments (C# 15): List<Diagnostic> diags = [with(capacity: 4)];
```

---

## 9. Test-vector summary

The `testVectors` field lists 54 vectors. They cover:
- round-trip and trivia split;
- every recovery strategy;
- the ordering model (lexer error versus syntax error versus no-lookahead checks);
- notices and warnings with NAMEDATALEN and UTF-8 truncation;
- cursor conversion with surrogates;
- YYMAXDEPTH boundaries;
- deep and long inputs;
- modes, the union and closed-class semantics, and concurrency.

## 10. File placement

| File | Contents |
|---|---|
| `Syntax/SyntaxTree.cs`, `SyntaxNode.cs`, `SyntaxToken.cs`, `SyntaxTrivia*.cs`, `SyntaxNodeOrToken.cs`, `Lists/*.cs`, `ChildSyntaxList.cs`, `Visitors/SqlSyntaxWalker.cs`, `Categories.cs` | syntax infrastructure |
| `Syntax/Nodes/*.cs` | node declarations |
| `Lexing/TokenData.cs`, `TokenFilter.cs` | token table and filter |
| `Parsing/Parser.Core.cs`, `.Recovery.cs`, `.Lists.cs`, `.Depth.cs`, `.Diagnostics.cs`, `.Checks.cs`, `.<Area>.cs` | parser |
| `Diagnostics/Diagnostic.cs`, `DiagnosticCatalog.cs` (id → severity/SQLSTATE/format/hint), `DiagnosticKey.cs` | diagnostics |
| `Infrastructure/LargeStack.cs`, `StackGuard.cs`, `ValueStack.cs` | infrastructure |
| `src/PostgreSQL.Parser.Generators/SyntaxGenerator.cs`, `Models/*.cs`, `Emit/*.cs` | source generator |

## 11. Items to confirm with the oracle first (M1/M2)

1. `BEFORE INSERT OR INSERT ON …` reports at or near `"INSERT"`, cursor 35, because the reduction happens without lookahead.
2. `SELECT 1::float(0) 'abc` reports the float error before the unterminated-string error.
3. Exact YYMAXDEPTH boundaries: the 9 997th `(` in statement 1, the 9 995th in statement 2, and the 9 997th `NOT`.
4. `SELECT 1 NOT 'abc` reports the lexer error first.
5. The per-check trigger policy for all ~93 `ereport` sites and 7 `parser_yyerror` sites, derived from `gram.output`.
6. NOTICE and WARNING capture through `emit_log_hook` (`lc_messages = C`).


### risks (16)

- LR-depth (YYMAXDEPTH = 10 000) emulation needs exact symbol accounting at every gram.y nonterminal boundary (LrMark/LrReduce, ε-nonterminals +1, list bases). A miscount makes 'memory exhausted' land on the wrong token for inputs nested about 9 990 levels deep, and changes accept/reject at the boundary. Mitigation: GrammarTools generates boundary sentences for every recursive cycle × every production with a recursive slot, binary-searched against the oracle, plus a YYDEBUG oracle build to diff stack heights.
- Diagnostic ordering depends on bison default reductions in consistent states (no lookahead read). If the per-check trigger policy is wrong, a lexer error on the next token and a check error swap places, and so do parser_yyerror positions such as INSERT vs ON. Mitigation: derive the policy from gram.output, and for every ported check run an oracle vector of the form '<construct><unterminated literal>'.
- C# 15 features (custom [Union], closed classes, labeled break/continue, extension indexers, with() collection arguments) are new in SDK 11.0.100-rc.1. Compiler or IDE bugs, analyzer gaps, or shape changes before GA (UnionAttribute/IUnion/IsClosedTypeAttribute requirements) could force rework. Mitigation: M0 smoke tests, and keep union/closed usage confined to SyntaxNodeOrToken and the category bases so classic fallbacks stay cheap.
- Closed hierarchies make every new node type a source-breaking change for consumers' exhaustive switches (new warnings at compile time, SwitchExpressionException for old binaries at run time). This needs a versioning policy: add node types only in releases aligned with PostgreSQL majors.
- The large-stack retry depends on creating threads with a large maxStackSize. That is impossible on WASM and some sandboxes and fragile on 32-bit, and frame sizes differ between Debug, Release and future JITs. Mitigation: a measured bound test (F_max × frame size × 10 000 with ≥ 4× margin), a no-thread degradation path with a diagnostic, and concurrency limiting. Very deep inputs cost a thread creation each (a DoS surface, bounded by the semaphore).
- The SqlSyntaxWalker's stack hopping runs user visitor callbacks on another thread for very deep trees. This can surprise thread-affine code; it must be documented, and the iterative Traverse() offered instead.
- Lazy trivia rescanning assumes the trivia scanner and the lexer agree exactly on gap contents (nested comments, -- comments at the end of the segment, \r handling). Any disagreement breaks round-trip. Mitigation: round-trip and trivia-reconstruction tests on all corpora plus byte- and Unicode-fuzzing.
- Parent pointers are written by constructors (last writer wins) and are not readonly. A bug that adopts the same node twice, or keeps a node that only a discarded speculative parent adopted, corrupts Parent silently. Mitigation: the validator checks parent consistency after every test parse, and speculation is restricted to a documented whitelist.
- The performance targets (≥ 300 MB/s lex, ≥ 60 MB/s parse+tree, ≥ 1× PG raw_parser) are cost-model estimates, not measurements. GC promotion of large surviving trees and first-call JIT of a very large parser can dominate real workloads. Mitigation: an M2 vertical-slice benchmark, ReadyToRun/AOT guidance, and a BenchmarkDotNet CI gate.
- The source generator owns the whole SyntaxKind enum (kwlist.h + TokenKinds.txt + node declarations), so any node edit regenerates the aggregate outputs. With about 600 nodes and roughly 100k+ generated lines, IDE responsiveness may suffer. Mitigation: per-node outputs, equatable models, incrementality tests, and measuring design-time build cost.
- The psql-style resync heuristic (BEGIN/CASE/END after CREATE FUNCTION|PROCEDURE) misfires on edge cases such as identifiers named begin/end, and our matched-paren deviation from psql changes recovery boundaries for unbalanced input. This only affects secondary diagnostics and tree shape, never the first diagnostic.
- Secondary (recovery) diagnostics may be confusing or numerous. Only the first error is guaranteed, and the MaxDiagnostics cap may hide later real errors.
- Out-of-domain inputs (U+0000, lone surrogates) cannot be oracle-tested. Our defined behaviour (22021 diagnostics) is a library choice that users might mistake for PostgreSQL behaviour, so it is marked IsPostgresCompatible = false.
- The YYMAXDEPTH and stack-growth semantics rely on bison skeleton defaults (YYINITDEPTH 200, YYMAXDEPTH 10 000). Production PostgreSQL builds made with other bison versions are assumed identical. This must be re-verified if PostgreSQL ever defines YYMAXDEPTH or changes the bison minimum.
- PostgreSQL 19 is still in beta (19beta4). gram.y, scan.l or messages may change before GA, so the recorded oracle expectations must be refreshed on every REL_19_STABLE update.
- The Release safety net that converts unexpected exceptions into an internal-error diagnostic can hide parser bugs from users. Tests must run with ThrowOnInternalError = true, and fuzzing must treat XX000 as a failure.

### testVectors (55)

#### testVectors [1]

**input**: "/* a /* b */ c */SELECT--x\r\n  1 ;\n" (Default mode)

**expected**:

Accepted, no diagnostics. Tree tokens are [SELECT, 1, ';', EOF].
- SELECT.Leading = [MultiLineComment '/* a /* b */ c */'].
- SELECT.Trailing = [SingleLineComment '--x', EndOfLine '\r\n'].
- '1'.Leading = [Whitespace '  ']; '1'.Trailing = [Whitespace ' '].
- ';'.Trailing = [EndOfLine '\n']; EOF.Leading = [].
- Root.ToFullString() equals the input.

#### testVectors [2]

**input**: "" (empty string)

**expected**: Accepted. Root is a StatementListSyntax with 0 statements. EOF has Span (0,0), no diagnostics, and ToFullString() == "".

#### testVectors [3]

**input**: "  -- only a comment"

**expected**:

Accepted with 0 statements. EOF.LeadingTrivia = [Whitespace '  ', SingleLineComment '-- only a comment'] (the comment has no newline and runs to the end). Round-trips.

#### testVectors [4]

**input**: ";;"

**expected**:

Accepted. Statements = [RawStatement(Statement=null, ';'), RawStatement(Statement=null, ';')]. No diagnostics. The trailing empty toplevel_stmt is implicit.

#### testVectors [5]

**input**: "SELECT 1 2"

**expected**:

Diagnostics = [42601 'syntax error at or near "2"', CursorPosition 10].
Tree: one RawStatement(Select[1]) without ';'. Token '2' is skipped, so EOF.LeadingTrivia = [SkippedTokens('2')] and '1'.TrailingTrivia = [Whitespace ' ']. Round-trips.

#### testVectors [6]

**input**: "SELECT 1 NOT 'abc"

**expected**:

1. [0] = 42601 'unterminated quoted string at or near "'abc"', cursor 14. base_yylex lexes one token past NOT before handing NOT to the grammar, so the lexer error comes first.
2. [1] = 42601 'syntax error at or near "NOT"', cursor 10 (secondary).

#### testVectors [7]

**input**: "SELECT 1 2 'abc"

**expected**:

1. [0] = 42601 'syntax error at or near "2"', cursor 10. 'abc is never lexed by PostgreSQL, because 2 is not a lookahead trigger.
2. [1] = 42601 'unterminated quoted string at or near "'abc"', cursor 12.

#### testVectors [8]

**input**: "SELECT 1::float(0) 'abc"

**expected**:

[bison; confirm with oracle]
1. [0] = 22023 'precision for type float must be at least 1 bit', cursor 17. opt_float reduces in a consistent state before the next token is lexed; check trigger LastShifted.
2. [1] = 42601 'unterminated quoted string at or near "'abc"', cursor 20.

#### testVectors [9]

**input**: "SELECT 1::float(0)"

**expected**:

Exactly one diagnostic: 22023 'precision for type float must be at least 1 bit', cursor 17. The tree is complete: a typecast whose type name is FLOAT with '(' 0 ')'.

#### testVectors [10]

**input**: "CREATE TRIGGER t BEFORE INSERT OR INSERT ON tbl FOR EACH ROW EXECUTE FUNCTION f()"

**expected**:

[bison; confirm] FirstError = 42601 'duplicate trigger events specified at or near "INSERT"', cursor 35 (the second INSERT). The TriggerEvents reduction happens without reading ON, so parser_yyerror uses the last shifted token.

#### testVectors [11]

**input**:

"CREATE TRIGGER error_upd_and_col BEFORE UPDATE OR UPDATE OF a ON main_table\nFOR EACH ROW EXECUTE PROCEDURE trigger_func('error_upd_and_col');"

**expected**:

[regress triggers.out] FirstError = 42601 'duplicate trigger events specified at or near "ON"', cursor 63. The columnList needed the lookahead ON.

#### testVectors [12]

**input**: "(SELECT 1 ORDER BY 1) ORDER BY 2"

**expected**:

FirstError = 42601 'multiple ORDER BY clauses not allowed', cursor 32. The position comes from exprLocation(sortClause), i.e. the constant 2, not the ORDER keyword. The tree is complete, with one diagnostic.

#### testVectors [13]

**input**: "(SELECT 1 ORDER BY 1) ORDER BY 2 garbage"

**expected**:

1. [0] = 'multiple ORDER BY clauses not allowed', cursor 32. The check runs during reductions at lookahead 'garbage', before the syntax error.
2. [1] = 42601 'syntax error at or near "garbage"', cursor 34.
3. 'garbage' is skipped trivia on EOF.

#### testVectors [14]

**input**: "SELECT 1 FROM"

**expected**:

42601 'syntax error at end of input', cursor 14. The FromClause contains a MissingTableReferenceSyntax with a missing IdentifierToken. There is exactly 1 diagnostic.

#### testVectors [15]

**input**: "SELECT a, , b FROM t"

**expected**:

42601 'syntax error at or near ","', cursor 11.
Targets = [a, MissingExpressionSyntax, b] with separators [',', ','] (separator count is n-1). FROM t parses normally. 1 diagnostic.

#### testVectors [16]

**input**: "SELECT a b c FROM t"

**expected**:

42601 'syntax error at or near "c"', cursor 12.
Targets = [a with implicit alias b, c], separated by one silent missing ','. FromClause(t). 1 diagnostic.

#### testVectors [17]

**input**: "SELECT (1 + 2 FROM t"

**expected**:

42601 'syntax error at or near "FROM"', cursor 15. The parenthesized expression has a silent missing ')', because FROM is an active terminator. FromClause(t) is parsed. 1 diagnostic.

#### testVectors [18]

**input**: "SELECT 1 SELECT 2"

**expected**:

42601 'syntax error at or near "SELECT"', cursor 10. Two RawStatements: the first has a silent missing ';', the second is Select(2). 1 diagnostic.

#### testVectors [19]

**input**: "SELEC 1; SELECT 2;"

**expected**:

42601 'syntax error at or near "SELEC"', cursor 1.
- RawStatement[0] = BadStatementSyntax(Tokens: SELEC, 1) + ';'.
- RawStatement[1] = Select(2) + ';'. Its kinds and token texts equal those of parsing "SELECT 2;" alone, ignoring the leading trivia of its first token.

#### testVectors [20]

**input**: ") SELECT 1"

**expected**:

42601 'syntax error at or near ")"', cursor 1. A single BadStatementSyntax contains ')', 'SELECT' and '1', because top-level resync happens only at ';' or EOF. 1 diagnostic.

#### testVectors [21]

**input**: "SELECT 1 = 2 = 3"

**expected**:

42601 'syntax error at or near "="', cursor 14 (the %nonassoc explicit error entry). The tree recovers left-associatively as Binary(Binary(1 = 2) = 3). 1 diagnostic.

#### testVectors [22]

**input**: "SELECT 'abc"

**expected**:

42601 'unterminated quoted string at or near "'abc"', cursor 8. The StringLiteral token is flagged LexError and spans to EOF. There is no cascading 'at end of input' error: 1 diagnostic.

#### testVectors [23]

**input**: "SELECT 1 /* never closed"

**expected**:

42601 'unterminated /* comment at or near "/* never closed"', cursor 10, keyed to the EOF token. The comment is an unterminated MultiLineComment in the trailing trivia of '1'. 1 diagnostic; round-trips.

#### testVectors [24]

**input**: "SELECT $a$ never closed"

**expected**: 42601 'unterminated dollar-quoted string at or near "$a$ never closed"', cursor 8.

#### testVectors [25]

**input**: "SELECT U&'d!0061t!+000061' UESCAPE '!'"

**expected**:

Accepted. Tokens are [SELECT, one merged string token, EOF]. The merged token has Text "U&'d!0061t!+000061' UESCAPE '!'" (including the inner spaces), flag Uescape with Aux '!', and ValueText 'data'.

#### testVectors [26]

**input**: "SELECT U&'wrong: +0061' UESCAPE +;"

**expected**:

[regress strings.out] FirstError = 42601 'UESCAPE must be followed by a simple string literal at or near "+"', cursor 33.

#### testVectors [27]

**input**: "SELECT U&'wrong: \\061';"

**expected**:

[regress strings.out] FirstError = 42601 'invalid Unicode escape', Hint 'Unicode escapes must be \\XXXX or \\+XXXXXX.', cursor 18 (at the backslash; no 'at or near').

#### testVectors [28]

**input**: "SELECT 123abc;"

**expected**:

[regress numerology.out] 42601 'trailing junk after numeric literal at or near "123abc"', cursor 8. The token is flagged LexError, and no further syntax error is reported at it.

#### testVectors [29]

**input**: "CREATE TABLE i_am_a_failure() USING \"\";"

**expected**: [regress] FirstError = 42601 'zero-length delimited identifier at or near """"', cursor 37.

#### testVectors [30]

**input**: "SELECT 1 AS " + 64 × 'a'

**expected**:

Accepted, FirstError = null. Diagnostics = [Notice 42622 'identifier "a{64}" will be truncated to "a{63}"', no cursor]. The alias token's ValueText is 63 × 'a'.

#### testVectors [31]

**input**: ParseOptions { NamedataLen = 16 }: "SELECT abcdefghijklmnop"

**expected**: Accepted. Notice 42622 'identifier "abcdefghijklmnop" will be truncated to "abcdefghijklmno"'.

#### testVectors [32]

**input**: "SELECT " + 32 × 'é' (U+00E9, 2 UTF-8 bytes each)

**expected**:

Accepted (é is an identifier character). Notice: the identifier of 32 × 'é' will be truncated to 31 × 'é'. That is 62 bytes, because pg_mbcliplen never splits a character. No ASCII downcasing is applied to é.

#### testVectors [33]

**input**: "CREATE GLOBAL TEMP TABLE t (a int)"

**expected**: Accepted, FirstError = null. Diagnostics = [Warning 01000 'GLOBAL is deprecated in temporary table creation', cursor 8].

#### testVectors [34]

**input**: "SELECT '😀😀' 1"

**expected**: 42601 'syntax error at or near "1"'. Diagnostic.Position (UTF-16) = 14, while CursorPosition = 13 (1-based code points).

#### testVectors [35]

**input**: "SELECT " + 5000 × '(' + "1" + 5000 × ')' parsed on a thread with a 1 MB stack

**expected**:

Accepted with no diagnostics and no StackOverflow. The large-stack fallback is transparent: the tree is identical to a parse started directly on a 256 MB thread. SqlSyntaxWalker and Traverse() visit all more than 5000 nested nodes without exceptions.

#### testVectors [36]

**input**: "SELECT " + 10000 × '(' + "1" + 10000 × ')' + "; SELECT 1"

**expected**:

[bison; confirm] FirstError = 42601 'memory exhausted at or near "("' at the 9 997th '(' (stack = 3 + k entries), cursor 10004. The rest of statement 1 is skipped as trivia of ';'. Statement 2 is parsed normally as Select(1). 1 diagnostic, linear time, round-trips.

#### testVectors [37]

**input**: "SELECT 1; SELECT " + 10000 × '(' + "1" + 10000 × ')'

**expected**:

[bison; confirm] FirstError = 42601 'memory exhausted at or near "("' at the 9 995th '(' of statement 2 (prefix [0, stmtmulti, ';', SELECT, opt_all_clause] = 5 entries), cursor 10012.

#### testVectors [38]

**input**: "SELECT " + 10000 × "NOT " + "true"

**expected**:

[bison; confirm] FirstError = 42601 'memory exhausted at or near "NOT"' at the 9 997th NOT, cursor 39992. The large-stack path is used. 1 diagnostic.

#### testVectors [39]

**input**: "SELECT 1 IN (" + 999999 × "1," + "1)"

**expected**:

Accepted. The LR depth stays constant (left-recursive list as a loop), and the large-stack path is not used. Parse time is at most 2.3 × the time for the 500 000-element version. Allocation is within the budget of about 64 B/token.

#### testVectors [40]

**input**: 1 000 000 × "SELECT 1;\n"

**expected**:

Accepted. Root.Statements.Count == 1 000 000. Time is linear (the doubling test passes) and allocation stays within budget.

#### testVectors [41]

**input**: "CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1 +; SELECT 2; END; SELECT 3;"

**expected**:

FirstError = 42601 'syntax error at or near ";"', cursor 69.
Top-level statements = [CreateFunction with body [Select(1 + MissingExpression), Select(2)], Select(3)]. The body's own ';' resyncs; no top-level END/COMMIT statement appears. 1 diagnostic.

#### testVectors [42]

**input**: "CREATE FUNCTION f( RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1; SELECT 2; END; SELECT 3;"

**expected**:

FirstError = 42601 'syntax error at or near "LANGUAGE"', cursor 32.
- The parameter list [RETURNS int] gets a silent missing ')', because LANGUAGE is an active terminator.
- The options and the BEGIN ATOMIC body [Select 1, Select 2] parse normally.
- Top level = [CreateFunction, Select(3)].
- The unmatched '(' does not swallow the rest, thanks to matched-paren resync. 1 diagnostic.

#### testVectors [43]

**input**: "SELECT 1 +"

**expected**: 42601 'syntax error at end of input', cursor 11. Tree: Binary(1 + MissingExpressionSyntax). 1 diagnostic.

#### testVectors [44]

**input**: "SELECT ((("

**expected**:

42601 'syntax error at end of input', cursor 11. Three nested parenthesized expressions, each with a silent missing ')', around a MissingExpressionSyntax. Exactly 1 diagnostic.

#### testVectors [45]

**input**: ParseTypeName("int[]") and ParseTypeName("int,")

**expected**:

1. "int[]" is accepted with root TypeNameRootSyntax.
2. "int," gives 42601 'syntax error at or near ","', cursor 4; ',' is skipped trivia on EOF.

#### testVectors [46]

**input**: ParsePlpgsqlAssignment("a.b := 1", 2)

**expected**:

Accepted. The root is PlpgsqlAssignmentRootSyntax with target a, indirection .b, a ':=' token and expression 1. Mode is PlpgsqlAssignment2. The LR count includes the MODE token (starts at 2).

#### testVectors [47]

**input**: ParseOptions { Recovery = StopAtFirstError }: "SELEC 1; SELEC 2;"

**expected**:

Exactly 1 diagnostic: 'syntax error at or near "SELEC"', cursor 1. Every token is skipped trivia of EOF (0 statements). The tree is complete, round-trips, and parse cost is O(prefix).

#### testVectors [48]

**input**: 5000 × "x;" with default MaxDiagnostics = 1000

**expected**:

FirstError = 'syntax error at or near "x"', cursor 1. Diagnostics.Length == 1001: 1000 entries plus one library 'too many errors' diagnostic with IsPostgresCompatible = false. 5000 BadStatements.

#### testVectors [49]

**input**: "SELECT 1 2 3" — structured skipped trivia

**expected**:

EOF.LeadingTrivia = [SkippedTokens('2'), Whitespace(' '), SkippedTokens('3')].
GetStructure() on the first item returns a SkippedTokensTriviaSyntax whose Tokens[0].Kind is IntegerLiteralToken. Root.ContainsSkippedText is true. 1 diagnostic, cursor 10.

#### testVectors [50]

**input**: "SELECT \"ab\"\"c\", 1 AS select"

**expected**:

Accepted.
- First target: an IdentifierToken with Text '"ab""c"', ValueText 'ab"c' and the Quoted flag.
- Alias token: Kind SelectKeyword (a reserved keyword accepted as ColLabel), ValueText 'select', IsKeyword true.

#### testVectors [51]

**input**: "SELECT\r1\r\n"

**expected**: Accepted. SELECT.Trailing = [EndOfLine '\r']; '1'.Trailing = [EndOfLine '\r\n']. Round-trips.

#### testVectors [52]

**input**: "SELECT 1\u0000" (out of domain)

**expected**:

No exception. FirstError = 22021 'invalid byte sequence for encoding "UTF8": 0x00' at Position 8, with IsPostgresCompatible = false. The tree is complete and round-trips.

#### testVectors [53]

**input**: SyntaxNodeOrToken semantics: default value, and a switch over the children of BetweenExpressionSyntax

**expected**:

1. default(SyntaxNodeOrToken) has HasValue == false, and `x is null` is true.
2. `c switch { SyntaxToken t => 1, ExpressionSyntax e => 2, SyntaxNode n => 3 }` compiles with no default arm and no warnings.
3. Iterating 10^6 children allocates 0 bytes: TryGetValue is used and nothing is boxed.

#### testVectors [54]

**input**: Concurrency: parse each regress file on 32 threads at once, and access tree.Lines concurrently

**expected**:

Every tree is identical to the single-threaded result (token kinds/spans, node kinds, diagnostics). All concurrent readers get the same LineMap instance (ReferenceEquals). No exceptions.

#### testVectors [55]

**input**: Every corpus input (regress, contrib, mutants, fuzz)

**expected**:

Validator invariants hold:
- ToFullString round-trips.
- Each raw token is referenced exactly once or skipped; each missing token is referenced once.
- Child token order increases; parents are consistent; every node has at least 1 token.
- Diagnostics are sorted by key; FirstError equals the oracle.
- Speculation re-examines at most 4n + 1000 tokens; RD depth ≤ F_max × LR depth + 64.
- No XX000 internal-error diagnostic appears.


### planChanges (20)

- Established facts / WSL:
  - libreadline-dev is now installed (readline 8.3), and pkgconf 2.5.1 is at /usr/bin/pkg-config. icu-uc and icu-i18n 78.2 resolve through it.
  - Linux PATH entries come before the /mnt/c entries.
  - Change tools/oracle/build.sh to configure with readline (drop --without-readline) and ICU through pkg-config (drop the explicit ICU_CFLAGS/ICU_LIBS). Keep the PATH sanitisation only as a defensive measure.
- Established facts: add that PostgreSQL 19 forces standard_conforming_strings ON (commit 45762084545, 2026-01-21). scan.l has no SCS or escape_string_warning code paths, so ParseOptions offers no SCS option; backslash_quote stays.
- Established facts: add that gram.y does not define YYMAXDEPTH, so the bison default of 10 000 applies. Exhausting the stack yields 'memory exhausted at or near ...' (42601), and this is the only depth limit in raw_parser.
  - Replace 'A hard nesting cap (configurable…)' with an exact LR-depth emulation (LrPush/LrMark/LrReduce) that reproduces this error.
  - The emulation also bounds RD recursion, so the large stack size can be proven sufficient.
- Syntax tree / TokenData:
  - Change the layout to {int Start, int Length, SyntaxKind Kind, TokenFlags Flags, int Aux} (16 B).
  - The _LA rewrite becomes the Lookahead flag bit, mapped to internal SyntaxKind values outside the public enum.
  - Aux holds the matching-bracket index (this replaces the separate bracket-match table), the ICONST/PARAM int value, or the UESCAPE character.
  - Add Skipped/LexError/Quoted/NeedsDecoding/Truncated/Uescape/Continued/StringForm flags.
- Syntax tree / SyntaxToken: change from (tree, index) to (SyntaxNode parent, int handle). Token.Parent becomes O(1) for node-obtained tokens. Positional APIs (FindToken, GetNextToken, tree.GetTokens) use a lazily built token→parent table.
- Syntax tree / missing and skipped tokens:
  - Missing tokens are MissingToken(Kind, Before) in a side table addressed by ~index, positioned at FullStart(Before). Their diagnostic goes on the offending current token.
  - Skipped tokens are flagged, plus a sorted skip log that is undone on Reset.
  - Each skipped token is one SkippedTokensTrivia in the leading trivia of the next present token (never trailing).
  - Trivia split rules follow Roslyn LexSyntaxTrivia: trailing trivia runs up to and including the first newline, or up to the next raw token.
- Syntax tree / node shapes:
  - Optional slots are expressed with nullability (SyntaxToken?, T?).
  - The generator emits Missing{Category}Syntax for each closed category (opt-out per category).
  - BadStatementSyntax owns real tokens.
  - The root is a closed RootSyntax with StatementListSyntax(SyntaxList<RawStatementSyntax>, EOF), where RawStatementSyntax(Statement?, Semicolon?) represents empty statements, plus TypeNameRoot, PlpgsqlExpressionRoot and PlpgsqlAssignmentRoot.
  - SyntaxNode itself is closed, so internal exhaustive switches such as the PgLocation port of exprLocation are compiler-checked.
- Source generator:
  - It owns the complete SyntaxKind enum. Inputs: TokenKinds.txt plus a vendored copy of REL_19 kwlist.h as AdditionalFiles (a test asserts byte identity), plus the [SyntaxNode] declarations.
  - Attribute arguments use string kind names, never generated symbols.
  - Attributes are internal and [Conditional].
  - Outputs: per-node files (fields, ctor with Adopt and first/last/flags, partial property bodies, SlotCount/GetSlot, Accept) and aggregate files (SyntaxKind, SyntaxFacts, keyword table, visitors).
  - Add snapshot, incrementality (tracked steps) and compile tests.
- Lexer diagnostics: replace 'published when the parser first touches that token' with the PG-time ordering key (TriggerIndex, Phase, Sequence).
  - The TokenFilter assigns lexer and filter keys in exact base_yylex event order, including the read-ahead for NOT, NULLS_P, WITH, WITHOUT, FORMAT, UIDENT and USCONST.
  - Parser diagnostics are keyed to the lookahead index, or to the last shifted token for reductions in consistent LALR states.
  - Diagnostics are stable-sorted by key. FirstError is the first Error.
  - NOTICE and WARNING diagnostics (identifier truncation 42622, GLOBAL deprecated 01000) are part of the stream.
- gram.y action checks: add a per-check Trigger policy (Lookahead or LastShifted). GrammarTools derives it from gram.output (consistent states along the goto chain).
  - Document the 7 parser_yyerror sites and their position rules. Regress shows 'UPDATE OF a ON' gives ON; 'INSERT OR INSERT ON' should give INSERT.
  - Skip checks inside nodes that ContainsMissing.
  - For every ported check, add an oracle vector '<construct><unterminated literal>'.
- Error recovery: specify the following.
  - A terminator-set stack with a 'terminator wins' rule in lists.
  - Missing-element and missing-separator insertion; EatTokenAsKind for single-token deletion.
  - Bracket-balanced SkipUntil that never consumes an outer closer.
  - Missing ';' insertion when a statement keyword follows a complete statement.
  - Statement resync replays psql's tracker (init_idents and BEGIN/CASE/END after CREATE [OR REPLACE] FUNCTION|PROCEDURE), deliberately counting only matched parentheses.
  - BEGIN ATOMIC bodies resync at their own ';' and stop at END.
  - Suppression rules 1-6, a MaxDiagnostics cap (default 1000), and a StopAtFirstError mode implemented with virtual EOF.
- Stability:
  - Replace 'parse is re-run once on a dedicated large-stack thread' with: virtual-EOF unwinding (no exceptions) on TryEnsureSufficientExecutionStack failure, then a re-run on a thread with LargeStackSize (256 MB on 64-bit, 64 MB on 32-bit, justified by a measured F_max × frame-size × 10 000 bound test).
  - Preselect the large stack when the lexer's MaxBracketDepth or prefix-operator run exceeds 200.
  - Limit concurrent large-stack parses with a semaphore. Degrade with a library diagnostic where threads are unavailable.
  - SqlSyntaxWalker hops to a large stack with a StackGuard; add an iterative Traverse() API.
- Public API:
  - SyntaxTree.Parse overloads per RawParseMode plus Parse(text, TextSpan span, ...), so script segments are parsed in place without substring copies. CursorPosition is relative to the segment start, and segments begin where psql would start sending (leading whitespace and -- comments dropped).
  - ParseOptions: NamedataLen, BackslashQuote, ClientEncodingIsClientOnly, Recovery, MaxDiagnostics, LargeStackSize.
  - Diagnostic: Id, Severity (Error/Warning/Notice), SqlState, Message, Detail, Hint, Position, CursorPosition, Span, IsPostgresCompatible, Expected.
  - SyntaxTree.FirstError.
- Oracle module (tools/oracle/pg_parse_oracle):
  - Capture NOTICE/WARNING via emit_log_hook in addition to the ERROR (message, sqlstate, detail, hint, cursorpos), with lc_messages=C.
  - lex_file also outputs yylval strings and the merged base_yylex token stream.
  - Add a YYDEBUG build variant that dumps bison stack heights per token, for LR-depth debugging.
  - Keep bench() for the PostgreSQL throughput baseline.
- Verification:
  - Add the tree validator (invariants 1-8: round-trip, single ownership of raw and missing tokens, token order, parents, ≥1 token per node, diagnostic order, speculation budget ≤ 4n, recursion ≤ F_max × LR depth).
  - Add doubling (linear-time) tests for every pathological generator.
  - GrammarTools additionally emits FIRST sets (compared against the hand-written predicates), recursive cycles (each must call EnterRecursion), right-recursive rules, consistent-state trigger policies, and YYMAXDEPTH boundary sentences per cycle × production, binary-searched against the oracle.
- Testing aid (optional): port libpq reportErrorPosition, including the display width rules, into test utilities. This allows comparing whole psql-style error blocks (ERROR/LINE/caret/HINT) against regress expected/*.out without WSL.
- Benchmarks:
  - BenchmarkDotNet with MemoryDiagnoser and custom MB/s and B/token columns.
  - Corpora: regress (whole and per statement), contrib, a pg_dump of the oracle regression DB, TPC-H, a generated 10 MB script, and pathological inputs.
  - Cases: Lex, Parse, ParseStopAtFirstError, walk/visit/trivia/ToFullString, parallel parse, cold start.
  - Record PostgreSQL raw_parser numbers; add a CI gate at ±10%.
  - Targets: lex ≥ 300 MB/s, parse+tree ≥ 60 MB/s, ≥ 1× PostgreSQL raw_parser, ≤ 64 B/token.
- Milestones:
  - M2 becomes a vertical slice: the syntax infrastructure plus generator plus diagnostics ordering plus LR accounting plus large-stack fallback, proven on SELECT <expr> with a first perf measurement, before scaling to the full grammar.
  - M3/M4 add the YYMAXDEPTH boundary suites for expressions and queries.
  - M10 adds the trigger-policy verification for all checks.
  - M11 fuzzing includes nesting boundaries, out-of-domain characters (U+0000, lone surrogates) and diagnostics-cap behaviour.
- Porting hazards section: seed it with these items.
  - YYMAXDEPTH accounting.
  - Default-reduction trigger policy.
  - The 7 parser_yyerror sites.
  - base_yylex read-ahead ordering, and the UESCAPE triple's 'at or near' text, which spans all three tokens.
  - The viable-prefix rule for syntax-error positions, including %nonassoc explicit errors.
  - WARNING and NOTICE sites.
- Non-goals to state explicitly: no node factory/With*/rewriter API (tokens are source-backed), and no incremental reparse in v1. The _limit/virtual-EOF mechanism is reserved for PL/pgSQL sub-range parsing later.
