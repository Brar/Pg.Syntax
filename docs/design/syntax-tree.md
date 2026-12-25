# Syntax tree, parser infrastructure, error recovery, stability and performance — detailed design

> **Normative** (plan, M0 step 2), except where the real oracle disagrees: then the oracle wins and this file is corrected in the same change. The plan ([`../plan.md`](../plan.md)) wins over this file where they disagree.
>
> Source: workflow results [03-design-tree](../planning/workflows/pgparser-crosscut-design/agents/03-design-tree.md), [06-review-tree](../planning/workflows/pgparser-crosscut-design/agents/06-review-tree.md). Where the design and a review disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.

> **State of the code (2026-12-23).** The tree and the parser are being built (M2). Where something was built differently from the first design, this document describes what was built. Unless it is marked (U), such a difference is Claude's choice (P). What is designed and not there yet is marked "not built yet". The members of the public API that are missing are listed in one place: [API not built yet](#api-not-built-yet).

Status tags used below:
- **[regress]**: confirmed by a PostgreSQL regress `expected/*.out` file.
- **[bison]**: derived from bison/LALR semantics and gram.y. It must be confirmed by the oracle; these items are listed in §11.
- **[design]**: our own decision.
- **(U)**, **(R)**, **(P)**: provenance from [`decisions.md`](../planning/decisions.md): decided by the user, introduced by an adversarial review, or Claude's proposal not yet confirmed by the user. Only (U) items are user decisions.

Sources:
- The plan ([`../plan.md`](../plan.md)), binding: "Syntax tree, v1", its "v2-readiness constraints" and "API shape decisions", "Diagnostics and error ordering", "Parser", and the core-related statements of "Pluggable procedural languages". The v1-relevant details behind the API-shape decisions come from the editable-tree workflow ([03-synthesize](../planning/workflows/editable-tree-design/agents/03-synthesize.md), [06-apply-fixes](../planning/workflows/editable-tree-design/agents/06-apply-fixes.md)); everything else there is v2 material ([`v2-editable-tree.md`](v2-editable-tree.md), not normative).
- PostgreSQL REL_19 at the pinned commit `5c839a2a08b9b87a349be97371fac6c5a2873b10` (REL_19_0; plan): `parser.c`, `scan.l`, `gram.y` (prologue, `parse_toplevel`, `stmtmulti`, `simple_select`, `opt_float`, `TriggerEvents`, `check_*`, `insertSelectOptions`), `scansup.c`, `nodeFuncs.c` (`exprLocation`), `psqlscan.l` (BEGIN/CASE/END tracking), and libpq's `reportErrorPosition`.
- Roslyn main:
  - `SyntaxParser.cs` and `SyntaxParser.ResetPoint.cs`.
  - `LanguageParser.cs`: `TerminatorState`, `ParseWithStackGuard`, `CreateForGlobalFailure`, `ParseCommaSeparatedSyntaxList`, `SkipBad*`, `IsMakingProgress`.
  - `StackGuard.cs`, `Lexer.LexSyntaxTrivia`, and the CSharpSyntaxGenerator `SourceGenerator.cs`.
  - The C# 15 compiler sources and tests for unions, closed classes, labeled break/continue and extension indexers.
- .NET 11 rc.1 reference pack: `System.Runtime` contains `UnionAttribute`, `IUnion` and `IsClosedTypeAttribute`. The GA SDK 11.0.100 confirms all of it (M0 step 3, 2026-11-12).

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
   - This gives the RD parser a precise target. The target is the viable-prefix set of the **precedence-resolved LALR automaton**, not of the context-free grammar: the 181 explicit `%nonassoc` error entries and merged-state decisions (such as SET as an alias) change it. GrammarTools computes the viable prefixes from `gram.output`.
4. **`base_yylex` reads ahead for some tokens**
   - For `NOT`, `NULLS_P`, `WITH`, `WITHOUT`, `FORMAT`, `UIDENT` and `USCONST`, it reads one more core token. For `U&… UESCAPE` it reads two more.
   - A lexer error in a read-ahead token is raised **before** the trigger token reaches the grammar.
5. **The "at or near" text is `scanbuf[yylloc…]` up to flex's NUL.** That means:
   - for parser errors, the offending token's own text (base_yylex re-truncates after lookahead);
   - for a U& token with a UESCAPE clause, the whole `U&'…' UESCAPE '…'` span ([lexer.md](lexer.md) §7.5);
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
   - `StackGuard.EnsureSufficientExecutionStack` checks nothing up to `MaxUncheckedRecursionDepth = 20`. Above it, it calls `RuntimeHelpers.EnsureSufficientExecutionStack`, which throws `InsufficientExecutionStackException` only when the stack is actually short.
   - `ParseWithStackGuard` catches the exception and turns the **whole file into one skipped BadToken** with `ERR_InsufficientStack`.
   - We cannot do that, because we must accept everything PG accepts. Hence the large-stack retry (§5).
10. **C# 15 rules confirmed in Roslyn main and the .NET 11 rc.1 reference pack**, and verified on the GA SDK 11.0.100 by the M0 smoke test (`tests/Pg.Syntax.Smoke`, under JIT and NativeAOT)
    - **Custom union**: a class or struct marked `[System.Runtime.CompilerServices.Union]`.
      - Its public one-parameter constructors define the case types.
      - It needs a public `object? Value`. `bool HasValue` is optional.
      - `bool TryGetValue(out T)` per case type is optional. When present, the compiler uses it for non-boxing pattern matching.
      - Implicit union conversions from the case types are built in.
      - A switch is exhaustive over non-nullable case types.
      - Verified on GA: the compiler tracks "no value" like null. A switch over a union value that may have none (for example one assigned `default`) needs a `null` arm, or it is reported as not exhaustive (CS8655). A non-nullable union parameter needs no `null` arm; a union without a value then matches no arm and throws `SwitchExpressionException`, which is an `InvalidOperationException`.
      - Verified on GA: a pattern on a subtype of a case type (`x is BinaryExpressionSyntax`) goes through `TryGetValue(out TNode)` plus a type test, and patterns over the token case allocate nothing (measured: 0 bytes).
    - **`closed` class**:
      - It is implicitly abstract. It may not be marked `abstract`, `sealed` or `static`.
      - It may declare abstract members and may be `partial`.
      - Closed classes may derive from closed classes.
      - Another assembly cannot derive from it (CS9382). Marking it `abstract` is an error too (CS9384).
      - Verified on GA: a switch is exhaustive over the subtypes of a closed class, through nested closed classes (leaf types under categories under the root), and also from another assembly. A missing subtype is CS8509, which names it.
      - The compiler needs `IsClosedTypeAttribute`, which is present in .NET 11 rc.1.

---

## 1. Syntax tree

**Scope** (U, 2026-10-02; plan "Syntax tree, v1"): one immutable, full-fidelity, typed tree for parsing, inspection and analysis. It serves validation, analysis, linting (with fixes expressed as span-based text changes), tokenization and highlighting, statement splitting, and formatters that compute text changes. v1 is **source-backed and read-only, with no per-token allocations**. Node factory, `With*` and rewriter APIs and incremental reparse are v1 non-goals: an editable Roslyn-style tree is documented as a potential v2 in [`v2-editable-tree.md`](v2-editable-tree.md) (not normative), and v1's public API must not block it (§1.11).

### 1.1 Layers and invariants

Everything is owned by one `SyntaxTree` [design]:

