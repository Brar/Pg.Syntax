# pl-plugin-design / design:runtime

> Verbatim rendering of agent `ae15ba613c40996dc` (phase: Design) from workflow run `wf_0fa7196a-8da`.
> Raw result: [`02-design-runtime.json`](02-design-runtime.json). Review fixes from later agents are NOT applied here.

### design

# Pluggable procedural languages: design for the PostgreSQL 19 parser

## 0. Answer in brief

Yes. PostgreSQL already draws the seam we need: `raw_parser()` never looks inside a routine body. `func_as` and `dostmt_opt_item` accept only `Sconst`, and every language parses its own bodies later. At CREATE FUNCTION/PROCEDURE time that is the language's validator; at DO time it is the language's inline handler. We copy that split exactly.

1. **The core parse stays plugin-free.** A body is a `StringConstantSyntax` in the SQL tree. `SqlSyntaxTree.GetDiagnostics()` stays exactly raw_parser. No registry, callback or flag can reach the lexer or parser, so the cost is zero when no plugin is registered.
2. **An opt-in, lazy embedded-code host** lives in the core assembly (`PostgreSQL.Parser.Embedded`). It:
   - finds code sites, including ones nested in BEGIN ATOMIC
   - resolves language names exactly like the `pg_language` lookup
   - computes PostgreSQL's pre-handler checks
   - decodes bodies with an exact bidirectional `SourceMap`
   - on first request, calls the `IProceduralLanguage` registered for the name. The call is isolated, validated, cached and thread-safe.
3. **Plugins are assemblies built only against public core API.** They use:
   - the unfiltered core scanner with a custom keyword table
   - parse entry points for every `RawParseMode` over zero-copy text windows
   - the syntax kernel and the source generator
   - `SourceMap`/`ComposedSourceBuilder` for wrappers
   - the diagnostic model.

   Registration is explicit code, so it is AOT- and trim-safe.
4. **Diagnostics are layered and never mixed**: RawParser, Utility, Embedded, Advisory, Provider. Exact positions and "what PostgreSQL would print" are separate values; the latter emulates `function_parse_error_transpose` bug for bug.
5. **PL/pgSQL (M10) is the first plugin.** The built-in providers `sql`, `c` and `internal` implement the same contract. That proves the contract, the mapping and the transposition oracle in M6, long before M10.
6. **Boundary.** A plugin interprets bodies that arrive as string constants; it cannot change the outer grammar. An Oracle-style PL/SQL language registered by an extension or fork (bodies in `AS $$…$$`) fits. Unquoted Oracle DDL (`CREATE FUNCTION … IS BEGIN … END;`) would be a grammar dialect, which breaks raw_parser equivalence, so it is out of scope.

## 1. Facts verified in REL_19_STABLE (4a80214, read-only)

### Where code appears (gram.y)
- `CreateFunctionStmt` (8499–8557) has four alternatives: `RETURNS func_return`, `RETURNS TABLE(…)`, no RETURNS, and PROCEDURE. Each ends in `opt_createfunc_opt_list opt_routine_body`.
- `createfunc_opt_item` (8938–8959) is `AS func_as | LANGUAGE NonReservedWord_or_Sconst | TRANSFORM … | WINDOW | common_func_opt_item`. Each item becomes `makeDefElem(…, @1)`. Items may come in any order and may repeat; raw_parser accepts duplicates.
- `func_as` (8961) is `Sconst | Sconst ',' Sconst`.
- `opt_routine_body` (8977) is `ReturnStmt | BEGIN_P ATOMIC routine_body_stmt_list END_P | ε`. Because `routine_body_stmt: stmt | ReturnStmt`, CREATE FUNCTION and DO can nest syntactically inside BEGIN ATOMIC.
- `DoStmt` (9284–9307) items are `Sconst | LANGUAGE NonReservedWord_or_Sconst`, in any order, and may repeat.
- `CreatePLangStmt` (5180) and `CreateTransformStmt` (9383) name handler and validator functions only. They carry no code.
- Other `Sconst` sites carry mini-languages, not routine code: COPY … PROGRAM, CONNECTION conninfo, JSON_TABLE PATH.

### What PostgreSQL does with bodies
- **Option processing.** `compute_function_attributes`/`compute_common_attribute` (functioncmds.c 744–868, 530–629) walk the items in order.
  - A duplicate item raises `errorConflictingDefElem` (define.c 370): 42601 "conflicting or redundant options", positioned at the duplicate item's first token.
  - WINDOW, volatility, strict, leakproof, cost, rows, support or parallel on a PROCEDURE raise 42P13 "invalid attribute in procedure definition" (positioned).
- **Language.** `CreateFunction` (1115–1132): without LANGUAGE the language is `sql` if there is a sql_body, else 42P13 "no language specified" (no position). Then the catalog is searched for that exact name.
  - Identifiers arrive downcased and truncated by the lexer.
  - `'PLPGSQL'` does not match; the docs say quoted names "require matching case".
- **`interpret_AS_clause`** (881–1033), none of whose errors is positioned:
  - "no function body specified"
  - "duplicate function body specified"
  - "inline SQL function body only valid for language SQL"
  - For C, `probin` is item 1 and `prosrc` is item 2, or the function name when item 2 is absent or `-`.
  - Other languages: "only one AS item needed for language "%s"".
  - For `internal`, an empty `prosrc` becomes the function name.
- **`ExecuteDoStmt`** (2099–2190):
  - conflicting options (positioned)
  - 42601 "no inline code specified"
  - the default language is `plpgsql`
  - a language without an inline handler gives 0A000 "language "%s" does not support inline code execution". That covers `sql`, `c` and `internal` (pg_language.dat) and `pltcl`.
- **`ProcedureCreate`** (pg_proc.c 723–759) always calls the validator. The function's own `SET` items are applied during validation **only if check_function_bodies** is on, and validators skip body checks when it is off.
- **SQL functions.** `fmgr_sql_validator` (863–1024) runs string bodies through `pg_parse_query`, which is raw_parser(DEFAULT). Errors go through `function_parse_error_transpose` (1053–1112).
- **Transposition.** `match_prosrc_to_query`/`match_prosrc_to_literal` (1120–1233) map a body position into the client's query text (`ActivePortal->sourceText`) heuristically.
  - They search for `$prosrc$` or `'prosrc'`.
  - They handle `''` and *single-character* backslash pairs only, and do not handle continuation segments.
  - They give up on more than one match.
  - When they fail, PostgreSQL reports `internalerrposition` and `internalerrquery(prosrc)` instead.
  - Only SQL functions and PL/pgSQL call it (git grep). PL/Python, PL/Perl and PL/Tcl compile errors have no cursor position.

### PL/pgSQL
- **Entry points.**
  - `plpgsql_validator` (pl_handler.c 442–549) detects trigger and event-trigger functions from prorettype and compiles the body only under `check_function_bodies`.
  - `plpgsql_inline_handler` (316–430) calls `plpgsql_compile_inline` (pl_comp.c 743–880). That uses the name "inline_code_block", return type VOID, no extra checks, and sets `plpgsql_check_syntax = check_function_bodies`.
- **Compile callback** (pl_comp.c 166–730):
  - The outer namespace label is the proname.
  - Each parameter becomes `$n` plus its name, with a duplicate check.
  - With OUT parameters, `out_param_varno` is set; procedures get a row even for a single OUT.
  - Polymorphic types become int4-family types during validation, and `$0` exists for polymorphic results without OUT parameters.
  - Trigger functions get the `tg_*` variables; every function gets FOUND.
  - `resolve_option` comes from `plpgsql.variable_conflict`. `extra_warnings`/`extra_errors` apply only when validating.
  - The error callback transposes the position. When there is none, it adds the context "compilation of PL/pgSQL function "%s" near line %d".
- **Scanner** (pl_scanner.c):
  - `scanner_init(…, &ReservedPLKeywords, …)` runs the **core lexer** with the 22 reserved PL keywords, so core SQL words become IDENT.
  - The 85 unreserved keywords are matched only after variable lookup.
  - Up to 5 tokens of lookahead build A.B.C into T_DATUM or T_CWORD, which depends on the namespace. The AT_STMT_START rule also applies.
  - `<<`, `>>` and `#` are re-mapped. PARAM is treated like IDENT.
  - It calls `core_yylex` directly, so USCONST/UIDENT never get UESCAPE processing.
  - Errors use `internalerrposition` (in characters) and `internalerrquery(body)`. Line numbers count only `\n`.
- **Grammar** (pl_gram.y):
  - `read_sql_construct` (2760–2864) takes the verbatim substring from the first token's start to the last token's end. When `plpgsql_check_syntax` is on, it runs that through raw_parser in the mode given (PLPGSQL_EXPR, DEFAULT or ASSIGN1–3).
  - `make_execsql_stmt` (3032–3194) replaces the INTO clause with `into_end_loc − into_start_loc` spaces. That length is in **bytes**.
  - `plpgsql_sql_error_callback` (3809–3837) computes the internal position as statement start + errpos − 1.
  - `parse_datatype` (3849) calls `typeStringToTypeName` (parse_type.c ~739–775). That parses in RAW_PARSE_TYPE_NAME mode, rejects whitespace-only input and SETOF with "invalid type name", adds an errcontext, and then looks the type up in the catalog.
  - The assignment mode (ASSIGN1, 2 or 3) depends on how many names resolve to the datum.
  - The errors in `make_return_stmt` (3359–) depend on retset, VOID, procedure and OUT parameters.
  - Shadowed-variable checks emit a WARNING or an ERROR.

