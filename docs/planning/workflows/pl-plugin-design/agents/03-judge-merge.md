# pl-plugin-design / judge+merge

> Verbatim rendering of agent `a546ef84d7681d475` (phase: Synthesize) from workflow run `wf_0fa7196a-8da`.
> Raw result: [`03-judge-merge.json`](03-judge-merge.json). Review fixes from later agents are NOT applied here.

**winner**: Design B (runtime-first)

### rationale

Design B wins: on the facts, B is accurate where A is wrong, and B fits the plan better. I re-checked every contested fact against origin/REL_19_STABLE (4a80214270a); the wording below reflects that.

**Why B wins:**
- **Correctness and compatibility.** B follows the server's real control flow:
  - Five diagnostic layers (RawParser, Utility, Embedded, Advisory, Provider) plus phases (Validation, InlineCompilation, FirstCall, Execution).
  - `check_function_bodies` handled as the server does: `ProcedureCreate` applies a routine's SET items only when it is on, and pg_dump writes `SET check_function_bodies = false`.
  - No validation of a statement that has raw_parser errors.
  - A bug-for-bug port of `function_parse_error_transpose` (unique match, no continuation segments, only `\\` and `\'` survive).
  - A more complete utility table.
- **B's facts check out where A's do not:**
  - PL/pgSQL has 85 unreserved keywords; A says 86.
  - The procedure-attribute error covers every common option, not only WINDOW.
  - B's PL/Perl and PL/Tcl wrapper shapes are right.
- **Zero cost by construction.** In B, `SyntaxTree` and `ParseOptions` know nothing about languages, and sites are found by a lazy walk. A records sites inside the parser, keeps the registry in `ParseOptions`, and hangs caches off the immutable tree.
- **Implementability and fit with the plan:**
  - B keeps the plan's `TokenData` unchanged; A drops `Aux`.
  - B decodes bodies by running the lexer's own literal routines over a struct sink. That is one implementation, and the lexer's no-op sink costs nothing.
  - B specifies isolation, output validation and single-flight caching that is safe under cancellation.
  - B names concrete oracles: a `prosrc` decode oracle, a libpq replay client, and a test-only `plpgsql_oracle` build.
- **Extensibility.** `IEmbeddedSyntax` lets third parties wrap parsers they already have, and `ComposedSourceBuilder` models each PL's wrapper exactly.

**What I merged in from A** (better API and ecosystem design):
- **A separately versioned Abstractions assembly.** The core's closed hierarchies make every PostgreSQL major a breaking core release, so the plugin contract must not share the core's version.
- **The core keeps its names.** The language-neutral kernel is named `LanguageSyntaxTree/Node/Token`, so the core keeps `SyntaxTree`, `SyntaxNode` and `SyntaxToken`. This avoids B's `SqlSyntaxTree` rename and `Kind` as an extension property.
- **An authoritative registry** fed by `pg_language` rows, with handler-to-provider mapping. 42704 is reported only when the registry is authoritative.
- **A built-in type catalog** for PL/pgSQL's VAR-vs-REC decisions. A's insight is verified: `plpgsql_ns_lookup` never qualifies a scalar.
- **Deep navigation and an open classification set.**
- **`[Experimental]` gating** until a sample whose lexer is not PostgreSQL's (PlPythonLite) passes the conformance kit.
- **An optional dynamic-loader package.**
- **SQL fragment text identical to the server's** (INTO blanked by its UTF-8 byte count), so server positions follow mechanically.

**Corrections applied to both designs:**
- kwlist.h has 499 keywords; both said 500.
- Both missed these checks:
  - COST, ROWS and PARALLEL values;
  - ROWS on a function that does not return a set;
  - "function result type must be specified";
  - polymorphic arguments with an unquoted body;
  - 0A000 for utility statements inside BEGIN ATOMIC;
  - the `internal` and `c` validators, which run even when `check_function_bodies` is off;
  - the pseudo-type checks the sql and plpgsql validators run before the body.
- A's type catalog cannot be built from pg_type.dat, which has 114 rows and only 4 catalog rowtypes. It must be generated from the oracle's freshly initialized `pg_catalog`.

### mergedDesign

# Pluggable procedural languages: merged design (`docs/design/pl-plugins.md`)

**Base: Design B (runtime-first).** Merged in from Design A (API-first):
- a separately versioned `PostgreSQL.Parser.Abstractions` assembly;
- a language-neutral syntax kernel that keeps the core's names;
- an authoritative registry fed by `pg_language` rows;
- a built-in type catalog;
- deep navigation and an open classification set;
- `[Experimental]` gating, validated by a sample whose lexer is not PostgreSQL's;
- an optional dynamic loader;
- SQL fragment text that is byte-identical to the server's.

Every fact below was re-verified in `origin/REL_19_STABLE` (4a80214270a). §1.7 lists the corrections to both input designs.

## 0. Answer in brief

Yes. PostgreSQL itself is pluggable at exactly this point, and this design copies its split:

1. **The core stays untouched and `raw_parser`-exact.**
   - `raw_parser()` never looks inside a routine body: `func_as` and `dostmt_opt_item` accept only `Sconst`.
   - No registry, callback or flag can reach the lexer or the parser, and `ParseOptions` carries no languages.
   - `SyntaxTree.Diagnostics` stays exactly raw_parser's, and nothing costs anything when no language is registered.
2. **An opt-in host mirrors the server path.** The host is `EmbeddedCodeModel` in the core. It follows `CreateFunction`, `ExecuteDoStmt` and `ProcedureCreate`, plus the validators and inline handlers:
   - it finds code sites, including nested ones;
   - it resolves language names exactly like the `pg_language` lookup;
   - it runs the checks that need no catalog;
   - it decodes each body with an exact map in both directions;
   - it calls the registered provider lazily, isolated, validated and cached.
3. **Providers are separate assemblies.** They build against a small contract, `PostgreSQL.Parser.Abstractions` 1.x, whose version is independent of the core's. They get the facilities `pl_scanner.c` and `pl_gram.y` use:
   - the core lexer with their own keyword table;
   - every `RawParseMode`;
   - `typeStringToTypeName`;
   - literal decoding;
   - a catalog view.
4. **Tools get one surface:**
   - a language-neutral syntax kernel, which the core tree also derives from;
   - layered diagnostics carrying both the exact position and the position PostgreSQL would print;
   - classification and navigation through every nesting level.
5. **Built-ins first, then PL/pgSQL.**
   - `sql`, `c` and `internal` are built-in providers on the same contract and land in M6. They prove the contract, the mapping and the transposition long before M10.
   - PL/pgSQL is provider #1. It lands in M10, in its own assembly, and uses only public API.
6. **Boundary.** A provider interprets bodies that arrive as string constants; it cannot change the outer grammar.
   - An Oracle-style PL/SQL registered as a language, with bodies in `AS $$…$$`, fits.
   - Unquoted Oracle DDL (`CREATE FUNCTION … IS BEGIN … END;`, packages) is a grammar dialect and out of scope.

## 1. Verified facts

### 1.1 Where code appears (gram.y)
- **`CreateFunctionStmt`** (8499) has four alternatives: `RETURNS func_return`, `RETURNS TABLE (…)`, no RETURNS, and PROCEDURE. All of them end in `opt_createfunc_opt_list opt_routine_body`.
- **`createfunc_opt_item`** (8938) is `AS func_as | LANGUAGE NonReservedWord_or_Sconst | TRANSFORM … | WINDOW | common_func_opt_item`.
  - Each item becomes `makeDefElem(…, @1)`, so its position is the item's first token.
  - Items may come in any order, and repeats parse.
- **`func_as`** (8961) is `Sconst | Sconst ',' Sconst`.
  - `Sconst: SCONST` (17751) includes `U&'…' [UESCAPE]` after base_yylex.
  - `B''`, `X''` and `N''` are not Sconst.
- **`opt_routine_body`** (8977) is `ReturnStmt | BEGIN_P ATOMIC routine_body_stmt_list END_P | ε`, with `routine_body_stmt: stmt | ReturnStmt` (9013).
  - So CREATE FUNCTION and DO can nest syntactically inside BEGIN ATOMIC.
  - CreateFunction rejects them with 0A000 (see §1.2), so PostgreSQL never validates such nested sites.
- **`DoStmt`** (9284) items are `Sconst | LANGUAGE NonReservedWord_or_Sconst`, in any order and repeatable. `@1` is the string, or the LANGUAGE keyword.
- **`NonReservedWord`** (17944) is `IDENT | unreserved_keyword | col_name_keyword | type_func_name_keyword`. A keyword yields its lowercase text, so `LANGUAGE SQL` gives "sql".
- **Places that take only names, never code:**
  - `CreatePLangStmt` (5180); a parameterless `CREATE LANGUAGE x` becomes a `CreateExtensionStmt`;
  - `CreateTransformStmt` (9383);
  - `TRANSFORM FOR TYPE`;
  - trigger and event-trigger `EXECUTE FUNCTION`;
  - access-method and FDW handlers.
  
  `schema_stmt` contains no functions, `RuleActionStmt` is DML/NOTIFY only, and ALTER FUNCTION takes only the common options.
- **Later site kinds.** Other Sconst mini-languages (COPY PROGRAM, conninfo, jsonpath) can become site kinds later, on the same machinery.

### 1.2 Server processing (functioncmds.c, define.c, pg_proc.c)
- **CreateFunction (1041)** runs these steps in order:
  1. creation namespace (catalog);
  2. `compute_function_attributes`;
  3. language default, or the missing-language error;
  4. `SearchSysCache1(LANGNAME)` lookup and privileges (catalog);
  5. leakproof/superuser check (catalog);
  6. transforms, parameters and return type (catalog);
  7. `interpret_AS_clause`;
  8. the ROWS check;
  9. `ProcedureCreate`, which calls the validator.
- **`compute_function_attributes` (744)** walks the items in order:
  - **AS, LANGUAGE, TRANSFORM** repeated: `errorConflictingDefElem`, 42601 "conflicting or redundant options", positioned at the repeated item (define.c).
  - **WINDOW**: the repeat check runs first; in a procedure, WINDOW then raises 42P13 "invalid attribute in procedure definition", positioned at WINDOW.
  - **Common options** (`compute_common_attribute`, 530): for volatility, STRICT, LEAKPROOF, COST, ROWS, SUPPORT and PARALLEL, the procedure check comes *before* the repeat check. SECURITY is only checked for repeats; SET is never checked.
  - **After the loop**, all unpositioned:
    - COST ≤ 0 raises 22023 "COST must be positive";
    - ROWS ≤ 0 raises 22023 "ROWS must be positive";
    - SUPPORT is looked up in the catalog;
    - PARALLEL ∉ {safe, unsafe, restricted} raises 42601 `parameter "parallel" must be SAFE, RESTRICTED, or UNSAFE`.
- **Missing LANGUAGE.** The language is "sql" with a SQL-standard body; otherwise 42P13 "no language specified", unpositioned.
- **Language lookup** is exact and case-sensitive.
  - Identifiers arrive already downcased and truncated by the lexer; Sconst values are taken verbatim. So `LANGUAGE 'PLpgSQL'` fails while `LANGUAGE PLpgSQL` works.
  - Failure raises 42704 `language "%s" does not exist`, plus a hint if an extension of that name exists.
- **Result type.** A function with neither RETURNS nor OUT/INOUT/TABLE parameters raises 42P13 "function result type must be specified". A procedure with OUT parameters returns record.
- **`interpret_AS_clause` (881).** Errors are unpositioned and 42P13 unless noted:
  - "no function body specified";
  - "duplicate function body specified";
  - "inline SQL function body only valid for language SQL";
  - "SQL function with unquoted function body cannot have polymorphic arguments";
  - 0A000 "%s is not yet supported in unquoted SQL function body", for a utility statement, raised after the preceding statements were analyzed;
  - for c: probin is item 1, and prosrc is item 2, or the function name when item 2 is absent or "-";
  - for every other language: `only one AS item needed for language "%s"`;
  - for internal: an empty prosrc means the function name.
- **ROWS check.** Then ROWS on a non-set function raises 22023 "ROWS is not applicable when function does not return a set".
- **`ExecuteDoStmt` (2099)**, in order:
  1. a repeated item raises 42601 conflicting, positioned at the item;
  2. no string raises 42601 "no inline code specified";
  3. the default language is "plpgsql";
  4. lookup failure raises 42704;
  5. privileges are checked;
  6. no `laninline` raises 0A000 `language "%s" does not support inline code execution`.
