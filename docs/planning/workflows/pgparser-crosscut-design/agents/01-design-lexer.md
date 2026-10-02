# pgparser-crosscut-design / design:lexer

> Verbatim rendering of agent `a39d866d2261929e1` (phase: Design) from workflow run `wf_15eeea19-233`.
> Raw result: [`01-design-lexer.json`](01-design-lexer.json). Review fixes from later agents are NOT applied here.

### title

Exact C# lexer specification for PostgreSQL 19 (scan.l + base_yylex + scansup/kwlookup): token kinds, flex-equivalent dispatch, error catalogue with positions, value decoding, UESCAPE, first-diagnostic ordering, implementation outline and 168 vectors

### design

# PostgreSQL 19 lexer specification for the C# parser

**Normative sources.** All of these are from REL_19_STABLE and are byte-identical on master:
- `src/backend/parser/scan.l`
- `src/backend/parser/parser.c`: `base_yylex`, `check_uescapechar`, `str_udeescape`
- `src/backend/parser/scansup.c`
- `src/include/parser/kwlist.h` (500 keywords, 2..17 chars)
- `src/common/keywords.c`, `src/common/kwlookup.c`

**Supporting sources:**
- `utils/adt/numutils.c`: `pg_strtoint32_safe`
- `utils/mb/mbutils.c`: `pg_mbstrlen_with_len`, `pg_mblen_with_len`, `pg_verify_mbstr`, `report_invalid_encoding`
- `common/wchar.c`: the UTF-8 verifier
- `utils/error/elog.c`: error reporting
- `gram.y`: `base_yyerror`, token declarations

The regress outputs `strings.out`, `numerology.out` and `create_am.out` confirm the vectors marked "regress". Vectors marked "derived" follow from reading the code. Run them through the WSL oracle before M1 is signed off.

## 0. Fixed assumptions

| Setting | Assumed | Effect on the lexer |
|---|---|---|
| server/client encoding | UTF8/UTF8 | Identifier downcasing is ASCII-only. `pg_unicode_to_server` cannot fail. `backslash_quote=safe_encoding` allows `\'`. |
| standard_conforming_strings | on | PG19's check hook rejects `off` with "non-standard string literals are not supported". `'…'` never interprets backslashes. `escape_string_warning` no longer exists. |
| backslash_quote | safe_encoding (exposed as an option) | Only `Off` makes `E'\''` an error. |
| NAMEDATALEN | 64 | Identifiers of 64 bytes or more are truncated to at most 63 bytes, with a NOTICE. Operators of 64 chars or more are an error. |
| lc_messages | C | English, untranslated messages. |

**Flex semantics used throughout:**
- The longest match wins.
- On equal length, the rule that appears first in scan.l wins.
- Start conditions are exclusive.
- `yyless(n)` keeps the first n chars and gives the rest back to the input.
- `.` matches any byte except `\n`; negated classes do include `\n`.
- scan.l is "no backup", so every procedure below is a forward scan with bounded lookahead.

## 1. Input model (UTF-16 vs PostgreSQL bytes)

### 1.1 Characters
PostgreSQL lexes UTF-8 bytes. Every byte `\200`–`\377` is in `ident_start`, `ident_cont`, `dolq_start` and `dolq_cont`, and in every negated class.
- **Every UTF-16 code unit at or above U+0080 is an identifier character.** That includes NBSP U+00A0, BOM U+FEFF, U+2028, U+3000 and both surrogate halves.
- No non-ASCII character is whitespace, punctuation or an operator.
- A non-ASCII character's value matters only in two places:
  - UTF-8 byte lengths: NAMEDATALEN, the UESCAPE `strlen`, and `str_udeescape` positions.
  - The error text of L-09.

### 1.2 Error positions
`scanner_errposition(loc)` is `pg_mbstrlen_with_len(scanbuf, loc) + 1`, the 1-based code-point index of byte offset `loc`.
- In C#: `pos = (#code points in text[0..i)) + 1` for UTF-16 index `i`. A surrogate pair counts once, and a lone surrogate counts once.
- End of input gives `pos = (#code points of the visible text) + 1`.
- `pos —` means PostgreSQL reports no position (cursorpos 0).

**A position inside a character (PostgreSQL 19).** If `loc` falls strictly inside a multi-byte character:
- The client receives SQLSTATE 22021, `invalid byte sequence for encoding "UTF8": 0x..`, listing the first `loc - charStartByte` bytes of that character, with **no position**.

Only `str_udeescape` computes such locations (§7.4).

### 1.3 U+0000
`raw_parser(const char*)` stops at the first NUL. No client can deliver a NUL anyway, and the oracle passes C strings.

**Decision:** the PostgreSQL-visible text is `input[..firstNul]`.
- The lexer scans only that prefix and places EOF at `firstNul`.
- The rest of the input becomes `NulTailTrivia` on the EOF token, plus a library warning. It is not an error, so accept/reject is the same as raw_parser.
- `'\0'` also serves as the end sentinel of `At(i)`.

### 1.4 Lone surrogates
A .NET encoder sends U+FFFD for a lone surrogate. So treat a lone surrogate as U+FFFD in byte lengths (3), values and message text, and add one library warning. Lexing decisions are unchanged: it is still at or above U+0080.

## 2. Token kinds (core_yylex output; the parser sees them after the filter in §7)

| gram.y | C# `SyntaxKind` | Source rule | Value (lazy) |
|---|---|---|---|
| `IDENT` | `IdentifierToken` (flag `Quoted` for `"…"`) | non-keyword `{identifier}`, `{xufailed}` (text `u`/`U`), `xd` | normalized string (§6.1) |
| `UIDENT` | `UnicodeIdentifierToken`; ContextualKind `IdentifierToken` | `xui` | de-escaped, then truncated (§7.4) |
| `ICONST` | `IntegerLiteralToken` | dec/hex/oct/bin with value at most 2^31-1; also the prefix kept by `{numericfail}` | `int` |
| `FCONST` | `NumericLiteralToken` | `{numeric}`, `{real}`, overflowed integers | source text verbatim |
| `SCONST` | `StringLiteralToken` (flags `EscapeString`, `DollarQuoted`) | `xq`, `xe`, `xdolq` | §6.4 |
| `USCONST` | `UnicodeStringLiteralToken`; ContextualKind `StringLiteralToken` | `xus` | §7.4 |
| `BCONST` / `XCONST` | `BitStringLiteralToken` / `HexStringLiteralToken` | `xb` / `xh` | `"b"`/`"x"` + raw content (not validated) |
| `Op` | `OperatorToken` | `{operator}` | text |
| `PARAM` | `ParameterToken` | `{param}` | `int` |
| `TYPECAST` `DOT_DOT` `COLON_EQUALS` `EQUALS_GREATER` `LESS_EQUALS` `GREATER_EQUALS` `NOT_EQUALS` | `ColonColonToken` `DotDotToken` `ColonEqualsToken` `EqualsGreaterToken` `LessEqualsToken` `GreaterEqualsToken` `NotEqualsToken` (text `<>` or `!=`) | fixed rules and operator trimming | — |
| `, ( ) [ ] . ; : + - * / % ^ < > =` | `CommaToken` … `EqualsToken` | `{self}` or operator trimming | — |
| any other char code | `OtherCharacterToken` | `{other}`, and `{dolqfailed}` (`$`) | — |
| 500 keywords | `AbortKeyword` … `ZoneKeyword` (one contiguous range) | `ScanKeywordLookup`; `{xnstart}` gives `NcharKeyword` with text `N` | canonical lower-case keyword |
| `FORMAT_LA NOT_LA NULLS_LA WITH_LA WITHOUT_LA` | ContextualKind only | the filter | — |
| `MODE_TYPE_NAME`, `MODE_PLPGSQL_EXPR`, `MODE_PLPGSQL_ASSIGN1..3` | virtual (not in the text) | `RawParseMode` | — |
| 0 | `EndOfFileToken` | `<<EOF>>` | — |

`OtherCharacterToken` covers `\ { } $`, U+0001–0008, U+000E–001F and U+007F. gram.y has no such terminal, so Bison treats it as YYUNDEF and reports a syntax error at it.

**Trivia kinds:**
- `WhitespaceTrivia`
- `EndOfLineTrivia`
- `SingleLineCommentTrivia`
- `MultiLineCommentTrivia` (nested, possibly unterminated)
- `NulTailTrivia`
- `UescapeClauseTrivia` (§7.6)
- `SkippedTokensTrivia` (from the parser)

**TokenFlags:** `HasLexError`, `Quoted`, `EscapeString`, `DollarQuoted`, `Continued`, `DoubledQuote`, `NeedsDowncase`, `Truncated`, `Unterminated`, `IntegerOverflow`, `NationalPrefix`, `HasEscapes`, `SawNonAsciiEscape`, `HasUescape`, `UescapeClause`.

## 3. ASCII classes

