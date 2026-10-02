# pl-plugin-design / design:api

> Verbatim rendering of agent `a0fd092c03a49f8b2` (phase: Design) from workflow run `wf_0fa7196a-8da`.
> Raw result: [`01-design-api.json`](01-design-api.json). Review fixes from later agents are NOT applied here.

### design

#  Pluggable procedural languages: design (API and extensibility first)

This design extends `C:\Users\brar\.claude\plans\crystalline-puzzling-crab.md`. Everything about the core parser (100 % `raw_parser()` parity, full-fidelity tree, recovery, oracle gates) stays as it is. This section adds a contract that lets separate assemblies supply PL/pgSQL, PL/Python, PL/Perl, PL/Tcl, PL/R, PL/v8 and Oracle-style PLs that use string bodies.

## 0. Answer in one paragraph

Yes, and PostgreSQL itself is pluggable at exactly this point. `raw_parser()` never looks inside a routine body: `AS '…'` and `DO '…'` are plain `Sconst`s. The `pg_language` row named by `LANGUAGE` supplies the validator and inline handler that parse the body later. The design copies that split:

* **The core stays a pure `raw_parser()` port.** It never consults a language, and its accept/reject decisions and diagnostics do not change.
* **A post-parse *embedding layer* handles languages.**
  - It finds code sites.
  - It resolves the language with exactly the rules of `CreateFunction` and `ExecuteDoStmt`.
  - It decodes the body together with an exact position map.
  - It hands the body to a `LanguageSyntaxProvider` that lives in a separate assembly.
* **Providers build their own trees on a shared, language-neutral syntax layer**, which the core tree also derives from. Tooling therefore gets one surface for navigation, classification, diagnostics and position mapping, across every language and nesting level.
* **Providers use host services:**
  - the scan.l lexer with their own keyword table
  - the `RawParseMode` entry points
  - type-name parsing
  - literal decoding
  - a type catalog
  - PostgreSQL-compatible error positions
* **PL/pgSQL (M10) is provider #1** and uses only public API.

## 1. Facts verified in `origin/REL_19_STABLE`

### 1.1 Where code bodies appear (gram.y)
- **`CreateFunctionStmt`** (≈ l. 8500) has 4 alternatives: FUNCTION … `RETURNS func_return`, FUNCTION … `RETURNS TABLE(…)`, FUNCTION without RETURNS, and PROCEDURE. All of them end in `opt_createfunc_opt_list opt_routine_body`.
- **`createfunc_opt_item`** is one of: `AS func_as`, `LANGUAGE NonReservedWord_or_Sconst`, `TRANSFORM transform_type_list`, `WINDOW`, or a `common_func_opt_item`.
  - Items may come in any order, and the grammar allows repeats.
  - `func_as: Sconst | Sconst ',' Sconst`.
  - `Sconst: SCONST`. `base_yylex` turns `USCONST [UESCAPE]` into SCONST.
  - `N''`, `B''` and `X''` are not Sconst.
- **`opt_routine_body`** is `ReturnStmt | BEGIN_P ATOMIC routine_body_stmt_list END_P | ε`, with `routine_body_stmt: stmt | ReturnStmt`. A BEGIN ATOMIC body can therefore contain CREATE FUNCTION or DO; only analysis rejects them. So **code sites can be nested inside core trees.**
- **`DoStmt`** is `DO dostmt_opt_list`, with `dostmt_opt_item: Sconst | LANGUAGE NonReservedWord_or_Sconst`, in any order.
- **ALTER FUNCTION** only takes `common_func_opt_item`, so it has no body and no LANGUAGE.
- **`NonReservedWord`** is `IDENT | unreserved_keyword | col_name_keyword | type_func_name_keyword`. A keyword yields its lowercase text, so `LANGUAGE SQL` gives "sql" through the unreserved `SQL_P`.
- **Places that take only names, never code:**
  - `CreatePLangStmt`: `HANDLER h [INLINE h] [VALIDATOR h | NO VALIDATOR]`. A parameterless `CREATE LANGUAGE x` becomes `CreateExtensionStmt`.
  - `CreateTransformStmt`.
  - `TRANSFORM FOR TYPE` in function options.
  - Trigger and event-trigger `EXECUTE FUNCTION`.
  - `CREATE ACCESS METHOD … HANDLER`.
  - `schema_stmt` contains no functions, and `RuleActionStmt` is DML/NOTIFY only.

### 1.2 How the server resolves the language (functioncmds.c, define.c, pg_language.dat)
- **Duplicate options.** In `compute_function_attributes`, a repeated option raises `errorConflictingDefElem`: 42601 "conflicting or redundant options", positioned at the DefElem `@1`, which is the `AS`/`LANGUAGE` keyword. `WINDOW` in a procedure raises 42P13 "invalid attribute in procedure definition", positioned at WINDOW.
- **Missing LANGUAGE.** With a `sql_body`, the language is "sql". Otherwise the error is 42P13 "no language specified", with no position.
- **Lookup.** The name is looked up with `SearchSysCache1(LANGNAME, name)`: an exact, case-sensitive match.
  - Identifiers were already downcased and truncated by the lexer.
  - Sconst values are used verbatim, so `LANGUAGE 'PLpgSQL'` fails while `LANGUAGE PLpgSQL` works.
  - On failure the error is 42704 `language "%s" does not exist`, with a hint if an extension of that name exists.
- **`interpret_AS_clause`** (all errors 42P13 unless noted):
  - "no function body specified" when there is neither AS nor a SQL body; "duplicate function body specified" when there are both.
  - "inline SQL function body only valid for language SQL".
  - `c`: probin is the first literal; prosrc is the second literal, or the function name when it is missing or "-".
  - Other languages need exactly one literal, otherwise "only one AS item needed for language "%s"".
  - `internal`: an empty prosrc means the function name.
- **`ExecuteDoStmt`:**
  - A duplicate item raises 42601 conflicting, positioned at the item: the second Sconst, or the LANGUAGE keyword.
  - No body raises 42601 "no inline code specified".
  - The default language is `"plpgsql"`, which is hard-coded.
  - An unknown language raises 42704.
  - If the language has no `laninline`, the error is 0A000 `language "%s" does not support inline code execution`.
- **Built-in languages** (pg_language.dat): `internal`, `c`, and `sql` (trusted; it has a validator but no inline handler).
- **In-tree PL extension scripts:** plpgsql, plperl/plperlu and plpython3u declare HANDLER, INLINE and VALIDATOR. pltcl/pltclu declare HANDLER only, so they have no DO support and no checks at CREATE time.

### 1.3 How bodies are validated (pg_proc.c, pl_handler.c, pl_comp.c)
- **When validators run.** `ProcedureCreate` calls the validator. Bodies are checked only when `check_function_bodies` is on, and in that case the function's own `SET` clauses (proconfig) are applied first, so `SET backslash_quote` and `SET plpgsql.extra_errors` affect validation. pg_dump emits `SET check_function_bodies = false;` (pg_backup_archiver.c:3460).
- **`fmgr_sql_validator`** runs `pg_parse_query(prosrc)`, which is `raw_parser` in DEFAULT mode, then runs analysis unless an argument is polymorphic. Errors go through `function_parse_error_transpose`.
- **`plpgsql_validator`:**
  - A return type of trigger or event_trigger selects trigger compilation.
  - It checks for pseudo-types.
  - It calls `plpgsql_compile(fake_fcinfo, true)`, which sets `plpgsql_check_syntax = true` and promotes `extra_warnings/errors` (validator only).
- **DO blocks** use `plpgsql_compile_inline`, which names the block "inline_code_block", sets `plpgsql_check_syntax = check_function_bodies`, and does not use extra checks.
- **`function_parse_error_transpose`** searches the *whole* portal query text for exactly one `$prosrc$` or `'prosrc'`.
  - It handles doubled quotes and backslashes, but not continuation segments.
  - If it finds more than one match, it fails.
  - On a match it reports a statement cursor; otherwise it reports an internal position plus the internal query.