- **`ProcedureCreate` (724–755)** always calls the validator. It applies the routine's SET items around that call only when `check_function_bodies` is on.
- **Validators.** Each validator decides on its own what `check_function_bodies` gates:
  - `fmgr_sql_validator` (863):
    - pseudo-type result/argument checks always run (42P13 "SQL functions cannot return type %s" / "…cannot have arguments of type %s");
    - only if `check_function_bodies` is on: `pg_parse_query(prosrc)`, which is raw_parser in DEFAULT mode, then analysis unless an argument is polymorphic;
    - its callback transposes positions, and adds the context `SQL function "%s"` only for errors without a position.
  - `fmgr_internal_validator` ignores `check_function_bodies`: 42883 `there is no built-in function named "%s"`.
  - `fmgr_c_validator` also ignores it, and loads the library (I/O).
  - `plpgsql_validator` (pl_handler.c 442):
    - pseudo-type checks always run (0A000 "PL/pgSQL functions cannot return type %s" / "…cannot accept type %s");
    - a trigger or event_trigger return type selects trigger compilation;
    - it compiles only if `check_function_bodies` is on.
  - PL/Python and PL/Perl compile only if `check_function_bodies` is on. PL/Tcl has no validator.
- **`function_parse_error_transpose` (1054).** Its only callers are the SQL validator callback and PL/pgSQL's compile callback (git grep).
  - It takes errposition, or else internalerrposition.
  - It searches `ActivePortal->sourceText` with `match_prosrc_to_query` (1121) for every `$`+prosrc+`$` and every `'`+literal match; more than one match fails.
  - `match_prosrc_to_literal` (1179) accepts `''` and a backslash followed by the same character (`\\`, `\'`). These fail:
    - other escapes, such as `E'\n'`;
    - a standard-string `'a\\b'`;
    - continuation segments.
  - It compares bytes and counts characters.
  - On success it reports a statement position; otherwise an internal position, with internal query = prosrc.
- **pg_dump** writes `SET check_function_bodies = false;` (pg_backup_archiver.c:3460).
- **pg_language.dat**: internal, c and sql all have validators, and none has an inline handler. Extension scripts:
  - plpgsql, plperl, plperlu and plpython3u declare HANDLER, INLINE and VALIDATOR;
  - pltcl and pltclu declare HANDLER only.

### 1.3 PL/pgSQL (src/pl/plpgsql/src)
- **Keywords.**
  - 22 reserved: all begin by case declare else end for foreach from if in into loop not null or then to using when while.
  - 85 unreserved.
  - The core kwlist.h has 499.
- **Scanner.** `plpgsql_scanner_init` (pl_scanner.c 627) calls `scanner_init(str, …, &ReservedPLKeywords, ReservedPLKeywordTokens)`: the core flex lexer with the PL keyword list.
  - It calls `core_yylex` directly, so there are no `_LA` tokens and no UESCAPE processing.
  - scan.l's `N''` rule (515) looks "nchar" up in the *active* keyword list; when it is absent, the result is IDENT "n".
  - Unreserved keywords are tried only after variable lookup fails.
  - A, A.B and A.B.C merge into T_DATUM, T_WORD or T_CWORD by namespace lookup, with `MAX_PUSHBACKS` 4.
  - Also: `AT_STMT_START`, the IdentifierLookup modes NORMAL/DECLARE/EXPR, remapping of `<<`, `>>` and `#`, and PARAM treated as a word.
  - Errors use internalerrposition (in characters) with internalerrquery = body. Line numbers count `\n` only.
- **Namespace.**
  - It contains:
    - parameters (`$n` plus names);
    - OUT handling (procedures always get a row);
    - `$0` for a polymorphic result without OUT parameters;
    - FOUND;
    - trigger variables;
    - DECLAREs.
  - `plpgsql_ns_lookup` never matches a scalar VAR when another name part follows. So `r.x := 1` is valid only when r is a REC (composite or record). **Whether a body is accepted depends on type kinds.**
- **Compile modes** (pl_comp.c):
  - **Validator** (`forValidator`): check_syntax on, `extra_warnings`/`extra_errors` active, callback transposes.
  - **First call**: check_syntax off, no extra checks, no transposition.
  - **DO** (`plpgsql_compile_inline`, 743): name `inline_code_block`, `plpgsql_check_syntax = check_function_bodies`, no extra checks, transposes.
  - The context `compilation of PL/pgSQL function "%s" near line %d` is added only when the error has no position, or at first call.
- **SQL fragments** (pl_gram.y):
  - `read_sql_construct` keeps the verbatim text from the first token's start to the end of the last accepted token.
  - `make_execsql_stmt` (3043–3170) keeps the text from the start to the terminator and trims trailing whitespace; trailing comments stay. It replaces the INTO clause, up to the next token, with `into_end_loc − into_start_loc` spaces. Those are **byte** offsets.
  - `check_sql_expr` (3783) runs raw_parser in DEFAULT, PLPGSQL_EXPR or ASSIGN1–3 mode, and only if check_syntax is on.
  - `plpgsql_sql_error_callback` (3809) sets the internal position to `chars(body[..start]) + errpos − 1`.
  - `parse_datatype` (3849) always calls `typeStringToTypeName`, then does a catalog lookup. `typeStringToTypeName` parses in RAW_PARSE_TYPE_NAME mode and rejects whitespace-only input or SETOF with 42601 `invalid type name "%s"`.
- **Exports.** `plpgsql_compile_inline` is not PGDLLEXPORT (modules are built with hidden visibility), so the oracle needs a test build.

### 1.4 Other PLs
- **PL/Python** (`PLy_procedure_munge_source`):
  - The wrapper is `def __plpython_procedure_<proname>_<oid>():\n\t`; every CR, LF or CRLF becomes `\n\t`, and `\n\n` is appended.
  - The result is compiled as `"<string>"`; DO uses `__plpython_inline_block`.
  - Body line 1 is compiled line 2. plpython_error.out shows `SyntaxError: invalid syntax (<string>, line 2)`, at CREATE time and, with `check_function_bodies` off, at first call.
- **PL/Perl** (`mkfuncsrc`):
  - The wrapper is ` package main; sub { $BEGIN $prolog $src } ` on one line, so Perl's line N is body line N.
  - `$BEGIN` imports strict when `plperl.use_strict` is on.
  - The `(eval N) ` prefix is stripped from messages.
- **PL/Tcl**:
  - The wrapper is `proc <name> {args} {upvar #0 <name> GD\n…}`, built with Tcl list quoting.
  - The prolog is either the trigger setup (array set NEW/OLD plus positional args) or one `array set N $__PLTcl_Tup_N` per *composite* argument.

### 1.5 Literal forms
- **Literal forms:**
  - `$tag$…$tag$` is verbatim.
  - `'…'` undoubles `''`.
  - `E'…'`:
    - `\'` follows `backslash_quote`;
    - octal and hex escapes produce *bytes*, which may combine into one UTF-8 character;
    - `\u` and `\U` support surrogate pairs.
  - `U&'…' [UESCAPE 'c']` is decoded by base_yylex *after* `''` undoubling and segment joining. `str_udeescape` positions refer to that intermediate string.
- **Continuations.** `quotecontinue` is whitespace containing a newline, with `--` comments allowed. It applies in the xq, xe, xus, xb and xh states.
- **PG 19 has no standard_conforming_strings switch.**
- **Corpus.** The corpus has almost no `E''` or `U&''` bodies, so the decoding tests need generated cases.

### 1.6 Consequences for the design
- **Phases.** Server equivalence depends on the phase: validation, DO compilation, first call and statement execution report different things.
- **Two positions.** An exact location and the position PostgreSQL prints are different values. The printed one depends on the client's query text.
- **Catalog dependence.** Acceptance of a PL/pgSQL body depends on the routine signature and on the catalog's type kinds. A catalog view is therefore part of the contract, and it is optional.

### 1.7 Corrections to the input designs
- **Counts.** kwlist.h has 499 keywords (both designs said 500). PL/pgSQL has 85 unreserved keywords (A said 86).
- **Procedure attributes.** They cover WINDOW and every common attribute except SECURITY and SET; A had only WINDOW.
- **SET items.** A routine's SET items apply during validation only when `check_function_bodies` is on; A applied them unconditionally.
- **Missed by both:**
  - the COST, ROWS and PARALLEL value checks;
  - ROWS on a non-set function;
  - "function result type must be specified";
  - polymorphic arguments with an unquoted body;
  - 0A000 for utility statements inside BEGIN ATOMIC;
  - the internal and c validators, which ignore `check_function_bodies`;
  - the pre-body pseudo-type checks of the sql and plpgsql validators.
- **Type catalog source.** pg_type.dat has 114 rows and only 4 catalog rowtypes, so it cannot seed A's type catalog. The catalog must be generated from the oracle's freshly initialized pg_catalog.

## 2. Goals and non-goals
Goals:
- **G1** The core stays raw_parser-exact and untouched.
- **G2** Third-party PLs ship as assemblies against a small, versioned contract.
- **G3** PL/pgSQL uses only public API.
- **G4** Server-equivalent semantics wherever no catalog is needed: resolution, utility checks, phases, settings and positions.
- **G5** One tooling surface across languages and nesting levels.
- **G6** Zero cost when unused; AOT- and trim-safe; no reflection.
- **G7** Robust against faulty providers.

Non-goals:
- outer-grammar dialects;
- executing code, doing I/O, or accessing the catalog by default;
- semantic analysis beyond what validators do syntactically;
- sandboxing: providers are trusted in-process code, and isolation is best effort.

## 3. Architecture

### 3.1 Assemblies
```
PostgreSQL.Parser.Abstractions  (SemVer 1.x, independent of PostgreSQL majors; package-validated; IsAotCompatible)
  Text/         SourceText (zero-copy windows), TextSpan, SourceMap, ComposedSourceBuilder, line tables
  Diagnostics/  Diagnostic, Location, PostgresPosition, PostgresErrorPresentation (transposition port)
  Syntax/       TokenData, TokenTable, LanguageSyntaxTree/Node/Token, LanguageNodeOrToken, lists, LanguageSyntaxFacts,
                Classification, IEmbeddedSyntax, StackGuard
  Languages/    ProceduralLanguageProvider + descriptor, ProceduralLanguageRegistry, EmbeddedParseContext/Result/
                Region/Diagnostic, EmbeddedSource, RoutineContext/Signature, SessionSettings, ICatalogView,
                PostgresSyntaxServices (abstract), KeywordTable, CoreTokenStream, SqlParseMode
  analyzers/    PostgreSQL.Parser.Generators: per-language node generator (inert without [SyntaxLanguage])
        ▲
PostgreSQL.Parser (19.x)   SQL lexer/parser/tree (plan API, unchanged names); implements PostgresSyntaxServices;
                           Embedded/: EmbeddedCodeModel, sites, Utility checks, StringConstantDecoder;
                           built-in providers sql/c/internal; generated pg_catalog type + fmgr-builtin snapshots
        ▲
PostgreSQL.Parser.PlPgSql (19.x, M10)    public API only
PostgreSQL.Parser.Testing                conformance kit (framework-agnostic + xunit.v3 adapter), fault-injection providers
PostgreSQL.Parser.Languages.Loading      optional dynamic loader (after M10; RequiresUnreferencedCode/RequiresDynamicCode)
samples/PlPythonLite                     tokenizer-level provider with a non-PostgreSQL lexer; validates the contract pre-1.0
```
**Dependency rules:**
- The core references only Abstractions.
- Providers reference Abstractions, plus the core only for typed SQL trees.
- InternalsVisibleTo is granted only to test assemblies; an architecture test enforces it.
- PublicApiAnalyzers run on Abstractions and on the core.
- CI compiles PL/pgSQL against reference assemblies.

**Why a separate assembly.** The core's closed hierarchies make every PostgreSQL major a breaking core release: new nodes break exhaustive switches. A provider that only lexes, maps and returns SQL regions, as a PL/Python provider would, must survive core majors. So the contract cannot share the core's version.

### 3.2 Flow
```
SyntaxTree.Parse(text, options)                       unchanged; no language code reachable
   │ opt-in
EmbeddedCodeModel.Create(tree | script, registry, options)        O(1)
   ├─ Sites           lazy walk: statements, BEGIN ATOMIC bodies, SQL regions of analyzed code (nested)
   ├─ GetSource(site) lazy decode → EmbeddedSource (zero-copy window for $$ bodies) + exact SourceMap
   └─ GetCode(site)   lazy, single-flight, cached, isolated
                        → ProceduralLanguageProvider.Parse(EmbeddedParseContext)
                        → EmbeddedParseResult(syntax, diagnostics, regions) → validated, mapped, layered by the host
```

