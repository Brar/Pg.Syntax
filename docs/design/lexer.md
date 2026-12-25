# PostgreSQL 19 lexer specification for the C# parser

> **Normative** (plan, M0 step 2), except where the real oracle disagrees: then the oracle wins and this file is corrected in the same change. The plan ([`../plan.md`](../plan.md)) wins over this file where they disagree.
>
> Source: workflow results [01-design-lexer](../planning/workflows/pgparser-crosscut-design/agents/01-design-lexer.md), [04-review-lexer](../planning/workflows/pgparser-crosscut-design/agents/04-review-lexer.md). Where the design and a review disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.

**Normative sources.** All of these are from REL_19_STABLE at the pinned `PG_COMMIT` (`5c839a2a08b9b87a349be97371fac6c5a2873b10`, the tag REL_19_0; unchanged since `4a80214270a7`, the commit this design was written against) and are byte-identical on master:
- `src/backend/parser/scan.l`
- `src/backend/parser/parser.c`: `base_yylex`, `check_uescapechar`, `str_udeescape`
- `src/backend/parser/scansup.c`
- `src/include/parser/kwlist.h` (499 keywords, 2..17 chars)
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
- A non-ASCII character's value (its UTF-8 bytes) matters only where PostgreSQL looks at bytes:
  - NAMEDATALEN: identifier byte lengths and the truncation point (§6.1).
  - The UESCAPE `strlen`: a non-ASCII escape character is more than 1 byte, so it fails (§7.2).
  - `str_udeescape` byte offsets, and the byte list of F-06 (§7.4).
  - `E''` validation: the literal's bytes include the raw source text, so source bytes appear in the L-13 byte list (§6.5). `SELECT E'\xC3é'` reports `0xc3 0xc3`; the second byte comes from the source `é`.
  - The L-09 text: PostgreSQL prints only the first UTF-8 byte (§4.9).
  - Keyword candidacy: any char at or above U+0080 makes a word a non-keyword (§4.7).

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
PostgreSQL never sees a lone surrogate. `Encoding.UTF8` replaces it with U+FFFD, but a strict `UTF8Encoding` (`throwOnInvalidBytes: true`) throws, so a lone surrogate may never reach a server at all. Mapping it to U+FFFD is therefore a library choice, not client behaviour: treat a lone surrogate as U+FFFD in byte lengths (3), values and message text, and add one library warning. Lexing decisions are unchanged: it is still at or above U+0080.

## 2. Token kinds (core_yylex output; the parser sees them after the filter in §7)

| gram.y | C# `SyntaxKind` | Source rule | Value (lazy) |
|---|---|---|---|
| `IDENT` | `IdentifierToken` (flag `Quoted` for `"…"`) | non-keyword `{identifier}`, `{xufailed}` (text `u`/`U`), `xd` | normalized string (§6.1) |
| `UIDENT` | `UnicodeIdentifierToken`; the parser sees `IdentifierToken` (§7.2) | `xui` | de-escaped, then truncated (§7.4) |
| `ICONST` | `IntegerLiteralToken` | dec/hex/oct/bin with value at most 2^31-1; also the prefix kept by `{numericfail}` | `int` |
| `FCONST` | `NumericLiteralToken` | `{numeric}`, `{real}`, overflowed integers | source text verbatim |
| `SCONST` | `StringLiteralToken` (flags `EscapeString`, `DollarQuoted`) | `xq`, `xe`, `xdolq` | §6.4 |
| `USCONST` | `UnicodeStringLiteralToken`; the parser sees `StringLiteralToken` (§7.2) | `xus` | §7.4 |
| `BCONST` / `XCONST` | `BitStringLiteralToken` / `HexStringLiteralToken` | `xb` / `xh` | `"b"`/`"x"` + raw content (not validated) |
| `Op` | `OperatorToken` | `{operator}` | text |
| `PARAM` | `ParameterToken` | `{param}` | `int` |
| `TYPECAST` `DOT_DOT` `COLON_EQUALS` `EQUALS_GREATER` `LESS_EQUALS` `GREATER_EQUALS` `NOT_EQUALS` | `ColonColonToken` `DotDotToken` `ColonEqualsToken` `EqualsGreaterToken` `LessEqualsToken` `GreaterEqualsToken` `NotEqualsToken` (text `<>` or `!=`) | fixed rules and operator trimming | — |
| `, ( ) [ ] . ; : + - * / % ^ < > =` | `CommaToken` … `EqualsToken` | `{self}` or operator trimming | — |
| any other char code | `OtherCharacterToken` | `{other}`, and `{dolqfailed}` (`$`) | — |
| 499 keywords | `AbortKeyword` … `ZoneKeyword` (one contiguous range) | `ScanKeywordLookup` in the active keyword table (§9.8); `{xnstart}` gives `NcharKeyword` with text `N`, or IDENT `n` if the active table has no `nchar` | canonical lower-case keyword |
| `FORMAT_LA NOT_LA NULLS_LA WITH_LA WITHOUT_LA` | parser kind only: the `Lookahead` flag bit on the FORMAT/NOT/NULLS_P/WITH/WITHOUT token | the filter | — |
| `MODE_TYPE_NAME`, `MODE_PLPGSQL_EXPR`, `MODE_PLPGSQL_ASSIGN1..3` | virtual (not in the text) | `RawParseMode` | — |
| 0 | `EndOfFileToken` | `<<EOF>>` | — |

`OtherCharacterToken` covers `\ { } $`, U+0001–0008, U+000E–001F and U+007F. gram.y has no such terminal, so Bison treats it as YYUNDEF and reports a syntax error at it.

**Trivia kinds:**
- `WhitespaceTrivia`
- `EndOfLineTrivia`: `\r\n` (one item), `\n` or `\r`. No other character is a line terminator; U+0085, U+2028 and U+2029 are identifier characters (§1.1).
- `SingleLineCommentTrivia`
- `MultiLineCommentTrivia` (nested, possibly unterminated)
- `NulTailTrivia`
- `UescapeClauseTrivia` (§7.6)
- `SkippedTokensTrivia` (from the parser)

**TokenFlags:** `HasLexError`, `Quoted`, `EscapeString`, `DollarQuoted`, `Continued`, `DoubledQuote`, `NeedsDowncase`, `Truncated`, `Unterminated`, `IntegerOverflow`, `NationalPrefix`, `HasEscapes`, `SawNonAsciiEscape`, `HasUescape`, `UescapeClause`.
- `TokenData.Flags` is a `ushort` (§9.1). It also holds the filter's `Lookahead` bit (§7.1) and the parser's `Skipped` and `AsName` bits (`AsName`: a keyword eaten in a name slot, so `SyntaxToken.Kind` is `IdentifierToken`; [`syntax-tree.md`](syntax-tree.md) §1.4, §1.11). *(AsName added in M0 step 2 to match syntax-tree.md.)*
- So five of these flags are derived from Kind and the token's first characters instead of being stored:
  - `Quoted`: IDENT text starts with `"`;
  - `EscapeString`: SCONST text starts with `E` or `e`;
  - `DollarQuoted`: SCONST text starts with `$`;
  - `NationalPrefix`: an `NcharKeyword` token of length 1;
  - `HasUescape`: the next core token has `UescapeClause` (and `Aux` holds the escape character, §7.6).
- The other ten are stored.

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
| `n/N` + `'` | a 1-char `NCHAR` keyword token (IDENT `n` if the active keyword table has no `nchar`); the `'` then starts a plain string | `{xnstart}` + `yyless(1)` |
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
- `/*/*/` is an opener followed by a nested opener: each `*` belongs to a `/*`, because `yyless(2)` re-exposes the second `/*` inside the comment. Depth 1 remains, so `SELECT /*/*/ 1` raises L-01.
- `--` inside a comment is plain text: `SELECT /* -- */ 1` is `SELECT 1`.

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
| `0x_1F` | ICONST 31 (`_` may follow the prefix) |
| `0x__1` | junk |
| `0x0o` | junk (regress) |

**B. Decimal: a digit, or `.` followed by a digit** (for a leading dot, skip the integer part):
```
e1 = DecIntEnd(p); clean = e1; kind = Integer; group = p             // group: start of the clean match's last digit group
junk = IdentStart(s[e1]) ? IdentRunEnd(e1) : none                    // integer_junk
if s[e1]=='.':
    if s[e1+1]=='.': return Integer[p,e1)                             // numericfail: "1..10" = 1 .. 10
    e2 = IsDigit(s[e1+1]) ? DecIntEnd(e1+1) : e1+1                    // numeric
    clean = e2; kind = Numeric; group = e1+1                          // fraction digits (empty after "1.")
    junk = IdentStart(s[e2]) ? IdentRunEnd(e2) : none                 // numeric_junk
if s[clean] in "eE":
    k = clean+1
    if s[k] in "+-":
        if !IsDigit(s[k+1]): return L-18 on [p,k+1)                   // realfail (always longer than the junk "…e")
        k++
    else if !IsDigit(s[k]): goto done                                 // "1e", "1.5e": only junk can match
    e3 = DecIntEnd(k); clean = e3; kind = Real; group = k             // exponent digits
    if IdentStart(s[e3]): junk = max(junk, IdentRunEnd(e3))           // real_junk
done:
if s[clean]=='$' and s[group..clean) contains '_':                   // a shorter clean prefix plus an identifier
    junk = max(junk, IdentRunEnd(clean))                              // that starts at that '_' and runs through '$'
if junk > clean: L-18 on [p,junk)                                    // on equal length the clean rule wins
else: Integer gives ICONST, or FCONST on int32 overflow (§6.2); Numeric and Real give FCONST
```

The `$` rule is needed because `_` is in `ident_start` and both digits and `$` are in `ident_cont`. In `{integer_junk}`, `{numeric_junk}` and `{real_junk}`, flex can end the last `{decinteger}` early and start the `{identifier}` at an `_` inside the last digit group (`1_0$` is `1` + `_0$`). When the clean match is followed by `$`, that match is longer than the clean rule. A digit never follows a clean match, so `$` is the only `ident_cont` follower that is not `IdentStart` and needs this rule. Prefixed literals (A) are unaffected, because `Ljunk` already spans `$`. `$n` is unaffected, because parameters never contain `_`.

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
| `1_0$`, `.5_0$`, `1e+1_0$`, `1.5e-5_0$`, `1_0$1`, `1_0$$x$$` | junk through the end of the identifier run: `1_0$`, `.5_0$`, …, `1_0$$x$$` |
| `1_0.$`, `1_0e+5$` | FCONST then `$` (no `_` in the last digit group) |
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
  - Validation (`pg_verifymbstr`) runs only once continuation has failed, when the token ends. An unterminated string therefore raises L-04, whatever bytes it holds: `SELECT E'\xff'⟨LF⟩'abc` is L-04, not L-13.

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
  - For a char at or above U+0080, PostgreSQL prints only its first UTF-8 byte (`<xeu>.` matches one byte). Render this as U+FFFD; `SELECT E'\uD800😀'` prints the lone byte 0xF0.
  - `E'\uD800'` fails at the quote, so a surrogate pair cannot span segments: `SELECT E'\uD800'⟨LF⟩'\uDC00'` is L-09 at or near `'`. `U&''` strings differ (§7.4).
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
- `<text>` runs from `*yylloc` to the first NUL. flex NUL-terminates the **current match**, so the text runs from `*yylloc` to the end of the current match.
  - `*yylloc` is normally the token start (`SET_YYLLOC()` in the rule that starts the token), so:
    - A single-rule token or an error rule prints the match.
    - An error in a later rule of a multi-rule token prints from the token start through the current match (for example `""`).
    - `<<EOF>>` rules print from the token start to the end of input.
  - Exceptions: `<xe>{xeunicode}`, `<xeu>{xeunicode}`, `<xeu>.`, `<xeu>\n`, `<xeu><<EOF>>` and `{xeunicodefail}` re-point `*yylloc` at the escape or the offending byte before they raise.
    - L-08, L-09 and L-11 therefore print only that escape or byte (or `at end of input`), and L-10's position is the `\`.
    - `SELECT E'ab\uDC00'` gives `at or near "\uDC00"` pos 12, not `"E'ab\uDC00"`.
  - L-12 is the exception the other way: its `*yylloc` stays at the token start, and it prints no text.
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
| A-01 | `invalid memory alloc request size 1073741824` | XX000 | none | — | |

