#!/usr/bin/env python3
"""Keep the code listings of the design docs equal to the files they show.

A listing is marked in the Markdown source by a comment line directly before its fence:

    <!-- listing: tools/oracle/build.sh -->
    ```bash
    ...the file, byte for byte...
    ```

Usage (from anywhere):
    python tools/planning/sync_listings.py check     fail if a listing differs from its file (the default)
    python tools/planning/sync_listings.py update    rewrite the listings from the files (the files win)
    python tools/planning/sync_listings.py extract   write the files that do not exist yet from their listings
"""
import re
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
DOCS = [REPO / "docs" / "design" / "oracle.md"]
MARKER = re.compile(r"^<!-- listing: (\S+) -->$")


def read(path: Path) -> str:
    return path.read_bytes().decode("utf-8")


def write(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(text.encode("utf-8"))


def listings(lines):
    """Yields (file name, index of the first content line, index of the closing fence)."""
    i = 0
    while i < len(lines):
        match = MARKER.match(lines[i])
        if match:
            if i + 1 >= len(lines) or not lines[i + 1].startswith("```"):
                raise SystemExit(f"line {i + 1}: no fence follows the listing marker for {match.group(1)}")
            end = i + 2
            while end < len(lines) and lines[end] != "```":
                end += 1
            if end == len(lines):
                raise SystemExit(f"line {i + 2}: the listing of {match.group(1)} is not closed")
            yield match.group(1), i + 2, end
            i = end
        i += 1


def main() -> int:
    mode = sys.argv[1] if len(sys.argv) > 1 else "check"
    if mode not in ("check", "update", "extract"):
        raise SystemExit(__doc__)
    problems = 0
    total = 0
    for doc in DOCS:
        lines = read(doc).split("\n")
        out = []
        copied = 0
        for name, start, end in listings(lines):
            total += 1
            target = REPO / name
            shown = "\n".join(lines[start:end]) + "\n"
            if mode == "extract":
                if not target.exists():
                    write(target, shown)
                    print(f"wrote {name}")
                continue
            if not target.exists():
                print(f"{doc.name}: {name} does not exist")
                problems += 1
                continue
            actual = read(target)
            if "\r" in actual:
                print(f"{name} has CR line endings")
                problems += 1
            if any(line == "```" for line in actual.split("\n")):
                raise SystemExit(f"{name} contains a fence line and cannot be shown as a listing")
            if actual == shown:
                continue
            if mode == "check":
                print(f"{doc.name}: the listing of {name} differs from the file")
                problems += 1
            else:
                out.extend(lines[copied:start])
                out.extend(actual.rstrip("\n").split("\n"))
                copied = end
                print(f"{doc.name}: updated the listing of {name}")
        if mode == "update" and copied:
            out.extend(lines[copied:])
            write(doc, "\n".join(out))
    if mode == "check":
        print(f"{total} listings, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
