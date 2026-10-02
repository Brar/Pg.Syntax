# Roslyn parser architecture briefing

> Verbatim final report of the `Explore` agent "Explore Roslyn parser architecture" (agent `a097885aac948c33b`), produced during planning on 2026-10-01.
> Line numbers refer to the working-tree checkout at that time (master = 20devel) unless stated otherwise.

I've finished the exploration. Plan mode was on but this was read-only work, so nothing was modified and no plan file was needed.

# Roslyn parser architecture briefing (for a PostgreSQL recursive-descent parser)

**Locations** (all absolute):
- Parser/lexer: `C:\Users\brar\dev\PostgreSQL.Parser\refs\roslyn\src\Compilers\CSharp\Portable\Parser\` — `SyntaxParser.cs`, `SyntaxParser.ResetPoint.cs`, `LanguageParser.cs`, `Lexer.cs`, `AbstractLexer.cs`, `SlidingTextWindow.cs`, `QuickScanner.cs`, `LexerCache.cs`
- Core syntax: `C:\Users\brar\dev\PostgreSQL.Parser\refs\roslyn\src\Compilers\Core\Portable\Syntax\` — `GreenNode.cs`, `GreenNode.NodeFlagsAndSlotCount.cs`, `SyntaxNode.cs`, `SyntaxToken.cs`, `SyntaxTrivia.cs`, `InternalSyntax\{SyntaxList.cs, SyntaxListBuilder.cs, SeparatedSyntaxListBuilder.cs, SyntaxListPool.cs, SyntaxNodeCache.cs}`
- Utilities: `C:\Users\brar\dev\PostgreSQL.Parser\refs\roslyn\src\Compilers\Core\Portable\InternalUtilities\{StackGuard.cs, TextKeyedCache.cs}` and `...\Core\Portable\Collections\ArrayElement.cs`
- C# syntax: `C:\Users\brar\dev\PostgreSQL.Parser\refs\roslyn\src\Compilers\CSharp\Portable\Syntax\{Syntax.xml, SyntaxKindFacts.cs, InternalSyntax\SyntaxToken*.cs}`
- Generator: `C:\Users\brar\dev\PostgreSQL.Parser\refs\roslyn\src\Tools\CompilerGeneratorTools\Source\CSharpSyntaxGenerator\`

## 1. Token management (`SyntaxParser.cs`)
- **Buffer:** `ArrayElement<SyntaxToken>[] _lexedTokens` (L30). It comes from a pool (`s_lexedTokensPool`) and starts at `CachedTokenArraySize = 4096` slots (L39–43).
  - Three indices track it: `_firstToken` (absolute index of slot 0), `_tokenOffset` (the current token) and `_tokenCount` (slots filled). `CurrentTokenPosition = _firstToken + _tokenOffset` (L1191).
- **Pre-lexing:** `PreLex()` (L138) lexes up front up to min(4096, text length / 2) tokens. LanguageParser turns this on (`preLexIfNotIncremental: true`).
- **`CurrentToken`** (L316) is `_currentToken ??= FetchCurrentToken()`, which lexes more tokens on demand (`AddNewToken` L341). `PeekToken(n)` (L466) gives unbounded lookahead.
- **Growing the buffer:** `AddLexedTokenSlot` (L425) slides the window left with `Array.Copy` when the current position is past half the array and no reset point pins the start (`_resetStart`). Otherwise it doubles the array.
- **Consuming tokens:**
  - `EatToken()` (L486) calls `MoveToNextToken` (L500), which saves `_prevTokenTrailingTrivia` (used later to place diagnostics).
  - `EatToken(kind)` (L521): if the kind doesn't match, it returns `CreateMissingToken` (L552), i.e. a zero-width `SyntaxFactory.MissingToken` plus a diagnostic. The current token is not consumed.
  - `EatTokenAsKind` (L537): returns the missing token and attaches the wrong token to it as skipped trivia, so the wrong token is consumed.
  - Other variants: `TryEatToken` (L497), `EatToken(kind, ErrorCode, reportError)` (L589), `EatTokenEvenWithIncorrectKind` (L609), `EatTokenWithPrejudice` (L638).
- **Backtracking:** `ResetPoint` (`SyntaxParser.ResetPoint.cs` L11) is a readonly struct holding {ResetCount, Mode, Position, PrevTokenTrailingTrivia}.
  - `GetResetPoint` (L158) increments `_resetCount` and records the `_resetStart` low-water mark. `Reset` (L170) moves `_tokenOffset` back. `Release` (L209) decrements the count.
  - Tokens are never re-lexed when backtracking; they stay in the buffer.
  - LanguageParser extends the reset point with its own context (`_termState`, IsInAsync, IsInQuery; L14668). It also has a `ref struct DisposableResetPoint` (L14643), used as `using var _ = GetDisposableResetPoint(resetOnDispose: true)` for lookahead scans.
- **Errors:** errors are data, not exceptions.
  - A diagnostic is `SyntaxDiagnosticInfo(offset, width, code)`, with the offset relative to the node. `WithAdditionalDiagnostics` (L732) attaches it.
  - `GetDiagnosticSpanForMissingNodeOrToken` (L783): if the previous token ended a line, the error is zero-width at the end of that line; otherwise it underlines the next token.
  - `AddSkippedSyntax` (L1018) turns junk tokens into `SkippedTokensTrivia`.
  - `IsMakingProgress` (L1178) guards loops against hanging. LanguageParser's recovery helpers (`SkipBadTokensWithExpectedKind` L4579, `ParseCommaSeparatedSyntaxList` L14512) build on these.

## 2. Lexer
- **SlidingTextWindow** is a struct holding a pooled `char[4096]` chunk of the source (`DefaultWindowLength` L58).
  - `PeekChar()` (L324) returns the sentinel `InvalidCharacter = '\uFFFF'` at end of input and reloads the chunk when needed.
  - Other members: `PeekChar(delta)` (L346), `NextChar` (L307), `AdvanceChar(n)` (L268, no bounds check), `TryAdvance(c)` (L255), `Reset(pos)` (L219), `IsReallyAtEnd` (L239), `CurrentWindowSpan` (L155, a span for fast paths), `TryGetTextIfWithinWindow` (L203).
  - `GetText(start, intern)` (L394/402) returns constant strings for very common cases (single space, newline, CRLF) and otherwise interns through a `StringTable`.
- **AbstractLexer:** `Start()` (L32) sets `LexemeStartPosition` and clears errors. `AddError` (L48–89) collects errors in a list created only when needed; offsets are relative to the lexeme start (L103).
- **`Lex(mode)`** (`Lexer.cs` L248): `QuickScanSyntaxToken() ?? LexSyntaxToken()` (L258).
  - `LexSyntaxToken` (L292) runs: leading trivia, `Start`, `ScanSyntaxToken(ref TokenInfo)` (L425, a switch on the first character), `GetErrors`, trailing trivia, then `Create` (L327).
  - `Create` builds the green token and attaches the lexer errors with `WithDiagnosticsGreen` (L417).
- **Trivia:** `LexSyntaxTrivia(isFollowingToken, isTrailing, ref list)` (L1872).
  - Trailing trivia stops after the first end-of-line (L1968). Doc comments and directives are never trailing.
  - Everything after that line break becomes leading trivia of the next token.
  - `ScanWhitespace` (L2275) hashes the whitespace (FNV). A single space returns a shared singleton; runs under 42 chars are deduplicated via `LexerCache.LookupWhitespaceTrivia` (L186).
- **Identifiers and keywords:**
  - `ScanIdentifierOrKeyword` (L1815) tries `ScanIdentifier_FastPath` (L1321) first: a tight ASCII loop over the window span, interning straight from the span. Unicode, escapes and `@` fall back to `ScanIdentifier_SlowPath` (L1421).
  - Keyword lookup is `LexerCache.TryGetKeywordKind` (L174). It skips text longer than `MaxKeywordLength = 10` (L37). Otherwise it uses a memoizing `CachingIdentityFactory<string,SyntaxKind>` (pool of 512, L20) over `SyntaxFacts.GetKeywordKind` (L880, a big `switch(text)`) and then `GetContextualKeywordKind`.
- **QuickScanner** (`QuickScanner.cs`) is a table-driven fast path:
  - A byte table `CharProperties` (L278) classifies characters below 0x180. A state table `s_stateTransitions[state, flag]` (L54) drives the scan.
  - `QuickScanSyntaxToken` (L192) looks at up to `MaxCachedTokenSize = 42` characters while computing an FNV hash. It only accepts simple shapes: identifier/number/punctuation, plus trailing whitespace and at most one newline.
  - On success, it looks up the token text including its trailing trivia in `LexerCache.LookupToken` (L231). A miss calls `CreateQuickToken` (L261), which re-lexes the normal way and caches the result. So repeated tokens such as `x␠` or `;\n` become one shared green instance.
  - The cache is `TextKeyedCache`: a 2048-entry local table per lexer plus a static shared 64K table with 16-entry buckets.
- **Bad characters:** the default case (L688–732) produces a BadToken with `ERR_UnexpectedCharacter`. After 200 of them (`_badTokenCount`, L713) the rest of the file becomes one token.

## 3. Expression parsing (`LanguageParser.cs`)
- **Precedence:** `enum Precedence : uint` (L11197) runs from Expression = 0 up to Primary. `GetPrecedence(SyntaxKind)` (L11223) is keyed on the *expression* kind. `IsRightAssociative` is at L11173.
- **Entry chain:** `ParseExpression` (L11059) → `ParseWithStackGuard` → `ParseExpressionCore` (L11066) → `ParseSubExpression(Precedence.Expression)`.
- **`ParseSubExpression`** (L11432) is the depth guard: `_recursionDepth++`, `StackGuard.EnsureSufficientExecutionStack(_recursionDepth)`, then `_recursionDepth--`.
- **`ParseSubExpressionCore`** (L11447):
  - If a statement keyword appears, it creates a missing identifier with `ERR_InvalidExprTerm`.
  - A prefix unary operator becomes `PrefixUnaryExpression(op, EatToken(), ParseSubExpression(GetPrecedence(opKind)))` (L11466).
  - Otherwise it parses await/query/throw or a primary expression.
- **`ParseExpressionContinued`** (L11532) is the precedence-climbing loop:
  - `GetExpressionOperatorTokenKindAndExpressionKind` (L11733) finds the next operator. It merges `>` `>` into `>>` only when no trivia separates them (the lexer never emits `>>`), and it checks `ContextualKind` so `with` works as an operator.
  - The loop stops if the new operator's precedence is lower, or equal and not right-associative (L11573–11578).
  - The right operand is `ParseSubExpression(newPrecedence)` (L11631). The conditional `?:` is handled after the loop (L11552).
  - Precedence inversion gets a diagnostic instead of a parse failure (L11583).
- **Postfix operators:** `ParsePrimaryExpression` (L11942) runs an iterative `parsePostFixExpression` loop (L12128) over `(`, `[`, `++`/`--`, `.`, `->`, `?.` and `!`. No recursion is involved.
- **Stack guard:**
  - `StackGuard.cs` (L13/L25) only calls `RuntimeHelpers.EnsureSufficientExecutionStack()` once depth exceeds `MaxUncheckedRecursionDepth = 20`.
  - The `InsufficientExecutionStackException` is caught once, in `ParseWithStackGuard` (L207). `CreateForGlobalFailure` (L223) then turns the whole file into one skipped token with `ERR_InsufficientStack`.
  - The same guard pattern appears at L240, L2576, L3225 and L8292.

## 4. Tree representation
- **Green nodes** are immutable, have no parent, and store widths rather than positions.
  - Fields: `ushort _kind` (L40), a 16-bit `NodeFlagsAndSlotCount` (4 bits slot count + 12 bits flags), and `int _fullWidth`.
  - Diagnostics and annotations are kept out of the node in static `ConditionalWeakTable`s (L44–48); the node only carries a flag bit.
  - `AdjustFlagsAndWidth` (L120) passes the `Contains*` and `IsNotMissing` flags up to the parent and adds up widths. Children are typed readonly fields read through `GetSlot`; `CreateRed` is at L978.
- **Red nodes** (`SyntaxNode.cs`) hold `Green`, `_parent` and an absolute `Position`.
  - Children are created lazily and cached with `Interlocked.CompareExchange` (`GetRed` L137, `GetRedAtZero` L155).
  - The parent of a list element is the list's parent (`GetRedElement` L212). Large lists can hold children weakly (`GetWeakRedElement` L252, `ShouldCreateWeakList` L1659).
- **Public token and trivia types:** `SyntaxToken` (L22) and `SyntaxTrivia` (L24) are readonly structs of {parent, green node, position, index}, so they are never allocated on the heap.
- **Internal token classes** come in one shape per need: `SyntaxToken`, `SyntaxTokenWithTrivia`, `SyntaxIdentifier[WithTrailingTrivia|WithTrivia|Extended]`, `SyntaxTokenWithValue<T>`.
  - Shared singleton tables (`s_tokensWithNoTrivia`, `…SingleTrailingSpace`, `…SingleTrailingCRLF`; L144–159) cover keywords and punctuation. Their text comes from `SyntaxFacts.GetText(kind)`.
- **Lists** are green nodes with `RawKind == ListKind (1)`. `List(a)` returns `a` itself. Two- and three-child lists use dedicated cached classes; `WithManyChildren` covers fewer than 10; `WithLotsOfChildren` precomputes child offsets (`SyntaxList.cs` L22–96). Separated lists alternate element and separator slots.
- **Builders:** `SyntaxListBuilder` flattens nested lists and `ToListNode()` (L175) picks the smallest list shape. `SeparatedSyntaxListBuilder<T>` is a struct wrapper with `AddSeparator`. `SyntaxListPool` (one per parser, `_pool` L26) offers `Allocate<T>`, `AllocateSeparated<T>`, `Free` and `ToListAndFree`.
- **`SyntaxNodeCache`** (L123) is a static, 65,536-slot direct-mapped table with no collision handling. It deduplicates nodes with at most 3 children whose own children are already cached, compared by reference. Nodes with diagnostics are never cached.

**Performance design in short:**
- Green trees are small and shareable: identical subtrees are reused, and storing widths instead of positions enables incremental reuse. The red facade is built lazily, only when someone asks.
- Rare data (diagnostics, annotations) lives outside the node behind a flag bit, and the node header is bit-packed.
- Tokens and trivia are deduplicated, and strings are interned.
- Pooling is used throughout: token array, character window, `LexerCache`, `StringTable`, list builders. `ArrayElement<T>` wraps array slots to avoid covariant array-store checks.

## 5. Code generation
`Syntax.xml` L691–757, abridged: the two `<Kind>` lists of 22 entries each are shortened.
```xml
<Node Name="BinaryExpressionSyntax" Base="ExpressionSyntax">
  <Kind Name="AddExpression"/>  <!-- …21 more expression kinds… -->
  <Field Name="Left" Type="ExpressionSyntax">
    <PropertyComment><summary>ExpressionSyntax node representing the expression on the left of the binary operator.</summary></PropertyComment>
  </Field>
  <Field Name="OperatorToken" Type="SyntaxToken">
    <Kind Name="PlusToken"/>  <!-- …21 more token kinds… -->
    <PropertyComment>…</PropertyComment>
  </Field>
  <Field Name="Right" Type="ExpressionSyntax">…</Field>
  <TypeComment>…</TypeComment><FactoryComment>…</FactoryComment>
</Node>
```
- **Model:** the file is a `<Tree>` of `PredefinedNode`, `AbstractNode` and `Node` elements. Field attributes (`Optional`, `Override`, `New`, `MinCount`, `AllowTrailingSeparator`) are defined in `Model\Field.cs`, along with `Choice`/`Sequence`.
- **Generator project:** `CSharpSyntaxGenerator.csproj` builds two targets.
  - The `$(NetRoslyn)` build is a console exe (`Program.cs`, for tests, the `.g4` grammar and `/sig`).
  - The `netstandard2.0` build is an `IIncrementalGenerator` (`SourceGenerator.cs` L23). It filters additional files to `Syntax.xml` (L52), deserializes it with `XmlSerializer`, and emits three files (L111–113):
    - `Syntax.xml.Internal.Generated.cs`: green classes, green visitor/rewriter, the context-aware factory and the static green factory. Example output: green `BinaryExpressionSyntax` at L2709; its factory at L29420 validates kinds and goes through the node cache.
    - `Syntax.xml.Syntax.Generated.cs`: red classes with lazy child fields and `With*`/`Update`/`Add*` methods.
    - `Syntax.xml.Main.Generated.cs`: the public visitors, `CSharpSyntaxRewriter` and the public `SyntaxFactory`.
- **Build wiring** (`...\CSharp\Portable\Microsoft.CodeAnalysis.CSharp.csproj`):
  - L24–31: a `ProjectReference` to the generator with `OutputItemType=Analyzer`, `ReferenceOutputAssembly=false` and `SetTargetFramework=TargetFramework=netstandard2.0`.
  - L37: `<AdditionalFiles Include="Syntax\Syntax.xml"/>`.
  - L19–20 and L49: `EmitCompilerGeneratedFiles` writes the generated files to `Generated\`, and `Compile Remove` excludes them from compilation. The checked-in copies are only there for browsing.

## 6. Contextual keywords
- **Lexer** (L1842–1850): a contextual keyword gets `Kind = IdentifierToken` and `ContextualKind = <keyword>`; a reserved keyword gets `Kind = <keyword>`. The relevant tables are in `SyntaxKindFacts.cs`: `IsReservedKeyword` (L40), `IsContextualKeyword` (L1253), `GetContextualKeywordKind` (L1337).
- **Storage:** the green token's `ContextualKind` defaults to `Kind` (`InternalSyntax\SyntaxToken.cs` L251). Only `SyntaxIdentifierExtended` and `SyntaxIdentifierWithTrivia` store the extra field, chosen by `Identifier(contextualKind, …)` (L221), so plain identifiers pay nothing. The public extension is `ContextualKind()` (`CSharpExtensions.cs` L67).
- **Parser:**
  - It tests `CurrentToken.ContextualKind == X`, often with extra lookahead or a reset-point scan.
  - If the word acts as a keyword, `EatContextualToken` (L645/659) calls `ConvertToKeyword` (L1104), which rebuilds the token as a real keyword and keeps its trivia and diagnostics. If it acts as a name, the token stays an identifier.
  - `IsTrueIdentifier` (L6019) rejects identifiers that are acting as keywords in the current context; `ConvertToIdentifier` (L1123) goes the other way.
  - Context flags are copied onto nodes through `SyntaxFactoryContext` (as `FactoryContextIs*` node flags).

**What changes for PostgreSQL:**
- PostgreSQL's keyword categories depend on position, so you'll need a category table plus predicates such as `IsColId`, `IsColLabel` and `IsTypeFuncName`.
- `MaxKeywordLength` needs to be about 17 (`current_timestamp`).
- Keyword lookup must be case-insensitive (fold ASCII case into a buffer first), and quoted identifiers must skip the lookup.
- In the QuickScanner tables, `-`, `/`, quotes and `$` must be marked "complex", and the custom-operator characters need their own handling.