## 4. Text, mapping and diagnostics (Abstractions)
```csharp
namespace PostgreSQL.Parser.Text;

public sealed class SourceText
{
    public static SourceText From(string text);
    public SourceText Window(TextSpan span);                   // zero-copy; nested windows flatten to (buffer, start, length)
    public int Length { get; }
    public char this[int index] { get; }
    public ReadOnlySpan<char> AsSpan();
    public ReadOnlySpan<char> AsSpan(TextSpan span);
    public override string ToString();                         // cached; no copy for whole-string windows
    public TextLineCollection GetLines(LineBreaks breaks = LineBreaks.CrLfOrLf);
    public int ToPostgresPosition(int offset);                 // 1-based code points (cursorpos semantics)
    public int FromPostgresPosition(int position);
}
public enum LineBreaks : byte { CrLfOrLf, LfOnly }            // LfOnly = plpgsql_location_to_lineno

public enum MapSegmentKind : byte
{
    Verbatim,   // identical characters, 1:1
    Escape,     // atomic, outer escape(s) → inner chars: '' → ' (2:1), E'\303\244' → ä (8:1), E'\U0001F600' → 2 chars (10:2)
    Gap,        // outer-only: closing quote + whitespace/-- comments + opening quote of a continuation
    Synthetic,  // inner-only: wrapper, prolog or indentation added by a PL
    Replaced,   // atomic, lengths may differ: PL/pgSQL INTO → N spaces (N = UTF-8 bytes), PL/Python CRLF → LF
}
public readonly record struct MapSegment(int InnerStart, int InnerLength, int OuterStart, int OuterLength, MapSegmentKind Kind);
public enum Affinity : byte { Start, End }
public enum MapPrecision : byte { Exact, Widened, Anchored }
public readonly record struct MappedSpan(TextSpan Span, MapPrecision Precision);

/// Monotone piecewise map from an inner text (decoded body, composed wrapper source, SQL fragment) to its outer text.
/// UTF-16 offsets on both sides; PostgreSQL code-point positions are derived only for presentation.
public sealed class SourceMap
{
    public static SourceMap Identity(int length, int outerStart = 0);      // stores no segments
    public static SourceMap Create(ReadOnlySpan<MapSegment> segments);      // validates contiguity/monotonicity; coalesces Verbatim
    public int InnerLength { get; }
    public TextSpan OuterSpan { get; }
    public bool IsIdentity { get; }
    public ReadOnlySpan<MapSegment> Segments { get; }
    public int ToOuter(int innerOffset, Affinity affinity, out MapPrecision precision);           // O(log segments)
    public MappedSpan ToOuter(TextSpan innerSpan);                                                 // start: Start, end: End
    public bool TryToInner(int outerOffset, Affinity affinity, out int innerOffset, out MapPrecision precision);
    public SourceMap Then(SourceMap outer);                                                        // (A→B).Then(B→C) == A→C
}

/// Builds the texts PLs derive from a body: wrappers, redactions, normalizations.
public sealed class ComposedSourceBuilder
{
    public ComposedSourceBuilder(SourceText source);
    public ComposedSourceBuilder AppendSynthetic(ReadOnlySpan<char> text);
    public ComposedSourceBuilder AppendSource(TextSpan span);
    public ComposedSourceBuilder AppendReplacement(TextSpan span, ReadOnlySpan<char> text);
    public ComposedSource Build();       // a single AppendSource yields a zero-copy window with an identity map
}
public sealed record ComposedSource(SourceText Text, SourceMap ToSource);
```
**Lookup rules:**
- **Verbatim** positions, and the boundaries of Replaced segments, map 1:1 (`Exact`).
- **Escape and Replaced interiors:** Start affinity gives the start of the outer sequence, End affinity gives its end. A position strictly inside, such as the low surrogate of `\U0001F600` or a space inside a blanked INTO, is `Widened`.
- **Gap** segments have inner length 0. Start affinity gives the position after the gap, End affinity the position before it (`Anchored`).
- **Synthetic** text maps to the nearest real boundary (`Anchored`).

So a mapped span never splits an escape and never lands inside an inter-segment comment. In the reverse direction, an offset inside quotes or inside a UESCAPE clause returns false.

**Laws** (all property-tested):
- monotonicity;
- `ToOuter(TryToInner(b)) == b` on element boundaries;
- `Then` is associative and equals step-by-step mapping;
- `decoded[i..j]` re-decodes from `outer[ToOuter(i,Start)..ToOuter(j,End)]`.

```csharp
namespace PostgreSQL.Parser.Diagnostics;

public enum DiagnosticSeverity : byte { Error, Warning, Notice, Info }     // Info: library-only
public enum DiagnosticLayer : byte { RawParser, Utility, Embedded, Advisory, Provider }
public enum EmbeddedPhase : byte { Validation, InlineCompilation, FirstCall, Execution }

public sealed class Diagnostic                     // the plan's record, generalized; core diagnostics are Layer = RawParser
{
    public required string Id { get; init; }
    public required DiagnosticSeverity Severity { get; init; }
    public required DiagnosticLayer Layer { get; init; }
    public EmbeddedPhase? Phase { get; init; }                     // null: raised while the host statement itself runs
    public string Component { get; init; } = "";                   // "raw_parser", "functioncmds", "plpgsql", "plpgsql/raw_parser:PLPGSQL_EXPR", "host"
    public string? SqlState { get; init; }
    public required string Message { get; init; }
    public string? Detail { get; init; }
    public string? Hint { get; init; }
    public ImmutableArray<string> Context { get; init; } = [];
    public required Location Location { get; init; }               // exact
    public PostgresPosition PostgresPosition { get; init; }        // what the server computes before presentation
    public bool IsPostgresCompatible { get; init; } = true;
    public ImmutableArray<string> Expected { get; init; } = [];
}
public enum PostgresPositionKind : byte { None, Statement /* cursor in host statement text */, Body /* in prosrc */ }
public readonly record struct PostgresPosition(PostgresPositionKind Kind, int Position);  // 1-based code points

public abstract class Location                    // C# 15 `closed`: exactly the three kinds below
{
    public static Location None { get; }
    public abstract SourceLocation? HostLocation { get; }          // exact span in the root text, through all maps
}
public sealed class SourceLocation : Location { public LanguageSyntaxTree Tree { get; } public TextSpan Span { get; } }
public sealed class EmbeddedLocation : Location
{
    public EmbeddedSource Source { get; }
    public TextSpan Span { get; }                                  // in Source.Text
    public MapPrecision Precision { get; }
    public Location Parent { get; }                                // host literal, or the enclosing embedded location
    public LinePositionSpan GetLineSpan(LineBreaks breaks);
}

public sealed record PostgresErrorFields(string Severity, string? SqlState, string Message, string? Detail, string? Hint,
    int? StatementPosition, int? InternalPosition, string? InternalQuery, ImmutableArray<string> Context);

public static class PostgresErrorPresentation
{
    /// clientQueryText = exactly what the client sent (psql buffer incl. ';', or a whole multi-statement string);
    /// SqlScript supplies it per segment.
    public static PostgresErrorFields Present(Diagnostic diagnostic, string clientQueryText);
    /// Bug-for-bug port of match_prosrc_to_query/_to_literal (UTF-8 byte compare, character count); 0 = no unique match.
    public static int MatchProsrcToQuery(string prosrc, string queryText, int cursorPosition);
}
```
**What `Present` does:**
- **Embedded diagnostics with a `Body` position, in phase Validation or InlineCompilation:** it runs the `function_parse_error_transpose` port. A unique match gives StatementPosition. Anything else gives InternalPosition plus InternalQuery = prosrc.
- **FirstCall and Execution** diagnostics stay internal.
- **`Statement` positions** map into `clientQueryText`.
- **Nested sites** are presented with internal positions, because their real client text is the statement that invokes them, which is unknown statically.

`Location.HostLocation` always gives the true position.

## 5. Syntax kernel (Abstractions) and the core tree
```csharp
namespace PostgreSQL.Parser.Syntax;    // assembly PostgreSQL.Parser.Abstractions

// Layout exactly as docs/design/syntax-tree.md. Kind is a language-defined ushort; Aux carries per-language data
// (SQL: bracket partner, integer value, UESCAPE char; PL/pgSQL: T_DATUM/T_WORD/T_CWORD + datum number).
public readonly struct TokenData { /* Start, Length, Kind, Flags, Aux */ }
public sealed class TokenTable { /* TokenData[] + missing-token side table + skip log (syntax-tree.md); builder for providers */ }

public enum SyntaxCategory : byte { Other, Statement, Expression, Declaration, Block, Clause, TypeReference, Name, Literal, List }

public abstract class LanguageSyntaxFacts                  // generator-emitted, one per language
{
    public abstract string LanguageName { get; }           // "sql", "plpgsql"
    public abstract string GetKindName(ushort rawKind);    // persist names, never raw numbers
    public abstract SyntaxCategory GetCategory(ushort rawKind);
    public abstract Classification Classify(in TokenData token);
}

public abstract class LanguageSyntaxTree : IEmbeddedSyntax
{
    protected LanguageSyntaxTree(LanguageSyntaxFacts facts, SourceText text, TokenTable tokens);                         // root
    protected LanguageSyntaxTree(EmbeddedParseContext context, LanguageSyntaxFacts facts, SourceText text, TokenTable tokens); // embedded
    public LanguageSyntaxFacts Facts { get; }
    public SourceText Text { get; }
    public EmbeddedSource? Embedding { get; }              // null: root document or standalone body
    public abstract LanguageSyntaxNode Root { get; }
    public abstract ImmutableArray<Diagnostic> Diagnostics { get; }
    public LanguageSyntaxToken FindToken(int position);
    // IEmbeddedSyntax: ToSource = identity, IsFullFidelity = true, Classify = tokens + lazily scanned trivia via Facts
}

public abstract class LanguageSyntaxNode
{
    // Parent, raw kind and first/last token index are fields of this base: generic navigation is non-virtual.
    public LanguageSyntaxTree SyntaxTree { get; }
    public LanguageSyntaxNode? Parent { get; }
    public ushort RawKind { get; }
    public string KindName { get; }
    public SyntaxCategory Category { get; }
    public TextSpan Span { get; }
    public TextSpan FullSpan { get; }
    public ChildSyntaxList ChildNodesAndTokens();
    public IEnumerable<LanguageSyntaxNode> Ancestors();
    public DescendantEnumerator DescendantNodesAndTokens(TextSpan? within = null);   // iterative
    public LanguageSyntaxToken FindToken(int position);
    public string ToFullString();
    protected internal abstract int SlotCount { get; }                                // generator-emitted
    protected internal abstract LanguageNodeOrToken GetSlot(int index);
}

public readonly struct LanguageSyntaxToken : IEquatable<LanguageSyntaxToken>  // (parent, handle), like the core token
{
    public ushort RawKind { get; }  public string KindName { get; }  public bool IsMissing { get; }
    public TextSpan Span { get; }  public TextSpan FullSpan { get; }  public string Text { get; }  public string ValueText { get; }
    public Classification Classification { get; }  public LanguageSyntaxNode? Parent { get; }
    public TriviaList LeadingTrivia { get; }  public TriviaList TrailingTrivia { get; }
}
[Union] public readonly struct LanguageNodeOrToken { /* node or token; non-boxing TryGetValue */ }
public readonly struct SyntaxList<T> where T : LanguageSyntaxNode { /* … */ }   // also SeparatedSyntaxList<T>, pooled builders

public readonly record struct Classification(string Name)  // open set; "a.b" falls back to "a"
{
    public static readonly Classification Keyword = new("keyword"), Identifier = new("identifier"),
        QuotedIdentifier = new("identifier.quoted"), String = new("string"), StringEscape = new("string.escape"),
        StringDelimiter = new("string.delimiter"), Number = new("number"), Operator = new("operator"),
        Punctuation = new("punctuation"), Comment = new("comment"), Parameter = new("parameter"),
        Variable = new("variable"), Type = new("type"), Function = new("function"), Label = new("label"),
        Skipped = new("skipped");
}
public readonly record struct ClassifiedSpan(TextSpan Span, Classification Classification);

/// The minimum a provider's syntax offers. Kernel trees implement it; third parties may adapt any immutable model.
public interface IEmbeddedSyntax
{
    SourceText Text { get; }
    SourceMap ToSource { get; }        // to the provider's input text (context.Source.Text); identity unless composed
    bool IsFullFidelity { get; }
    void Classify(TextSpan span, ICollection<ClassifiedSpan> output) { }
}

public sealed class StackGuard { public bool TryEnter(); public void Exit(); public int Depth { get; } }
```
```csharp
namespace PostgreSQL.Parser.Syntax;    // assembly PostgreSQL.Parser: the plan's API with unchanged names

public sealed partial class SyntaxTree : LanguageSyntaxTree        // Diagnostics = RawParser layer only
{
    public override SyntaxNode Root { get; }                        // covariant: RootSyntax, TypeName or PL/pgSQL-mode root
}
public abstract partial class SyntaxNode : LanguageSyntaxNode     // C# 15 `closed`, as the plan specifies
{
    public SyntaxKind Kind => (SyntaxKind)RawKind;
    public new SyntaxTree SyntaxTree => (SyntaxTree)base.SyntaxTree;   // typed accessors, as Roslyn's CSharpSyntaxNode
    public new SyntaxNode? Parent => (SyntaxNode?)base.Parent;
}
public readonly partial struct SyntaxToken                          // (SyntaxNode parent, int handle), unchanged
{
    public static implicit operator LanguageSyntaxToken(SyntaxToken token);
}
```
- **Generator.** The generator becomes per-language, configured by `[assembly: SyntaxLanguage(typeof(PlPgSqlSyntaxKind), NodeBase = typeof(PlPgSqlSyntaxNode))]`. For each language it emits:
  - nodes and a typed token struct;
  - facts, visitors and walkers;
  - keyword tables from vendored headers, with byte-identity tests;
  - an append-only kind manifest.
