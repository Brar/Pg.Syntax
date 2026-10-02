# editable-tree-design / apply-fixes

> Verbatim rendering of agent `a902b1194bb76300d` (phase: Fix) from workflow run `wf_a2b954c0-e7d`.
> Raw result: [`06-apply-fixes.json`](06-apply-fixes.json). Review fixes from later agents are NOT applied here.

### planSection

### Syntax tree: Roslyn-style editable two-layer tree (DECIDED, user 2026-10-02)
Specs: `docs/design/syntax-tree.md` and `docs/design/editing-and-ide.md`. One tree serves validation, analysis,
formatter, linter with fixes, refactorings, SQL generation and IDE/LSP, superseding the v1 tree and the v2 document.
- **Pipeline**: `SourceText` → `TextWindow` → lexer (resumable in INITIAL) → `TokenWindow` (pooled transient
  `TokenData`, never retained; windows end after a `;` with an empty bracket stack; amortized compaction)
  → filter → RD parser → `TokenBuilder` + generated green factories → green root → `SyntaxTree` → lazy red nodes.
- **Green layer** (internal, position-independent; shared across trees, incremental versions and threads):
  - `GreenNode` 24 B [Roslyn]: ushort kind, 12 flag bits + 4-bit slot count, int full width. Nonterminals (32 B) also
    cache their leading/trailing trivia widths, so `Span` stays O(1) on 1M-deep left-associative chains.
  - Tokens own text and trivia: `FixedToken` singletons, `TextToken`, `Identifier`/`Integer`/`StringToken` (lazy
    `ValueText`), `ContextualIdentifierToken` (a name spelled like a keyword: `Kind = IdentifierToken`, `LexicalKind`
    = the keyword), `MissingToken`. `N'…'` is two tokens as in scan.l (NCHAR spelled `N`/`n`, then the string);
    `U&… UESCAPE 'c'` is one token whose trailing trivia ends in protected structured `UescapeClauseTrivia`.
  - Trivia items [Roslyn]: whitespace, EOL (CRLF = one item), `--` and nested block comments, `InvisibleTextTrivia`
    (after U+0000), skipped tokens/text, elastic markers and spaces. Trailing trivia ends after the first EOL.
  - Lists [Roslyn shapes]: null, the element, List2/3, ListMany, ListLots (≥ 10, offsets), ListChunked (≥ 4096:
    256-way B+-tree with cumulative widths and statement aggregates; O(log n) lookup and splice; no LOH arrays).
  - Dedup [Roslyn]: tier-0 singletons, lossy token cache (≤ 42 chars), trivia cache, `StringTable`, node cache.
- **Red layer** (public): `SyntaxNode` 48 B, lazy CAS children; structs `SyntaxToken` (24 B), `SyntaxTrivia` (40 B),
  `[Union] SyntaxNodeOrToken`, struct lists; weak red children for statement lists, ATOMIC bodies, lists ≥ 4096.
  `closed` category bases with one open seam (`ExtensionSyntaxNode`) for PL plugins; closed categories and their
  subtypes are frozen per major (= PostgreSQL major): fixes add optional slots and overloads, never subtypes.
- **Diagnostics** live in green `RawStatement`s as inline `StatementParseInfo`, never on nodes or tokens: core-token
  count, LR base and saturating peak, flags (EndsWithSemicolon, EntryClean, ExitClean, HitLrLimit), an options
  fingerprint, the ≤ 2 characters (or end of text) its `;` trailing scan examined, and diagnostics keyed
  `(RelCoreIndex, Phase, Sequence)` with positions relative to its full start. Lexer diagnostics belong to the
  statement whose full span holds their text (EOF's: the root's tail info), parser diagnostics to the raising one.
  The view merges in statement order, moves keys past a statement's end to its successor (EOF = pseudo-statement m)
  and derives FirstError and NOTICE/WARNING reachability. Statement caps keep every PostgreSQL NOTICE/WARNING and all
  up to the statement's first Error; the view's cap keeps all up to FirstError and every reachable NOTICE/WARNING.
