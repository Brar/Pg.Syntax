"""Apply the user's answers to the M0 step 2 questions (2026-11-05) to the plan, decisions, CLAUDE.md and designs.

One-off script of M0 step 2, kept as a provenance record. It has been applied; re-running it fails its
assertions by design.
"""
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
D = "2026-11-05"


def edit(rel, pairs):
    p = ROOT / rel
    t = p.read_text(encoding="utf-8")
    for old, new in pairs:
        if isinstance(old, re.Pattern):
            assert len(old.findall(t)) == 1, (rel, old.pattern[:60], len(old.findall(t)))
            t = old.sub(lambda m: new, t, count=1)
        else:
            assert t.count(old) == 1, (rel, old[:70], t.count(old))
            t = t.replace(old, new, 1)
    p.write_text(t, encoding="utf-8", newline="\n")
    print("edited", rel)


FOOTER = "\n---\n\nBaseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.\n"


def user_section(bullets):
    return (f"\n### User decisions ({D})\n\nThe user answered the open questions of M0 step 2 "
            f"([`../planning/decisions.md`](../planning/decisions.md)). Affecting this document:\n"
            + "".join(f"- {b}\n" for b in bullets))


# ------------------------------------------------------------------ plan.md
edit("docs/plan.md", [
    ("  `CancellationToken`. Benchmarks report allocations as well as speed.\n",
     "  `CancellationToken`. Benchmarks report allocations as well as speed.\n"
     f"  - Scope (U, {D}): the rule covers all SQL text and all tree navigation. API misuse (null arguments,\n"
     "    out-of-range spans, invalid registrations, a core-version mismatch) throws the standard argument exceptions\n"
     "    before doing any work. Out-of-memory inside `Parse` becomes an internal-error diagnostic through the top-level\n"
     "    guard; elsewhere it may escape.\n"),
    ("  - Lone surrogates are treated as U+FFFD with a warning.\n",
     "  - Lone surrogates are treated as U+FFFD with a warning.\n"
     f"  - Huge inputs (U, {D}): a literal whose buffered bytes reach 512 MiB fails as in PostgreSQL, whose literal\n"
     "    buffer cannot grow past `MaxAllocSize` (`invalid memory alloc request size 1073741824`, XX000, no cursor).\n"
     "    Queries of 1 GiB or more are outside the input domain, because PostgreSQL cannot receive them.\n"),
    ("  IsPostgresCompatible, Expected.\n",
     "  IsPostgresCompatible, Expected.\n"
     f"  - The severities stay Error/Warning/Notice (U, {D}): library-only advice is marked by Layer = Advisory and\n"
     "    `IsPostgresCompatible = false`, not by a severity of its own.\n"),
    ("  - Oracle-like PLs with string bodies fit. Grammar dialects such as Oracle's `IS BEGIN … END` DDL are out of scope.\n",
     "  - Oracle-like PLs with string bodies fit. Grammar dialects such as Oracle's `IS BEGIN … END` DDL are out of scope.\n"
     f"- **Non-goals** (U, {D}): by default, no code execution, I/O or live-catalog access; no semantic analysis\n"
     "  beyond what validators check syntactically; no sandboxing of providers (they are trusted in-process code, and\n"
     "  containment is best effort).\n"),
    ("  - Dev-only: Generators. Not packed: Testing and the tools.\n",
     "  - Dev-only: Generators. Not packed: Testing and the tools. Whether the PL conformance kit in Testing ships for\n"
     f"    third-party PL authors is decided at M10b (U, {D}).\n"),
    ("  `Scripting/`. It is gated against the capture build in M9.",
     f"  `Scripting/`. It is gated against the capture build in M9, in the nightly oracle tier (U, {D})."),
    ("   - A pg_dump/deparse of the regression database.\n",
     f"   - A pg_dump/deparse of the regression database (pg_dump only, not pg_dumpall; U, {D}).\n"),
    ("and fuzz corpora as seeds plus minimized findings. Committed test data stays ≤ 50 MB.",
     "and fuzz campaigns as seeds plus minimized findings, while the fixed-seed token mutants\n"
     f"     (about 20k) are committed in full for the per-push gate (U, {D}). Committed test data stays ≤ 50 MB."),
    ("   - Test aid: libpq `reportErrorPosition` is ported, so whole ERROR/LINE/caret blocks can be checked against regress\n"
     "     `.out` files.\n",
     "   - Test aid: libpq `reportErrorPosition` is ported, so whole ERROR/LINE/caret blocks can be checked against regress\n"
     f"     `.out` files. It runs in the nightly oracle tier, because those files live in `refs/` (U, {D}).\n"),
    ("   - **Nightly or on demand** (a machine with the oracle): re-record and drift check, fuzz campaigns, the throughput\n"
     "     gate, and the full benchmark suite.\n",
     "   - **Nightly or on demand** (a machine with the oracle): re-record and drift check, fuzz campaigns, the throughput\n"
     "     gate, and the full benchmark suite. The checks that need `refs/` run here too: the M9 script gate and the\n"
     f"     `reportErrorPosition` comparison (U, {D}).\n"),
    ("| First step: persist the plan and all planning knowledge in the repository and commit it, before any implementation | U |\n",
     "| First step: persist the plan and all planning knowledge in the repository and commit it, before any implementation | U |\n"
     "| Huge inputs: a 512 MiB literal fails as in PostgreSQL; queries of 1 GiB or more are outside the input domain | U |\n"
     "| \"No exception escapes\" covers all SQL text and tree navigation; API misuse throws the standard argument exceptions | U |\n"
     "| PL non-goals: no code execution, I/O or live-catalog access by default; no semantic analysis beyond validators; no provider sandboxing | U |\n"
     "| Oracle: pg_dump only; fuzz mutants committed in full, campaigns as seeds; checks that need `refs/` run nightly | U |\n"
     "| Diagnostic severities stay Error/Warning/Notice | U |\n"
     "| Whether the PL conformance kit ships for third-party authors: decided at M10b | U (deferral) |\n"),
])

