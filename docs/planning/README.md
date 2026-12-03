# Planning knowledge base

Everything learned and decided while planning the Pg.Syntax parser (2026-10-01 to 2026-10-02). It is persisted here
because the Claude Code session storage it came from is deleted after `cleanupPeriodDays`.

| Path | What it is |
|---|---|
| [`../plan.md`](../plan.md) | **The approved implementation plan (binding).** |
| [`decisions.md`](decisions.md) | Decision log with provenance (user / review / proposal), superseded decisions, and every question asked of the user with the answer chosen. |
| [`research/`](research/README.md) | Verbatim reports of the four research agents: Roslyn parser architecture, gram.y porting hazards, SQL test corpora, plan critique. |
| [`workflows/`](workflows/README.md) | Every agent result of the five planning workflows (raw JSON plus a verbatim Markdown rendering), the workflow scripts, and the values they returned. |
| [`../../tools/planning/extract_planning_knowledge.py`](../../tools/planning/extract_planning_knowledge.py) | The deterministic script that produced `research/` and `workflows/` from the session storage. |
| [`m0-step2/`](m0-step2/README.md) | The record of M0 step 2 (2026-11-05), which wrote the normative docs: how it ran, and the briefs and reports of the ten agents that applied the reviews. |

## The five workflows

| Workflow | Content | State of review fixes |
|---|---|---|
| `gram19-rd-spec` | 15 chunk specs (all 743 REL_19 nonterminals: node mapping, RD decision procedures, `%prec`, action checks, tests) plus 15 adversarial reviews | **Applied in M0 step 2** (2026-11-05) in [`../grammar-spec/`](../grammar-spec/README.md): 22 refuted procedures corrected, 23 missing procedures, 6 missing cross-chunk checks and 150 tests added, 107 other corrections applied. Each chunk's "Review items" appendix records where. |
| `pgparser-crosscut-design` | Lexer spec (168 vectors), v1 tree/parser/recovery/performance design, oracle/test-harness design, each with an adversarial review | **Applied in M0 step 2** (2026-11-05) in [`../design/lexer.md`](../design/lexer.md), [`syntax-tree.md`](../design/syntax-tree.md) and [`oracle.md`](../design/oracle.md), each with a "Review items" appendix and a "Plan alignment" list. |
| `pl-plugin-design` | Two plugin designs (API-first, runtime-first), a judge's merge, and an adversarial review | **Applied.** The review's `revisedPlanText` (all critical and major fixes) is in `plan.md`; M0 step 2 applied the review's fixes to the merged design in [`../design/pl-plugins.md`](../design/pl-plugins.md). |
| `editable-tree-design` | The potential **v2** editable tree: two designs, a merge, two reviews, and an apply-fixes step | The `apply-fixes` result applied 19 fixes to its plan section and rejected 13 with reasons; M0 step 2 applied them to the merged design in [`../design/v2-editable-tree.md`](../design/v2-editable-tree.md). It is documentation for v2 only and **not normative for v1**. |
| `plan-final-review` | Consistency, completeness and risk reviews of the plan | **Applied** to `plan.md`, apart from four items that needed the user, who has since decided them (see `decisions.md`). |

## Reading notes
- Line numbers in the research reports refer to the working tree at the time (master = 20devel). The workflows use
  REL_19_STABLE line numbers (via `git show origin/REL_19_STABLE:…`). The pinned commit was
  `4a80214270a76316d2967ed1275b969914fa0267` during planning and M0 steps 1 to 5; since 2026-12-03 it is the tag REL_19_0
  (`5c839a2a08b9b87a349be97371fac6c5a2873b10`), with identical grammar files.
- Where a raw design and its review disagree, the review wins, and where either disagrees with the real PostgreSQL
  oracle, the oracle wins (see the plan's Detailed designs).
- A full local copy of the original session storage (transcript, subagent transcripts, tool results) is kept under
  the gitignored `artifacts/planning-archive/`. It is not committed because it is large and contains account context.
