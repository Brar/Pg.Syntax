"""Fuzz the corrected lexer.md §4.5 procedure against a literal longest-match model of the scan.l INITIAL rules
that can start at a digit or a '.'. Outcome = (class, length).

Written by the lexer agent in M0 step 2 to verify the numeric-junk fix (review LR-D1): 302,676 unique random
strings, 0 mismatches; the uncorrected procedure fails at once (e.g. on `7_0$_b_`). A seed for M1's
reference-model fuzzing (lexer.md §10.2). Run: python tools/planning/m0_step2/fuzz_numbers.py
"""
import random
import re

D = r"[0-9]"
DECINT = rf"{D}(?:_?{D})*"
NUMERIC = rf"(?:{DECINT}\.(?:{DECINT})?|\.{DECINT})"
IDENT_START = r"[A-Za-z_\u0080-￿]"
IDENT_CONT = r"[A-Za-z_0-9$\u0080-￿]"
IDENT = rf"{IDENT_START}{IDENT_CONT}*"
REAL = rf"(?:{DECINT}|{NUMERIC})[Ee][-+]?{DECINT}"

# (name, pattern) in scan.l rule order (only rules that can start at a digit or '.')
RULES = [
    ("dot_dot", r"\.\."),
    ("self", r"\."),
    ("decinteger", DECINT),
    ("hexinteger", r"0[xX](?:_?[0-9A-Fa-f])+"),
    ("octinteger", r"0[oO](?:_?[0-7])+"),
    ("bininteger", r"0[bB](?:_?[01])+"),
    ("hexfail", r"0[xX]_?"),
    ("octfail", r"0[oO]_?"),
    ("binfail", r"0[bB]_?"),
    ("numeric", NUMERIC),
    ("numericfail", rf"{DECINT}\.\."),
    ("real", REAL),
    ("realfail", rf"(?:{DECINT}|{NUMERIC})[Ee][-+]"),
    ("integer_junk", rf"{DECINT}{IDENT}"),
    ("numeric_junk", rf"{NUMERIC}{IDENT}"),
    ("real_junk", rf"{REAL}{IDENT}"),
]
COMPILED = [(n, re.compile(p)) for n, p in RULES]


def model(s: str):
    best = None
    for name, rx in COMPILED:
        for end in range(len(s), 0, -1):
            if rx.fullmatch(s, 0, end):
                if best is None or end > best[1]:
                    best = (name, end)
                break
    name, n = best
    if name in ("decinteger", "hexinteger", "octinteger", "bininteger"):
        return ("int", n)
    if name == "numericfail":
        return ("int", n - 2)
    if name in ("numeric", "real"):
        return ("float", n)
    if name in ("hexfail", "octfail", "binfail"):
        return ("L17", n)
    if name in ("realfail", "integer_junk", "numeric_junk", "real_junk"):
        return ("L18", n)
    return (name, n)


def at(s, i):
    return s[i] if 0 <= i < len(s) else "\0"


def is_digit(c):
    return "0" <= c <= "9"


def ident_start(c):
    return c.isascii() and (c.isalpha() or c == "_") or ord(c) >= 0x80


def ident_run_end(s, i):
    while i < len(s) and (s[i].isascii() and (s[i].isalnum() or s[i] in "_$") or ord(s[i]) >= 0x80):
        i += 1
    return i


def dec_int_end(s, i):
    assert is_digit(at(s, i))
    i += 1
    while True:
        if is_digit(at(s, i)):
            i += 1
        elif at(s, i) == "_" and is_digit(at(s, i + 1)):
            i += 2
        else:
            return i


def procedure(s: str):
    p = 0
    c = at(s, 0)
    if c == ".":
        if at(s, 1) == ".":
            return ("dot_dot", 2)
        if not is_digit(at(s, 1)):
            return ("self", 1)
        return decimal(s, p, leading_dot=True)
    if c == "0" and at(s, 1) in "xXoObB":
        radix = at(s, 1).lower()
        dig = {"x": "0123456789abcdefABCDEF", "o": "01234567", "b": "01"}[radix]
        # Lint: end of 0x(_?d)+
        i, lint = 2, None
        while True:
            if at(s, i) in dig and at(s, i) != "\0":
                i += 1; lint = i
            elif at(s, i) == "_" and at(s, i + 1) in dig and at(s, i + 1) != "\0":
                i += 2; lint = i
            else:
                break
        lfail = 3 if at(s, 2) == "_" else 2
        ljunk = ident_run_end(s, 1)
        if lint is not None and lint == ljunk:
            return ("int", lint)
        if lint is None and lfail == ljunk:
            return ("L17", lfail)
        return ("L18", ljunk)
    return decimal(s, p, leading_dot=False)


def decimal(s, p, leading_dot):
    NONE = -1
    if leading_dot:
        e1 = p
    else:
        e1 = dec_int_end(s, p)
    clean, kind, group = e1, "int", p
    junk = ident_run_end(s, e1) if ident_start(at(s, e1)) else NONE
    if at(s, e1) == ".":
        if at(s, e1 + 1) == ".":
            return ("int", e1 - p)
        e2 = dec_int_end(s, e1 + 1) if is_digit(at(s, e1 + 1)) else e1 + 1
        clean, kind, group = e2, "float", e1 + 1
        junk = ident_run_end(s, e2) if ident_start(at(s, e2)) else NONE
    goto_done = False
    if at(s, clean) in "eE" and at(s, clean) != "\0":
        k = clean + 1
        if at(s, k) in "+-" and at(s, k) != "\0":
            if not is_digit(at(s, k + 1)):
                return ("L18", k + 1 - p)
            k += 1
        elif not is_digit(at(s, k)):
            goto_done = True
        if not goto_done:
            e3 = dec_int_end(s, k)
            clean, kind, group = e3, "float", k
            if ident_start(at(s, e3)):
                junk = max(junk, ident_run_end(s, e3))
    # done:
    if at(s, clean) == "$" and "_" in s[group:clean]:
        junk = max(junk, ident_run_end(s, clean))
    if junk > clean:
        return ("L18", junk - p)
    return (kind, clean - p)


def procedure_without_fix(s):
    global decimal
    return None


ALPHA = "0119__..eE+-xob$$aé"
random.seed(12345)
n_bad = 0
n = 0
cases = set()
for _ in range(400000):
    L = random.randint(1, 10)
    first = random.choice("0123456789.")
    s = first + "".join(random.choice(ALPHA) for _ in range(L))
    if s in cases:
        continue
    cases.add(s)
    n += 1
    m, q = model(s), procedure(s)
    if m != q:
        n_bad += 1
        if n_bad <= 20:
            print("MISMATCH", repr(s), "model", m, "procedure", q)
print("cases", n, "mismatches", n_bad)
for s in ["1_0$", ".5_0$", "1e+1_0$", "1.5e-5_0$", "1_0$1", "1_0$$x$$", "1_0.$", "1_0e+5$", "12$", "0x1_2$", "1_0e5$",
          "0x_1F", "1_000_.5", "0.0e+a", "1..10", "1...2", "1.2.3", "1e", "1_", "1__0", "1_000._5", "1.5e", "1e5x",
          "1é", "123$", "0x1e+5", "0x1.5", "0b2", "0x_", "0x__1", "0x0o", "1e+"]:
    print(f"{s!r:14} model={model(s)} procedure={procedure(s)}")