- **Typed access.** Typed, exhaustive access stays per language. Generic tools use the kernel.

## 6. Core seams (cheap now, used later)
- **M1:**
  - The lexer is generic over a struct keyword-lookup strategy. SQL keeps its generated perfect hash; `KeywordTable` serves any other list. The `N''` rule consults the active table.
  - The literal routines are generic over a struct sink: `NoMapSink` in the lexer (zero cost), a recording sink in the decoder. An invariant test checks `decoded == token.ValueText`.
  - An unfiltered `core_yylex`-level token stream is exposed. It carries per-token deferred lexer diagnostics, including truncation NOTICEs.
- **M2.** The kernel API is frozen together with the tree API.
- **M6 node shapes:**
  - `CreateFunctionStatementSyntax.Options` is an ordered `SyntaxList<FunctionOptionSyntax>` that keeps duplicates.
  - `AsOptionSyntax(As, Body, Comma?, LinkSymbol?)`.
  - `LanguageOptionSyntax(Language, Name)` keeps the name token, whether identifier, keyword or string.
  - `DoStatementSyntax.Items` keeps every item.
  - Every Sconst is a `StringConstantSyntax` over the logical SCONST token. Its UESCAPE clause is `UescapeClauseTrivia`, per syntax-tree.md.
- **M8.** Every RawParseMode gets a public parse entry point over `SourceText` windows. Positions are window-relative, and parsing never throws.
- **Not done.** `ParseOptions` gains no language member, and the parser records no sites.

## 7. Sites, resolution, Utility checks, routine context, settings

### 7.1 Site discovery (core)
- **What a site is.** Every CREATE FUNCTION/PROCEDURE with at least one AS item, and every DO, is a site.
- **Where the walk looks.** It visits top-level statements and recurses into BEGIN ATOMIC bodies (`IsNested`). Sites inside analyzed code come from regions (§10). `BadStatementSyntax` never yields a site.
- **Cost.** The walk is O(statements), allocates nothing when there are no sites, and runs only when `Sites` is first read.
- **Host errors.** `HostStatementHasErrors` follows psql's one-statement-at-a-time semantics. With `AtomicQueryString` (one simple-query string), any raw_parser error blocks every site.
```csharp
namespace PostgreSQL.Parser.Embedded;   // core

public enum LanguageNameOrigin : byte { Explicit, DefaultForDo, ImplicitSql, Missing }

public sealed class EmbeddedCodeSite                          // pure syntax: no registry, no settings
{
    public static bool TryCreate(StatementSyntax statement, [NotNullWhen(true)] out EmbeddedCodeSite? site);
    public EmbeddedSiteKind Kind { get; }                     // RoutineBody | InlineBlock
    public StatementSyntax Statement { get; }                 // CreateFunctionStatementSyntax | DoStatementSyntax
    public string? LanguageName { get; }                      // exact pg_language lookup key (§7.2)
    public LanguageNameOrigin LanguageNameOrigin { get; }
    public LanguageOptionSyntax? LanguageClause { get; }      // the first one (later ones are U2/D1 errors)
    public StringConstantSyntax Body { get; }                 // first AS item / first DO string
    public StringConstantSyntax? LinkSymbol { get; }          // AS 'obj_file', 'link_symbol'
    public RoutineSignature? Signature { get; }               // null for DO
    public bool IsNested { get; }
    public bool HostStatementHasErrors { get; }
}
```

### 7.2 Resolution
- **Name value:**
  - an identifier gives its lexer-normalized ValueText;
  - a keyword gives its lowercase text;
  - an Sconst gives its decoded value verbatim (any literal form, no truncation).
- **Matching** is ordinal and case-sensitive. A case-insensitive near miss only adds an Advisory "did you mean"; it never changes the result.
- **Defaults:**
  - DO without LANGUAGE gives plpgsql (`DefaultForDo`).
  - CREATE without LANGUAGE gives sql if it has a SQL-standard body (`ImplicitSql`); otherwise the name is `Missing`.
- **Lookup order:**
  1. Explicit registrations and aliases.
  2. `CatalogLanguage` rows. A row maps name → handler → the provider whose `HandlerFunctions` contains that handler. The row also gives the *effective* validator and inline-handler presence; for example, `CREATE LANGUAGE x HANDLER plpgsql_call_handler` without VALIDATOR never validates.
  3. Otherwise the result is `UnknownLanguage`. It is reported as 42704 only if the registry is authoritative, with a hint when a registered descriptor lists the name in `ExtensionNames`.
- **Authoritative script tracking.** When the registry is authoritative, a script model also tracks, in order:
  - `CREATE [TRUSTED] LANGUAGE x HANDLER h [INLINE i] [VALIDATOR v]`;
  - parameterless `CREATE LANGUAGE x` and `CREATE EXTENSION x`, with names taken from `ExtensionNames`;
  - the matching DROPs.

### 7.3 Utility checks (catalog-free; server order, messages, SQLSTATEs and positions)
These checks run for every CREATE FUNCTION/PROCEDURE/DO, whether or not it is a site. The catalog steps between them are assumed to succeed and are not modeled. A Utility error stops the pipeline (`UtilityError`).

| # | CREATE FUNCTION / PROCEDURE check | SQLSTATE | Position |
|---|---|---|---|
| U1 | function name with more than 3 parts: "improper qualified name (too many dotted names): %s" | 42601 | none |
| U2 | options in order: AS, LANGUAGE, TRANSFORM, SECURITY repeated → "conflicting or redundant options"; WINDOW repeated (checked first), then in a procedure → "invalid attribute in procedure definition"; volatility, STRICT, LEAKPROOF, COST, ROWS, SUPPORT, PARALLEL in a procedure (checked before their repeat) → invalid attribute, else repeated → conflicting | 42601 / 42P13 | the item |
| U3 | COST ≤ 0 → "COST must be positive"; ROWS ≤ 0 → "ROWS must be positive" | 22023 | none |
| U4 | PARALLEL not safe/unsafe/restricted → `parameter "parallel" must be SAFE, RESTRICTED, or UNSAFE` | 42601 | none |
| U5 | no LANGUAGE and no SQL-standard body → "no language specified" | 42P13 | none |
| — | language lookup (42704 only with an authoritative registry); privileges, leakproof, transforms, parameter types: not modeled | | |
| U6 | function without RETURNS and without OUT/INOUT/TABLE parameters → "function result type must be specified" | 42P13 | none |
| U7 | neither AS nor SQL-standard body → "no function body specified"; both → "duplicate function body specified" | 42P13 | none |
| U8 | SQL-standard body with language other than sql → "inline SQL function body only valid for language SQL" | 42P13 | none |
| U9 | SQL-standard body with a polymorphic parameter (catalog view) → "SQL function with unquoted function body cannot have polymorphic arguments" | 42P13 | none |
| U10 | first utility statement in a SQL-standard body → "%s is not yet supported in unquoted SQL function body" (command tag; assumes the preceding statements analyze) | 0A000 | none |
| U11 | two AS items and language other than c → `only one AS item needed for language "%s"` | 42P13 | none |
| U12 | ROWS on a function that is not SETOF/TABLE → "ROWS is not applicable when function does not return a set" | 22023 | none |

| # | DO check | SQLSTATE | Position |
|---|---|---|---|
| D1 | repeated string or LANGUAGE → "conflicting or redundant options" | 42601 | the item |
| D2 | no string → "no inline code specified" | 42601 | none |
| D3 | language = LANGUAGE value, else plpgsql; lookup as in §7.2 | | |
| D4 | no effective inline handler (sql, c, internal, pltcl, or per catalog row) → `language "%s" does not support inline code execution` | 0A000 | none |

The first Utility error is PostgreSQL's first error unless a catalog step fails first. The gates exclude catalog-dependent cases.

### 7.4 Routine context and settings (Abstractions)
```csharp
namespace PostgreSQL.Parser.Languages;

public enum EmbeddedSiteKind : byte { RoutineBody, InlineBlock, Region }
public enum TriggerKind : byte { None, Dml, Event }
public enum ParameterMode : byte { In, Out, InOut, Variadic, Table }
public enum PercentTypeKind : byte { None, Type, RowType }
public enum TypeIdentity : byte { Unknown, Scalar, Composite, Record, Void, Trigger, EventTrigger, Polymorphic, OtherPseudo }

public sealed record TypeReference
{
    public required ImmutableArray<string> Names { get; init; }   // as gram.y builds TypeName.names (INTEGER → pg_catalog.int4)
    public ImmutableArray<int> ArrayBounds { get; init; } = [];
    public bool IsSetOf { get; init; }
    public PercentTypeKind PercentType { get; init; }
    public required string Text { get; init; }
    public TypeIdentity Identity { get; init; }                   // via the catalog view; Unknown if unresolved
    public LanguageSyntaxNode? Syntax { get; init; }              // TypeNameSyntax at run time
}
public sealed record RoutineParameter(string? Name, ParameterMode Mode, TypeReference Type, bool HasDefault);
public enum ConfigurationAction : byte { Set, SetDefault, SetFromCurrent, Reset, ResetAll }
public sealed record ConfigurationItem(string Name, ConfigurationAction Action, string? Value);

public sealed record RoutineSignature
{
    public required string Name { get; init; }                    // proname: last name part, lexer-normalized
    public required ImmutableArray<string> QualifiedName { get; init; }
    public required bool IsProcedure { get; init; }
    public required ImmutableArray<RoutineParameter> Parameters { get; init; }  // RETURNS TABLE columns appended (Mode = Table)
    public TypeReference? ReturnType { get; init; }               // procedures: void, or record when OUT parameters exist
    public bool ReturnsSet { get; init; }
    public bool IsWindow { get; init; }
    public ImmutableArray<TypeReference> TransformTypes { get; init; } = [];
    public ImmutableArray<ConfigurationItem> SetItems { get; init; } = [];
    public LanguageSyntaxNode? Syntax { get; init; }              // CreateFunctionStatementSyntax at run time
}

public sealed class RoutineContext
{
    public RoutineSignature? Signature { get; }      // null for DO
    public TriggerKind TriggerKind { get; }          // RETURNS [pg_catalog.]trigger / event_trigger
    public string DisplayName { get; }               // proname, or "inline_code_block"
    public SessionSettings Settings { get; }         // effective at validation / DO compilation
    public SessionSettings CallSettings { get; }     // effective at a call: routine SET items always applied
    public bool CheckFunctionBodies { get; }
    public ICatalogView Catalog { get; }             // built-in pg_catalog snapshot overlaid by the user's view
}

public sealed class SessionSettings
{
    public static SessionSettings PostgresDefaults { get; }  // check_function_bodies=on, backslash_quote=safe_encoding, plpgsql.* defaults
    public string? this[string name] { get; }                 // GUC names are case-insensitive
    public bool CheckFunctionBodies { get; }
    public SessionSettings With(string name, string? value);  // null = reset to default
    public bool GetBoolean(string name, bool defaultValue);   // parse_bool semantics
}

public interface ICatalogView                                 // grows only through default interface members
{
    bool TryResolveType(TypeReference type, SessionSettings settings, out CatalogType resolved);
    bool IsAuthoritative => false;                            // true: names it cannot resolve do not exist
}
public enum TypeKind : byte { Base, Composite, Domain, Enum, Pseudo, Range, Multirange }
public readonly record struct CatalogType(uint Oid, string Schema, string Name, TypeKind Kind, TypeKind BaseKind, bool IsPolymorphic);
```
- **Signature.** The core builds `RoutineSignature` syntactically from the CREATE FUNCTION node, and resolves `TypeIdentity` through the catalog view.
- **Built-in catalog view** (core): a snapshot of pg_catalog types, generated from the oracle's freshly initialized database. It includes catalog and view rowtypes, which pg_type.dat lacks.
- **Overrides.** The `IRoutineContextResolver` core option lets catalog-aware tools override any fact.
- **Effective settings** are built in this order:
  1. `options.Settings`.
  2. Tracked top-level SET, SET LOCAL, RESET and RESET ALL statements earlier in the script. Only these GUCs are tracked: `check_function_bodies`, `backslash_quote`, and every provider's `ConsumedSettings`. SET LOCAL lasts until the end of the enclosing transaction block and has no effect outside one. This tracking is approximate, and documented as such.
  3. `options.SettingOverrides`. For example, a linter checking pg_dump output can force `check_function_bodies = on`.
  4. The routine's SET items, applied only if `check_function_bodies` is on at that point, as ProcedureCreate does. The result is `Settings`.
  
  `CallSettings` always applies the SET items.

