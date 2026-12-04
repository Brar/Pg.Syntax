# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

**Pg.Syntax** is a hand-written, recursive-descent parser for PostgreSQL 19's SQL syntax in idiomatic C# 15 / .NET 11.
"Pg.Syntax" is a neutral name: PostgreSQL's trademark policy requires approval for names using the mark. The repository
folder is still called `PostgreSQL.Parser`. License: the PostgreSQL License.

- **The binding plan is [`docs/plan.md`](docs/plan.md).** Read it before starting any milestone.
- **[`docs/planning/decisions.md`](docs/planning/decisions.md)** records who decided what (U = user, R = review,
  P = proposal). Only U items are user decisions.
  - Never present an R or P item as decided by the user.
  - Ask before adding non-goals or scope cuts.
- **Normative docs** (M0 step 2), with every review fix applied:
  - [`docs/grammar-spec/`](docs/grammar-spec/README.md): all 743 nonterminals in 15 chunks (node mapping, decision
    procedures, precedence, action checks, notices, tests). Its README holds the cross-cutting rules and the
    "read horizon" vocabulary; `reconciliation.md` maps every `%prec` use and error site.
  - [`docs/design/`](docs/design/README.md): `lexer.md`, `syntax-tree.md`, `oracle.md`, `pl-plugins.md` (normative)
    and `v2-editable-tree.md` (not normative).
  - Every document's "Review items" appendix records where each review item was applied; designs also have a
    "Plan alignment" list. The plan wins over the docs, and the real oracle wins over both.
- [`docs/planning/`](docs/planning/README.md) holds the raw planning knowledge: research reports and every workflow
  agent result (the spec, designs and adversarial reviews the normative docs were written from).

## Current status

- **M0 is done** (plan, M0, steps 1–6; 2026-12-03): the plan and knowledge base, the normative docs, the bootstrap
  with the C# 15 smoke test, the kernel and generator skeletons, the oracle with OracleRunner and GrammarTools, and
  the recorded corpus with reporting and the CI tiers.
  - All M0 exit conditions are met: CI runs on GitHub (`ci.yml`, six jobs, green since 2026-12-04).