### Lexical details
- The REL_19 scanner has no `standard_conforming_strings`, so `'…'` never interprets backslashes.
- In `E''`:
  - octal `\o{1,3}` and hex `\xh{1,2}` escapes produce **bytes**, and several of them can form one UTF-8 character
  - `\u`/`\U` escapes support surrogate pairs
  - `\'` is subject to `backslash_quote`.
- A continuation (scan.l 216–235) is whitespace containing a newline, with `--` comments allowed but `/* */` not.
- `U&''`/UESCAPE are processed in `base_yylex` (parser.c, UIDENT/USCONST case) after `''` undoubling and segment joining. `str_udeescape` (372–527) computes positions from that intermediate string.
- Dollar quotes are verbatim.

### Other PLs
- **PL/Python** (plpy_procedure.c 425–467) wraps the body as `def __plpython_procedure_<proname>_<oid>():\n\t`.
  - Characters that are not alphanumeric become `_`.
  - Every body line is prefixed with `\t`, CRLF and CR become LF, and `\n\n` is appended.
  - It is compiled as `<string>`; DO blocks are named `__plpython_inline_block`.
  - A syntax error on body line 1 appears as DETAIL "SyntaxError: invalid syntax (<string>, line 2)" (plpython_error.out). Tracebacks subtract 1 (plpy_elog.c 294–298).
- **PL/Perl** (plperl.c 2126–2190, plc_perlboot.pl 79–101) builds ` package main; sub { $BEGIN $prolog $src } ` on **one line**, so Perl's "line N" is body line N.
  - `$BEGIN` is the `strict` import when `plperl.use_strict` is on; `$prolog` is empty.
  - "(eval N) " is stripped, and errors are 42601 without a position.
  - Trusted plperl compiles under an opcode mask, giving errors such as "'system' trapped by operation mask at line 1." (plperl.out 698–706).
- **PL/Tcl** (pltcl.c 1702–1774) builds `proc <name> {args} {upvar #0 <name> GD\n` + a prolog + body`}`.
  - The prolog is either the trigger setup or `array set N $__PLTcl_Tup_N` for each **composite** argument.
  - It is assembled with Tcl list quoting.
  - pltcl--1.0.sql declares **no validator and no inline handler**.

### Corpus (rough grep over regress, pl, contrib and modules)
| Construct | Count |
|---|---|
| Dollar-quoted AS bodies | ~1,100 |
| Single-quoted AS literals (incl. C references) | ~280 |
| `E''` bodies | 12 |
| `U&''` bodies | 0 |
| DO statements | ~316 |

By language: plpgsql ~750, sql ~480, plpython3u ~290, plperl/plperlu ~195, pltcl ~66.

Literal-form coverage therefore has to come from generated cases, not from the corpus.

## 2. Scope and non-goals
- **In scope:**
  - CREATE FUNCTION/PROCEDURE string bodies and DO blocks
  - nested sites: BEGIN ATOMIC, SQL-language bodies, SQL regions that plugins report
  - every literal form, PL wrappers, PostgreSQL-compatible presentation, and plugin isolation.
- **Not pluggable:** the outer grammar, psql meta-commands, ecpg.
- **Not in-process:** running code, I/O and external toolchains. Those belong to oracles and tests.
- **Catalog-free by default.** Plugins must work without catalog access; an optional `ICatalogView` can narrow the semantic gap.
- **Later, same machinery:** string mini-languages (jsonpath, COPY PROGRAM, conninfo) as new site kinds, added without breaking the contract.

## 3. Architecture

```
SqlSyntaxTree.Parse(text)                     unchanged; raw_parser-equivalent; no plugin code reachable
   | opt-in
EmbeddedCodeModel.Create(tree|script, registry, options)   O(1); nothing computed
   | model.Sites            lazy syntactic walk (statements + BEGIN ATOMIC bodies)
EmbeddedCodeSite            language name + origin, body literal, RoutineSignature, Utility diagnostics
   | model.GetSource(site)  lazy decode
EmbeddedSource              decoded prosrc (zero-copy window for $$...$$) + exact SourceMap -> host text
   | model.GetCode(site)    lazy, single-flight, cached, isolated
IProceduralLanguage.Parse(EmbeddedParseContext)   plugin, or built-in sql/c/internal
   |
EmbeddedCode                status, IEmbeddedSyntax, Embedded/Advisory/Provider diagnostics, regions
   | code.GetNestedModel(region)   SQL regions -> nested sites, maps composed to the host
```

Packages:
- `PostgreSQL.Parser`: kernel, SQL, lexing, the embedded host and the built-in providers.
- `PostgreSQL.Parser.Generators`: the analyzer package, used by the core and by plugins.
- `PostgreSQL.Parser.PlPgSql`: M10.
- `PostgreSQL.Parser.Embedded.Testing`: the conformance kit.
- Later: `.PlPython`, `.PlPerl`, `.PlTcl`, and third-party packages.

## 4. Changes to the core plan (lock these before the M2 tree-API freeze)

1. **Syntax kernel / language split**, as in Roslyn's `Microsoft.CodeAnalysis` vs `.CSharp`.
   - **Kernel:** `SourceText`, `TextSpan`, abstract `SyntaxTree`, abstract `SyntaxNode` (protected constructor, *not* closed), and `SyntaxToken`. `SyntaxToken` stays the `(tree, index)` struct over `TokenData[]` and gains `RawKind`, `RawContextualKind` and `Language`. The kernel also holds trivia, the `SyntaxNodeOrToken` union, lists, the walker/depth guard, `Diagnostic` and `Location`.
   - **SQL layer:** the planned `SyntaxTree` becomes `SqlSyntaxTree`; it adds `SqlSyntaxNode` with the closed category bases, and `SyntaxKind`.
   - **Token kind:** `token.Kind` becomes a C# 14 extension property in the SQL namespace and returns `SyntaxKind.None` for tokens of other languages.
   - **`TokenData`** keeps its 16 bytes; its kinds become raw `ushort`s.
   - **Trivia** re-scanning becomes a per-language override.
   - **The generator** is configured per assembly with `[assembly: SyntaxLanguage(...)]` and ships as an analyzer package.
2. **`SourceText` windows:**
   - zero-copy `(buffer, start, length)` windows, which nest by flattening
   - conversion to PostgreSQL's 1-based code-point positions
   - line tables for `LineBreaks.CrLfOrLf` and `LineBreaks.LfOnly`.
3. **A public unfiltered scanner** (`CoreTokenStream`, `KeywordTable`). It is the same implementation the SQL parser uses, with two outputs. It provides:
   - deferred per-token lexer diagnostics, including truncation NOTICEs
   - identifier normalization and `IsQuotedIdentifier`
   - UIDENT/USCONST without UESCAPE processing.
4. **Literal decoding with maps.** The scanner's literal routines become generic over a struct sink: `NoMapSink` in the lexer costs nothing, and a recording sink in `StringConstantDecoder` builds the map. An invariant test checks `decoded == token.ValueText`.
5. **Every `RawParseMode`** gets a parse entry point over a `SourceText` window, with window-relative positions; none of them ever throws. These are the planned `Parse`, `ParseTypeName`, `ParsePlpgsqlExpression` and `ParsePlpgsqlAssignment(n)`.
6. **M6 node shapes.**
   - `CreateFunctionStatementSyntax.Options` is an ordered `SyntaxList<FunctionOptionSyntax>` that keeps duplicates.
   - `AsOptionSyntax` is `As, Body, Comma?, LinkSymbol?`.
   - `LanguageOptionSyntax` is `Language, Name`.
   - `DoStatementSyntax.Items` likewise keeps every item.
   - Every `Sconst` is a `StringConstantSyntax`: one token, or three for `U&'...' UESCAPE '...'`.
7. **`Diagnostic`** gains `Layer`, `Component`, `Phase?`, `Context` and `Location`. `SqlSyntaxTree.GetDiagnostics()` returns only the RawParser layer.
8. **Enforcement.**
   - The core grants no `InternalsVisibleTo` to plugin assemblies.
   - PublicApiAnalyzers run on the core.
   - CI compiles `PostgreSQL.Parser.PlPgSql` against the core's reference assembly.

```csharp
namespace PostgreSQL.Parser.Text;

public sealed class SourceText
{
    public static SourceText From(string text);
    public static SourceText Window(SourceText parent, TextSpan span);   // zero-copy; nested windows flatten
    public int Length { get; }
    public char this[int index] { get; }
    public ReadOnlySpan<char> AsSpan();
    public ReadOnlySpan<char> AsSpan(TextSpan span);
    public override string ToString();                                   // cached; no copy for whole-buffer windows
    public TextLineCollection GetLines(LineBreaks breaks = LineBreaks.CrLfOrLf);
    public int ToPostgresPosition(int offset);                           // 1-based code point (cursorpos)
    public int FromPostgresPosition(int position);
}
public enum LineBreaks : byte { CrLfOrLf, LfOnly }   // LfOnly = plpgsql_location_to_lineno

namespace PostgreSQL.Parser.Lexing;

public enum RawParseMode : byte
{ Default, TypeName, PlpgsqlExpression, PlpgsqlAssignment1, PlpgsqlAssignment2, PlpgsqlAssignment3 }

/// ScanKeywordList semantics: ASCII-only case folding, length <= NAMEDATALEN-1.
public sealed class KeywordTable
{
    public static KeywordTable Sql { get; }                                  // kwlist.h (500)
    public static KeywordTable Create(ReadOnlySpan<string> lowerCaseWords);  // validated like gen_keywordlist.pl
    public int Count { get; }
    public string this[int index] { get; }
    public int Lookup(ReadOnlySpan<char> word);                              // -1 if not a keyword
}

public enum CoreTokenKind : byte
{
    EndOfInput, Identifier, UnicodeIdentifier /* UIDENT */, Keyword, String /* SCONST */, UnicodeString /* USCONST */,
    BitString, HexString, Integer, Float, Parameter, Operator, TypeCast, DotDot, ColonEquals,
    EqualsGreater, LessEquals, GreaterEquals, NotEquals, Self /* , ( ) [ ] . ; : + - * / % ^ < > = */
}

public readonly record struct CoreToken(
    CoreTokenKind Kind, int Start, int Length, int KeywordIndex, char SelfChar, bool IsQuotedIdentifier);

/// core_yylex over a whole text; no base_yylex filtering. Immutable and thread-safe.
public sealed class CoreTokenStream
{
    public static CoreTokenStream Tokenize(SourceText text, KeywordTable keywords, ParseOptions? options = null);
    public SourceText Text { get; }
    public KeywordTable Keywords { get; }
    public int Count { get; }
    public ref readonly CoreToken this[int index] { get; }
    public ImmutableArray<Diagnostic> GetLexerDiagnostics(int index);   // raise when the consumer reads token[index]
    public string GetIdentifierValue(int index);                        // downcase_truncate_identifier
    public bool TryDecodeString(int index, out SourceText value, out SourceMap map);
}
```

