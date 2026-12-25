# Plan: PostgreSQL 19 SQL parser in modern C# (hand-written recursive descent)

## Context

`C:\Users\brar\dev\PostgreSQL.Parser` is empty except for two read-only reference clones: `refs/postgresql` (master =
20devel) and `refs/roslyn`. It is not a git repository yet. The goal is a modern, idiomatic C# 15 / .NET 11 parser
for PostgreSQL's SQL syntax.

User decisions (U rows in the decision log):
- **100% syntax-compatible with PostgreSQL 19** (REL_19_STABLE; 19.0 since the re-pin).
  - **Pinned** (R: from the final review, see the decision log) to the tag `REL_19_0`, commit
    `5c839a2a08b9b87a349be97371fac6c5a2873b10`. It is recorded in `vendor/postgresql/PG_COMMIT`.
    - Until 2026-12-03 the pin was `4a80214270a76316d2967ed1275b969914fa0267` (19beta4), the commit every design was checked
      against. gram.y, scan.l, parser.c, kwlist.h and psqlscan.l are byte-identical in both, so every citation
      holds.
  - At each milestone start, a drift check diffs gram.y, scan.l, parser.c, kwlist.h and psqlscan.l against origin.
    Any change re-runs GrammarTools, re-records the oracle and updates the affected spec before work continues.
  - Re-pin to the `REL_19_0` tag when it exists. **Done on 2026-12-03** (U), before anything was recorded.
  - Same accept/reject as `raw_parser()`, including all 94 check sites in `gram.y` actions and helpers (89
    `ereport(ERROR)` plus 5 `parser_yyerror` calls), the generic syntax error and Bison's stack limit.
  - The **first Error diagnostic** equals PostgreSQL's: message, SQLSTATE, cursor position (or none), detail, hint.
  - PostgreSQL-compatible NOTICE/WARNING diagnostics are compared as an ordered list.
- **Hand-written recursive descent** in idiomatic C# (Roslyn style). No LALR tables or flex/bison emulation in the
  product. `gram.y`/`scan.l`/`parser.c` are the specification, and every parse method cites the nonterminal it
  implements.
- **Full-fidelity typed immutable syntax tree.** Every character round-trips, and recovery is Roslyn-style: missing
  and skipped tokens, several diagnostics, always a complete tree.
  - **v1 is source-backed and read-only**, with no per-token allocations.
  - An editable Roslyn-style tree (factory, `With*`, rewriters, incremental reparse), possibly with "two tree
    outputs", is **documented as a potential v2** and not built in v1. v1's public API must not block it.
- **High-performance and extremely stable**: linear time, no per-token heap allocations, no stack overflow, and no
  exception escapes. The one documented exception is `OperationCanceledException` when the caller cancels through a
  `CancellationToken`. Benchmarks report allocations as well as speed.
  - Scope (U, 2026-11-05): the rule covers all SQL text and all tree navigation. API misuse (null arguments,
    out-of-range spans, invalid registrations, a core-version mismatch) throws the standard argument exceptions
    before doing any work. Out-of-memory inside `Parse` becomes an internal-error diagnostic through the top-level
    guard; elsewhere it may escape.
- **Project identity**:
  - Name **Pg.Syntax**, a neutral name, because PostgreSQL's trademark policy requires approval for names using the
    mark. Packages: `Pg.Syntax`, `Pg.Syntax.Abstractions`, `Pg.Syntax.PlPgSql`, plus `Pg.Syntax.Generators`
    (dev-only). The docs may say it parses PostgreSQL SQL.
  - **PostgreSQL License**, with copyright held by the user.
  - **git + GitHub + GitHub Actions**: `git init` in M0 on branch `main`, with `refs/` ignored. The user creates the
    GitHub repository. Per-push tiers run on GitHub-hosted Windows and Linux runners. The oracle tier and the
    throughput gate are run by hand on this machine: there is no self-hosted runner and no nightly job (U,
    2026-12-04; until then the plan had a self-hosted runner, U, 2026-10-02).
- **Later phases**, in order:
  1. PL/pgSQL, as the first **procedural-language plugin**. The PL architecture is pluggable, so PL/Python, PL/Perl,
     PL/Tcl, PL/R and others can be added as separate assemblies.
  2. psql meta-commands.

**Established facts** (read-only probes; bison 3.8.2 runs during planning):
- **REL_19 vs master**: `gram.y` differs only by master's `JSON_TABLE … PLAN` clause. `scan.l`, `parser.c`,
  `kwlist.h` and `psqlscan.l` are identical.
  - Note: REL_19 lost about 900 gram.y lines to reverts during beta, so pinning matters.
- **REL_19 `gram.y`**: 20,077 lines, 743 nonterminals, 3,477 rules ($accept included), 59 live `%prec` uses and 94
  check sites (89 `ereport(ERROR)` plus 5 `parser_yyerror` calls; `base_yyerror` raises the generic syntax error).
  `kwlist.h` has **499** keywords.
  - Corrected in M0 step 2 against gram.y: planning had counted 61 `%prec` uses (two are in commented-out SQL/JSON
    alternatives) and 96 error sites (the `parser_yyerror` `#define` and `base_yyerror` included). See
    `docs/grammar-spec/README.md`.
- **Bison automaton**:
  - 6,574 states. 2,948 are consistent (they never read a lookahead), and 3,626 read one.
  - 1,455 precedence resolutions: 643 reduce, 631 shift and **181 %nonassoc explicit-error entries**.
  - 34 consistent states perform an ε-reduction without reading a lookahead.
  - 183 rules are reduced in both consistent and lookahead states.
  - Getting the report needs `--report=state,solved`, because `-v` omits the "resolved as" lines.
- **YYMAXDEPTH = 10000** (gram.y does not set it). Overflow gives `memory exhausted at or near "…"` (42601).
  - Measured nesting maxima: parens 9993, NOT 9995, unary minus 9995, array brackets 9993, function calls 4996,
    scalar subqueries 3329, CASE 1999.
- **PG 19 forces `standard_conforming_strings` on**, and `escape_string_warning` is gone. Only `backslash_quote`
  (together with the client encoding) affects lexing.
- **SDK 11.0.100** (GA; installed 2026-11-12; planning used 11.0.100-rc.1.26425.128): C# **15 is the default
  LangVersion**. NuGet works.
- **WSL Ubuntu-26.04** has bison 3.8.2, flex 2.6.4, gcc 15, make, perl, pkgconf, readline, ICU 78.2, zlib, and 32
  cores. Ubuntu-24.04 also exists, so the distro is named explicitly. A plain `./configure` works. Windows interop
  appends `/mnt/c` entries (PG 18 bin, Strawberry), so the build sanitizes `PATH`.
- **Corpus**: about 70k statements in regress, contrib, modules, isolation, the PL dirs and the docs.

**Detailed designs** from planning are written to `docs/` in **M0 step 2**. All but the v2 document are normative,
except where the real oracle disagrees: then the oracle wins and the doc is corrected in the same change.
- **Status (2026-11-05): written.** The workflow journals kept each design and its review as separate results, and
  only this plan was patched, so M0 step 2 applied the review fixes, refutations and corrections while writing the
  docs. Each document's "Review items" appendix records where.
- Sources were the `journal.jsonl` files under
  `~/.claude/projects/C--Users-brar-dev-PostgreSQL-Parser/ac014b82-b19b-4513-9116-af6a969819be/subagents/workflows/`:
  - `wf_3ad0fb3a-362`: `gram19-rd-spec`, 15 spec plus 15 review results.
  - `wf_15eeea19-233`: lexer, tree and oracle designs plus their reviews.
  - `wf_0fa7196a-8da`: PL plugins (designs, merge, review with the revised plan text).
  - `wf_a2b954c0-e7d`: editable tree (v2).
  - `wf_d78eddb4-3f7`: the final plan review.

  Claude Code's transcript cleanup has since deleted them. The docs were written from the committed copies in
  `docs/planning/workflows/`; a gitignored backup is in `artifacts/planning-archive/`.
- **Documents**:
  - `docs/design/lexer.md`: the scan.l-exact spec with 168+ vectors, plus the review's numeric-junk fix and extra
    vectors.
  - `docs/design/syntax-tree.md`: the v1 tree (v2-readiness and API-shape decisions included), parser infrastructure,
    recovery, stability and performance, with the tree review's fixes.
  - `docs/design/oracle.md`: the oracle C module, driver, golden files and corpus extraction, with the oracle review's
    fixes.
  - `docs/design/pl-plugins.md`: the merged design plus its review fixes.
  - `docs/design/v2-editable-tree.md`: documented only, not normative for v1. Contains the editable tree, the "two
    outputs" option, the choosing-a-tree guidance and benchmark criteria.
  - `docs/grammar-spec/chunk-01..15.md`: for every nonterminal, the node mapping, RD decision procedures, `%prec`
    effects, action checks (message, SQLSTATE, position rule) and tests. The 22 corrected procedures and the 6
    cross-chunk checks are applied.

## Architecture

