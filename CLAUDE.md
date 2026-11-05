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

- **Planning is complete; M0 steps 1 and 2 are done**: the plan and knowledge base are committed, and the normative
  `docs/design/*.md` and `docs/grammar-spec/` are written with all review fixes applied (2026-11-05).
- **Next**: M0 step 3: bootstrap, scaffolding and the C# 15 smoke test (plan, M0). The user answered the step 2
  questions on 2026-11-05 (`docs/planning/decisions.md`); the items for the M2 API review remain open there.
- No source code, solution, build or tests exist yet. When they do, add the build, test and single-test commands here.
- Doc checks: `python tools/planning/m0_step2.py check` (grammar-spec completeness; needs `refs/postgresql`) and
  `python tools/planning/lint_markdown.py <files>` (GitHub rendering).
- Resume: the last session is `5b1c8078-746d-49c4-b8f3-2e7e7b88cd9f` (`claude --resume
  5b1c8078-746d-49c4-b8f3-2e7e7b88cd9f` in this folder; transcripts are kept five years). Its record is in
  `docs/planning/m0-step2/`, and the raw transcripts are backed up in the gitignored `artifacts/m0-step2-archive/`.

## Non-negotiables (from the plan)

- **100% syntax compatibility with PostgreSQL 19**, REL_19_STABLE pinned to `4a80214270a76316d2967ed1275b969914fa0267`.
  - Same accept/reject as `raw_parser()`, including the 94 check sites in gram.y actions and helpers and Bison's
    YYMAXDEPTH behaviour.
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

- `refs/postgresql` is on **master (20devel), not the target**. Until the M0 worktree `refs/postgresql-19` exists, read
  REL_19 files with `git -C refs/postgresql show 4a80214270a76316d2967ed1275b969914fa0267:<path>`.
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

- .NET SDK `11.0.100-rc.3.26522.148` is installed (checked 2026-11-05). The plan pins `11.0.100-rc.1.26425.128` in
  `global.json` with `rollForward: latestFeature` and prereleases allowed, which should accept rc.3; confirm in M0
  step 3. C# 15 is the default LangVersion.
- WSL `Ubuntu-26.04` has bison 3.8.2, flex 2.6.4, gcc 15, make, perl, pkg-config, readline, ICU and zlib, for the
  PostgreSQL oracle build. `Ubuntu-24.04` also exists, so always name the distro.
- Windows interop puts `/mnt/c/...` paths (PostgreSQL 18 bin, Strawberry Perl) on the WSL `PATH`; build scripts must
  sanitize `PATH`.
