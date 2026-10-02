# pgparser-crosscut-design / review:lexer

> Verbatim rendering of agent `aee25c85682b87ba5` (phase: Review) from workflow run `wf_15eeea19-233`.
> Raw result: [`04-review-lexer.json`](04-review-lexer.json). Review fixes from later agents are NOT applied here.

### defects (5)

#### defects [1]

**severity**: major

**issue**:

§4.5B (and the §9.5 ScanNumber outline) only starts numeric junk when IdentStart(s[e]) holds at the end of a clean part. flex's {integer_junk}, {numeric_junk} and {real_junk} can also pair a shorter {decinteger} prefix with an {identifier} that starts at an underscore inside the last digit group, because '_' is in ident_start and both digits and '$' are in ident_cont. If the clean match is followed by '$', that alternative is longer than the clean rule, so flex raises 'trailing junk', while the spec emits a clean number followed by '$'. The same mistake affects the token stream (a PARAM or a dollar quote may follow) and the first diagnostic. Accept/reject appears unchanged, because ICONST/FCONST followed by '$', a PARAM or an SCONST is never valid in gram.y.

**counterexample**:

SELECT 1_0$
- PG: ERROR 42601 «trailing junk after numeric literal at or near "1_0$"» pos 8 (decinteger '1' + identifier '_0$' = 4 chars > decinteger '1_0' = 3).
- Spec: ICONST⟦1_0⟧=10, OTHER⟦$⟧, then «syntax error at or near "$"» pos 11.
Same divergence for these inputs (spec result → PG result):
- `.5_0$`: FCONST + `$` → junk ".5_0$"
- `1e+1_0$`, `1.5e-5_0$`: FCONST + `$` → junk
- `1_0$1`: ICONST + PARAM $1 → junk "1_0$1"
- `1_0$$x$$`: ICONST + SCONST → junk "1_0$$x$$"
Controls where spec and PG agree:
- `12$`, `1_0.$`, `1_0e+5$`: number then `$`
- `0x1_2$`, `1_0e5$`: junk

**fix**:

Record the start of the last digit group of the clean match:
- Integer: the integer digits.
- Numeric: the fraction digits (empty after `1.`).
- Real: the exponent digits.

Just before `done`, add: `if s[clean]=='$' && lastGroup contains '_' then junk = max(junk, IdentRunEnd(clean))`.

IdentRunEnd already spans `$`. Prefixed literals are unaffected, because Ljunk = IdentRunEnd(p+1) already includes `$`. $n is unaffected, because params never contain `_`.

I checked this by fuzzing 60k random strings (digits, `_`, `.`, `e`, `E`, `+`, `-`, `x`, `o`, `b`, `$`, letters, é and op chars) against a longest-match model of the scan.l INITIAL rules:
- Without the fix, the only mismatches are this class.
- With the fix, there are 0 mismatches.

#### defects [2]

**severity**: minor

**issue**:

The keyword count is wrong. REL_19_STABLE and master src/include/parser/kwlist.h both have 499 PG_KEYWORD entries (abort … zone), not 500. The figure 500 appears in §0, §2, the risks, the planChanges ('500-entry drift test') and the base plan.

**counterexample**:

`git show origin/REL_19_STABLE:src/include/parser/kwlist.h | grep -c '^PG_KEYWORD('` returns 499, and so does a unique-name count. A drift test that hard-codes 500 fails on its first run.

**fix**:

Use 499 everywhere. Have the drift test derive the expected count and the table from kwlist.h instead of a constant. Min/max lengths 2..17 are correct.

#### defects [3]

**severity**: minor

**issue**:

§5.1's general rule says that an error in a later rule of a multi-rule token prints from the token start through the current match. That is wrong for the xeunicode/xeu rules. They call SET_YYLLOC() on the escape, or on the offending byte, before yyerror, so the text starts there. The catalogue rows L-08, L-09 and L-11 are right, but an implementation that follows the stated rule prints the wrong text.

**counterexample**:

- `SELECT E'ab\uDC00'`: PG prints «invalid Unicode surrogate pair at or near "\uDC00"» pos 12. The §5.1 rule would give "E'ab\uDC00".
- `SELECT E'ab\uD800x'`: PG prints at or near "x".

**fix**:

Restate the rule: the text runs from *yylloc to the end of the current match. *yylloc is the token start, except for xeunicode, <xeu>{xeunicode}, <xeu>. / \n / <<EOF>> and xeunicodefail, which re-point it at the escape or byte. L-12 is the exception the other way: its yylloc is the token start, and it prints no text.

#### defects [4]

**severity**: minor

**issue**:

§1.1 says a non-ASCII character's value matters 'only in two places' (UTF-8 byte lengths and the L-09 text). It also determines:
- the byte list of the E'' validation error L-13, because raw source bytes are part of the literal;
- the byte list of F-06;
- keyword candidacy.

An implementer who reads §1.1 literally could skip UTF-8 materialization of raw text inside E'' literals.

**counterexample**:

`SELECT E'\xC3é'`: the literal is C3 C3 A9, so PG reports 22021 «invalid byte sequence for encoding "UTF8": 0xc3 0xc3». The second byte comes from the source é.

**fix**:

Reword §1.1 to list every byte-sensitive use:
- NAMEDATALEN
- the UESCAPE strlen
- str_udeescape offsets and F-06 bytes
- E'' validation input and the L-13 byte list
- the L-09 lead byte
- keyword rejection of non-ASCII

#### defects [5]

**severity**: minor

**issue**:

The §9.1 TokenData is declared with plain enums (`SyntaxKind Kind, ContextualKind; TokenFlags Flags; int Start, Length; // 16 bytes`). With default int-backed enums the struct is 20 bytes. Only the planChanges say `ushort Kind`.