## 5. Code sites, language resolution, routine context

### 5.1 Discovery and Utility checks
- **What is a site.** Every CREATE FUNCTION/PROCEDURE that has at least one AS item, and every DO, is a site.
- **Where the walk goes.** It visits top-level statements and recurses into BEGIN ATOMIC bodies. `BadStatementSyntax` never yields a site.
- **Cost.** The walk is O(statements). It allocates nothing for trees without sites, and runs only when `Sites` is first read.
- **Errors in the host statement.** `HostStatementHasErrors` follows psql semantics: the unit is the statement. When a tree represents one simple-query string, set `options.AtomicQueryString` so that any raw_parser error blocks every site.
- **Language name.**
  - A single LANGUAGE item is resolved like this:
    - an identifier gives its normalized value, i.e. the lexer's downcase and truncate
    - an Sconst gives its decoded value verbatim.
  - DO without LANGUAGE gives `plpgsql` (`DefaultForDo`).
  - CREATE without LANGUAGE gives `sql` if there is a sql_body (`ImplicitSql`), else `Missing`.
  - Lookup uses ordinal, case-sensitive comparison, exactly like `SearchSysCache1(LANGNAME, ...)`.
- **Utility checks** are computed lazily and in PostgreSQL's order, as far as that order does not depend on the catalog. They exist for *every* CREATE FUNCTION/PROCEDURE/DO, sites or not:

| Statement | Check | SQLSTATE | Position | Status |
|---|---|---|---|---|
| CREATE | duplicate AS/LANGUAGE/TRANSFORM/WINDOW/volatility/strict/security/leakproof/cost/rows/support/parallel -> "conflicting or redundant options" (per-item order of functioncmds.c) | 42601 | duplicate item | UtilityError |
| CREATE PROCEDURE | WINDOW, volatility, strict, leakproof, cost, rows, support or parallel -> "invalid attribute in procedure definition" | 42P13 | item | UtilityError |
| CREATE | no LANGUAGE and no sql_body -> "no language specified" | 42P13 | none | UtilityError |
| CREATE | neither AS nor sql_body -> "no function body specified" | 42P13 | none | (no site) |
| CREATE | AS and sql_body -> "duplicate function body specified" | 42P13 | none | UtilityError |
| CREATE | sql_body with a language other than sql -> "inline SQL function body only valid for language SQL" | 42P13 | none | (no site) |
| CREATE | not C, two AS items -> "only one AS item needed for language "%s"" | 42P13 | none | UtilityError |
| DO | duplicate string or LANGUAGE -> "conflicting or redundant options" | 42601 | item | UtilityError |
| DO | no string -> "no inline code specified" | 42601 | none | UtilityError |
| DO | registered language has `HasInlineHandler = false` (sql, c, internal, pltcl) -> "language "%s" does not support inline code execution" | 0A000 | none | NoInlineHandler |

PostgreSQL interleaves catalog checks with these: schema, language existence, ACL, transform, parameter types and return type. Those are not modelled; documentation says so.

```csharp
namespace PostgreSQL.Parser.Embedded;

public enum EmbeddedCodeSiteKind : byte { RoutineBody, InlineBlock }
public enum LanguageNameOrigin : byte { Explicit, DefaultForDo, ImplicitSql, Missing }

public sealed class EmbeddedCodeSite
{
    public static bool TryCreate(StatementSyntax statement, [NotNullWhen(true)] out EmbeddedCodeSite? site); // pure syntax
    public int Ordinal { get; }
    public EmbeddedCodeSiteKind Kind { get; }
    public StatementSyntax Statement { get; }                 // CreateFunctionStatementSyntax | DoStatementSyntax
    public string? LanguageName { get; }                      // exact pg_language lookup key
    public LanguageNameOrigin LanguageNameOrigin { get; }
    public LanguageOptionSyntax? LanguageClause { get; }
    public StringConstantSyntax? Body { get; }                // first AS item / the DO string
    public StringConstantSyntax? SecondAsItem { get; }        // AS 'obj_file', 'link_symbol'
    public RoutineSignature? Signature { get; }               // null for DO
    public bool HostStatementHasErrors { get; }
    public ImmutableArray<Diagnostic> UtilityDiagnostics { get; }
}
```

### 5.2 Routine signature and context
These facts are syntactic best effort. `TypeIdentity` recognises only unqualified or `pg_catalog.`-qualified names, and `%TYPE` gives `Unknown`. `IRoutineContextResolver` lets catalog-aware tools override any fact.

```csharp
public enum ParameterMode : byte { In, Out, InOut, Variadic, Table }
public enum TypeIdentity : byte { Unknown, Void, Trigger, EventTrigger, Record, Polymorphic, Other }

public sealed record RoutineParameter(string? Name, ParameterMode Mode, TypeNameSyntax Type,
                                      TypeIdentity TypeIdentity, bool HasDefault, SyntaxNode Syntax);

public sealed record ConfigurationItem(string Name, ConfigurationAction Action, string? Value, SyntaxNode Syntax);
public enum ConfigurationAction : byte { Set, SetDefault, SetFromCurrent, Reset, ResetAll }

public sealed class RoutineSignature
{
    public string Name { get; }                                   // proname
    public QualifiedNameSyntax NameSyntax { get; }
    public bool IsProcedure { get; }
    public ImmutableArray<RoutineParameter> Parameters { get; }   // RETURNS TABLE columns appended as Mode = Table
    public TypeNameSyntax? ReturnType { get; }
    public TypeIdentity ReturnTypeIdentity { get; }               // procedure: Void, or Record with OUT params
    public bool ReturnsSet { get; }                               // SETOF / TABLE
    public ImmutableArray<ConfigurationItem> SetItems { get; }
    public ImmutableArray<TypeNameSyntax> TransformTypes { get; }
}

public enum EmbeddedInvocation : byte { Validator, InlineHandler }

public sealed class RoutineContext
{
    public EmbeddedInvocation Invocation { get; }
    public RoutineSignature? Signature { get; }
    public string LanguageName { get; }
    public bool IsTrustedLanguage { get; }
    public SessionSettings Settings { get; }       // effective GUCs (8.5)
    public int ServerVersionNum { get; }           // 190000
    public ServerEncoding ServerEncoding { get; }  // Utf8; drives byte-vs-char compat quirks
    public ICatalogView? Catalog { get; }          // null by default
}

public sealed class SessionSettings
{
    public static SessionSettings PostgresDefaults { get; }   // check_function_bodies=on, plpgsql.variable_conflict=error, ...
    public string? this[string name] { get; }                  // case-insensitive GUC names
    public bool CheckFunctionBodies { get; }
    public SessionSettings With(string name, string? value);   // null = reset to default
}

public interface ICatalogView                     // optional; grows additively via default members
{
    bool TryResolveType(TypeNameSyntax type, out CatalogType info);
}
public readonly record struct CatalogType(uint Oid, string Name, TypeCategory Category, bool IsPolymorphic);

public interface IRoutineContextResolver
{
    RoutineContext Resolve(EmbeddedCodeSite site, RoutineContext syntacticContext);
}
```

## 6. Body decoding and exact position mapping

### 6.1 `SourceMap`
- It is a monotone, piecewise map from an **inner** text to an **outer** text. The inner text is a decoded body, a composed wrapper source or an SQL fragment.
- Offsets are UTF-16 indexes on both sides. PostgreSQL's code-point positions are derived only at presentation time.
- It is immutable, and lookups are O(log segments). An identity map stores no segments.

```csharp
namespace PostgreSQL.Parser.Text;

public enum MapSegmentKind : byte
{
    Verbatim,   // identical characters on both sides
    Escape,     // atomic: outer escape sequence(s) produced the inner characters
    Gap,        // outer-only: closing quote + whitespace/-- comments + opening quote of a continuation
    Synthetic,  // inner-only: wrapper/prolog/indentation added by a PL
    Redacted,   // equal length, different content (PL/pgSQL INTO clause -> spaces)
}
public readonly record struct MapSegment(int InnerStart, int InnerLength, int OuterStart, int OuterLength, MapSegmentKind Kind);
public enum Affinity : byte { Start, End }
public enum MapPrecision : byte { Exact, Widened, Anchored }
public readonly record struct MappedSpan(TextSpan Span, MapPrecision Precision);

public sealed class SourceMap
{
    public static SourceMap Identity(int innerLength, int outerStart);
    public static SourceMap Create(ReadOnlySpan<MapSegment> segments);   // validates contiguity/monotonicity; coalesces Verbatim
    public int InnerLength { get; }
    public TextSpan OuterSpan { get; }
    public bool IsIdentity { get; }
    public ReadOnlySpan<MapSegment> Segments { get; }

    public int ToOuter(int innerOffset, Affinity affinity, out MapPrecision precision);
    public MappedSpan ToOuter(TextSpan innerSpan);                       // start: Start affinity, end: End affinity
    public bool TryToInner(int outerOffset, Affinity affinity, out int innerOffset, out MapPrecision precision);
    public bool TryToInner(TextSpan outerSpan, out MappedSpan innerSpan);
    public SourceMap Then(SourceMap outer);                              // compose A->B with B->C into A->C
}
```

