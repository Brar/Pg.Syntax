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

## The five workflows

| Workflow | Content | State of review fixes |
|---|---|---|
| `gram19-rd-spec` | 15 chunk specs (all 743 REL_19 nonterminals: node mapping, RD decision procedures, `%prec`, action checks, tests) plus 15 adversarial reviews | **Not applied.** 22 refuted procedures (with corrected procedures), 6 missing cross-chunk checks, and extra tests sit in the `verify-*` results. M0 step 2 merges them into `docs/grammar-spec/`. |
| `pgparser-crosscut-design` | Lexer spec (168 vectors), v1 tree/parser/recovery/performance design, oracle/test-harness design, each with an adversarial review | **Not applied.** The `review-*` results list the defects and fixes, e.g. 499 keywords, the numeric-junk rule, error-context isolation in the oracle, iterative exprLocation, worker exception contract. M0 step 2 merges them into `docs/design/{lexer,syntax-tree,oracle}.md`. |
| `pl-plugin-design` | Two plugin designs (API-first, runtime-first), a judge's merge, and an adversarial review | **Partly applied.** The review's `revisedPlanText` (all critical and major fixes) is in `plan.md`. The full design (`judge-merge`) still needs the review's fixes when `docs/design/pl-plugins.md` is written. |
| `editable-tree-design` | The potential **v2** editable tree: two designs, a merge, two reviews, and an apply-fixes step | Applied in the `apply-fixes` result (19 fixes applied, 14 rejected with reasons). It is documentation for v2 only and **not normative for v1**. |
| `plan-final-review` | Consistency, completeness and risk reviews of the plan | **Applied** to `plan.md`, apart from four items that needed the user, who has since decided them (see `decisions.md`). |

## Reading notes
- Line numbers in the research reports refer to the working tree at the time (master = 20devel). The workflows use
  REL_19_STABLE line numbers (via `git show origin/REL_19_STABLE:…`). The pinned commit is
  `4a80214270a76316d2967ed1275b969914fa0267`.
- Where a raw design and its review disagree, the review wins, and where either disagrees with the real PostgreSQL
  oracle, the oracle wins (see the plan's Detailed designs).
- A full local copy of the original session storage (transcript, subagent transcripts, tool results) is kept under
  the gitignored `artifacts/planning-archive/`. It is not committed because it is large and contains account context.