| Chars | Class |
|---|---|
| space `\t \n \v \f \r` | Space (exactly `{space}`; `\n` and `\r` are newlines) |
| `A–Z a–z _` | Ident. `b B e E n N u U x X` are Prefix letters: identifiers unless followed by `'` (or by `&` for u/U). |
| `0–9` | Digit |
| `.` `$` `'` `"` `:` | Dot, Dollar, Quote, DoubleQuote, Colon (`:` is NOT an op char) |
| `-` `/` | Minus, Slash: a comment start, otherwise an op char |
| `+ * % ^ < = >` | OpSelf (op_chars that are also self chars) |
| `~ ! @ # & \| ` ? ` | OpOnly (op_chars that are not self chars) |
| `, ( ) [ ] ;` | Punct |
| `\ { }`, U+0001–0008, U+000E–001F, U+007F | Other |
| at or above U+0080 | Ident |

The operator sets:
- op_chars: `~!@#^&|`?+-*/%<>=`
- self: `,()[].;:+-*/%^<>=`
- "non-SQL operator chars" (they block trailing-sign stripping): `~ ! @ # ^ & | ` ? %`

## 4. Dispatch and decision procedures

### 4.0 Dispatch table (token start only; `ab'x'` is IDENT `ab` followed by a string)

| First char | Procedure | Competing scan.l rules and how they resolve |
|---|---|---|
| Space | §4.1 | `{whitespace}` |
| `-` | `--`: §4.1, otherwise §4.3 | `{comment}` is at least as long as `{operator}` and comes first |
| `/` | `/*`: §4.2, otherwise §4.3 | `{xcstart}` = `/\*{op_chars}*` ties with `{operator}` and comes first |
| OpSelf, OpOnly | §4.3 | `{operator}`, then the five 2-char specials, then `{self}` |
| Punct | one-char token | `{self}` |
| `:` | `::` TYPECAST; `:=` COLON_EQUALS; otherwise `:` | not an op char, so `:=>` is `:=` `>`, `:::` is `::` `:`, and `::=` is `::` `=` |
| `.` | `..` DOT_DOT (`...` is `..` `.`); a digit next gives §4.5 with a leading dot; otherwise `.` | `{dot_dot}`, `{numeric}`, `{real}`, `{realfail}`, `*_junk`, `{self}` |
| Digit | §4.5 | number rules |
| `$` | §4.6 | `{param}`, `{param_junk}`, `{dolqdelim}`, `{dolqfailed}`, `{other}` |
| `'` | §4.8 plain | `{xqstart}` |
| `"` | §4.10 | `{xdstart}` |
| `b/B` + `'` | §4.8 bit string | `{xbstart}` (2 chars) beats `{identifier}` `b` (1 char) |
| `x/X` + `'` | §4.8 hex string | `{xhstart}` |
| `e/E` + `'` | §4.8 escape string | `{xestart}` |
| `n/N` + `'` | a 1-char `NCHAR` keyword token; the `'` then starts a plain string | `{xnstart}` + `yyless(1)` |
| `u/U` + `&'` / `&"` | §4.8 / §4.10 Unicode forms | `{xusstart}` / `{xuistart}` (3 chars) |
| `u/U` + `&` + anything else | IDENT text `u`/`U` (value `u`); the `&` is rescanned as an operator | `{xufailed}` + `yyless(1)` |
| other letters, `_`, at or above U+0080, prefix letters not followed as above | §4.7 | `{identifier}` |
| Other | `OtherCharacterToken` (1 char) | `{other}` |
| end of input | `EndOfFileToken` | `<<EOF>>` |

### 4.1 Whitespace and `--`
- Skip runs of `[ \t\n\r\f\v]+`.
- `--` starts a comment that ends just before the next `\n` or `\r`, or at the end of input.

### 4.2 `/* */` comments
A comment starts at every `/*`. The `yyless(2)` in `{xcstart}` throws back any op chars after `/*`. Inside, with `depth = 0`:
- `/*` increments depth (advance 2).
- A run `\*+` followed by `/`: if depth is 0 the comment ends after the `/`; otherwise decrement depth.
- A run `\*+` not followed by `/`, a `/` not followed by `*`, and any other text are skipped.
- End of input raises **L-01**:
  - position: the outermost `/*`;
  - at-or-near: from that `/*` to the end of input;
  - raise point: the EOF token, because core_yylex is producing the token that follows the comment.

`/*/` does not close a comment. `/**/` is an empty comment. `*/` outside a comment is an operator.

### 4.3 Operators (`L` = length of the maximal op_chars run at `p`)
1. **Comment cut.** Set `n = L`. If the run contains `/*` or `--` at offset `k ≥ 1`, set `n` to the smallest such `k` (whichever of the two comes first). Offset 0 cannot occur here; §4.1 and §4.2 already handled it.
2. **Sign strip.** Applies if `n > 1`, `run[n-1]` is `+` or `-`, and none of `run[0..n-2]` is a non-SQL operator char. Then strip ALL trailing signs but keep at least one char: `n = max(1, lastNonSign + 1)`.
3. **Classify the first `n` chars:**
   - `n = 1`: `+ - * / % ^ < > =` give the matching self token; `~ ! @ # & | ` ?` give `Op`.
   - `n = 2`: `=>` is EQUALS_GREATER, `>=` is GREATER_EQUALS, `<=` is LESS_EQUALS, `<>` and `!=` are NOT_EQUALS; any other pair is `Op`.
   - `n ≥ 3`: `Op`.
4. **Length check.** `n ≥ 64` raises **L-14** `operator too long`; at-or-near is the n chars; position is `p`.
5. Continue at `p + n`.

This matches flex because:
- If `L ≥ 3`, `{operator}` wins, and its action performs steps 1–3 (the remap only happens when `nchars < yyleng`).
- If `L = 2`, a listed pair wins the tie as an earlier rule.
- If `L = 1`, `{self}` wins the tie as an earlier rule.

So step 3 applies uniformly.

| Input | Tokens |
|---|---|
| `+-` | `+` `-` |
| `=-` | `=` `-` |
| `<>-` | NOT_EQUALS `-` |
| `!=-` | Op `!=-` (contains `!`) |
| `^-`, `%-`, `@-`, `-|-`, `?-` | Op |
| `*-` | `*` `-` |
| `=<-` | Op `=<` `-` |
| `+/*c*/` | `+` then a comment |
| `@--c` | Op `@` then a comment |
| `*/` | Op |

**Linear time.** Use the single-pass algorithm in §9.4, which produces the same tokens as flex's rules.

### 4.5 Numbers
Rule order, which also breaks ties: decinteger < hexinteger < octinteger < bininteger < hexfail < octfail < binfail < numeric < numericfail < real < realfail < integer_junk < numeric_junk < real_junk.

Helpers:
- `DecIntEnd(i)` matches `[0-9](_?[0-9])*`. An `_` is consumed only if a digit follows it.
- `IdentStart(c)` is `[A-Za-z_]` or any char at or above U+0080.
- `IdentRunEnd(i)` is the end of the maximal run of `[A-Za-z0-9_$]` or chars at or above U+0080.

**A. Prefixed: `0` followed by `xXoObB`** (radix r):
- `Lint` is the end of `0x(_?d)+`, or none.
- `Lfail` is `p+3` if `s[p+2]=='_'`, otherwise `p+2`.
- `Ljunk = IdentRunEnd(p+1)`. This is integer_junk: `0` followed by an identifier starting at the letter, and it is always at least as long as the others.

Then:
1. If `Lint` exists and `Lint == Ljunk`: emit an integer token `[p, Lint)`.
2. Otherwise, if there is no `Lint` and `Lfail == Ljunk`: raise **L-17** (`invalid hexadecimal integer`, `invalid octal integer` or `invalid binary integer`) on `[p, Lfail)`.
3. Otherwise: raise **L-18** `trailing junk after numeric literal` on `[p, Ljunk)`.

| Input | Result |
|---|---|
| `0x1e+5` | ICONST `0x1e`=30, `+`, `5` |
| `0x1.5` | `0x1`, `.5` |
| `0b2` | junk |
| `0x_` | invalid hexadecimal integer |
| `0x__1` | junk |
| `0x0o` | junk (regress) |

**B. Decimal: a digit, or `.` followed by a digit** (for a leading dot, skip the integer part):
```
e1 = DecIntEnd(p); clean = e1; kind = Integer
junk = IdentStart(s[e1]) ? IdentRunEnd(e1) : none                    // integer_junk
if s[e1]=='.':
    if s[e1+1]=='.': return Integer[p,e1)                             // numericfail: "1..10" = 1 .. 10
    e2 = IsDigit(s[e1+1]) ? DecIntEnd(e1+1) : e1+1                    // numeric
    clean = e2; kind = Numeric; junk = IdentStart(s[e2]) ? IdentRunEnd(e2) : none   // numeric_junk
if s[clean] in "eE":
    k = clean+1
    if s[k] in "+-":
        if !IsDigit(s[k+1]): return L-18 on [p,k+1)                   // realfail (always longer than the junk "…e")
        k++
    else if !IsDigit(s[k]): goto done                                 // "1e", "1.5e": only junk can match
    e3 = DecIntEnd(k); clean = e3; kind = Real
    if IdentStart(s[e3]): junk = max(junk, IdentRunEnd(e3))           // real_junk
done:
if junk > clean: L-18 on [p,junk)                                    // on equal length the clean rule wins
else: Integer gives ICONST, or FCONST on int32 overflow (§6.2); Numeric and Real give FCONST
```

| Input | Result |
|---|---|
| `1.`, `.5`, `1.e5`, `1_000.` | FCONST |
| `1..` | ICONST `1` then DOT_DOT |
| `1...2` | `1` `..` `.2` |
| `1.2.3` | `1.2` `.3` |
| `1e` | junk |
| `1_`, `100_`, `1__0` | junk |
| `1_000_.5` | junk `1_000_` (regress) |
| `1_000._5` | junk |
| `1.5e`, `1e5x`, `1é` | junk |
| `0.0e+a` | junk `0.0e+` (regress) |
| `123$` | ICONST then `$` |
| `_1_000.5` | IDENT `_1_000` then FCONST `.5` (regress) |

### 4.6 `$`
```
c1 = s[p+1]
if IsDigit(c1):                                     // params never take underscores
    e = end of [0-9]+
    if IdentStart(s[e]): L-16 "trailing junk after parameter" on [p, IdentRunEnd(e))     // $1a  $0_1  $1e5  $1a$
    else PARAM [p,e) via pg_strtoint32_safe; value > 2147483647 gives L-15 "parameter number too large"
elif c1=='$' or DolqStart(c1):                       // DolqStart = [A-Za-z_] or ≥U+0080; DolqCont adds [0-9]; neither has '$'
    t = (c1=='$') ? p+1 : end of the DolqCont run from p+2
    if s[t]=='$': dollar quote with opener s[p..t]  (§4.6.1)
    else: OtherCharacterToken '$' (length 1); the tag is rescanned, normally as an identifier   // {dolqfailed}
else: OtherCharacterToken '$'                         // {other}
```

#### 4.6.1 Dollar-quoted body
The body ends at the **first** occurrence of the opener. Find it with a linear scan that mirrors flex:
1. Jump to the next `$`.
2. Build the `{dolqdelim}` candidate there: `$`, then an optional DolqStart followed by DolqCont*, then `$`.
3. If the candidate equals the opener (check the length, then compare ordinally), the body ends.
4. If the candidate is a different delimiter, continue **at its closing `$`**. This is `yyless(yyleng-1)`: `$a$x$b$y$a$` gives the value `x$b$y`.
5. Otherwise continue after the text you just consumed.

The content is never processed. End of input raises **L-05**, at the opener, with the opener-to-end text. Inside identifiers, `$` is an ordinary character, so `a$$b` and `SELECT$1` are identifiers.

### 4.7 Identifiers and keywords
1. Scan to `IdentRunEnd(p)`.
2. **Keyword lookup.** Only 2..17-char words that are entirely ASCII are candidates. Fold `A`–`Z` and nothing else; any char at or above U+0080 means "not a keyword". Never use culture-aware or `OrdinalIgnoreCase` folding: `lımıt` must not match `LIMIT`.
3. A keyword gives its keyword kind.
4. Otherwise emit IDENT (value per §6.1). If its UTF-8 length is 64 bytes or more, also emit N-01.

### 4.8 Quoted strings
The kind of the FIRST segment governs every continuation segment.

| Kind | Opener | `''` | Backslash | Unterminated error |
|---|---|---|---|---|
| plain (xq) | `'` | becomes `'` | literal | L-04 `unterminated quoted string` |
| escape (xe) | `E'` / `e'` | becomes `'` | escapes (§4.9) | L-04 |
| Unicode (xus) | `U&'` / `u&'` | becomes `'` | literal (decoded in §7.4) | L-04 |
| bit (xb) | `B'` / `b'` | **ends the segment** | literal | L-02 `unterminated bit string literal` |
| hex (xh) | `X'` / `x'` | ends the segment | literal | L-03 `unterminated hexadecimal string literal` |

The unterminated errors report the token start as the position, and the at-or-near text runs from the token start to the end of input (it may span segments and newlines).

**Continuation (`xqs`).** After a closing quote at `q`, the string continues only if the text matches `{whitespace_with_newline}{quote}`:
```
k = q+1
phase 1: repeat { [ \t\f\v] → k++ | "--" → k = next \n/\r (none: no continuation) }
require s[k] in {\n,\r}; k++
phase 2: repeat { [ \t\n\r\f\v] → k++ | "--" → k = next \n/\r + 1 (none: stop) }
continue iff s[k]=='\'' → the next segment starts at k+1; the gap adds nothing to the value
```

- One token: `'a'⟨LF⟩'b'`, `'a' -- c⟨LF⟩'b'`, `'a'⟨LF⟩-- c⟨LF⟩'b'`, `'a'⟨CR⟩⟨LF⟩'b'`, and also `'a' -- x'⟨LF⟩'b'`.
- Two tokens: `'a' 'b'` and `'a' /* c */⟨LF⟩'b'`.
- If continuation fails, the string ends after `q` (`yyless(0)`) and the gap is rescanned normally.
- The token text includes the gaps. **Comments inside a continuation gap belong to the token, not to trivia.**
- When an xq or xe string ends with `saw_non_ascii` set, it is validated (§6.5). A failure is L-13 on this token.

### 4.9 `E''` escapes (xe, and xeu after a high surrogate)