### Solution layout (all new; the repository folder stays `PostgreSQL.Parser`)
```
Pg.Syntax.slnx · global.json (sdk 11.0.100, the GA release, rollForward latestFeature, no prereleases; test
  runner Microsoft.Testing.Platform) · Directory.Build.props (net11.0, LangVersion 15, nullable,
  TreatWarningsAsErrors, AOT/trim-safe, pinned AnalysisLevel, EnforceCodeStyleInBuild, culture-sensitive CA13xx as
  errors, IsPackable=false unless opted in) · Directory.Packages.props · nuget.config (nuget.org only) · .editorconfig
  · .gitignore (refs/, artifacts/, bin/, obj/) · .gitattributes (*.sh eol=lf, *.pgo -text) · LICENSE · THIRD-PARTY-NOTICES.md
src/Pg.Syntax.Abstractions/  SemVer 1.x: Text/ Diagnostics/ Syntax/ (storage-free kernel) Languages/ (experimental)
src/Pg.Syntax/                    Syntax/ Syntax/Nodes/ Lexing/ Parsing/ Embedded/ (opt-in PL host) Scripting/ (psql-19 emulator)
src/Pg.Syntax.Generators/         incremental source generator (netstandard2.0; references the oldest Microsoft.CodeAnalysis
                                  with partial properties; dev-only package)
src/Pg.Syntax.PlPgSql/    (M10b) first PL plugin, built only against the public plugin contract
src/Pg.Syntax.Testing/            PL conformance kit (fault injection), shared test utilities
tests/Pg.Syntax.Tests/            xunit.v3: unit, golden-oracle (.pgo), structural, round-trip, probes, fuzz, depth
tests/Pg.Syntax.GrammarTools/     TEST-ONLY analysis of gram.y and the oracle build's bison report/tables (+ Data/REL_19/)
benchmarks/Pg.Syntax.Benchmarks/   BenchmarkDotNet
tools/oracle/      oracle-env.sh, build.sh, oracle.sh, capture.sh, selftest.sql, patches/, contrib module pg_parse_oracle (C)
tools/OracleRunner/  corpus extraction (via the product's psql-19 emulator and the capture build), record/verify/explain/
                     minimize/adopt/report (IOracleHost: WSL or native Linux)
vendor/postgresql/ PG_COMMIT, kwlist.h, errcodes.txt (byte-identity tests against the pinned commit)
docs/plan.md, docs/design/ (incl. v2-editable-tree.md), docs/grammar-spec/
samples/           v1 use cases: validation, analysis (referenced objects), linter, tokenizer/highlighter, script splitting;
                   PlPythonLite (M10a: a sample PL with a non-PostgreSQL lexer that validates the plugin contract)
```
- **Reference copy**: `git -C refs/postgresql worktree add --detach ../postgresql-19 <PG_COMMIT>`. A bump is one
  deliberate commit: rebuild, run `OracleRunner record`, review the `.pgo` diff and the grammar-file diff, and update
  the affected docs.
- **`CLAUDE.md`** is loaded into every session and is rewritten in M0 step 1. Its current statement that master is
  "the authoritative definition" is wrong for this plan; the rewrite names `refs/postgresql-19` at `PG_COMMIT`.
  It covers:
  - prerequisites;
  - build, test, single-test and fast-tier commands, plus the OracleRunner commands;
  - the invariants: cite the nonterminal; no CST recursion; no per-token allocations; no escaping exceptions; no
    storage in the public API; `.pgo` files are written only by OracleRunner;
  - pointers to `docs/plan.md`, `docs/design/` and `docs/grammar-spec/`.

### Licensing and packages
- **License**: the PostgreSQL License (`LICENSE`, with copyright held by the user), the same terms as the code it
  ports.
- **Notices**:
  - `THIRD-PARTY-NOTICES.md` carries PostgreSQL's `COPYRIGHT` text. It covers the ported lexer, parser, psql and libpq
    logic and messages, the vendored files and the committed corpora (`.pgo`).
  - Files adapted from `refs/roslyn` start with `// Adapted from dotnet/roslyn <path> @ <sha> (MIT)`, and the notices
    add Roslyn's MIT text.
  - Every package packs the notices file.
  - TPC-H/TPC-DS query texts stay out of the repo until their EULA is checked.
- **Packages** (the root namespace is `Pg.Syntax`):
  - Shipped: `Pg.Syntax.Abstractions` 1.x, `Pg.Syntax` 19.x, `Pg.Syntax.PlPgSql` 19.x (M10b).
  - Dev-only: Generators. Not packed: Testing and the tools. Whether the PL conformance kit in Testing ships for
    third-party PL authors is decided at M10b (U, 2026-11-05).
  - All shipped packages use package validation against the previous release.

### Syntax tree, v1: source-backed and read-only (scope decided by the user 2026-10-02; design items are P/R, see the decision log)
- **Scope**: one immutable, full-fidelity, typed tree for parsing, inspection and analysis.
  - It serves validation, analysis, linting (with fixes expressed as span-based text changes), tokenization and
    highlighting, statement splitting, and formatters that compute text changes.
  - **v1 non-goals**: node factory/`With*`/rewriter APIs and incremental reparse. They are documented as a potential
    **v2** (below).
- **`TokenData`** is 16 bytes: `int Start`, `int Length`, `ushort Kind`, `ushort Flags`, `int Aux`. A size test pins
  it.
  - It is 1:1 with `core_yylex` tokens.
  - A flag bit marks the `_LA` forms. `Aux` holds the matching bracket, an int value or the UESCAPE character.
  - `{other}` characters become `OtherCharacterToken`.
  - Missing tokens live in a side table. Skipped tokens are flagged, with a skip log.
- **`SyntaxToken`** is an opaque readonly struct.
  - Members: Kind, LexicalKind, Text, ValueText (normalized identifier or decoded literal), lazy `Value` (a
    `TokenValue` union, P), Span, FullSpan, IsMissing, keyword category.
  - Trivia is computed lazily from the gaps between parser tokens. The UESCAPE clause is the one structured
    exception: `U&… UESCAPE 'c'` is one logical parser token, and the clause is kept as `UescapeClauseTrivia` whose
    tokens stay in the table, so "at or near" spans all three, as in PostgreSQL. The leading/trailing split follows
    Roslyn.
  - Per-tree position tables (trailing-trivia end, full start, token→parent) are built lazily in O(n) and published
    with Interlocked, so the API is never quadratic.
- **Nodes** are immutable `sealed partial` classes. The parent is wired by the generated constructor, and nodes carry
  first/last token positions internally.
  - Children are exposed as `ChildNodesAndTokens()` over a C# 15 custom `[Union] SyntaxNodeOrToken` struct with the
    non-boxing `TryGetValue` pattern.
  - Iterative descendants and `Traverse()`; visitor and walker.
  - Category bases are C# 15 `closed` classes, giving exhaustive switches without a default arm. `SyntaxNode` itself
    is closed, so internal switches are compiler-checked.
  - Roots:
    - `RootSyntax`, with a statement list of `RawStatementSyntax(Statement?, Semicolon?)` plus EOF;
    - TypeName, PL/pgSQL expression and PL/pgSQL assignment roots;
    - the psql-script root, which holds statements and `PsqlMetaCommandSyntax`.
- **Lists**: `SyntaxList<T>`, `SeparatedSyntaxList<T>` and `SyntaxTokenList` over exact-size arrays.
- **Generator**: nodes are declared with C# 13 partial properties plus an internal `[Conditional]` attribute.
  - It emits fields, the constructor (parent adoption, first/last token, flags), property bodies, slots, ordered child
    enumeration, Accept, the visitors/walker, SyntaxFacts and the keyword table.
  - Optional slots are nullable. There are Missing-category nodes for recovery and a `BadStatementSyntax`.
  - **SyntaxKind values come from a checked-in, append-only manifest with explicit numbers**, so kinds never
    renumber.
  - Equatable incremental models; nullability is read via `NullableAnnotation`. Snapshot and incrementality tests.
  - The keyword table is generated from `vendor/postgresql/kwlist.h`.