A-01 (decided by the user, 2026-11-05) reproduces PostgreSQL's literal-buffer limit. scan.l's `addlit` and `addlitchar` grow the buffer to the next power of two that holds the literal plus its NUL, so once a literal's buffered bytes would reach 2^29 = 536,870,912, the next size (2^30) exceeds `MaxAllocSize` and `repalloc` raises A-01. Buffered bytes are the UTF-8 bytes appended to `literalbuf`: E'' escapes already decoded, doubled quotes collapsed, across all continuation segments. The error is an `elog` at that literal, without a cursor position.

Confirmed on PostgreSQL 19.0 on 2026-12-04 (M1), with 27 inputs of 512 MiB each; they are too large for the golden files, so `LiteralLimitTests` runs the same inputs with a lowered limit and one at the real size:
- A literal of 2^29 - 1 bytes passes and one of 2^29 fails, for plain, escape, bit, hexadecimal and dollar-quoted strings and for quoted identifiers (`U&` forms included).
- The bytes are those of the value: a doubled quote is one, an escape is what it stands for (`\x41` one, a surrogate pair of two escapes four), U+20AC is three, and the segments of a continued string count together. A bit or hexadecimal string has its leading `b` or `x` in the buffer, so its text may have 2^29 - 2 characters.
- Timing: the error is raised when the piece that reaches the limit is added, so it comes before `unterminated quoted string` and before the byte check of an escape string (L-13), which both happen at the end. Against an escape error (L-08 to L-12) whichever is met first wins; an escape with an error adds nothing to the buffer, so it never reaches the limit itself.
- A syntax error before the literal comes first, as with every lexer error (§8).

N-01 and N-02 have severity Notice and never count as the first error. They are reported only if PostgreSQL would reach them (§8.3).

These are unreachable under the assumptions above:
- `unhandled previous state in xqs`
- the `hexval` elog
- `pg_unicode_to_server` errors
- flex fatal errors
- a query of 1 GiB or more: PostgreSQL cannot receive one, so it is outside the input domain and parses normally, with no compatibility promise (decided by the user, 2026-11-05). The literal-buffer limit, by contrast, is reproduced (A-01).

### 5.3 Recovery tokens (our extension; PostgreSQL stops at the first error)

| Error | What the lexer produces |
|---|---|
| Unterminated (L-01..L-06) | Tokens or trivia run to the end, marked `Unterminated`. When recovery reads a text again because a quote is missing ([syntax-tree.md](syntax-tree.md) §4.9), it names a literal or quoted identifier (`QuoteRepair`) that ends at the end of a line or at a certain place instead, marked `Unterminated` and `HasLexError`, without a diagnostic; or a quote that begins no literal, which is an `OtherCharacterToken` with `HasLexError` and `Skipped`. |
| L-07 | IDENT with value "". |
| Escape errors | The string continues. U+FFFD replaces the bad escape, except L-10 skips the matched chars. |
| L-13 | String token; invalid sequences become U+FFFD. |
| L-14..L-18 | A token of the nominal kind spanning the match, with `HasLexError`. |
| F-01..F-06 | The U& token keeps its parser kind (IDENT or SCONST) and is decoded with `\` or best effort. |

All error diagnostics are kept, and §8 orders them. The plan's diagnostic cap may drop diagnostics keyed after the first error, never one keyed at or before it. NOTICEs that PostgreSQL would not reach are dropped (§8.3).

## 6. Values

### 6.1 Identifiers and keywords
- **Unquoted:** fold only `A`–`Z`. `ÄBC` becomes `Äbc` and `Straße` becomes `straße`.
- **Quoted:** as written, with `""` collapsed to `"`.
- **Truncation:** at 64 UTF-8 bytes or more, keep the longest prefix of whole code points that fits in 63 bytes (`pg_mbcliplen`). Emit N-01 with the full (downcased) value and the prefix.
- **Keywords:** the value is the canonical keyword and is never truncated.
- `{xufailed}` gives the value `u`. An `N'` prefix gives `nchar` with the text `N` (IDENT `n` if the active keyword table has no `nchar`, §2).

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
| `E'\400'` | `0x00` (an octal escape overflows to NUL) |
| `E'\xC3\x28'` | `0xc3 0x28` |
| `E'\xC3é'` | `0xc3 0xc3` (the second byte comes from the source `é`) |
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

The filter records a replacement as the `Lookahead` flag bit on the token (§2). The parser's kind view maps a flagged NOT, NULLS_P, WITH, WITHOUT or FORMAT to its `_LA` kind.

### 7.2 UIDENT/USCONST at core index k
These steps run in order; each one can raise, and PostgreSQL stops at the first error.
1. Read core token k+1. Its lexer errors surface here.
2. If token k+1 is the UESCAPE keyword:
   1. Read core token k+2. Its lexer errors surface here.
   2. If token k+2 is not an SCONST (plain, `E''` or `$$`; not U&, B, X, the NCHAR of `N'`, EOF or anything else): raise **F-01** at token k+2.
   3. If its value is not exactly 1 byte (the empty `''` and a non-ASCII char included), or `check_uescapechar` rejects it: raise **F-02** at token k+2.
   4. Otherwise tokens k+1 and k+2 are consumed, and no lookahead remains.
3. If there was no UESCAPE, the escape character is `\` and token k+1 stays as the lookahead.
4. Run `str_udeescape`, which can raise F-03..F-06.
5. UIDENT becomes IDENT (truncated, with N-02). USCONST becomes SCONST.

### 7.3 `check_uescapechar`
- Invalid: `0-9 a-f A-F + ' "`, space, `\t \n \r \v \f`.
- Every other single byte is valid, including control chars and `\`.

### 7.4 `str_udeescape`
It runs on the lexer's **literal**: doubled quotes collapsed and continuation segments joined, so `U&'\00'⟨LF⟩'41'` gives `A`, and a surrogate pair may span segments: `U&'\D800'⟨LF⟩'\DC00'` gives U+10000 (unlike `E''`, §4.9). Track the UTF-8 byte offset `o` of each literal char.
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
- When a U& token has a clause, the clause tokens k+1 and k+2 (if consumed) get the flag `UescapeClause`, and the U& token's `Aux` holds the escape character.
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

The virtual `MODE_*` token of a non-default `RawParseMode` is not a core token. `base_yylex` returns it from the preset lookahead without calling core_yylex, so its horizon is −1, and the first core token is index 0.

### 8.3 Ordering key
This replaces "published when first touched". Each diagnostic gets a key `(RaiseIndex, Stage, Sequence)`:

| Source | Key |
|---|---|
| Lexer diagnostic of core token j (L-01 attaches to EOF; N-01 included) | `(j, 0, seq)` |
| Filter diagnostic of a U& token k (N-02 included) | `(horizon(k), 1, seq)` |
| Parser diagnostic raised while Bison's most recently read token is k | `(horizon(k), 2, seq)` |

Sort ascending, with `seq` being the raise order (stable). The first error after sorting is PostgreSQL's error.

**NOTICEs.** PostgreSQL emits N-01 and N-02 only for tokens it actually lexes, and only before its error. The eager lexer also produces NOTICEs past that point. So a NOTICE is reported only if its key is smaller than the first error's key; the others are dropped. Without an error, every NOTICE is reported. Example: `SELECT 1 2 ⟨'a'×64⟩` reports the syntax error at `2` and no NOTICE.

| Input | Keys compared | First diagnostic |
|---|---|---|
| `CREATE NOT 'abc` | lexer (2,0) vs syntax (2,2) | `unterminated quoted string` @12 |
| `CREATE FOO 'abc` | syntax (1,2) vs lexer (2,0) | `syntax error at or near "FOO"` |
| `SELECT U&'\0000' 'abc'` | filter (2,1) vs syntax (2,2) | the filter error |
| `SELECT U&'\0000' 'abc` | lexer (2,0) | the lexer error |
| `SELECT 1::float(0) 'abc` | action (6,2) vs lexer (7,0) | 22023 |

### 8.4 What the parser must do
- **Never derive the RaiseIndex from Peek(n).** Use the token Bison would hold at that moment.
- **For action errors, generate the consistent-state set** from the oracle build's `gram.output` (`--report=state,solved`; states whose only action is `$default reduce`). Use RaiseIndex = horizon(last shifted token) when Bison reduces without a lookahead.
  - Each check is keyed by (production, alternative) as `Lookahead` or `LastShifted`. Where Bison reduces a rule in both kinds of state, the key is per call site (plan: trigger policy).
- **For `parser_yyerror` inside actions,** the position and text come from the most recently returned token, with the truncation rules in §7.5.

## 9. C# implementation outline

### 9.1 Types
```csharp
public enum SyntaxKind : ushort { /* generated from the append-only kind manifest */ }
[Flags] internal enum TokenFlags : ushort { /* §2 */ }
[StructLayout(LayoutKind.Sequential)]
internal struct TokenData { public int Start, Length; public SyntaxKind Kind; public TokenFlags Flags; public int Aux; } // 16 bytes
internal readonly record struct LexDiagnostic(PgDiagnosticCode Code, int RaiseIndex, LexStage Stage, int Sequence,
    int Position /*UTF-16, -1 none*/, int NearStart, int NearLength /*-1 end of input, -2 none*/, int Arg);
internal sealed class LexedText(string text, int visibleEnd, TokenData[] tokens, LexDiagnostic[] diagnostics) {
    public PgPositionMap Positions => field ??= new(text, visibleEnd);           // C# 14 field keyword
}
```
- Both enums need their explicit `ushort` base: with the default `int` base, `TokenData` is 20 bytes. A unit test pins `Unsafe.SizeOf<TokenData>() == 16`.
- There is no stored ContextualKind. The parser's kind is derived:
  - the `Lookahead` bit gives the `_LA` kinds (§7.1);
  - UIDENT and USCONST always become IDENT and SCONST (§7.2);
  - clause tokens carry `UescapeClause` and are skipped (§7.6).
- `Aux` holds the matching bracket's index, the ICONST or PARAM value, or the U& token's UESCAPE character (§7.6, §9.9, §9.11); otherwise 0.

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
      case CharClass.PrefixN when At(start + 1) == '\'': EmitNchar(start); break;   // {xnstart}: NCHAR, or IDENT "n" (§9.8)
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

`ScanNumber` also records where the last digit group of the clean match starts (integer, fraction or exponent digits) and whether that group contains an `_`. It needs both for the `$` rule of §4.5B. An ICONST's value goes into `Aux`.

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
The keyword table is a lexer parameter: the lexer runs over any `KeywordTable` (plan, M1), and `{xnstart}` consults the active table. The SQL parser uses the table generated from `vendor/postgresql/kwlist.h`.

Use a generated `FrozenDictionary<string, SyntaxKind>` from kwlist.h, with `GetAlternateLookup<ReadOnlySpan<char>>()`. The lookup is allocation-free:
1. Reject lengths outside 2..17.
2. Fold ASCII into `stackalloc char[17]`; return false on any char at or above 0x80.
3. Look up the folded span.

Category and bare-label data come from `ReadOnlySpan<byte>` tables indexed by `kind - FirstKeyword`. A drift test derives the expected count (499 at `PG_COMMIT`) and the table contents from `vendor/postgresql/kwlist.h`, not from a constant, and compares the generated tables with them.

