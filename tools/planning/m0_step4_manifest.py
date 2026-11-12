#!/usr/bin/env python3
"""Write the initial core kind manifest, src/Pg.Syntax/Syntax/SyntaxKinds.manifest (M0 step 4).

One-off: the manifest is append-only from then on and is edited by hand (new kinds get new numbers). This script
refuses to overwrite an existing manifest. Token and trivia kinds follow docs/design/lexer.md §2; the keywords come
from vendor/postgresql/kwlist.h in its order, numbered from 1000.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "src" / "Pg.Syntax" / "Syntax" / "SyntaxKinds.manifest"

TOKENS = [
    ("# Tokens with a value (the gram.y terminal is in parentheses).", None, None),
    (1, "EndOfFileToken", "The end of the text."),
    (2, "IdentifierToken", "An identifier, plain or quoted (IDENT)."),
    (3, "UnicodeIdentifierToken", 'A U&"..." identifier (UIDENT). The parser sees IdentifierToken.'),
    (4, "IntegerLiteralToken", "An integer literal that fits in 32 bits (ICONST)."),
    (5, "NumericLiteralToken", "Any other numeric literal (FCONST)."),
    (6, "StringLiteralToken", "A string literal: '...', E'...' or dollar-quoted (SCONST)."),
    (7, "UnicodeStringLiteralToken", "A U&'...' string literal (USCONST). The parser sees StringLiteralToken."),
    (8, "BitStringLiteralToken", "A B'...' literal (BCONST)."),
    (9, "HexStringLiteralToken", "An X'...' literal (XCONST)."),
    (10, "OperatorToken", "An operator that is not one of the fixed tokens (Op)."),
    (11, "ParameterToken", "A $n parameter (PARAM)."),
    ("# Fixed multi-character tokens.", None, None),
    (20, "ColonColonToken", "The :: token (TYPECAST)."),
    (21, "DotDotToken", "The .. token (DOT_DOT)."),
    (22, "ColonEqualsToken", "The := token (COLON_EQUALS)."),
    (23, "EqualsGreaterToken", "The => token (EQUALS_GREATER)."),
    (24, "LessEqualsToken", "The <= token (LESS_EQUALS)."),
    (25, "GreaterEqualsToken", "The >= token (GREATER_EQUALS)."),
    (26, "NotEqualsToken", "The <> or != token (NOT_EQUALS)."),
    ("# Single-character tokens.", None, None),
    (40, "CommaToken", "The , token."),
    (41, "OpenParenToken", "The ( token."),
    (42, "CloseParenToken", "The ) token."),
    (43, "OpenBracketToken", "The [ token."),
    (44, "CloseBracketToken", "The ] token."),
    (45, "DotToken", "The . token."),
    (46, "SemicolonToken", "The ; token."),
    (47, "ColonToken", "The : token."),
    (48, "PlusToken", "The + token."),
    (49, "MinusToken", "The - token."),
    (50, "AsteriskToken", "The * token."),
    (51, "SlashToken", "The / token."),
    (52, "PercentToken", "The % token."),
    (53, "CaretToken", "The ^ token."),
    (54, "LessThanToken", "The < token."),
    (55, "GreaterThanToken", "The > token."),
    (56, "EqualsToken", "The = token."),
    (60, "OtherCharacterToken", "A character that starts no token. gram.y has no such terminal, so it is always a syntax error."),
    ("# Trivia.", None, None),
    (500, "WhitespaceTrivia", "Whitespace other than line breaks."),
    (501, "EndOfLineTrivia", "A line break: CR LF, LF or CR."),
    (502, "SingleLineCommentTrivia", "A -- comment."),
    (503, "MultiLineCommentTrivia", "A /* */ comment, possibly nested or unterminated."),
    (504, "NulTailTrivia", "The text from the first U+0000 on, which PostgreSQL never sees."),
    (505, "UescapeClauseTrivia", "The UESCAPE 'c' clause after a U& identifier or string."),
    (506, "SkippedTokensTrivia", "Tokens skipped by error recovery."),
]


def pascal(text: str) -> str:
    return "".join(part.capitalize() for part in text.split("_"))


def main() -> int:
    if OUT.exists():
        sys.exit(f"{OUT} exists. The manifest is append-only: edit it by hand.")
    kwlist = (ROOT / "vendor" / "postgresql" / "kwlist.h").read_text(encoding="utf-8")
    keywords = re.findall(r'^PG_KEYWORD\("([a-z0-9_]+)"', kwlist, re.M)
    lines = [
        "# The kinds of PostgreSQL SQL tokens, trivia and nodes (docs/design/lexer.md §2, docs/design/syntax-tree.md §2.3).",
        "#",
        "# Append-only once released: never renumber, reuse or delete an entry, because enum constants are compiled",
        "# into the assemblies that use them. SyntaxKinds.Shipped.txt records the released kinds; until the first",
        "# release this file may still be rearranged.",
        "#",
        "# <number> <Name> [description]",
        "# Ranges: None = 0; tokens and trivia 1-999; keywords 1000-2999; nodes 3000 and above.",
        "",
        "0 None",
        "",
    ]
    for number, name, description in TOKENS:
        lines.append(number if name is None else f"{number} {name} {description}")
    lines += ["", f"# Keywords: the {len(keywords)} entries of vendor/postgresql/kwlist.h. A keyword added by a later",
              "# PostgreSQL release gets the next free number; the numbers do not follow kwlist.h's order.", ""]
    lines += [f"{1000 + i} {pascal(text)}Keyword" for i, text in enumerate(keywords)]
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(f"wrote {OUT.relative_to(ROOT).as_posix()}: {len(keywords)} keywords")
    return 0


if __name__ == "__main__":
    sys.exit(main())