## 8. Body decoding and presentation

| Form | Value | Map |
|---|---|---|
| `$tag$…$tag$` | verbatim | identity; the value is a zero-copy window of the host text |
| `'…'` | `''` → `'` | Verbatim runs, `Escape(2→1)` per `''`, a `Gap` per continuation (LF/CR/CRLF, `--` comments) |
| `E'…'` | scan.l escapes | `Escape` per sequence. Octal/hex bytes accumulate until a UTF-8 code point completes and form **one** segment (`\303\244` → `ä`, 8→1). `\uXXXX` is 6→1, a surrogate pair 12→2, `\UXXXXXXXX` 10→1 or 2 |
| `U&'…' [UESCAPE 'c']` | two stages | stage 1 is the same as `'…'`. Stage 2 runs on the intermediate string: `cXXXX` 5→1/2, `c+XXXXXX` 8→1/2, `cc` 2→1. The result is `stage2.Then(stage1)`. The UESCAPE tokens lie outside the content |

- **Undecodable literals.** A literal with lexer errors never decodes; its status is `UndecodableLiteral`, and the raw_parser diagnostic already exists.
- **Encoding.** The server encoding is UTF-8, as in the oracle.
- **`EmbeddedSource`** carries:
  - `Text` (prosrc, exactly as PostgreSQL stores it);
  - `MapToParent`, and `MapToRoot` (composed lazily);
  - `Parent`, `HostTree` and `HostLiteralSpan`;
  - `Form` (DollarQuoted / Standard / Extended / Unicode), `DollarTag` and `Depth`.
- **Standalone bodies.** For pg_proc.prosrc and similar sources, use `EmbeddedCodeModel.ParseStandalone(…)`. The map is the identity, and presentation gives internal positions only.

## 9. Provider contract (Abstractions)
```csharp
namespace PostgreSQL.Parser.Languages;

public static class EmbeddedContract { public const int Major = 1, Minor = 0; }

public abstract class ProceduralLanguageProvider
{
    /// Default arguments are compile-time constants baked into the provider's base-constructor call, so the host
    /// learns which contract version the provider was compiled against, without reflection.
    protected ProceduralLanguageProvider(int contractMajor = EmbeddedContract.Major, int contractMinor = EmbeddedContract.Minor);
    public Version CompiledAgainst { get; }
    public abstract ProceduralLanguageDescriptor Descriptor { get; }
    /// Pure, deterministic, thread-safe; never throws except OperationCanceledException; malformed input → diagnostics.
    public abstract EmbeddedParseResult Parse(EmbeddedParseContext context);
    public virtual object? GetService(Type serviceType) => null;   // later language services (outline, completion, …)
}

public readonly record struct LanguageName(string Name, bool IsTrusted);
public enum BodyForm : byte { SourceText, ObjectFileAndSymbol, SymbolName }
public enum LanguageFidelity : byte { Exact, CatalogDependent, BestEffort }

public sealed record ProceduralLanguageDescriptor
{
    public required string Id { get; init; }                                // "plpgsql"
    public required string DisplayName { get; init; }                       // "PL/pgSQL"
    public required ImmutableArray<LanguageName> Names { get; init; }       // pg_language names: plperl + plperlu
    public ImmutableArray<string> HandlerFunctions { get; init; } = [];     // CREATE LANGUAGE … HANDLER h / catalog rows
    public ImmutableArray<string> ExtensionNames { get; init; } = [];       // CREATE EXTENSION x provides Names
    public bool HasValidator { get; init; } = true;                         // default lanvalidator presence
    public bool HasInlineHandler { get; init; } = true;                     // default laninline presence (pltcl: false)
    public BodyForm BodyForm { get; init; } = BodyForm.SourceText;
    public LanguageFidelity Fidelity { get; init; } = LanguageFidelity.Exact;
    public ImmutableArray<string> ConsumedSettings { get; init; } = [];     // GUCs that change results
    public int TargetServerVersionNum { get; init; }                        // 190000; 0 = version-independent
    public string ProviderVersion { get; init; } = "";
}

public sealed class EmbeddedParseContext            // host-created; sealed so it grows additively
{
    public EmbeddedSource Source { get; }
    public EmbeddedSiteKind SiteKind { get; }
    public EmbeddedPhase Phase { get; }              // Validation | InlineCompilation | FirstCall (§10.1)
    public LanguageRegistration Language { get; }    // matched name, trusted flag, effective validator/inline flags
    public RoutineContext Routine { get; }
    public LanguageSyntaxNode? HostNode { get; }     // the CREATE FUNCTION/DO statement, or the owning provider node
    public PostgresSyntaxServices Services { get; }  // bound to the effective settings
    public StackGuard StackGuard { get; }            // one recursion budget across nesting levels
    public int NestingDepth { get; }
    public CancellationToken CancellationToken { get; }
}

public sealed class EmbeddedParseResult
{
    public static EmbeddedParseResult Create(IEmbeddedSyntax? syntax,
        ImmutableArray<EmbeddedDiagnostic> diagnostics = default, ImmutableArray<EmbeddedRegion> regions = default);
    public static EmbeddedParseResult NotCode(IEmbeddedSyntax? reference = null);   // c / internal object references
    public IEmbeddedSyntax? Syntax { get; }
    public ImmutableArray<EmbeddedDiagnostic> Diagnostics { get; }                  // PostgreSQL discovery order
    public ImmutableArray<EmbeddedRegion> Regions { get; }
}

public sealed class EmbeddedDiagnostic              // provider-facing; the host converts it to Diagnostic + EmbeddedLocation
{
    public required DiagnosticSeverity Severity { get; init; }
    public required string Message { get; init; }
    public string? SqlState { get; init; }
    public string? Detail { get; init; }
    public string? Hint { get; init; }
    public ImmutableArray<string> Context { get; init; } = [];
    public TextSpan? Span { get; init; }                         // exact, in Source.Text
    public PostgresPosition? PostgresPosition { get; init; }      // default: Body at Span.Start (code points); override for quirks
    public EmbeddedPhase? Phase { get; init; }                    // default: context.Phase
    public bool IsAdvisory { get; init; }
    public string Component { get; init; } = "";
    public string? Id { get; init; }
    public static EmbeddedDiagnostic FromFragment(Diagnostic fragmentDiagnostic, SourceMap fragmentToSource,
                                                  PostgresPosition? postgresPosition, string component);
}

public enum EmbeddedRegionKind : byte { SqlStatements, SqlExpression, SqlAssignment, SqlTypeName, DynamicSql, Other }

public sealed class EmbeddedRegion
{
    public static EmbeddedRegion Sql(EmbeddedRegionKind kind, TextSpan span, ComposedSource text, SqlParseMode mode,
                                     LanguageSyntaxTree? parsed = null, bool isSpeculative = false); // parsed lazily if null
    public static EmbeddedRegion Create(EmbeddedRegionKind kind, TextSpan span, IEmbeddedSyntax syntax, SourceMap toSource,
                                        bool isSpeculative = false);
    public EmbeddedRegionKind Kind { get; }
    public TextSpan Span { get; }              // in the owning Source.Text
    public SqlParseMode? SqlMode { get; }
    public bool IsSpeculative { get; }         // e.g. a literal passed to plpy.execute: never PostgreSQL-equivalent
}

public enum SqlParseMode : byte                // = RawParseMode
{ Default, TypeName, PlpgsqlExpression, PlpgsqlAssignment1, PlpgsqlAssignment2, PlpgsqlAssignment3 }

public abstract class PostgresSyntaxServices    // implemented by the core; only ever gains virtual members with defaults
{
    public abstract int ServerVersionNum { get; }                                     // 190000
    public abstract KeywordTable SqlKeywords { get; }                                 // kwlist.h (499)
    public abstract CoreTokenStream Tokenize(SourceText text, KeywordTable keywords); // core_yylex; no base_yylex filter
    public abstract LanguageSyntaxTree ParseSql(SourceText text, SqlParseMode mode); // raw_parser(text, mode); core SyntaxTree
    public abstract TypeStringResult ParseTypeString(SourceText text);              // typeStringToTypeName incl. "invalid type name"
    public abstract string NormalizeIdentifier(ReadOnlySpan<char> identifier, out bool truncated);  // downcase_truncate_identifier
    public virtual object? GetService(Type serviceType) => null;
}
public sealed record TypeStringResult(LanguageSyntaxTree Tree, TypeReference? Type, ImmutableArray<Diagnostic> Diagnostics);

public sealed class KeywordTable                // ScanKeywordList semantics: ASCII-only folding, length ≤ NAMEDATALEN-1
{
    public static KeywordTable Create(params ReadOnlySpan<string> lowerCaseWords);   // validated like gen_keywordlist.pl
    public int Count { get; }
    public string this[int index] { get; }
    public int Lookup(ReadOnlySpan<char> word);   // -1 if not a keyword; allocation-free
}

public enum CoreTokenKind : byte
{
    EndOfInput, Identifier, UnicodeIdentifier /* UIDENT */, Keyword, String /* SCONST */, UnicodeString /* USCONST */,
    BitString, HexString, Integer, Float, Parameter, Operator, TypeCast, DotDot, ColonEquals,
    EqualsGreater, LessEquals, GreaterEquals, NotEquals, Self /* , ( ) [ ] . ; : + - * / % ^ < > = */
}
public readonly record struct CoreToken(CoreTokenKind Kind, int Start, int Length, int KeywordIndex, char SelfChar, bool IsQuotedIdentifier);

public sealed class CoreTokenStream             // immutable, thread-safe
{
    public SourceText Text { get; }
    public KeywordTable Keywords { get; }
    public int Count { get; }
    public ref readonly CoreToken this[int index] { get; }
    public ImmutableArray<Diagnostic> GetLexerDiagnostics(int index);   // raise when the consumer first reads token[index]
    public string GetValueText(int index);                              // normalized identifier / decoded literal
    public bool TryDecodeString(int index, out SourceText value, out SourceMap map);
}
```
**Provider rules** (checked by the conformance kit):
1. **No exceptions.** Never throw, except `OperationCanceledException`. Always return a result. Kernel trees are complete, with Roslyn-style missing and skipped tokens.
2. **Full fidelity.** If `IsFullFidelity`, token full spans partition `Text`.
3. **Pure.** Stateless, deterministic and thread-safe: no I/O, no static mutable state, no retained context.
4. **Linear time and stack safety.** Use `StackGuard` or `TryEnsureSufficientExecutionStack`, and observe cancellation.
5. **Diagnostics.**
   - Spans are in `Source.Text`, and diagnostics come in PostgreSQL discovery order.
   - For `Exact` and `CatalogDependent` providers, the first Error equals the one the validator or inline handler raises.
   - Quirks are expressed through `PostgresPosition` overrides.
6. **Nested code only as `EmbeddedRegion`s.** Never splice tokens into the host. The same characters may be tokenized twice, with PL keywords and then with core keywords, exactly as PostgreSQL does; the deepest tree wins.
7. **No code execution.**

