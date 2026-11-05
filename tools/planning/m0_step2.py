#!/usr/bin/env python3
"""M0 step 2 tooling for the normative docs (docs/grammar-spec/ and docs/design/).

render  Writes the verbatim baselines of docs/grammar-spec/chunk-01..15.md and docs/design/{lexer,oracle,
        syntax-tree,pl-plugins,v2-editable-tree}.md from the committed planning results in
        docs/planning/workflows/. Every field is copied verbatim. Each review item is listed in the file's
        "Review items" appendix with "Applied: pending"; the items are then applied by hand (M0 step 2), and the
        appendix records where. Existing files are never overwritten unless --force is given.

check   Completeness and reconciliation of the grammar spec against gram.y at PG_COMMIT: nonterminal coverage and
        gram.y lines, the 61 %prec uses, the gram.y error sites, ID uniqueness, test counts, and pending review
        items. Writes docs/grammar-spec/reconciliation.md and exits non-zero on a failed check.

Needs refs/postgresql (any clone that contains PG_COMMIT). Python 3.10+, no third-party packages.
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PG_COMMIT = "4a80214270a76316d2967ed1275b969914fa0267"
WF = ROOT / "docs" / "planning" / "workflows"
SPEC_DIR = WF / "gram19-rd-spec" / "agents"
GRAMMAR_OUT = ROOT / "docs" / "grammar-spec"
DESIGN_OUT = ROOT / "docs" / "design"
SCRIPT_REL = "tools/planning/m0_step2.py"


# --------------------------------------------------------------------------------------------------- helpers

def load(path: Path):
    return json.loads(path.read_text(encoding="utf-8"))


def one(pattern: str, directory: Path) -> Path:
    hits = sorted(directory.glob(pattern))
    if len(hits) != 1:
        sys.exit(f"expected exactly one {pattern} in {directory}, found {len(hits)}")
    return hits[0]


def rel(path: Path, start: Path) -> str:
    import os
    return Path(os.path.relpath(path, start)).as_posix()


_CODE_SPAN = re.compile(r"(`+)(.+?)\1", re.S)
_MD_ACTIVE = re.compile(r"([\\*<~])")


def md(value) -> str:
    """Plain text from the results as Markdown: escapes \\ * < ~ outside existing code spans, keeps the rest."""
    s = txt(value)
    out, pos = [], 0
    for m in _CODE_SPAN.finditer(s):
        out.append(_MD_ACTIVE.sub(r"\\\1", s[pos:m.start()]))
        out.append(m.group(0))
        pos = m.end()
    out.append(_MD_ACTIVE.sub(r"\\\1", s[pos:]))
    return "".join(out)


def code(value) -> str:
    """Exact inline code span (the content is never escaped)."""
    s = txt(value)
    longest = max((len(m) for m in re.findall(r"`+", s)), default=0)
    fence = "`" * (longest + 1)
    pad = " " if (s.startswith("`") or s.endswith("`") or (s.startswith(" ") and s.endswith(" ") and s.strip())) else ""
    return f"{fence}{pad}{s}{pad}{fence}"


def exact(value) -> str:
    """Code span for single-line text without control characters; otherwise a JSON string literal in a code span."""
    s = txt(value)
    if s and s == s.strip("\n") and not re.search(r"[\x00-\x1f\x7f]", s) and s.strip() == s:
        return code(s)
    return code(json.dumps(s, ensure_ascii=False)) + " (JSON string)"


def txt(value) -> str:
    if value is None:
        return ""
    if isinstance(value, str):
        return value
    if isinstance(value, list):
        return "; ".join(txt(v) for v in value)
    return str(value)


def indent(s: str, n: int = 2) -> str:
    return s.replace("\n", "\n" + " " * n)


def field(label: str, value, render=md) -> str:
    if value is None or value == "" or value == []:
        return ""
    return f"- **{label}:** {indent(render(value))}\n"


def write(path: Path, text: str, force: bool) -> None:
    if path.exists() and not force:
        print(f"skip (exists): {path.relative_to(ROOT).as_posix()}")
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {path.relative_to(ROOT).as_posix()}")


def gram_y() -> list[str]:
    out = subprocess.run(
        ["git", "-C", str(ROOT / "refs" / "postgresql"), "show", f"{PG_COMMIT}:src/backend/parser/gram.y"],
        check=True, capture_output=True)
    return out.stdout.decode("utf-8").split("\n")


def mask_comments(lines: list[str]) -> list[str]:
    """The same lines with every /* */ and // comment blanked (string and char literals respected), so that
    commented-out grammar (gram.y has commented-out SQL/JSON alternatives with %prec) is not counted."""
    src = "\n".join(lines)
    out, i, n, quote = [], 0, len(src), None
    while i < n:
        c = src[i]
        if quote is None and src.startswith("/*", i):
            j = src.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append(re.sub(r"[^\n]", " ", src[i:j]))
            i = j
            continue
        if quote is None and src.startswith("//", i):
            j = src.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i))
            i = j
            continue
        if quote is None and c in "\"'":
            quote = c
        elif quote is not None and c == "\\":
            out.append(src[i:i + 2])
            i += 2
            continue
        elif quote is not None and c == quote:
            quote = None
        out.append(c)
        i += 1
    return "".join(out).split("\n")


# --------------------------------------------------------------------------------------------------- grammar spec

def chunk_files(n: int) -> tuple[Path, Path]:
    return one(f"{n:02d}-spec-*.json", SPEC_DIR), one(f"{n + 15:02d}-verify-*.json", SPEC_DIR)


PENDING = "- **Applied:** pending\n"


def render_chunk(n: int) -> str:
    spec_path, verify_path = chunk_files(n)
    spec, review = load(spec_path), load(verify_path)
    c = f"{n:02d}"
    nts = spec["nonterminals"]
    lines = [nt["line"] for nt in nts if isinstance(nt.get("line"), int)]
    here = GRAMMAR_OUT
    spec_md, verify_md = spec_path.with_suffix(".md"), verify_path.with_suffix(".md")

    dps = list(spec["decisionPoints"])
    n_dp = len(dps)
    checks = list(spec["actionChecks"])
    n_chk = len(checks)
    tests = list(spec["tests"])
    n_test = len(tests)

    o = []
    o.append(f"# Grammar spec, chunk {c}: `{nts[0]['name']}` … `{nts[-1]['name']}`\n\n")
    o.append(
        f"> **Normative** (plan, M0 step 2). Source: workflow `gram19-rd-spec`, [spec {n}]({rel(spec_md, here)}) and "
        f"its adversarial review [verify {n}]({rel(verify_md, here)}). Where they disagree, the review wins. Every "
        f"review item is applied and listed under [Review items](#review-items) with the place it was applied.\n>\n"
        f"> Expected outcomes and positions come from a Bison 3.8.2 simulation of the REL_19 tables with a "
        f"simplified lexer and approximate positions. M0 step 6 re-records every test on the real oracle; where the "
        f"oracle disagrees, the oracle wins and this file is corrected in the same change.\n>\n"
        f"> gram.y line numbers refer to `{PG_COMMIT}`. IDs (`DP-{c}-nn`, `PREC-{c}-nn`, `CHK-{c}-nn`, `T-{c}-nnn`, "
        f"`N-{c}-nn`) are stable: items are never renumbered, and additions get the next free number.\n\n")
    o.append(
        f"Covers **{len(nts)} nonterminals** (gram.y lines {min(lines)}–{max(lines)}), "
        f"{n_dp + len(review['missingDecisionPoints'])} decision procedures, {len(spec['precedenceUses'])} "
        f"precedence entries, {n_chk + len(review['missingActionChecks'])} action checks and "
        f"{n_test + len(review['extraTests'])} tests.\n\n")
    o.append("Contents: [Nonterminals](#nonterminals) · [Decision procedures](#decision-procedures) · "
             "[Precedence](#precedence) · [Action checks](#action-checks) · "
             "[Notices and warnings](#notices-and-warnings) · [Tests](#tests) · [Notes](#notes) · "
             "[Cross-references](#cross-references) · [Review items](#review-items)\n\n")

    o.append("## Nonterminals\n\n")
    for nt in nts:
        o.append(f"### `{nt['name']}`\n\n")
        o.append(f"gram.y {nt.get('line')} · role: {md(nt.get('role'))}\n\n")
        o.append(field("Summary", nt.get("summary")))
        o.append(field("Node mapping", nt.get("proposedSyntax")))
        o.append(field("FIRST", nt.get("first")))
        extra = {k: v for k, v in nt.items() if k not in {"name", "line", "role", "summary", "proposedSyntax", "first"}}
        for k, v in extra.items():
            o.append(field(k, v))
        o.append("\n")

    o.append("## Decision procedures\n\n")
    for i, dp in enumerate(dps, 1):
        o.append(render_dp(f"DP-{c}-{i:02d}", dp))
    for j, dp in enumerate(review["missingDecisionPoints"], 1):
        o.append(render_dp(f"DP-{c}-{n_dp + j:02d}", dp, f"added from review item R-{c}-MDP-{j}"))

    o.append("## Precedence\n\n")
    if not spec["precedenceUses"]:
        o.append("None in this chunk.\n\n")
    for i, p in enumerate(spec["precedenceUses"], 1):
        o.append(f"### PREC-{c}-{i:02d} · gram.y {p.get('line')}\n\n")
        o.append(field("Rule", p.get("rule")))
        o.append(field("Precedence", p.get("prec")))
        o.append(field("Effect", p.get("effect")))
        o.append("\n")

    o.append("## Action checks\n\n")
    for i, chk in enumerate(checks, 1):
        o.append(render_check(f"CHK-{c}-{i:02d}", chk))
    for j, chk in enumerate(review["missingActionChecks"], 1):
        o.append(render_check(f"CHK-{c}-{n_chk + j:02d}", chk, f"added from review item R-{c}-MCHK-{j}"))

    o.append("## Notices and warnings\n\n")
    o.append("NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as "
             "an ordered list (plan: \"Diagnostics and error ordering\").\n\n")
    if not spec.get("notices"):
        o.append("None listed by the spec.\n\n")
    for i, nt in enumerate(spec.get("notices") or [], 1):
        line = nt.get("line")
        o.append(f"### NW-{c}-{i:02d} · {md(nt.get('level'))} · gram.y {line if line is not None else '-'}\n\n")
        o.append(field("Text", nt.get("message")))
        o.append("\n")

    o.append("## Tests\n\n")
    o.append("Each test gives the expected outcome (`accept` or `reject`), the exact input, and the reason, which for "
             "a reject states the expected error and cursor position.\n\n")
    for i, t in enumerate(tests, 1):
        o.append(render_test(f"T-{c}-{i:03d}", t))
    for j, t in enumerate(review["extraTests"], 1):
        o.append(render_test(f"T-{c}-{n_test + j:03d}", t, f"R-{c}-XT-{j}"))
    o.append("\n")

    o.append("## Notes\n\n")
    for i, note in enumerate(spec["notes"], 1):
        o.append(f"- **N-{c}-{i:02d}:** {indent(md(note))}\n")
    o.append("\n## Cross-references\n\n")
    o.append("Nonterminals of other chunks that this chunk uses or is used by (gram.y line).\n\n")
    o.append("".join(f"- {md(x)}\n" for x in spec["crossRefs"]))
    o.append("\n")

    o.append("## Review items\n\n")
    o.append(f"Every item of the adversarial review ([verify {n}]({rel(verify_md, here)})), verbatim, with the place "
             "it is applied. Items marked \"added\" were added verbatim by the baseline render.\n\n")
    o.append(f"**Verdict:** {md(review['verdict'])}\n\n")
    o.append("### Refuted decision procedures\n\n")
    if not review["refutedDecisionPoints"]:
        o.append("None.\n\n")
    for j, r in enumerate(review["refutedDecisionPoints"], 1):
        o.append(f"#### R-{c}-REF-{j} · {md(r.get('nonterminal'))}\n\n")
        o.append(field("Why", r.get("why")))
        o.append(field("Counterexample", r.get("counterexample")))
        o.append(field("Fixed procedure", r.get("fixedProcedure")))
        o.append(PENDING + "\n")
    o.append("### Missing decision procedures\n\n")
    if not review["missingDecisionPoints"]:
        o.append("None.\n\n")
    for j, _ in enumerate(review["missingDecisionPoints"], 1):
        o.append(f"- **R-{c}-MDP-{j}:** added verbatim as DP-{c}-{n_dp + j:02d}.\n")
    o.append("\n### Missing action checks\n\n")
    if not review["missingActionChecks"]:
        o.append("None.\n\n")
    for j, _ in enumerate(review["missingActionChecks"], 1):
        o.append(f"- **R-{c}-MCHK-{j}:** added verbatim as CHK-{c}-{n_chk + j:02d}.\n")
    o.append("\n### Extra tests\n\n")
    if review["extraTests"]:
        k = len(review["extraTests"])
        o.append(f"R-{c}-XT-1 … R-{c}-XT-{k} are added verbatim as T-{c}-{n_test + 1:03d} … T-{c}-{n_test + k:03d}.\n\n")
    else:
        o.append("None.\n\n")
    o.append("### Other corrections\n\n")
    if not review["otherCorrections"]:
        o.append("None.\n\n")
    for j, oc in enumerate(review["otherCorrections"], 1):
        o.append(f"#### R-{c}-OC-{j}\n\n")
        o.append("> " + md(oc).replace("\n", "\n> ") + "\n\n")
        o.append(PENDING + "\n")
    extra = {k: v for k, v in review.items() if k not in {
        "verdict", "refutedDecisionPoints", "missingDecisionPoints", "missingActionChecks", "extraTests",
        "otherCorrections"}}
    titles = {"missingNonterminals": "Missing nonterminals", "wrongTests": "Wrong tests"}
    for k, v in extra.items():
        body = "None." if v in ([], None, "") else md(json.dumps(v, ensure_ascii=False, indent=2))
        o.append(f"### {titles.get(k, k)}\n\n{body}\n\n")
    o.append(f"---\n\nBaseline rendered by `{SCRIPT_REL} render`; review items applied by hand.\n")
    return "".join(o)


def render_dp(ident: str, dp: dict, source: str | None = None) -> str:
    head = f"### {ident} · {md(dp.get('nonterminal'))}"
    if dp.get("line") is not None:
        head += f" · gram.y {dp.get('line')}"
    o = [head + "\n\n"]
    if source:
        o.append(f"*Source: {source}.*\n\n")
    o.append(field("Problem", dp.get("problem")))
    o.append(field("Lookahead", dp.get("lookahead")))
    o.append(field("Procedure", dp.get("procedure")))
    ex = dp.get("examples") or []
    if ex:
        o.append("- **Examples:**\n" + "".join(f"  - {indent(md(e), 4)}\n" for e in ex))
    for k, v in dp.items():
        if k not in {"nonterminal", "line", "problem", "lookahead", "procedure", "examples"}:
            o.append(field(k, v))
    o.append("\n")
    return "".join(o)


def render_check(ident: str, chk: dict, source: str | None = None) -> str:
    o = [f"### {ident} · {md(chk.get('nonterminal'))} · gram.y {chk.get('line')}\n\n"]
    if source:
        o.append(f"*Source: {source}.*\n\n")
    o.append(field("Message", chk.get("message"), exact))
    o.append(field("SQLSTATE", chk.get("sqlstate"), exact))
    o.append(field("Position", chk.get("position")))
    o.append(field("Detail", chk.get("detail")))
    o.append(field("Hint", chk.get("hint")))
    o.append(field("Condition", chk.get("condition")))
    for k, v in chk.items():
        if k not in {"nonterminal", "line", "message", "sqlstate", "position", "detail", "hint", "condition"}:
            o.append(field(k, v))
    o.append("\n")
    return "".join(o)


def render_test(ident: str, t: dict, source: str | None = None) -> str:
    s = f"- **{ident}** · {t.get('expect')} · {exact(t.get('sql'))}"
    if source:
        s += f" · *review {source}*"
    s += f"  \n  {indent(md(t.get('reason')))}\n"
    return s


# --------------------------------------------------------------------------------------------------- design docs

DESIGNS = {
    "lexer": dict(
        design=WF / "pgparser-crosscut-design/agents/01-design-lexer.json",
        reviews=[WF / "pgparser-crosscut-design/agents/04-review-lexer.json"],
        prefix="LV", title="Lexer"),
    "oracle": dict(
        design=WF / "pgparser-crosscut-design/agents/02-design-oracle.json",
        reviews=[WF / "pgparser-crosscut-design/agents/05-review-oracle.json"],
        prefix="OV", title="Oracle"),
    "syntax-tree": dict(
        design=WF / "pgparser-crosscut-design/agents/03-design-tree.json",
        reviews=[WF / "pgparser-crosscut-design/agents/06-review-tree.json"],
        prefix="TV", title="Syntax tree"),
    "pl-plugins": dict(
        design=WF / "pl-plugin-design/agents/03-judge-merge.json",
        reviews=[WF / "pl-plugin-design/agents/04-adversarial-review.json"],
        prefix="PV", title="PL plugins"),
    "v2-editable-tree": dict(
        design=WF / "editable-tree-design/agents/03-synthesize.json",
        reviews=[WF / "editable-tree-design/agents/04-review-api-usecases.json",
                 WF / "editable-tree-design/agents/05-review-perf-stability-compat.json"],
        fixes=WF / "editable-tree-design/agents/06-apply-fixes.json",
        prefix="EV", title="v2 editable tree"),
}

NORMATIVE_BANNER = (
    "> **Normative** (plan, M0 step 2), except where the real oracle disagrees: then the oracle wins and this file is "
    "corrected in the same change. The plan ([`../plan.md`](../plan.md)) wins over this file where they disagree.\n>\n"
    "> Source: {sources}. Where the design and a review disagree, the review wins. Every review item is applied and "
    "listed under [Review items](#review-items) with the place it was applied.\n\n")

V2_BANNER = (
    "> **Not normative for v1.** This documents a *potential* v2 (plan: \"v2 (potential, not scheduled)\"). v1 must not "
    "block it; nothing here is scheduled.\n>\n"
    "> Source: {sources}. The fixes of the workflow's apply-fixes step and both reviews are applied and listed under "
    "[Review items](#review-items).\n\n")


def render_design(key: str) -> str:
    cfg = DESIGNS[key]
    here = DESIGN_OUT
    d = load(cfg["design"])
    text = d.get("design") or d.get("mergedDesign")
    srcs = [f"[{cfg['design'].stem}]({rel(cfg['design'].with_suffix('.md'), here)})"]
    srcs += [f"[{r.stem}]({rel(r.with_suffix('.md'), here)})" for r in cfg["reviews"]]
    if cfg.get("fixes"):
        srcs.append(f"[{cfg['fixes'].stem}]({rel(cfg['fixes'].with_suffix('.md'), here)})")
    banner = (V2_BANNER if key == "v2-editable-tree" else NORMATIVE_BANNER).format(
        sources="workflow results " + ", ".join(srcs))

    # Put the banner right after the design's own H1.
    body = text.lstrip("\n")
    if body.startswith("# "):
        h1, _, rest = body.partition("\n")
        doc = h1 + "\n\n" + banner + rest.lstrip("\n")
    else:
        doc = f"# {cfg['title']}\n\n" + banner + body
    o = [doc.rstrip("\n") + "\n\n"]

    if d.get("testVectors"):
        p = cfg["prefix"]
        o.append("## Appendix: test vectors\n\n")
        o.append("Inputs are JSON string literals with escapes. Some use the design's notation for special characters "
                 "and repetitions (for example `⟨LF⟩`, `⟨'a'×64⟩`), which M0 step 6 expands. M0 step 6 re-records every "
                 "vector on the real oracle; where the oracle disagrees, the oracle wins.\n\n")
        for i, v in enumerate(d["testVectors"], 1):
            o.append(f"- **{p}-{i:03d}** · input {code(json.dumps(v.get('input'), ensure_ascii=False))}  \n"
                     f"  expected: {indent(exact(v.get('expected')) if '\n' not in txt(v.get('expected')) else md(v.get('expected')))}\n")
        o.append("\n")
    if d.get("risks"):
        o.append("## Appendix: risks\n\n")
        o.append("".join(f"- {indent(md(r))}\n" for r in d["risks"]))
        o.append("\n")

    o.append("## Review items\n\n")
    o.append("Every item of the review(s), verbatim, with the place it is applied.\n\n")
    for r_path in cfg["reviews"]:
        r = load(r_path)
        tag = {"04-review-lexer": "LR", "05-review-oracle": "OR", "06-review-tree": "TR",
               "04-adversarial-review": "PR", "04-review-api-usecases": "ER1",
               "05-review-perf-stability-compat": "ER2"}[r_path.stem]
        o.append(f"### Review [{r_path.stem}]({rel(r_path.with_suffix('.md'), here)})\n\n")
        if r.get("verdict"):
            o.append(f"**Verdict:** {md(r['verdict'])}\n\n")
        for i, item in enumerate(r.get("defects") or [], 1):
            o.append(f"#### {tag}-D{i} · {md(item.get('severity'))}\n\n")
            o.append(field("Issue", item.get("issue")))
            o.append(field("Counterexample", item.get("counterexample")))
            o.append(field("Fix", item.get("fix")))
            o.append(PENDING + "\n")
        for i, item in enumerate(r.get("wrongTestVectors") or [], 1):
            o.append(f"#### {tag}-W{i} · wrong test vector\n\n")
            for k, v in item.items():
                o.append(field(k, v))
            o.append(PENDING + "\n")
        for i, item in enumerate(r.get("missing") or [], 1):
            o.append(f"#### {tag}-M{i} · missing\n\n> {md(item).replace(chr(10), chr(10) + '> ')}\n\n" + PENDING + "\n")
        for i, item in enumerate(r.get("planChanges") or [], 1):
            o.append(f"#### {tag}-P{i} · plan change\n\n> {md(item).replace(chr(10), chr(10) + '> ')}\n\n"
                     "- **Status:** pending (check against `docs/plan.md`; report, do not edit the plan)\n\n")
        if r.get("revisedPlanText"):
            o.append(f"#### {tag}-RPT · revised plan text\n\nApplied to `docs/plan.md` during planning (see "
                     f"[{r_path.stem}]({rel(r_path.with_suffix('.md'), here)})). The design text above must agree with it.\n\n"
                     + PENDING + "\n")
    if cfg.get("fixes"):
        f = load(cfg["fixes"])
        o.append(f"### Apply-fixes step [{cfg['fixes'].stem}]({rel(cfg['fixes'].with_suffix('.md'), here)})\n\n")
        o.append("The workflow applied these fixes to its plan section only, not to the merged design above.\n\n")
        for i, item in enumerate(f.get("appliedFixes") or [], 1):
            o.append(f"#### EF-A{i} · applied fix\n\n> {md(item).replace(chr(10), chr(10) + '> ')}\n\n" + PENDING + "\n")
        for i, item in enumerate(f.get("rejectedFixes") or [], 1):
            o.append(f"#### EF-R{i} · rejected fix (recorded, not applied)\n\n> {md(item).replace(chr(10), chr(10) + '> ')}\n\n")
    o.append(f"---\n\nBaseline rendered by `{SCRIPT_REL} render`; review items applied by hand.\n")
    return "".join(o)


def cmd_render(args) -> None:
    for n in range(1, 16):
        write(GRAMMAR_OUT / f"chunk-{n:02d}.md", render_chunk(n), args.force)
    for key in DESIGNS:
        write(DESIGN_OUT / f"{key}.md", render_design(key), args.force)


# --------------------------------------------------------------------------------------------------- check

# A nonterminal heading, optionally followed by marker paragraphs ("*Corrected by ...*"), then its gram.y line.
_RE_NT = re.compile(r"^### `([^`]+)`\n\n(?:\*[^\n]*\n\n)*gram\.y (\S+) ·", re.M)
_RE_ID = re.compile(r"^#{3,4} ((?:DP|PREC|CHK|NW)-\d\d-\d\d)\b", re.M)
_RE_NW = re.compile(r"^### (NW-\d\d-\d\d) · (.*?) · gram\.y (\S+)\n(.*?)(?=^#{2,3} |\Z)", re.M | re.S)
_RE_TEST = re.compile(r"^- \*\*(T-\d\d-\d{3})\*\* · (accept|reject) · ", re.M)
_RE_CHK = re.compile(
    r"^### (CHK-\d\d-\d\d) · (.*?) · gram\.y (\S+)\n(.*?)(?=^#{2,3} |\Z)", re.M | re.S)
_RE_PREC = re.compile(r"^### (PREC-\d\d-\d\d) · gram\.y (\S+)\n(.*?)(?=^#{2,3} |\Z)", re.M | re.S)
_RE_PENDING = re.compile(r"^#### (\S+).*?(?=^#{2,4} |\Z)", re.M | re.S)


def gram_sections(g: list[str]) -> tuple[int, int]:
    marks = [i for i, l in enumerate(g) if l.startswith("%%")]
    return marks[0], marks[1]  # 0-based indices of the two %% lines


def gram_nonterminals(g: list[str]) -> dict[str, int]:
    start, end = gram_sections(g)
    nts = {}
    for i in range(start + 1, end):
        m = re.match(r"^([A-Za-z_][A-Za-z0-9_]*)\s*:", g[i])
        if m:
            nts.setdefault(m.group(1), i + 1)
    return nts


def enclosing(g: list[str], idx: int) -> str:
    """Nonterminal (rules section) or C function (epilogue) enclosing 0-based line idx."""
    start, end = gram_sections(g)
    if start < idx < end:
        for i in range(idx, start, -1):
            m = re.match(r"^([A-Za-z_][A-Za-z0-9_]*)\s*:", g[i])
            if m:
                return m.group(1)
    for i in range(idx, -1, -1):
        m = re.match(r"^([A-Za-z_][A-Za-z0-9_]*)\(", g[i])
        if m:
            return m.group(1) + "()"
    return "?"


def error_sites(g: list[str]) -> list[dict]:
    sites = []
    for i, l in enumerate(g):
        if "ereport(ERROR" in l or ("parser_yyerror(" in l and not l.startswith("#define")):
            kind = "ereport" if "ereport(ERROR" in l else "parser_yyerror"
            window = " ".join(g[i:i + 8])
            m = re.search(r'errmsg(?:_internal)?\("((?:[^"\\]|\\.)*)"', window) if kind == "ereport" else \
                re.search(r'parser_yyerror\(("(?:[^"\\]|\\.)*"|\w+)\)', l)
            msg = m.group(1) if m else "?"
            sites.append(dict(line=i + 1, kind=kind, msg=msg.strip('"').replace('\\"', '"'), where=enclosing(g, i)))
    return sites


def norm_msg(s: str) -> str:
    """Lower-case words only; printf conversions and quoted parts become '#'."""
    s = s.replace('\\"', '"')
    s = re.sub(r"%[-0-9.]*[sdulfc]", "#", s)
    s = re.sub(r'"[^"]*"', "#", s)
    s = re.sub(r"[^a-z#]+", " ", s.lower())
    return " ".join(s.split())


def msg_matches(site_msg: str, check_msg: str) -> bool:
    """The gram.y message matches a check message; '#' (a %s or a quoted part) stands for any words."""
    key = norm_msg(site_msg)
    if not key or key == "#":
        return False
    pattern = r"\b" + re.escape(key).replace(r"\#", r"[a-z# ]+?") + r"\b"
    if re.search(pattern, norm_msg(check_msg)):
        return True
    if " | " in check_msg:
        # A check that lists alternatives ("cannot be marked DEFERRABLE | NOT ENFORCED | ENFORCED"): the words of
        # the gram.y message must appear in order in one of its expansions (prefix of the first + one alternative).
        first, *alts = check_msg.split(" | ")
        words = first.split()
        for alt in alts:
            n = len(alt.split())
            for k in range(1, len(words)):
                if re.search(pattern, norm_msg(" ".join(words[:-k] + [alt]))):
                    return True
    return False


def cites_line(text: str, line: int) -> bool:
    """The text cites the gram.y line, alone or inside a cited range such as 15396-15494."""
    for m in re.finditer(r"\b(\d{3,5})(?:\s*[-–]\s*(\d{3,5}))?\b", text):
        lo = int(m.group(1))
        hi = int(m.group(2)) if m.group(2) else lo
        if lo <= line <= hi:
            return True
    return False


def cmd_check(args) -> int:
    g_raw = gram_y()
    g = mask_comments(g_raw)  # all site scans ignore comments; displayed rule text comes from g_raw
    start, end = gram_sections(g)
    gnts = gram_nonterminals(g)
    failures: list[str] = []
    docs = {n: (GRAMMAR_OUT / f"chunk-{n:02d}.md").read_text(encoding="utf-8") for n in range(1, 16)}

    # Nonterminals.
    seen: dict[str, tuple[int, str]] = {}
    line_mismatch = []
    for n, d in docs.items():
        for name, line in _RE_NT.findall(d):
            if name in seen:
                failures.append(f"nonterminal {name} in chunk {seen[name][0]} and {n}")
            seen[name] = (n, line)
            if name in gnts and str(gnts[name]) != line:
                line_mismatch.append((name, n, line, gnts[name]))
    missing = sorted(set(gnts) - set(seen))
    unknown = sorted(set(seen) - set(gnts))
    if missing:
        failures.append(f"{len(missing)} gram.y nonterminals not covered: {', '.join(missing)}")
    if unknown:
        failures.append(f"{len(unknown)} spec nonterminals not in gram.y: {', '.join(unknown)}")

    # IDs and tests.
    ids: dict[str, int] = {}
    tests = {"accept": 0, "reject": 0}
    for n, d in docs.items():
        for ident in _RE_ID.findall(d) + [t for t, _ in _RE_TEST.findall(d)]:
            if ident in ids:
                failures.append(f"duplicate ID {ident}")
            ids[ident] = n
        for _, e in _RE_TEST.findall(d):
            tests[e] += 1
    n_tests = sum(tests.values())

    # Pending review items.
    pending = []
    for n, d in docs.items():
        for m in _RE_PENDING.finditer(d):
            if "- **Applied:** pending" in m.group(0):
                pending.append(m.group(1))
    if pending:
        failures.append(f"{len(pending)} review items still pending: {', '.join(pending)}")

    # %prec uses.
    prec_sites = [(i + 1, enclosing(g, i)) for i in range(start + 1, end) if re.search(r"%prec\s+\w", g[i])]
    prec_commented = [i + 1 for i in range(start + 1, end) if "%prec" in g_raw[i] and "%prec" not in g[i]]
    prec_entries = []
    for n, d in docs.items():
        for ident, line, body in _RE_PREC.findall(d):
            prec_entries.append((ident, line, body))
    prec_rows, prec_uncovered = [], []
    for line, nt in prec_sites:
        hits = [e[0] for e in prec_entries if cites_line(e[1] + " " + e[2], line)]
        prec_rows.append((line, nt, g_raw[line - 1].strip(), hits))
        if not hits:
            prec_uncovered.append(line)

    # Error sites.
    sites = error_sites(g)
    chk_entries = []
    for n, d in docs.items():
        for ident, nt, line, body in _RE_CHK.findall(d):
            m = re.search(r"^- \*\*Message:\*\* (.*)$", body, re.M)
            chk_entries.append(dict(id=ident, nt=nt, line=line, msg=m.group(1) if m else "", body=body))
    site_rows, site_uncovered = [], []
    for s in sites:
        hits = [c["id"] for c in chk_entries
                if msg_matches(s["msg"], c["msg"]) or cites_line(c["line"] + " " + c["body"], s["line"])]
        site_rows.append((s, hits))
        if not hits and s["where"] != "base_yyerror()":
            site_uncovered.append(s["line"])

    # WARNING/NOTICE sites: cited by a notices entry (NW) or a note of some chunk.
    warn_sites = [(i + 1, enclosing(g, i)) for i, l in enumerate(g) if re.search(r"ereport\((WARNING|NOTICE)", l)]
    nw_entries = [(ident, line + " " + body) for d in docs.values() for ident, _, line, body in _RE_NW.findall(d)]
    warn_rows, warn_uncovered = [], []
    for line, where in warn_sites:
        hits = [ident for ident, text in nw_entries if cites_line(text, line)]
        warn_rows.append((line, where, hits))
        if not hits:
            warn_uncovered.append(line)
    if warn_uncovered:
        failures.append(f"WARNING/NOTICE sites without a notices entry: {warn_uncovered}")

    # Report.
    o = ["# Grammar spec reconciliation\n\n",
         f"Generated by `{SCRIPT_REL} check` against gram.y at `{PG_COMMIT}`. Do not edit by hand.\n\n",
         "## Summary\n\n",
         f"- gram.y nonterminals: {len(gnts)}; covered by the chunks: {len(set(seen) & set(gnts))}; missing: "
         f"{len(missing)}; unknown: {len(unknown)}.\n",
         f"- Nonterminal line numbers that differ from gram.y: {len(line_mismatch)}.\n",
         f"- Decision procedures: {sum(1 for i in ids if i.startswith('DP-'))}; precedence entries: "
         f"{len(prec_entries)}; action checks: {len(chk_entries)}; tests: {n_tests} "
         f"({tests['accept']} accept, {tests['reject']} reject).\n",
         f"- `%prec` uses in the rules: {len(prec_sites)} live (comments ignored; also inside comments: "
         f"{', '.join(map(str, prec_commented)) or 'none'}); without a precedence entry citing their line: "
         f"{len(prec_uncovered)}.\n",
         f"- Error sites: {sum(1 for s in sites if s['kind'] == 'ereport')} `ereport(ERROR)` and "
         f"{sum(1 for s in sites if s['kind'] == 'parser_yyerror')} `parser_yyerror` calls (the `#define` excluded; "
         f"`base_yyerror` is the generic syntax error); without a matching action check: {len(site_uncovered)}.\n",
         f"- `ereport(WARNING|NOTICE)` sites: {len(warn_sites)}; without a notices entry (`NW-…`) citing their "
         f"line: {len(warn_uncovered)}.\n",
         f"- Review items still pending: {len(pending)}.\n\n"]
    o.append("## Chunks\n\n| Chunk | First … last nonterminal | gram.y lines | Nonterminals | Decision procedures | "
             "Precedence | Action checks | Tests |\n|---|---|---|---|---|---|---|---|\n")
    for n, d in docs.items():
        names = _RE_NT.findall(d)
        lines_ = [int(l) for _, l in names if l.isdigit()]
        count = lambda prefix: len(re.findall(rf"^#{{3,4}} {prefix}-{n:02d}-\d\d\b", d, re.M))
        o.append(f"| [{n:02d}](chunk-{n:02d}.md) | `{names[0][0]}` … `{names[-1][0]}` | {min(lines_)}–{max(lines_)} | "
                 f"{len(names)} | {count('DP')} | {count('PREC')} | {count('CHK')} | "
                 f"{len(_RE_TEST.findall(d))} |\n")
    o.append("\n")
    if line_mismatch:
        o.append("## Line-number differences\n\n| Nonterminal | Chunk | Spec line | gram.y line |\n|---|---|---|---|\n")
        o += [f"| `{a}` | {b:02d} | {c} | {d} |\n" for a, b, c, d in line_mismatch]
        o.append("\n")
    o.append("## `%prec` uses\n\n| gram.y line | Nonterminal | Rule text | Precedence entries |\n|---|---|---|---|\n")
    for line, nt, text, hits in prec_rows:
        o.append(f"| {line} | `{nt}` | {code(text).replace('|', chr(92) + '|')} | {', '.join(hits) or '**none**'} |\n")
    o.append("\n## Error sites\n\n| gram.y line | Kind | In | Message | Action checks |\n|---|---|---|---|---|\n")
    for s, hits in site_rows:
        o.append(f"| {s['line']} | {s['kind']} | `{s['where']}` | {code(s['msg']).replace('|', chr(92) + '|')} | "
                 f"{', '.join(hits) or '**none**'} |\n")
    o.append("\n## WARNING and NOTICE sites\n\n| gram.y line | In | Notices entries |\n|---|---|---|\n")
    for line, where, hits in warn_rows:
        o.append(f"| {line} | `{where}` | {', '.join(hits) or '**none**'} |\n")
    out = GRAMMAR_OUT / "reconciliation.md"
    out.write_text("".join(o), encoding="utf-8", newline="\n")
    print(f"wrote {out.relative_to(ROOT).as_posix()}")
    print("".join(o[3:10]))
    if failures:
        print("FAILED:\n- " + "\n- ".join(failures))
        return 1
    print("OK")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("render", help="write the verbatim baselines")
    r.add_argument("--force", action="store_true", help="overwrite existing files (destroys hand-applied fixes)")
    sub.add_parser("check", help="completeness and reconciliation report")
    args = ap.parse_args()
    if args.cmd == "render":
        cmd_render(args)
        return 0
    return cmd_check(args)


if __name__ == "__main__":
    sys.exit(main())