- **M1 is in progress** (the lexer and the lookahead filter; `docs/design/lexer.md`; plan: M1; go-ahead on
  2026-12-04).
  - Done: the lexer, the filter, their diagnostics and the canonical token dump. **The M1 gate holds**: on all
    180,323 records the core and the filtered token streams are PostgreSQL's (`LexerOracleTests`, one test per
    golden file; `lexer.pgo` is compared as text, the rest by the `~lex` hashes).
  - Also done: the literal limit (A-01), confirmed on PostgreSQL at the real size (lexer.md §5.2).
  - Also done: the scan.l reference model (`GrammarTools/Flex`: flex's matching on the patterns of the real
    scan.l, the actions translated from C; it reproduces PostgreSQL's core stream on the whole corpus), fuzzing
    against it in every test run (`LexerFuzzTests`, 200,000 inputs; `PGSYNTAX_FUZZ_SEED`/`_COUNT` for more),
    differential fuzzing against PostgreSQL (`OracleRunner fuzz lexer`: 5.2 million inputs without a difference),
    and the linear-time and allocation tests (`LexerScalingTests`).
  - Still to do in M1: the token agreement numbers in `report-baseline.json`, the throughput benchmark against
    `pgo_bench`, and the token oracle for PL/pgSQL's keyword list.
- **Commits**: each verified part is committed on `main` and pushed to `origin` (user, 2026-12-04).
- **The nonterminal-to-milestone map** (`tests/Pg.Syntax.GrammarTools/Data/REL_19/milestone-seeds.tsv`) was approved
  by the user on 2026-12-04. The rule that reductions over no tokens do not count for a gate set is still Claude's
  proposal: the approval did not name it, so do not present it as decided. After a change of the map:
  `OracleRunner grammar milestones`, `OracleRunner trace`, `OracleRunner report --update-baseline`.
- What exists in code:
  - `src/Pg.Syntax.Abstractions`: `TextSpan`, a minimal `SourceText`, and the storage-free kernel
    (`LanguageSyntaxTree/Node/Token`, `LanguageNodeOrToken`, `ChildSyntaxList`, `LanguageSyntaxFacts`).
  - `src/Pg.Syntax`: the generated `SyntaxKind`, `SyntaxFacts`, `SyntaxLanguageFacts` and `KeywordCategory`, and
    the lexer in `Lexing/` (all internal): `Lexer<TKeywords>` (scan.l by hand, generic over the keyword list),
    `TokenFilter` (parser.c's `base_yylex` as flags on the core tokens), `LiteralDecoder`/`TokenValues` (values,
    generic over a struct sink), `LexedText` (the entry point: text, tokens, diagnostics in PostgreSQL's order,
    cursor positions) and `LexMessages`. `SyntaxNode`, `SyntaxTree` and `SyntaxToken` are M2.
  - `src/Pg.Syntax.Testing` (not packed): the shared test utilities. `CanonicalLexerDump` writes the lexer's token
    streams in the oracle's text form. It and `Pg.Syntax.Tests` are the only assemblies that see internals.
  - `src/Pg.Syntax.Generators`: the generator skeleton. `tests/Pg.Syntax.Smoke`: a miniature language on the kernel.
  - `tools/oracle`: the build scripts, patches and the `pg_parse_oracle` C module. Three builds live in WSL under
    `~/pgparser`: `oracle` (pristine), `trace` (bison's YYDEBUG trace) and `capture` (records every `raw_parser`
    input).
  - `tools/OracleRunner`: drives the oracle (WSL host, batches, the crash protocol) and is the only writer of
    golden files: `extract`, `generate`, `fuzz`, `vectors`, `trace`, `record`, `verify`, `report`, `drift`.
  - `tests/Pg.Syntax.GrammarTools` (test-only, never ground truth): bison's tables and report of the oracle build
    (`Data/REL_19`), the gram.y reader, the grammar oracle (`LalrSimulator`, a port of bison's parser loop), the
    lookahead analysis, the generators, the milestone map and the structural rule set. Bison's own trace of every
    one of the 179,124 stored records equals the grammar oracle's.
    - `Flex/`: the lexer's reference model. `FlexSpec` reads scan.l (`Data/REL_19/scan.l.gz`, written by
      `grammar import`), `FlexAutomaton` matches as flex does, `ScanLModel` holds the translated actions and
      refuses a scan.l whose rules it does not know.
  - `tests/Pg.Syntax.Tests/Oracle`: **the recorded corpus**, 180,323 records of what PostgreSQL 19.0 says (38.8 MB).
    - `capture/` (PostgreSQL's own suites), `deparse/`, `pg/` (static sources): the natural corpus.
    - `generated/` (coverage, lrstates, keywords, depth, actions), `fuzz/mutants.pgo` (20,000 token mutants),
      `fuzz/lexer.pgo` (9,772 inputs of the lexer fuzzer; `fuzz/campaigns.json` names seeds and counts).
    - `vectors.pgo`, `lexer.pgo`: the test vectors of the normative documents. All of them agree with PostgreSQL.
    - `manifest.tsv` pins every file; `gates.tsv` gives each record's milestone; `report-baseline.json` is the
      ratchet; `known-diffs.tsv` is empty. `PgoCorpus` loads the files for tests.
  - The projects for later phases (PlPgSql, Testing, samples) are created with their first content.
- **The remote** is `origin` = `https://github.com/Brar/Pg.Syntax` (public; created by the user on 2026-12-04).
  - It uses SHA-256 object names, so the local history was converted on that day: every commit id changed. The old
    SHA-1 repository is in the gitignored `artifacts/git-sha1-backup-2026-12-04`.
  - `ci.yml` runs on every push to `main`.
- **For the user to do** (plan, M0 step 3): register the self-hosted runner (labels `self-hosted`, `windows`,
  `oracle`) and set the repository variables `PGO_PGREPO` (the path of a PostgreSQL clone on the runner) and
  `ORACLE_RUNNER` = `true`. Until then `nightly.yml` skips its job.
- Open items: `docs/planning/decisions.md` lists the questions for the M2 API review and the choices made in M0
  steps 3 to 6 (P, open to change). "Open after step 6" there is the list to read before M1.
  - Committed test data is 42.3 MB of the plan's 50 MB cap (the sum of the file sizes of the corpus and of the
    GrammarTools data; the 42.5 MB noted after step 6 was disk usage, and the same sum was 40.4 MB then).
  - `REL_19_STABLE` changed `exprLocation` after 19.0 (a stack-depth check); it matters when the pin moves to 19.1.
- Resume: the last session is `2ac28513-b604-4092-a4a9-e512b7b5077e` (`claude --resume
  2ac28513-b604-4092-a4a9-e512b7b5077e` in this folder; transcripts are kept five years). It ended on 2026-12-03
  after M0 step 6, with everything committed and the oracle servers stopped (any oracle command starts them again).
  The session before it (`5b1c8078-…`, steps 2 to 5) is copied to the gitignored
  `artifacts/session-archive-2026-11-12/`, and this one to `artifacts/session-archive-2026-12-03/`. The step 2
  record is in `docs/planning/m0-step2/`, with its raw transcripts in the gitignored `artifacts/m0-step2-archive/`.

## Build and test

Run from the repository root; `Pg.Syntax.slnx` is picked up automatically. Compiler output follows the OS language
(German on this machine): set `DOTNET_CLI_UI_LANGUAGE=en` for English messages.

| Task | Command |
|---|---|
| Build | `dotnet build` |
| All tests | `dotnet test` |
| One test | `dotnet test --project tests/Pg.Syntax.Tests --filter-method "*Runs_on_dotnet_11"` |
| One class | `dotnet test --project tests/Pg.Syntax.Tests --filter-class "*LanguageSmokeTests"` |
| Tests under tr-TR | `PGSYNTAX_TEST_CULTURE=tr-TR dotnet test` |
| NativeAOT smoke test | `dotnet publish tests/Pg.Syntax.Smoke.Aot -c Release -r win-x64 -o artifacts/smoke-aot`, then `artifacts/smoke-aot/Pg.Syntax.Smoke.Aot --require-aot` |
| Benchmarks, one cold run each | `dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*' --job Dry` |
| Formatting | `dotnet format --verify-no-changes` |
| Packages | `dotnet pack -c Release -o artifacts/packages` |
| Grammar-spec completeness | `python tools/planning/m0_step2.py check` (needs `refs/postgresql`) |
| Docs rendering lint | `python tools/planning/lint_markdown.py <files>` |
| Oracle listings in oracle.md | `python tools/planning/sync_listings.py check` (`update` after editing `tools/oracle`) |

The oracle (needs WSL `Ubuntu-26.04`; `dotnet test` never does). `OracleRunner` stands for
`dotnet run --project tools/OracleRunner --`:

| Task | Command |
|---|---|
| Build and self-test the oracle builds | `OracleRunner oracle build --variant all` (about 45 s each; `oracle`, `trace`, `capture`) |
| Ask PostgreSQL about one input | `OracleRunner parse "SELECT 1 +" [--mode type\|expr\|assign1..3] [--lex] [--trace] [--tree]` |
| Re-import the grammar into GrammarTools | `OracleRunner grammar import` (writes `tests/Pg.Syntax.GrammarTools/Data/REL_19`) |
| Established facts / analysis reports | `OracleRunner grammar facts`, `OracleRunner grammar report` (to `artifacts/grammar`) |
| Check the grammar oracle against PostgreSQL | `OracleRunner grammar validate`, `OracleRunner grammar suites` (about 75 s) |
| Record PostgreSQL's test suites again | `OracleRunner oracle capture` (about 2 min), then `OracleRunner extract` |
| Has upstream changed the grammar files? | `OracleRunner drift` (fetches `REL_19_STABLE` into `refs/postgresql`) |
| Is the corpus still what PostgreSQL says? | `OracleRunner verify --sample 20000`, or `--all` (about 3 min) |
| Record the committed inputs again (pin bump) | `OracleRunner record [--source capture/]` |
| Record the documents' vectors and compare | `OracleRunner vectors` (report: `artifacts/oracle/vectors-report.md`) |
| Regenerate a suite | `OracleRunner generate coverage\|lrstates\|keywords\|depth\|actions\|mutants` (depth: 4 min) |
| Fuzz the lexer against PostgreSQL | `OracleRunner fuzz lexer [--seed s] [--count n]` (5 million inputs: 2 min); `--record 10000` rewrites `fuzz/lexer.pgo` |
| Fuzz the lexer against the scan.l model | `PGSYNTAX_FUZZ_SEED=7 PGSYNTAX_FUZZ_COUNT=4000000 dotnet test --project tests/Pg.Syntax.Tests --filter-class "*LexerFuzzTests"` (no oracle; 1 min) |
| Gate sets, trace data, rule coverage | `OracleRunner trace` (about 4 min; after any change of the corpus or the map) |
| Corpus statistics and the ratchet | `OracleRunner report [--update-baseline]` (no oracle needed) |

- Tests are xunit.v3 on Microsoft.Testing.Platform (`global.json` selects the runner), so filters are
  `--filter-method`, `--filter-class`, `--filter-namespace` and `--filter-trait`, not `--filter`.
- Warnings are errors, including code style (`.editorconfig`): culture-sensitive calls (CA1304–CA1311), naming
  (`_field`, `s_staticField`) and unused usings.
- CA1305 does not catch numbers inside interpolated strings: format them with the invariant culture in product code.
- Package versions live in `Directory.Packages.props`. The generator stays on Roslyn 4.12 on purpose.
- **Adding a syntax kind**: append a line `<number> <Name> [description]` to `src/Pg.Syntax/Syntax/SyntaxKinds.manifest`
  with a never-used number (tokens and trivia 1–999, keywords 1000–2999, nodes 3000+). Never renumber or delete a
  line; the generator reports manifest problems as PGSG02x errors.
- A project that implements a language on the kernel sets `<NoWarn>$(NoWarn);PGPL001</NoWarn>` (the implementer
  tier is `[Experimental]`) and carries `[assembly: SyntaxLanguage(...)]`; see `tests/Pg.Syntax.Smoke`.
- `vendor/postgresql/` files are byte-exact copies, pinned by tests. Never edit them, except to move the pin, which
  the user decides (vendor/postgresql/README.md has the steps; the last move was to `REL_19_0` on 2026-12-03).
- **Golden files** (`tests/Pg.Syntax.Tests/Oracle`): written only by OracleRunner, pinned by `manifest.tsv`, byte-exact
  in git (`-text`). After any change of the corpus run `OracleRunner trace` and `OracleRunner report
  --update-baseline`, or the tests of `gates.tsv` and the baseline fail. `known-diffs.tsv` is the only hand-edited
  file there.
  - The capture differs from run to run, so `extract` after a new capture rewrites about a fifth of `capture/`.
    Do that only on purpose; `record` and `verify` work on the committed inputs.
  - `extract` replaces the recording user's name and the build paths; never commit a capture that was not
    extracted by it.
- **`tools/oracle`**: every file there is part of the build stamp, so any edit makes all three builds stale.
  After an edit: `sync_listings.py update` (oracle.md shows these files), rebuild with `oracle build --variant all`,
  and run no other oracle command while a build is running. The bans and tables in
  `tests/Pg.Syntax.GrammarTools/Data/REL_19` are written by `grammar import`, `grammar tune`, `grammar milestones`
  and `trace`, never by hand; `coverage-manual.tsv`, `milestone-seeds.tsv`, `action-seeds.tsv` and
  `Data/pure-helpers.txt` are hand-written and reviewed.
- The grammar oracle (GrammarTools) only screens and generates. Whatever it predicts, only the real oracle's
  answer is ever recorded or trusted; a difference between the two is a bug to find, on either side.
- In the trace and in GrammarTools a rule number is bison's table index: gram.output's rule number plus 1.
- **Never run `git clean` here.** `refs/`, `artifacts/` (the planning and session backups) and any new, still
  untracked work would be deleted. Use `dotnet build --no-incremental` for a clean build.
- Multi-file heredoc commands in the Bash tool can fail on quoting: create source files with the Write tool, and run
  longer Python edits from a script file written with the Write tool. For C# edits use the Edit tool: a heredoc
  turns `\\t` into a real tab and breaks on `'('`.
- WSL commands: `wsl.exe -d Ubuntu-26.04 --exec bash -c '<script>'`. Without `--exec`, the outer shell expands the
  variables of the script first.
- Shell note: heredocs in the Bash tool collapse `\\` to `\`, though not reliably; write files that contain
  backslashes with the Write tool, and run Python edits that contain them from a script file.
- A `cd` in a Bash call persists. Stay in the repository root: a later relative path otherwise points elsewhere.
- `dotnet run --no-build` of OracleRunner locks its Debug output, so a `dotnet build` during a long oracle run
  fails. Build with `-c Release` to check code meanwhile.

## C# 15 on the GA compiler (verified by `tests/Pg.Syntax.Smoke`)

- `closed` classes are implicitly abstract: write `closed partial class`, never `closed abstract` (CS9384).
  Exhaustive switches over their subtypes need no default arm, also through nested closed classes and from another
  assembly; a missing subtype is CS8509.
- A custom union is a `[Union]` struct implementing `IUnion`. A switch over a union value that may have no value
  needs a `null` arm (CS8655); without one, a valueless union throws `SwitchExpressionException`.
- Loops are labeled as `name:` on the line before the loop, then `break name;` or `continue name;`.
- The generator is netstandard2.0: no `System.Index`, so no list patterns or `^` there. It detects `closed` by token
  text and reads optionality from `NullableAnnotation`.

## Non-negotiables (from the plan)

- **100% syntax compatibility with PostgreSQL 19**, pinned to the tag `REL_19_0`, commit
  `5c839a2a08b9b87a349be97371fac6c5a2873b10` (re-pinned on 2026-12-03; the grammar files did not change).
  - Same accept/reject as `raw_parser()`, including the 94 check sites in gram.y actions and helpers (one of them,
    gram.y:19785, is dead code that no input reaches) and Bison's YYMAXDEPTH behaviour.
  - The first Error diagnostic equals PostgreSQL's (message, SQLSTATE, cursor position, detail, hint).
  - The real PostgreSQL oracle (built in WSL `Ubuntu-26.04`) is the ground truth, over any document.
- **Hand-written recursive descent.** No generated LALR tables and no flex/bison emulation in the product.
  - Every parse method's doc comment starts with `gram.y: <nonterminal>`.
- **v1 tree**: source-backed, read-only, full-fidelity, typed, immutable. No per-token heap allocations.
  - The editable Roslyn-style tree is a documented potential v2 only.
  - The public API never exposes storage (token indices, internal structs).
- **Stability**: linear time, no recursion over the tree in library code, no stack overflow, and no exception escapes
  except `OperationCanceledException` on cancellation. This covers all SQL text and tree navigation; API misuse (null
  arguments, out-of-range spans, invalid registrations) throws the standard argument exceptions.
- `.pgo` golden files are written only by the OracleRunner tool; never hand-edit them.

## Reference checkouts (`refs/`, gitignored)

Each directory is an independent upstream clone, used as read-only reference material. Don't edit files inside them.

- `refs/postgresql` is on **master (20devel), not the target**. `refs/postgresql-19` is a worktree of it at the
  pinned commit: read REL_19 files there, or byte-exact with
  `git -C refs/postgresql show 5c839a2a08b9b87a349be97371fac6c5a2873b10:<path>`.
  - REL_19 differs from master in `gram.y` only by master's `JSON_TABLE … PLAN` clause.
  - `scan.l`, `parser.c`, `kwlist.h` and `psqlscan.l` are identical.
- `refs/roslyn`: dotnet/roslyn `main`, the architectural model (lexer, `SyntaxParser`, `LanguageParser`, red/green
  trees, the syntax generator).

### Where to look in PostgreSQL
- `src/backend/parser/gram.y`: the grammar (precedence block near the top; 59 live `%prec` uses; 743 nonterminals).
- `src/backend/parser/scan.l`: the lexer, to be reproduced exactly (longest match, junk rules, string forms, errors).
- `src/backend/parser/parser.c`: the `base_yylex` lookahead filter (NOT_LA, NULLS_LA, WITH_LA, WITHOUT_LA, FORMAT_LA,
  UIDENT/USCONST with UESCAPE).
- `src/include/parser/kwlist.h`: 499 keywords with categories and bare-label flags.
- `src/backend/nodes/nodeFuncs.c` `exprLocation`: the error-position rules for action checks.
- `src/fe_utils/psqlscan.l`, `src/bin/psql/mainloop.c`: psql statement splitting.
- `src/pl/plpgsql/src/pl_gram.y`, `pl_scanner.c`: the PL/pgSQL phase (M10b).
- `src/test/regress/sql/*.sql` and `expected/*.out`: the main SQL corpus.

### Where to look in Roslyn
- `src/Compilers/CSharp/Portable/Parser/`: `Lexer.cs`, `SlidingTextWindow.cs`, `QuickScanner.cs`, `SyntaxParser.cs`
  (token stream, reset points, recovery), `LanguageParser.cs` (recursive descent, precedence climbing, stack guard).
- `src/Compilers/Core/Portable/Syntax/`: `GreenNode.cs`, `SyntaxNode.cs`, `SyntaxToken.cs`, `InternalSyntax/` (lists,
  builders, node cache).
- `src/Tools/CompilerGeneratorTools/Source/CSharpSyntaxGenerator/`: generating syntax nodes from a model.

## Environment

- .NET SDK `11.0.100` (GA, installed 2026-11-12), pinned in `global.json` with `rollForward: latestFeature` and no
  prereleases. C# 15 is the default LangVersion; `Directory.Build.props` sets it explicitly.
- NativeAOT publishing works on this machine (the MSVC toolchain is installed).
- Docker Desktop is installed but not running, and WSL has no .NET SDK, so Linux builds can only be checked in CI.
- WSL `Ubuntu-26.04` has bison 3.8.2, flex 2.6.4, gcc 15, make, perl, pkg-config, readline, ICU and zlib, for the
  PostgreSQL oracle build. `Ubuntu-24.04` also exists, so always name the distro.
- The oracle builds are in WSL under `~/pgparser/{oracle,trace,capture}` (sources, install, cluster, logs; ports
  54319 to 54321, unix sockets only). They are disposable: `oracle build` recreates them from `refs/postgresql`.
  `LocalLinuxHost` (OracleRunner on Linux) has never run.
- Windows interop puts `/mnt/c/...` paths (PostgreSQL 18 bin, Strawberry Perl) on the WSL `PATH`; build scripts must
  sanitize `PATH`.
