# pl-plugin-design / adversarial-review

> Verbatim rendering of agent `ad473074b0045e86f` (phase: Review) from workflow run `wf_0fa7196a-8da`.
> Raw result: [`04-adversarial-review.json`](04-adversarial-review.json). Review fixes from later agents are NOT applied here.

### verdict

Adopt Design B only after these fixes: 1 critical, 7 major and 14 minor defects. The PostgreSQL facts it relies on check out against origin/REL_19_STABLE (4a80214270a): the counts (22/85/499 keywords, 114 pg_type rows, 4 composite), the cited gram.y, functioncmds.c, pg_proc.c, pl_*.c, scan.l and pg_dump lines, validator gating, function_parse_error_transpose and match_prosrc_*, INTO blanking by byte count, and the PL/Python, PL/Perl and PL/Tcl wrappers.

The blocking problems are not factual errors:
- The kernel publishes token storage, against the plan's v2-readiness rule.
- The pre-validator check list misses the parameter, OUT/result-type, ProcedureCreate and SET-item steps, so its first-error claim is false.
- The position model cannot express first-call or execution-time positions.
- The stability tiers, contract-version gate, large-stack threading and milestone placement contradict each other or the plan.

The revised plan section below applies every critical and major fix.

### defects (22)

#### defects [1]

**severity**: critical

**issue**:

§5 puts the kernel's token storage into the versioned public contract. TokenData and TokenTable (with a builder for providers) are public types in Abstractions. LanguageSyntaxFacts.Classify(in TokenData) is a public abstract member. The first/last token indices are fields of the public LanguageSyntaxNode base, and the core and PL/pgSQL (other assemblies, no IVT) must set them, so they can only be public or protected. This breaks the plan's user-confirmed v2-readiness rule: 'The public API never exposes the storage: no token indices, no TokenData, no handles, no arena or table types' and 'The PL plugin contract exposes embedded trees and source maps, never token storage'. It also freezes v1's storage layout into a SemVer-1.x assembly meant to outlive PostgreSQL majors. Classifying from TokenData alone is also wrong for SQL: an unreserved keyword used as a name (SELECT name FROM t) needs its parent.

**fix**:

Make the kernel storage-free. LanguageSyntaxTree/Node expose abstract navigation (Parent, RawKind, Span, children, FindToken). LanguageSyntaxToken is an opaque struct whose handle is private and whose members dispatch through its owning tree. The core implements the kernel with sealed covariant overrides (public sealed override SyntaxNode? Parent), so typed access stays non-virtual. The generator emits each language's TokenData, token table and indices as internal types in that language's own assembly. Replace Classify(in TokenData) with Classify(LanguageSyntaxToken). The embedded tree constructor takes EmbeddedSource, not the whole context. Add an architecture test: no storage type or token index in any public member, and opaque handles only in the experimental implementer tier.

#### defects [2]

**severity**: major

**issue**:

The Utility table omits catalog-free checks that CreateFunction and ProcedureCreate run before the validator. So the claim 'the first Utility error is PostgreSQL's first error unless a catalog step fails first' is false.
(a) interpret_function_parameter_list (functioncmds.c:198-487) runs before U6. Per parameter, at the parameter's @1, all 42P13: functions/procedures cannot accept set arguments; VARIADIC parameter must be the last input parameter (procedures: the last parameter); parameter name used more than once (with the IN/OUT pairing rules); only input parameters can have default values; input parameters after one with a default value must also have defaults; procedure OUT parameters cannot appear after one with a default value.
(b) 'function result type must be %s because of OUT parameters' (1217).
(c) ProcedureCreate (pg_proc.c:156-262): more than 100 arguments (54023), plus 'cannot determine result data type' and 'unsafe use of pseudo-type internal' for the result and OUT parameters. The built-in pg_catalog snapshot can decide these.
(d) update_proconfig_value (functioncmds.c:847) validates every SET item against the server's GUC table after the option loop and before COST, whatever check_function_bodies is.
(e) COST and ROWS are stored as float4 before the <= 0 test (850/858), so COST 1e-50 fails.
Example: for CREATE FUNCTION f(a int, a int) LANGUAGE plpgsql AS $$...$$, PostgreSQL reports the duplicate parameter name at the second parameter; the design predicts U6 or a body error.

**fix**:

