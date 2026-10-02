# PostgreSQL SQL test corpora survey

> Verbatim final report of the `Explore` agent "Survey PostgreSQL SQL test corpora" (agent `adcd1ea24fbf2ec08`), produced during planning on 2026-10-01.
> Line numbers refer to the working-tree checkout at that time (master = 20devel) unless stated otherwise.

I found about 70k parseable SQL statements in the tree. The error format in the expected `.out` files is regular enough to use as a pass/fail oracle, and a built-in setting, `debug_print_raw_parse`, can serve as a parse-tree oracle. The tree is PostgreSQL 20devel. Short paths are relative to `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql`; absolute paths for the key files are at the end. I didn't modify anything.

## 1. Test input corpus

| Source | Files | Lines | Est. statements* |
|---|---|---|---|
| `src/test/regress/sql` | 241 | 129,260 | ~54k (56,255 lines end in `;`) |
| `contrib/*/sql` | 213 | 25,085 | ~11.5k |
| `src/pl/plpgsql/src/sql` | 13 | 3,510 | ~700 top-level (1,765 counting function bodies) |
| `src/test/modules/*/sql` | 70 | 7,019 | ~2.9k (test_regex has 1,864 of the lines; test_ddl_deparse has 22 DDL-heavy files) |
| `src/test/isolation/specs/*.spec` | 135 | 11,227 | ~1,900 setup/teardown/step blocks |
| plperl / plpython / tcl `sql` dirs | 48 | 6,841 | ~1.7k |
| `src/test/mb/sql` | 8 | small | ~150 |
| ecpg `.pgc` | 71 | 7,202 | skip (SQL embedded in C) |

*Counted as `;`-terminated lines outside `$$` bodies and COPY data.

- **Isolation specs:** `specscanner.l` takes the raw text from `{` to the first `}`, with no brace balancing. A block can hold several statements and is sent as one string.
- **Other plain-SQL sources:**
  - Extension scripts `contrib/*/*--*.sql`: 183 files, 17.6k lines, ~3.4k statements. Each starts with `\echo ... \quit`. 124 use `MODULE_PATHNAME` and 6 use `@extschema@`.
  - `src/backend/catalog/{information_schema,system_views,system_functions}.sql`: 4,950 lines.

## 2. How expected output shows errors

pg_regress runs `psql -X -a -q` (`pg_regress_main.c:75`).

- Every non-blank input line is echoed verbatim, comments included (`mainloop.c:360-364`).
- Blank lines outside quotes are dropped without echo (`mainloop.c:222`).
- COPY data lines are not echoed. `\set ECHO none` (used twice) hides the lines after it.
- The error follows its statement. `LINE n` counts from the start of the statement text sent. Leading whitespace and `--` comments are stripped before sending; `/* */` comments are not.
- Each tab becomes one space. Lines wider than 60 columns are cut with `...` (`fe-protocol3.c:1204-1425`).

`errors.out:34-37`
```
select distinct from pg_database;
ERROR:  syntax error at or near "from"
LINE 1: select distinct from pg_database;
                        ^
```
`merge.out:67-74` (the tab in the source shows as a space after `LINE 5:`)
```
MERGE INTO target t
USING source AS s
ON t.tid = s.sid
WHEN MATCHED THEN
	INSERT DEFAULT VALUES;
ERROR:  syntax error at or near "INSERT"
LINE 5:  INSERT DEFAULT VALUES;
         ^
```
`numerology.out:173-176` (a lexer error)
```
SELECT 123abc;
ERROR:  trailing junk after numeric literal at or near "123abc"
LINE 1: SELECT 123abc;
               ^
```

Counts across the 276 regress `.out` files:
- 135 `syntax error at or near`, 41 of them in `errors.out`. 27 are jsonpath's own parser ("... of jsonpath input"), not SQL.
- 3 `syntax error at end of input`, 41 `trailing junk`, 20 `invalid Unicode escape`, 1,990 `LINE n:` lines.
- 34 alternative `_N.out` files.
- In the `.sql` files, 2,677 lines carry `-- error`/`fail`-style comments, which help label negative cases.