### 9.9 Filter pass
One linear pass over `TokenData[]`:
- Set the `Lookahead` flag bit (§7.1).
- Process U& tokens (§7.2–§7.4): validate the clause, compute F-* positions with `ResolveByteOffsetInToken`, mark clause tokens, and store the escape character in the U& token's `Aux`.
- Write the index of each `(`, `)`, `[` and `]` token's partner into its `Aux` (−1 if unmatched), using a pooled int stack. The same pass records the depth of the brackets, which the preselection of the large stack reads (syntax-tree.md §5.1). It does not count prefix operators.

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
- `int`: ICONST and PARAM values are computed while lexing (§6.2) and stored in `Aux`.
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
- **A `[Union]` value type for `SyntaxToken.Value`, without boxing:** the plan's `TokenValue` union (int / numeric text / string / bit string), which is a proposal (P) not yet confirmed by the user.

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
- **Oracle replay.** The oracle's `pgo_lex` replays them and the whole corpus: core token codes, offsets, NUL-terminated text lengths and lvals, plus the first lexer error together with the index of the core token being read.
- **Reference-model fuzzing.** A test-only "flex reference model" (each scan.l rule as a longest-match function, picked by max length then rule order, with the same `yyless` actions) is fuzzed against the production lexer on random strings.
  - The model is a literal translation of the scan.l regexes, not a hand-derived procedure like §4. Otherwise it repeats the procedures' mistakes.
  - The strings are built from quotes, `\`-escapes, `$`-tags, digits, `_`, `e`, `+-` runs, op runs, `/*`, `--`, newlines, `U&` with or without UESCAPE, multibyte characters and surrogates.
  - The alphabet must put `_` and `$` next to digits; the `$` rule of §4.5B is invisible otherwise.
- **Differential fuzzing.** The same generator runs in batches against the oracle, with `_`/`$`/digit-heavy alphabets plus dedicated `E''` escape (xe/xeu) and U&/UESCAPE generators. The review checked those two areas by reading only.

## 11. Other requirements from the plan

These plan requirements concern the lexer but are specified elsewhere:
- **Script mode** (plan: "Script API"): an optional script-mode lexer flag recognizes the psql variable references
  `:var`, `:'var'`, `:"var"` and `:{?var}`. It is off when parsing SQL; the psql-19 emulator shares this lexer's
  character tables but not its rules.
- **Literal routines over a sink** (plan: M1 and "Pluggable procedural languages"): the routines that decode strings,
  identifiers and escapes are generic over a struct sink, so the same code later builds `StringConstantDecoder`
  results and `SourceMap`s without allocating per token.
- **PL/pgSQL keyword oracle** (plan: M1): a token oracle for PL/pgSQL's reserved-keyword list, used later by the
  PL/pgSQL plugin (M10b), which runs this lexer over its own `KeywordTable`.

## Appendix: test vectors

Inputs are JSON string literals with escapes, written in the vector notation of §10.1 (for example `⟨LF⟩`, `⟨NUL⟩`, `⟨'<'×64⟩`), which M0 step 6 expands. M0 step 6 re-records every vector on the real oracle; where the oracle disagrees, the oracle wins.

**Recorded on 2026-12-03** against PostgreSQL 19.0 (`REL_19_0`) by `OracleRunner vectors`: 190 of the 193 vectors are in `tests/Pg.Syntax.Tests/Oracle/lexer.pgo` with the full dumps of the core and the filtered token stream, and in `vectors.pgo`. LV-055, LV-056 and LV-060 contain U+0000 or a lone surrogate, which cannot reach PostgreSQL; they stay tests of this library's own behaviour (§1.3, §1.4).
- Every expected error is PostgreSQL's: SQLSTATE, message, position and hint.
- Every expected token stream is PostgreSQL's, as far as the vector writes it: token kinds in order, and the text and the value wherever the vector gives them.
- Every expected NOTICE is PostgreSQL's.
- No vector had to be corrected, including those marked "derived in M0 step 2". The recorded dumps are now the expectation that tests use.

- **LV-001** · input `"SELECT 1"`  
  expected: `[T01] SELECT⟦SELECT⟧ ICONST⟦1⟧=1 EOF(pos 9)`
- **LV-002** · input `"select A.b, \"X\"\"y\" FROM t;"`  
  expected: `[T02] SELECT⟦select⟧ IDENT⟦A⟧=a '.' IDENT⟦b⟧=b ',' IDENT⟦"X""y"⟧=X"y FROM⟦FROM⟧ IDENT⟦t⟧=t ';' EOF`
- **LV-003** · input `"1..10"`  
  expected: `[T03] ICONST⟦1⟧=1 DOT_DOT⟦..⟧ ICONST⟦10⟧=10 EOF`
- **LV-004** · input `"1...2"`  
  expected: `[T04] ICONST⟦1⟧=1 DOT_DOT⟦..⟧ FCONST⟦.2⟧ EOF`
- **LV-005** · input `"1.5e+3 .5 5. 1e5 1.e5 1_000. 1_000.5e0_1"`  
  expected: `[T05] FCONST⟦1.5e+3⟧ FCONST⟦.5⟧ FCONST⟦5.⟧ FCONST⟦1e5⟧ FCONST⟦1.e5⟧ FCONST⟦1_000.⟧ FCONST⟦1_000.5e0_1⟧ EOF (FCONST value = source text)`
- **LV-006** · input `"2147483647 2147483648 0x7FFFFFFF 0x80000000 0o17 0B101 0x1EEE_FFFF 00 0_1"`  
  expected: `[T06] ICONST=2147483647 FCONST⟦2147483648⟧ ICONST⟦0x7FFFFFFF⟧=2147483647 FCONST⟦0x80000000⟧ ICONST⟦0o17⟧=15 ICONST⟦0B101⟧=5 ICONST⟦0x1EEE_FFFF⟧=518979583 ICONST⟦00⟧=0 ICONST⟦0_1⟧=1 EOF`
- **LV-007** · input `"0x1e+5 0x1.5"`  
  expected: `[T07] ICONST⟦0x1e⟧=30 '+' ICONST⟦5⟧ ICONST⟦0x1⟧=1 FCONST⟦.5⟧ EOF`
- **LV-008** · input `"_1_000.5"`  
  expected: `[T08] IDENT⟦_1_000⟧ FCONST⟦.5⟧ EOF (regress: SELECT _1_000.5 → syntax error at or near ".5")`
- **LV-009** · input `"1_000..5 1.2.3"`  
  expected: `[T09] ICONST⟦1_000⟧=1000 DOT_DOT ICONST⟦5⟧ FCONST⟦1.2⟧ FCONST⟦.3⟧ EOF`
- **LV-010** · input `"a+-b a!=-1 a<>-1 a>=-1"`  
  expected: `[T10] IDENT '+' '-' IDENT IDENT Op⟦!=-⟧ ICONST IDENT NOT_EQUALS⟦<>⟧ '-' ICONST IDENT GREATER_EQUALS⟦>=⟧ '-' ICONST EOF`
- **LV-011** · input `"2^-1 2%-1 2*-1"`  
  expected: `[T11] ICONST Op⟦^-⟧ ICONST ICONST Op⟦%-⟧ ICONST ICONST '*' '-' ICONST EOF`
- **LV-012** · input `"x->>'k' a@-b a-|-b a?-b"`  
  expected: `[T12] IDENT Op⟦->>⟧ SCONST⟦'k'⟧=k IDENT Op⟦@-⟧ IDENT IDENT Op⟦-|-⟧ IDENT IDENT Op⟦?-⟧ IDENT EOF`
- **LV-013** · input `"a=>-b =<- <<<<-"`  
  expected: `[T13] IDENT EQUALS_GREATER⟦=>⟧ '-' IDENT Op⟦=<⟧ '-' Op⟦<<<<⟧ '-' EOF`
- **LV-014** · input `"<= >= <> != => < > = <=> !== |/ ||/ @@ <<= */ ! ~"`  
  expected: `[T14] LESS_EQUALS GREATER_EQUALS NOT_EQUALS⟦<>⟧ NOT_EQUALS⟦!=⟧ EQUALS_GREATER '<' '>' '=' Op⟦<=>⟧ Op⟦!==⟧ Op⟦|/⟧ Op⟦||/⟧ Op⟦@@⟧ Op⟦<<=⟧ Op⟦*/⟧ Op⟦!⟧ Op⟦~⟧ EOF`
- **LV-015** · input `"+/*c*/- @--c⟨LF⟩1 a-/**/-b"`  
  expected: `[T15] '+' '-' Op⟦@⟧ ICONST⟦1⟧ IDENT⟦a⟧ '-' '-' IDENT⟦b⟧ EOF (comments are trivia)`
- **LV-016** · input `"- -1 +-+-"`  
  expected: `[T16] '-' '-' ICONST⟦1⟧ '+' '-' '+' '-' EOF`
- **LV-017** · input `"x::int4 a:=1 ::: ::="`  
  expected: `[T17] IDENT TYPECAST⟦::⟧ IDENT⟦int4⟧ IDENT COLON_EQUALS⟦:=⟧ ICONST TYPECAST ':' TYPECAST '=' EOF`
- **LV-018** · input `". .. ... (,)[;]"`  
  expected: `[T18] '.' DOT_DOT DOT_DOT '.' '(' ',' ')' '[' ';' ']' EOF`
- **LV-019** · input `"⟨'<'×63⟩-"`  
  expected: `[T19] Op⟦⟨'<'×63⟩⟧ '-' EOF (63 < NAMEDATALEN)`
- **LV-020** · input `"$1 $23 $0 $01"`  
  expected: `[T20] PARAM⟦$1⟧=1 PARAM⟦$23⟧=23 PARAM⟦$0⟧=0 PARAM⟦$01⟧=1 EOF`
- **LV-021** · input `"$$a$$ $tag$x$tag$ $_$ $ $_$ $é$q$é$"`  
  expected: `[T21] SCONST⟦$$a$$⟧=a SCONST⟦$tag$x$tag$⟧=x SCONST⟦$_$ $ $_$⟧=« $ » SCONST⟦$é$q$é$⟧=q EOF`
- **LV-022** · input `"$a$x$b$y$a$"`  
  expected: `[T22] SCONST⟦$a$x$b$y$a$⟧=x$b$y EOF`
- **LV-023** · input `"$abc $ $("`  
  expected: `[T23] OTHER⟦$⟧ IDENT⟦abc⟧ OTHER⟦$⟧ OTHER⟦$⟧ '(' EOF ({dolqfailed} returns only '$')`
- **LV-024** · input `"$1$$x$$ a$$b a$1"`  
  expected: `[T24] PARAM⟦$1⟧=1 SCONST⟦$$x$$⟧=x IDENT⟦a$$b⟧ IDENT⟦a$1⟧ EOF`
- **LV-025** · input `"E'a\\nb\\x41\\101A\\U00000041\\q'"`  
  expected: `[T25] SCONST=«a⟨LF⟩bAAAAq» EOF`
- **LV-026** · input `"E'\\'' e'\\\\' E'\\x' E'\\8\\5000'"`  
  expected: `[T26] SCONST⟦E'\''⟧=' SCONST⟦e'\\'⟧=\ SCONST⟦E'\x'⟧=x SCONST⟦E'\8\5000'⟧=8@0 EOF (default backslash_quote; \500 = 0x140 & 0xFF = '@')`
- **LV-027** · input `"E'😀' E'\\U0001F600'"`  
  expected: `[T27] SCONST=⟨U+1F600⟩ SCONST=⟨U+1F600⟩ EOF`
- **LV-028** · input `"E'\\xC3'⟨LF⟩'\\xA9'"`  
  expected: `[T28] SCONST=é EOF (one token; bytes C3 A9 validated after concatenation)`
- **LV-029** · input `"'it''s' ''''"`  
  expected: `[T29] SCONST⟦'it''s'⟧=it's SCONST⟦''''⟧=' EOF`
- **LV-030** · input `"'a'⟨LF⟩'b'"`  
  expected: `[T30] SCONST⟦'a'⟨LF⟩'b'⟧=ab EOF`
- **LV-031** · input `"'a' 'b'"`  
  expected: `[T31] SCONST=a SCONST=b EOF`
- **LV-032** · input `"'a' -- c⟨LF⟩'b'"`  
  expected: `[T32] SCONST⟦'a' -- c⟨LF⟩'b'⟧=ab EOF (comment is part of the token)`
- **LV-033** · input `"'a'⟨LF⟩-- c⟨LF⟩  'b'"`  
  expected: `[T33] SCONST=ab EOF (one token)`
- **LV-034** · input `"'a' /* c */⟨LF⟩'b'"`  
  expected: `[T34] SCONST=a SCONST=b EOF`
- **LV-035** · input `"'a'⟨CR⟩⟨LF⟩'b' 'c'--x⟨LF⟩'d'"`  
  expected: `[T35] SCONST=ab SCONST=cd EOF`
- **LV-036** · input `"B'1010' X'1F' b'' x'zz'"`  
  expected: `[T36] BCONST⟦B'1010'⟧=b1010 XCONST⟦X'1F'⟧=x1F BCONST⟦b''⟧=b XCONST⟦x'zz'⟧=xzz EOF`
- **LV-037** · input `"B'10'⟨LF⟩'01' X'1F''2'"`  
  expected: `[T37] BCONST=b1001 XCONST⟦X'1F'⟧=x1F SCONST⟦'2'⟧=2 EOF (no '' doubling in B''/X'')`
- **LV-038** · input `"N'abc' n 'x' xN'a'"`  
  expected: `[T38] NCHAR⟦N⟧ SCONST⟦'abc'⟧=abc IDENT⟦n⟧ SCONST⟦'x'⟧ IDENT⟦xN⟧=xn SCONST⟦'a'⟧ EOF`
- **LV-039** · input `"U&'d\\0061t\\+000061'"`  
  expected: `[T39] core: USCONST EOF ⇒ SCONST=data EOF (regress)`
- **LV-040** · input `"U&'d!0061t\\+000061' UESCAPE '!'"`  
  expected: `[T40] core: USCONST UESCAPE SCONST⟦'!'⟧ EOF ⇒ SCONST=dat\+000061 EOF (regress)`
