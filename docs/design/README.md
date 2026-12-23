# Designs

Detailed designs for Pg.Syntax (plan: "Detailed designs"). All but the v2 document are **normative**, except where the
real PostgreSQL oracle disagrees: then the oracle wins and the document is corrected in the same change. The plan
([`../plan.md`](../plan.md)) wins over these files where they disagree.

| Document | Content | Status |
|---|---|---|
| [`lexer.md`](lexer.md) | The scan.l-exact lexer and the `base_yylex` filter: token kinds, dispatch, errors and positions, values, UESCAPE, first-diagnostic ordering, test vectors. | Normative |
| [`syntax-tree.md`](syntax-tree.md) | The v1 tree (source-backed, read-only; v2-readiness and API-shape decisions included), the source generator, parser infrastructure, recovery and diagnostics, stability and performance. | Normative |
| [`oracle.md`](oracle.md) | The differential-testing oracle: the WSL PostgreSQL build, the `pg_parse_oracle` module, the OracleRunner driver, golden `.pgo` files, corpus extraction, fuzzing. | Normative |
| [`pl-plugins.md`](pl-plugins.md) | Pluggable procedural languages: `Pg.Syntax.Abstractions`, the provider contract, host services and runtime, Utility checks, positions, built-in languages, PL/pgSQL. | Normative |
| [`v2-editable-tree.md`](v2-editable-tree.md) | A potential v2: the Roslyn-style editable tree, incremental reparse, the "one parser, two tree outputs" option, choosing a tree, benchmark criteria. | **Not normative**; not scheduled |

The grammar itself is specified per nonterminal in [`../grammar-spec/`](../grammar-spec/README.md).

Each document was rendered verbatim from its planning workflow result (`tools/planning/m0_step2.py render`) and then
corrected by hand in M0 step 2: every review item is applied, and the document's "Review items" appendix records where.
A "Plan alignment" list there records the places changed to agree with the plan, which is newer than the designs.
The raw results are under [`../planning/workflows/`](../planning/workflows/README.md).

The test vectors of `lexer.md`, `syntax-tree.md` and `oracle.md` were recorded on PostgreSQL 19.0 in M0 step 6
(`OracleRunner vectors`); each appendix says what was compared. No expectation had to be corrected.

Later steps add what they found: a document that an implementation step confirmed or changed has a section of findings
("M0 step N findings", "M1 findings", "M2 spike findings", "M2 tree findings"). `syntax-tree.md` describes the tree
and the parser as they are built since 2026-12-22 (M2) and marks what is not built yet; its section "API not built yet"
lists the missing members. In `oracle.md` the code listings of `tools/oracle` are the files themselves, kept equal by
`python tools/planning/sync_listings.py check` (M0 step 5).
