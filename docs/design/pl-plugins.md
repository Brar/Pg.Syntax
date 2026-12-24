# Pluggable procedural languages: merged design (`docs/design/pl-plugins.md`)

> **Normative** (plan, M0 step 2), except where the real oracle disagrees: then the oracle wins and this file is corrected in the same change. The plan ([`../plan.md`](../plan.md)) wins over this file where they disagree.
>
> Source: workflow results [03-judge-merge](../planning/workflows/pl-plugin-design/agents/03-judge-merge.md), [04-adversarial-review](../planning/workflows/pl-plugin-design/agents/04-adversarial-review.md). Where the design and a review disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.

**Base: Design B (runtime-first).** Merged in from Design A (API-first):
- a separately versioned `Pg.Syntax.Abstractions` assembly;
- a language-neutral syntax kernel that keeps the core's names;
- an authoritative registry fed by `pg_language` rows;
- a built-in type catalog;
- deep navigation and an open classification set;
- `[Experimental]` gating, validated by a sample whose lexer is not PostgreSQL's;
- an optional dynamic loader;
- SQL fragment text that is byte-identical to the server's.

Every fact below was re-verified in `origin/REL_19_STABLE` (4a80214270a). §1.7 lists the corrections to both input designs.

**Provenance** ([`../planning/decisions.md`](../planning/decisions.md)). The user decided (U): pluggable procedural languages via separate assemblies; PL/pgSQL as the first plugin, in a later phase; the package names `Pg.Syntax`, `Pg.Syntax.Abstractions` and `Pg.Syntax.PlPgSql`. The separate Abstractions package (two tiers, storage-free kernel) and the opt-in, post-parse host with its Utility checks and transposition are design proposals and review items (P/R); so is moving the PL host off the core v1 path (M10a/M10b, R). Everything else in this file is design (P) or review (R) material, not a user decision.

## 0. Answer in brief

Yes. PostgreSQL itself is pluggable at exactly this point, and this design copies its split:

1. **The core stays untouched and `raw_parser`-exact.**
   - `raw_parser()` never looks inside a routine body: `func_as` and `dostmt_opt_item` accept only `Sconst`.
   - No registry, callback or flag can reach the lexer or the parser, and `ParseOptions` carries no languages.
   - `SyntaxTree.Diagnostics` is unaffected by languages: PL diagnostics live only in the opt-in model, and nothing runs or costs anything unless the caller opts into a model.
2. **An opt-in host mirrors the server path.** The host is `EmbeddedCodeModel` in the core. It follows `CreateFunction`, `ExecuteDoStmt` and `ProcedureCreate`, plus the validators and inline handlers:
   - it finds code sites, including nested ones;
   - it resolves language names exactly like the `pg_language` lookup;
   - it runs the checks that need no catalog;
   - it decodes each body with an exact map in both directions;
   - it calls the registered provider lazily, isolated, validated and cached.
3. **Providers are separate assemblies.** They build against a small contract, the implementer tier of `Pg.Syntax.Abstractions` 1.x, whose version is independent of the core's. They get the facilities `pl_scanner.c` and `pl_gram.y` use:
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
   - `sql`, `c` and `internal` are built-in providers on the same contract and land with the PL host in M10a. They prove the contract, the mapping and the transposition before PL/pgSQL.
   - PL/pgSQL is provider #1. It lands in M10b, in its own assembly, and uses only public API.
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
  1. name parts (`DeconstructQualifiedName`, namespace.c 3373: more than 3 parts, or a first part that is not the current database), then the creation namespace (catalog);
  2. `compute_function_attributes`;
  3. language default, or the missing-language error;
  4. `SearchSysCache1(LANGNAME)` lookup and privileges (catalog);
  5. leakproof/superuser check (catalog);
  6. transforms (catalog);
  7. `interpret_function_parameter_list` (198–487): per parameter, the type lookup (catalog), then catalog-free checks positioned at the parameter;
  8. the result type: RETURNS against the OUT parameters, or no result type at all;
  9. `interpret_AS_clause`;
  10. the ROWS check;
  11. `ProcedureCreate`, whose own checks precede the validator call.
- **`compute_function_attributes` (744)** walks the items in order:
  - **AS, LANGUAGE, TRANSFORM** repeated: `errorConflictingDefElem`, 42601 "conflicting or redundant options", positioned at the repeated item (define.c).
  - **WINDOW**: the repeat check runs first; in a procedure, WINDOW then raises 42P13 "invalid attribute in procedure definition", positioned at WINDOW.
  - **Common options** (`compute_common_attribute`, 530): for volatility, STRICT, LEAKPROOF, COST, ROWS, SUPPORT and PARALLEL, the procedure check comes *before* the repeat check. SECURITY is only checked for repeats; SET is never checked.
  - **After the loop**, all unpositioned:
    - every SET/RESET item is validated against the server's GUC table (`update_proconfig_value`, 847, via `GUCArrayAdd`), whatever `check_function_bodies` is: server state;
    - COST ≤ 0 raises 22023 "COST must be positive";
    - ROWS ≤ 0 raises 22023 "ROWS must be positive";
    - COST and ROWS are stored as float4 before the test (850/858), so `COST 1e-50` fails;
    - SUPPORT is looked up in the catalog;
    - PARALLEL ∉ {safe, unsafe, restricted} raises 42601 `parameter "parallel" must be SAFE, RESTRICTED, or UNSAFE`.
- **Missing LANGUAGE.** The language is "sql" with a SQL-standard body; otherwise 42P13 "no language specified", unpositioned.
- **Language lookup** is exact and case-sensitive.
  - Identifiers arrive already downcased and truncated by the lexer; Sconst values are taken verbatim. So `LANGUAGE 'PLpgSQL'` fails while `LANGUAGE PLpgSQL` works.
  - Failure raises 42704 `language "%s" does not exist`, plus a hint when `extension_file_exists` finds an extension control file of that name on the server (whether or not it is installed).
- **Parameters** (`interpret_function_parameter_list`). Per parameter, in order, all 42P13 at the parameter's first token (`FunctionParameter` @1), after its type lookup (catalog):
  - SETOF: "functions cannot accept set arguments" (procedures: "procedures cannot accept set arguments");
  - an input parameter after a VARIADIC one: "VARIADIC parameter must be the last input parameter"; in a procedure, an output parameter after one: "VARIADIC parameter must be the last parameter";
  - a VARIADIC type without an element type: "VARIADIC parameter must be an array" (catalog);
  - a name already used by an earlier parameter, unless one of the two is IN or VARIADIC and the other OUT or TABLE: `parameter name "%s" used more than once`;
  - a default on an output parameter: "only input parameters can have default values"; the default expression is then analyzed (catalog);
  - no default after a parameter with one: an input raises "input parameters after one with a default value must also have defaults"; in a procedure, an output raises "procedure OUT parameters cannot appear after one with a default value".
- **Result type.** A RETURNS type that differs from the one the OUT parameters require (the single OUT type, or record for several) raises 42P13 "function result type must be %s because of OUT parameters" (1217, `format_type_be`). A function with neither RETURNS nor OUT/INOUT/TABLE parameters raises 42P13 "function result type must be specified". A procedure with OUT parameters returns record.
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
- **`ProcedureCreate`.** First (156–262), all unpositioned:
  - more than 100 input parameters (`FUNC_MAX_ARGS`; output parameters do not count) raises 54023 "functions cannot have more than 100 arguments";
  - a polymorphic result without a matching polymorphic input raises 42P13 "cannot determine result data type", with a DETAIL from `check_valid_polymorphic_signature` (parse_coerce.c);
  - an `internal` result without an `internal` input raises 42P13 `unsafe use of pseudo-type "internal"`, with a DETAIL;
  - both checks then run for each OUT parameter.
  
  Then come its catalog checks (an existing function, OR REPLACE changes). Finally (724–755) it always calls the validator, and applies the routine's SET items around that call only when `check_function_bodies` is on.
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
  - `plperl_validator` (plperl.c 2020–2076) always runs its pseudo-type checks first (0A000 "PL/Perl functions cannot return type %s" / "PL/Perl functions cannot accept type %s"; polymorphic types count as pseudo-types here). It compiles only if `check_function_bodies` is on.
  - `plpython3_validator` returns at once when `check_function_bodies` is off, so nothing runs unconditionally. PL/Tcl has no validator.
  - **So the checks that run unconditionally, in phase Validation, are:** sql and plpgsql, the pseudo-type checks; plperl and plperlu, the pseudo-type checks; internal, the built-in name check; c, the library load (not reproducible); plpython3u, none.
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
  - PL/pgSQL's own scanner and grammar errors use internalerrposition (in characters) with internalerrquery = body. Errors that `core_yylex` raises inside the body use `scanner_errposition`, a cursor position (§1.6). Line numbers count `\n` only.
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
  - **Validator** (`forValidator`): check_syntax on, `extra_warnings`/`extra_errors` active, callback transposes. Polymorphic types are replaced deterministically (`cfunc_resolve_polymorphic_argtypes`, funccache.c 364–416, for parameters; pl_comp.c 395–416 for the result): anyelement, anynonarray, anyenum and the anycompatible element kinds become int4, the array kinds int4[], the range kinds int4range, anymultirange int4multirange. anycompatiblemultirange is not replaced as a parameter (it then fails with 0A000 "PL/pgSQL functions cannot accept type %s") and becomes int4 as a result. Such parameters are scalar VARs, so `p.f := 1` is rejected at CREATE time.
  - **First call**: check_syntax off, no extra checks, no transposition.
  - **DO** (`plpgsql_compile_inline`, 743): name `inline_code_block`, `plpgsql_check_syntax = check_function_bodies`, no extra checks, transposes.
  - The context `compilation of PL/pgSQL function "%s" near line %d` is added only when the error has no position, or at first call.
- **SQL fragments** (pl_gram.y):
  - `read_sql_construct` keeps the verbatim text from the first token's start to the end of the last accepted token.
  - `make_execsql_stmt` (3043–3170) keeps the text from the start to the terminator and trims trailing whitespace; trailing comments stay. It replaces the INTO clause, up to the next token, with `into_end_loc − into_start_loc` spaces. Those are **byte** offsets.
  - `check_sql_expr` (3783) runs raw_parser in DEFAULT, PLPGSQL_EXPR or ASSIGN1–3 mode, and only if check_syntax is on.
  - `plpgsql_sql_error_callback` (3809) sets the internal position to `chars(body[..start]) + errpos`: `plpgsql_scanner_errposition` already adds 1 (pl_scanner.c 511–512), and the callback adds `errpos − 1`.
  - `parse_datatype` (3849) always calls `typeStringToTypeName`, then does a catalog lookup. `typeStringToTypeName` parses in RAW_PARSE_TYPE_NAME mode and rejects whitespace-only input or SETOF with 42601 `invalid type name "%s"`. Errors raised while it parses carry the CONTEXT line `invalid type name "%s"` (`pts_error_callback`, parse_type.c); its own "invalid type name" error carries none.
- **Condition names.** EXCEPTION WHEN condition names and RAISE SQLSTATEs are checked at compile time against `plerrcodes.h` (pl_comp.c 66, 2140–2212: `unrecognized exception condition "%s"`; pl_gram.y: "invalid SQLSTATE code"). `plerrcodes.h` is generated from `src/backend/utils/errcodes.txt` by `generate-plerrcodes.pl`.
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
- **Two positions.** An exact location and the position PostgreSQL prints are different values. The printed one depends on the client's query text, and on what the server raised: a cursor position (`errposition`) or an internal one (`internalerrposition` plus an internal query), relative to the statement, the body or a SQL fragment. Core-lexer errors in a body use `scanner_errposition` (scan.l 1115–1125), a body-relative cursor position that only the validator and DO callbacks transpose (pl_comp.c 212, 894–901); at first call the client gets it untransposed. Execution-time fragment errors pass `_SPI_error_callback` (spi.c 2961), which turns the cursor position into an internal one with the fragment as the internal query, or adds a `SQL statement` / `PL/pgSQL expression` / `PL/pgSQL assignment` context line when there is none.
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

Non-goals (decided by the user, U, 2026-11-05; the plan also states the first, the grammar-dialect boundary):
- outer-grammar dialects;
- executing code, doing I/O, or accessing the catalog by default;
- semantic analysis beyond what validators do syntactically;
- sandboxing: providers are trusted in-process code, and isolation is best effort.

## 3. Architecture