- **LV-041** · input `"U&\"d\\0061t\\+000061\" U&\"\\\" UESCAPE '!'"`  
  expected: `[T41] ⇒ IDENT=data IDENT=\ EOF (regress)`
- **LV-042** · input `"U&' \\' UESCAPE '!'"`  
  expected: `[T42] ⇒ SCONST=« \» EOF (regress "tricky")`
- **LV-043** · input `"U&'\\0041' UESCAPE '\\' U&'a' uescape $$!$$ U&'!0041' UESCAPE E'!'"`  
  expected: `[T43] ⇒ SCONST=A SCONST=a SCONST=A EOF`
- **LV-044** · input `"U&'\\00'⟨LF⟩'41'"`  
  expected: `[T44] ⇒ SCONST=A EOF (escape spans the continuation)`
- **LV-045** · input `"u&x U& 'y'"`  
  expected: `[T45] IDENT⟦u⟧=u Op⟦&⟧ IDENT⟦x⟧ IDENT⟦U⟧=u Op⟦&⟧ SCONST⟦'y'⟧ EOF`
- **LV-046** · input `"NOT IN NOT BETWEEN NOT LIKE NOT ILIKE NOT SIMILAR NOT x NOT NOT IN"`  
  expected: `[T46] ⇒ NOT_LA IN_P NOT_LA BETWEEN NOT_LA LIKE NOT_LA ILIKE NOT_LA SIMILAR NOT IDENT NOT NOT_LA IN_P EOF`
- **LV-047** · input `"NULLS FIRST NULLS LAST NULLS x WITH TIME WITH ORDINALITY WITH x WITHOUT TIME WITHOUT x FORMAT JSON FORMAT x"`  
  expected: `[T47] ⇒ NULLS_LA FIRST_P NULLS_LA LAST_P NULLS_P IDENT WITH_LA TIME WITH_LA ORDINALITY WITH IDENT WITHOUT_LA TIME WITHOUT IDENT FORMAT_LA JSON FORMAT IDENT EOF`
- **LV-048** · input `"NOT /* c */ IN NOT \"in\" with⟨LF⟩time"`  
  expected: `[T48] ⇒ NOT_LA IN_P NOT IDENT⟦"in"⟧=in WITH_LA TIME EOF`
- **LV-049** · input `"SELECT⟨U+00A0⟩1"`  
  expected: `[T49] IDENT⟦SELECT⟨U+00A0⟩1⟧=select⟨U+00A0⟩1 EOF (NBSP is an identifier char)`
- **LV-050** · input `"⟨U+FEFF⟩SELECT 1"`  
  expected: `[T50] IDENT⟦⟨U+FEFF⟩SELECT⟧=⟨U+FEFF⟩select ICONST⟦1⟧ EOF`
- **LV-051** · input `"ÄBC Straße SELECT$1 sElEcT a⟨U+2028⟩b CURRENT_TIMESTAMP current_timestampx"`  
  expected: `[T51] IDENT=Äbc IDENT=straße IDENT⟦SELECT$1⟧=select$1 SELECT⟦sElEcT⟧ IDENT⟦a⟨U+2028⟩b⟧ CURRENT_TIMESTAMP IDENT⟦current_timestampx⟧ EOF`
- **LV-052** · input `"{}\\⟨U+0001⟩⟨U+007F⟩"`  
  expected: `[T52] OTHER⟦{⟧ OTHER⟦}⟧ OTHER⟦\⟧ OTHER⟦⟨U+0001⟩⟧ OTHER⟦⟨U+007F⟩⟧ EOF (no lexer error)`
- **LV-053** · input `"/* a /* b */ c */ 1 --x"`  
  expected: `[T53] ICONST⟦1⟧ EOF`
- **LV-054** · input `"/**/1/*/ */2 SELECT⟨VT⟩1⟨FF⟩"`  
  expected: `[T54] ICONST⟦1⟧ ICONST⟦2⟧ SELECT ICONST⟦1⟧ EOF`
- **LV-055** · input `"SELECT 1⟨NUL⟩garbage'"`  
  expected: `[T55] SELECT ICONST⟦1⟧ EOF (UTF-16 index 8, pos 9); tail = NulTailTrivia + library warning; no PostgreSQL error`
- **LV-056** · input `"a⟨U+D800⟩b"`  
  expected: `[T56] IDENT=a⟨U+FFFD⟩b EOF + library warning (lone surrogate = U+FFFD, 3 bytes)`
- **LV-057** · input `"SELECT 'abc"`  
  expected: `[E01] ERROR 42601 «unterminated quoted string at or near "'abc"» pos 8`
- **LV-058** · input `"SELECT E'abc\\'"`  
  expected: `[E02] ERROR 42601 «unterminated quoted string at or near "E'abc\'"» pos 8`
- **LV-059** · input `"SELECT 'abc'⟨LF⟩'def"`  
  expected: `[E03] ERROR 42601 «unterminated quoted string at or near "'abc'⟨LF⟩'def"» pos 8`
- **LV-060** · input `"SELECT 'a⟨NUL⟩b'"`  
  expected: `[E04] ERROR 42601 «unterminated quoted string at or near "'a"» pos 8`
- **LV-061** · input `"SELECT /* x"`  
  expected: `[E05] ERROR 42601 «unterminated /* comment at or near "/* x"» pos 8`
- **LV-062** · input `"SELECT /* /* */ x"`  
  expected: `[E06] ERROR 42601 «unterminated /* comment at or near "/* /* */ x"» pos 8`
- **LV-063** · input `"SELECT \"abc"`  
  expected: `[E07] ERROR 42601 «unterminated quoted identifier at or near ""abc"» pos 8`
- **LV-064** · input `"SELECT \"\""`  
  expected: `[E08] ERROR 42601 «zero-length delimited identifier at or near """"» pos 8 (regress create_am.out form)`
- **LV-065** · input `"SELECT U&\"\""`  
  expected: `[E09] ERROR 42601 «zero-length delimited identifier at or near "U&"""» pos 8`
- **LV-066** · input `"SELECT $$abc"`  
  expected: `[E10] ERROR 42601 «unterminated dollar-quoted string at or near "$$abc"» pos 8`
- **LV-067** · input `"SELECT $a$abc$b$"`  
  expected: `[E11] ERROR 42601 «unterminated dollar-quoted string at or near "$a$abc$b$"» pos 8`
- **LV-068** · input `"SELECT B'101"`  
  expected: `[E12] ERROR 42601 «unterminated bit string literal at or near "B'101"» pos 8`
- **LV-069** · input `"SELECT x'1F"`  
  expected: `[E13] ERROR 42601 «unterminated hexadecimal string literal at or near "x'1F"» pos 8`
- **LV-070** · input `"SELECT 123abc"`  
  expected: `[E14] ERROR 42601 «trailing junk after numeric literal at or near "123abc"» pos 8 (regress)`
- **LV-071** · input `"SELECT 0x"`  
  expected: `[E15] ERROR 42601 «invalid hexadecimal integer at or near "0x"» pos 8 (regress)`
- **LV-072** · input `"SELECT 0x_"`  
  expected: `[E16] ERROR 42601 «invalid hexadecimal integer at or near "0x_"» pos 8`
- **LV-073** · input `"SELECT 0x__1"`  
  expected: `[E17] ERROR 42601 «trailing junk after numeric literal at or near "0x__1"» pos 8`
- **LV-074** · input `"SELECT 0o"`  
  expected: `[E18] ERROR 42601 «invalid octal integer at or near "0o"» pos 8 (regress)`
- **LV-075** · input `"SELECT 0b"`  
  expected: `[E19] ERROR 42601 «invalid binary integer at or near "0b"» pos 8 (regress)`
- **LV-076** · input `"SELECT 0b2"`  
  expected: `[E20] ERROR 42601 «trailing junk after numeric literal at or near "0b2"» pos 8`
- **LV-077** · input `"SELECT 0x1g"`  
  expected: `[E21] ERROR 42601 «trailing junk after numeric literal at or near "0x1g"» pos 8`
- **LV-078** · input `"SELECT 1e+"`  
  expected: `[E22] ERROR 42601 «trailing junk after numeric literal at or near "1e+"» pos 8 (realfail beats junk "1e")`
- **LV-079** · input `"SELECT 0.0e+a"`  
  expected: `[E23] ERROR 42601 «trailing junk after numeric literal at or near "0.0e+"» pos 8 (regress)`
- **LV-080** · input `"SELECT 1.5e"`  
  expected: `[E24] ERROR 42601 «trailing junk after numeric literal at or near "1.5e"» pos 8`
- **LV-081** · input `"SELECT 1_000_.5"`  
  expected: `[E25] ERROR 42601 «trailing junk after numeric literal at or near "1_000_"» pos 8 (regress)`
- **LV-082** · input `"SELECT 1__0"`  
  expected: `[E26] ERROR 42601 «trailing junk after numeric literal at or near "1__0"» pos 8`
- **LV-083** · input `"SELECT .5a"`  
  expected: `[E27] ERROR 42601 «trailing junk after numeric literal at or near ".5a"» pos 8`
- **LV-084** · input `"SELECT 1e5x"`  
  expected: `[E28] ERROR 42601 «trailing junk after numeric literal at or near "1e5x"» pos 8`
- **LV-085** · input `"SELECT 1é"`  
  expected: `[E29] ERROR 42601 «trailing junk after numeric literal at or near "1é"» pos 8`
- **LV-086** · input `"SELECT $1a"`  
  expected: `[E30] ERROR 42601 «trailing junk after parameter at or near "$1a"» pos 8 (regress)`
- **LV-087** · input `"SELECT $1a$"`  
  expected: `[E31] ERROR 42601 «trailing junk after parameter at or near "$1a$"» pos 8`
- **LV-088** · input `"SELECT $1e5"`  
  expected: `[E32] ERROR 42601 «trailing junk after parameter at or near "$1e5"» pos 8`
- **LV-089** · input `"SELECT $2147483648"`  
  expected: `[E33] ERROR 42601 «parameter number too large at or near "$2147483648"» pos 8 (regress)`
- **LV-090** · input `"SELECT 1 ⟨'<'×64⟩ 2"`  
  expected: `[E34] ERROR 42601 «operator too long at or near "⟨'<'×64⟩"» pos 10`
- **LV-091** · input `"SELECT 1 ⟨'<'×64⟩-2"`  
  expected: `[E35] ERROR 42601 «operator too long at or near "⟨'<'×64⟩"» pos 10 (trailing '-' stripped first)`
- **LV-092** · input `"SELECT E'\\u12'"`  
  expected: `[E36] ERROR 22025 «invalid Unicode escape» pos 10 HINT «Unicode escapes must be \uXXXX or \UXXXXXXXX.»`
- **LV-093** · input `"SELECT E'\\u'"`  
  expected: `[E37] ERROR 22025 «invalid Unicode escape» pos 10 HINT «Unicode escapes must be \uXXXX or \UXXXXXXXX.»`
- **LV-094** · input `"SELECT E'\\uDC00'"`  
  expected: `[E38] ERROR 42601 «invalid Unicode surrogate pair at or near "\uDC00"» pos 10`
- **LV-095** · input `"SELECT E'\\uD800x'"`  
  expected: `[E39] ERROR 42601 «invalid Unicode surrogate pair at or near "x"» pos 16 (regress analog)`
- **LV-096** · input `"SELECT E'\\uD800'"`  
  expected: `[E40] ERROR 42601 «invalid Unicode surrogate pair at or near "'"» pos 16`
- **LV-097** · input `"SELECT E'\\uD800"`  
  expected: `[E41] ERROR 42601 «invalid Unicode surrogate pair at end of input» pos 16`
- **LV-098** · input `"SELECT E'\\uD800A'"`  
  expected: `[E42] ERROR 42601 «invalid Unicode surrogate pair at or near "A"» pos 16`
- **LV-099** · input `"SELECT E'\\uD800\\\\'"`  
  expected: `[E43] ERROR 42601 «invalid Unicode surrogate pair at or near "\"» pos 16 (regress analog)`
- **LV-100** · input `"SELECT E'\\uD800\\u12'"`  
  expected: `[E44] ERROR 22025 «invalid Unicode escape» pos 16 HINT «Unicode escapes must be \uXXXX or \UXXXXXXXX.»`
- **LV-101** · input `"SELECT E'\\uD800⟨LF⟩'"`  
  expected: `[E45] ERROR 42601 «invalid Unicode surrogate pair at or near "⟨LF⟩"» pos 16`
- **LV-102** · input `"SELECT E'\\uD800é'"`  
  expected: `[E46] ERROR 42601 «invalid Unicode surrogate pair at or near "⟨U+FFFD⟩"» pos 16 (PostgreSQL emits the lone byte 0xC3; derived)`