# ------------------------------------------------------------------ decisions.md
rows = [
    "Huge inputs: a literal whose buffered bytes reach 512 MiB fails as in PostgreSQL (literal-buffer limit); queries of 1 GiB or more are outside the input domain",
    "\"No exception escapes\" covers all SQL text and all tree navigation; API misuse (null arguments, out-of-range spans, invalid registrations, a core-version mismatch) throws the standard argument exceptions before any work; out-of-memory inside `Parse` becomes a diagnostic through the top-level guard",
    "PL non-goals: no code execution, I/O or live-catalog access by default; no semantic analysis beyond what validators check syntactically; no sandboxing of providers (trusted in-process code, best-effort containment)",
    "Oracle corpus: pg_dump of the regression database only, no pg_dumpall",
    "Fuzz data: the fixed-seed token mutants (about 20k) are committed in full; larger campaigns as seeds plus minimized findings",
    "The M9 script gate and the `reportErrorPosition` `.out` comparison run in the nightly oracle tier",
    "Diagnostic severities stay Error/Warning/Notice; library advice is marked by Layer = Advisory and `IsPostgresCompatible = false`",
]
table_add = "".join(f"| {r} | U | {D} |\n" for r in rows)
table_add += f"| Whether the PL conformance kit (`Pg.Syntax.Testing`) ships for third-party authors: decided at M10b | U (deferral) | {D} |\n"
qa = f"""
### {D}: questions from M0 step 2
| Question | Options offered | Answer |
|---|---|---|
| Q1: literals of 512 MiB or more and queries of 1 GiB or more, which PostgreSQL cannot handle | Emulate the literal limit (recommended) · Emulate neither · Emulate both | **Emulate the literal limit**; queries of 1 GiB or more are outside the input domain |
| Q2: does "no exception escapes" cover API misuse and out-of-memory? | Misuse may throw (recommended) · Nothing escapes, ever · Misuse and OOM may throw | **Misuse may throw** |
| Q3: the PL design's proposed non-goals | Multiple choice: no execution/I/O/catalog · no deep semantic analysis · no provider sandboxing | First "What do you suggest?"; Claude recommended confirming all three, and the user then **selected all three** |
| Q4: replay pg_dumpall in the oracle corpus? | pg_dump only (recommended) · Add pg_dumpall too | **pg_dump only** |
| Q5: committed fuzz data | Mutants in full, campaigns as seeds (recommended) · Seeds only, everywhere | **Mutants in full, campaigns as seeds** |
| Q6: where the checks that need `refs/` run | Nightly oracle tier (recommended) · Commit the scripts only · Commit scripts and `.out` files | **Nightly oracle tier** |
| Q7: ship the PL conformance kit for third-party authors? | Decide at M10b (recommended) · Ship it with M10b · Keep it internal | **Decide at M10b** |
| Q8: severities for library-only diagnostics | Keep the plan's three (recommended) · Add a Suggestion severity · Decide at the M2 API review | **Keep Error/Warning/Notice** |
"""
edit("docs/planning/decisions.md", [
    ("| M2 begins with a spike (expressions, parens, minimal SELECT) with a stop-and-ask exit; the capture build is the M0 corpus source | R (final review) | 2026-10-02 |\n",
     "| M2 begins with a spike (expressions, parens, minimal SELECT) with a stop-and-ask exit; the capture build is the M0 corpus source | R (final review) | 2026-10-02 |\n"
     + table_add),
    ("\n## Open questions from M0 step 2 (2026-11-05)\n", qa + "\n## Open questions from M0 step 2 (2026-11-05)\n"),
    (re.compile(r"### For the user\n.*?(?=\n### For the M2 API review)", re.S),
     f"### For the user\n\nAll eight were answered on {D}: see the decision log and \"{D}: questions from M0 step 2\"\n"
     "above. Q7 (shipping the PL conformance kit) is deferred to M10b.\n"),
])