## 3. psql features in regress .sql files

- **Meta-command lines:** 2,398, in 107 of 241 files. `psql.sql` (948) and `psql_pipeline.sql` (221) mainly test psql itself; consider excluding them.
  - Most frequent: `\d` 394, `\pset` 309, `\d+` 286, `\set` 149, `\echo` 117, `\getenv` 54 (29 files), `\if/\elif/\else/\endif` 100 (17 files).
- **Terminators other than `;`:** the `\g` family (`\g`, `\gx`, `\gset`, `\gexec`, `\gdesc`, `\crosstabview`, `\parse`, `\bind_named`, …) appears 431 times in 41 files. The SQL before it has no semicolon.
  - `\gset`: 144 in 36 files.
  - `\gexec`: 11 in 4 files (`create_table.sql:54-57`).
  - `\bind` (155) and `\parse` (19): only in `psql*.sql`, e.g. `SELECT $1, $2 \bind 'foo' 'bar' \g`.
- **`\;`:** 70 times in 3 files. It joins several statements into one query string, e.g. `copyselect.sql:88` `copy (select 1) to stdout\; copy (select 2) to stdout\; select 3\; select 4;`.
- **Variables:** if left unexpanded, these are syntax errors for the backend.
  - `:'var'` 148 in 37 files (`test_setup.sql:138` `COPY onek FROM :'filename';`).
  - `:"var"` (`stats.sql:465` `COMMENT ON DATABASE :"datname" ...`).
  - Bare `:var`, roughly 386 in 57 files (`advisory_lock.sql:21` `database = :datoid`).
  - `:{?var}` (`stats.sql:485`); a value built with `\set` and then run as `DO :'dobody';` (`largeobject.sql:138-141`).
- **COPY data:** `FROM stdin` 214 times in 21 files, with 216 `\.` terminator lines. psql reads the data lines straight from the script (`copy.c:634-650`). `\copy` 16 in 5 files; `\i`/`\ir` only in `psql.sql`.

## 4. Statement splitting in `src/fe_utils/psqlscan.l`

- **Shared rules:** it reuses the backend `scan.l` patterns with ECHO-only actions (lines 13-20, 87-94).
- **Quotes and comments:** exclusive states xb/xc/xd/xh/xq/xqs/xe/xdolq/xui/xus (124-133) hide `;`.
  - `/* */` comments nest via `xcdepth` (418-453).
  - Dollar quotes close only on a matching tag (559-596).
  - `'` opens xq or xe depending on `standard_conforming_strings` (480-486). xqs handles string continuation across newlines (496-528).
- **Semicolon rule:** `(`/`)` adjust `paren_depth` (665-674). `;` ends a statement only when `paren_depth==0 && begin_depth==0` (676-689). One line can hold several statements; `mainloop.c:420-457` sends each and resets the scanner.
- **BEGIN ATOMIC tracking:** `psqlscan_track_identifier` (1059-1098) runs for each unquoted identifier outside parentheses.
  - It records the first 8 keywords (`init_idents[8]`, `psqlscan_int.h:124`; lines 970-1000).
  - If the statement starts `CREATE [OR REPLACE] FUNCTION|PROCEDURE` (1005-1012), `begin` adds to `begin_depth` and `end` subtracts. `case` adds only when already inside a BEGIN.
  - Any `begin` counts, not just `BEGIN ATOMIC`. The same data detects `COPY ... FROM STDIN` (1017-1041).
- **Backslash:** outside quotes it stops SQL lexing (711-715) and `psqlscanslash.l` handles the meta-command. `\;` and `\:` insert a literal `;` or `:` without ending the statement (696-709).
- **Variables:** `:var`, `:'var'`, `:"var"` and `:{?var}` are substituted at lex time (717-803).
- **Whitespace:** leading whitespace and `--` comments are suppressed until the first token (406-416).
- **End of file:** an unterminated statement is still sent (`mainloop.c:597-617`). `psql_scan` maps the lexer's final state to "incomplete" or "end of line" (1259-1340).