- **LV-103** · input `"SELECT E'\\U00110000'"`  
  expected: `[E47] ERROR 42601 «invalid Unicode escape value at or near "\U00110000"» pos 10`
- **LV-104** · input `"SELECT E'\\u0000'"`  
  expected: `[E48] ERROR 42601 «invalid Unicode escape value at or near "\u0000"» pos 10`
- **LV-105** · input `"SELECT E'\\0'"`  
  expected: `[E49] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0x00» pos —`
- **LV-106** · input `"SELECT E'\\xC3\\x28'"`  
  expected: `[E50] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc3 0x28» pos —`
- **LV-107** · input `"SELECT E'\\xE2\\x82'"`  
  expected: `[E51] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xe2 0x82» pos —`
- **LV-108** · input `"SELECT E'\\777'"`  
  expected: `[E52] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xff» pos —`
- **LV-109** · input `"SELECT E'\\xC0\\x80'"`  
  expected: `[E53] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc0 0x80» pos —`
- **LV-110** · input `"SELECT E'\\xED\\xA0\\x80'"`  
  expected: `[E54] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xed 0xa0 0x80» pos —`
- **LV-111** · input `"SELECT E'é\\x80'"`  
  expected: `[E55] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0x80» pos —`
- **LV-112** · input `"SELECT E'\\xF4\\x90\\x80\\x80'"`  
  expected: `[E56] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xf4 0x90 0x80 0x80» pos —`
- **LV-113** · input `"SELECT E'\\''"`  
  expected: `[E57] default options: SCONST=' (no error). With BackslashQuote=Off: ERROR 22P06 «unsafe use of \' in a string literal» pos 8 HINT «Use '' to write quotes in strings. \' is insecure in client-only encodings.»`
- **LV-114** · input `"SELECT U&'\\0000'"`  
  expected: `[E58] ERROR 42601 «invalid Unicode escape value» pos 11`
- **LV-115** · input `"SELECT U&'\\061'"`  
  expected: `[E59] ERROR 42601 «invalid Unicode escape» pos 11 HINT «Unicode escapes must be \XXXX or \+XXXXXX.» (regress analog)`
- **LV-116** · input `"SELECT U&'\\+0061'"`  
  expected: `[E60] ERROR 42601 «invalid Unicode escape» pos 11 HINT «Unicode escapes must be \XXXX or \+XXXXXX.»`
- **LV-117** · input `"SELECT U&'\\D800'"`  
  expected: `[E61] ERROR 42601 «invalid Unicode surrogate pair» pos 16 (closing quote)`
- **LV-118** · input `"SELECT U&'\\D800\\0041'"`  
  expected: `[E62] ERROR 42601 «invalid Unicode surrogate pair» pos 16`
- **LV-119** · input `"SELECT U&'\\D800\\\\'"`  
  expected: `[E63] ERROR 42601 «invalid Unicode surrogate pair» pos 16`
- **LV-120** · input `"SELECT U&'\\+110000'"`  
  expected: `[E64] ERROR 42601 «invalid Unicode escape value» pos 11`
- **LV-121** · input `"SELECT U&\"\\0000\""`  
  expected: `[E65] ERROR 42601 «invalid Unicode escape value» pos 11`
- **LV-122** · input `"SELECT U&'x' UESCAPE '+'"`  
  expected: `[E66] ERROR 42601 «invalid Unicode escape character at or near "'+'"» pos 22 (regress analog)`
- **LV-123** · input `"SELECT U&'x' UESCAPE x"`  
  expected: `[E67] ERROR 42601 «UESCAPE must be followed by a simple string literal at or near "x"» pos 22`
- **LV-124** · input `"SELECT U&'x' UESCAPE"`  
  expected: `[E68] ERROR 42601 «UESCAPE must be followed by a simple string literal at end of input» pos 21`
- **LV-125** · input `"SELECT U&'x' UESCAPE U&'!'"`  
  expected: `[E69] ERROR 42601 «UESCAPE must be followed by a simple string literal at or near "U&'!'"» pos 22`
- **LV-126** · input `"SELECT U&'x' UESCAPE N'!'"`  
  expected: `[E70] ERROR 42601 «UESCAPE must be followed by a simple string literal at or near "N"» pos 22`
- **LV-127** · input `"SELECT U&'x' UESCAPE 'ab'"`  
  expected: `[E71] ERROR 42601 «invalid Unicode escape character at or near "'ab'"» pos 22`
- **LV-128** · input `"SELECT U&'x' UESCAPE 'é'"`  
  expected: `[E72] ERROR 42601 «invalid Unicode escape character at or near "'é'"» pos 22`
- **LV-129** · input `"SELECT U&'x' UESCAPE ' '"`  
  expected: `[E73] ERROR 42601 «invalid Unicode escape character at or near "' '"» pos 22`
- **LV-130** · input `"SELECT U&'x' UESCAPE 'a'"`  
  expected: `[E74] ERROR 42601 «invalid Unicode escape character at or near "'a'"» pos 22`
- **LV-131** · input `"SELECT U&'x' UESCAPE '!'⟨LF⟩'!'"`  
  expected: `[E75] ERROR 42601 «invalid Unicode escape character at or near "'!'⟨LF⟩'!'"» pos 22`
- **LV-132** · input `"SELECT U&'x' UESCAPE '!"`  
  expected: `[E76] ERROR 42601 «unterminated quoted string at or near "'!"» pos 22`
- **LV-133** · input `"SELECT U&'\\0000' 'abc"`  
  expected: `[E77] ERROR 42601 «unterminated quoted string at or near "'abc"» pos 18`
- **LV-134** · input `"SELECT U&'\\0000' 'abc'"`  
  expected: `[E78] ERROR 42601 «invalid Unicode escape value» pos 11`
- **LV-135** · input `"SELECT U&'''\\zz'"`  
  expected: `[E79] ERROR 42601 «invalid Unicode escape» pos 12 HINT «Unicode escapes must be \XXXX or \+XXXXXX.» (cursor 1 left of the backslash)`
- **LV-136** · input `"SELECT U&'a'⟨LF⟩'\\zz'"`  
  expected: `[E80] ERROR 42601 «invalid Unicode escape» pos 12 HINT «Unicode escapes must be \XXXX or \+XXXXXX.»`
- **LV-137** · input `"SELECT U&'''é\\zz'"`  
  expected: `[E81] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc3» pos — (F-06: a position inside a character; derived)`
- **LV-138** · input `"CREATE NOT 'abc"`  
  expected: `[E82] ERROR 42601 «unterminated quoted string at or near "'abc"» pos 12`
- **LV-139** · input `"CREATE FOO 'abc"`  
  expected: `[E83] ERROR 42601 «syntax error at or near "FOO"» pos 8`
- **LV-140** · input `"CREATE NOT NULL"`  
  expected: `[E84] ERROR 42601 «syntax error at or near "NOT"» pos 8`
- **LV-141** · input `"CREATE NOT 1x"`  
  expected: `[E85] ERROR 42601 «trailing junk after numeric literal at or near "1x"» pos 12`
- **LV-142** · input `"CREATE NOT /* x"`  
  expected: `[E86] ERROR 42601 «unterminated /* comment at or near "/* x"» pos 12`
- **LV-143** · input `"CREATE FOO /* x"`  
  expected: `[E87] ERROR 42601 «syntax error at or near "FOO"» pos 8`
- **LV-144** · input `"CREATE U&'\\0000' 'abc'"`  
  expected: `[E88] ERROR 42601 «invalid Unicode escape value» pos 11`
- **LV-145** · input `"SELECT 1 2 'abc"`  
  expected: `[E89] ERROR 42601 «syntax error at or near "2"» pos 10`
- **LV-146** · input `"SELECT 'a' 'b"`  
  expected: `[E90] ERROR 42601 «unterminated quoted string at or near "'b"» pos 12`
- **LV-147** · input `"SELECT 'a' 'b'"`  
  expected: `[E91] ERROR 42601 «syntax error at or near "'b'"» pos 12`
- **LV-148** · input `"SELECT 'first line'⟨LF⟩' - next line' /* this comment is not allowed here */⟨LF⟩' - third line'"`  
  expected: `[E92] ERROR 42601 «syntax error at or near "' - third line'"» pos 75 (regress strings.out)`
- **LV-149** · input `"SELECT 1 U&'a' UESCAPE '!'"`  
  expected: `[E93] ERROR 42601 «syntax error at or near "U&'a' UESCAPE '!'"» pos 10 (derived)`
- **LV-150** · input `"SELECT 1 U&'a'"`  
  expected: `[E94] ERROR 42601 «syntax error at or near "U&'a'"» pos 10`
- **LV-151** · input `"SELECT 1 +"`  
  expected: `[E95] ERROR 42601 «syntax error at end of input» pos 11`
- **LV-152** · input `"SELECT 1 + -- c"`  
  expected: `[E96] ERROR 42601 «syntax error at end of input» pos 16`
- **LV-153** · input `"SELECT 1 /* unterminated"`  
  expected: `[E97] ERROR 42601 «unterminated /* comment at or near "/* unterminated"» pos 10`
- **LV-154** · input `"SELECT 1 2 /* x"`  
  expected: `[E98] ERROR 42601 «syntax error at or near "2"» pos 10`
- **LV-155** · input `"SELECT 'ä' 'b"`  
  expected: `[E99] ERROR 42601 «unterminated quoted string at or near "'b"» pos 12`
- **LV-156** · input `"SELECT '⟨U+1F600⟩' 'b"`  
  expected: `[E100] ERROR 42601 «unterminated quoted string at or near "'b"» pos 12 (UTF-16 index 12; naive UTF-16 pos would be 13)`
- **LV-157** · input `"SELECT⟨U+00A0⟩1"`  
  expected: `[E101] ERROR 42601 «syntax error at or near "SELECT⟨U+00A0⟩1"» pos 1`
- **LV-158** · input `"SELECT $"`  
  expected: `[E102] ERROR 42601 «syntax error at or near "$"» pos 8`
- **LV-159** · input `"SELECT $abc"`  
  expected: `[E103] ERROR 42601 «syntax error at or near "$"» pos 8`
- **LV-160** · input `"SELECT 1 \\"`  
  expected: `[E104] ERROR 42601 «syntax error at or near "\"» pos 10`
- **LV-161** · input `"SELECT 1; SELECT 'x"`  
  expected: `[E105] ERROR 42601 «unterminated quoted string at or near "'x"» pos 18`
- **LV-162** · input `"SELEC 1; SELECT 'x"`  
  expected: `[E106] ERROR 42601 «syntax error at or near "SELEC"» pos 1`
- **LV-163** · input `"SELECT 1::float(0) 'abc"`  
  expected: `[E107] ERROR 22023 «precision for type float must be at least 1 bit» pos 17 (action runs before 'abc is read; derived)`
- **LV-164** · input `"CREATE NOT/*x*/NULL"`  
  expected: `[E108] ERROR 42601 «syntax error at or near "NOT"» pos 8`
- **LV-165** · input `"SELECT 1 AS ⟨'A'×64⟩"`  
  expected: `[N01] no error; NOTICE 42622 «identifier "⟨'a'×64⟩" will be truncated to "⟨'a'×63⟩"» pos —; IDENT value ⟨'a'×63⟩`
- **LV-166** · input `"SELECT 1 AS ⟨'a'×62⟩é"`  
  expected: `[N02] NOTICE 42622 «identifier "⟨'a'×62⟩é" will be truncated to "⟨'a'×62⟩"»`
- **LV-167** · input `"SELECT 1 AS \"⟨'A'×64⟩\""`  
  expected: `[N03] NOTICE 42622 «identifier "⟨'A'×64⟩" will be truncated to "⟨'A'×63⟩"» (no downcasing)`
- **LV-168** · input `"SELECT 1 AS U&\"⟨'a'×63⟩\\0042\""`  
  expected: `[N04] NOTICE 42622 «identifier "⟨'a'×63⟩B" will be truncated to "⟨'a'×63⟩"» (after de-escaping)`
- **LV-169** · input `"SELECT 1_0$"` · *review LR-M1*  
  expected: `[E109] ERROR 42601 «trailing junk after numeric literal at or near "1_0$"» pos 8 (decinteger 1 + identifier _0$ beats decinteger 1_0)`
- **LV-170** · input `"SELECT .5_0$"` · *review LR-M1*  
  expected: `[E110] ERROR 42601 «trailing junk after numeric literal at or near ".5_0$"» pos 8`