- **Verified and edited trees**: `Parse`, `WithChangedText` and `Reparse` give verified trees (`IsVerified`: every
  statement and the root carry parse info for the tree's options; text-preserving rebuilds keep it). Edits rebuild
  greens without parse info; an edited tree's `Diagnostics`/`FirstError` come from its lazily cached incremental
  `Reparse()`, so every tree reports PostgreSQL's exact diagnostics for its text; `Verify()` adds a round-trip check.
- **Incremental reparse** (statement blender, exact; not Roslyn's token blender). A *clean boundary* is offset 0 or
  the full end of a present top-level `;` after which the bracket stack is empty and no comment is open; a statement
  starting and ending at clean boundaries is *self-contained*; a *clean join* follows a self-contained statement whose
  recorded look-ahead is unchanged. Dirty: statements whose full span plus look-ahead meets the collapsed change,
  annotated statements, EOF (likewise, or when the root lacks tail info) and, in edited trees, statements without
  valid self-contained info or after an unclean join. Each dirty run restarts at the preceding clean join, parses
  until a clean boundary aligns with an old statement start, splices the maximal reusable run (LR base + peak below
  the exhaustion point) and resumes; large tokens with unchanged text keep their greens; windows fit the dirty run.
  Proof: lexical barrier, restart and statement-independence lemmas (I1–I3). Script mode: `SqlScript` re-splits from
  the changed segment to an aligned segment start with equal psql entry state (M9: lexer/COPY state; M11 adds the
  `\if` stack, SINGLELINE and the values of variables the segment reads) and blends inside changed segments.
- **Text**: `SourceText` (`StringText`; rope `ChangedText` with segment reduction; change ranges; chunked incremental
  line map and code-point index; CRLF/CR/LF breaks only); UTF-16/8/32 LSP positions; PG cursor in code points.
- **Editing** [Roslyn semantics, iterative]: generated `Update`/`With*`/`Add*`/`With{Flag}`; `Replace*`, `Insert*`,
  `RemoveNode(s)` (+ `KeepComments`), `WithTriviaFrom`/`Without*Trivia`, annotations, `TrackNodes`/`GetCurrentNodes`,
  `SyntaxEditor`, `GetChanges` (green-identity diff, code-point-safe trimming). Path copying is O(k·depth) and runs
  generated slot validators (category, token kinds, `NameCategory`, `MinCount`, cross-slot constraints, unterminated
  statement only last) → `ArgumentException` at the call. Replacements keep the replaced node's exterior trivia when
  theirs is elastic-only. Optional units own their keywords; conditional requiredness is a node type or constraint.
- **Finalize** is mandatory before edited or generated syntax is emitted or applied (`ToSql`, lint fixes/FixAll, code
  actions, rename, embedded `HostUpdate`; default in `SyntaxEditor`; `GetChanges` refuses unfinalized trees, while
  `ToFullString` stays exact): parenthesize per the generated `NeedsParentheses` and add `AS` before absorbable bare
  labels (removable annotations); resolve elastic gaps by formatter rules under hard constraints (EOL after `--`,
  must-not-separate pairs such as NCHAR + string, opaque psql lines); separator table over lexeme classes incl.
  comments; re-lex with `_LA`/UESCAPE fix-ups; reparse edited statements (no new Error, `Semantic`-equivalent, else
  `FinalizeException`; builder output may opt out).
- **SQL generation**: exact-tier `SyntaxFactory` validates slots and local parenthesization; identifiers are quoted
  `PostgresCompatible` (`quote_identifier` plus what the slot's `NameCategory` needs; RoleSpec/RoleId reject `public`
  and `none`; NAMEDATALEN overflow and U+0000 rejected), `Minimal`/`Always` opt-in; string styles Standard (default),
  Escape, Dollar (exact tag rule), AsciiOnly, Auto. `Sql` builder: gram.y precedence and b_expr/c_expr contexts;
  indirection only on PARAM, parenthesized expressions, scalar subqueries and subscripted column refs; constants
  labeled like ruleutils' `get_const_expr` (`5::bigint`, `7::double precision`); typed `SqlType`; special-syntax
  functions (COALESCE, GREATEST, …) via dedicated builders; ORDER/GROUP BY constants labeled, alias collisions
  qualified; `ROW(…)` below two elements; elastic spaces where tokens need separation. `ToSql()` = `Finalize` + write.
- **Formatter/linter/IDE**: one iterative formatter engine (spacing/indentation rules, hard constraints, ordinal
  ASCII-only case mapping, presets, minimal TextChanges; `NormalizeWhitespace` = all gaps; embedded bodies only via
  plugin formatters); linter with Finalize-based fixes and token-anchored suppressions; classification, outline,
  folding, selection, completion, syntactic scopes, LSP (default: psql script mode); per-`RawStatement` caches.
- **Embedded PL trees** (languages come from the PL host's registry, never `ParseOptions`): cached by (body token,
  language, options, routine-context fingerprint: parameters, result/trigger kind, SET items); edits re-encode
  into the host literal keeping its style (literal + UESCAPE clause as one unit, fresh dollar tag on collision, E''
  escape widening incl. `\x`, up-front value checks), verified by re-lexing the host context.
- **Stack safety**: no library algorithm recurses (e.g. Finalize, formatter, diff, linter, scopes, outline, encoder);
  public walkers/rewriters hop to a large stack, never waiting for a permit while holding one (AsyncLocal marker).
- **Generator** (partial-property model): both layers, `WithSlots`, `Update`/`With*`, validated and convenience
  factories, slot validators, `NeedsParentheses`, green factories, visitors/walker/rewriter, `SlotInfo` (NameCategory,
  ExprContext, MinCount, constraints, TokenKinds, DeclaresObject, Format), `SyntaxFacts`, separator tables, extension
  mode, test-only `FactoryRebuilder`. Append-only kind manifest vs `SyntaxKinds.Shipped.txt` (no new subtypes of
  shipped closed categories within a major); plugin kinds are (LanguageId, LocalKind), RawKind blocks per registry.
- **Guarantees (gated)**: G1 round trip; G2 exact diagnostics for every tree; G3 incremental ≡ full; G4 complexity
  contract (nothing quadratic on 1M-deep inputs); G5 no crash or stack overflow; G6 thread safety and determinism;
  G7 Finalize/`ToSql` output re-lexes token for token and reparses without new diagnostics, `Semantic`-equivalent;
  G8 embedded edits round-trip; G9 formatting preserves meaning (embedded trees compared) and comments, idempotently.
- **Deliberate deviations from Roslyn**: cached trivia widths; statement parse info instead of node diagnostics;
  statement-granular blender; chunked lists; validating edits; reparse-verified Finalize; no library recursion.

### planChanges (32)

- Context, user decisions: replace the sub-bullets 'v1 is source-backed and read-only, with no per-token allocations' and 'An editable Roslyn-style tree ... is documented as a potential v2' with one bullet: 'Editable Roslyn-style two-layer syntax tree (internal green + lazily created red; SyntaxFactory; With*/Update; Replace/Insert/Remove; rewriters; annotations; NormalizeWhitespace; incremental reparse). It serves the formatter, linter, refactorings, SQL generation and IDE/LSP features (user decision 2026-10-02) and supersedes the v1/v2 split.' In 'High-performance and extremely stable', replace 'no per-token heap allocations' with 'no retained TokenData; at least 75% of green tokens allocation-free through deduplication; allocation and retention budgets per token, with per-corpus B/char derived from measured characters per token, set at M2'.
- Detailed designs list:
  - Rewrite docs/design/syntax-tree.md for the two-layer tree: green/red layers, token building, parser integration, StatementParseInfo with location-based lexer-diagnostic ownership, IsVerified and the lazily reparsed diagnostics of edited trees, the red API, text, the statement blender (clean boundaries, clean joins, recorded trailing look-ahead, EOF as pseudo-statement) with its proof, SqlScript segment reuse, stack safety, generator, thread safety, performance.
  - Add docs/design/editing-and-ide.md: editing with slot validators and TriviaTransfer, the Finalize pipeline, SQL generation, formatter/linter foundations, IDE services, embedded editing, and the M2 API-review checklist.
  - Delete docs/design/v2-editable-tree.md, together with the 'one parser, two tree outputs' option and the choosing-a-tree guidance.
  - Extend docs/design/lexer.md (TextWindow, resumability, TokenWindow, bracket-stack recording, trivia scanner and its look-ahead record) and docs/design/pl-plugins.md (plugin tiers, editable embedded trees, BodyEncoder).
- Solution layout:
  - src/PostgreSQL.Parser/ becomes Syntax/ Syntax/InternalSyntax/ Syntax/Editing/ (incl. Finalize) Syntax/Factory/ Building/ Formatting/ Linting/ Ide/ Incremental/ Embedded/ Diff/ Lexing/ Parsing/ Diagnostics/ Languages/ Scripting/, plus internal Text/ helpers (TextWindow, chunked line and code-point indices). The public SourceText, ChangedText and TextChange types live in Abstractions/Text (stable tier), as the plan already lists text there.
  - Add an optional src/PostgreSQL.Parser.LanguageServer/ (reference LSP host, M9).
  - The generator emits both layers and has an extension mode for plugin assemblies.
  - samples/ covers validation, analysis, SQL generation with the Sql builder, a rename refactoring with SyntaxEditor and Finalize, formatting, lint with fixes, script splitting and the LSP host.
  - Drop '(incl. v2-editable-tree.md)' from docs/design/.
- Architecture:
  - Replace both 'Syntax tree, v1: source-backed and read-only (DECIDED ...)' and 'v2 (potential, not scheduled): editable tree ...' with the new 'Syntax tree' section.
  - Delete the v2-readiness constraints and every 'v2 baseline' mention (Verification 6, M2, M9).
  - In the PL section, replace 'No TokenData, token table or token index appears in any public member (the v2-readiness rule ...)' with 'No green node, TokenData or token-table type appears in any public member (architecture test)'.
- Lexer section: replace 'Eager tokenization with span scanning and SearchValues, zero allocations per token' with the following.
  - The lexer reads through a TextWindow: a zero-copy span for StringText, pooled chunks for a rope. A chunk edge inside a token returns NeedMore and the token restarts. The lexer is resumable in INITIAL at every token start.
  - A TokenWindow holds pooled, transient 16-byte TokenData.
    - A window ends after a ';' with an empty bracket stack, or at EOF. There is no psql begin-depth condition: the core parser sees psql segments only as sent buffers.
    - It extends on demand and is compacted amortized (only when the dead prefix is at least the live part).
    - In incremental parses it is sized to the dirty run.
  - The Aux pass records whether the stack is empty after each ';'.
  - The shared exact trivia scanner records the at most 2 characters (or end of text) it examined past each ';' trailing trivia.
  - N'...' yields NCHAR (text N or n, via yyless(1)) followed by the string.
  Gate: windowed lexing equals eager lexing (tokens, flags, Aux, lexer diagnostics) on all corpora and fuzz inputs, also with 3-character chunks.
- Diagnostics section, storage and ordering:
  - Diagnostics are stored per top-level statement in StatementParseInfo, inline in the green RawStatement, together with an options fingerprint and the trailing-scan look-ahead.
  - Ownership:
    - A lexer diagnostic belongs to the statement whose full span contains its source text. A lone surrogate in a ';' trailing comment belongs to that statement; 'unterminated /* comment' belongs to the statement or EOF tail where the comment opens.
    - A parser diagnostic belongs to the statement whose parse raised it.
  - Keys are (RelCoreIndex, Phase, Sequence), and Sequence resets per statement. Positions are relative to the statement's full start; tail positions are relative to EOF's full start.
  - The view merges in statement order, moves keys past a statement's end into its successor (EOF = pseudo-statement m) and breaks ties by origin.
  - MODE roots keep one inline info.
- Diagnostics section, caps, edited trees and the record:
  - Replace 'a bounded heap that never drops anything keyed at or before the FirstError' with:
    - per-statement caps keep every PostgreSQL NOTICE/WARNING and everything keyed up to the statement's first Error; they drop only later Errors and library-only diagnostics;
    - the view's MaxDiagnostics keeps everything up to FirstError and every reachable NOTICE/WARNING.
  - Add IsVerified: parse info for the tree's options on every statement and the root.
  - An edited tree's Diagnostics/FirstError come from its lazily cached incremental Reparse(), so they are always exact.
  - Verify() adds the structural round-trip check.
  - Node-level GetDiagnostics uses an O(log m) statement lookup plus a span filter.
  - The Diagnostic record gains IsReachedByPostgres.
- Parser section, green-tree construction and invariants:
  - Green tokens are created exactly once, at Eat/Skip, by the TokenBuilder. Trivia split rules S1-S6 apply; the U& triple advances three core tokens and pushes LR once.
  - One pooled value stack builds lists, and PopList chooses the list shape.
  - Nodes come from generated internal green factories, which use the node cache.
  - PgLocation is a captured full start plus an iterative relative offset over position-independent greens.
  - Name slots eat IdentifierToken or ContextualIdentifierToken.
  - MaxLrAboveBase saturates: no checked arithmetic on input-derived quantities. Add SELECT with 70,000 nested parentheses to the depth suite.
  - Invariants:
    - I1: canonical state at every clean boundary (terminator counters, suppression, speculation memo, diagnostic Sequence, psql resync tracker, LR base 1 then 3, no pending skipped tokens).
    - I2: no Peek and no filter read past the ';' that ends the statement.
    - I3: statement-relative diagnostics.
  - ExitClean also requires that the ';' trailing trivia leaves no block comment open, whether unterminated or cut by U+0000.
  - Completion mode parses a statement prefix to a virtual EOF. It collects the expected tokens at every decision point that read the virtual EOF, the EatName categories, the replacement span and the filter prefix.
- Parser section, stack safety and StopAtFirstError:
  - The large-stack retry unit becomes the failing statement: discard its greens and diagnostics, rewind the window and the TokenBuilder, re-run on the worker, then continue on the caller.
  - 'A pristine token table on retry' becomes 'a pristine statement window'.
  - Hops carry an AsyncLocal 'on large stack' marker and never wait for a permit while holding one.
  - With StopAtFirstError, the remainder becomes one SkippedTextTrivia in EOF's leading trivia.
- Recovery bullet:
  - Bracket partners (Aux) stay a deterministic function of the lexer bracket stack, so that a top-level ';' with an empty stack is a restart point.
  - Document that an unmatched '(' leaves no clean boundary until it is closed. The incremental cost is then O(text after it), and this case is benchmarked for time and memory.
  - Failed UESCAPE merges keep a UescapeClauseTrivia with a missing string token.
- Pluggable procedural languages, plugin tiers and embedded trees (finalize in pl-plugins.md):
  - Two plugin tiers:
    - Abstractions-only providers, with the read-only storage-free kernel (SemVer 1.x).
    - Core-referencing providers with editable trees. Their node types derive from the open ExtensionSyntaxNode; their greens are built through a handle-based EmbeddedSyntaxBuilder over an internal GreenExtensionNode; their tokens come from the core TokenBuilder with the plugin keyword table and its own cache namespace. They are pinned [19.0, 20.0), which is safe under the per-major freeze of closed categories.
    - PL/pgSQL is tier 2.
  - Languages come from the PL host's immutable registry, never from ParseOptions. This keeps 'ParseOptions has no languages'.
  - Plugin kinds are identified by (LanguageId, LocalKind). RawKind blocks are assigned per registry (first-party PLs get reserved blocks) and are never persisted.
  - Embedded trees are position-independent child SyntaxTrees.
    - They are cached by (body token green, language, options, routine-context fingerprint). The fingerprint is computed from the host statement: parameter names, modes and types; the return clause; trigger-ness; relevant SET items.
    - Identical bodies share a parse only when their contexts are equal.
    - The optional IIncrementalProceduralLanguage.ParseIncremental runs only when the fingerprint is unchanged.
  - EmbeddedSource's unit map is the plan's SourceMap: one mechanism.
- Pluggable procedural languages, editing and API review:
  - Edits go through EmbeddedDocument.WithNewEmbeddedRoot and the core BodyEncoder, which re-encodes in the literal's original style.
  - BodyEncoder rules:
    - the literal and its UESCAPE clause form one unit; the clause is dropped or kept according to the output style, because UESCAPE is consumed only after U& literals;
    - a fresh dollar tag on collision;
    - E'' extension hazards, including the zero-digit '\x' unit;
    - U& escape units may span continuation gaps;
    - B' with U+0000 or lone surrogates is rejected up front with ArgumentException;
    - verification re-lexes the host context: previous token, literal, clause, next token.
  - The HostUpdate (TextChanges, new host token, new host root) passes through Finalize.
  - Plugin diagnostics stay separate and are mapped through the SourceMap.
  - Plugins must use the host's recursion guard and StackGuard.
  - Optional language services: classifier, outline, formatter (the only way bodies are formatted), lint registration.
  - The seam ships [Experimental(PGPL001)] with core v1 and gets its API review with M10b.
- Script API:
  - Segments become separate SyntaxTrees (sent buffer plus offset map) inside a SqlScript container. Transformed segments reuse the host/map/child-tree mechanism.
  - SqlScript.WithChangedText:
    - re-splits from the segment containing the change, with a two-character look-back;
    - continues until an aligned segment start with an equal psql entry state, and reuses the old segments from there;
    - blends inside changed segments.
  - The entry state is the psql lexer state, including COPY data, in M9. M11 adds the \if stack, SINGLELINE/SINGLESTEP and the values of the variables each segment reads, recorded per segment, so a \set or \if edit invalidates exactly the dependent segments.
  - FilePath, GetLocation/GetLineSpan and GetChanges work in document coordinates; edits that overlap interpolated text are rejected.
  - Editors default to script mode, with one FirstError per segment.
- Verification test gates, replacements:
  - Replace the round-trip and tree-validator bullet with:
    - G1 round trip on every corpus record, mutant, fuzz input and mode, including recovery trees, U+0000 and lone surrogates;
    - the green validator after every parse and edit. It checks widths, flags, cached trivia widths, list shapes and chunk invariants, separated-list parity, parse-info presence and the trivia split, and that no green references a red node, a tree or the source.
    - Keep the recursion and speculation budgets.
  - Replace the 'S_bad; S_ok' recovery gate with the statement-independence gate: every run between clean boundaries, parsed standalone with LR base 1 and with LR base 3, equals the in-context greens and parse info.
- Verification test gates, incremental and edited trees:
  - Incremental equals full: random edits and keystroke replays over every corpus must give structural equality (trivia and parse info included), identical Diagnostics and FirstError, and actual reuse. Edits insert and delete:
    - ';', quotes, dollar quotes, comment openers and closers, '--', newlines and brackets;
    - BEGIN, END, CASE, ATOMIC, NOT, WITH, NULLS, U&, UESCAPE, E and NUL.
  - Added incremental cases:
    - an unterminated '/*' opened in the last ';' trailing trivia, with '*/' inserted or deleted there (both review counterexamples);
    - edits confined to EOF trivia: appending below blank lines, editing a trailing comment, editing after U+0000;
    - U+0000 inserted into or deleted from trailing comments;
    - multi-range changes;
    - statements at the YYMAXDEPTH boundary with both bases.
  - Edited trees: after random tree edits, including leading-trivia changes at statement starts and statement reorders, Reparse() equals Parse(ToFullString()) structurally, and the edited tree's Diagnostics equal its diagnostics.
  - Windowed lexing equals eager lexing.
- Verification test gates, SQL generation and editing:
  - Factory round trip: FactoryRebuilder over every error-free corpus statement, with rotating quoting policies, literal styles and keyword case, then NormalizeWhitespace with random options, then Parse. The result must have no diagnostics, be Semantic-equivalent and re-lex token for token. An oracle stratum compares location-stripped nodeToString.
  - Strip-and-rebuild stratum: remove every ParenthesizedExpression, run Finalize, compare nodeToString.
  - A random-edit stratum through Finalize.
  - Sql builder fuzz (operator form x slot role, including the indirection operand, x child form; set operations; joins), sampled against the oracle, plus pg_typeof checks of the literal builders on the oracle server.
  - Quoting and literal fuzz: all keywords x NameCategory (including RoleId) x policy; dollar-tag look-alikes; E'' escape hazards including '\x'; 63- and 64-byte names.
  - An exhaustive separator and must-not-separate check over lexeme classes against the real lexer and filter: quoted-identifier pairs, comments, '1.' + 'e5', NCHAR + string, psql ':' adjacency.
  - Every lint fix and refactoring test is applied to the text through GetChanges and reparsed: no new diagnostics, Semantic-equal, and the comment multiset outside the replaced spans unchanged.
  - Formatter strata under tr-TR culture with non-ASCII identifiers.
- Verification test gates, tooling and scale:
  - Formatter: idempotence, Semantic preservation (embedded trees compared) and comment-multiset preservation for every preset.
  - GetChanges applies correctly, stays minimal and never splits a surrogate pair or a CRLF.
  - Embedded encode/decode and host-change containment.
  - LSP positions: CRLF, CR, U+2028 is not a break, surrogates and clamping, UTF-8/16/32, non-BMP edits, PG cursor round trip.
  - Doubling tests with deterministic counters for every API in the complexity contract, on 1M-deep chains, 1M-element lists and 500k-statement scripts, including the per-version line-map and code-point-index costs.
  - Stack tests on a 1 MB thread for every library algorithm, including the lint driver, scopes, outline, folding, selection, completion and the encoder.
  - Nested-hop tests with parallel work (no deadlock).
  - 32-thread concurrency on one tree.
  - The whole suite with the chunk threshold at 8.
  - Script-mode parity for random edits, including \set and \if lines (M11).
- Oracle (Verification 1): make the location-stripped nodeToString output required from M2 instead of optional later (module flag, golden-file field, comparator, provenance). The factory round-trip, strip-and-rebuild and Sql builder strata compare against it, and a pg_typeof probe checks the types of builder literals.
- Grammar spec and GrammarTools:
  - Audit every node mapping against the node-catalogue rule:
    - optional clauses, options, IF [NOT] EXISTS, aliases and WITH ORDINALITY own their keywords;
    - conditional requiredness, such as a JOIN qualification unless NATURAL/CROSS, becomes distinct node types or SlotInfo constraints;
    - cross-slot rules, such as WITH TIES requiring ORDER BY, become constraints.
  - Annotate slots with NameCategory (including RoleId), ExprContext, MinCount, TokenKinds, constraints, DeclaresObject and Format hints.
  - GrammarTools derives:
    - the NeedsParentheses inputs: precedence, associativity, %nonassoc, b_expr/c_expr contexts, indirection operands, bare-label absorption;
    - the _LA hazard slots, where a name after WITH, FORMAT, NOT, NULLS or WITHOUT is not accepted in its filtered form.
  - GrammarTools cross-checks NameCategory against gram.y's uses of ColId, type_function_name, NonReservedWord, ColLabel, BareColLabel, RoleId and RoleSpec, and reports context-dependent name positions.
- Benchmarks (Verification 6), budgets and cases:
  - Replace 'no per-token heap objects' and the B/node budget with:
    - zero retained TokenData;
    - tier hit-rate floors asserted in a PGPARSER_STATS build (at least 75% of tokens allocation-free);
    - allocation and retention budgets per token (about 65 B/token allocated expected), with per-corpus B/char derived from the characters per token measured at M1, re-based at M2.
  - Add cases:
    - parse to green, and parse with red materialization; EnumerateTokens; ToFullString pristine and edited;
    - Finalize/ToSql with and without reparse verification; NormalizeWhitespace;
    - ReplaceNode at depth 1, 100 and 1M; RemoveNodes(1000); IsEquivalentTo; GetChangedSpans;
    - WithChangedText keystroke streams (p50/p99) on 1, 10 and 50 MB scripts, in Default and script mode, including an unbalanced-bracket stream (time and memory);
    - per-version costs after 10k edits (rope depth, line map, code-point index);
    - Verify after edits; node-cache and shared-cache A/B;
    - Roslyn CSharpSyntaxTree.ParseText over refs/roslyn/src/Compilers/CSharp/Portable as a reference point.
- Benchmarks (Verification 6), targets: re-based at M2 and stated per token, with per-corpus MB/s derived from the measured characters per token. The earlier 50 MB/s and 12 B/char figures assumed about 6.5 characters per token.
  - Parse to green about 130 ns/token, and at least 1x raw_parser.
  - Red materialization at least 25M nodes/s.
  - Keystroke p50 below 0.5 ms and p99 below 2 ms on a 10 MB script with statements up to 4 KB, in Default and in script mode (met at M9).
  - ToFullString at least 2 GB/s pristine and 300 MB/s edited.
  - NormalizeWhitespace and ToSql throughput targets per token.
  - 32-core parallel parsing at least 20x.
  - Every deep-input operation linear (doubling ratio at most 2.3).
  Publish the results in the README and docs/perf.md, and drop 'recorded as the v2 baseline'.
- Milestone M0 adds:
  - green/red infrastructure;
  - the generator emitting both layers: green classes, red facades, WithSlots, Update/With*, factories, slot validators, visitors, walker, rewriter, SlotInfo;
  - the kind manifest ranges with SyntaxKinds.Shipped.txt and the closed-category shape check;
  - the StackGuard and SourceText/TextWindow skeletons.
  The C# 15 smoke test also compiles a closed base with an open same-assembly seam, and a derivation of that seam in another assembly.
- Milestone M1 adds:
  - TextWindow lexing with NeedMore;
  - the TokenWindow, bracket-stack recording and the trailing-scan look-ahead record;
  - the trivia scanner and split rules;
  - TokenBuilder tiers and caches; green tokens and trivia;
  - characters per token, measured per corpus.
  Gates: windowed lexing equals eager lexing, and a token-level round trip.
- Milestone M2 adds:
  - the vertical slice built as green/red trees;
  - StatementParseInfo, location-based diagnostic ownership and the diagnostics view;
  - IsVerified and the lazily reparsed diagnostics of edited trees;
  - WithChangedText with the incremental parity gate; Verify/Reparse;
  - editing APIs: Replace/Insert/Remove with slot validators and TriviaTransfer, WithTriviaFrom/Without*Trivia, annotations, TrackNodes/GetCurrentNodes, SyntaxEditor, GetChanges;
  - the Finalize pipeline: NeedsParentheses for the slice, separator and must-not-separate tables, re-lex fix-ups, reparse verification, IsFinalized;
  - validated factories and the Sql builder for the slice;
  - NormalizeWhitespace with a basic rule set;
  - the FactoryRebuilder, strip-and-rebuild and oracle nodeToString gates;
  - benchmarks re-based.
  The M2 API review then freezes the editable public API. Its checklist:
  - public SyntaxFactory.ParseExpression/ParseStatement/ParseTypeName;
  - SyntaxTree.FilePath with GetLocation/GetLineSpan;
  - Parenthesize/RemoveRedundantParentheses;
  - SyntaxList/SeparatedSyntaxList Add/Insert/RemoveAt/Replace;
  - comment-association helpers;
  - the lint severity model: PostgreSQL levels vs lint levels, per-rule configuration, diagnostic properties for fixes;
  - completion replacement spans and filter prefixes;
  - ToSql applies its options on every tree and throws on Error diagnostics unless allowErrors;
  - the closed-hierarchy versioning policy.
- Milestones M3-M8:
  - Each area also ships its node metadata (NameCategory, ExprContext, MinCount, constraints, DeclaresObject, Format hints), the node-catalogue audit, NeedsParentheses and Sql builder coverage, and factory round-trip, strip-and-rebuild and incremental-parity strata for its statements.
  - M6 additionally delivers the BodyEncoder on the SourceMap, with EmbeddedDocument plumbing for literal edits, which core refactorings such as convert-to-dollar-quoting use.
  - The ExtensionSyntaxNode/EmbeddedSyntaxBuilder seam ships [Experimental] with core v1, so PL work stays off the critical path.
- Milestone M9 adds:
  - ListChunked and chunked weak red lists;
  - SqlScript segment-granular incremental reparse with the M9 entry state, so the keystroke targets hold in the editor-default script mode;
  - cache tuning;
  - the formatter engine with presets, including the script-mode rules;
  - the linter: driver, Finalize-based fixes, token-anchored suppressions;
  - IDE services (classification and semantic tokens, outline, folding, selection ranges, completion context, syntactic scopes, LSP mapping) with per-RawStatement result caches;
  - the optional reference LSP host;
  - the Roslyn baseline in docs/perf.md;
  - samples for every use case.
  Delete 'docs/design/v2-editable-tree.md is updated with the measured v1 baseline'.
- Milestones M10b and M11:
  - M10b adds editable embedded PL/pgSQL trees (re-encoding through the BodyEncoder), incremental embedded reparse (ParseIncremental, only when the context fingerprint is unchanged), and PL/pgSQL classifier, outline and formatter hooks. It finalizes the ExtensionSyntaxNode seam.
  - M11, next to the meta-command grammar, extends the segment entry state with the \if stack, SINGLELINE/SINGLESTEP and variable-read dependencies, and adds \set and \if edits to the script parity gate.
- Decision log, replaced rows:
  - Replace 'v1 tree: source-backed, read-only, no per-token allocations; editable tree documented as potential v2 | U' with 'Editable Roslyn-style two-layer tree serving formatter, linter, refactorings, SQL generation and IDE (2026-10-02) | U'.
  - Replace the 'v2-readiness constraints' row with 'Statement-level parse info (no node or token diagnostics); IsVerified; edited trees report lazily reparsed, exact diagnostics; Verify/Reparse | P/R'.
  - Mark the 'TokenValue union' row as superseded: Value is object? plus non-boxing accessors.
- Decision log, new rows (R):
  - statement-granular incremental reparse with clean boundaries and clean joins: recorded trailing look-ahead, unterminated comments end cleanliness, EOF as pseudo-statement;
  - location-based ownership of lexer diagnostics, and caps that keep NOTICE/WARNINGs;
  - Finalize is mandatory before edited or generated syntax is emitted or applied (NeedsParentheses, lexical fix-ups, reparse verification);
  - slot validation in path-copying edits, and TriviaTransfer;
  - closed categories frozen per major (no new subtypes);
  - SqlScript segment reuse in M9;
  - Sql builder typing: ruleutils labels, SqlType, the indirection rule.
  Decision log, new rows (P):
  - cached trivia widths;
  - chunked B+-tree lists from 4096 elements;
  - Kind vs LexicalKind;
  - PostgresCompatible quoting plus NameCategory requirements;
  - the ExtensionSyntaxNode seam with two plugin tiers;
  - SourceText with a rope ChangedText and TextWindow lexing.
- Other modern C# bullet: add extension blocks hosting the tree-wide editing API (ReplaceNode, RemoveNodes, NormalizeWhitespace, TrackNodes, Finalize), closed hierarchies with one open same-assembly seam, opt-in extension operators for the Sql builder (never == or !=), and field plus CAS for lazy SyntaxTree state.
- Porting hazards: add bullets on lexing, trivia and printing.
  - Trailing trivia ends at the first EOL, and its scan looks at most two characters ahead ('--', '/*', CRLF).
  - 'unterminated /* comment' points at the outermost comment start, because SET_YYLLOC runs only in INITIAL.
  - Quote continuation crosses '--' comments but not block comments.
  - N'...' is NCHAR followed by a string (yyless(1)).
  - xddouble merges adjacent quoted identifiers.
  - psql's begin_depth heuristic counts any bare 'begin' at paren depth 0 in CREATE FUNCTION/PROCEDURE.
  - 13 unreserved keywords are AS_LABEL (day, filter, hour, ignore, minute, month, over, respect, second, varying, within, without, year), so quote_identifier output is not always a valid bare label.
  - RoleSpec compares the dequoted value, so public and none cannot be quoted away.
  - Indirection attaches only to columnref, PARAM, '(' a_expr ')' and select_with_parens, and a typecast's Typename absorbs '[...]': x::text[][1] is a cast.
- CLAUDE.md: record the two-layer rules as must-not-break invariants:
  - greens never hold positions, parents, trees or diagnostics;
  - any parser state that survives a clean boundary breaks incremental parity (I1-I3);
  - lexer diagnostics are owned by location;
  - no library recursion;
  - IsVerified semantics, and edited trees report lazily reparsed diagnostics;
  - Finalize runs before any edited or generated syntax leaves the library;
  - every edit API goes through generated WithSlots path copying with slot validators;
  - closed categories are frozen per major.

### appliedFixes (19)

- R1 critical: stale, spurious or missing FirstError from an unterminated '/*' in the last ';' trailing trivia.
  - A ';' whose trailing trivia leaves a block comment open (unterminated or cut by U+0000) is no longer a clean boundary (ExitClean = false). Old EOF reuse and splices therefore cannot happen there.
  - Lexer diagnostics are owned by location: the statement, or the EOF tail, whose full span holds their text. This also stops lone-surrogate warnings in ';' trailing comments from going stale.
  - Both counterexamples, plus U+0000 edits inside trailing comments, join the parity gate.
- R1 major + R2 minor: EOF was never dirty.
  - EOF is pseudo-statement m for dirtiness and reuse.
  - It is dirty when its full span (closed at the end of the text) plus look-ahead meets the change, or when the root lacks tail info, which happens after any root rebuild that changes text.
  - Change ranges are collapsed first, as in Roslyn's Blender.
  - New gate cases: appending below blank lines, editing a trailing comment, editing after U+0000.
- R1 major: Reparse of edited trees could produce a non-canonical trivia split.
  - StatementParseInfo records the at most 2 characters (or end of text) that its ';' trailing scan examined.
  - Restarts and splices happen only at clean joins: a self-contained predecessor whose recorded look-ahead is unchanged in the current text.
  - A statement after an unclean join is dirty, so the restart moves before its predecessor. This also covers CR+LF merges, '--' comments left open at the old end of text, and statement reorders.
  - Parser-built root-list chunks carry a joins-verified bit, so edited trees check joins only in rebuilt chunks (G4).
- R1 major: the trust rule was unsound for edited trivia.
  - The public trust rule is removed. An edited tree's Diagnostics and FirstError are those of its lazily cached incremental Reparse(), which is exact by G3.
  - G2 therefore holds for every tree, and FirstError is always authoritative.
  - 'Trusted' survives only as the blender's internal reuse predicate: self-contained, matching options fingerprint, no annotations, LR base fits, clean join.
  - The reviewer's fix-up for a '--' comment followed by a token on the same line is adopted as a Finalize hard constraint.
- R1 major: the embedded cache ignored the routine context.
  - The cache key is (body token green, language, options, routine-context fingerprint). The fingerprint covers parameter names, modes and types, the return clause, trigger-ness and relevant SET items.
  - ParseIncremental runs only when the fingerprint is unchanged.
  - Identical bodies share a parse only when their contexts are equal.
  - R2's related minor (body identity lost after header edits) is fixed by reusing old greens for large tokens whose text is unchanged during incremental reparse.
- R1 major: the per-statement cap could drop NOTICEs.
  - Statement caps keep every PostgreSQL NOTICE/WARNING and everything up to the statement's first Error.
  - The view's MaxDiagnostics keeps everything up to FirstError and every reachable NOTICE/WARNING; when there is no Error, it keeps all of them.
- R1 major + R2 major: the editor-default script mode had no incremental reparse before M11.
  - SqlScript.WithChangedText with segment-granular reuse moves into M9. It re-splits from the segment containing the change, splices old segments at an aligned start with an equal psql entry state, and blends inside changed segments.
  - The keystroke targets now hold in both Default and script mode.
- R1 major: the psql entry state ignored variables, \if and SINGLELINE.
  - From M11 the segment entry state is (lexer/COPY state, \if stack, SINGLELINE/SINGLESTEP, values of the variables the segment reads), with the variable reads recorded per segment.
  - A \set or \if edit therefore invalidates exactly the dependent segments.
  - \set and \if edits join the script parity gate.
- R2 critical: there was no finalize step between edits and text.
  - A mandatory Finalize pipeline runs:
    - NeedsParentheses and AS fix-ups, with removable annotations;
    - elastic gaps resolved by formatter rules under hard constraints (EOL after '--', must-not-separate pairs, opaque psql lines);
    - the separator table;
    - a re-lex with _LA/UESCAPE fix-ups;
    - incremental reparse verification.
  - It is required for ToSql, lint fixes and FixAll, code actions, rename and HostUpdate, and is the default in SyntaxEditor.GetChangedRoot.
  - GetChanges throws on unfinalized trees (IsFinalized).
  - Builder tokens carry elastic spaces where NeedsSeparator requires a separator.
  - Gate: every fix and refactoring is applied through GetChanges and reparsed.
- R2 critical: structure was never checked.
  - A generated NeedsParentheses covers precedence, associativity, %nonassoc, b_expr/c_expr contexts, indirection operands and bare-label absorption. Exact-tier factories enforce it (ArgumentException); the Sql builder and Finalize apply it.
  - Conditional requiredness and cross-slot rules (JOIN qualification, WITH TIES needs ORDER BY) become node types or SlotInfo constraints, checked at the edit.
  - Finalize's reparse catches every remaining gram.y action check.
  - G7 is restated as holding after Finalize.
  - Strip-and-rebuild and random-edit strata are added.
- R2 major: indirection was modeled as a precedence level.
  - Indirection applies unparenthesized only to PARAM, parenthesized expressions, scalar subqueries and subscripted column refs.
  - Everything else is parenthesized, including a column ref before '.field' or '.*'.
  - The builder fuzz gains an indirection-operand role.
- R2 major: builder literals and names could change type or meaning.
  - Constants are labeled as ruleutils' get_const_expr does: 5::bigint, 7::double precision, and a label on negative int4.
  - Typed SqlType descriptors never quote SQL-standard type keywords.
  - Sql.Call rejects special-syntax names and points to dedicated builders (COALESCE, GREATEST, LEAST, NULLIF, EXTRACT, TRIM and others).
  - ORDER BY and GROUP BY constants are labeled; positional sorting uses an explicit OrderByPosition. GROUP BY items that read as grouping sets are parenthesized, and output-alias collisions are qualified.
  - ROW(...) is emitted below two elements.
  - A pg_typeof gate runs on the oracle.
- R2 major: the replace APIs dropped comments.
  - ReplaceNode, ReplaceToken and SyntaxEditor.Replace get a TriviaTransfer option. By default it keeps the replaced node's exterior trivia when the replacement's edge trivia is elastic-only.
  - Added WithTriviaFrom, WithoutTrivia, WithoutLeadingTrivia/WithoutTrailingTrivia and GetCurrentNodes.
  - Gate: the comment multiset outside replaced spans is unchanged.
- R2 major: path copying bypassed slot validation.
  - Generated slot validators run on every changed slot, at O(changed slots). They check the category, token kinds, NameCategory, MinCount and constraints, and that a statement without ';' comes only last.
  - A violation throws ArgumentException at the edit call.
  - A ReplaceToken overload re-quotes names for the target slot.
- R2 major: the formatter's hard constraints were incomplete.
  - A generated must-not-separate table, starting with NCHAR + string.
  - Ordinal, ASCII-only case mapping, with a tr-TR stratum.
  - Script-mode rules: meta-command lines and COPY data are opaque, a line break is forced after a meta-command, and ':' before a variable character or a quote needs a separator.
  - G9 compares embedded trees, and bodies are formatted only by plugin formatters.
  - Line suppressions anchor to tokens.
- R2 major: closed hierarchies conflicted with [19.0, 20.0) plugins.
  - Closed categories and their subtypes are frozen per library major, which equals the PostgreSQL major.
  - Additive fixes use optional slots and new overloads.
  - The generator rejects new subtypes of shipped closed categories, checked against the shipped manifest.
  - Documentation tells libraries to use visitors (DefaultVisit) or '_' arms.
- R1 minors:
  - N'...' is modeled as NCHAR (N/n) + string, with a must-not-separate pair.
  - The TokenWindow ends windows on the bracket stack only, compacts amortized and sizes incremental windows to the dirty run.
  - Rope segment reduction, plus a chunked incremental line map and code-point index.
  - Per-RawStatement caches for suppressions, outline and folding.
  - MaxLrAboveBase saturates.
  - An options fingerprint in the parse info gates IsVerified and reuse.
  - §16 extends to the linter and IDE algorithms, with 1 MB-thread tests, an AsyncLocal large-stack marker, and no waiting for a permit while holding one.
  - Budgets are restated per token, with per-corpus B/char and MB/s derived from the measured characters per token.
- R2 minors:
  - The separator table is keyed by lexeme classes, with comments as lexemes. It covers a double quote followed by a double quote, an operator ending in '-' before '--', and '1.' before 'e5'.
  - _LA hazards are derived from per-slot grammar acceptance. This drops the false 'WITH ordinality' CTE hazard and adds 'format json'.
  - PostgresCompatible adds whatever quoting the slot's NameCategory requires, and a RoleId category is added.
  - BodyEncoder: the literal and its UESCAPE clause form one unit; the zero-digit '\x' hazard; multi-range U& units; up-front B' validation; a host-context re-lex.
  - GetChanges trims on code-point boundaries and never splits CRLF.
  - Plugin kinds have a stable identity (LanguageId, LocalKind).
  - The missing APIs go on the M2 API-review checklist; ToSql applies its options on every tree and throws on Error diagnostics unless allowErrors.
- Own consistency fixes:
  - Languages come from the PL host's registry, never ParseOptions. The merged §15.4 contradicted the plan's 'ParseOptions has no languages'.
  - Two plugin tiers reconcile ExtensionSyntaxNode with the Abstractions storage-free kernel.
  - EmbeddedSource's unit map is the plan's SourceMap.
  - The seam ships [Experimental] with core v1 and is finalized in M10b, which keeps PL work off the critical path.
  - The public SourceText types live in Abstractions/Text.
  - LrOk uses Bison's exhaustion point (base + peak < YYMAXDEPTH), as Review 1 confirmed.

### rejectedFixes (13)

- R1 critical: 'make diagnostic ownership location-based' for all diagnostics. Applied only to lexer diagnostics; parser diagnostics stay with the statement that raised them. 'syntax error at end of input' is located at EOF but is produced by the last statement's parse. Storing it in the tail would make EOF reuse depend on that statement.
- R1 critical: 'reuse the old EOF and TailParseInfo only together with a reused statement immediately before it'. Not needed. With ExitClean excluding open comments, the recorded look-ahead (end of text) and location-based ownership, tail diagnostics depend only on EOF's own full span. EOF therefore follows the same clean-join rule as every statement; the extra restriction would only force needless relexing of trailing comments.
- R1 major: 'make the trust walk lexical'. Not applied. A lexer cannot tell a top-level ';' from one inside a BEGIN ATOMIC body (gram.y routine_body_stmt_list ';' at bracket depth 0). Recovery boundaries also depend on the parse, so a lexical walk can still misattribute statements, for example after an edit that leaves END missing. Replaced by the exact, lazily cached incremental reparse, which costs the same order, O(untrusted text).
- R1 major / R2 major alternative: 'make Default mode the LSP default until M11'. Not chosen. Segment-granular script reuse moves into M9 instead, so .sql files with psql meta-commands keep working in editors.
- R1 minor alternative: 'derive PgCursorPosition lazily from line-level counts'. Not chosen. A chunked incremental code-point index gives the same per-edit cost with O(log n) queries.
- R2 critical: 'return a SqlFragment whose ToString() is ToSql()'. Rejected. Builder results must stay typed nodes so they compose, and ToString() must stay the exact span text. Elastic spaces in builder output plus the mandatory Finalize cover the hazard.
- R2 critical: 'DebuggerDisplay should use ToSql'. Rejected. ToSql runs Finalize, which reparses and may throw; a debugger display must do neither. DebuggerDisplay shows the exact text, and builder output is already separated by elastic spaces.
- R2 critical: 'GetChanges should throw, or finalize implicitly'. The throwing variant was chosen. Implicit finalization would hide a reparse, and would hide the finalized tree and its tracking annotations from the caller.
- R2 critical: 'run the parser's gram.y action-check implementations over greens in the factories and in Finalize'. Rejected, because it would be a second implementation of the 96 checks outside the oracle-gated parser. Finalize's incremental reparse runs the real checks with exact messages and positions. Rules that are local to one node's slots become SlotInfo constraints enforced at the edit.
- R2 critical: 'exact-tier factories may offer an auto-parenthesizing mode'. Not adopted. Exact-tier factories throw, because the tree is authoritative; auto-parenthesizing lives in the Sql builder and in Finalize, with removable annotations.
- R2 major alternatives: 'pin plugins to a minor' or 'check a syntax shape version at registration'. Not needed. The per-major freeze of closed categories, enforced by the generator against the shipped manifest, makes the existing [19.0, 20.0) pin safe.
- R2 minor: 'content-keyed secondary embedded cache'. Replaced by reusing old greens for large tokens whose text is unchanged during incremental reparse. Body identity then survives header edits at O(token) cost, and no second, separately bounded cache is needed. Identical bodies in different routines share a parse only when tier-1 deduplication makes them the same token and their contexts are equal.
- R2 minor: 'derive the plugin kind block from the language id'. Not chosen. With only 32 blocks, hash-derived blocks would collide across third-party plugins. The stable identity is (LanguageId, LocalKind); RawKind blocks are assigned per registry and never persisted.