Lookup rules:
- **Verbatim and Redacted:** map 1:1 (`Exact`).
- **Escape:** Start affinity gives the start of the sequence; End affinity gives its end. An inner position that falls inside the segment (for example the low surrogate of `\U0001F600`) is `Widened`.
- **Gap:** has inner length 0. At the join, Start affinity gives the position after the gap and End affinity the position before it (`Anchored`).
- **Synthetic:** maps to the nearest real boundary (`Anchored`).

Span mapping therefore never splits an escape and never lands inside a comment between segments. In reverse, an offset inside quotes or UESCAPE returns false.

Laws, all property-tested:
- monotonicity
- `ToOuter(TryToInner(b)) == b` on element boundaries
- `Then` is associative and equals step-by-step mapping
- `decoded[i..j]` re-decodes from `outer[ToOuter(i,Start)..ToOuter(j,End)]`.

### 6.2 Per literal form (`StringConstantDecoder`)
| Form | Value | Map |
|---|---|---|
| `$tag$...$tag$` | verbatim | `Identity`. The value is a **zero-copy window** of the host text. |
| `'...'` | `''` -> `'` | Verbatim runs, plus `Escape(2->1)` for each `''` and a `Gap` for each continuation (LF, CR, CRLF, with `--` comments) |
| `E'...'` | scan.l escapes | `Escape` segments: `\n` and the other single-character escapes and `\'` (2->1). Octal/hex escapes produce **bytes**: they accumulate until a UTF-8 code point completes, and become **one** segment over all contributing escapes and bytes (`E'\303\244'` -> `ä`, 8->1). `\uXXXX` is 6->1, a surrogate pair `😀` is 12->2, `\UXXXXXXXX` is 10->1 or 2. |
| `U&'...' [UESCAPE 'c']` | two stages | Stage 1 is the same as `'...'`. Stage 2 works on the intermediate string: `cXXXX` (5->1 or 2), `c+XXXXXX` (8->1 or 2), `cc` (2->1). The result is `stage2.Then(stage1)`. The UESCAPE tokens lie outside the content span. |

- A literal with lexer errors never decodes: status `UndecodableLiteral`. The raw_parser diagnostic already exists.
- Server encoding is UTF-8, matching the oracle's `initdb -E UTF8`.

### 6.3 `EmbeddedSource`
```csharp
namespace PostgreSQL.Parser.Embedded;

public enum BodyLiteralForm : byte { DollarQuoted, Standard, Extended, Unicode }

public sealed class EmbeddedSource
{
    public SourceText Text { get; }                 // prosrc exactly as PostgreSQL stores it
    public SourceMap Map { get; }                   // Text -> top-level host text (composed for nested sources)
    public SourceMap MapToParent { get; }           // one level (== Map at depth 0)
    public SqlSyntaxTree HostTree { get; }
    public TextSpan HostLiteralSpan { get; }        // whole literal incl. quotes and UESCAPE clause
    public BodyLiteralForm Form { get; }
    public string? DollarTag { get; }
    public int SegmentCount { get; }
    public EmbeddedSource? Parent { get; }
    public int Depth { get; }
    public MappedSpan ToHost(TextSpan bodySpan) => Map.ToOuter(bodySpan);
    public EmbeddedLocation GetLocation(TextSpan bodySpan);
}
```

### 6.4 PostgreSQL presentation (separate from exact positions)
```csharp
namespace PostgreSQL.Parser.Diagnostics;

public sealed record PostgresErrorFields(
    string Severity, string? SqlState, string Message, string? Detail, string? Hint,
    int? StatementPosition,   // PG_DIAG_STATEMENT_POSITION
    int? InternalPosition,    // PG_DIAG_INTERNAL_POSITION
    string? InternalQuery,    // PG_DIAG_INTERNAL_QUERY
    ImmutableArray<string> Context);

public static class PostgresErrorPresentation
{
    /// clientQueryText: exactly what the client sent (psql buffer incl. ';', or a whole multi-statement string);
    /// SqlScript supplies it per segment.
    public static PostgresErrorFields Present(Diagnostic diagnostic, string clientQueryText);
    /// Bug-for-bug port of match_prosrc_to_query/match_prosrc_to_literal (pg_proc.c 1120-1233); 0 = no match.
    public static int MatchProsrcToQuery(ReadOnlySpan<char> prosrc, ReadOnlySpan<char> queryText, int cursorPosition);
}
```

How `Present` works:
- **Transposed.** For Embedded diagnostics with `PostgresPosition.Kind == Body` in phases Validation or InlineCompilation, it emulates `function_parse_error_transpose`. A match gives `StatementPosition`; anything else gives `InternalPosition` + `InternalQuery = prosrc`.
- **Not transposed.** In FirstCall and Execution, the position stays internal.
- **Utility diagnostics** are already statement-relative.
- **Bug-for-bug cases.** The emulator reproduces PostgreSQL's limitations:
  - failure on continuation segments
  - failure on `\n`-style escapes
  - failure on standard strings containing backslashes (`'a\\b'` fails)
  - failure on multiple matches
  - "transposition" into an unrelated `$prosrc$` occurrence, for example one in a comment.
- **The exact map** (`Location.HostLocation`) is always the true position.

Tests assert both values against the oracle; see §14.

## 7. Plugin contract

```csharp
namespace PostgreSQL.Parser.Embedded;

public static class EmbeddedContract { public static Version Version { get; } = new(1, 0); }

public enum LanguageFidelity : byte { Exact, BestEffort }
public readonly record struct LanguageName(string Name, bool IsTrusted);

public sealed class ProceduralLanguageDescriptor
{
    public required string Id { get; init; }                          // "plpgsql"
    public required string DisplayName { get; init; }                 // "PL/pgSQL"
    public required ImmutableArray<LanguageName> Names { get; init; } // [("plpgsql", true)]; plperl: plperl + plperlu
    public required Version ContractVersion { get; init; }            // EmbeddedContract.Version at build time
    public string ProviderVersion { get; init; } = "";
    public LanguageFidelity Fidelity { get; init; } = LanguageFidelity.Exact;
    public bool HasValidator { get; init; } = true;                   // pg_language.lanvalidator (pltcl: false)
    public bool HasInlineHandler { get; init; } = true;               // pg_language.laninline (pltcl: false)
    public ImmutableArray<string> ConsumedSettings { get; init; } = [];   // GUCs that change results
}

/// Must be pure, deterministic and thread-safe: no I/O, no static mutable state, no retained context.
/// Malformed input is reported as diagnostics, never thrown.
public interface IProceduralLanguage
{
    ProceduralLanguageDescriptor Descriptor { get; }
    EmbeddedParseResult Parse(EmbeddedParseContext context);
}

public sealed class EmbeddedParseContext              // host-created; sealed so it can grow additively
{
    public EmbeddedSource Source { get; }
    public EmbeddedCodeSite Site { get; }
    public ProceduralLanguageRegistration Language { get; }   // resolved name, trusted flag, descriptor snapshot
    public RoutineContext Routine { get; }
    public ParseOptions SqlParseOptions { get; }             // host options adjusted by effective settings (backslash_quote)
    public EmbeddedPhase Phase { get; }                      // Validation | InlineCompilation | FirstCall
    public CancellationToken CancellationToken { get; }
    public StackGuard StackGuard { get; }                    // shared recursion budget across nesting

    // Host services: thin wrappers over public static APIs, bound to the options above.
    public SqlSyntaxTree ParseSql(SourceText text, RawParseMode mode);
    public CoreTokenStream Tokenize(SourceText text, KeywordTable keywords);
    public ComposedSourceBuilder ComposeSource();
    public EmbeddedDiagnostic FromSqlDiagnostic(Diagnostic sqlDiagnostic, SourceMap fragmentToBody, string component);
}

public sealed class StackGuard { public bool TryEnter(); public void Exit(); public int Depth { get; } }

public sealed class EmbeddedParseResult
{
    public static EmbeddedParseResult Create(IEmbeddedSyntax syntax,
        ImmutableArray<EmbeddedDiagnostic> diagnostics = default, ImmutableArray<EmbeddedRegion> regions = default);
    public static EmbeddedParseResult NotCode(IEmbeddedSyntax? reference = null);   // c / internal object references
    public IEmbeddedSyntax? Syntax { get; }
    public ImmutableArray<EmbeddedDiagnostic> Diagnostics { get; }
    public ImmutableArray<EmbeddedRegion> Regions { get; }
}

public enum EmbeddedPhase : byte { Validation, InlineCompilation, FirstCall, Execution }
public enum PostgresPositionKind : byte { None, Body }
public readonly record struct PostgresPosition(PostgresPositionKind Kind, int BodyPosition); // 1-based code points in prosrc

public sealed class EmbeddedDiagnostic                 // body-relative; converted by the host
{
    public required DiagnosticSeverity Severity { get; init; }   // Error | Warning | Notice
    public required string Message { get; init; }
    public string? SqlState { get; init; }
    public string? Detail { get; init; }
    public string? Hint { get; init; }
    public ImmutableArray<string> Context { get; init; } = [];   // CONTEXT lines PostgreSQL would add
    public TextSpan? Span { get; init; }                          // exact, in Source.Text coordinates
    public PostgresPosition? PostgresPosition { get; init; }      // default: Body at Span.Start; override for quirks
    public EmbeddedPhase? Phase { get; init; }                    // default: context.Phase
    public bool IsAdvisory { get; init; }                         // PostgreSQL would not report it
    public string Component { get; init; } = "";                  // e.g. "plpgsql/raw_parser:PLPGSQL_EXPR"
    public string? Id { get; init; }                              // stable id for non-PostgreSQL diagnostics
}

public interface IEmbeddedSyntax
{
    SourceText Text { get; }                 // text the syntax was built from (body or composed source)
    SourceMap ToBody { get; }                // identity unless composed
    bool IsFullFidelity { get; }             // Text round-trips through the syntax
    void Classify(TextSpan span, ICollection<ClassifiedSpan> output) { }   // optional, default: none
}
public readonly record struct ClassifiedSpan(TextSpan Span, Classification Kind);
public enum Classification : byte { Keyword, Identifier, Variable, String, Number, Comment, Operator, Punctuation, EmbeddedCode, Error }

public enum EmbeddedRegionKind : byte { SqlStatement, SqlExpression, SqlAssignment, SqlTypeName, DynamicSql }

public sealed class EmbeddedRegion
{
    public EmbeddedRegion(EmbeddedRegionKind kind, TextSpan span, IEmbeddedSyntax syntax,
                          SourceMap toOwner, RawParseMode? sqlMode = null, bool isSpeculative = false);
    public EmbeddedRegionKind Kind { get; }
    public TextSpan Span { get; }             // in the owning source's Text
    public IEmbeddedSyntax Syntax { get; }   // SqlSyntaxTree for SQL regions
    public SourceMap ToOwner { get; }
    public RawParseMode? SqlMode { get; }
    public bool IsSpeculative { get; }       // e.g. a literal passed to plpy.execute: never PostgreSQL-equivalent
}
```