## 10. Host runtime (core)
```csharp
namespace PostgreSQL.Parser.Embedded;

public sealed class EmbeddedCodeModel
{
    public static EmbeddedCodeModel Create(SyntaxTree tree, ProceduralLanguageRegistry registry, EmbeddedCodeOptions? options = null);
    public static EmbeddedCodeModel Create(SqlScript script, ProceduralLanguageRegistry registry, EmbeddedCodeOptions? options = null);
    public static EmbeddedCode ParseStandalone(string prosrc, string language, RoutineSignature? signature, EmbeddedPhase phase,
                                               ProceduralLanguageRegistry registry, EmbeddedCodeOptions? options = null);
    public ImmutableArray<EmbeddedCodeSite> Sites { get; }                                  // lazy
    public EmbeddedCodeSite? GetSite(StatementSyntax statement);
    public EmbeddedSource? GetSource(EmbeddedCodeSite site);                                // lazy decode; no provider call
    public EmbeddedCode GetCode(EmbeddedCodeSite site, CancellationToken cancellationToken = default);
    public ImmutableArray<Diagnostic> GetUtilityDiagnostics(StatementSyntax statement);     // any CREATE FUNCTION/PROCEDURE/DO
    public ImmutableArray<Diagnostic> GetDiagnostics(DiagnosticScope scope = DiagnosticScope.Default,
                                                     CancellationToken cancellationToken = default);
    public Diagnostic? PredictFirstError(StatementSyntax statement, CancellationToken cancellationToken = default);
    public void Classify(TextSpan hostSpan, ICollection<ClassifiedSpan> output, CancellationToken cancellationToken = default);
    public EmbeddedHit? FindDeepest(int hostPosition, CancellationToken cancellationToken = default);
}
public readonly record struct EmbeddedHit(EmbeddedCode Code, IEmbeddedSyntax Syntax, int Position, LanguageSyntaxToken? Token);

public enum EmbeddedCodeStatus : byte
{
    Analyzed, NotCode, UtilityError, UnknownLanguage, NoInlineHandler,
    SkippedHostErrors,          // the statement has raw_parser errors: PostgreSQL never gets this far
    UndecodableLiteral, ProviderFailed, DepthLimitExceeded,
}

public sealed class EmbeddedCode
{
    public EmbeddedCodeSite? Site { get; }                    // null for standalone bodies
    public EmbeddedCodeStatus Status { get; }
    public EmbeddedPhase? Phase { get; }
    public LanguageRegistration? Language { get; }
    public EmbeddedSource? Source { get; }
    public IEmbeddedSyntax? Syntax { get; }
    public bool TryGetSyntax<T>([NotNullWhen(true)] out T? syntax) where T : class, IEmbeddedSyntax;
    public ImmutableArray<Diagnostic> UtilityDiagnostics { get; }
    public ImmutableArray<Diagnostic> Diagnostics { get; }    // Embedded, Advisory and Provider diagnostics of this site
    public ImmutableArray<EmbeddedRegion> Regions { get; }
    public EmbeddedCodeModel GetNestedModel(EmbeddedRegion region);   // SQL regions → nested sites; maps composed to the host
}

[Flags]
public enum DiagnosticScope
{
    Utility = 1, Embedded = 2, Provider = 4,
    Deferred = 8,               // FirstCall / Execution phases
    Advisory = 16, Nested = 32, Unreachable = 64,
    Default = Utility | Embedded | Provider,
}
public enum ProviderOutputValidation : byte { Bounds, Full }

public sealed record EmbeddedCodeOptions
{
    public SessionSettings Settings { get; init; } = SessionSettings.PostgresDefaults;
    public bool TrackScriptSettings { get; init; } = true;
    public ImmutableDictionary<string, string?>? SettingOverrides { get; init; }
    public bool AtomicQueryString { get; init; }               // one simple-query string: any raw_parser error blocks all sites
    public bool AnalyzeUnreachable { get; init; }              // run providers where PostgreSQL would stop first (tooling)
    public int MaxNestingDepth { get; init; } = 8;
    public TimeSpan? ProviderTimeout { get; init; }            // cooperative
    public ProviderOutputValidation OutputValidation { get; init; } = ProviderOutputValidation.Bounds;
    public ICatalogView? Catalog { get; init; }                // overlay over the built-in pg_catalog snapshot
    public IRoutineContextResolver? ContextResolver { get; init; }
    public bool RetainResults { get; init; } = true;           // false: recompute on demand (huge dumps)
    public bool PropagateProviderExceptions { get; init; }     // provider development only
}
public interface IRoutineContextResolver { RoutineContext Resolve(EmbeddedCodeSite site, RoutineContext syntacticContext); }
```
Usage:
```csharp
var registry = PostgresLanguages.BuiltIn.AddPlPgSql().With(new PlPythonProvider());
var tree  = SyntaxTree.Parse(SourceText.From(sql));        // unchanged; raw_parser diagnostics only
var model = EmbeddedCodeModel.Create(tree, registry);      // O(1)
foreach (var site in model.Sites)
{
    var code = model.GetCode(site);                        // first touch parses; cached afterwards
    if (code.TryGetSyntax(out PlPgSqlSyntaxTree? pl)) { /* typed PL/pgSQL tree */ }
    foreach (var d in code.Diagnostics)
    {
        var exact = d.Location.HostLocation;                                 // true span in the host text
        var shown = PostgresErrorPresentation.Present(d, clientQueryText);   // what psql would print
    }
}
```

### 10.1 Phase and status per site
| Site | Phase given to the provider | Notes |
|---|---|---|
| CREATE, language has a validator | Validation | Checks the validator always runs (pseudo-types, internal names) stay Validation. Body compilation is Validation if `Routine.CheckFunctionBodies` is on; otherwise the provider reports it as FirstCall |
| CREATE, no validator (pltcl) | FirstCall | nothing is reported at CREATE time |
| DO with an inline handler | InlineCompilation | PL/pgSQL checks SQL only if `CheckFunctionBodies` is on; otherwise fragment errors are Execution |
| DO without an inline handler | none | `NoInlineHandler` (D4) |
| raw_parser errors in the statement | none | `SkippedHostErrors` |
| Utility error | none | `UtilityError` |
| nested (BEGIN ATOMIC, SQL regions) | as above | `IsNested`; shown only with `DiagnosticScope.Nested` |

`AnalyzeUnreachable` runs the provider even where PostgreSQL would stop first. Those results are flagged and appear only with `DiagnosticScope.Unreachable`.

### 10.2 Laziness, threading and isolation
- **Laziness.**
  - With no model, nothing in the lexer or parser runs, so there is no cost at all.
  - Decoding happens per site, on first request. A `$$` body allocates only the `EmbeddedSource`; quoted forms allocate one string and a segment array.
  - First-party SQL fragments are windows, except where PostgreSQL rewrites the text (INTO).
- **Immutability.** All inputs and results are immutable. Lazy caches publish with `Interlocked.CompareExchange`.
- **Single flight per site:**
  - One thread runs the provider, and the others wait.
  - A run cancelled by its own caller is not cached, and a waiter re-runs it with its own token.
  - A timeout (cooperative, through a linked token) yields a Provider diagnostic, which is not cached.
  - Completed slots are read lock-free.
- **No re-entrancy.** `EmbeddedParseContext` exposes no model, so a provider cannot call back into the cache and deadlock. Nested models are separate objects.
```csharp
EmbeddedCode Run(Slot slot, EmbeddedParseContext context)
{
    EmbeddedParseResult result;
    try { result = slot.Registration.Provider.Parse(context); }
    catch (OperationCanceledException) when (context.CallerToken.IsCancellationRequested) { throw; }   // caller's choice; not cached
    catch (InsufficientExecutionStackException) when (!context.OnLargeStack) { return RerunOnLargeStack(slot, context); } // once, 256 MB
    catch (Exception ex) when (!Options.PropagateProviderExceptions) { return ProviderFailed(slot, ex); } // never rethrown
    return Validate(result, context) is { } problem ? ProviderFailed(slot, problem) : Accept(slot, result);
}
```
- **Output validation.**
  - `Bounds`, the default, checks: spans inside `Text`, monotone in-range maps, SQLSTATE matching `[0-9A-Z]{5}`, non-empty messages, known severities, and regions in bounds.
  - `Full`, used by the kit, also checks round-trips and determinism by parsing twice.
  - Invalid output is discarded.
- **Wrapped calls.** `Descriptor` (read once, at registration), `Classify` and the `IEmbeddedSyntax` members are wrapped the same way.
- **Not contained:** a StackOverflow that bypasses `StackGuard`, a loop that ignores cancellation, native crashes, and unbounded memory. These are documented and fuzzed by the kit. There is no out-of-process hosting.

## 11. Diagnostics: layers, phases, scopes
| Layer | Meaning | Where |
|---|---|---|
| RawParser | exactly raw_parser for the host text | `SyntaxTree.Diagnostics` only |
| Utility | CreateFunction/ExecuteDoStmt checks before the language runs (§7.3) | `EmbeddedCode.UtilityDiagnostics`, model |
| Embedded | what the validator, inline handler, first-call compile or execution reports; `Phase` says when | `EmbeddedCode.Diagnostics`, model |
| Advisory | provider extras PostgreSQL never reports (lint, speculative dynamic SQL, catalog-dependent guesses, near-miss names) | opt-in scope |
| Provider | generated by the host: the provider threw, timed out, returned invalid output, or has a version skew | `EmbeddedCode.Diagnostics`, model |

- **Default scope.** It covers Utility, plus Embedded diagnostics in the Validation and InlineCompilation phases of reachable top-level sites, plus Provider.
  - `Deferred` adds FirstCall and Execution.
  - `Nested`, `Unreachable` and `Advisory` are opt-in.
- **First error per site.** The first Error equals PostgreSQL's, and nothing may sort before it.
- **Order of earlier messages.** WARNINGs and NOTICEs that PostgreSQL emits before the error stay in order. This includes PL/pgSQL extra warnings, and the *duplicate* truncation NOTICE when SQL is re-lexed.
- **No implicit merging.** A test asserts that `SyntaxTree.Diagnostics` never contains another layer.
- **`PredictFirstError`.** `model.PredictFirstError(statement)` returns the first of these that exists:
  1. the raw_parser error;
  2. the first Utility error;
  3. the provider's first Validation or InlineCompilation error.

## 12. Tooling surface
- **Separate trees.** Embedded code is a separate tree over its own text. The host literal stays one SCONST token.
- **Classification** (`model.Classify`): the deepest syntax wins.
  - Inside a host literal, `Escape` segments are `string.escape`, and quotes and dollar tags are `string.delimiter`.
  - `Gap` segments keep the host classification, such as comments between continuation segments.
  - `Synthetic` text never shows up.
- **Navigation.** `model.FindDeepest(hostPosition)` returns the code, the syntax, the inner position, and the token when the syntax is a kernel tree. `Location.HostLocation` composes maps up the chain.
- **Walking everything:** `Sites → GetCode → Regions → GetNestedModel`. `LanguageSyntaxWalker` has an optional `VisitEmbedded` hook.
- **Outline and folding** come from `SyntaxCategory`. Kinds are persisted by `KindName`.

## 13. Built-in providers (core, M6)
- **`sql`** (Exact for syntax).
  - Pseudo-type result and argument checks run through the catalog view, in phase Validation, regardless of `check_function_bodies`.
  - If `CheckFunctionBodies` is on:
    - `ParseSql(Default)` equals `pg_parse_query`;
    - diagnostics come in raw_parser order with `PostgresPosition = Body(cursor)`;
    - the context `SQL function "%s"` is added only to unpositioned diagnostics.
  - The syntax is the core `SyntaxTree`. One `SqlStatements` region makes nested sites discoverable.
  - Analysis is not modeled.
- **`c`** (`ObjectFileAndSymbol`). Returns `NotCode` with a reference syntax: the file, and the symbol (item 2, or the function name if it is absent or "-"). The library load cannot be reproduced, so there are no diagnostics.
- **`internal`** (`SymbolName`). An empty prosrc means the function name. 42883 `there is no built-in function named "%s"` is checked against a generated table of fmgr builtin names, always.
- **Registry.** `PostgresLanguages.BuiltIn = Empty.With(Sql).With(C).With(Internal)`. All three have validators, and none has an inline handler.

## 14. PL/pgSQL as the first plugin (M10)
- **Package.** `PostgreSQL.Parser.PlPgSql` (19.x) references Abstractions and the core. It uses only public API, and CI compiles it against reference assemblies.
- **Descriptor:**
  - Names: `[(plpgsql, trusted)]`.
  - Handler: `plpgsql_call_handler`. Extension: `plpgsql`.
  - Has a validator and an inline handler.
  - Fidelity: `CatalogDependent`.
  - Consumed settings: `plpgsql.variable_conflict`, `plpgsql.print_strict_params`, `plpgsql.extra_warnings`, `plpgsql.extra_errors`.
  - Target server version: 190000.
- **Phases** (§1.3):
  - **Validation.** Pseudo-type checks (0A000) always run.
    - If `CheckFunctionBodies` is on, compilation runs with check_syntax on, extra checks enabled, and positions that can be transposed.
    - Otherwise compile diagnostics are FirstCall: no fragment checks, no extra checks, a near-line context and no transposition. Fragment syntax errors are then Execution.
  - **InlineCompilation.** The name is `inline_code_block`, check_syntax equals `CheckFunctionBodies`, there are no extra checks, and positions can be transposed.
- **Scanner.** `Services.Tokenize(body, PlPgSqlKeywords.Reserved /*22*/)` is the `core_yylex` call. A wrapper reproduces `plpgsql_yylex`:
  - A/A.B/A.B.C merging with `MAX_PUSHBACKS` 4;
  - `AT_STMT_START`;
  - the NORMAL, DECLARE and EXPR lookup modes;
  - the 85 unreserved keywords, tried only after variable lookup fails;
  - remapping of `<<`, `>>` and `#`, and PARAM treated as a word;
  - a read horizon that flushes per-token lexer diagnostics in server order, including truncation NOTICEs.
  
  Raw tokens keep full fidelity. The parser's view (T_DATUM, T_WORD, T_CWORD, K_*) is stored in the tokens' contextual data.
