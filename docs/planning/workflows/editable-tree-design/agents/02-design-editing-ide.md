# editable-tree-design / design:editing-ide

> Verbatim rendering of agent `aea3520e9b424ad0e` (phase: Design) from workflow run `wf_a2b954c0-e7d`.
> Raw result: [`02-design-editing-ide.json`](02-design-editing-ide.json). Review fixes from later agents are NOT applied here.

### design

# Editing, SQL generation, formatter/linter and IDE API for the editable two-layer tree

Target file: `docs/design/editing-and-ide.md`. Statements marked MUST are normative. This document builds on the plan's lexer, parser, diagnostic-ordering and PL-plugin designs, and it also fixes the properties the green layer must have, because several guarantees below (incremental equality, PostgreSQL-time diagnostic order, lexical safety) can only be proved if the green layer has them (§1.2).

Main references:
- Roslyn: `GreenNode.cs` (flags, annotation and diagnostic side tables), `InternalSyntax/SyntaxNodeCache.cs`, `SyntaxNode.cs` (GetRed, GetChildPosition, FindToken, FindTrivia, ReplaceCore family), `SyntaxNodeExtensions_Tracking.cs`, `SyntaxDiffer.cs`, `CSharp/Syntax/{SyntaxReplacer,SyntaxNodeRemover,SyntaxNormalizer,CSharpSyntaxRewriter}.cs`, `CSharp/Parser/{Blender,Blender.Reader,LexerCache}.cs`, `InternalSyntax/SyntaxToken*.cs`, and the generator's `SourceWriter.cs` (WriteRedUpdateMethod, WriteRedWithMethods, WriteRedFactory*, WriteRedRewriter).
- PostgreSQL REL_19: `scan.l` (ident_start/ident_cont lines 328-331, quotecontinue 220-235 and xqs 571-610, dolq 281-285, op_chars/self 362-364, numeric junk 382-420), `parser.c` base_yylex (the lookahead cases at 140-260), gram.y precedences (845-923), b_expr, and the name hierarchy (ColId, type_function_name, NonReservedWord, ColLabel, BareColLabel at 18019-18055), `scansup.c` downcase_identifier, `ruleutils.c` quote_identifier and the `$function$` tag rule (3156-3168), and `fe_utils/string_utils.c` appendStringLiteralDQ (485-516).

---

## 0. Guarantees

| Id | Guarantee | Established by |
|---|---|---|
| G1 | `Parse(text).Root.ToFullString() == text`. | The round-trip gate (unchanged). |
| G2 | **Generated SQL is valid.** Build a tree only through the validated factories or the `Sql` builder, then print it with `ToSql()`. The output (a) reparses with no diagnostics into a tree that `IsEquivalentTo(built, SyntaxEquivalence.Semantic)`, and (b) is accepted by PostgreSQL's raw_parser with the same `nodeToString` (locations stripped) as the reference printing. | Construction rules (§3) and property tests over the whole corpus, checked by our own parser and by the oracle (§9). |
| G3 | **Lexical safety.** `ToSql`, `NormalizeWhitespace`, the formatter and `SyntaxEditor` never emit text whose base_yylex token stream (kinds, `_LA` rewrites, UESCAPE merges, values) differs from the tree's tokens. | A separator table plus a re-lex verifier with local fix-ups (§3.6). |
| G4 | **Incremental equals full.** `old.WithChangedText(t)` is green-structurally equal to `SyntaxTree.Parse(t)`. Equality covers trivia, flags, diagnostics (anchors, phases, sequences), the PostgreSQL-time order and `FirstError`. | The algorithm (§6.2), the proof (§6.3) and a differential random-edit gate (§9). |
| G5 | **Embedded edits round-trip.** Edit an embedded PL tree and re-encode it, and the host literal decodes exactly to the new embedded text. Host text changes stay inside that literal, plus at most one separator space. They are minimal when the quoting style is kept. | The encoder (§7.3) and a single-token re-lex check on every result. |
| G6 | **Formatting preserves meaning and comments.** For the formatter and NormalizeWhitespace, `Parse(Format(x))` ≅ `Parse(x)` (Semantic), the multiset of comments is unchanged, and formatting is idempotent. | Hard constraints (§5.4) and the gates in §9. |

---

## 1. Foundations

### 1.1 Layers