### 7.1 Modelling wrappers
A plugin rebuilds exactly the source its PL hands to the native compiler. Native positions then map back exactly: composed -> body -> host.

```csharp
public sealed class ComposedSourceBuilder
{
    public ComposedSourceBuilder AppendSynthetic(ReadOnlySpan<char> text);                      // inner-only
    public ComposedSourceBuilder AppendBody(TextSpan bodySpan);                                 // verbatim
    public ComposedSourceBuilder AppendReplacement(TextSpan bodySpan, ReadOnlySpan<char> text); // atomic, e.g. CRLF -> LF
    public ComposedSource Build();
}
public sealed class ComposedSource { public SourceText Text { get; } public SourceMap ToBody { get; } }

// PL/Python: mirrors PLy_procedure_munge_source (plpy_procedure.c 425-467).
static ComposedSource Munge(EmbeddedParseContext ctx, string pyName)
{
    var body = ctx.Source.Text.AsSpan();
    var b = ctx.ComposeSource().AppendSynthetic($"def {pyName}():\n\t");
    int run = 0;
    for (int i = 0; i < body.Length; i++)
    {
        if (body[i] is not ('\r' or '\n')) continue;
        b.AppendBody(new TextSpan(run, i - run));
        int len = body[i] == '\r' && i + 1 < body.Length && body[i + 1] == '\n' ? 2 : 1;
        b.AppendReplacement(new TextSpan(i, len), "\n").AppendSynthetic("\t");
        i += len - 1; run = i + 1;
    }
    return b.AppendBody(new TextSpan(run, body.Length - run)).AppendSynthetic("\n\n").Build();
}
// A SyntaxError at composed (line 2, col 5) maps to body (line 1, col 4) and to its host position;
// PostgreSQL's DETAIL "(<string>, line 2)" is produced from composed coordinates.
```

- **PL/Perl.** `AppendSynthetic(" package main; sub { " + begin + "  ")` -> body -> `" } "`. Everything sits on line 1, so Perl line numbers equal body lines.
  - `begin` is non-empty only for `plperl.use_strict`.
  - Trusted vs untrusted comes from `context.Language.IsTrusted`, and decides whether the opcode-mask checks apply.
- **PL/Tcl.** The prolog is `upvar #0 <name> GD\n` plus the trigger lines, or one `array set` line per composite argument. Composite-ness needs `ICatalogView`; without it the prolog line count is unknown, so PostgreSQL-format line numbers are flagged approximate.
  - Tcl list quoting round-trips, so parsing the body itself is exact.
- **External PLs** (PL/v8, PL/R, PL/Rust, ...) declare their wrappers the same way. Each wrapper is taken from that PL's own source, not assumed.

## 8. Host: registry, model, laziness, threading, isolation

### 8.1 Registry (explicit, immutable, AOT-safe)
```csharp
public sealed class ProceduralLanguageRegistry
{
    public static ProceduralLanguageRegistry Empty { get; }
    public static ProceduralLanguageRegistry BuiltIn { get; }   // sql, c, internal
    public ProceduralLanguageRegistry With(IProceduralLanguage language);                        // all descriptor names
    public ProceduralLanguageRegistry WithAlias(LanguageName name, IProceduralLanguage language); // custom CREATE LANGUAGE names
    public ProceduralLanguageRegistry Without(string name);
    public bool TryResolve(string name, [NotNullWhen(true)] out ProceduralLanguageRegistration? registration); // ordinal
    public ImmutableArray<ProceduralLanguageRegistration> Registrations { get; }
}
public sealed class ProceduralLanguageRegistration
{
    public LanguageName Name { get; }
    public IProceduralLanguage Provider { get; }
    public ProceduralLanguageDescriptor Descriptor { get; }    // snapshot taken once at registration
}
```

`With` validates the following at configuration time and throws `ArgumentException` on failure:
- the descriptor can be read
- the contract major version matches and the minor version is <= the host's
- names are unique
- names are valid language names.

Parsing never throws.

### 8.2 Model and results
```csharp
public sealed class EmbeddedCodeModel
{
    public static EmbeddedCodeModel Create(SqlSyntaxTree tree, ProceduralLanguageRegistry registry, EmbeddedLanguageOptions? options = null);
    public static EmbeddedCodeModel Create(SqlScript script, ProceduralLanguageRegistry registry, EmbeddedLanguageOptions? options = null);
    public ImmutableArray<EmbeddedCodeSite> Sites { get; }                    // lazy
    public EmbeddedCodeSite? GetSite(StatementSyntax statement);
    public EmbeddedSource? GetSource(EmbeddedCodeSite site);                  // lazy decode; no plugin call
    public EmbeddedCode GetCode(EmbeddedCodeSite site, CancellationToken cancellationToken = default);
    public ImmutableArray<Diagnostic> GetDiagnostics(DiagnosticScope scope = DiagnosticScope.Default,
                                                     CancellationToken cancellationToken = default);
    public void Classify(TextSpan hostSpan, ICollection<ClassifiedSpan> output);   // embedded classes in host coordinates
}
[Flags] public enum DiagnosticScope { Utility = 1, Embedded = 2, Provider = 4, Advisory = 8, Nested = 16, Default = Utility | Embedded | Provider }

public enum EmbeddedCodeStatus : byte
{
    Analyzed, UtilityError, UnknownLanguage, NoInlineHandler,
    NotValidated,          // check_function_bodies = off or no validator (unless ForceBodyValidation)
    SkippedHostErrors,     // statement has raw_parser errors; PostgreSQL never gets this far
    UndecodableLiteral, ProviderFailed, DepthLimitExceeded,
}

public sealed class EmbeddedCode
{
    public EmbeddedCodeSite Site { get; }
    public EmbeddedCodeStatus Status { get; }
    public ProceduralLanguageRegistration? Language { get; }
    public EmbeddedSource? Source { get; }
    public IEmbeddedSyntax? Syntax { get; }
    public bool TryGetSyntax<T>([NotNullWhen(true)] out T? syntax) where T : class, IEmbeddedSyntax;
    public ImmutableArray<Diagnostic> Diagnostics { get; }     // this site only: Embedded/Advisory/Provider
    public ImmutableArray<EmbeddedRegion> Regions { get; }
    public EmbeddedCodeModel? GetNestedModel(EmbeddedRegion region);   // SQL regions -> nested sites; maps composed
}

public sealed record EmbeddedLanguageOptions
{
    public SessionSettings Settings { get; init; } = SessionSettings.PostgresDefaults;
    public bool TrackSessionSettings { get; init; } = true;    // apply SET/RESET of consumed GUCs in script order
    public bool ForceBodyValidation { get; init; }             // analyze even when PostgreSQL would not
    public bool AnalyzeStatementsWithErrors { get; init; }     // recovery trees; results flagged
    public bool AtomicQueryString { get; init; }               // one simple-query string: any raw_parser error blocks all sites
    public int MaxNestingDepth { get; init; } = 8;
    public TimeSpan? ProviderTimeout { get; init; }            // cooperative
    public ProviderOutputValidation OutputValidation { get; init; } = ProviderOutputValidation.Bounds; // | Full
    public IRoutineContextResolver? ContextResolver { get; init; }
    public ICatalogView? Catalog { get; init; }
    public int ServerVersionNum { get; init; } = 190000;
    public ServerEncoding ServerEncoding { get; init; } = ServerEncoding.Utf8;
    public bool RetainResults { get; init; } = true;           // false: recompute on demand (huge dumps)
}
```