- **Namespace:**
  - the outer label is proname, or `inline_code_block`;
  - parameters (`$n` and names, with the duplicate check);
  - OUT handling (procedures always get a row);
  - `$0`;
  - trigger variables;
  - FOUND;
  - DECLARE sections.
  
  VAR vs REC comes from the catalog view and is exact for pg_catalog types. Unknown kinds are handled optimistically: a decision that depends on the kind never raises an error and becomes an Advisory instead.
- **Grammar.** A recursive-descent port of pl_gram.y, citing the nonterminals.
  - **When fragments are checked.** SQL fragments are checked exactly when `check_sql_expr` would run, so they interleave with grammar errors as on the server.
  - **Fragment text** is built with `ComposedSourceBuilder` and is byte-identical to the server's:
    - `read_sql_construct`: from the first token's start to the end of the last accepted token;
    - `make_execsql_stmt`: from the start to the terminator, with trailing whitespace trimmed and the INTO clause replaced by N spaces, where N is the UTF-8 byte length of `[into_start, next token)`.
  - **Parsing** goes through `Services.ParseSql` in the server's mode.
  - **Positions.** The PostgreSQL position is `Body(chars(start) + errpos)`, which is exactly `plpgsql_sql_error_callback`. The exact span comes from the map.
  - **Modes.** ASSIGN1, ASSIGN2 or ASSIGN3 is chosen from namespace resolution. Integer FOR bounds are re-checked as PLPGSQL_EXPR. Cursor arguments are checked one at a time.
- **Types and remaining errors:**
  - `parse_datatype` → `Services.ParseTypeString`, always. "type does not exist" is reported only with an authoritative catalog view.
  - `make_return_stmt` errors are derived from `RoutineSignature`.
  - Compile options: `#variable_conflict`, `#print_strict_params`, `#option dump`.
  - Extra checks run only in Validation.
  - "near line N" emulates `plpgsql_latest_lineno` in Bison's action order, with `LineBreaks.LfOnly`.
- **Regions.** Every fragment becomes an `EmbeddedRegion`, already parsed when it was checked and lazy otherwise. Regions drive classification and nested sites, such as a CREATE FUNCTION that the body executes. Speculative regions for `EXECUTE '…'` and `format('…')` are optional and off by default.
- **Tree.**
  - The tree is generated on the kernel, with `closed` category bases (`PlPgSqlStatementSyntax`, …).
  - Each fragment is a `PlPgSqlSqlFragmentSyntax { SqlParseMode Mode; SyntaxTree Sql; SourceMap SqlToBody; }`.
  - A standalone `PlPgSqlSyntaxTree.Parse(SourceText body, PlPgSqlParseOptions options)` exists for tools that have no host.

## 15. Other languages on the same contract
| Language | Names | Validator / inline | Strategy | Fidelity |
|---|---|---|---|---|
| PL/Python | plpython3u | yes / yes | CPython tokenizer and PEG grammar pinned to a Python version. The munged source is built with `ComposedSourceBuilder` (below). Message: "could not compile PL/Python function", with DETAIL `SyntaxError: … (<string>, line N)` from composed coordinates; no cursor position. `plpy.execute`/`plpy.prepare` literals become speculative SQL regions | Exact syntax |
| PL/Perl | plperl, plperlu | yes / yes | One-line `sub { }` wrapper and `plperl.use_strict`. The trusted opcode mask can only be checked through PostgreSQL. `spi_exec_query('…')` is speculative SQL | BestEffort |
| PL/Tcl | pltcl, pltclu | no / no | CREATE is FirstCall; DO raises 0A000. The number of prolog lines depends on composite arguments (catalog view) | BestEffort |
| PL/v8, PL/R, PL/Lua, PL/Rust, PL/Java | from the extension scripts | from the extension scripts | Third-party. Wrappers are taken from each PL's own source. PL/Java's AS is a method reference (`SymbolName`) | declared |
| Oracle-like PL with string bodies | extension-defined | extension-defined | Reuse `Tokenize` with its own keyword table, plus the SQL modes; may derive from the PL/pgSQL provider | declared |
```csharp
// PL/Python: mirrors PLy_procedure_munge_source exactly; native positions map composed → body → host.
static ComposedSource Munge(EmbeddedParseContext context, string pythonName)
{
    var body = context.Source.Text.AsSpan();
    var builder = new ComposedSourceBuilder(context.Source.Text).AppendSynthetic($"def {pythonName}():\n\t");
    int run = 0;
    for (int i = 0; i < body.Length; i++)
    {
        if (body[i] is not ('\r' or '\n')) continue;
        builder.AppendSource(new TextSpan(run, i - run));
        int length = body[i] == '\r' && i + 1 < body.Length && body[i + 1] == '\n' ? 2 : 1;
        builder.AppendReplacement(new TextSpan(i, length), "\n").AppendSynthetic("\t");
        i += length - 1; run = i + 1;
    }
    return builder.AppendSource(new TextSpan(run, body.Length - run)).AppendSynthetic("\n\n").Build();
}
```
**PlPythonLite** (a sample, in M9) is a tokenizer-level provider with this wrapper map and SQL-literal regions. It exercises the contract on a lexer that is not PostgreSQL's before the contract freezes.

## 16. Registration, discovery, loading, AOT
```csharp
namespace PostgreSQL.Parser.Languages;   // Abstractions

public sealed record CatalogLanguage(string Name, bool IsTrusted, string? Handler, string? InlineHandler, string? Validator);
public enum RegistrationSource : byte { Descriptor, Alias, Catalog }

public sealed class LanguageRegistration
{
    public LanguageName Name { get; }
    public ProceduralLanguageProvider Provider { get; }
    public ProceduralLanguageDescriptor Descriptor { get; }    // snapshot, read once at registration
    public bool HasValidator { get; }                           // descriptor default, or the catalog row
    public bool HasInlineHandler { get; }
    public RegistrationSource Source { get; }
}

public sealed class ProceduralLanguageRegistry                 // immutable; FrozenDictionary keyed ordinally
{
    public static ProceduralLanguageRegistry Empty { get; }
    // Throws ArgumentException for an unreadable or invalid descriptor, a duplicate or invalid name,
    // a different contract major, or a newer contract minor than the host's. Parsing itself never throws.
    public ProceduralLanguageRegistry With(ProceduralLanguageProvider provider);
    public ProceduralLanguageRegistry WithAlias(LanguageName name, ProceduralLanguageProvider provider);
    public ProceduralLanguageRegistry Without(string name);
    public ProceduralLanguageRegistry WithCatalog(IEnumerable<CatalogLanguage> rows, bool authoritative = true);
    public bool IsAuthoritative { get; }
    public bool TryResolve(string name, [NotNullWhen(true)] out LanguageRegistration? registration);  // ordinal, case-sensitive
    public ImmutableArray<LanguageRegistration> Registrations { get; }
}

[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ProceduralLanguageProviderAttribute(
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type providerType) : Attribute
{
    public Type ProviderType { get; } = providerType;
}

public static class ProceduralLanguageProviderExtensions
{
    extension(ProceduralLanguageProvider provider)
    {
        public T? GetService<T>() where T : class => provider.GetService(typeof(T)) as T;   // no generic virtual methods
    }
}

// core
public static class PostgresLanguages
{
    public static ProceduralLanguageProvider Sql { get; }
    public static ProceduralLanguageProvider C { get; }
    public static ProceduralLanguageProvider Internal { get; }
    public static ProceduralLanguageRegistry BuiltIn { get; }
}

// PostgreSQL.Parser.PlPgSql
public static class PlPgSqlLanguage
{
    public static ProceduralLanguageProvider Provider { get; } = new PlPgSqlLanguageProvider();
    extension(ProceduralLanguageRegistry registry)
    {
        public ProceduralLanguageRegistry AddPlPgSql() => registry.With(Provider);
    }
}
```
- **Explicit registration** is the primary path, and it is AOT- and trim-safe. Abstractions, the core and PL/pgSQL use no reflection, `Assembly.Load`, `Activator` or module initializers.
- **The assembly attribute** enables two things:
  1. a generated `AddReferencedLanguages()` in the host application, which is AOT-safe;
  2. the optional `PostgreSQL.Parser.Languages.Loading` package.
- **The Loading package:**
  - is annotated `RequiresUnreferencedCode` and `RequiresDynamicCode`;
  - creates one `AssemblyLoadContext` per plugin, but always resolves Abstractions and the core from the default context;
  - refuses plugins built for a different contract major;
  - loads only from directories the application names.
- **AOT build settings.** `IsAotCompatible` is set everywhere, IL2xxx and IL3xxx warnings are errors, and every provider gets a NativeAOT publish smoke test.

## 17. Versioning and packaging
- **Versions.**
  - Abstractions is SemVer 1.x and package-validated against a baseline; minor versions are additive only.
  - The core and PL/pgSQL are 19.x and depend on Abstractions `[1.0, 2.0)`.
- **Evolution rules:**
  - `ProceduralLanguageProvider` and `PostgresSyntaxServices` only gain virtual members with defaults.
  - Sealed host-owned types grow through `init` members.
  - `IEmbeddedSyntax` and `ICatalogView` only gain default interface members.
  - Enums may grow, so consumers must handle unknown values. Sets PostgreSQL may extend are never `closed`.
- **Version checks:**
  - The contract version is baked into each provider at build time, and registration checks it.
  - When `TargetServerVersionNum` and `ServerVersionNum` differ, one Info diagnostic (Provider layer) is reported per language.
  - CI runs a binary-compatibility test with a provider built against the previous minor version.
- **Experimental gating.** The whole contract is `[Experimental("PGPL001")]` until PL/pgSQL and PlPythonLite pass the kit. Abstractions 1.0 ships together with PL/pgSQL (M10).

## 18. Verification
1. **Mapping (M6).**
   - **Property tests** for every literal form:
     - dollar quotes with random tags;
     - `''` with continuations (LF/CR/CRLF, `--` comments, `quotecontinuefail` near misses);
     - `E''` with every escape, octal/hex bytes making up 2–4-byte UTF-8, `\u`/`\U` with surrogates, and `\'` under every `backslash_quote` setting;
     - `U&''` with the default and custom UESCAPE, doubled escapes and `+XXXXXX`.
   - **Decode oracle.** Run `CREATE FUNCTION pg_temp.f() … AS <literal>` with `check_function_bodies = off`. `SELECT prosrc` must be byte-equal to `EmbeddedSource.Text`, for every corpus and generated literal.
2. **Presentation (M6).** `tools/oracle/pg_validate_client.c` is a libpq client in WSL.
   - It uses the simple-query protocol, `lc_messages=C` and UTF-8, and captures the PG_DIAG fields S, C, M, D, H, P, p, q and W, plus every NOTICE and WARNING.
   - It replays generated `LANGUAGE sql` syntax errors in every literal form, alone and inside multi-statement strings.
   - Gates:
     - `Present` equals the captured fields;
     - the exact body position equals InternalPosition when transposition failed;
     - the exact host position equals StatementPosition when it succeeded.
   - Decoy cases are recorded as documented divergences.
3. **Utility checks (M6).** Replay CREATE and DO statements with repeated, missing and invalid options. Gate: the first error matches for every case that needs no catalog.
4. **Built-ins (M6).**
   - The corpus `sql` bodies.
   - The `internal` name table, checked against the oracle's `pg_proc`.
   - The type snapshot, byte-identical to the oracle export.
5. **PL/pgSQL (M10).**
   - **Replay.** Files are replayed in order, each in a fresh database (`TEMPLATE template0`): regress `plpgsql.sql`, `src/pl/plpgsql/src/sql/*`, contrib, the docs, and DO blocks.
   - **Test-only `plpgsql_oracle` build** from the REL_19 PL sources. It provides:
     - a token dump (kind, location, length, DATUM/WORD/CWORD);
     - a YYDEBUG rule trace;
     - compile-only entry points for validator mode and inline mode.
   - **Gates:**
     - the token stream;
     - accept/reject;
     - the first error's fields, including context and presentation;
     - the WARNING/NOTICE list that precedes it;
     - semantic oracle errors (42704, 42P01, 42883, pseudo-type 0A000) are not preceded by any syntax diagnostic of ours;
     - every fragment equals raw_parser in its mode.
   - **Settings matrix:** `variable_conflict` × `extra_warnings`/`extra_errors` × `check_function_bodies`, for CREATE and DO.
   - **Catalog.** The catalog view must match the oracle database.