- **LV-171** · input `"SELECT 1e+1_0$"` · *review LR-M1*  
  expected: `[E111] ERROR 42601 «trailing junk after numeric literal at or near "1e+1_0$"» pos 8`
- **LV-172** · input `"SELECT 1_0$1"` · *review LR-M1*  
  expected: `[E112] ERROR 42601 «trailing junk after numeric literal at or near "1_0$1"» pos 8 (not ICONST then PARAM)`
- **LV-173** · input `"SELECT 1_0$$x$$"` · *review LR-M1*  
  expected: `[E113] ERROR 42601 «trailing junk after numeric literal at or near "1_0$$x$$"» pos 8 (not ICONST then SCONST)`
- **LV-174** · input `"SELECT 1_0.$"` · *review LR-M1* · *position derived in M0 step 2, not by the review*  
  expected: `[E114] ERROR 42601 «syntax error at or near "$"» pos 12 (control: FCONST⟦1_0.⟧ then OTHER⟦$⟧; the fraction group is empty)`
- **LV-175** · input `"SELECT 1_0e+5$"` · *review LR-M1* · *position derived in M0 step 2, not by the review*  
  expected: `[E115] ERROR 42601 «syntax error at or near "$"» pos 14 (control: FCONST⟦1_0e+5⟧ then OTHER⟦$⟧; no _ in the exponent group)`
- **LV-176** · input `"SELECT 1.5e-5_0$"` · *review LR-D1*  
  expected: `[E116] ERROR 42601 «trailing junk after numeric literal at or near "1.5e-5_0$"» pos 8`
- **LV-177** · input `"SELECT 0x1_2$"` · *review LR-D1*  
  expected: `[E117] ERROR 42601 «trailing junk after numeric literal at or near "0x1_2$"» pos 8 (control: prefixed junk already spans $)`
- **LV-178** · input `"SELECT 1_0e5$"` · *review LR-D1*  
  expected: `[E118] ERROR 42601 «trailing junk after numeric literal at or near "1_0e5$"» pos 8 (control)`
- **LV-179** · input `"SELECT 12$"` · *review LR-D1* · *position derived in M0 step 2, not by the review*  
  expected: `[E119] ERROR 42601 «syntax error at or near "$"» pos 10 (control: ICONST⟦12⟧=12 then OTHER⟦$⟧)`
- **LV-180** · input `"SELECT E'\\xff'⟨LF⟩'abc"` · *review LR-M2*  
  expected: `[E120] ERROR 42601 «unterminated quoted string at or near "E'\xff'⟨LF⟩'abc"» pos 8 (not L-13: validation runs only when continuation fails)`
- **LV-181** · input `"SELECT U&'\\D800'⟨LF⟩'\\DC00'"` · *review LR-M3*  
  expected: `[T57] core: SELECT USCONST EOF ⇒ SELECT SCONST=⟨U+10000⟩ EOF (str_udeescape runs on the joined literal)`
- **LV-182** · input `"SELECT E'\\uD800'⟨LF⟩'\\uDC00'"` · *review LR-M3*  
  expected: `[E121] ERROR 42601 «invalid Unicode surrogate pair at or near "'"» pos 16 (an E'' surrogate pair cannot span segments)`
- **LV-183** · input `"SELECT /*/*/ 1"` · *review LR-M4*  
  expected: `[E122] ERROR 42601 «unterminated /* comment at or near "/*/*/ 1"» pos 8 (yyless(2) re-exposes /* inside the comment; depth 1 remains)`
- **LV-184** · input `"SELECT /* -- */ 1"` · *review LR-M4*  
  expected: `[T58] SELECT ICONST⟦1⟧=1 EOF (-- is plain text inside a comment)`
- **LV-185** · input `"SELECT 0x_1F"` · *review LR-M5*  
  expected: `[T59] SELECT ICONST⟦0x_1F⟧=31 EOF (hexinteger allows _ right after the prefix)`
- **LV-186** · input `"SELECT E'\\400'"` · *review LR-M5*  
  expected: `[E123] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0x00» pos — (the octal escape overflows to NUL)`
- **LV-187** · input `"SELECT $1_0"` · *review LR-M5*  
  expected: `[E124] ERROR 42601 «trailing junk after parameter at or near "$1_0"» pos 8`
- **LV-188** · input `"SELECT E'\\uD800😀'"` · *review LR-M6* · *expectation derived in M0 step 2, not by the review*  
  expected: `[E125] ERROR 42601 «invalid Unicode surrogate pair at or near "⟨U+FFFD⟩"» pos 16 (PostgreSQL emits the lone lead byte 0xF0; derived)`
- **LV-189** · input `"SELECT U&'x' UESCAPE ''"` · *review LR-M6*  
  expected: `[E126] ERROR 42601 «invalid Unicode escape character at or near "''"» pos 22`
- **LV-190** · input `"SELECT 1 2 ⟨'a'×64⟩"` · *review LR-M7* · *expectation derived in M0 step 2, not by the review*  
  expected: `[E127] ERROR 42601 «syntax error at or near "2"» pos 10; no NOTICE (PostgreSQL never lexes the identifier; derived)`
- **LV-191** · input `"SELECT E'ab\\uDC00'"` · *review LR-D3*  
  expected: `[E128] ERROR 42601 «invalid Unicode surrogate pair at or near "\uDC00"» pos 12 (the text starts at the escape, not at the token start)`
- **LV-192** · input `"SELECT E'ab\\uD800x'"` · *review LR-D3* · *position derived in M0 step 2, not by the review*  
  expected: `[E129] ERROR 42601 «invalid Unicode surrogate pair at or near "x"» pos 18`
- **LV-193** · input `"SELECT E'\\xC3é'"` · *review LR-D4*  
  expected: `[E130] ERROR 22021 «invalid byte sequence for encoding "UTF8": 0xc3 0xc3» pos — (the second byte comes from the source é)`

## Appendix: risks

- Several vectors are derived from source reading and were not executed, because plan mode forbade building the oracle. These are the most code-path-sensitive: E81 (F-06: 22021 for a position inside a character), E93 (the at-or-near text spanning the U&…UESCAPE triple), E46 (\<xeu>. printing a lone UTF-8 lead byte) and E107 (a gram.y action error in a consistent state firing before the next token is read). All must be confirmed with the WSL oracle before M1 is gated.
- NUL policy: treating the text after the first U+0000 as invisible matches raw_parser and a C-string oracle, but it silently ignores user text. It relies on a library warning and NulTailTrivia; users may expect a hard error.
- Lone surrogates are mapped to U+FFFD, as `Encoding.UTF8` would send them (a strict `UTF8Encoding` throws instead). PostgreSQL itself never sees them, so this is a library choice, not client behaviour. It affects NAMEDATALEN byte counts and the message text.
- Only server_encoding = client_encoding = UTF8 is modelled. With a single-byte server encoding (LATIN1 etc.), PostgreSQL downcases high-bit chars with tolower() and validates E'' strings differently. This must be documented as unsupported.
- The linear-time procedures for operator runs, nested /\* starts and the dollar-quote search must produce byte-identical token streams. A subtle divergence would only show up on adversarial inputs, so a reference model and fuzzing are required.
- The exact first diagnostic depends on the parser supplying correct raise points. A RaiseIndex taken from the RD cursor's Peek(n), or ignoring Bison's no-lookahead default reductions, produces wrong ordering whenever a lexer error immediately follows. This needs a table of consistent states generated from the oracle build's `gram.output`.
- Messages can legitimately contain invalid UTF-8 (L-09 on a non-ASCII char), raw newlines and control chars. If the oracle does not sanitise messages deterministically (for example, invalid sequences to U+FFFD), the recorded expectations will flake.
- Eager lexing finds diagnostics that PostgreSQL never reaches. Any consumer that takes the lexer's first diagnostic instead of the ordering key, or `SyntaxTree.FirstError`, will report the wrong error.
- Huge inputs (decided by the user, 2026-11-05; see §5.2): the literal-buffer limit is reproduced (A-01), and queries of 1 GiB or more are outside the input domain. Byte-offset arithmetic must be overflow-safe (long or saturating).
- The UESCAPE representation (three core tokens exposed as one parser token plus structured trivia) complicates the token, trivia and position model. A mistake breaks round-trip or cursor positions.
- Keyword drift: REL_19 kwlist.h has exactly 499 entries. The drift test derives its expectations from kwlist.h, not from a constant. Retargeting to PG20 requires regenerating the table and re-running the drift test.
- PostgreSQL's real raw-parse nesting limit is Bison's YYMAXDEPTH = 10000 ('memory exhausted at or near …', 42601). Reproducing the exact token at which it fires requires modelling LR stack depth, which threatens the 100% fuzz gate on pathological nesting.
- backslash_quote is a GUC, so E'\\'' results depend on configuration. The default safe_encoding is assumed; Off must be testable through ParseOptions.

## Review items

Every item of the review(s), verbatim, with the place it is applied.

### Review [04-review-lexer](../planning/workflows/pgparser-crosscut-design/agents/04-review-lexer.md)

**Verdict:** The spec is close to exact: all 168 vectors (including the derived E46, E81, E93 and E107) agree with REL_19 scan.l, parser.c, scansup.c, mbutils.c, wchar.c and elog.c. The fuzzed procedures (operators, comments, string continuation, dollar quotes, numbers) match a longest-match model of scan.l except for one real divergence: number junk created by an underscore inside the last digit group followed by '$'. The keyword count should be 499, not 500, and there are minor wording and NOTICE/MODE-token gaps. With those fixes it is ready for oracle sign-off.

#### LR-D1 · major

- **Issue:** §4.5B (and the §9.5 ScanNumber outline) only starts numeric junk when IdentStart(s[e]) holds at the end of a clean part. flex's {integer_junk}, {numeric_junk} and {real_junk} can also pair a shorter {decinteger} prefix with an {identifier} that starts at an underscore inside the last digit group, because '_' is in ident_start and both digits and '$' are in ident_cont. If the clean match is followed by '$', that alternative is longer than the clean rule, so flex raises 'trailing junk', while the spec emits a clean number followed by '$'. The same mistake affects the token stream (a PARAM or a dollar quote may follow) and the first diagnostic. Accept/reject appears unchanged, because ICONST/FCONST followed by '$', a PARAM or an SCONST is never valid in gram.y.
- **Counterexample:** SELECT 1_0$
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
- **Fix:** Record the start of the last digit group of the clean match:
  - Integer: the integer digits.
  - Numeric: the fraction digits (empty after `1.`).
  - Real: the exponent digits.
  
  Just before `done`, add: `if s[clean]=='$' && lastGroup contains '_' then junk = max(junk, IdentRunEnd(clean))`.
  
  IdentRunEnd already spans `$`. Prefixed literals are unaffected, because Ljunk = IdentRunEnd(p+1) already includes `$`. $n is unaffected, because params never contain `_`.
  
  I checked this by fuzzing 60k random strings (digits, `_`, `.`, `e`, `E`, `+`, `-`, `x`, `o`, `b`, `$`, letters, é and op chars) against a longest-match model of the scan.l INITIAL rules:
  - Without the fix, the only mismatches are this class.
  - With the fix, there are 0 mismatches.
- **Applied:** §4.5B, §9.5 (LV-169..LV-179). The pseudo-code tracks where the clean match's last digit group starts and, after `done:`, extends the junk through `$` when that group contains `_` (with the rationale and two table rows), as flex's shorter-prefix-plus-identifier match does.

#### LR-D2 · minor

- **Issue:** The keyword count is wrong. REL_19_STABLE and master src/include/parser/kwlist.h both have 499 PG_KEYWORD entries (abort … zone), not 500. The figure 500 appears in §0, §2, the risks, the planChanges ('500-entry drift test') and the base plan.
- **Counterexample:** `git show origin/REL_19_STABLE:src/include/parser/kwlist.h | grep -c '^PG_KEYWORD('` returns 499, and so does a unique-name count. A drift test that hard-codes 500 fails on its first run.
- **Fix:** Use 499 everywhere. Have the drift test derive the expected count and the table from kwlist.h instead of a constant. Min/max lengths 2..17 are correct.
- **Applied:** Normative sources, §2, §9.8, risks. The keyword count is 499 everywhere, and the drift test derives its expectations from `vendor/postgresql/kwlist.h` instead of a constant.

#### LR-D3 · minor

- **Issue:** §5.1's general rule says that an error in a later rule of a multi-rule token prints from the token start through the current match. That is wrong for the xeunicode/xeu rules. They call SET_YYLLOC() on the escape, or on the offending byte, before yyerror, so the text starts there. The catalogue rows L-08, L-09 and L-11 are right, but an implementation that follows the stated rule prints the wrong text.
- **Counterexample:** - `SELECT E'ab\uDC00'`: PG prints «invalid Unicode surrogate pair at or near "\\uDC00"» pos 12. The §5.1 rule would give "E'ab\\uDC00".
  - `SELECT E'ab\uD800x'`: PG prints at or near "x".