Add (a)-(c) in server order with server positions (the FunctionParameter's @1), using the built-in snapshot for the type-identity checks. Insert (d) at its exact place as an explicit unmodeled GUC step, excluded from gates. Compare COST/ROWS as float4. Reword the claim to '...unless a catalog or GUC step fails first' and add utility-order replay vectors for each parameter check.

#### defects [3]

**severity**: major

**issue**:

PostgresPosition(Kind None|Statement|Body) and 'FirstCall and Execution diagnostics stay internal' do not match what the server sends. (a) Core-lexer errors inside a body use scanner_errposition, which sets errposition (scan.l:1115-1125): a cursor position relative to the body. plpgsql_compile_error_callback transposes only when proc_source is set (pl_comp.c:212, 894-901). So at FirstCall the client receives P = a body-relative character offset with no internal query, shown against SELECT f(). (b) Execution-phase fragment syntax errors go through _SPI_error_callback (spi.c:2961). It turns errposition into internalerrposition with the internal query = the fragment text, not the body. Unpositioned ones get a 'SQL statement / PL/pgSQL expression / PL/pgSQL assignment' context line. Neither case is representable, and because PostgresPosition sits in the stable diagnostics surface, adding them later would be breaking.

**fix**:

Use PostgresPosition(Kind None|Cursor|Internal, Position, Base Statement|Body|Fragment) and record what the server raised:
- Utility errors: Cursor/Statement.
- raw_parser or core-lexer errors in a body: Cursor/Body.
- PL grammar errors and checked fragments: Internal/Body.
- Execution-time fragments: Internal/Fragment, with the server-identical fragment text as the internal query.
Present runs the transposition port only for Validation/InlineCompilation positions with Base Body, and otherwise emits the fields as raised, plus the SPI context. Add first-call and execution cases to the replay oracle.

#### defects [4]

**severity**: major

**issue**:

Stability and release timing contradict each other. §17 marks 'the whole contract' [Experimental(PGPL001)] until M10 and ships Abstractions 1.0 only at M10. That covers all of Abstractions: Text, Diagnostics and the kernel that SyntaxTree/SyntaxNode derive from and Diagnostic uses. Meanwhile §19 freezes the kernel at M2, and core v1 (end of M9) depends on Abstractions. Ordinary core users touching inherited kernel members or Diagnostic would hit PGPL001 (an error by default), and core v1 would ship on a pre-1.0 experimental dependency.

**fix**:

Use two tiers in one assembly. The stable tier is Text, SourceMap, Diagnostics and the storage-free kernel's consumer API: frozen at M2 and released as Abstractions 1.0 with core v1 (M9). The implementer tier is Languages/: provider contract, services, registry and host-runtime types. It stays [Experimental(PGPL001)] until PL/pgSQL and PlPythonLite pass the kit, and Abstractions 1.1 removes the attribute, which is additive.

#### defects [5]

**severity**: major

**issue**:

The contract-version gate breaks normal NuGet upgrades. EmbeddedContract.Major/Minor are consts, so the value registration compares against is baked into the core when the core is compiled. Example: a provider built against Abstractions 1.3 in an app whose core 19.0 was compiled against 1.0 is rejected as 'newer contract minor than the host's'. Yet NuGet unified the runtime to 1.3 and every member the provider uses exists. Conversely, nothing checks the core major for providers that reference the core: PL/pgSQL 19.x under core 20.x passes the Abstractions check and later fails with MissingMethod or TypeLoad exceptions.

**fix**:

Compare the provider's build-time version with the runtime Abstractions version (a non-const property), and reject only a different major. Probe host features through GetService or capability queries, never by version number. Providers that reference the core declare a [19.0, 20.0) dependency, and registration checks the running core's major against it.

#### defects [6]

**severity**: major

**issue**:

Host services that PL/pgSQL and the built-ins need to reproduce the gated message and context fields are missing:
(a) format_type_be semantics: special SQL names (int4 -> integer), search_path visibility qualification and keyword-aware quoting. Used by 'SQL functions cannot return type %s' (pg_proc.c:895), 'PL/pgSQL functions cannot return type %s', the OUT-parameter result-type error and the polymorphic DETAIL.
(b) quote_identifier plus core keyword categories, which KeywordTable lacks.
(c) typeStringToTypeName's pts_error_callback CONTEXT 'invalid type name' on syntax errors (parse_type.c).
(d) UTF-8 byte offset and length helpers. PL/pgSQL locations, INTO blanking (pl_gram.y:3169), plpgsql_scanner_errposition and line lookup all work in bytes, while SourceText exposes only code points.
(e) No public way to get PostgresSyntaxServices or an EmbeddedParseContext outside the host, so the standalone PlPgSqlSyntaxTree.Parse and third-party unit tests cannot use public API. That breaks G3.

**fix**:

Add FormatType(CatalogType, typmod) and QuoteIdentifier with keyword categories to the services and catalog view. Make ParseTypeString return the CONTEXT line. Add SourceText.GetUtf8Offset/GetUtf8Length, counting lone surrogates as U+FFFD (3 bytes). Add public factories (PostgresSyntaxServices.Create(SessionSettings) and EmbeddedParseContext.CreateStandalone(...)), used by the kit and by standalone parsing.

#### defects [7]

**severity**: major

**issue**:

The milestones put PL-host work on the core-v1 critical path. M6 is already a large grammar milestone, and it also carries EmbeddedCodeModel, the Utility checks, three providers, presentation, the libpq replay client, the decode/utility/transposition oracles, and kit v1 with fault injection. None of this affects raw_parser equivalence, which is core v1's promise. Meanwhile PlPythonLite (M9) validates a contract that stays experimental until M10, and no benchmark baseline exists for the M1 'against the M1 baseline' gate.

**fix**:

In M6 keep only what the grammar and lexer own:
- function/DO node shapes, with an ordered option list that keeps duplicates and LANGUAGE/AS as SCONST tokens with UESCAPE trivia;
- StringConstantDecoder + SourceMap and the decode oracle.
M9 ships core v1 with Abstractions 1.0. A new M10a (PL host) takes sites, Utility checks, EmbeddedCodeModel, sql/c/internal, presentation with the replay client, the kit with fault injection, and PlPythonLite. M10b is PL/pgSQL, then Abstractions 1.1. The M1 lexer perf gate compares against a non-generic prototype.

#### defects [8]

**severity**: major

**issue**:

There are two large-stack mechanisms and no rule for how they interact. §10.2 reruns a provider on a 256 MB thread. The core parser, which the provider calls through Services.ParseSql, has its own large-stack fallback behind a cancellable semaphore (plan: C# stack safety). If both share a bounded pool, or a thread holding a slot waits for another, N concurrent deep bodies deadlock. A hang is the worst failure for a library meant to be extremely stable. Separately, the context's single mutable StackGuard ('one recursion budget across nesting levels') contradicts the immutable, thread-safe context. Nested levels are evaluated lazily on other stacks, so the shared count is meaningless, and it races if a provider parses fragments in parallel.

**fix**:

Use one large-stack executor shared by host and core. A call already on a large-stack thread runs inline, and no thread waits for a slot while holding one. Recursion guards are created per Parse call and used by a single thread. MaxNestingDepth alone bounds depth across levels. Add a fault-injection test with N concurrent deep bodies and a slot limit below N.

#### defects [9]

**severity**: minor

**issue**:

§1.3 gives plpgsql_sql_error_callback's result as chars(body[..start]) + errpos - 1. plpgsql_scanner_errposition already adds 1 (pl_scanner.c:511-512), so the internal position is chars(start) + errpos. §14 states it correctly, so the spec contradicts itself.

**fix**: Correct §1.3 and add an oracle vector with a multi-byte prefix.

#### defects [10]

**severity**: minor

**issue**:

§1.2 says only that PL/Perl compiles when check_function_bodies is on. Its validator also always runs the pseudo-type checks ('PL/Perl functions cannot return type %s' / 'cannot accept type %s') before that gate (plperl.c:2020-2076), whereas PL/Python returns at once.

**fix**: Record per language which validator checks run unconditionally (Validation phase).

#### defects [11]

**severity**: minor

**issue**:

In validation mode PostgreSQL substitutes polymorphic types deterministically (funccache.c:364-416, pl_comp.c:395-416): anyelement, anynonarray, anyenum and anycompatible become int4; the array kinds int4[]; the ranges int4range; the multiranges int4multirange. Such parameters are scalar VARs at CREATE time, so p.f := 1 is rejected. The design treats them as unknown, optimistic kinds.

**fix**: Model the substitution in the PL/pgSQL provider's Validation phase. Only FirstCall stays catalog- and call-dependent.

#### defects [12]

**severity**: minor

**issue**:

§7.4 tracks backslash_quote, and the decoder re-runs the lexer's literal routines. backslash_quote never changes a decoded value: it only decides whether a backslash-quote escape is a lexer error, and that error belongs to the RawParser layer of the tree that was lexed. Re-deciding it in the model can contradict the tree and the decode == ValueText invariant.

**fix**:

The decoder uses the tree's own lexer settings and never consults tracked GUCs. Tracking backslash_quote per segment belongs to SqlScript lexing.

#### defects [13]

**severity**: minor

**issue**:

§7.2 resolves explicit registrations before catalog rows. With an authoritative catalog, a provider registered for a language the database lacks would still resolve instead of raising 42704. Also, the 42704 hint follows extension_file_exists (a control file on the server), not an installed extension.

**fix**:

When the catalog is authoritative, the pg_language rows alone decide existence and validator/inline presence. Registrations only supply providers, by handler or by name. Derive the hint from the descriptor's ExtensionNames and document it as an approximation.

#### defects [14]

**severity**: minor

**issue**:

Location is a C# 15 closed class in a SemVer-1.x assembly. A later location kind (a pg_proc row, a psql include file) would break every exhaustive consumer switch, which makes it a 2.0 change.

**fix**: Make Location an open abstract class with a LocationKind enum, and document that consumers must handle unknown kinds.

#### defects [15]

**severity**: minor

**issue**:

The node generator ships as an analyzer inside the Abstractions package. It therefore flows transitively into every core consumer's compilation, adding load cost and a CS8032 risk with older compilers. The generated public AddReferencedLanguages() in each referencing project can also collide across projects.

**fix**: Ship the generator as a separate development-only package. Make registration generation opt-in and emit it as internal.

#### defects [16]

**severity**: minor

**issue**:

Site edge cases are mis-specified:
- DO LANGUAGE x without a string is counted as a site, but Body is non-nullable; it only gets D2.
- CREATE FUNCTION/DO nested in BEGIN ATOMIC is unreachable, because the host fails with U10 (0A000) first, yet §10.1 gives it phases 'as above'.
- Sites inside SQL regions are validated only when the outer routine runs.

**fix**:

A site requires a body string. Mark BEGIN ATOMIC-nested sites Unreachable. Give region-nested sites the outer routine's Execution phase.

#### defects [17]

**severity**: minor

**issue**:

Zero-copy $$ windows can contain lone surrogates, which the core lexer treats as U+FFFD. The window, the token's ValueText and the 'prosrc exactly' claim then disagree.

**fix**: Materialize the body text (same length) when the span contains a lone surrogate, and cover it in the decode oracle.

#### defects [18]

**severity**: minor

**issue**:

Kernel base types in another assembly cannot be inlined across the ReadyToRun version bubble. Every core user pays this at startup and in tier-0 code.

**fix**:

With the storage-free kernel the base constructor is trivial. Include Abstractions in the R2R version bubble or composite image, and run the M2 perf gate under JIT, R2R and NativeAOT.

#### defects [19]

**severity**: minor

**issue**:

DiagnosticSeverity.Info is defined as library-only, but the name collides with PostgreSQL's INFO elevel, which a provider may later need to report.

**fix**: Rename it (e.g. Suggestion) and reserve Info for PostgreSQL's INFO.

#### defects [20]

**severity**: minor

**issue**:

U1 omits the three-part-name check 'cross-database references are not implemented' (0A000, which needs the current database name). The PL/pgSQL plan also omits that EXCEPTION WHEN names and RAISE SQLSTATEs are checked at compile time against plerrcodes.h (pl_comp.c:66, 2140-2212).

**fix**:

List the cross-database check as not modeled. Generate the PL/pgSQL condition table from a vendored errcodes.txt, with a byte-identity test.

#### defects [21]

**severity**: minor

**issue**:

A body tree returned by the sql provider is a core SyntaxTree whose Diagnostics carry Layer RawParser for the body text, while §11 defines RawParser as raw_parser for the host text. Consumers that group diagnostics by layer would mix host and body errors.

**fix**:

Define RawParser as raw_parser for the owning tree's text, and have EmbeddedCode always re-layer provider output as Embedded.

#### defects [22]

**severity**: minor

**issue**:

§6 makes every Sconst a StringConstantSyntax node. Sconst also feeds AexprConst and dozens of DDL slots, so every core user pays an extra node per string literal even with no plugin in use. The UESCAPE clause is already structured trivia on the token.

**fix**:

Keep SCONST tokens in the tree (AsOptionSyntax.Body and LanguageOptionSyntax.Name are tokens), and let the decoder work from the token.


### revisedPlanText

### Pluggable procedural languages (spec: `docs/design/pl-plugins.md`; replaces the preliminary section)
- **PostgreSQL's own seam**: `raw_parser` sees routine bodies only as `Sconst` (`CREATE FUNCTION/PROCEDURE … AS`, `DO`);
  validators and inline handlers parse them later. Nothing reaches the lexer or parser, `ParseOptions` has no languages,
  `SyntaxTree.Diagnostics` stays exactly raw_parser, and nothing runs or costs anything without an opt-in model.
- **Abstractions** (`PostgreSQL.Parser.Abstractions`, SemVer 1.x, independent of PG majors, package-validated), two tiers:
  *stable* (frozen at M2; 1.0 ships with core v1): text, `SourceMap`, layered `Diagnostic`/`Location`/`PostgresPosition`,
  and a **storage-free** kernel (`LanguageSyntaxTree/Node/Token`: abstract navigation, opaque tokens). No `TokenData`,
  token table or token index appears in any public member (plan's v2-readiness rule; architecture test). *Implementer*
  (`Languages/`: contract, services, registry, host types) is `[Experimental("PGPL001")]` until M10b. The core keeps
  `SyntaxTree`/`SyntaxNode`/`SyntaxToken`/`SyntaxKind` (closed; sealed covariant overrides keep typed access non-virtual).
  Each language's token storage is generated `internal` in its own assembly (generator: separate dev-only package).
- **Contract**: abstract `ProceduralLanguageProvider { Descriptor; Parse(EmbeddedParseContext) → EmbeddedParseResult }`;
  descriptor = `pg_language` names (+trusted), handlers, validator/inline presence, body form, fidelity, consumed GUCs;
  result = optional `IEmbeddedSyntax`, body-relative diagnostics in server order, `EmbeddedRegion`s (nested SQL + mode).
  The build-time contract version is checked against the *runtime* Abstractions version (only another major is rejected;
  features are probed via `GetService`); providers referencing the core pin `[19.0, 20.0)` and the core major is checked.
- **Host services** (`PostgresSyntaxServices`, core-implemented, bound to effective settings; public factories for services
  and standalone contexts): `core_yylex` over any `KeywordTable` (`N''` consults the active table) with per-token deferred
  lexer diagnostics; `ParseSql` in every RawParseMode over windows; `typeStringToTypeName` incl. its CONTEXT; identifier
  normalization; `quote_identifier` + keyword categories; `format_type_be`; literal decoding; UTF-8 offset/length helpers;
  `ICatalogView` (pg_catalog snapshot generated from the oracle, plus an optional user view).
- **Host runtime** (core, opt-in): `EmbeddedCodeModel.Create(tree | script, registry, options)` finds sites lazily
  (statements, BEGIN ATOMIC bodies, SQL regions), decodes lazily, caches `GetCode` single-flight (caller-cancelled runs are
  not cached) and isolates providers (exceptions, timeouts, invalid output → Provider diagnostics). Large-stack retries use
  the core's shared re-entrant executor (never waits for a slot while on one); recursion guards are per call.
- **Resolution = server rules**: first LANGUAGE item; identifiers normalized, `Sconst` verbatim; ordinal, case-sensitive;
  DO → `plpgsql`, SQL-standard body → `sql`. Immutable explicit registry; with authoritative `pg_language` rows, the rows
  alone decide existence and validator/inline presence (handler → provider), and only then is 42704 reported.
- **Utility checks** (server order, SQLSTATEs, positions; catalog and GUC steps assumed to succeed, excluded from gates):
  name parts; option loop (conflicting 42601 / procedure attribute 42P13, at the item); [SET-item GUC validation];
  COST/ROWS > 0 as float4; PARALLEL; missing language; per parameter, at the parameter: SETOF argument, VARIADIC not last,
  duplicate name (IN/OUT pairing), default on a non-input, missing default after one, procedure OUT after a default;
  result type "must be %s because of OUT parameters" / "must be specified"; missing/duplicate body; SQL body vs language;
  polymorphic args with an unquoted body; utility statement in BEGIN ATOMIC (nested sites there are unreachable); extra
  AS item; ROWS without a set result; > 100 input args; polymorphic/`internal` result. DO: conflict, no code, no inline.
- **Layers, phases, positions**: layer (RawParser | Utility | Embedded | Advisory | Provider) × phase (Validation |
  InlineCompilation | FirstCall | Execution). `PostgresPosition(Kind None|Cursor|Internal, Position, Base Statement|Body|
  Fragment)` records what the server raises: Utility → Cursor/Statement; raw_parser or core-lexer errors in a body →
  Cursor/Body (untransposed at FirstCall); PL grammar and checked fragments → Internal/Body; execution-time fragments →
  Internal/Fragment (+ SPI context). `Present(diagnostic, clientQueryText)` ports `function_parse_error_transpose` bug
  for bug for Validation/InlineCompilation Body positions and otherwise emits the fields as raised. GUCs: options →
  tracked script SET/RESET → overrides → routine SET items only if `check_function_bodies` is on (ProcedureCreate); off
  (pg_dump) → body diagnostics are FirstCall, computed but outside the default scope. Exact composable `SourceMap`
  (Verbatim | Escape | Gap | Synthetic | Replaced) built by the lexer's literal routines over a struct sink; `$$` bodies
  are zero-copy windows unless they hold a lone surrogate; decoding never consults `backslash_quote`.
- **Built-ins** (same contract): `sql` (pseudo-type checks, `pg_parse_query` = DEFAULT, transposition), `c` (file + symbol),
  `internal` (name check ignoring `check_function_bodies`). **PL/pgSQL = first plugin** (public API only): `pl_scanner.c`/
  `pl_gram.y` port over the host lexer; namespace from `RoutineSignature` + trigger kind; validation-mode polymorphic →
  int4 family; VAR vs REC via the catalog view; fragments checked when `check_sql_expr` would run, in its mode, with
  server-identical text (INTO → UTF-8-byte-count spaces) at `chars(start) + errpos`; errcodes from vendored `errcodes.txt`.
- **Other PLs**: separate assemblies; wrappers via `ComposedSourceBuilder` (PL/Python `def …():\n\t`, one-line PL/Perl
  `sub { }` with always-on pseudo-type checks, PL/Tcl `proc`, no validator/inline). Oracle-like PLs with string bodies fit;
  grammar dialects (Oracle `IS BEGIN … END` DDL) are out of scope. **AOT**: explicit registration (`registry.AddPlPgSql()`),
  no reflection; `[assembly: ProceduralLanguageProvider]` feeds opt-in generated registration and a non-AOT loader.
- **Verification**: decode oracle (`prosrc` bytes per literal form); libpq replay client (all PG_DIAG fields) for utility
  order incl. parameter checks, transposition, first-call/execution positions; test-only `plpgsql_oracle` build (token
  dump, rule trace, compile-only entries); kit + fault injection incl. large-stack re-entrancy; core benchmarks identical
  with and without a model under JIT, R2R and NativeAOT.
- **Milestones**: **M0** Abstractions skeleton (storage-free kernel), cross-assembly `closed`/covariant smoke test,
  architecture tests · **M1** keyword-table lexer (perf gate vs a non-generic prototype), sink-generic literal routines,
  PL/pgSQL reserved-list token oracle · **M2** stable tier frozen with the tree API · **M6** function/DO node shapes
  (ordered options keep duplicates; LANGUAGE/AS stay SCONST tokens), `StringConstantDecoder` + `SourceMap`, decode
  oracle · **M8** all RawParseModes + `typeStringToTypeName` public · **M9** core v1 + Abstractions 1.0 · **M10a** PL
  host: sites, Utility checks, `EmbeddedCodeModel`, sql/c/internal, presentation + replay client, kit, PlPythonLite ·
  **M10b** PL/pgSQL + oracles → Abstractions 1.1 (drops `[Experimental]`) · **later** loader, PL/Python/Perl/Tcl, guide.
- **Layout**: `src/PostgreSQL.Parser.Abstractions/` (Text/ Diagnostics/ Syntax/ Languages/), core `Embedded/`,
  `src/PostgreSQL.Parser.Generators/` (dev-only), `src/PostgreSQL.Parser.Testing/`, `samples/PlPythonLite/`, `tools/oracle/`.