### 3.1 Assemblies
```
Pg.Syntax.Abstractions  (SemVer 1.x, independent of PostgreSQL majors; package-validated; IsAotCompatible)
  stable tier (frozen at M2, SourceMap once M6 implements it; 1.0 ships with core v1 in M9):
  Text/         SourceText (zero-copy windows, UTF-8 offsets), TextSpan, SourceMap, ComposedSourceBuilder, line tables
  Diagnostics/  Diagnostic, Location (open) + SourceLocation, PostgresPosition, layers, phases
  Syntax/       storage-free kernel: LanguageSyntaxTree/Node/Token (abstract navigation, opaque tokens),
                LanguageNodeOrToken, lists, LanguageSyntaxFacts, Classification
  implementer tier ([Experimental("PGPL001")] until M10b; Abstractions 1.1 removes the attribute):
  Languages/    ProceduralLanguageProvider + descriptor, ProceduralLanguageRegistry, EmbeddedParseContext/Result/
                Region/Diagnostic, EmbeddedSource, EmbeddedLocation, IEmbeddedSyntax, RoutineContext/Signature,
                SessionSettings, ICatalogView, PostgresSyntaxServices (abstract), KeywordTable, CoreTokenStream,
                SqlParseMode, StackGuard, PostgresErrorPresentation (transposition port)
        ▲
Pg.Syntax (19.x)   SQL lexer/parser/tree (plan API, unchanged names); implements PostgresSyntaxServices;
                   StringConstantDecoder (M6); Embedded/ (the opt-in PL host, M10a, implementer tier): EmbeddedCodeModel,
                   sites, Utility checks; built-in providers sql/c/internal; generated pg_catalog type + fmgr-builtin snapshots
        ▲
Pg.Syntax.PlPgSql (19.x, M10b)      public API only; depends on the core [19.0, 20.0)
Pg.Syntax.Generators (dev-only)     per-language node generator (inert without [SyntaxLanguage]); opt-in registration
Pg.Syntax.Testing (not packed)      conformance kit (framework-agnostic + xunit.v3 adapter), fault-injection providers
Pg.Syntax.Languages.Loading         optional dynamic loader (later, after M10b; RequiresUnreferencedCode/RequiresDynamicCode)
samples/PlPythonLite (M10a)         tokenizer-level provider with a non-PostgreSQL lexer; validates the contract before the
                                    implementer tier leaves [Experimental]
```
**Dependency rules:**
- The core references only Abstractions.
- Providers reference Abstractions, plus the core only for typed SQL trees. A provider that references the core pins `[19.0, 20.0)` and declares that major (§17).
- No stable-tier member exposes an implementer-tier type unless the member carries the same `[Experimental]` attribute; an architecture test enforces it.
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
namespace Pg.Syntax.Text;    // stable tier; SourceMap and ComposedSourceBuilder freeze once M6 implements them

public sealed class SourceText
{
    public static SourceText From(string text);
    public SourceText Window(TextSpan span);                   // zero-copy; nested windows flatten to (buffer, start, length)
    public int Length { get; }
    public char this[int index] { get; }
    public ReadOnlySpan<char> AsSpan();
    public ReadOnlySpan<char> AsSpan(TextSpan span);
    public override string ToString();                         // cached; no copy for whole-string windows
    public TextLineCollection Lines { get; }                   // CRLF, CR or LF (the plan's text layer); built once, on first use (syntax-tree.md §8)
    public int ToPostgresPosition(int offset);                 // 1-based code points (cursorpos semantics)
    public int FromPostgresPosition(int position);
    // With PL/pgSQL (M10b), not built yet:
    public int GetUtf8Offset(int offset);                      // UTF-8 bytes before offset; a lone surrogate counts as U+FFFD (3 bytes)
    public int GetUtf8Length(TextSpan span);                   // same rule; PL/pgSQL locations, INTO blanking and line lookup count bytes
}
// PL/pgSQL counts lines by LF alone (plpgsql_location_to_lineno). That is one function of the PL/pgSQL package, not a second
// kind of line here (P, 2026-12-24; the first design had GetLines(LineBreaks)).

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
namespace Pg.Syntax.Diagnostics;    // stable tier

public enum DiagnosticSeverity : byte { Error, Warning, Notice }   // the plan's set; library-only diagnostics set IsPostgresCompatible = false.
                                                                   // Info stays reserved for PostgreSQL's INFO elevel (an additive member)
public enum DiagnosticLayer : byte { RawParser, Utility, Embedded, Advisory, Provider }
public enum EmbeddedPhase : byte { Validation, InlineCompilation, FirstCall, Execution }

public sealed class Diagnostic                     // the plan's record, generalized; core diagnostics are Layer = RawParser (§11)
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
public enum PostgresPositionKind : byte { None, Cursor /* errposition: field P */, Internal /* internalerrposition: field p */ }
public enum PostgresPositionBase : byte { Statement /* the host statement text */, Body /* prosrc */, Fragment /* a PL SQL fragment */ }
public readonly record struct PostgresPosition(PostgresPositionKind Kind, int Position, PostgresPositionBase Base)  // 1-based code points
{
    public string? InternalQuery { get; init; }                    // Base = Fragment only: the server-identical fragment text (field q)
}

public enum LocationKind : byte { None, Source, Embedded }
public abstract class Location                    // open, not `closed`: later kinds (a pg_proc row, a psql include file) are
{                                                 // additive within 1.x; consumers must handle unknown kinds
    public static Location None { get; }
    public abstract LocationKind Kind { get; }
    public abstract SourceLocation? HostLocation { get; }          // exact span in the root text, through all maps
}
public sealed class SourceLocation : Location { public LanguageSyntaxTree Tree { get; } public TextSpan Span { get; } }
```
```csharp
namespace Pg.Syntax.Languages;      // implementer tier: [Experimental("PGPL001")] until M10b