Usage:
```csharp
var registry = ProceduralLanguageRegistry.BuiltIn.With(PlpgsqlLanguage.Instance);
var tree  = SqlSyntaxTree.Parse(SourceText.From(sql));      // unchanged; raw_parser diagnostics only
var model = EmbeddedCodeModel.Create(tree, registry);       // O(1)
foreach (var site in model.Sites)
{
    var code = model.GetCode(site);                         // first touch parses; later calls are cached
    if (code.TryGetSyntax(out PlpgsqlSyntaxTree? pl)) { /* typed PL/pgSQL tree */ }
    foreach (var d in code.Diagnostics)
    {
        var exact = d.Location.HostLocation;                // true span in the host text
        var pg    = PostgresErrorPresentation.Present(d, clientText);   // what psql would print
    }
}
```

### 8.3 Laziness and cost
- **Nothing in the SQL lexer or parser changes.** Without a model there is zero cost.
- **Site discovery**
  - is cheap and lazy
  - allocates nothing for trees without sites
  - never decodes literals.
- **Decoding**
  - happens per site, on first request
  - for `$$` bodies allocates only the `EmbeddedSource` object: a window and an identity map
  - for quoted forms allocates one string and a segment array sized by the number of escapes.
- **Plugins** run per site, on first `GetCode`. The SQL fragments of first-party plugins are windows over the body, which itself is a window over the host string. A copy is made only where PostgreSQL rewrites text (INTO redaction).

### 8.4 Threading and immutability
- **Immutable inputs and outputs.** Every input given to plugins is immutable: `SourceText`, records and `ImmutableArray`s. Every result is immutable and published safely.
- **Lazy caches** (line tables, maps, nested models) use `Interlocked.CompareExchange` publication with benign races.
- **Single flight per site.**
  - One thread runs the provider while concurrent callers for the same site wait.
  - If the running call is cancelled by *its own* caller, it is not cached, and a waiting caller re-runs it with its own token.
  - A timeout produces a Provider diagnostic that is not cached.
  - Completed slots are read lock-free.
- **No re-entrancy.** `EmbeddedParseContext` exposes no model, so a plugin cannot call back into the cache and deadlock.
- **Nesting.** Nested models are separate objects, so there is no lock ordering to get wrong.

### 8.5 Session settings
Effective settings for a site are built in this order:
1. `options.Settings`
2. top-level `SET`/`SET LOCAL`/`RESET`/`RESET ALL` statements that precede the site in the script, for `check_function_bodies`, `backslash_quote` and every plugin's `ConsumedSettings`. SET LOCAL lasts until the next COMMIT, ROLLBACK or END. This is documented as an approximation.
3. the function's `SetItems` — only when `check_function_bodies` is on (pg_proc.c 742–753). `FROM CURRENT` takes the tracked value, or "unknown".

Consequences:
- `SET check_function_bodies = false;`, which pg_dump emits, makes CREATE sites `NotValidated` unless `ForceBodyValidation` is set.
- DO is still compiled in that case: PL/pgSQL skips only its embedded SQL checks.

### 8.6 Error isolation and output validation
```csharp
EmbeddedCode Run(Slot slot, EmbeddedParseContext ctx)
{
    EmbeddedParseResult result;
    try { result = slot.Registration.Provider.Parse(ctx); }
    catch (OperationCanceledException) when (ctx.CallerToken.IsCancellationRequested) { throw; }      // caller's choice; not cached
    catch (InsufficientExecutionStackException) when (!ctx.OnLargeStack) { return RerunOnLargeStack(slot, ctx); } // once, 256 MB
    catch (Exception ex) { return ProviderFailed(slot, ex); }   // Provider-layer diagnostic; never rethrown
    return Validate(result, ctx) is { } problem ? ProviderFailed(slot, problem) : Accept(slot, result);
}
```
- **Validation.** The host validates every result before accepting it:
  - spans are within `Text`
  - `Syntax.ToBody` maps into the body
  - SQLSTATE matches `[0-9A-Z]{5}`
  - messages are non-empty
  - regions are in bounds and their maps are monotone
  - the severity is known.

  `Full` validation additionally checks round-trip and determinism by parsing twice and comparing structurally; the conformance kit uses it. Invalid output is discarded, which is safer than surfacing wrong positions.
- **Every plugin-facing call is wrapped** the same way: `Descriptor` at registration, `Classify`, and `IEmbeddedSyntax` members called by the host.
- **What cannot be caught:**
  - StackOverflow — mitigated by `StackGuard` and the large-stack retry
  - an infinite loop that ignores cancellation
  - native crashes in P/Invoke-based plugins.

  These are documented, and the conformance kit fuzzes for them. Out-of-process hosting is not provided.

## 9. Diagnostics: layers and separation

| Layer | Meaning | Where |
|---|---|---|
| RawParser | exactly raw_parser for the host text | `SqlSyntaxTree.GetDiagnostics()` **only** |
| Utility | PostgreSQL's CREATE FUNCTION/DO checks before the language runs (5.1) | `site.UtilityDiagnostics`, model |
| Embedded | what the language's validator, inline handler or first-call compile reports, with `Phase` | `code.Diagnostics`, model |
| Advisory | plugin extras PostgreSQL never reports (lint, speculative dynamic SQL) | only with `DiagnosticScope.Advisory` |
| Provider | host-generated: plugin threw, timed out or returned invalid output | `code.Diagnostics`, model |

```csharp
namespace PostgreSQL.Parser.Diagnostics;

public enum DiagnosticLayer : byte { RawParser, Utility, Embedded, Advisory, Provider }

public sealed class Diagnostic
{
    public DiagnosticLayer Layer { get; }
    public string Component { get; }            // "raw_parser", "functioncmds", "plpgsql", "plpgsql/raw_parser:DEFAULT", "host"
    public EmbeddedPhase? Phase { get; }
    public DiagnosticSeverity Severity { get; }
    public string? SqlState { get; }
    public string Message { get; }
    public string? Detail { get; }
    public string? Hint { get; }
    public ImmutableArray<string> Context { get; }
    public Location Location { get; }
    public string? Id { get; }
}

public abstract class Location
{
    public static Location None { get; }
    public abstract SourceLocation? HostLocation { get; }     // exact span in the top-level host text
}
public sealed class SourceLocation : Location { public SyntaxTree Tree { get; } public TextSpan Span { get; } }
public sealed class EmbeddedLocation : Location
{
    public EmbeddedSource Source { get; }     // body or region text, with its composed map
    public TextSpan Span { get; }             // in Source.Text (body-relative)
    public MapPrecision Precision { get; }
    public Location Parent { get; }           // host literal, or the enclosing embedded location
    public LinePositionSpan GetBodyLineSpan(LineBreaks breaks);
}
```

Rules:
- Within one site, the first Error must equal PostgreSQL's, and no later diagnostic may sort before it — the core's rule, applied to embedded code.
- WARNINGs and NOTICEs that PostgreSQL emits before the error (shadowed variables, identifier truncation, including the *duplicate* truncation NOTICE when PL/pgSQL re-lexes SQL) are kept in order.
- Nested sites are validated by PostgreSQL only when the enclosing code runs, so their diagnostics are excluded from default aggregates (`DiagnosticScope.Nested`).

## 10. Embedded tree surface
- **First-party plugins (Exact)** build kernel-based, full-fidelity, immutable trees with the shared generator: typed nodes, closed category bases inside the plugin assembly, token structs indexing a `TokenData[]`, lazy trivia, walkers with depth guards. The kernel `SyntaxTree` implements `IEmbeddedSyntax` with an identity `ToBody`.
- **Third-party plugins** may expose any immutable model behind `IEmbeddedSyntax`, for example an adapter over an existing JavaScript parser. Typed access is `code.TryGetSyntax(out T)`.
- **SQL inside PL code** is a *separate* core tree. It is parsed over a zero-copy window of the body, in the mode PostgreSQL uses, and attached to the PL node that owns it. It is also reported as an `EmbeddedRegion`, so generic tools can classify and diagnose it and the host can discover nested sites in it. This mirrors PostgreSQL, which lexes those characters twice: once with PL keywords, once with core keywords.
- **Generic tooling** uses `model.Classify(hostSpan, ...)`. It merges core token classes with embedded ones mapped into host coordinates; escapes are widened and gaps excluded. Walking everything is `Sites -> GetCode -> Regions -> GetNestedModel`.

## 11. PL/pgSQL as the first plugin (M10)

`PostgreSQL.Parser.PlPgSql` uses only §4/§7 APIs:

```csharp
namespace PostgreSQL.Parser.PlPgSql;

public sealed class PlpgsqlLanguage : IProceduralLanguage
{
    public static PlpgsqlLanguage Instance { get; }
    // Names: ("plpgsql", trusted). ConsumedSettings: plpgsql.variable_conflict, plpgsql.print_strict_params,
    // plpgsql.extra_warnings, plpgsql.extra_errors, check_function_bodies. Fidelity: Exact.
    public ProceduralLanguageDescriptor Descriptor { get; }
    public EmbeddedParseResult Parse(EmbeddedParseContext context);
}

public sealed class PlpgsqlSyntaxTree : SyntaxTree, IEmbeddedSyntax      // tokens = core tokens lexed with the PL keyword table
{
    public static PlpgsqlSyntaxTree Parse(SourceText body, PlpgsqlParseOptions options); // standalone, no host needed
    public PlpgsqlFunctionSyntax Root { get; }             // pl_function: comp_options pl_block opt_semi
}

public sealed partial class PlpgsqlSqlFragmentSyntax : PlpgsqlSyntaxNode   // read_sql_construct / make_execsql_stmt / read_datatype
{
    public partial RawParseMode Mode { get; }
    public SqlSyntaxTree Sql { get; }                      // window of the body, or a redacted copy (INTO)
    public SourceMap SqlToBody { get; }                    // identity, or a Redacted segment over the INTO clause
}
// closed (C# 15) category base inside the plugin assembly -> exhaustive statement switches
public abstract partial class PlpgsqlStatementSyntax : PlpgsqlSyntaxNode { }
```