**counterexample**: `enum SyntaxKind {…}` defaults to an int base, so Unsafe.SizeOf<TokenData>() == 20.

**fix**: Declare `enum SyntaxKind : ushort` and `[Flags] enum TokenFlags : uint` in §9.1, and add a SizeOf == 16 unit test.


### wrongTestVectors (0)


### missing (10)

- Vectors for the numeric-junk defect:
  - `SELECT 1_0$` → L-18 "1_0$" pos 8
  - `SELECT .5_0$` → L-18 ".5_0$" pos 8
  - `SELECT 1e+1_0$` → L-18 "1e+1_0$" pos 8
  - `SELECT 1_0$1` → L-18 "1_0$1" pos 8
  - `SELECT 1_0$$x$$` → L-18 "1_0$$x$$" pos 8
  - Controls: `SELECT 1_0.$` and `SELECT 1_0e+5$` → number then «syntax error at or near "$"»
- A vector that pins validation order: `SELECT E'\xff'⟨LF⟩'abc` gives L-04 «unterminated quoted string at or near "E'\xff'⟨LF⟩'abc"» pos 8, not L-13. pg_verifymbstr runs only when xqs fails to continue.
- Segment-joining contrast:
  - `SELECT U&'\D800'⟨LF⟩'\DC00'` → valid SCONST U+10000. str_udeescape runs on the joined literal.
  - `SELECT E'\uD800'⟨LF⟩'\uDC00'` → L-09 at or near "'" pos 16.
- Comment edge cases:
  - `SELECT /*/*/ 1` → L-01 at or near "/*/*/ 1" pos 8. yyless(2) re-exposes `/*` inside the comment, so depth 1 remains.
  - `SELECT /* -- */ 1` → ICONST. `--` is inert inside xc.
- Other literal edge cases:
  - `SELECT 0x_1F` → ICONST 31. hexinteger allows `_` right after the prefix, and pg_strtoint32_safe accepts it.
  - `SELECT E'\400'` → 22021 0x00. Octal escapes overflow to NUL.
  - `SELECT $1_0` → L-16 "$1_0".
- Escape and UESCAPE edge cases:
  - `SELECT E'\uD800😀'` → L-09 pos 16. The text is the lone lead byte 0xF0, rendered as U+FFFD.
  - `SELECT U&'x' UESCAPE ''` → F-02 at or near "''" pos 22.
- NOTICE policy. PG emits N-01/N-02 only for tokens it actually lexes before the first error, and before that error. The eager lexer also produces NOTICEs past the error. Give Info diagnostics the same (RaiseIndex, Phase, Seq) key, and suppress or flag those whose key is greater than the first error's key.
- Read horizon for the virtual MODE_* token in non-default RawParseModes. base_yylex returns it from the preset lookahead without any core_yylex call, so its horizon is −1 and the first core token is index 0. §8.2 defines horizon only for core-indexed tokens.
- Lone-surrogate rationale (§1.4). Encoding.UTF8 replaces lone surrogates, but strict UTF8Encoding instances (throwOnInvalidBytes) throw, so lone surrogates may never reach a server at all. Document U+FFFD as a library choice, not client behaviour.
- §10.2 reference-model guidance. The model must be a literal translation of the scan.l regexes, picked by longest match then rule order, not a hand-derived procedure. The fuzz alphabet must put `_` and `$` next to digits; the defect above is invisible otherwise.

### planChanges (8)

- §4.5B/§9.5: add the last-digit-group rule `if s[clean]=='$' && lastGroup has '_' then junk = max(junk, IdentRunEnd(clean))`, and add the vectors listed under missing. The M1 vector count becomes 168 plus the new ones.
- Replace 500 with 499 in §0, §2, the risks, the planChanges and the base plan. Generate the keyword drift-test expectations from kwlist.h instead of a constant.
- §5.1: restate the at-or-near rule as 'from *yylloc to the end of the current match'. Name the rules that re-point yylloc: xeunicode, <xeu>*, xeunicodefail.
- §1.1: list every byte-sensitive use, including E'' validation of raw source bytes and the F-06 byte list.
- §8: define horizon(MODE_*) = −1, and give NOTICEs the ordering key so that NOTICEs PostgreSQL would never reach are not reported.
- §9.1: declare `enum SyntaxKind : ushort` and `TokenFlags : uint`, and add a SizeOf(TokenData) == 16 test.
- M1 reference model: translate the scan.l patterns literally into a longest-match/first-rule engine. A 60k + 120k random-string run of this kind found only the numeric-junk divergence. Keep differential fuzzing of lex_file with `_`/`$`/digit-heavy alphabets, plus escape (xe/xeu) and U&/UESCAPE generators; those two areas were checked by reading only.
- Oracle environment: the first planChange is correct. WSL Ubuntu-26.04 has /usr/bin/pkg-config 2.5.1, readline 8.3, icu-uc/icu-i18n 78.2 and zlib 1.3.1, so a plain ./configure works. WSL has no PostgreSQL install, so the REL_19 oracle must be built. Do not use the running postgis:14 Docker container: it belongs to an unrelated project and is the wrong version (no numeric underscores, no PG19 pg_mbstrlen_with_len change).

### verdict

The spec is close to exact: all 168 vectors (including the derived E46, E81, E93 and E107) agree with REL_19 scan.l, parser.c, scansup.c, mbutils.c, wchar.c and elog.c. The fuzzed procedures (operators, comments, string continuation, dollar quotes, numbers) match a longest-match model of scan.l except for one real divergence: number junk created by an underscore inside the last digit group followed by '$'. The keyword count should be 499, not 500, and there are minor wording and NOTICE/MODE-token gaps. With those fixes it is ready for oracle sign-off.