| Layer | Content | Lifetime |
|---|---|---|
| Text | the text (the kernel's `SourceText Text`) plus the parsed `TextSpan Span` (a segment of a script, or the whole text). The tree is that of `Text[Span]` alone: nothing outside of it is read. All offsets are those of `Text` | immutable |
| Token table | `TokenData[]` (1:1 with `core_yylex` tokens, UESCAPE-clause tokens included; last entry is EOF; the exact array that the lexer hands out, which the tree then owns: U, 2026-12-23), the missing tokens, the lexer's diagnostics. That a token was skipped is a flag on it (§1.3) | written during parse, frozen at publication |
| Position tables | trailing-trivia end per token of the tree (§1.5), and token→parent (§1.4) | built lazily after publication in O(n), published with `Interlocked` |
| Nodes | typed sealed classes created bottom-up by the parser, each with a parent pointer and first/last token handles. This is a single "red-only" layer with no green layer. | immutable after publication |

Validator invariants, checked in tests after every parse:
1. `Root.ToFullString() == Text[Span]`.
2. Every raw token is either referenced by exactly one node slot or token list, or flagged `Skipped`, or is a UESCAPE-clause token held by its U& token's `UescapeClauseTrivia` (§1.5). Every missing token is referenced exactly once.
3. Within every node, child tokens are in strictly increasing tree order. Key: raw `r → (r,1,0)`, missing `m → (Before_m,0,m)`.
4. Every node has ≥ 1 token (present or missing). `Span` and `FullSpan` contain the children's spans.
5. `child.Parent == node` for every child, and the root's parent is null.
6. The diagnostics are in the order of their keys (§4.2). `FirstError` is the first entry with Severity Error.
7. Lookahead budget (there is no speculation, §3.5): every `Peek` distance stays within the lookahead its decision procedure declares in `docs/grammar-spec`, so token examinations are O(n). The budget is also checked on the deep-nesting generators.
8. RD recursion depth ≤ `F_max` · LR depth + 64, where `F_max` is measured per recursive cycle. No other code recurses over the tree (§5.4).

`TreeValidator` checks 1 to 5 on every record of the corpus and on every random walk, with recovery and without. The first error and the notices before it (6) are compared with PostgreSQL's. Not checked yet: the order of the errors behind the first one, 7 and 8. The cursor offers no lookahead beyond two tokens (§3.2).

### 1.2 `TokenData` (16 bytes)

```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct TokenData            // one per core_yylex token (lexer.md §9.1); last = EndOfFile
{
    public int Start;                // absolute UTF-16 offset of the token text
    public int Length;               // UTF-16 length of the core token (0 for EOF; a U& token's UESCAPE clause is separate)
    public SyntaxKind Kind;          // enum SyntaxKind : ushort; the core_yylex kind (IntegerLiteralToken, SelectKeyword, OpenParenToken…)
    public TokenFlags Flags;         // enum TokenFlags : ushort (lexer.md §2)
    public int Aux;                  // kind-dependent payload
}
```

**[`lexer.md`](lexer.md) owns the token-level layout**: the token kinds and the flag list (§2), the filter (§7), the CST representation of UESCAPE (§7.6) and the types (§9.1). This section lists only what the tree and the parser rely on.
- `TokenData` is **1:1 with `core_yylex` tokens** (plan): the UESCAPE keyword and escape string of a U& token's clause are entries of their own. `{other}` characters become `OtherCharacterToken`. Both enums need their explicit `ushort` base, and a unit test pins the size at 16 bytes.
- This replaces the draft's `ContextualKind` with `Aux`. The `_LA` rewrite only needs a single bit. `Aux` removes three side tables: bracket partners, integer values and the UESCAPE character.

| `TokenFlags` bit (positions fixed in M1) | Set by | What the tree and parser use it for |
|---|---|---|
| `Lookahead` | filter | the parser sees `NOT_LA`/`NULLS_LA`/`WITH_LA`/`WITHOUT_LA`/`FORMAT_LA` |
| `HasLexError` | lexer | produced by a lexer error rule (unterminated literal, junk numeric…); no syntax error is reported at it (§4.7) |
| `Truncated` | lexer | identifier ≥ NAMEDATALEN bytes |
| `Continued` | lexer | multi-segment string (newline continuation) |
| `UescapeClause` | filter | the UESCAPE keyword or escape string of a U& token's clause: the parser cursor skips it, and the tree exposes it as `UescapeClauseTrivia` (§1.5) |
| `Skipped` | parser | recovery skipped it (§1.3) |
| `ReadAsName` | parser | while a faulty statement is parsed again: a reserved word that a correction reads as an identifier (§4.4) |
| `AsName` | parser | a keyword eaten in a name slot: `SyntaxToken.Kind` is `IdentifierToken`, `LexicalKind` the keyword (§1.4, §1.11) |

- The other stored lexer bits (`DoubledQuote`, `NeedsDowncase`, `Unterminated`, `IntegerOverflow`, `HasEscapes`, `SawNonAsciiEscape`) serve value decoding. `Quoted`, `EscapeString`, `DollarQuoted`, `NationalPrefix` and `HasUescape` are derived from the kind and the token's first characters, not stored (lexer.md §2).
- `AsName` is this document's addition to lexer.md's list [design]: it lets positional APIs report the contextual-keyword `Kind` without looking up the parent's slots. It used one of the four free bits: lexer.md stores ten lexer bits plus `Lookahead` and `Skipped`.

| `Kind` | `Aux` |
|---|---|
| `(` `)` `[` `]` | raw index of the matching bracket, −1 if unmatched. The filter pass computes it with a stack and records the deepest nesting of brackets for the large-stack preselection (lexer.md §9.9). It does not count prefix operators (§5.1). |
| `IntegerLiteralToken` (ICONST) | int32 value (`process_integer_literal` guarantees it fits) |
| `ParameterToken` (`$n`) | n |
| a U& token with a UESCAPE clause | the escape character |
| otherwise | 0 |

The parser's kind view is derived, never stored (lexer.md §9.1): a token with the `Lookahead` bit maps to its `_LA` kind, `UnicodeIdentifierToken` and `UnicodeStringLiteralToken` are seen as `IdentifierToken` and `StringLiteralToken`, and tokens with `UescapeClause` are skipped by the cursor.
- The five `_LA` kinds are constants of the parser (`ParserKinds`, 2990 to 2994). The kind manifest does not have them, so they never appear in the CST.
- An option that is not built: the filter could also write a transient pooled `ushort[] parseKinds` (2 B/token) for cache density in the hot loop.

### 1.3 Token handles, missing and skipped tokens

```csharp
internal static class TokenHandle
{
    public const int None = 0;                                    // absent optional token; also default(SyntaxToken)
    public static int FromRaw(int index) => index + 1;            // raw token r → r + 1 (≥ 1)
    public static int FromMissing(int index) => ~index;           // missing token m → ~m (≤ −1)
    public static int RawIndex(int handle) => handle - 1;         // for a handle > 0
    public static int MissingIndex(int handle) => ~handle;        // for a handle < 0
}
internal struct MissingToken { public SyntaxKind Kind; public int Before; public SyntaxNode? Parent; }   // index = creation sequence
```

Handle 0 means "no token", so `default(SyntaxToken)` never aliases raw token 0 (§1.4).

**Missing tokens**
- They live in a side table and are addressed by `~index`.
- `Before` is the raw index of the parser's current token when the missing token was created.
- The table is naturally sorted by `(Before, sequence)`: the parser moves forward, and before it goes back to parse a statement again, the missing tokens of the parse before are removed (§3.5, §4.3).
- A missing token has zero width, no trivia, and position `FullStart(Before)`. That equals the previous present token's `FullSpan.End`, as in Roslyn. `FullStart` is an O(1) lookup in the per-tree position tables (§1.5), never a walk back over skipped runs.
- Its **diagnostic is never placed on the missing token**. It goes on the offending current token, which is PG's semantics (§4).
- The adopting node's generated constructor records itself as the token's parent in the table.

**Skipped tokens**
- The parser sets the `Skipped` flag of the token. There is no other record of it, and no skip log. Procedures never take the flag back. It is cleared in three places: before a statement is parsed again (§4.3), before the large-stack retry (§5.1), and for the tokens of a statement without nodes, which keeps all of them (§4.6).
- A skipped token is never referenced by a node. It appears only as trivia: one `SkippedTokensTrivia` item per skipped token, in the **leading** trivia of the next present token (or EOF).
- Roslyn sometimes attaches skipped tokens as trailing trivia. We always use leading trivia, which keeps trivia lazily computable.
- `BadStatementSyntax` is different: it *owns* real tokens (§1.9).

### 1.4 `SyntaxToken` (readonly struct, 16 bytes)

```csharp
public readonly struct SyntaxToken : IEquatable<SyntaxToken>
{
    private readonly SyntaxNode? _parent;   // owning node (structured-trivia node for skipped and UESCAPE-clause tokens)
    private readonly int _handle;           // TokenHandle: 0 = none, > 0 raw, < 0 missing
    internal SyntaxToken(SyntaxNode parent, int handle);

    public SyntaxNode? Parent { get; }                 public SyntaxTree? SyntaxTree { get; }
    public SyntaxKind Kind { get; }                    public SyntaxKind LexicalKind { get; }   // contextual-keyword model (§1.11)
    public bool IsMissing { get; }                     public bool IsKeyword { get; }           // IsKeyword: of Kind
    public KeywordCategory KeywordCategory { get; }    // of LexicalKind
    public NameCategory NameCategory { get; }          // what gram.y takes in this place for a name (§1.11); None if the token is no name
    public int SpanStart { get; }
    public TextSpan Span { get; }                      public TextSpan FullSpan { get; }   // O(1): per-tree position tables (§1.5)
    public string Text { get; }                        // "" for missing/EOF; a U& token's own text (its UESCAPE clause is trivia)
    public ReadOnlySpan<char> TextAsSpan { get; }
    public string ValueText { get; }                   // exactly PG's yylval string (see below)
    public TokenValue? Value { get; }                  // lazy; TokenValue union: int / NumericText / string / BitString (P, unconfirmed); null for any other token
    public bool ValueTextEquals(ReadOnlySpan<char> text);       // makes no string where the token has its value as written, or in other case
    public bool HasLeadingTrivia { get; }              public bool HasTrailingTrivia { get; }
    public SyntaxTriviaList LeadingTrivia { get; }     public SyntaxTriviaList TrailingTrivia { get; }
    public bool ContainsDiagnostics { get; }           public ImmutableArray<Diagnostic> GetDiagnostics();   // at a place in its full span
    public SyntaxToken GetNextToken(bool includeMissing = false);
    public SyntaxToken GetPreviousToken(bool includeMissing = false);
    public bool IsEquivalentTo(SyntaxToken other, EquivalenceMode mode);   // §1.11
    public override string ToString(); public string ToFullString();
}
```

- **`SyntaxToken` is opaque** (plan: v2-readiness constraints): its fields are private, and no member exposes the handle, the raw index or `TokenData`.
- **`Kind` and `LexicalKind`** (P; plan: API shape decisions):
  - `LexicalKind` is the `core_yylex` kind (`TokenData.Kind`).
  - `Kind` is the kind the grammar saw: `IdentifierToken` for a token in a name slot, even when its text is a keyword (the parser sets `AsName` when it eats a keyword as a name, §3.2), and `IdentifierToken`/`StringLiteralToken` for the U& forms (lexer.md §2). Otherwise `Kind == LexicalKind`. The internal `_LA` kinds never appear.
  - `IsKeyword` follows `Kind`, so a column named `action` is not a keyword. `KeywordCategory` follows `LexicalKind`, which quoting helpers need. (An `IsBareLabel` is left out: it would be false for every ordinary identifier. `SyntaxFacts.NeedsQuotes` answers what one wants to know, and `SyntaxFacts.IsBareLabelKeyword` exists.)
- **`default(SyntaxToken)`** has handle 0 (`TokenHandle.None`): it is the "no token" value, never raw token 0. Every member is defined on it and none throws: `Kind` is `None`, `Text` is empty, `Span` is empty at 0, `Parent` and `SyntaxTree` are null, and the trivia lists are empty.
- **Why (parent, handle) instead of the draft's (tree, index)** [design]:
  - `Parent` is O(1) for every token obtained from a node, which is the overwhelmingly common path.
  - The tree is one extra load away (`parent.SyntaxTree`).
  - Purely positional APIs (`FindToken`, `GetNextToken`, `tree.GetTokens()`) use a **lazily built token→parent table**. It costs 8 B/token, is built once in O(n), and is published with `Interlocked`.
- **`Value`** is computed on demand. The plan types it as a `TokenValue` union (int, numeric text, string, bit string). The user confirmed it on 2026-12-24 (U).
  - It is nullable: null for a token that is no literal or parameter, never a union without a value. The compiler then asks for the arm `null` of a switch (CS8655); for a plain union in a property it does not, and the switch would throw (tried, 2026-12-24).
  - A number or a parameter with a lexer's error has none (`$99999999999` is not the parameter 0), and neither has a missing token. A string with an error has what could be decoded, like `ValueText`.
  - `NumericText.Text` is the literal as written, with underscores and prefixes; `BitString.Text` is PostgreSQL's value.
- **Navigation**: the order in a gap is the trailing trivia of the token before with its UESCAPE clause, the missing tokens as the nodes have them, then the skipped tokens. `GetNextToken(true)` from the first token on gives exactly `GetTokens(true)`, which is the order of `Root.DescendantTokens()`; `TokenApiChecks` holds that on the corpus and on random texts. From a token in trivia they lead to the tokens of the tree around it.
- **`ValueText` is the string PostgreSQL's lexer produces**, so `lex_file` can verify it:
  - keywords: the lowercase keyword name (PG's `yylval->keyword`);
  - identifiers: ASCII-downcased and truncated, or dequoted and truncated;
  - strings: decoded, with UESCAPE applied using `Aux`;
  - FCONST: the literal text;
  - BCONST/XCONST: PG's `b…`/`x…` strings;
  - ICONST/PARAM: the source text, with `Value` holding the int;
  - a literal that is too large for PostgreSQL (A-01): the whole value, with the error on the token (U, 2026-12-23). The decoded value is never longer than the source text, so it always fits into a string.
- Decoded values (`ValueText` of strings and of identifiers that need folding, and `Value`) are computed on demand. A per-tree lazily allocated `string?[]` caches them, filled with `Interlocked.CompareExchange`.

### 1.5 Trivia (lazy re-scan of gaps)

Nothing is allocated or stored for trivia during parsing. The lexer guarantees that the text between consecutive raw tokens contains only whitespace and comments. Trivia is computed lazily from the gaps between parser tokens; the UESCAPE clause is the one structured exception (plan).

Trivia is derived only from these gaps, never from a token's interior. A string continued over lines (SQL-standard continuation of `'…'`, `E'…'`, `B'…'`, `X'…'` and `U&'…'`) is **one core token whose text contains its gaps**: whitespace, line breaks and `--` comments. A `/* */` comment ends the string instead ([lexer.md](lexer.md) §4.8, LV-034, LV-148). Those comments belong to the token, not to trivia (plan: Lexer), so the trivia scanner never splits such a token, and its `Text` round-trips as one piece; `ValueText` joins the segments.

The trivia scanner reproduces scan.l exactly:
- **Whitespace** is a maximal run of `[ \t\f\v]`.
- **EndOfLine** is `\r\n` (one item), `\n` or `\r`. PG treats `\r` and `\n` alike for lexing, so this affects presentation only.
- **SingleLineComment** is `--` up to, but excluding, the newline. It may run to the end of the segment.
- **MultiLineComment** is `/* … */` with nesting.
  - Scanning goes left to right: `/*` increments the depth and `*/` decrements it. Each is two characters, and the two can never both match at the same position.
  - This is equivalent to the xc state's `xcstart`/`xcstop`/`yyless(2)` rules.
  - If it is unterminated, the comment runs to the segment end. The lexer has already recorded the error (§4.2).
- **SkippedTokensTrivia** is one item per skipped raw token. Its bounds come from `TokenData`, never from re-scanning, so `'--'` inside a skipped string stays safe.
- **UescapeClauseTrivia** (plan; [lexer.md](lexer.md) §7.6): `U&… UESCAPE 'c'` is one logical parser token, but its clause tokens (the UESCAPE keyword and the escape string, flagged `UescapeClause`) stay in the token table. The clause is one structured item in the U& token's trailing trivia; its bounds come from `TokenData`. Diagnostics at the U& token still print "at or near" text through the end of the escape string, as PostgreSQL does (§0.5).
  - **Failed merges** keep the same shape. If UESCAPE is not followed by a simple string literal (F-01), the clause holds the UESCAPE keyword alone, and the third token stays an ordinary token for the parser. If the escape character is invalid (F-02), the clause holds both tokens. Either way the U& token is decoded best effort with `\` (lexer.md §7).
- **NulTailTrivia** covers the text from the first U+0000 to the end, which PostgreSQL never sees (§1.10). It is EOF's trailing trivia (U, 2026-12-23), and the library's diagnostic about it is a warning, not an error.

The split follows Roslyn's `LexSyntaxTrivia(isTrailing)`:
- **Trailing trivia of present token P** runs from `P.End` over whitespace and comments (a multi-line comment is included even if it spans lines). It ends after the **first EndOfLine**, or **before the next raw token** whether that token is skipped or present.
  - A U& token with a UESCAPE clause is the exception: its trailing trivia always extends through the clause, whatever line breaks the gaps contain. The gap before UESCAPE is itemized normally, then comes the `UescapeClauseTrivia` item, and after the escape string the normal rule continues.
- **Leading trivia of present token T** is everything from the end of the previous present token's trailing trivia up to `T.Start`. That covers the remaining whitespace, comments and newlines, plus every skipped token between them as `SkippedTokensTrivia`.
- The first present token starts its leading trivia at `Span.Start`. EOF's leading trivia is the rest of the visible segment.

**Position tables** (plan; makes the API never quadratic). A per-tree `int[]` holds, for each token of the tree, the end of its trailing trivia. Its full start is the trailing end of the previous one. If the text has skipped tokens or UESCAPE clauses, two more tables map between the token table and the tokens of the tree. They are built lazily in one O(n) pass and published with `Interlocked` (§7). `FullSpan` and the position of a missing token (`FullStart(Before)`) read them, and so do the `Contains*` ranges (§1.6), so none of them rescans trivia or walks back over skipped runs.

`SyntaxTrivia` is a 32-byte readonly struct: owner `SyntaxToken`, start, length, kind.
- `GetStructure()` creates a `SkippedTokensTriviaSyntax` or a `UescapeClauseTriviaSyntax` when it is asked for, under the closed category `StructuredTriviaSyntax`. Their kinds are those of the trivia.
  - Its `ParentTrivia` is the trivia item and its `Parent` is null. A `SkippedTokensTriviaSyntax`'s `Tokens` holds the one skipped token; a `UescapeClauseTriviaSyntax` holds the UESCAPE keyword and the escape string, with the gap between them as the keyword's trailing trivia. Its full span is the span of the item.
  - Where no string follows UESCAPE (F-01), `EscapeString` is null. (First design: a missing token. The table of missing tokens cannot change after the parse.)
  - It is in a dictionary of the tree, so that everyone gets the same node: tokens are equal only if their parents are the same object.
  - Neither `Descendant*` nor the walker goes into it. The visitors have a method for each of the two, because they are nodes.
- `SyntaxTriviaList` is a struct `(owner, start, end, first raw token inside)` with a struct enumerator that scans the gap without allocating. `Count` and the indexer read a gap of up to 64 characters again each time. The items of a longer one are kept in the tree when they are first asked for, so an indexed loop over a gap of 10⁶ line breaks is linear, not quadratic.

### 1.6 `SyntaxNode` base

```csharp
public closed partial class SyntaxNode : LanguageSyntaxNode   // storage-free kernel base in Pg.Syntax.Abstractions
{
    private readonly SyntaxTree _tree;      // 8
    private SyntaxNode? _parent;            // 8  set once by the adopting parent's constructor (no speculation, §3.5), frozen at publication
    private readonly int _first, _last;     // 8  token handles (never None)
    private readonly SyntaxKind _kind;      // 2
    private NodeFlags _flags;               // 1  ContainsMissing | ContainsPresent; collected while the constructor adopts the children
    // object header 16 → 43 bytes → 48 bytes allocated
    private protected SyntaxNode(SyntaxTree tree, SyntaxKind kind, int first, int last);

    public SyntaxKind Kind { get; }                         // members the kernel declares abstract are sealed overrides here:
    public sealed override SyntaxTree SyntaxTree { get; }   public sealed override SyntaxNode? Parent { get; }   // covariant, non-virtual
    public sealed override TextSpan Span { get; }           public sealed override TextSpan FullSpan { get; }   public int SpanStart { get; }
    public bool IsMissing { get; }    public bool ContainsMissing { get; }
    public bool ContainsSkippedText { get; }     // over the full-span raw range (below)
    public bool ContainsDiagnostics { get; }     // binary search in a position-sorted diagnostics index, over the full span
    public SyntaxToken GetFirstToken(); public SyntaxToken GetLastToken();
    public ChildNodeOrTokenList ChildNodesAndTokens();            // struct list, struct enumerator, flattens lists
    public IEnumerable<SyntaxNode> ChildNodes(); public IEnumerable<SyntaxToken> ChildTokens();   // iterators (first design: struct enumerables)
    public IEnumerable<SyntaxNode> Ancestors(); public IEnumerable<SyntaxNode> AncestorsAndSelf();
    public T? FirstAncestorOrSelf<T>(Func<T, bool>? predicate = null) where T : SyntaxNode;
    public IEnumerable<SyntaxNode> DescendantNodes(Func<SyntaxNode, bool>? descendIntoChildren = null);   // iterative
    public IEnumerable<SyntaxNode> DescendantNodesAndSelf(Func<SyntaxNode, bool>? descendIntoChildren = null);
    public IEnumerable<SyntaxNodeOrToken> DescendantNodesAndTokens(Func<SyntaxNode, bool>? descendIntoChildren = null);
    public IEnumerable<SyntaxToken> DescendantTokens(Func<SyntaxNode, bool>? descendIntoChildren = null);
    public IEnumerable<SyntaxTrivia> DescendantTrivia(Func<SyntaxNode, bool>? descendIntoChildren = null);
    public SyntaxTraversal Traverse(Func<SyntaxNode, bool>? descendIntoChildren = null);   // Enter, Token and Leave events, for a tree of any depth
    public SyntaxToken FindToken(int position); public SyntaxNode FindNode(TextSpan span, bool getInnermostNodeForTie = false);
    public SyntaxTriviaList GetLeadingTrivia(); public SyntaxTriviaList GetTrailingTrivia();
    public ImmutableArray<Diagnostic> GetDiagnostics();
    public bool IsEquivalentTo(SyntaxNode? other, EquivalenceMode mode);   // iterative; Exact | Semantic (§1.11)
    public override string ToString();   // Text[Span] (a substring; interior trivia incl. skipped tokens)
    public string ToFullString();        // Text[FullSpan]
    public SourceText GetText();         // Text[FullSpan] as a zero-copy SourceText window
    public void WriteTo(TextWriter writer);
    public abstract void Accept(SqlSyntaxVisitor visitor);
    public abstract TResult? Accept<TResult>(SqlSyntaxVisitor<TResult> visitor);
    internal abstract int DeclaredSlotCount { get; }
    internal abstract Slot GetDeclaredSlot(int index);   // generated; a list is one slot
}
```

- **Kernel base** (P/R; plan: Pluggable procedural languages). `SyntaxNode` derives from the storage-free kernel's `LanguageSyntaxNode` in `Pg.Syntax.Abstractions` ([pl-plugins.md](pl-plugins.md) §5), and `SyntaxTree` from `LanguageSyntaxTree` (§8). The kernel declares abstract navigation; the core implements it with **sealed covariant overrides**, so typed access through `SyntaxNode` stays non-virtual. No member of either exposes storage. Covariance needs reference types, so a member whose typed form returns a struct cannot be an override. The kernel's `FindToken` and `ChildNodesAndTokens` are therefore not virtual, and neither is `Ancestors`. The core declares typed members of the same name (`new`), implements the kernel's abstract `FindTokenCore`, `SlotCount` and `GetSlot`, and converts `SyntaxToken` to `LanguageSyntaxToken`. This mapping is open until the M2 API review, which fixes the kernel API.
- `Span` and `FullSpan` are O(1): `_first`/`_last` plus the per-tree position tables (§1.5).
- **`ContainsSkippedText` and `ContainsDiagnostics` are defined over the full span**, as in Roslyn. The searched raw range is `(previousPresent(first), last]`, where a missing first or last token is mapped through its `Before`. This includes skipped tokens in the leading trivia of the node's first token.
  - The position tables have the skipped tokens in a list, and the tree has its diagnostics sorted by their place, both made on first use. So a question costs a binary search, and asking every node of a deep tree is not quadratic.
  - A diagnostic belongs to what has the place where it starts. One at the end of the text belongs to the end-of-file token and the root, and one without a place to the root alone.
- **Which statement is at fault** is another question, because a syntax error points at the first token that does not fit: often the first one of the next statement, or the end of the text. `SELECT * FROM t WHERE` contains no diagnostic. `RawStatementSyntax.HasErrors` answers it. The parser notes there whether the strict parse of the statement found an error, listed or not, or the lexer one in its tokens (P, 2026-12-24; two reviewers ran into it). Two errors belong to no statement: a comment behind the last semicolon that does not end, and with `StopAtFirstError` a token that begins no statement, because the tree ends before it.
- **`FindToken`** gives a token of the node: the one whose full span has the position; at the end of the full span the last one that is in the text (for the root the end-of-file token); for a node of which nothing is in the text its first, missing one.
- **`FindNode`** begins at the parent of `FindToken(span.Start)` and goes up to the first node whose full span contains the span. Without `getInnermostNodeForTie` it goes on up while the parent has the same full span and is not the root. It never goes above the node it is called on. (Roslyn's does; otherwise the rule is the same.) So a node of which nothing is in the text is only found from such a node. A call can cost the depth of the tree.
- **`Traverse`** begins with the `Enter` of the node and ends with its `Leave`. A missing token is a `Token` event like any other. All walks use one cursor (`TreeCursor`), which remembers eight bytes for each level, because a node knows its parent.
- `ChildNodesAndTokens` is built on `GetDeclaredSlot`. A `Slot` is a small struct: a node, a token handle, a `SyntaxNode[]` (a covariant read of `T[]`) with its separator handles, or a range of tokens. The kernel's `SlotCount` and `GetSlot`, for which every element of a list is a slot of its own, are computed from it.
- There is no node factory, `With*` or rewriter API, and no incremental reparse: these are v1 non-goals of the user's scope decision (U; see §1). Tokens are source-backed, and editing means editing text and reparsing. The editable tree is documented as a potential v2 ([`v2-editable-tree.md`](v2-editable-tree.md)).

### 1.7 Lists

```csharp
public readonly struct SyntaxList<T> : IReadOnlyList<T> where T : SyntaxNode
{   private readonly T[] _items;                 // exact size; static empty array when empty
    public int Count; public T this[int i]; public ReadOnlySpan<T> AsSpan(); public Enumerator GetEnumerator(); }

public readonly struct SeparatedSyntaxList<T> : IReadOnlyList<T> where T : SyntaxNode
{   private readonly SyntaxNode? _parent; private readonly T[] _nodes; private readonly int[] _separators;   // separators.Length == nodes.Length − 1
    public int SeparatorCount; public SyntaxToken GetSeparator(int i);
    public ReadOnlySpan<T> AsSpan(); public SyntaxNodeOrTokenList GetWithSeparators(); }

public readonly struct SyntaxNodeOrTokenList : IReadOnlyList<SyntaxNodeOrToken>;     // of GetWithSeparators: node, separator, node …

public readonly struct SyntaxTokenList : IReadOnlyList<SyntaxToken>
{   private readonly SyntaxNode? _parent; private readonly TokenRange _tokens; }   // the first and the last handle
```

- SQL never allows a trailing separator. Recovery inserts a missing element instead, so `separators == n − 1` always holds.
- `AsSpan()` makes list patterns (`[var first, .., var last]`) work with no allocation.
- Single-element lists still allocate a one-element array (32 B). Bounded-arity shapes such as 1–3-part names should be fixed-shape nodes, not lists. This is guidance for the node catalogue.

### 1.8 `SyntaxNodeOrToken`: a C# 15 custom union

```csharp
[Union]                                         // System.Runtime.CompilerServices.UnionAttribute
public readonly struct SyntaxNodeOrToken : IUnion, IEquatable<SyntaxNodeOrToken>
{
    private readonly SyntaxNode? _node;         // the node, or null
    private readonly SyntaxToken _token;        // the token, or default

    public SyntaxNodeOrToken(SyntaxNode node)   { _node = node; _token = default; }   // case type 1
    public SyntaxNodeOrToken(SyntaxToken token) { _node = null; _token = token; }     // case type 2

    public bool HasValue => _node is not null || _token.Parent is not null;           // `x is null` lowers to !HasValue
    public object? Value => _node is not null ? _node : _token.Parent is not null ? _token : null;   // union contract; boxes tokens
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
- `default` has `HasValue == false`. Switching over it without a `null` arm throws `SwitchExpressionException` (an `InvalidOperationException`); the compiler asks for the `null` arm wherever it can see that a value may have none (CS8655, §0 item 10). This is documented.
- `new SyntaxNodeOrToken(default(SyntaxToken))` equals `default(SyntaxNodeOrToken)` (`HasValue == false`): the default token is the "no token" value (§1.4), not raw token 0. This is documented too.

### 1.9 Closed categories, missing nodes, bad statements, roots

```csharp
[SyntaxCategory(GenerateMissingNode = false)] public closed partial class RootSyntax : SyntaxNode;
[SyntaxCategory] public closed partial class StatementSyntax : SyntaxNode;
[SyntaxCategory] public closed partial class ExpressionSyntax : SyntaxNode;
[SyntaxCategory] public closed partial class QuerySyntax : SyntaxNode;            // simple, set operation, parentheses, VALUES, TABLE, with clauses
[SyntaxCategory] public closed partial class SimpleTypeNameSyntax : SyntaxNode;   // TypeNameSyntax is a node around it, as in gram.y
[SyntaxCategory] public closed partial class TableReferenceSyntax : SyntaxNode;
// and the categories of the smaller parts of a query (src/Pg.Syntax/Syntax/Nodes)
// with later milestones: TableElement, ColumnConstraint, TableConstraint, AlterTableAction, DefinitionArgument (def_arg),
//   RoleSpec, PrivilegeTarget, ObjectReference, SequenceOption, GenericOption, PartitionBoundSpec, TransactionMode, …
```

- **`SyntaxNode` itself is `closed`** [design] (P, decision log: closed category bases).
  - This blocks external derivation, the same effect as Roslyn's internal constructor.
  - It also lets internal helpers switch exhaustively.
  - An example is the port of `exprLocation` (`PgLocation`, an iterative loop, §3.8; not built yet). The compiler then forces every expression type to be handled.
  - Closed-category membership is frozen within a major (versioning policy, §1.11).
  - **Embedded languages have trees of their own** (U, 2026-12-24). v1 reserves no `ExtensionSyntaxNode`, which the v2 design would have hung into this tree; a closed `SyntaxNode` cannot gain it within 19.x.
- **`Missing{Category}Syntax` is generated for each category** (opt-out per category).
  - It holds one missing `Placeholder` token. Its kind is `IdentifierToken`. (First design: the expected kind if exactly one was expected.)
  - Every exhaustive switch over a category must therefore handle "missing" explicitly.
  - This replaces Roslyn's `IdentifierName(missing)` convention, which does not fit statements, table elements or ALTER actions.
- **`BadStatementSyntax : StatementSyntax`** has `SyntaxTokenList Tokens` (≥ 1 real token). It represents junk at statement start, up to the end of the statement (§4.6).
- **`UnmodeledStatementSyntax : StatementSyntax`** has the tokens of a statement whose nodes come with a later milestone. It is temporary: it goes away with M8.
- **Roots** (closed `RootSyntax`):

```csharp
[SyntaxNode] public sealed partial class StatementListSyntax : RootSyntax        // RAW_PARSE_DEFAULT
{   public partial SyntaxList<RawStatementSyntax> Statements { get; }
    public partial SyntaxToken EndOfFileToken { get; } }
[SyntaxNode] public sealed partial class RawStatementSyntax : SyntaxNode          // ↔ PG RawStmt; ≥ 1 of the two present
{   public partial StatementSyntax? Statement { get; }     // null = empty statement (";;")
    public partial SyntaxToken? SemicolonToken { get; }    // null = last statement without ';', or a ';' that is missing (§4.6)
    public bool HasErrors { get; } }                       // §1.6
[SyntaxNode] public sealed partial class TypeNameRootSyntax : RootSyntax          // RAW_PARSE_TYPE_NAME
{   public partial TypeNameSyntax TypeName { get; } public partial SyntaxToken EndOfFileToken { get; } }
[SyntaxNode] public sealed partial class PlpgsqlExpressionRootSyntax : RootSyntax // RAW_PARSE_PLPGSQL_EXPR
{   public partial PlpgsqlExpressionSyntax? Expression { get; } public partial SyntaxToken EndOfFileToken { get; } }   // null: PostgreSQL accepts an empty text here
[SyntaxNode] public sealed partial class PlpgsqlAssignmentRootSyntax : RootSyntax // RAW_PARSE_PLPGSQL_ASSIGN1..3
{   public partial PlpgsqlAssignmentSyntax Assignment { get; } public partial SyntaxToken EndOfFileToken { get; } }
```

`stmtmulti` semantics map onto this shape:
- `SELECT 1;;` becomes `[Raw(Select, ;), Raw(null, ;)]`.
- The trailing empty `toplevel_stmt` after the last `;` is implicit.

The **psql-script root** (plan: Roots and Script API; not built yet) is the fifth root. It holds a script's statements and its `PsqlMetaCommandSyntax` nodes (raw arguments, full fidelity) plus EOF. Its exact shape, including how a segment that psql transforms before sending (§8, `Pg.Syntax.Scripting`) is attached, is specified with the Script API in M9. Full meta-command parsing comes in M11, as a separate model over these nodes, because no new node types may ship within a major (§1.11).

### 1.10 Positions

- All positions and spans are absolute UTF-16 offsets into `Text`; UTF-16 is the native position encoding (§1.11). A diagnostic's `Location` is the exact span of the token or node it concerns: the token that starts at the position, the character there if none does (an escape in a string), and for a comment without its end all of it. It is empty only at the end of the text.
- The PostgreSQL position (`PostgresPosition`, PG's `errposition`) is Kind `Cursor` with position `1 + code points in Text[Span.Start .. offset)`, where `offset` is PostgreSQL's location. It is Kind `None` when PostgreSQL reports no position; no-position is a first-class value, not 0 (R). A lone surrogate counts as one code point.
  - The lexer records whether the text has surrogates. Without surrogates the value is simply `offset − Span.Start + 1`.
  - Otherwise a per-4K-block count of the characters, built on first use, gives each position: O(1) per call after an O(n) build. The `SourceText` has it, so all trees of its parts share it. Nothing rescans from `Span.Start` per diagnostic.
  - `SyntaxTree.ToPostgresPosition` and `FromPostgresPosition` count from `Span.Start`, as PostgreSQL does. If the span begins or ends inside of a surrogate pair, the half in it is a character. A place behind a U+0000 counts as the end. An overload takes a diagnostic's `PostgresPosition` and gives null for "no position". `SourceText` has the same two methods, which count from the beginning of the whole text.
- EOF is located at the end of the visible text (`Span.End`, or the first U+0000), matching flex's `<<EOF>>` with `SET_YYLLOC`, which runs after trailing whitespace and comments.
- **Out-of-domain input** that PostgreSQL can never receive is handled as defined behaviour and is not oracle-tested. Its library diagnostics are marked `IsPostgresCompatible = false` (plan: Lexer, Input domain; [lexer.md](lexer.md) §1.3–§1.4):
  - **U+0000**: the PostgreSQL-visible text ends at the first U+0000 (C-string semantics). EOF is placed there, the rest of the input becomes `NulTailTrivia` (EOF's trailing trivia, §1.5), and one library warning is added. Accept/reject equals raw_parser's on the visible prefix.
  - **Lone surrogates** are treated as U+FFFD (3 UTF-8 bytes) in byte lengths, values and message text, with one library warning. Lexing decisions are unchanged: they are still ≥ U+0080, so identifier characters.
  - **Inputs that crash PostgreSQL.** PG's `exprLocation` recurses without `check_stack_depth`, so an extremely deep left-associative chain whose location an error needs (for example inside a duplicate ORDER BY, TV-063) overflows PostgreSQL's C stack. These inputs are excluded from oracle runs; our result is the iterative `exprLocation` answer (§3.8).

### 1.11 v2-readiness constraints and API-shape decisions

The scope is the user's decision (U, §1). The rules below keep a v2 editable tree possible without breaking v1 users. Their provenance is in the decision log; none of them is a user decision.

**v2-readiness constraints** (P, following from the U scope decision; plan):
- **The public API never exposes the storage**: no token indices, no `TokenData`, no handles, no table types. `SyntaxToken`, `SyntaxTrivia` and `SyntaxNodeOrToken` are opaque structs whose members are independent of how trees are stored. An architecture test enforces this (plan: M0 step 4).
- Nodes are classes with properties, the same shape a red layer would have. The closed category hierarchy, the `SyntaxKind` manifest (§2.3) and the diagnostics model (§4.2) are independent of storage.
- All node boilerplate comes from the partial-property node declarations through the generator (§2), so a v2 can generate green/red layers, a factory and a rewriter from the same model.
- Equivalence (`IsEquivalentTo`) and the text APIs (`ToString`, `ToFullString`, `GetText`) are defined by content, not by storage identity.
- The PL plugin contract exposes embedded trees and source maps, never token storage ([pl-plugins.md](pl-plugins.md)).

**Core and Abstractions** (P/R; plan: Pluggable procedural languages). `Pg.Syntax.Abstractions` holds a storage-free kernel (`LanguageSyntaxTree`/`Node`/`Token`: abstract navigation, opaque tokens). The core keeps `SyntaxTree`, the closed `SyntaxNode` (sealed covariant overrides keep typed access non-virtual, §1.6), the `SyntaxToken` struct and `SyntaxKind`. No `TokenData`, token table or token index appears in any public member.

**API-shape decisions taken now so v2 stays non-breaking** (plan; from the v2 design review; proposals, P, or P/R where the decision log says so):
1. **Contextual-keyword model** (P). A token in a name slot always has `Kind == IdentifierToken`, even when its text is a keyword; `LexicalKind` keeps the keyword kind (§1.4). Formatters, classifiers and renames therefore never treat a column named `action` as a keyword. The parser records the fact in the token table (`AsName`, §1.2), so positional APIs (`FindToken`, `GetTokens`) agree with slot access.
2. **NameCategory** (P). Each name slot carries `NameCategory` metadata in the node declarations (`[NameSlot]`, §2.1): ColId, TypeFunctionName, NonReservedWord, ColLabel, BareColLabel or RoleSpec. Classification, quoting helpers and docs use it. What each category accepts unquoted follows gram.y's name hierarchy and the predicates of §3.3:

   | NameCategory | Accepts unquoted |
   |---|---|
   | ColId | IDENT, unreserved, col_name keywords |
   | TypeFunctionName | IDENT, unreserved, type_func_name keywords |
   | NonReservedWord | IDENT, unreserved, col_name, type_func_name keywords |
   | ColLabel | IDENT and every keyword |
   | BareColLabel | IDENT and BARE_LABEL keywords |
   | RoleSpec | NonReservedWord, except that `public` and `none` are special: gram.y compares the dequoted value, so quoting does not make them role names |

   In three slots the category depends on what stands next to the name, so it is computed (`NameSlots`, the one hand-written place for this; P):
   - the first part of a function's name (`FunctionNameSyntax`, gram.y: func_name) is a TypeFunctionName alone and a ColId before a dot;
   - so is the first part of the type of a typed literal (`a.b 'x'`), which is a func_name too, while every other `GenericTypeNameSyntax` begins with a TypeFunctionName;
   - the label of a target is a ColLabel behind AS and a BareColLabel without it.

   Some places need quotes for words that their category accepts, because the words mean something else beside certain neighbours (`NameSlots.DependsOnNeighbours`): `rows` as the window that a window specification starts from, `operator` as the name of a function called at the beginning of an expression, `nulls first`, `GROUP BY cube(a)`, `t.not LIKE 'x'`, `a IS JSON value`. `SyntaxFacts.NeedsQuotes` says yes for eleven of them everywhere, and for about twenty more in one or two kinds of place, because quotes that are not needed do no harm. A test tries every keyword in 183 places, and random keywords in the queries of the corpus: where no quotes are asked, the text means the same as with them. (The first version knew only the eleven; a review found the others. Where a statement has no nodes yet, its names have no category, so more can come with M4 to M8: `GRANT a TO b WITH time TRUE`.)

3. **Text layer** (P). Only CRLF (one break), CR and LF are line terminators: PostgreSQL's and LSP's set, not Roslyn's (U+2028, U+2029 and U+0085 are not breaks). UTF-16 is the native position encoding; `LinePosition` columns count UTF-16 units, UTF-8 bytes or characters (LSP's `positionEncoding`, `PositionEncoding`). A column inside of a character gives its start, and one behind the end of the line the line's end, as LSP says. A column costs at most two blocks of 4,096 units, however long the line is. PostgreSQL cursor positions are 1-based code points within the parsed text (§1.10).
4. **No library algorithm recurses over the tree** (P/R). Covered: `ToFullString`/`WriteTo`, `IsEquivalentTo`, navigation, `Descendant*`, `PgLocation` (the iterative `exprLocation` port) and the validator. They use loops or explicit stacks, because left-associative chains can be 1M levels deep. `LibraryRecursionTests` holds this for the whole library (§5.1). Public recursive walkers (`SqlSyntaxWalker`) guard their depth and continue on a large stack (§5.4).
5. **`IsEquivalentTo(other, EquivalenceMode.Exact | Semantic)`** (P/R). Both modes compare structure: node kinds, slot shapes, missing and skipped tokens; parentheses are structure in both modes.
   - `Exact`: every token and trivia item has the same kind and text.
   - `Semantic`: whitespace and comments are ignored. Keywords compare by kind, so keyword case is ignored; identifiers compare by `ValueText` (`"foo"` ≡ `foo`, `"Foo"` ≢ `foo`); ICONST compares by value (`1_000` ≡ `0x3E8`); strings compare by decoded value (`'a'` ≡ `$$a$$` ≡ `E'a'` ≡ `U&'\0061'`); FCONST and operators compare by text, because PostgreSQL keeps FCONST text (`1.50` ≢ `1.5`).
     A bit string compares by PostgreSQL's value, and operators with a kind of their own by it (`!=` is `<>`).
   - **What `Semantic` promises**: if two texts are equivalent, PostgreSQL's raw parser makes the same tree of both apart from the positions, or it rejects both. `OracleRunner fuzz equivalence` asks PostgreSQL (2026-12-24: 4.1 million pairs, 2.1 million of them equivalent, none wrongly; of the last million, 97 % are texts that PostgreSQL accepts, so that there were trees to compare). It compares whole texts. For a `Statement` alone it takes a look at `HasErrors` as well, because what was skipped before the semicolon is no part of it. It does not promise the reverse: `(a)` is not `a`, and `a AS b` is not `a b`.
   - So these are different, though their nodes, kinds and values are the same: `json_object(a)` and `"json_object"(a)`, which call different functions; a reserved word that recovery read as a name, and the same word in quotes; a token with an error of the lexer or the filter, or in its UESCAPE clause, and one without; a text that ends in an open comment, and one that does not; an assignment of PL/pgSQL in another mode, because only the mode says how many names belong to the variable.
   - Neither the options nor the diagnostics are compared. A default token is equivalent to a default token alone.
   - The comparison is iterative: the raw tokens of both ranges in step, then both trees in step.
6. **The diagnostic ordering representation is internal** (P; the ordering keys themselves are R). The public API exposes only positions, spans and the order of `Diagnostics` (§4.2).
7. **Versioning policy** (P/R).
   - The package major is tied to the PostgreSQL major (19.x). "v1" and "v2" name tree generations, not package versions.
   - Membership of a closed category is frozen within a major; the generator shall check it against the shipped kind manifest (§2.3). New node types arrive only with a new major, because exhaustive switches in consumer code break otherwise.
   - Within a major, fixes and back-patched syntax add optional slots, tokens or alternatives inside existing node types, never subtypes. Option-list elements (DefElem-style alternatives) are therefore modelled generically, as keyword tokens plus an optional value.
   - Each release records the REL_19_STABLE commit it matches.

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

**Rules**, each enforced by a generator diagnostic (`PGSG001–PGSG010`, plus the manifest rules of §2.3, which are `PGSG020–PGSG029`). Assigned so far (M0 step 4): PGSG001 node not `sealed partial`, PGSG002 category not `closed partial`, PGSG003 unsupported slot type, PGSG004 no node base configured, PGSG020 manifest missing, PGSG021 invalid manifest line, PGSG022 kind without a manifest entry, PGSG023 shipped kind removed or renumbered.
- The type is a `sealed partial class` deriving from `SyntaxNode` through categories.
- Exactly one part carries `[SyntaxNode]`. A node has one kind: its class name without `Syntax`. (The first design also had nodes of several kinds. No node needed that.)
- **Slots** are the `partial` property declarations in that part, in **declaration order** (= child order). Allowed slot types:
  - `SyntaxToken`, `SyntaxToken?`
  - `T` or `T?` where `T : SyntaxNode`
  - `SyntaxList<T>`, `SeparatedSyntaxList<T>`, `SyntaxTokenList`
- **Optional** means nullable: `SyntaxToken?` (value-type nullable) or `T?` (NRT annotation; nullable is enabled project-wide). The generator reads it from `IPropertySymbol.NullableAnnotation` (§2.4).
  - Required tokens may be **missing** (`IsMissing`) after recovery.
  - Required nodes may be `Missing{Category}Syntax`, or nodes whose tokens are all missing.
  - Lists are never null.
- **Token kinds**:
  - `[TokenKinds(...)]` lists them as **strings**.
  - Otherwise they are inferred when the property name equals a `SyntaxKind` name (`NotKeyword`, `OpenParenToken`).
  - Strings are used because attribute arguments must not reference generated symbols: the generator cannot see its own output, and `SyntaxKind.X` would bind as an error constant.
  - A slot that is named like a kind of token holds only that kind: `RowKeyword` is ROW wherever it stands (P). A slot for one of several words is named after them (`RowOrRowsKeyword`) or after its role (`QuantifierKeyword`). `OperatorToken` is the one exception: it is the operator, whatever token that is. A test checks the declarations (`NodeDeclarationTests`), and that the keywords which a slot's summary names are those of its kinds.
- **Name slots** (P; plan: API shape decisions): a `SyntaxToken` slot that holds a name carries `[NameSlot("X")]`, where `X` is ColId, TypeFunctionName, NonReservedWord, ColLabel, BareColLabel or RoleSpec (§1.11). `NameCategory` is a hand-written enum; the attribute takes the member's name as a string, as `[TokenKinds]` does, because the generator adds the same attribute to every language. The parser eats such a slot with the matching predicate (§3.3), and the token's `Kind` is `IdentifierToken`. Where the category depends on the parts next to the name (§1.11), the attribute has that of the usual case, and `NameSlots` computes it. `NameSlotTests` compares the categories with the parser: all 499 keywords in every place for a name.
- Attributes are `internal` and `[Conditional("PGSYNTAX_CODEGEN")]`. They are visible to `ForAttributeWithMetadataName`, but no metadata is emitted. The generator adds their declarations to every compilation that uses it (`RegisterPostInitializationOutput`), so each language's assembly gets them without declaring them (P, M0 step 3).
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
               last: upperBound.LastHandle)
    {
        _expression = Adopt(expression);                                                  // sets child._parent, collects the flags
        CheckToken(notKeyword, optional: true, SyntaxKind.NotKeyword);                    // [Conditional("DEBUG")]
        _notKeyword = AdoptToken(notKeyword);                                             // records the parent of a missing token
        // … the other slots, in order
        _upperBound = Adopt(upperBound);
    }

    public partial ExpressionSyntax Expression => _expression;
    public partial SyntaxToken? NotKeyword => OptionalToken(_notKeyword);
    public partial SyntaxToken BetweenKeyword => Token(_betweenKeyword);
    // …
    internal override int DeclaredSlotCount => 7;
    internal override Slot GetDeclaredSlot(int index) => index switch
    { 0 => new(_expression), 1 => new(_notKeyword), 2 => new(_betweenKeyword), 3 => new(_symmetryKeyword),
      4 => new(_lowerBound), 5 => new(_andKeyword), 6 => new(_upperBound), _ => default };
    public override void Accept(SqlSyntaxVisitor visitor) { ArgumentNullException.ThrowIfNull(visitor); visitor.VisitBetweenExpression(this); }
    public override TResult? Accept<TResult>(SqlSyntaxVisitor<TResult> visitor) where TResult : default { … return visitor.VisitBetweenExpression(this); }
}
```

A node with name slots also overrides `GetNameCategory(int index)` (internal).

Generated code for lists:
- `T[] _x` (+ `int[] _xSeparators`) fields; a `TokenRange` for a list of tokens.
- `AdoptList` and `AdoptTokens`, which adopt the elements and separators in a loop.
- `first`/`last` computed as `x.Length > 0 ? x[0].FirstHandle : <next>`.

### 2.3 Aggregated outputs

1. **The whole `SyntaxKind` enum** (`ushort`). C# enums cannot be partial, so the generator owns it. **Its values come from a checked-in, append-only manifest with explicit numbers** (`SyntaxKinds.manifest`, AdditionalFiles; R, tree review), never from computation. Enum constants are compiled into consumer IL, so a computed value (kwlist index, name order) would silently change the meaning of already-compiled code whenever a node or a PostgreSQL keyword is added.
   - Ranges: `None = 0`; token and trivia kinds 1–999; keyword kinds 1000–2999, explicit and independent of kwlist order; node kinds 3000+.
   - Format (M0 step 4): the file is `{KindEnum}s.manifest`, one kind per line as `<number> <Name> [description]`, with `#` comments. The description becomes the enum member's documentation. A name ending in `Token` or `Trivia` must be in 1–999, one ending in `Keyword` in 1000–2999, any other name is a node kind. A keyword's kind is the PascalCase of its text plus `Keyword` (`current_date` gives `CurrentDateKeyword`).
   - Generator errors: a declared node, token or keyword kind without a manifest entry; a renumbered or reused value; a removed entry (deleted kinds stay as `[Obsolete]`).
   - `SyntaxKinds.Shipped.txt` records the kinds of the last release; it is empty until the first one. The generator reports a shipped kind that was removed or renumbered. It shall also check closed-category membership against the file, so that a new subtype of a shipped closed category within a major is an error (versioning policy, §1.11); that is not built yet.
   - The keyword entries are checked by a test against the **vendored REL_19 `kwlist.h`** (`vendor/postgresql/kwlist.h`, AdditionalFiles; a test asserts it is byte-identical to the file at `PG_COMMIT`).
   - The parser's `_LA` kinds are hand-written constants outside the manifest (§1.2).
2. `SyntaxFacts`:
   - `GetKindName(kind)`, `GetKeywordText(kind)` and `IsKeyword(kind)`;
   - `GetKeywordCategory(kind)` and `IsBareLabelKeyword(kind)` from kwlist;
   - `GetNodeType(kind)`, the class of a node's kind (generated), and `GetText(kind)`, the text of a kind that has only one (by hand; `<>` has none, because it is also written `!=`);
   - `NeedsQuotes(name, place)`: whether a name has to be written in quotes in a place of a `NameCategory` (by hand, §1.11);
   - the slot metadata: the `NameCategory` of every name slot, for classification, quoting helpers and docs (§1.11). It is emitted per node (§2.4); `NameSlots` adjusts it where it depends on the parts next to the name. `SyntaxToken.NameCategory` makes it public.

   Two tables are written by hand over these facts: the allocation-free keyword lookup (`Lexing/KeywordTable.cs`; [lexer.md](lexer.md) §9.8: lengths 2..17, any char ≥ U+0080 rejected before ASCII-only folding, as in `ScanKeywordLookup`) and the table of the parser's name predicates (`ParserKinds`, §3.3).
3. Visitors and walker:
   - `SqlSyntaxVisitor` (void) and `SqlSyntaxVisitor<TResult>`, with one `Visit{Node}` per concrete node and `DefaultVisit`. They are generated.
   - `SqlSyntaxWalker`, which visits the children in slot order and guards its depth (§5.4). It is written by hand (P; the plan has the generator emit it): its `DefaultVisit` goes through `ChildNodesAndTokens`, so it needs no code per node.

### 2.4 Incremental generator implementation notes

```csharp
[Generator] public sealed class SyntaxGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext ctx)
    {
        var nodes = ctx.SyntaxProvider.ForAttributeWithMetadataName("Pg.Syntax.SyntaxNodeAttribute",
                        static (n, _) => n is ClassDeclarationSyntax, static (c, ct) => NodeModel.Build(c, ct))
                    .WithTrackingName("Nodes");
        var categories = ctx.SyntaxProvider.ForAttributeWithMetadataName("Pg.Syntax.SyntaxCategoryAttribute",
                        static (n, _) => n is ClassDeclarationSyntax, static (c, ct) => CategoryModel.Build(c, ct));
        var keywords = ctx.AdditionalTextsProvider.Where(static f => f.Path.EndsWith("kwlist.h"))
                        .Select(static (f, ct) => KeywordModel.Parse(f.GetText(ct)!));
        var manifest = ctx.AdditionalTextsProvider.Where(static f => f.Path.EndsWith("SyntaxKinds.manifest")
                                                                   || f.Path.EndsWith("SyntaxKinds.Shipped.txt"))
                        .Select(static (f, ct) => ManifestModel.Parse(f.Path, f.GetText(ct)!));
        var heads = nodes.Select(static (n, _) => n.Head)      // (Namespace, Name): equal after a slot edit
                    .WithTrackingName("Heads");
        ctx.RegisterSourceOutput(nodes, Emit.Node);                 // {Name}.g.cs per node, with its slot metadata
        ctx.RegisterSourceOutput(categories, Emit.Category);        // ctor + Missing{Category}Syntax
        ctx.RegisterSourceOutput(heads.Collect().Combine(categories.Collect()).Combine(keywords.Collect())
                                     .Combine(manifest.Collect()), Emit.Aggregates);   // SyntaxKind, facts, visitors
    }
}
```

This is a sketch. The generator also reads which language the assembly implements from `[assembly: SyntaxLanguage]`; without that attribute it does nothing.

- **Project setup** (`src/Pg.Syntax.Generators`, a development-only package):
  - The generator targets `netstandard2.0`, with `IsRoslynComponent` and `EnforceExtendedAnalyzerRules`.
  - It references the oldest `Microsoft.CodeAnalysis.CSharp` with partial properties (plan: Solution layout), which is 4.12, also the minimum for `IPropertySymbol.IsPartialDefinition`.
  - That API predates C# 15 and has no `SyntaxKind.ClosedKeyword`, so the generator detects the `closed` modifier by its token text.
  - Polyfills: `IsExternalInit` and a hash combiner. netstandard2.0 has no `System.Index`, so the generator's own code uses no list patterns or `^` indices.
- **Models are equatable records** of strings and `EquatableArray<T>`. Examples: `NodeModel(Namespace, Name, Slots, Diagnostics)` and `SlotModel(Name, Accessibility, Shape, Type, Optional, ElementType, TokenKinds, NameCategory)`.
  - No `ISymbol`, `SyntaxNode` or `Location` is stored.
  - Diagnostics carry an equatable `LocationInfo` (path, TextSpan, LinePositionSpan) that is converted at output time.
  - **The aggregates see only the narrow projection** `NodeModel.Head = (Namespace, Name)`, so editing a slot regenerates only that node's file, not `SyntaxKind`, the facts or the visitors. Per-slot metadata (`NameCategory`) is emitted in the node's own file.
- Slot order comes from the attributed `ClassDeclarationSyntax` member order.
- **Optionality comes from `IPropertySymbol.NullableAnnotation`** (`Annotated`) for node slots and from `Nullable<T>` for `SyntaxToken?`. `ToDisplayString(FullyQualifiedFormat)` drops nullable reference annotations (the format sets only `EscapeKeywordIdentifiers` and `UseSpecialTypes`), so type texts use `FullyQualifiedFormat` plus `IncludeNullableReferenceTypeModifier`.
- Output is emitted with an indented `StringBuilder`, never with `SyntaxFactory`. Output is deterministic: aggregates are sorted by name.
- **Tests**:
  - snapshot tests (Verify.SourceGenerators), including a node with an optional node slot (`T?`) and one with a name slot (not built yet; so far direct assertions on the generated text);
  - an incrementality test: run twice with `trackIncrementalGeneratorSteps: true`, edit one slot of one node, and assert that the other nodes' steps and the aggregate step are `Cached`/`Unchanged`;
  - manifest tests: a missing entry, a renumbered or reused value, a removed entry, and a new subtype of a shipped closed category (not built yet) each produce their generator error; the keyword entries match `vendor/postgresql/kwlist.h`;
  - a compile test of the generated code with `TreatWarningsAsErrors`.

---

## 3. Parser infrastructure

### 3.1 State

```csharp
internal sealed partial class Parser                           // the main fields
{
    SyntaxTree _tree; TokenData[] _tokens; int _pos;
    int _visibleEnd;                                           // the EOF index, or a "virtual EOF" (§5.2)
    int _limit;                                                // that, or the token before which a missing one is inserted (§4.4)
    int _last;                                                 // the token shifted last, for Trigger.LastShifted (§3.8)
    SyntaxKind _cur;                                           // parser kind at _pos, or of the token inserted there
    SyntaxNode[] _nodes; int[] _separators;                    // list building (§3.6)
    List<ParseDiagnostic>? _errors, _warnings;                 // in the order of detection (§4.2)
    int _lr = 1;                                               // bison stack emulation (§3.7)
    int _depth; bool _stackLow;                                // RD recursion depth, and that the stack ran low (§5.1)
    bool _stopped; ParseErrorCode _stopReason;                 // every token is the end of the input now (§5.2)
    bool _trial; List<Edit> _edits;                            // an attempt with corrections is running, and these (§4.4)
    bool _recovering; int _knownError; Stack<int> _groups;     // the last parse of a faulty statement (§4.3 to §4.7)
}
```

- The missing tokens belong to the tree (§1.3). There are no terminator counters: §4.5 says what does their work.
- Every parse makes a parser object of its own. The first design rented parsers from a `[ThreadStatic]` single-slot cache with warm buffers. That is a tuning step and not built yet. If it comes:
  - A parser goes back to the cache only after a normal completion; one that saw an exception is dropped.
  - Returning it clears every node reference its stacks still hold (§3.6), so the cache never keeps a tree alive.
- All tokens are pre-lexed. So, unlike Roslyn, there is no sliding token window.

### 3.2 Cursor: Current, Peek, EatToken, TryEat

The cursor has the operations of the plan's list (Current, Peek, EatToken, EatToken(kind), TryEat). `EatToken(kind)` is called `Expect` in the code.

```csharp
SyntaxKind _cur;                                   // Current
SyntaxKind Peek(); SyntaxKind PeekSecond();        // parser kind one and two parser tokens ahead (UESCAPE-clause and skipped tokens passed over), EOF from _visibleEnd on
int EatToken();                                    // shifts the current token, also on bison's stack (§3.7); returns its index
int Eat();                                         // the same; returns its handle
int EatName();                                     // the same for a name: sets AsName
int EatOptional(SyntaxKind kind);                  // its handle, or TokenHandle.None
bool TryEat(SyntaxKind kind);
int Expect(SyntaxKind kind);                       // its handle, or a syntax error and a missing token
int ExpectOneOf(params ReadOnlySpan<SyntaxKind> kinds);
int ExpectColId(); int ExpectColLabel();           // name slots
```

- Handles are plain `int`. `SyntaxToken` structs exist only on the public API side.
- `EatToken` skips tokens flagged `UescapeClause` (§1.2), so the U& token and its clause are one parser token.
- A name is only eaten after a name predicate of §3.3 has accepted the filtered kind, so `_LA` tokens are never names (plan). `EatName` sets the token's `AsName` bit (contextual-keyword model, §1.11).
- A missing token is not counted on bison's stack, but one that a correction inserts is: the grammar sees it (§4.4). `_pos` is then the token of the text before which it stands.
- While recovering, `Expect` can skip a few tokens to one of the expected kind (§4.5).
- Error paths are `NoInlining` methods, which keeps the hot methods small.

### 3.3 Keyword-category predicates

`ParserKinds` has a table with one byte per kind, which is filled once from the keyword facts. The `_LA` kinds are in no category, so name predicates, which test the filtered kind, never accept an `_LA` token (plan). Each predicate is a single AND:

| Predicate | gram.y |
|---|---|
| `IsColId` | `IDENT \| unreserved_keyword \| col_name_keyword` |
| `IsTypeFunctionName` | `IDENT \| unreserved_keyword \| type_func_name_keyword` |
| `IsNonReservedWord` | `IDENT \| unreserved \| col_name \| type_func_name` |
| `IsColLabel` | `IDENT \| all four categories` |
| `IsBareColLabel` | `IDENT \| bare_label_keyword` |

`IDENT` includes UIDENT (`U&"…"`, with or without a UESCAPE clause). These predicates are the parser side of `NameCategory` (§1.11); RoleSpec is NonReservedWord plus the `CURRENT_ROLE`, `CURRENT_USER` and `SESSION_USER` keywords, with the `public`/`none` handling in its action. The FIRST sets used by dispatch (`IsAExprStart`, `IsBExprStart`, `IsCExprStart`, `OtherStatementStarts`) are hand-written, over `KindSet` constants. A **test compares each one with the FIRST sets that GrammarTools computes from gram.y** (`ParserFirstSetTests`).

### 3.4 Lookahead and linear time

- **Lookahead uses `Current`, `Peek(n)` and FIRST sets, within Bison's read horizon** (plan: grammar-spec lessons). No decision may depend on a token Bison has not read when it makes the same decision. Peeking further is harmless for diagnostics, since lexing is eager and raises are keyed by RaiseIndex (§4.2), but it must not decide anything.
  - Keyword versus name is decided on `Current` plus `Peek(1)`. Contexts that share a merged LALR state share the decision; for example SET is never an alias after UPDATE, DELETE FROM or MERGE INTO (plan: Parser).
  - **Shared prefixes are parsed once and then branched on** (plan): `func_name '(' func_arg_list … ')'` is parsed once, and only the token after `)` (`Sconst` or not) separates a typed literal from a function call. Jumping over a bracket group to decide in advance is not used.
- **Parentheses are parsed in a single pass** with `ParseParen(allow ⊆ {Select, Expr, Row, List, Join})` (plan): a select absorbs as many parentheses as it can, and the decision is made at the first token that is not `(` and after each inner `)`. There is no scan-ahead and no decision that looks *into* nested groups, so no decision recurses over the bracket structure, whose depth YYMAXDEPTH does not bound. `insertSelectOptions` looks through parenthesized selects and keeps PostgreSQL's check order. In the code this is two procedures, `ParseParen` in expressions and `ParseFromParen` in FROM ("M2 spike findings").
- Bracket partners in `Aux` serve recovery (what a pair of parentheses holds, §4.5, and where a statement ends, §4.6), not grammar decisions; the same filter pass records the bracket depth for the large-stack preselection (§5.1).
- Expressions use precedence climbing that reproduces Bison's resolution; `b_expr` is a restricted mode (plan: Parser, Expressions; procedures in `docs/grammar-spec`).
- Left-recursive gram.y lists become loops. Right-recursive rules become recursion; GrammarTools enumerates the right-recursive cycles. RD never recurses without consuming a token. Every step of a loop shifts a token, skips one, or inserts a missing comma, which happens at most once per token (§4.5); there is no separate guard like Roslyn's `IsMakingProgress`.
- The validator shall check the lookahead budget: each `Peek` distance stays within what its decision procedure declares (§1.1 invariant 7; not built yet).

### 3.5 No reset points

There is **no `ResetPoint` in grammar code** (plan): no procedure speculates or backtracks, because shared prefixes are parsed once and then branched on (§3.4). The parser starts again in two cases, and neither is a decision of a procedure:
- **A statement with an error** (§4.3): for every attempt with a correction, and for the last parse. `Rewind` goes back to the beginning of the statement. It clears the `Skipped` and `AsName` bits of its tokens, removes its missing tokens, and restores the list stacks (§3.6) and the height of bison's stack. The errors found so far stay.
- **The large-stack retry** (§5.1), which parses the whole text again from a pristine token table.

Within one parse the bits, the missing tokens and the diagnostics only grow. One exception: the nodes of the parts of a statement without nodes of its own are dropped, and their missing tokens and the bits of their tokens with them (`Unmodeled`, `ForgetNames`).

Every node of the tree is adopted exactly once, by its final parent, so parent wiring in the generated constructor is final. The one exception is `f(1) 'x'`, where arguments move into a type's modifiers ("M2 tree findings"). The nodes of a first parse are dropped as a whole. The validator still checks parent consistency on every test tree.

### 3.6 Pooled builders

- Lists are built on two shared **stacks with marks**: `SyntaxNode[]` for elements and `int[]` for separators.
- Recursive descent completes inner lists before outer ones (LIFO), so nested lists simply push above their parent's elements.

```csharp
NodeListMark nodes = BeginNodes();
Add(ParseTargetEl());
while (EatComma(Element.Target)) { Add(ParseTargetEl()); }     // EatComma adds the separator; while recovering it can be a missing one (§4.5)
Separated<TargetElementSyntax> targets = TakeSeparated<TargetElementSyntax>(nodes);
```

- `TakeNodes<T>` and `TakeSeparated<T>` allocate an exact `T[]`, copying with a cast; a static empty array is returned when the list is empty.
- The stacks live as long as the parser object, that is for one parse, so what is left in them keeps no tree alive. A cached parser (§3.1) would have to clear them.
- Debug assertions check that a list with separators is taken with them, and that there is one separator less than elements.
- Diagnostics and missing lists are created lazily, because they are rare.

### 3.7 LR-depth accounting (YYMAXDEPTH emulation) [bison]

The counter `_lr` mirrors bison's stack entry count (R, plan: "Bison stack-depth accounting"). **It is re-based at every top-level statement**: 1 for the first statement (state 0), 3 for every later one (`[0, stmtmulti, ';']`), and +1 in non-default modes for the shifted `MODE_*` token. A statement that ended in errors never shifts the count of the next one.

```csharp
void LrShift(int token);                                   // ++_lr; at YYMAXDEPTH "memory exhausted" at the shifted token
int  LrMark() => _lr;
void LrReduce(int mark, Trigger trigger = Trigger.Lookahead)   // goto push: _lr = mark + 1
{ /* only an empty rule raises the height; at YYMAXDEPTH "memory exhausted" at the token the trigger names */ }
```

**Discipline**: `LrShift`/`LrMark`/`LrReduce` run at every recursive construct (plan), and inside them at every gram.y nonterminal boundary that the RD code implements, wrapped in `m = LrMark() … LrReduce(m)`. This applies whether the nonterminal is its own method or is inlined, and it keeps each production's contribution exact, because any production can be the innermost one at the limit.
- Tokens push +1 through `EatToken`, which every other eating method calls.
- An ε-nonterminal still costs +1. For example `opt_all_clause` gives `LrReduce(m)` with nothing consumed. `func_expr: func_application within_group_clause filter_clause null_treatment over_clause` pushes four such symbols after `func_application`, whether or not the clauses are present.
- gram.y alternatives that *duplicate* productions, such as `TABLE IF_P NOT EXISTS …` versus `TABLE …`, need no reduce. They differ only in the number of tokens.
- **The base of each list element depends on the list's shape** (left-recursive lists become loops, each element followed by `LrReduce(m)`):

  | gram.y list shape | Base of the elements | Examples |
  |---|---|---|
  | `list: elem \| list ',' elem` | the first at `m`, every later one at `m+2` (list, `','`) | `target_list`, `expr_list` |
  | `list: elem \| list elem` | the first at `m`, every later one at `m+1` | `indirection` |
  | `list: /*EMPTY*/ \| list elem` (ε-based) | every element at `m+1`: the empty list is pushed before the first one | `opt_indirection`, `ColQualList`, `ConstraintAttributeSpec`, `routine_body_stmt_list`, `OptSchemaEltList` |

- Precedence climbing matches bison automatically. The right operand is parsed in a nested call at `left + op`, and the reduction happens on return.
- **Accounting is frozen while `_stopped` is set** (§5.2): nothing can be shifted, `LrReduce` returns at once, and missing tokens are never counted. So the stack cannot run out a second time while the procedures unwind.

**Overflow**:
- Report `memory exhausted at or near "<tok>"` (42601). `<tok>` is the most recently lexed token, as in `base_yyerror`:
  - for a shift, the shifted token;
  - for a goto push, the token given by the trigger policy of that reduction (§3.8). In the **34 consistent states that perform an ε-reduction without needing a lookahead**, it is the last shifted token, unless bison has already read the next token for what stands before ("M2 spike findings"; corrected on 2026-12-23); in every other state it is the lookahead. GrammarTools lists the 34 states (12 ConstraintAttributeSpec, 5 opt_indirection, 3 OptRoleList, 3 ColQualList, routine_body_stmt_list, OptSchemaEltList and others) and asserts the count (plan: Established facts). One of them, state 3387 `c_expr: '(' a_expr ')' • opt_indirection`, lies on the main nesting cycle.
- Then unwind via *virtual EOF* (§5.2) and resync the statement.

**Worked examples** [bison]:
- `SELECT` + `(`×N: the stack is `[0, SELECT, opt_all_clause]` (3) before the first `(`, so the k-th `(` makes 3+k entries. Exhaustion happens at **k = 9 997**.
- In the second statement of `SELECT 1; SELECT ((((…`, the prefix is `[0, stmtmulti, ';', SELECT, opt_all_clause]` (5), so exhaustion happens at **k = 9 995**.
- `SELECT` + `(`×N + `1` + `)`×N: the stack is 3+N after the parentheses, 4+N at `1` and 5+N at the first `)`. State 3387 then pushes the ε `opt_indirection` (6+N) before the next `)` is read. N = 9 994 reaches 10 000 there: `memory exhausted at or near ")"` at the **first** `)`, cursor 10 003 (TV-056). N = 9 993 is accepted (TV-057), the plan's measured maximum for parentheses.

**Verification** (plan: verified by stack-height diffs against a YYDEBUG oracle build and by boundary sentences):
- GrammarTools enumerates every recursive cycle of gram.y, and for each production that contains a recursive slot it generates prefix + nest(N) + suffix sentences.
- The oracle binary-searches the exact failing token, and the test asserts our position.
- **The YYDEBUG trace build is a gate.** For every corpus statement and probe, every shift and every push of an empty rule is compared with the RD's own trace, in order: the height after it, and whether bison had read the next token by then. This catches miscounts without deep inputs. (The first design compared the maximum height between consecutive shifts; "M2 spike findings" says why this is enough. The steps come from the grammar oracle, whose trace equals the trace build's.)
- Per-production probes put each production innermost at the limit where the grammar allows it (a recursive prefix nested to just below YYMAXDEPTH, then the production's minimal sentence).
- The plan's measured nesting maxima (parentheses 9 993, NOT 9 995, unary minus 9 995, array brackets 9 993, function calls 4 996, scalar subqueries 3 329, CASE 1 999) are boundary vectors at the maximum and at maximum + 1 (TV-073).

### 3.8 Porting gram.y action checks

```csharp
// opt_float: '(' Iconst ')' { if ($2 < 1) ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
//            errmsg("precision for type float must be at least 1 bit"), parser_errposition(@2))); }
if (_tokens[number].Aux < 1) Check(ParseErrorCode.FloatPrecisionTooSmall, Trigger.LastShifted, number);   // number: the token whose position it has
```

**Location** follows PG. `PgLocation` is not built yet. Until then each procedure hands on PostgreSQL's location of an operand together with its node (`Operand.Location`), by the same rules ("M2 spike findings").
- `@n` is the first token of the n-th symbol, or no position if that symbol is ε. Our `PgLocation(node)` is the first present token's start, or −1.
- `exprLocation(x)` is a port of nodeFuncs.c on our CST: an exhaustive switch over the closed categories. Examples: the leftmost of operator and left operand for A_Expr; a List uses its first located member; SortBy uses its expression.
  - **It is a loop, not a recursion** (R): it walks down the left-operand and first-located-member spine iteratively. Bison reduces left-associative chains eagerly, so the LR depth stays small while the CST's left spine can be O(n) deep; neither the large-stack preselection nor `EnterRecursion` would catch a recursive walk (TV-063).
  - PG's own `exprLocation` recurses without `check_stack_depth`, so it crashes for far deeper chains. Such inputs are out of domain (§1.10), and our answer is the iterative result.
  - No parser or check code recurses over `SyntaxNode` (plan: "No library algorithm recurses over the tree"). `LibraryRecursionTests` holds this (§5.1).
- `parser_yyerror(msg)` reports `"%s at or near \"%s\""` with the token at the trigger.

**Trigger** (R; plan: "Trigger policy"):
- `Lookahead` is the default.
- `LastShifted` applies when bison reduces the production in a consistent state without reading the lookahead.
- **The policy is keyed by (production, alternative)**, that is by the state in which the last RHS terminal was shifted, and the code path that consumed that token passes it. One production can need both: `TriggerEvents: TriggerEvents OR TriggerOneEvent` is `LastShifted` after `OR INSERT`, `OR DELETE` or `OR TRUNCATE` (states 4019→5239 are consistent), giving `at or near "INSERT"`, cursor 35 (TV-010, TV-059); but after `OR UPDATE` state 4021 reads a lookahead to test for OF, so it is `Lookahead`, giving `at or near "ON"`, cursor 42 (TV-060). The same holds after `UPDATE OF cols`.
- Where Bison reduces a rule in both consistent and lookahead states, the policy is keyed per call site. GrammarTools lists and asserts these rules; today the relevant ones are `RoleId: RoleSpec`, `OptSchemaEltList`, `ColQualList` and `ConstraintAttributeSpec` (plan).
- One trigger analysis serves checks, `parser_yyerror`, WARNINGs and ε-push LR overflow (§3.7).
- GrammarTools derives the policy from `gram.output` (`$default reduce` as the state's only action, followed along the goto chain), emits it per alternative, and flags goto chains that depend on call context.
- Tests, all against the oracle, for every ported check: `<construct><unterminated string>` (the order of the two diagnostics); `<construct>` + EOF and `<construct>` + one junk token (truncated input); and, where an expression can follow, `<check construct>` + a `%nonassoc` chain (§4.2).

**Error position on an erroneous lookahead** (R; plan: "Error position"). At lookahead t, the RD parser reports at the innermost construct whose Bison state has no default reduction for t: an explicit `%nonassoc` error entry or a shift-only state. It must not complete enclosing constructs or run their checks first.
- `%nonassoc` violations (181 explicit-error entries) are reported **inside the operator loop, at detection**, before returning (TV-021, TV-058).
- In a state with several possible reductions, the construct the RD completes must be Bison's `$default` reduction, because that decides which checks run before the syntax error. State 952 has `$default` select_no_parens, with opt_sort_clause only on FETCH/FOR/LIMIT/OFFSET; this decides whether insertSelectOptions runs before the syntax error (TV-013). State 4312 has `$default` qualified_name (check_qualified_name), with func_name only on `(`.
- GrammarTools emits the explicit-error (state, token) table with the check-bearing productions above each entry, and lists every multi-reduce state whose rules carry checks.

**Error sites**: gram.y has 89 `ereport(ERROR)` sites and six textual `parser_yyerror` call sites ([`../grammar-spec/reconciliation.md`](../grammar-spec/reconciliation.md); the plan counts 96 sites as 89 + 7):
- `TriggerEvents`;
- `makeColumnRef`;
- `check_qualified_name`;
- `check_func_name`;
- `check_indirection`;
- `base_yyerror`, the generic syntax error.

The helpers are reached from several productions. `check_indirection` alone is called from six productions (`insert_column_item`, `set_target`, three `c_expr` alternatives, `PLAssignStmt`) and twice inside `makeColumnRef`, which two `columnref` alternatives call. Each (production × helper call) needs its own trigger policy, so GrammarTools enumerates the check sites that way. Every site ships with its milestone area (plan: Parser, Action checks).

**Checks run at their production's reduction point** (R). Bison reduces a check's production as soon as the production is complete, whatever happens later in enclosing constructs. So each check runs at the RD point equivalent to that reduction, and it is skipped only when its own production's RHS contains missing or skipped tokens: an earlier error then explains the construct, and the check could only cascade. RD nodes often merge several productions (lists inside statement nodes, fixed-shape type nodes), so a node-level `ContainsMissing` must never gate a check (TV-059, TV-061).

**Porting checklist per production**:
1. The parse method's doc comment starts with `gram.y: <nonterminal>`, listing several names when nonterminals are inlined (plan: Citations).
2. The FIRST-set or decision predicate.
3. `LrMark`/`LrReduce`, with the list base (§3.7).
4. `EnterRecursion` if the method lies on a recursive SCC of the parser's call graph (§5.1).
5. Node construction.
6. Checks, with their location, their trigger per alternative or call site, and their RHS gate.
7. Where it goes on after an error, if it builds nodes: `EatComma` in a list, `SkipToClause` before a clause, `Expect` of the closing token on every path behind an opening one (§4.5).
8. Unit tests plus oracle sentences.

---

## 4. Error recovery and diagnostics

### 4.1 Contract

For every input s and mode m:
1. `tree.FirstError is null` ⇔ `raw_parser(s, m)` succeeds.
2. Otherwise `FirstError` equals PG's error in message, SQLSTATE, cursor position (`PostgresPosition`, or none), hint and detail.
3. The `IsPostgresCompatible` NOTICE and WARNING diagnostics before `FirstError` equal, as an ordered list, those PG emitted before the error, or all of them on success. The diagnostics cap never drops them (§4.2).

Everything after the first error is best-effort, Roslyn-quality recovery that still uses PostgreSQL wording. Library-only extras never go in Message, Detail or Hint. Library-only diagnostics (`IsPostgresCompatible = false`, e.g. the U+0000 and lone-surrogate warnings) are outside the contract.

### 4.2 Diagnostic ordering model (replaces "publish on first touch")

Every diagnostic carries an internal ordering key `(RaiseIndex, Stage, Sequence)` (R; plan: "Diagnostics and error ordering"; the same key as [lexer.md](lexer.md) §8.3). "Publish when the parser first touches the token" is wrong for no-lookahead reductions; vector `SELECT 1::float(0) 'abc` (TV-008) shows this. The key is internal: the public API exposes only positions, spans and the order of `Diagnostics` (§1.11).

- **RaiseIndex** is the core-token index (`TokenData` is 1:1 with `core_yylex` tokens) that Bison was reading when PostgreSQL raised the diagnostic. For the parser-visible token at core index k, `horizon(k) = k + extra(k)`:
  - `extra(k) = 1` for NOT, NULLS_P, WITH, WITHOUT and FORMAT, and for a U& token (UIDENT, USCONST) without a clause;
  - `extra(k) = 2` for a U& token followed by UESCAPE, whatever comes after it, so a failed merge too;
  - `extra(k) = 0` otherwise.
  - The virtual `MODE_*` token of a non-default mode has horizon −1.
- **Stage** orders the events of one fetch: Lexer < Filter < Parser.
- **Lexer diagnostics** of core token j are keyed `(j, Lexer)`. Unterminated-comment errors belong to the token being lexed when the comment runs out, usually EOF.
- **Filter diagnostics** of the U& token k are keyed `(horizon(k), Filter)`, with Sequence in exact base_yylex event order:
  1. `UESCAPE must be followed…` and `invalid Unicode escape character` (third token);
  2. `str_udeescape` errors (inside the U& token);
  3. the UIDENT truncation NOTICE.

  The lexer errors of the read-ahead tokens k+1 and k+2 sort before them, because their RaiseIndex is at most `horizon(k)` and Lexer < Filter. So for `SELECT 1 U&'x' UESCAPE 'abc` the unterminated string (cursor 24) comes first (TV-062).
- **Parser diagnostics** are keyed `(horizon(t), Parser)`, where t is the lookahead at detection (`Trigger.Lookahead`) or the last shifted token (`Trigger.LastShifted`), per the trigger policy of §3.8. Within one key they are ordered by RD detection sequence.
  - Where a parser error is detected follows §3.8, "Error position on an erroneous lookahead": at the innermost construct whose Bison state has no default reduction for the lookahead, with `%nonassoc` violations reported inside the operator loop. Otherwise, completing a construct runs its checks exactly where Bison reduces, so at the same lookahead a completed construct's checks precede the syntax error that the caller then detects (TV-013).
  - After the first parser error, parser keys are clamped to be monotone. The code needs no clamp for that: it takes the parser's errors in the order of detection (`AddLaterErrors`), which has the same effect.
- **Reachability** (plan): PostgreSQL stops at its first error, so `IsPostgresCompatible` NOTICEs and WARNINGs keyed after the `FirstError` are dropped. With no error, all of them are kept. Error diagnostics after the first are recovery output.
- `Diagnostics` is the stable sort by key. The warnings of this library stand behind everything else. `FirstError` is the first entry with Severity Error.
- **Cap** (`MaxDiagnostics`, default 1000, at least 1; plan: "a bounded heap that never drops anything keyed at or before the FirstError"):
  - Everything keyed at or before the first error is kept, even beyond the cap (TV-067). An error behind the first one is only added while there are fewer diagnostics than the cap.
  - No heap is needed for this. Diagnostics are collected as compact internal records, the parser's in the order of their keys and at most as many as the cap; the lexer's are sorted before the parse.
  - When the cap dropped something, one library diagnostic (`TooManyErrors`, `IsPostgresCompatible = false`) is added (TV-048). It and the other warnings of this library do not count.
  - Public `Diagnostic` objects are created at publication, only for kept records.

### 4.3 A statement with an error is parsed again

*(§4.3 to §4.8 were rewritten on 2026-12-23, when recovery was implemented, and §4.4 was added later that day after a review; Claude's choices, P. §4.9 is of 2026-12-24. The first design let the grammar procedures recover in a single parse.)*

With `ErrorRecovery.Full` every statement is parsed **strictly** first, exactly as with `StopAtFirstError`: at the first syntax error every token becomes the end of the input (§5.2), and the procedures unwind. Then:
- A statement without an error is done. This is the only cost for accepted text: nothing.
- For a statement whose procedures build nodes, **corrections are looked for** (§4.4), and it is parsed **once more from its beginning, now recovering**: with the corrections, and by the rules of §4.5 behind the first error that no correction repairs. The tokens and missing tokens of the earlier parses are forgotten (`Rewind`).
- Any other statement keeps the tokens up to the error, and the rest of it is skipped (§4.6). So does a statement at which bison's stack runs out.

Why the statement is parsed again:
- **The first error cannot depend on recovery.** To recover inside a list, the list has to report the error itself. But bison may run the checks of enclosing constructs before it finds the error (TV-013), and a report from inside the list would come before them. In the strict parse nobody has to decide anything.
- **The error is known while recovering.** At this token nothing in the grammar fits, so a list need not know what can follow it to be sure that something is wrong.
- **Every statement has the first error that PostgreSQL reports for it alone.** This is tested against the parse that stops, on all faulty texts of the corpus.

An error of an action (§3.8) does not disturb the grammar: the strict parse records it and goes on, where the procedures are written for that (those that build nodes). That holds for a data modification in a WITH clause as well, though it has no nodes yet: all checks in it are those of expressions, types and queries.

### 4.4 Corrections (`Parser.Repair.cs`)

Most mistakes are small: a token too many, one that is missing, a reserved word used as a name, a word misspelled, a semicolon forgotten. The rules of §4.5 look at one token and decide what it means. **The parser itself can tell better**: at the error a few corrections are tried, the cheapest first, and the statement is parsed strictly with each of them, as if the text were like that. The one with which the parser gets furthest is taken. Then the same happens at the next error.

**A correction changes what the grammar sees, never the text:**
- it passes over tokens, which become `SkippedTokensTrivia`;
- it inserts tokens, which are missing tokens of the tree. An inserted name that turns out to be a whole expression, table or type becomes a `Missing{Category}Syntax`;
- it reads a reserved word as a name (`FROM order o`, `SELECT id, desc`): the token is an `IdentifierToken` then, as a contextual keyword is;
- it ends the statement: another one begins here, only its semicolon is missing;
- one token can take the place of another one: `WHERE a = 1, b = 2`, `CAST(a, int)`. That is a skip and an insertion;
- it lets two things stand that the grammar refuses although it is clear what they mean: a set operation behind the ORDER BY or LIMIT of a query without parentheses, and `a = b = c`.

**What is tried** (`CollectCandidates`) is at the error, or one or two tokens before it, because PostgreSQL often finds a mistake a little later: in `SELECT c. FROM customers c JOIN …` it takes FROM for the name behind the dot and reports the second `c`. The cost of a correction says how likely the mistake is. It depends on what stands around the error: in a condition a missing AND is likely, in a list a comma; a misspelled clause keyword (`WHER`, `FORM`, `ODER BY`) is nearly free; to pass over a name or a constant is expensive, because something is lost. The keyword of a clause in the wrong place is not passed over alone, or what is left of the clause would become a part of the one before it. A construct that has only begun (`LEFT JOIN` or `CASE` before the FROM or WHERE that was there already) gets everything it needs at once: that is the usual state while somebody types into a query.

**What decides** (`FindBestEdit`):
- A correction with which the statement fits to its end, or for the next 200 tokens, beats one that only gets further. Among those that fit, the cheapest wins.
- If no cheap one fits, the three that get furthest are tried together with a second one behind them. In `SELECT 1 2 3` two commas are missing, and one alone seems no better than passing over the rest.
- A likely correction behind which the next error looks like the same mistake once more counts as nearly fitting: in a list without commas every one of them is missing.
- A correction with which a check of an action fails that did not fail before is rarely what was meant and counts less.
- A correction that does not get at least two tokens further, or to the end of the statement, is none. Then the rules of §4.5 decide.

**Bounds.** Every attempt begins at the statement's first token, because the state of a recursive-descent parser is its call stack. What all attempts of a statement may read is bounded by its length (`AttemptBudget`: about a hundred attempts at a short statement, four at a very long one), and what all attempts of a text may read by the length of the text. Nothing is tried any more when `MaxDiagnostics` errors are found. So recovery stays linear; one error at the end of a VALUES list of a megabyte costs half a second.

**How good it is** is measured (`RecoveryQualityTests`): 30 queries, one mistake at a time in each, some 11,000 texts. 95.6 % of the tokens that are left stand where they stand in the tree of the right query, 2.9 % of the texts have a second error, and the next statement is never lost behind a semicolon. With the rules of §4.5 alone it was 86.3 % and 9.0 %. On 1,181 queries of PostgreSQL's regression tests, which played no part in choosing the costs, it is 93.2 % against 82.1 %.

### 4.5 Where no correction helps: lists, groups and clauses

A token that is expected and not there:
- reports a syntax error, subject to §4.7;
- if a token of the expected kind stands at most five tokens further on, with no comma, clause keyword, closing parenthesis or semicolon in between, what is before it is skipped;
- otherwise it is missing. A node that cannot begin is a `Missing{Category}Syntax`.

**Lists.** After an element without a comma behind it (`EatComma`), at the known error, or at an identifier or constant, which nothing in SQL has behind a complete element:
1. If another element can begin there, its comma is missing.
2. Otherwise what fits nothing is skipped, up to a comma, something that can begin an element, or what ends the list in any case: a clause keyword, the end of the group or statement, or the beginning of a statement.

At any other token the list simply ends, and what is around it decides. A missing comma is inserted at most once per token, so every step makes progress.

**Groups and clauses.** There is no stack of terminator sets. Two rules replace it:
- **A pair of parentheses holds together** (`Aux`, §1.2). If the text closes a group, everything up to there belongs to it: at its end what is left over is skipped, in `a[x y z], b` that keeps `b`. If the text does not close it, the closing token is missing where the group cannot go on, and `(1 + 2 FROM t` keeps its FROM clause. A closing token without a partner fits nothing and is skipped. Corrections can change what belongs together, so the pairs are matched again with them.
- **A clause keyword begins its clause.** Between the clauses of a query (`SkipToClause`), junk is skipped up to the next keyword of a clause that can still come. If there is none before the query ends, the junk is left to what is around the query.

Both look at each token a bounded number of times: what is searched is then skipped, and the range of a search without a result is remembered.

### 4.6 Statement level

- **Missing `;`**: a word that begins statements (also with a second word that says of any other one that it is a name: COMMENT ON, CREATE OR REPLACE, CREATE, ALTER and DROP GROUP, CHECKPOINT with a parenthesis, `UNLISTEN *`, and SELECT with a function called is, like or ilike), not inside a pair of parentheses, and with something behind it with which a statement can go on (`comment AS c` is no statement).
  - At the start of a line, a word that hardly anybody uses as a name (SELECT, INSERT, UPDATE, CREATE, …) always begins the next statement. It can also have been taken for a name before the error is found: in `SELECT * FROM t⏎UPDATE u SET a = 1`, UPDATE is the alias of `t`, and PostgreSQL reports `u`.
    Behind a WITH clause with a comma too many or without its last parenthesis, the word begins the query of that clause. Where the text is skipped up to the end of a statement, such a word ends the skipping, unless the statement can have another one as its part (CREATE, EXPLAIN, MERGE).
  - Any other such word (`show`, `start`, `lock`), or one in the middle of a line, begins one if what follows can be parsed as a statement (§4.4). `… ON CONFLICT (a) UPDATE SET b = 1` stays one statement.
  - `SELECT 1 SELECT 2` is one statement with the alias `SELECT` (TV-018); `SELECT 1 CREATE TABLE t (a int)` recovers as two (TV-064).
- **Junk at the start of a statement**: if a correction makes a statement of it (`SELEC 1`, `) SELECT 1`), that one; otherwise a `BadStatementSyntax` with all tokens up to the end of the statement.
- **Junk after a partial statement**: it is skipped up to the end of the statement and becomes leading trivia of the `;`.
- **A check that fails in a statement without nodes** says nothing against its tokens: the statement keeps all of them.
- **End of the statement** = the first `;` that psql would take for it. psql's tracker is replayed from the statement start: after `CREATE [OR REPLACE] FUNCTION|PROCEDURE`, `BEGIN` increments, `CASE` increments when depth ≥ 1, and `END` decrements. Two deliberate differences, because the rest of the script must not disappear:
  - only matched parentheses count;
  - in a body without its END, the first `;` counts.
- Non-default modes have no statements: trailing junk is skipped.
- **Not yet**: a `BEGIN ATOMIC` body that resyncs at its own `;` (TV-041) comes with the nodes of CREATE FUNCTION.

### 4.7 Cascading-diagnostic suppression

1. After a syntax error no other one is reported before three tokens have been parsed, as bison does it after an error. What comes sooner is most likely a consequence of the first. A token where the skipping ended, or where something was corrected, counts as the place of an error.
2. The recovering parse does not repeat what the strict one has reported, and no two syntax errors have the same token: in `SELECT a FROM t⏎DELETE t` both statements fail at the last `t`.
3. That a parenthesis is not closed is no error if the opening one was missing already.
4. No syntax error is reported at a token that the lexer has already complained about, nor directly behind a literal or comment without an end. That is the end of the text, or the next line if the literal ends at its line (§4.9): there the literal can have swallowed what is missing. If the next line begins like a statement, no error is reported at its second word either, because the first can have been taken for a name.
5. A check is skipped when what it checks has something missing. `WITH TIES` without ORDER BY is not reported while recovering: the ORDER BY may be what was not understood.
6. Lexer and filter errors are never suppressed.

### 4.8 `StopAtFirstError` mode

- The parse stops at the **earliest key** among the lexer and filter Errors and the first parser Error (plan: "a virtual EOF at the earliest key").
  - Lexing is eager, so the lexer and filter Errors are known before parsing. `_limit` starts at the first parser token whose horizon reaches the RaiseIndex of the earliest of them: Bison would raise that error while fetching this token, so the grammar never sees it. Reductions that Bison performs before that fetch still run, so a `LastShifted` check keyed earlier still wins (TV-008).
  - With `Full` the parser goes on behind a lexer error; the keys order what it finds behind it. For that, the horizon of a token is never less than that of the one before it: behind a U& token with a broken UESCAPE clause PostgreSQL has read further than the next token.
- Then every token is the end of the input. Every method unwinds naturally, building nodes with silent missing tokens; nothing is reported at the virtual EOF.
- Diagnostics keyed after the first Error are dropped, so exactly the first Error remains, after the NOTICEs and WARNINGs PostgreSQL reached (TV-047, TV-066).
- The remaining raw tokens become skipped trivia of the real EOF.
- The tree stays complete and round-trips. Lexing stays O(n), because it is eager; parsing costs O(prefix).

### 4.9 A missing quote (`Parser.Quotes.cs`)

*(Decided by the user on 2026-12-24: a string whose quote is missing may end at its line while recovering, by the rule that looks for the right string, and this comes before the missing parts of the API. Later that day the user also decided that a string of several lines may end before the next statement instead, and then that a quote may be put into a line, or be passed over, where another string follows on it. How it is done is Claude's choice, P.)*

Without its closing quote a literal ends at the opening quote of the next one. From there on **text and literals have changed places**, and the last quote of the text is left over: it takes the rest with it. PostgreSQL's error is where the shifted text makes no sense any more, often one or more lines behind the mistake. To end the literal that is left over at its line helps little, because it is the wrong one.

**When.** Only with `ErrorRecovery.Full`, only if the last token of the text is a literal or a quoted identifier without its end, and only at a statement that has a syntax error or that literal. So a literal of several lines is one as long as every quote has its partner. A dollar quote and a comment without an end still run to the end of the text.

**Which literal** (`FindBrokenLiteral`). Candidates are, with the same kind of quote:
- the last two literals before the error and the first one behind it that have a line without its quote;
- the first literal behind the error, and the first one of the statement, whose closing quote **touches a word**. Behind the right end of a string stands a blank, a comma or a parenthesis. Where text and literals have changed places the next string begins there: `'a, 'b'`. A quote at the end of a line counts as well, and so does an operator directly behind the quote, although `'x'||a` is right. The quote that is left over has no other one; it touches a word if that stands directly before it: `SELECT a'`.

**Where it ends** (`FindReadings`). At its line; and a string also behind that, because somebody may be typing a text of several lines, JSON or the body of a function. Then it ends before a line that begins like a statement:
- before the first one behind an empty line;
- or before the first one at all. A string that begins like a statement itself, on its first line or below that, is **a body**. There it is the last such line. Lines that are indented belong to the body, and so do its BEGIN and END.

**A line begins like a statement** (`LiteralLines`), as far as its first word can tell:
- with a word that is hardly ever a name (§4.6), in upper or in lower case. "Select" and "Update" with a capital letter are rather words of a sentence, and so is WITH if no name with AS or a parenthesis follows;
- if it is not indented, with any word that begins statements in upper case, and behind an empty line or a semicolon also in lower case. Behind any other line a word in lower case does it if the text can be parsed as a statement from there up to its semicolon (`ParsesAsStatement`), which has to be less than 2,000 characters away: `comment on column a.b is 'c';` is one, and `set the clock,` is prose. A body is left out: there such lines are the rule.
- Empty lines directly behind the opening quote do not count. A comment behind an empty line belongs to what follows.

**Another literal on the same line** (`FindRepairsInLine`). At a literal that touches a word there are two more kinds of repair:
- `('a, 'b')`: that quote is the opening one of the next literal, and this one ends before what separates them: the first comma, parenthesis, `|` or `=` on its last line, the last one, or AND or OR.
- `(a', 'b')`: if the opening quote of `', '` touches a word too, it is the closing one of a string whose opening quote is missing. It is passed over: an `OtherCharacterToken` that the grammar never sees, in the skipped tokens of the next token. The string that has lost its quote is read as what stands there. This one is tried first, because a word and an empty string can be valid as well (`SELECT a'', 'b'`), but last if text stands behind a quote with a prefix: in `E'a, 'b'` the E is no name.

**Which reading.** The part of the text up to 2,000 characters behind the error, or behind the last of these ends, is parsed with each of them, and as it is. The one with the fewest problems wins, and the first of two that are equal, in the order above:
- A problem is an error, also one that is not reported because of §4.7, no. 4, unless the literal can have swallowed what is missing there. That the quote is missing is one error.
- A line inside of a literal that begins like a statement is an error as well, and one behind an empty line a little more. In a body only the latter counts, once and very little, because a body can have empty lines.
- Three skipped names in a row are no SQL and count as an error, up to three times. An error is one however much is skipped behind it, so a text would be as good as SQL otherwise. To count all skipped tokens would be wrong: in a statement without nodes everything behind the first error is skipped.
- A repair in a line can tear a string that was right: the one of `UPDATE a SET b = 'c, d'` without a semicolon, if the next statement has the mistake. Then what stands between two strings becomes one, and it begins like a body. Directly behind a word it is none.
- One or two literals of several lines count a third of an error each. More count nothing, because a statement can have many that are right.
- In doubt the text stays as it is. So a string of several lines that somebody is typing at the end of a script usually stays whole.
- The comparison ends at the first semicolon behind the error behind which another statement begins, at the very beginning of a line. Where text and literals have changed places, such a semicolon is inside of a literal. One that is a token says that the statement was read as it was meant. END is no such beginning: the body of a function has semicolons before it.
- In a statement of more than 20,000 characters before the error nothing is compared. The literal directly before the error is taken, or the first one behind it.

**Then the text is read again** (`ReadAgain`), at most once for each kind of quote:
- The lexer gets the place of the literal and what is done about it (`QuoteRepair`). If it ends at a line, it gets the line at whose end it may end, and ends it there, or at the end of the next line on which it is open: a string continued over lines (`'a'⏎'b`) ends on the line of the part that has no end. The token has the flags `Unterminated` and `HasLexError`. Everything else in the lexer is as PostgreSQL has it. Two tests compare the tokens with those of a text in which the quote stands there, or another character that fits nothing in the place of a quote that is passed over.
- The tree gets the new token array instead of the old one. The statements before keep their nodes, because up to the literal the tokens are the same. Errors that were found behind the literal are dropped, also those of an earlier statement: they are about tokens that are something else now.
- The statement is parsed strictly once more. **If the line behind the literal begins like a statement, the statement ends there** (`FindEndBehindLiteral`), also while corrections are tried. Otherwise `SELECT 'a;⏎DELETE FROM t;` would be a query with a column called DELETE. If the literal has swallowed a semicolon or was ended before a statement, or an empty line follows, any word that begins statements will do. If not, only one that is hardly ever a name (§4.6), and not one that goes on with a CREATE, an EXPLAIN or an INSERT: in `UPDATE "t⏎SET a = 1` the statement goes on.

**What is reported.**
- The first error and the notices before it are those that PostgreSQL reports for the text as PostgreSQL reads it. They are rendered before the text is read again. So this error can stand behind later ones in the text.
- A warning of this library shows the literal that ends without its quote and says where it ends (`MissingClosingQuote`), or the quote that is passed over (`MissingOpeningQuote`). It is left out if PostgreSQL's error says of this very literal that it does not end, and if the quote or the literal is a part of another one since the text was read for the other kind of quote.

**What it costs.** Nothing for a text in which every quote has its partner. Otherwise the text is lexed once more for each kind of quote. What is parsed to compare readings is at most a quarter of the text and 300,000 characters, and what the attempts at corrections read there is at most two tokens for each token of the text and 200,000. Lines that are tried as statements have a budget of their own, a quarter of the text and 100,000 characters: a string can have hundreds of lines that begin with `set`. What was found out about a literal is remembered, because up to a thousand faulty statements can stand before it. Nothing is looked for any more behind the last error that is listed (`MaxDiagnostics`).

**How good it is** (`RecoveryQualityTests` for the 30 queries, 304 texts; the regression queries of §4.4 by hand). In each query one quote is missing, opening or closing, and one to three statements follow, some with strings. Before, all statements behind the mistake were lost.

| | 30 queries | 1,803 mistakes in PostgreSQL's regression queries |
|---|---|---|
| A statement behind it does not have its nodes | none | 0.0 to 0.1 % |
| There is a second error | 1.3 % | 4 to 5 % |
| Of the other tokens in the statement stay in their place | 75 to 82 % | 80 to 84 % |

What is lost is the rest of the line if no other string follows on it. If a semicolon is inside of a real string on it, what is left of the line is skipped and stands before the next statement.

**While somebody types** a string of several lines in the middle of a script (`Typing_a_string_of_several_lines_leaves_the_next_statements_where_they_are`, a ratchet; the other numbers by hand, with programs of two reviewers, 2026-12-24). The scripts are 79 made of PostgreSQL's test statements or written for this, and 33 that a second reviewer wrote to find weaknesses: dense and loose, upper and lower case, with comments, DDL, German and English prose, JSON, YAML, HTML, CSV and bodies in quotes. The rules were changed after what both sets showed, so expect a little less on other texts.

| Of the statements behind, these are lost | 79 scripts | 33 scripts |
|---|---|---|
| a string is typed, no semicolon yet | 0.1 % | 0.4 % |
| the same with the semicolon | 0.1 % | 0.2 % |
| one quote is deleted, also with another mistake elsewhere | 0.1 % | 0.2 % |
| one quote is deleted, with another mistake in the same statement | | 0.1 % |

- Before the rules had what the second review found, 6.7 and 5.7 % were lost in the first two rows of the 33 scripts, and 1.3 % in the last one. In a check with 40 scripts of PostgreSQL's statements that had played no part, it was 1.7 and 1.0 %.
- No right string of several lines was cut while a string was typed in the 79 scripts, nor in 2,889 texts with a mistake beside the right string and the missing quote behind both. With one quote deleted and other mistakes close by, 2 to 6 % were.
- On 35 scripts made of the tests of PostgreSQL's extensions, taken when the rules for a line stood, one quote deleted leaves a second error in 3 % of the texts instead of 12 %, and the warning is at another string in 9 % instead of 43 %.
- A third reviewer measured 56 scripts of their own, which had no part in the rules, against the version without the repairs in a line. With each quote deleted in turn (2,004 texts) 84 % of the tokens in the faulty statement stay in their place instead of 67 %, there is a second error in 5 % of the texts instead of 10 %, and the warning is at the right string in 63 % instead of 24 %.
- **An apostrophe in a string** (`'it's'`, 1,764 texts) gains less: 73 % instead of 69 %, and a second error in 10 % instead of 15 %. PostgreSQL's error is right behind the apostrophe there. The warning is at that string in 6 % only: what is left over is a quote too many, and the one that opens no string is a later one.
- The price: a string can also swallow lines that were meant as SQL, and with them a second mistake (`HAVING count(*) 1 > 5`), if they stand between the missing quote and the next statement. About every fifth mistake in the same statement is not reported.
- It can also swallow FROM and WHERE, up to the next string of the query, if it has swallowed a comma and a parenthesis on its own line: `f(a, 'x) AS b,⏎ c⏎FROM t⏎WHERE d = '2020-01-01'`. Two missing tokens are more errors than a string that ends too late. Of 3,738 closing quotes deleted in PostgreSQL's queries of several lines, 1,440 texts are better than without the repairs in a line and 43 worse, 16 of them in this way. The two remedies that were tried cost more elsewhere.

**Not found** are:
- two quotes of different kinds that are missing close to each other;
- a mistake behind which PostgreSQL finds a valid statement first;
- a mistake with an apostrophe behind it in a comment or in a `$$` body. In the shifted text it is a quote. Then every quote has a partner, or a dollar quote is left over.

What is left is rare, or the text does not say it: in `WHERE b = 'x⏎GROUP BY a` nobody can tell whether the second line belongs to the string.

---

## 5. Stability

### 5.1 Recursion guard and large-stack fallback

(As built on 2026-12-24. Choices are P; they and what differs from the first design are in `docs/planning/decisions.md`, "the stack safety".)

```csharp
private bool EnterRecursion()
{
    if (++_depth > _uncheckedDepth && (_depth > _maxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack()))
    {
        _depth--;
        if (_isLastRun) EndTooDeep();                               // StatementTooDeep, and the parse goes on behind the statement
        else if (!_stopped) { _stackLow = true; Stop(); }           // virtual EOF (§5.2); the parse is done again
        return false;
    }

    return true;
}
```

`EnterRecursion` is called only at grammar-cycle entry points: a_expr/b_expr/c_expr levels, select_with_parens, stmt in routine bodies, table_ref, json/xml constructs, and so on (16 procedures). Two tests hold that every circle of calls passes through one: `ParserRecursionTests` reads the parser's source, and `LibraryRecursionTests` the compiled methods of both assemblies, with overrides, delegates and generated code. The cross-check with GrammarTools' list of cycles is not built.

**When the stack runs low**, nothing is thrown:
- `EnterRecursion` returns false, and every token is the end of the input from then on. The caller returns a missing node, so the parse unwinds without exceptions.
- The driver (`Run`) discards the result and **runs the parse once more on a thread with a large stack** (`LargeStack.TryRunParse`). It starts from the tokens as the lexer made them: the marks of the first run are cleared, and a new parser with a new tree has no missing tokens and no diagnostics.
- That is the last run. Where its stack is not enough either, or where no thread can be started and the parse runs on the caller's stack, **the statement ends there with `StatementTooDeep`**. It is treated like one that exhausts bison's stack: its rest is skipped, and the next statement is parsed.
- `StatementTooDeep` is an error of this library (`IsPostgresCompatible` is false), so `HasErrors` is true: the tree is not complete, though PostgreSQL may accept the text.
- **Behind that place nobody knows what PostgreSQL says** (confirmed by the user, U, 2026-12-25). So `StatementTooDeep` is the `FirstError` then, and notices behind it are not listed. Only an error that PostgreSQL finds before it comes first. (The first version put PostgreSQL's error from a later statement in front, although PostgreSQL might never get there.)
- An attempt at a correction (§4.4) that ends for want of stack has found no mistake. If it got behind the error it was made for, it counts as fitting. The same holds for bison's limit. In 20,000 random faulty texts with little stack about ten have a syntax error that the parse with enough stack does not have; none has a false first error.
- If the caller has no stack left to begin with, and there is no thread, the whole text is skipped.

**The size** (`ParseOptions.LargeStackSize`): 256 MB, and 64 MB in a process of 32 bits. 0 or less means that no thread is ever started, and less than 1 MB counts as 1 MB. (Linux takes a size of 16 KB literally. .NET cannot even run the method there that would find out that it is too small, and the process ended. CI found that on the first day.) It is address space; memory is only used for what the parse needs.
- **The bound is measured and tested**: `StackSafetyTests` parses the 583 sentences of the depth suite that PostgreSQL accepts, in which each recursive rule of gram.y is nested as deeply as bison's limit allows, and every fifth of the others, on a quarter of the large stack (a debug build with 32 bits on a half). The most is needed by `JSON_ARRAY(JSON_ARRAY(…` with 5,000 levels: 19 MB in a release build (also in code that .NET has not optimized yet), 33 MB in a debug build. Two constructs nested in each other need a little more, 36 MB in a debug build for `(CASE (CASE …`. A guarded level takes up to 5 KB, in a debug build up to 9 KB. (The first design had estimated 1 KB for each of five frames per symbol.)
- **There are at most one and a half guarded levels for each symbol on bison's stack**, so never more than 15,000: in `NOT (NOT (…` three procedures ask for stack where there are two symbols. The hard cap (`_maxDepth`) is twice bison's limit, which no text reaches. It is for a runtime that does not know how much stack is left. In a browser it is 400: that holds about 400 parentheses, or 130 of `NOT (`. (The first version had bison's limit plus 64, measured with single constructs. A review found that statements PostgreSQL accepts were rejected then, from 3,354 levels of `NOT (` on. `StackSafetyTests` nests every pair of 28 constructs now.)
- The proof covers all recursion because nothing else recurses: `PgLocation` and every walk inside the parser are loops (§3.8), and no decision looks into bracket groups (single-pass `ParseParen`, §3.4).

**The stack probe**: `Run` asks `TryEnsureSufficientExecutionStack()` before the first token and goes to the large stack at once if the answer is no. The first four guarded levels are not checked: they fit in what the probe guarantees (`Little_stack_is_enough` parses nested texts on a stack that is nearly used up; the first version had 20, and 19 nested calls overflowed it).

**Preselection**: a text with more than 200 nested brackets and more than 16K tokens starts on the large stack. A thread costs about 0.2 ms. A normal stack (1.5 MB) holds from about 350 levels of `JSON_ARRAY(` to 1,300 parentheses, and 200 of those parse in 0.06 ms, so for a short text it is cheaper to try. Only for a long one is it a pity to do it twice. (Confirmed by the user, U, 2026-12-25; the plan had the first condition alone, and counted prefix operators too. A run of those, like `NOT NOT NOT`, can cost a second parse.)

**The threads** (`LargeStack`):
- The worker catches everything, and the caller gets it: a cancellation, or what `Parse` makes a diagnostic of (§5.3). It allocates nothing for that, because the exception can be that there is no memory left, and a second one would end the process.
- If the thread cannot be started (`OutOfMemoryException`, `ThreadStartException`, `PlatformNotSupportedException`), or in a browser, that means "no large stack". With 32 bits this really happens: a stack of 1 GB cannot be reserved.
- **A semaphore limits how many parses have a large stack at the same time**: one per processor, at most four with 32 bits. Waiting for a permit can be cancelled. A parse in a parse (the comparison of readings, §4.9) does not wait if the parse around it is on a large stack, because that one holds a permit. If it is on the caller's stack, the comparison takes a permit of its own. The semaphore is one of the system: a `SemaphoreSlim` waits for a lock of its own, and an interrupt at that moment lost permits, until every deep parse of the process waited forever.
- **A walker takes no permit** (§5.4). Its methods are code of the user, which can wait for other threads that parse; with permits that could wait forever. So only work that never calls such code holds one, and whoever waits gets a turn.
- **A parse runs no code of the user on that thread**: it is started without the caller's `ExecutionContext`, because handlers of `AsyncLocal` values would run there. The thread of a walker has it.
- An interrupt of the caller (`Thread.Interrupt`) does not end the waiting, because the worker writes to tokens that belong to the caller. It is given back after the permit, and takes effect at the caller's next wait. If it hits .NET at a lock of its own in the middle of a parse, the text is parsed once more.

**Tested without a real shortage**: an internal option limits the depth in place of the stack. In every test run the whole corpus is parsed with limits from 0 to 7. All 16 guarded procedures get the answer no somewhere. The tree is whole each time, and what is listed up to the first error is what the parse with enough stack says. (That found one that left a missing token behind: `IN (…)` and `= ANY (…)`. It had not mattered as long as such a tree was always thrown away.)

**Platforms**: CI runs the tests on Windows and Linux x64, on Linux arm64, and those of the stack in a process of 32 bits on Windows. On osx-arm64 and in a browser nothing has been tried. The library is also published trimmed and as NativeAOT there, and has to give the same answers as with the JIT (`tests/Pg.Syntax.Publishing`; U, 2026-12-25).

How this differs from Roslyn, which throws and degrades the whole file: we must accept everything PG accepts, so we retry rather than degrade. Exceptions are not used for control flow.

### 5.2 Virtual EOF

- `_visibleEnd = _limit = _pos` makes `Current` return EOF. Every loop already terminates on EOF, so unwinding costs O(depth), allocates nothing, and throws nothing.
- It is used for:
  - every syntax error of a strict parse (§4.3); `_limit` is then restored, and the statement is parsed again or its rest is skipped (§4.6);
  - LR overflow, which unwinds to the statement level; `_limit` is then restored, the tokens are skipped up to the end of the statement, `_lr` is re-based (§3.7), and parsing continues;
  - insufficient stack and the hard depth cap;
  - `StopAtFirstError`, at the earliest key (§4.8);
  - future sub-range parsing (PL/pgSQL).
- While unwinding, `_stopped` is set and LR accounting is frozen (§3.7). Nothing is reported at a virtual EOF.

### 5.3 No exceptions, linear time, bounded memory

- The parser never throws on content.
- `Parse` catches every exception except `OperationCanceledException`, including those from the large-stack worker (§5.1). Any other would be a mistake of the parser, or there is no memory left. The caller gets a tree in which the whole text is skipped, with the error `InternalError` over all of it and the exception's type and message as its detail (`Parser.MakeUnparsedTree`; if the lexer fails once more, the text is one token). It has no SQLSTATE and `IsPostgresCompatible` is false, because PostgreSQL says nothing of the kind. (The design had `XX000` and one `BadStatementSyntax`.) In the tests such an exception is not caught (`SyntaxTree.ThrowsOnInternalError`).
- **If there is not even memory for that tree, `OutOfMemoryException` escapes.** The user has accepted this (U, 2026-12-25), and the doc comments of `Parse` name it. The alternative was an empty tree prepared in advance, which would not have the text. A review measured it in a process with a heap of 32 MB that was filled before the call.
- **The only exception that escapes is `OperationCanceledException`**, when the caller's token is cancelled (U; plan). Cancellation is checked every 64K characters in the lexer, every 16K tokens that the parser shifts or that recovery looks at, and before each comparison of readings (§4.9) and each rendered message. A single literal or comment is not interrupted: that is about 5 ms for each megabyte of it. Between the two, the token array is copied in pieces of 4 MB, and the filter and the merging of the errors look every 64K and 16K items.
  - Measured on 2026-12-24 (release build), by recording the time of each check. In texts of 6 to 10 MB the checks are less than 1 ms apart nearly everywhere. The longest time without one is **a pause of the garbage collector**: 137 ms in the median for 8 MB of ordinary SQL, 1.5 ms for 0.1 MB, and more on a busy machine (once 1 s). No check can help there, because the whole process stands still; fewer objects would.
  - Artificial texts have a few longer steps of the parser: 84 ms at the end of a name with three million parts, 93 ms in a sum of 1.2 million terms, 50 ms before the first look at ten million signs in a row, and with a million broken `U&` literals 43 ms in the filter and 60 to 90 ms at the beginning of the parser. The other steps between the lexer and the parser took 35 to 100 ms before they had checks, and take 1 to 13 ms now.
  - An earlier version of this paragraph blamed the copying for all long delays. That was a guess from the outside, and wrong for ordinary SQL.
  - A review found junk that was passed over without any check. Now `CancellationTests` cancels the lexer and the parser separately. When nine of the checks were taken out one by one, it noticed six; the other three (the names of a FROM item, the notices, the comparison of readings) take too little of the time for it. Waiting for a large-stack permit can be cancelled too (§5.1).
- **API misuse and out-of-memory** (decided by the user, U, 2026-11-05): the rule covers all SQL text and all tree navigation. API misuse (a null text, a span outside the text, a dotted-name count outside 1..3) throws the standard `ArgumentNullException`/`ArgumentOutOfRangeException` before doing any work. `OutOfMemoryException` inside `Parse` is caught by the top-level guard and becomes the internal-error diagnostic; elsewhere it may escape.
- **Linear time**:
  - single-pass lexer;
  - O(1) bracket jumps in recovery;
  - single-pass `ParseParen` and bounded `Peek` distances (no speculation, §3.4–§3.5);
  - progress in every step of a loop (§3.4);
  - recovery that looks at each token a bounded number of times (§4.4, §4.5);
  - lazy trivia that is O(gap), position tables built once in O(n), trivia lists materialized once for indexed access (§1.5).
- **Doubling tests use deterministic operation counters** (plan: Verification; not built yet: so far `LexerScalingTests` and `RecoveryTests` give long inputs a time limit): tokens examined, `Peek` calls, trivia characters scanned, and allocations. They cover every pathological generator (deep nesting, long lists, many statements, huge literals, many errors, long operator runs and long comments) and the public APIs too: `FullSpan`, `FindToken` and `FindNode` descents, trivia indexing, `GetTokens` and the `Contains*` queries, on deep chains and long lists (TV-068). The wall-clock ratio `t(2n)/t(n) ≤ 2.3` remains only as a smoke check.
- **Memory**: O(n) tables, plus the diagnostics cap (§4.2).

### 5.4 Deep trees after parsing

- **No library algorithm recurses over the tree** (P/R; plan): `ToFullString`/`WriteTo`, `IsEquivalentTo`, navigation (`Ancestors`, `FindToken`, `FindNode`, `GetNextToken`/`GetPreviousToken`), `Descendant*`, `Traverse`, `PgLocation` (§3.8) and the validator use loops or explicit stacks, because left-associative chains can be 1M levels deep. `ToString` is a substring. `LibraryRecursionTests` holds this for all of the library (§5.1).
- Public recursive walkers guard their depth and continue on a large stack. `SqlSyntaxWalker` (hand-written, recursive by design) asks before every node, as `System.Linq.Expressions` does:
  - when `TryEnsureSufficientExecutionStack()` fails, it continues the current subtree on a large-stack thread, whose size is the tree's `LargeStackSize`. In a very deep tree that thread can start another one. No permit is needed for that (§5.1);
  - where no thread may or can be started, it throws an `InsufficientExecutionStackException` (U, 2026-12-25). This is the one exception to the rule that a tree walk never throws (§5.3): a walk that leaves something out in silence would be worse. It can happen with a text that parses without any problem, because a chain like `a OR b OR …` is as deep for a walker as it is long. A normal thread holds about 3,300 parts of it. `DescendantNodes` and `Traverse` need no stack;
  - exceptions thrown by visitor callbacks on the hop thread are captured with `ExceptionDispatchInfo` and rethrown on the walker's caller, so they never terminate the process;
  - visitor callbacks may therefore run on another thread, which is documented; the iterative `Traverse()` is the alternative for thread-affine code.

---

## 6. Performance plan

### 6.1 Allocation budget (valid input)

| Item | Budget |
|---|---|
| Lexer and cursor per token | **0** heap objects (pooled lexing buffer) + 16 B in the final exact `TokenData[]` |
| Node | 48 B base + 8 B per node slot and 4 B per token slot; typical 64–96 B |
| List | 24 + 8n (`T[]`) + 24 + 4(n−1) (`int[]`), about 0.15 lists/token |
| Trivia, values, keyword lookup, lookahead, predicates | **0** |
| Tree object, root, empty diagnostics | constant |
| **Total** | **set from the M2 measurement** (plan: no per-token heap objects, and per-node bytes within a B/node budget fixed at M2). First measurement, before any tuning (2026-12-23): 110 B/token, 20 of them the lexer's |
| Error paths | about 200 B per diagnostic and 8 B per missing token; not budgeted |

The earlier target of ≤ 64 B/token is dropped: it is not reachable with this layout. DML has about one node per token, not 0.6. `SELECT a, b FROM t WHERE x = 1;` has 12 tokens and about 13 nodes (root, RawStatement, Select, 2 targets, 3 column references, From, RangeVar, Where, Binary, Literal) at 56–72 B each: about 70 B/token for nodes, plus 16 B of `TokenData` and about 6 B of lists, so roughly 90 B/token. Options to lower it, evaluated at M2 against the measurement: token-only leaves (names and literals as `SyntaxToken` slots instead of nodes), and dropping `_tree` from nodes.

### 6.2 Hot-path techniques

The parser is not tuned yet (2026-12-23). Of this list these are still to be tried: the compact kinds, struct strategies for lists, `AggressiveInlining` on the cursor, and the parser reuse.

- Eager lexing into structs; `ref` access; the parser kind cached in `_cur`; optionally the compact `ushort[]` kinds.
- `switch` on `SyntaxKind`, which compiles to jump tables. Predicates are one AND on a static table.
- `int` handles; `SyntaxToken` is only created on the public API side.
- Direct `new` with generated constructors: no virtual calls, LINQ, closures, `params`, or delegates during the parse. Struct strategies are used for lists.
- `AggressiveInlining` on the cursor; `NoInlining` on cold error and recovery paths.
- All node classes are sealed.
- Allocation-free identifier comparisons (`Ascii.EqualsIgnoreCase` on spans).
- Lexer: `SearchValues<char>` and `IndexOfAnyExcept` for runs, plus the allocation-free keyword lookup over a lowercase buffer of ≤ 17 characters ([lexer.md](lexer.md) §9.8).
- Exact arrays are created once. A diagnostics sort happens only when there are diagnostics.
- `[ThreadStatic]` parser reuse.

### 6.3 Throughput targets and justification

These are estimates. The absolute targets are set from the M1 (lexer) and M2 measurements (plan: Verification 6); the plan's own estimates are the first and third below. Measured so far on the natural corpus: the lexer alone 257 MB/s (2026-12-04; [lexer.md](lexer.md), "M1 findings"), lexing with parsing and the tree 83 MB/s (2026-12-23; "M2 tree findings").
- **Lexer: ≥ 300 MB/s.** About 15–20 ns/token at ~6 chars/token, using vectorized runs and a ~4 ns keyword lookup.
- **Parse plus full tree: ≥ 60 MB/s single-threaded.** That is a budget of ≤ 100 ns/token, split as:
  - ~25 ns dispatch and cursor;
  - ~0.6–1 × 60 ns node construction (DML has about one node per token, §6.1, which uses up most of the margin);
  - ~10 ns lists;
  - a margin.
- **Relative target: ≥ 1.0× PostgreSQL `raw_parser`** on the same corpus, measured with the oracle's `pgo_bench` on identical batches. Bison does several table lookups per token, and its actions call `palloc`/`lappend`. RD avoids the table lookups, and .NET bump allocation is comparable to `palloc`.
- **Latency**: < 5 µs for a 200-byte statement (warm).
- **Cold start**: first parse < 150 ms under tiered JIT, documented with ReadyToRun or Native AOT guidance.
- **Scaling**: no shared mutable state, so expect > 20× on 32 cores when parsing per file.

### 6.4 Benchmark design (BenchmarkDotNet)

The plan's Verification 6 is binding; this section details it. Built so far: `LexerBenchmarks` and `ParserBenchmarks` on the statements of the natural corpus, with `[MemoryDiagnoser]` and the columns MB/s and B/token. The rest is not built yet.

**Trimmed and NativeAOT**, measured on 2026-12-25 (win-x64, the machine idle, 1 MB of accepted queries of the corpus):

| | A process with one small query | The first 1 MB | 1 MB when warm | Peak memory |
|---|---|---|---|---|
| JIT | 75 ms | 115 ms | 8.0 ms | 101 MB |
| trimmed | 190 ms | 134 ms | 7.8 ms | 98 MB |
| trimmed, ReadyToRun | 53 ms | 36 ms | 7.9 ms | 85 MB |
| NativeAOT | 12 ms | 18 ms | 13.4 ms | 72 MB |

- NativeAOT is slower when warm because it has no profile of the running program: without dynamic PGO the JIT needs 12.1 ms too. Compiling for speed or for this processor's instructions changes next to nothing. So hot code that is fast without a profile helps there.
- Allocations are the same in all forms, about 7 MB for 1 MB of SQL. `Pg.Syntax.dll` has 654 KB, and 481 KB trimmed for a program that uses most of it.
- **Project**: `benchmarks/Pg.Syntax.Benchmarks`, Release, x64, `[MemoryDiagnoser]` (allocated bytes per operation and Gen0/1/2 collections), with `[DisassemblyDiagnoser]` on demand and `EventPipeProfiler` for allocation investigations.
- **Custom columns**: MB/s, statements/s, ns/token, B/token and B/node. **Retained heap per KB of SQL** comes from a custom harness that keeps N trees alive and compares the heap size after forced collections.
- **Configurations**: Workstation and Server GC; JIT, ReadyToRun and Native AOT; cold start.
- **Corpora** (`[Params]`):
  - short OLTP statements of about 100 bytes;
  - regress, concatenated and per statement; contrib;
  - `pg_dump` of the oracle regression database (DDL-heavy);
  - TPC-H/TPC-DS queries, not committed until their EULA is checked;
  - a generated 10 MB mixed DML script;
  - pathological inputs: 9 000-deep parentheses (large-stack path), a 1M-element `IN` list, a 10 MB literal, 10⁶ statements, a mutated corpus with many errors.
- **Benchmarks**:
  - `Lex`, `Parse`, `ParseStopAtFirstError`;
  - `Parse+DescendantTokens`, `Parse+Visitor`, `Parse+Trivia`, `ToFullString`;
  - end-to-end tasks: validate, extract referenced tables, fingerprint, a linter rule set;
  - `ParseParallel` (`Parallel.ForEach` per file, all cores: GC pressure);
  - `ColdStart`, as a separate process job.
- **Baselines**: PostgreSQL `raw_parser` via `pgo_bench` on identical batches; optionally other .NET PostgreSQL parsers where available.
- **Allocation budgets as deterministic unit tests** (`GC.GetAllocatedBytesForCurrentThread()`): no per-token heap objects, and per-node bytes within the B/node budget fixed at M2.
- **CI gates**: any allocation or operation-count regression fails every run, since both are deterministic. Throughput (±10%, median of 3 runs) is gated only on the recorded reference machine; shared runners report it without failing.
- **Results** are published in the README with the machine specification and a reproduction command. The v1 results are also recorded as the baseline for a potential v2 ([`v2-editable-tree.md`](v2-editable-tree.md)).

---

## 7. Thread safety and immutability

- `SyntaxTree`, nodes, tokens, trivia and lists are **deeply immutable after `Parse` returns**. All public members are safe for concurrent reads.
  - `_parent` and the token table are written only before publication.
  - Publication is a release: the tree reference is returned after construction, plus `Thread.Join` on the large-stack path.
- **Lazy caches are filled with `Interlocked.CompareExchange`, so every reader gets the same instance.** That covers:
  - the lines and the character counts of the `SourceText` (§1.10);
  - the position tables (§1.5) and token→parent (§1.4);
  - the `string?[]` value cache (per-slot `CompareExchange`);
  - the diagnostics sorted by their place (§1.6);
  - the string of a `SourceText` that is a window.
  The structured trivia and the items of long trivia lists are in two `ConcurrentDictionary`s of the tree, which are made when they are needed first (`GetOrAdd`). `ConcurrentReaderTests` asks a fresh tree everything lazy from four threads.
- Parser instances are never shared. `ParseOptions` is an immutable sealed record. Static tables are `readonly` and initialized at type initialization. No locks are taken on hot paths.
- **Determinism**: the same input and options give an identical tree and diagnostics, whichever thread and stack path is used, as long as a thread can be started or the caller's stack suffices. With `LargeStackSize = 0` the place where a statement is too deep depends on the caller's stack. `StackSafetyTests` compares the trees of a direct parse and of one on a large stack.

---

## 8. Public API sketch

The root namespace is `Pg.Syntax` (plan: Licensing and packages); the user decided on 2026-12-24 that the types of the tree are in it (U). The names below are those of the code where the code has them. What it does not have yet is listed in [API not built yet](#api-not-built-yet). So one `using` is enough to parse a text and to walk its tree.

```csharp
namespace Pg.Syntax;

public enum SqlParseMode { Default, TypeName, PlpgsqlExpression, PlpgsqlAssignment1, PlpgsqlAssignment2, PlpgsqlAssignment3 }
public enum BackslashQuoteMode { SafeEncoding, On, Off }
public enum ErrorRecovery { Full, StopAtFirstError }
public enum EquivalenceMode { Exact, Semantic }                      // §1.11

public sealed record ParseOptions
{
    public static ParseOptions Default { get; } = new();
    public BackslashQuoteMode BackslashQuote { get; init; } = BackslashQuoteMode.SafeEncoding;
    public ErrorRecovery Recovery { get; init; } = ErrorRecovery.Full;
    public int MaxDiagnostics { get; init; } = 1000;                  // bounds recovery output only (§4.2); behind it no corrections are tried (§4.4)
    public int LargeStackSize { get; init; } = Environment.Is64BitProcess ? 256 << 20 : 64 << 20;   // 0 = no fallback
    // NB: no standard_conforming_strings option — forced ON in PostgreSQL 19.
    // NB: no NAMEDATALEN or client-encoding option — the input domain is UTF-8 and NAMEDATALEN 64 (plan: Lexer).
    // NB: no language option — ParseOptions has no languages (plan: Pluggable procedural languages).
}

public sealed class SyntaxTree : LanguageSyntaxTree                  // storage-free kernel base (§1.11)
{
    public static SyntaxTree Parse(string text, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree Parse(string text, SqlParseMode mode, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree Parse(SourceText text, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree Parse(SourceText text, SqlParseMode mode, ParseOptions? options = null, CancellationToken cancellationToken = default);
    public static SyntaxTree Parse(SourceText text, TextSpan span, SqlParseMode mode = SqlParseMode.Default,
                                   ParseOptions? options = null, CancellationToken cancellationToken = default);   // a part in place, no copy
    // A new setting goes into ParseOptions, never into these signatures.

    public SourceText Text { get; }             // the kernel's; its Lines are shared by all trees of the same SourceText
    public override TextSpan Span { get; }      // the part of Text that was parsed
    public SqlParseMode Mode { get; }           public ParseOptions Options { get; }
    public sealed override RootSyntax Root { get; }
    public sealed override ImmutableArray<Diagnostic> Diagnostics { get; }   // PostgreSQL event order, then the library's warnings (§4.2)
    public Diagnostic? FirstError { get; }                      // == PostgreSQL's error
    public bool HasErrors => FirstError is not null;
    public SyntaxToken FindToken(int position);                 // Span.Start to Span.End
    public int ToPostgresPosition(int offset);                  // §1.10
    public int FromPostgresPosition(int position);
    public int? FromPostgresPosition(PostgresPosition position);
    public SyntaxTokenEnumerable GetTokens(bool includeMissing = false);   // the tree's tokens in text order, EOF last (struct enumerable)
}

public static class SqlStates                                 // five-character codes of vendor/postgresql/errcodes.txt
{
    public const string SyntaxError = "42601";          public const string FeatureNotSupported = "0A000";
    public const string InvalidParameterValue = "22023"; public const string WindowingError = "42P20";
    public const string ReservedName = "42939";         public const string DuplicateObject = "42710";
    public const string NameTooLong = "42622";          public const string Warning = "01000";
    public const string NonstandardUseOfEscapeCharacter = "22P06";
    public const string CharacterNotInRepertoire = "22021"; public const string InvalidEscapeSequence = "22025";
    public const string InternalError = "XX000";                      // PostgreSQL's, for a literal that is too large; not for a mistake of this library
}

// Pg.Syntax.Diagnostics.Diagnostic is the Abstractions stable-tier type, declared in pl-plugins.md §4 (with DiagnosticSeverity,
// DiagnosticLayer, Location and PostgresPosition). Raw parsing fills it as follows:
//   Id                     stable template id (SyntaxError, MemoryExhausted, FloatPrecisionTooSmall …)
//   Severity               Error, Warning or Notice
//   Layer, Phase           RawParser, null
//   Component, Context     "raw_parser", empty
//   SqlState               one of SqlStates
//   Message, Detail, Hint  exact PostgreSQL errmsg, errdetail and errhint (C locale)
//   Location               a source location: the exact span (token/node), absolute UTF-16 offsets, for tools
//   PostgresPosition       Kind Cursor, Base Statement, 1-based code points (§1.10); or Kind None
//   IsPostgresCompatible   false for library-only diagnostics
//   Expected               library extras for secondary errors; never part of PostgreSQL's fields
```

- **Diagnostic**: the plan fixes the fields (Id, Severity, SqlState, Message, Detail, Hint, Location, `PostgresPosition`, Layer, Phase, `IsPostgresCompatible`); pl-plugins.md adds `Component` and `Context`, which the PL host needs. The type lives in `Pg.Syntax.Abstractions`, and [pl-plugins.md](pl-plugins.md) §4 declares it; this document only says how raw parsing fills it. The design's `DiagnosticId Id`, `int? Position`, `int CursorPosition` and `TextSpan Span` became a string `Id`, `Location` and `PostgresPosition`, so "no position" is Kind `None`, not 0. The ordering key `(RaiseIndex, Stage, Sequence)` stays internal (§4.2).
- **`DiagnosticCatalog`** (in `Pg.Syntax`, namespace `Pg.Syntax.Diagnostics`) lists every diagnostic a parse can have, as a `DiagnosticDescriptor`: id, severity, SQLSTATE, message format, hint and detail. `Find(id)` gives one.
  - The parser and the lexer take their messages from it, so there is no second list. The table of each enumeration of codes is a `switch` without an arm for the rest; the compiler then names a code without a text (CS8509).
  - `{0}` and `{1}` in a format stand for what comes from the text. `NamesPlace` says whether PostgreSQL adds ` at or near "…"` or ` at end of input` (`scanner_yyerror`); that is not in the format.
  - Every id has one format. So the warning about a missing quote became two, and a check that the library cannot decide (`NotDecided`) is something else than a place up to which it parses (`NotImplemented`).
  - 22025 (`ERRCODE_INVALID_ESCAPE_SEQUENCE`) is for `invalid Unicode escape` in `E''` strings; U& strings raise it as 42601. 22021 comes without a cursor from `pg_verifymbstr` after `E''` unescaping, e.g. `E'\x00'`.
  - Tests compare the constants of `SqlStates` with `vendor/postgresql/errcodes.txt`, by code and by name, and every message of the corpus with its format.
  - `Diagnostic.Expected` (what could have stood at a syntax error) is gone (U, 2026-12-24). The plan named it, it was always empty, and that misleads. It can come back with content.
- **Lines**: `tree.Text.Lines`. They are those of the whole `Text`, so line numbers of a segment tree are document lines and agree with its absolute positions. Trees of the same `SourceText` share them; they are found once, when they are asked for first.
- **`GetTokens()`** enumerates the tree's tokens in text order: every present token, then EOF. With `includeMissing: true`, the zero-width missing tokens are interleaved at their positions. Skipped tokens and UESCAPE-clause tokens are trivia (§1.5) and are reached through `GetStructure()`. For a segment tree it yields only the segment's tokens.
- **One text API** (P, 2026-12-24; the M2 API review confirms it): `SourceText` in `Pg.Syntax.Abstractions`, with `Lines` (`TextLineCollection`, `TextLine`, `LinePosition`, `LinePositionSpan`, `PositionEncoding`) and PostgreSQL's positions. This sketch had a `string Text` and a `LineMap Lines` on the tree, and pl-plugins.md `SourceText.GetLines(LineBreaks)`; one had to give way.
- **Left out** (confirmed by the user, U, 2026-12-24; all of them can be added later without breaking anyone):
  - `SyntaxTree.GetText()`: beside `Text` it would be the same for a whole text and another one for a part, where `GetText().AsSpan(node.Span)` is wrong. `tree.Text.Window(tree.Span)` says what it is.
  - `GetRoot<TRoot>()`: a cast of `Root` is shorter.
  - `ParseTypeName`, `ParsePlpgsqlExpression`, `ParsePlpgsqlAssignment`: `Parse` with a `SqlParseMode` does the same.
  - The extension members for `SyntaxKind` and `string` below. An extension indexer with a `TextSpan` does not work on `string` (CS1503, tried with the compiler of SDK 11.0.101), and `kind.KeywordCategory` would give another answer than `token.KeywordCategory` for a name that is a keyword.

Supporting namespaces (the design's `PostgreSQL.Parser.*` renamed to the plan's root, as in [pl-plugins.md](pl-plugins.md)):
- `Pg.Syntax`: `SyntaxTree`, the options, the nodes, `SyntaxToken`, `SyntaxTrivia`, lists, `SyntaxNodeOrToken`, `SyntaxKind`, `SyntaxFacts`, the visitors and `SqlSyntaxWalker`; the kernel types of `Pg.Syntax.Abstractions` share the namespace.
- `Pg.Syntax.Text` (`Pg.Syntax.Abstractions`): `TextSpan`, `SourceText`, `TextLineCollection`, `TextLine`, `LinePosition`, `LinePositionSpan`, `PositionEncoding`.
- `Pg.Syntax.Diagnostics` (`Pg.Syntax.Abstractions`): `Diagnostic`, `Location`, `PostgresPosition`.
- `Pg.Syntax.Scripting`: `SqlScript.Split/Parse`, the exact psql-19 emulator (plan: Script API). **A segment is the sent buffer plus an offset map back to the script**, because psql does not always send a substring of the script: `\;` sends `;`, `:var`, `:'var'` and `:"var"` are interpolated, and meta-commands are removed from the buffer.
  - Verbatim segments (the sent buffer is a substring of the script) are parsed in place with `Parse(text, span)`.
  - A transformed segment is parsed from its sent buffer, and spans are mapped back to the script through the offset map. `PostgresPosition` stays relative to the sent buffer, which is what PostgreSQL reports (TV-065).
  - Segments start where psql would start sending, i.e. after leading whitespace and `--` comments.

C# 14/15 conveniences of the first design (left out, above):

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

The appendix lists 75 vectors: TV-001…TV-055 from the design, corrected in place where marked, and TV-056…TV-075 added from the review and the cross-document checks. They cover:
- round-trip and trivia split, including UESCAPE clauses, continued strings and the U+0000 tail;
- every recovery strategy;
- the ordering model (lexer error versus syntax error versus no-lookahead checks, `%nonassoc` errors, per-alternative triggers, truncated inputs);
- notices and warnings with NAMEDATALEN and UTF-8 truncation, and the diagnostics cap;
- cursor conversion with surrogates;
- YYMAXDEPTH boundaries, including the ε `opt_indirection` push and the measured nesting maxima;
- deep and long inputs, for parsing and for the public APIs;
- modes, script segments, the union, default-value and closed-class semantics, the worker contract, and concurrency.

## 10. File placement

Paths are relative to `src/Pg.Syntax/` unless they name another project (plan: Solution layout). As of 2026-12-23:

| File | Contents |
|---|---|
| `Syntax/SyntaxTree.cs` (with the position tables), `SyntaxNode.cs`, `SyntaxToken.cs`, `TokenHandle.cs`, `SyntaxTrivia*.cs`, `SyntaxNodeOrToken.cs`, `ChildNodeOrTokenList.cs`, `Lists/*.cs`, `SqlSyntaxWalker.cs` | syntax infrastructure |
| `Syntax/ParseOptions.cs`, `NameCategory.cs`, `KeywordCategory.cs` | options and enums |
| `Syntax/Nodes/*.cs` | node declarations with their categories |
| `Syntax/SyntaxKinds.manifest`, `SyntaxKinds.Shipped.txt` | the append-only kind manifest (§2.3) |
| `Lexing/TokenData.cs`, `TokenFilter.cs` | token table and filter ([lexer.md](lexer.md)) |
| `Parsing/Parser.cs` (cursor, stack height, checks, recursion guard), `Parser.Tree.cs` (handles, lists, diagnostics), `Parser.Recovery.cs`, `Parser.<Area>.cs`, `ParserKinds.cs` | parser |
| `Diagnostics/*.cs` | the public catalog of the diagnostics and the SQLSTATEs |
| `Parsing/ParseDiagnostic.cs`, `Lexing/LexDiagnostic.cs`, `Lexing/LexedText.cs` | the internal diagnostics and their texts; the public `Diagnostic` type is in `src/Pg.Syntax.Abstractions/Diagnostics/` |
| `Infrastructure/LargeStack.cs` | the threads with a large stack and their permits (§5.1) |
| `Scripting/` | the psql-19 emulator and `SqlScript` (M9) |
| `src/Pg.Syntax.Generators/SyntaxGenerator.cs`, `Models.cs`, `ModelBuilder.cs`, `Emit.cs` | source generator (development-only package) |

## 11. Items to confirm with the oracle first (M1/M2)

All of them are confirmed. PostgreSQL gave the answers in M0 step 6 (`vectors.pgo`, the depth suite, the action-timing suite), and on every record of the corpus the parser gives the same notices and the same first error ("M2 spike findings"). One of the check sites of item 5 is dead code that no input reaches (gram.y:19785).

1. `BEFORE INSERT OR INSERT ON …` reports at or near `"INSERT"`, cursor 35, because the reduction happens without lookahead, also when the input ends after ON; `BEFORE UPDATE OR UPDATE ON …` reports at or near `"ON"`, cursor 42 (TV-010, TV-059, TV-060).
2. `SELECT 1::float(0) 'abc` reports the float error before the unterminated-string error, and `SELECT 1::float(0)[` reports it too (TV-008, TV-061).
3. Exact YYMAXDEPTH boundaries: the 9 997th `(` in statement 1, the 9 995th in statement 2, the 9 997th `NOT`, the first `)` after 9 994 parentheses (9 993 accepted), and the plan's measured nesting maxima (TV-036–TV-038, TV-056, TV-057, TV-073).
4. `SELECT 1 NOT 'abc` reports only the lexer error, because `1 NOT` is a bare-label alias (TV-006).
5. The trigger policy for all 89 `ereport(ERROR)` sites and the six `parser_yyerror` call sites, per alternative and per (production × helper call), derived from `gram.output`; the 34 consistent ε-reduction states; the 181 explicit-error entries with the checks above them; and the multi-reduce states whose rules carry checks (TV-058).
6. NOTICE and WARNING capture through `emit_log_hook` (`lc_messages = C`).

## Appendix: test vectors

Inputs are JSON string literals (exact, with escapes). M0 step 6 re-records every vector on the real oracle; where the oracle disagrees, the oracle wins.

**Recorded on 2026-12-03** against PostgreSQL 19.0 (`REL_19_0`) by `OracleRunner vectors`, into `tests/Pg.Syntax.Tests/Oracle/vectors.pgo`.
- 64 of the 75 vectors name SQL texts (66 in all, since two name two each). For each, PostgreSQL's outcome, and its position, SQLSTATE and message where the vector states them, are what the vector expects.
- The other eleven have no input for `raw_parser`: TV-053, TV-054, TV-055, TV-069 and TV-073 describe API behaviour or whole corpora; TV-065 is a psql script; TV-074 parses a span of a text; TV-052 contains U+0000; TV-040, TV-067 and TV-072 are megabytes of repetition that test this library's limits. They stay tests of the library.
- Most of what these vectors expect (trivia, tree shape, recovery, later diagnostics) is this library's own behaviour, which no oracle can confirm. PostgreSQL confirms only the first error.

`DocumentVectorTests` has those about the tree and its API: TV-025, TV-035, TV-045, TV-046, TV-049, TV-054, TV-068 and TV-074 (2026-12-24). There `ParseTypeName` and `ParsePlpgsqlAssignment` stand for `Parse` with a `SqlParseMode`, and `tree.Lines` for `tree.Text.Lines`.

**Not possible yet** (2026-12-24), because the vectors need something that is not built:
- Nodes of a later milestone: TV-041, TV-042 and TV-064 (CREATE FUNCTION and CREATE TABLE are `UnmodeledStatementSyntax` nodes), and the second error of TV-059 and TV-060 (behind the first error of such a statement nothing more is reported).
- §5.3: the operation counters in TV-039 and TV-068. In TV-055, the budgets for lookahead and recursion depth (§1.1).
- `SqlScript` in TV-065 (M9).

- **TV-001** · input `"\"/* a /* b */ c */SELECT--x\\r\\n  1 ;\\n\" (Default mode)"`  
  expected: Accepted, no diagnostics. Tree tokens are [SELECT, 1, ';', EOF].
  - SELECT.Leading = [MultiLineComment '/\* a /\* b \*/ c \*/'].
  - SELECT.Trailing = [SingleLineComment '--x', EndOfLine '\\r\\n'].
  - '1'.Leading = [Whitespace '  ']; '1'.Trailing = [Whitespace ' '].
  - ';'.Trailing = [EndOfLine '\\n']; EOF.Leading = [].
  - Root.ToFullString() equals the input.
- **TV-002** · input `"\"\" (empty string)"`  
  expected: `Accepted. Root is a StatementListSyntax with 0 statements. EOF has Span (0,0), no diagnostics, and ToFullString() == "".`
- **TV-003** · input `"\"  -- only a comment\""`  
  expected: `Accepted with 0 statements. EOF.LeadingTrivia = [Whitespace '  ', SingleLineComment '-- only a comment'] (the comment has no newline and runs to the end). Round-trips.`
- **TV-004** · input `"\";;\""`  
  expected: `Accepted. Statements = [RawStatement(Statement=null, ';'), RawStatement(Statement=null, ';')]. No diagnostics. The trailing empty toplevel_stmt is implicit.`
- **TV-005** · input `"\"SELECT 1 2\""` · *changed for plan alignment*  
  expected: Diagnostics = [42601 'syntax error at or near "2"', PostgresPosition Cursor 10].
  Tree (changed on 2026-12-23, §4.4): one RawStatement(Select[1, 2]) without ';', with a missing comma between the targets. Round-trips.
- **TV-006** · input `"\"SELECT 1 NOT 'abc\""` · *corrected by TR-W2*  
  expected: Exactly 1 diagnostic: 42601 'unterminated quoted string at or near "'abc"', cursor 14, raised during base_yylex's read-ahead for NOT. There is no secondary 'syntax error at or near "NOT"'.
  NOT stays plain NOT, because the next token is SCONST, not BETWEEN/IN/LIKE/ILIKE/SIMILAR. NOT is RESERVED_KEYWORD and BARE_LABEL, so `1 NOT` is a valid target with an alias, and the string token carries HasLexError, so suppression rule 3 applies (§4.7).
- **TV-007** · input `"\"SELECT 1 2 'abc\""`  
  expected: 1. [0] = 42601 'syntax error at or near "2"', cursor 10. 'abc is never lexed by PostgreSQL, because 2 is not a lookahead trigger.
  2. [1] = 42601 'unterminated quoted string at or near "'abc"', cursor 12.
- **TV-008** · input `"\"SELECT 1::float(0) 'abc\""`  
  expected: [bison; confirm with oracle]
  1. [0] = 22023 'precision for type float must be at least 1 bit', cursor 17. opt_float reduces in a consistent state before the next token is lexed; check trigger LastShifted.
  2. [1] = 42601 'unterminated quoted string at or near "'abc"', cursor 20.
- **TV-009** · input `"\"SELECT 1::float(0)\""`  
  expected: `Exactly one diagnostic: 22023 'precision for type float must be at least 1 bit', cursor 17. The tree is complete: a typecast whose type name is FLOAT with '(' 0 ')'.`
- **TV-010** · input `"\"CREATE TRIGGER t BEFORE INSERT OR INSERT ON tbl FOR EACH ROW EXECUTE FUNCTION f()\""`  
  expected: `[bison; confirm] FirstError = 42601 'duplicate trigger events specified at or near "INSERT"', cursor 35 (the second INSERT). The TriggerEvents reduction happens without reading ON, so parser_yyerror uses the last shifted token.`
- **TV-011** · input `"\"CREATE TRIGGER error_upd_and_col BEFORE UPDATE OR UPDATE OF a ON main_table\\nFOR EACH ROW EXECUTE PROCEDURE trigger_func('error_upd_and_col');\""`  
  expected: `[regress triggers.out] FirstError = 42601 'duplicate trigger events specified at or near "ON"', cursor 63. The columnList needed the lookahead ON.`
- **TV-012** · input `"\"(SELECT 1 ORDER BY 1) ORDER BY 2\""`  
  expected: `FirstError = 42601 'multiple ORDER BY clauses not allowed', cursor 32. The position comes from exprLocation(sortClause), i.e. the constant 2, not the ORDER keyword. The tree is complete, with one diagnostic.`
- **TV-013** · input `"\"(SELECT 1 ORDER BY 1) ORDER BY 2 garbage\""`  
  expected: 1. [0] = 'multiple ORDER BY clauses not allowed', cursor 32. The check runs during reductions at lookahead 'garbage', before the syntax error.
  2. [1] = 42601 'syntax error at or near "garbage"', cursor 34.
  3. 'garbage' is a second sort item behind a missing comma (changed on 2026-12-23, §4.4).
- **TV-014** · input `"\"SELECT 1 FROM\""`  
  expected: `42601 'syntax error at end of input', cursor 14. The FromClause contains a MissingTableReferenceSyntax with a missing IdentifierToken. There is exactly 1 diagnostic.`
- **TV-015** · input `"\"SELECT a, , b FROM t\""`  
  expected: 42601 'syntax error at or near ","', cursor 11.
  Targets = [a, MissingExpressionSyntax, b] with separators [',', ','] (separator count is n-1). FROM t parses normally. 1 diagnostic.
- **TV-016** · input `"\"SELECT a b c FROM t\""`  
  expected: 42601 'syntax error at or near "c"', cursor 12.
  Targets = [a with implicit alias b, c], separated by one silent missing ','. FromClause(t). 1 diagnostic.
- **TV-017** · input `"\"SELECT (1 + 2 FROM t\""`  
  expected: `42601 'syntax error at or near "FROM"', cursor 15. The parenthesized expression has a silent missing ')', because the text does not close the group and FROM begins a clause (§4.5). FromClause(t) is parsed. 1 diagnostic.`
- **TV-018** · input `"\"SELECT 1 SELECT 2\""` · *corrected by TR-W1*  
  expected: FirstError = 42601 'syntax error at or near "2"', cursor 17. There is one RawStatement without ';': a Select whose only target is 1 with the bare-label alias `SELECT` (a name-slot token: Kind IdentifierToken, LexicalKind SelectKeyword, ValueText 'select'). '2' is a second target behind a missing comma (changed on 2026-12-23, §4.4). Exactly 1 diagnostic.
  SELECT is RESERVED_KEYWORD and BARE_LABEL (kwlist.h), `bare_label_keyword` includes it, and `target_el` has `a_expr BareColLabel`, so `SELECT 1 SELECT` is a valid prefix. The missing-';' recovery is exercised by TV-064 instead.
- **TV-019** · input `"\"SELEC 1; SELECT 2;\""`  
  expected: 42601 'syntax error at or near "SELEC"', cursor 1.
  - RawStatement[0] = Select(1) + ';', with a missing SELECT and the skipped token SELEC (changed on 2026-12-23, §4.4: a misspelled keyword; it was a BadStatementSyntax).
  - RawStatement[1] = Select(2) + ';'. Its kinds and token texts equal those of parsing "SELECT 2;" alone, ignoring the leading trivia of its first token.
- **TV-020** · input `"\") SELECT 1\""`  
  expected: `42601 'syntax error at or near ")"', cursor 1. The statement is Select(1), and ')' is a skipped token before it (changed on 2026-12-23, §4.4: one token too many; it was a BadStatementSyntax with all three). 1 diagnostic.`
- **TV-021** · input `"\"SELECT 1 = 2 = 3\""`  
  expected: `42601 'syntax error at or near "="', cursor 14 (the %nonassoc explicit error entry). The tree recovers left-associatively as Binary(Binary(1 = 2) = 3). 1 diagnostic.`
- **TV-022** · input `"\"SELECT 'abc\""` · *changed for lexer.md (flag name)*  
  expected: `42601 'unterminated quoted string at or near "'abc"', cursor 8. The StringLiteral token is flagged HasLexError and spans to EOF. There is no cascading 'at end of input' error: 1 diagnostic.`
- **TV-023** · input `"\"SELECT 1 /* never closed\""`  
  expected: `42601 'unterminated /* comment at or near "/* never closed"', cursor 10, keyed to the EOF token. The comment is an unterminated MultiLineComment in the trailing trivia of '1'. 1 diagnostic; round-trips.`
- **TV-024** · input `"\"SELECT $a$ never closed\""`  
  expected: `42601 'unterminated dollar-quoted string at or near "$a$ never closed"', cursor 8.`
- **TV-025** · input `"\"SELECT U&'d!0061t!+000061' UESCAPE '!'\""` · *changed for plan alignment*  
  expected: Accepted. The token table holds the five core tokens [SELECT, U&'…', UESCAPE, '!', EOF]; the tree tokens are [SELECT, the U& string token, EOF].
  - The U& token has Text "U&'d!0061t!+000061'", Kind StringLiteralToken, LexicalKind UnicodeStringLiteralToken, Aux '!' and ValueText 'data'.
  - Its trailing trivia is [Whitespace ' ', UescapeClauseTrivia]. GetStructure() on the clause gives the UESCAPE keyword and the string '!', with the space between them as the keyword's trailing trivia.
  - A syntax error at this token would print "at or near" text through the closing quote of '!'. Root.ToFullString() equals the input.
- **TV-026** · input `"\"SELECT U&'wrong: +0061' UESCAPE +;\""`  
  expected: `[regress strings.out] FirstError = 42601 'UESCAPE must be followed by a simple string literal at or near "+"', cursor 33.`
- **TV-027** · input `"\"SELECT U&'wrong: \\\\061';\""`  
  expected: `[regress strings.out] FirstError = 42601 'invalid Unicode escape', Hint 'Unicode escapes must be \\XXXX or \\+XXXXXX.', cursor 18 (at the backslash; no 'at or near').`
- **TV-028** · input `"\"SELECT 123abc;\""` · *changed for lexer.md (flag name)*  
  expected: `[regress numerology.out] 42601 'trailing junk after numeric literal at or near "123abc"', cursor 8. The token is flagged HasLexError, and no further syntax error is reported at it.`
- **TV-029** · input `"\"CREATE TABLE i_am_a_failure() USING \\\"\\\";\""`  
  expected: `[regress] FirstError = 42601 'zero-length delimited identifier at or near """"', cursor 37.`
- **TV-030** · input `"\"SELECT 1 AS \" + 64 × 'a'"`  
  expected: `Accepted, FirstError = null. Diagnostics = [Notice 42622 'identifier "a{64}" will be truncated to "a{63}"', no cursor]. The alias token's ValueText is 63 × 'a'.`
- **TV-031** · input `"\"SELECT \" + 63 × 'a'"` · *changed for plan alignment*  
  expected: `Accepted, no diagnostics: 63 bytes is below NAMEDATALEN (64), the boundary just under TV-030. NAMEDATALEN is fixed at 64 by the plan's input domain, so the former variant with a NamedataLen option no longer applies.`
- **TV-032** · input `"\"SELECT \" + 32 × 'é' (U+00E9, 2 UTF-8 bytes each)"`  
  expected: `Accepted (é is an identifier character). Notice: the identifier of 32 × 'é' will be truncated to 31 × 'é'. That is 62 bytes, because pg_mbcliplen never splits a character. No ASCII downcasing is applied to é.`
- **TV-033** · input `"\"CREATE GLOBAL TEMP TABLE t (a int)\""`  
  expected: `Accepted, FirstError = null. Diagnostics = [Warning 01000 'GLOBAL is deprecated in temporary table creation', cursor 8].`
- **TV-034** · input `"\"SELECT '😀😀' 1\""` · *changed for plan alignment*  
  expected: `42601 'syntax error at or near "1"'. Location starts at UTF-16 offset 14, while PostgresPosition is Cursor 13 (1-based code points).`
- **TV-035** · input `"\"SELECT \" + 5000 × '(' + \"1\" + 5000 × ')' parsed on a thread with a 1 MB stack"`  
  expected: `Accepted with no diagnostics and no StackOverflow. The large-stack fallback is transparent: the tree is identical to a parse started directly on a 256 MB thread. SqlSyntaxWalker and Traverse() visit all more than 5000 nested nodes without exceptions.`
- **TV-036** · input `"\"SELECT \" + 10000 × '(' + \"1\" + 10000 × ')' + \"; SELECT 1\""`  
  expected: `[bison; confirm] FirstError = 42601 'memory exhausted at or near "("' at the 9 997th '(' (stack = 3 + k entries), cursor 10004. The rest of statement 1 is skipped as trivia of ';'. Statement 2 is parsed normally as Select(1). 1 diagnostic, linear time, round-trips.`
- **TV-037** · input `"\"SELECT 1; SELECT \" + 10000 × '(' + \"1\" + 10000 × ')'"`  
  expected: `[bison; confirm] FirstError = 42601 'memory exhausted at or near "("' at the 9 995th '(' of statement 2 (prefix [0, stmtmulti, ';', SELECT, opt_all_clause] = 5 entries), cursor 10012.`
- **TV-038** · input `"\"SELECT \" + 10000 × \"NOT \" + \"true\""`  
  expected: `[bison; confirm] FirstError = 42601 'memory exhausted at or near "NOT"' at the 9 997th NOT, cursor 39992. The large-stack path is used. 1 diagnostic.`
- **TV-039** · input `"\"SELECT 1 IN (\" + 999999 × \"1,\" + \"1)\""` · *corrected by TR-D18*  
  expected: `Accepted. The LR depth stays constant (left-recursive list as a loop), and the large-stack path is not used. The doubling test's operation counters for the 500 000-element version at most double (wall-clock at most 2.3 × is a smoke check). There are no per-token heap objects, and allocation stays within the B/node budget fixed at M2.`
- **TV-040** · input `"1 000 000 × \"SELECT 1;\\n\""`  
  expected: `Accepted. Root.Statements.Count == 1 000 000. Time is linear (the doubling test passes) and allocation stays within budget.`
- **TV-041** · input `"\"CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1 +; SELECT 2; END; SELECT 3;\""`  
  expected: FirstError = 42601 'syntax error at or near ";"', cursor 69.
  Top-level statements = [CreateFunction with body [Select(1 + MissingExpression), Select(2)], Select(3)]. The body's own ';' resyncs; no top-level END/COMMIT statement appears. 1 diagnostic.
- **TV-042** · input `"\"CREATE FUNCTION f( RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1; SELECT 2; END; SELECT 3;\""`  
  expected: FirstError = 42601 'syntax error at or near "LANGUAGE"', cursor 32.
  - The parameter list [RETURNS int] gets a silent missing ')', because the text does not close the group and LANGUAGE cannot go on in it (§4.5).
  - The options and the BEGIN ATOMIC body [Select 1, Select 2] parse normally.
  - Top level = [CreateFunction, Select(3)].
  - The unmatched '(' does not swallow the rest, thanks to matched-paren resync. 1 diagnostic.
- **TV-043** · input `"\"SELECT 1 +\""`  
  expected: `42601 'syntax error at end of input', cursor 11. Tree: Binary(1 + MissingExpressionSyntax). 1 diagnostic.`
- **TV-044** · input `"\"SELECT (((\""`  
  expected: `42601 'syntax error at end of input', cursor 11. Three nested parenthesized expressions, each with a silent missing ')', around a MissingExpressionSyntax. Exactly 1 diagnostic.`
- **TV-045** · input `"ParseTypeName(\"int[]\") and ParseTypeName(\"int,\")"`  
  expected: 1. "int[]" is accepted with root TypeNameRootSyntax.
  2. "int," gives 42601 'syntax error at or near ","', cursor 4; ',' is skipped trivia on EOF.
- **TV-046** · input `"ParsePlpgsqlAssignment(\"a.b := 1\", 2)"`  
  expected: `Accepted. The root is PlpgsqlAssignmentRootSyntax with target a, indirection .b, a ':=' token and expression 1. Mode is PlpgsqlAssignment2. The LR count includes the MODE token (starts at 2).`
- **TV-047** · input `"ParseOptions { Recovery = StopAtFirstError }: \"SELEC 1; SELEC 2;\""`  
  expected: `Exactly 1 diagnostic: 'syntax error at or near "SELEC"', cursor 1. Every token is skipped trivia of EOF (0 statements). The tree is complete, round-trips, and parse cost is O(prefix).`
- **TV-048** · input `"5000 × \"x;\" with default MaxDiagnostics = 1000"`  
  expected: `FirstError = 'syntax error at or near "x"', cursor 1. Diagnostics.Length == 1001: 1000 entries plus one library 'too many errors' diagnostic with IsPostgresCompatible = false. 5000 BadStatements.`
- **TV-049** · input `"\"SELECT 1 2 3\" — structured skipped trivia"` (with StopAtFirstError since 2026-12-23: recovery makes targets of 2 and 3, §4.4)  
  expected: EOF.LeadingTrivia = [SkippedTokens('2'), Whitespace(' '), SkippedTokens('3')].
  GetStructure() on the first item returns a SkippedTokensTriviaSyntax whose Tokens[0].Kind is IntegerLiteralToken. Root.ContainsSkippedText is true. 1 diagnostic, cursor 10.
- **TV-050** · input `"\"SELECT \\\"ab\\\"\\\"c\\\", 1 AS select\""` · *changed for plan alignment*  
  expected: Accepted.
  - First target: an IdentifierToken with Text '"ab""c"' and ValueText 'ab"c'; it is quoted (derived from its text, lexer.md §2).
  - Alias token, a name-slot token (a reserved keyword accepted as ColLabel): Kind IdentifierToken, LexicalKind SelectKeyword, ValueText 'select', IsKeyword false, KeywordCategory reserved.
- **TV-051** · input `"\"SELECT\\r1\\r\\n\""`  
  expected: `Accepted. SELECT.Trailing = [EndOfLine '\r']; '1'.Trailing = [EndOfLine '\r\n']. Round-trips.`
- **TV-052** · input `"\"SELECT 1\\u0000\" (out of domain)"` · *changed for plan alignment*  
  expected: `No exception. Accepted, FirstError = null: PostgreSQL would see only "SELECT 1". EOF is at offset 8, and the U+0000 is NulTailTrivia in EOF's trailing trivia. Diagnostics = [one library warning at offset 8, IsPostgresCompatible = false]. The tree is complete and round-trips.`
- **TV-053** · input `"SyntaxNodeOrToken semantics: default value, and a switch over the children of BetweenExpressionSyntax"`  
  expected: 1. default(SyntaxNodeOrToken) has HasValue == false, and `x is null` is true.
  2. `c switch { SyntaxToken t => 1, ExpressionSyntax e => 2, SyntaxNode n => 3 }` compiles with no default arm and no warnings.
  3. Iterating 10^6 children allocates 0 bytes: TryGetValue is used and nothing is boxed.
- **TV-054** · input `"Concurrency: parse each regress file on 32 threads at once, and access tree.Lines concurrently"`  
  expected: `Every tree is identical to the single-threaded result (token kinds/spans, node kinds, diagnostics). All concurrent readers get the same LineMap instance (ReferenceEquals). No exceptions.`
- **TV-055** · input `"Every corpus input (regress, contrib, mutants, fuzz)"` · *changed for plan alignment*  
  expected: Validator invariants hold:
  - ToFullString round-trips.
  - Each raw token is referenced exactly once, skipped, or held by a UESCAPE clause; each missing token is referenced once.
  - Child token order increases; parents are consistent; every node has at least 1 token.
  - Diagnostics are sorted by key; FirstError equals the oracle.
  - Every Peek distance stays within its decision's declared lookahead (there is no speculation); RD depth ≤ F_max × LR depth + 64.
  - No `InternalError` appears.
- **TV-056** · input `"\"SELECT \" + 9994 × '(' + \"1\" + 9994 × ')'"` · *review TR-M2*  
  expected: `[bison; confirm] FirstError = 42601 'memory exhausted at or near ")"' at the FIRST ')', cursor 10003. After it, state 3387 pushes the ε opt_indirection (stack 6 + N = 10 000) before the next ')' is read, so the trigger is LastShifted. The rest of the statement is skipped trivia of EOF. 1 diagnostic.`
- **TV-057** · input `"\"SELECT \" + 9993 × '(' + \"1\" + 9993 × ')'"` · *review TR-M2*  
  expected: `[bison; confirm] Accepted, no diagnostics: the plan's measured maximum for parentheses.`
- **TV-058** · input `"\"(SELECT 1 ORDER BY 1) ORDER BY 1 < 2 < 3\""` · *review TR-M2*  
  expected: [bison; confirm]
  1. [0] = 42601 'syntax error at or near "<"', cursor 38. State 3430 (a_expr '<' a_expr •) has an explicit %nonassoc error on '<', so the error is reported inside the operator loop, before sortby, select_no_parens and insertSelectOptions complete.
  2. [1] = 42601 'multiple ORDER BY clauses not allowed', cursor 32 (secondary: the recovered sort clause holds no missing or skipped tokens, so its check still runs, keyed after the syntax error).
- **TV-059** · input `"\"CREATE TRIGGER t BEFORE INSERT OR INSERT ON\""` · *review TR-M2*  
  expected: [bison; confirm]
  1. [0] = 42601 'duplicate trigger events specified at or near "INSERT"', cursor 35. States 4019 and 5239 are consistent, so the TriggerEvents check fires before ON is read. The missing tokens after ON lie outside its production and do not gate it.
  2. [1] = 42601 'syntax error at end of input', cursor 44.
- **TV-060** · input `"\"CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON\""` · *review TR-M2*  
  expected: [bison; confirm]
  1. [0] = 42601 'duplicate trigger events specified at or near "ON"', cursor 42. After OR UPDATE, state 4021 reads a lookahead to test for OF, so this alternative's trigger is Lookahead.
  2. [1] = 42601 'syntax error at end of input', cursor 44.
- **TV-061** · input `"\"SELECT 1::float(0)[\""` · *review TR-M2*  
  expected: [bison; confirm]
  1. [0] = 22023 'precision for type float must be at least 1 bit', cursor 17. opt_float reduces in consistent state 3485 before '[' is read; the missing tokens of the array bounds do not gate the check, even if the type modifier and the array bounds share a node.
  2. [1] = 42601 'syntax error at end of input', cursor 20.
- **TV-062** · input `"\"SELECT 1 U&'x' UESCAPE 'abc\""` · *review TR-M2*  
  expected: `FirstError = 42601 'unterminated quoted string at or near "'abc"', cursor 24. PostgreSQL lexes the third token while fetching the U& token, so the lexer error, keyed (k+2, Lexer), precedes every diagnostic at the U& token, keyed (horizon(k) = k+2, Filter or Parser). The U& token's trailing trivia holds a UescapeClauseTrivia with the UESCAPE keyword and the unterminated string. Later diagnostics are best effort.`
- **TV-063** · input `"\"(SELECT 1 ORDER BY 1) ORDER BY 1\" + 100000 × \"+1\""` · *review TR-M2*  
  expected: `FirstError = 42601 'multiple ORDER BY clauses not allowed', cursor 32: exprLocation of the first sort expression reaches the leftmost '1' through a 100 000-deep left Binary spine. The iterative PgLocation computes it with no stack overflow, even on a 1 MB stack. 1 diagnostic. (Far deeper chains crash PostgreSQL itself and are out of domain, §1.10.)`
- **TV-064** · input `"\"SELECT 1 CREATE TABLE t (a int)\""` · *review TR-M2*  
  expected: `42601 'syntax error at or near "CREATE"', cursor 10: CREATE is AS_LABEL, so it cannot be a bare alias. Two RawStatements: Select(1) without ';' (its SemicolonToken is null), then CreateTable(t (a int)). 1 diagnostic.`
- **TV-065** · input `"SqlScript: \"SELECT 1\\; SELECT 2 +;\""` · *review TR-M2*  
  expected: `One segment. psql's backslash-semicolon rule sends only ';', so the sent buffer is "SELECT 1; SELECT 2 +;" and the segment is parsed from it, with an offset map back to the script. FirstError = 42601 'syntax error at or near ";"', PostgresPosition Cursor 21 (in the sent buffer, as PostgreSQL reports it); its Location is mapped back to the script's final ';' (offset 21). Parsing the script span in place would wrongly report 'syntax error at or near "\"', cursor 9.`
- **TV-066** · input `"ParseOptions { Recovery = StopAtFirstError }: \"SELECT NOT 123abc, 1 2\""` · *review TR-D11*  
  expected: `Exactly 1 diagnostic: 42601 'trailing junk after numeric literal at or near "123abc"', cursor 12, raised during NOT's read-ahead. The virtual EOF is set before parsing at NOT, the first parser token whose horizon reaches 123abc, so the grammar never sees NOT: one statement (SELECT with no targets), and every later token is skipped trivia of EOF. Nothing is reported at the virtual EOF; lexing stays O(n), parsing O(prefix).`
- **TV-067** · input `"\"SELECT \" + 1001 × (64 × 'a' + \", \") + \"1 2\""` · *review TR-D14*  
  expected: `FirstError = 42601 'syntax error at or near "2"'. Diagnostics = 1 001 Notices 42622 (one per identifier, in order) followed by the FirstError: 1 002 entries, more than MaxDiagnostics (1 000), because the cap never drops anything keyed at or before the FirstError. Nothing was dropped, so there is no 'too many errors' diagnostic.`
- **TV-068** · input `"\"SELECT \" + 5000 × \"NOT \" + \"x -- \" + 10^7 × 'c', and \"SELECT 1\" + 10^6 × \"\\n\""` · *review TR-D9*  
  expected: 1. The first input is accepted (LR depth about 5 003). Reading FullSpan of all 5 000 nested nodes and one FindNode descent scan the 10 MB trailing comment only once, when the position tables are built: the trivia-character counter stays at most 1.1 × the input length.
  2. In the second input, EOF's leading trivia holds 999 999 EndOfLine items. An indexed loop `for (i = 0; i < list.Count; i++) list[i]` materializes them once, and its counters grow linearly in a doubling test.
- **TV-069** · input `"default(SyntaxToken), and new SyntaxNodeOrToken(default(SyntaxToken))"` · *review TR-D21*  
  expected: `No member of default(SyntaxToken) throws: Kind None, IsMissing false, Text "", an empty Span at 0, Parent and SyntaxTree null, empty trivia lists. It is not raw token 0. new SyntaxNodeOrToken(default(SyntaxToken)) equals default(SyntaxNodeOrToken) (HasValue false).`
- **TV-070** · input `"\"SELECT \" + 300 × '(' + \"1\" + 300 × ')' with a CancellationToken cancelled during the parse"` · *review TR-D3*  
  expected: `The parse runs on the large-stack thread. (For a text this short only if the caller's stack is too small: §5.1, Preselection.) OperationCanceledException is captured on the worker and rethrown on the caller, and the process keeps running. The semaphore permit is released, the parser instance is not returned to the [ThreadStatic] cache, and the next Parse on the same thread succeeds.`
- **TV-071** · input `"\"SELECT ((1))\" parsed from caller code that has nearly exhausted its stack"` · *review TR-D16*  
  expected: `No stack overflow. The stack probe at Parse entry fails, so the parse runs on the large-stack thread, and the tree equals a normal parse. On a platform without threads the result is instead a complete tree with StatementTooDeep.`
- **TV-072** · input `"\"SELECT \" + 10^7 × '(' + \"1\" + 10^7 × ')'"` · *review TR-D7*  
  expected: `[bison; confirm] FirstError = 42601 'memory exhausted at or near "("' at the 9 997th '(', cursor 10004, as in TV-036. Single-pass ParseParen makes no decision that recurses over the 10^7-deep bracket structure, so there is no StatementTooDeep. The rest of the statement is skipped trivia of EOF; linear time; 1 diagnostic.`
- **TV-073** · input `"Each nesting construct at the plan's measured maximum and at maximum + 1 (GrammarTools boundary sentences): parentheses 9993, NOT 9995, unary minus 9995, array brackets 9993, function calls 4996, scalar subqueries 3329, CASE 1999"` · *review TR-D17*  
  expected: `[bison; confirm] At the maximum: accepted. At maximum + 1: 42601 'memory exhausted at or near "<tok>"', with the token and the cursor recorded by the oracle. On every sentence the RD's _lr trace equals the YYDEBUG build's stack heights.`
- **TV-074** · input `"Parse(\"SELECT 1;\\nSELECT 2 +;\", span = [10, 21))"` · *review TR-M9*  
  expected: `FirstError = 42601 'syntax error at or near ";"', PostgresPosition Cursor 11 (counted from the span start), Location [20, 21). tree.Lines covers the whole text, so offset 20 is line 1 (0-based), character 10. GetTokens() yields only the segment's tokens [SELECT, 2, +, ;, EOF]; GetTokens(includeMissing: true) adds the zero-width missing token of the MissingExpressionSyntax before ';'.`
- **TV-075** · input `"\"SELECT 'a' -- c\\n'b'\" and \"SELECT 'a' /* c */\\n'b'\""` · *cross-document, R-15-OC-8*  
  expected: 1. The first input is accepted. Its string is one token with Text "'a' -- c\n'b'" and ValueText 'ab': the gap's whitespace, `--` comment and line break are inside the token, not trivia. The token's leading trivia is [Whitespace ' ']. Round-trips.
  2. In the second input the `/* */` comment ends the string ([lexer.md](lexer.md) LV-034): 'a' and 'b' are two tokens, '/\* c \*/' and the line break are trivia, and FirstError = 42601 'syntax error at or near "'b'"', cursor 20.

## Appendix: risks

- LR-depth (YYMAXDEPTH = 10 000) emulation needs exact symbol accounting at every gram.y nonterminal boundary (LrMark/LrReduce, ε-nonterminals +1, list bases, the 34 consistent ε-reduction states, the per-statement re-base). A miscount makes 'memory exhausted' land on the wrong token for inputs nested about 9 990 levels deep, and changes accept/reject at the boundary. Mitigation: GrammarTools generates boundary sentences for every recursive cycle × every production with a recursive slot, binary-searched against the oracle, plus the YYDEBUG stack-height gate on every corpus statement and probe (§3.7).
- Diagnostic ordering depends on bison default reductions in consistent states (no lookahead read). If the trigger policy of an alternative or call site is wrong, a lexer error on the next token and a check error swap places, and so do parser_yyerror positions such as INSERT vs ON. Mitigation: derive the policy from gram.output per alternative and per call site, and for every ported check run oracle vectors of the forms '\<construct>\<unterminated literal>', '\<construct>' + EOF, '\<construct>' + one junk token and '\<check construct>' + a %nonassoc chain (§3.8).
- (Resolved in M0 step 3, 2026-11-12: every feature below works on the GA SDK 11.0.100, in hand-written and generated code, under JIT and NativeAOT; no fallback was needed.) C# 15 features (custom [Union], closed classes, labeled break/continue, extension indexers, with() collection arguments) are new in SDK 11.0.100-rc.1. Compiler or IDE bugs, analyzer gaps, or shape changes before GA (UnionAttribute/IUnion/IsClosedTypeAttribute requirements) could force rework. Mitigation: M0 smoke tests, and keep union/closed usage confined to SyntaxNodeOrToken and the category bases so classic fallbacks stay cheap. The plan's fallbacks (M0 step 3): `[Union]` becomes the same struct without the attribute; `closed` becomes abstract bases with internal constructors plus a generated exhaustiveness test; labeled break becomes `goto`. If the rc.1 compiler lacks a feature, the user decides.
- Closed hierarchies make every new node type a source-breaking change for consumers' exhaustive switches (new warnings at compile time, SwitchExpressionException for old binaries at run time). The versioning policy (§1.11) handles it: closed categories are frozen within a major, new node types arrive only with a new PostgreSQL major, and the generator checks membership against the shipped kind manifest.
- The large-stack retry depends on creating threads with a large maxStackSize. That is impossible on WASM and some sandboxes and fragile on 32-bit, and frame sizes differ between Debug, Release and future JITs. Mitigation: a measured bound test (F_max × frame size × 10 000 with ≥ 4× margin), a hard depth cap, a stack probe at Parse entry, the worker contract (exceptions marshalled to the caller, a failed start gives StatementTooDeep, a single retry), a no-thread degradation path with a diagnostic, concurrency limiting with a cancellable semaphore, and the platform matrix (§5.1). Very deep inputs cost a thread creation each (a DoS surface, bounded by the semaphore).
- The SqlSyntaxWalker's stack hopping runs user visitor callbacks on another thread for very deep trees. This can surprise thread-affine code; it must be documented, and the iterative Traverse() offered instead. Exceptions from callbacks on the hop thread are rethrown on the walker's caller (§5.4).
- Lazy trivia rescanning assumes the trivia scanner and the lexer agree exactly on gap contents (nested comments, -- comments at the end of the segment, \\r handling, the UESCAPE clause, the U+0000 tail, and continued strings whose gaps belong to the token). Any disagreement breaks round-trip. Mitigation: round-trip and trivia-reconstruction tests on all corpora plus byte- and Unicode-fuzzing.
- Parent pointers are written by constructors and are not readonly. There is no speculation (§3.5), so every node is adopted once, by its final parent (with the one exception of §3.5); still, a bug that adopts the same node twice corrupts Parent silently. Mitigation: the validator checks parent consistency after every test parse.
- The performance targets (≥ 300 MB/s lex, ≥ 60 MB/s parse+tree, ≥ 1× PG raw_parser) are cost-model estimates, not measurements; the absolute targets are set from the M1 and M2 measurements. GC promotion of large surviving trees and first-call JIT of a very large parser can dominate real workloads. Mitigation: an M2 vertical-slice benchmark, ReadyToRun/AOT guidance, and a BenchmarkDotNet CI gate.
- The source generator owns the whole SyntaxKind enum (the kind manifest, kwlist.h and the node declarations). With about 600 nodes and roughly 100k+ generated lines, IDE responsiveness may suffer. Mitigation: per-node outputs, the narrow projection (§2.4) that keeps slot edits from regenerating the aggregates, equatable models, incrementality tests, and measuring design-time build cost.
- The psql-style resync heuristic (BEGIN/CASE/END after CREATE FUNCTION|PROCEDURE) misfires on edge cases such as identifiers named begin/end, and our matched-paren deviation from psql changes recovery boundaries for unbalanced input. This only affects secondary diagnostics and tree shape, never the first diagnostic.
- Secondary (recovery) diagnostics may be confusing or numerous. Only the first error is guaranteed, and the MaxDiagnostics cap may hide later real errors.
- Out-of-domain inputs (U+0000, lone surrogates, chains deep enough to crash PostgreSQL's exprLocation) cannot be oracle-tested. Our defined behaviour (the NUL tail as trivia, U+FFFD, library warnings, the iterative exprLocation answer) is a library choice that users might mistake for PostgreSQL behaviour, so its diagnostics are marked IsPostgresCompatible = false.
- The YYMAXDEPTH and stack-growth semantics rely on bison skeleton defaults (YYINITDEPTH 200, YYMAXDEPTH 10 000). Production PostgreSQL builds made with other bison versions are assumed identical. This must be re-verified if PostgreSQL ever defines YYMAXDEPTH or changes the bison minimum.
- PostgreSQL 19.0 was released on the tag REL_19_0, which the plan pins since 2026-12-03 (`5c839a2a08b9b87a349be97371fac6c5a2873b10`); gram.y, scan.l and parser.c did not change between the earlier pin (19beta4, `4a80214270a7`) and the release. Minor releases may still change messages or the grammar: every deliberate bump re-records the oracle expectations and updates the affected docs.
- The Release safety net that converts unexpected exceptions into an internal-error diagnostic can hide parser bugs from users. So in the tests such an exception is not caught (`ThrowsOnInternalError`).

## Review items

Every item of the review(s), verbatim, with the place it is applied. The "Applied" lines are of M0 step 2. Some of what they name was built differently since: the terminator counters, the skip log, the pooled and cleared stacks, the parser cache and the heap for the cap. The sections named say what holds now.

### Review [06-review-tree](../planning/workflows/pgparser-crosscut-design/agents/06-review-tree.md)

**Verdict:** The design is strong, and its bison stack-limit, default-reduction and read-ahead facts check out against bison 3.8.2's automaton for REL_19, but it is not implementable as-is. Two test vectors are wrong because SELECT and NOT are bare labels. The error-ordering, LR-overflow-location, trigger-policy and check-gating rules each have verified counterexamples that change PostgreSQL's FIRST diagnostic. Unguarded CST recursion (PgLocation) and unmarshalled worker-thread exceptions break the no-crash guarantee.

#### TR-D1 · critical

- **Issue:** PgLocation, the port of exprLocation, and any other recursion over the CST during parsing are outside the LR-depth stack proof. Bison reduces left-associative chains eagerly, so LR depth stays tiny while the CST's left spine is O(n) deep. MaxBracketDepth is 1, so neither preselection nor EnterRecursion/large-stack retry applies. PG's own exprLocation (nodeFuncs.c:1667-1676) recurses on lexpr without check_stack_depth.
- **Counterexample:** Input: (SELECT 1 ORDER BY 1) ORDER BY 1 followed by 100 000 × '+1'. PG raises 42601 'multiple ORDER BY clauses not allowed', cursor 32 (exprLocation of the first SortBy reaches the leftmost '1'); its C recursion needs roughly 3 MB, under the 8 MB stack. A recursive C# PgLocation over a 100k-deep left Binary spine needs well over 5 MB. That overflows the default 1-1.5 MB .NET stack and is an uncatchable StackOverflow, i.e. a process crash.
- **Fix:** Make PgLocation iterative: loop down the lexpr / first-located-member spine. Ban recursion over SyntaxNode in Parser/Checks code with an analyzer or test. Add this vector. Document that PG itself crashes for far deeper chains: such inputs are out-of-domain, and our answer is the iterative exprLocation result.
- **Applied:** §1.10, §1.11, §3.8, §5.1, §5.4 (TV-063). `PgLocation`, the `exprLocation` port, is a loop down the left-operand and first-located-member spine; an analyzer test bans recursion over `SyntaxNode` in parser and check code; the stack proof now states that nothing else recurses; and inputs deep enough to crash PostgreSQL's own `exprLocation` are out of domain.

#### TR-D2 · critical

- **Issue:** §4.2 claims RD 'naturally' runs a completed construct's checks before the caller sees the unexpected token, matching default reductions. That is false wherever bison has an explicit error entry. The REL_19 automaton (bison 3.8.2 report) has 181 %nonassoc error entries, for comparison operators, BETWEEN/IN/LIKE/ILIKE/SIMILAR/NOT_LA, IS, ISNULL and NOTNULL. Bison takes them before any default reduction, so enclosing reductions and their checks never run.
- **Counterexample:** (SELECT 1 ORDER BY 1) ORDER BY 1 \< 2 \< 3: state 3430 (a_expr '\<' a_expr •) has "'\<' error (nonassociative)", so PG reports 42601 'syntax error at or near "\<"', cursor 38. A precedence-climbing loop that just stops at the second '\<' and returns lets sortby and then select_no_parens complete. insertSelectOptions then fires first: 'multiple ORDER BY clauses not allowed', cursor 32.
- **Fix:** Report nonassoc violations inside the operator loop at detection, before returning. General rule: at lookahead t, the RD reports at the innermost construct whose bison state has no default reduction for t (explicit error or shift-only state). It must not complete enclosing constructs or run their checks first. GrammarTools emits the (state, token) explicit-error table and the check-bearing productions above each entry. Add oracle vectors of the form \<check construct> + nonassoc chain.
- **Applied:** §0.3, §3.8, §4.2 (TV-021, TV-058). The false claim is gone: at lookahead t the RD reports at the innermost construct whose Bison state has no default reduction for t, `%nonassoc` violations inside the operator loop before enclosing checks run, with the GrammarTools explicit-error table and `<check construct>` + `%nonassoc`-chain oracle vectors.

#### TR-D3 · critical

- **Issue:** The large-stack retry and the SqlSyntaxWalker hop run code on 'new Thread(...)' with no exception contract. An unhandled exception on any .NET thread terminates the process, which breaks 'no exception escapes' and the stability goal.
- **Counterexample:** A deep input (MaxBracketDepth > 200, so preselected) parsed with a CancellationToken that fires during the parse: OperationCanceledException is thrown on the worker thread and kills the process. Other triggers: OutOfMemoryException or ThreadStartException from Thread.Start when reserving 256 MB / 64 MB fails (32-bit, constrained containers); internal exceptions under ThrowOnInternalError; user visitor exceptions on walker hop threads.
- **Fix:** Catch everything in the worker, capture an ExceptionDispatchInfo, Join, and rethrow on the caller. Treat Start failures as 'no large stack', giving StatementTooDeep. Never retry twice: insufficient stack on the large thread also gives StatementTooDeep. Release the semaphore in finally and make the wait cancellable. Never return a parser instance to the [ThreadStatic] cache after an exception.
- **Applied:** §3.1, §5.1, §5.3, §5.4 (TV-070). The worker contract: catch everything, rethrow via `ExceptionDispatchInfo` into Parse's top-level guard (only `OperationCanceledException` escapes), a failed thread start gives StatementTooDeep, a single retry, a cancellable semaphore released in `finally` and never awaited while holding a permit, no cache return after an exception, and walker-hop exceptions rethrown on the caller.

#### TR-D4 · major

- **Issue:** LR overflow at a goto push is reported at 'the current lookahead'. But REL_19 has 34 consistent states that perform an ε-reduction without reading a lookahead: 12 ConstraintAttributeSpec, 5 opt_indirection, 3 OptRoleList, 3 ColQualList, routine_body_stmt_list, OptSchemaEltList and others. One of them, state 3387 'c_expr: (' a_expr ')' • opt_indirection', lies on the main nesting cycle. There yylloc is still the last shifted token.
- **Counterexample:** Input: 'SELECT ' + 9994×'(' + '1' + 9994×')'. Stack height is 3+N after the parens, 4+N at '1' and 5+N at the first ')'. Then state 3387 pushes the ε opt_indirection to 6+N = 10000 before the next ')' is read. PG: 42601 'memory exhausted at or near ")"' at the FIRST ')', cursor 10003. The design's LrReduce→OnLrOverflow(atShiftedToken:false) reports the second ')', cursor 10004. N = 9993 is accepted.
- **Fix:** Give LrReduce the same Trigger (LastShifted/Lookahead) analysis as checks, derived from gram.output, and list the 34 states. Add the N=9993 and N=9994 vectors.
- **Applied:** §3.7, §3.8 (TV-056, TV-057). `LrReduce` takes the trigger of its reduction, so in the 34 consistent ε-reduction states (state 3387 among them, listed and asserted by GrammarTools) `memory exhausted` points at the last shifted token; the N = 9 993 and 9 994 vectors were added.

#### TR-D5 · major

- **Issue:** Checks are gated by node-level ContainsMissing. Bison reduces a check's production as soon as that production is complete, regardless of missing tokens in enclosing constructs. RD nodes often merge several productions (lists inside statement nodes, fixed-shape type nodes), so a node-level gate suppresses PG's first error.
- **Counterexample:** Input: CREATE TRIGGER t BEFORE INSERT OR INSERT ON (truncated). States 4019 and 5239 are consistent, so the TriggerEvents check fires before ON is even read. PG: 'duplicate trigger events specified at or near "INSERT"', cursor 35. If TriggerEvents is a separated list inside CreateTriggerStatementSyntax and the check is gated there, ContainsMissing (missing relation, EXECUTE, …) suppresses it. FirstError then becomes 'syntax error at end of input', cursor 44. Same with 'SELECT 1::float(0)[' (PG: 22023 precision error, cursor 17, from consistent state 3485) if typmod and array bounds share a node.
- **Fix:** Run each check at the RD point equivalent to its production's reduction. Gate only on missing or skipped tokens within that production's RHS. Add truncated-input vectors per check site: \<construct> + EOF and \<construct> + one junk token.
- **Applied:** §3.8, §4.7 (TV-059, TV-061). Each check runs at its production's reduction point and is skipped only when that production's own RHS contains missing or skipped tokens; node-level `ContainsMissing` gating is gone, and `<construct>` + EOF and `<construct>` + one junk token vectors join the per-check tests.

#### TR-D6 · major

- **Issue:** The trigger policy is path-dependent within one production, so 'derive the policy per production' is insufficient.
- **Counterexample:** Production 'TriggerEvents: TriggerEvents OR TriggerOneEvent'. After OR INSERT/DELETE/TRUNCATE the chain is consistent (states 4019→5239), so the trigger is LastShifted: 'at or near "INSERT"', cursor 35. After OR UPDATE, state 4021 reads a lookahead to test for OF, so the trigger is Lookahead: 'CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON …' reports 'at or near "ON"', cursor 42. The same holds after UPDATE OF cols.
- **Fix:** Key the policy by (production, state in which the last RHS terminal was shifted), i.e. per RD alternative or call site. Pass it from the code path that consumed the last token. GrammarTools emits it per alternative and flags goto chains that depend on call context.
- **Applied:** §3.8 (TV-010, TV-060). The trigger policy is keyed by (production, alternative), passed from the code path that consumed the last RHS token, and per call site where Bison reduces a rule in both kinds of state; GrammarTools emits it per alternative and flags context-dependent goto chains.

#### TR-D7 · major

- **Issue:** The memoized 'look into nested groups' decisions (for example, whether ((… begins a select_with_parens) are evaluated before any LrPush. If they are computed recursively, their depth is the bracket depth of the input, which is not bounded by YYMAXDEPTH. This contradicts the plan's 'single pass, no scan-ahead' ParseParen.
- **Counterexample:** Input: 'SELECT ' + 10^7×'(' + '1' + 10^7×')'. PG fails at the 9 997th '(' with 'memory exhausted at or near "("', cursor 10004. The recursive decision at the first '(' descends 10^7 levels. That overflows even the 256 MB stack, or ends in StatementTooDeep, never PG's error.
- **Fix:** Compute bracket-group properties iteratively, bottom-up over the lexer's matching-bracket tree in one O(n) pass. Alternatively, cap any look-into-group at YYMAXDEPTH levels, or keep the plan's single-pass ParseParen.
- **Applied:** §3.4, §5.1 (TV-072). The memoized look-into-group decisions are removed in favour of the plan's single-pass `ParseParen` (the review's third option), so no decision recurses over bracket structure and the stack proof covers everything.

#### TR-D8 · major

- **Issue:** SyntaxKind values are computed: node kinds are 2000+ in name order and keyword kinds are 1000 + kwlist index. Enum constants are compiled into consumer IL, so every node addition or PG keyword insertion silently changes the meaning of already-compiled consumer code. Roslyn uses explicit, never-reused values (e.g. SyntaxKind.cs: ClosedKeyword = 8453).
- **Counterexample:** Adding AlterFooStatementSyntax renumbers every node kind after it alphabetically. A consumer compiled against v1 with 'case SyntaxKind.SelectStatement:' now matches a different kind at run time. A PG 20 kwlist insertion shifts all later keyword kinds in the same way.
- **Fix:** Check in an append-only kind manifest with explicit values and have the generator consume it. Make renumbering or removal a generator error (obsolete instead of deleting). Keep keyword kinds independent of kwlist order.
- **Applied:** §1.11, §2.3, §2.4. `SyntaxKind` values come from the checked-in append-only manifest with explicit numbers (keywords independent of kwlist order); renumbering, reuse and removal are generator errors (deleted kinds stay `[Obsolete]`), and `SyntaxKinds.Shipped.txt` drives the closed-category check.

#### TR-D9 · major

- **Issue:** Lazy trivia positions are recomputed on every call: FullSpan rescans a trailing-trivia run, and a missing token's FullStart(Before) walks back over skipped runs. Repeated ancestor queries make the public API quadratic, whereas Roslyn green widths make these O(1).
- **Counterexample:** Input: 'SELECT NOT NOT … NOT x' (5 000 NOTs, valid; LR depth about 5 003) followed by '-- ' + a 10 MB comment. All 5 000 nested nodes end at x, and each FullSpan.End rescans x's 10 MB trailing trivia, so one FindToken/FindNode descent costs about 5·10^10 char reads. Likewise, 5 000 missing ')' with Before = EOF after a 10^5-token skipped region each walk back over the region. SyntaxTriviaList Count and the indexer are O(gap), so 'for (i \< Count) list[i]' over 10^6 newlines is quadratic.
- **Fix:** Lazily build per-tree int[] tables in one O(n) pass, published with Interlocked: trailing-trivia end and previous-present-token / full start per raw token. Materialize a gap's trivia items on first indexed access. Add doubling tests for API calls, not only for parsing.
- **Applied:** §1.3, §1.4, §1.5, §1.6, §5.3, §7 (TV-068). Lazily built per-tree position tables (trailing-trivia end, full start, token→parent) make `FullSpan`, missing-token positions and `Contains*` O(1) or O(log n); a gap's trivia items are materialized on first indexed access; doubling tests with operation counters cover the public APIs.

#### TR-D10 · major

- **Issue:** psql's sent buffer is not always a substring of the script, so Parse(text, span) cannot reproduce psql/PG cursor positions for transformed segments.
- **Counterexample:** Script 'SELECT 1\\; SELECT 2 +;'. psqlscan.l's backslash-semicolon rule emits only ';', so the server receives 'SELECT 1; SELECT 2 +;' and reports 'syntax error at or near ";"', cursor 21. A span over the original text contains the backslash, which our lexer turns into an {other} token: 'syntax error at or near "\\"', cursor 9. ':var' and ':'var'' interpolation have the same problem.
- **Fix:** Represent a segment as (sent buffer, offset map back to the script). Parse the buffer and map positions back through the offset map. Use Parse(text, span) only for verbatim segments.
- **Applied:** §1.9, §8 (TV-065). A script segment is the sent buffer plus an offset map back to the script; `Parse(text, span)` is used only for verbatim segments, and transformed ones are parsed from their sent buffer with spans mapped back.

#### TR-D11 · minor

- **Issue:** StopAtFirstError cuts at the first parser error in RD detection time. It ignores lexer diagnostics keyed earlier, and suppression rule 4 means a LexError token never stops the parse.
- **Counterexample:** Input: 'SELECT NOT 123abc, 1 2'. PG raises 'trailing junk after numeric literal' during NOT's read-ahead. RD continues past the LexError token and cuts only at '2'. Diagnostics then has 2 entries instead of 1, and parsing is not O(prefix).
- **Fix:** Cut when the cursor reaches the earliest precomputed lexer-diagnostic trigger index or a parser error, whichever key is smaller. Document that lexing stays O(n).
- **Applied:** §4.7, §4.8, §5.2 (TV-066). `StopAtFirstError` stops at the earliest key among the precomputed lexer and filter errors and the first parser error, reports nothing at the virtual EOF, and documents that lexing stays O(n).

#### TR-D12 · minor

- **Issue:** Generator pitfalls. ToDisplayString(FullyQualifiedFormat) drops nullable-reference annotations: Roslyn SymbolDisplayFormat.cs:137-144 sets only EscapeKeywordIdentifiers|UseSpecialTypes. Emit.Aggregates combines the full nodes.Collect(), so any slot edit regenerates SyntaxKind, facts and visitors. Microsoft.CodeAnalysis.CSharp 4.14 has no SyntaxKind.ClosedKeyword.
- **Counterexample:** 'public partial ExpressionSyntax? Alias { get; }' is modelled as required, so the generated constructor asserts or computes first/last from null. Editing one slot in one node invalidates 100k+ lines of aggregate output. A PGSG rule requiring 'closed' categories cannot be written against the 4.14 API.
- **Fix:** Use IPropertySymbol.NullableAnnotation, or add IncludeNullableReferenceTypeModifier. Project nodes to an equatable (Name, Kinds, Base, IsCategory) model before Collect. Reference the Roslyn version that matches the SDK's compiler, or test the modifier by token text. Add a snapshot test for an optional node slot.
- **Applied:** §2.1, §2.3, §2.4. Optionality is read from `NullableAnnotation` (type texts add `IncludeNullableReferenceTypeModifier`); the aggregates see only the narrow (Name, Kinds, Base, IsCategory) projection; `closed` is detected by token text because the plan references the oldest Microsoft.CodeAnalysis with partial properties; snapshot tests cover an optional node slot.

#### TR-D13 · minor

- **Issue:** The p(j) formula misses the third token of a UESCAPE triple when the merge fails, and the CST token shape for failed merges is unspecified.
- **Counterexample:** Input: SELECT 1 U&'x' UESCAPE 'abc. PG reads the third token during the fetch of the U& token and raises 'unterminated quoted string at or near "'abc"', cursor 24. With p(j)=j (j−1 is UESCAPE, not a trigger) the key is (i+2, 0), so the syntax error at the U& token, key (i, 1), sorts first.
- **Fix:** Set p(i+1)=p(i+2)=i whenever token i is UIDENT/USCONST and i+1 is UESCAPE, regardless of merge success. Specify a 3-token CST for failed merges, and key 'UESCAPE must be followed…' and 'invalid Unicode escape character' at i.
- **Applied:** §1.5, §4.2 (TV-062). The plan's key keys the read-ahead lexer errors at their core index, before the U& token's filter and parser diagnostics at `horizon(k)`, with `extra(k) = 2` whenever UESCAPE follows, failed merges included; a failed merge keeps all three core tokens, as a `UescapeClauseTrivia` (with a missing string for F-01) plus, for F-01, the third token as an ordinary token.

#### TR-D14 · minor

- **Issue:** The MaxDiagnostics cap conflicts with contract 3 (pre-FirstError NOTICE/WARNING equality) and does not bound memory. CursorPosition is an O(n) scan per diagnostic when the text contains surrogates.
- **Counterexample:** Input: 'SELECT ' followed by 1 001 64-character identifiers and then a syntax error. That gives 1 001 NOTICEs before FirstError, so a cap of 1 000 must break either contract 3 or the 'never drops the first' rule. 10^6 junk statements allocate about 200 MB of Diagnostic objects before capping. With one emoji in the text, each cursor computation rescans from Span.Start.
- **Fix:** Use a bounded max-heap by key that never drops anything keyed ≤ FirstError, or apply the cap only after FirstError. Compute cursor positions in one sorted sweep or from a per-block surrogate prefix index.
- **Applied:** §1.10, §4.1, §4.2 (TV-048, TV-067). The cap is a bounded max-heap of compact records that never drops anything keyed at or before the FirstError and creates `Diagnostic` objects only for kept entries; contract 3 covers the `IsPostgresCompatible` NOTICE/WARNING list; positions come from one sorted sweep or a per-block surrogate index.

#### TR-D15 · minor

- **Issue:** ContainsSkippedText and ContainsDiagnostics binary-search the [first, last] raw range. That misses skipped tokens in the first token's leading trivia, which lie inside the FullSpan; Roslyn defines Contains\* over the full span.
- **Counterexample:** Input: 'SELECT ) 1'. If recovery skips ')' into the leading trivia of '1', the literal and target nodes contain skipped text, but searching raw range [idx('1'), idx('1')] returns false.
- **Fix:** Search the range (previousPresent(first), last], mapping missing first/last tokens through Before.
- **Applied:** §1.5, §1.6. `ContainsSkippedText` and `ContainsDiagnostics` are defined over the full span: the searched raw range is `(previousPresent(first), last]`, with missing first or last tokens mapped through `Before`.

#### TR-D16 · minor

- **Issue:** Stack-guard robustness gaps. The threadless degrade path is reached only through TryEnsureSufficientExecutionStack returning false, which some runtimes (WASM/Mono) may not report reliably. The first 32 cycle entries are unchecked even if Parse is entered with little stack left. The blocking semaphore can starve the thread pool, or deadlock when Parse is called from a walker hop thread that holds a slot.
- **Counterexample:** browser-wasm, no threads: a 9 000-deep NOT chain relies entirely on TryEnsure. Parse called from user code that is already near its stack limit can overflow within the 32 unchecked levels.
- **Fix:** Add a hard _depth cap: F_max·YYMAXDEPTH on large stacks, and a platform default when no large stack is available, both ending in StatementTooDeep. Probe the stack at Parse entry. Make the semaphore wait cancellable and never wait while holding a slot.
- **Applied:** §5.1, §5.4 (TV-071). A hard depth cap (`F_max · YYMAXDEPTH` where a large stack exists, a platform default otherwise), a stack probe at Parse entry, a cancellable semaphore wait, and no waiting for a permit while holding one.

#### TR-D17 · minor

- **Issue:** The LR-accounting rules are incomplete.
- **Counterexample:** ε-based left-recursive lists (opt_indirection, ConstraintAttributeSpec, ColQualList, routine_body_stmt_list, OptSchemaEltList) push +1 before the first element, so every element sits at base m+1, not 'm+2 after the first'. In REL_19, func_expr adds four ε pushes after func_application (within_group_clause, filter_clause, null_treatment, over_clause). During virtual-EOF unwinding every ExpectSlow→LrPush re-enters OnLrOverflow while _lr ≥ 10000. _lr is never re-based after a statement with errors.
- **Fix:** Document the base per list shape. Freeze LR accounting while _suppressAll is set. Reset _lr at each top-level statement: 1 for the first, 3 for [0, stmtmulti, ';'] afterwards, +1 in MODE parses.
- **Applied:** §3.7, §5.2 (TV-073). The list base is documented per list shape (ε-based lists put every element at m+1), `func_expr`'s four ε pushes are named, accounting is frozen while `_suppressAll` is set (via `_maxLr`), and `_lr` is re-based at every top-level statement (1, then 3, +1 in MODE parses).

#### TR-D18 · minor

- **Issue:** The ≤64 B/token allocation target is not reachable with the stated layout: a 48 B node base, about one node per token for DML, plus the 16 B TokenData.
- **Counterexample:** 'SELECT a, b FROM t WHERE x = 1;' has 12 tokens and about 13 nodes (root, RawStatement, Select, 2 targets, 3 columnrefs, From, RangeVar, Where, Binary, Literal) at 56-72 B each. That is about 70 B/token for nodes, plus 16 B TokenData and about 6 B of lists, roughly 90 B/token.
- **Fix:** Set the target from the M2 measurement. Consider token-only leaves (names and literals as SyntaxToken slots), or dropping _tree from nodes.
- **Applied:** §6.1, §6.3, §6.4 (TV-039). The ≤ 64 B/token target is replaced by the plan's budget fixed from the M2 measurement (no per-token heap objects, a B/node budget), with the ≈ 90 B/token arithmetic; token-only leaves and dropping `_tree` are M2 options.

#### TR-D19 · minor

- **Issue:** Membership in 'any active terminator' is a scan over the terminator stack, O(depth) per probe. Roslyn's TerminatorState is a flags word.
- **Counterexample:** A SkipUntil over 10^5 junk tokens at paren depth 9 000 performs about 9·10^8 KindSet probes.
- **Fix:** Maintain per-kind active counters (ushort[]) updated on push/pop, or a per-level union bitset.
- **Applied:** §3.1, §4.4, §4.5. Terminator membership uses per-kind active counters (`ushort[]`) updated on push and pop, an O(1) test.

#### TR-D20 · minor

- **Issue:** The design contains factual inaccuracies.
- **Counterexample:** (a) §0.9: Roslyn's StackGuard does not throw once depth exceeds 20. Above MaxUncheckedRecursionDepth=20 it calls RuntimeHelpers.EnsureSufficientExecutionStack, which throws only when stack is short. (b) §0.3 says the error target is 'independent of the automaton'. In fact it is the viable-prefix set of the precedence-resolved LALR automaton (181 explicit errors, merged-state decisions such as SET-as-alias), not of the CFG. (c) §3.8 says 'seven parser_yyerror sites', but there are six textual sites. check_indirection alone is reached from at least 7 productions, and each needs its own trigger policy.
- **Fix:** Correct the text. Make GrammarTools compute viable prefixes from gram.output. Enumerate check sites per (production × helper call).
- **Applied:** §0.3, §0.9, §3.8, §11. (a) Roslyn's StackGuard checks only above depth 20 and throws only when the stack is short; (b) the error target is the viable-prefix set of the precedence-resolved LALR automaton, computed by GrammarTools from `gram.output`; (c) six textual `parser_yyerror` call sites, with check sites enumerated per (production × helper call).

#### TR-D21 · minor

- **Issue:** default(SyntaxToken) has _parent=null and _handle=0, which aliases raw token 0. Every member must special-case it, or Kind/Span will NRE or misreport.
- **Counterexample:** default(SyntaxToken).Kind dereferences a null parent to reach the tree. 'new SyntaxNodeOrToken(default(SyntaxToken))' silently becomes HasValue=false.
- **Fix:** Encode handles so that 0 means None (e.g. raw index + 1), or guard every member on _parent is null and document the default semantics.
- **Applied:** §1.3, §1.4, §1.8 (TV-069). Raw handles are index + 1, so handle 0 means none: `default(SyntaxToken)` is a documented "no token" value on which no member throws, and `new SyntaxNodeOrToken(default(SyntaxToken))` equals `default(SyntaxNodeOrToken)`.

#### TR-W1 · wrong test vector

- **input:** "SELECT 1 SELECT 2"
- **correctExpected:** FirstError = 42601 'syntax error at or near "2"', cursor 17. There is one RawStatement without ';': a Select whose only target is 1 with the bare-label alias token SelectKeyword (ValueText 'select'). '2' is SkippedTokensTrivia in EOF's leading trivia. Exactly 1 diagnostic. A usable missing-';' vector is 'SELECT 1 CREATE TABLE t (a int)', which gives 'syntax error at or near "CREATE"', cursor 10, because CREATE is AS_LABEL.
- **why:** In REL_19 kwlist.h:408 SELECT is RESERVED_KEYWORD, BARE_LABEL, and gram.y's bare_label_keyword includes SELECT (line 18878). target_el has 'a_expr BareColLabel' (line 17557). Bison 3.8.2's automaton shows 'SELECT shift' in the 'target_el: a_expr • BareColLabel' state, so 'SELECT 1 SELECT' is a valid prefix.
- **Applied:** §4.6, appendix (TV-018, TV-064). TV-018 now expects the error at "2", cursor 17, with SELECT as a bare-label alias (described with the plan's contextual-keyword model), and the missing-';' case moved to the new TV-064.

#### TR-W2 · wrong test vector

- **input:** "SELECT 1 NOT 'abc"
- **correctExpected:** Exactly 1 diagnostic: 42601 'unterminated quoted string at or near "'abc"', cursor 14, raised during base_yylex's read-ahead for NOT. There is no secondary 'syntax error at or near "NOT"'.
- **why:** NOT stays plain NOT because the next token is SCONST, not BETWEEN/IN/LIKE/ILIKE/SIMILAR. NOT is RESERVED_KEYWORD, BARE_LABEL (kwlist.h:303; bare_label_keyword at gram.y:18783), and the target_el state has 'NOT shift', so '1 NOT' is a valid alias. The next token carries the LexError flag, so suppression rule 4 applies.
- **Applied:** §11, appendix (TV-006). TV-006 now expects exactly one diagnostic, the unterminated string at cursor 14, because `1 NOT` is a bare-label alias and no syntax error is reported at the `HasLexError` token.

#### TR-M1 · missing

> Default-reduction alignment on erroneous lookaheads. In a multi-reduce state, the construct the RD completes must be bison's $default. State 952 has $default select_no_parens, with opt_sort_clause only on FETCH/FOR/LIMIT/OFFSET; this decides whether insertSelectOptions runs before the syntax error. State 4312 has $default qualified_name (check_qualified_name), with func_name only on '('. GrammarTools should list every multi-reduce state whose rules carry checks.

- **Applied:** §3.8, §4.2 (TV-013). On an erroneous lookahead the RD completes the `$default` reduction of a multi-reduce state (states 952 and 4312 as examples), and GrammarTools lists every multi-reduce state whose rules carry checks.

#### TR-M2 · missing

> Vectors to add: 'SELECT '+9994×'('+'1'+9994×')' gives 'memory exhausted at or near ")"', cursor 10003, and 9993 parens are accepted. '(SELECT 1 ORDER BY 1) ORDER BY 1 \< 2 \< 3' gives a syntax error at '\<', cursor 38. 'CREATE TRIGGER t BEFORE INSERT OR INSERT ON' gives cursor 35 at INSERT. 'CREATE TRIGGER t BEFORE UPDATE OR UPDATE ON' gives cursor 42 at ON. 'SELECT 1::float(0)[' gives 22023, cursor 17. 'SELECT 1 U&'x' UESCAPE 'abc' gives the unterminated string error, cursor 24. '(SELECT 1 ORDER BY 1) ORDER BY 1'+100000×'+1' gives cursor 32 with no stack overflow. 'SELECT 1 CREATE TABLE t (a int)' exercises missing-';' recovery. The psql backslash-semicolon script segment.

- **Applied:** Appendix (TV-056 to TV-065). Every listed vector was added: 9 994 and 9 993 parentheses, the ORDER BY + `%nonassoc` chain, both truncated CREATE TRIGGER inputs, `SELECT 1::float(0)[`, the failed UESCAPE triple, the 100 000-deep `+1` chain, `SELECT 1 CREATE TABLE t (a int)`, and the psql backslash-semicolon segment.

#### TR-M3 · missing

> An out-of-domain class for 'PG crashes': exprLocation's unguarded recursion segfaults PG on extremely deep left chains inside a duplicate ORDER BY. Define our result as the iterative exprLocation answer and exclude these inputs from oracle runs.

- **Applied:** §1.10, §3.8 (TV-063). Inputs that crash PostgreSQL's recursive `exprLocation` form an out-of-domain class, excluded from oracle runs; our result is the iterative `exprLocation` answer.

#### TR-M4 · missing

> Suppression rule 1 (one diagnostic per raw position) must apply only to recovery syntax errors. It must never suppress checks, WARNINGs, NOTICEs or anything keyed earlier.

- **Applied:** §4.2, §4.7. Suppression rule 1 now applies only to recovery syntax errors and never suppresses checks, WARNINGs, NOTICEs, lexer or filter diagnostics, or anything keyed earlier.

#### TR-M5 · missing

> The large-stack retry must start from a pristine token table (clear Skipped flags, the missing-token table and diagnostics), or re-lex.

- **Applied:** §1.3, §3.5, §5.1. The large-stack retry starts from a pristine token table (the `Skipped` and `AsName` bits, skip log, missing tokens and diagnostics cleared) or re-lexes.

#### TR-M6 · missing

> ValueStack truncation on Reset must null out the dropped node references, so discarded speculative subtrees are not kept alive.

- **Applied:** §3.1, §3.6. There is no Reset any more (plan: no ResetPoint in grammar code), so the rule applies to `PopToArray` and every truncation of the pooled stacks, which null out dropped node references; the cached parser never keeps a tree alive.

#### TR-M7 · missing

> The speculation whitelist rule must be transitive over nested bracket groups, because speculating an outer group re-examines the inner ones. The 4n budget validator must run on the deep-nesting generators.

- **Applied:** §1.1, §3.4, §3.5 (TV-055). The whitelist rule is moot, because the plan removes speculation (Parser: no ResetPoint in grammar code; single-pass ParseParen); the budget it protected became the lookahead (Peek distance) budget, which the validator also checks on the deep-nesting generators.

#### TR-M8 · missing

> SqlState catalog completeness: scan.l uses 22025 (ERRCODE_INVALID_ESCAPE_SEQUENCE) for 'invalid Unicode escape' in E'' strings. pg_verifymbstr after E'' unescaping raises 22021 with no cursor (e.g. E'\\x00').

- **Applied:** §8. The SQLSTATE catalog adds 22025 (`InvalidEscapeSequence`) for 'invalid Unicode escape' in `E''` strings and 22021 without a cursor from `pg_verifymbstr` after `E''` unescaping, with a test against `vendor/postgresql/errcodes.txt`.

#### TR-M9 · missing

> Semantics of Lines/LineMap and GetTokens() for segment trees: whole text or segment, and whether zero-width missing tokens are enumerated.

- **Applied:** §7, §8 (TV-074). `Lines` covers the whole `Text` (shared from `SqlScript`, CRLF/CR/LF only), and `GetTokens()` yields the segment's present tokens and EOF, with zero-width missing tokens only when asked for.

#### TR-M10 · missing

> A platform matrix (win-x64, linux-x64/arm64, osx-arm64, 32-bit, NativeAOT, browser-wasm) for TryEnsureSufficientExecutionStack, Thread(maxStackSize) and the degrade path.

- **Applied:** §5.1 (TV-071). A platform matrix (win-x64, linux-x64, win-x86, linux-arm64, osx-arm64, NativeAOT, browser-wasm) states the expected `TryEnsureSufficientExecutionStack`, `Thread(maxStackSize)` and degrade behaviour, and which legs the plan's CI runs.

#### TR-P1 · plan change

> Fix the two wrong vectors (SELECT and NOT are BARE_LABEL) and add the vectors listed under missing.

- **Status:** in plan (Grammar spec results: "Bare-label absorption", `SELECT 1 SELECT 2` errors at `2`). The vectors themselves live in this document (TV-006, TV-018, TV-056 to TV-065).

#### TR-P2 · plan change

> §4.2: replace 'RD naturally runs a completed construct's checks…' with the explicit-error/no-default-reduction rule. Report %nonassoc violations at detection, inside the operator loop. GrammarTools emits the 181 explicit-error (state, token) entries and the check-bearing productions above each one.

- **Status:** in plan (Diagnostics and error ordering: "Error position"; Verification 2: the explicit-error table with the check-bearing productions above each entry).

#### TR-P3 · plan change

> §3.7/§3.8: use one trigger analysis (LastShifted/Lookahead), keyed by (production, state of the last shift), for checks, parser_yyerror, WARNINGs and ε-push LR overflow. Include the 34 consistent ε-reduction states (e.g. 3387 'c_expr: (' a_expr ')' • opt_indirection').

- **Status:** in plan (Diagnostics and error ordering: "Trigger policy", keyed by (production, alternative) for checks, `parser_yyerror`, WARNINGs and ε-pushes; Parser: Bison stack-depth accounting, the 34 consistent ε-reduction states).

#### TR-P4 · plan change

> §3.8: run checks at their production's reduction point and skip them only if that production's RHS contains missing or skipped tokens. Drop node-level ContainsMissing gating.

- **Status:** in plan (Diagnostics and error ordering: "Checks are gated only by missing/skipped tokens in that production's RHS").

#### TR-P5 · plan change

> Verification: promote the YYDEBUG oracle variant to a gate. For every corpus statement and probe, record the max bison stack height between shifts and diff it against the RD's _lr trace; this catches miscounts without deep inputs. Add per-production innermost-peak probes, because any production can be the innermost element at the limit.

- **Status:** in plan (Parser: Bison stack-depth accounting, "verified by stack-height diffs against a YYDEBUG oracle build and by boundary sentences"; Verification 1: YYDEBUG trace variant), except the per-production innermost-peak probes, which the plan does not name; §3.7 specifies them.

#### TR-P6 · plan change

> §5: extend the stack proof to all recursion. PgLocation and any CST walk inside the parser are iterative. Bracket-group decisions are computed iteratively in the lexer's bracket pass, or the plan's no-scan-ahead ParseParen is kept. Replace the GrammarTools-cycle test with a Roslyn-analyzer test: every recursive SCC in Parser/\*.cs must call EnterRecursion. Add a hard depth cap and a stack probe at Parse entry.

- **Status:** in plan (Syntax tree, v1: API shape decisions, no library recursion including `PgLocation`, enforced by a test in parser and check code; Parser: single-pass Parentheses; C# stack safety: hard depth cap and stack probe at Parse entry), except the Roslyn-analyzer test that every recursive SCC calls `EnterRecursion`, which the plan does not name; §5.1 specifies it.

#### TR-P7 · plan change

> §5.1/§5.4: specify worker-thread behaviour: exception capture and rethrow on the caller, Start-failure degrade, a single retry, a cancellable semaphore wait, and parser-cache hygiene after exceptions.

- **Status:** in plan (Parser: C# stack safety, the worker contract; Pluggable procedural languages: the shared re-entrant executor).

#### TR-P8 · plan change

> §2.3: replace computed SyntaxKind values with a checked-in append-only manifest. The generator validates it, reads nullability via NullableAnnotation, and projects nodes to a narrow equatable model before the aggregate Collect. Pin Microsoft.CodeAnalysis.CSharp to the SDK compiler version, which is needed for ClosedKeyword.

- **Status:** in plan (Syntax tree, v1: Generator, append-only manifest with explicit numbers, `NullableAnnotation`, equatable incremental models), except the version pin: the plan's Solution layout references the oldest Microsoft.CodeAnalysis with partial properties, not the SDK compiler's version, so §2.4 detects `closed` by token text.

#### TR-P9 · plan change

> §1.5/§1.6: add lazily built per-tree position tables so FullSpan, missing-token positions and Contains\* become O(1) or O(log n). Define Contains\* over the full-span raw range. Materialize trivia lists on indexed access.

- **Status:** in plan (Syntax tree, v1: SyntaxToken, per-tree position tables built lazily in O(n), "so the API is never quadratic"); the `Contains*` range and trivia materialization are design detail (§1.5, §1.6).

#### TR-P10 · plan change

> Scripting: a segment is the psql-transformed buffer plus an offset map (backslash-semicolon, variable interpolation, removed meta-commands). Use Parse(text, span) only for verbatim segments.

- **Status:** in plan (Script API: "a segment is the sent buffer plus an offset map back to the script. Verbatim segments are parsed in place").

#### TR-P11 · plan change

> §4.8: StopAtFirstError cuts at the earliest key among precomputed lexer diagnostics and parser errors. Document that lexing stays O(n).

- **Status:** in plan (Diagnostics and error ordering: "StopAtFirstError mode uses a virtual EOF at the earliest key"); O(n) lexing follows from the plan's eager lexer (Lexer).

#### TR-P12 · plan change

> Diagnostics cap: use a bounded max-heap by key that never drops anything keyed ≤ FirstError, or restate contract 3. Compute cursor positions in one sorted sweep or from a surrogate block index.

- **Status:** in plan (Diagnostics and error ordering: "Diagnostic cap: a bounded heap that never drops anything keyed at or before the FirstError"); the cursor computation is design detail (§1.10).

#### TR-P13 · plan change

> §3.7: document the LR base per list shape. Freeze accounting under _suppressAll. Re-base _lr at every top-level statement: 1 for the first, 3 afterwards, +1 in MODE parses.

- **Status:** in plan (Parser: Bison stack-depth accounting, list bases and a re-base at each top-level statement: 1, then 3; +1 in MODE parses); freezing under `_suppressAll` is design detail (§3.7).

#### TR-P14 · plan change

> Reconcile the base plan explicitly: the merged UESCAPE token (the plan says three tree tokens), the ResetPoint whitelist (the plan says none in grammar code), memoized nested decisions (the plan says no scan-ahead), removal of the read horizon, and the name NameDataLength vs NamedataLen.

- **Status:** in plan: every point is settled in the plan's favour, and this document now follows it. UESCAPE: one logical parser token, the clause kept as `UescapeClauseTrivia`, its tokens in the table (Syntax tree, v1). No ResetPoint in grammar code and a single-pass ParseParen (Parser). The read horizon stays, as `horizon(k)` in the RaiseIndex (Diagnostics and error ordering). NAMEDATALEN is fixed at 64 with no option (Lexer: Input domain).

#### TR-P15 · plan change

> Oracle build, per the user's note: configure REL_19 with readline (drop --without-readline) and ICU via pkg-config. Verified in Ubuntu-26.04: /usr/bin/pkg-config is pkgconf 2.5.1, icu-uc/icu-i18n are 78.2, readline is 8.3, and readline.h and zlib.h are present. Keep PATH sanitisation: the WSL PATH still carries /mnt/c/Program Files/PostgreSQL/18/bin and Strawberry Perl, after the Linux entries.

- **Status:** in plan (Verification 1: oracle build, `./configure --enable-debug` with readline/ICU/zlib and a sanitized PATH; Established facts: Ubuntu-26.04 with pkgconf, readline and ICU 78.2; Windows interop entries sanitized).

#### TR-P16 · plan change

> §6: set the B/token target from the M2 measurement, or adopt token-only leaves. Replace wall-clock doubling tests with deterministic operation counters (tokens examined, trivia chars scanned, allocations), keeping wall-clock only as a smoke check.

- **Status:** in plan (Verification 5: doubling tests with deterministic operation counters; Verification 6: no per-token heap objects, a B/node budget fixed at M2, absolute targets from the M1 and M2 measurements). Token-only leaves are not in the plan; §6.1 lists them as an M2 option.

#### TR-P17 · plan change

> Terminators: replace stack scans with per-kind active counters.

- **Status:** in plan (Parser: Cursor, "per-kind terminator counters").

#### TR-P18 · plan change

> Optional: assign parent pointers in one iterative post-parse pass instead of constructor adoption. This removes last-writer-wins and speculation hazards and makes _parent effectively readonly; Roslyn red nodes likewise get their parent at creation.

- **Status:** not in plan: the plan keeps parent wiring in the generated constructor (Syntax tree, v1: Nodes). Without a ResetPoint in grammar code the speculation hazard is gone, and the validator checks parents.

### Plan alignment

The design predates several decisions the plan records. These places were changed to agree with the plan, and material from its API-shape decisions was added.

- Status tags, Sources: provenance labels U/R/P; the plan as the binding source; PostgreSQL cited at the pinned commit `4a80214…` instead of `origin/REL_19_STABLE` (plan: Context; decision log).
- §1, §1.6: the scope is the user's decision: source-backed, read-only, no per-token allocations; factory, `With*`, rewriters and incremental reparse are v1 non-goals, documented as a potential v2 in `v2-editable-tree.md` (plan: Context, user decisions; Syntax tree, v1).
- §1.11 (new): the v2-readiness constraints; the storage-free Abstractions kernel with sealed covariant overrides; the API-shape decisions (contextual-keyword model, NameCategory with the plan's six categories, text layer, no library recursion with the covered algorithms, `EquivalenceMode.Exact | Semantic`, internal ordering representation, versioning policy); the open `ExtensionSyntaxNode` question (plan: Syntax tree, v1; v2: Open conflict; Pluggable procedural languages).
- §1.1, §1.2: `TokenData` is 1:1 with `core_yylex` tokens and the UESCAPE-clause tokens stay in the table (was "the base_yylex view after the UESCAPE merge", with the merged span as the length); size test; `OtherCharacterToken` (plan: Syntax tree, v1: TokenData).
- §1.4: `LexicalKind` and the contextual-keyword `Kind`; `Value` typed as the `TokenValue` union and marked P, unconfirmed (was `object?`); `IsEquivalentTo(other, EquivalenceMode)`; a U& token's `Text` excludes its clause (plan: Syntax tree, v1: SyntaxToken; API shape decisions).
- §1.5: `UescapeClauseTrivia` as the one structured trivia exception, `NulTailTrivia`, and the per-tree position tables (plan: Syntax tree, v1: SyntaxToken; Lexer: Input domain).
- §1.6: `SyntaxNode` derives from the kernel's `LanguageSyntaxNode` with sealed covariant overrides; `IsEquivalentTo(EquivalenceMode)` replaces the `topLevel` flag; `GetText()` added (plan: Pluggable procedural languages; v2-readiness constraints).
- §1.9: the psql-script root; closed categories frozen per major; the open `ExtensionSyntaxNode` question (plan: Syntax tree, v1: Roots; Script API; v2: Open conflict).
- §1.10: `Location` plus `PostgresPosition` (Kind None as a first-class value) replace `Position`/`CursorPosition`; U+0000 ends the visible text (EOF there, `NulTailTrivia`, a library warning) instead of a one-character BadToken with 22021; lone surrogates are U+FFFD with a library warning instead of 22021 (plan: Diagnostics and error ordering: Diagnostic record; Lexer: Input domain).
- §2.1, §2.3: `[NameSlot(NameCategory)]` slot metadata; the walker is generated (was hand-written); `kwlist.h` vendored under `vendor/postgresql/`, byte-identical at `PG_COMMIT`; manifest-driven `SyntaxKind` (plan: Syntax tree, v1: Generator; API shape decisions; Solution layout).
- §2.4: the generator references the oldest Microsoft.CodeAnalysis with partial properties (was 4.14+ or the SDK's version) and detects `closed` by token text (plan: Solution layout).
- §3.1, §3.2, §3.3: per-kind terminator counters; the cursor API is Current, Peek, EatToken, EatToken(kind), TryEat (`Expect` became `EatToken(kind)`, the `Expect*` name eaters became `Eat*`); name predicates test the filtered kind (plan: Parser: Cursor).
- §3.4, §3.5: no ResetPoint in grammar code (was a speculation whitelist); shared prefixes parsed once and then branched on (was bracket jumps to decide); single-pass `ParseParen` (was memoized look-into-group decisions); decisions within Bison's read horizon; keyword versus name on Current plus Peek(1) (plan: Parser; Grammar spec results: lessons).
- §1.1 invariant 7, TV-055: the lookahead (Peek distance) budget replaces the speculation budget (plan: Verification 5).
- §3.7: the accounting rules as the plan lists them (ε +1, list bases, the 34 consistent ε-reduction states, the re-base per statement) and the YYDEBUG stack-height diffs as a gate (plan: Parser: Bison stack-depth accounting).
- §3.8: the trigger policy keyed by (production, alternative) and per call site, with the plan's list of rules reduced in both kinds of state; the error-position rule; RHS gating; the `gram.y: <nonterminal>` citation in the porting checklist (plan: Diagnostics and error ordering; Parser: Citations).
- §4.1, §4.2: the key `(RaiseIndex, Stage, Sequence)` with `horizon(k)` in core-token space (was `(TriggerIndex, Phase, Sequence)` with `p(j)` in parser-token space); NOTICE/WARNING reachability; the bounded-heap cap; the representation stays internal (plan: Diagnostics and error ordering).
- §4.7: cascade suppression applies only to recovery errors (plan: Parser: Recovery).
- §4.8: `StopAtFirstError` uses a virtual EOF at the earliest key (plan: Diagnostics and error ordering).
- §5.1: the worker contract; the shared re-entrant executor that never waits for a slot while holding one; the hard depth cap and the stack probe at Parse entry; thread-less degrade (plan: Parser: C# stack safety; Pluggable procedural languages: Host runtime).
- §5.3: only `OperationCanceledException` escapes (U). The design also let `ArgumentNullException`, `ArgumentOutOfRangeException` and `OutOfMemoryException` escape; the user decided on 2026-11-05 that API misuse may throw the standard argument exceptions (§5.3). Doubling tests use deterministic operation counters (plan: user decisions; Verification 5).
- §5.4: the plan's list of non-recursive algorithms; public walkers guard their depth and hop (plan: API shape decisions).
- §6.1, §6.3, §6.4: no per-token heap objects and a B/node budget fixed at M2 (was ≤ 64 B/token); targets set from the M1 and M2 measurements; the plan's columns (statements/s, ns/token, B/node), retained heap per KB, GC/JIT/R2R/AOT configurations, end-to-end cases, the OLTP and TPC-DS corpora (EULA first), the `pgo_bench` baseline, deterministic CI gates with throughput gated only on the reference machine, README publication, v1 results as the v2 baseline (plan: Verification 6). TV-039 uses the operation counters.
- §7: the position tables and trivia caches use the same `Interlocked` pattern; `LineMap` covers the whole text (plan: Syntax tree, v1).
- §8, §2.4, §6.4, §10: the plan's names. Namespaces are `Pg.Syntax.*` (was `PostgreSQL.Parser.*`), the generator is `src/Pg.Syntax.Generators`, the benchmarks `benchmarks/Pg.Syntax.Benchmarks`; the repository folder stays `PostgreSQL.Parser` (plan: Project identity; Licensing and packages; Solution layout).
- §8: `ParseOptions` loses `NamedataLen` and `ClientEncodingIsClientOnly`, because the input domain is UTF-8 with NAMEDATALEN 64 (TV-031 changed accordingly); `SyntaxTree` derives from the kernel and gains `GetText()`; the `Diagnostic` record has the plan's fields; script segments are the sent buffer plus an offset map (plan: Lexer: Input domain; Pluggable procedural languages; Diagnostics and error ordering: Diagnostic record; Script API).
- §10: paths under `src/Pg.Syntax/`, the manifest files, the Abstractions `Diagnostic`, `Scripting/` (plan: Solution layout).
- §3.8, §11: the error-site count follows gram.y at `PG_COMMIT` and `docs/grammar-spec/reconciliation.md`: 89 `ereport(ERROR)` plus six textual `parser_yyerror` call sites. The plan's Established facts say 96 = 89 + 7; the difference is reported, and the plan is not edited.
- Appendix: TV-005, TV-025, TV-031, TV-034, TV-050, TV-052 and TV-055 changed: `PostgresPosition`/`Location` instead of `CursorPosition`/`Position`, the UESCAPE clause as trivia, no NAMEDATALEN option, the contextual-keyword alias, the U+0000 tail, the lookahead budget.
- Risks: the plan's C# 15 fallbacks (M0 step 3), the versioning policy, the out-of-domain behaviour, the pinned commit (plan: M0; API shape decisions; Lexer: Input domain; Context).
- gram.y line numbers: the design text cites none; the review's citations (`target_el` 17557, `bare_label_keyword` entries 18783 and 18878, kwlist.h 303 and 408, nodeFuncs.c 1667–1676) were checked against `PG_COMMIT` and match, so nothing was re-based.

### Cross-document corrections

Changes made so this document agrees with the other normative documents, which own the material named.

- §1.2 ([lexer.md](lexer.md) owns the token-level layout, §2 and §9.1): the token layout is the plan's (`int Start, int Length, ushort Kind, ushort Flags, int Aux`, 1:1 with `core_yylex`, no stored ContextualKind). The flag table now lists only the bits the tree and parser use, with lexer.md's names: `HasLexError` (was `LexError`), `UescapeClause`, and `Quoted`, `EscapeString`, `DollarQuoted`, `NationalPrefix` and `HasUescape` derived rather than stored; the design's `HasLexDiagnostic`, `NeedsDecoding`, `StringForm` and `Uescape` bits are gone. `AsName` is this document's addition and uses one of lexer.md's four free bits. The filter pass computes the bracket partners (lexer.md §9.9). TV-022 and TV-028 use the flag name `HasLexError`.
- §1.4: `Kind` of the U& forms is `IdentifierToken`/`StringLiteralToken`, as the parser sees them (lexer.md §2).
- §2.3, §6.2, §6.3: the keyword lookup is lexer.md §9.8's allocation-free lookup (was described as a perfect hash).
- §1.5, TV-075 (grammar-spec R-15-OC-8; lexer.md §4.8, LV-034, LV-148): a string continued over lines (`'…'`, `E'…'`, `B'…'`, `X'…'`, `U&'…'`) is one core token whose text contains its gaps (whitespace, line breaks, `--` comments); a `/* */` comment ends the string. Trivia is derived only between tokens, so such tokens are never split.
- Grammar-spec R-13-OC-8 (VARIADIC is an optional keyword on the last `FunctionArgumentSyntax`): checked; this document has no `VariadicArgumentSyntax` slot, kind or example, so nothing changed.
- §8 ([pl-plugins.md](pl-plugins.md) §4 owns the `Diagnostic` record): this document no longer declares a second variant; it says how raw parsing fills pl-plugins.md's type (string `Id`, `Layer` RawParser, `Phase` null, `Component` "raw_parser", empty `Context`, `Location`, `PostgresPosition` with Kind and Base). The design's `SqlState` struct became `SqlStates` string constants to match pl-plugins.md's `string? SqlState`.
- §8: namespaces follow pl-plugins.md's rename (`Pg.Syntax.Syntax` for the tree types and the kernel, since 2026-12-24 `Pg.Syntax`; `Pg.Syntax.Text`, `Pg.Syntax.Diagnostics`). The remaining difference, pl-plugins.md's `SourceText Text` and `GetLines` versus this document's `string Text`, `TextSpan Span` and `LineMap`, is recorded in §8 as open for the M2 API review.
- §1.6: how the kernel's token-returning members (e.g. `FindToken`) map onto the core's `SyntaxToken` struct, which covariance cannot express, is recorded as fixed with the kernel API at the M2 API review.
- [v2-editable-tree.md](v2-editable-tree.md)'s Status section: v1 keeps `EquivalenceMode`, the `TokenValue` union (P), the Abstractions `Diagnostic` record, `SyntaxList.AsSpan`, and the plan's six NameCategory values without the v2 design's RoleId. This document agrees; nothing changed.

### User decisions (2026-11-05)

The user answered the open questions of M0 step 2 ([`../planning/decisions.md`](../planning/decisions.md)). Affecting this document:
- Q2: "no exception escapes" covers all SQL text and tree navigation; API misuse throws the standard argument exceptions; out-of-memory inside `Parse` becomes the internal-error diagnostic (§5.3).
- Q8: the severities stay Error/Warning/Notice (the Diagnostic record of `pl-plugins.md` §4).

### M0 step 3 findings (2026-11-12)

The language smoke test (`tests/Pg.Syntax.Smoke`, plan: M0 step 3) checked this design's C# 15 assumptions on the GA SDK 11.0.100. Changes to this document:
- §0 (sources and item 10), appendix risks: the union and `closed` rules are verified on GA, with the diagnostics the compiler reports (CS8509, CS8655, CS9382, CS9384); the risk entry is marked resolved.
- §1.8: switching over a union without a value throws `SwitchExpressionException`, and the compiler asks for a `null` arm where it can see the value may have none.
- §2.1: the conditional symbol is `PGSYNTAX_CODEGEN` (was `PGPARSER_CODEGEN`; plan: Project identity), and the generator adds the attribute declarations itself (P).
- §2.4: no `System.Index` on netstandard2.0. The step 3 generator confirms the two assumptions of TR-D12 on the Roslyn 4.12 API: optionality is read from `NullableAnnotation`, and `closed` is detected by its token text.

### M0 step 4 findings (2026-11-12)

The generator skeleton and the core's kind manifest exist (`src/Pg.Syntax.Generators`, `src/Pg.Syntax/Syntax/SyntaxKinds.manifest`). Changes to this document:
- §2.1: the diagnostic ids assigned so far.
- §2.3: the manifest format. The generator emits `SyntaxKind`, `SyntaxFacts` (kind names; keyword text, category and bare-label flag) and `SyntaxLanguageFacts` (the kernel's `LanguageSyntaxFacts`). The allocation-free keyword lookup, the fixed-token texts and the parser's category bitmasks arrive with the lexer (M1); node types, slot metadata, visitors and the walker with the tree API (M2).
- §2.4 (tests): the generator tests run on Roslyn 4.12, the oldest supported compiler, with direct assertions (manifest errors, declaration rules, incrementality). The build of the smoke library covers the current compiler and C# 15. Verify snapshot tests are added when the output settles (M2).
- The token and trivia kind names follow [lexer.md](lexer.md) §2; the names of the single-character tokens (`AsteriskToken`, `OpenBracketToken`, …) and all numbers are choices of M0 step 4 (P) and can still change until the first release.

### M0 step 6 findings (2026-12-03)

- The test vectors were recorded on PostgreSQL 19.0; see the note at the head of "Appendix: test vectors". PostgreSQL confirms the first error of every vector that has an SQL input.
- **A statement's location can be −1.** For the empty PL/pgSQL expression (mode `RAW_PARSE_PLPGSQL_EXPR`, empty text), `RawStmt.stmt_location` is −1: bison gives an empty production the location −1, and the expression then consists of empty productions only. Where the tree reports a statement's span from PostgreSQL's location, it has to allow for a statement without tokens. This concerns M8, where the PL/pgSQL modes become public.
- Otherwise a statement begins at its first token and ends at the `;` that follows it, or at the end of the text. The recorder checks this on every accepted record of the corpus.

### M2 spike findings (2026-12-22)

The spike (`src/Pg.Syntax/Parsing`; plan: M2, "Spike first") implements §3.2, §3.4, §3.7, §3.8 and parts of §4.2,
§4.8 and §5.1 without a tree. It covers all of M2's grammar by the milestone map and, beyond it, the WINDOW clause,
grouping sets, locking clauses, CALL, the transaction statements and the PL/pgSQL modes; not WITH, INTO, XMLTABLE,
JSON_TABLE and the other statements. What it found:

- **Extended to the whole grammar (later on 2026-12-22).** The numbers of the next point are those of the first
  report. The parser was then extended, part by part, to every rule of gram.y (3,476 rules), still without a
  tree. All 180,323 records of the corpus are in its gate and pass: the outcome, the first error with detail and
  hint, the notices before it, and the stack height at every shift; among them all 60,985 LR-state probes and
  all 2,869 records that end in an action's error. No statement needed tables or backtracking; the parser
  never looks further than two tokens behind the current one. The points below hold for the whole grammar unless they say
  otherwise.

- **Hand-written procedures match bison.** On all 63,850 corpus records that bison parses with the implemented
  rules alone (`tests/Pg.Syntax.Tests/Parsing/spike-rules.txt`, 1,715 of gram.y's 3,476 rules), the parser accepts
  what PostgreSQL accepts and reports PostgreSQL's first error (message, SQLSTATE, cursor position, hint), and its
  count of bison's stack equals the grammar oracle's at every shift. That includes 16,805 LR-state probes, 792
  sentences at bison's depth limit, 7,232 token mutants and 353 inputs that end in an action's error. No class of
  probes needed tables or backtracking, so the plan's "stop and take the evidence to the user" did not arise.
  - Of the 17,129 LR-state probes that aim at a state of the implemented rules, 16,753 are in this set. The others
    reach their state through a statement the spike does not have (`artifacts/parser-spike/_states.txt`).
  - Of the 61,166 records of the M2 gate set (`Oracle/gates.tsv`), 59,959 are in this set. The other 1,207 are
    statements of later milestones that fail inside an expression; see the last point.
- **§3.7, the steps that are compared.** Bison's stack can only run out at a shift or at the push of an *empty*
  rule. A reduction of a rule with symbols never raises the stack above the shift before it; comparing those too would
  mean closing every one-symbol rule of gram.y (`Iconst: ICONST`) in the parser. So §3.7's "the maximum Bison stack
  height between consecutive shifts" became: every shift and every push of an empty rule, in order, with the height
  after it and with whether bison had read the next token by then (`BisonModel.Agrees`; since 2026-12-23, before
  that only the heights at the shifts).
- **§3.7, the single pass over parentheses needs no lookahead beyond one token**, in expressions and in FROM alike:
  a group is decided at the first token that is not `(` and after each inner `)`. The two passes are separate
  procedures (`ParseParen`, `ParseFromParen`), because what a group can be differs; both hand a select's state on
  to the level above, which insertSelectOptions needs.
- **§3.8, the trigger can depend on how the construct before the check ended.** The checks of a select's tail and
  of a PL/pgSQL assignment come after the next token is read, unless the select ends in a clause that ends in a
  keyword (FOR READ ONLY; `OFFSET n ROWS` or `FETCH … ONLY` as the second limit clause): bison then reduces all the
  way without reading. `r.*.f := 1 FOR READ ONLY` reports `improper use of "*" at or near "ONLY"`. The same holds
  for the WITHIN GROUP checks after OVER. So some procedures return how they ended, and the check takes its
  trigger from that. This is the "per call site" case of §3.8, and it is more common than the four rules the plan
  names.
- **§3.8, `exprLocation`.** Without nodes, an operand carries the value PostgreSQL's `exprLocation` would give for
  its node, computed while parsing (`Operand.Location`). The rules that matter: parentheses leave no node; a
  subscripted value (`A_Indirection`) and some JSON nodes have no location; a binary node is at its left operand if
  that has a location, else at the operator; `x AT TIME ZONE z` is at AT; `x IS JSON` is at the first *token* of x.
  With the tree this becomes the iterative `PgLocation` of §3.8.
- **§5.1, every cycle of procedures needs the guard.** A JSON key is parsed without `ParseExpr`, and nested keys
  overflowed the stack until that procedure got a guard of its own. `ParserRecursionTests` now reads the parser's
  source and fails if a cycle of calls has no `EnterRecursion` on it. It matches calls by name and does not check
  that the guard comes before the recursive call.
- **Bison reduces by default before it finds a syntax error** (2026-12-23). In a state whose default action reduces an
  empty rule, a token that does not fit first pushes that rule. `foo` where a statement begins pushes
  `opt_with_clause`, `CREATE foo` pushes three times, and after a complete `SELECT x` every clause that is missing is
  pushed. At the stack limit such a push gives "memory exhausted" instead of the syntax error, at the same token. In
  most places the parser's procedures make these pushes anyway, because they take a missing part as empty and leave the
  error to the caller. 17 sites report the error themselves and push first (`SyntaxErrorAfterEmptyRule`).
- **Exactly 34 states can push an empty rule without reading on** (§3.7; `gram.output`; 2026-12-23). Whether bison
  has read on by then depends on what stands before, and for them the trigger follows from that:
  - behind a keyword, a closing parenthesis, or a name of one part (ColId, RoleSpec) it has not;
  - behind a qualified name (`LIKE t`) and behind a type name it has, because more of them could follow; a type name
    that ends in `ARRAY [n]` is complete by itself;
  - behind an optional part it has, unless that part was written. `CREATE ROLE x WITH` pushes the empty option list at
    WITH, `CREATE ROLE x` only once the next token is read.
  - One name is an exception: VALUES as the first column of an INSERT list, which could also begin a query.

  Every other empty rule is pushed with the next token read.
- **A name can be a function's or a column's in one and the same state.** Before `(`, a string, `:=` and `=>` bison
  takes it for a function's everywhere, also where that cannot go on. The error is then found at once, before any
  rule around the name is completed: `LIMIT 2, x := 3` is a syntax error at `:=`, not the error about `LIMIT #,#`.
  Likewise BETWEEN after a target expression is its label only before a token that can follow a target, and the
  operator before every other one.
- **Random walks over the automaton find what the corpus lacks** (`RandomWalks`, `ParserModelTests`; 2026-12-23). They
  start in every state that a text can reach and go on at random, and the grammar oracle says what bison does. Their
  first run found a wrong rejection: a constant whose type name begins with a type keyword, where only a constant can
  stand (`CYCLE a SET b TO json.c 's'`). Every test run does 200,000 walks, and 5,000 more nested so deep that the
  stack runs out inside the walk. Against PostgreSQL itself (`OracleRunner fuzz parser`): 10,000,000 inputs, half of
  them walks, half token mutants, with
  no difference in the notices or the first error (seed 20261224). 44,680 of them ran out of bison's stack.
- **Systematic inputs find what random ones do not** (2026-12-23). Three review agents went through the grammar rule by
  rule and compared about 100 million inputs with PostgreSQL. Two mistakes were left, neither of which any random
  campaign had met: `JSON_OBJECT(-1 VALUE 2)` was accepted, though the key must be a primary, and the comparison of two
  types (below) was wrong for some spellings.
- **Statements that share a beginning are parsed once.** After `CREATE [TEMP] TABLE name`, two tokens behind a
  parenthesis tell a list of column names (CREATE TABLE AS) from table elements. After ALTER, the kind of object,
  IF EXISTS and the name, the next one or two tokens choose between ALTER TABLE's commands, sequence options, the
  partition commands and the statements of other milestones (RENAME, SET SCHEMA, DEPENDS ON EXTENSION). Neither
  needed backtracking.
- **A check can need to know how a type name ended.** `ALTER TABLE t ALTER c SET AS int` reports its error
  before the next token is read, `SET AS foo` after it: bison completes INT at once and a plain name only at the
  token behind it. So `ParseSimpleTypename` returns that, as the select's tail and the interval fields do.
- **One check compares two types as nodes** (an ordered-set aggregate's VARIADIC arguments): INT equals INTEGER
  but not INT4, and CHAR is `pg_catalog.bpchar(1)`. Without nodes the parser compares the parts of the TypeName node
  (`CompareTypes`; until 2026-12-23 a text that stood for it). Modifiers that are expressions and written differently
  stay undecided until there are nodes.
- **Cost without a tree** (`ParserBenchmarks`, Release, this machine): on the 4.8 MB of the natural corpus that the
  parser implements (statements of 90 bytes on average), lexing takes 29 ms (165 MB/s, 18.9 allocated bytes per
  token) and lexing with parsing 48 ms (99 MB/s, 23.5 bytes per token). So deciding what PostgreSQL decides costs
  about two thirds of the lexer's time, and the 4.6 bytes per token are the parser object itself, one per
  statement, which a cache could save (§3.1). With the whole grammar and the whole natural corpus (9.6 MB, 2026-12-23):
  lexing 51 ms (190 MB/s), lexing with parsing 66 ms (146 MB/s), so 8 ns per token for the parser. This is the baseline
  for the cost of building nodes.
- **The gate-set rule missed rules that have begun.** A record belonged to "the earliest milestone whose
  nonterminals cover both its oracle trace up to the first error and the items of its error state" (plan). The
  items of the error state are those of the top of bison's stack only. `CREATE TABLE t (i int DEFAULT (100, ))`
  reduces only expression rules and stops in an expression state, so it counted for M2, though no parser reaches
  that state without CREATE TABLE. The user decided on 2026-12-22 that every rule bison had begun anywhere on its
  stack counts; `gates.tsv` is computed that way since 2026-12-23 (`RulesInProgress`; oracle.md §7.2).

### M2 tree findings (from 2026-12-23)

The parser builds the tree: `SyntaxTree.Parse` gives nodes for every expression, type and query, that is for the
grammar of M2 and M3 and for the PL/pgSQL modes. What the trees look like is written out in
`tests/Pg.Syntax.Tests/Syntax/tree-examples.txt`.

- **What is there, and what is not yet.** A statement of a later milestone is an `UnmodeledStatementSyntax`, which has
  only its tokens; that node goes away with M8. After the first error the parser sees the end of the input: what the
  grammar requires is missing (missing tokens, `Missing…` nodes), and the rest of the text is `SkippedTokensTrivia` of
  the end token (until recovery came, below). What is missing of the API is listed in
  [API not built yet](#api-not-built-yet).
- **Built differently from the first design** (Claude's choices, P). Every parse has a parser object of its own, with no
  cache behind it (§3.1). There is no skip log (§1.3), and the cap on diagnostics needs no heap (§4.2). A node has one kind
  (§2.1), and the walker is written by hand (§2.3). Of the stack safety of §5.1 the guard and the second run on a large
  stack exist. Each section says what holds.
- **The procedures did not change their decisions.** They return their nodes now, and the calls that count bison's stack
  stand where they stood, so the gate and the walks prove the same as before.
  - Lists grow on one stack of nodes and one of separators in the parser, and are copied to an exact array when they
    end. Nested lists use the same stacks.
  - `EatName` marks a word as a name when it is shifted (`AsName`). Where a keyword turns out to be a function's name only
    later (`overlay(a, b)`), it is marked then.
  - `f(1) 'x'` is parsed as a call until the string shows that `f(1)` is a type. The arguments then move into the type's
    modifiers (`Detach`), the only place where a node changes its parent.
  - An action's error can leave a shifted token that no node can have (`f(a => 1) 'x'`). It is given back and skipped.
- **The shape is compared with bison's parse** (`TreeShape`, `tree-shape.txt`). Every reduction of a nonterminal that has
  a node covers the same tokens as that node, and every node covers what bison reduced to a nonterminal it stands for. So
  precedence, associativity and what belongs to what are bison's. It holds on all 180,544 records of the corpus and on
  every random walk; for a rejected text, for what bison had reduced before the error. The first complete run
  found nothing wrong in an accepted text.
- **The node catalogue departed from §1.9 in two places**, and §1.9 follows it now. `TypeNameSyntax` is a node (SETOF, the
  type, the array bounds), and the closed category is `SimpleTypeNameSyntax` below it, as in gram.y (Typename,
  SimpleTypename). The expression of `PlpgsqlExpressionRootSyntax` is optional, because PostgreSQL accepts an empty text
  as a PL/pgSQL expression; the same holds for what stands behind the `:=` of an assignment.
- **The node model was reviewed** (later on 2026-12-23). The changes are proposals (P) for the API review:
  - `x = ANY (SELECT 1)` and `x = ANY (y)` are two nodes, as for IN. `QuantifiedSubqueryComparisonExpressionSyntax` has the
    query; `QuantifiedComparisonExpressionSyntax` has the array and the parentheses, which belong to gram.y's rule. So a
    `ScalarSubqueryExpressionSyntax` is only what c_expr makes of a query: a value. `TreeShape` holds this.
  - The name of a function is a node of its own, `FunctionNameSyntax` (gram.y: func_name), because other words need quotes
    there than in a `QualifiedNameSyntax` (§1.11). It stands in calls and in TABLESAMPLE.
  - Slots are named by one rule (§2.1), and the same thing has the same name in every node: `Precision` for the time and
    interval types, `IntervalQualifier`, `Specification` for a window.
  - `JsonInputSyntax` is gram.y's json_value_expr, what a JSON function reads. It was called JsonValueExpression, which
    sounds like the function JSON_VALUE. That one is a `JsonPathFunctionExpressionSyntax`, with JSON_QUERY and JSON_EXISTS.
  - Two members say what the kinds of the tokens do not. `XmlTableColumnOptionSyntax.OptionKind`: PostgreSQL takes an
    identifier with the value `path` or `default` for the option of that name. `FunctionCallExpressionSyntax.IsSystemFunction`:
    `json_object(a, b)` is always the function of `pg_catalog`, `"json_object"(a, b)` is looked up.
  - The walker made an object for every node. On a deep tree each garbage collection reads the whole deep stack, so a walk took
    quadratic time. Now it allocates nothing (`NodeApiTests`).
- **A list of tokens is a range** (§1.7): the handles of its first and last token. The tokens of an unmodeled statement cost
  nothing then. The first version copied them, which was quadratic for statements nested in each other.
- **Cost** (`ParserBenchmarks`, the natural corpus, this machine): lexing with parsing runs at 83 MB/s with the tree,
  146 without; 110 allocated bytes per token, 20 of them the lexer's. The estimates were at least 60 MB/s and about 90
  bytes (§6.1, §6.3). With recovery the speed is the same for accepted text, and the parser object is larger: 116 bytes per
  token. Nothing is tuned yet. The statements are short (17 tokens on average), so what a parse
  allocates once counts for much.
- **Recovery** (later on 2026-12-23): §4.3 to §4.8 describe it as it is. What it makes of faulty texts is written out in
  `tests/Pg.Syntax.Tests/Syntax/recovery-examples.txt`. The tests hold it to these rules:
  - on every record of the corpus and every random walk, the notices and the first error are those of the parse that
    stops, and the tree is whole (`RecoveryChecks`);
  - on all faulty texts of the corpus: the statements behind a faulty one have the trees they have alone, and each
    statement's first error is the one it has alone (`RecoveryTests`);
  - scripts of several statements with random mistakes; and some thirty kinds of long faulty texts in linear time.
  - They found two mistakes. A syntax error behind a broken UESCAPE clause came before the clause's own error (§4.8, the
    horizon). And two searches for the end of a statement were quadratic: one read to the end of the text for every
    word that begins a statement, one for every function body without its END.

- **The tree and the recovery were reviewed** (later on 2026-12-23): seven reviewers with one task each, and verifiers for
  three of them. They made 75 points, some of them the same, and one of those that were checked was refuted.
  - **The tree was right** in some 45 million generated texts but for one case: a PL/pgSQL expression of which nothing is left
    (`= UNION`) became a node without a token, and its span threw.
  - **The first errors were right** in 680,000 texts compared with PostgreSQL.
  - **Not linear were** the search for the next clause in queries that are never closed, the message about a name with
    many parts, the search for the END of a function's body behind many semicolons, and the walker (above).
  - **Recovery threw away too much**: often a clause, the joins behind an error or the next statement. The reviewer proposed
    fourteen more rules. Instead the parser tries corrections now (§4.4), which covers the mistakes behind all of them. A
    fifteenth proposal was about the lexer: a quote that is never closed takes the rest of the script with it. The user
    decided about that on 2026-12-24 (§4.9).
  - A clause `UESCAPE` that is not right belongs to its literal now, as §1.5 says.
  - A caller with little stack left does not lose its process any more (the probe of §5.1).
  - A diagnostic for which PostgreSQL has no position has a location: the last token of what it is about.
- **The corrections were reviewed too** (the night of 2026-12-23): four reviewers, 40 points.
  - Parentheses that were matched again for a faulty statement kept their new partners behind it, so the statements after it
    could change. Now every statement of a faulty script has the tree it has alone; `RecoveryTests` compares that on random
    scripts, and it finds the old mistake.
  - One rule asked for no budget and was quadratic (416 KB took 171 s).
  - An attempt that saw the end of its window inside of a parenthesis did not count as fitting, so in long lists a worse
    correction won.
  - Many proposals for what to try came from 886 texts written by hand. Those in a construct that has only begun, behind a
    WITH clause and for a clause in the wrong place mattered most.
  - **Not taken over**: forms of other database systems (names in brackets or backticks, `TOP 10`, `WITH (NOLOCK)`,
    `INTERVAL 7 DAY`). They get errors like any other text.
- **A missing quote costs its line, not the rest of the script** (2026-12-24, §4.9).
  - The simple rule, to end the literal that is left over at its line, was measured first and hardly helped: with strings in
    the statements behind the mistake, 91 % of those were still lost.
  - Errors that are not reported have to count when readings are compared, or the wrong literal can win.
  - **Reviewed the same night** by four reviewers and four verifiers: 31 points, none of them refuted. The first error was
    always right. An error of an earlier statement that stood behind the literal threw. `StopAtFirstError` went on behind a
    lexer error after a complete statement. The bodies of functions in single quotes were cut if their statement had another
    mistake. And the comparisons had no budget for what the corrections read there: 1 KB took 0.2 s, 8 KB 1.4 s.
  - `COMMENT ON` behind a missing semicolon was not taken for a statement, and `CREATE OR REPLACE`, `CREATE GROUP`,
    `CHECKPOINT (…)` and `UNLISTEN *` neither. They are now, also where no quote is missing. The 60,416 statements of
    PostgreSQL's test suites are each tried behind a line without its semicolon, and without its quote
    (`Every_kind_of_statement_begins_behind_a_line_without_its_end`): 37 and 116 are not recognized. Fifteen of them begin
    with a parenthesis; the others are one word (`ABORT;`) or a word and a string (`LOAD 'x'`), and of the 116 most have
    double quotes or dollar quotes in an odd number.
  - **Strings of several lines were reviewed** the same night by three reviewers and three verifiers: 25 points, none refuted.
    The first errors and the trees were right in about 3 million texts. The rules were not good enough: with some kinds of
    texts behind the string, or in statements without nodes, more was lost than before. What an ending counts, where a
    comparison ends and what begins a statement was changed after that, and two rules were dropped that no measurement
    supported. The switches and the numbers of each try are not kept; every rule that is left has a text
    in the tests that comes out wrong without it.
  - **The repairs in a line were reviewed** the same day by three reviewers and three verifiers: 15 points, one of them by
    design. The first errors and the trees were right in 2.6 million texts. Lines that were tried as statements used up
    the budget of the comparisons, so beside a string with 150 lines like `set …` nothing was repaired. A literal was
    searched again for every faulty statement before it, which took up to 6 s for a megabyte with the invariant globalization
    of .NET and 0.5 s without. A right string before a missing semicolon was torn. And ten changes of the rules went
    unnoticed by the tests. All of that is mended.
- **The rest of the API** (2026-12-24, §1.4 to §1.11, §5.3, §7, §8). Four reviewers looked at a written proposal before anything was built (48 points), and four at the code, each with a verifier (34 points, one of them by design).
  - The proposal would have called `json_object(a)` and `"json_object"(a)` the same, had no way to say which statement is faulty, and had an extension indexer that does not compile. All of that was free to change then.
  - Against the version before: 6 million comparisons of trees, tokens and diagnostics, one difference. That was an old mistake of the recovery, which both versions had: with a literal that ends without its quote, a parenthesis of the next statement could close a group of this one, and was skipped too. A part of a text against its copy: 3.2 million, no difference. Parsing is 2 to 3 % slower, and a tree takes 72 bytes more.
  - The mistakes in the new code were in what had been tested with too little imagination: names whose neighbours nobody had thought of, a cancellation that every test met in the lexer, nodes inside of trivia, spans that overflow.
  - The table of missing tokens had entries that no node had, in two places. `TreeValidator` looks at that now.

#### API not built yet

Nothing: what §1.4 to §1.8, §2.3 and §8 declare was built on 2026-12-24, in four parts, and `LargeStackSize` with the stack safety. What was left out
on purpose is in §8 and §1.4.

The code has a few members that the design does not name: `RawKind` on nodes, `ToLanguageSyntaxToken` on tokens,
`SeparatorCount` on separated lists, and `FullSpan` and `Any` on trivia lists.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