How the port maps onto the contract:
- **Scanner.**
  - `KeywordTable.Create(22 reserved words)` drives `CoreTokenStream`. ContextualKind carries T_WORD, T_CWORD, T_DATUM, the unreserved K_* kinds, LESS_LESS, GREATER_GREATER and `#`.
  - A namespace model mirrors `plpgsql_ns_*` and is seeded from `RoutineSignature`: `$n` plus names, a duplicate-name check, OUT parameters and the procedure row, `$0` for a polymorphic result, `tg_*`/`tg_event`/`tg_tag` for triggers, FOUND, and the outer label (proname, or `inline_code_block` for DO).
  - It reproduces the 5-token lookahead, MAX_PUSHBACKS and AT_STMT_START, together with a read horizon that flushes each token's lexer diagnostics in PostgreSQL's order.
- **Grammar.** The `pl_gram.y` port is recursive descent, citing each nonterminal.
  - SQL is checked at the same moment `check_sql_expr` runs, which interleaves errors exactly.
  - Assignments choose ASSIGN1/2/3 from namespace resolution.
  - `typeStringToTypeName` semantics are implemented over `ParseSql(..., TypeName)`: empty input or SETOF give "invalid type name", plus its errcontext.
  - `make_return_stmt` and the other signature-dependent errors use `RoutineContext`. `#variable_conflict`, `#print_strict_params` and `#option dump` are honoured, and extra checks follow the settings (Validation only).
- **Quirks reproduced as PostgreSQL position overrides, keeping exact spans:**
  - INTO redaction uses `into_end - into_start` *bytes* of spaces, so PostgreSQL's positions after a non-ASCII INTO target shift right.
  - The "near line N" context is the line of the *latest* `plpgsql_location_to_lineno` call, so the port calls its lineno emulation in Bison's action order.
  - Line counting uses `LineBreaks.LfOnly`.
- **Catalog-dependent errors are not produced without `ICatalogView`:** unknown types, `%TYPE`/`%ROWTYPE` on relations, pseudo-type checks. Validator pseudo-type checks run when `TypeIdentity` is known.

## 12. Other languages
- **PL/Python (Exact for syntax, version-pinned).**
  - It ports the CPython tokenizer and PEG grammar plus the compile-time checks that raise SyntaxError, chosen by `PythonVersion`.
  - It munges the body as in §7.1, names it `__plpython_procedure_<proname>_0`, and normalizes the OID.
  - The PostgreSQL presentation has no position, with message "could not compile PL/Python function "f"" and DETAIL "SyntaxError: ... (<string>, line N)".
  - Literal arguments to `plpy.execute`/`prepare` can become speculative `DynamicSql` regions (Advisory).
- **PL/Perl (BestEffort).** Perl cannot be parsed exactly outside perl, because BEGIN blocks, prototypes and imports change parsing. The plugin models the wrapper, `use_strict` and the trusted/untrusted split. Exactness comes only from the external oracle.
- **PL/Tcl (BestEffort; `HasValidator = HasInlineHandler = false`).**
  - CREATE gives `NotValidated` unless forced, with Phase FirstCall.
  - DO gives NoInlineHandler.
  - Tcl word/command syntax is exact; the semantics of command-specific compilation are best effort.
- **PL/v8, PL/R, PL/Rust, ...** are third-party plugins with their own wrappers. PL/Java's AS is a method reference, so its plugin returns a reference syntax.
- **Oracle-style PL/SQL from forks or extensions.** If its bodies arrive in string constants under a registered language name, a plugin, possibly derived from the PL/pgSQL plugin, fits. Its own DDL syntax does not.

## 13. AOT, trimming, packaging, versioning
- **AOT/trim.**
  - There is no reflection, `Assembly.Load`, `Activator` or module-initializer registration.
  - The contract uses no generic virtual methods.
  - All assemblies set `IsAotCompatible=true`, with IL2xxx/IL3xxx warnings treated as errors.
  - The conformance kit includes a NativeAOT publish smoke test per plugin.
- **Optional compile-time discovery.**
  - Plugins carry `[assembly: ProceduralLanguageProvider(typeof(X))]`.
  - A source generator in the host app emits `registry.WithDiscoveredLanguages()`.
  - Reflection-based loading for dynamic hosts would be a separate package marked `[RequiresUnreferencedCode]`, never the core.
- **Versioning.**
  - SemVer, with additive evolution only through sealed host-owned classes, `init` properties and default interface members.
  - `ContractVersion` is checked at registration.
  - CI runs a binary-compat test that loads a plugin built against the previous minor version.

## 14. Verification

### 1. Mapping and decoding (core, M6)
- **Property tests for every form:**
  - dollar quotes with random tags
  - `''` with doubling and continuation (LF, CR, CRLF, `--` comments, and the `quotecontinuefail` near misses)
  - `E''` with every escape kind, octal/hex bytes composing 2–4-byte UTF-8, `\u`/`\U` and surrogate pairs, and `\'` under each `backslash_quote`
  - `U&''` with the default and custom UESCAPE, doubled escapes and `+XXXXXX`.

  Each case asserts value equality and the §6.1 laws.
- **Oracle for decoding.** For every corpus and generated literal:
  1. Run `CREATE FUNCTION pg_temp.f() ... AS <literal>` with `check_function_bodies=off`.
  2. Read `SELECT prosrc`.
  3. Compare it to `EmbeddedSource.Text`, byte for byte.

### 2. Transposition and presentation oracle (M6)
- A new libpq client, `tools/oracle/pg_validate_client.c` in WSL, replays statements one at a time with the simple-query protocol, so ActivePortal semantics are real.
  - It runs with `lc_messages=C` and UTF-8.
  - It captures every PG_DIAG field (S, C, M, D, H, P, p, q, W) and every NOTICE/WARNING through the notice processor.
- Generated `LANGUAGE sql` bodies with syntax errors at chosen positions are wrapped in every literal form, alone and inside multi-statement strings.
- Gates:
  - `PostgresErrorPresentation.Present` must equal the fields exactly.
  - Our exact body position must equal PostgreSQL's InternalPosition whenever transposition failed.
  - Our exact host position must equal StatementPosition whenever transposition succeeded on the real literal.
  - The deliberate PostgreSQL-is-wrong cases (decoy `$prosrc$` in a comment) are asserted as documented divergences.

### 3. Utility layer
The same client replays CREATE/DO statements with duplicate and missing options in a catalog-ready database, and gates on equality of the first error for every case that is not catalog-dependent.

### 4. PL/pgSQL (M10)
- **Replay oracle.**
  - Corpus files are replayed in order: regress plpgsql.sql, `src/pl/plpgsql/src/sql/*`, contrib, docs, and DO blocks.
  - Each file runs in a fresh database (`CREATE DATABASE ... TEMPLATE template0`), so the catalog state matches the test.
  - Probes and mutants are added in the style of the core plan.
- **Test-only `plpgsql_oracle` build** from the REL_19 PL sources. It adds:
  - a token dump of `plpgsql_yylex` (token, location, length, DATUM/WORD/CWORD classification)
  - a YYDEBUG rule trace for coverage and selection.
- **Gates:**
  - Token-stream equality.
  - Accept/reject equality and equality of the first error's fields (incl. "near line N" and the presentation).
  - Equality of the preceding WARNING/NOTICE sequence.
  - An oracle error that is semantic (classified by SQLSTATE/message list: 42704, 42P01, 42883, pseudo-type 0A000, ...) must have *no* syntax diagnostic of ours at or before its position.
  - Every SQL fragment equals raw_parser in its mode.
- **Settings matrix:** `variable_conflict`, `extra_warnings`/`extra_errors` and `check_function_bodies` on/off (DO).

### 5. Other PLs
- **Their own toolchains**, pinned to the server's versions:
  - `python3 -c "compile(src,'<string>','exec')"` on the composed source
  - `perl -c` on the mkfuncsrc wrapper, with and without strict
  - `tclsh` defining the proc and forcing compile through `tcl::unsupported::disassemble`.
- **End-to-end**, with an oracle built `--with-python --with-perl --with-tcl` (extra WSL dev packages): message equality after OID normalization; the trusted-plperl opcode mask is checked only through PostgreSQL.

### 6. Conformance kit (`PostgreSQL.Parser.Embedded.Testing`, framework-agnostic plus an xunit.v3 adapter)
It checks every provider for:
- determinism (structural equality across runs)
- thread safety (N threads on the same context)
- no exception on fuzzed and truncated bodies, 100k nesting and 10 MB bodies
- diagnostics in bounds and maps monotone
- round-trip if `IsFullFidelity`
- cancellation latency
- an allocation budget
- NativeAOT publish.

### 7. Host isolation
Fault-injection providers throw, recurse deeply, ignore cancellation, return out-of-range spans, return invalid SQLSTATEs or non-deterministic output, and race. Each case asserts the Provider diagnostic, that nothing poisoned the cache, and that core diagnostics are unchanged.

### 8. Benchmarks
- Core parse time with and without a model (must be identical).
- Site discovery on a 50 MB pg_dump.
- Decode and map throughput per form.
- PL/pgSQL plugin throughput vs `plpgsql_validator`, measured with an oracle bench that validates N functions in one transaction.

## 15. Milestones
- **M0:** a `pg_validate_client` (libpq) stub in tools/oracle. The PL toolchain dev packages are noted as optional.
- **M2 (before the freeze):** the kernel/language split (`SqlSyntaxTree` rename), `SourceText` windows, the `Location`/layered `Diagnostic` model, and the shapes of the raw scanner API and `RawParseMode`.
- **M6:**
  - the function/DO node shapes, sites and Utility checks
  - `StringConstantDecoder` + `SourceMap`
  - the `sql`/`c`/`internal` providers and `PostgresErrorPresentation`
  - the decode, transposition and Utility oracles
  - conformance kit v1 and the fault-injection tests.
