"""Report '<' that GitHub would read as an HTML tag (outside code spans, fenced blocks and <!-- --> comments).

Usage: python tools/planning/lint_markdown.py FILE.md... (prints "<file>: <count>" and up to 8 hits per file).
Used in M0 step 2 to keep docs/ rendering intact: an unescaped `<lookahead>` or `List<T>` vanishes on GitHub.
"""
import re
import sys
from pathlib import Path

# An autolink such as <https://example.org> is Markdown, not HTML.
TAG = re.compile(r"(?<![\x5c])<(?!https?://|mailto:)(?=[A-Za-z/!?])")
SPAN = re.compile(r"(`+)(.+?)\1")
COMMENT = re.compile(r"<!--.*?-->")

for path in sys.argv[1:]:
    fenced = False
    hits = []
    for no, line in enumerate(Path(path).read_text(encoding="utf-8").split("\n"), 1):
        if re.match(r"^\s*(```|~~~)", line):
            fenced = not fenced
            continue
        if fenced:
            continue
        plain = COMMENT.sub("", SPAN.sub("", line))
        for m in TAG.finditer(plain):
            hits.append((no, plain[max(0, m.start() - 25):m.start() + 30]))
    print(f"{path}: {len(hits)}")
    for no, ctx in hits[:8]:
        print(f"   {no}: ...{ctx}...")
