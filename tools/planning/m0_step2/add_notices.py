"""Restore the spec 'notices' lists that m0_step2.py render dropped, as a '## Notices and warnings' section.

One-off script of M0 step 2, kept as a provenance record. It has been applied; re-running it fails its
assertions by design.
"""
import json, re, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import m0_step2 as m

ROOT = m.ROOT
NONE_TEXT = ("No `ereport(WARNING)` or `ereport(NOTICE)` in this chunk's actions. gram.y has four, all "
             "`GLOBAL is deprecated in temporary table creation` (SQLSTATE 01000, position at GLOBAL): `OptTemp` 3835/3842 "
             "(chunk 03) and `OptTempTableName` 13432/13440 (chunk 11). The lexer's NOTICE 42622 (identifier truncation) "
             "can arise from any identifier; see [`../design/lexer.md`](../design/lexer.md). *(M0 step 2, checked against "
             "gram.y.)*")
INTRO = ("NOTICE and WARNING diagnostics that raw parsing emits here. The plan compares them with PostgreSQL's as an "
         "ordered list (plan: \"Diagnostics and error ordering\").\n\n")
POINTER = {
    5: "The spec's notices entry is restored, and completed by review item R-05-OC-4, as note N-05-16.",
    10: "The spec's notices entry is restored, with review item R-10-OC-8's correction (SQLSTATE 01000), as note N-10-13.",
}
LINE_FIX = {(9, 3836): 3835}

def section(n: int) -> str:
    spec_path, _ = m.chunk_files(n)
    notices = m.load(spec_path).get("notices") or []
    o = ["## Notices and warnings\n\n", INTRO]
    if n in POINTER:
        o.append(POINTER[n] + "\n\n")
    elif not notices:
        o.append(NONE_TEXT + "\n\n")
    else:
        for i, nt in enumerate(notices, 1):
            line = nt.get("line")
            fixed = LINE_FIX.get((n, line))
            o.append(f"### NW-{n:02d}-{i:02d} · {m.md(nt.get('level'))} · gram.y {fixed or line if line is not None else '-'}\n\n")
            o.append("*Source: the spec's notices list, restored in M0 step 2 (the baseline render had dropped it).*\n\n")
            if fixed:
                o.append(f"*Corrected: the spec cited gram.y {line}; the `ereport(WARNING)` is at {fixed} (M0 step 2, checked against gram.y).*\n\n")
            o.append(m.field("Text", nt.get("message")))
            o.append("\n")
    return "".join(o)

for n in [int(a) for a in sys.argv[1:]]:
    p = ROOT / "docs" / "grammar-spec" / f"chunk-{n:02d}.md"
    d = p.read_text(encoding="utf-8")
    if "\n## Notices and warnings\n" in d:
        print(f"chunk {n:02d}: already has the section"); continue
    assert d.count("\n## Tests\n") == 1, n
    d = d.replace("\n## Tests\n", "\n" + section(n) + "## Tests\n", 1)
    d = d.replace("[Action checks](#action-checks) · [Tests](#tests)",
                  "[Action checks](#action-checks) · [Notices and warnings](#notices-and-warnings) · [Tests](#tests)", 1)
    p.write_text(d, encoding="utf-8", newline="\n")
    print(f"chunk {n:02d}: section added")