### 1.4 How PL/pgSQL scans and parses (pl_scanner.c, pl_gram.y, pl_comp.c, pl_funcs.c)
- **Lexer.** `plpgsql_scanner_init` calls `scanner_init(str, …, &ReservedPLKeywords, ReservedPLKeywordTokens)`: the core flex lexer with a **different keyword list**.
  - The list has 22 reserved words: all begin by case declare else end for foreach from if in into loop not null or then to using when while.
  - 86 unreserved PL keywords are looked up only by the wrapper, and only when a word is not a variable.
  - scan.l's `N'…'` rule looks up "nchar" in the *active* list; when it is absent, the result is IDENT "n".
- **Word merging.** `plpgsql_yylex` merges A, A.B and A.B.C into T_DATUM, T_WORD or T_CWORD by **namespace lookup**. The result depends on:
  - the start-of-statement rule (`;` BEGIN THEN ELSE LOOP, followed by `:=`, `=` or `[`)
  - `plpgsql_IdentifierLookup` (NORMAL, DECLARE or EXPR)
  
  `<<`, `>>` and `#` are remapped, and PARAM is treated as a word.
- **The namespace** contains:
  - parameters (named, plus `$n` aliases)
  - `found`
  - for DML triggers, new, old and tg_*
  - for event triggers, tg_event and tg_tag
  - the DECLAREd variables
- **The namespace depends on type kinds.** `plpgsql_ns_lookup` never matches a scalar VAR when a second name follows. So `r.x := 1` is accepted only if `r` is a composite REC; for a scalar it fails with `"r.x" is not a known variable`. **Whether PL/pgSQL accepts a body therefore depends on the routine signature and on catalog type kinds.**
- **`make_return_stmt`** raises errors that depend on retset, a void return, procedure kind and OUT parameters.
- **Embedded SQL** is re-parsed by `raw_parser` (`check_sql_expr`) in one of these modes:
  - DEFAULT
  - PLPGSQL_EXPR
  - PLPGSQL_ASSIGN1..3, chosen by the number of name parts
  
  Type names go through `typeStringToTypeName` (TYPE_NAME) followed by a catalog lookup.
- **Fragment text.** A fragment is a verbatim substring of the body, ending at the last token. There are two exceptions:
  - `make_execsql_stmt` **replaces the INTO clause with `into_end_loc - into_start_loc` spaces** (a *byte* count) "so locations still line up", then trims trailing whitespace.
  - `read_cursor_args` checks each argument separately, then assembles a synthetic expression that is not checked.
- **Error positions.** The internal position is `chars(body[0..start)) + errpos − 1`, after which the server calls `function_parse_error_transpose`.

### 1.5 How other PLs wrap the body
- **PL/Python:** `def __plpython_procedure_<name>_<oid>():\n\t`, then the body with each newline replaced by `\n\t` (CRLF is collapsed), compiled by `Py_CompileString`. DO blocks use `__plpython_inline_block`.
- **PL/Perl:** `package main; sub { BEGIN {<imports>} <prolog> <src> }`, with strict mode when `plperl.use_strict` is on.
- **PL/Tcl:** `proc __PLTcl_proc_<oid> {args} {upvar #0 … GD; array set NEW …; <body>}`, built with Tcl list quoting.

### 1.6 How body literals are written
- **Literal forms:**
  - dollar-quoted (verbatim)
  - `'…'` (`''` escapes a quote)
  - `E'…'` (every escape kind)
  - `U&'…' [UESCAPE 'c']`
- **Continuation segments.** Literals can continue across newlines, with `--` comments allowed in between (`quotecontinue`, `special_whitespace`). Decoded offsets therefore differ from source offsets.

## 2. Goals and non-goals

Goals:
- **G1** The core is unchanged and `raw_parser`-exact.
- **G2** Third parties implement languages in separate assemblies against a small, versioned contract.
- **G3** PL/pgSQL is built only against public API.
- **G4** Tooling gets one uniform surface across all languages and nesting levels.
- **G5** Server semantics for language resolution.
- **G6** AOT/trim-safe, lazy, and free when unused.

Non-goals:
- **N1** Extending the outer SQL grammar. Oracle-style unquoted `IS BEGIN … END` bodies and packages are not PostgreSQL 19 syntax, and the core rejects them exactly as `raw_parser` does.
- **N2** Executing code or contacting a server.
- **N3** Semantic analysis of CREATE FUNCTION beyond the language and body checks.
- **N4** Sandboxing untrusted plugins: plugins are trusted in-process code.

## 3. Layering and packages

```
PostgreSQL.Parser.Abstractions  (contract + syntax primitives; SemVer 1.x; package-validated; IsAotCompatible)
  Text/ SourceText, TextSpan, TextMap, EmbeddedText       Diagnostics/ Diagnostic, ServerErrorPosition
  Syntax/ TokenData, TokenTable, LanguageSyntaxTree/Node/Token, lists, Classification, LanguageSyntaxFacts
  Languages/ LanguageSyntaxProvider, LanguageDescriptor, LanguageRegistry, EmbeddedCode, EmbeddedParseContext,
             EmbeddingSite, RoutineSignature, TypeReference, SettingsSnapshot, PostgresSyntaxServices (abstract),
             KeywordTable, LexedText, TypeCatalog, SqlEntryPoints, PostgresCompatibility
        ▲                                 ▲
PostgreSQL.Parser (core, 19.x)            third-party providers that need no typed SQL trees
  implements PostgresSyntaxServices; built-in providers sql/c/internal; code sites; resolution
        ▲
PostgreSQL.Parser.PlPgSql (19.x)  public API only (no InternalsVisibleTo)
PostgreSQL.Parser.Generators       analyzer package; used by core, PL/pgSQL and third parties
PostgreSQL.Parser.Languages.Loading  optional dynamic loader (RequiresUnreferencedCode/RequiresDynamicCode)
PostgreSQL.Parser.Testing          conformance kit for provider authors
```
- **Dependency rules:**
  - The core references only Abstractions and never a provider.
  - Providers reference Abstractions, and the core as well if they want typed SQL trees.
  - The core grants `InternalsVisibleTo` only to its test assemblies; an architecture test enforces this.
- **Solution layout** (`src/…`): new projects are `PostgreSQL.Parser.Abstractions`, `PostgreSQL.Parser.PlPgSql` (M10), `PostgreSQL.Parser.Languages.Loading`, `PostgreSQL.Parser.Testing` and `samples/PlPythonLite`. `PostgreSQL.Parser.Generators` already exists and becomes a packaged analyzer.

## 4. Language-neutral syntax layer: the common surface

The core's closed hierarchy stays closed. Both the core and every provider derive from a small set of **open abstract bases**, in the same way that `CSharpSyntaxNode : SyntaxNode` works in Roslyn. All cross-language tooling is written once against these bases.