- **Fix:** Restate the rule: the text runs from \*yylloc to the end of the current match. \*yylloc is the token start, except for xeunicode, \<xeu>{xeunicode}, \<xeu>. / \\n / \<\<EOF>> and xeunicodefail, which re-point it at the escape or byte. L-12 is the exception the other way: its yylloc is the token start, and it prints no text.
- **Applied:** §5.1 (LV-191, LV-192). The rule now reads "from `*yylloc` to the end of the current match" and names the xeunicode, xeu and xeunicodefail rules that re-point `*yylloc`, with L-12 as the opposite exception.

#### LR-D4 · minor

- **Issue:** §1.1 says a non-ASCII character's value matters 'only in two places' (UTF-8 byte lengths and the L-09 text). It also determines:
  - the byte list of the E'' validation error L-13, because raw source bytes are part of the literal;
  - the byte list of F-06;
  - keyword candidacy.
  
  An implementer who reads §1.1 literally could skip UTF-8 materialization of raw text inside E'' literals.
- **Counterexample:** `SELECT E'\xC3é'`: the literal is C3 C3 A9, so PG reports 22021 «invalid byte sequence for encoding "UTF8": 0xc3 0xc3». The second byte comes from the source é.
- **Fix:** Reword §1.1 to list every byte-sensitive use:
  - NAMEDATALEN
  - the UESCAPE strlen
  - str_udeescape offsets and F-06 bytes
  - E'' validation input and the L-13 byte list
  - the L-09 lead byte
  - keyword rejection of non-ASCII
- **Applied:** §1.1, §6.5 (LV-193). §1.1 lists every byte-sensitive use (NAMEDATALEN, the UESCAPE `strlen`, `str_udeescape` offsets and F-06 bytes, `E''` validation and the L-13 byte list, the L-09 lead byte, keyword candidacy), and §6.5 gains the raw-source-byte example.

#### LR-D5 · minor

- **Issue:** The §9.1 TokenData is declared with plain enums (`SyntaxKind Kind, ContextualKind; TokenFlags Flags; int Start, Length; // 16 bytes`). With default int-backed enums the struct is 20 bytes. Only the planChanges say `ushort Kind`.
- **Counterexample:** `enum SyntaxKind {…}` defaults to an int base, so Unsafe.SizeOf\<TokenData>() == 20.
- **Fix:** Declare `enum SyntaxKind : ushort` and `[Flags] enum TokenFlags : uint` in §9.1, and add a SizeOf == 16 unit test.
- **Applied:** §9.1, §2. Both enums get an explicit `ushort` base, `TokenData` takes the plan's 16-byte layout and a SizeOf == 16 test pins it; the review's `uint` flags became `ushort` because the plan fixes `ushort Flags` (see Plan alignment).

#### LR-M1 · missing

> Vectors for the numeric-junk defect:
> - `SELECT 1_0$` → L-18 "1_0$" pos 8
> - `SELECT .5_0$` → L-18 ".5_0$" pos 8
> - `SELECT 1e+1_0$` → L-18 "1e+1_0$" pos 8
> - `SELECT 1_0$1` → L-18 "1_0$1" pos 8
> - `SELECT 1_0$$x$$` → L-18 "1_0$$x$$" pos 8
> - Controls: `SELECT 1_0.$` and `SELECT 1_0e+5$` → number then «syntax error at or near "$"»

- **Applied:** §4.5B table (LV-169..LV-175). The five junk vectors and the two controls are added.

#### LR-M2 · missing

> A vector that pins validation order: `SELECT E'\xff'⟨LF⟩'abc` gives L-04 «unterminated quoted string at or near "E'\\xff'⟨LF⟩'abc"» pos 8, not L-13. pg_verifymbstr runs only when xqs fails to continue.

- **Applied:** §4.8 (LV-180). It states that validation runs only after continuation fails, so an unterminated `E''` string is L-04, not L-13.

#### LR-M3 · missing

> Segment-joining contrast:
> - `SELECT U&'\D800'⟨LF⟩'\DC00'` → valid SCONST U+10000. str_udeescape runs on the joined literal.
> - `SELECT E'\uD800'⟨LF⟩'\uDC00'` → L-09 at or near "'" pos 16.

- **Applied:** §4.9, §7.4 (LV-181, LV-182). They contrast `U&''`, whose surrogate pair may span segments, with `E''`, which fails with L-09 at the quote.

#### LR-M4 · missing

> Comment edge cases:
> - `SELECT /*/*/ 1` → L-01 at or near "/\*/\*/ 1" pos 8. yyless(2) re-exposes `/*` inside the comment, so depth 1 remains.
> - `SELECT /* -- */ 1` → ICONST. `--` is inert inside xc.

- **Applied:** §4.2 (LV-183, LV-184). It adds the `/*/*/` case (depth 1 remains) and the inert `--` inside a comment.

#### LR-M5 · missing

> Other literal edge cases:
> - `SELECT 0x_1F` → ICONST 31. hexinteger allows `_` right after the prefix, and pg_strtoint32_safe accepts it.
> - `SELECT E'\400'` → 22021 0x00. Octal escapes overflow to NUL.
> - `SELECT $1_0` → L-16 "$1_0".

- **Applied:** §4.5A table, §6.5 table (LV-185, LV-186, LV-187). They add `0x_1F` and `E'\400'`; the `$1_0` case was already covered by §4.6's `$0_1` and is now a vector.

#### LR-M6 · missing

> Escape and UESCAPE edge cases:
> - `SELECT E'\uD800😀'` → L-09 pos 16. The text is the lone lead byte 0xF0, rendered as U+FFFD.
> - `SELECT U&'x' UESCAPE ''` → F-02 at or near "''" pos 22.

- **Applied:** §4.9, §7.2 (LV-188, LV-189). They add the 4-byte lead-byte case of L-09 and the empty UESCAPE string as an F-02 case.

#### LR-M7 · missing

> NOTICE policy. PG emits N-01/N-02 only for tokens it actually lexes before the first error, and before that error. The eager lexer also produces NOTICEs past the error. Give Info diagnostics the same (RaiseIndex, Phase, Seq) key, and suppress or flag those whose key is greater than the first error's key.

- **Applied:** §8.3, §5.2, §5.3 (LV-190). NOTICEs get the ordering key and are reported only if their key is below the first error's key; the plan's "kept only if PostgreSQL would have reached them" settles the review's "suppress or flag" as drop.

#### LR-M8 · missing

> Read horizon for the virtual MODE_\* token in non-default RawParseModes. base_yylex returns it from the preset lookahead without any core_yylex call, so its horizon is −1 and the first core token is index 0. §8.2 defines horizon only for core-indexed tokens.

- **Applied:** §8.2. The virtual `MODE_*` token has horizon −1, and the first core token is index 0.

#### LR-M9 · missing

> Lone-surrogate rationale (§1.4). Encoding.UTF8 replaces lone surrogates, but strict UTF8Encoding instances (throwOnInvalidBytes) throw, so lone surrogates may never reach a server at all. Document U+FFFD as a library choice, not client behaviour.

- **Applied:** §1.4, risks. U+FFFD for a lone surrogate is documented as a library choice: `Encoding.UTF8` replaces it, while a strict `UTF8Encoding` throws.

#### LR-M10 · missing

> §10.2 reference-model guidance. The model must be a literal translation of the scan.l regexes, picked by longest match then rule order, not a hand-derived procedure. The fuzz alphabet must put `_` and `$` next to digits; the defect above is invisible otherwise.

- **Applied:** §10.2. The reference model must be a literal translation of the scan.l regexes, and the fuzz alphabet must put `_` and `$` next to digits.

#### LR-P1 · plan change

> §4.5B/§9.5: add the last-digit-group rule `if s[clean]=='$' && lastGroup has '_' then junk = max(junk, IdentRunEnd(clean))`, and add the vectors listed under missing. The M1 vector count becomes 168 plus the new ones.

- **Status:** in plan (Lexer: "the numeric junk rules, including `_` inside the last digit group followed by `$`"; Context, Detailed designs: lexer.md has "168+ vectors, plus the review's numeric-junk fix and extra vectors").

#### LR-P2 · plan change

> Replace 500 with 499 in §0, §2, the risks, the planChanges and the base plan. Generate the keyword drift-test expectations from kwlist.h instead of a constant.

- **Status:** in plan (Context, Established facts: `kwlist.h` has 499 keywords; Syntax tree, v1, Generator: the keyword table is generated from `vendor/postgresql/kwlist.h`).

#### LR-P3 · plan change

> §5.1: restate the at-or-near rule as 'from \*yylloc to the end of the current match'. Name the rules that re-point yylloc: xeunicode, \<xeu>\*, xeunicodefail.

- **Status:** not in plan: a design-level detail of the at-or-near text, applied in §5.1; the plan needs no change.

#### LR-P4 · plan change

> §1.1: list every byte-sensitive use, including E'' validation of raw source bytes and the F-06 byte list.

- **Status:** in plan (Lexer, Input domain: UTF-8 byte lengths only for NAMEDATALEN, the UESCAPE `strlen`, `str_udeescape` positions, `E''` validation and the L-09 lead byte; Lexer, Keywords: chars ≥ U+0080 are rejected before folding).

#### LR-P5 · plan change

> §8: define horizon(MODE_\*) = −1, and give NOTICEs the ordering key so that NOTICEs PostgreSQL would never reach are not reported.

- **Status:** in plan (Diagnostics and error ordering: "MODE tokens have horizon −1", and NOTICEs "are kept only if PostgreSQL would have reached them").

#### LR-P6 · plan change

> §9.1: declare `enum SyntaxKind : ushort` and `TokenFlags : uint`, and add a SizeOf(TokenData) == 16 test.

- **Status:** in plan (Syntax tree, v1, TokenData: 16 bytes, `ushort Kind`, "A size test pins it"), but with `ushort Flags` plus `int Aux` instead of the review's `uint` flags.

#### LR-P7 · plan change

> M1 reference model: translate the scan.l patterns literally into a longest-match/first-rule engine. A 60k + 120k random-string run of this kind found only the numeric-junk divergence. Keep differential fuzzing of lex_file with `_`/`$`/digit-heavy alphabets, plus escape (xe/xeu) and U&/UESCAPE generators; those two areas were checked by reading only.

- **Status:** in plan (Verification, Test gates: fuzzing of `_`/`$`/digit-heavy lexical fragments against a literal scan.l reference model; M1: reference-model fuzzing), except the dedicated xe/xeu and U&/UESCAPE generators, which only §10.2 names.

#### LR-P8 · plan change

> Oracle environment: the first planChange is correct. WSL Ubuntu-26.04 has /usr/bin/pkg-config 2.5.1, readline 8.3, icu-uc/icu-i18n 78.2 and zlib 1.3.1, so a plain ./configure works. WSL has no PostgreSQL install, so the REL_19 oracle must be built. Do not use the running postgis:14 Docker container: it belongs to an unrelated project and is the wrong version (no numeric underscores, no PG19 pg_mbstrlen_with_len change).

- **Status:** in plan (Context, Established facts: the WSL Ubuntu-26.04 toolchain and a plain `./configure`; Verification 1, Oracle build from `PG_COMMIT`). The Docker container is recorded as replaced in `docs/planning/decisions.md`.

### Plan alignment