6. **Other PLs (later).**
   - Each language's own toolchain, pinned to the server's version:
     - `python3` compiles the composed source;
     - `perl -c` runs on the `mkfuncsrc` wrapper, with and without strict;
     - `tclsh` defines the proc and forces compilation.
   - An end-to-end oracle built `--with-python --with-perl --with-tcl`, with OIDs normalized.
7. **Conformance kit** (`PostgreSQL.Parser.Testing`). It runs against the built-ins, PL/pgSQL and PlPythonLite and checks:
   - determinism;
   - thread safety;
   - no exceptions on fuzzed and truncated bodies, 100k nesting levels, or 10 MB bodies;
   - bounds and monotone maps;
   - round-trips;
   - cancellation latency;
   - an allocation budget;
   - NativeAOT publish.
8. **Host isolation.** Fault-injection providers throw, recurse, ignore cancellation, return bad spans or SQLSTATEs, behave non-deterministically and race. Gates: a Provider diagnostic, no poisoned cache, and unchanged core diagnostics.
9. **Architecture tests:**
   - dependency direction;
   - IVT only to tests;
   - no reflection;
   - `SyntaxTree.Diagnostics` holds RawParser diagnostics only.
10. **Benchmarks:**
    - the lexer with the parameterized keyword table, against the M1 baseline;
    - parsing with and without a model, which must be identical (CI gate);
    - site discovery on a 50 MB pg_dump;
    - decode and mapping throughput per literal form;
    - PL/pgSQL compared with `plpgsql_validator`, using an oracle bench that validates N functions in one transaction.

## 19. Milestones
- **M0:**
  - the Abstractions project and kernel skeleton, with generator configuration through `[SyntaxLanguage]`;
  - a C# 15 smoke test: a `closed` class deriving from an open base in another assembly, with typed `new` and covariant members. Fallback: an open root with closed category bases;
  - architecture tests;
  - a `pg_validate_client` stub.
- **M1:**
  - the lexer over `KeywordTable`, with a perf gate;
  - `N''`/nchar vectors;
  - a keyword-list argument for `pgo_lex`, giving a token-stream oracle for the PL/pgSQL reserved list;
  - literal routines generic over a sink.
- **M2.** The kernel is frozen together with the tree API, and the perf baseline includes the kernel.
- **M6** (the contract, plus LANGUAGE sql and plain-string handling, together with CREATE FUNCTION/DO):
  - node shapes, sites and Utility checks;
  - `StringConstantDecoder` and `SourceMap`;
  - `EmbeddedCodeModel`;
  - the sql, c and internal providers;
  - type and builtin-name snapshots;
  - `PostgresErrorPresentation`;
  - the decode, Utility and transposition oracles;
  - kit v1 with fault injection;
  - the contract marked `[Experimental]`.
- **M8.** Every `SqlParseMode`, and `ParseTypeString`, becomes public over windows.
- **M9:**
  - embedded fuzzing, performance and pathological inputs;
  - tracking of script settings and of the language catalog;
  - deep navigation;
  - PlPythonLite passing the kit;
  - a draft provider guide.
- **M10.** `PostgreSQL.Parser.PlPgSql` with its oracles, then Abstractions 1.0.
- **Later** (after M11):
  - the Loading package;
  - PL/Python, PL/Perl and PL/Tcl providers, first-party or third-party.

## 20. Risks
- **The kernel and assembly split must land before the M2 freeze.** Mitigation: the M0 smoke test, and a perf gate on the kernel bases.
- **The contract may be frozen before real providers exist.** Mitigation: `[Experimental]`, PL/pgSQL, PlPythonLite and the conformance kit all come first.
- **PL/pgSQL depends on the catalog**: VAR vs REC, `%TYPE`/`%ROWTYPE`, types and pseudo-types. Mitigation: CatalogDependent flags, optimistic handling of unknown kinds, oracle gates with a matching catalog view, and classification of semantic errors.
- **Routine facts are syntactic best effort.**
  - search_path can shadow trigger, void or record, and `%TYPE` parameters stay unknown.
  - `IRoutineContextResolver` can correct these facts.
- **Presentation depends on the exact client text and on the server's heuristics.** `clientQueryText` is an explicit parameter, and the replay oracle gates the result.
- **PL/pgSQL bug-compatibility hazards:**
  - INTO is measured in bytes;
  - "near line N" depends on Bison's action order;
  - lookahead decides which lexer error surfaces;
  - truncation NOTICEs are duplicated.

  Mitigation: dedicated oracles.
- **Isolation has limits.** It cannot stop a StackOverflow that bypasses `StackGuard`, loops that ignore cancellation, native crashes, or unbounded memory.
- **Settings tracking is approximate** (transactions, SET LOCAL, role and database defaults), so a body can land in the wrong phase.
- **`SourceMap` defects would misplace diagnostics silently.** Mitigation: property tests and the prosrc oracle.
- **Contract evolution.** Mitigation: additive-only rules, version checks and the binary-compatibility CI test.
- **External PL runtimes drift**: Python minor version, perl version and opcode mask, Tcl. Users may over-trust BestEffort providers, so fidelity is shown on every result.
- **Memory grows on huge dumps.** Mitigation: `RetainResults = false`.
- **Single-flight waits** can block behind slow providers. Mitigation: timeouts and stress tests.
- **Scope pressure** toward Oracle DDL dialects needs a separate decision.
- **Third-party grammars may carry other licenses.** Provider guidance is needed.

## 21. Open questions
1. **pg_dump output.** By default, with `check_function_bodies = off`, body diagnostics are FirstCall and outside the default scope; this is PostgreSQL-equivalent. Linters opt in with `SettingOverrides` or `DiagnosticScope.Deferred`. Recommended: keep this.
2. **Ownership of other PLs.** Should PL/Python, PL/Perl and PL/Tcl be first-party milestones after M11, or be left to third parties with the kit?
3. **Advisory layer.** Should it ship in v1, or after M10?

### planText

### Pluggable procedural languages (spec: `docs/design/pl-plugins.md`; replaces the preliminary section)
- **Uses PostgreSQL's own seam**: `raw_parser` sees routine bodies only as `Sconst` (`CREATE FUNCTION/PROCEDURE … AS`,
  `DO`); validators and inline handlers parse them later. No registry, callback or flag reaches the lexer or parser,
  and `ParseOptions` has no languages. `SyntaxTree.Diagnostics` stays exactly raw_parser, at zero cost when unused.
- **Assemblies**: `PostgreSQL.Parser.Abstractions` (SemVer 1.x, independent of PG majors, package-validated) holds text,
  `SourceMap`, layered `Diagnostic`/`Location`, the language-neutral syntax kernel (`LanguageSyntaxTree/Node/Token`,
  `TokenData`, lists) and the plugin contract. It ships the node generator as an analyzer for any language. The core
  keeps `SyntaxTree`/`SyntaxNode`/`SyntaxToken`/`SyntaxKind` (closed hierarchy over the kernel) and implements the
  host. Plugins reference Abstractions (+ core only for typed SQL trees); no `InternalsVisibleTo` to plugins.
- **Contract**: abstract `ProceduralLanguageProvider { Descriptor; Parse(EmbeddedParseContext) → EmbeddedParseResult }`.
  Descriptor: `pg_language` names (+trusted), handler functions, validator/inline presence, body form, fidelity (Exact |
  CatalogDependent | BestEffort), consumed GUCs, contract version baked in at build time. Result: optional
  `IEmbeddedSyntax` (kernel trees or adapters over foreign parsers), body-relative diagnostics in the server's
  discovery order, and `EmbeddedRegion`s (nested SQL with its parse mode, speculative dynamic SQL).
- **Host services** (`PostgresSyntaxServices`, implemented by the core, bound to effective settings): `core_yylex` over
  any `KeywordTable` (PL/pgSQL: 22 reserved words; `N''` consults the active table) with per-token deferred lexer
  diagnostics; `ParseSql` in every RawParseMode over zero-copy windows; `typeStringToTypeName`; identifier
  normalization; literal decoding; `ICatalogView` (pg_catalog types generated from the oracle + optional user view).
- **Host runtime** (core, opt-in): `EmbeddedCodeModel.Create(tree | script, registry, options)` finds sites lazily
  (statements, BEGIN ATOMIC bodies, SQL regions), decodes lazily, caches `GetCode` single-flight, and isolates
  provider calls: exceptions, timeouts and invalid output become Provider diagnostics; large-stack retry; nesting limit.
- **Resolution = server rules**: first LANGUAGE item; identifiers lexer-normalized, `Sconst` verbatim; ordinal
  case-sensitive lookup; DO → `plpgsql`, SQL-standard body → `sql`. Immutable explicit `ProceduralLanguageRegistry`
  (aliases; `WithCatalog(pg_language rows)` maps handlers to providers); 42704 only for an authoritative registry.
- **Utility checks** (no catalog needed; server order, SQLSTATEs, positions) on every CREATE FUNCTION/PROCEDURE/DO:
  conflicting options, procedure attributes, COST/ROWS/PARALLEL values, missing language or result type, missing or
  duplicate body, SQL body vs language, utility statements in BEGIN ATOMIC, extra AS item, ROWS without SETOF,
  missing DO code, no inline handler (sql, c, internal, pltcl).
- **Layers and phases**: each diagnostic has a layer (RawParser | Utility | Embedded | Advisory | Provider) and a phase
  (Validation | InlineCompilation | FirstCall | Execution). GUCs = options → tracked script SET/RESET → overrides →
  routine SET items (only if `check_function_bodies` is on, as in ProcedureCreate). With it off (pg_dump), body
  diagnostics are FirstCall-phase: still computed, but outside the default scope.
- **Positions**: exact composable `SourceMap` (Verbatim | Escape | Gap | Synthetic | Replaced; affinity; precision),
  built by the lexer's own literal routines over a struct sink (`NoMapSink` in the lexer); `$$` bodies are zero-copy
  windows. `PostgresErrorPresentation.Present(diagnostic, clientQueryText)` ports `function_parse_error_transpose`
  bug for bug. Built-in providers: `sql` (pseudo-type checks, `pg_parse_query` = DEFAULT mode, transposition), `c`
  (file + symbol), `internal` (built-in name check that ignores `check_function_bodies`).
- **PL/pgSQL = first plugin** (`PostgreSQL.Parser.PlPgSql`, public API only): `pl_scanner.c`/`pl_gram.y` port over the
  host lexer; namespace from `RoutineSignature` + trigger kind; VAR vs REC via the catalog view; fragments checked when
  `check_sql_expr` would run, in its mode, with server-identical text (INTO → UTF-8-byte-count spaces); near-line context.
- **Other PLs**: separate assemblies; wrappers via `ComposedSourceBuilder` (PL/Python `def …():\n\t`, one-line PL/Perl
  `sub { }`, PL/Tcl `proc`; PL/Tcl has no validator/inline handler). Out of scope: grammar dialects (Oracle
  `IS BEGIN … END` DDL); Oracle-like PLs with string bodies fit.
- **AOT & versioning**: explicit registration (`registry.AddPlPgSql()`), no reflection; `[assembly:
  ProceduralLanguageProvider]` feeds generated registration and an optional non-AOT loader package. The contract is
  `[Experimental("PGPL001")]` until PL/pgSQL and a non-PostgreSQL-lexer sample (PlPythonLite) pass the conformance kit.
- **Verification**: decode oracle (`prosrc` byte equality per literal form); libpq replay client
  (`tools/oracle/pg_validate_client`, all PG_DIAG fields) for utility, transposition and validator results; test-only
  `plpgsql_oracle` build (token dump, rule trace, compile-only entries); conformance kit + fault-injection providers;
  core benchmarks identical with and without a model.
- **Milestones**: **M0** Abstractions + kernel skeleton, cross-assembly `closed` smoke test, architecture tests,
  replay-client stub · **M1** keyword-table lexer, sink-generic literal routines, PL/pgSQL reserved-list token oracle ·
  **M2** kernel frozen with the tree API (perf gate) · **M6** function/DO node shapes, sites, Utility checks, decoder +
  `SourceMap`, `EmbeddedCodeModel`, sql/c/internal providers, presentation, decode/utility/transposition oracles, kit
  v1 (contract Experimental) · **M8** all RawParseModes + `typeStringToTypeName` public · **M9** fuzz/perf, script
  settings tracking, deep navigation, PlPythonLite · **M10** PL/pgSQL plugin + oracles → Abstractions 1.0 ·
  **later** loader package, PL/Python/Perl/Tcl providers, provider guide.
- **Layout**: `src/PostgreSQL.Parser.Abstractions/` (Text/ Diagnostics/ Syntax/ Languages/), core `Embedded/`,
  `src/PostgreSQL.Parser.Testing/`, `samples/PlPythonLite/`, `tools/oracle/pg_validate_client.c`.