| Layer | Types | Identity and lifetime |
|---|---|---|
| Text | `SourceText` (`StringText`, rope-backed `ChangedText`), `TextSpan`, `TextChange`, `TextChangeRange`, `LineMap` | immutable |
| Green (internal) | `GreenNode`, `GreenToken` (+ variants), `GreenTriviaRun`/`GreenTrivia`, `GreenList` / `GreenChunkedList`, structured trivia | position-independent and parentless; shared across trees and versions; deduplicated |
| Red (public) | `SyntaxNode` (C# 15 `closed`), typed nodes, `SyntaxToken`/`SyntaxTrivia` (structs), `[Union] SyntaxNodeOrToken`, the lists | lazy facades (parent + absolute position), cached in the red parent with `Interlocked.CompareExchange` (Roslyn `GetRed`) |
| Tree | `SyntaxTree` (root, text, options, mode, `IsParsed`, diagnostics view, incremental origin) | immutable |

**The parser's input does not change.**
- The parser still reads `TokenData[]`, 1:1 with core_yylex.
- The lexer also emits a parallel `TriviaData` gap table (start and length of each inter-token gap), so the parser never rescans gaps.
- Green tokens are created at shift time. The ordering keys `(RaiseIndex, Phase, Sequence)` are converted into token anchors at that point (§1.2, item 4).

### 1.2 Obligations of the green layer (MUST)

1. **Position independence.** No green object stores an absolute position, a token index, a tree reference or a parent.

2. **Flags** (32-bit packed: flags plus a small slot count). Inherited upward unless marked otherwise:
   - `IsNotMissing`, using Roslyn's inverted encoding;
   - `ContainsMissing`, `ContainsSkipped`, `ContainsDiagnostics`, `ContainsErrors` (Error severity only), `ContainsAnnotations`, `ContainsStructuredTrivia`;
   - `ContainsSemanticTrivia`: a UESCAPE clause attached as structured trivia;
   - `ContainsSynthesized`: some token or trivia not produced by the lexer (factory-built or edited);
   - `ContainsInvisibleText`: text after the first U+0000, which PostgreSQL never sees;
   - `HasAnnotationsDirectly` (not inherited).

3. **Extra state on the `RawStatement` green node.**
   - `PeakLrDepth`: the maximum Bison stack height during the statement, relative to its base.
   - `EndsWithPresentSemicolon`: not inherited.

4. **Diagnostics are anchored on green tokens, never on nodes.**
   ```csharp
   internal readonly record struct GreenDiagnostic(
       DiagnosticId Id, DiagnosticPhase Phase, byte Seq,        // Seq: local detection order among diagnostics on this anchor+phase
       int PositionDelta,                                       // PG position relative to the anchor's SpanStart; int.MinValue = none
       int SpanStartDelta, int SpanLength, ImmutableArray<string> Args);
   ```
   - **Choice of anchor.**
     - The anchor is the token at the diagnostic's `RaiseIndex` (the token Bison was reading, after `horizon(k)`).
     - The UESCAPE `p(j)` rule maps the components of a merge to the merged token.
     - A diagnostic on a skipped token is anchored on that token inside its `SkippedTokensTrivia` structure.
     - "At end of input" diagnostics are anchored on EOF.
   - **Storage.**
     - Diagnostics live in a `GreenTokenWithDiagnostics` variant, so there is no lookup in a conditional weak table on the hot path.
     - A token that carries diagnostics or annotations is never served from a cache.
   - **Caps.**
     - The diagnostic cap is **per RawStatement**: the first N, with nothing dropped that is keyed at or before the statement's first Error. This is a deterministic function of the statement.
     - `ParseOptions.MaxDiagnostics` and the rule "NOTICE/WARNING only if PostgreSQL would have reached it" are applied by the `SyntaxTree.Diagnostics` view, never at storage time. This keeps green statements position-independent and reusable.

5. **Annotations.** A `ConditionalWeakTable<GreenNode, SyntaxAnnotation[]>` plus flags, following Roslyn's `GreenNode.s_annotationsTable`.

6. **Caches.** These replace the plan's former "no per-token allocation" goal.
   - **Static singleton tokens.** One singleton per (kind, keyword case Upper/Lower, trivia shape) for fixed-text kinds, after Roslyn's `s_tokensWithNoTrivia`/`…SingleTrailingSpace`/`…ElasticTrivia`. The trivia shapes are none, `" "`, `"\n"`, `"\r\n"` and elastic.
   - **Per-parse token cache.** A `TextKeyedCache<GreenToken>` for identifiers, numbers and operators, keyed by token text plus trivia shape (Roslyn's `LexerCache.LookupToken`).
   - **Trivia-run cache.** Keyed by text: `" "`, `"\n"`, `"\n    "`, and so on.
   - **Node cache.** For green nodes with at most 3 slots and no diagnostics or annotations, following Roslyn's `SyntaxNodeCache`.

7. **Trivia representation.**
   - Each gap is one `GreenTriviaRun` holding its text; common runs are shared.
   - The run is itemized lazily into `GreenTrivia` items (whitespace, end of line, `--` comment, nested `/* */` comment) by the exact trivia scanner.
   - The itemized array is cached with Interlocked.
   - Structured trivia (skipped tokens, the UESCAPE clause) is always itemized.

8. **Lists.**
   - Flat green lists. Above 32 elements they precompute child offsets so `FindSlotIndexContainingOffset` is a binary search (Roslyn's `SyntaxList.WithLotsOfChildren`).
   - **The root statement list is a `GreenChunkedList`**: a B+-tree with fanout 32, with per-chunk width, offset and flag summaries. Once there are more than 256 statements, splicing, FindToken and incremental reuse cost O(log m).
   - The public `SyntaxList<T>` hides which representation is used.

### 1.3 Red types (public surface used by every use case)

```csharp
namespace PostgreSQL.Parser.Syntax;

public closed partial class SyntaxNode
{
    internal GreenNode Green { get; }   internal int Position { get; }
    public SyntaxNode? Parent { get; }
    public SyntaxTree SyntaxTree { get; }               // factory-made roots get a lazily created detached tree (IsParsed = false)
    public SyntaxKind Kind { get; }
    public TextSpan FullSpan { get; }  public TextSpan Span { get; }  public int SpanStart { get; }
    public bool IsMissing { get; }      public bool ContainsMissing { get; }   public bool ContainsSkippedText { get; }
    public bool ContainsDiagnostics { get; }  public bool ContainsErrors { get; }  public bool ContainsAnnotations { get; }
    public ChildSyntaxList ChildNodesAndTokens();
    public IEnumerable<SyntaxNode> DescendantNodes(TextSpan? span = null, Func<SyntaxNode, bool>? descendInto = null, bool descendIntoTrivia = false);
    public IEnumerable<SyntaxToken> DescendantTokens(TextSpan? span = null, bool descendIntoTrivia = false);
    public IEnumerable<SyntaxTrivia> DescendantTrivia(TextSpan? span = null, bool descendIntoTrivia = false);
    public TraversalEnumerable Traverse();                                   // iterative Enter/Exit events (deep trees)
    public SyntaxToken FindToken(int position, bool findInsideTrivia = false);
    public SyntaxTrivia FindTrivia(int position, bool findInsideTrivia = false);
    public SyntaxNode FindNode(TextSpan span, bool findInsideTrivia = false, bool getInnermostNodeForTie = false);
    public SyntaxToken GetFirstToken(bool includeZeroWidth = false, bool includeSkipped = false);
    public SyntaxToken GetLastToken(bool includeZeroWidth = false, bool includeSkipped = false);
    public SyntaxTriviaList GetLeadingTrivia();   public SyntaxTriviaList GetTrailingTrivia();
    public IEnumerable<Diagnostic> GetDiagnostics();                          // carried diagnostics of this subtree (absolute positions)
    public bool IsEquivalentTo(SyntaxNode? other, SyntaxEquivalence mode = SyntaxEquivalence.Exact);
    public bool IsIncrementallyIdenticalTo(SyntaxNode? other);              // same green instance
    public bool HasAnnotation(SyntaxAnnotation? a);   public IEnumerable<SyntaxAnnotation> GetAnnotations(string kind);
    public IEnumerable<SyntaxNodeOrToken> GetAnnotatedNodesAndTokens(string kind);
    public override string ToString();                // exact Span text (green WriteTo, iterative)
    public string ToFullString();  public void WriteTo(TextWriter w);
    public abstract void Accept(SqlSyntaxVisitor v);  public abstract TResult Accept<TResult>(SqlSyntaxVisitor<TResult> v);
}

public readonly struct SyntaxToken : IEquatable<SyntaxToken>       // (parent, green, position, index) — Roslyn layout
{
    public SyntaxKind Kind { get; }            // name slots: IdentifierToken even when spelled like a keyword
    public SyntaxKind LexicalKind { get; }     // what the lexer produced: SelectKeyword for an alias spelled "select"; == Kind otherwise
    public KeywordCategory KeywordCategory { get; }   // of LexicalKind: None/Unreserved/ColName/TypeFuncName/Reserved
    public bool IsBareLabel { get; }   public bool IsQuoted { get; }   public bool IsMissing { get; }
    public string Text { get; }  public string ValueText { get; }  public object? Value { get; }
    public StringLiteralForm StringForm { get; }   // Standard, Escape, Unicode, Dollar, Bit, Hex, National; Continued flag
    public string? DollarTag { get; }
    public SyntaxTriviaList LeadingTrivia { get; } public SyntaxTriviaList TrailingTrivia { get; }
    public UescapeClauseSyntax? UescapeClause { get; }   // semantic structured trivia of a merged U& literal
    public SyntaxToken WithLeadingTrivia(params ReadOnlySpan<SyntaxTrivia> t);  public SyntaxToken WithTrailingTrivia(...);
    public SyntaxToken WithAdditionalAnnotations(params ReadOnlySpan<SyntaxAnnotation> a);
    public SyntaxToken GetNextToken(bool includeZeroWidth = false, bool includeSkipped = false);
    public SyntaxToken GetPreviousToken(bool includeZeroWidth = false, bool includeSkipped = false);
    public bool IsEquivalentTo(SyntaxToken other, SyntaxEquivalence mode = SyntaxEquivalence.Exact);
}

[Union]   // C# 15 custom union; non-boxing pattern matching through TryGetValue
public readonly struct SyntaxNodeOrToken : IUnion, IEquatable<SyntaxNodeOrToken>
{
    public SyntaxNodeOrToken(SyntaxNode node);   public SyntaxNodeOrToken(SyntaxToken token);   // the only 1-arg ctors
    public bool HasValue { get; }  public object? Value { get; }
    public bool TryGetValue([MaybeNullWhen(false)] out SyntaxNode node);   public bool TryGetValue(out SyntaxToken token);
    public SyntaxKind Kind { get; } public TextSpan Span { get; } public TextSpan FullSpan { get; } public SyntaxNode? Parent { get; }
}
```

**Kind versus LexicalKind** [design].
- A token in a name slot (ColId, ColLabel, …) always has `Kind == IdentifierToken`, even when its text is a keyword. This is Roslyn's contextual-keyword model.
- `LexicalKind` keeps the keyword. The oracle token dump and the PostgreSQL error texts use it.
- Classifiers, renamers, formatters and linters get a uniform view: a formatter that upper-cases keywords never upper-cases a column named `action`.

### 1.4 Node declarations: metadata the editing layer needs

Node declarations stay C# partial properties read by the in-repo generator. The design adds these internal `[Conditional("PGPARSER_CODEGEN")]` attributes:

```csharp
[SyntaxNode, DeclaresObject(ObjectKind.Table, NameSlot = nameof(Name))]
public sealed partial class CreateTableStatementSyntax : StatementSyntax
{
    public partial SyntaxToken CreateKeyword { get; }
    public partial TempOptionSyntax? Persistence { get; }
    public partial SyntaxToken TableKeyword { get; }
    public partial IfNotExistsClauseSyntax? IfNotExists { get; }
    public partial QualifiedNameSyntax Name { get; }
    public partial SyntaxToken OpenParenToken { get; }
    [MinCount(0)] public partial SeparatedSyntaxList<TableElementSyntax> Elements { get; }
    public partial SyntaxToken CloseParenToken { get; }
    // …
}

[SyntaxNode]
public sealed partial class BetweenExpressionSyntax : ExpressionSyntax
{
    public partial ExpressionSyntax Expression { get; }
    [Flag("IsNegated")] public partial SyntaxToken? NotKeyword { get; }
    public partial SyntaxToken BetweenKeyword { get; }
    [TokenKinds("AsymmetricKeyword", "SymmetricKeyword")] public partial SyntaxToken? SymmetryKeyword { get; }
    [ExprSlot(ExprContext.BExpr)] public partial ExpressionSyntax LowerBound { get; }
    public partial SyntaxToken AndKeyword { get; }
    [ExprSlot(ExprContext.TrailingOperand)] public partial ExpressionSyntax UpperBound { get; }
}

[SyntaxNode] public sealed partial class AliasSyntax : SyntaxNode
{   public partial SyntaxToken? AsKeyword { get; }
    [NameSlot(NameCategory.ColLabel, WhenAbsent = nameof(AsKeyword), Otherwise = NameCategory.BareColLabel)]
    public partial SyntaxToken Name { get; } }
```

**Node-catalogue rule (MUST).** Every unit that can be inserted or removed as a whole (a clause, an option, an IF EXISTS, an alias) is a node or an optional slot that **owns its introducing keywords**. Then `RemoveNode`/`With…(null)` always produce grammatical text, for example removing `WhereClause` removes `WHERE <expr>`.

**What the generator emits per node** (Roslyn `SourceWriter` equivalents in brackets):
1. **Green class and internal green factory** [WriteGreenType/WriteGreenFactory].
   - No validation; used by the parser.
   - Goes through the node cache when it has at most 3 slots.
2. **Red members.**
   - Lazy child fields (`GetRed`/`GetRedAtZero`) and typed properties.
   - `Update(all slots)`, which returns `this` when nothing changed and copies annotations [WriteRedUpdateMethod].
   - `With{Slot}` for every slot [WriteRedWithMethods].
   - `Add{List}(params ReadOnlySpan<T>)` and nested-list helpers [WriteRedListHelperMethods].
   - `With{Flag}(bool)` for `[Flag]` slots.
   - `Accept`.
3. **SyntaxFactory overloads** [WriteRedFactory*].
   - A full, validated overload.
   - A convenience overload in which single-kind required tokens are auto-created and optional slots are defaulted.
   - A minimal overload.
   - `string` overloads for name slots, routed through `Identifier(name, slotCategory)`.
4. **Visitors.** `SqlSyntaxVisitor`, `SqlSyntaxVisitor<T>` and `SqlSyntaxRewriter.Visit{Node}` [WriteRedRewriter]. `SqlSyntaxWalker` is hand-written over `ChildNodesAndTokens`.
5. **Slot facts tables.** NameCategory, ExprContext, MinCount, TokenKinds and DeclaresObject, consumed by the `Sql` builder, `SyntaxEditor`, the classifier, completion and the outline.
6. **`FactoryRebuilder`** (test-only, under a build constant). A rewriter whose `Visit{Node}` calls the full factory with rebuilt children and tokens recreated from their values (§9).

The `closed` category bases make internal switches exhaustive. For example, `ExpressionPrecedence.Of(ExpressionSyntax e) => e switch { … }` has no default arm, so a new expression node does not compile until it has a precedence entry.

### 1.5 Equivalence

```csharp
[Flags] public enum SyntaxEquivalence
{
    Exact = 0,                         // kinds, structure, token text, trivia
    IgnoreTrivia = 1,
    IgnoreKeywordCase = 2,             // keyword tokens compared by kind
    IgnoreIdentifierSpelling = 4,      // names compared by ValueText ("foo" ≡ foo; "Foo" ≢ foo)
    IgnoreLiteralSpelling = 8,         // literals compared by decoded value: 'a' ≡ $$a$$ ≡ E'a' ≡ U&'\0061'; 1_000 ≡ 1000 ≡ 0x3E8 (int value)
    Semantic = IgnoreTrivia | IgnoreKeywordCase | IgnoreIdentifierSpelling | IgnoreLiteralSpelling,
}
```

- Parentheses are structure (`ParenthesizedExpressionSyntax`) in every mode.
- Numeric FCONST literals compare by text in all modes, because PostgreSQL keeps their text (`1.50` ≢ `1.5`).
- Comparison is iterative and skips subtrees whose green instances are identical.

---

## 2. Text, positions and LSP mapping

```csharp
namespace PostgreSQL.Parser.Text;

public abstract class SourceText
{
    public static SourceText From(string text);   public static SourceText From(TextReader reader, int lengthHint = -1);
    public abstract int Length { get; }   public abstract char this[int position] { get; }
    public abstract void CopyTo(int sourceIndex, Span<char> destination);
    public string ToString(TextSpan span);
    public TextLineCollection Lines { get; }                 // lazy; line breaks are exactly \r\n, \r, \n
    public int FirstNulPosition { get; }                     // −1 if none; PostgreSQL's C-string boundary
    public virtual SourceText WithChanges(params ReadOnlySpan<TextChange> changes);   // ChangedText: rope + change chain
    public virtual IReadOnlyList<TextChangeRange> GetChangeRanges(SourceText oldText); // cheap when derived via WithChanges
    public bool ContentEquals(SourceText other);
}
public readonly record struct TextChange(TextSpan Span, string NewText);
public readonly record struct TextChangeRange(TextSpan Span, int NewLength) { public static TextChangeRange Collapse(IEnumerable<TextChangeRange> r); }

public enum PositionEncoding { Utf16, Utf8, Utf32 }          // LSP 3.17 positionEncoding
public readonly record struct LinePosition(int Line, int Character);
public static class PositionMapping
{
    extension(SourceText text)
    {
        public LinePosition GetLinePosition(int offset, PositionEncoding enc = PositionEncoding.Utf16);
        public int GetOffset(LinePosition p, PositionEncoding enc = PositionEncoding.Utf16);   // LSP clamping rules
        public int GetPgCursorPosition(int offset, int segmentStart = 0);          // 1-based code points; 0 = none
        public int GetOffsetFromPgCursorPosition(int cursor, int segmentStart = 0); // inverse; clamps to segment end
    }
}
```

**Line terminators.**
- Only `\r\n`, `\r` and `\n` end a line. These are LSP's terminators and the only newlines PostgreSQL's lexer knows.
- Roslyn's `SourceText` additionally breaks on U+2028, U+2029 and U+0085; we deliberately do not.
- `\r\n` is one break.

**LSP clamping.**
- `Character` beyond the end of the line clamps to the line end, as the LSP specification requires.
- A UTF-16 position inside a surrogate pair clamps to the start of the pair.
- UTF-8 and UTF-32 columns are computed per line in O(line length).

**Line map.**
- `ChangedText` updates the line-start array incrementally.
- Lines before the change are copied, lines inside it are recomputed, and lines after it are shifted with a vectorized add.

**PostgreSQL cursor positions.**
- A position is `1 + code points` in the **sent buffer**, counted from the start of the segment.
- In raw mode the buffer is the whole text.
- In script mode it is the psql-transformed segment buffer. `ScriptSegment.MapToDocument(int sentOffset)` handles transformed segments through the plan's offset map.
- Without surrogates the conversion is `offset − segmentStart + 1`.
- Otherwise it uses a per-4K-block surrogate prefix count, so it is O(1) per call after an O(n) build.

**Mapping errors reported by a live server.**
- A server ERROR `position` (1-based characters in the sent query) maps back through `GetOffsetFromPgCursorPosition` and the segment map.
- A PL/pgSQL `internal_position`/`internal_query` maps through the embedded document of the routine body (§7.2).

---

## 3. SQL generation

### 3.1 Trivia and fixed tokens

```csharp
public static partial class SyntaxFactory
{
    public static SyntaxTrivia Space { get; }  public static SyntaxTrivia LineFeed { get; }  public static SyntaxTrivia CarriageReturnLineFeed { get; }
    public static SyntaxTrivia ElasticSpace { get; }  public static SyntaxTrivia ElasticLineFeed { get; }  public static SyntaxTrivia ElasticMarker { get; }
    public static SyntaxTrivia Whitespace(string text, bool elastic = false);      // [ \t\f\v]+ only
    public static SyntaxTrivia EndOfLine(string text = "\n", bool elastic = false); // \n | \r | \r\n
    public static SyntaxTrivia LineComment(string text);     // "--…", no \r or \n
    public static SyntaxTrivia BlockComment(string text);    // balanced nested /* */ per scan.l xc rules
    public static SyntaxTriviaList TriviaList(params ReadOnlySpan<SyntaxTrivia> trivia);

    public static SyntaxToken Token(SyntaxKind kind);        // elastic markers; keyword text in DefaultKeywordCase (Upper)
    public static SyntaxToken Token(SyntaxTriviaList leading, SyntaxKind kind, SyntaxTriviaList trailing);
    public static SyntaxToken Keyword(SyntaxKind kind, KeywordCase @case);
    public static SyntaxToken MissingToken(SyntaxKind kind);
}
```

- Factory tokens carry zero-width **elastic markers**, as in Roslyn. `ToFullString()` stays exact and therefore unformatted.
- `ToSql()` and `NormalizeWhitespace()` resolve elastic trivia (§3.6).
- `ToString()` is never "helpfully" formatted. The invariant `ToString().Length == Span.Length` matters to the IDE.

### 3.2 Identifiers: quoting exactly when PostgreSQL requires it

```csharp
public enum NameCategory { ColId, TypeFunctionName, NonReservedWord, ColLabel, BareColLabel, RoleSpec }
public enum QuotingPolicy { Minimal, PostgresCompatible, Always }
public enum NameLengthPolicy { Throw, Truncate, Allow }

public static partial class SyntaxFactory
{
    public static SyntaxToken Identifier(string name, NameCategory category = NameCategory.ColId,
                                         QuotingPolicy policy = QuotingPolicy.Minimal, NameLengthPolicy length = NameLengthPolicy.Throw);
    public static SyntaxToken QuotedIdentifier(string name);          // always "…" with "" doubling
    public static SyntaxToken IdentifierToken(string text);           // raw: must lex as exactly one IDENT; else ArgumentException
}
```

Keyword categories accepted by each name category (gram.y lines 18019-18055):

| NameCategory | Accepts unquoted | Typical slots |
|---|---|---|
| ColId | IDENT, unreserved, col_name | table, column and schema names; the first part of qualified names; CTE names |
| TypeFunctionName | IDENT, unreserved, type_func_name | function names, param_name |
| NonReservedWord | IDENT, unreserved, col_name, type_func_name | role names, options |
| ColLabel | everything (also reserved) | `AS` labels, attr_name (the 2nd and later parts of qualified names) |
| BareColLabel | IDENT and keywords marked BARE_LABEL | an alias without `AS` |
| RoleSpec | NonReservedWord, minus the values `public`/`none` | role specs |

For RoleSpec, `"none"` throws. `"public"` cannot be quoted away (gram.y compares the dequoted value), so the factory throws and points the caller to the `PUBLIC` pseudo-role node.

```text
NeedsQuotes(name, category, policy):
  name == ""                                       → ArgumentException (zero-length delimited identifier)
  name contains U+0000 or a lone surrogate         → ArgumentException
  Utf8Bytes(name) ≥ NamedataLen (64)               → per NameLengthPolicy (default Throw: PG would truncate and
                                                     emit NOTICE 42622, so the name would not denote the requested object)
  policy == Always                                 → quote
  plain := IsStart(name[0]) && name[1..].All(IsCont)
     Minimal:            IsStart = [a-z_] or ≥ U+0080;  IsCont = IsStart or [0-9$]
                         (scan.l ident_start/ident_cont; downcase_identifier leaves high-bit chars alone for UTF-8)
     PostgresCompatible: IsStart = [a-z_];  IsCont = [a-z0-9_]   (ruleutils quote_identifier)
  !plain                                           → quote
  kw := KeywordLookup(name)                        // ASCII-only fold, 2..17 chars
  kw == None                                       → no quote
  policy == PostgresCompatible                     → quote iff kw.Category != Unreserved
  Minimal                                          → quote iff !category.Accepts(kw)
Quote(name) = '"' + name.Replace("\"", "\"\"") + '"'
```

**Filter hazards** cannot be decided per token. An identifier's lexical class can change because of its *neighbour*:
- `WITH ordinality AS (…)` becomes WITH_LA, because ORDINALITY is unreserved.
- `SELECT nulls first` becomes NULLS_LA.
- `SELECT format json` becomes FORMAT_LA.
- `SELECT without time` becomes WITHOUT_LA.
- `NOT between` (BETWEEN is a col_name keyword, so it is a legal ColId) becomes NOT_LA.
- An alias `uescape` right after a U& literal is taken as the start of a UESCAPE clause.

These are repaired at print time by the verifier (§3.6), which quotes the name involved. The `Sql` builder also avoids them up front where it knows the context (CTE names after `WITH`).

### 3.3 Literals, parameters, operators

```csharp
public enum StringLiteralStyle { Standard, Escape, Dollar, AsciiOnly, Auto }
public static partial class SyntaxFactory
{
    public static SyntaxToken StringLiteral(string value, StringLiteralStyle style = StringLiteralStyle.Standard, string? dollarTag = null);
    public static SyntaxToken StringLiteralToken(string text);        // raw: must lex as exactly one SCONST/USCONST; Value decoded
    public static SyntaxToken BitStringLiteral(string bits);          // [01]*
    public static SyntaxToken HexStringLiteral(string hexDigits);     // [0-9A-Fa-f]*
    public static SyntaxToken IntegerLiteral(long value, IntegerLiteralStyle style = IntegerLiteralStyle.Decimal, bool groupDigits = false);
    public static SyntaxToken NumericLiteral(decimal value);  public static SyntaxToken NumericLiteral(string text);   // validated single FCONST/ICONST
    public static SyntaxToken Parameter(int number);                   // $n, n ≥ 1
    public static SyntaxToken Operator(string symbol);                 // validated (below)
    public static string ChooseDollarTag(ReadOnlySpan<char> body, string? preferred = null, string contextTag = "body");
}
```

**String literals.** PostgreSQL 19 forces `standard_conforming_strings`, and no string value can contain U+0000. So a **Standard** literal (`'…'`, with `'` doubled) represents every value, and **E'' is never required**.

| Style | Encoding |
|---|---|
| Standard | `'` + value with `'` → `''` + `'` |
| Escape | `\` → `\\`. `'` → `''`, **never `\'`**, because `backslash_quote` may be off. `\b \f \n \r \t` for those characters. Other C0 characters and DEL → `\xHH`, **always two digits**, so a following hex digit cannot extend the escape. Everything else is literal. |
| AsciiOnly | `U&'…'` with `\XXXX` and `\+XXXXXX` for non-ASCII. Valid because SCS is forced on. |
| Dollar | `$t$` + value + `$t$`, using the tag rule below. |
| Auto | **Dollar** if the value contains a newline and at least one `'` (code-like); else **Escape** if it contains a control character other than TAB, LF or CR; else **Standard**. |

**Dollar-quote validity (exact).**
- With D = `$tag$`, the body B is valid iff B does not contain D and B does not end with `$tag`.
- D's only border is `$`, so these are the only ways the lexer's xdolq rules (dolqdelim/dolqfailed and the yyless(yyleng−1) path) can close early.
- For the empty tag this reads "no `$$` and no trailing `$`".

**Fresh tags** (`ChooseDollarTag`) use the stricter pg_dump/ruleutils rule: accept `t` iff B does not contain `$` + t.
- Candidates in order: `preferred`; `""` (only when B has no `$`); `contextTag` (`function`, `procedure`, `do` or `body`); then contextTag + `x`, `xx`, …
- This reproduces pg_get_functiondef's `$function$`/`$functionx$` naming.
- Tags match `dolq_start dolq_cont*` (no leading digit, so no clash with `$n`).

**Numbers.**
- `IntegerLiteral` gives ICONST when the value fits in int32. Otherwise it gives a NumericLiteralToken, which is what the lexer itself does.
- Hex, octal and binary styles and `_` grouping (PostgreSQL 16+) are formatting options.
- Negative values are not tokens. `Sql.Lit(-5)` builds a prefix minus applied to 5.
- `double` uses shortest round-trip text. NaN and ±Infinity become `'NaN'::double precision`, a cast expression, through `Sql.Lit`.

**Operators.** `Operator(symbol)` enforces the CREATE OPERATOR naming rules and then verifies the symbol lexes as exactly one operator token with that text. The rules:
- characters only from op_chars;
- length below NAMEDATALEN bytes;
- no `--` or `/*` inside;
- a multi-character name may end in `+` or `-` only if it also contains one of ``~ ! @ # % ^ & | ` ?``.

`=-` therefore throws. Schema-qualified operators use the `OPERATOR(schema.op)` node, via `Sql.Operator("pg_catalog", "+")`.

### 3.4 Generated node factories (exact tier)

The exact tier **validates** but never rewrites:
- token kinds against `[TokenKinds]` or the inferred kind;
- non-null required nodes;
- the node types of slots;
- `[MinCount]`;
- separator count = elements − 1 (SQL has no trailing separators);
- and, for name slots, `NameCategory.Accepts(token)`: an unquoted `select` in a ColId slot throws.

```csharp
public static BetweenExpressionSyntax BetweenExpression(ExpressionSyntax expression, SyntaxToken? notKeyword, SyntaxToken betweenKeyword,
    SyntaxToken? symmetryKeyword, ExpressionSyntax lowerBound, SyntaxToken andKeyword, ExpressionSyntax upperBound);   // full
public static BetweenExpressionSyntax BetweenExpression(ExpressionSyntax expression, ExpressionSyntax lowerBound, ExpressionSyntax upperBound,
    bool negated = false, SyntaxKind symmetry = SyntaxKind.None);                                                    // convenience
```

### 3.5 The `Sql` builder (ergonomic tier with validity by construction)

```csharp
namespace PostgreSQL.Parser.Building;
public static partial class Sql
{
    public static QualifiedNameSyntax Name(params ReadOnlySpan<string> parts);   // part 0: ColId, parts 1..: ColLabel (attr_name)
    public static ColumnReferenceSyntax Col(params ReadOnlySpan<string> parts);
    public static TableReferenceSyntax Table(params ReadOnlySpan<string> parts);
    public static TypeNameSyntax Type(string name, params ReadOnlySpan<int> typmods);   // "numeric",10,2 → NUMERIC(10,2) (SQL-standard forms recognized)
    public static ExpressionSyntax Lit(string? v);  Lit(long v);  Lit(decimal v);  Lit(double v);  Lit(bool v);  Lit(ReadOnlySpan<byte> bytea);
    public static ExpressionSyntax Null { get; }    public static ExpressionSyntax Param(int n);
    public static ExpressionSyntax Binary(ExpressionSyntax left, string op, ExpressionSyntax right);
    public static ExpressionSyntax And(params ReadOnlySpan<ExpressionSyntax> xs);  Or(...);  Not(ExpressionSyntax x);
    public static ExpressionSyntax Call(string function, params ReadOnlySpan<ExpressionSyntax> args);
    public static ExpressionSyntax Cast(ExpressionSyntax x, TypeNameSyntax t, CastStyle style = CastStyle.DoubleColon);
    public static SelectBuilder Select(params ReadOnlySpan<SelectItem> items);
    public static InsertBuilder InsertInto(TableReferenceSyntax table, params ReadOnlySpan<string> columns);
    public static UpdateBuilder Update(TableReferenceSyntax table);   public static DeleteBuilder DeleteFrom(TableReferenceSyntax table);
    public static WithBuilder With(string cteName, SelectStatementSyntax query);   // CTE name quoted if it would become WITH_LA (ordinality, time)
}
public static class SqlExpressionExtensions
{
    extension(ExpressionSyntax e)
    {
        public ExpressionSyntax Eq(ExpressionSyntax o);  Ne(…); Lt(…); Le(…); Gt(…); Ge(…);
        public ExpressionSyntax IsNull();  IsNotNull();  In(params ReadOnlySpan<ExpressionSyntax> xs);  Between(ExpressionSyntax lo, ExpressionSyntax hi);
        public ExpressionSyntax Like(ExpressionSyntax pattern, ExpressionSyntax? escape = null);
        public SelectItem As(string alias);                // always emits AS (avoids bare-label continuation hazards)
    }
}
// Opt-in: namespace PostgreSQL.Parser.Building.Operators — C# 14 extension operators + - * / % < <= > >= & | ! on ExpressionSyntax.
// == and != are never overloaded (reference equality of nodes must stay intact).

var q = Sql.Select(Sql.Col("u", "id"), Sql.Col("u", "name").As("n"))
           .From(Sql.Table("public", "users").As("u"))
           .Where(Sql.Col("u", "age").Ge(Sql.Param(1)).And(Sql.Col("u", "deleted").IsNull()))
           .OrderBy(Sql.Col("n").Asc().NullsLast()).Limit(10);
string text = q.ToSql(SqlFormattingOptions.Compact);
```

**Precedence-aware parenthesization.** The table mirrors gram.y 845-915, from low to high:

| Level | Operators |
|---|---|
| 1 | OR (left) |
| 2 | AND (left) |
| 3 | NOT (right, prefix) |
| 4 | IS, ISNULL, NOTNULL (nonassoc) |
| 5 | `< > = <= >= <> !=` (nonassoc) |
| 6 | BETWEEN, IN, LIKE, ILIKE, SIMILAR, NOT_LA (nonassoc) |
| 7 | ESCAPE |
| 8 | Op, OPERATOR() (left; also prefix qual_Op) |
| 9 | `+ -` |
| 10 | `* / %` |
| 11 | `^` |
| 12 | AT (TIME ZONE, LOCAL) |
| 13 | COLLATE |
| 14 | UMINUS (right) |
| 15 | `[ ]` |
| 16 | `( )` |
| 17 | TYPECAST |
| 18 | `.` |
| top | primary (c_expr) |

`Parenthesizer` inserts a `ParenthesizedExpressionSyntax` iff `NeedsParens(child, parentForm, role)`. Here `c = prec(child)`, `p = prec(parentForm)`, and primary = ∞:

| Role | Needs parentheses when |
|---|---|
| left operand of infix p | c < p ∨ (c = p ∧ assoc(p) ≠ Left) |
| right operand of infix p | c < p ∨ (c = p ∧ assoc(p) ≠ Right) |
| operand of prefix p (NOT, unary ±, prefix Op) | c < p |
| operand of a fixed-tail postfix form p (IS NULL/TRUE/…, ISNULL, NOTNULL, COLLATE, `::`, IS JSON, IS NORMALIZED) | c < p |
| trailing operand of form p (BETWEEN upper bound, LIKE pattern, AT TIME ZONE zone, IS DISTINCT FROM rhs) | c < p ∨ (c = p ∧ nonassoc(p)) |
| `ExprContext.BExpr` slot (BETWEEN lower bound, …) | additionally, if the child is not b_expr-representable: AND/OR/NOT, IS NULL-family, ISNULL/NOTNULL, LIKE/ILIKE/SIMILAR, BETWEEN, IN, ANY/ALL, AT, COLLATE, IS JSON, OVERLAPS |
| `ExprContext.CExpr` slot (indirection base, `(x).field`) | !IsPrimary(child) |

These rules reproduce the plan's established cases:
- `x IS NULL IS NULL` is legal (fixed tail).
- `a<b<c` gets parentheses.
- `-2 ^ 2` is `(-2)^2`, so `-(a^b)` gets parentheses.
- `@ a + b` is `@ (a+b)`, so `(@ a) + b` gets parentheses.

The same rule covers set operations (UNION/EXCEPT < INTERSECT). A set-operation operand that has ORDER BY, LIMIT, FOR or WITH is always parenthesized. Joins are left-associative, so a right-nested join gets parentheses.

### 3.6 Printing: `ToFullString` versus `ToSql`, and lexer-verified separators

- `ToFullString()` / `WriteTo` is the exact text of the tree.
- `ToSql(SqlFormattingOptions? o = null)` does three things:
  1. It runs the formatter over **elastic** trivia only. `NormalizeWhitespace` instead rewrites all trivia.
  2. It applies the static separator table.
  3. It **verifies**: it re-lexes the output with the real lexer and filter and compares filtered kinds, values and merges with the tree's tokens.
- Verification visits only regions where `ContainsSynthesized` is set, plus a window of two tokens on each side. So it is O(edited) for large parsed trees and O(n) for fully generated ones.

`NeedsSeparator(left, right)` is total, conservative and tested exhaustively over all token-kind pairs × representative texts. A space is needed when:
1. left is word-like (identifier, keyword, number, parameter, or ends in `[A-Za-z0-9_$]` / ≥ U+0080) **and** right starts with a word character or `$` (this covers `x$1`, `AS$$…$$`, `1abc` junk and `1e5`);
2. left is word-like with text ∈ {e, E, b, B, x, X, n, N} and right starts with `'` (E'', B'', X'', N'' prefixes), or left ∈ {u, U} and right starts with `&` (U& forms);
3. left ends in an op_char and right starts with an op_char (`--` and `/*` comments, `<>` merging, `@-` versus `@ -`);
4. any of the pairs (`:`,`:`), (`:`,`=`), (`=`,`>`), (`.`,`.`), (`.`, digit), (number, `.`);
5. left ends in `'` and right starts with `'` (a doubled quote). This separator **must not contain a newline** (quote continuation).

Any mismatch the verifier still finds is fixed locally:
- a **filter or `_LA` mismatch** quotes the nearest name token in the window (always possible, because a quoted identifier is a plain IDENT for the filter);
- otherwise a single space is inserted at the boundary, and the region is re-lexed.

A mismatch that remains after a fix means a bug: `InvalidOperationException` carrying the mismatch.

`ToSql` on a tree with missing tokens throws unless `allowIncomplete: true` is passed.

### 3.7 Validity strategy (G2)

1. **Tokens are lexically self-consistent by construction.** Every token factory guarantees that `Lex(token.Text)` yields exactly that token, with the same kind, value and form.
2. **Structure is valid by construction.** The exact tier enforces kinds, slot types, NameCategory and counts. The builder adds precedence, b_expr/c_expr contexts, `AS` aliases and filter-aware names.
3. **Adjacency is valid by verification** (§3.6).
4. **On-demand checks:** `SyntaxNode.VerifyRoundTrip(SyntaxEquivalence mode = Semantic)` → `RoundTripResult`.
   - It prints and reparses with the entry point for the node's category: statement → `Parse`; type name → `ParseTypeName` (RAW_PARSE_TYPE_NAME); expression → the library-only `ParseExpression`, an a_expr-then-EOF entry of the RD parser.
   - It then compares the result with the requested equivalence.
5. **Corpus property tests** (§9) cover decompose → rebuild → print → reparse → IsEquivalentTo. The **oracle** guards against common-mode errors in which our parser and our printer share a misconception.

---

## 4. Refactoring and rewriting

### 4.1 With*, Update, Add* and flags

All are generated (§1.4).
- `Update` returns `this` when every slot is reference-equal, so the green tree is shared.
- `Update` copies annotations, as Roslyn's `WriteRedUpdateMethod` does.
- The result is a detached red root; positions start at 0.

### 4.2 Tree-wide operations (C# 14 extension members)

```csharp
public static class SyntaxEditing
{
    extension<TRoot>(TRoot root) where TRoot : SyntaxNode
    {
        public TRoot ReplaceNode(SyntaxNode oldNode, SyntaxNode newNode);
        public TRoot ReplaceNode(SyntaxNode oldNodeInList, IEnumerable<SyntaxNode> newNodes);
        public TRoot ReplaceNodes<TNode>(IEnumerable<TNode> nodes, Func<TNode, TNode, SyntaxNode> computeReplacement) where TNode : SyntaxNode;
        public TRoot ReplaceToken(SyntaxToken oldToken, SyntaxToken newToken);
        public TRoot ReplaceToken(SyntaxToken tokenInList, IEnumerable<SyntaxToken> newTokens);
        public TRoot ReplaceTokens(IEnumerable<SyntaxToken> tokens, Func<SyntaxToken, SyntaxToken, SyntaxToken> computeReplacement);
        public TRoot ReplaceTrivia(SyntaxTrivia oldTrivia, SyntaxTrivia newTrivia);
        public TRoot ReplaceTrivia(IEnumerable<SyntaxTrivia> trivia, Func<SyntaxTrivia, SyntaxTrivia, SyntaxTrivia> computeReplacement);
        public TRoot ReplaceSyntax(IEnumerable<SyntaxNode>? nodes, Func<SyntaxNode, SyntaxNode, SyntaxNode>? n,
                                   IEnumerable<SyntaxToken>? tokens, Func<SyntaxToken, SyntaxToken, SyntaxToken>? t,
                                   IEnumerable<SyntaxTrivia>? trivia, Func<SyntaxTrivia, SyntaxTrivia, SyntaxTrivia>? tr);
        public TRoot InsertNodesBefore(SyntaxNode nodeInList, IEnumerable<SyntaxNode> newNodes);
        public TRoot InsertNodesAfter(SyntaxNode nodeInList, IEnumerable<SyntaxNode> newNodes);
        public TRoot InsertTokensBefore(SyntaxToken tokenInList, IEnumerable<SyntaxToken> newTokens);  // and …After
        public TRoot InsertTriviaBefore(SyntaxTrivia triviaInList, IEnumerable<SyntaxTrivia> newTrivia); // and …After
        public TRoot? RemoveNode(SyntaxNode node, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
        public TRoot? RemoveNodes(IEnumerable<SyntaxNode> nodes, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
        public bool TryRemoveNode(SyntaxNode node, SyntaxRemoveOptions options, [NotNullWhen(true)] out TRoot? result);
        public TRoot NormalizeWhitespace(SqlFormattingOptions? options = null);
        public TRoot WithAdditionalAnnotations(params ReadOnlySpan<SyntaxAnnotation> a);  public TRoot WithoutAnnotations(string kind);
        public TRoot WithLeadingTrivia(params ReadOnlySpan<SyntaxTrivia> t);  public TRoot WithTrailingTrivia(...);  public TRoot WithoutTrivia();
        public TRoot TrackNodes(IEnumerable<SyntaxNode> nodes);
        public TNode? GetCurrentNode<TNode>(TNode original) where TNode : SyntaxNode;   public IEnumerable<TNode> GetCurrentNodes<TNode>(TNode original);
    }
}

[Flags] public enum SyntaxRemoveOptions
{ KeepNoTrivia = 0, KeepLeadingTrivia = 1, KeepTrailingTrivia = 2, KeepExteriorTrivia = 3, KeepEndOfLine = 0x10, AddElasticMarker = 0x20,
  KeepComments = 0x40 /* SQL: keep comment trivia (plus the EOL ending a -- comment) from the removed span */ }
```

**Semantics** follow Roslyn's `SyntaxReplacer` and `SyntaxNodeRemover`:
- A replacer visits only nodes whose full span intersects a target.
- Separated lists remove the adjacent separator using `CommonSyntaxNodeRemover.GetSeparatorInfo`: the following `,` normally, or the preceding one for the last element.
- Residual trivia moves to the next token.
- Inserting into a separated list creates elastic `,` separators.

**SQL-specific rules:**
- Removing a node from an **optional slot** sets the slot to null. Its owned keywords go with it, by the catalogue rule.
- Removing it from a **required slot** throws `InvalidOperationException`, as Roslyn does.
- Removing the last element of a `[MinCount(1)]` list throws `InvalidOperationException("… non-empty list 'Rows' of 'ValuesClauseSyntax'")`. `TryRemoveNode` returns false instead.
- Removing a `RawStatementSyntax` removes its `;`.
- `KeepComments` exists because SQL files often carry `--` documentation that must survive the deletion of the code it sits on.

### 4.3 The rewriter and the editor

`SqlSyntaxRewriter : SqlSyntaxVisitor<SyntaxNode?>` is generated. Each `Visit{Node}` calls `Update` with the visited slots.
- `VisitToken(SyntaxToken?)` returns the token unchanged unless trivia visiting is on.
- `VisitList` handles plain lists and separated lists, keeping separators and throwing on a dropped required element. This follows `CSharpSyntaxRewriter.VisitList`.
- Recursion uses the plan's StackGuard hop. Past a depth threshold, `Visit` continues on the large-stack thread, so callbacks may run on another thread (documented).

```csharp
public sealed class SyntaxEditor                      // batch edits against an original root (TrackNodes underneath)
{
    public SyntaxEditor(SyntaxNode originalRoot);
    public void ReplaceNode(SyntaxNode node, SyntaxNode replacement);
    public void ReplaceNode(SyntaxNode node, Func<SyntaxNode, SyntaxNode> computeReplacement);  // receives the current version
    public void InsertBefore(SyntaxNode node, params ReadOnlySpan<SyntaxNode> nodes);  public void InsertAfter(...);
    public void RemoveNode(SyntaxNode node, SyntaxRemoveOptions options = SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepComments);
    public SyntaxNode GetChangedRoot(bool ensureLexicalSafety = true);   // runs the §3.6 verifier over synthesized regions
}
```

### 4.4 Annotations and tracking

- `SyntaxAnnotation(kind?, data?)` uses reference equality, as in Roslyn.
- Well-known annotations:
  - `SyntaxAnnotation.Elastic`;
  - `Formatter.Annotation` (format this region);
  - `SyntaxAnnotations.DoNotFormat`;
  - `RenameAnnotation`;
  - the tracking `Id` annotation (`TrackNodes`/`GetCurrentNode`, implemented exactly like `SyntaxNodeExtensions_Tracking.cs`).
- Annotations survive `With*`/`Update`/rewrites.
- Annotations do **not** survive incremental reparse. Annotated statements are never reused (Roslyn's Blender rule), so clients cannot come to depend on that.

### 4.5 `GetChanges` and `GetChangedSpans`

```csharp
public ImmutableArray<TextChange> SyntaxTree.GetChanges(SyntaxTree oldTree);          // apply to old text ⇒ new text
public ImmutableArray<TextChangeRange> SyntaxTree.GetChangedSpans(SyntaxTree oldTree);  // spans in the new text
```

The algorithm walks both green trees in parallel, with positions:
- Reference-equal green nodes are skipped. Edited trees share almost everything, so the cost is O(changed region × depth).
- Nodes with the same kind and slot count are compared slot by slot.
- List children are aligned by green identity. A bounded Myers diff handles inserted, deleted and reordered statements, columns and options.
- The fallback is a token-level `(kind, text)` diff within a budget, then a single replacement of the differing middle.
- Changes are merged and trimmed to their common character prefix and suffix, so a one-letter rename yields a one-character edit.

The output is sorted and non-overlapping. Applying it to the old text always yields the new text; that is a gate.

### 4.6 Diagnostics on edited trees

- `SyntaxTree.IsParsed` is true only for trees from `Parse` or `WithChangedText`.
- Edited trees (`WithRoot`, `SyntaxTree.Create`, factory trees) report their *carried* diagnostics from untouched tokens, with positions recomputed from the anchors.
- `FirstError` is promised to be PostgreSQL-compatible only when `IsParsed` is true.
- `tree.Reparse()` produces an authoritative tree.

---

## 5. Foundations for formatters and linters

### 5.1 Trivia API and comment preservation

```csharp
public readonly struct SyntaxTrivia : IEquatable<SyntaxTrivia>
{
    public SyntaxKind Kind { get; }   // WhitespaceTrivia, EndOfLineTrivia, SingleLineCommentTrivia, MultiLineCommentTrivia,
                                      // SkippedTokensTrivia, UescapeClauseTrivia (semantic), InvisibleTextTrivia (after U+0000)
    public SyntaxToken Token { get; }  public TextSpan Span { get; }  public TextSpan FullSpan { get; }
    public bool IsComment { get; }  public bool IsElastic { get; }  public bool IsSemantic { get; }  public bool HasStructure { get; }
    public SyntaxNode? GetStructure();
    public ReadOnlySpan<char> GetCommentContent();     // without --, /*, */; nested comments returned verbatim
}
```

- **The leading/trailing split.** Trailing trivia runs from the token's end through the first EndOfLine, or stops before the next token. Leading trivia is the rest, including skipped tokens.
- **The split is fixed** because the incremental proof relies on it (§6.3).
- **Semantic trivia** (the UESCAPE clause) must never be dropped, moved or reflowed. The formatter, the remover and compact printing treat it as part of its token.
- **Comments inside multi-segment string continuations** (`'a' -- c⏎ 'b'`) belong to the token text. `SyntaxToken.GetStringSegments()` exposes the segments and their gaps to lint rules.

### 5.2 Token classification

- `SyntaxFacts` provides: `GetKeywordCategory`, `IsBareLabel`, `IsKeyword`, `IsReservedFor(kind, NameCategory)`, `IsOperator`, `IsLiteral`, `IsPunctuation`, `GetText(kind)`, `TryGetMatchingTokenKind`.
- The token flags `IsQuoted` and `StringForm` complete the picture.
- In name slots, `Kind == IdentifierToken` and `LexicalKind` holds the keyword (§1.3).

### 5.3 Walkers and traversal

- `SqlSyntaxWalker(SyntaxWalkerDepth Node | Token | Trivia | StructuredTrivia)` runs on the StackGuard hop.
- The iterative `Traverse()` yields Enter/Exit events.
- `Descendant*` methods take span filters, and green-level flags prune them: `ContainsDiagnostics`, `ContainsAnnotations`, `ContainsSkipped`.

### 5.4 The formatter engine

```csharp
public sealed record SqlFormattingOptions
{
    public static SqlFormattingOptions Default { get; } = new();
    public static SqlFormattingOptions PostgresDocs { get; }   // upper-case keywords, 4-space indent, one clause per line
    public static SqlFormattingOptions RuleUtils { get; }      // pg_get_viewdef(pretty) layout: right-aligned clause keywords
    public static SqlFormattingOptions Compact { get; }        // one line, separators only where NeedsSeparator
    public string Indentation { get; init; } = "    ";   public string EndOfLine { get; init; } = "\n";
    public KeywordCase KeywordCase { get; init; } = KeywordCase.Upper;      // Upper | Lower | Preserve (keyword tokens only)
    public IdentifierCase IdentifierCase { get; init; } = IdentifierCase.Preserve;   // Lower applies to unquoted identifiers only
    public CommaStyle CommaStyle { get; init; } = CommaStyle.Trailing;  public int MaxLineLength { get; init; } = 100;
    public bool AlignAliases { get; init; }  public int MaxPreservedBlankLines { get; init; } = 1;
    public CommentHandling Comments { get; init; } = CommentHandling.Preserve;   // Strip allowed only for generated SQL
    public bool FormatErroneousStatements { get; init; }    // default false: statements with missing/skipped tokens untouched
    public bool FormatEmbeddedBodies { get; init; }         // delegate to the PL plugin + §7 re-encoding
}
public static class SqlFormatter
{
    public static ImmutableArray<TextChange> Format(SyntaxNode root, TextSpan? span = null, SqlFormattingOptions? o = null, CancellationToken ct = default);
    public static SyntaxNode FormatNode(SyntaxNode root, TextSpan? span = null, SqlFormattingOptions? o = null, CancellationToken ct = default);
    public static ImmutableArray<TextChange> FormatOnType(SyntaxTree tree, int position, char typed, SqlFormattingOptions? o = null);
}
public interface IFormattingRule { void GetSpacing(in FormattingPair pair, ref SpacingOperation op); void GetIndentation(SyntaxNode node, ref IndentationOperation op); }
```

**How a format runs.**
- For every adjacent token pair in the span, rules (in priority order, user-extensible) yield `SpacingOperation(LineBreaks, Spaces)`.
- Node rules yield indentation blocks (clauses, parentheses, CASE, BEGIN ATOMIC, CTE bodies).
- The engine rewrites only the whitespace parts of the gaps that change, and emits minimal `TextChange`s for LSP formatting and rangeFormatting.

**Hard constraints** (no rule can override them):
1. The separator is at least what `NeedsSeparator` demands.
2. Zero line breaks between a quote literal and a following `'`-initial token (continuation).
3. At least one line break after a `--` comment.
4. Token text never changes, except keyword case and the case of unquoted identifiers when the options ask for it.
5. The interior of literals, semantic trivia, skipped tokens and invisible text is never touched.
6. Comments are never dropped, unless `Strip` is set for generated SQL. A block comment keeps its content. A trailing `--` stays on its token's line.

**NormalizeWhitespace and ToSql.**
- `NormalizeWhitespace(o)` is `FormatNode` over the whole tree with every gap rewritable.
- `ToSql` is the same restricted to elastic gaps, plus verification.

### 5.5 The linter

```csharp
public abstract class SqlLintRule
{
    public abstract LintRuleDescriptor Descriptor { get; }      // Id "PGL0001", Title, DefaultSeverity, Category, HelpUri
    public abstract void Initialize(LintRegistration r);
}
public sealed class LintRegistration
{
    public void RegisterNodeAction<TNode>(Action<LintNodeContext<TNode>> a) where TNode : SyntaxNode;   // dispatch via generated kind table
    public void RegisterTokenAction(Action<LintTokenContext> a, params ReadOnlySpan<SyntaxKind> kinds);
    public void RegisterTriviaAction(Action<LintTriviaContext> a);   public void RegisterTreeAction(Action<LintTreeContext> a);
    public void RegisterEmbeddedTreeAction(string language, Action<LintEmbeddedContext> a);
}
public readonly ref struct LintNodeContext<TNode> where TNode : SyntaxNode
{ public TNode Node { get; } public SyntaxTree Tree { get; } public CancellationToken CancellationToken { get; } public void Report(LintDiagnostic d); }
public sealed record LintDiagnostic(LintRuleDescriptor Rule, TextSpan Span, string Message, LintSeverity Severity,
                                    ImmutableArray<CodeFix> Fixes = default, ImmutableDictionary<string, string>? Properties = null);
public sealed record CodeFix(string Title, string EquivalenceKey, Func<CodeFixContext, ValueTask<CodeFixResult>> Compute);
public abstract record CodeFixResult
{ public sealed record NewRoot(SyntaxNode Root) : CodeFixResult; public sealed record Changes(ImmutableArray<TextChange> TextChanges) : CodeFixResult; }
public sealed class LintDriver
{ public ImmutableArray<LintDiagnostic> Run(SyntaxTree tree, ImmutableArray<SqlLintRule> rules, LintOptions o, CancellationToken ct = default); }
```

**Driver.**
- One walk per tree dispatches by kind.
- Rules never mutate state; the driver can run trees in parallel.

**Fixes.**
- A fix is a tree edit, converted to `TextChange`s by `GetChanges`, with the green tree shared so the edit is minimal.
- FixAll batches edits through a `SyntaxEditor` and drops fixes whose spans overlap.

**Suppression comments** (optional, `LintOptions.SuppressionPrefix = "pglint"`):

```sql
-- pglint-disable-next-statement PGL0003, PGL0010
SELECT * FROM t;                       -- pglint-disable-line PGL0007
/* pglint-disable PGL0003 */ … /* pglint-enable PGL0003 */
-- pglint-disable-file PGL0012
```

- The `SuppressionMap` is built lazily from comment trivia and cached per tree.
- It holds sorted intervals per rule and answers lookups in O(log n).
- Unused suppressions are reported as `PGL9999` (info).
- Embedded PL trees get their own map; the host's statement-level suppression applies to them as well.

---

## 6. IDE

### 6.1 Tree API

```csharp
public sealed class SyntaxTree
{
    public static SyntaxTree Parse(SourceText text, ParseOptions? o = null, CancellationToken ct = default);
    public static SyntaxTree ParseScript(SourceText text, ScriptParseOptions? o = null, CancellationToken ct = default);  // psql mode
    public static SyntaxTree Create(SyntaxNode root, ParseOptions? o = null);         // IsParsed = false
    public SourceText GetText(CancellationToken ct = default);
    public SyntaxTree WithChangedText(SourceText newText, CancellationToken ct = default);   // incremental (G4)
    public SyntaxTree WithRoot(SyntaxNode root);   public SyntaxTree Reparse(CancellationToken ct = default);
    public bool IsParsed { get; }
    public ImmutableArray<Diagnostic> Diagnostics { get; }   public Diagnostic? FirstError { get; }
    public IncrementalParseInfo? IncrementalInfo { get; }    // reused statements, relexed chars, origin (weak ref + change range)
}
```

**Document mode for editors.** The **default document mode for `.sql` editors is `ParseScript`**. Diagnostics then follow psql semantics: one raw_parser call, and one `FirstError`, per segment. Raw mode (`Parse`) is for strings that an application sends to the server in one call.

### 6.2 Incremental reparse: algorithm

```text
WithChangedText(newText):
  r := Collapse(newText.GetChangeRanges(oldText))      // one TextChangeRange; δ := r.NewLength − r.Span.Length
  if r is empty: return tree with newText
  if !IsParsed || mode ≠ Default || options differ || old parse was StopAtFirstError-truncated before r: full Parse
  // ① restart point (prefix reuse)
  t_c := token whose full span contains r.Start (EOF if none)
  a   := FullStart(token two before t_c)                 // lookback 2 non-zero-width tokens (L2)
  k0  := index of the statement whose full span contains a (or the first statement after a)
  while k0 > 0 && !old.S[k0−1].EndsWithPresentSemicolon: k0 −= 1      // the restart boundary must be clean
  prefix := old.S[0 .. k0)                                // shared green, unchanged positions
  // ② reparse with suffix splice
  lexer := new Lexer(newText) positioned at FullStart(old.S[k0]) (or 0); parser := Parser(lexer, blender)
  parser loop at every top-level boundary b following a PRESENT ';' (new parse):
     if b ≥ r.Start + r.NewLength:
        q := b − δ
        if q is the full start of some old statement S_j (binary search in the chunked list) or of old EOF,
           and (j == 0 || old.S[j−1].EndsWithPresentSemicolon),
           and LrOk(S_j)  [only if S_j's ordinal class changes first ↔ non-first: PeakLrDepth + newBase < limit and old had no overflow],
           and no annotations in S_j … S_m (else splice up to the first annotated statement and keep parsing):
              splice old.S[j..m) and old EOF (shared green; O(log m) concat); stop.
     parse next RawStatement normally
  root := Root(prefix ++ parsed ++ suffix, eof)
```

**Notes on the algorithm.**
- **Mid-statement boundaries.** A boundary the new parser reaches by missing-`;` recovery is never a splice point. This prevents a diagnostic raised by the previous statement's recovery, and anchored on the next statement's first token, from being lost or duplicated.
- **Lexer repositioning.** On a splice, the lexer and filter lookahead buffers (Current, Peek(1), Peek(2)) are discarded.
- **Tokens and bracket partners.**
  - During incremental parsing, tokens are produced by a growable window lexer from the restart point instead of the eager whole-input pass.
  - A bracket partner not matched inside the window is **Unknown**, not −1.
  - A consumer that needs an Unknown partner (recovery's bracket-balanced skip) forces lexing to EOF, so results stay exact.
  - The large-stack preselection uses the window's maximum depth. It affects performance only.
- **Cost.**
  - O(relexed characters + reparsed tokens + log m).
  - An edit that swallows text (an unterminated `'`, `/*` or `$tag$`) degrades to O(rest of the text), because the text really changed meaning. The vectorized scans keep that fast.
  - Edits inside a huge statement cost O(statement). Huge routine bodies rely on the plugin's incremental reparse (§7.5).
- **Script mode** applies the same algorithm at segment granularity.
  - Every segment is its own raw_parser call with LR base 1.
  - psql's scanner is reset after each send.
  - Each segment stores its **exit state** (Normal, CopyData, with `\if` depth irrelevant to splitting). A splice requires an aligned segment start and an equal entry state.
  - A segment that uses variable interpolation is a transformed segment and is reparsed from its sent buffer.

### 6.3 Proof sketch that the incremental result equals a full parse

**Parser invariants.** These are obligations on the implementation, each with a test.
- **I1 (canonical boundary).** At every top-level boundary that follows a present `;`, the parser state is canonical:
  - empty terminator stack, no virtual EOF, cascade suppression off;
  - speculation and memo tables cleared (or keyed per statement);
  - the per-statement diagnostic counter reset;
  - the LR depth re-based (1 for the first statement, 3 afterwards).
- **I2.** No decision at a boundary consults tokens beyond Current, Peek(1) and Peek(2) of the filtered stream before committing to a statement.
- **I3.** Diagnostics are anchored at the RaiseIndex token, with `(Phase, local Seq)`.

**L0 (NUL).**
- PostgreSQL ignores text after the first U+0000, which becomes `InvisibleTextTrivia` and gives the parser EOF.
- If the new text has a NUL at z < b, no boundary b ≥ z exists, so no splice happens there.
- If a NUL is removed, the formerly invisible text had no old statements, so it is lexed fresh.
- Hence L1 and L2 only need to hold before the first NUL.

**L1 (lexical restartability).**
- Let p be a token full start in Lex(T) with p < firstNul. Then the tokens of Lex(T) from p on equal shift_p(Lex(T[p..])).
- *Reason:*
  - scan.l returns to INITIAL after every token and every trivia item;
  - `literalbuf`, `xcdepth`, `dolqstart`, `state_before_str_stop`, `utf16_first_part`, `saw_non_ascii` and `warn_on_first_escape` are reinitialized when a token starts;
  - the options are constant per tree;
  - the trivia split (trailing trivia up to the first EOL, else up to the next token) is a function of the gap text alone.
- *Test:* random full starts over the corpus.

**L2 (bounded dependence).**
- The kind, text, value, flags, `_LA` rewrite, UESCAPE merge and lexer diagnostics of a token t depend only on text in `[FullStart(t), FirstChar(t+2)]`.
- *Reason:*
  - flex reads at most into the next token: numericfail's `..`, operator-run ends, junk rules;
  - `xqs` continuation reads through trivia to the next token's first character;
  - base_yylex peeks one token (NOT, NULLS, WITH, WITHOUT, FORMAT) or two (UIDENT/USCONST + UESCAPE + SCONST, which green merges into one token).
- Every token whose window contains the change start therefore lies at or after t_c − 2. That is the reason for the lookback.
- *Test:* a differential relex at random edits.

**L3 (suffix determinism).**
- Start from the canonical state with ordinal class c at a boundary b that follows a present `;` (or the start of the input).
- The rest of the parse is a function of the remaining filtered token stream and c. That covers all green statements, EOF, and every diagnostic anchored on their tokens.
- c affects only the first statement's LR base, and only when the statement overflows at one base and not at the other (`PeakLrDepth`).
- *Reason:* I1 and I2; recovery and resync are statement-local (psql tracker replay); the per-statement diagnostic cap.
- *Test:* the plan's `S_bad; S_ok` test, extended to every statement position and both LR bases.

**L4 (order).**
- `Diagnostics` is the document order of anchors, then `(Phase, Seq)`. This equals the plan's stable sort by `(RaiseIndex, Phase, Sequence)`:
  - anchors are RaiseIndex tokens;
  - document order equals core-token order, including skipped tokens in trivia;
  - local `Seq` preserves detection order on each anchor.
- No diagnostic raised while parsing statement k is anchored outside statement k's tokens, except at a boundary reached by recovery. That boundary is never a splice point or a restart point (clean-`;` conditions).
- The view filters (NOTICE reachability, MaxDiagnostics) are functions of the ordered list.

**Theorem.** `WithChangedText(T_old, Δ)` is green-structurally equal to `Parse(T_new)`.

**Prefix.**
- Every token in the prefix lies before t_c − 2, so by L2 its window ends before the change.
- The full parse of T_new therefore sees identical tokens for the prefix.
- By L3, applied from position 0, the old and new parses agree on the prefix and reach the canonical state at FullStart(S_k0).
- The canonical state holds because S_k0−1 ends with a present `;` (I1).

**Middle.** Statements are parsed fresh from p = FullStart(S_k0). This is a full start in both texts and lies before the change, so by L1 the new lexing from p equals the full parse's lexing.

**Splice.**
- The splice point b follows a present `;` in the new parse, so it is canonical (I1).
- b ≥ r.NewEnd, so T_new[b..] = T_old[q..] with q = b − δ.
- q is an old statement start following a present `;`, so the old parse was canonical at q.
- By L1, the filtered token streams from b and from q are equal up to the shift. Every window lies in unchanged text, and the UESCAPE lookahead starts after b.
- By L3, the remaining parses are equal, given the LrOk check for the class change.
- Red positions are recomputed from green widths, so absolute spans and PostgreSQL cursor positions are equal.
- By L4, the ordered diagnostics and FirstError are equal. ∎

### 6.4 Find APIs

- `FindToken`, `FindTrivia` and `FindNode` follow Roslyn semantics:
  - descent goes through `ChildThatContainsPosition`, with binary search in large lists and the chunked root list;
  - position == FullSpan.End returns EOF;
  - `findInsideTrivia` enters skipped-token structure.
- IDE helpers are provided as extension members on `SyntaxNode`:

```csharp
public SyntaxToken FindTokenOnLeftOfPosition(int position, bool includeSkipped = false);   // completion anchor
public SyntaxToken FindTouchingToken(int position, Func<SyntaxToken, bool>? predicate = null);
public ImmutableArray<TextSpan> GetSelectionRanges(int position);   // LSP selectionRange: token → ancestors (deduped spans)
public bool TryGetMatchingToken(SyntaxToken token, out SyntaxToken match);   // ( ) [ ] CASE…END BEGIN…END via parent node
public EmbeddedDocument? FindEmbeddedDocument(int position);   // §7
```

### 6.5 Classification and semantic tokens

```csharp
public enum SyntaxClassification : byte { Keyword, Identifier, QuotedIdentifier, FunctionName, TypeName, SchemaName, ColumnName, Parameter,
  StringLiteral, StringEscape, NumericLiteral, BitStringLiteral, Operator, Punctuation, Comment, SkippedText, InvisibleText,
  PsqlMetaCommand, PsqlVariable, EmbeddedCode }
public readonly record struct ClassifiedSpan(TextSpan Span, SyntaxClassification Classification, ClassificationModifiers Modifiers);
public static class SyntaxClassifier
{ public static void Classify(SyntaxNode root, TextSpan span, ICollection<ClassifiedSpan> result, ClassificationOptions? o = null, CancellationToken ct = default); }
```

**How a token is classified.**
- Classification is purely syntactic: the token's kind plus its parent node and slot.
  - A name in `FunctionCall.Name` is FunctionName.
  - A name in a type slot is TypeName.
  - The first part of a qualified relation name with at least 2 parts is SchemaName.
  - Names in declaration slots carry the `Declaration` modifier.
- Escape sequences inside E'' and U&'' literals are split out as StringEscape spans, using the EmbeddedSource unit map.
- Embedded bodies are delegated to the plugin's classifier and mapped to document coordinates.

**LSP semantic tokens.**
- A fixed legend, emitted in the negotiated encoding.
- Supports full and delta requests; the delta comes from `GetChangedSpans`.

### 6.6 Outline, folding and selection ranges

```csharp
public sealed record OutlineItem(OutlineKind Kind, string Name, TextSpan FullSpan, TextSpan NameSpan, ImmutableArray<OutlineItem> Children);
public static class DocumentOutline { public static ImmutableArray<OutlineItem> Compute(SyntaxNode root, CancellationToken ct = default); }
public sealed record FoldingRange(TextSpan Span, FoldingKind Kind, string? CollapsedText);   // Statement, Comment, Region, Block, Body
public static class Folding { public static ImmutableArray<FoldingRange> Compute(SyntaxTree tree, FoldingOptions? o = null, CancellationToken ct = default); }
```

**Outline.**
- Built from `[DeclaresObject]` facts: CREATE, ALTER and DROP of tables, views, materialized views, functions, procedures, types, domains, schemas, indexes, triggers, policies, sequences, extensions, and so on.
- Children are CTEs and table elements.
- An embedded PL outline (blocks, labels, declarations) comes from the plugin.

**Folding.**
- Statements longer than one line.
- Parenthesized subqueries and CTE bodies.
- CASE…END and BEGIN ATOMIC…END.
- Dollar-quoted bodies.
- Runs of consecutive `--` lines.
- `--region` / `--endregion` markers.

### 6.7 Completion context and semantic-free navigation

```csharp
public sealed class CompletionContext
{
    public int Position { get; }  public SyntaxToken TokenOnLeft { get; }  public SyntaxNode? ContainingNode { get; }
    public ImmutableArray<SyntaxKind> ExpectedTokens { get; }            // keywords/punctuation acceptable here
    public ImmutableArray<ExpectedName> ExpectedNames { get; }           // (NameCategory, NameRole: Relation, Column, Function, Type, Schema, Role, …)
    public bool IsInComment { get; }  public bool IsInStringLiteral { get; }  public EmbeddedDocument? Embedded { get; }
}
public static CompletionContext SyntaxTree.GetCompletionContext(int position, CancellationToken ct = default);
```

**Completion.**
- `GetCompletionContext` re-runs the RD parser on the enclosing statement prefix with a virtual EOF at `position`.
- In completion mode the parser records:
  - the expected sets it already computes for `Diagnostic.Expected`;
  - the `(NameCategory, role)` of every `EatName` call reached at EOF.
- This is a library feature, not PostgreSQL-defined behavior. A catalog-aware host supplies the actual items.

**Navigation.**
- `SyntacticScopes.FindDefinition`, `FindReferences` and `RenameLocal` resolve names that are declared inside the same statement or script:
  - CTEs and FROM-item aliases, including lateral and nested scopes;
  - window names, and output-column aliases in ORDER BY and GROUP BY;
  - PREPARE/EXECUTE/DEALLOCATE, DECLARE/FETCH/CLOSE cursors, SAVEPOINT/ROLLBACK TO/RELEASE.
- `RenameLocal` quotes each site according to its own NameCategory.

### 6.8 LSP mapping

| LSP | API |
|---|---|
| initialize `positionEncoding` | `PositionEncoding` (utf-16 is native) |
| didOpen / didChange | `SourceText.WithChanges` → `WithChangedText` |
| publishDiagnostics | `Diagnostics` (per segment in script mode). code = SQLSTATE or rule id; source = `postgresql`/`pglint`; PG cursor in `data` |
| semanticTokens full/delta | `SyntaxClassifier` |
| documentSymbol | `DocumentOutline` |
| foldingRange | `Folding` |
| selectionRange | `GetSelectionRanges` |
| formatting / rangeFormatting / onTypeFormatting | `SqlFormatter` (TextEdits) |
| codeAction | lint fixes and refactorings → `GetChanges` → WorkspaceEdit |
| completion | `CompletionContext` plus host catalog |
| definition / references / documentHighlight / rename / prepareRename | `SyntacticScopes` |

---

## 7. Embedded PL trees

### 7.1 Model and cache

```csharp
public sealed class EmbeddedDocument
{
    public SyntaxTree HostTree { get; }  public SyntaxToken HostToken { get; }  public IProceduralLanguage Language { get; }
    public SyntaxTree Tree { get; }                 // own SourceText = decoded body; position-independent
    public EmbeddedSource Source { get; }           // decoded ⇄ raw offsets relative to HostToken.SpanStart
    public int MapToHost(int embeddedPosition, Bias bias = Bias.Left);
    public bool TryMapFromHost(int hostPosition, out int embeddedPosition);
    public TextSpan MapSpanToHost(TextSpan embeddedSpan);          // widens to whole escape units / segment gaps
    public HostUpdate WithNewEmbeddedRoot(SyntaxNode newRoot, BodyEncodingOptions? o = null);
}
public static class EmbeddedLanguageExtensions
{
    extension(SyntaxToken token) { public bool HasEmbeddedLanguage { get; }  public EmbeddedDocument? GetEmbeddedDocument(CancellationToken ct = default); }
    extension(SyntaxTree tree)   { public IEnumerable<EmbeddedDocument> GetEmbeddedDocuments(CancellationToken ct = default); }
}
```

**Language resolution.** The language comes from the enclosing routine node's LANGUAGE clause, as in the plan. DO defaults to plpgsql, and `LANGUAGE sql` uses the core `sql` language. C and internal bodies have no embedded tree.

**Cache.**
- `ConditionalWeakTable<GreenToken, EmbeddedCacheEntry>` keyed by green token identity, language and plugin options. Because green tokens are shared across incremental versions and edits, unchanged bodies are never reparsed.
- Embedded diagnostics are separate from host diagnostics and mapped to host positions for LSP.

**Unification with psql.** The same "host + map + child tree" mechanism also models transformed psql segments: the sent buffer is the child tree and the offset map is the map.

### 7.2 `EmbeddedSource` map

The literal's raw text is a sequence of segments: `Seg₀ Gap₁ Seg₁ …`.
- `Seg` = an opening quote (with an E, U& or $tag$ prefix), content, and a closing quote.
- `Gap` = continuation whitespace and `--` comments.

Content is split into **units**:
- verbatim runs (1:1 with the decoded text);
- `''`;
- E'' escapes: `\b`…, `\\`, `\'`, 1-3 digit octal, 1-2 digit `\x`, `\u` with 4 digits, `\U` with 8 digits;
- U& escapes `\XXXX` and `\+XXXXXX`, or the same with a custom escape character `c`, plus `cc`.

The map is a sorted array of `(rawStart, rawLength, decodedStart, decodedLength)` with binary search in both directions. Unit-interior positions snap to unit boundaries according to a bias. Dollar-quoted bodies have an identity map (offset = opening-delimiter length).

The map also gives PL/pgSQL `internal_position`, and CONTEXT line numbers, a document position.

### 7.3 Re-encoding edits into the host literal

```csharp
public enum BodyQuotingPolicy { PreserveStyle, Dollar, Standard }
public sealed record BodyEncodingOptions(BodyQuotingPolicy Policy = BodyQuotingPolicy.PreserveStyle, string? PreferredDollarTag = null);
public sealed record HostUpdate(ImmutableArray<TextChange> HostTextChanges, SyntaxToken NewHostToken, Func<SyntaxNode> GetNewHostRoot);
```

`WithNewEmbeddedRoot(newRoot, o)`:
1. **Compute the edit.** B' = `newRoot.ToFullString()`, and Δ = `GetChanges(oldEmbedded, newRoot)` in decoded coordinates. This is minimal because the green trees are shared.
2. **Encode in the original form when possible.** This is the PreserveStyle path.
   - **Dollar `$t$`.**
     - If B' is valid for D = `$t$` (exact rule, §3.3), the raw changes are Δ shifted by |D|. That is minimal.
     - Otherwise, choose a fresh tag t' (§3.3, pg_dump rule, contextTag `function`/`procedure`/`do`) and emit three edits: both delimiters plus Δ.
   - **Standard `'…'`.**
     - Map each δ ∈ Δ to raw coordinates, widening to unit boundaries (`''` is one unit), and encode the new text with `'` → `''`.
     - A δ that crosses a continuation gap replaces the range from the left segment's content through the right segment's content. Gaps strictly inside δ are removed, together with any comments in them, since those were part of the deleted literal text. Gaps outside δ are untouched.
   - **Escape `E'…'`.** As for Standard, using the E'' encoding of §3.3.
     - **Extension hazard:** if the character following an insertion or deletion would extend a preceding variable-length unit (an octal unit with fewer than 3 digits followed by an octal digit, or a 1-digit `\x` followed by a hex digit), widen δ to include that unit and re-encode it in canonical form: the literal character if printable, else `\xHH` or `\uXXXX`.
   - **Unicode `U&'…' [UESCAPE 'c']`.** Escape c → cc and `'` → `''`. The escape units are fixed-length, so there is no extension hazard. The UESCAPE clause (semantic trivia) is kept.
   - **Policy `Dollar`.** Always produce `$t$` (keeping t when it is valid) as one replacement of the token text. This is the "Convert body to dollar quoting" refactoring.
   - **Policy `Standard`.** One replacement with the Standard encoding.
3. **Verify.**
   - Lex the new token text in isolation. It must be exactly one SCONST (or USCONST+UESCAPE) token whose decoded value equals B'.
   - On failure, re-encode the whole affected segment and verify again.
   - Then fall back to a full dollar re-encode with a fresh tag and verify again.
   - Failure after that is an internal error.
4. **Adjacency.**
   - If the first character of the literal changes (`'` → `$`, for example), apply the §3.6 boundary check against the previous token.
   - `AS$f$` would lex as an identifier, so one leading space is added when needed.
5. **Update the host.** There are two equivalent paths:
   - **Structural.** `GetNewHostRoot()` = `hostRoot.ReplaceToken(old, SyntaxFactory.StringLiteralToken(newText))`.
     - This is sound because replacing one string constant with another never changes base_yylex classification: no filter rule tests a string's form, and the merged U& token is replaced as a whole.
     - The result has IsParsed = false.
   - **IDE.** `HostTextChanges` (offset by the token's SpanStart) → `SourceText.WithChanges` → `WithChangedText`. Only the routine statement is reparsed.
   - A gate asserts that the two paths are Exact-equivalent.

### 7.4 Incremental embedded reparse

- A tree produced by `WithChangedText` keeps an origin: a weak reference to the old tree plus the change range.
- `GetEmbeddedDocument` uses the origin when the host change lies inside the old body token's content.
- It maps the change through the old and new `EmbeddedSource` maps into a decoded change, then calls `IProceduralLanguage.ParseIncremental(oldTree, newSource, decodedChange)` when the plugin supports it, or a full parse otherwise.
- Nested embedding composes maps: SQL inside `EXECUTE '…'` inside PL/pgSQL inside a SQL dollar body.

---

## 8. Concurrency, memory and performance

**Thread safety.**
- Green and red objects are immutable.
- Red children are published with `Interlocked.CompareExchange`. Lazy caches use `field` and Interlocked.
- Rewriters, walkers and IsEquivalentTo follow the plan's deep-tree rules: iterative where possible, StackGuard hop otherwise.

**Memory.**
- The root statement list uses **weak red children** (Roslyn `ShouldCreateWeakList`), so walking a 10 MB dump does not pin a red node for every statement.

**Allocation budget** (replaces "≤ 64 B/token"):
- Green tokens come from the caches. Typical SQL runs at ≥ 85% cache hits for keywords and punctuation.
- One trivia run per gap, mostly shared.
- About 0.6 green nodes per token.
- Red nodes are created only on demand.
- Targets are set from the M2 measurement. Parse time and B/token are tracked against the source-backed prototype.

**Editing cost.**
- An edit allocates O(depth) green nodes plus the chunked-list path.
- `ToSql` verification is O(synthesized region). Incremental reparse is O(changed region + log m).

---

## 9. Test plan and gates (100% unless noted)

1. **Factory round trip over the corpus** (error-free statements):
   - `FactoryRebuilder` rebuilds every node through the full factories, recreating tokens from values:
     - identifiers with `Identifier(ValueText, slotCategory, Minimal)`;
     - strings in rotating styles (Standard, Escape, Dollar, AsciiOnly, Auto);
     - numbers from their original text, with keyword case randomized.
   - Then `NormalizeWhitespace(random options)` → text → Parse.
   - Assert: no diagnostics; `IsEquivalentTo(original, Semantic)`; a lexical check that `Lex(text)` matches the token kinds.
   - **Oracle stratum:** a rotating sample is sent to raw_parser with `nodeToString` (location fields stripped) and compared with the original's. This requires bringing the plan's optional `nodeToString` projection forward to M2.
2. **Builder fuzz.**
   - Random expression trees over every operator form × slot role × child form (~10k combinations), plus random set-operation and join trees.
   - Built through `Sql`, printed and reparsed; must be Semantic-equivalent. Sampled against the oracle.
3. **Quoting and literal fuzz.**
   - All 499 keywords × every NameCategory × context.
   - Random names: case, non-ASCII, `$`, `"`, length 63/64 bytes, U+0000 rejection.
   - Random strings with `'`, `\`, `$`, tag look-alikes, trailing `$tag`, newlines, control characters, non-BMP characters.
   - Each value round-trips through every style. Its lex value is identical, and the oracle agrees.
4. **Separator table.** Every token-kind pair × representative texts × {0, 1 space}: `NeedsSeparator` must be no weaker than the truth from the real lexer and filter.
5. **Incremental parity** (G4, a hard gate):
   - **Edit sequences.** For every corpus file, chained random edits:
     - character insertions and deletions;
     - token-level inserts of `'`, `"`, `$$`, `$a$`, `/*`, `*/`, `--`, `\n`, `;`, `(`, `)`;
     - BEGIN, END, CASE, ATOMIC, NOT, WITH, NULLS, U&, UESCAPE, E, and a NUL.
   - **Checks after each edit:**
     - green structural equality (text, trivia, flags, diagnostics, anchors, PeakLrDepth) with `Parse(newText)`;
     - `Diagnostics` and `FirstError` sequence equality;
     - reuse actually happened for mid-file edits (a performance guard).
   - **Supporting checks:** L1 and L2 relex tests; I1 per-position, cross-base statement tests; script-mode parity.
6. **Edits and diffs.**
   - `GetChanges`: applying the changes yields the new text, for random edit scripts.
   - Reference-shared minimality bound: changed characters ≤ the edit size plus token-trim slack.
   - Remover, inserter and replacer semantics (separators, MinCount, optional slots, KeepComments).
   - Tracking survives rewrites.
7. **Formatter.**
   - Idempotence.
   - Parse(Format(x)) Semantic-equivalent to Parse(x).
   - Comment multiset preserved; semantic trivia untouched.
   - Range formatting edits only inside the range.
   - All presets pass over the corpus. Erroneous statements are untouched by default.
8. **Embedded re-encoding.**
   - Random edits on PL/pgSQL corpus bodies in all four forms, plus multi-segment and E''-hazard cases.
   - After each edit:
     - the decoded value equals B';
     - host changes lie inside the literal (± 1 space);
     - the structural and text paths are equivalent;
     - in PreserveStyle the style is kept unless a dollar collision occurs.
9. **LSP positions.**
   - CRLF, lone CR, U+2028 (not a break), surrogate pairs and out-of-range clamping in UTF-16, UTF-8 and UTF-32.
   - PostgreSQL cursor round trip, including transformed script segments.

---

## 10. Plan changes, file layout and milestones

**Plan text.**
- Replace the "Syntax tree (Roslyn semantics, lean storage)" bullets with the two-layer model of §1.
- `TokenData[]` stays as the parser's input, and a `TriviaData` gap table is added.
- Diagnostics become anchored at tokens, with caps per statement and view-level filters.
- **The plan's lazy-trivia and token-table position bullets no longer apply.**

**File layout** under `src/PostgreSQL.Parser`:

| Directory | Contents |
|---|---|
| `Text/` | SourceText, ChangedText (rope), LineMap, PositionMapping |
| `Syntax/` | red types, SyntaxTree, SyntaxAnnotation, SyntaxEquivalence |
| `Syntax/InternalSyntax/` | green types, caches, GreenChunkedList |
| `Syntax/Editing/` | Replacer, Remover, ListEditors, SyntaxEditor, Tracking |
| `Syntax/Factory/` | SyntaxFactory partials (Tokens, Names/Quoting, Literals/StringLiteralEncoder, Trivia) |
| `Building/` | Sql, Parenthesizer, ExpressionPrecedence, Operators (opt-in) |
| `Formatting/` | options, engine, rules, separators, SafePrinter/verifier |
| `Linting/` | rules, driver, SuppressionMap, CodeFix |
| `Ide/` | Classification, Outline, Folding, Navigation, CompletionContext, SyntacticScopes |
| `Incremental/` | Blender, WindowLexer, Splice |
| `Embedded/` | EmbeddedSource, EmbeddedDocument, cache, BodyEncoder |
| `Diff/` | SyntaxDiffer |

**Milestones.**
- **M0:** generator support for the new attributes and for the outputs listed in §1.4.
- **M2** (where the tree API freezes): the green/red core and caches; the exact factories, With/Update/rewriter, annotations and tracking; the verified printer, separator table and NormalizeWhitespace; GetChanges; incremental reparse and its parity harness on the vertical slice; the factory round-trip and oracle-nodeToString gates for the slice.
- **M3–M8:** the metadata (NameCategory, ExprContext, MinCount, DeclaresObject) and builder coverage grow with each area.
- **M9:** formatter presets, linter, IDE features (classification, outline, folding, completion context, scopes), and a reference LSP host (`PostgreSQL.Parser.LanguageServer`, optional).
- **M10:** EmbeddedDocument, re-encoding and incremental embedded parsing for PL/pgSQL.
- **M11:** script-mode segment splicing, including meta-command segments.


### keyDecisions (16)

- Two-tier SQL generation. The generated exact SyntaxFactory validates token kinds, slot types, NameCategory and MinCount, and never rewrites anything. The hand-written Sql builder adds Bison-exact precedence parenthesization (gram.y 845-915, including %nonassoc, the fixed-tail versus trailing-operand distinction and b_expr/c_expr slot contexts), always emits AS for column aliases, and quotes names to avoid filter hazards. Both produce ordinary typed nodes.
- Name slots always hold Kind == IdentifierToken, even when the text is a keyword, and LexicalKind keeps the keyword (Roslyn's contextual-keyword model). Per-slot NameCategory metadata (ColId, TypeFunctionName, NonReservedWord, ColLabel, BareColLabel, RoleSpec) in the node declarations drives factory validation, minimal quoting, classification, completion and renames.
- Identifier quoting: the Minimal policy applies the exact PG19 UTF-8 lexer rules (ident_start/ident_cont including high-bit characters and $) plus the slot's keyword-category acceptance. The PostgresCompatible policy mirrors ruleutils quote_identifier. Names of 64 or more UTF-8 bytes throw by default, because PostgreSQL would truncate them with NOTICE 42622.
- String literals: Standard quoting by default, because PG19 forces standard_conforming_strings, so E'' is never required. The Escape style never emits a backslash-quote (backslash_quote may be off) and always writes two-digit hex escapes. Dollar-quote validity uses the exact rule (the body neither contains $tag$ nor ends with $tag). Fresh tags use pg_dump's stricter rule with ruleutils-style $function$/$functionx$ names. AsciiOnly output uses U&''.
- Lexer-verified printing. ToSql, NormalizeWhitespace, the formatter and SyntaxEditor combine an exhaustively tested NeedsSeparator table with a re-lex of the synthesized regions through the real lexer and filter. Any mismatch is fixed by quoting a name (for _LA or UESCAPE hazards) or inserting a space. ToFullString stays exact, and factory tokens carry Roslyn elastic markers.
- Diagnostics are anchored on green tokens (the RaiseIndex token, via the UESCAPE p(j) map) with a phase and a sequence number local to the anchor. The global PostgreSQL-time order is the document order of the anchors, so the green layer stays position-independent. Caps are per statement, and the NOTICE-reachability and MaxDiagnostics filters are views.
- Incremental reparse:
  - The restart point is two green tokens before the change, widened to the enclosing statement and then back to the nearest boundary after a present semicolon.
  - Statements are re-lexed and re-parsed until the first boundary after a present semicolon that lies past the change and aligns with an old statement start that itself followed a present semicolon.
  - At that boundary the entire old suffix, including EOF, is spliced in, with an LR-peak check if the first statement's ordinal class changes.
  - The proof rests on lemmas L0-L4 and parser invariants I1-I3, and a differential random-edit parity test is a hard gate.
- The root statement list is a B+-tree (GreenChunkedList, fanout 32) behind the public SyntaxList, so splicing, FindToken and reuse cost O(log m). The root list also uses weak red children, which bounds IDE memory on large dumps.
- Equivalence is a set of flags (Exact versus Semantic). The generation guarantee is stated in Semantic mode and checked twice: by our own parser, and by the PostgreSQL oracle's nodeToString with locations stripped, which guards against errors shared by our printer and our parser. This brings the plan's optional nodeToString projection forward to M2.
- Embedded PL trees are position-independent child trees cached by green-token identity, with a unit-level EmbeddedSource map.
  - Edits are re-encoded as minimal in-literal text changes that preserve the quoting style.
  - Dollar-tag collisions switch to a fresh tag; E'' octal/hex extension hazards are widened.
  - Each result is verified by a single-token re-lex.
  - The host is updated either structurally (ReplaceToken) or through TextChanges plus WithChangedText, and the two results are tested to be equivalent.
  - The same host/map/child-tree mechanism models transformed psql segments.
- The text layer follows LSP and PostgreSQL line terminators only (CRLF, CR, LF), unlike Roslyn's SourceText. UTF-16 is the native position encoding, with UTF-8/UTF-32 conversions per line. PostgreSQL cursor positions are 1-based code points within the sent buffer, mapped through the script segment maps.
- Trees produced by edits are marked IsParsed=false: their carried diagnostics may be stale, and FirstError's PostgreSQL compatibility is promised only for parsed trees. Annotated statements are never reused by incremental parsing (Roslyn's Blender rule).
- The formatter is a token-pair rule engine with hard lexical-safety constraints. It never inserts a newline between a quote literal and a following quote, always breaks after a -- comment, never touches literal interiors or semantic trivia, and preserves comments. It emits minimal TextChanges, skips erroneous statements by default, and NormalizeWhitespace is the same engine applied to the whole tree.
- The linter registers rules by node, token or trivia kind and runs a single-walk driver. Fixes are tree edits converted to minimal TextChanges via GetChanges. Optional suppression comments are parsed lazily from trivia into an interval SuppressionMap, and unused suppressions are reported.
- IDE features without semantic analysis:
  - a parser-driven CompletionContext that reports expected tokens and name roles at a virtual EOF;
  - SyntacticScopes covering CTEs, aliases, window names, cursors, prepared statements and savepoints;
  - classification, outline and folding derived from node and slot metadata, including generated DeclaresObject facts.
  The default document mode for .sql files in an editor is psql script mode, with one FirstError per segment.
- C# 14/15 features where they help:
  - extension blocks for the tree-wide editing API;
  - opt-in extension operators for expression building, without overloading == or !=;
  - closed category bases, so precedence and classification switches are exhaustive at compile time;
  - the [Union] SyntaxNodeOrToken;
  - params ReadOnlySpan<T> for list helpers;
  - the field keyword with Interlocked for lazy caches.

### risks (14)

- Allocation and throughput may regress compared with the source-backed design: every token gets a green token and every gap a trivia run, which is felt on 10 MB dumps. Mitigations are singleton, per-parse, trivia and node caches, lazily itemized trivia runs and weak red root lists. Targets must be re-set from the M2 measurement.
- Proof obligation I1 (canonical parser state at every boundary after a present semicolon) can be broken silently by cross-statement parser state: cascade suppression, memo or speculation tables keyed by absolute token index, diagnostic counters, large-stack retry state. The differential incremental parity gate and per-position, cross-base statement tests must run from M2 onward.
- Lemma L2 (a token depends on text only up to the first character of the token two places later) must hold for every scan.l rule and base_yylex rewrite. Any unknown longer lookahead (numericfail, operator-run stripping, xufailed, quote continuation through comments) would break incremental equality, so L1 and L2 need their own relex tests and fuzzing.
- Precedence-aware parenthesization must match Bison exactly, including %nonassoc conflicts, fixed-tail versus trailing-operand forms, b_expr and c_expr restrictions, bare-label continuation and NOT_LA. An incomplete table produces invalid or semantically different SQL. Mitigated by exhaustive form x slot x form tests and oracle sampling.
- Common-mode errors: if our parser and our printer share a misconception, round-trip tests pass anyway. The independent check needs the oracle's nodeToString projection (locations stripped) much earlier than the plan scheduled it, and FCONST and typed-literal spellings need careful equivalence rules.
- Edge cases in embedded re-encoding: E'' octal and hex escape extension on insertions and deletions, continuation segments whose gaps contain comments (comments are lost when a change crosses a gap), U& literals with custom UESCAPE characters, dollar tags colliding with a trailing $tag, and adjacency such as AS$f$ lexing as an identifier. Single-token verification with full re-encode fallbacks keeps results correct but may change the style or lose interior gap comments.
- Minimal identifier quoting assumes a UTF-8 server encoding: downcase_identifier lowercases high-bit characters only for single-byte encodings. Users targeting other encodings must choose the PostgresCompatible policy. The RoleSpec value 'public' cannot be quoted away at all.
- The generated API is large: three or four factory overloads, With/Update/Add per node, for roughly a thousand node kinds. This costs assembly size, compile time and IntelliSense noise. Mitigate with a NoConvenienceFactories opt-out and with trimming and AOT validation.
- The chunked (B+-tree) root list adds complexity to red position computation, FindToken, VisitList, GetChanges and IsEquivalentTo. It can be deferred behind the flat list without changing the public API, but large-file edit latency then becomes O(m).
- Incremental reparse degrades to O(rest of file) when an edit swallows text: an unterminated quote, block comment or dollar quote. It is O(statement) inside very large statements; there is no sub-statement reuse. Huge routine bodies depend on plugins implementing incremental reparse.
- Completion contexts derived from the RD parser's expected sets are not defined by PostgreSQL and may be incomplete where Bison's LALR states are merged. They must be labelled as a library feature.
- Stale carried diagnostics on edited trees (IsParsed=false) may mislead tool authors who expect authoritative errors. This needs clear documentation and a Reparse() convenience method.
- The StackGuard thread hop makes rewriter and walker callbacks run on another thread for very deep trees, which can surprise thread-affine user code. Edits that run on a platform without large-stack threads degrade to an error.
- The suppression-comment syntax may collide with other tools' conventions, so its prefix is configurable. Unused-suppression reporting may be noisy for teams that share comments between tools.