Changes made so that the design agrees with [`docs/plan.md`](../plan.md), beyond the review items:
- Normative sources: the sources are read at the pinned `PG_COMMIT`, not at the moving REL_19_STABLE head (plan: Context, "Pinned to commit `4a80214…`"; an R item in the decision log).
- §9.1: `TokenData` takes the plan's layout `int Start, int Length, ushort Kind, ushort Flags, int Aux` with no stored ContextualKind, and both enums are `ushort`; the review's `uint` flags (LR-D5) do not fit that layout (plan: Syntax tree, v1, `TokenData`).
- §2, §5.3, §7.1, §7.6, §9.9: ContextualKind is replaced by the derived parser kind: the `Lookahead` flag bit for the `_LA` forms, UIDENT/USCONST always becoming IDENT/SCONST, and the `UescapeClause` flag on clause tokens (plan: Syntax tree, v1, `TokenData`: "A flag bit marks the `_LA` forms").
- §2 (TokenFlags), §9.3: the 16-bit flags also hold the `Lookahead` and `Skipped` bits, so `Quoted`, `EscapeString`, `DollarQuoted`, `NationalPrefix` and `HasUescape` are derived from Kind and text instead of stored (plan: Syntax tree, v1, `TokenData`: `ushort Flags`; skipped tokens are flagged).
- §7.6, §9.1, §9.5, §9.9, §9.11: `Aux` holds the bracket partner, the ICONST/PARAM value and the U& token's UESCAPE character, replacing the separate bracket-match table and the lazy int parse (plan: Syntax tree, v1, `TokenData`).
- §9.9: the filter pass also records the depth of the brackets for the large-stack preselection (plan: Parser, C# stack safety; prefix operators are not counted, syntax-tree.md §5.1).
- §8.3, §9.1: the ordering-key component is `Stage`, not `Phase`; `Phase` is a different field of the diagnostic record (plan: Diagnostics and error ordering; Diagnostic record).
- §5.2, §5.3, §8.3: NOTICEs that PostgreSQL would not reach are dropped, not flagged, and "all diagnostics are kept" now allows for the diagnostic cap (plan: Diagnostics and error ordering).
- §8.4, risks: the consistent states come from the oracle build's `gram.output` (`--report=state,solved`), and action checks are keyed by (production, alternative), per call site where Bison reduces a rule in both kinds of state (plan: Established facts; Diagnostics and error ordering, Trigger policy).
- Risks: `PgError` is `SyntaxTree.FirstError` (plan: Diagnostics and error ordering).
- §2 (trivia kinds): `EndOfLineTrivia` is `\r\n`, `\n` or `\r` only (plan: Syntax tree, v1, Text layer).
- §2, §4.0, §9.3, §9.8: the keyword table is a lexer parameter, and `{xnstart}` gives IDENT `n` when the active table has no `nchar`, as scan.l does (plan: M1, "the lexer runs over any `KeywordTable`"; Pluggable procedural languages, Host services, "`N''` consults the active table").
- §9.14: the design's `ConstantValue` (int | string) is replaced by the plan's `TokenValue` union, marked as a proposal (P) (plan: Syntax tree, v1, `SyntaxToken`; Decision log).
- §10.2: the oracle's lexer entry point is `pgo_lex`, not `lex_file` (plan: Verification 1, Module).
- §11 (new): the script-mode flag, the sink-generic literal routines and the PL/pgSQL keyword oracle, which the design did not mention (plan: "Script API", M1, "Pluggable procedural languages"). Added in M0 step 2 after the correction pass.

### Cross-document corrections

Two review items of the grammar spec state lexer facts. Both agree with this file and with scan.l at `PG_COMMIT`, so nothing here changed:
- Quoted identifiers are truncated to NAMEDATALEN−1 bytes with a NOTICE and are not downcased, and UIDENT is truncated after de-escaping in the filter: §0, §4.10, §6.1, §7.2 step 5 (LV-167, LV-168). In scan.l, `<xd>{xdstop}` calls `truncate_identifier(ident, literallen, true)`, and `<xui>{dquote}` leaves truncation to parser.c.
- SQL-standard string continuation merges the segments of `'…'`, `E'…'`, `B'…'`, `X'…'` and `U&'…'` into one SCONST, BCONST, XCONST or USCONST whose text includes the gaps: §4.8, §6.4 (LV-028, LV-030..LV-037, LV-044). scan.l does this through `<xb,xh,xq,xe,xus>{quote}`, `xqs` and `{quotecontinue}`.
  - Precision for the grammar spec's wording: only whitespace and `--` comments can sit in a gap, which must contain a newline. A `/* */` comment ends the string (LV-034, LV-148).

### User decisions (2026-11-05)

The user answered the open questions of M0 step 2 ([`../planning/decisions.md`](../planning/decisions.md)). Affecting this document:
- Q1: the literal-buffer limit is reproduced (§5.2, A-01); queries of 1 GiB or more are outside the input domain.

### M0 step 6 findings (2026-12-03)

- Every vector that can reach PostgreSQL was recorded on PostgreSQL 19.0 and agrees with it; see the note at the head of "Appendix: test vectors". This includes the vectors whose position or expectation was derived in M0 step 2.
- `tests/Pg.Syntax.Tests/Oracle/lexer.pgo` holds the full token dumps of the vectors, in the notation of `oracle.md` §5.2. The dumps of all other records are kept as hashes (`~lex`).
- The canonical dump escapes the ASCII control characters only. U+0085, U+2028 and U+2029 pass through as they are, so a reader must split a dump at LF and nowhere else (LV-051 has U+2028 in an identifier).
- The token ranges of PostgreSQL's core lexer are the basis of the token mutants (`fuzz/mutants.pgo`). The hashes of every mutant's token streams are recorded, so the mutants are inputs for the lexer gate as well.

### M1 findings (2026-12-04)

The lexer and the filter are written (`src/Pg.Syntax/Lexing`, all internal). This section says what holds, what was built differently from §9, and what was found.

**The gate holds**
- On all 180,323 records of the corpus the core and the filtered token stream are PostgreSQL's (`LexerOracleTests`: `lexer.pgo` as text, every other file by its `~lex` hashes). `OracleRunner report` counts this per stratum, and `report-baseline.json` holds it as the ratchet.
- The three vectors PostgreSQL cannot receive (U+0000, lone surrogates) are tested without the oracle (`LexerTests`).
- A-01 is confirmed on PostgreSQL at the real size (§5.2).

**The reference model** (§10.2) is `tests/Pg.Syntax.GrammarTools/Flex`:
- `FlexSpec` reads the definitions, start conditions and rules of the real scan.l (`Data/REL_19/scan.l.gz`, stored by `OracleRunner grammar import`). `FlexAutomaton` builds an automaton from the patterns and matches as flex does: the longest match, and on a tie the first rule. `ScanLModel` holds each rule's action, translated from C statement by statement, with flex's own mechanics (`yyless`, start conditions, the NUL after the current match that `scanner_yyerror` prints up to).
- The model is tied to the file: it lists the 81 rules it translates and refuses a scan.l with other rules. After a pin move, a changed rule is a failed import, not a silent difference.
- The model shares no code with the lexer, and it reproduces PostgreSQL's core stream on the whole corpus (`ScanLModelTests`). So a difference between the two is a finding, on one side or the other.
- It models scan.l only. The filter (parser.c) has no second model; the vectors, the mutants and the differential fuzzing cover it.

**Fuzzing**
- `LexerFuzzInputs` builds inputs from fragments that meet scan.l's rules at their edges, in ten modes (escape strings, `U&` literals with escape clauses, numbers with `_`, `$` and `e`, operator runs, dollar signs, string continuations, words at the length limits, two kinds of random characters, and everything mixed).
- Against the model, in every test run: 200,000 inputs (`LexerFuzzTests`; `PGSYNTAX_FUZZ_SEED` and `PGSYNTAX_FUZZ_COUNT` choose other campaigns). Lone surrogates are in, and the lexer treats one as the model treats U+FFFD, in positions, lengths and values (§1.4).
- Against PostgreSQL (`OracleRunner fuzz lexer`): 10.2 million inputs with four seeds, both streams, without a difference. The first 10,000 inputs of the fixed seed are committed as `fuzz/lexer.pgo` (9,772 distinct).
- **One bug was found, by the first run against the model**: `\UFFFFFFFF` in an escape string. Eight hexadecimal digits do not fit a signed 32-bit number; the value looked negative, so L-11 (`invalid Unicode escape value`) was missed, and decoding the value threw. No record of the corpus had such an escape. Fixed, with a regression test.

**The token oracle for PL/pgSQL's keyword list** (§11)
- pl_scanner.c runs the core lexer with PL/pgSQL's 22 reserved keywords in place of SQL's. The oracle module has `pgo_lex_pl` for exactly that (`OracleRunner parse --plpgsql`); keyword tokens are named `K_WORD`.
- `OracleRunner fuzz lexer --keywords plpgsql` compares it with the lexer over a `KeywordTable` of the same words: the 76,600 texts of the natural corpus and 1.3 million generated inputs, without a difference. In the test run the model over that list stands in for PostgreSQL.
- With this list `N'a'` is the identifier `n` and a string (§6.1), and `SELECT` is an identifier.
- No PL/pgSQL token dumps are stored as golden files yet. That is for M10b, with the plug-in's own corpus.

**Built differently from §9** (Claude's choices, P)
- §9.1: `LexDiagnostic` says what its "at or near" text is with a `NearKind` (none, text, end of input, first byte) and carries the token's index and, for L-13 and F-06, the bytes. `LexedText.CursorPosition` holds the position map (pairs counted per block of 4,096 characters, built on first use); there is no separate `PgPositionMap` type.
- §9.11: the decoding routines are generic over a struct sink. The values of tokens (`ValueText`) go into a pooled UTF-16 buffer (`Utf16Sink`), which never cuts: a value is never longer than its source text. The user decided on 2026-12-23 that a value is always whole, and it was done on that day; until then values were decoded into UTF-8 and cut beyond the size of an array (about 2 GB).
  - `Utf8Sink`, the pooled UTF-8 buffer, stays for the checks that count or read bytes, because PostgreSQL's do: the validation of escape strings, the UESCAPE character, the offsets of errors in `U&` escapes and the truncation of `U&` identifiers. It still cuts beyond the size of an array. That cannot change what PostgreSQL says, because PostgreSQL refuses such a literal long before (A-01).
  - `LimitSink` (A-01) counts bytes only, and a test sink checks the source places the routines report.
- §9.14: none of the listed C# 15 idioms is used yet. The extension members and the value union belong to the public API (M2).
- §5.3: a malformed number is a `NumericLiteralToken` (an integer token would need a value). Within one string, only its first error is recorded; every token still has its own.
- §8.3: the lexer records a truncation notice for every identifier, also after the first error. Dropping those PostgreSQL would not reach is left to the consumer of the diagnostics: the tree does it since 2026-12-23 ([`syntax-tree.md`](syntax-tree.md) §4.2, "Reachability"). The canonical dump stops at the first error as PostgreSQL does.
- §1.3: the text after a U+0000 is known by `VisibleLength`, with the library warning. Making it trivia of the end token is the tree's business and done since 2026-12-23 ([`syntax-tree.md`](syntax-tree.md) §1.5, `NulTailTrivia`). Trivia in general are the gaps between tokens; the lexer stores none.
- §11: the script-mode flag for psql variables is not built. It belongs to M9.

**Stability**
- Linear time: 43 adversarial inputs of four megabytes each (`LexerScalingTests`).
- **A second bug was found here, by CI's slower machine**: the lexer was quadratic on operator characters between comments (`+/**/+/**/…`, or `*/*` repeated). It looked for the end of the run of operator characters before it cut the run at a comment start, and after each comment it looked again, to the end of the text. The tokens were right, so neither the corpus nor the fuzzing could see it; the test had inputs of one megabyte and a limit of ten seconds, which a fast machine met. Now the search stops at the cut, and the test uses four megabytes, on which the old code needs 35 seconds and linear code some tens of milliseconds.
- No allocation per token: lexing allocates the token array (16 bytes per token) and one object.
- No exception for any input, also near the largest possible string: long texts reach the sinks in parts, so no byte count overflows.

**Throughput** (plan: M1; the estimate was 300 MB/s or more)

Measured on the natural corpus: 76,600 texts, 9.62 MB of UTF-8, 1,868,656 tokens, so 5.1 bytes per token. Machine: AMD Ryzen 9 5950X, Windows 11, .NET 11.0.0, x64. `dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*Lexer*'`:

| Benchmark | Mean | MB/s | Allocated bytes per token |
|---|---|---|---|
| Each text on its own, with the filter | 37.4 ms | 257 | 19.6 |
| All texts as one script of 9.8 MB, with the filter | 48.2 ms | 200 | 20.9 |
| The script, core lexer only | 39.6 ms | 243 | 19.3 |

- **The estimate is not met**: 257 MB/s, which is 20 ns per token or 50 million tokens per second. The user accepted this for now (2026-12-04). The corpus is dense in tokens; throughput by bytes is higher on texts with long strings or comments.
- A first tuning pass is in (one pass over a short word for its end, its case and its keyword hash; no call for one blank; a table for the filter): from 213 to 257 MB/s. More is possible, and is better decided at M2: the large script is slower because its token array of 30 MB is allocated and copied once more, and who owns that array is a question of the tree.
- For context, `OracleRunner bench` (run with `-c Release`): PostgreSQL's `raw_parser` on the same texts does 75 MB/s (1,681 ns per text). That is its lexer, its parser and the raw tree together, in an optimized build with debug symbols, inside WSL on the same machine. It is not the same work.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