```csharp
namespace PostgreSQL.Parser.Syntax; // assembly PostgreSQL.Parser.Abstractions

// 16 bytes, shared by all languages (the plan's TokenData moves here; core reads RawKind as (SyntaxKind)).
public readonly record struct TokenData(ushort RawKind, ushort ContextualRawKind, TokenFlags Flags, int Start, int Length);
[Flags] public enum TokenFlags : uint { None = 0, Missing = 1, Skipped = 2, Keyword = 4, Reserved = 8, Quoted = 16,
                                        HasLexerDiagnostic = 32, Synthetic = 64 /* zero-width, e.g. Python INDENT */ }

public sealed class TokenTable                     // immutable; missing tokens in a side table at negative indices (as in the plan)
{
    public int Count { get; }
    public ref readonly TokenData this[int index] { get; }
    public int FindTokenIndex(int position);         // binary search on Start
}
public sealed class TokenTableBuilder { public int Add(in TokenData t); public int AddMissing(ushort rawKind, int position); public TokenTable ToTable(); }

public abstract class LanguageSyntaxTree
{
    protected LanguageSyntaxTree(LanguageDescriptor language, SourceText text, TokenTable tokens);   // root documents
    protected LanguageSyntaxTree(EmbeddedParseContext context, TokenTable tokens);                   // embedded: wires Embedding/Context

    public LanguageDescriptor Language { get; }
    public SourceText Text { get; }                    // the tree's OWN text (decoded body, fragment, ...)
    public TokenTable Tokens { get; }
    public EmbeddedCode? Embedding { get; }            // null <=> root document or standalone body
    public EmbeddedParseContext? Context { get; }      // registry/settings/services for nested code
    public abstract LanguageSyntaxNode Root { get; }
    public abstract ImmutableArray<Diagnostic> Diagnostics { get; }      // own-text coordinates; may be computed lazily
    public virtual ImmutableArray<EmbeddedCode> GetEmbeddedCode(CancellationToken cancellationToken = default) => [];
    public virtual LanguageSyntaxNode? GetTokenParent(int tokenIndex);      // default: descend from Root, O(depth)
    protected internal virtual Classification ClassifyToken(int tokenIndex) => Language.SyntaxFacts.Classify(in Tokens[tokenIndex]);
    protected internal virtual TriviaList ScanTrivia(TextSpan gap);        // default: whitespace/newlines only
}

public abstract class LanguageSyntaxNode
{
    protected LanguageSyntaxNode() { }
    public abstract LanguageSyntaxTree SyntaxTree { get; }
    public abstract LanguageSyntaxNode? Parent { get; }
    public abstract int RawKind { get; }
    public abstract int FirstTokenIndex { get; }
    public abstract int LastTokenIndex { get; }
    protected internal abstract int SlotCount { get; }                       // generator-emitted
    protected internal abstract LanguageNodeOrToken GetSlot(int index);       // flattened children, text order
    public virtual SyntaxCategory Category => SyntaxCategory.Other;          // Statement, Expression, Declaration, Block, Clause, TypeReference, Name, Literal, List

    // implemented once, on top of the members above
    public TextSpan Span { get; }   public TextSpan FullSpan { get; }   public string KindName { get; }
    public ChildSyntaxList ChildNodesAndTokens();
    public LanguageSyntaxToken FindToken(int position);
    public IEnumerable<LanguageSyntaxNode> Ancestors();
    public DescendantEnumerator DescendantNodesAndTokens(TextSpan? within = null);
    public override string ToString();   public string ToFullString();
}

[Union] public readonly struct LanguageNodeOrToken { /* LanguageSyntaxNode | LanguageSyntaxToken; non-boxing TryGetValue */ }

public readonly struct LanguageSyntaxToken : IEquatable<LanguageSyntaxToken>   // (tree, index), like the core token
{
    public LanguageSyntaxTree SyntaxTree { get; }   public int Index { get; }
    public int RawKind { get; }   public int ContextualRawKind { get; }   public bool IsMissing { get; }
    public TextSpan Span { get; }   public TextSpan FullSpan { get; }   public string Text { get; }
    public Classification Classification { get; }  public LanguageSyntaxNode? Parent { get; }
    public TriviaList LeadingTrivia { get; }        public TriviaList TrailingTrivia { get; }
}

public abstract class LanguageSyntaxFacts            // generator-emitted per language
{
    public abstract string GetKindName(int rawKind);
    public abstract SyntaxCategory GetCategory(int rawKind);
    public abstract Classification Classify(in TokenData token);
}

public readonly record struct Classification(string Name)          // open set; "a.b" falls back to "a"
{
    public static readonly Classification Keyword = new("keyword"), Identifier = new("identifier"),
        QuotedIdentifier = new("identifier.quoted"), String = new("string"), StringEscape = new("string.escape"),
        StringDelimiter = new("string.delimiter"), Number = new("number"), Operator = new("operator"),
        Punctuation = new("punctuation"), Comment = new("comment"), Parameter = new("parameter"),
        Variable = new("variable"), Type = new("type"), Function = new("function"), Label = new("label"), Skipped = new("skipped");
}
public readonly record struct ClassifiedSpan(TextSpan Span, Classification Classification);
```
Changes to the core (the generator emits the overrides):
```csharp
public sealed partial class SyntaxTree : LanguageSyntaxTree
{
    public override SyntaxNode Root { get; }                       // covariant
    public ParseOptions Options { get; }   public RawParseMode Mode { get; }
    public ImmutableArray<CodeSite> CodeSites { get; }            // recorded while parsing, in source order, nested ones included
    public override ImmutableArray<EmbeddedCode> GetEmbeddedCode(CancellationToken cancellationToken = default);
}
public abstract partial class SyntaxNode : LanguageSyntaxNode     // category bases stay `closed`
{
    public sealed override SyntaxTree SyntaxTree { get; }         // covariant return
    public sealed override SyntaxNode? Parent { get; }            // covariant return
    public abstract SyntaxKind Kind { get; }
    public sealed override int RawKind => (int)Kind;
}
public readonly partial struct SyntaxToken { public static implicit operator LanguageSyntaxToken(SyntaxToken t); }
```
- **Generator reuse.** The generator becomes per-language, configured by `[assembly: SyntaxModel(typeof(PlPgSqlSyntaxKind), BaseNode = typeof(PlPgSqlSyntaxNode))]`. It emits fields, constructors, typed and generic child access, visitors and walkers, and `LanguageSyntaxFacts`, so provider authors write only partial node declarations.
- **Shared lists.** `SyntaxList<T>`, `SeparatedSyntaxList<T>` and the pooled builders become `where T : LanguageSyntaxNode` in Abstractions, shared by the core and providers.
- **Typed access stays per language** and exhaustive over each language's own closed categories. Generic tooling uses the base layer; RawKind values are not stable across versions, so KindName should be persisted instead.

## 5. Text, decoding and position mapping

```csharp
namespace PostgreSQL.Parser.Text;

public sealed class SourceText                         // ReadOnlyMemory<char> storage => zero-copy slices
{
    public static SourceText From(string text);
    public SourceText Slice(TextSpan span);            // dollar-quoted bodies and verbatim fragments share storage
    public ReadOnlyMemory<char> Memory { get; }   public int Length { get; }
    public LinePosition GetLinePosition(int position);   public int GetCodePointIndex(int position);   // PG positions are code points
}

/// Monotonic piecewise map from a derived text (decoded body, fragment, wrapped source) to its host text.
public sealed class TextMap
{
    public static TextMap Offset(int length, int hostStart);           // O(1) identity run
    public int Length { get; }   public TextSpan HostSpan { get; }   public ReadOnlySpan<TextMapSegment> Segments { get; }
    public MappedPosition MapToHost(int position);                     // O(log segments)
    public MappedSpan MapToHost(TextSpan span);
    public bool TryMapFromHost(int hostPosition, out int position);
    public TextMap ComposeWith(TextMap hostMap);                       // A->B then B->C  =>  A->C
}
public enum SegmentKind : byte { Verbatim, Escape, Inserted, Removed }
public readonly record struct TextMapSegment(int Start, int Length, int HostStart, int HostLength, SegmentKind Kind);
public enum MappingPrecision : byte { Exact, WithinEscape, Inserted }
public readonly record struct MappedPosition(int Position, MappingPrecision Precision);
public readonly record struct MappedSpan(TextSpan Span, MappingPrecision Precision);

public sealed class TextMapBuilder
{
    public TextMapBuilder(int hostStart);
    public void Verbatim(int length);                  // copied 1:1
    public void Escape(int length, int hostLength);    // atomic: '' -> 1:2, E'\u00e9' -> 1:6, \U0001F600 -> 2:10
    public void Inserted(int length);                  // derived-only text: PL/Python "def ...:\n\t", tabs
    public void Removed(int hostLength);               // host-only text: "'\n-- c\n'" between continuation segments, CR of CRLF
    public TextMap ToTextMap();
}

public sealed class EmbeddedText                       // derived text + its map to the host text
{
    public SourceText Text { get; }   public TextMap Map { get; }   public SourceText HostText { get; }
    public static EmbeddedText Slice(SourceText host, TextSpan span);                   // zero-copy, O(1) map
    public static EmbeddedText Compose(SourceText host, ReadOnlySpan<TextPiece> pieces);
}
public readonly record struct TextPiece
{
    public static TextPiece Host(TextSpan span);                   // verbatim
    public static TextPiece Blank(TextSpan hostSpan, int length);  // `length` spaces (PL/pgSQL INTO redaction uses the UTF-8 byte count)
    public static TextPiece Synthetic(string text, int hostAnchor);
}
```
- **Body decoding (core).** A dollar-quoted body becomes a `Slice`. Other literal forms (`''`, `E''`, `U&''`+UESCAPE, continuations) are decoded once, lazily, by re-scanning the literal. Decoding emits run-length segments, which are more compact than Roslyn's per-char `VirtualChar`, the precedent for this idea. The lexer's hot path is unchanged.
- **Two positions per diagnostic** (§8):
  - An **exact tooling location**: the own-text `Span`, mapped through the composed maps to the root document.
  - A **`ServerErrorPosition`**: what PostgreSQL prints. It is either a statement cursor or an internal position plus the internal query, and is computed by ports of the server's heuristics (`PostgresCompatibility`).