| After `\` | Rule | Effect |
|---|---|---|
| `u` + 4 hex, or `U` + 8 hex | `{xeunicode}` | See the code-point rules below the table. |
| `u` + 0–3 hex, or `U` + 0–7 hex (including a bare `\u`) | `{xeunicodefail}`; wins the 2-char tie with `{xeescape}` | **L-10** `invalid Unicode escape` 22025. Position is the `\`. HINT `Unicode escapes must be \uXXXX or \UXXXXXXXX.` |
| `x` + 1–2 hex | `{xehexesc}` | Appends one byte. 0x00 or a byte ≥ 0x80 sets saw_non_ascii. |
| 1–3 octal digits | `{xeoctesc}` | Appends value & 0xFF: `\400` is 0x00, `\501` is `A`, `\777` is 0xFF. 0x00 or ≥ 0x80 sets saw_non_ascii. |
| `'` | `{xeescape}` | Appends `'`. With BackslashQuote=Off, raises **L-12**: `unsafe use of \' in a string literal`, 22P06. Position is the **token start**. HINT `Use '' to write quotes in strings. \' is insecure in client-only encodings.` |
| `b f n r t v` | `{xeescape}` | 0x08 0x0C 0x0A 0x0D 0x09 0x0B |
| any other char (`\` `"` `8` `9`, an `x` not followed by hex, a newline, a non-ASCII char) | `{xeescape}` | Appends the char itself. A non-ASCII char sets saw_non_ascii and is kept as a whole code point. |
| end of input | `<xe>.` then EOF | L-04 |

Code-point rules for `{xeunicode}` (code point c):
- High surrogate: enter xeu.
- Low surrogate: **L-08** `invalid Unicode surrogate pair`.
- c = 0 or c > 0x10FFFF: **L-11** `invalid Unicode escape value`.
- Otherwise: append UTF-8 of c.

For both L-08 and L-11, the position is the `\` and the at-or-near text is the escape.

**In xeu**, the very next input must be a `\u` or `\U` escape with a low surrogate. That combines with the pending high surrogate, appends the code point, and returns to xe. Anything else:
- A complete escape that is not a low surrogate: L-08 at that escape.
- A short escape: L-10.
- Any other char: **L-09** at that char, with that char as the at-or-near text.
  - For a char at or above U+0080, PostgreSQL prints only its first UTF-8 byte. Render this as U+FFFD.
  - `E'\uD800'` fails at the quote, so a surrogate pair cannot span segments.
- End of input: L-09 `… at end of input`, with position = end.

### 4.10 Quoted identifiers `"…"` and `U&"…"`
- The body runs to the next `"` that is not followed by another `"`; `""` becomes `"`. There is no continuation.
- If the closing quote immediately follows the opener: **L-07** `zero-length delimited identifier`. The position is the token start. The at-or-near text is `""` (or `U&""`), so the message ends `at or near """"`.
- End of input: **L-06** `unterminated quoted identifier`.
- `"…"` becomes IDENT. The value is not downcased, and it is truncated with N-01 if it is 64 bytes or more.
- `U&"…"` becomes UIDENT and is truncated only after de-escaping.

### 4.11 `{other}`
The remaining ASCII chars and the `$` fallbacks become `OtherCharacterToken`. This is not a lexer error: the parser reports `syntax error at or near "{"`.

## 5. Errors

### 5.1 How PostgreSQL renders them
- `scanner_yyerror` uses 42601 and the message `<msg> at or near "<text>"`, or `<msg> at end of input` when the location is the end of input.
- `<text>` runs from `*yylloc` to the first NUL. flex NUL-terminates the **current match**, so:
  - A single-rule token or an error rule prints the match.
  - An error in a later rule of a multi-rule token prints from the token start through the current match (for example `""`).
  - `<<EOF>>` rules print from the token start to the end of input.
  - parser.c re-truncates filter tokens (§7.5).
- The text is printed raw, with no escaping of `"`, newlines or control chars.
- `ereport` with `lexer_errposition()` adds no at-or-near suffix. This applies to L-10, L-12 and F-03..F-05.

### 5.2 Catalogue

| Id | Message | SQLSTATE | Position | at-or-near | Hint |
|---|---|---|---|---|---|
| L-01 | `unterminated /* comment` | 42601 | outermost `/*` | `/*`…end | |
| L-02 | `unterminated bit string literal` | 42601 | token start | start…end | |
| L-03 | `unterminated hexadecimal string literal` | 42601 | token start | start…end | |
| L-04 | `unterminated quoted string` | 42601 | token start | start…end | |
| L-05 | `unterminated dollar-quoted string` | 42601 | opener | opener…end | |
| L-06 | `unterminated quoted identifier` | 42601 | token start | start…end | |
| L-07 | `zero-length delimited identifier` | 42601 | token start | `""` / `U&""` | |
| L-08 | `invalid Unicode surrogate pair` | 42601 | the `\` | escape text | |
| L-09 | `invalid Unicode surrogate pair` | 42601 | that char, or end | that char (first UTF-8 byte), or end of input | |
| L-10 | `invalid Unicode escape` | 22025 | the `\` | — | `Unicode escapes must be \uXXXX or \UXXXXXXXX.` |
| L-11 | `invalid Unicode escape value` | 42601 | the `\` | escape text | |
| L-12 | `unsafe use of \' in a string literal` | 22P06 | token start | — | `Use '' to write quotes in strings. \' is insecure in client-only encodings.` |
| L-13 | `invalid byte sequence for encoding "UTF8": 0x.. …` | 22021 | — | — | |
| L-14 | `operator too long` | 42601 | op start | trimmed op | |
| L-15 | `parameter number too large` | 42601 | `$` | `$digits` | |
| L-16 | `trailing junk after parameter` | 42601 | `$` | match | |
| L-17 | `invalid hexadecimal integer` / `invalid octal integer` / `invalid binary integer` | 42601 | `0` | `0x` or `0x_` | |
| L-18 | `trailing junk after numeric literal` | 42601 | first char | match | |
| N-01 | NOTICE `identifier "<full>" will be truncated to "<prefix>"` | 42622 | — | — | |
| F-01 | `UESCAPE must be followed by a simple string literal` | 42601 | 3rd token, or end | its text, or end of input | |
| F-02 | `invalid Unicode escape character` | 42601 | 3rd token | its full source text | |
| F-03 | `invalid Unicode escape` | 42601 | §7.4 | — | `Unicode escapes must be \XXXX or \+XXXXXX.` |
| F-04 | `invalid Unicode escape value` | 42601 | §7.4 | — | |
| F-05 | `invalid Unicode surrogate pair` | 42601 | §7.4 | — | |
| F-06 | `invalid byte sequence for encoding "UTF8": 0x..` (replaces F-03..F-05 at a mid-char location) | 22021 | — | — | |
| N-02 | NOTICE truncation of a UIDENT after de-escaping | 42622 | — | — | |
| P-01 | `syntax error` (Bison) | 42601 | lookahead token | §7.5 | |
| P-02 | `memory exhausted` (Bison stack beyond YYMAXDEPTH=10000) | 42601 | current yylloc | token text | |

These are unreachable under the assumptions above:
- `unhandled previous state in xqs`
- the `hexval` elog
- `pg_unicode_to_server` errors
- flex fatal errors
- palloc limits (a literal of 512 MiB or more, or a query of 1 GiB or more; PostgreSQL fails there, and we document it as not emulated)

### 5.3 Recovery tokens (our extension; PostgreSQL stops at the first error)

| Error | What the lexer produces |
|---|---|
| Unterminated (L-01..L-06) | Tokens or trivia run to the end, marked `Unterminated`. |
| L-07 | IDENT with value "". |
| Escape errors | The string continues. U+FFFD replaces the bad escape, except L-10 skips the matched chars. |
| L-13 | String token; invalid sequences become U+FFFD. |
| L-14..L-18 | A token of the nominal kind spanning the match, with `HasLexError`. |
| F-01..F-06 | The U& token keeps its ContextualKind and is decoded with `\` or best effort. |

All diagnostics are kept, and §8 orders them.

## 6. Values

### 6.1 Identifiers and keywords
- **Unquoted:** fold only `A`–`Z`. `ÄBC` becomes `Äbc` and `Straße` becomes `straße`.
- **Quoted:** as written, with `""` collapsed to `"`.
- **Truncation:** at 64 UTF-8 bytes or more, keep the longest prefix of whole code points that fits in 63 bytes (`pg_mbcliplen`). Emit N-01 with the full (downcased) value and the prefix.
- **Keywords:** the value is the canonical keyword and is never truncated.
- `{xufailed}` gives the value `u`. An `N'` prefix gives `nchar` with the text `N`.

### 6.2 Integers
`process_integer_literal` ignores its `base` argument and calls `pg_strtoint32_safe(text)`. That function:
- accepts `0x`/`0o`/`0b` prefixes in either case;
- accepts `_` between digits;
- fails for values above 2147483647, and the lexer never passes it a sign.

On failure the token becomes FCONST with its text unchanged. In C#: accumulate in a `ulong`, skip `_`, and stop as soon as the value exceeds `int.MaxValue`.

`$n` takes decimal digits only; above `int.MaxValue` it raises L-15. Leading zeros are fine: `$01` is 1 and `0123` is 123.

### 6.3 FCONST
The value is the source text verbatim, including `_` and radix prefixes.

### 6.4 Strings
The value is the concatenation of the segments:
- xq: `''` becomes `'`.
- xe: as in §4.9; the bytes are decoded after validation.
- xus: `''` becomes `'`, then §7.4 applies.
- dollar: verbatim.
- BCONST/XCONST: `b`/`x` followed by the raw content.

### 6.5 UTF-8 validation of `E''` strings (only when saw_non_ascii is set)
Validate the whole literal byte string: the source text as UTF-8, plus the escape bytes, plus Unicode escapes as UTF-8.
```
i=0
while i<n: b=B[i]
  if b<0x80: if b==0 fail(i); i++; continue
  l = b&0xE0==0xC0?2 : b&0xF0==0xE0?3 : b&0xF8==0xF0?4 : 1
  if l>n-i or !legal(B[i..i+l)) fail(i); i+=l
legal: trailing bytes 80–BF; second byte E0:A0–BF, ED:80–9F, F0:90–BF, F4:80–8F; lead 80–C1 or >F4 illegal
fail(i): m = pg_utf_mblen(B[i]) (1 for 00–7F, 80–BF, F8–FF); k = min(m, n-i, 8)
  → 22021 "invalid byte sequence for encoding \"UTF8\": " + bytes B[i..i+k) as "0x%02x" joined by " "; no position
```

| Input | Report |
|---|---|
| `E'\0'` | `0x00` |
| `E'\xC3\x28'` | `0xc3 0x28` |
| `E'\xE2\x82'` | `0xe2 0x82` |
| `E'\777'` | `0xff` |
| `E'é\x80'` | `0x80` |
| `E'\xC3'⟨LF⟩'\xA9'` | valid: `é` |

## 7. The filter (`base_yylex`)

### 7.1 Lookahead replacement
This applies to every token the parser receives, including tokens that were read earlier as a lookahead. The test uses the raw kind of the next core token.

| Current token | Next core token | Becomes |
|---|---|---|
| NOT | BETWEEN, IN_P, LIKE, ILIKE, SIMILAR | NOT_LA |
| NULLS_P | FIRST_P, LAST_P | NULLS_LA |
| WITH | TIME, ORDINALITY | WITH_LA |
| WITHOUT | TIME | WITHOUT_LA |
| FORMAT | JSON | FORMAT_LA |

Comments between the two tokens do not matter. A quoted `"in"` is an IDENT, so it does not trigger the rule. `NOT NOT IN` becomes `NOT NOT_LA IN`.

### 7.2 UIDENT/USCONST at core index k
These steps run in order; each one can raise, and PostgreSQL stops at the first error.
1. Read core token k+1. Its lexer errors surface here.
2. If token k+1 is the UESCAPE keyword:
   1. Read core token k+2. Its lexer errors surface here.
   2. If token k+2 is not an SCONST (plain, `E''` or `$$`; not U&, B, X, the NCHAR of `N'`, EOF or anything else): raise **F-01** at token k+2.
   3. If its value is not exactly 1 byte, or `check_uescapechar` rejects it: raise **F-02** at token k+2.
   4. Otherwise tokens k+1 and k+2 are consumed, and no lookahead remains.
3. If there was no UESCAPE, the escape character is `\` and token k+1 stays as the lookahead.
4. Run `str_udeescape`, which can raise F-03..F-06.
5. UIDENT becomes IDENT (truncated, with N-02). USCONST becomes SCONST.

### 7.3 `check_uescapechar`
- Invalid: `0-9 a-f A-F + ' "`, space, `\t \n \r \v \f`.
- Every other single byte is valid, including control chars and `\`.

### 7.4 `str_udeescape`
It runs on the lexer's **literal**: doubled quotes collapsed and continuation segments joined, so `U&'\00'⟨LF⟩'41'` gives `A`. Track the UTF-8 byte offset `o` of each literal char.
```
pairFirst=0
for i over literal:
  if lit[i]==esc:
    if lit[i+1]==esc: if pairFirst F-05@o(i); append esc; i+=2
    elif 4 ASCII hex follow: cp; len 5
    elif lit[i+1]=='+' and 6 ASCII hex follow: cp; len 8
    else F-03@o(i)
    if cp==0 or cp>0x10FFFF: F-04@o(i)          // checked before the pair logic
    if pairFirst: low ? combine : F-05@o(i)
    elif low: F-05@o(i)
    elif high: pairFirst=cp
    else append cp
  else: if pairFirst F-05@o(i); append
end: if pairFirst F-05@o(end)                      // o(end) = total literal bytes
```

**Position.** The byte location is `L = tokenStartByte + 3 + o`, where 3 is the length of `U&'` or `U&"`. This formula ignores collapsed quotes and continuation gaps, so the cursor can land to the left of the escape. To convert it, walk the token's own chars:
- If the location falls on a char boundary, report that char's code-point position.
- If it falls inside a char, raise **F-06** (§1.2) with the first `(3 + o) - charStartByte` bytes of that char.

| Input | Result |
|---|---|
| `SELECT U&'\0000'` | F-04, pos 11 |
| `SELECT U&'\D800'` | F-05, pos 16 (the closing quote) |
| `U&'wrong: \db99xy'` | F-05 at `x` (regress) |
| `SELECT U&'''\zz'` | F-03, pos 12 (not 13) |
| `SELECT U&'a'⟨LF⟩'\zz'` | F-03, pos 12 |
| `SELECT U&'''é\zz'` | F-06 `0xc3` |

### 7.5 Effect on the at-or-near text of parser errors
- **A filter token**, or a U& token without UESCAPE, prints only its own text. parser.c NULs its end after reading the lookahead, so `CREATE NOT NULL` gives `at or near "NOT"`.
- **A U& token with UESCAPE.** parser.c un-truncates the U& token before reading the escape string and never re-truncates it. The printed text therefore runs from `U&` through the end of the escape string: `SELECT 1 U&'a' UESCAPE '!'` gives `syntax error at or near "U&'a' UESCAPE '!'"`.
- **Any other token** prints its own source text. At the end of input the message is `at end of input`.

### 7.6 CST representation
- `TokenData[]` stays 1:1 with core_yylex tokens.
- When a U& token has a clause, the clause tokens k+1 and k+2 (if consumed) get the flag `UescapeClause` and ContextualKind `None`.
- The parser cursor skips clause tokens.
- The syntax layer exposes them as `UescapeClauseTrivia`, which is structured trailing trivia of the U& token.
- The U& literal and its clause are one parser token. Every char is still covered and every position stays exact.

## 8. First-diagnostic ordering

### 8.1 What PostgreSQL does
Lexing is lazy. Bison calls `base_yylex` only when it needs a lookahead, and never in a consistent state, meaning one whose only action is a default reduction. It stops at the first error.
- A lexer error of core token j is raised when token j is read.
- `base_yylex` reads one extra token after NOT, NULLS_P, WITH, WITHOUT, FORMAT, UIDENT and USCONST, and two after U& followed by UESCAPE. It does this before returning the current token, and the UESCAPE and `str_udeescape` errors happen inside that same call.
- A syntax error is detected with the offending token as the lookahead (LALR correct-prefix property), so later tokens are never read.
- gram.y action errors fire during reductions. If the reduction needs a lookahead, they fire after it is read. If the reduction is a default reduction of a consistent state, they fire before it is read. Example: `opt_float: '(' Iconst ')'`.

### 8.2 Read horizon
`horizon(k) = k + extra(k)` for a parser-visible token at core index k, where:
- `extra(k) = 1` for NOT, NULLS_P, WITH, WITHOUT and FORMAT, and for a U& token without a clause;
- `extra(k) = 2` for a U& token followed by UESCAPE (whatever comes after it);
- `extra(k) = 0` otherwise.

### 8.3 Ordering key
This replaces "published when first touched". Each diagnostic gets a key `(RaiseIndex, Phase, Sequence)`:

| Source | Key |
|---|---|
| Lexer diagnostic of core token j (L-01 attaches to EOF) | `(j, 0, seq)` |
| Filter diagnostic of a U& token k | `(horizon(k), 1, seq)` |
| Parser diagnostic raised while Bison's most recently read token is k | `(horizon(k), 2, seq)` |

Sort ascending, with `seq` being the raise order (stable). The first error after sorting is PostgreSQL's error.

| Input | Keys compared | First diagnostic |
|---|---|---|
| `CREATE NOT 'abc` | lexer (2,0) vs syntax (2,2) | `unterminated quoted string` @12 |
| `CREATE FOO 'abc` | syntax (1,2) vs lexer (2,0) | `syntax error at or near "FOO"` |
| `SELECT U&'\0000' 'abc'` | filter (2,1) vs syntax (2,2) | the filter error |
| `SELECT U&'\0000' 'abc` | lexer (2,0) | the lexer error |
| `SELECT 1::float(0) 'abc` | action (6,2) vs lexer (7,0) | 22023 |

### 8.4 What the parser must do
- **Never derive the RaiseIndex from Peek(n).** Use the token Bison would hold at that moment.
- **For action errors, generate the consistent-state set** from `bison -v` (states whose only action is `$default reduce`). Use RaiseIndex = horizon(last shifted token) when Bison reduces without a lookahead.
- **For `parser_yyerror` inside actions,** the position and text come from the most recently returned token, with the truncation rules in §7.5.

## 9. C# implementation outline

### 9.1 Types
```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct TokenData { public SyntaxKind Kind, ContextualKind; public TokenFlags Flags; public int Start, Length; } // 16 bytes
internal readonly record struct LexDiagnostic(PgDiagnosticCode Code, int RaiseIndex, LexPhase Phase, int Sequence,
    int Position /*UTF-16, -1 none*/, int NearStart, int NearLength /*-1 end of input, -2 none*/, int Arg);
internal sealed class LexedText(string text, int visibleEnd, TokenData[] tokens, LexDiagnostic[] diagnostics) {
    public PgPositionMap Positions => field ??= new(text, visibleEnd);           // C# 14 field keyword
}
```

### 9.2 Static data
```csharp
static readonly SearchValues<char> s_space = SearchValues.Create(" \t\n\r\f\v");
static readonly SearchValues<char> s_opChars = SearchValues.Create("~!@#^&|`?+-*/%<>=");
static readonly SearchValues<char> s_identStop = SearchValues.Create(AsciiExcept("A-Za-z0-9_$")); // chars ≥ U+0080 never stop
static ReadOnlySpan<byte> AsciiClass => [ /* 128 CharClass bytes, §3 */ ];   // RVA data, no allocation
```

### 9.3 Main loop
The lexer is a `ref struct` over the visible span.
```csharp
public void Run() {
  while (true) {
    SkipTrivia();                                   // whitespace, --, /* */ (records L-01 against the next token = EOF)
    if (_p >= _s.Length) { _tokens.Add(SyntaxKind.EndOfFileToken, _s.Length, 0); return; }
    int start = _p; char c = _s[start];
    switch (c < 128 ? (CharClass)AsciiClass[c] : CharClass.Ident) {
      case CharClass.Ident: ScanIdentifierOrKeyword(start); break;
      case CharClass.PrefixB when At(start + 1) == '\'': ScanQuoted(start, QuoteKind.Bit); break;
      case CharClass.PrefixX when At(start + 1) == '\'': ScanQuoted(start, QuoteKind.Hex); break;
      case CharClass.PrefixE when At(start + 1) == '\'': ScanQuoted(start, QuoteKind.Escape); break;
      case CharClass.PrefixN when At(start + 1) == '\'': Emit(SyntaxKind.NcharKeyword, start, 1, TokenFlags.NationalPrefix); break;
      case CharClass.PrefixU when At(start + 1) == '&':
        switch (At(start + 2)) { case '\'': ScanQuoted(start, QuoteKind.Unicode); break;
                                 case '"': ScanQuotedIdentifier(start, unicode: true); break;
                                 default: Emit(SyntaxKind.IdentifierToken, start, 1); break; }   // {xufailed}
        break;
      case CharClass.PrefixB or CharClass.PrefixX or CharClass.PrefixE or CharClass.PrefixN or CharClass.PrefixU:
        ScanIdentifierOrKeyword(start); break;
      case CharClass.Digit: ScanNumber(start, leadingDot: false); break;
      case CharClass.Dot: ScanDot(start); break;
      case CharClass.Dollar: ScanDollar(start); break;
      case CharClass.Quote: ScanQuoted(start, QuoteKind.Plain); break;
      case CharClass.DoubleQuote: ScanQuotedIdentifier(start, unicode: false); break;
      case CharClass.Colon: ScanColon(start); break;
      case CharClass.Punct: Emit(PunctKind(c), start, 1); break;
      case CharClass.OpSelf or CharClass.OpOnly or CharClass.Minus or CharClass.Slash: ScanOperatorRun(start); break;
      default: Emit(SyntaxKind.OtherCharacterToken, start, 1); break;                          // {other}
    }
  }
}
private readonly char At(int i) => (uint)i < (uint)_s.Length ? _s[i] : '\0';
```

### 9.4 Operator run (linear)
```csharp
private void ScanOperatorRun(int start) {
  int rel = _s[start..].IndexOfAnyExcept(s_opChars); int runEnd = rel < 0 ? _s.Length : start + rel;
  int cut = runEnd;                                                     // first "/*" or "--" at offset >= 1
  for (int j = start + 1; j + 1 < runEnd; j++)
    if ((_s[j] == '/' && _s[j + 1] == '*') || (_s[j] == '-' && _s[j + 1] == '-')) { cut = j; break; }
  int lastQual = -1, lastNonSign = -1;                                  // facts about [start, cut), computed once
  for (int j = start; j < cut; j++) {
    char ch = _s[j];
    if (ch is '~' or '!' or '@' or '#' or '^' or '&' or '|' or '`' or '?' or '%') lastQual = j;
    if (ch is not ('+' or '-')) lastNonSign = j;
  }
  for (int i = start; i < cut; ) {                                      // cut is also the first cut for every later i
    int n = cut - i;
    if (n > 1 && _s[cut - 1] is '+' or '-' && lastQual < i) n = Math.Max(1, lastNonSign + 1 - i);
    EmitOperator(i, n);                                                 // self/special remap, L-14 when n >= 64
    i += n;
  }
  _p = cut;                                                             // a comment here is left to SkipTrivia
}
```

### 9.5 Numbers
Implement §4.5 as `ScanNumber`/`ScanPrefixedInteger` with three helpers: `DecIntEnd`, `IdentRunEnd` (via `IndexOfAny(s_identStop)`) and an `ulong` accumulator with an overflow cut. Emit with flags `IntegerOverflow` and `HasLexError`.

### 9.6 Strings
Labeled `continue` (C# 15) restarts the segment loop.
```csharp
private void ScanQuoted(int start, QuoteKind kind) {
  int index = _tokens.Reserve(); int i = start + kind.OpenerLength; var esc = new EscapeState(start); var flags = kind.Flags;
  segment: while (true) {
    int close = kind == QuoteKind.Escape ? ScanEscapeSegment(ref i, ref esc, index)    // §4.9; IndexOfAny('\\','\'')
                                         : ScanSimpleSegment(ref i, kind.DoublesQuotes, ref flags); // IndexOf('\'')
    if (close < 0) { SetUnterminated(index, start, kind); return; }                      // L-02/03/04, to end
    int next = MatchQuoteContinue(close + 1);                                           // §4.8 phases 1/2
    if (next >= 0) { flags |= TokenFlags.Continued; i = next + 1; continue segment; }
    _tokens.Set(index, kind.TokenKind, start, close + 1 - start, flags | esc.Flags);
    if (esc.SawNonAscii && !esc.HadError) ValidateEscapeStringUtf8(index);             // rare: pooled byte buffer, §6.5
    _p = close + 1; return;
  }
}
```

### 9.7 Dollar quotes
`IndexOf('$')` jumps, plus candidate compare with continue-at-closing-`$`. The cost is O(n) whatever the tag length (a plain `IndexOf(opener)` could be O(n·m)). Quoted identifiers use `IndexOf('"')`.

### 9.8 Keywords
Use a generated `FrozenDictionary<string, SyntaxKind>` from kwlist.h, with `GetAlternateLookup<ReadOnlySpan<char>>()`. The lookup is allocation-free:
1. Reject lengths outside 2..17.
2. Fold ASCII into `stackalloc char[17]`; return false on any char at or above 0x80.
3. Look up the folded span.

Category and bare-label data come from `ReadOnlySpan<byte>` tables indexed by `kind - FirstKeyword`. A test compares the tables with kwlist.h.

### 9.9 Filter pass
One linear pass over `TokenData[]`:
- Set ContextualKind (§7.1).
- Process U& tokens (§7.2–§7.4): validate the clause, compute F-* positions with `ResolveByteOffsetInToken`, and mark clause tokens.
- Build the bracket-match table the plan needs, using a pooled int stack.

Notes:
- U& literals are rare, so building their literal into a pooled buffer is fine.
- The UESCAPE value test decodes at most 2 chars into `stackalloc`.

### 9.10 Positions
`PgPositionMap.ToPg(i)` returns `i + 1` when the visible text has no surrogates; this is checked once with `IndexOfAnyInRange('\uD800','\uDFFF')`. Otherwise it uses lazily built per-4K-block pair counts.
```csharp
static PgLocation ResolveByteOffsetInToken(ReadOnlySpan<char> token, int rel) {   // rel = 3 + literal byte offset
  for (int i = 0, b = 0; i < token.Length; ) {
    if (b == rel) return PgLocation.At(i);
    Rune r = Rune.DecodeFromUtf16(token[i..], out Rune x, out int used) == OperationStatus.Done ? x : Rune.ReplacementChar;
    if (rel < b + r.Utf8SequenceLength) return PgLocation.MidChar(i, rel - b);     // → F-06, 22021, no position
    b += r.Utf8SequenceLength; i += used;
  }
  return PgLocation.At(token.Length);
}
```

### 9.11 Values (lazy, on demand)
- Identifier: a slice, or `string.Create` with ASCII lowering.
- `int`: from the stored text.
- String fast path: a single plain segment with no `''` is `Substring`.
- Escape/Unicode/continued strings: decode with `ValueStringBuilder` (a stackalloc of 256 chars, falling back to ArrayPool).

### 9.12 Performance
- No per-token allocations.
- Tokens go into an ArrayPool buffer sized `len/5 + 16`, copied once at the end.
- The diagnostics list is created on the first error: `[with(capacity: 4)]`.
- Vectorized scans: SearchValues runs for whitespace, identifiers and operators; `IndexOf`/`IndexOfAny` for string, comment and dollar bodies.
- The hot loop has no virtual calls, closures or LINQ.
- UTF-8 lengths are computed only for identifiers of 22 chars or more, using `Encoding.UTF8.GetByteCount`.

### 9.13 Stability
- No recursion; comment depth is an int.
- Checked or saturating arithmetic: `ulong` for values, `long` for byte offsets.
- Every path makes progress.
- The lexer never throws. Internal invariants are `Debug.Assert`.

### 9.14 C# 15 idioms used
- **`extension(SyntaxKind k)` members:** `IsKeyword`, `KeywordCategory`, `IsBareLabel`.
- **An extension indexer `text[TokenData t]`:** returns the token's text.
- **Collection-expression `with(...)`:** used where builders are created.
- **Labeled `continue`/`break`:** in the segment and run loops.
- **`field`-backed lazy caches.**
- **A `[Union]` `ConstantValue` (int | string):** used for `SyntaxToken.Value`, without boxing.

## 10. Verification of the lexer

### 10.1 Vector notation (the vectors are listed separately)
**Inputs** are shown literally; a `\` is a real backslash. Special characters are written as:
- `⟨LF⟩` `⟨CR⟩` `⟨VT⟩` `⟨FF⟩` `⟨NUL⟩`
- `⟨U+XXXX⟩` for a single code point
- `⟨'<'×64⟩` for a repeated character

**Expected token streams** use these conventions:
- A token is written `KIND⟦text⟧=value`.
- `⇒` marks the filtered stream.
- `OTHER` stands for `OtherCharacterToken`.

**Expected errors** are written `ERROR sqlstate «message» pos N`:
- `pos` is PostgreSQL's 1-based code-point position, and `pos —` means no position.
- `HINT «…»` follows when PostgreSQL gives a hint.

### 10.2 Test suites
- **Vectors as data.** The vectors are an xunit theory data set.
- **Oracle replay.** The oracle's `lex_file` replays them and the whole corpus: core token codes, offsets, NUL-terminated text lengths and lvals, plus the first lexer error together with the index of the core token being read.
- **Reference-model fuzzing.** A test-only "flex reference model" (each scan.l rule as a longest-match function, picked by max length then rule order, with the same `yyless` actions) is fuzzed against the production lexer on random strings. The strings are built from quotes, `\`-escapes, `$`-tags, digits, `_`, `e`, `+-` runs, op runs, `/*`, `--`, newlines, `U&` with or without UESCAPE, multibyte characters and surrogates.
- **Differential fuzzing.** The same generator runs in batches against the oracle.


### risks (13)

- Several vectors are derived from source reading and were not executed, because plan mode forbade building the oracle. These are the most code-path-sensitive: E81 (F-06: 22021 for a position inside a character), E93 (the at-or-near text spanning the U&…UESCAPE triple), E46 (<xeu>. printing a lone UTF-8 lead byte) and E107 (a gram.y action error in a consistent state firing before the next token is read). All must be confirmed with the WSL oracle before M1 is gated.
- NUL policy: treating the text after the first U+0000 as invisible matches raw_parser and a C-string oracle, but it silently ignores user text. It relies on a library warning and NulTailTrivia; users may expect a hard error.
- Lone surrogates are mapped to U+FFFD, the same as a .NET client encoder would send. PostgreSQL itself never sees them, so this is an extension. It affects NAMEDATALEN byte counts and the message text.
- Only server_encoding = client_encoding = UTF8 is modelled. With a single-byte server encoding (LATIN1 etc.), PostgreSQL downcases high-bit chars with tolower() and validates E'' strings differently. This must be documented as unsupported.
- The linear-time procedures for operator runs, nested /* starts and the dollar-quote search must produce byte-identical token streams. A subtle divergence would only show up on adversarial inputs, so a reference model and fuzzing are required.
- The exact first diagnostic depends on the parser supplying correct raise points. A RaiseIndex taken from the RD cursor's Peek(n), or ignoring Bison's no-lookahead default reductions, produces wrong ordering whenever a lexer error immediately follows. This needs a table of consistent states generated from bison -v.
- Messages can legitimately contain invalid UTF-8 (L-09 on a non-ASCII char), raw newlines and control chars. If the oracle does not sanitise messages deterministically (for example, invalid sequences to U+FFFD), the recorded expectations will flake.
- Eager lexing finds diagnostics that PostgreSQL never reaches. Any consumer that takes the lexer's first diagnostic instead of the ordering key, or PgError, will report the wrong error.
- Huge inputs are not emulated. PostgreSQL fails with an allocation error for literals of 512 MiB or more and for queries of 1 GiB or more. Byte-offset arithmetic must be overflow-safe (long or saturating).
- The UESCAPE representation (three core tokens exposed as one parser token plus structured trivia) complicates the token, trivia and position model. A mistake breaks round-trip or cursor positions.
- Keyword drift: REL_19 kwlist.h has exactly 500 entries. Retargeting to PG20 requires regenerating the table and re-running the drift test.
- PostgreSQL's real raw-parse nesting limit is Bison's YYMAXDEPTH = 10000 ('memory exhausted at or near …', 42601). Reproducing the exact token at which it fires requires modelling LR stack depth, which threatens the 100% fuzz gate on pathological nesting.
- backslash_quote is a GUC, so E'\'' results depend on configuration. The default safe_encoding is assumed; Off must be testable through ParseOptions.

### testVectors (168)

#### testVectors [1]

**input**: SELECT 1

**expected**: [T01] SELECT⟦SELECT⟧ ICONST⟦1⟧=1 EOF(pos 9)

#### testVectors [2]

**input**: select A.b, "X""y" FROM t;

**expected**: [T02] SELECT⟦select⟧ IDENT⟦A⟧=a '.' IDENT⟦b⟧=b ',' IDENT⟦"X""y"⟧=X"y FROM⟦FROM⟧ IDENT⟦t⟧=t ';' EOF

#### testVectors [3]

**input**: 1..10

**expected**: [T03] ICONST⟦1⟧=1 DOT_DOT⟦..⟧ ICONST⟦10⟧=10 EOF

#### testVectors [4]

**input**: 1...2

**expected**: [T04] ICONST⟦1⟧=1 DOT_DOT⟦..⟧ FCONST⟦.2⟧ EOF

#### testVectors [5]

**input**: 1.5e+3 .5 5. 1e5 1.e5 1_000. 1_000.5e0_1

**expected**:

[T05] FCONST⟦1.5e+3⟧ FCONST⟦.5⟧ FCONST⟦5.⟧ FCONST⟦1e5⟧ FCONST⟦1.e5⟧ FCONST⟦1_000.⟧ FCONST⟦1_000.5e0_1⟧ EOF (FCONST value = source text)

#### testVectors [6]

**input**: 2147483647 2147483648 0x7FFFFFFF 0x80000000 0o17 0B101 0x1EEE_FFFF 00 0_1

**expected**:

[T06] ICONST=2147483647 FCONST⟦2147483648⟧ ICONST⟦0x7FFFFFFF⟧=2147483647 FCONST⟦0x80000000⟧ ICONST⟦0o17⟧=15 ICONST⟦0B101⟧=5 ICONST⟦0x1EEE_FFFF⟧=518979583 ICONST⟦00⟧=0 ICONST⟦0_1⟧=1 EOF

#### testVectors [7]

**input**: 0x1e+5 0x1.5

**expected**: [T07] ICONST⟦0x1e⟧=30 '+' ICONST⟦5⟧ ICONST⟦0x1⟧=1 FCONST⟦.5⟧ EOF

#### testVectors [8]

**input**: _1_000.5

**expected**: [T08] IDENT⟦_1_000⟧ FCONST⟦.5⟧ EOF (regress: SELECT _1_000.5 → syntax error at or near ".5")

#### testVectors [9]

**input**: 1_000..5 1.2.3

**expected**: [T09] ICONST⟦1_000⟧=1000 DOT_DOT ICONST⟦5⟧ FCONST⟦1.2⟧ FCONST⟦.3⟧ EOF

#### testVectors [10]

**input**: a+-b a!=-1 a<>-1 a>=-1

**expected**: [T10] IDENT '+' '-' IDENT IDENT Op⟦!=-⟧ ICONST IDENT NOT_EQUALS⟦<>⟧ '-' ICONST IDENT GREATER_EQUALS⟦>=⟧ '-' ICONST EOF

#### testVectors [11]

**input**: 2^-1 2%-1 2*-1

**expected**: [T11] ICONST Op⟦^-⟧ ICONST ICONST Op⟦%-⟧ ICONST ICONST '*' '-' ICONST EOF

#### testVectors [12]

**input**: x->>'k' a@-b a-|-b a?-b

**expected**: [T12] IDENT Op⟦->>⟧ SCONST⟦'k'⟧=k IDENT Op⟦@-⟧ IDENT IDENT Op⟦-|-⟧ IDENT IDENT Op⟦?-⟧ IDENT EOF

#### testVectors [13]

**input**: a=>-b =<- <<<<-

**expected**: [T13] IDENT EQUALS_GREATER⟦=>⟧ '-' IDENT Op⟦=<⟧ '-' Op⟦<<<<⟧ '-' EOF

#### testVectors [14]

**input**: <= >= <> != => < > = <=> !== |/ ||/ @@ <<= */ ! ~

**expected**:

[T14] LESS_EQUALS GREATER_EQUALS NOT_EQUALS⟦<>⟧ NOT_EQUALS⟦!=⟧ EQUALS_GREATER '<' '>' '=' Op⟦<=>⟧ Op⟦!==⟧ Op⟦|/⟧ Op⟦||/⟧ Op⟦@@⟧ Op⟦<<=⟧ Op⟦*/⟧ Op⟦!⟧ Op⟦~⟧ EOF

#### testVectors [15]

**input**: +/*c*/- @--c⟨LF⟩1 a-/**/-b

**expected**: [T15] '+' '-' Op⟦@⟧ ICONST⟦1⟧ IDENT⟦a⟧ '-' '-' IDENT⟦b⟧ EOF (comments are trivia)

#### testVectors [16]

**input**: - -1 +-+-

**expected**: [T16] '-' '-' ICONST⟦1⟧ '+' '-' '+' '-' EOF

#### testVectors [17]

**input**: x::int4 a:=1 ::: ::=

**expected**: [T17] IDENT TYPECAST⟦::⟧ IDENT⟦int4⟧ IDENT COLON_EQUALS⟦:=⟧ ICONST TYPECAST ':' TYPECAST '=' EOF

#### testVectors [18]

**input**: . .. ... (,)[;]

**expected**: [T18] '.' DOT_DOT DOT_DOT '.' '(' ',' ')' '[' ';' ']' EOF

#### testVectors [19]

**input**: ⟨'<'×63⟩-

**expected**: [T19] Op⟦⟨'<'×63⟩⟧ '-' EOF (63 < NAMEDATALEN)

#### testVectors [20]

**input**: $1 $23 $0 $01

**expected**: [T20] PARAM⟦$1⟧=1 PARAM⟦$23⟧=23 PARAM⟦$0⟧=0 PARAM⟦$01⟧=1 EOF

#### testVectors [21]

**input**: $$a$$ $tag$x$tag$ $_$ $ $_$ $é$q$é$

**expected**: [T21] SCONST⟦$$a$$⟧=a SCONST⟦$tag$x$tag$⟧=x SCONST⟦$_$ $ $_$⟧=« $ » SCONST⟦$é$q$é$⟧=q EOF

#### testVectors [22]

**input**: $a$x$b$y$a$

**expected**: [T22] SCONST⟦$a$x$b$y$a$⟧=x$b$y EOF

#### testVectors [23]

**input**: $abc $ $(

**expected**: [T23] OTHER⟦$⟧ IDENT⟦abc⟧ OTHER⟦$⟧ OTHER⟦$⟧ '(' EOF ({dolqfailed} returns only '$')

#### testVectors [24]

**input**: $1$$x$$ a$$b a$1

**expected**: [T24] PARAM⟦$1⟧=1 SCONST⟦$$x$$⟧=x IDENT⟦a$$b⟧ IDENT⟦a$1⟧ EOF

#### testVectors [25]

**input**: E'a\nb\x41\101A\U00000041\q'

**expected**: [T25] SCONST=«a⟨LF⟩bAAAAq» EOF

#### testVectors [26]

**input**: E'\'' e'\\' E'\x' E'\8\5000'

**expected**:

[T26] SCONST⟦E'\''⟧=' SCONST⟦e'\\'⟧=\ SCONST⟦E'\x'⟧=x SCONST⟦E'\8\5000'⟧=8@0 EOF (default backslash_quote; \500 = 0x140 & 0xFF = '@')

#### testVectors [27]

**input**: E'😀' E'\U0001F600'

**expected**: [T27] SCONST=⟨U+1F600⟩ SCONST=⟨U+1F600⟩ EOF

#### testVectors [28]

**input**: E'\xC3'⟨LF⟩'\xA9'

**expected**: [T28] SCONST=é EOF (one token; bytes C3 A9 validated after concatenation)

#### testVectors [29]

**input**: 'it''s' ''''

**expected**: [T29] SCONST⟦'it''s'⟧=it's SCONST⟦''''⟧=' EOF

#### testVectors [30]

**input**: 'a'⟨LF⟩'b'

**expected**: [T30] SCONST⟦'a'⟨LF⟩'b'⟧=ab EOF

#### testVectors [31]

**input**: 'a' 'b'

**expected**: [T31] SCONST=a SCONST=b EOF

#### testVectors [32]

**input**: 'a' -- c⟨LF⟩'b'

**expected**: [T32] SCONST⟦'a' -- c⟨LF⟩'b'⟧=ab EOF (comment is part of the token)

#### testVectors [33]

**input**: 'a'⟨LF⟩-- c⟨LF⟩  'b'

**expected**: [T33] SCONST=ab EOF (one token)

#### testVectors [34]

**input**: 'a' /* c */⟨LF⟩'b'

**expected**: [T34] SCONST=a SCONST=b EOF

#### testVectors [35]

**input**: 'a'⟨CR⟩⟨LF⟩'b' 'c'--x⟨LF⟩'d'

**expected**: [T35] SCONST=ab SCONST=cd EOF

#### testVectors [36]

**input**: B'1010' X'1F' b'' x'zz'

**expected**: [T36] BCONST⟦B'1010'⟧=b1010 XCONST⟦X'1F'⟧=x1F BCONST⟦b''⟧=b XCONST⟦x'zz'⟧=xzz EOF

#### testVectors [37]

**input**: B'10'⟨LF⟩'01' X'1F''2'

**expected**: [T37] BCONST=b1001 XCONST⟦X'1F'⟧=x1F SCONST⟦'2'⟧=2 EOF (no '' doubling in B''/X'')

#### testVectors [38]

**input**: N'abc' n 'x' xN'a'

**expected**: [T38] NCHAR⟦N⟧ SCONST⟦'abc'⟧=abc IDENT⟦n⟧ SCONST⟦'x'⟧ IDENT⟦xN⟧=xn SCONST⟦'a'⟧ EOF

#### testVectors [39]

**input**: U&'d\0061t\+000061'

**expected**: [T39] core: USCONST EOF ⇒ SCONST=data EOF (regress)

#### testVectors [40]

**input**: U&'d!0061t\+000061' UESCAPE '!'

**expected**: [T40] core: USCONST UESCAPE SCONST⟦'!'⟧ EOF ⇒ SCONST=dat\+000061 EOF (regress)

#### testVectors [41]

**input**: U&"d\0061t\+000061" U&"\" UESCAPE '!'

**expected**: [T41] ⇒ IDENT=data IDENT=\ EOF (regress)

#### testVectors [42]

**input**: U&' \' UESCAPE '!'

**expected**: [T42] ⇒ SCONST=« \» EOF (regress "tricky")

#### testVectors [43]

**input**: U&'\0041' UESCAPE '\' U&'a' uescape $$!$$ U&'!0041' UESCAPE E'!'

**expected**: [T43] ⇒ SCONST=A SCONST=a SCONST=A EOF

#### testVectors [44]

**input**: U&'\00'⟨LF⟩'41'

**expected**: [T44] ⇒ SCONST=A EOF (escape spans the continuation)

#### testVectors [45]

**input**: u&x U& 'y'

**expected**: [T45] IDENT⟦u⟧=u Op⟦&⟧ IDENT⟦x⟧ IDENT⟦U⟧=u Op⟦&⟧ SCONST⟦'y'⟧ EOF

#### testVectors [46]

**input**: NOT IN NOT BETWEEN NOT LIKE NOT ILIKE NOT SIMILAR NOT x NOT NOT IN

**expected**: [T46] ⇒ NOT_LA IN_P NOT_LA BETWEEN NOT_LA LIKE NOT_LA ILIKE NOT_LA SIMILAR NOT IDENT NOT NOT_LA IN_P EOF

#### testVectors [47]

**input**: NULLS FIRST NULLS LAST NULLS x WITH TIME WITH ORDINALITY WITH x WITHOUT TIME WITHOUT x FORMAT JSON FORMAT x

**expected**:

[T47] ⇒ NULLS_LA FIRST_P NULLS_LA LAST_P NULLS_P IDENT WITH_LA TIME WITH_LA ORDINALITY WITH IDENT WITHOUT_LA TIME WITHOUT IDENT FORMAT_LA JSON FORMAT IDENT EOF

#### testVectors [48]

**input**: NOT /* c */ IN NOT "in" with⟨LF⟩time

**expected**: [T48] ⇒ NOT_LA IN_P NOT IDENT⟦"in"⟧=in WITH_LA TIME EOF

#### testVectors [49]

**input**: SELECT⟨U+00A0⟩1

**expected**: [T49] IDENT⟦SELECT⟨U+00A0⟩1⟧=select⟨U+00A0⟩1 EOF (NBSP is an identifier char)

#### testVectors [50]

**input**: ⟨U+FEFF⟩SELECT 1

**expected**: [T50] IDENT⟦⟨U+FEFF⟩SELECT⟧=⟨U+FEFF⟩select ICONST⟦1⟧ EOF

#### testVectors [51]

**input**: ÄBC Straße SELECT$1 sElEcT a⟨U+2028⟩b CURRENT_TIMESTAMP current_timestampx

**expected**:

[T51] IDENT=Äbc IDENT=straße IDENT⟦SELECT$1⟧=select$1 SELECT⟦sElEcT⟧ IDENT⟦a⟨U+2028⟩b⟧ CURRENT_TIMESTAMP IDENT⟦current_timestampx⟧ EOF

#### testVectors [52]

**input**: {}\⟨U+0001⟩⟨U+007F⟩

**expected**: [T52] OTHER⟦{⟧ OTHER⟦}⟧ OTHER⟦\⟧ OTHER⟦⟨U+0001⟩⟧ OTHER⟦⟨U+007F⟩⟧ EOF (no lexer error)

#### testVectors [53]

**input**: /* a /* b */ c */ 1 --x

**expected**: [T53] ICONST⟦1⟧ EOF

#### testVectors [54]

**input**: /**/1/*/ */2 SELECT⟨VT⟩1⟨FF⟩

**expected**: [T54] ICONST⟦1⟧ ICONST⟦2⟧ SELECT ICONST⟦1⟧ EOF

#### testVectors [55]

**input**: SELECT 1⟨NUL⟩garbage'

**expected**: [T55] SELECT ICONST⟦1⟧ EOF (UTF-16 index 8, pos 9); tail = NulTailTrivia + library warning; no PostgreSQL error

#### testVectors [56]

**input**: a⟨U+D800⟩b

**expected**: [T56] IDENT=a⟨U+FFFD⟩b EOF + library warning (lone surrogate = U+FFFD, 3 bytes)

#### testVectors [57]

**input**: SELECT 'abc

**expected**: [E01] ERROR 42601 «unterminated quoted string at or near "'abc"» pos 8

#### testVectors [58]

**input**: SELECT E'abc\'

**expected**: [E02] ERROR 42601 «unterminated quoted string at or near "E'abc\'"» pos 8

#### testVectors [59]

**input**: SELECT 'abc'⟨LF⟩'def

**expected**: [E03] ERROR 42601 «unterminated quoted string at or near "'abc'⟨LF⟩'def"» pos 8

#### testVectors [60]

**input**: SELECT 'a⟨NUL⟩b'

**expected**: [E04] ERROR 42601 «unterminated quoted string at or near "'a"» pos 8

#### testVectors [61]

**input**: SELECT /* x

**expected**: [E05] ERROR 42601 «unterminated /* comment at or near "/* x"» pos 8

#### testVectors [62]

**input**: SELECT /* /* */ x

**expected**: [E06] ERROR 42601 «unterminated /* comment at or near "/* /* */ x"» pos 8

#### testVectors [63]

**input**: SELECT "abc

**expected**: [E07] ERROR 42601 «unterminated quoted identifier at or near ""abc"» pos 8

#### testVectors [64]

**input**: SELECT ""

**expected**: [E08] ERROR 42601 «zero-length delimited identifier at or near """"» pos 8 (regress create_am.out form)

#### testVectors [65]

**input**: SELECT U&""

**expected**: [E09] ERROR 42601 «zero-length delimited identifier at or near "U&"""» pos 8

#### testVectors [66]

**input**: SELECT $$abc

**expected**: [E10] ERROR 42601 «unterminated dollar-quoted string at or near "$$abc"» pos 8

#### testVectors [67]

**input**: SELECT $a$abc$b$

**expected**: [E11] ERROR 42601 «unterminated dollar-quoted string at or near "$a$abc$b$"» pos 8

#### testVectors [68]

**input**: SELECT B'101

**expected**: [E12] ERROR 42601 «unterminated bit string literal at or near "B'101"» pos 8

#### testVectors [69]

**input**: SELECT x'1F

**expected**: [E13] ERROR 42601 «unterminated hexadecimal string literal at or near "x'1F"» pos 8

#### testVectors [70]

**input**: SELECT 123abc

**expected**: [E14] ERROR 42601 «trailing junk after numeric literal at or near "123abc"» pos 8 (regress)

#### testVectors [71]

**input**: SELECT 0x

**expected**: [E15] ERROR 42601 «invalid hexadecimal integer at or near "0x"» pos 8 (regress)

#### testVectors [72]

**input**: SELECT 0x_

**expected**: [E16] ERROR 42601 «invalid hexadecimal integer at or near "0x_"» pos 8

#### testVectors [73]

**input**: SELECT 0x__1

**expected**: [E17] ERROR 42601 «trailing junk after numeric literal at or near "0x__1"» pos 8

#### testVectors [74]

**input**: SELECT 0o

**expected**: [E18] ERROR 42601 «invalid octal integer at or near "0o"» pos 8 (regress)

#### testVectors [75]

**input**: SELECT 0b

**expected**: [E19] ERROR 42601 «invalid binary integer at or near "0b"» pos 8 (regress)

#### testVectors [76]

**input**: SELECT 0b2

**expected**: [E20] ERROR 42601 «trailing junk after numeric literal at or near "0b2"» pos 8

#### testVectors [77]

**input**: SELECT 0x1g

**expected**: [E21] ERROR 42601 «trailing junk after numeric literal at or near "0x1g"» pos 8

#### testVectors [78]

**input**: SELECT 1e+

**expected**: [E22] ERROR 42601 «trailing junk after numeric literal at or near "1e+"» pos 8 (realfail beats junk "1e")

#### testVectors [79]

**input**: SELECT 0.0e+a

**expected**: [E23] ERROR 42601 «trailing junk after numeric literal at or near "0.0e+"» pos 8 (regress)

#### testVectors [80]

**input**: SELECT 1.5e

**expected**: [E24] ERROR 42601 «trailing junk after numeric literal at or near "1.5e"» pos 8

#### testVectors [81]

**input**: SELECT 1_000_.5

**expected**: [E25] ERROR 42601 «trailing junk after numeric literal at or near "1_000_"» pos 8 (regress)

#### testVectors [82]

**input**: SELECT 1__0

**expected**: [E26] ERROR 42601 «trailing junk after numeric literal at or near "1__0"» pos 8

#### testVectors [83]

**input**: SELECT .5a

**expected**: [E27] ERROR 42601 «trailing junk after numeric literal at or near ".5a"» pos 8

#### testVectors [84]

**input**: SELECT 1e5x

**expected**: [E28] ERROR 42601 «trailing junk after numeric literal at or near "1e5x"» pos 8

#### testVectors [85]

**input**: SELECT 1é

**expected**: [E29] ERROR 42601 «trailing junk after numeric literal at or near "1é"» pos 8

#### testVectors [86]

**input**: SELECT $1a

**expected**: [E30] ERROR 42601 «trailing junk after parameter at or near "$1a"» pos 8 (regress)

#### testVectors [87]

**input**: SELECT $1a$

**expected**: [E31] ERROR 42601 «trailing junk after parameter at or near "$1a$"» pos 8

#### testVectors [88]

**input**: SELECT $1e5

**expected**: [E32] ERROR 42601 «trailing junk after parameter at or near "$1e5"» pos 8

#### testVectors [89]

**input**: SELECT $2147483648

**expected**: [E33] ERROR 42601 «parameter number too large at or near "$2147483648"» pos 8 (regress)

#### testVectors [90]

**input**: SELECT 1 ⟨'<'×64⟩ 2

**expected**: [E34] ERROR 42601 «operator too long at or near "⟨'<'×64⟩"» pos 10

#### testVectors [91]

**input**: SELECT 1 ⟨'<'×64⟩-2

**expected**: [E35] ERROR 42601 «operator too long at or near "⟨'<'×64⟩"» pos 10 (trailing '-' stripped first)

#### testVectors [92]

**input**: SELECT E'\u12'

**expected**: [E36] ERROR 22025 «invalid Unicode escape» pos 10 HINT «Unicode escapes must be \uXXXX or \UXXXXXXXX.»

#### testVectors [93]

**input**: SELECT E'\u'

**expected**: [E37] ERROR 22025 «invalid Unicode escape» pos 10 HINT «Unicode escapes must be \uXXXX or \UXXXXXXXX.»

#### testVectors [94]

**input**: SELECT E'\uDC00'

**expected**: [E38] ERROR 42601 «invalid Unicode surrogate pair at or near "\uDC00"» pos 10

#### testVectors [95]

**input**: SELECT E'\uD800x'

**expected**: [E39] ERROR 42601 «invalid Unicode surrogate pair at or near "x"» pos 16 (regress analog)

#### testVectors [96]

**input**: SELECT E'\uD800'

**expected**: [E40] ERROR 42601 «invalid Unicode surrogate pair at or near "'"» pos 16

#### testVectors [97]

**input**: SELECT E'\uD800

**expected**: [E41] ERROR 42601 «invalid Unicode surrogate pair at end of input» pos 16

#### testVectors [98]

**input**: SELECT E'\uD800A'

**expected**: [E42] ERROR 42601 «invalid Unicode surrogate pair at or near "A"» pos 16

#### testVectors [99]

**input**: SELECT E'\uD800\\'

**expected**: [E43] ERROR 42601 «invalid Unicode surrogate pair at or near "\"» pos 16 (regress analog)

#### testVectors [100]

**input**: SELECT E'\uD800\u12'

**expected**: [E44] ERROR 22025 «invalid Unicode escape» pos 16 HINT «Unicode escapes must be \uXXXX or \UXXXXXXXX.»

#### testVectors [101]

**input**: SELECT E'\uD800⟨LF⟩'

**expected**: [E45] ERROR 42601 «invalid Unicode surrogate pair at or near "⟨LF⟩"» pos 16

#### testVectors [102]

**input**: SELECT E'\uD800é'

**expected**:

[E46] ERROR 42601 «invalid Unicode surrogate pair at or near "⟨U+FFFD⟩"» pos 16 (PostgreSQL emits the lone byte 0xC3; derived)

#### testVectors [103]

**input**: SELECT E'\U00110000'

**expected**: [E47] ERROR 42601 «invalid Unicode escape value at or near "\U00110000"» pos 10

#### testVectors [104]

**input**: SELECT E'\u0000'

**expected**: [E48] ERROR 42601 «invalid Unicode escape value at or near "\u0000"» pos 10

#### testVectors [105]

**input**: SELECT E'\0'

**expected**: [E49] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0x00» pos —

#### testVectors [106]

**input**: SELECT E'\xC3\x28'

**expected**: [E50] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc3 0x28» pos —

#### testVectors [107]

**input**: SELECT E'\xE2\x82'

**expected**: [E51] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xe2 0x82» pos —

#### testVectors [108]

**input**: SELECT E'\777'

**expected**: [E52] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xff» pos —

#### testVectors [109]

**input**: SELECT E'\xC0\x80'

**expected**: [E53] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc0 0x80» pos —

#### testVectors [110]

**input**: SELECT E'\xED\xA0\x80'

**expected**: [E54] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xed 0xa0 0x80» pos —

#### testVectors [111]

**input**: SELECT E'é\x80'

**expected**: [E55] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0x80» pos —

#### testVectors [112]

**input**: SELECT E'\xF4\x90\x80\x80'

**expected**: [E56] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xf4 0x90 0x80 0x80» pos —

#### testVectors [113]

**input**: SELECT E'\''

**expected**:

[E57] default options: SCONST=' (no error). With BackslashQuote=Off: ERROR 22P06 «unsafe use of \' in a string literal» pos 8 HINT «Use '' to write quotes in strings. \' is insecure in client-only encodings.»

#### testVectors [114]

**input**: SELECT U&'\0000'

**expected**: [E58] ERROR 42601 «invalid Unicode escape value» pos 11

#### testVectors [115]

**input**: SELECT U&'\061'

**expected**: [E59] ERROR 42601 «invalid Unicode escape» pos 11 HINT «Unicode escapes must be \XXXX or \+XXXXXX.» (regress analog)

#### testVectors [116]

**input**: SELECT U&'\+0061'

**expected**: [E60] ERROR 42601 «invalid Unicode escape» pos 11 HINT «Unicode escapes must be \XXXX or \+XXXXXX.»

#### testVectors [117]

**input**: SELECT U&'\D800'

**expected**: [E61] ERROR 42601 «invalid Unicode surrogate pair» pos 16 (closing quote)

#### testVectors [118]

**input**: SELECT U&'\D800\0041'

**expected**: [E62] ERROR 42601 «invalid Unicode surrogate pair» pos 16

#### testVectors [119]

**input**: SELECT U&'\D800\\'

**expected**: [E63] ERROR 42601 «invalid Unicode surrogate pair» pos 16

#### testVectors [120]

**input**: SELECT U&'\+110000'

**expected**: [E64] ERROR 42601 «invalid Unicode escape value» pos 11

#### testVectors [121]

**input**: SELECT U&"\0000"

**expected**: [E65] ERROR 42601 «invalid Unicode escape value» pos 11

#### testVectors [122]

**input**: SELECT U&'x' UESCAPE '+'

**expected**: [E66] ERROR 42601 «invalid Unicode escape character at or near "'+'"» pos 22 (regress analog)

#### testVectors [123]

**input**: SELECT U&'x' UESCAPE x

**expected**: [E67] ERROR 42601 «UESCAPE must be followed by a simple string literal at or near "x"» pos 22

#### testVectors [124]

**input**: SELECT U&'x' UESCAPE

**expected**: [E68] ERROR 42601 «UESCAPE must be followed by a simple string literal at end of input» pos 21

#### testVectors [125]

**input**: SELECT U&'x' UESCAPE U&'!'

**expected**: [E69] ERROR 42601 «UESCAPE must be followed by a simple string literal at or near "U&'!'"» pos 22

#### testVectors [126]

**input**: SELECT U&'x' UESCAPE N'!'

**expected**: [E70] ERROR 42601 «UESCAPE must be followed by a simple string literal at or near "N"» pos 22

#### testVectors [127]

**input**: SELECT U&'x' UESCAPE 'ab'

**expected**: [E71] ERROR 42601 «invalid Unicode escape character at or near "'ab'"» pos 22

#### testVectors [128]

**input**: SELECT U&'x' UESCAPE 'é'

**expected**: [E72] ERROR 42601 «invalid Unicode escape character at or near "'é'"» pos 22

#### testVectors [129]

**input**: SELECT U&'x' UESCAPE ' '

**expected**: [E73] ERROR 42601 «invalid Unicode escape character at or near "' '"» pos 22

#### testVectors [130]

**input**: SELECT U&'x' UESCAPE 'a'

**expected**: [E74] ERROR 42601 «invalid Unicode escape character at or near "'a'"» pos 22

#### testVectors [131]

**input**: SELECT U&'x' UESCAPE '!'⟨LF⟩'!'

**expected**: [E75] ERROR 42601 «invalid Unicode escape character at or near "'!'⟨LF⟩'!'"» pos 22

#### testVectors [132]

**input**: SELECT U&'x' UESCAPE '!

**expected**: [E76] ERROR 42601 «unterminated quoted string at or near "'!"» pos 22

#### testVectors [133]

**input**: SELECT U&'\0000' 'abc

**expected**: [E77] ERROR 42601 «unterminated quoted string at or near "'abc"» pos 18

#### testVectors [134]

**input**: SELECT U&'\0000' 'abc'

**expected**: [E78] ERROR 42601 «invalid Unicode escape value» pos 11

#### testVectors [135]

**input**: SELECT U&'''\zz'

**expected**:

[E79] ERROR 42601 «invalid Unicode escape» pos 12 HINT «Unicode escapes must be \XXXX or \+XXXXXX.» (cursor 1 left of the backslash)

#### testVectors [136]

**input**: SELECT U&'a'⟨LF⟩'\zz'

**expected**: [E80] ERROR 42601 «invalid Unicode escape» pos 12 HINT «Unicode escapes must be \XXXX or \+XXXXXX.»

#### testVectors [137]

**input**: SELECT U&'''é\zz'

**expected**: [E81] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc3» pos — (F-06: a position inside a character; derived)

#### testVectors [138]

**input**: CREATE NOT 'abc

**expected**: [E82] ERROR 42601 «unterminated quoted string at or near "'abc"» pos 12

#### testVectors [139]

**input**: CREATE FOO 'abc

**expected**: [E83] ERROR 42601 «syntax error at or near "FOO"» pos 8

#### testVectors [140]

**input**: CREATE NOT NULL

**expected**: [E84] ERROR 42601 «syntax error at or near "NOT"» pos 8

#### testVectors [141]

**input**: CREATE NOT 1x

**expected**: [E85] ERROR 42601 «trailing junk after numeric literal at or near "1x"» pos 12

#### testVectors [142]

**input**: CREATE NOT /* x

**expected**: [E86] ERROR 42601 «unterminated /* comment at or near "/* x"» pos 12

#### testVectors [143]

**input**: CREATE FOO /* x

**expected**: [E87] ERROR 42601 «syntax error at or near "FOO"» pos 8

#### testVectors [144]

**input**: CREATE U&'\0000' 'abc'

**expected**: [E88] ERROR 42601 «invalid Unicode escape value» pos 11

#### testVectors [145]

**input**: SELECT 1 2 'abc

**expected**: [E89] ERROR 42601 «syntax error at or near "2"» pos 10

#### testVectors [146]

**input**: SELECT 'a' 'b

**expected**: [E90] ERROR 42601 «unterminated quoted string at or near "'b"» pos 12

#### testVectors [147]

**input**: SELECT 'a' 'b'

**expected**: [E91] ERROR 42601 «syntax error at or near "'b'"» pos 12

#### testVectors [148]

**input**: SELECT 'first line'⟨LF⟩' - next line' /* this comment is not allowed here */⟨LF⟩' - third line'

**expected**: [E92] ERROR 42601 «syntax error at or near "' - third line'"» pos 75 (regress strings.out)

#### testVectors [149]

**input**: SELECT 1 U&'a' UESCAPE '!'

**expected**: [E93] ERROR 42601 «syntax error at or near "U&'a' UESCAPE '!'"» pos 10 (derived)

#### testVectors [150]

**input**: SELECT 1 U&'a'

**expected**: [E94] ERROR 42601 «syntax error at or near "U&'a'"» pos 10

#### testVectors [151]

**input**: SELECT 1 +

**expected**: [E95] ERROR 42601 «syntax error at end of input» pos 11

#### testVectors [152]

**input**: SELECT 1 + -- c

**expected**: [E96] ERROR 42601 «syntax error at end of input» pos 16

#### testVectors [153]

**input**: SELECT 1 /* unterminated

**expected**: [E97] ERROR 42601 «unterminated /* comment at or near "/* unterminated"» pos 10

#### testVectors [154]

**input**: SELECT 1 2 /* x

**expected**: [E98] ERROR 42601 «syntax error at or near "2"» pos 10

#### testVectors [155]

**input**: SELECT 'ä' 'b

**expected**: [E99] ERROR 42601 «unterminated quoted string at or near "'b"» pos 12

#### testVectors [156]

**input**: SELECT '⟨U+1F600⟩' 'b

**expected**: [E100] ERROR 42601 «unterminated quoted string at or near "'b"» pos 12 (UTF-16 index 12; naive UTF-16 pos would be 13)

#### testVectors [157]

**input**: SELECT⟨U+00A0⟩1

**expected**: [E101] ERROR 42601 «syntax error at or near "SELECT⟨U+00A0⟩1"» pos 1

#### testVectors [158]

**input**: SELECT $

**expected**: [E102] ERROR 42601 «syntax error at or near "$"» pos 8

#### testVectors [159]

**input**: SELECT $abc

**expected**: [E103] ERROR 42601 «syntax error at or near "$"» pos 8

#### testVectors [160]

**input**: SELECT 1 \

**expected**: [E104] ERROR 42601 «syntax error at or near "\"» pos 10

#### testVectors [161]

**input**: SELECT 1; SELECT 'x

**expected**: [E105] ERROR 42601 «unterminated quoted string at or near "'x"» pos 18

#### testVectors [162]

**input**: SELEC 1; SELECT 'x

**expected**: [E106] ERROR 42601 «syntax error at or near "SELEC"» pos 1

#### testVectors [163]

**input**: SELECT 1::float(0) 'abc

**expected**: [E107] ERROR 22023 «precision for type float must be at least 1 bit» pos 17 (action runs before 'abc is read; derived)

#### testVectors [164]

**input**: CREATE NOT/*x*/NULL

**expected**: [E108] ERROR 42601 «syntax error at or near "NOT"» pos 8

#### testVectors [165]

**input**: SELECT 1 AS ⟨'A'×64⟩

**expected**: [N01] no error; NOTICE 42622 «identifier "⟨'a'×64⟩" will be truncated to "⟨'a'×63⟩"» pos —; IDENT value ⟨'a'×63⟩

#### testVectors [166]

**input**: SELECT 1 AS ⟨'a'×62⟩é

**expected**: [N02] NOTICE 42622 «identifier "⟨'a'×62⟩é" will be truncated to "⟨'a'×62⟩"»

#### testVectors [167]

**input**: SELECT 1 AS "⟨'A'×64⟩"

**expected**: [N03] NOTICE 42622 «identifier "⟨'A'×64⟩" will be truncated to "⟨'A'×63⟩"» (no downcasing)

#### testVectors [168]

**input**: SELECT 1 AS U&"⟨'a'×63⟩\0042"

**expected**: [N04] NOTICE 42622 «identifier "⟨'a'×63⟩B" will be truncated to "⟨'a'×63⟩"» (after de-escaping)


### planChanges (16)

- Oracle build: WSL now has /usr/bin/pkg-config 2.5.1 ahead of the /mnt/c entries in PATH, plus readline 8.3, ICU 78.2 and zlib dev files. Drop --without-readline and the explicit ICU_CFLAGS/ICU_LIBS workaround and run a plain configure. Stripping /mnt/c from PATH is now optional hygiene.
- Lexer section, input model: the PostgreSQL-visible text is the prefix before the first U+0000 (C-string semantics, as in raw_parser and the oracle). The rest becomes NulTailTrivia plus a library warning. Lone surrogates are treated as U+FFFD with a warning. UTF-8 byte lengths are computed only where PostgreSQL measures bytes: NAMEDATALEN, the UESCAPE strlen, and str_udeescape positions.
- Lexer section, diagnostics: replace 'published when the parser first touches that token' with the ordering key (RaiseIndex, Phase, Sequence), where horizon(k) = k + extra(k) (spec §8). Parser diagnostics must carry Bison's most-recently-read token, never one derived from Peek(n).
- Verification: from `bison -v` on REL_19 gram.y, also derive the set of consistent states (only `$default reduce`). For each ported gram.y action check, record whether Bison reduces before reading the lookahead (example: opt_float `precision for type float must be at least 1 bit` fires before the next token is read).
- Diagnostics: add PgPosition (1-based code points; 0 = none) next to the UTF-16 span. Implement F-06: a str_udeescape location inside a multi-byte char becomes 22021 'invalid byte sequence for encoding "UTF8": …' with no position. NOTICE 42622 is Info severity and never counts as the first error. Add SyntaxTree.PgError.
- Token filter: replace 'U& tokens followed by UESCAPE merge into one token' with this model. TokenData[] stays 1:1 with core_yylex. The U& token is one parser token (ContextualKind IDENT or SCONST). The UESCAPE keyword and escape string carry the UescapeClause flag (ContextualKind None) and are exposed as structured UescapeClauseTrivia. Record the check order: lexer errors of the lookahead/third token, then F-01/F-02, then str_udeescape.
- Lexer, operators: state the rule exactly. First cut at the first embedded /* or -- (offset ≥ 1). Strip ALL trailing +/- (keeping one char) only when no char before the last one is in ~!@#^&|`?%. Then remap 1-char results to self tokens and 2-char results to => >= <= <> !=. Error at 64 chars or more. Require the linear-time run algorithm and a property test against a flex reference model.
- Lexer, strings: add E'' UTF-8 validation. It runs only when saw_non_ascii is set, on a materialised byte buffer (rare path), and reports exactly the bytes min(mblen, remaining, 8) as 22021 with no position. Note that comments inside string-continuation gaps belong to the token, not to trivia; the lazy trivia rescanner must only see real gaps.
- Lexer, dollar quotes: find the closing delimiter with a $-anchored candidate comparison that continues at the closing '$' of a mismatched delimiter. Do not repeatedly search for the opener substring; that keeps the scan O(n) for any tag length.
- Keywords: reject any char ≥ U+0080 before ASCII folding (OrdinalIgnoreCase would match 'lımıt' to LIMIT). Candidate lengths are 2..17. Keep a contiguous SyntaxKind keyword range with category and bare-label tables generated from kwlist.h, plus a 500-entry drift test.
- TokenData: fix the 16-byte layout (ushort Kind, ushort ContextualKind, uint Flags, int Start, int Length) and the flag set: HasLexError, Quoted, EscapeString, DollarQuoted, Continued, DoubledQuote, NeedsDowncase, Truncated, Unterminated, IntegerOverflow, NationalPrefix, HasEscapes, SawNonAsciiEscape, HasUescape, UescapeClause. {other} characters become OtherCharacterToken, which is not a lexer error.
- ParseOptions: add BackslashQuote (On/Off/SafeEncoding; the default SafeEncoding allows \' under UTF8). Document the fixed assumptions: UTF8 server and client encoding, standard_conforming_strings on (forced in PG19), English messages, NAMEDATALEN 64.
- Oracle module: lex_file must return per core token the token code, byte offset, NUL-terminated text length (needed for the 'at or near' text), and ival/str. It must also return the first lexer error with the index of the core token being read. Capture NOTICEs through emit_log_hook. Replace invalid UTF-8 in messages with U+FFFD before output. raw_parser results must include message, SQLSTATE, cursorpos and hint verbatim.
- Stability section: PostgreSQL's raw-parse nesting limit is Bison's default YYMAXDEPTH = 10000, which fails as 'memory exhausted at or near "…"' (42601). There is no check_stack_depth in raw parsing. Use this, measured with the oracle, as the reference for the configurable nesting cap.
- M1 gate: all 168 vectors in this spec run against the oracle first, and the spec is corrected wherever it disagrees (especially the vectors marked derived: E46, E81, E93, E107). The gate also requires 100% token-stream equality on the corpus via lex_file, plus differential fuzzing over lexical fragments (quotes, escapes, $tags, U&/UESCAPE, multibyte characters, surrogates, comments, op runs, number forms).
- Script API: do not reuse this lexer for psql splitting. psqlscan.l differs (psql variables, backslash commands, no errors); at most share character tables.