public sealed class EmbeddedLocation : Location   // Kind = Embedded
{
    public EmbeddedSource Source { get; }
    public TextSpan Span { get; }                                  // in Source.Text
    public MapPrecision Precision { get; }
    public Location Parent { get; }                                // host literal, or the enclosing embedded location
    public LinePositionSpan GetLineSpan();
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
**What `PostgresPosition` records** is the position the server reports, except that transposition (`function_parse_error_transpose`) is left to `Present`:
- **Utility errors:** Cursor/Statement, or None.
- **raw_parser and core-lexer errors in a body:** Cursor/Body.
- **PL grammar errors and checked fragments:** Internal/Body.
- **Execution-time fragment errors:** Internal/Fragment, with the fragment text as `InternalQuery`. Unpositioned ones carry the SPI context line (`SQL statement "%s"`, `PL/pgSQL expression "%s"` or `PL/pgSQL assignment "%s"`) in `Context`.
- **Elsewhere**, providers record what their server code raises (for example `sql` at first call, §13).

**What `Present` does:**
- **Body positions (Cursor or Internal) in phase Validation or InlineCompilation:** it runs the `function_parse_error_transpose` port. A unique match gives StatementPosition. Anything else gives InternalPosition plus InternalQuery = prosrc.
- **Otherwise it emits the fields as raised:**
  - Cursor/Statement maps into `clientQueryText`;
  - Cursor/Body (FirstCall) is sent untransposed: a body-relative StatementPosition, which psql shows against the calling statement;
  - Internal/Body gives InternalPosition plus InternalQuery = prosrc; Internal/Fragment gives InternalPosition plus InternalQuery = the fragment text;
  - `Context` carries the context lines the server adds, including the SPI context.
- **Nested sites** are presented with internal positions, because their real client text is the statement that invokes them, which is unknown statically.

`Location.HostLocation` always gives the true position.

## 5. Syntax kernel (Abstractions) and the core tree
```csharp
namespace Pg.Syntax.Syntax;    // assembly Pg.Syntax.Abstractions; stable tier: a storage-free kernel

// No token storage here. Each language's TokenData (the layout of docs/design/syntax-tree.md), token table, missing-token
// side table, skip log and node token indices are generated `internal` in that language's own assembly. Kind is a
// language-defined ushort; Aux carries per-language data (SQL: bracket partner, integer value, UESCAPE char;
// PL/pgSQL: T_DATUM/T_WORD/T_CWORD + datum number).

public enum SyntaxCategory : byte { Other, Statement, Expression, Declaration, Block, Clause, TypeReference, Name, Literal, List }

public abstract class LanguageSyntaxFacts                  // generator-emitted, one per language
{
    public abstract string LanguageName { get; }           // "sql", "plpgsql"
    public abstract string GetKindName(ushort rawKind);    // persist names, never raw numbers
    public abstract SyntaxCategory GetCategory(ushort rawKind);
    public abstract Classification Classify(LanguageSyntaxToken token);   // with its parent: a keyword used as a name classifies by its slot
}

public abstract class LanguageSyntaxTree : IEmbeddedSyntax
{
    protected LanguageSyntaxTree(LanguageSyntaxFacts facts, SourceText text);                            // root; trivial
    [Experimental("PGPL001")]
    protected LanguageSyntaxTree(LanguageSyntaxFacts facts, SourceText text, EmbeddedSource embedding); // embedded: the source, not the context
    public LanguageSyntaxFacts Facts { get; }
    public SourceText Text { get; }
    public virtual TextSpan Span { get; }                               // the part of Text that the tree covers; mostly all of it
    [Experimental("PGPL001")] public EmbeddedSource? Embedding { get; }   // null: root document or standalone body
    public abstract LanguageSyntaxNode Root { get; }
    public abstract ImmutableArray<Diagnostic> Diagnostics { get; }      // RawParser layer: this tree's own text (§11)
    public LanguageSyntaxToken FindToken(int position);                  // not virtual: a token is a struct, so a language adds a typed
    protected abstract LanguageSyntaxToken FindTokenCore(int position);  // `new FindToken` and implements this (M0 step 4)
    // Implementer tier ([Experimental("PGPL001")]): a protected factory makes a token from (parent, opaque handle), and the
    // token's members dispatch to protected abstract members of the owning tree that take the handle. No other member sees it.
    // IEmbeddedSyntax (implementer tier): ToSource = identity, IsFullFidelity = true, Classify = tokens + lazily scanned trivia via Facts
}

public abstract class LanguageSyntaxNode
{
    protected LanguageSyntaxNode();                        // trivial: the base holds no storage and no token indices
    public abstract LanguageSyntaxTree SyntaxTree { get; } // abstract navigation; each language implements it over its own storage
    public abstract LanguageSyntaxNode? Parent { get; }
    public abstract ushort RawKind { get; }
    public string KindName { get; }
    public SyntaxCategory Category { get; }
    public abstract TextSpan Span { get; }
    public abstract TextSpan FullSpan { get; }
    public ChildSyntaxList ChildNodesAndTokens();
    public IEnumerable<LanguageSyntaxNode> Ancestors();
    public DescendantEnumerator DescendantNodesAndTokens(TextSpan? within = null);   // iterative
    public abstract LanguageSyntaxToken FindToken(int position);
    public string ToFullString();
    protected internal abstract int SlotCount { get; }                                // generator-emitted
    protected internal abstract LanguageNodeOrToken GetSlot(int index);
}

public readonly struct LanguageSyntaxToken : IEquatable<LanguageSyntaxToken>  // opaque: parent + private handle; members dispatch through the owning tree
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
```
```csharp
namespace Pg.Syntax.Languages;    // implementer tier: [Experimental("PGPL001")] until M10b

/// The minimum a provider's syntax offers. Kernel trees implement it; third parties may adapt any immutable model.
public interface IEmbeddedSyntax
{
    SourceText Text { get; }
    SourceMap ToSource { get; }        // to the provider's input text (context.Source.Text); identity unless composed
    bool IsFullFidelity { get; }
    void Classify(TextSpan span, ICollection<ClassifiedSpan> output) { }
}

public sealed class StackGuard { public bool TryEnter(); public void Exit(); public int Depth { get; } }   // one per Parse call, one thread (§10.2)
```
```csharp
namespace Pg.Syntax.Syntax;    // assembly Pg.Syntax: the plan's API with unchanged names

public sealed partial class SyntaxTree : LanguageSyntaxTree        // Diagnostics = RawParser layer (this tree's text) only
{
    public override SyntaxNode Root { get; }                        // covariant: RootSyntax, TypeName or PL/pgSQL-mode root
}
public abstract partial class SyntaxNode : LanguageSyntaxNode     // C# 15 `closed`, as the plan specifies
{
    public SyntaxKind Kind { get; }                                 // field-backed
    public sealed override ushort RawKind => (ushort)Kind;
    public sealed override SyntaxTree SyntaxTree { get; }           // sealed covariant overrides over the core's own fields:
    public sealed override SyntaxNode? Parent { get; }              // typed access stays non-virtual, as in Roslyn's CSharpSyntaxNode
}
public readonly partial struct SyntaxToken                          // opaque; (SyntaxNode parent, int handle) inside, unchanged
{
    public static implicit operator LanguageSyntaxToken(SyntaxToken token);
}
```
- **No storage in the contract.** The kernel holds no storage, so the plan's v2-readiness rule holds across the plugin contract: it exposes embedded trees and source maps, never token storage. An architecture test checks that no public member mentions a storage type or a token index, and that opaque handles appear only in implementer-tier members. `CoreTokenStream` (§9) is a lexer-service result for providers, not tree storage; its stream positions stay in the implementer tier.
- **Generator.** The generator becomes per-language, configured by `[assembly: SyntaxLanguage("plpgsql", KindEnum = "PlPgSqlSyntaxKind", NodeBase = typeof(PlPgSqlSyntaxNode), NodeOrToken = typeof(PlPgSqlNodeOrToken))]`. The kind enum is named by a string, because the generator emits it and attribute arguments cannot reference generated symbols (M0 step 4). It ships as the separate development-only package `Pg.Syntax.Generators`, never as an analyzer inside Abstractions. For each language it emits:
  - nodes and a typed token struct;
  - the language's token storage (TokenData, token table, node token indices), `internal` to that language's assembly;
  - facts, visitors and walkers;
  - keyword tables from vendored headers, with byte-identity tests;
  - an append-only kind manifest.
- **Typed access.** Typed, exhaustive access stays per language. Generic tools use the kernel.
- **Cross-assembly cost.** Kernel members live outside the core's ReadyToRun version bubble and cannot be inlined across it. With the storage-free kernel the base constructors are trivial; Abstractions is included in the R2R version bubble or composite image, and the M2 perf gate runs under JIT, R2R and NativeAOT.

## 6. Core seams (cheap now, used later)
- **M1:**
  - The lexer is generic over a struct keyword-lookup strategy. SQL keeps its generated perfect hash; `KeywordTable` serves any other list. The `N''` rule consults the active table.
  - The literal routines are generic over a struct sink: `NoMapSink` in the lexer (zero cost), a recording sink in the decoder. An invariant test checks `decoded == token.ValueText`.
  - An unfiltered `core_yylex`-level token stream exists for the host services. It carries per-token deferred lexer diagnostics, including truncation NOTICEs.
  - The M1 lexer benchmark records MB/s and B/token at exit, with the parameterized keyword lookup in place, against the ≥ 300 MB/s estimate.
- **M2.** The stable tier (the kernel's consumer API, text, diagnostics) is frozen together with the tree API at the M2 API review, after the toy-language kernel check (§17). `SourceMap` freezes only after M6 implements it.
- **M6 node shapes** (only what the grammar and lexer own; the PL host itself is M10a):
  - `CreateFunctionStatementSyntax.Options` is an ordered option list that keeps duplicates. Its elements follow the plan's versioning policy (DefElem-style alternatives modeled generically, as keyword tokens plus an optional value); the node names are those of docs/grammar-spec (chunk 07).
  - The AS item keeps its SCONST tokens: the body (or the object file), and the optional comma and link symbol.
  - The LANGUAGE item keeps the name token (`NonReservedWord_or_Sconst`), whether identifier, keyword or string.
  - `DoStatementSyntax.Items` keeps every item (chunk 08).
  - Sconst stays a SCONST token, never an extra node, so no core user pays per string literal. Its UESCAPE clause is `UescapeClauseTrivia` on the token, per syntax-tree.md, and the decoder works from the token.
- **M8.** Every RawParseMode gets a public parse entry point over `SourceText` windows. Positions are window-relative, and parsing never throws.
- **Not done.** `ParseOptions` gains no language member, and the parser records no sites.

## 7. Sites, resolution, Utility checks, routine context, settings

### 7.1 Site discovery (core)
- **What a site is.** Every CREATE FUNCTION/PROCEDURE with at least one AS item, and every DO with at least one string, is a site: a site requires a body string. `DO LANGUAGE x` without a string is no site; it only gets D2 (§7.3).
- **Where the walk looks.** It visits top-level statements and recurses into BEGIN ATOMIC bodies (`IsNested`). Sites inside analyzed code come from regions (§10). `BadStatementSyntax` never yields a site.
  - **BEGIN ATOMIC-nested sites are unreachable** (`IsUnreachable`): the host routine fails with U10 (0A000) first, so PostgreSQL never validates them (§1.1).
  - **Region-nested sites** are validated only when the outer routine runs, so they take the outer routine's Execution phase (§10.1).
- **Cost.** The walk is O(statements), allocates nothing when there are no sites, and runs only when `Sites` is first read.
- **Host errors.** `HostStatementHasErrors` follows psql's one-statement-at-a-time semantics. With `AtomicQueryString` (one simple-query string), any raw_parser error blocks every site.
```csharp
namespace Pg.Syntax.Embedded;   // core; implementer tier ([Experimental("PGPL001")] until M10b)

public enum LanguageNameOrigin : byte { Explicit, DefaultForDo, ImplicitSql, Missing }

public sealed class EmbeddedCodeSite                          // pure syntax: no registry, no settings
{
    public static bool TryCreate(StatementSyntax statement, [NotNullWhen(true)] out EmbeddedCodeSite? site);  // false without a body string
    public EmbeddedSiteKind Kind { get; }                     // RoutineBody | InlineBlock
    public StatementSyntax Statement { get; }                 // CreateFunctionStatementSyntax | DoStatementSyntax
    public string? LanguageName { get; }                      // exact pg_language lookup key (§7.2)
    public LanguageNameOrigin LanguageNameOrigin { get; }
    public SyntaxToken? LanguageNameToken { get; }            // name token of the first LANGUAGE item (later ones are U2/D1 errors)
    public SyntaxToken Body { get; }                          // SCONST token: first AS item / first DO string
    public SyntaxToken? LinkSymbol { get; }                   // SCONST token: AS 'obj_file', 'link_symbol'
    public RoutineSignature? Signature { get; }               // null for DO
    public bool IsNested { get; }
    public bool IsUnreachable { get; }                        // nested in a BEGIN ATOMIC body: U10 fails the host first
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
- **Existence and presence.** Where the registry has a `CatalogLanguage` row for the name, the row decides that the language exists and gives the *effective* validator and inline-handler presence; for example, `CREATE LANGUAGE x HANDLER plpgsql_call_handler` without VALIDATOR never validates. When the catalog is authoritative, the rows alone decide: a provider registered for a language the database lacks does not make it exist.
- **Providers** come from registrations only. For a row, it is the provider whose `HandlerFunctions` contains the row's handler, else a registration or alias of that name. Without a row (only in a non-authoritative registry), it is a registration or alias of that name, with its descriptor's default presence.
- **Results:**
  1. A name with a provider resolves.
  2. A row without a matching provider means the language exists but cannot be analyzed: `NoProvider`, and nothing is reported.
  3. Otherwise the result is `UnknownLanguage`. It is reported as 42704 only if the registry is authoritative. The hint ("Use CREATE EXTENSION to load the language into the database.") is added when a registered descriptor lists the name in `ExtensionNames`. This approximates the server's `extension_file_exists`, which tests for an extension control file on the server, not for an installed extension.
- **Authoritative script tracking.** When the registry is authoritative, a script model also tracks, in order:
  - `CREATE [TRUSTED] LANGUAGE x HANDLER h [INLINE i] [VALIDATOR v]`;
  - parameterless `CREATE LANGUAGE x` and `CREATE EXTENSION x`, with names taken from `ExtensionNames`;
  - the matching DROPs.

### 7.3 Utility checks (catalog-free; server order, messages, SQLSTATEs and positions)
These checks run for every CREATE FUNCTION/PROCEDURE/DO, whether or not it is a site. The catalog and GUC steps between them (the rows marked —, and the steps called "not modeled" inside a row) are assumed to succeed and are not modeled. Rows are in server order; the IDs are stable labels, so U13–U15 sit where the server runs them. The type-identity checks (U6, U9, U15) use the catalog view (§7.4); a type it cannot resolve passes. Messages that name a type use `FormatType` (§9). A Utility error stops the pipeline (`UtilityError`).

| # | CREATE FUNCTION / PROCEDURE check | SQLSTATE | Position |
|---|---|---|---|
| U1 | function name with more than 3 parts: "improper qualified name (too many dotted names): %s" | 42601 | none |
| — | three-part name whose first part is not the current database: "cross-database references are not implemented: %s" (needs the current database name); then the creation namespace and its privilege: not modeled | 0A000 | none |
| U2 | options in order: AS, LANGUAGE, TRANSFORM, SECURITY repeated → "conflicting or redundant options"; WINDOW repeated (checked first), then in a procedure → "invalid attribute in procedure definition"; volatility, STRICT, LEAKPROOF, COST, ROWS, SUPPORT, PARALLEL in a procedure (checked before their repeat) → invalid attribute, else repeated → conflicting | 42601 / 42P13 | the item |
| — | SET/RESET items validated against the server's GUC table (`update_proconfig_value`), whatever `check_function_bodies` is: server state, not modeled | | |
| U3 | COST ≤ 0 → "COST must be positive"; ROWS ≤ 0 → "ROWS must be positive"; both compared after conversion to float4, so `COST 1e-50` fails | 22023 | none |
| — | SUPPORT function lookup: catalog, not modeled | | |
| U4 | PARALLEL not safe/unsafe/restricted → `parameter "parallel" must be SAFE, RESTRICTED, or UNSAFE` | 42601 | none |
| U5 | no LANGUAGE and no SQL-standard body → "no language specified" | 42P13 | none |
| — | language lookup (42704 only with an authoritative registry, §7.2); privileges, leakproof, transforms: not modeled | | |
| U13 | per parameter, in order (§1.2), after its type lookup (not modeled): SETOF → "functions cannot accept set arguments" / "procedures cannot accept set arguments"; an input after VARIADIC → "VARIADIC parameter must be the last input parameter"; in a procedure, an output after VARIADIC → "VARIADIC parameter must be the last parameter"; VARIADIC without an element type → "VARIADIC parameter must be an array" (catalog, not modeled); a repeated name under the IN/OUT pairing rules → `parameter name "%s" used more than once`; a default on an output → "only input parameters can have default values" (the default expression's analysis is not modeled); an input without a default after one with → "input parameters after one with a default value must also have defaults"; in a procedure, an output after a default → "procedure OUT parameters cannot appear after one with a default value" | 42P13 | the parameter |
| U6 | after the RETURNS type lookup (not modeled): RETURNS differs from the type the OUT parameters require → "function result type must be %s because of OUT parameters"; neither RETURNS nor OUT/INOUT/TABLE parameters → "function result type must be specified" | 42P13 | none |
| U7 | neither AS nor SQL-standard body → "no function body specified"; both → "duplicate function body specified" | 42P13 | none |
| U8 | SQL-standard body with language other than sql → "inline SQL function body only valid for language SQL" | 42P13 | none |
| U9 | SQL-standard body with a polymorphic parameter (catalog view) → "SQL function with unquoted function body cannot have polymorphic arguments" | 42P13 | none |
| U10 | first utility statement in a SQL-standard body → "%s is not yet supported in unquoted SQL function body" (command tag; assumes the preceding statements analyze) | 0A000 | none |
| U11 | two AS items and language other than c → `only one AS item needed for language "%s"` | 42P13 | none |
| U12 | ROWS on a function that is not SETOF/TABLE → "ROWS is not applicable when function does not return a set" | 22023 | none |
| U14 | ProcedureCreate: more than 100 input parameters → "functions cannot have more than 100 arguments" | 54023 | none |
| U15 | ProcedureCreate, for the result and then each OUT parameter: polymorphic without a matching polymorphic input → "cannot determine result data type"; `internal` without an `internal` input → `unsafe use of pseudo-type "internal"`; each with its DETAIL | 42P13 | none |
| — | ProcedureCreate's catalog checks (an existing function, OR REPLACE changes), then the validator (§10.1) | | |

| # | DO check | SQLSTATE | Position |
|---|---|---|---|
| D1 | repeated string or LANGUAGE → "conflicting or redundant options" | 42601 | the item |
| D2 | no string → "no inline code specified" | 42601 | none |
| D3 | language = LANGUAGE value, else plpgsql; lookup as in §7.2 | | |
| D4 | no effective inline handler (sql, c, internal, pltcl, or per catalog row) → `language "%s" does not support inline code execution` | 0A000 | none |

The first Utility error is PostgreSQL's first error unless a catalog or GUC step fails first. The gates exclude catalog- and GUC-dependent cases, and utility-order replay vectors cover every numbered check, each parameter check included (§18).

### 7.4 Routine context and settings (Abstractions)
```csharp
namespace Pg.Syntax.Languages;    // implementer tier: [Experimental("PGPL001")] until M10b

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
    public static RoutineContext Create(RoutineSignature? signature, SessionSettings settings, ICatalogView catalog);
                                                     // public: derives the members below as the host does (standalone use, resolvers)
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
    bool IsTypeVisible(CatalogType type, SessionSettings settings) => true;   // TypeIsVisible: FormatType qualifies invisible types
}
public enum TypeKind : byte { Base, Composite, Domain, Enum, Pseudo, Range, Multirange }
public readonly record struct CatalogType(uint Oid, string Schema, string Name, TypeKind Kind, TypeKind BaseKind, bool IsPolymorphic);
```
- **Signature.** The core builds `RoutineSignature` syntactically from the CREATE FUNCTION node, and resolves `TypeIdentity` through the catalog view.
- **Built-in catalog view** (core): a snapshot of pg_catalog types, generated from the oracle's freshly initialized database. It includes catalog and view rowtypes, which pg_type.dat lacks.
- **Overrides.** The `IRoutineContextResolver` core option lets catalog-aware tools override any fact.
- **Effective settings** are built in this order:
  1. `options.Settings`.
  2. Tracked top-level SET, SET LOCAL, RESET and RESET ALL statements earlier in the script. Only these GUCs are tracked: `check_function_bodies`, and every provider's `ConsumedSettings`. SET LOCAL lasts until the end of the enclosing transaction block and has no effect outside one. This tracking is approximate, and documented as such.
  3. `options.SettingOverrides`. For example, a linter checking pg_dump output can force `check_function_bodies = on`.
  4. The routine's SET items, applied only if `check_function_bodies` is on at that point, as ProcedureCreate does. The result is `Settings`.
  
  `CallSettings` always applies the SET items.
- **`backslash_quote` is never tracked here.** It never changes a decoded value; it only decides whether a backslash-quote escape is a lexer error, which belongs to the RawParser layer of the tree that was lexed. So the decoder uses the host tree's own lexer settings (`ParseOptions.BackslashQuote`, which `SqlScript` tracks per segment), and the services lex a body with that same value, changed only by the routine's SET items (step 4). Standalone bodies take it from `Settings`.

## 8. Body decoding and presentation

| Form | Value | Map |
|---|---|---|
| `$tag$…$tag$` | verbatim | identity; the value is a zero-copy window of the host text, unless the span holds a lone surrogate: then the value is materialized with U+FFFD in its place (same length, still the identity map), as the core lexer reads it |
| `'…'` | `''` → `'` | Verbatim runs, `Escape(2→1)` per `''`, a `Gap` per continuation (LF/CR/CRLF, `--` comments) |
| `E'…'` | scan.l escapes | `Escape` per sequence. Octal/hex bytes accumulate until a UTF-8 code point completes and form **one** segment (`\303\244` → `ä`, 8→1). `\uXXXX` is 6→1, a surrogate pair 12→2, `\UXXXXXXXX` 10→1 or 2 |
| `U&'…' [UESCAPE 'c']` | two stages | stage 1 is the same as `'…'`. Stage 2 runs on the intermediate string: `cXXXX` 5→1/2, `c+XXXXXX` 8→1/2, `cc` 2→1. The result is `stage2.Then(stage1)`. The UESCAPE tokens lie outside the content |

- **Decoder.** `StringConstantDecoder` (core, M6) works from the SCONST token, never from a node. It runs the lexer's own literal routines over a recording sink, with the host tree's own lexer settings (`ParseOptions.BackslashQuote`); it never consults tracked GUCs, so `decoded == token.ValueText` always holds. Its public surface uses stable-tier types only (a token in; `SourceText` and `SourceMap` out); `EmbeddedSource` wraps the result in the PL host (M10a).
- **Undecodable literals.** A literal with lexer errors never decodes; its status is `UndecodableLiteral`, and the raw_parser diagnostic already exists.
- **Encoding.** The server encoding is UTF-8, as in the oracle. A lone surrogate reaches the server as U+FFFD, which is why the `$$` value is materialized with it.
- **`EmbeddedSource`** carries:
  - `Text` (prosrc, exactly as PostgreSQL stores it; a lone surrogate is U+FFFD there);
  - `MapToParent`, and `MapToRoot` (composed lazily);
  - `Parent`, `HostTree` and `HostLiteralSpan`;
  - `Form` (DollarQuoted / Standard / Extended / Unicode), `DollarTag` and `Depth`.
- **Standalone bodies.** For pg_proc.prosrc and similar sources, use `EmbeddedCodeModel.ParseStandalone(…)`. The map is the identity, and presentation gives internal positions only.

## 9. Provider contract (Abstractions)
```csharp
namespace Pg.Syntax.Languages;    // implementer tier: [Experimental("PGPL001")] until M10b

public static class EmbeddedContract
{
    public const int Major = 1, Minor = 0;               // compile-time: baked into each provider (below)
    public static Version RuntimeVersion { get; }        // not const: the version of the Abstractions assembly actually loaded
}

public abstract class ProceduralLanguageProvider
{
    /// Default arguments are compile-time constants baked into the provider's base-constructor call, so the host
    /// learns which contract version the provider was compiled against, without reflection. Registration compares it
    /// with EmbeddedContract.RuntimeVersion and rejects only a different major; features are probed via GetService.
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
    public int CoreMajor { get; init; }                                     // providers that reference the core: the core major they
                                                                            // were built against (PostgresLanguages.CoreMajor, a const: 19); 0 = none
    public string ProviderVersion { get; init; } = "";
}

public sealed class EmbeddedParseContext            // host-created, or CreateStandalone; immutable; sealed so it grows additively
{
    /// Public factory for the kit, provider unit tests and standalone parsing: an identity-mapped EmbeddedSource without a host.
    public static EmbeddedParseContext CreateStandalone(SourceText body, LanguageRegistration language, RoutineContext routine,
        PostgresSyntaxServices services, EmbeddedPhase phase = EmbeddedPhase.Validation,
        EmbeddedSiteKind siteKind = EmbeddedSiteKind.RoutineBody, CancellationToken cancellationToken = default);
    public EmbeddedSource Source { get; }
    public EmbeddedSiteKind SiteKind { get; }
    public EmbeddedPhase Phase { get; }              // Validation | InlineCompilation | FirstCall (§10.1)
    public LanguageRegistration Language { get; }    // matched name, trusted flag, effective validator/inline flags
    public RoutineContext Routine { get; }
    public LanguageSyntaxNode? HostNode { get; }     // the CREATE FUNCTION/DO statement, or the owning provider node
    public PostgresSyntaxServices Services { get; }  // bound to the effective settings
    public int NestingDepth { get; }                 // MaxNestingDepth alone bounds depth across levels; no shared recursion budget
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
    public PostgresPosition? PostgresPosition { get; init; }      // what the server raised (§4); default: Internal/Body at Span.Start
                                                                  // (code points), None without a Span; set it where the server differs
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
{                                               // public factory in the core: PostgresLanguages.CreateServices(settings) (§16)
    public abstract int ServerVersionNum { get; }                                     // 190000
    public abstract KeywordTable SqlKeywords { get; }                                 // kwlist.h (499)
    public abstract SqlKeywordCategory? GetSqlKeywordCategory(ReadOnlySpan<char> word); // kwlist.h category; null: not a keyword
    public abstract CoreTokenStream Tokenize(SourceText text, KeywordTable keywords); // core_yylex; no base_yylex filter
    public abstract LanguageSyntaxTree ParseSql(SourceText text, SqlParseMode mode); // raw_parser(text, mode); core SyntaxTree
    public abstract TypeStringResult ParseTypeString(SourceText text);              // typeStringToTypeName incl. "invalid type name"
    public abstract string NormalizeIdentifier(ReadOnlySpan<char> identifier, out bool truncated);  // downcase_truncate_identifier
    public abstract string QuoteIdentifier(ReadOnlySpan<char> identifier);          // quote_identifier, over the keyword categories
    public abstract string FormatType(CatalogType type, ICatalogView catalog, int typmod = -1);
                    // format_type_be / format_type_with_typemod: SQL names (int4 → integer), quoting, and schema
                    // qualification of types the catalog view reports invisible
    public virtual object? GetService(Type serviceType) => null;                    // host features are probed here, never by version
}
public enum SqlKeywordCategory : byte { Unreserved, ColumnName, TypeFunctionName, Reserved }
public sealed record TypeStringResult(LanguageSyntaxTree Tree, TypeReference? Type, ImmutableArray<Diagnostic> Diagnostics);
                    // errors raised while parsing carry the CONTEXT line `invalid type name "%s"` (pts_error_callback)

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
4. **Linear time and stack safety.** Use a `StackGuard` created per `Parse` call and used by one thread, or `TryEnsureSufficientExecutionStack`, and observe cancellation. The host retries on a large stack (§10.2).
5. **Diagnostics.**
   - Spans are in `Source.Text`, and diagnostics come in PostgreSQL discovery order.
   - For `Exact` and `CatalogDependent` providers, the first Error equals the one the validator or inline handler raises.
   - Quirks are expressed through `PostgresPosition` overrides.
6. **Nested code only as `EmbeddedRegion`s.** Never splice tokens into the host. The same characters may be tokenized twice, with PL keywords and then with core keywords, exactly as PostgreSQL does; the deepest tree wins.
7. **No code execution.**

## 10. Host runtime (core)
```csharp
namespace Pg.Syntax.Embedded;    // core, M10a; implementer tier ([Experimental("PGPL001")] until M10b)

public sealed class EmbeddedCodeModel
{
    // Create and ParseStandalone throw ArgumentException for a registration whose descriptor declares another core major (§17).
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
    NoProvider,                 // the language exists (catalog row) but no registered provider handles it (§7.2)
    Unreachable,                // nested in a BEGIN ATOMIC body: U10 fails the host first; analyzed only with AnalyzeUnreachable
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
    public Exception? ProviderException { get; }              // ProviderFailed with CaptureProviderExceptions only; never rethrown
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
    public bool CaptureProviderExceptions { get; init; }       // provider development: keep the caught exception on the result
}
public interface IRoutineContextResolver { RoutineContext Resolve(EmbeddedCodeSite site, RoutineContext syntacticContext); }
```
Usage:
```csharp
var registry = PostgresLanguages.BuiltIn.AddPlPgSql().With(new PlPythonProvider());
var tree  = SyntaxTree.Parse(SourceText.From(sql));        // unchanged; its Diagnostics never hold PL diagnostics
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
| language exists (catalog row), no provider | none | `NoProvider` |
| nested in a BEGIN ATOMIC body | none | `IsNested`, `Unreachable`: the host routine fails with U10 (0A000) first; analyzed only with `AnalyzeUnreachable`, shown only with `DiagnosticScope.Unreachable` |
| nested in an SQL region of analyzed code | as above | `IsNested`; PostgreSQL validates it only when the outer routine runs, so its diagnostics carry the outer routine's Execution phase; shown only with `DiagnosticScope.Nested` |

`AnalyzeUnreachable` runs the provider even where PostgreSQL would stop first. Those results are flagged and appear only with `DiagnosticScope.Unreachable`.

### 10.2 Laziness, threading and isolation
- **Laziness.**
  - With no model, nothing in the lexer or parser runs, so there is no cost at all.
  - Decoding happens per site, on first request. A `$$` body allocates only the `EmbeddedSource` (plus one string if it holds a lone surrogate); quoted forms allocate one string and a segment array.
  - First-party SQL fragments are windows, except where PostgreSQL rewrites the text (INTO).
- **Immutability.** All inputs and results are immutable. Lazy caches publish with `Interlocked.CompareExchange`.
- **Single flight per site:**
  - One thread runs the provider, and the others wait.
  - A run cancelled by its own caller is not cached, and a waiter re-runs it with its own token.
  - A timeout (cooperative, through a linked token) yields a Provider diagnostic, which is not cached.
  - Completed slots are read lock-free.
- **No re-entrancy.** `EmbeddedParseContext` exposes no model, so a provider cannot call back into the cache and deadlock. Nested models are separate objects.
- **Large stacks.** The host and the core parser share one large-stack executor (the core's fallback for C# stack safety: 256 MB on 64-bit, 64 MB on 32-bit), and it is re-entrant:
  - a call already on a large-stack thread runs inline, so a provider's `Services.ParseSql` never queues for a second slot;
  - no thread waits for a slot while holding one.
  
  Recursion guards are created per `Parse` call and used by one thread; the context carries none. `MaxNestingDepth` alone bounds depth across nesting levels, which run lazily on other stacks.
```csharp
EmbeddedCode Run(Slot slot, EmbeddedParseContext context)
{
    EmbeddedParseResult result;
    try { result = slot.Registration.Provider.Parse(context); }
    catch (OperationCanceledException) when (CallerToken.IsCancellationRequested) { throw; }   // caller's choice; not cached
    catch (InsufficientExecutionStackException) when (!LargeStack.IsCurrentThread)            // once, on the shared executor;
        { return LargeStack.Run(() => Run(slot, context)); }                                  // already there: ProviderFailed below
    catch (Exception ex) { return ProviderFailed(slot, ex); }   // never rethrown; kept on the result only with CaptureProviderExceptions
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
| RawParser | the parse diagnostics of the owning tree's own text: raw_parser's for the host text, or for a body tree's text | that tree's `Diagnostics` only |
| Utility | CreateFunction/ExecuteDoStmt checks before the language runs (§7.3) | `EmbeddedCode.UtilityDiagnostics`, model |
| Embedded | what the validator, inline handler, first-call compile or execution reports; `Phase` says when. `EmbeddedCode` re-layers all provider output as Embedded (Advisory when `IsAdvisory`), including a body tree's own RawParser diagnostics | `EmbeddedCode.Diagnostics`, model |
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
  - **Open conflict** (plan, to settle at the M2 API review, not in v2): the v2 design's `ExtensionSyntaxNode` seam versus these separate embedded trees. A closed `SyntaxNode` cannot gain the seam within 19.x, so either v1 reserves the member, or v2 commits to separate trees. This file assumes separate trees and does not decide the question.
- **Classification** (`model.Classify`): the deepest syntax wins.
  - Inside a host literal, `Escape` segments are `string.escape`, and quotes and dollar tags are `string.delimiter`.
  - `Gap` segments keep the host classification, such as comments between continuation segments.
  - `Synthetic` text never shows up.
- **Navigation.** `model.FindDeepest(hostPosition)` returns the code, the syntax, the inner position, and the token when the syntax is a kernel tree. `Location.HostLocation` composes maps up the chain.
- **Walking everything:** `Sites → GetCode → Regions → GetNestedModel`. `LanguageSyntaxWalker` has an optional `VisitEmbedded` hook; like every public recursive walker (plan), it guards its depth and continues on a large stack.
- **Outline and folding** come from `SyntaxCategory`. Kinds are persisted by `KindName`.

## 13. Built-in providers (core, M10a)
- **`sql`** (Exact for syntax).
  - Pseudo-type result and argument checks run through the catalog view, in phase Validation, regardless of `check_function_bodies`. Their messages format types with `Services.FormatType`.
  - If `CheckFunctionBodies` is on:
    - `ParseSql(Default)` equals `pg_parse_query`;
    - diagnostics come in raw_parser order with `PostgresPosition` = Cursor/Body (raw_parser's cursor in the body), which `Present` transposes;
    - the context `SQL function "%s"` is added only to unpositioned diagnostics.
  - Otherwise the same parse is reported in phase FirstCall, as functions.c raises it at the first call (`sql_compile_error_callback`): positioned errors become Internal/Body, and every error gets the context `SQL function "%s" during startup`.
  - The syntax is the core `SyntaxTree`. Its own `Diagnostics` are RawParser for the body text; `EmbeddedCode` re-layers them as Embedded (§11). One `SqlStatements` region makes nested sites discoverable.
  - Analysis is not modeled.
- **`c`** (`ObjectFileAndSymbol`). Returns `NotCode` with a reference syntax: the file, and the symbol (item 2, or the function name if it is absent or "-"). The library load cannot be reproduced, so there are no diagnostics.
- **`internal`** (`SymbolName`). An empty prosrc means the function name. 42883 `there is no built-in function named "%s"` is checked against a generated table of fmgr builtin names, always.
- **Registry.** `PostgresLanguages.BuiltIn = Empty.With(Sql).With(C).With(Internal)`. All three have validators, and none has an inline handler.

## 14. PL/pgSQL as the first plugin (M10b)
- **Package.** `Pg.Syntax.PlPgSql` (19.x) references Abstractions `[1.0, 2.0)` and the core `[19.0, 20.0)`. It uses only public API, including the public factories for standalone use, and CI compiles it against reference assemblies.
- **Descriptor:**
  - Names: `[(plpgsql, trusted)]`.
  - Handler: `plpgsql_call_handler`. Extension: `plpgsql`.
  - Has a validator and an inline handler.
  - Fidelity: `CatalogDependent`.
  - Consumed settings: `plpgsql.variable_conflict`, `plpgsql.print_strict_params`, `plpgsql.extra_warnings`, `plpgsql.extra_errors`.
  - Target server version: 190000. Core major: 19.
- **Phases** (§1.3):
  - **Validation.** Pseudo-type checks (0A000) always run; their messages format types with `Services.FormatType`.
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
  
  VAR vs REC comes from the catalog view and is exact for pg_catalog types. In Validation, polymorphic parameter and result types are first replaced as the server replaces them (§1.3: the int4 family), so they are known scalar, array or range VARs, not unknown kinds. Other unknown kinds are handled optimistically: a decision that depends on the kind never raises an error and becomes an Advisory instead. Only FirstCall stays catalog- and call-dependent for polymorphic types.
- **Grammar.** A recursive-descent port of pl_gram.y, citing the nonterminals.
  - **When fragments are checked.** SQL fragments are checked exactly when `check_sql_expr` would run, so they interleave with grammar errors as on the server.
  - **Fragment text** is built with `ComposedSourceBuilder` and is byte-identical to the server's:
    - `read_sql_construct`: from the first token's start to the end of the last accepted token;
    - `make_execsql_stmt`: from the start to the terminator, with trailing whitespace trimmed and the INTO clause replaced by N spaces, where N is the UTF-8 byte length of `[into_start, next token)` (`SourceText.GetUtf8Length`).
  - **Parsing** goes through `Services.ParseSql` in the server's mode.
  - **Positions.** A checked fragment's PostgreSQL position is Internal/Body at `chars(start) + errpos`, which is exactly `plpgsql_sql_error_callback`. The exact span comes from the map. PL grammar errors are Internal/Body; core-lexer errors in the body are Cursor/Body, untransposed at FirstCall. A fragment that only fails when executed (Execution) is Internal/Fragment with the fragment text, or, unpositioned, gets the SPI context line (§4).
  - **Modes.** ASSIGN1, ASSIGN2 or ASSIGN3 is chosen from namespace resolution. Integer FOR bounds are re-checked as PLPGSQL_EXPR. Cursor arguments are checked one at a time.
- **Types and remaining errors:**
  - `parse_datatype` → `Services.ParseTypeString`, always. "type does not exist" is reported only with an authoritative catalog view.
  - `make_return_stmt` errors are derived from `RoutineSignature`.
  - EXCEPTION WHEN condition names and RAISE SQLSTATEs are checked at compile time, as the server does (§1.3), against a condition table generated from the vendored `errcodes.txt` the way `generate-plerrcodes.pl` builds `plerrcodes.h`, with a byte-identity test.
  - Compile options: `#variable_conflict`, `#print_strict_params`, `#option dump`.
  - Extra checks run only in Validation.
  - "near line N" emulates `plpgsql_latest_lineno` in Bison's action order, counting LF alone.
- **Regions.** Every fragment becomes an `EmbeddedRegion`, already parsed when it was checked and lazy otherwise. Regions drive classification and nested sites, such as a CREATE FUNCTION that the body executes. Speculative regions for `EXECUTE '…'` and `format('…')` are optional and off by default.
- **Tree.**
  - The tree is generated on the kernel, with `closed` category bases (`PlPgSqlStatementSyntax`, …).
  - Each fragment is a `PlPgSqlSqlFragmentSyntax { SqlParseMode Mode; SyntaxTree Sql; SourceMap SqlToBody; }`.
  - A standalone `PlPgSqlSyntaxTree.Parse(SourceText body, PlPgSqlParseOptions options)` exists for tools that have no host. It is built on the public factories (`PostgresLanguages.CreateServices`, `RoutineContext.Create`, `EmbeddedParseContext.CreateStandalone`), as are third-party tests.

## 15. Other languages on the same contract
| Language | Names | Validator / inline | Strategy | Fidelity |
|---|---|---|---|---|
| PL/Python | plpython3u | yes / yes | CPython tokenizer and PEG grammar pinned to a Python version. The munged source is built with `ComposedSourceBuilder` (below). Message: "could not compile PL/Python function", with DETAIL `SyntaxError: … (<string>, line N)` from composed coordinates; no cursor position. The validator runs nothing when `check_function_bodies` is off (§1.2). `plpy.execute`/`plpy.prepare` literals become speculative SQL regions | Exact syntax |
| PL/Perl | plperl, plperlu | yes / yes | One-line `sub { }` wrapper and `plperl.use_strict`. The validator's pseudo-type checks always run, in phase Validation (§1.2); compilation follows `check_function_bodies`. The trusted opcode mask can only be checked through PostgreSQL. `spi_exec_query('…')` is speculative SQL | BestEffort |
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
**PlPythonLite** (a sample, in M10a) is a tokenizer-level provider with this wrapper map and SQL-literal regions. It exercises the contract on a lexer that is not PostgreSQL's before the implementer tier leaves `[Experimental]` (M10b). Earlier, its lexer plus a flat tree serves as the test-only toy language that checks the kernel before the M2 freeze (§17).

## 16. Registration, discovery, loading, AOT
```csharp
namespace Pg.Syntax.Languages;   // Abstractions, implementer tier ([Experimental("PGPL001")] until M10b)

public sealed record CatalogLanguage(string Name, bool IsTrusted, string? Handler, string? InlineHandler, string? Validator);
public enum RegistrationSource : byte { Descriptor, Alias, Catalog }

public sealed class LanguageRegistration
{
    public LanguageName Name { get; }
    public ProceduralLanguageProvider? Provider { get; }       // null: a catalog row with no matching provider (NoProvider, §7.2)
    public ProceduralLanguageDescriptor? Descriptor { get; }   // snapshot, read once at registration; null without a provider
    public bool HasValidator { get; }                           // the catalog row, or else the descriptor default
    public bool HasInlineHandler { get; }
    public RegistrationSource Source { get; }
}

public sealed class ProceduralLanguageRegistry                 // immutable; FrozenDictionary keyed ordinally
{
    public static ProceduralLanguageRegistry Empty { get; }
    // Throws ArgumentException for an unreadable or invalid descriptor, a duplicate or invalid name, or a contract
    // major other than EmbeddedContract.RuntimeVersion's (a newer or older minor is accepted). Parsing itself never throws.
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
    public const int CoreMajor = 19;                                  // baked into providers that reference the core (§17)
    public static ProceduralLanguageProvider Sql { get; }
    public static ProceduralLanguageProvider C { get; }
    public static ProceduralLanguageProvider Internal { get; }
    public static ProceduralLanguageRegistry BuiltIn { get; }
    public static ICatalogView Catalog { get; }                       // the built-in pg_catalog snapshot (§7.4)
    public static PostgresSyntaxServices CreateServices(SessionSettings? settings = null);   // public factory (kit, standalone use)
}

// Pg.Syntax.PlPgSql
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
  1. an opt-in generated `AddReferencedLanguages()` in the host application, emitted as `internal` (no collisions across projects) by the development-only generator package, and AOT-safe;
  2. the optional `Pg.Syntax.Languages.Loading` package.
- **The Loading package:**
  - is annotated `RequiresUnreferencedCode` and `RequiresDynamicCode`;
  - creates one `AssemblyLoadContext` per plugin, but always resolves Abstractions and the core from the default context;
  - refuses plugins built for a different contract major;
  - loads only from directories the application names.
- **AOT build settings.** `IsAotCompatible` is set everywhere, IL2xxx and IL3xxx warnings are errors, and every provider gets a NativeAOT publish smoke test.

## 17. Versioning and packaging
- **Versions.**
  - Abstractions is SemVer 1.x and package-validated against the previous release; minor versions are additive only.
  - The core and PL/pgSQL are 19.x and depend on Abstractions `[1.0, 2.0)`; PL/pgSQL also depends on the core `[19.0, 20.0)`.
- **Two tiers in one assembly:**
  - **Stable tier:** Text (with `SourceMap`), Diagnostics and the storage-free kernel's consumer API. It is frozen at the M2 API review, once a test-only toy language in a separate assembly (PlPythonLite's lexer plus a flat tree) passes the core's kernel conformance tests. `SourceMap` (with `ComposedSourceBuilder`) freezes only after M6 implements it. Later changes need an API-review entry and stay possible until M9, because only previews ship before then. Abstractions 1.0 ships with core v1 (M9).
  - **Implementer tier:** `Languages/` (provider contract, services, registry, host-runtime types such as `EmbeddedSource`, `EmbeddedLocation` and the presentation port), the kernel members that mention them, and the core's `Embedded/` host API. All of it is `[Experimental("PGPL001")]` until PL/pgSQL and PlPythonLite pass the kit; Abstractions 1.1 removes the attribute with PL/pgSQL (M10b), which is additive. Core users never touch it, so they never see PGPL001.
- **Evolution rules:**
  - `ProceduralLanguageProvider` and `PostgresSyntaxServices` only gain virtual members with defaults.
  - Sealed host-owned types grow through `init` members.
  - `IEmbeddedSyntax` and `ICatalogView` only gain default interface members.
  - Enums may grow, so consumers must handle unknown values. Sets PostgreSQL may extend are never `closed`; `Location` is open for the same reason, and consumers must handle unknown `LocationKind`s.
- **Version checks:**
  - The contract version is baked into each provider at build time (the `EmbeddedContract` constants), and registration compares it with the *runtime* Abstractions version (`EmbeddedContract.RuntimeVersion`, not a constant). Only a different major is rejected, so normal NuGet unification to a newer minor works. Host features are probed through `GetService`, never by version number.
  - A provider that references the core declares the core major it was built against (`ProceduralLanguageDescriptor.CoreMajor`, from the `PostgresLanguages.CoreMajor` constant; NuGet range `[19.0, 20.0)`). `EmbeddedCodeModel.Create` and `ParseStandalone` check it against the running core's major.
  - When `TargetServerVersionNum` and `ServerVersionNum` differ, one Warning diagnostic (Provider layer, `IsPostgresCompatible = false`) is reported per language.
  - CI runs a binary-compatibility test with a provider built against the previous minor version.
- **Packages** (plan; the root namespace is `Pg.Syntax`):
  - shipped: `Pg.Syntax.Abstractions` 1.x, `Pg.Syntax` 19.x, `Pg.Syntax.PlPgSql` 19.x (M10b);
  - development-only: `Pg.Syntax.Generators`;
  - not packed: `Pg.Syntax.Testing` (the conformance kit) and the tools;
  - later: the loader package (`Pg.Syntax.Languages.Loading`).
  
  Every package packs `THIRD-PARTY-NOTICES.md`, which carries PostgreSQL's COPYRIGHT text for the ported PL logic and messages and the vendored files (`errcodes.txt`); the project's own license is the PostgreSQL License.

## 18. Verification
1. **Mapping (M6).**
   - **Property tests** for every literal form:
     - dollar quotes with random tags;
     - `''` with continuations (LF/CR/CRLF, `--` comments, `quotecontinuefail` near misses);
     - `E''` with every escape, octal/hex bytes making up 2–4-byte UTF-8, `\u`/`\U` with surrogates, and `\'` under every `backslash_quote` setting;
     - `U&''` with the default and custom UESCAPE, doubled escapes and `+XXXXXX`;
     - `$$` bodies holding lone surrogates (materialized with U+FFFD).
   - **Decode oracle.** Run `CREATE FUNCTION pg_temp.f() … AS <literal>` with `check_function_bodies = off`. `SELECT prosrc` must be byte-equal to the decoded value (`EmbeddedSource.Text` from M10a), for every corpus and generated literal, lone surrogates included.
2. **Presentation (M10a).** `tools/oracle/pg_validate_client.c` is a libpq client in WSL.
   - It uses the simple-query protocol, `lc_messages=C` and UTF-8, and captures the PG_DIAG fields S, C, M, D, H, P, p, q and W, plus every NOTICE and WARNING.
   - It replays generated `LANGUAGE sql` syntax errors in every literal form, alone and inside multi-statement strings.
   - It also replays first-call and execution cases: bodies created with `check_function_bodies = off` and then called (sql: Internal/Body with its startup context; PL/pgSQL: an untransposed Cursor/Body for core-lexer errors), and execution-time fragment errors (Internal/Fragment, or the SPI context line).
   - Gates:
     - `Present` equals the captured fields;
     - the exact body position equals InternalPosition when transposition failed;
     - the exact host position equals StatementPosition when it succeeded.
   - Decoy cases are recorded as documented divergences.
3. **Utility checks (M10a).** Replay CREATE and DO statements with repeated, missing and invalid options. Utility-order vectors cover every numbered check in server order: each parameter check (U13) at its parameter position, the result-type checks, more than 100 arguments, the polymorphic and `internal` result checks, and COST/ROWS values that round to 0 in float4 (`1e-50`). Gate: the first error matches for every case that needs no catalog and no GUC validation.
4. **Built-ins (M10a).**
   - The corpus `sql` bodies.
   - The `internal` name table, checked against the oracle's `pg_proc`.
   - The type snapshot, byte-identical to the oracle export.
5. **PL/pgSQL (M10b).**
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
   - **Targeted vectors:** a fragment error after a multi-byte prefix (`chars(start) + errpos`); polymorphic parameters and results in validation mode (`p.f := 1` rejected; anycompatiblemultirange); every condition name and SQLSTATE form in EXCEPTION WHEN and RAISE.
   - **Condition table.** The table generated from the vendored `errcodes.txt` is byte-identical to `plerrcodes.h` from the pinned commit.
   - **Settings matrix:** `variable_conflict` × `extra_warnings`/`extra_errors` × `check_function_bodies`, for CREATE and DO.
   - **Catalog.** The catalog view must match the oracle database.
6. **Other PLs (later).**
   - Each language's own toolchain, pinned to the server's version:
     - `python3` compiles the composed source;
     - `perl -c` runs on the `mkfuncsrc` wrapper, with and without strict;
     - `tclsh` defines the proc and forces compilation.
   - An end-to-end oracle built `--with-python --with-perl --with-tcl`, with OIDs normalized.
7. **Conformance kit** (`Pg.Syntax.Testing`, M10a; not packed). It runs against the built-ins, PL/pgSQL and PlPythonLite and checks:
   - determinism;
   - thread safety;
   - no exceptions on fuzzed and truncated bodies, 100k nesting levels, or 10 MB bodies;
   - bounds and monotone maps;
   - round-trips;
   - cancellation latency;
   - an allocation budget;
   - NativeAOT publish.
8. **Host isolation.** Fault-injection providers throw, recurse, ignore cancellation, return bad spans or SQLSTATEs, behave non-deterministically and race. Gates: a Provider diagnostic, no poisoned cache, and unchanged core diagnostics.
   - **Large-stack re-entrancy:** N concurrent deep bodies, each also parsing deep SQL through `Services.ParseSql`, with a large-stack slot limit below N. Gate: no deadlock, and every site completes.
9. **Architecture tests:**
   - dependency direction;
   - IVT only to tests;
   - no reflection;
   - `SyntaxTree.Diagnostics` holds RawParser diagnostics only;
   - no storage type (TokenData, token table) and no token index in any public member; opaque handles only in implementer-tier members;
   - no stable-tier member exposes an implementer-tier type without `[Experimental("PGPL001")]`.
10. **Benchmarks:**
    - the lexer with the parameterized keyword table: the M1 lexer benchmark (MB/s and B/token at M1 exit, against the ≥ 300 MB/s estimate);
    - the kernel's cost in the M2 perf gate, under JIT, R2R and NativeAOT;
    - parsing with and without a model, which must be identical (CI gate), under JIT, R2R and NativeAOT;
    - site discovery on a 50 MB pg_dump;
    - decode and mapping throughput per literal form;
    - PL/pgSQL compared with `plpgsql_validator`, using an oracle bench that validates N functions in one transaction.

## 19. Milestones
- **M0:**
  - the Abstractions project with the storage-free kernel skeleton, and the generator (`Pg.Syntax.Generators`, development-only) configured through `[SyntaxLanguage]`;
  - a C# 15 smoke test: a `closed` class deriving from an open base in another assembly, with typed `new` and sealed covariant overrides. Fallback (plan, M0 step 3): abstract bases with internal constructors plus a generated exhaustiveness test;
  - architecture tests: no storage in the public API, no InternalsVisibleTo except to test assemblies.
- **M1:**
  - the lexer over `KeywordTable`, measured by the M1 lexer benchmark (MB/s and B/token at M1 exit, against the ≥ 300 MB/s estimate);
  - `N''`/nchar vectors;
  - a keyword-list argument for `pgo_lex`, giving a token-stream oracle for the PL/pgSQL reserved list;
  - literal routines generic over a sink.
- **M2.** The stable tier is frozen together with the tree API at the API review, after the toy-language kernel check; `SourceMap` freezes after M6, and later changes need an API-review entry until M9 (§17). The review also settles the `ExtensionSyntaxNode` question (§12). The perf baseline includes the kernel, under JIT, R2R and NativeAOT.
- **M6** (only what the grammar and lexer own, together with CREATE FUNCTION/DO):
  - the function/DO node shapes (§6): ordered options that keep duplicates; LANGUAGE and AS stay SCONST tokens with UESCAPE trivia;
  - `StringConstantDecoder` and `SourceMap`;
  - the decode oracle.
  
  The PL host itself is not part of M6.
- **M8.** Every `SqlParseMode`, and `ParseTypeString`, becomes public over windows.
- **M9.** Core v1 (19.x) and Abstractions 1.0 (the stable tier) ship.
- **M10a** (later), the PL host, in the `[Experimental]` implementer tier:
  - sites and the Utility checks; `EmbeddedCodeModel`;
  - the sql, c and internal providers; type and builtin-name snapshots;
  - `PostgresErrorPresentation` with the libpq replay client; the Utility and transposition oracles;
  - the conformance kit with fault injection, and PlPythonLite passing it;
  - embedded fuzzing, performance and pathological inputs; tracking of script settings and of the language catalog; deep navigation.
- **M10b** (later). `Pg.Syntax.PlPgSql` with its oracles (the test-only `plpgsql_oracle` build plus `plpgsql_validator` and the inline handler). It ships with Abstractions 1.1, which drops `[Experimental]`.
- **Later still** (after M10b):
  - the Loading package;
  - PL/Python, PL/Perl and PL/Tcl providers, first-party or third-party;
  - a plugin author's guide.

## 20. Risks
- **The kernel and assembly split must land before the M2 freeze.** Mitigation: the M0 smoke test, the toy-language kernel check before the freeze, and a perf gate on the kernel bases under JIT, R2R and NativeAOT, with Abstractions in the R2R version bubble or composite image.
- **The contract may be frozen before real providers exist.** Mitigation: the implementer tier stays `[Experimental]` until PL/pgSQL and PlPythonLite pass the conformance kit (M10b); only the storage-free stable tier freezes at M2.
- **Two large-stack mechanisms could deadlock** (the host's provider retry and the core parser's fallback). Mitigation: one shared re-entrant executor, per-call recursion guards, and the N-concurrent fault-injection test.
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
1. **pg_dump output.** By default, with `check_function_bodies = off`, body diagnostics are FirstCall and outside the default scope; this is PostgreSQL-equivalent. Linters opt in with `SettingOverrides` or `DiagnosticScope.Deferred`. Recommended: keep this. The plan adopts it (a P/R item, not a user decision).
2. **Ownership of other PLs.** Should PL/Python, PL/Perl and PL/Tcl be first-party milestones after M10b, or be left to third parties with the kit? (The plan does not pack the kit; whether it ships for third parties is decided at M10b, U, 2026-11-05.)
3. **Advisory layer.** Should it ship with the PL host (M10a), or after M10b?
4. **`ExtensionSyntaxNode` seam** (open conflict in the plan, settled at the M2 API review): does v1 reserve the seam in the closed `SyntaxNode`, or does v2 commit to the separate embedded trees this file uses (§12)?

## Review items

Every item of the review(s), verbatim, with the place it is applied.

### Review [04-adversarial-review](../planning/workflows/pl-plugin-design/agents/04-adversarial-review.md)

**Verdict:** Adopt Design B only after these fixes: 1 critical, 7 major and 14 minor defects. The PostgreSQL facts it relies on check out against origin/REL_19_STABLE (4a80214270a): the counts (22/85/499 keywords, 114 pg_type rows, 4 composite), the cited gram.y, functioncmds.c, pg_proc.c, pl_\*.c, scan.l and pg_dump lines, validator gating, function_parse_error_transpose and match_prosrc_\*, INTO blanking by byte count, and the PL/Python, PL/Perl and PL/Tcl wrappers.

The blocking problems are not factual errors:
- The kernel publishes token storage, against the plan's v2-readiness rule.
- The pre-validator check list misses the parameter, OUT/result-type, ProcedureCreate and SET-item steps, so its first-error claim is false.
- The position model cannot express first-call or execution-time positions.
- The stability tiers, contract-version gate, large-stack threading and milestone placement contradict each other or the plan.

The revised plan section below applies every critical and major fix.

#### PR-D1 · critical

- **Issue:** §5 puts the kernel's token storage into the versioned public contract. TokenData and TokenTable (with a builder for providers) are public types in Abstractions. LanguageSyntaxFacts.Classify(in TokenData) is a public abstract member. The first/last token indices are fields of the public LanguageSyntaxNode base, and the core and PL/pgSQL (other assemblies, no IVT) must set them, so they can only be public or protected. This breaks the plan's user-confirmed v2-readiness rule: 'The public API never exposes the storage: no token indices, no TokenData, no handles, no arena or table types' and 'The PL plugin contract exposes embedded trees and source maps, never token storage'. It also freezes v1's storage layout into a SemVer-1.x assembly meant to outlive PostgreSQL majors. Classifying from TokenData alone is also wrong for SQL: an unreserved keyword used as a name (SELECT name FROM t) needs its parent.
- **Fix:** Make the kernel storage-free. LanguageSyntaxTree/Node expose abstract navigation (Parent, RawKind, Span, children, FindToken). LanguageSyntaxToken is an opaque struct whose handle is private and whose members dispatch through its owning tree. The core implements the kernel with sealed covariant overrides (public sealed override SyntaxNode? Parent), so typed access stays non-virtual. The generator emits each language's TokenData, token table and indices as internal types in that language's own assembly. Replace Classify(in TokenData) with Classify(LanguageSyntaxToken). The embedded tree constructor takes EmbeddedSource, not the whole context. Add an architecture test: no storage type or token index in any public member, and opaque handles only in the experimental implementer tier.
- **Applied:** §3.1, §5, §18. The kernel is storage-free: TokenData, token tables and node token indices are generated `internal` in each language's assembly, `LanguageSyntaxTree/Node` expose abstract navigation, `LanguageSyntaxToken` is opaque and dispatches through its owning tree via implementer-tier handle members, the core uses sealed covariant overrides, `Classify` takes a `LanguageSyntaxToken`, the embedded constructor takes `EmbeddedSource`, and an architecture test forbids storage types and token indices in public members.
- **Provenance note (M0 step 2):** the review text calls the v2-readiness rule "user-confirmed". [`../planning/decisions.md`](../planning/decisions.md) records it as P (it follows from the user's v1/v2 decision); this document does not repeat the claim.

#### PR-D2 · major

- **Issue:** The Utility table omits catalog-free checks that CreateFunction and ProcedureCreate run before the validator. So the claim 'the first Utility error is PostgreSQL's first error unless a catalog step fails first' is false.
  (a) interpret_function_parameter_list (functioncmds.c:198-487) runs before U6. Per parameter, at the parameter's @1, all 42P13: functions/procedures cannot accept set arguments; VARIADIC parameter must be the last input parameter (procedures: the last parameter); parameter name used more than once (with the IN/OUT pairing rules); only input parameters can have default values; input parameters after one with a default value must also have defaults; procedure OUT parameters cannot appear after one with a default value.
  (b) 'function result type must be %s because of OUT parameters' (1217).
  (c) ProcedureCreate (pg_proc.c:156-262): more than 100 arguments (54023), plus 'cannot determine result data type' and 'unsafe use of pseudo-type internal' for the result and OUT parameters. The built-in pg_catalog snapshot can decide these.
  (d) update_proconfig_value (functioncmds.c:847) validates every SET item against the server's GUC table after the option loop and before COST, whatever check_function_bodies is.
  (e) COST and ROWS are stored as float4 before the \<= 0 test (850/858), so COST 1e-50 fails.
  Example: for CREATE FUNCTION f(a int, a int) LANGUAGE plpgsql AS $$...$$, PostgreSQL reports the duplicate parameter name at the second parameter; the design predicts U6 or a body error.
- **Fix:** Add (a)-(c) in server order with server positions (the FunctionParameter's @1), using the built-in snapshot for the type-identity checks. Insert (d) at its exact place as an explicit unmodeled GUC step, excluded from gates. Compare COST/ROWS as float4. Reword the claim to '...unless a catalog or GUC step fails first' and add utility-order replay vectors for each parameter check.
- **Applied:** §1.2, §7.3, §18. The facts and the Utility table now follow CreateFunction and ProcedureCreate in server order: the SET-item GUC validation as an unmodeled step, COST/ROWS compared as float4, the per-parameter checks at the parameter (U13, plus "VARIADIC parameter must be an array" as an unmodeled catalog sub-step the review did not list), "must be %s because of OUT parameters" in U6, and more than 100 arguments and the polymorphic/`internal` result checks (U14, U15), with stable IDs, the claim reworded to "unless a catalog or GUC step fails first", and utility-order replay vectors for every numbered check.

#### PR-D3 · major

- **Issue:** PostgresPosition(Kind None|Statement|Body) and 'FirstCall and Execution diagnostics stay internal' do not match what the server sends. (a) Core-lexer errors inside a body use scanner_errposition, which sets errposition (scan.l:1115-1125): a cursor position relative to the body. plpgsql_compile_error_callback transposes only when proc_source is set (pl_comp.c:212, 894-901). So at FirstCall the client receives P = a body-relative character offset with no internal query, shown against SELECT f(). (b) Execution-phase fragment syntax errors go through _SPI_error_callback (spi.c:2961). It turns errposition into internalerrposition with the internal query = the fragment text, not the body. Unpositioned ones get a 'SQL statement / PL/pgSQL expression / PL/pgSQL assignment' context line. Neither case is representable, and because PostgresPosition sits in the stable diagnostics surface, adding them later would be breaking.
- **Fix:** Use PostgresPosition(Kind None|Cursor|Internal, Position, Base Statement|Body|Fragment) and record what the server raised:
  - Utility errors: Cursor/Statement.
  - raw_parser or core-lexer errors in a body: Cursor/Body.
  - PL grammar errors and checked fragments: Internal/Body.
  - Execution-time fragments: Internal/Fragment, with the server-identical fragment text as the internal query.
  Present runs the transposition port only for Validation/InlineCompilation positions with Base Body, and otherwise emits the fields as raised, plus the SPI context. Add first-call and execution cases to the replay oracle.
- **Applied:** §1.3, §1.6, §4, §9, §13, §14, §18. `PostgresPosition` is now (Kind None|Cursor|Internal, Position, Base Statement|Body|Fragment) with the fragment text as `InternalQuery`, recording the four cases as listed (and, for `sql` at first call, the Internal/Body that functions.c reports), `Present` transposes only Validation/InlineCompilation Body positions and otherwise emits the fields as raised with the SPI context in `Context`, and the replay oracle gained first-call and execution cases.

#### PR-D4 · major

- **Issue:** Stability and release timing contradict each other. §17 marks 'the whole contract' [Experimental(PGPL001)] until M10 and ships Abstractions 1.0 only at M10. That covers all of Abstractions: Text, Diagnostics and the kernel that SyntaxTree/SyntaxNode derive from and Diagnostic uses. Meanwhile §19 freezes the kernel at M2, and core v1 (end of M9) depends on Abstractions. Ordinary core users touching inherited kernel members or Diagnostic would hit PGPL001 (an error by default), and core v1 would ship on a pre-1.0 experimental dependency.
- **Fix:** Use two tiers in one assembly. The stable tier is Text, SourceMap, Diagnostics and the storage-free kernel's consumer API: frozen at M2 and released as Abstractions 1.0 with core v1 (M9). The implementer tier is Languages/: provider contract, services, registry and host-runtime types. It stays [Experimental(PGPL001)] until PL/pgSQL and PlPythonLite pass the kit, and Abstractions 1.1 removes the attribute, which is additive.
- **Applied:** §3.1, §4, §5, §7.1, §7.4, §9, §10, §16, §17, §19, §20. Abstractions has two tiers: the stable tier (Text with `SourceMap`, Diagnostics, the storage-free kernel's consumer API) freezes at M2 and ships as 1.0 with core v1 at M9, while the implementer tier (`Languages/`, now also holding `EmbeddedLocation`, `IEmbeddedSyntax`, `StackGuard` and the presentation port, plus the kernel members that mention them and the core's `Embedded/` API) stays `[Experimental("PGPL001")]` until Abstractions 1.1 removes it with PL/pgSQL (M10b).

#### PR-D5 · major

- **Issue:** The contract-version gate breaks normal NuGet upgrades. EmbeddedContract.Major/Minor are consts, so the value registration compares against is baked into the core when the core is compiled. Example: a provider built against Abstractions 1.3 in an app whose core 19.0 was compiled against 1.0 is rejected as 'newer contract minor than the host's'. Yet NuGet unified the runtime to 1.3 and every member the provider uses exists. Conversely, nothing checks the core major for providers that reference the core: PL/pgSQL 19.x under core 20.x passes the Abstractions check and later fails with MissingMethod or TypeLoad exceptions.
- **Fix:** Compare the provider's build-time version with the runtime Abstractions version (a non-const property), and reject only a different major. Probe host features through GetService or capability queries, never by version number. Providers that reference the core declare a [19.0, 20.0) dependency, and registration checks the running core's major against it.
- **Applied:** §3.1, §9, §10, §14, §16, §17. Registration compares the provider's baked contract version with the non-const `EmbeddedContract.RuntimeVersion` and rejects only another major, host features are probed via `GetService`, and a provider that references the core declares `CoreMajor` (NuGet `[19.0, 20.0)`), which the core checks against its own major in `EmbeddedCodeModel.Create` and `ParseStandalone`, because the Abstractions registry cannot see the core.

#### PR-D6 · major

- **Issue:** Host services that PL/pgSQL and the built-ins need to reproduce the gated message and context fields are missing:
  (a) format_type_be semantics: special SQL names (int4 -> integer), search_path visibility qualification and keyword-aware quoting. Used by 'SQL functions cannot return type %s' (pg_proc.c:895), 'PL/pgSQL functions cannot return type %s', the OUT-parameter result-type error and the polymorphic DETAIL.
  (b) quote_identifier plus core keyword categories, which KeywordTable lacks.
  (c) typeStringToTypeName's pts_error_callback CONTEXT 'invalid type name' on syntax errors (parse_type.c).
  (d) UTF-8 byte offset and length helpers. PL/pgSQL locations, INTO blanking (pl_gram.y:3169), plpgsql_scanner_errposition and line lookup all work in bytes, while SourceText exposes only code points.
  (e) No public way to get PostgresSyntaxServices or an EmbeddedParseContext outside the host, so the standalone PlPgSqlSyntaxTree.Parse and third-party unit tests cannot use public API. That breaks G3.
- **Fix:** Add FormatType(CatalogType, typmod) and QuoteIdentifier with keyword categories to the services and catalog view. Make ParseTypeString return the CONTEXT line. Add SourceText.GetUtf8Offset/GetUtf8Length, counting lone surrogates as U+FFFD (3 bytes). Add public factories (PostgresSyntaxServices.Create(SessionSettings) and EmbeddedParseContext.CreateStandalone(...)), used by the kit and by standalone parsing.
- **Applied:** §1.3, §4, §7.4, §9, §13, §14, §16. The services gained `FormatType` (format_type_be, with `ICatalogView.IsTypeVisible` for schema qualification), `QuoteIdentifier` with `GetSqlKeywordCategory`, and a `ParseTypeString` whose parse errors carry the `invalid type name` CONTEXT line; `SourceText` gained `GetUtf8Offset`/`GetUtf8Length` (a lone surrogate counts 3 bytes); and the public factories are `PostgresLanguages.CreateServices(settings)` (in the core, because Abstractions cannot construct the core's implementation without reflection), `RoutineContext.Create` and `EmbeddedParseContext.CreateStandalone`.

#### PR-D7 · major

- **Issue:** The milestones put PL-host work on the core-v1 critical path. M6 is already a large grammar milestone, and it also carries EmbeddedCodeModel, the Utility checks, three providers, presentation, the libpq replay client, the decode/utility/transposition oracles, and kit v1 with fault injection. None of this affects raw_parser equivalence, which is core v1's promise. Meanwhile PlPythonLite (M9) validates a contract that stays experimental until M10, and no benchmark baseline exists for the M1 'against the M1 baseline' gate.
- **Fix:** In M6 keep only what the grammar and lexer own:
  - function/DO node shapes, with an ordered option list that keeps duplicates and LANGUAGE/AS as SCONST tokens with UESCAPE trivia;
  - StringConstantDecoder + SourceMap and the decode oracle.
  M9 ships core v1 with Abstractions 1.0. A new M10a (PL host) takes sites, Utility checks, EmbeddedCodeModel, sql/c/internal, presentation with the replay client, the kit with fault injection, and PlPythonLite. M10b is PL/pgSQL, then Abstractions 1.1. The M1 lexer perf gate compares against a non-generic prototype.
- **Applied:** §0, §3.1, §6, §13, §14, §15, §18, §19. M6 keeps only the function/DO node shapes, `StringConstantDecoder` + `SourceMap` and the decode oracle, core v1 ships with Abstractions 1.0 at M9, the PL host (sites, Utility checks, `EmbeddedCodeModel`, sql/c/internal, presentation with the replay client, the kit with fault injection, PlPythonLite) is M10a and PL/pgSQL with Abstractions 1.1 is M10b; the M1 gate follows the plan's M1 lexer benchmark instead of a non-generic prototype (see Plan alignment).

#### PR-D8 · major

- **Issue:** There are two large-stack mechanisms and no rule for how they interact. §10.2 reruns a provider on a 256 MB thread. The core parser, which the provider calls through Services.ParseSql, has its own large-stack fallback behind a cancellable semaphore (plan: C# stack safety). If both share a bounded pool, or a thread holding a slot waits for another, N concurrent deep bodies deadlock. A hang is the worst failure for a library meant to be extremely stable. Separately, the context's single mutable StackGuard ('one recursion budget across nesting levels') contradicts the immutable, thread-safe context. Nested levels are evaluated lazily on other stacks, so the shared count is meaningless, and it races if a provider parses fragments in parallel.
- **Fix:** Use one large-stack executor shared by host and core. A call already on a large-stack thread runs inline, and no thread waits for a slot while holding one. Recursion guards are created per Parse call and used by a single thread. MaxNestingDepth alone bounds depth across levels. Add a fault-injection test with N concurrent deep bodies and a slot limit below N.
- **Applied:** §5, §9, §10.2, §18, §20. Provider retries use the core's shared re-entrant large-stack executor (inline when already on a large stack; no thread waits for a slot while holding one), the context's shared `StackGuard` is gone in favour of per-call, single-thread guards with `MaxNestingDepth` as the only cross-level bound, and the host-isolation tests run N concurrent deep bodies with a slot limit below N.

#### PR-D9 · minor

- **Issue:** §1.3 gives plpgsql_sql_error_callback's result as chars(body[..start]) + errpos - 1. plpgsql_scanner_errposition already adds 1 (pl_scanner.c:511-512), so the internal position is chars(start) + errpos. §14 states it correctly, so the spec contradicts itself.
- **Fix:** Correct §1.3 and add an oracle vector with a multi-byte prefix.
- **Applied:** §1.3, §18. §1.3 now gives `chars(body[..start]) + errpos` with the reason (`plpgsql_scanner_errposition` already adds 1), matching §14, and the PL/pgSQL oracle has a multi-byte-prefix vector.

#### PR-D10 · minor

- **Issue:** §1.2 says only that PL/Perl compiles when check_function_bodies is on. Its validator also always runs the pseudo-type checks ('PL/Perl functions cannot return type %s' / 'cannot accept type %s') before that gate (plperl.c:2020-2076), whereas PL/Python returns at once.
- **Fix:** Record per language which validator checks run unconditionally (Validation phase).
- **Applied:** §1.2, §15. §1.2 records per language what runs unconditionally in Validation (the sql, plpgsql and PL/Perl pseudo-type checks, internal's name check, c's library load, nothing for PL/Python), and the PL/Perl and PL/Python rows of §15 say so.

#### PR-D11 · minor

- **Issue:** In validation mode PostgreSQL substitutes polymorphic types deterministically (funccache.c:364-416, pl_comp.c:395-416): anyelement, anynonarray, anyenum and anycompatible become int4; the array kinds int4[]; the ranges int4range; the multiranges int4multirange. Such parameters are scalar VARs at CREATE time, so p.f := 1 is rejected. The design treats them as unknown, optimistic kinds.
- **Fix:** Model the substitution in the PL/pgSQL provider's Validation phase. Only FirstCall stays catalog- and call-dependent.
- **Applied:** §1.3, §14, §18. The PL/pgSQL provider substitutes polymorphic types in Validation exactly as `cfunc_resolve_polymorphic_argtypes` and `plpgsql_compile` do (the int4 family, including the anycompatiblemultirange gap), so such parameters are known VARs and only FirstCall stays catalog- and call-dependent.

#### PR-D12 · minor

- **Issue:** §7.4 tracks backslash_quote, and the decoder re-runs the lexer's literal routines. backslash_quote never changes a decoded value: it only decides whether a backslash-quote escape is a lexer error, and that error belongs to the RawParser layer of the tree that was lexed. Re-deciding it in the model can contradict the tree and the decode == ValueText invariant.
- **Fix:** The decoder uses the tree's own lexer settings and never consults tracked GUCs. Tracking backslash_quote per segment belongs to SqlScript lexing.
- **Applied:** §7.4, §8. `backslash_quote` is no longer a tracked GUC: the decoder, and the services when they lex a body, use the host tree's own `ParseOptions.BackslashQuote` (tracked per segment by `SqlScript`), changed only by the routine's SET items.

#### PR-D13 · minor

- **Issue:** §7.2 resolves explicit registrations before catalog rows. With an authoritative catalog, a provider registered for a language the database lacks would still resolve instead of raising 42704. Also, the 42704 hint follows extension_file_exists (a control file on the server), not an installed extension.
- **Fix:** When the catalog is authoritative, the pg_language rows alone decide existence and validator/inline presence. Registrations only supply providers, by handler or by name. Derive the hint from the descriptor's ExtensionNames and document it as an approximation.
- **Applied:** §1.2, §7.2, §10, §10.1, §16. `pg_language` rows decide existence and validator/inline presence (alone when authoritative), registrations only supply providers by handler or by name (a row without a provider resolves to the new `NoProvider` status, with a nullable `LanguageRegistration.Provider`), and the 42704 hint is documented as an approximation of `extension_file_exists`.

#### PR-D14 · minor

- **Issue:** Location is a C# 15 closed class in a SemVer-1.x assembly. A later location kind (a pg_proc row, a psql include file) would break every exhaustive consumer switch, which makes it a 2.0 change.
- **Fix:** Make Location an open abstract class with a LocationKind enum, and document that consumers must handle unknown kinds.
- **Applied:** §4, §17. `Location` is an open abstract class with a `LocationKind` enum (None, Source, Embedded), and consumers must handle unknown kinds.

#### PR-D15 · minor

- **Issue:** The node generator ships as an analyzer inside the Abstractions package. It therefore flows transitively into every core consumer's compilation, adding load cost and a CS8032 risk with older compilers. The generated public AddReferencedLanguages() in each referencing project can also collide across projects.
- **Fix:** Ship the generator as a separate development-only package. Make registration generation opt-in and emit it as internal.
- **Applied:** §3.1, §5, §16, §17, §19. The generator is the separate development-only package `Pg.Syntax.Generators`, and the generated `AddReferencedLanguages()` is opt-in and `internal`.

#### PR-D16 · minor

- **Issue:** Site edge cases are mis-specified:
  - DO LANGUAGE x without a string is counted as a site, but Body is non-nullable; it only gets D2.
  - CREATE FUNCTION/DO nested in BEGIN ATOMIC is unreachable, because the host fails with U10 (0A000) first, yet §10.1 gives it phases 'as above'.
  - Sites inside SQL regions are validated only when the outer routine runs.
- **Fix:** A site requires a body string. Mark BEGIN ATOMIC-nested sites Unreachable. Give region-nested sites the outer routine's Execution phase.
- **Applied:** §7.1, §10, §10.1. A site requires a body string (`DO LANGUAGE x` only gets D2), BEGIN ATOMIC-nested sites are `IsUnreachable` with the new `Unreachable` status (U10 fails the host first), and region-nested sites carry the outer routine's Execution phase.

#### PR-D17 · minor

- **Issue:** Zero-copy $$ windows can contain lone surrogates, which the core lexer treats as U+FFFD. The window, the token's ValueText and the 'prosrc exactly' claim then disagree.
- **Fix:** Materialize the body text (same length) when the span contains a lone surrogate, and cover it in the decode oracle.
- **Applied:** §8, §10.2, §18. A `$$` body holding a lone surrogate is materialized with U+FFFD in its place (same length, identity map), and the property tests and the decode oracle cover it.

#### PR-D18 · minor

- **Issue:** Kernel base types in another assembly cannot be inlined across the ReadyToRun version bubble. Every core user pays this at startup and in tier-0 code.
- **Fix:** With the storage-free kernel the base constructor is trivial. Include Abstractions in the R2R version bubble or composite image, and run the M2 perf gate under JIT, R2R and NativeAOT.
- **Applied:** §5, §18, §19, §20. The storage-free kernel's base constructors are trivial, Abstractions is included in the R2R version bubble or composite image, and the M2 perf gate runs under JIT, R2R and NativeAOT.

#### PR-D19 · minor

- **Issue:** DiagnosticSeverity.Info is defined as library-only, but the name collides with PostgreSQL's INFO elevel, which a provider may later need to report.
- **Fix:** Rename it (e.g. Suggestion) and reserve Info for PostgreSQL's INFO.
- **Applied:** §4, §17. The library-only `Info` severity is gone and `Info` is reserved for PostgreSQL's INFO elevel, but instead of adding `Suggestion` the severities follow the plan's Diagnostic record (Error/Warning/Notice), library-only diagnostics carry `IsPostgresCompatible = false`, and the version-skew diagnostic is a Warning (see Plan alignment).

#### PR-D20 · minor

- **Issue:** U1 omits the three-part-name check 'cross-database references are not implemented' (0A000, which needs the current database name). The PL/pgSQL plan also omits that EXCEPTION WHEN names and RAISE SQLSTATEs are checked at compile time against plerrcodes.h (pl_comp.c:66, 2140-2212).
- **Fix:** List the cross-database check as not modeled. Generate the PL/pgSQL condition table from a vendored errcodes.txt, with a byte-identity test.
- **Applied:** §1.2, §1.3, §7.3, §14, §18. "cross-database references are not implemented" (0A000) is an unmodeled row after U1, and PL/pgSQL checks EXCEPTION WHEN names and RAISE SQLSTATEs against a condition table generated from the vendored `errcodes.txt`, byte-identical to `plerrcodes.h`.

#### PR-D21 · minor

- **Issue:** A body tree returned by the sql provider is a core SyntaxTree whose Diagnostics carry Layer RawParser for the body text, while §11 defines RawParser as raw_parser for the host text. Consumers that group diagnostics by layer would mix host and body errors.
- **Fix:** Define RawParser as raw_parser for the owning tree's text, and have EmbeddedCode always re-layer provider output as Embedded.
- **Applied:** §4, §5, §11, §13. RawParser means the parse diagnostics of the owning tree's own text, and `EmbeddedCode` re-layers all provider output, a body tree's RawParser diagnostics included, as Embedded (Advisory when flagged).

#### PR-D22 · minor

- **Issue:** §6 makes every Sconst a StringConstantSyntax node. Sconst also feeds AexprConst and dozens of DDL slots, so every core user pays an extra node per string literal even with no plugin in use. The UESCAPE clause is already structured trivia on the token.
- **Fix:** Keep SCONST tokens in the tree (AsOptionSyntax.Body and LanguageOptionSyntax.Name are tokens), and let the decoder work from the token.
- **Applied:** §6, §7.1, §8, §19. Sconst stays a SCONST token (the AS strings and the LANGUAGE name are tokens; `EmbeddedCodeSite.Body`, `LinkSymbol` and `LanguageNameToken` are `SyntaxToken`s), and `StringConstantDecoder` works from the token; the option node names are left to docs/grammar-spec (see Plan alignment).

#### PR-RPT · revised plan text

Applied to `docs/plan.md` during planning (see [04-adversarial-review](../planning/workflows/pl-plugin-design/agents/04-adversarial-review.md)). The design text above must agree with it.

- **Applied:** whole file. After the fixes above, the design agrees with every bullet of the plan's "Pluggable procedural languages" section (boundary, two-tier Abstractions, contract and version checks, host services and factories, host runtime and shared executor, resolution, Utility checks, layers/phases/positions, settings, `SourceMap` and `$$` windows, built-ins, PL/pgSQL, other PLs, AOT, verification) and with its milestones M0, M1, M2, M6, M8, M9, M10a and M10b, including the plan's later changes to the review text (package names, the toy-language check before the M2 freeze, `SourceMap` freezing after M6, the M1 lexer benchmark), listed below.

### Additions while applying the review

These API details were added in M0 step 2 to make review fixes or plan statements implementable. They are proposals
(P), like the rest of this design's API, and are settled at the M2 API review (stable tier) or in M10a/M10b
(implementer tier):
- the `NoProvider` and `Unreachable` site statuses and a nullable `LanguageRegistration.Provider` (§7.2, §10.1);
- `InternalQuery` on `PostgresPosition` for fragment text (§4);
- `ICatalogView.IsTypeVisible` (§7.4, for `FormatType`);
- `PostgresLanguages.Catalog`, `CoreMajor` and `CreateServices` (§16);
- `EmbeddedCode.ProviderException` and `CaptureProviderExceptions` (§10.2);
- "VARIADIC parameter must be an array" as a listed, unmodeled Utility step (§7.3);
- `SqlKeywordCategory`, named to avoid a clash with the core's `KeywordCategory`.

### Plan alignment

Places changed so the design agrees with [`docs/plan.md`](../plan.md), beyond the review items:
- §0, §3.1, §4, §5, §7.1, §7.4, §9, §10, §14, §16, §17, §18, §19: assembly, package and namespace names `PostgreSQL.Parser.*` → `Pg.Syntax.*`; the later loader package becomes `Pg.Syntax.Languages.Loading` by the same mechanical rename (plan: User decisions, Project identity; Licensing and packages: "the root namespace is `Pg.Syntax`").
- §0 (preamble): a provenance paragraph separates the user's decisions (pluggable PLs via separate assemblies, PL/pgSQL as the first plugin, package names) from the P/R items (plan: Decision log; `docs/planning/decisions.md`).
- §0, §10 (usage), §11: "`SyntaxTree.Diagnostics` stays exactly raw_parser's" → it is unaffected by languages, and PL diagnostics live only in the opt-in model (plan: Pluggable procedural languages, PostgreSQL's own boundary).
- §2: the non-goals are labelled as design proposals (P); the plan states only the grammar-dialect boundary (plan: Pluggable procedural languages, Other PLs; decision log rules on non-goals).
- §4: `DiagnosticSeverity` is the plan's Error/Warning/Notice, with no library-only member (plan: Diagnostics and error ordering, Diagnostic record).
- §4: `LineBreaks.CrLfOrLf` → `Standard` = CRLF, CR or LF (plan: Syntax tree v1, API shape decisions, Text layer).
- §3.1, §6, §15, §17, §19, §20: the stable tier freezes at the M2 API review only after a test-only toy language in a separate assembly (PlPythonLite's lexer plus a flat tree) passes the kernel conformance tests; `SourceMap` (with `ComposedSourceBuilder`) freezes after M6; later changes need an API-review entry until M9 (plan: Pluggable procedural languages, Abstractions stable tier; M2).
- §6, §18, §19: the M1 lexer gate is the M1 lexer benchmark (MB/s and B/token at exit, against the ≥ 300 MB/s estimate), not an "M1 baseline" or the review's non-generic prototype (plan: M1; Verification 6, Benchmarks).
- §6: the function/DO option lists follow the versioning policy (DefElem-style alternatives modeled generically, as keyword tokens plus an optional value) instead of prescribing `AsOptionSyntax`/`LanguageOptionSyntax`; node names are left to docs/grammar-spec (plan: Syntax tree v1, Versioning policy; M6).
- §10, §10.2: `PropagateProviderExceptions` (rethrows provider exceptions) → `CaptureProviderExceptions` (keeps the caught exception on `EmbeddedCode.ProviderException`; never rethrown) (plan: User decisions, no exception escapes except `OperationCanceledException`).
- §12, §19, §21: the `ExtensionSyntaxNode` seam versus separate embedded trees is recorded as the plan's open conflict, to be settled at the M2 API review, and not decided here (plan: v2, Open conflict; M2).
- §12: `LanguageSyntaxWalker` guards its depth and continues on a large stack (plan: Syntax tree v1, no library recursion over the tree).
- §3.1, §17, §18: `Pg.Syntax.Testing` (the conformance kit) is not packed, `Pg.Syntax.Generators` is development-only, and every package packs `THIRD-PARTY-NOTICES.md` (plan: Licensing and packages; Solution layout).
- §19: M0 drops the `pg_validate_client` stub (the replay client belongs to M10a), and the `closed` fallback is the plan's (abstract bases with internal constructors plus a generated exhaustiveness test) instead of "an open root with closed category bases" (plan: M0 steps 3–4; M10a).
- §19: the design's M9 host items (embedded fuzzing and pathological inputs, settings and language-catalog tracking, deep navigation) move to M10a with the host, and M9 is core v1 plus Abstractions 1.0 only (plan: M9, M10a).
- §3.1, §19, §21: "Later (after M11)" → "Later still (after M10b)", and the M9 "draft provider guide" becomes the plan's later plugin author's guide; open question 3 now asks M10a versus after M10b (plan: M10b).
- §21: open question 1 notes that the plan already adopts the pg_dump behaviour, as a P/R item (plan: Pluggable procedural languages, Layers, phases and positions).
- §13, §14, §18: milestone labels M6/M10 → M10a/M10b for the built-ins, presentation, Utility checks, kit and PL/pgSQL (plan: M10a, M10b).

### User decisions (2026-11-05)

The user answered the open questions of M0 step 2 ([`../planning/decisions.md`](../planning/decisions.md)). Affecting this document:
- Q2: "no exception escapes" covers all SQL text and tree navigation; API misuse, such as an invalid registration or a core-major mismatch, throws the standard argument exceptions (§9, §16, §17).
- Q3: the non-goals in §2 are decided (U).
- Q7: whether the conformance kit (`Pg.Syntax.Testing`) ships for third-party authors is decided at M10b (§21).
- Q8: the severities stay Error/Warning/Notice; library-only advice is marked by Layer = Advisory and `IsPostgresCompatible = false` (§4, §17; PR-D19).

### M0 step 4 findings (2026-11-12)

The kernel skeleton now exists in `src/Pg.Syntax.Abstractions` (`Text/`: `TextSpan`, a minimal `SourceText`; `Syntax/`: `LanguageSyntaxTree`, `LanguageSyntaxNode`, `LanguageSyntaxToken`, `LanguageNodeOrToken`, `ChildSyntaxList`, `LanguageSyntaxFacts`), and `tests/Pg.Syntax.Smoke` is a language built on it. Still to come: `Diagnostic` and the rest of `Text/` (M1); categories, classification, trivia, lists, the struct descendant enumerator and `FindToken` on nodes (M2); `Languages/` (M10a). Changes to this document:
- §5 (kernel): `FindToken` is not virtual and has a protected `FindTokenCore`, so a language can add a typed `new FindToken`. This answers the mechanical half of the open M2 item about `FindToken`; the API itself is still reviewed at M2.
- §5 (generator): `[assembly: SyntaxLanguage]` names the kind enum by a string and also takes `Namespace` and `NodeOrToken`.
- §5, for the M2 review: the kernel's `protected internal SlotCount` and `GetSlot` collide by name with the internal typed members that `syntax-tree.md` §2.2 generates per node. The skeleton names the typed ones `TypedSlotCount` and `GetTypedSlot`; the final names are open.
- Verified by the smoke library under JIT and NativeAOT: a `closed` class can derive from an open base in another assembly; its sealed covariant overrides (`SyntaxTree`, `Parent`, `Root`) work; overriding a `protected internal` kernel member from another assembly is `protected`; an implementer opts in to PGPL001 once per project.
- Architecture tests (`tests/Pg.Syntax.Tests/Architecture`) enforce §3.1 and §5: no storage type, token index or handle in a stable public member; no stable member exposes an `[Experimental]` type; InternalsVisibleTo only to `*.Tests`; the core references only Abstractions. PublicApiAnalyzers are added at the M2 freeze.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