# ------------------------------------------------------------------ CLAUDE.md
edit("CLAUDE.md", [
    ("Open questions from step 2 (six\n  for the user) are in `docs/planning/decisions.md`, \"Open questions from M0 step 2\".",
     f"The user answered the step 2\n  questions on {D} (`docs/planning/decisions.md`); the items for the M2 API review remain open there."),
    ("- **Stability**: linear time, no recursion over the tree in library code, no stack overflow, and no exception escapes\n"
     "  except `OperationCanceledException` on cancellation.\n",
     "- **Stability**: linear time, no recursion over the tree in library code, no stack overflow, and no exception escapes\n"
     "  except `OperationCanceledException` on cancellation. This covers all SQL text and tree navigation; API misuse (null\n"
     "  arguments, out-of-range spans, invalid registrations) throws the standard argument exceptions.\n"),
])

# ------------------------------------------------------------------ lexer.md
edit("docs/design/lexer.md", [
    (re.compile(r"- palloc limits \(a literal of 512 MiB or more, or a query of 1 GiB or more, where PostgreSQL fails with an allocation error\)\. \*\*Open, needs a user decision:\*\*[^\n]*"),
     f"- a query of 1 GiB or more: PostgreSQL cannot receive one, so it is outside the input domain and parses normally, "
     f"with no compatibility promise (decided by the user, {D}). The literal-buffer limit, by contrast, is reproduced "
     f"(A-01)."),
])
p = ROOT / "docs/design/lexer.md"
t = p.read_text(encoding="utf-8")
row = "| A-01 | `invalid memory alloc request size 1073741824` | XX000 | none | — | |\n"
m = re.search(r"^\| P-02 \|[^\n]*\n", t, re.M)
assert m and row not in t
t = t[:m.end()] + row + t[m.end():]
para = (f"A-01 (decided by the user, {D}) reproduces PostgreSQL's literal-buffer limit. scan.l's `addlit` and "
        "`addlitchar` grow the buffer to the next power of two that holds the literal plus its NUL, so once a literal's "
        "buffered bytes would reach 2^29 = 536,870,912, the next size (2^30) exceeds `MaxAllocSize` and `repalloc` "
        "raises A-01. Buffered bytes are the UTF-8 bytes appended to `literalbuf`: E'' escapes already decoded, doubled "
        "quotes collapsed, across all continuation segments. The error is an `elog` at that literal, without a cursor "
        "position; M0 step 6 confirms the message, SQLSTATE and timing on the oracle.\n\n")
anchor = "N-01 and N-02 have severity Notice"
assert t.count(anchor) == 1
t = t.replace(anchor, para + anchor, 1)
old = ("- Huge inputs (open, needs a user decision; see §5.2): PostgreSQL fails with an allocation error for literals of "
       "512 MiB or more and for queries of 1 GiB or more, and the design does not emulate this.")
assert t.count(old) == 1
t = t.replace(old, f"- Huge inputs (decided by the user, {D}; see §5.2): the literal-buffer limit is reproduced (A-01), "
                   "and queries of 1 GiB or more are outside the input domain.")
assert t.count(FOOTER) == 1
t = t.replace(FOOTER, user_section([
    "Q1: the literal-buffer limit is reproduced (§5.2, A-01); queries of 1 GiB or more are outside the input domain.",
]) + FOOTER)
p.write_text(t, encoding="utf-8", newline="\n")
print("edited docs/design/lexer.md (catalogue, risks, decisions)")

# ------------------------------------------------------------------ syntax-tree.md
p = ROOT / "docs/design/syntax-tree.md"
t = p.read_text(encoding="utf-8")
old = "Walker hops (§5.4) need a thread too; what they do where none can be started is part of the open point in §5.3."
assert t.count(old) == 1
t = t.replace(old, "Walker hops (§5.4) need a thread too. Where none can be started they must still not throw, because "
                   "tree navigation never throws (U, §5.3); how they degrade is settled at the M2 API review.")