- **M8:** every `RawParseMode` over windows, made public.
- **M9:** embedded fuzz, performance and pathological cases; script settings tracking.
- **M10:** the PL/pgSQL plugin and its oracles.
- **M12 (optional):** PL/Python, PL/Tcl and PL/Perl (BestEffort), and the third-party plugin guide.

## 16. Open questions for the user
1. Is the Roslyn-style kernel split acceptable? It renames the planned `SyntaxTree` to `SqlSyntaxTree` and makes `token.Kind` an extension property.
2. Should the default stay PostgreSQL-equivalent (`ForceBodyValidation = false`, so pg_dump output with `check_function_bodies = off` reports nothing), or should it favour tooling?
3. Should PL/Python, PL/Perl and PL/Tcl be first-party milestones, or left to third parties using the conformance kit?
4. Do we want the Advisory layer in v1, or only after M10?

### keyDecisions (16)

- Mirror PostgreSQL's own seam: raw parsing never interprets routine bodies. Embedded parsing is a separate, opt-in, lazy layer (EmbeddedCodeModel) that follows validator and inline-handler semantics. SqlSyntaxTree and its diagnostics are unaffected by any registry, so the cost is zero without plugins.
- Split a language-neutral syntax kernel from the SQL layer before the M2 tree-API freeze, as Roslyn splits Microsoft.CodeAnalysis from .CSharp. The kernel holds SyntaxTree, SyntaxNode and SyntaxToken (with RawKind and Language), trivia, lists, SourceText, Diagnostic and Location. PL/pgSQL and later plugins then reuse the TokenData-table tree model and the source generator, which ships as an analyzer package.
- The plugin contract lives in the core assembly (namespace PostgreSQL.Parser.Embedded). PL/pgSQL is built strictly against public API: no InternalsVisibleTo, PublicApiAnalyzers on the core, and a CI build against the core reference assembly.
- Registration is explicit and immutable (ProceduralLanguageRegistry.With/WithAlias), with no reflection, assembly scanning or module initializers, so it is AOT- and trim-safe. Language names are matched ordinally and case-sensitively, exactly like the pg_language lookup. Identifiers are normalized by the lexer; Sconst names are used verbatim. One provider can serve several names (plperl/plperlu) and custom aliases.
- Expose the facilities pl_scanner.c and pl_gram.y rely on: the unfiltered core scanner (core_yylex level) with a pluggable KeywordTable and deferred per-token lexer diagnostics, and parse entry points for every RawParseMode over zero-copy SourceText windows.
- Map positions exactly with SourceMap. Segments are Verbatim, Escape, Gap, Synthetic or Redacted; lookups take start or end affinity, report precision (Exact, Widened or Anchored), and maps compose. The map is built lazily by re-decoding the literal through the lexer's own literal routines with a struct sink. Dollar-quoted bodies become zero-copy windows with identity maps.
- Keep exact positions and PostgreSQL-presented positions as separate values. PostgresErrorPresentation emulates function_parse_error_transpose and match_prosrc_to_query bug for bug, given the client query text. Plugins may override PostgreSQL's body position where it differs from the exact one, for example PL/pgSQL's byte-length INTO redaction.
- Use five diagnostic layers (RawParser, Utility, Embedded, Advisory, Provider) plus an EmbeddedPhase (Validation, InlineCompilation, FirstCall, Execution). Layers are never merged implicitly. Diagnostics from nested sites and speculative regions are left out of default aggregates.
- Compute Utility-layer checks syntactically from ordered option lists, with PostgreSQL's messages, SQLSTATEs and positions. They cover conflicting options, invalid procedure attributes, missing language, missing or duplicate body, too many AS items, missing inline code and a missing inline handler, and they gate plugin dispatch. Catalog checks that PostgreSQL interleaves with them are not modelled.
- Plugins receive a host-built RoutineContext: signature, parameter modes and names, return-type identity hints, SETOF/TABLE, the procedure flag, invocation kind, and effective session settings. Function SET items are applied only when check_function_bodies is on, as ProcedureCreate does. An optional ICatalogView and an IRoutineContextResolver override exist, but plugins must work without a catalog.
- Plugins model wrappers with ComposedSourceBuilder (synthetic, body and atomic-replacement segments), so native compiler positions map back exactly to the body and the host. PostgreSQL-format line numbers are computed from composed coordinates, for example PL/Python's line 2 for body line 1.
- Isolate every provider call: exceptions become Provider-layer diagnostics, and output is validated (bounds, ordering, SQLSTATE format, maps). InsufficientExecutionStack triggers one retry on a large-stack thread. Cancellation is cooperative with an optional timeout, and the caller's own cancellation never poisons the cache.
- Cache one result per site in an explicit EmbeddedCodeModel, computed single-flight, with no global caches. Results are immutable and thread-safe. Plugins must be pure and deterministic, and EmbeddedParseContext exposes no model, so re-entrancy and deadlocks are impossible by construction.
- Ship built-in providers for sql, c and internal that implement the same contract. They prove the pipeline in M6, including the decode and transposition oracles, long before PL/pgSQL exists.
- Expose embedded syntax through IEmbeddedSyntax (text, map to body, fidelity flag, optional classification), with typed access via TryGetSyntax. First-party trees are kernel-based and full-fidelity. Their SQL fragments are separate core trees over zero-copy windows, also reported as EmbeddedRegions so nested sites are discovered generically.
- Plugin descriptors declare fidelity (Exact or BestEffort), validator and inline-handler presence, and the settings they consume. PL/pgSQL and sql are Exact, PL/Python is Exact for syntax but pinned to a version, and PL/Perl and PL/Tcl are BestEffort. The outer grammar is deliberately not pluggable, to keep raw_parser equivalence.

### risks (15)

- The kernel/language split must land before the M2 freeze. Deferring it forces either a duplicated tree stack in every plugin or a breaking API change later (SyntaxTree to SqlSyntaxTree, token.Kind as an extension).
- PostgreSQL-equivalent presentation depends on the exact client query text: psql buffer rules, multi-statement strings and ActivePortal semantics. Wrong input yields wrong transposed positions. Mitigation: an explicit clientQueryText parameter, SqlScript-provided segment text, and oracle gates using a libpq replay client.
- PL/pgSQL compilation interleaves catalog lookups with parsing: DECLARE types, %TYPE and %ROWTYPE, pseudo-type checks. A catalog-free plugin cannot match PostgreSQL's first error when that error is semantic. The oracle must classify such cases, and the optional ICatalogView only narrows the gap.
- Routine facts are syntactic best effort. search_path can shadow trigger, void or record; parameters can be declared with %TYPE; PL/Tcl wrappers depend on composite arguments. Wrong facts change PL/pgSQL compile-time errors and wrapper line numbers. IRoutineContextResolver allows overrides, but the defaults can be wrong in exotic schemas.
- PL/pgSQL has bug-compatibility hazards: INTO redaction sized in bytes; near-line-N derived from the Bison action order of plpgsql_location_to_lineno calls; 5-token lookahead with pushbacks deciding which lexer error surfaces first; duplicated truncation NOTICEs. Each needs a dedicated oracle (token dump and rule trace from a test-only plpgsql build).
- In-process isolation covers only exceptions. It cannot stop a StackOverflow in plugins that bypass StackGuard, infinite loops that ignore cancellation, native crashes from P/Invoke-based plugins, or unbounded memory use. Only conformance fuzzing and documentation mitigate these; out-of-process hosting is not provided.
- External languages drift with their runtimes. PL/Python's grammar follows the server's Python minor version. PL/Perl depends on the perl version, plperl.use_strict and the trusted opcode mask, and cannot be parsed exactly outside perl. PL/Tcl has no validator at all. Users may over-trust BestEffort plugins.
- SourceMap correctness is subtle for byte-producing octal and hex escapes that compose multibyte characters, for surrogate pairs, for the two-stage U& decoding and for continuation gaps. A defect would silently misplace diagnostics. Mitigation: property tests plus oracle comparison of decoded bodies with pg_proc.prosrc, since the corpus has almost no E or U& bodies.
- Session-setting tracking across scripts is approximate: transactions, SET LOCAL, and ALTER ROLE or DATABASE defaults are not fully modelled. This affects SET check_function_bodies = false in pg_dump output and the plpgsql GUCs, and can flip a site between Analyzed and NotValidated.
- Memory grows with EmbeddedCodeModel, which retains every analyzed body and nested model. Very large dumps need RetainResults = false or caller-managed models.
- Contract evolution is costly: a breaking change in the Embedded API forces every plugin to rebuild. Mitigation: sealed host-owned request and result classes, additive changes only, ContractVersion checks at registration, and a binary-compatibility CI test with a plugin built against the previous minor version.
- Single-flight waiting can block threads behind a slow provider. Combined with per-caller cancellation, the concurrency logic needs targeted stress tests.
- The kernel's SyntaxNode is open for derivation, so plugin authors can break tree invariants such as parent wiring and token index ranges. The shared generator and the conformance kit catch most, but not all, misuse.
- Scope pressure: users will ask for Oracle-style DDL (unquoted PL/SQL bodies) or other dialects. These cannot be plugins without breaking raw_parser equivalence and need a separate decision.
- Oracles for PL/Python, PL/Perl and PL/Tcl need extra WSL packages (python3-dev, libperl-dev, tcl-dev) and configure flags. Their outputs contain OIDs and version-specific messages that must be normalized before comparison.