## 5. Documentation examples

- **Reference pages:** `doc/src/sgml/ref` has 221 files with 563 `<programlisting>` blocks (~744 `;`-terminated lines). It also has 220 `<synopsis>` blocks, which are grammar rather than SQL, and 92 `<screen>` blocks.
- **All of `doc/src/sgml`:** 429 files with 2,693 `<programlisting>` blocks (~5.3k `;` lines). Much of this is C, shell, config, PL/pgSQL or ECPG (`ecpg.sgml` 159, `plpgsql.sgml` 133, `ddl.sgml` 130).
- **Cleanup needed:**
  - Decode entities: 54 of the 563 reference listings use `&lt;`, `&gt;` or `&amp;`.
  - Strip `<replaceable>` tags (13 listings).
  - Drop placeholder text like `UPDATE mytable SET ... WHERE key = 1;` (`select.sgml:1694`).
- **Expression snippets:** there are 2,275 `<returnvalue>` examples in `doc/src/sgml/func/*.sgml` (34 files). Each `<literal>expr</literal>` can be wrapped as `SELECT expr`.

## 6. Existing tooling and possible oracles

- **No direct test harness:** no test module calls `raw_parser`. `test_parser` is a full-text-search parser and unrelated. The callers are `postgres.c:626`, `spi.c`, `tablecmds.c` and `pl_gram.y:3803`. The parse modes are DEFAULT, TYPE_NAME, PLPGSQL_EXPR and PLPGSQL_ASSIGN1-3 (`parser.h:37-45`).
- **Parse-tree oracle:** the `debug_print_raw_parse` setting (any user can set it) logs the raw tree in nodeToString format (`postgres.c:666-668`). It is emitted as a LOG message whose detail is the tree (`print.c:83-85`). With `client_min_messages=log` the client should receive it; I didn't test this.
- **Round-trip check:** in assert builds, `debug_write_read_parse_plan_trees` writes raw trees out and reads them back with locations (`postgres.c:649-660`; `pg_config_manual.h:328-345`).
- **`src/backend/nodes/gen_node_support.pl`:** generates the out/read/copy/equal functions from `parsenodes.h`. You could reuse it to generate C# node classes and a serializer for the same text format.
- **`src/interfaces/ecpg/preproc/parse.pl`** (plus `README.parser`): Perl that rewrites `gram.y` into `preproc.y`, a precedent for converting the grammar mechanically.
- **`src/backend/parser/check_keywords.pl`:** checks `kwlist.h` against `gram.y`.
- **Must-match behaviour:** `parser.c:140-254` (`base_yylex`) is a lookahead filter that turns NOT, NULLS, WITH, WITHOUT and FORMAT into their `_LA` tokens and handles UIDENT/USCONST. Your parser needs to reproduce it.
- **Other embedded SQL:** 321 TAP `.pl` files with about 4,485 psql/safe_psql calls. `src/bin/pg_dump/t/002_pg_dump.pl` has 193 `create_sql` entries. The `.out` files contain 69 `View definition:` blocks of deparsed SQL, which could be re-parsed.

## Key files

- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\fe_utils\psqlscan.l`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\include\fe_utils\psqlscan_int.h`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\bin\psql\mainloop.c`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\bin\psql\copy.c`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\bin\psql\psqlscanslash.l`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\interfaces\libpq\fe-protocol3.c`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\test\regress\pg_regress_main.c`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\test\regress\expected\errors.out`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\test\isolation\specscanner.l`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\tcop\postgres.c`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\parser\parser.c`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\include\parser\parser.h`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\backend\nodes\gen_node_support.pl`
- `C:\Users\brar\dev\PostgreSQL.Parser\refs\postgresql\src\interfaces\ecpg\preproc\parse.pl`