- **As implemented so far (2026-12-23, Claude's choices, P; open to change)**: a skipped token has a flag, and there is no
  skip log. A list of tokens is a range of the token table, not an array. The walker is written by hand over
  `ChildNodesAndTokens`; the generator emits the visitors. What is still missing of the members above is listed in
  `docs/design/syntax-tree.md`, "API not built yet".
- **v2-readiness constraints** (so a v2 can be added without breaking v1 users):
  - The public API never exposes the storage: no token indices, no `TokenData`, no handles, no table types.
    `SyntaxToken`, `SyntaxTrivia` and `SyntaxNodeOrToken` are opaque structs whose members are independent of how
    trees are stored.
  - Nodes are classes with properties, the same shape a red layer would have. The closed category hierarchy, the
    `SyntaxKind` manifest and the diagnostics model are independent of storage.
  - All node boilerplate comes from the partial-property node declarations through the generator, so a v2 can
    generate green/red layers, a factory and a rewriter from the same model.
  - Equivalence (`IsEquivalentTo`) and the text APIs (`ToString`, `ToFullString`, `GetText`) are defined by content,
    not by storage identity.
  - The PL plugin contract exposes embedded trees and source maps, never token storage.
- **API shape decisions taken now so v2 stays non-breaking** (from the v2 design review; proposals, P):
  - **Contextual-keyword model**: a token in a name slot always has `Kind == IdentifierToken`, even when its text is
    a keyword. `LexicalKind` keeps the keyword kind.
  - Each name slot carries **NameCategory** metadata (ColId, TypeFunctionName, NonReservedWord, ColLabel,
    BareColLabel, RoleSpec) in the node declarations. Classification, quoting helpers and docs use it.
  - **Text layer**: only CRLF, CR and LF are line terminators (PostgreSQL and LSP, not Roslyn's set). UTF-16 is the
    native position encoding, with UTF-8 and UTF-32 conversions per line. PostgreSQL cursor positions are 1-based code
    points within the parsed text.
  - **No library algorithm recurses over the tree**, and a test enforces this in parser and check code.
    - Covered: `ToFullString`/`WriteTo`, `IsEquivalentTo`, navigation, `Descendant*`, `PgLocation` (the iterative
      `exprLocation` port) and the validator. They use loops or explicit stacks, because left-associative chains can
      be 1M levels deep.
    - Public recursive walkers guard their depth and continue on a large stack.
  - `IsEquivalentTo(other, EquivalenceMode.Exact | Semantic)`.
  - The diagnostic ordering representation is internal: the public API exposes only positions, spans and order.
  - **Versioning policy** (confirmed by the user, U, 2026-12-24):
    - The package major is tied to the PostgreSQL major (19.x). "v1"/"v2" name tree generations, not package
      versions.
    - Membership of a closed category is frozen within a major; the generator checks it against the shipped kind
      manifest. New node types arrive only with a new major, because exhaustive switches in consumer code break
      otherwise.
    - Within a major, fixes and back-patched syntax add optional slots, tokens or alternatives inside existing node
      types, never subtypes. Option-list elements (DefElem-style alternatives) are therefore modeled generically,
      as keyword tokens plus an optional value.
    - Each release records the REL_19_STABLE commit it matches.
- **Other modern C# where it fits naturally**: extension members/indexers, `field`, `with(...)` collection arguments,
  labeled `break`/`continue`, `SearchValues`, spans, list patterns. No unsafe code.

### v2 (potential, not scheduled): editable tree, documented in `docs/design/v2-editable-tree.md`
- **What it captures**:
  - a Roslyn-style editable two-layer tree: internal position-independent green nodes plus lazily created red nodes;
  - `SyntaxFactory` (identifier and literal helpers that quote and escape exactly as PostgreSQL requires),
    `With*`/`Update`, `ReplaceNode`/`InsertNodes`/`RemoveNode`, rewriters, annotations, `NormalizeWhitespace`;
  - structural sharing, token/trivia dedup caches, and incremental reparse (statement-level reuse with lexer
    resynchronization).
- **Option considered: "one parser, two tree outputs"**:
  - The parser writes a post-order arena.
  - A fast read-only tree uses struct views over the arena.
  - The editable tree is built from the arena by a generated converter.
  - It includes the boundary rule (inspect vs change), the use-case table, the choosing-a-tree documentation plan,
    and the benchmark justification criteria (fast ≥ 2× faster, ≤ ⅕ allocations, lower retained memory).
- **v1 already prepares for v2**: the readiness constraints above, plus v1 benchmark numbers recorded as the baseline
  for judging what v2 would cost.
- **Design status** (workflow `editable-tree-design`):
  - Two designs, a merge and two adversarial reviews: 19 fixes applied, 13 rejected with reasons. Both reviews
    concluded "not ready to freeze yet".
  - Key ideas recorded:
    - green token shapes and three cache tiers;
    - a per-statement parse info with statement-relative diagnostic keys;
    - incremental reparse at statement granularity, with a proof sketch and a random-edit parity gate;
    - a B+-tree root statement list;
    - path-copy edits;
    - a two-tier SQL generation (exact factory plus a precedence-aware `Sql` builder);
    - lexer-verified printing (a NeedsSeparator table plus a re-lex);
    - a mandatory Finalize step before text;
    - formatter, linter and IDE foundations.
- **Settled on 2026-12-24 (U): separate embedded trees.** The conflict was the design's `ExtensionSyntaxNode` seam versus the
  PL design's separate embedded trees. v1 reserves nothing, and a v2 would use separate trees too.

### Lexer (`scan.l`-exact, hand-written; spec: `docs/design/lexer.md`)
- Eager tokenization with span scanning and `SearchValues`, zero allocations per token.
- **The lexer's procedures are linear-time algorithms**: for operator runs cut with `yyless`, nested `/*`
  comments, and dollar-quote searches anchored at `$`.
- **Input domain**: UTF-8 server and client encoding, English messages, NAMEDATALEN 64.
  - Text after the first U+0000 is invisible to PostgreSQL (C-string semantics). It becomes trivia plus a library
    warning.
  - Lone surrogates are treated as U+FFFD with a warning.
  - Huge inputs (U, 2026-11-05): a literal whose buffered bytes reach 512 MiB fails as in PostgreSQL, whose literal
    buffer cannot grow past `MaxAllocSize` (`invalid memory alloc request size 1073741824`, XX000, no cursor).
    Queries of 1 GiB or more are outside the input domain, because PostgreSQL cannot receive them.
  - UTF-8 byte lengths are used only where PostgreSQL counts bytes: NAMEDATALEN, the UESCAPE `strlen`,
    `str_udeescape` positions, E'' validation, the L-09 lead byte.
  - A `str_udeescape` position inside a character gives 22021, as in PostgreSQL 19 (F-06).
- Every rule and error is reproduced, including:
  - the numeric junk rules, including `_` inside the last digit group followed by `$`;
  - exact operator cutting and stripping;
  - all string, identifier and escape forms, including E'' UTF-8 validation;
  - continuation segments (whose comments belong to the token);
  - dollar quotes, parameters and the `{other}` rule.
- **Keywords**: chars ≥ U+0080 are rejected before ASCII-only folding (`lımıt` is not LIMIT), lengths are 2..17,
  and the lookup is allocation-free.
- `ParseOptions.BackslashQuote` (On, Off or SafeEncoding).
- **Token filter**: the `_LA` forms and UESCAPE processing.

### Diagnostics and error ordering (PostgreSQL time)
- Every diagnostic carries an internal ordering key `(RaiseIndex, Stage, Sequence)`.
  - `RaiseIndex` is the core token Bison was reading: horizon(k) = k + extra(k). The extra read happens after NOT,
    WITH, WITHOUT, NULLS, FORMAT and U& (two tokens for the UESCAPE string). MODE tokens have horizon −1.
  - Diagnostics are stable-sorted. `SyntaxTree.FirstError` is the PostgreSQL error.
  - NOTICEs (42622 truncation) and WARNINGs (01000 GLOBAL) are kept only if PostgreSQL would have reached them.
- **Trigger policy**: each check, `parser_yyerror`, WARNING and ε-push is keyed by (production, alternative) as
  `Lookahead` or `LastShifted`, derived from `gram.output`'s consistent states.
  - Where Bison reduces a rule in both kinds of state, the policy is keyed per call site. GrammarTools lists and
    asserts these rules; today the relevant ones are `RoleId: RoleSpec`, `OptSchemaEltList`, `ColQualList` and
    `ConstraintAttributeSpec`.
  - Example: opt_float's "precision for type float must be at least 1 bit" fires before the next token is read.
- **Error position**: at lookahead t, the RD parser reports at the innermost construct whose Bison state has no
  default reduction for t.
  - **%nonassoc violations (181 entries) are reported inside the operator loop, before enclosing constructs or
    their checks complete.**
  - Otherwise, completing a construct runs its checks exactly where Bison reduces. Checks are gated only by
    missing/skipped tokens in that production's RHS.
- **Diagnostic record** (the Abstractions stable-tier type): Id, Severity (Error/Warning/Notice), SqlState, Message,
  Detail, Hint, Location (span), `PostgresPosition` (Kind None|Cursor|Internal; 1-based code points), Layer, Phase,
  IsPostgresCompatible. (`Expected` was removed on 2026-12-24, U: it was always empty. It can come back with content.)
  - The severities stay Error/Warning/Notice (U, 2026-11-05): library-only advice is marked by Layer = Advisory and
    `IsPostgresCompatible = false`, not by a severity of its own.
- **Diagnostic cap**: a bounded heap that never drops anything keyed at or before the FirstError.
  - **As implemented (2026-12-23, Claude's choice, P; open to change)**: without a heap. The parser finds its errors in the
    order of their keys, and once the cap is reached no error behind the first one is added.
- **`StopAtFirstError` mode** uses a virtual EOF at the earliest key.

### Parser (recursive descent; per-nonterminal procedures in `docs/grammar-spec`)
- **Cursor** (Roslyn-inspired): Current, Peek, EatToken, EatToken(kind), TryEat; pooled builders; per-kind
  terminator counters.
  - Name predicates test the filtered kind, so `_LA` tokens are never names.
  - There is no ResetPoint in grammar code: shared prefixes are parsed once and then branched on.
- **Expressions**: precedence climbing reproducing Bison's resolution.
  - Forms with a trailing operand recurse with the rule's precedence. Fixed-tail forms keep it, so
    `x IS NULL IS NULL` is accepted and `a<b<c` errors at the second `<`.
  - b_expr is a restricted mode.
  - Bare-label continuation sets apply (`SELECT 1+2 at FROM t` errors; `SELECT -1 at FROM t` is an alias).
  - IS JSON always takes WITH/WITHOUT.
- **Parentheses**: a single pass with `ParseParen(allow ⊆ {Select, Expr, Row, List, Join})`.
  - A select absorbs as many parentheses as it can. The decision is made at the first token that isn't '(' and
    after each inner ')'.
  - insertSelectOptions looks through parenthesized selects and keeps PostgreSQL's check order.
- **Keyword vs name**: decided on Current plus Peek(1). Contexts that share a merged LALR state share the decision,
  e.g. SET is never an alias after UPDATE, DELETE FROM or MERGE INTO.
- **Action checks**: all 94 check sites ship with their area (`docs/grammar-spec/reconciliation.md` maps them).
- **Bison stack-depth accounting** reproduces YYMAXDEPTH without emulating the automaton:
  `LrPush`/`LrMark`/`LrReduce` at every recursive construct. Its rules:
  - the ε-nonterminal +1;
  - list bases;
  - the 34 consistent ε-reduction states (e.g. `c_expr: '(' a_expr ')' • opt_indirection`);
  - a re-base at each top-level statement (1, then 3; +1 in MODE parses).

  It reproduces `memory exhausted` at the exact token, verified by stack-height diffs against a YYDEBUG oracle build
  and by boundary sentences.
- **C# stack safety**:
  - `TryEnsureSufficientExecutionStack` with virtual-EOF unwinding, then a single re-run on a large-stack thread:
    256 MB on 64-bit, 64 MB on 32-bit, bounded by a measured `F_max × frame × 10000` test.
  - The large stack is preselected for a text with a bracket depth > 200 that is also longer than 16K tokens (U, 2026-12-25; this
    had no condition for the length and also named prefix operators). For a short text a thread costs more than a second parse.
  - Worker contract:
    - Catch everything and rethrow on the caller via ExceptionDispatchInfo into Parse's top-level guard, which turns
      it into an internal-error diagnostic.
    - A Start failure gives StatementTooDeep.
    - A cancellable semaphore. Cancellation throws `OperationCanceledException`, the only exception that may escape.
    - A pristine token table on retry.
  - A hard depth cap and a stack probe at Parse entry. Thread-less platforms degrade with a diagnostic; a walker throws
    there if a tree is too deep (U, 2026-12-25).
- **Recovery**:
  - A terminator-set stack.
  - Missing element/separator/`;` insertion and single-token deletion.
  - A bracket-balanced SkipUntil.
  - Statement resync that replays psql's BEGIN/CASE/END tracker; BEGIN ATOMIC bodies resync at their own `;`.
  - Cascade suppression applies only to recovery errors.
  - **As implemented (2026-12-23, Claude's choice, P; open to change)**: a statement with an error is parsed again, so that
    recovery cannot touch the first error. Small corrections at the error (insertion, deletion, a reserved word as a name,
    a misspelled keyword, a missing `;`) are tried with the strict parser itself, and the one that gets furthest is used.
    Where none helps, matched parentheses and the clause keywords take the place of the terminator-set stack and its
    counters (`docs/design/syntax-tree.md` §4.3 to §4.9). A BEGIN ATOMIC body does not resync at its own `;` yet: that
    comes with the nodes of CREATE FUNCTION.
- **Citations**: each parse method's doc comment starts with `gram.y: <nonterminal>`, listing several names when
  nonterminals are inlined. A source-scanning test fails unless each of the 743 nonterminals is cited or marked
  inlined/unused in `docs/grammar-spec`.

### Pluggable procedural languages (spec: `docs/design/pl-plugins.md`)
- **PostgreSQL's own boundary**: `raw_parser` sees routine bodies only as `Sconst` (`CREATE FUNCTION/PROCEDURE … AS`,
  `DO`); validators and inline handlers parse them later.
  - Nothing language-related reaches the lexer or parser, and `ParseOptions` has no languages.
  - `SyntaxTree.Diagnostics` is unaffected by languages: PL diagnostics live only in the opt-in model.
  - Nothing runs, and nothing costs anything, unless the caller opts into a model.
- **`Pg.Syntax.Abstractions`**: SemVer 1.x, independent of PostgreSQL majors, package-validated, in two tiers.
  - **Stable tier**: text, `SourceMap`, layered `Diagnostic`/`Location`/`PostgresPosition`, and a
    **storage-free** kernel (`LanguageSyntaxTree/Node/Token`: abstract navigation, opaque tokens).
    - It freezes at M2, once a test-only toy language in a separate assembly (PlPythonLite's lexer plus a flat tree)
      passes the core's kernel conformance tests. `SourceMap` freezes only after M6 implements it.
    - 1.0 ships with core v1.
    - No `TokenData`, token table or token index appears in any public member (the v2-readiness rule, enforced by an
      architecture test).
  - **Implementer tier** (`Languages/`: contract, services, registry, host types) is `[Experimental("PGPL001")]`
    until M10b.
  - The core keeps `SyntaxTree`, the closed `SyntaxNode` (sealed covariant overrides keep typed access non-virtual),
    the `SyntaxToken` struct and `SyntaxKind`.
  - Each language's token storage is generated `internal` in its own assembly. The generator is a separate
    development-only package.
- **Contract**: an abstract `ProceduralLanguageProvider { Descriptor; Parse(EmbeddedParseContext) → EmbeddedParseResult }`.
  - The descriptor holds the `pg_language` names (plus trusted), handlers, validator/inline presence, body form,
    fidelity and the settings it consumes.
  - The result holds an optional `IEmbeddedSyntax`, body-relative diagnostics in server order, and `EmbeddedRegion`s
    (nested SQL plus its parse mode).
  - Version checks: the provider's build-time contract version is compared with the *runtime* Abstractions version;
    only a different major is rejected, and features are probed via `GetService`. Providers that reference the core
    pin `[19.0, 20.0)`, and the core major is checked.
- **Host services** (`PostgresSyntaxServices`): implemented by the core, bound to the effective settings, with public
  factories.
  - `core_yylex` over any `KeywordTable` (`N''` consults the active table), with per-token deferred lexer diagnostics.
  - `ParseSql` in every RawParseMode over text windows.
  - `typeStringToTypeName`, including its CONTEXT line.
  - Identifier normalization; `quote_identifier` with keyword categories; `format_type_be`; literal decoding;
    UTF-8 offset/length helpers.
  - `ICatalogView`: a pg_catalog snapshot generated from the oracle, plus an optional user view.
- **Host runtime** (core, opt-in): `EmbeddedCodeModel.Create(tree | script, registry, options)`.
  - Finds sites lazily (statements, BEGIN ATOMIC bodies, SQL regions) and decodes lazily.
  - Caches `GetCode` single-flight; caller-cancelled runs are not cached.
  - Isolates providers: exceptions, timeouts and invalid output become Provider diagnostics.
  - Large-stack retries use the core's shared re-entrant executor, which never waits for a slot while holding one.
    Recursion guards are per call.
- **Resolution follows the server's rules**:
  - The first LANGUAGE item wins. Identifiers are normalized; `Sconst` is taken verbatim. Matching is ordinal and
    case-sensitive.
  - DO defaults to `plpgsql`; an SQL-standard body implies `sql`.
  - The registry is immutable and explicit. With authoritative `pg_language` rows, the rows alone decide existence and
    validator/inline presence (handler → provider), and only then is 42704 reported.
- **Utility checks**, in server order with server SQLSTATEs and positions. Catalog lookups and GUC checks that need
  server state are assumed to succeed and are excluded from the gates.
  - Name parts; the option loop (conflicting 42601 / procedure attribute 42P13, at the item); SET-item GUC
    validation; COST/ROWS > 0 as float4; PARALLEL; missing language.
  - Per parameter, at the parameter: SETOF argument, VARIADIC not last, duplicate name (with the IN/OUT pairing
    rules), a default on a non-input, a missing default after one, a procedure OUT after a default.
  - Result type: "must be %s because of OUT parameters" / "must be specified".
  - Body: missing/duplicate body, SQL body vs language, polymorphic arguments with an unquoted body, a utility
    statement inside BEGIN ATOMIC (nested sites there are unreachable), an extra AS item.
  - Others: ROWS without a set result; more than 100 input arguments; a polymorphic/`internal` result.
  - DO: conflict, no code, no inline handler.
- **Layers, phases and positions**:
  - Layer: RawParser | Utility | Embedded | Advisory | Provider. Phase: Validation | InlineCompilation | FirstCall |
    Execution.
  - `PostgresPosition(Kind None|Cursor|Internal, Position, Base Statement|Body|Fragment)` records what the server
    raises:
    - Utility → Cursor/Statement.
    - raw_parser or core-lexer errors in a body → Cursor/Body (untransposed at FirstCall for PL/pgSQL; at first call
      an SQL function reports them as Internal/Body, because functions.c's `sql_compile_error_callback` converts the
      position; refined in M0 step 2 against the pinned source).
    - PL grammar errors and checked fragments → Internal/Body.
    - Execution-time fragments → Internal/Fragment, plus the SPI context.
  - `Present(diagnostic, clientQueryText)` ports `function_parse_error_transpose` bug for bug for Body positions in
    the Validation and InlineCompilation phases, and otherwise emits the fields as raised.
  - Settings precedence: options → tracked script SET/RESET → overrides → routine SET items, the last only if
    `check_function_bodies` is on (as in ProcedureCreate). When it is off (as in pg_dump output), body diagnostics
    belong to FirstCall: they are computed but outside the default scope.
  - `SourceMap` is exact and composable (Verbatim | Escape | Gap | Synthetic | Replaced) and is built by the lexer's
    own literal routines over a struct sink.
  - `$$` bodies are zero-copy windows unless they hold a lone surrogate. Decoding never consults `backslash_quote`.
- **Built-in languages** go through the same contract:
  - `sql`: pseudo-type checks, then `pg_parse_query` (DEFAULT mode), then transposition.
  - `c`: file plus symbol.
  - `internal`: a name check that ignores `check_function_bodies`.
- **PL/pgSQL is the first plugin**, using public API only:
  - a port of `pl_scanner.c`/`pl_gram.y` over the host lexer;
  - namespace from `RoutineSignature` plus the trigger kind;
  - in validation mode, polymorphic types become the int4 family;
  - VAR vs REC decided via the catalog view;
  - fragments checked when `check_sql_expr` would run, in its mode, with server-identical text (INTO blanked by its
    UTF-8 byte count) at `chars(start) + errpos`;
  - error codes from the vendored `errcodes.txt`.
- **Other PLs** are separate assemblies; wrappers are built with `ComposedSourceBuilder`.
  - PL/Python: `def …():\n\t`.
  - PL/Perl: one-line `sub { }`, with its always-on pseudo-type checks.
  - PL/Tcl: `proc`, with no validator or inline handler.
  - Oracle-like PLs with string bodies fit. Grammar dialects such as Oracle's `IS BEGIN … END` DDL are out of scope.
- **Non-goals** (U, 2026-11-05): by default, no code execution, I/O or live-catalog access; no semantic analysis
  beyond what validators check syntactically; no sandboxing of providers (they are trusted in-process code, and
  containment is best effort).
- **AOT**: explicit registration (`registry.AddPlPgSql()`) and no reflection.
  `[assembly: ProceduralLanguageProvider]` feeds opt-in generated registration and a separate non-AOT loader.
- **Verification**:
  - a decode oracle (`prosrc` bytes per literal form);
  - a libpq replay client (all PG_DIAG fields) for utility-check order, parameter checks, transposition, and
    first-call/execution positions;
  - a test-only `plpgsql_oracle` build: token dump, rule trace, compile-only entry points;
  - a conformance kit with fault injection, including large-stack re-entrancy;
  - core benchmarks identical with and without a model, under JIT, R2R and NativeAOT.

### Script API (psql scripts)
- **Splitting**: the exact psql-19 emulator (the `psqlscan.l` and `mainloop.c` rules) lives in the product's
  `Scripting/`. It is gated against the capture build in M9, in the oracle tier (U, 2026-11-05).
  - `;` ends a statement at paren and begin depth 0.
  - BEGIN/CASE/END are counted only at paren depth 0, after `CREATE [OR REPLACE] FUNCTION|PROCEDURE`.
  - COPY FROM STDIN data blocks, `\;`, the `\g` family, empty-line and BOM handling, and whole-line meta-commands
    (including `\sv`, `\ef`, `\ev`, `\restrict`).
  - It shares character tables with the SQL lexer but not its rules.
- **Segments**: a segment is the **sent buffer plus an offset map** back to the script. Verbatim segments are parsed
  in place.
- **Meta-commands**: `PsqlMetaCommandSyntax` nodes (raw arguments, full fidelity) in v1. An optional script-mode
  lexer flag recognizes `:var`, `:'var'`, `:"var"` and `:{?var}`.
- Full meta-command parsing comes in M11.

## Verification (gates are 100%; spec: `docs/design/oracle.md`)
1. **Oracle** (`tools/oracle`, WSL or native Linux):
   - **Build** (`build.sh`):
     - `git archive` of `PG_COMMIT` into the Linux filesystem.
     - `./configure --enable-debug` with readline/ICU/zlib and a sanitized PATH, then
       `make YFLAGS='--report=state,solved'` (YFLAGS keeps gram.c's `-d`).
     - It asserts bison 3.8.2 and flex 2.6.4, because state numbers and the committed tables depend on them.
     - The distro is named via `PGO_WSL_DISTRO=Ubuntu-26.04`.
     - Packages: bison, flex, gcc, make, perl, pkg-config, libreadline-dev, libicu-dev, zlib1g-dev, util-linux
       (`flock`).
     - A stamp records the commit, the bison/flex/gcc versions, the configure flags and the patches.
       `initdb -E UTF8 --no-locale` reruns whenever the commit changes. Default durability settings.
     - Artifacts are exported only after the self-test passes: gram.c/h, `gram.output`, BUILDINFO.
   - **Module** `pg_parse_oracle`:
     - `pgo_parse` / `pgo_lex` / `pgo_bench` over a length-prefixed batch format.
     - **`error_context_stack = NULL` around raw_parser**, with an `internalpos` column asserted to be 0.
     - NOTICE/WARNING capture via `emit_log_hook` with a scoped `log_min_messages`.
     - Pinned settings: `backslash_quote` (with a profile parameter), a UTF8 client encoding, `lc_messages=C`.
     - Outputs: message, SQLSTATE, cursorpos, detail, hint, notices, statement spans with CommandTag, optional
       `nodeToString`. Invalid UTF-8 in messages becomes U+FFFD.
   - **YYDEBUG trace variant**: reduction traces with token spans, and Bison stack heights.
   - **Capture build** (M0; the corpus source): a raw_parser hook records exactly what psql sends during installcheck.
     Each record carries its mode, `backslash_quote` and client encoding. It is the ground truth for SqlScript and the
     source of the TYPE_NAME/PL/pgSQL-mode corpus.
   - **Self-test**: run at top level, inside DO and inside a SQL function, with identical results required.
   - **Driver**: `wsl.exe --exec` with an ArgumentList and `WSL_UTF8=1`.
     - Start under `flock` with a keep-alive. Unset `PG*` variables.
     - Crash protocol: pg_isready wait, serial retry and bisection, server.log evidence before marking a skip.
2. **GrammarTools (test-only analysis; never ground truth)** reads `gram.y` plus the oracle build's report and tables.
   It asserts the Established facts and produces:
   - LL(1) conflicts with keyword categories expanded;
   - contexts of conflict states; the explicit-error table with the check-bearing productions above each entry;
   - consistent-state trigger policies, including the per-call-site rules; recursive cycles and YYMAXDEPTH boundary
     sentences;
   - one minimal sentence per production;
   - the LR-state error suite over the 3,626 fetching states, with token representatives across keyword categories,
     label kinds and filter triggers;
   - the keyword × name-position matrix (~8k inputs);
   - token mutants;
   - the milestone gate sets (see the exit rule).
3. **Corpora**:
   - The capture build's installcheck records (regress, isolation, plpgsql, contrib, modules).
   - Whole extension scripts with substitutions, `catalog/*.sql`, and the tutorial and docs (a simple splitter).
   - `SELECT <expr>` from the func docs.
   - A pg_dump/deparse of the regression database (pg_dump only, not pg_dumpall; U, 2026-11-05).
4. **Golden files**:
   - One `.pgo` file per source, records keyed by content hash.
   - Provenance per record: only real-oracle records count.
   - A manifest; `known-diffs.tsv`, which fails as soon as a listed record starts agreeing; and `report-baseline.json`,
     a ratchet that never lets agreement drop.
   - `dotnet test` needs neither WSL nor `refs/`.
   - Committed: `.pgo` files, `known-diffs.tsv`, `report-baseline.json`, `vendor/postgresql/`, and the GrammarTools
     data (`gram.tables.json.gz`, `gram.output.gz`, trace data for the structural gates).
   - Oracle builds and triage stay in the gitignored `artifacts/`.
   - Size: lexer streams and long messages are stored as hashes (full dumps only in `lexer.pgo`), huge inputs as
     generator specs, and fuzz campaigns as seeds plus minimized findings, while the fixed-seed token mutants
     (about 20k) are committed in full for the per-push gate (U, 2026-11-05). Committed test data stays ≤ 50 MB.
5. **Test gates**:
   - The canonical token dump (core and base streams) equals the oracle.
   - Accept/reject, the first Error and the `IsPostgresCompatible` NOTICE/WARNING list equal the oracle on every
     corpus record, coverage sentence, LR-state probe, mutant and depth-boundary input.
   - **Structural**: projected reduction traces with token spans equal the oracle's committed traces for operators,
     set operations, joins and clauses. A `nodeToString` projection is optional later.
     - **As implemented (2026-12-23, Claude's choice, P; open to change)**: `TreeShape` compares every node of a tree with
       bison's reductions, for all rules that have nodes. The reductions come from the grammar oracle, whose trace equals
       the trace build's (`docs/design/oracle.md` §6.9).
   - Round-trip and tree-validator invariants: ownership, order, parents, ≥ 1 token per node, diagnostic order,
     recursion and lookahead (Peek distance) budgets.
   - Recovery: in `S_bad; S_ok`, the S_ok subtree equals parsing S_ok alone.
   - Doubling tests with deterministic operation counters (linear time).
   - Fuzzing: random characters, `_`/`$`/digit-heavy lexical fragments against a literal scan.l reference model,
     U+0000 and surrogates. Random walks over bison's automaton, against the grammar oracle in every test run and
     against PostgreSQL by hand (added by Claude on 2026-12-23, P).
   - Statistics are reported per stratum (natural, generated, fuzz), with skipped and known-diff counts.
   - Test aid: libpq `reportErrorPosition` is ported, so whole ERROR/LINE/caret blocks can be checked against regress
     `.out` files. It runs in the oracle tier, because those files live in `refs/` (U, 2026-11-05).
6. **Benchmarks, including allocations** (`benchmarks/Pg.Syntax.Benchmarks`, BenchmarkDotNet)
   - **Measurements**:
     - `MemoryDiagnoser`: allocated bytes per operation and Gen0/1/2 collections.
     - Custom columns: MB/s, statements/s, ns/token, B/token, B/node.
     - **Retained heap per KB of SQL**, from a custom harness that keeps N trees alive and compares heap size after
       forced collections.
     - Workstation and Server GC; JIT, R2R and Native AOT; cold start.
   - **Cases**:
     - lex only; parse; parse with StopAtFirstError;
     - parse plus full traversal; trivia scan;
     - end-to-end tasks: validate, extract referenced tables, fingerprint, a linter rule set;
     - `ToFullString()`; parallel parsing on all cores (GC pressure).
   - **Corpora**:
     - short OLTP statements of about 100 bytes;
     - regress (per statement and whole);
     - TPC-H/TPC-DS (not committed until the EULA is checked); a DDL-heavy pg_dump; a generated 10 MB script;
     - pathological inputs: deep nesting, 10 MB literals.
   - **Baselines**: PostgreSQL `raw_parser` via `pgo_bench` on identical batches. Optionally, other .NET PostgreSQL
     parsers where available.
   - **Allocation budgets as deterministic unit tests** (`GC.GetAllocatedBytesForCurrentThread()`): no per-token heap
     objects, and per-node bytes within a B/node budget fixed at M2.
   - **CI gates**:
     - Any allocation or operation-count regression fails every run, since both are deterministic.
     - Throughput (±10%, median of 3 runs) is gated only on the recorded reference machine; shared runners report it
       without failing.
   - **Results** are published in the README with the machine specification and a reproduction command. The v1
     results are also recorded as the **v2 baseline**.
   - Absolute targets are set from the M1 (lexer) and M2 measurements. Estimates: lex ≥ 300 MB/s; parse plus tree at
     least 1× PostgreSQL raw_parser. (M1 measured 257 MB/s for the lexer; the user accepted that for now, 2026-12-04.)
7. **CI and test tiers** (GitHub Actions for every push; the oracle tier is run by hand on this machine, U,
   2026-12-04):
   - **Every push**:
     - build and `dotnet test` (no WSL, no `refs/`) on Windows and Linux x64, plus one leg under the tr-TR culture;
     - the depth suite also on win-x86 and linux-arm64, because frame sizes differ;
     - allocation budgets;
     - `dotnet pack` with package validation.
   - **Before M9**: gates apply to the areas whose milestone is done. For all other records, `report-baseline.json`
     ratchets agreement.
   - **On demand, by hand** (this machine, which has the oracle): re-record and drift check, fuzz campaigns, the throughput
     gate, and the full benchmark suite. The checks that need `refs/` run here too: the M9 script gate and the
     `reportErrorPosition` comparison (U, 2026-11-05).

## Milestones (each ships its area's checks, structural traces, probes, mutants and depth suites)
- **Exit rule (M1–M8)**: 100% on the milestone's gate set, except `known-diffs.tsv` entries, each with an issue. M9
  empties the file.
  - GrammarTools computes the gate sets. A record, probe or sentence belongs to the earliest milestone whose
    nonterminals cover both its oracle trace up to the first error and every rule bison had begun by then, anywhere
    on its stack (U, 2026-12-22; until then only the items of the error state counted). So a statement of a later
    milestone that fails inside an expression belongs to that later milestone.
  - After M2, M3–M8 are re-estimated from M2's measured porting rate and may run in parallel on this map.
- **M0, infrastructure** (in this order):
  1. **Persist the plan and all planning knowledge in the repository and commit it, before anything else.**
     Claude Code deletes session transcripts after `cleanupPeriodDays` (default 30; not set here), and the plan file
     lives outside the repo.
     - `git init -b main`, plus `.gitignore` (`refs/`, `artifacts/`, `bin/`, `obj/`, `.vs/`) and `.gitattributes`
       (`* text=auto`, `*.sh eol=lf`, `*.pgo -text`).
     - `docs/plan.md`: this plan, verbatim.
     - `docs/planning/decisions.md`: the decision log with provenance (U/R/P), dates and rationale, plus every question
       asked of the user and the answer chosen.
     - `docs/planning/research/`, verbatim: the Roslyn architecture briefing, the gram.y porting-hazard inventory,
       the SQL-corpus survey and the plan critique.
     - `docs/planning/workflows/<workflow>/`: every agent result from the five planning workflows (`gram19-rd-spec`,
       `pgparser-crosscut-design`, `pl-plugin-design`, `editable-tree-design`, `plan-final-review`).
       - It holds the raw JSON from the journals and a Markdown rendering per agent, produced by a deterministic
         extraction script (committed under `tools/planning/`), so nothing is paraphrased.
     - `docs/planning/README.md`: an index explaining what each artifact is, and which raw results still carry
       unapplied review fixes.
     - `CLAUDE.md` is rewritten: the target is REL_19 at `PG_COMMIT` (not master), plus pointers to `docs/plan.md`
       and `docs/planning/`, the current status, and the invariants.
     - A full local backup of the session transcript and its `subagents/` folder goes to `artifacts/planning-archive/`.
       It is gitignored, because it holds account context and is very large.
     - **Commit**: "Add implementation plan and planning knowledge base". Verify with `git status` (clean) and
       `git log`.
  - **⏸ PAUSE for a computer restart** (user request: the .NET SDK was installed just before this session and needs a
    restart to be fully operable).
    - Stop after step 1 is committed. Report the commit and tell the user it is safe to restart.
    - Everything needed to continue is in the repository (`docs/plan.md`, `docs/planning/`, `CLAUDE.md`).
    - After the restart:
      - resume with `claude --continue` in `C:\Users\brar\dev\PostgreSQL.Parser`, or start a new session and point it
        at `docs/plan.md`;
      - verify `dotnet --info` (SDK 11.0.100-rc.1.26425.128) and that WSL `Ubuntu-26.04` starts;
      - then continue with step 2.
    - Step 1 itself uses only git and file tools; no .NET is needed before the restart.
  2. **Normative docs**: write `docs/design/*.md` and `docs/grammar-spec/chunk-01..15.md` from the committed raw
     results, with all review fixes, refutations and corrections applied.
     - Check completeness: 743 nonterminals, 22 corrected procedures, 6 cross-chunk checks, 450 + 150 tests.
     - Commit.
  3. **Bootstrap**, then scaffolding and the C# 15 smoke test.
     - Bootstrap: the root files (`.editorconfig`, `LICENSE` (PostgreSQL License), `THIRD-PARTY-NOTICES.md`), the
       `Pg.Syntax.*` projects and the GitHub Actions workflows.
     - The user creates the GitHub repository and the remote, and registers the self-hosted runner.
       (The repository exists since 2026-12-04: `https://github.com/Brar/Pg.Syntax`. The user dropped the runner on
       the same day.)
     - The smoke test covers union, closed, `with()`, extension indexer and labeled break, compiled through the
       generator into a second assembly. It runs under JIT and NativeAOT, together with xunit.v3 and BenchmarkDotNet
       on net11.0.
     - Fallbacks:
       - `[Union]` becomes the same struct without the attribute.
       - `closed` becomes abstract bases with internal constructors plus a generated exhaustiveness test.
       - Labeled break becomes `goto`.
     - If the rc.1 compiler lacks a feature, stop and ask the user.
     - **Status (2026-11-12): done on the GA SDK 11.0.100.** All five features work as designed, in hand-written and in
       generated code, under JIT and NativeAOT; no fallback is needed. `tests/Pg.Syntax.Smoke` keeps the checks
       in the test suite. BenchmarkDotNet needs its 0.16 preview on net11.0 (the stable 0.15.8 does not know the
       runtime). The CI workflow is written; its Linux legs first run when the GitHub repository exists.
  4. The generator skeleton and kind manifest; the `refs/postgresql-19` worktree at `PG_COMMIT`; `vendor/postgresql`.
     - The Abstractions skeleton (storage-free kernel), a cross-assembly `closed`/covariant smoke test, and
       architecture tests (no storage in the public API, no InternalsVisibleTo except to test assemblies).
     - **Status (2026-11-12): done.** `vendor/postgresql` holds `PG_COMMIT`, `kwlist.h` and `errcodes.txt`, pinned by
       tests; the worktree exists. The kernel skeleton is in `Pg.Syntax.Abstractions`, and the smoke library is a
       language on it (a closed class over the kernel's open base, sealed covariant overrides, a typed `new`).
       The generator is configured through `[assembly: SyntaxLanguage]` and emits `SyntaxKind` and the keyword
       facts from `SyntaxKinds.manifest` and `kwlist.h`. Token storage, lists, trivia, visitors and the node base
       of the core arrive with M1 and M2.
  5. The oracle (build, self-test, module, trace build, capture build) and the GrammarTools reports.
     - **Status (2026-11-12): done.** The oracle, trace and capture variants build in WSL and pass the self-test; the
       capture of PostgreSQL's suites runs without a failing test and holds 66,423 distinct `raw_parser` inputs.
       `tools/OracleRunner` drives the oracle; `tests/Pg.Syntax.GrammarTools` imports the build's grammar, asserts the
       Established facts and writes the reports. Its grammar oracle agrees with real PostgreSQL on every one of
       72,304 generated inputs (one sentence per rule, the LR-state suite, the keyword matrix, the depth suite).
     - Left for step 6, because they need the recorded corpus: token mutants, the action-timing suite and the
       milestone gate sets. The gate sets also need a nonterminal-to-milestone map, which does not exist yet.
       The driver's crash protocol comes with `record`. Details: `docs/design/oracle.md`, "M0 step 5 findings",
       and `docs/planning/decisions.md`, "M0 step 5".
  6. Corpus extraction from the capture build, `.pgo` recording, reporting and CI tiers.
     - **Every spec test and lexer vector is re-recorded on the real oracle before the docs are used.**
     - **Status (2026-12-03): done**, on PostgreSQL 19.0 after the re-pin to `REL_19_0`.
       - 170,551 records in `tests/Pg.Syntax.Tests/Oracle` (39 MB; all committed test data 42.5 MB of the 50 MB
         cap): the capture (68,614 distinct inputs), the deparsed objects, the static sources, the generated suites
         (coverage, LR states, keywords, depth, action timing), the 20,000 token mutants and the documents' vectors.
       - Every vector of the documents has PostgreSQL's answer: 600 spec tests, 190 lexer vectors, 28 oracle vectors
         and the inputs of the tree vectors. No expectation had to be corrected.
       - The grammar oracle agrees with bison's own trace on all 169,352 stored records.
       - The gate sets are computed from a nonterminal-to-milestone map that Claude drafted at the user's request
         (`milestone-seeds.tsv`). **The user approved the map on 2026-12-04.** The rule that reductions over no
         tokens do not count was confirmed on 2026-12-24 (U).
       - One of the 94 check sites (gram.y:19785) is dead code in PostgreSQL: no input can reach it.
       - `report` and the ratchet give denominators only; agreement is measured from M1 on. The comparing tests, the
         screening of fuzz campaigns, triage and `verify --out` need the lexer and the parser.
       - The nightly workflow is written and has not run (no remote, no runner). (Removed on 2026-12-04, when the
         user dropped the runner.)
       - Details: `docs/design/oracle.md`, "M0 step 6 findings", and `docs/planning/decisions.md`, "M0 step 6".
  - **Exit**:
    - the smoke tests pass, or a fallback is chosen;
    - the oracle self-test is green;
    - `docs/` is complete;
    - GrammarTools asserts the Established facts;
    - CI runs.
- **M1, lexer and filter**: all lexer-spec vectors confirmed against the oracle, token-stream equality on all
  corpora, and reference-model fuzzing.
  - Also: the lexer runs over any `KeywordTable`; the literal routines are generic over a sink (used later for the
    decoder and `SourceMap`); and a token oracle for PL/pgSQL's reserved-keyword list.
  - The M1 lexer benchmark records MB/s and B/token at exit, against the ≥ 300 MB/s estimate.
  - **Status (2026-12-04): done**, confirmed by the user on that day. The record is in `docs/design/lexer.md`, "M1
    findings".
    - Token streams equal PostgreSQL's on all 180,323 records; the vectors are confirmed; A-01 is confirmed at the
      real size.
    - The scan.l reference model exists and agrees with PostgreSQL on the corpus; fuzzing runs against it in every
      test run and ran against PostgreSQL on 10.2 million inputs. It found one bug (`\UFFFFFFFF`); the linear-time
      test found another on CI (quadratic time on operator characters between comments).
    - The lexer runs over any keyword list; the token oracle for PL/pgSQL's reserved keywords exists and agrees on
      1.4 million inputs.
    - Benchmark: 257 MB/s on the natural corpus, 19.6 allocated bytes per token. **The 300 MB/s estimate is not
      met**; more tuning is left for M2, when the tree decides who owns the token array. The user accepted this for
      now (2026-12-04).
- **M2, vertical slice**:
  - **Spike first** (may start once M1 passes the lexer-spec vectors): a_expr/b_expr/c_expr, ParseParen and a minimal
    SELECT, with LR accounting, ordering keys and trigger policies.
    - Exit: 100% on those nonterminals' LR-state probes, spec tests and YYMAXDEPTH boundary sentences.
    - Nothing is frozen before it passes.
    - If a probe class cannot be matched by hand-written procedures, stop and take the evidence to the user, because
      using tables would need a new U decision.
    - **Status (2026-12-22): passed, confirmed by the user on that day.** The spike
      parser (`src/Pg.Syntax/Parsing`) builds no tree; it decides accept or reject, the first error and bison's
      stack height. Its gate is the corpus records that bison parses with the rules of
      `tests/Pg.Syntax.Tests/Parsing/spike-rules.txt` alone: 63,850 records, among them 16,805 LR-state probes,
      346 vectors of the documents and 792 depth-limit sentences, and all of them pass. No class of probes needed
      tables. The spike went beyond its list: it has the whole grammar of M2 by the milestone map.
      - **Later on 2026-12-22 the spike parser was extended to the whole of gram.y** (all 3,476 rules), still
        without a tree. All 180,323 records of the corpus are in its gate and pass, with all 60,985 LR-state
        probes and all 2,869 records that end in an action's error. No statement needed tables or backtracking.
        This does not complete M3 to M8: their procedures build no nodes yet.
      - Findings: `docs/design/syntax-tree.md`, "M2 spike findings". Choices: `docs/planning/decisions.md`,
        "M2 spike".
      - Decided by the user after it (2026-12-22; `docs/planning/decisions.md`, "after the spike"): the tree is
        the next part of M2; before it comes a test of the empty rules' triggers; the gate-set rule changes
        (see the exit rule). The test and the rule were done on 2026-12-23.
    - **Status of the tree (2026-12-23): in progress.** `SyntaxTree.Parse` builds nodes for all queries, expressions and
      types, that is for the grammar of M2 and M3, and for the PL/pgSQL modes of M8. A statement of any other kind has only
      its tokens. The parse goes on after errors. No milestone is done by this.
      - The rest of the API came on 2026-12-24, apart from what `docs/design/syntax-tree.md` §8 names as left out.
      - The C# stack safety came the same day (§5.1 there).
      - Missing for M2: the comparison of two types over nodes, the toy-language kernel check, the allocation-budget
        tests, and the API review.
      - Findings: `docs/design/syntax-tree.md`, "M2 tree findings". Choices: `docs/planning/decisions.md`, "the tree, first
        part" and "recovery".
  - Then: stmtmulti; SELECT/VALUES/TABLE with FROM, joins and subqueries; set operations with ORDER/LIMIT; the full
    expression grammar, including Typename (casts and typed literals need it); the paren procedure.
  - insertSelectOptions and the column-reference checks; the large-stack fallback; recovery basics.
  - Gates: 100% on the M2 gate set, probes, mutants, traces, depth boundaries, the benchmark suite with
    allocation-budget tests, and a v2-readiness review of the public API (no storage exposed).
  - Then the generator, the tree API and the stable tier of Abstractions are frozen at an API review.
    - The freeze comes after the toy-language kernel check.
    - The review begins with a guide of the API in the repository; then the open points come one by one (U, 2026-12-24).
    - Later changes need an API-review entry and stay possible until M9, because only previews ship before then.
- **M3**: the full SELECT family (WITH incl. SEARCH/CYCLE, GROUP BY sets, WINDOW, locking, INTO, JSON_TABLE, XMLTABLE).
- **M4**: DML (INSERT/ON CONFLICT, UPDATE, DELETE, MERGE, RETURNING OLD/NEW).
- **M5**: CREATE/ALTER TABLE (all ~80 commands), indexes, views, matviews, sequences, statistics.
- **M6**: functions and procedures (BEGIN ATOMIC), DO, DefineStmt families, domains, enums, casts, operator
  classes/families, transforms, languages, conversions, access methods, text search.
  - Also the function/DO node shapes: an ordered option list that keeps duplicates, with the LANGUAGE name
    (NonReservedWord_or_Sconst) and the AS strings kept as raw tokens.
  - `StringConstantDecoder` plus `SourceMap`, and the decode oracle (`prosrc` bytes per literal form).
  - The PL host itself is not part of M6; it is in M10a.
- **M7**: roles, GRANT/REVOKE, default privileges, policies, comments/labels, rules, triggers, event triggers,
  publications/subscriptions, FDW, schemas, extensions, tablespaces, databases, DROP/RENAME/SCHEMA/OWNER/DEPENDS,
  ALTER SYSTEM.
- **M8**: utility statements (transactions, SET/RESET/SHOW, COPY, EXPLAIN, VACUUM/ANALYZE/CLUSTER/REINDEX/REPACK,
  LOCK, TRUNCATE, PREPARE/EXECUTE, cursors, LISTEN/NOTIFY, CALL, CHECKPOINT, DISCARD, LOAD, REFRESH, OWNED, WAIT FOR).
  - All RawParseModes become public, including the PL/pgSQL modes and `typeStringToTypeName`.
- **M9**: the full-corpus campaign to 100% on every gate and stratum (empty `known-diffs.tsv`); recovery polish; perf
  tuning; the script API, including the exact psql-19 emulator gated against the capture.
  - Docs: README (with published benchmarks and allocation numbers), API docs, and `samples/` for the v1 use cases.
  - `docs/design/v2-editable-tree.md` is updated with the measured v1 baseline.
  - Before that the library is tried in a browser (WebAssembly), and the user decides whether that is supported (U, 2026-12-25).
  - **Core v1 (19.x) and Abstractions 1.0 ship here.**
- **M10a (later), PL host**:
  - sites, the Utility checks, `EmbeddedCodeModel`, and the built-in `sql`/`c`/`internal` languages;
  - presentation (the `function_parse_error_transpose` port) and the libpq replay client;
  - the conformance kit, and the `PlPythonLite` sample, which validates the contract with a non-PostgreSQL lexer.
- **M10b (later), PL/pgSQL plugin** (`Pg.Syntax.PlPgSql`, a port of `pl_gram.y`/`pl_scanner.c`):
  - Its oracle is the test-only `plpgsql_oracle` build plus `plpgsql_validator`/the inline handler.
  - It ships with Abstractions 1.1, which drops `[Experimental]`.
  - Later still: the dynamic loader package; PL/Python, PL/Perl and PL/Tcl providers; a plugin author's guide.
- **M11 (later)**: psql meta-commands: the `psqlscanslash.l` argument lexer (OT_* modes), the `command.c` argument
  grammars for ~80 commands, `\if` blocks and variable placeholders.
  - The results form a separate model over the v1 `PsqlMetaCommandSyntax` nodes (like `EmbeddedCodeModel`), because
    no new syntax nodes may ship within a major.

## Grammar spec results (workflow `gram19-rd-spec`: 30 agents, all 743 nonterminals covered)
- **Totals**: 15 chunk specs with about 380 decision procedures, 74 precedence entries, 134 in-chunk action checks
  and 450 tests (+150 reviewer tests).
  - The precedence count differs from gram.y's 59 live `%prec` uses, and the action checks are counted per
    production (gram.y has 94 check sites). Both are reconciled in `docs/grammar-spec/reconciliation.md`.
  - Reviewers re-checked everything against a bison 3.8.2 simulation of the REL_19 tables, and no expected test
    outcome was wrong in that simulation.
  - The simulation used a simplified lexer and approximate positions, so M0 re-records everything on the real
    oracle.
- **22 procedures refuted, with corrected procedures**, and 6 cross-chunk action checks added (both applied when the
  spec is written to `docs/`). Lessons that apply everywhere:
  - **Bare-label absorption**: in a target list, keywords become aliases. `SELECT 1 SELECT 2` errors at `2`, and
    `SELECT 1 IN (1) in` is accepted. The alias rule applies only after constructs that end in an operand at the
    keyword's level.
  - **Trust Bison's actual decisions, not intuition**: b_expr consumes `=` and errors at `ANY`, not before it.
    `position('a' IS NULL IN 'b')` errors at NULL. `substring(a LIKE b SIMILAR …)` hits the %nonassoc error at SIMILAR.
  - **Dispatch details**:
    - `CREATE UNLOGGED MATERIALIZED VIEW`; OR REPLACE combined with OptTemp; CREATE SCHEMA element prefixes.
    - `SET SESSION <set_rest>`.
    - `+`/`-` alone as a def_arg.
    - DOUBLE is a type only before PRECISION.
    - In type contexts, a col_name keyword must start its own type production (`SELECT 1::foo[]` is fine,
      `1::between.x` fails).
    - `FROM current_schema()` is accepted; `FROM xmlattributes(1)` fails.
  - **Bison's read horizon bounds decisions**: no decision may depend on a token Bison has not read. Peeking itself is
    harmless, since lexing is eager and raises are keyed by RaiseIndex. Examples: func_alias_clause consults t2 only
    when t1 is a ColId; check_indirection after `FOR READ ONLY` reports at ONLY.
  - **Merged-state lookahead sets**: `DROP AGGREGATE a(OUT foo` → "syntax error at end of input", not the aggr_arg
    check.

## Decision log (U = user, R = adversarial review, P = Claude's proposal, not yet confirmed)
| Decision | Source |
|---|---|
| Hand-written recursive descent, idiomatic C#; no generated tables or bison emulation | U |
| Full-fidelity typed tree; Roslyn-style recovery whose first error equals PostgreSQL's | U |
| Target PostgreSQL 19 (REL_19_STABLE); PL/pgSQL later, as the first PL plugin; then psql meta-commands | U |
| Pluggable procedural languages via separate assemblies | U |
| v1 tree: source-backed, read-only, no per-token allocations; editable tree documented as potential v2 | U |
| Linear time, no stack overflow, no exception escapes (except `OperationCanceledException` on cancellation) | U |
| Benchmarks with allocations; clear boundaries and docs if two APIs ever exist (now part of the v2 doc) | U |
| Pin REL_19 commit `4a80214…`; per-milestone drift check; re-pin to `REL_19_0` | R (final review) |
| Re-pin to `REL_19_0` (`5c839a2…`) on 2026-12-03, before the recordings | U |
| Node classes with closed category bases; partial-property declarations plus a source generator | P (initial design) |
| `SyntaxNodeOrToken` as a C# 15 custom `[Union]` with non-boxing `TryGetValue` | P (initial design) |
| `SyntaxToken.Value` as a `TokenValue` union (int / numeric text / string / bit string) | P, confirmed by the user (U, 2026-12-24) |
| Append-only SyntaxKind manifest with explicit values | R (tree review) |
| PostgreSQL-time diagnostic ordering keys; Diagnostic fields; no-position as a first-class value | R (lexer/tree reviews) |
| Exact YYMAXDEPTH reproduction via stack-depth accounting; iterative exprLocation; %nonassoc errors reported at detection | R (critique, tree review) |
| v2-readiness constraints (no storage exposed in the public API) | P (new, follows from the v1/v2 decision) |
| Separate `Pg.Syntax.Abstractions` (SemVer 1.x, stable + experimental tiers, storage-free kernel) | P/R (pl-plugin design + review) |
| PL host is opt-in and post-parse; CreateFunction-level Utility checks and server-position transposition in M10a | P/R (pl-plugin design + review) |
| PL host work moved off the core v1 critical path (M10a/M10b) | R (pl-plugin review) |
| Contextual-keyword model (`Kind == IdentifierToken` in name slots, `LexicalKind`) plus NameCategory slot metadata | P (v2 design, adopted for v1 API stability) |
| Text layer: CRLF/CR/LF only; UTF-16 positions with UTF-8/UTF-32 conversions | P (v2 design) |
| No library recursion over trees; `EquivalenceMode` | P/R (v2 design + reviews) |
| Package major tied to PG major, with closed categories frozen per major; `Pg.Syntax.Abstractions` has its own 1.x | P/R, confirmed by the user (U, 2026-12-24) |
| The types of the tree are in the namespace `Pg.Syntax` | U (2026-12-24) |
| No `Diagnostic.Expected` for now; embedded languages have trees of their own; recovery knows no other SQL dialects; the API review begins with a guide | U (2026-12-24) |
| M2 spike first (expressions, parens, minimal SELECT) with a stop-and-ask exit; capture build as the M0 corpus source | R (final review) |
| PostgreSQL License; copyright held by the user | U |
| `git init` in M0 (branch `main`, `refs/` ignored); GitHub + GitHub Actions; no self-hosted runner: the oracle tier and the throughput gate are run by hand (2026-12-04; a runner was planned from 2026-10-02 until then) | U |
| Neutral name **Pg.Syntax** (packages `Pg.Syntax`, `.Abstractions`, `.PlPgSql`; trademark policy) | U |
| Cancellation throws `OperationCanceledException`, the only exception that may escape | U |
| First step: persist the plan and all planning knowledge in the repository and commit it, before any implementation | U |
| Huge inputs: a 512 MiB literal fails as in PostgreSQL; queries of 1 GiB or more are outside the input domain | U |
| "No exception escapes" covers all SQL text and tree navigation; API misuse throws the standard argument exceptions. Two limits (U, 2026-12-25): `OutOfMemoryException` if there is not even memory for the tree that reports it, and `InsufficientExecutionStackException` from a recursive walker that may not or cannot start a thread | U |
| PL non-goals: no code execution, I/O or live-catalog access by default; no semantic analysis beyond validators; no provider sandboxing | U |
| Oracle: pg_dump only; fuzz mutants committed in full, campaigns as seeds; checks that need `refs/` run in the oracle tier | U |
| Diagnostic severities stay Error/Warning/Notice | U |
| Whether the PL conformance kit ships for third-party authors: decided at M10b | U (deferral) |

## Porting hazards (summary; procedures in `docs/grammar-spec`)
- **Precedence**: a rule without `%prec` takes its last terminal's precedence.
  `@ a + b` is `@ (a+b)`; `-2 ^ 2` is `(-2)^2`; `x = y = ANY(z)` fails at the second `=`.
- **Parentheses**: select_with_parens / `(a_expr)` / implicit row / `row OVERLAPS row` / joined_table / aliased
  subquery, plus IN, `ANY((SELECT…))`, JSON_ARRAY, insert_rest, EXPLAIN options, and `(values)` vs `(VALUES (1))`.
- **Name-led constructs**: columnref, `func(`, `func 'lit'`, `func(args) 'lit'`, ConstTypename/ConstInterval,
  `JSON(`, FROM function/ROWS FROM/xmltable/json_table, index_elem, named arguments, func_arg, `%TYPE`, old aggregate
  syntax.
- **Keyword vs name**: bare aliases, window names, UNBOUNDED, CUBE/ROLLUP, `UPDATE t set set…`, NESTED, IS JSON,
  FETCH FIRST, IF EXISTS, TEMP/LOCAL/GLOBAL, SET variants, CREATE USER MAPPING, OPERATOR CLASS/FAMILY, ADD EXCLUDE,
  COMMENT ON DOMAIN, `WITH time AS` (a syntax error).
- **Statement splits**: GRANT/REVOKE roles vs privileges; CREATE TABLE vs AS vs AS EXECUTE; WITH-prefixed DML; MERGE
  NOT MATCHED BY; RETURNS forms; ALTER prefixes; special-function argument forms.
- **Timing**: default reductions run checks before syntax errors, e.g. `SELECT 1 FETCH FIRST ROW WITH TIES x` reports
  the WITH TIES error. `CREATE TRIGGER … INSERT OR INSERT ON` errors at the second INSERT, but `UPDATE OR UPDATE ON`
  errors at ON.
- **Positions**: `str_udeescape` positions come from the decoded value (`U&'''\0000'` → 12). End-of-input errors
  point after trailing comments. Truncation is byte-based (32×'ä' becomes 31×'ä').