```csharp
namespace PostgreSQL.Parser.Diagnostics;
public sealed record Diagnostic
{
    public required DiagnosticSeverity Severity { get; init; }     // Error, Warning, Notice
    public required string SqlState { get; init; }
    public required string Message { get; init; }
    public string? Detail { get; init; }   public string? Hint { get; init; }   public string? Context { get; init; }
    public TextSpan? Span { get; init; }                            // owner tree's own text; null = "no position" (first-class)
    public ServerErrorPosition ServerPosition { get; init; }
    public required DiagnosticOrigin Origin { get; init; }          // Lexer | Parser | Resolution | Language
    public required LanguageId Language { get; init; }
}
public readonly record struct ServerErrorPosition(ServerPositionKind Kind, int Position, string? InternalQuery); // None|Statement|Internal
```

## 6. Embedding model: how plugin trees relate to the core tree

Five rules:
1. **Embedded code is a separate tree over its own text**, with its own token table and its own closed node hierarchy. It is **never spliced into the host token stream**: the host literal stays one SCONST token, so core fidelity and parity are untouched.
2. **Host and embedded tree are linked by an `EmbeddedCode` object plus a monotonic `TextMap`.** Upward navigation goes through `tree.Embedding`, downward navigation through `GetEmbeddedCode()`.
3. **An embedded tree is created lazily and only through an `EmbeddedCode` owned by a host tree that already exists**, so parent links are available at construction. A provider creates nested code (for example, SQL fragments) the same way, after its own tree exists, and computes the diagnostics that depend on fragments lazily.
4. **The same text may be tokenized twice.** For example, the PL/pgSQL keyword table covers the whole body while the core keyword table covers each SQL fragment, exactly as in the server. **The deepest tree wins** for navigation and classification.
5. **Embedded and resolution diagnostics never appear in `SyntaxTree.Diagnostics`.** That property remains the raw_parser parity surface.

```csharp
namespace PostgreSQL.Parser.Languages;
public sealed class EmbeddedCode
{
    public LanguageSyntaxTree? HostTree { get; }          // null: standalone body (e.g. pg_proc.prosrc)
    public LanguageSyntaxNode? HostNode { get; }          // CREATE FUNCTION / DO node, or the provider node owning a fragment
    public EmbeddingSite Site { get; }
    public LanguageResolution Resolution { get; }
    public EmbeddedText Source { get; }
    public ImmutableArray<Diagnostic> ResolutionDiagnostics { get; }
    public int NestingDepth { get; }
    public DiagnosticTiming Timing { get; }               // AtCreate (validator would report) | AtExecution
    public LanguageSyntaxTree GetTree(CancellationToken cancellationToken = default);   // lazy, cached (Interlocked), never null
    public bool TryGetTree<TTree>([NotNullWhen(true)] out TTree? tree, CancellationToken cancellationToken = default)
        where TTree : LanguageSyntaxTree;
    // providers: sub-regions of their own trees (SQL in PL/pgSQL, EXECUTE '...', plpy.execute("..."))
    public static EmbeddedCode CreateFragment(LanguageSyntaxNode hostNode, EmbeddedText source, LanguageBinding binding,
                                              EmbeddingSiteKind kind = EmbeddingSiteKind.Fragment);
}

public enum EmbeddingSiteKind { FunctionBody, ProcedureBody, InlineBlock, Fragment, Injected }
public enum TriggerKind { None, Dml, Event }   // from RETURNS [pg_catalog.]trigger / event_trigger
public sealed record EmbeddingSite
{
    public required EmbeddingSiteKind Kind { get; init; }
    public RoutineSignature? Routine { get; init; }
    public TriggerKind TriggerKind { get; init; }
    public bool IsValidation { get; init; }       // CREATE-time validator semantics (function/procedure bodies)
    public string? DisplayName { get; init; }     // routine name, or "inline_code_block"
}
public sealed record RoutineSignature
{
    public required ImmutableArray<string> Name { get; init; }
    public required bool IsProcedure { get; init; }
    public required ImmutableArray<RoutineParameter> Parameters { get; init; }   // RETURNS TABLE columns merged as Mode=Table
    public TypeReference? ReturnType { get; init; }   public bool ReturnsSet { get; init; }   public bool IsWindow { get; init; }
    public ImmutableArray<TypeReference> Transforms { get; init; } = [];
    public ImmutableArray<SettingAssignment> Settings { get; init; } = [];      // SET/RESET clauses as written
}
public sealed record RoutineParameter(string? Name, ParameterMode Mode, TypeReference Type, bool HasDefault);
public enum ParameterMode { In, Out, InOut, Variadic, Table }
public sealed record TypeReference
{
    public required ImmutableArray<string> Names { get; init; }   // as gram.y builds TypeName.names (INTEGER -> pg_catalog.int4)
    public ImmutableArray<string> Modifiers { get; init; } = [];  public ImmutableArray<int> ArrayBounds { get; init; } = [];
    public bool IsSetOf { get; init; }   public bool IsPercentType { get; init; }   public required string Text { get; init; }
}
public sealed record SettingAssignment(string Name, SettingAction Action, string? Value);   // TO v | FROM CURRENT | RESET
public sealed class SettingsSnapshot            // immutable, GUC names case-insensitive
{
    public static SettingsSnapshot Empty { get; }
    public SettingsSnapshot With(string name, string value);   public SettingsSnapshot Apply(ImmutableArray<SettingAssignment> clauses);
    public bool TryGetValue(string name, [NotNullWhen(true)] out string? value);
    public bool GetBoolean(string name, bool defaultValue);    // parse_bool semantics
}
```
Facades in the core:
```csharp
public sealed partial class CreateFunctionStatementSyntax { public RoutineBodySite CodeSite { get; } }   // lazy
public sealed partial class DoStatementSyntax            { public InlineBlockSite CodeSite { get; } }
public abstract class CodeSite
{
    public SyntaxNode Statement { get; }
    public ImmutableArray<LanguageOptionSyntax> LanguageOptions { get; }   // all, in order (first wins)
    public ImmutableArray<StringConstantSyntax> BodyLiterals { get; }      // DO: every Sconst item; FUNCTION: first AS item
    public LanguageResolution Resolve(LanguageRegistry? registry = null);  // default: tree's ParseOptions.Languages
    public EmbeddedCode? EmbeddedCode { get; }                             // null when the body is not a string
}
public sealed class RoutineBodySite : CodeSite
{
    public RoutineSignature Signature { get; }               // neutral projection (reuses the structural-oracle TypeName logic)
    public RoutineBodySyntax? SqlStandardBody { get; }        // RETURN ... | BEGIN ATOMIC ... END: already core nodes, no provider
    public StringConstantSyntax? LinkSymbol { get; }          // AS 'obj', 'sym'
}
public sealed class InlineBlockSite : CodeSite { }
public static class ProceduralCode                            // standalone bodies, e.g. from pg_proc
{
    public static EmbeddedCode FromRoutineBody(string body, string language, RoutineSignature signature, ParseOptions? options = null);
    public static EmbeddedCode FromInlineBlock(string body, string? language = null, ParseOptions? options = null);
}
```

## 7. Language resolution (server-exact, advisory diagnostics)

**Language name value.**
- An identifier gives the lexer-normalized ValueText (ASCII downcase; truncated to NAMEDATALEN−1 with a NOTICE).
- A keyword gives its lowercase text.
- An Sconst (including E'', U&''+UESCAPE and continuations) gives the decoded value verbatim.
- Matching is **ordinal and case-sensitive**. A case-insensitive near-miss adds a "did you mean" hint but never changes the result.

**Lookup order.**
1. The `CatalogNames` of a registered provider.
2. An explicit alias, for example `plpythonu → plpython3`.
3. `CatalogLanguage` rows, taken from a live `pg_language` snapshot or tracked from a script's `CREATE LANGUAGE x HANDLER h`. These map name → handler → the provider whose `HandlerFunctions` contains h.
4. Otherwise the result is `UnknownLanguage`: an `OpaqueSyntaxTree` (one string token). It is reported as 42704 only when the registry is **authoritative**.