pat = re.compile(r"- \*\*Open, for the user\*\*: the design also let .*?Until then, nothing here relies on it\.", re.S)
assert len(pat.findall(t)) == 1
t = pat.sub(lambda m: (f"- **API misuse and out-of-memory** (decided by the user, U, {D}): the rule covers all SQL text "
                       "and all tree navigation. API misuse (a null text, a span outside the text, a dotted-name count "
                       "outside 1..3) throws the standard `ArgumentNullException`/`ArgumentOutOfRangeException` before "
                       "doing any work. `OutOfMemoryException` inside `Parse` is caught by the top-level guard and becomes "
                       "the internal-error diagnostic; elsewhere it may escape."), t, count=1)
old = "that is left as an open point for the user."
assert t.count(old) == 1
t = t.replace(old, f"the user decided on {D} that API misuse may throw the standard argument exceptions (§5.3).")
assert t.count(FOOTER) == 1
t = t.replace(FOOTER, user_section([
    "Q2: \"no exception escapes\" covers all SQL text and tree navigation; API misuse throws the standard argument "
    "exceptions; out-of-memory inside `Parse` becomes the internal-error diagnostic (§5.3).",
    "Q8: the severities stay Error/Warning/Notice (the Diagnostic record of `pl-plugins.md` §4).",
]) + FOOTER)
p.write_text(t, encoding="utf-8", newline="\n")
print("edited docs/design/syntax-tree.md")

# ------------------------------------------------------------------ pl-plugins.md
p = ROOT / "docs/design/pl-plugins.md"
t = p.read_text(encoding="utf-8")
old = "Non-goals (design proposals, P; the plan states only the first, the grammar-dialect boundary):"
assert t.count(old) == 1
t = t.replace(old, f"Non-goals (decided by the user, U, {D}; the plan also states the first, the grammar-dialect boundary):")
old = "or be left to third parties with the kit? (The plan does not pack the kit.)"
assert t.count(old) == 1
t = t.replace(old, f"or be left to third parties with the kit? (The plan does not pack the kit; whether it ships for "
                   f"third parties is decided at M10b, U, {D}.)")
assert t.count(FOOTER) == 1
t = t.replace(FOOTER, user_section([
    "Q2: \"no exception escapes\" covers all SQL text and tree navigation; API misuse, such as an invalid registration "
    "or a core-major mismatch, throws the standard argument exceptions (§9, §16, §17).",
    "Q3: the non-goals in §2 are decided (U).",
    "Q7: whether the conformance kit (`Pg.Syntax.Testing`) ships for third-party authors is decided at M10b (§21).",
    "Q8: the severities stay Error/Warning/Notice; library-only advice is marked by Layer = Advisory and "
    "`IsPostgresCompatible = false` (§4, §17; PR-D19).",
]) + FOOTER)
p.write_text(t, encoding="utf-8", newline="\n")
print("edited docs/design/pl-plugins.md")

# ------------------------------------------------------------------ oracle.md
p = ROOT / "docs/design/oracle.md"
t = p.read_text(encoding="utf-8")
for old, new in [
    ("Those files live in `refs/`, so the check runs in the oracle tier (`OracleRunner verify --out`).",
     f"Those files live in `refs/`, so the check runs in the oracle tier (`OracleRunner verify --out`; decided by the "
     f"user, {D})."),
    ("(plan: fuzz corpora as seeds plus minimized findings).",
     f"(plan: fuzz corpora as seeds plus minimized findings; the user confirmed this split on {D})."),
    ("The checks that need `refs/` run here too: the `SqlScript` gate (from M9, section 4.7a) and `verify --out` (section 5.3).",
     f"The checks that need `refs/` run here too: the `SqlScript` gate (from M9, section 4.7a) and `verify --out` "
     f"(section 5.3), as the user decided on {D}."),
]:
    assert t.count(old) == 1, old[:60]
    t = t.replace(old, new)
assert t.count(FOOTER) == 1
t = t.replace(FOOTER, user_section([
    "Q4: the corpus replays `pg_dump --schema-only` of the regression database only; `pg_dumpall` is not replayed "
    "(§1.5, §4.1; OR-M10).",
    "Q5: the fixed-seed token mutants (`fuzz/mutants.pgo`, about 20k) are committed in full; larger campaigns as seeds "
    "plus minimized findings (§6.7).",
    "Q6: the `SqlScript` gate and `verify --out` run in the nightly oracle tier (§5.3, §7).",
]) + FOOTER)
p.write_text(t, encoding="utf-8", newline="\n")
print("edited docs/design/oracle.md")