**CREATE FUNCTION/PROCEDURE checks** (the server's order; only those that need no catalog):

| # | Check | Diagnostic |
|---|---|---|
| 1 | repeated option of any kind, in option order | 42601 "conflicting or redundant options" at the repeated item |
| 2 | WINDOW in a procedure (inside the same loop) | 42P13 "invalid attribute in procedure definition" at WINDOW |
| 3 | no LANGUAGE: SQL body → "sql" (`ImpliedBySqlBody`), else | 42P13 "no language specified", no position |
| 4 | unknown name and authoritative registry | 42704 `language "%s" does not exist` |
| 5 | neither AS nor a SQL body / both | 42P13 "no function body specified" / "duplicate function body specified" |
| 6 | SQL body with language ≠ sql | 42P13 "inline SQL function body only valid for language SQL" |
| 7 | two AS literals and the provider's `BodyForm` is not `ObjectFileAndSymbol` | 42P13 `only one AS item needed for language "%s"` |

**DO checks:**

| # | Check | Diagnostic |
|---|---|---|
| 1 | repeated Sconst or LANGUAGE item | 42601 conflicting, at the repeated item |
| 2 | no body | 42601 "no inline code specified" |
| 3 | no LANGUAGE | language "plpgsql" (`InlineDefault`) |
| 4 | unknown name and authoritative registry | 42704 |
| 5 | provider lacks `InlineBlocks` | 0A000 `language "%s" does not support inline code execution` |

**Where diagnostics and bodies go.**
- **Resolution diagnostics** have `Origin = Resolution` and are kept in `EmbeddedCode.ResolutionDiagnostics`.
- **SQL-standard bodies** get status `InTreeSqlBody`: they are already core nodes, so no provider is involved.
- **`LANGUAGE sql` string bodies** go to the built-in `sql` provider, which re-parses them with the core parser in Statements mode (= `pg_parse_query`).
- **`c` and `internal`** are built-in providers with `BodyForm` set to `ObjectFileAndSymbol` or `SymbolName`. They produce opaque trees and expose the file and symbol values.

**Effective settings for a body:**
1. Start from the session values: `ParseOptions` typed values plus `ParseOptions.Settings`.
2. Overlay the routine's `SET` clauses, because the server applies proconfig both before validation and at execution.
3. Set `check_function_bodies` and `IsValidation`, which decide whether body diagnostics are CREATE-time (`Timing`).

**Opt-in script tracking (`SqlScript`).** Later statements see changes made earlier in the script:
- `CREATE LANGUAGE … HANDLER` adds a CatalogLanguage row.
- A parameterless `CREATE LANGUAGE x`, or `CREATE EXTENSION x`, marks name x as present.
- Top-level `SET check_function_bodies | backslash_quote | plpgsql.*` updates the settings.

## 8. Provider contract

```csharp
namespace PostgreSQL.Parser.Languages;
public abstract class LanguageSyntaxProvider
{
    protected LanguageSyntaxProvider(LanguageDescriptor descriptor);
    public LanguageDescriptor Descriptor { get; }
    public abstract LanguageSyntaxTree Parse(EmbeddedParseContext context, CancellationToken cancellationToken);
    public virtual bool TryGetService<TService>([NotNullWhen(true)] out TService? service) where TService : class
    { service = null; return false; }      // optional language services (outline, completion, ...) added later without breaks
}
public readonly record struct LanguageId(string Value)
{ public static readonly LanguageId Sql = new("sql"), C = new("c"), Internal = new("internal"), Opaque = new("opaque"); }
public readonly record struct ParseEntryPoint(string Name) { public static readonly ParseEntryPoint Body = new("body"); }
[Flags] public enum LanguageCapabilities { Functions = 1, Procedures = 2, InlineBlocks = 4, DmlTriggers = 8, EventTriggers = 16, WindowFunctions = 32 }
public enum BodyForm { SourceText, ObjectFileAndSymbol, SymbolName }
public enum SyntaxFidelity { Exact, CatalogDependent, Approximate }
public sealed record LanguageDescriptor
{
    public required LanguageId Id { get; init; }                         // "plpgsql", "plpython3"
    public required string DisplayName { get; init; }                    // "PL/pgSQL"
    public required ImmutableArray<string> CatalogNames { get; init; }   // pg_language.lanname values: ["plperl","plperlu"]
    public ImmutableArray<string> HandlerFunctions { get; init; } = [];  // ["plpgsql_call_handler"]
    public LanguageCapabilities Capabilities { get; init; } = LanguageCapabilities.Functions | LanguageCapabilities.Procedures;
    public BodyForm BodyForm { get; init; } = BodyForm.SourceText;
    public SyntaxFidelity Fidelity { get; init; } = SyntaxFidelity.Exact;
    public int TargetServerMajorVersion { get; init; }                   // 0 = version-independent
    public ImmutableArray<ParseEntryPoint> EntryPoints { get; init; } = [ParseEntryPoint.Body];
    public required LanguageSyntaxFacts SyntaxFacts { get; init; }
}
public sealed class EmbeddedParseContext                 // created by the host
{
    public EmbeddedCode Owner { get; }   public EmbeddedText Source { get; }   public EmbeddingSite Site { get; }
    public ParseEntryPoint EntryPoint { get; }   public LanguageResolution Resolution { get; }   // e.g. plperl vs plperlu
    public SettingsSnapshot Settings { get; }    public bool CheckFunctionBodies { get; }
    public PostgresSyntaxServices Services { get; }   public LanguageRegistry Languages { get; }   public int NestingDepth { get; }
}
```
**Rules for providers** (checked by `PostgreSQL.Parser.Testing`):
1. **No exceptions.** `Parse` never throws, except `OperationCanceledException`, and always returns a complete tree with Roslyn-style missing and skipped tokens.
2. **Full fidelity.** Token FullSpans partition `Source.Text`, so `Root.ToFullString() == Source.Text.ToString()`.
3. **Deterministic and thread-safe.** The provider instance is stateless; trees are immutable; lazy members are published atomically.
4. **Linear time and stack-safe** (`Services.RunWithSufficientStack`).
5. **Diagnostics.** Spans are in the tree's own text. For Exact and CatalogDependent providers, the **first Error is the one the server's validator or inline handler reports**, and `ServerPosition` is filled in using `PostgresCompatibility`.
6. **Nested code only through `EmbeddedCode.CreateFragment`.**
7. **No code execution and no I/O.**

**Guarantees from the host:**
- A provider exception becomes an XX000 diagnostic (`Origin = Language`) with an opaque fallback tree. The flag `PropagateProviderExceptions` exists for provider development.
- Nesting depth is limited.
- Cancellation is honored.
- Results are cached.

## 9. Host services

```csharp
public abstract class PostgresSyntaxServices   // implemented by core; new members are only ever virtual with defaults
{
    public abstract int ServerMajorVersion { get; }            // 19
    public abstract int NameDataLength { get; }                // 64
    public abstract KeywordTable SqlKeywords { get; }          // kwlist.h (500)
    // scan.l core_yylex with a caller-supplied keyword table (= scanner_init(str, extra, keywordlist, keyword_tokens));
    // no base_yylex filtering (PL/pgSQL calls core_yylex directly).
    public abstract LexedText Lex(SourceText text, TextSpan span, KeywordTable keywords, LexerSettings settings);
    public abstract TriviaList ScanTrivia(SourceText text, TextSpan gap);                    // whitespace, --, nested /* */
    public abstract string NormalizeIdentifier(ReadOnlySpan<char> identifier, out bool truncated);   // downcase_truncate_identifier
    public abstract EmbeddedText DecodeLiteral(LexedText lexed, int tokenIndex);              // value + map (all literal forms)
    public abstract LanguageBinding GetSqlBinding(ParseEntryPoint entryPoint);                // for CreateFragment
    public abstract TypeReferenceResult ParseTypeReference(SourceText text, TextSpan span, SettingsSnapshot settings); // RAW_PARSE_TYPE_NAME, no tree kept
    public abstract TypeCatalog Types { get; }                 // built-in pg_type table by default; user catalog optional
    public virtual T RunWithSufficientStack<T>(Func<T> parse); // re-runs on a 256 MB thread, as the core does
    public virtual bool TryGetService<TService>([NotNullWhen(true)] out TService? service) where TService : class;
}
public static class SqlEntryPoints   // = RawParseMode
{
    public static readonly ParseEntryPoint Statements = new("sql.statements");            // RAW_PARSE_DEFAULT
    public static readonly ParseEntryPoint TypeName = new("sql.type-name");               // RAW_PARSE_TYPE_NAME
    public static readonly ParseEntryPoint PlpgsqlExpression = new("sql.plpgsql-expr");   // RAW_PARSE_PLPGSQL_EXPR
    public static ParseEntryPoint PlpgsqlAssignment(int nameParts);                        // RAW_PARSE_PLPGSQL_ASSIGN1..3
}
public sealed class KeywordTable                 // FrozenDictionary + alternate ReadOnlySpan<char> lookup, ASCII-only fold
{
    public static KeywordTable Create(params ReadOnlySpan<KeywordDefinition> keywords);   // validates lowercase ASCII, unique
    public int MaxLength { get; }
    public bool TryLookup(ReadOnlySpan<char> word, out KeywordDefinition keyword);         // allocation-free
}
public readonly record struct KeywordDefinition(string Text, ushort Id, KeywordCategory Category = KeywordCategory.Reserved);
public readonly record struct LexerSettings(BackslashQuote BackslashQuote = BackslashQuote.SafeEncoding);
public enum LexicalKind : byte { EndOfInput, Identifier, UnicodeIdentifier, Keyword, String, UnicodeString, BitString, HexString,
    Integer, Numeric, Parameter, Operator, Typecast, DotDot, ColonEquals, EqualsGreater, LessEquals, GreaterEquals, NotEquals, Character }
public readonly record struct LexicalToken(LexicalKind Kind, ushort KeywordId, int Start, int Length, LexicalFlags Flags);
public sealed class LexedText
{
    public SourceText Text { get; }   public ImmutableArray<LexicalToken> Tokens { get; }
    public ImmutableArray<LexerDiagnostic> Diagnostics { get; }  // tagged with the token index where flex raises them,
    public string GetValueText(int tokenIndex);                   // so providers flush them at their read horizon
}
public abstract class TypeCatalog
{
    public static TypeCatalog BuiltIn { get; }                    // source-generated from pg_type.dat
    public abstract bool TryResolve(TypeReference type, SettingsSnapshot settings, out TypeInfo info);   // kind: Base/Composite/Domain/Enum/Pseudo/Range/...
}
public static class PostgresCompatibility                         // exact ports, positions = 1-based code points
{
    public static ServerErrorPosition TransposeBodyError(string portalQueryText, string prosrc, int internalPosition); // function_parse_error_transpose
    public static int FragmentPositionToBody(SourceText body, int fragmentStart, int fragmentPosition);              // plpgsql_sql_error_callback
    public static string FormatSyntaxError(string message, string? nearText);                                       // "at or near" / "at end of input"
}
```
- **The core lexer runs on any keyword table.** Each keyword is returned as `Keyword` plus the table's `Id`, and the `N''` rule consults the active table for "nchar". The core itself uses `SqlKeywords`, so this is the same code path, not a fork.

## 10. Registration and loading

```csharp
public sealed class LanguageRegistry                       // immutable; FrozenDictionary keyed by ordinal catalog name
{
    public static LanguageRegistry Empty { get; }
    public ImmutableArray<LanguageSyntaxProvider> Providers { get; }   public bool IsAuthoritative { get; }
    public LanguageRegistry Add(LanguageSyntaxProvider provider);      // throws on duplicate catalog name (fail fast)
    public LanguageRegistry Replace(LanguageSyntaxProvider provider);
    public LanguageRegistry WithAlias(string catalogName, LanguageId target);
    public LanguageRegistry WithCatalog(IEnumerable<CatalogLanguage> rows, bool authoritative = true);
    public bool TryResolve(string catalogName, out LanguageBinding binding);
}
public sealed record CatalogLanguage(string Name, string? Handler, string? InlineHandler, string? Validator, bool Trusted);
public sealed record LanguageBinding(LanguageSyntaxProvider Provider, ParseEntryPoint EntryPoint, string MatchedName, BindingSource Source);

// core
public static class PostgresLanguages
{
    public static LanguageSyntaxProvider Sql { get; }   public static LanguageSyntaxProvider C { get; }
    public static LanguageSyntaxProvider Internal { get; }
    public static LanguageRegistry BuiltIn { get; }     // Empty.Add(Sql).Add(C).Add(Internal)
}
public sealed record ParseOptions
{
    public int NameDataLength { get; init; } = 64;
    public BackslashQuote BackslashQuote { get; init; } = BackslashQuote.SafeEncoding;
    public LanguageRegistry Languages { get; init; } = PostgresLanguages.BuiltIn;
    public SettingsSnapshot Settings { get; init; } = SettingsSnapshot.Empty;      // check_function_bodies, plpgsql.*, plperl.use_strict ...
    public TypeCatalog Types { get; init; } = TypeCatalog.BuiltIn;
    public EmbeddedCodeOptions EmbeddedCode { get; init; } = EmbeddedCodeOptions.Default;
}
public sealed record EmbeddedCodeOptions
{
    public EmbeddedCodeMode Mode { get; init; } = EmbeddedCodeMode.OnDemand;   // OnDemand | Eager (parallelizable) | Disabled
    public int MaxNestingDepth { get; init; } = 16;
    public bool PropagateProviderExceptions { get; init; }
}

// in PostgreSQL.Parser.PlPgSql
public static class PlPgSqlLanguage
{
    public static LanguageSyntaxProvider Provider { get; } = new PlPgSqlSyntaxProvider();
    extension(LanguageRegistry registry) { public LanguageRegistry AddPlPgSql() => registry.Add(Provider); }
}

// usage
var options = ParseOptions.Default with { Languages = PostgresLanguages.BuiltIn.AddPlPgSql().Add(new PlPythonSyntaxProvider()) };
var tree = SyntaxTree.Parse(sql, options);
foreach (var code in tree.GetEmbeddedCode())
    if (code.TryGetTree(out PlPgSqlSyntaxTree? pl)) { /* typed PL/pgSQL access */ }
```
**Dynamic loading** (an optional package; not supported with NativeAOT):
```csharp
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]              // in Abstractions
public sealed class LanguageSyntaxProviderAttribute(
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type providerType) : Attribute
{ public Type ProviderType { get; } = providerType; }

public static class LanguagePluginLoader                                         // PostgreSQL.Parser.Languages.Loading
{
    [RequiresUnreferencedCode("Loads assemblies at run time."), RequiresDynamicCode("Loads assemblies at run time.")]
    public static LanguagePluginLoadResult LoadFromDirectory(string directory, LanguagePluginLoadOptions? options = null);
}
public sealed record LanguagePluginLoadResult(ImmutableArray<LanguageSyntaxProvider> Providers, ImmutableArray<LanguagePluginLoadError> Errors)
{ public LanguageRegistry AddTo(LanguageRegistry registry); }
```
- **Isolation.** Each plugin gets its own `AssemblyLoadContext` with an `AssemblyDependencyResolver`.
- **Type identity.** The contract assemblies (Abstractions, and the core if the plugin references it) are always resolved from the default context.
- **Version check.** A plugin is refused unless its Abstractions major version matches the host's.
- **Not automatic.** The loader runs only when the application calls it, from a directory the application names.

## 11. Tooling surface across trees

```csharp
public static class EmbeddedNavigation
{
    extension(LanguageSyntaxTree tree)
    {
        public LanguageSyntaxTree RootTree { get; }
        public MappedSpan MapToRoot(TextSpan span);                                    // composes TextMaps up the chain
        public LanguageSyntaxToken FindDeepestToken(int rootPosition, CancellationToken ct = default);
        public ImmutableArray<ClassifiedSpan> ClassifyDeep(TextSpan rootRange, CancellationToken ct = default);
        public ImmutableArray<MappedDiagnostic> GetDiagnosticsDeep(CancellationToken ct = default);
    }
    extension(LanguageSyntaxNode node) { public IEnumerable<LanguageSyntaxNode> AncestorsAcrossEmbeddings(); }
}
public readonly record struct MappedDiagnostic(Diagnostic Diagnostic, LanguageSyntaxTree Tree, MappedSpan RootSpan);
```
**Merge rules:**
- **Classification:** the deepest tree wins. Inside a host string, escape atoms are `string.escape`, quotes and dollar tags are `string.delimiter`, `Removed` segments keep the host classification, and `Inserted` text never surfaces.
- **Generic walking:** `LanguageSyntaxWalker` has an optional `VisitEmbedded(EmbeddedCode)` hook.
- **Outline and folding** come from `SyntaxCategory.Block`, `Statement` and `Declaration`.
- **Diagnostics and positions:** diagnostics carry both the exact `RootSpan` and the server-compatible `ServerPosition`.
- **Predicted server error:** `CodeSite.PredictServerError()` returns the first error PostgreSQL would report, as far as syntax can tell. It checks the core `raw_parser` error first, then resolution diagnostics in server order, then the provider's first error, but only when `Timing == AtCreate`.

## 12. PL/pgSQL as provider #1 (M10, public API only)

**Descriptor.**

| Field | Value |
|---|---|
| Id / catalog name | `plpgsql` / `["plpgsql"]` |
| Handler | `plpgsql_call_handler` |
| Capabilities | all |
| Fidelity | `CatalogDependent` |
| Target server major | 19 |

**How each server behavior is reproduced:**
- **Lexer.** `Services.Lex(body, PlPgSqlKeywords.Reserved /*22*/)` is the `core_yylex` call. A wrapper reproduces `plpgsql_yylex` over the eager token array:
  - A/A.B/A.B.C merging
  - the start-of-statement rule and the NORMAL/DECLARE/EXPR lookup modes
  - the 86 unreserved keywords, through its own `KeywordTable`
  - remapping of `<<`, `>>` and `#`
  - PARAM treated as a word
  - peek and pushback semantics

  `ContextualRawKind` holds T_DATUM/T_WORD/T_CWORD, which is the parser's view, like NOT_LA in the core.
- **Scopes.** Scopes come from `Site.Routine` (parameters and `$n` aliases, OUT parameters) and `TriggerKind` (new/old/tg_*, tg_event/tg_tag), plus `found` and the DECLARE sections.
  - VAR versus REC comes from `Services.Types`. Built-in types are exact; an unknown user type is `TypeKind.Unknown`, handled by a documented heuristic and flagged.
  - Types and `%TYPE`/`%ROWTYPE` are parsed eagerly through `ParseTypeReference`.
- **SQL fragments.** Each SQL construct records its span(s) and entry point, and gets `EmbeddedCode.CreateFragment(...)` lazily.
  - Assignments use `PlpgsqlAssignment(n)`.
  - In an integer FOR loop, the fragment is re-checked as `PlpgsqlExpression`.
  - Cursor arguments are separate fragments.
  - INTO is redacted with `TextPiece.Blank(intoSpan, Utf8ByteCount(intoText))`, so server positions are reproduced byte for byte.
- **Diagnostics.**
  - Messages follow `plpgsql_yyerror`.
  - Fragment errors come from the fragment trees.
  - Ordering is the server's discovery order.
  - `ServerPosition` is filled through `FragmentPositionToBody` and `TransposeBodyError`.
  - `Context` is "compilation of PL/pgSQL function "%s" near line %d", with "inline_code_block" for DO.
  - Fragment checks are on when `IsValidation`, or for DO blocks when `check_function_bodies` is on.
  - `plpgsql.extra_warnings/extra_errors` (for example shadowed_variables) apply only when `IsValidation`.
  - `#variable_conflict`, `#print_strict_params` and `#option dump` are parsed as compile options.
- **Optional injection.** Constant strings passed to `EXECUTE '…'` or `format('…')` can be exposed as `Injected` SQL sites. This is off by default.
- **Oracle.** Extend `pg_parse_oracle` with validator-only runs: CREATE FUNCTION inside a rolled-back subtransaction with `check_function_bodies = on`. DO blocks would go through `plpgsql_compile`, which is PGDLLEXPORT, with a fake fcinfo, or through a patched oracle build that exports `plpgsql_compile_inline`.
  - Corpora: `src/pl/plpgsql/src/sql`, regress `plpgsql.sql`, and the bodies in contrib and the docs.
  - Gates: the first diagnostic and `ServerPosition` must match, with a catalog that matches the oracle database.

## 13. Other languages on the same contract

| Language | Catalog names (server) | DO / validator | Provider strategy |
|---|---|---|---|
| PL/Python | plpython3u | yes / yes | Own lexer. The tree covers the user's body; an internal TextMap gives munged-source lines (`def …():\n\t`, tab per line). `TD`/`GD`/`SD`/`plpy` are globals. `plpy.execute/prepare("…")` becomes a `Statements` fragment, and type-list strings become `TypeName`. |
| PL/Perl | plperl, plperlu | yes / yes | `Approximate` (Perl is not statically parseable). `$_TD`, `@_`. `spi_exec_query('…')` becomes SQL. `plperl.use_strict` comes from Settings. |
| PL/Tcl | pltcl, pltclu | no / no | No `InlineBlocks`, so DO reports 0A000. Diagnostics have `Timing = AtExecution`. |
| PL/R, PL/v8, PL/Lua, PL/Java | from each extension script | from each extension script | The descriptor declares names, handler functions and capabilities. |
| Oracle-like PLs from extensions | extension-defined | — | String bodies only. They can reuse `Lex` with their own keyword table, plus `SqlEntryPoints`, exactly like PL/pgSQL. |

A sample provider, `samples/PlPythonLite`, ships before 1.0. It is tokenizer-level with a wrapper map and nested SQL detection, and it tests the contract on a lexer that is not PostgreSQL's.

## 14. Packaging and versioning
- **Packages:** `PostgreSQL.Parser.Abstractions` (1.x), `PostgreSQL.Parser` (19.x, depends on Abstractions [1.0, 2.0)), `PostgreSQL.Parser.PlPgSql` (19.x), `PostgreSQL.Parser.Generators` (analyzer), `PostgreSQL.Parser.Languages.Loading` and `PostgreSQL.Parser.Testing`. Third parties publish under their own prefix.
- **Package validation.** Abstractions uses `EnablePackageValidation` with `PackageValidationBaselineVersion`. Minor versions are additive only.
- **What the host implements** (`PostgresSyntaxServices`, `TypeCatalog.BuiltIn`) only ever gains **virtual members with defaults**. This lets a newer Abstractions run with an older core. Optional features are discovered through `TryGetService`.
- **What plugins derive from** (`LanguageSyntaxProvider`, `LanguageSyntaxTree`, `LanguageSyntaxNode`, `LanguageSyntaxFacts`) is an abstract class, so it can be versioned. Contract enums may grow, and consumers must handle unknown values. `closed` is not used in Abstractions for sets that PostgreSQL may extend.
- **Experimental first.** The whole contract ships with `[Experimental("PGP001")]` until PL/pgSQL and PlPythonLite pass the conformance kit. Abstractions 1.0 is released together with PL/pgSQL GA.
- **Version skew.** `TargetServerMajorVersion` is compared with `Services.ServerMajorVersion`; a mismatch produces an Info diagnostic once per language.

## 15. Integration into the plan's milestones
- **M0:**
  - Create Abstractions and move Text, Diagnostics and TokenData into it.
  - Make the generator per-language.
  - Smoke-test that C# 15 accepts a closed category deriving from an open abstract base in another assembly, together with covariant overrides.
  - Add architecture tests: dependency direction, no InternalsVisibleTo except to tests, no reflection.
- **M1:**
  - `Lex` with any keyword table, plus a keyword-list argument for the oracle's `lex_file`. Gates: the PL/pgSQL reserved list and the `N''`/"nchar" quirk.
  - `DecodeLiteral` with TextMap for every literal form. Gates: map invariants.
- **M2:** the neutral layer is frozen together with the core tree API, and the benchmark must show no regression.
- **M6:**
  - CREATE FUNCTION/PROCEDURE nodes.
  - `RoutineBodySite` and the `RoutineSignature` projection.
  - Resolution diagnostics.
- **M8:**
  - DO and `InlineBlockSite`.
  - `SqlEntryPoints` mapped to RawParseMode.
  - `ParseTypeReference`.
- **M9:**
  - The built-in providers sql, c and internal.
  - The tooling helpers.
  - The `PostgresCompatibility` ports, gated against recorded validator errors.
  - The Testing kit and PlPythonLite.
  - An Experimental preview of the contract.
- **M10:** the PL/pgSQL package and its oracle, followed by the Abstractions 1.0 freeze.
- **After M10:** the Loading package and the "writing a language provider" guide.

## 16. Performance, AOT and robustness
- **Free when unused:**
  - Sites are recorded during the parse, so no extra walk is needed.
  - `OnDemand` is the default.
  - Dollar-quoted bodies and verbatim fragments are zero-copy slices with O(1) maps.
  - Other literals are decoded once into run-length maps.
  - Lookups are O(log segments).
- **Lazy trees are cached with `Interlocked`.** A cancelled parse is not cached.
- **Nesting is bounded.** `MaxNestingDepth = 16` caps the total work at about 16·n even for adversarial nested dollar quotes; past the limit, code is opaque and an Info diagnostic is added. `Eager` mode can parse independent sites in parallel.
- **AOT and trimming.**
  - There is no reflection in Abstractions, the core or PL/pgSQL.
  - `KeywordTable` uses `FrozenDictionary` with span-based lookups.
  - Facts and the built-in type catalog are source-generated.
  - The Loading package is annotated, and documented as unsupported under NativeAOT.
- **Core gates unchanged.** A test asserts that embedded and resolution diagnostics never appear in `SyntaxTree.Diagnostics`. Every core gate is unchanged, and the core benchmarks run with the default registry.


### keyDecisions (16)

- Embedding is a post-parse layer: the core never consults a language, so raw_parser accept/reject and SyntaxTree.Diagnostics are unchanged. Resolution and provider diagnostics carry their own DiagnosticOrigin and live on EmbeddedCode or the embedded tree.
- Split a new PostgreSQL.Parser.Abstractions assembly (SemVer 1.x, package-validated) holding the contract and the shared syntax primitives: SourceText, TextMap, Diagnostic, TokenData/TokenTable, lists and the neutral tree layer. The core (19.x) and the providers depend on it, and the split must land before the M2 tree-API freeze.
- Common surface: open abstract LanguageSyntaxTree and LanguageSyntaxNode plus a LanguageSyntaxToken (tree, index) struct. The core's closed hierarchy derives from them with covariant sealed overrides, providers derive their own closed hierarchies, and the node generator becomes a reusable per-language analyzer package.
- Embedded code is a separate tree over its own text, linked to the host by an EmbeddedCode object and a monotonic TextMap. It is never spliced into the host token stream, and the deepest tree wins for navigation and classification, which mirrors PostgreSQL tokenizing SQL fragments twice.
- Embedded trees are created lazily and only through an EmbeddedCode owned by a host tree that already exists, so parent links are available at construction. Providers create nested SQL with EmbeddedCode.CreateFragment and compute fragment-dependent diagnostics lazily.
- Every diagnostic carries two positions: an exact tooling location (own-text span mapped through composed TextMaps with Verbatim, Escape, Inserted and Removed segments) and a separate ServerErrorPosition. The latter comes from exact ports of function_parse_error_transpose and plpgsql_sql_error_callback, including the INTO blanking by byte count.
- Language resolution reproduces CreateFunction, interpret_AS_clause and ExecuteDoStmt. Names match exactly and case-sensitively: identifiers are lexer-normalized and Sconst values are taken verbatim. The first item wins, repeats get conflict diagnostics, DO defaults to plpgsql and a SQL-standard body implies sql. Diagnostics follow the server's order with the server's SQLSTATEs, and an unknown language is opaque unless the registry is authoritative.
- Registration is explicit through an immutable LanguageRegistry carried by the ParseOptions record, using C# 14 extension members such as AddPlPgSql(). Aliases are explicit, or matched by handler function from CatalogLanguage rows (a live pg_language snapshot or a script's CREATE LANGUAGE ... HANDLER).
- The built-in languages go through the same contract: sql string bodies are re-parsed by the core in Statements mode (= pg_parse_query), and c and internal declare BodyForm and produce opaque reference trees.
- Host services are an abstract class implemented by the core. It provides the scan.l lexer with a caller-supplied KeywordTable (= scanner_init with keywordlist), trivia, identifier normalization, literal decoding with maps, SQL entry points (= RawParseMode), type-reference parsing, a TypeCatalog and a large-stack helper. New members are only ever virtual with defaults.
- Providers receive the routine context (a neutral RoutineSignature, TriggerKind, effective settings = session + routine SET clauses, IsValidation, CheckFunctionBodies) because PL/pgSQL's grammar and error behavior depend on them.
- An optional TypeCatalog (by default generated from pg_type.dat) is part of the contract, because whether PL/pgSQL accepts a body depends on composite versus scalar types: `r.x := 1` is valid only when r is a REC.
- PL/pgSQL is provider #1 in its own package and uses only public API. An architecture test forbids InternalsVisibleTo except to test assemblies.
- Dynamic loading lives in a separate, annotated, non-AOT package. It uses an assembly-level provider attribute and one AssemblyLoadContext per plugin that shares the contract assemblies; NativeAOT apps register providers statically.
- The contract ships as [Experimental] until both PL/pgSQL and a non-PostgreSQL-lexer sample (PlPythonLite) pass the conformance kit, and is then frozen as Abstractions 1.0.
- Out of scope: Oracle-style PL/SQL with unquoted bodies, which would change the outer grammar. Oracle-like PLs with string bodies are fully supported by reusing the core lexer with their own keyword table plus the SQL entry points.

### risks (14)

- If the contract is frozen before real providers exist, the abstractions may be wrong. Mitigation: ship it [Experimental], and validate it with PL/pgSQL plus PlPythonLite and the conformance kit before 1.0.
- Without a catalog, PL/pgSQL cannot be 100% exact. Whether it accepts a body depends on VAR versus REC type kinds, %TYPE/%ROWTYPE and the routine signature. A catalog-free mode needs documented heuristics and the CatalogDependent fidelity flag, and the oracle gates must run with a catalog that matches the oracle database.
- Server-compatible error positions for embedded errors rest on PostgreSQL heuristics: a unique match in the whole portal query text, no support for continuation segments, and INTO redaction measured in bytes. Exact ports and recorded validator outputs are needed, and subtle mismatches are likely at first.
- Splitting Abstractions late is costly because TokenData, SourceText, Diagnostic and the lists all move. C# 15 must accept a closed class deriving from an open base in another assembly, together with covariant overrides; verify this in the M0 smoke test, and if it fails keep the root SyntaxNode open with only the category bases closed.
- Third-party providers can throw, recurse deeply or loop. .NET cannot abort threads, so the host can contain exceptions, depth and cancellation but cannot stop an infinite loop. Mitigation: conformance kit, documentation, and cancellation-aware provider guidance.
- Nested embedding (bodies inside bodies inside dollar quotes) can cost O(n·depth) time and memory for the overlay trees. Mitigation: lazy parsing, a MaxNestingDepth limit and zero-copy slices.
- Version skew: a provider built for PostgreSQL 19 semantics may run against a later core whose fragment grammar differs, or against mismatched Abstractions versions. Mitigation: a TargetServerMajorVersion check, a loader check on the Abstractions major version, and additive-only changes with virtual defaults on host types.
- The generic layer adds virtual slot access and overrides to every core node and widens the API that must stay stable. Keep it minimal and generator-emitted, and benchmark that the core parse and walk do not regress.
- Some languages cannot be parsed exactly without executing code (Perl BEGIN blocks and prototypes, Tcl's dynamic syntax). Their providers must declare Approximate fidelity, and tools must not treat their diagnostics as server-equivalent.
- Dynamic loading has pitfalls: type identity across AssemblyLoadContexts, conflicting dependency versions, no NativeAOT support, and the risk of loading from untrusted directories. Keep it opt-in and separate, with an explicit list of shared assemblies.
- Settings emulation is best-effort: GUC value parsing, SET FROM CURRENT and tracking SET statements through a script only approximate the server's real session state.
- Users may expect language names to match case-insensitively, as in LANGUAGE 'PLpgSQL'. Server semantics are kept, with a 'did you mean' hint, which may surprise some users.
- The double tokenization of SQL regions (PL keyword table versus core keyword table) can confuse consumers that walk raw tokens. The overlay semantics and the deepest-tree helpers must be documented clearly.
- Third-party grammars may carry licenses other than PostgreSQL's (for example the Python grammar), which needs packaging guidance for provider authors.
