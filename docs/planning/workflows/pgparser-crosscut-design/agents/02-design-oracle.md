# pgparser-crosscut-design / design:oracle

> Verbatim rendering of agent `afc1fcd6d5f113b5d` (phase: Design) from workflow run `wf_15eeea19-233`.
> Raw result: [`02-design-oracle.json`](02-design-oracle.json). Review fixes from later agents are NOT applied here.

### title

Differential-testing oracle and harness: PostgreSQL REL_19_STABLE raw_parser() in WSL, recorded golden expectations, grammar oracle, corpus extraction and fuzzing

### design

# Differential-Testing Oracle & Harness (PostgreSQL REL_19_STABLE in WSL Ubuntu-26.04)

## 0. Verified facts this design relies on

All of the following were checked with read-only probes against `origin/REL_19_STABLE` @ `4a80214270a7` (19beta4) and the WSL distro. No files were modified.

**Environment**
- WSL has bison 3.8.2, flex 2.6.4, gcc 15.2, make 4.4.1, perl 5.40, python 3.14 and git.
- `/usr/bin/pkg-config` finds ICU 78.2, readline 8.3 and zlib 1.3.1.
- The machine has 32 cores and 15 GB RAM. `$HOME` (`/home/brar`) is empty.
- WSL interop still appends `/mnt/c/...` entries to `PATH`, including `C:\Program Files\PostgreSQL\18\bin` and Strawberry Perl. **Keep sanitizing `PATH`.**
- WSL git reads `/mnt/c/Users/brar/dev/PostgreSQL.Parser/refs/postgresql` directly, without any `safe.directory` complaint.
- Calling `wsl.exe` without `--exec` re-parses the command line through a Linux shell, so `$VAR` is expanded and `(` breaks it. Launching `wsl.exe` from Git Bash rewrites `/bin/bash` to `C:/Program Files/Git/usr/bin/bash` (MSYS path conversion). **Always use `wsl.exe --exec` from a real Win32 process.**
- The refs repo has `core.autocrlf=input` (set in the system gitconfig).

**PostgreSQL 19 behaviour**
- `standard_conforming_strings` can only be `true` (it has a check hook), and `escape_string_warning` is gone. `scanner_init()` copies only `backslash_quote`. The only lexer-relevant setting left is `backslash_quote` together with the client encoding.
- `log_min_messages` is now a string GUC with per-backend-type syntax (`log_min_messages[MyBackendType]`). `emit_log_hook` only fires when `output_to_server` is set. The module therefore sets the GUC through `set_config_option()` inside a GUC nest level.
- `gram.y` does not define `YYMAXDEPTH`, so bison's default of 10000 applies (`YYINITDEPTH` is 200). On stack overflow bison calls `yyerror("memory exhausted")`, which becomes `memory exhausted at or near "<tok>"` with SQLSTATE 42601.

**Grammar tables (the `gram.c` that WSL bison generates)**
- `YYNSTATES`=6574, `YYNRULES`=3477 (counting `$accept`), `YYNTOKENS`=547, `YYNNTS`=744, `YYLAST`=124811.
- There are no mid-rule actions. The unused terminals are UIDENT, USCONST and DOT_DOT.
- The state report (`--report=state`) is 25.8 MB, or 1.15 MB gzipped.
- **`bison -v` in 3.8 does not print the "resolved as" lines.** `--report=state,solved` prints 1455 of them: 643 reduce, 631 shift and 181 nonassociative errors.

**Error sites in `gram.y`**
- 89 `ereport(ERROR)`, 7 `parser_yyerror` and 4 `ereport(WARNING)` (the "GLOBAL is deprecated" warning).
- SQLSTATEs: 45 × 42601, 26 × 0A000, 6 × 42P20, 5 × 42939, 5 × 22023, 2 × 42710.
- Only 3 `errdetail` and 5 `errhint` calls.

**Corpus shape**
- All regress/contrib/modules/pl `.out` files together contain only about 171 `syntax error` lines.
- So the natural corpus is more than 99% accepted statements. Rejection fidelity has to come from generated inputs.

**psql 19 behaviour that extraction must copy**
- psql 19 counts `COPY … FROM STDIN` per subcommand (from `init_idents` in `psqlscan.l`).
- It also eats the data blocks even when the COPY fails on the server (`common.c`). Static extraction of data blocks is therefore exact.

**A grammar-oracle prototype was built during this design.** It is a line-for-line port of bison 3.8 `yacc.c` running over the generated `gram.c` tables, executed read-only through a pipe. It confirmed the grammar-level facts used below:
- the nonassoc behaviour;
- reserved keywords that are still bare labels;
- the `WITH_LA cte_list` production;
- reductions running before a syntax error is detected;
- the maximum nesting depths.

**Design decisions**
1. **There are two oracles.**
   - The authoritative one is real PostgreSQL in WSL, through the `pg_parse_oracle` module.
   - The second is an in-process grammar oracle (bison tables plus a C# port of `yacc.c`) in `tests/PostgreSQL.Parser.GrammarTools`. It is used for:
     - screening, coverage, generation and minimization;
     - depth and timing analysis.
   - The grammar oracle is never authoritative alone, and it is itself validated against the real oracle on the whole corpus.
2. **The oracle is stateless to call.** Every call is one `wsl.exe --exec /bin/bash tools/oracle/oracle.sh <cmd> …`, which starts the server if needed.
   - Batches travel as files under `artifacts/oracle/work` (reached as `/mnt/c/...`).
   - Results come back as COPY text on stdout.
3. **Expectations are committed golden files (`.pgo`), keyed by content hash.** `dotnet test` never needs WSL.

---

## 1. WSL oracle build

### 1.1 Layout

**Linux side** (`$HOME/pgparser`, i.e. on ext4, for speed):

```
$HOME/pgparser/
  oracle/                 variant "oracle"  (pristine REL_19_STABLE; port 54319)
    src/postgresql/       git-archive extraction + contrib/pg_parse_oracle (in-tree build)
    inst/                 --prefix
    data/                 PGDATA (UTF8, C locale)
    run/                  unix socket dir (listen_addresses = '')
    log/                  configure/make/initdb/server logs
    artifacts/            gram.c gram.h kwlist.h gram.output BUILDINFO  -> imported by GrammarTools
    STAMP                 "pg=<commit> module=<sha> variant=oracle bison=… flex=… gcc=…"
  capture/                optional variant "capture" (raw_parser hook patch; port 54320)
```

**Repo side** (`tools/oracle/`):

```
tools/oracle/
  oracle-env.sh   build.sh   oracle.sh   capture.sh   selftest.sql
  patches/0001-raw_parser-hook.patch
  pg_parse_oracle/   Makefile  pg_parse_oracle.control  pg_parse_oracle--1.0.sql
                     pgo.h  pgo_main.c  pgo_lex.c  gen_token_names.pl
```

Add `.gitattributes` entries `tools/oracle/** text eol=lf` and `*.sh text eol=lf`. A CRLF in a shell script breaks bash, and contributors may use `core.autocrlf=true`.

### 1.2 `tools/oracle/oracle-env.sh`

```bash
# sourced by build.sh / oracle.sh / capture.sh  (HERE = tools/oracle)
PGO_HOME=${PGO_HOME:-$HOME/pgparser}
PGO_VARIANT=${PGO_VARIANT:-oracle}                       # oracle | capture
REPO=$(cd "$HERE/../.." && pwd)                          # Windows checkout as /mnt/c/...
PGREPO=${PGO_PGREPO:-$REPO/refs/postgresql}
REF=${PGO_REF:-origin/REL_19_STABLE}
BASE=$PGO_HOME/$PGO_VARIANT
SRC=$BASE/src/postgresql; PREFIX=$BASE/inst; PGDATA=$BASE/data; SOCK=$BASE/run; LOGDIR=$BASE/log
case $PGO_VARIANT in oracle) PORT=54319 ;; capture) PORT=54320 ;; *) echo "bad PGO_VARIANT" >&2; exit 2 ;; esac
JOBS=${PGO_JOBS:-$(nproc)}
export PGCLIENTENCODING=UTF8
```

### 1.3 `tools/oracle/build.sh`

```bash
#!/usr/bin/env bash
# Build, install, initdb and self-test the PostgreSQL REL_19_STABLE parse oracle.
#   wsl.exe -d Ubuntu-26.04 --exec /bin/bash /mnt/c/Users/brar/dev/PostgreSQL.Parser/tools/oracle/build.sh [--force]
#   (PGO_VARIANT=capture for the raw_parser capture build; PGO_CASSERT=1 adds --enable-cassert)
set -Eeuo pipefail
umask 022
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin    # no /mnt/c interop tools
export LANG=C.UTF-8 LC_ALL=C.UTF-8
unset PGHOST PGPORT PGDATA PGUSER PGDATABASE PGOPTIONS PGSERVICE
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
. "$HERE/oracle-env.sh"
FORCE=0; [[ ${1:-} == --force ]] && FORCE=1

for t in git bison flex gcc make perl tar patch pkg-config sha256sum; do
  command -v "$t" >/dev/null || { echo "missing tool: $t" >&2; exit 1; }
done
pkg-config --exists icu-uc icu-i18n readline zlib || { echo "missing ICU/readline/zlib -dev" >&2; exit 1; }

COMMIT=$(git -C "$PGREPO" rev-parse --verify "$REF^{commit}")
MODSUM=$(cd "$HERE" && find pg_parse_oracle patches selftest.sql oracle-env.sh -type f -print0 \
         | sort -z | xargs -0 sha256sum | sha256sum | cut -c1-16)
STAMP="pg=$COMMIT module=$MODSUM variant=$PGO_VARIANT cassert=${PGO_CASSERT:-0} bison=$(bison --version | awk 'NR==1{print $NF}') flex=$(flex --version | awk '{print $2}') gcc=$(gcc -dumpfullversion)"
if [[ $FORCE == 0 && -f $BASE/STAMP && $(<"$BASE/STAMP") == "$STAMP" ]]; then echo "up to date: $STAMP"; exit 0; fi

if [[ -x $PREFIX/bin/pg_ctl ]] && "$PREFIX/bin/pg_ctl" -D "$PGDATA" status >/dev/null 2>&1; then
  "$PREFIX/bin/pg_ctl" -D "$PGDATA" -m fast -w stop
fi
rm -rf "$SRC" "$BASE/STAMP"; mkdir -p "$SRC" "$LOGDIR" "$SOCK" "$BASE/artifacts"
git -C "$PGREPO" archive --format=tar "$COMMIT" | tar -x -C "$SRC"          # clean tree, LF, exact commit
cp -r "$HERE/pg_parse_oracle" "$SRC/contrib/pg_parse_oracle"
[[ $PGO_VARIANT == capture ]] && patch -s -d "$SRC" -p1 < "$HERE/patches/0001-raw_parser-hook.patch"

cd "$SRC"
./configure --prefix="$PREFIX" --enable-debug --with-icu --with-readline --with-zlib \
            ${PGO_CASSERT:+--enable-cassert} >"$LOGDIR/configure.log"     # no NLS => English messages
make -s -j"$JOBS"                       >"$LOGDIR/make.log" 2>&1
make -s install                         >"$LOGDIR/install.log" 2>&1
make -s -C contrib -j"$JOBS" install    >"$LOGDIR/contrib.log" 2>&1
make -s -C contrib/pg_parse_oracle install >>"$LOGDIR/contrib.log" 2>&1

# Grammar artefacts: exactly the tables this binary executes (imported by GrammarTools)
A=$BASE/artifacts
cp src/backend/parser/gram.c src/backend/parser/gram.h src/include/parser/kwlist.h "$A/"
bison -Wno-deprecated --report=state,solved --report-file="$A/gram.output" -o /dev/null src/backend/parser/gram.y
printf '%s\n' "$STAMP" >"$A/BUILDINFO"

MAJOR=$(sed -n 's/^#define PG_MAJORVERSION "\(.*\)"/\1/p' src/include/pg_config.h)
if [[ ! -f $PGDATA/PG_VERSION || $(<"$PGDATA/PG_VERSION") != "$MAJOR" ]]; then
  rm -rf "$PGDATA"
  "$PREFIX/bin/initdb" -D "$PGDATA" -E UTF8 --no-locale -U postgres -A trust --no-instructions -N >"$LOGDIR/initdb.log"
  cat >>"$PGDATA/postgresql.conf" <<EOF
# --- pg_parse_oracle ---
listen_addresses = ''
port = $PORT
unix_socket_directories = '$SOCK'
max_connections = 64
shared_buffers = 256MB
fsync = off
synchronous_commit = off
full_page_writes = off
autovacuum = $([[ $PGO_VARIANT == capture ]] && echo on || echo off)
max_stack_depth = 7MB            # WSL ulimit -s = 8MB; helps nodeToString on deep trees
log_min_messages = warning
log_line_prefix = '%m [%p] %a '
EOF
  [[ $PGO_VARIANT == capture ]] && printf "shared_preload_libraries = 'pg_parse_oracle'\npg_parse_oracle.capture_dir = '%s'\n" \
      "$BASE/capture" >>"$PGDATA/postgresql.conf"
fi
"$PREFIX/bin/pg_ctl" -D "$PGDATA" -l "$LOGDIR/server.log" -w -t 120 start >/dev/null
PSQL=("$PREFIX/bin/psql" -X -q -v ON_ERROR_STOP=1 -h "$SOCK" -p "$PORT" -U postgres)
"${PSQL[@]}" -d postgres -tA -c "SELECT 1 FROM pg_database WHERE datname = 'oracle'" | grep -q 1 \
  || "${PSQL[@]}" -d postgres -c "CREATE DATABASE oracle TEMPLATE template0 ENCODING 'UTF8' LOCALE 'C'"
"${PSQL[@]}" -d oracle -c "DROP EXTENSION IF EXISTS pg_parse_oracle" -c "CREATE EXTENSION pg_parse_oracle"
"${PSQL[@]}" -d oracle -f "$HERE/selftest.sql"          # the 25 design vectors gate the build (section 8)
printf '%s\n' "$STAMP" >"$BASE/STAMP"
echo "oracle ready: $STAMP"
```

A build takes about 2 minutes on 32 cores. A rebuild happens only when the REL_19_STABLE commit, the module sources, the variant or the toolchain changes.

The source comes from `git archive` rather than a release tarball. WSL bison regenerates `gram.c` and flex regenerates `scan.c`, so the exported tables are by construction the ones the oracle runs. Bison's LALR default-reduction behaviour (`lr.default-reduction=most`) has been stable across bison versions for this grammar.

### 1.4 `tools/oracle/oracle.sh`

The same script works under WSL or on native Linux CI.

```bash
#!/usr/bin/env bash
#   oracle.sh start|stop|status|stamp
#   oracle.sh parse BATCH.pgob [TREE_FORMAT 0|1|2]  -> COPY text on stdout
#   oracle.sh lex   BATCH.pgob [hash|full]          -> COPY text on stdout
#   oracle.sh bench BATCH.pgob [PASSES]             -> one COPY text row
#   oracle.sh sql                                   -> SQL from stdin against db "oracle"
set -Eeuo pipefail
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin LANG=C.UTF-8 LC_ALL=C.UTF-8
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/oracle-env.sh"
is_running() { "$PREFIX/bin/pg_ctl" -D "$PGDATA" status >/dev/null 2>&1; }
start() { [[ -f $BASE/STAMP ]] || { echo "oracle not built" >&2; exit 4; }
          is_running || "$PREFIX/bin/pg_ctl" -D "$PGDATA" -l "$LOGDIR/server.log" -w -t 120 start >/dev/null; }
q() { "$PREFIX/bin/psql" -X -q -v ON_ERROR_STOP=1 -h "$SOCK" -p "$PORT" -U postgres -d oracle "$@"; }
cmd=${1:-}; shift || true
case $cmd in
  start)  start ;;
  stop)   ! is_running || "$PREFIX/bin/pg_ctl" -D "$PGDATA" -m fast -w stop >/dev/null ;;
  status) is_running && echo running || echo stopped; cat "$BASE/STAMP" 2>/dev/null || true ;;
  stamp)  cat "$BASE/STAMP" ;;
  parse)  start; q -v batch="$1" -v tree="${2:-0}" <<'SQL'
COPY (SELECT id, mode, ok, sqlstate, cursorpos, message, detail, hint, errsource,
             notices, stmts, tree, tree_error
        FROM pgo_parse(pg_read_binary_file(:'batch'), :tree)) TO STDOUT;
SQL
    ;;
  lex)    start
    if [[ ${2:-hash} == full ]]; then q -v batch="$1" <<'SQL'
COPY (SELECT id, mode, core, base FROM pgo_lex(pg_read_binary_file(:'batch'))) TO STDOUT;
SQL
    else q -v batch="$1" <<'SQL'
COPY (SELECT id, mode, left(encode(sha256(convert_to(core, 'UTF8')), 'hex'), 16),
                       left(encode(sha256(convert_to(base, 'UTF8')), 'hex'), 16)
        FROM pgo_lex(pg_read_binary_file(:'batch'))) TO STDOUT;
SQL
    fi ;;
  bench)  start; q -v batch="$1" -v n="${2:-10}" <<'SQL'
COPY (SELECT * FROM pgo_bench(pg_read_binary_file(:'batch'), :n)) TO STDOUT;
SQL
    ;;
  sql)    start; q ;;
  *) echo "usage: oracle.sh start|stop|status|stamp|parse|lex|bench|sql" >&2; exit 2 ;;
esac
```

- psql reads the script from the here-document, so `:'batch'` is quoted correctly whatever the path contains.
- Exit codes: `3` means a SQL error, `2` means the connection was lost (a backend crash).
- WSL may stop an idle distro, but every command calls `start` first, so stopping is harmless.

### 1.5 Optional `capture` variant: `patches/0001-raw_parser-hook.patch`

This variant records **every** `raw_parser()` input with its mode during real test runs. That covers:
- top-level queries;
- SPI/PL/pgSQL `RAW_PARSE_PLPGSQL_*` inputs;
- `RAW_PARSE_TYPE_NAME` from `parseTypeString`;
- SQL function bodies, extension scripts and internally generated SQL.

The patch only observes; it does not change behaviour. It lives in a separate install so the pristine oracle stays untouched.

```diff
--- a/src/include/parser/parser.h
+++ b/src/include/parser/parser.h
@@ -59,6 +59,11 @@ extern PGDLLIMPORT int backslash_quote;
 /* Primary entry point for the raw parsing functions */
 extern List *raw_parser(const char *str, RawParseMode mode);
 
+/* pg_parse_oracle capture builds only: observe every raw_parser() input */
+#define PGO_HAVE_RAW_PARSER_HOOK 1
+typedef void (*raw_parser_hook_type) (const char *str, RawParseMode mode);
+extern PGDLLIMPORT raw_parser_hook_type raw_parser_hook;
+
 /* Utility functions exported by gram.y (perhaps these should be elsewhere) */
 extern List *SystemFuncName(char *name);
 extern TypeName *SystemTypeName(char *name);
--- a/src/backend/parser/parser.c
+++ b/src/backend/parser/parser.c
@@ -30,6 +30,8 @@ static bool check_uescapechar(unsigned char escape);
 static char *str_udeescape(const char *str, char escape,
 						   int position, core_yyscan_t yyscanner);
 
+raw_parser_hook_type raw_parser_hook = NULL;
+
 
 /*
  * raw_parser
@@ -45,6 +47,9 @@ raw_parser(const char *str, RawParseMode mode)
 	base_yy_extra_type yyextra;
 	int			yyresult;
 
+	if (raw_parser_hook)
+		raw_parser_hook(str, mode);
+
 	/* initialize the flex scanner */
 	yyscanner = scanner_init(str, &yyextra.core_yy_extra,
 							 &ScanKeywords, ScanKeywordTokens);
```

`capture.sh` (with `PGO_VARIANT=capture`) does the following:
1. Starts the server and empties `$BASE/capture`.
2. Sets `PGHOST`/`PGPORT`.
3. Runs `make -C "$SRC/src/test/regress" installcheck-parallel`, then `make -C src/test/isolation installcheck`, `src/pl/plpgsql/src installcheck`, `contrib installcheck` and `src/test/modules installcheck`. Test failures are tolerated with `|| true`; only the inputs matter.
4. Leaves `cap-<pid>.pgoc` files for the runner (section 4.7).

---

## 2. The C module `pg_parse_oracle` (in-tree under `contrib/`)

It is split so that **only `pgo_lex.c` includes the backend-private `gramparse.h`/`gram.h`.** gram.h declares about 530 enumerators such as `NULL_P`, `OFF`, `TIME` and `Op`, so keeping it out of the other translation units avoids clashes with extra headers.

### 2.1 `Makefile`, `.control`, `gen_token_names.pl`

```make
# contrib/pg_parse_oracle/Makefile -- in-tree only (needs gramparse.h / generated gram.h)
MODULE_big = pg_parse_oracle
OBJS = pgo_main.o pgo_lex.o
PGFILEDESC = "pg_parse_oracle - differential-testing oracle for raw_parser()"
EXTENSION = pg_parse_oracle
DATA = pg_parse_oracle--1.0.sql
EXTRA_CLEAN = pgo_tokens.h
PG_CPPFLAGS = -I$(top_builddir)/src/backend/parser -I$(top_srcdir)/src/backend/parser

subdir = contrib/pg_parse_oracle
top_builddir = ../..
include $(top_builddir)/src/Makefile.global
include $(top_srcdir)/contrib/contrib-global.mk

$(top_builddir)/src/backend/parser/gram.h:
	$(MAKE) -C $(top_builddir)/src/backend/parser gram.h

pgo_tokens.h: $(top_builddir)/src/backend/parser/gram.h $(srcdir)/gen_token_names.pl
	$(PERL) $(srcdir)/gen_token_names.pl $< > $@

pgo_lex.o: pgo_tokens.h
```

```
# pg_parse_oracle.control
comment = 'differential-testing oracle for raw_parser() and the core lexer (test clusters only)'
default_version = '1.0'
module_pathname = '$libdir/pg_parse_oracle'
relocatable = true
superuser = true
trusted = false
```

```perl
#!/usr/bin/perl
# gen_token_names.pl: emit PGO_TOKEN(code, "NAME") for every token in bison's gram.h
use strict; use warnings;
my ($in_enum, $n) = (0, 0);
while (my $line = <>) {
    $in_enum = 1 if $line =~ /\benum\s+yytokentype\b/;
    next unless $in_enum;
    last if $line =~ /^\s*\};/;
    next unless $line =~ /^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(-?\d+)/;
    next if $1 =~ /^YY/;                 # YYEMPTY, YYEOF, YYerror, YYUNDEF
    print "PGO_TOKEN($2, \"$1\")\n"; $n++;
}
die "no tokens found in gram.h\n" if $n < 500;
```

### 2.2 SQL API: `pg_parse_oracle--1.0.sql`

```sql
\echo Use "CREATE EXTENSION pg_parse_oracle" to load this file. \quit

-- One row per record.  ok IS NULL => record not parsed (invalid UTF-8, NUL, bad mode).
CREATE FUNCTION pgo_parse(batch bytea, tree_format int DEFAULT 0,
    OUT id int, OUT mode int, OUT ok bool, OUT sqlstate text, OUT cursorpos int,
    OUT message text, OUT detail text, OUT hint text, OUT errsource text,
    OUT notices text, OUT stmts text, OUT tree text, OUT tree_error text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_parse' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_parse_one(src text, mode int DEFAULT 0, tree_format int DEFAULT 0,
    OUT id int, OUT mode_out int, OUT ok bool, OUT sqlstate text, OUT cursorpos int,
    OUT message text, OUT detail text, OUT hint text, OUT errsource text,
    OUT notices text, OUT stmts text, OUT tree text, OUT tree_error text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_parse_one' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_lex(batch bytea, with_values bool DEFAULT true,
    OUT id int, OUT mode int, OUT core text, OUT base text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_lex' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_bench(batch bytea, npasses int DEFAULT 10,
    OUT records int, OUT bytes bigint, OUT passes int, OUT errors bigint,
    OUT total_ns bigint, OUT ns_per_record float8, OUT mb_per_sec float8)
RETURNS record AS 'MODULE_PATHNAME', 'pgo_bench' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_token_names(OUT code int, OUT name text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_token_names' LANGUAGE C STRICT IMMUTABLE;

-- convenience: per-token rows parsed from the canonical dumps
CREATE FUNCTION pgo_lex_rows(batch bytea, OUT id int, OUT stage text, OUT seq int,
    OUT name text, OUT start_cp int, OUT end_cp int, OUT value text)
RETURNS SETOF record LANGUAGE sql AS $$
  SELECT l.id, s.stage, t.n::int, m[1], m[2]::int, m[3]::int, m[4]
    FROM pgo_lex(batch, true) l
   CROSS JOIN LATERAL (VALUES ('core', l.core), ('base', l.base)) s(stage, dump)
   CROSS JOIN LATERAL regexp_split_to_table(rtrim(s.dump, E'\n'), E'\n') WITH ORDINALITY t(line, n)
   CROSS JOIN LATERAL regexp_match(t.line, '^([^ !][^ ]*) (\d+) (\d+)(?: (.*))?$') m
   WHERE m IS NOT NULL $$;

REVOKE ALL ON FUNCTION pgo_parse(bytea,int), pgo_parse_one(text,int,int), pgo_lex(bytea,bool),
                       pgo_bench(bytea,int), pgo_lex_rows(bytea) FROM PUBLIC;
```

**Output conventions**

- **`cursorpos`** is PostgreSQL's own value: a 1-based **code-point** index, or 0 when there is no position. `scanner_errposition` already converts bytes to characters.
- **`errsource`** is `file:line function` from `ErrorData`. Because of bison/flex `#line`, `file` is `gram.y` or `scan.l` with the original line numbers, for example `gram.y:13575 base_yyparse` or `gram.y:19370 insertSelectOptions`. It is used for triage only, not as a pass/fail criterion.
- **`notices`** is a sequence of lines `!NOTICE|!WARNING <sqlstate> <cursorpos> <escaped message>\n`, in emission order. It covers NOTICE 42622 identifier truncation and WARNING 01000 "GLOBAL is deprecated…".
- **`stmts`** is `TAG|start|end;…`.
  - `TAG` comes from `GetCommandTagName(CreateCommandTag(rawstmt->stmt))`, which is pure on raw trees.
  - start and end are 0-based code points of `RawStmt.stmt_location`. The end is `stmt_location + stmt_len`, which is the `;` position (exclusive), or the end of the string when `stmt_len == 0`.
  - In type mode the value is `TYPENAME|start|end`.
- **`tree`** is the output of `nodeToString` (format 1) or `nodeToStringWithLocations` (format 2, byte offsets).
  - It is serialized under its own `PG_TRY`, because `outNode()` calls `check_stack_depth()`.
  - A serialization failure goes to `tree_error` and never flips `ok`.

### 2.3 `pgo.h`

```c
#ifndef PGO_H
#define PGO_H
#include "lib/stringinfo.h"

#define PGO_MAGIC		"PGOB1\0\0\0"
#define PGO_MAGIC_LEN	8
#define PGO_HDR_LEN		12		/* u32 id, u8 mode, u8 flags, u16 pad, u32 len (little-endian) */

typedef struct PgoRecord
{
	int32		id;
	int			mode;			/* RawParseMode 0..5 */
	int			len;			/* bytes, excluding NUL */
	char	   *text;			/* palloc'd NUL-terminated copy */
	const char *invalid;		/* non-NULL: why the record is not parsed */
} PgoRecord;

typedef struct PgoPosMap
{
	const char *src;
	int			srclen;
	int			byte;			/* last converted byte offset */
	int			chr;			/* its code-point offset */
} PgoPosMap;

extern StringInfo pgo_notice_sink;	/* where emit_log_hook appends NOTICE/WARNING */
extern void pgo_posmap_init(PgoPosMap *m, const char *src, int srclen);
extern int	pgo_cp(PgoPosMap *m, int byteoff);
extern void pgo_append_escaped(StringInfo out, const char *s);
extern void pgo_append_event(StringInfo out, const char *level, int sqlerrcode,
							 int cursorpos, const char *message);
/* pgo_lex.c */
extern void pgo_lex_stream(const PgoRecord *r, bool base, bool with_values, StringInfo out);
extern int	pgo_token_count(void);
extern void pgo_token_at(int i, int *code, const char **name);
#endif
```

### 2.4 `pgo_lex.c`: the only file that sees gram.h

```c
#include "postgres.h"

#include "common/keywords.h"
#include "gramparse.h"			/* base_yy_extra_type, base_yylex(), gram.h token codes */
#include "parser/scanner.h"
#include "pgo.h"

typedef struct PgoToken { int code; const char *name; } PgoToken;

static const PgoToken pgo_tokens[] = {
#define PGO_TOKEN(code_, name_) {code_, name_},
#include "pgo_tokens.h"
#undef PGO_TOKEN
};

int  pgo_token_count(void) { return lengthof(pgo_tokens); }
void pgo_token_at(int i, int *code, const char **name)
{ *code = pgo_tokens[i].code; *name = pgo_tokens[i].name; }

static const char *
pgo_token_name(int tok, char *buf, size_t buflen)
{
	int			lo = 0, hi = lengthof(pgo_tokens) - 1;

	if (tok == 0)
		return "$end";
	if (tok > 0 && tok < 256)		/* {self}/{other}/dolqfailed single-char tokens */
	{
		if (tok > 0x20 && tok < 0x7f && tok != '\'' && tok != '\\')
			snprintf(buf, buflen, "'%c'", tok);
		else
			snprintf(buf, buflen, "'\\x%02X'", tok);
		return buf;
	}
	while (lo <= hi)
	{
		int			mid = lo + (hi - lo) / 2;

		if (pgo_tokens[mid].code == tok)
			return pgo_tokens[mid].name;
		if (pgo_tokens[mid].code < tok)
			lo = mid + 1;
		else
			hi = mid - 1;
	}
	snprintf(buf, buflen, "?%d", tok);
	return buf;
}

static void
pgo_append_token(StringInfo out, PgoPosMap *map, int tok, int loc, int len,
				 const core_YYSTYPE *val, bool with_values)
{
	char		buf[16];
	int			start = pgo_cp(map, loc);
	int			end = pgo_cp(map, loc + len);

	appendStringInfo(out, "%s %d %d", pgo_token_name(tok, buf, sizeof(buf)), start, end);
	if (with_values)
	{
		switch (tok)
		{
			case IDENT: case UIDENT: case FCONST: case SCONST:
			case USCONST: case BCONST: case XCONST: case Op:
				appendStringInfoString(out, " s:");
				pgo_append_escaped(out, val->str);
				break;
			case ICONST: case PARAM:
				appendStringInfo(out, " i:%d", val->ival);
				break;
			default:
				break;
		}
	}
	appendStringInfoChar(out, '\n');
}

/*
 * Canonical dump of one record.  base=false: core_yylex() (scan.l);
 * base=true: base_yylex() (parser.c: *_LA lookahead replacement, U& + UESCAPE
 * merging and decoding).  Token extents rely on flex keeping a NUL after the
 * token just returned (base_yylex re-establishes it after its lookahead, see
 * parser.c), so strlen(scanbuf + loc) is the token's byte length (string
 * continuations and merged U&...UESCAPE '.' included).  Offsets are converted
 * on the ORIGINAL text (scanbuf contains flex's temporary NULs).  NOTICEs are
 * interleaved via the emit_log_hook sink; the first ERROR ends the dump.
 */
void
pgo_lex_stream(const PgoRecord *r, bool base, bool with_values, StringInfo out)
{
	MemoryContext cxt = CurrentMemoryContext;
	PgoPosMap	map;

	pgo_posmap_init(&map, r->text, r->len);
	pgo_notice_sink = out;
	PG_TRY();
	{
		base_yy_extra_type extra;
		core_yyscan_t scanner;

		scanner = scanner_init(r->text, &extra.core_yy_extra, &ScanKeywords, ScanKeywordTokens);
		extra.have_lookahead = false;	/* what raw_parser() does for RAW_PARSE_DEFAULT */
		for (;;)
		{
			YYSTYPE		lval;
			YYLTYPE		lloc = 0;
			int			tok;
			int			len;

			tok = base ? base_yylex(&lval, &lloc, scanner)
				: core_yylex(&lval.core_yystype, &lloc, scanner);
			len = (int) strlen(extra.core_yy_extra.scanbuf + lloc);
			pgo_append_token(out, &map, tok, lloc, len, &lval.core_yystype, with_values);
			if (tok == 0)
				break;
		}
		scanner_finish(scanner);
	}
	PG_CATCH();
	{
		ErrorData  *edata;

		MemoryContextSwitchTo(cxt);		/* errfinish() left us in ErrorContext */
		edata = CopyErrorData();
		FlushErrorState();
		pgo_append_event(out, "ERROR", edata->sqlerrcode, edata->cursorpos, edata->message);
	}
	PG_END_TRY();
	pgo_notice_sink = NULL;
}
```

### 2.5 `pgo_main.c`

```c
/*-------------------------------------------------------------------------
 * pgo_main.c -- pg_parse_oracle: SQL-callable oracle around raw_parser().
 *
 * Errors from raw_parser()/core_yylex()/base_yylex() are caught with
 * PG_TRY/PG_CATCH and swallowed WITHOUT a subtransaction.  That is safe only
 * because in a UTF8 database the raw parsing path acquires nothing but palloc'd
 * memory (no locks, buffers, files, catalog/syscache access; reentrant flex
 * scanner and pure bison parser, so no static state), PG_CATCH restores
 * error_context_stack (scanner errposition callbacks), errfinish() resets the
 * interrupt holdoff counters, and FlushErrorState() resets the error stack.
 *-------------------------------------------------------------------------
 */
#include "postgres.h"

#include <fcntl.h>
#include <unistd.h>

#include "access/htup_details.h"
#include "fmgr.h"
#include "funcapi.h"
#include "mb/pg_wchar.h"
#include "miscadmin.h"
#include "nodes/nodes.h"
#include "parser/parser.h"
#include "pgo.h"
#include "portability/instr_time.h"
#include "tcop/cmdtag.h"
#include "tcop/tcopprot.h"
#include "tcop/utility.h"
#include "utils/builtins.h"
#include "utils/guc.h"
#include "utils/memutils.h"
#include "utils/tuplestore.h"
#include "varatt.h"

PG_MODULE_MAGIC_EXT(.name = "pg_parse_oracle", .version = "1.0");

StringInfo	pgo_notice_sink = NULL;
static emit_log_hook_type pgo_prev_emit_log_hook = NULL;

#define PGO_TEXT(i, s)	(values[i] = CStringGetTextDatum(s), nulls[i] = false)
#define PGO_INT(i, v)	(values[i] = Int32GetDatum(v), nulls[i] = false)
#define PGO_BOOL(i, v)	(values[i] = BoolGetDatum(v), nulls[i] = false)

/* ------------------------------ helpers ------------------------------ */

static inline uint32
pgo_get_u32(const unsigned char *p)
{
	return (uint32) p[0] | ((uint32) p[1] << 8) | ((uint32) p[2] << 16) | ((uint32) p[3] << 24);
}

static inline void
pgo_put_u32(unsigned char *p, uint32 v)
{
	p[0] = v & 0xFF; p[1] = (v >> 8) & 0xFF; p[2] = (v >> 16) & 0xFF; p[3] = (v >> 24) & 0xFF;
}

void
pgo_posmap_init(PgoPosMap *m, const char *src, int srclen)
{
	m->src = src; m->srclen = srclen; m->byte = 0; m->chr = 0;
}

/* byte offset -> 0-based code point offset; src is valid UTF-8 without NULs */
int
pgo_cp(PgoPosMap *m, int byteoff)
{
	if (byteoff < 0)
		return -1;
	if (byteoff > m->srclen)
		byteoff = m->srclen;
	if (byteoff < m->byte)
		m->byte = m->chr = 0;
	m->chr += pg_mbstrlen_with_len(m->src + m->byte, byteoff - m->byte);
	m->byte = byteoff;
	return m->chr;
}

/* \ -> \\, LF -> \n, CR -> \r, TAB -> \t, other C0 and DEL -> \xHH; UTF-8 passes through */
void
pgo_append_escaped(StringInfo out, const char *s)
{
	for (; *s; s++)
	{
		unsigned char c = (unsigned char) *s;

		if (c == '\\') appendStringInfoString(out, "\\\\");
		else if (c == '\n') appendStringInfoString(out, "\\n");
		else if (c == '\r') appendStringInfoString(out, "\\r");
		else if (c == '\t') appendStringInfoString(out, "\\t");
		else if (c < 0x20 || c == 0x7f) appendStringInfo(out, "\\x%02X", c);
		else appendStringInfoChar(out, (char) c);
	}
}

void
pgo_append_event(StringInfo out, const char *level, int sqlerrcode, int cursorpos, const char *message)
{
	appendStringInfo(out, "!%s %s %d ", level, unpack_sql_state(sqlerrcode), cursorpos);
	pgo_append_escaped(out, message ? message : "");
	appendStringInfoChar(out, '\n');
}

static void
pgo_check_environment(void)
{
	if (GetDatabaseEncoding() != PG_UTF8)
		ereport(ERROR, (errcode(ERRCODE_FEATURE_NOT_SUPPORTED),
						errmsg("pg_parse_oracle requires a UTF8 database")));
}

/* ------------------------------ batches ------------------------------ */

typedef struct PgoBatch
{
	const unsigned char *data;
	Size		len;
	Size		pos;
} PgoBatch;

static void
pgo_batch_init(PgoBatch *b, bytea *batch)
{
	b->data = (const unsigned char *) VARDATA_ANY(batch);
	b->len = VARSIZE_ANY_EXHDR(batch);
	b->pos = PGO_MAGIC_LEN;
	if (b->len < PGO_MAGIC_LEN || memcmp(b->data, PGO_MAGIC, PGO_MAGIC_LEN) != 0)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
						errmsg("batch does not start with the PGOB1 magic")));
}

/* Returns false at end of batch; the text copy goes to CurrentMemoryContext. */
static bool
pgo_batch_next(PgoBatch *b, PgoRecord *r)
{
	const unsigned char *h;
	uint32		len;

	if (b->pos == b->len)
		return false;
	if (b->len - b->pos < PGO_HDR_LEN)
		ereport(ERROR, (errcode(ERRCODE_DATA_CORRUPTED),
						errmsg("truncated record header at batch offset %zu", b->pos)));
	h = b->data + b->pos;
	r->id = (int32) pgo_get_u32(h);
	r->mode = h[4];
	len = pgo_get_u32(h + 8);
	if (len > b->len - b->pos - PGO_HDR_LEN)
		ereport(ERROR, (errcode(ERRCODE_DATA_CORRUPTED),
						errmsg("record %d overruns the batch", r->id)));
	r->len = (int) len;
	r->text = palloc(len + 1);
	memcpy(r->text, h + PGO_HDR_LEN, len);
	r->text[len] = '\0';
	b->pos += PGO_HDR_LEN + len;

	r->invalid = NULL;
	if (r->mode > RAW_PARSE_PLPGSQL_ASSIGN3)
		r->invalid = "invalid mode";
	else if (memchr(r->text, '\0', len) != NULL)
		r->invalid = "record contains NUL";
	else if (!pg_verify_mbstr(PG_UTF8, r->text, (int) len, true))
		r->invalid = "record is not valid UTF-8";
	return true;
}

/* ------------------------- notices and GUCs -------------------------- */

static void
pgo_emit_log_hook(ErrorData *edata)
{
	if (pgo_notice_sink != NULL && (edata->elevel == NOTICE || edata->elevel == WARNING))
	{
		pgo_append_event(pgo_notice_sink, edata->elevel == NOTICE ? "NOTICE" : "WARNING",
						 edata->sqlerrcode, edata->cursorpos, edata->message);
		edata->output_to_server = false;	/* hook may only turn this off: keep log clean */
	}
	if (pgo_prev_emit_log_hook)
		pgo_prev_emit_log_hook(edata);
}

/*
 * emit_log_hook only sees messages with output_to_server set.  In PG 19
 * log_min_messages is a string GUC (optionally per backend type), so set it
 * through the GUC machinery, scoped to this call by a GUC nest level.
 * client_min_messages=error keeps NOTICE/WARNING away from psql.
 */
static int
pgo_push_gucs(bool capture_notices)
{
	int			nest = NewGUCNestLevel();

	(void) set_config_option("log_min_messages", capture_notices ? "notice" : "error",
							 PGC_SUSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("client_min_messages", "error",
							 PGC_USERSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	return nest;
}

static void
pgo_pop_gucs(int nest)
{
	AtEOXact_GUC(true, nest);
}

/* ------------------------------- parse ------------------------------- */

#define PGO_PARSE_NCOLS 13

static char *
pgo_stmt_summary(List *tree, PgoPosMap *map)
{
	StringInfoData buf;
	ListCell   *lc;

	initStringInfo(&buf);
	foreach(lc, tree)
	{
		Node	   *n = (Node *) lfirst(lc);

		if (buf.len > 0)
			appendStringInfoChar(&buf, ';');
		if (IsA(n, RawStmt))
		{
			RawStmt    *rs = (RawStmt *) n;
			int			start = pgo_cp(map, rs->stmt_location);
			int			end = pgo_cp(map, rs->stmt_len > 0 ? rs->stmt_location + rs->stmt_len : map->srclen);

			appendStringInfo(&buf, "%s|%d|%d", GetCommandTagName(CreateCommandTag(rs->stmt)), start, end);
		}
		else if (IsA(n, TypeName))
		{
			int			start = pgo_cp(map, ((TypeName *) n)->location);

			appendStringInfo(&buf, "TYPENAME|%d|%d", start, pgo_cp(map, map->srclen));
		}
		else
			appendStringInfo(&buf, "?%d|-1|-1", (int) nodeTag(n));
	}
	return buf.data;
}

static char *
pgo_tree_to_string(List *tree, int tree_format, char **err)
{
	MemoryContext cxt = CurrentMemoryContext;
	char	   *volatile result = NULL;

	PG_TRY();
	{
		result = tree_format == 2 ? nodeToStringWithLocations(tree) : nodeToString(tree);
	}
	PG_CATCH();
	{
		ErrorData  *e;

		MemoryContextSwitchTo(cxt);
		e = CopyErrorData();
		FlushErrorState();
		*err = psprintf("%s %s", unpack_sql_state(e->sqlerrcode), e->message);
		result = NULL;
	}
	PG_END_TRY();
	return result;
}

static void
pgo_parse_record(const PgoRecord *r, int tree_format, Datum *values, bool *nulls)
{
	MemoryContext reccxt = CurrentMemoryContext;
	StringInfoData notices;
	List	   *volatile tree = NIL;
	ErrorData  *volatile edata = NULL;
	PgoPosMap	map;

	initStringInfo(&notices);
	pgo_notice_sink = &notices;
	PG_TRY();
	{
		tree = raw_parser(r->text, (RawParseMode) r->mode);
	}
	PG_CATCH();
	{
		MemoryContextSwitchTo(reccxt);	/* errfinish() leaves us in ErrorContext */
		edata = CopyErrorData();		/* must not run in ErrorContext */
		FlushErrorState();
	}
	PG_END_TRY();
	pgo_notice_sink = NULL;

	pgo_posmap_init(&map, r->text, r->len);
	PGO_BOOL(2, edata == NULL);
	if (edata != NULL)
	{
		PGO_TEXT(3, unpack_sql_state(edata->sqlerrcode));
		PGO_INT(4, edata->cursorpos);
		PGO_TEXT(5, edata->message ? edata->message : "");
		if (edata->detail)
			PGO_TEXT(6, edata->detail);
		if (edata->hint)
			PGO_TEXT(7, edata->hint);
		PGO_TEXT(8, psprintf("%s:%d %s", edata->filename ? edata->filename : "?",
							 edata->lineno, edata->funcname ? edata->funcname : "?"));
	}
	if (notices.len > 0)
		PGO_TEXT(9, notices.data);
	if (edata == NULL)
	{
		PGO_TEXT(10, pgo_stmt_summary(tree, &map));
		if (tree_format > 0)
		{
			char	   *err = NULL;
			char	   *s = pgo_tree_to_string(tree, tree_format, &err);

			if (s != NULL)
				PGO_TEXT(11, s);
			else
				PGO_TEXT(12, err);
		}
	}
}

static Datum
pgo_parse_impl(FunctionCallInfo fcinfo, bytea *batch, int tree_format)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;
	MemoryContext reccxt;
	PgoBatch	b;
	int			nest;

	if (tree_format < 0 || tree_format > 2)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
						errmsg("tree_format must be 0 (none), 1 (nodeToString) or 2 (with locations)")));
	pgo_check_environment();
	InitMaterializedSRF(fcinfo, 0);
	pgo_batch_init(&b, batch);
	reccxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle record", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(true);
	PG_TRY();
	{
		for (;;)
		{
			Datum		values[PGO_PARSE_NCOLS];
			bool		nulls[PGO_PARSE_NCOLS];
			MemoryContext oldcxt;
			PgoRecord	r;

			CHECK_FOR_INTERRUPTS();		/* raw_parser itself never checks */
			MemoryContextReset(reccxt);
			oldcxt = MemoryContextSwitchTo(reccxt);
			if (!pgo_batch_next(&b, &r))
			{
				MemoryContextSwitchTo(oldcxt);
				break;
			}
			memset(values, 0, sizeof(values));
			memset(nulls, true, sizeof(nulls));
			PGO_INT(0, r.id);
			PGO_INT(1, r.mode);
			if (r.invalid != NULL)
				PGO_TEXT(5, r.invalid);			/* ok stays NULL */
			else
				pgo_parse_record(&r, tree_format, values, nulls);
			tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);	/* copies */
			MemoryContextSwitchTo(oldcxt);
		}
	}
	PG_FINALLY();
	{
		pgo_notice_sink = NULL;		/* on error the xact abort also unwinds the GUC level */
	}
	PG_END_TRY();
	pgo_pop_gucs(nest);
	MemoryContextDelete(reccxt);
	return (Datum) 0;
}

PG_FUNCTION_INFO_V1(pgo_parse);
Datum
pgo_parse(PG_FUNCTION_ARGS)
{
	return pgo_parse_impl(fcinfo, PG_GETARG_BYTEA_PP(0), PG_GETARG_INT32(1));
}

PG_FUNCTION_INFO_V1(pgo_parse_one);
Datum
pgo_parse_one(PG_FUNCTION_ARGS)
{
	text	   *src = PG_GETARG_TEXT_PP(0);
	int32		mode = PG_GETARG_INT32(1);
	int			len = VARSIZE_ANY_EXHDR(src);
	Size		total = VARHDRSZ + PGO_MAGIC_LEN + PGO_HDR_LEN + len;
	bytea	   *batch = (bytea *) palloc0(total);
	unsigned char *p = (unsigned char *) VARDATA(batch);

	if (mode < 0 || mode > RAW_PARSE_PLPGSQL_ASSIGN3)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE), errmsg("invalid mode %d", mode)));
	SET_VARSIZE(batch, total);
	memcpy(p, PGO_MAGIC, PGO_MAGIC_LEN);
	p += PGO_MAGIC_LEN;
	p[4] = (unsigned char) mode;
	pgo_put_u32(p + 8, (uint32) len);
	memcpy(p + PGO_HDR_LEN, VARDATA_ANY(src), len);
	return pgo_parse_impl(fcinfo, batch, PG_GETARG_INT32(2));
}

/* -------------------------------- lex -------------------------------- */

PG_FUNCTION_INFO_V1(pgo_lex);
Datum
pgo_lex(PG_FUNCTION_ARGS)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;
	bytea	   *batch = PG_GETARG_BYTEA_PP(0);
	bool		with_values = PG_GETARG_BOOL(1);
	MemoryContext reccxt;
	PgoBatch	b;
	int			nest;

	pgo_check_environment();
	InitMaterializedSRF(fcinfo, 0);
	pgo_batch_init(&b, batch);
	reccxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle lex", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(true);
	PG_TRY();
	{
		for (;;)
		{
			Datum		values[4];
			bool		nulls[4] = {false, false, true, true};
			MemoryContext oldcxt;
			PgoRecord	r;

			CHECK_FOR_INTERRUPTS();
			MemoryContextReset(reccxt);
			oldcxt = MemoryContextSwitchTo(reccxt);
			if (!pgo_batch_next(&b, &r))
			{
				MemoryContextSwitchTo(oldcxt);
				break;
			}
			values[0] = Int32GetDatum(r.id);
			values[1] = Int32GetDatum(r.mode);
			if (r.invalid == NULL)
			{
				StringInfoData core, base;

				initStringInfo(&core);
				initStringInfo(&base);
				pgo_lex_stream(&r, false, with_values, &core);
				pgo_lex_stream(&r, true, with_values, &base);
				values[2] = CStringGetTextDatum(core.data);
				values[3] = CStringGetTextDatum(base.data);
				nulls[2] = nulls[3] = false;
			}
			tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);
			MemoryContextSwitchTo(oldcxt);
		}
	}
	PG_FINALLY();
	{
		pgo_notice_sink = NULL;
	}
	PG_END_TRY();
	pgo_pop_gucs(nest);
	MemoryContextDelete(reccxt);
	return (Datum) 0;
}

/* ------------------------------- bench ------------------------------- */

static int64
pgo_bench_pass(const PgoRecord *recs, int nrecs, MemoryContext parsecxt)
{
	int64		errors = 0;

	for (int i = 0; i < nrecs; i++)
	{
		MemoryContext oldcxt = MemoryContextSwitchTo(parsecxt);
		volatile bool failed = false;

		PG_TRY();
		{
			(void) raw_parser(recs[i].text, (RawParseMode) recs[i].mode);
		}
		PG_CATCH();
		{
			MemoryContextSwitchTo(parsecxt);
			FlushErrorState();
			failed = true;
		}
		PG_END_TRY();
		MemoryContextSwitchTo(oldcxt);
		MemoryContextReset(parsecxt);		/* frees scanner, literal buffer, tree */
		if (failed)
			errors++;
		CHECK_FOR_INTERRUPTS();
	}
	return errors;
}

PG_FUNCTION_INFO_V1(pgo_bench);
Datum
pgo_bench(PG_FUNCTION_ARGS)
{
	bytea	   *batch = PG_GETARG_BYTEA_PP(0);
	int32		npasses = PG_GETARG_INT32(1);
	TupleDesc	tupdesc;
	PgoBatch	b;
	PgoRecord  *recs;
	int			nrecs = 0, cap = 1024, nest;
	int64		bytes = 0, errors = 0, total_ns;
	MemoryContext parsecxt;
	instr_time	start, elapsed;
	Datum		values[7];
	bool		nulls[7] = {false, false, false, false, false, false, false};

	if (get_call_result_type(fcinfo, NULL, &tupdesc) != TYPEFUNC_COMPOSITE)
		elog(ERROR, "return type must be a row type");
	if (npasses < 1)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE), errmsg("npasses must be >= 1")));
	pgo_check_environment();
	pgo_batch_init(&b, batch);
	recs = palloc_array(PgoRecord, cap);
	for (;;)
	{
		if (nrecs == cap)
			recs = repalloc_array(recs, PgoRecord, cap *= 2);
		if (!pgo_batch_next(&b, &recs[nrecs]))
			break;
		if (recs[nrecs].invalid != NULL)
			continue;
		bytes += recs[nrecs].len;
		nrecs++;
	}
	parsecxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle bench", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(false);					/* no NOTICE/WARNING noise anywhere */
	(void) pgo_bench_pass(recs, nrecs, parsecxt);	/* warm-up */
	INSTR_TIME_SET_CURRENT(start);
	for (int pass = 0; pass < npasses; pass++)
		errors += pgo_bench_pass(recs, nrecs, parsecxt);
	INSTR_TIME_SET_CURRENT(elapsed);
	INSTR_TIME_SUBTRACT(elapsed, start);
	pgo_pop_gucs(nest);
	MemoryContextDelete(parsecxt);

	total_ns = (int64) INSTR_TIME_GET_NANOSEC(elapsed);
	values[0] = Int32GetDatum(nrecs);
	values[1] = Int64GetDatum(bytes);
	values[2] = Int32GetDatum(npasses);
	values[3] = Int64GetDatum(errors / npasses);
	values[4] = Int64GetDatum(total_ns);
	values[5] = Float8GetDatum(nrecs > 0 ? (double) total_ns / ((double) nrecs * npasses) : 0.0);
	values[6] = Float8GetDatum(total_ns > 0 ? ((double) bytes * npasses / 1e6) / ((double) total_ns / 1e9) : 0.0);
	PG_RETURN_DATUM(HeapTupleGetDatum(heap_form_tuple(BlessTupleDesc(tupdesc), values, nulls)));
}

/* ---------------------------- token names ---------------------------- */

PG_FUNCTION_INFO_V1(pgo_token_names);
Datum
pgo_token_names(PG_FUNCTION_ARGS)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;

	InitMaterializedSRF(fcinfo, 0);
	for (int i = 0; i < pgo_token_count(); i++)
	{
		int			code;
		const char *name;
		Datum		values[2];
		bool		nulls[2] = {false, false};

		pgo_token_at(i, &code, &name);
		values[0] = Int32GetDatum(code);
		values[1] = CStringGetTextDatum(name);
		tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);
	}
	return (Datum) 0;
}

/* ---------------------- capture (patched builds) ---------------------- */

#ifdef PGO_HAVE_RAW_PARSER_HOOK
static char *pgo_capture_dir = NULL;
static int	pgo_capture_fd = -1;
static uint32 pgo_capture_seq = 0;
static raw_parser_hook_type pgo_prev_raw_parser_hook = NULL;

/* record "PGOC1": u32 seq, u8 mode, u8 toplevel, u8 applen, u8 0, u32 len, app, text.
 * One write() per record, one file per backend; never ereport from here. */
static void
pgo_raw_parser_hook(const char *str, RawParseMode mode)
{
	if (pgo_capture_dir != NULL && pgo_capture_dir[0] != '\0')
	{
		if (pgo_capture_fd < 0)
		{
			char		path[MAXPGPATH];

			snprintf(path, sizeof(path), "%s/cap-%d.pgoc", pgo_capture_dir, (int) MyProcPid);
			pgo_capture_fd = open(path, O_WRONLY | O_CREAT | O_APPEND | PG_BINARY, 0600);
		}
		if (pgo_capture_fd >= 0)
		{
			const char *app = application_name ? application_name : "";
			size_t		applen = Min(strlen(app), 255);
			size_t		len = strlen(str);
			size_t		total = 12 + applen + len;
			unsigned char *buf = palloc_extended(total, MCXT_ALLOC_NO_OOM);

			if (buf != NULL)
			{
				pgo_put_u32(buf, pgo_capture_seq++);
				buf[4] = (unsigned char) mode;
				buf[5] = (str == debug_query_string);	/* top-level: exec_simple_query/exec_parse_message */
				buf[6] = (unsigned char) applen;
				buf[7] = 0;
				pgo_put_u32(buf + 8, (uint32) len);
				memcpy(buf + 12, app, applen);
				memcpy(buf + 12 + applen, str, len);
				if (write(pgo_capture_fd, buf, total) < 0)
				{
					/* ignore: capture is best effort */
				}
				pfree(buf);
			}
		}
	}
	if (pgo_prev_raw_parser_hook)
		pgo_prev_raw_parser_hook(str, mode);
}
#endif

void
_PG_init(void)
{
	pgo_prev_emit_log_hook = emit_log_hook;
	emit_log_hook = pgo_emit_log_hook;		/* passive unless pgo_notice_sink != NULL */
#ifdef PGO_HAVE_RAW_PARSER_HOOK
	DefineCustomStringVariable("pg_parse_oracle.capture_dir",
							   "Directory receiving raw_parser() capture files.",
							   NULL, &pgo_capture_dir, "", PGC_SUSET, 0, NULL, NULL, NULL);
	MarkGUCPrefixReserved("pg_parse_oracle");
	pgo_prev_raw_parser_hook = raw_parser_hook;
	raw_parser_hook = pgo_raw_parser_hook;
#endif
}
```

### 2.6 Correctness notes for the module

**Error handling**
- `CopyErrorData()` asserts that it is not running in `ErrorContext`, and `errfinish()` longjmps with `ErrorContext` still current. So every `PG_CATCH` first switches back to the per-record context, then copies, then calls `FlushErrorState()`.
- Locals assigned inside `PG_TRY` and read afterwards are `volatile`.
- Memory reached through pointers (`StringInfo`, the result arrays) is safe without `volatile`.

**Memory**
- There is one `AllocSet` per call, reset per record.
- `tuplestore_putvalues` copies the datums, so per-record data can live in the reset context.
- Large records are fine: the scanner `pfree`s buffers ≥ 8 kB, and the context reset reclaims the rest.

**Separation of failures**
- Parse failure, tree-serialization failure (54001 from `check_stack_depth`) and invalid records (`ok IS NULL`) are reported separately.
- A record is never misreported as a parse error because of oracle-side work.

**Notices**
- Captured NOTICE/WARNING are exactly those emitted before the error, in order.
- In `pgo_lex` they are interleaved at the point of emission. With `base_yylex` this can be before the previous token is emitted, because the filter lexes one token ahead.

**Encoding**
- Records are validated (UTF-8, no NUL) before parsing. A real server rejects such input at the protocol layer before `raw_parser`, so these records are marked "not representable" and excluded from comparison.
- The C# lexer receives UTF-16, so lone surrogates are also excluded.

**Robustness**
- A crashing input kills the backend. The postmaster restarts (`restart_after_crash=on`) and the runner bisects the batch (section 3.4).
- One possible source of crashes: unbounded recursion in error paths such as `exprLocation` on a 10⁶-term left-deep `ORDER BY` expression.

### 2.7 `tools/oracle/selftest.sql`: the design's vectors as a build gate

```sql
\set ON_ERROR_STOP 1
CREATE TEMP TABLE pgo_vectors (n int, mode int, src text, ok bool, sqlstate text, pos int,
                               message text, hint text, notices text);
INSERT INTO pgo_vectors VALUES
 ( 1,0,'SELECT NULL IS NULL IS NULL', true,NULL,NULL,NULL,NULL,NULL),
 ( 2,0,'SELECT 1 select', true,NULL,NULL,NULL,NULL,NULL),
 ( 3,0,'SELECT x NOT NULL', false,'42601',14,'syntax error at or near "NULL"',NULL,NULL),
 ( 4,0,'WITH ordinality AS (SELECT 1) SELECT * FROM ordinality', true,NULL,NULL,NULL,NULL,NULL),
 ( 5,0,'SELECT 1 WITH ORDINALITY', false,'42601',10,'syntax error at or near "WITH"',NULL,NULL),
 ( 6,0,'SELECT * FROM NOT ''abc', false,'42601',19,'unterminated quoted string at or near "''abc"',NULL,NULL),
 ( 7,0,'SELECT 1 U&''x'' UESCAPE ''!''', false,'42601',10,'syntax error at or near "U&''x'' UESCAPE ''!''"',NULL,NULL),
 ( 8,0,'SELECT U&''\0041'' UESCAPE ''+''', false,'42601',26,'invalid Unicode escape character at or near "''+''"',NULL,NULL),
 ( 9,0,'SELECT U&''\D800''', false,'42601',16,'invalid Unicode surrogate pair',NULL,NULL),
 (10,0,'SELECT U&''''''\0000''', false,'42601',12,'invalid Unicode escape value',NULL,NULL),
 (11,0,'SELECT E''\u00''', false,'22025',10,'invalid Unicode escape','Unicode escapes must be \uXXXX or \UXXXXXXXX.',NULL),
 (12,0,'SELECT E''\000''', false,'22021',0,'invalid byte sequence for encoding "UTF8": 0x00',NULL,NULL),
 (13,0,'SELECT 0b102', false,'42601',8,'trailing junk after numeric literal at or near "0b102"',NULL,NULL),
 (14,0,'SELECT 1..2', false,'42601',9,'syntax error at or near ".."',NULL,NULL),
 (15,0,'SELECT ''a'' ''b''', false,'42601',12,'syntax error at or near "''b''"',NULL,NULL),
 (16,0,'SELECT ''😀'' x y', false,'42601',14,'syntax error at or near "y"',NULL,NULL),
 (17,0,'SELECT 1 + -- trailing comment', false,'42601',31,'syntax error at end of input',NULL,NULL),
 (18,0,'CREATE TABLE a[1] (x int)', false,'42601',19,'syntax error at or near "("',NULL,NULL),
 (19,0,'SELECT a.*.b FROM t', false,'42601',14,'improper use of "*" at or near "FROM"',NULL,NULL),
 (20,0,'SELECT 1 FETCH FIRST ROW WITH TIES x', false,'42601',26,'WITH TIES cannot be specified without ORDER BY clause',NULL,NULL),
 (21,0,'SELECT sum(x) OVER (ROWS UNBOUNDED FOLLOWING) FROM t', false,'42P20',26,'frame start cannot be UNBOUNDED FOLLOWING',NULL,NULL),
 (22,0,'CREATE GLOBAL TEMP TABLE t (x int)', true,NULL,NULL,NULL,NULL,
       E'!WARNING 01000 8 GLOBAL is deprecated in temporary table creation\n'),
 (23,0,'SELECT 1 AS ' || repeat('a',64), true,NULL,NULL,NULL,NULL,
       '!NOTICE 42622 0 identifier "' || repeat('a',64) || '" will be truncated to "' || repeat('a',63) || '"' || E'\n'),
 (24,2,'SELECT 1', false,'42601',1,'syntax error at or near "SELECT"',NULL,NULL),
 (25,0,'SELECT ' || repeat('(',9994) || '1' || repeat(')',9994), false,'42601',10003,'memory exhausted at or near ")"',NULL,NULL);
DO $$
DECLARE failures text;
BEGIN
  SELECT string_agg(format('#%s: ok=%s state=%s pos=%s msg=%L hint=%L notices=%L',
                           v.n, p.ok, p.sqlstate, p.cursorpos, p.message, p.hint, p.notices), E'\n' ORDER BY v.n)
    INTO failures
    FROM pgo_vectors v CROSS JOIN LATERAL pgo_parse_one(v.src, v.mode) p
   WHERE p.ok IS DISTINCT FROM v.ok OR p.sqlstate IS DISTINCT FROM v.sqlstate
      OR coalesce(p.cursorpos,0) <> coalesce(v.pos,0) OR p.message IS DISTINCT FROM v.message
      OR p.hint IS DISTINCT FROM v.hint OR p.notices IS DISTINCT FROM v.notices;
  IF failures IS NOT NULL THEN RAISE EXCEPTION E'pg_parse_oracle self-test failed:\n%', failures; END IF;
END $$;
```

---

## 3. Driver: C# `OracleRunner` (Windows) ↔ WSL

### 3.1 Process invocation

`IOracleHost` has two implementations:
- `WslOracleHost` for this machine;
- `LocalLinuxHost`, which runs `bash tools/oracle/oracle.sh …` directly for Linux CI.

```csharp
public sealed class WslOracleHost(string distro, string repoRoot) : IOracleHost
{
    // C:\x\y -> /mnt/c/x/y (default automount root; or call `wsl.exe --exec wslpath -a -u` once and cache)
    public string ToLinuxPath(string p) =>
        "/mnt/" + char.ToLowerInvariant(p[0]) + p[2..].Replace('\\', '/');

    public async Task<int> RunAsync(string command, IReadOnlyList<string> args, Stream stdout,
                                    StringBuilder stderr, CancellationToken ct)
    {
        var psi = new ProcessStartInfo("wsl.exe")
        {
            UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        psi.Environment["WSL_UTF8"] = "1";           // wsl.exe's own messages in UTF-8, not UTF-16LE
        // --exec: argv goes straight to execve; no Linux shell re-parses quotes/$VAR/parentheses
        foreach (var a in (string[])["-d", distro, "--exec", "/bin/bash",
                     ToLinuxPath(Path.Combine(repoRoot, "tools", "oracle", "oracle.sh")), command])
            psi.ArgumentList.Add(a);
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("wsl.exe failed to start");
        p.StandardInput.Close();
        var err = p.StandardError.ReadToEndAsync(ct);
        await p.StandardOutput.BaseStream.CopyToAsync(stdout, ct);   // raw UTF-8 bytes, no code-page conversion
        await p.WaitForExitAsync(ct);
        stderr.Append(await err);
        return p.ExitCode;    // 0 ok, 2 connection lost (crash), 3 SQL error, 4 not built
    }
}
```

Pitfalls handled:
- Never pass the command through `wsl.exe <cmdline>` without `--exec`.
- Never spawn from Git Bash (MSYS path mangling). If unavoidable, set `MSYS_NO_PATHCONV=1`.
- Read stdout as bytes.
- The first call may boot the VM, which takes 1–3 s.
- The distro name is configurable (`PGO_WSL_DISTRO`, default `Ubuntu-26.04`).

### 3.2 File exchange

- **Batches.** The runner writes `<repo>/artifacts/oracle/work/<run-id>/b0001.pgob`; `artifacts/` is gitignored. It passes the `/mnt/c/...` path. The server process reads it through `pg_read_binary_file`, which is allowed because the session is superuser.
- **Why /mnt/c.** The 9P throughput (hundreds of MB/s for sequential reads) is ample for batches of 2 MB.
- **Results.** These come back on stdout, so nothing is written to `/mnt/c` from Linux.
- **`\\wsl.localhost\Ubuntu-26.04\home\brar\pgparser\…` is read-only diagnostics.** The runner reads `server.log` and `artifacts/` (gram.c, gram.output) from there. It never writes into the Linux filesystem from Windows.
- **Importing grammar artefacts.** `OracleRunner grammar import` copies the artefacts and converts them (section 6.2).

### 3.3 Formats

**`PGOB1` batch writer.** The first 8 bytes are `PGOB1\0\0\0`. Each record is `u32 id | u8 mode | u8 flags=0 | u16 0 | u32 len | len bytes UTF-8`.

```csharp
static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);
static void WriteBatch(Stream s, IEnumerable<(int Id, byte Mode, string Text)> records)
{
    Span<byte> h = stackalloc byte[12];
    s.Write("PGOB1\0\0\0"u8);
    foreach (var (id, mode, text) in records)
    {
        byte[] utf8 = StrictUtf8.GetBytes(text);     // lone surrogates throw -> record marked "unrepresentable"
        h.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(h, id);
        h[4] = mode;
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], utf8.Length);
        s.Write(h); s.Write(utf8);
    }
}
```

Batch ids are local (0…n−1). The runner maps them back to content-hash ids.

**Output** is COPY text format: one row per line, fields separated by TAB, `\N` for NULL.
- Escapes are `\\ \b \f \n \r \t \v`. COPY never emits raw CR or LF inside a field.
- `parse` columns: `id, mode, ok(t|f|\N), sqlstate, cursorpos, message, detail, hint, errsource, notices, stmts, tree, tree_error`.
- `lex` columns: `id, mode, corehash, basehash`, or the full `core, base` dumps in `full` mode.
- `bench`: one row.

The reader splits on `\n` and then on `\t`, unescapes each field, and decodes as strict UTF-8.

### 3.4 Parallelism, retries, crash isolation

- Batches hold at most 5,000 records or 2 MB.
- Up to `J = min(16, cores/2)` `wsl.exe` processes run concurrently, each on its own psql session.
- **Throughput.** raw_parser parses tens of MB/s, so a full static corpus (~80k records) takes well under a minute wall-clock including lexer dumps.
- **Exit code 2 means a backend crashed.** That kills all in-flight sessions, because the postmaster reinitializes.
  - Every failed batch is retried once.
  - A batch that fails twice is bisected down to single records.
  - The guilty record is recorded as `=skip crash` together with the stderr text and the `server.log` excerpt.
- **Exit code 3 (SQL error)** is reported as an infrastructure failure, for example a stale extension.
- **Stamp check.** `oracle.sh stamp` is compared with the `pg=` value in the golden-file headers. A mismatch means **drift**: REL_19_STABLE advanced, so the corpus must be re-recorded.

### 3.5 Runner commands

| Command | What it does |
|---|---|
| `oracle build\|start\|stop\|status` | Wraps the scripts |
| `extract` | Section 4 |
| `generate coverage\|lrstates\|actions\|depth` | Section 6 |
| `fuzz --seed --count` | Mutation fuzzing |
| `record [--source …] [--force]` | Runs the oracle and rewrites `.pgo` files deterministically |
| `verify --sample N` | Detects drift |
| `explain <id\|--sql text --mode m>` | Side by side: PG parse result + full lexer dumps + tree (format 2) vs the C# result vs the grammar-oracle trace around the error |
| `minimize <id>` | ddmin |
| `adopt <id…>` | Moves records into `regressions.pgo` |
| `report` | Section 7 |
| `bench` | `pgo_bench` vs the C# BenchmarkDotNet run on identical batches |

---

## 4. Corpus extraction with psql semantics

### 4.1 Sources

All sources are read **as git blobs at the oracle's pinned commit** (from `STAMP`, via `git cat-file --batch`). This keeps corpus and oracle in sync and avoids any working-tree CRLF issues.

| Source | Files | Unit |
|---|---|---|
| `src/test/regress/sql/*.sql` | 241 | psql emulation |
| `contrib/*/sql/*.sql` | 214 | psql emulation |
| `src/test/modules/*/sql/*.sql` | 129 | psql emulation |
| `src/pl/*/sql`, `src/pl/plpgsql/src/sql` | ~66 | psql emulation |
| `src/test/mb/sql`, `src/tutorial/*.source` | — | psql emulation |
| `src/backend/catalog/*.sql` | 3 | psql emulation |
| `*.spec` (isolation) | 173 | one record per SQL block |
| `contrib/*/*--*.sql` extension scripts | ~200 | whole script **and** split statements |
| `doc/src/sgml/**/*.sgml` | 2695 programlistings | psql emulation after de-SGML |
| `doc/src/sgml/func/*.sgml` | ~1–2k examples | `SELECT <expr>` |
| capture build (optional) | live | every `raw_parser` call with its mode |

### 4.2 `PsqlScriptEmulator` (static, mirrors `mainloop.c` + `psqlscan.l` + `psqlscanslash.l`)

Every emitted string is a valid test input whatever psql would have done. **Extraction fidelity affects only coverage and the `SqlScript.Split` tests, never oracle correctness.**

The rules below copy psql 19 exactly where that is possible statically.

**1. Line loop**
- Lines are split on `\n` only; `\r` stays part of the line, as with `fgets`.
- Before scanning a line, if the query buffer is non-empty, append `\n` and remember `added_nl_pos`.

**2. SQL scanning** reuses the product's psqlscan state machine:
- the same quote, comment and dollar-quote states as `scan.l`;
- `paren_depth`;
- `begin_depth`, counted only when the first unquoted words outside parentheses form `CREATE [OR REPLACE] FUNCTION|PROCEDURE`. Inside such a statement `BEGIN` increments, `CASE` increments only when already ≥1, and `END` decrements;
- `init_idents`, the first 8 unquoted identifiers outside parentheses.

**3. Whitespace and `--` comments are not echoed while the buffer is empty**, so leading comments are not part of a statement. `/* */` comments **are** echoed.

**4. Statement end**
- `;` at `paren_depth==0 && begin_depth==0` appends `;` and emits the buffer, then resets the scanner (`psql_scan_reset`) and continues on the same line.
- `\;` and `\:` emit `;` or `:` into the buffer without terminating. At top level `\;` also resets `init_idents` and counts COPY. So `SELECT 1 \; SELECT 2;` becomes the single record `SELECT 1 ; SELECT 2;`.

**5. COPY FROM STDIN detection** (`psqlscan_is_copy_from_stdin`):
- `idents[0]` is COPY, and somewhere in `idents[1..6]` a FROM is immediately followed by STDIN|STDOUT;
- it is counted per `;`-subcommand plus the trailing one.
- When a buffer with count n is emitted, **immediately** consume n data blocks from the following lines. A block ends at a line `\.`, accepting `\.\r` as well, or at EOF. psql 19 eats the data even if the COPY fails, so this is exact.
- `\copy … from stdin` consumes one block. `pstdin` consumes none.

**6. Variable interpolation** happens in SQL scanning outside quotes and comments, and `::` and `:=` take precedence:
- `:name` is replaced by the value text, which is then scanned as input. An undefined name is left verbatim.
- `:'name'` becomes a libpq `PQescapeLiteral` result: `'…'` with `'`→`''`. If the value contains a backslash it becomes ` E'…'` with a leading space and `\`→`\\`.
- `:"name"` becomes `"…"` with `"`→`""`.
- `:{?name}` becomes `TRUE`/`FALSE`.

**7. Meta-commands** start at an unquoted `\`. If nothing but the added newline was buffered, that newline is stripped. The name runs to whitespace or `\`. The rest of the line is consumed except after a `\\` separator, and `\!`, `\copy`, `\help` and `\sf` take the whole line.
- **Sending commands:** `\g`, `\gx`, `\gset`, `\gexec`, `\gdesc`, `\crosstabview`, `\watch`, `\parse`, `\sendpipeline`.
  - They emit the buffer, and with an **empty buffer they re-emit the previous one** (`copy_previous_query`).
  - `\gset [prefix]` marks later uses of unknown variables as *dynamic*.
  - `\gexec` output is unknown statically; the capture build supplies it.
- **Other effects:**
  - `\r` clears the buffer.
  - `\set` sets a variable to the concatenation of its arguments, after quote processing and interpolation.
  - `\unset` removes a variable.
  - `\getenv var ENV` uses a fixed environment: `PG_ABS_SRCDIR=/pg/src/test/regress`, `PG_ABS_BUILDDIR=/pg/build/src/test/regress`, `PG_LIBDIR=/pg/lib`, `PG_DLSUFFIX=.so`, `MYVAR=…`, `PG_TEST_TIMEOUT_DEFAULT=180`.
  - `\i` and `\ir` are followed recursively.
  - `\if`, `\elif`, `\else` and `\endif` are not evaluated: all branches are extracted and their records tagged `cond`.
  - `\bind`, `\bind_named`, `\close_prepared`, `\startpipeline` and similar do not change the buffer.
  - Everything else is ignored.
- At EOF a non-empty buffer is emitted.

**8. Tags** are attached per record: `copy`, `dynamic-var`, `cond`, `meta-send:\gset` and so on. Records are deduplicated by content hash, keeping the first origin `file:line`.

### 4.3 Isolation specs

These follow `specscanner.l`.
- Outside blocks, `#` comments are skipped and `"…"` identifiers are honoured.
- A block starts at `{` followed by whitespace and ends at the **first** `}` preceded by optional whitespace. There is no nesting and no quote awareness.
- Leading and trailing whitespace is trimmed.
- Each `setup`, `teardown` and `step` block becomes one record. It is sent as a single multi-statement string, as isolationtester does with `PQsendQuery`.

### 4.4 Doc programlistings

1. Decode `<![CDATA[…]]>` and entities: `&lt; &gt; &amp; &quot; &apos; &#N;`.
2. If the block contains `<userinput>`, keep only the `<userinput>` contents, joined by newlines.
3. Otherwise, if lines start with a psql prompt (`name=>`, `name=#`, `=>`, `=#`, `->`, `-#`), keep the text after the prompt and drop the output lines.
4. Strip tags: `<replaceable>x</replaceable>` becomes x, `<optional>` keeps its content, and `<co …/>` and `<lineannotation>…` are removed.
5. Keep the block only if its first word is in the FIRST set of gram.y's `stmt` (computed by GrammarTools), or is `(`, `WITH`, `VALUES`, `TABLE` or `EXPLAIN`.
6. Split with the emulator and tag the records `doc`.

### 4.5 Function-doc examples

1. In `doc/src/sgml/func/*.sgml`, match `<literal>(?<e>…)</literal>\s*<returnvalue>` inside `<para>` elements that are not `role="func_signature"`.
2. Decode entities and strip inner tags.
3. Emit `SELECT <e>`, unless `e` already starts with SELECT, VALUES, WITH or TABLE.

### 4.6 Extension and catalog scripts

Do what `execute_extension_script` does:
1. Remove `^\\echo.*$` lines.
2. Substitute `@extschema@`→`public`, `@extschema:x@`→`public`, `@extowner@`→`postgres` and `MODULE_PATHNAME`→`$libdir/<ext>`.
3. Emit the **whole script as one record**, because the server parses it as one string, and also emit the split statements.

### 4.7 Live capture (optional, recommended before M10)

`capture.sh` produces `cap-<pid>.pgoc` files. The runner converts them into `capture/<application_name>.pgo`. pg_regress sets `PGAPPNAME=pg_regress/<test>`, which gives per-test grouping.

Uses:
- **(a)** The `toplevel` sequences per regress test are **ground truth for `SqlScript.Split`**. The static extraction must equal them, apart from records tagged `dynamic-var`/`cond`.
- **(b)** They are the only realistic corpus for `RAW_PARSE_TYPE_NAME` (via `parseTypeString`) and `RAW_PARSE_PLPGSQL_EXPR/ASSIGN1-3` (via `check_sql_expr` and SPI) before M12.
- **(c)** They include `\gexec`- and `format()`-generated SQL.

---

## 5. Recorded expectations committed to the test project

### 5.1 Golden file format `.pgo` v1

**Location.** Files live in `tests/PostgreSQL.Parser.Tests/Oracle/<corpus>/<relative-path>.pgo`, one file per source file. Examples:
- `pg/src/test/regress/sql/select.sql.pgo`
- `capture/pg_regress/plpgsql.pgo`
- `generated/coverage.pgo`, `generated/lrstates.pgo`, `generated/actions.pgo`
- `fuzz/fuzz-0001.pgo`
- `regressions.pgo`, `vectors.pgo`, `lexer.pgo`

```
#pgo v1 source=pg:src/test/regress/sql/select.sql
#pg REL_19_STABLE 4a80214270a76316d2967ed1275b969914fa0267 (19beta4)
#oracle pg_parse_oracle 1.0 bison 3.8.2 flex 2.6.4 recorded 2026-10-01
@8f14e45fceea167a sql 10 src/test/regress/sql/select.sql:118
SELECT 1 +
=err 42601 11 syntax error at end of input
~src scan.l:1150 scanner_yyerror
~lex 3f9a0c1d2e4b5a69 3f9a0c1d2e4b5a69
@c9f0f895fb98ab91 sql 9 src/test/regress/sql/select.sql:120 (+2)
SELECT 1;
=ok
~stmts SELECT|0|8
~lex 1b2c… 1b2c…
```

**Record header** is `@<id> <mode> <bytes> <origin>`.
- **id**: the first 16 hex characters of SHA-256 over `mode-byte ‖ UTF-8 text`.
- **mode**: one of `sql`, `type`, `expr`, `assign1`, `assign2`, `assign3`.
- **bytes**: the UTF-8 length of the text that follows. The text is length-prefixed and followed by one `\n`, so it may contain anything: CR, `@`, lines starting with `=`.
- For huge generated inputs `bytes` is `-` and the origin is a generator spec, for example `gen:depth(parens,9994)`. The test regenerates the text and checks the id.

**Annotations**, in this order:
- `=ok`, `=err <sqlstate> <pos> <msg>` or `=skip <reason>`;
- `=detail`, `=hint`;
- `=notice <LEVEL> <sqlstate> <pos> <msg>`, repeated in order;
- `~stmts`, `~lex <core16> <base16>`, `~src <errsource>`, and optionally `~tree <hash16>` (nodeToString without locations).

Text fields use the same escaping as the canonical dump: `\\ \n \r \t \xHH`.

**Ordering.** Corpus files keep source order, so diffs read like the PG test file. Generated and fuzz files are sorted by id.

**Diffs.** A behaviour change in REL_19_STABLE shows up as changed `=` lines directly under the statement.

**`.gitattributes`:** `*.pgo -text diff linguist-generated=true`. `-text` is mandatory because records may contain CR.

**Size** is about 12–15 MB for all static corpora, roughly 3 MB compressed in git. The tables `gram.tables.json.gz` (~0.4 MB) and `gram.output.gz` (1.15 MB) go under `tests/PostgreSQL.Parser.GrammarTools/Data/REL_19/`.

### 5.2 Canonical lexer dump (implemented in C above and identically in C# tests)

```
line   := TOKEN | EVENT
TOKEN  := NAME ' ' START ' ' END [ ' s:' ESC | ' i:' INT ] '\n'
EVENT  := '!' (NOTICE|WARNING|ERROR) ' ' SQLSTATE ' ' CURSORPOS ' ' ESC '\n'
```

- **NAME** is the bison token name from gram.h, for example IDENT, SELECT, NULL_P or NOT_LA.
  - End of input is written `$end`.
  - A single-character token is written `'c'` for printable ASCII other than `'` and `\`, and `'\xHH'` otherwise.
- **START and END** are 0-based code-point offsets; END is exclusive and covers string continuations and merged `U&… UESCAPE '…'`.
- **Values:**
  - `s:` for IDENT, UIDENT, FCONST, SCONST, USCONST, BCONST, XCONST and Op. These are the lexer values: downcased and truncated identifiers, de-escaped strings, `b…`/`x…` bit strings.
  - `i:` for ICONST and PARAM.
- **Streams.** The core stream is `core_yylex`; the base stream is `base_yylex`. A stream ends after `$end` or after the first `!ERROR`.
- **Hash** is SHA-256 over the UTF-8 bytes, keeping the first 16 lowercase hex digits. The server computes it in SQL in `hash` mode.
- **Where full dumps are stored.** The main corpora keep only hashes. The curated `lexer.pgo` stores full dumps (`~core <bytes>\n<dump>\n~base <bytes>\n<dump>\n`). It covers all literal forms, operators, numeric junk, Unicode escapes and errors, and is generated plus mined from corpus tokens.
- **On a hash mismatch** the test prints the C# dump and the command to run: `OracleRunner explain <id>`.

### 5.3 Consumption in tests (no WSL)

`PgoCorpus` loads the files, which are copied to the output with `<None Include="Oracle\**\*.pgo" CopyToOutputDirectory="PreserveNewest" />`, and verifies the ids.

- **Theory granularity:** one theory row per `.pgo` file (~800 rows), each failing with an aggregated report. That keeps xunit discovery cheap.
- **`LexerOracleTests`:** compare `~lex` hashes, and full dumps for `lexer.pgo`.
- **`ParserOracleTests`:** compare `ok`, then the **first Error-severity diagnostic** as sqlstate, 1-based code-point position, message, detail and hint. Then compare the ordered NOTICE/WARNING list before it, then `~stmts` (spans + CommandTag mapping, report-only until M4).
- **`RoundTripTests`:** `ToFullString()` equals the text for every record.
- **`RecoveryTests`:** pairs `S_bad; S_ok` built from records with known outcomes.
- **`GrammarOracleTests`:** seeded generated inputs compared with the in-process grammar oracle. These need no recordings, and records with uncertain action or lexer outcomes are skipped.
- **Known differences:** `Oracle/known-diffs.tsv` (`id field since reason`). Listed mismatches are expected; a listed id that starts matching fails the test, so the list cannot rot. Milestone gates require the list to be empty for the area.

### 5.4 Re-recording

- `record` rewrites the files deterministically. It refuses to mix stamps.
- `git diff tests/**/Oracle` is the review artefact for a REL_19_STABLE bump.

---

## 6. Grammar tools (test-only): generation, LALR grammar oracle, fuzzing

### 6.1 gram.y reader

**Scope.** It handles the prologue, the declarations (`%token <t>`, `%type`, `%left/%right/%nonassoc`, `%union`, `%pure-parser`, `%expect`, `%name-prefix`, `%locations`, `%parse-param`, `%lex-param`), the rules and the epilogue.

**Actions** `{…}` are captured with balanced braces, skipping C strings, character literals and comments. `/*EMPTY*/` marks an empty alternative.

**Numbering** follows bison: rule 0 is `$accept: parse_toplevel $end`, then the rules in source order. There are no mid-rule actions.

**Cross-check.** The reader must reproduce `yyr1`, `yyr2` and `yyrline` from the imported tables exactly, plus the 3477 rules and 744 nonterminals. A failure means the reader is wrong.

**Per-rule metadata:**
- `%prec`;
- action text;
- `ErrorFlags`: the action contains `ereport(ERROR`, `parser_yyerror`, or calls a raising helper (`check_qualified_name`, `check_func_name`, `check_indirection`, `makeColumnRef`, `makeRangeVarFrom*`, `insertSelectOptions`, `SplitColQualList`, `processCASbits`, `mergeTableFuncParameters`, `makeOrderedSetArgs`, `parsePartitionStrategy`, `preprocess_pub*`);
- `WarnFlags`;
- **action hints**: literals compared with `$n` (`strcmp($2, "permissive")`, `pg_strcasecmp`) and numeric tests on `$n` (`if ($2 < 1)`).

### 6.2 LALR grammar oracle (`GrammarTools.Lalr`)

**Import.** `OracleRunner grammar import` parses the oracle build's `gram.c` and `gram.h`: `yytranslate`, `yypact`, `yydefact`, `yypgoto`, `yydefgoto`, `yytable`, `yycheck`, `yyr1`, `yyr2`, `yyrline`, `yytname`, the `YY*` constants and the token enum. It writes `gram.tables.json.gz`.

**Simulator.** This is an exact port of the bison 3.8 `yacc.c` loop: default reductions, `YYTABLE_NINF` explicit errors from `%nonassoc`, and stack growth from 200 to a capped 10000 producing "memory exhausted". Before it runs, the `base_yylex` filter is applied to core tokens: the `*_LA` rules and the U& merge.

```csharp
// returns Accept | SyntaxError(tokenIndex) | Exhausted(tokenIndex); reports reductions and token fetches
int i = 0, la = -1, size = 200, state = 0; var stack = new List<int> { 0 };
while (true) {
  if (stack.Count >= size) { if (size >= 10000) return Exhausted(la < 0 ? i - 1 : i); size = Math.Min(size * 2, 10000); }
  if (state == T.Final) return Accept;
  int n = T.Pact[state], rule;
  if (n != T.PactNinf) {
    if (la < 0) { la = i < tok.Length ? tok[i] : 0; onFetch?.Invoke(i); }
    int sym = la == 0 ? 0 : T.Translate[la], k = n + sym;
    if ((uint)k <= (uint)T.Last && T.Check[k] == sym) {
      int a = T.Table[k];
      if (a > 0) { state = a; stack.Add(a); i++; la = -1; continue; }
      if (a == T.TableNinf) return SyntaxError(i);
      rule = -a; goto reduce;
    }
  }
  rule = T.DefAct[state]; if (rule == 0) return SyntaxError(i);
reduce:
  onReduce?.Invoke(rule);
  stack.RemoveRange(stack.Count - T.R2[rule], T.R2[rule]);
  int lhs = T.R1[rule] - T.NTokens, top = stack[^1], g = T.Pgoto[lhs] + top;
  state = (uint)g <= (uint)T.Last && T.Check[g] == top ? T.Table[g] : T.DefGoto[lhs];
  stack.Add(state);
}
```

**What it delivers:**
- accept/reject;
- the error token, giving `syntax error at or near "<token text>"` or `at end of input`;
- "memory exhausted" points;
- the reduction sequence, i.e. production coverage;
- the exact interleaving of token fetches and reductions. This tells whether an action check or a lexer error/NOTICE on the next token happens first.

**When it is exact.** It is authoritative only when no flagged action rule is reduced before the decision point and the lexer reports no error. Otherwise the record goes to the real oracle.

**Validation.** On the whole recorded corpus it must agree 100% with the real oracle wherever it claims certainty.

**Prototype results** (Python, during this design):
- `SELECT NULL IS NULL IS NULL` is accepted: postfix rules never meet `%nonassoc IS`.
- `1 IS DISTINCT FROM 2 IS DISTINCT FROM 3` errors at the second IS.
- `SELECT 1 select`, `SELECT 1 NOT` and `SELECT 1 user` are accepted (bare labels).
- `WITH_LA cte_list` makes `WITH ordinality AS (…)` valid.
- `SELECT 1 FETCH FIRST ROW WITH TIES x` reduces up to `select_no_parens` (running `insertSelectOptions`) before detecting the error at `x`.
- Maximum nesting:
  - parens: 9993;
  - `(SELECT …)` statement parens: 9989;
  - `NOT`: 9995;
  - unary minus: 9995;
  - array brackets: 9993;
  - function calls: 4996;
  - scalar subqueries: 3329;
  - right-nested `+ (`: 3331;
  - `CASE`: 1999.
- Left-associative chains and subscripts never grow the stack.

### 6.3 Coverage sentences (one minimal sentence per production)

1. **minLen / minYield** for every symbol, computed by fixed point with terminal weight 1.
2. **ctx(A)**: the cheapest sentential context from `parse_toplevel` (all 6 MODE alternatives are starts), computed Dijkstra-style over "B → α A β".
3. **sentence(p)** for A → X₁…Xₙ is `prefix(ctx(A)) · minYield(X₁…Xₙ) · suffix(ctx(A))`.
4. **Terminal realization:**

| Terminal | Realization |
|---|---|
| keyword | its kwlist text in upper case |
| IDENT | `x1`, `x2`, … (never a keyword); for a symbol position with action hints, the hinted literal |
| ICONST | `1`, or hint values on both sides of a numeric test (`0`, `1`, `54`) |
| FCONST | `1.5` |
| SCONST | `'s'`, or hint |
| BCONST / XCONST | `B'1'` / `X'1F'` |
| Op | `~~~` |
| PARAM | `$1` |
| TYPECAST, COLON_EQUALS, EQUALS_GREATER | `::`, `:=`, `=>` |
| LESS_EQUALS, GREATER_EQUALS, NOT_EQUALS | `<=`, `>=`, `<>` (plus a `!=` variant) |
| single-character tokens | the character itself |
| NOT_LA | `NOT` + next ∈ {BETWEEN, IN_P, LIKE, ILIKE, SIMILAR} |
| NULLS_LA | `NULLS` + next ∈ {FIRST_P, LAST_P} |
| WITH_LA | `WITH` + next ∈ {TIME, ORDINALITY} |
| WITHOUT_LA | `WITHOUT` + next = TIME |
| FORMAT_LA | `FORMAT` + next = JSON |
| plain NOT, NULLS_P, WITH, WITHOUT, FORMAT | next ∉ the trigger set |
| MODE_* | selects the RawParseMode; produces no text |
| UIDENT, USCONST, DOT_DOT | unused in the grammar; covered by `lexer.pgo` |
| UMINUS | precedence-only |

5. **Spacing.** Tokens are joined with single spaces. That never forms `--` or `/*`, never merges operators, and never continues strings, because continuation needs a newline.
6. **Validation is generate-and-test.** The filter is re-applied to the realized text. The grammar oracle must accept the sentence **and** reduce rule p. Otherwise the generator tries the k-next-shortest expansions with a budget, and finally falls back to `generated/manual.pgo` overrides.
7. **Recording.** Every sentence goes through the real oracle. The origin is `gram.y:<line> r<rule> <lhs>: <rhs>`.
8. **Random sentences** use a depth cap D=8. Below D, alternatives are chosen weighted towards uncovered rules; at depth ≥ D the minLen alternative is always taken, which guarantees termination. There is also a 200-token cap.
9. **Coverage metric.** Rules reduced by the accepted corpus (measured by the grammar oracle on PG's base tokens), and also LR states and (state, token) table entries visited.

### 6.4 LR-state error suite (systematic error positions)

For each of the 6574 states:
1. Build an access string: BFS over shift and goto edges recovered from the tables, with nonterminals replaced by minYield, then verified by simulation that the parser is in state s when the next token is fetched.
2. Append one token from each representative class:
   - a reserved keyword and an unreserved keyword;
   - IDENT, ICONST, SCONST;
   - `(`, `)`, `,`, `;`, Op;
   - end of input.
3. **Expected result** for every class without a valid action: `syntax error at or near "<t>"` at t's position, or `at end of input`. Bison may perform default reductions before detecting it; any flagged action rule on that path routes the record to the real oracle.
4. **Size.** About 40–50k short inputs go into `generated/lrstates.pgo`. They exercise every error-detection point of the grammar.

### 6.5 Action-timing suite

For every check site (89 errors, 7 `parser_yyerror`, 4 warnings), generate violating sentences using the action hints. Then append each junk follower (IDENT, ICONST, `)`, `;`, EOF).

PG runs the check during a (default) reduction before it notices the junk. For example, `SELECT 1 FETCH FIRST ROW WITH TIES x` reports the WITH TIES error at 26, not a syntax error at `x`. The C# parser must order its checks the same way.

### 6.6 Depth suite

For every self-embedding path found by the reader (paren expressions, NOT, unary operators, function arguments, subqueries, CASE, arrays, nested JOIN parentheses, …), find PG's maximum accepted N by binary search with the grammar oracle. Then record N and N+1 with the real oracle as `gen:depth(...)` specs.

The expected message is `memory exhausted at or near "<tok>"` with 42601 at the exact token.

### 6.7 Mutation fuzzing

**Seeds** are the accepted corpus records and the coverage sentences. Mutants are built from the C# token spans, or from PG's dumps before M1.

**Operators:**
- delete, duplicate or swap adjacent tokens;
- replace or insert a token from the vocabulary (all 500 keywords, punctuation, literal forms, operators, `U&''`, `$1`, `E''` escapes);
- truncate at token i;
- splice token ranges between statements;
- paren imbalance;
- insert a long identifier (≥64 bytes) to probe NOTICE ordering.

**Text realization.** Original inter-token text is kept. Inserted tokens get single spaces. The mutant is re-lexed, because its text defines its meaning.

**Workflow:**
1. Run with a fixed seed and dedupe by id.
2. **Screen in-process:** C# parser vs grammar oracle, plus C# lexer vs the canonical rules.
3. Send all disagreements, all uncertain results and a 2% random sample to the real oracle in big batches.
4. **Novelty filter:** keep mutants that hit a new (LR state, token class) pair or new C# code coverage.
5. Committed: every minimized disagreement ever found (`regressions.pgo`) plus a fixed 20k sample (`fuzz/*.pgo`). Larger campaigns are regenerated from seeds.

### 6.8 Minimization

Token-level ddmin. For grammar-level mismatches the predicate is "C# outcome ≠ grammar-oracle outcome", in-process. For lexer, action and notice mismatches it is the real oracle, with candidate sets batched per ddmin round. Every result is confirmed with the real oracle before `adopt`.

### 6.9 Structural checks beyond accept/reject

Accept/reject alone does not catch wrong tree shapes.

- **(a)** `~stmts`: statement spans and CommandTags, from M4 onwards.
- **(b) Projected reduction traces.** In a `PGPARSER_TRACE` test build, the C# expression parser emits gram.y rule numbers when it builds operator nodes (`a_expr: a_expr '+' a_expr`, `IS NULL`, unary rules, …). The grammar oracle's reduction sequence, projected onto the same rule set, must be identical. Both are post-order, so equal sequences mean equal precedence and associativity.
- **(c) Later and optional:** a C# `PgNodeWriter` reproducing `nodeToString` for raw trees, compared with the `~tree` hashes.

---

## 7. Statistics, reporting, triage

### 7.1 Metrics

The metrics are computed per source, per milestone area and overall, by `OracleRunner report`. The report runs the C# parser in-process over all `.pgo` files and writes `artifacts/oracle/report/{summary.md,summary.json}`, and appends to `trend.csv`.

- **Accept/reject confusion matrix:** both accept; both reject; C# over-accepts (PG rejects); C# false-rejects (PG accepts).
- **For both-reject records:** exact first-diagnostic match, and separately sqlstate, message, message template (quoted fragments replaced by `%s`), position (exact plus a histogram of Δpos), detail and hint.
- **Other agreement rates:** notices (ordered list); lexer core and base hashes; stmts spans and tags; `~tree` hashes when present.
- **Coverage:** gram.y rules hit by the accepted corpus (out of 3476), LR states and table entries visited, LR-state error suite pass rate, and coverlet line/branch coverage of `Parsing/`.
- **Performance:** C# MB/s and allocations per statement against `pgo_bench` MB/s on the same batches.

### 7.2 Areas

The area of a record is the CommandTag of its first statement for accepted records, or the leading keywords for rejected ones. It maps to milestones: SELECT/WITH/VALUES/TABLE → M4, INSERT/UPDATE/DELETE/MERGE → M5, and so on. Gates are per area: 100% with an empty `known-diffs` for that area.

### 7.3 Triage workflow

1. **Failing test output.** `dotnet test` fails with an aggregated list showing id, origin, an input excerpt, PG's expectation and the C# result.
2. **Clustering.** `OracleRunner report --triage` clusters mismatches by `(kind, PG errsource, PG msg-template, C# msg-template, sign(Δpos), LALR error-state kernel nonterminal)`. The kernel items come from `gram.output`.
3. **Per-cluster report.** It writes `artifacts/oracle/triage/<cluster>.md` with:
   - the count;
   - the 5 shortest examples;
   - the gram.y snippet at `errsource`;
   - the grammar-oracle trace window: states, reductions and token fetches near the error;
   - the C# parse-method path.
4. **Minimize.** `minimize` the representative, then `adopt` it into `regressions.pgo` after the fix.
5. **Gates and trend.** CI fails on any regression against the committed `report-baseline.json`. Trend lines show progress per milestone.
6. **Drift.** `verify` re-records a sample after a REL_19_STABLE bump. Changed expectations are reviewed through the `.pgo` git diff.

---

## 8. Test vectors

These are executable via `selftest.sql`. Positions are PostgreSQL `cursorpos`: 1-based code points, 0 means none.

| # | Input | Expected |
|---|---|---|
| 1 | `SELECT NULL IS NULL IS NULL` | accepted |
| 2 | `SELECT 1 select` | accepted (SELECT is RESERVED but BARE_LABEL) |
| 3 | `SELECT x NOT NULL` | 42601 @14 `syntax error at or near "NULL"` |
| 4 | `WITH ordinality AS (SELECT 1) SELECT * FROM ordinality` | accepted (WITH→WITH_LA, `WITH_LA cte_list`) |
| 5 | `SELECT 1 WITH ORDINALITY` | 42601 @10 `syntax error at or near "WITH"` |
| 6 | `SELECT * FROM NOT 'abc` | 42601 @19 `unterminated quoted string at or near "'abc"` (filter lookahead lexes the string before the parser sees NOT) |
| 7 | `SELECT 1 U&'x' UESCAPE '!'` | 42601 @10 `syntax error at or near "U&'x' UESCAPE '!'"` |
| 8 | `SELECT U&'\0041' UESCAPE '+'` | 42601 @26 `invalid Unicode escape character at or near "'+'"` |
| 9 | `SELECT U&'\D800'` | 42601 @16 `invalid Unicode surrogate pair` |
| 10 | `SELECT U&'''\0000'` | 42601 @12 `invalid Unicode escape value` (position computed from the de-escaped literal) |
| 11 | `SELECT E'\u00'` | 22025 @10 `invalid Unicode escape`, hint `Unicode escapes must be \uXXXX or \UXXXXXXXX.` |
| 12 | `SELECT E'\000'` | 22021, no position, `invalid byte sequence for encoding "UTF8": 0x00` |
| 13 | `SELECT 0b102` | 42601 @8 `trailing junk after numeric literal at or near "0b102"` |
| 14 | `SELECT 1..2` | 42601 @9 `syntax error at or near ".."` |
| 15 | `SELECT 'a' 'b'` | 42601 @12 `syntax error at or near "'b'"` |
| 16 | `SELECT '😀' x y` | 42601 @14 `syntax error at or near "y"` |
| 17 | `SELECT 1 + -- trailing comment` | 42601 @31 `syntax error at end of input` |
| 18 | `CREATE TABLE a[1] (x int)` | 42601 @19 `syntax error at or near "("` |
| 19 | `SELECT a.*.b FROM t` | 42601 @14 `improper use of "*" at or near "FROM"` |
| 20 | `SELECT 1 FETCH FIRST ROW WITH TIES x` | 42601 @26 `WITH TIES cannot be specified without ORDER BY clause` |
| 21 | `SELECT sum(x) OVER (ROWS UNBOUNDED FOLLOWING) FROM t` | 42P20 @26 `frame start cannot be UNBOUNDED FOLLOWING` |
| 22 | `CREATE GLOBAL TEMP TABLE t (x int)` | accepted + WARNING 01000 @8 `GLOBAL is deprecated in temporary table creation` |
| 23 | `SELECT 1 AS ` + 64×`a` | accepted + NOTICE 42622 (no position) `identifier "a…(64)" will be truncated to "a…(63)"` |
| 24 | mode `PLPGSQL_EXPR`: `SELECT 1` | 42601 @1 `syntax error at or near "SELECT"` |
| 25 | `SELECT ` + 9994×`(` + `1` + 9994×`)` | 42601 @10003 `memory exhausted at or near ")"` (9993 → accepted) |

**Extras** (verified the same way, not in the gate):
- `SELECT 1 IS DISTINCT FROM 2 IS DISTINCT FROM 3` → 42601 @29 at "IS".
- `SELECT 0x` → `invalid hexadecimal integer at or near "0x"` @8 (`hexfail` wins over `integer_junk` on rule order).
- `SELECT 0xg` → trailing junk "0xg".
- `SELECT $1a` → `trailing junk after parameter at or near "$1a"` @8.
- `SELECT $0` → accepted.
- `SELECT $2147483648` → `parameter number too large…` @8.
- `SELECT 1 LIMIT 1, 2` → `LIMIT #,# syntax is not supported` @10, hint `Use separate LIMIT and OFFSET clauses.`
- `(SELECT 1 LIMIT 1) LIMIT 2` → `multiple LIMIT clauses not allowed` @20.
- `SELECT (1,2,3) OVERLAPS (4,5)` → `wrong number of parameters on left side of OVERLAPS expression` @8.
- `SELECT 1::float(0)` → 22023 `precision for type float must be at least 1 bit` @17.
- `SELECT f(DISTINCT x) WITHIN GROUP (ORDER BY y)` → `cannot use DISTINCT with WITHIN GROUP` @22.
- `CREATE TABLE a.b.c.d (x int)` → `improper qualified name (too many dotted names): a.b.c.d` @14.
- `CREATE TABLE t (user int)` → @17 at "user".
- `SELECT ARRAY[1,2][1]` → @18 at "[".
- `SELECT * FROM t1 JOIN t2` → end of input @25.
- `SELECT * FROM AND 'abc` → @15 at "AND". Contrast with #6: no lookahead happens here.
- `SELECT 1 2 aaa…(64)` → @10 and **no** NOTICE.
- `SELECT 1 aaa…(64) 2` → NOTICE, then @75.
- `SELECT 1 AS ` + 32×`ä` → NOTICE truncating to 31×`ä`, because NAMEDATALEN is counted in bytes.
- `SELECT E'\u0000'` → `invalid Unicode escape value at or near "\u0000"` @10.
- `SELECT E'\uD800'` → `invalid Unicode surrogate pair at or near "'"` @16.
- `SELECT E'\xc3'` → 22021 `…: 0xc3`.
- mode TYPE_NAME `setof int` → accepted; `int;` → @4 at ";"; `x.y%TYPE` → @4 at "%".
- `VALUES (1), (2, 3)` and `SELECT a.b.c.d.e FROM t` → accepted by raw_parser.

---

## 9. Risks (summary; detailed list in the `risks` field)

- Oracle drift when REL_19_STABLE moves.
- WSL invocation pitfalls.
- Exact emulation of bison's stack limit and reduce-before-error ordering in a recursive-descent parser.
- Static extraction limits (`\gset`, `\gexec`, `\if`).
- Golden-file bloat.
- Backend crashes on pathological inputs.
- Unrepresentable inputs (NUL, lone surrogates).
- Header clashes.
- Licensing notice for committed PostgreSQL-derived corpora.


### risks (16)

- Oracle drift: REL_19_STABLE keeps moving through beta and minor releases, and message or position fixes change expectations. Mitigation: build STAMP plus the `#pg` header in every .pgo file; `record` refuses to mix commits; re-record and review the .pgo git diff whenever the stamp changes.
- Exact accept/reject parity on deep nesting requires emulating bison's 10000-entry stack. Measured limits: parens 9993, NOT 9995, unary minus 9995, function calls 4996, scalar subqueries 3329, CASE 1999. Overflow produces `memory exhausted at or near "<tok>"` at a specific token. A recursive-descent parser needs an LALR-stack-height counter that matches bison per construct; the grammar oracle gives ground truth, but residual divergence on pathological inputs is likely unless this is designed in from M3. The 256 MB large-stack fallback must also handle at least 10k nesting.
- Reduce-before-error ordering. LALR default reductions run gram.y action checks (insertSelectOptions, makeRangeVarFromQualifiedName, frame checks, ...) before a syntax error on the next token is detected. Example: `SELECT 1 FETCH FIRST ROW WITH TIES x` reports the WITH TIES error. The recursive-descent parser must complete constructs and run their checks at the same points. This is subtle and needs the action-timing suite plus fuzzing.
- Lexer errors and NOTICEs can be triggered one token early by the parser.c lookahead (NOT, WITH, WITHOUT, NULLS, FORMAT, U&...). They must be published or suppressed exactly when PostgreSQL fetches the token. Eager C# lexing makes it easy to emit spurious truncation NOTICEs for tokens PostgreSQL never lexed.
- The PostgreSQL position arithmetic has quirks that must be copied rather than 'fixed'. str_udeescape uses `in - str + position + 3` on the de-escaped literal, so the position is wrong after `''` or continuations. End-of-input errors point after trailing comments. NAMEDATALEN truncation counts UTF-8 bytes (pg_mbcliplen).
- WSL invocation pitfalls. `wsl.exe` without `--exec` re-parses arguments in a Linux shell; Git Bash MSYS path conversion mangles `/bin/bash`; wsl.exe's own messages are UTF-16 unless `WSL_UTF8=1`; the distro may idle-stop. Interop PATH entries such as the Windows PostgreSQL 18 bin and Strawberry Perl can leak into builds if PATH is not sanitized.
- Backend crashes on pathological inputs, for example unbounded `exprLocation` recursion in error paths on very deep left-nested expressions. A crash kills all concurrent oracle sessions. Mitigation: retry, then bisect and mark `=skip crash`. Crash-prone inputs then have no recorded expectation.
- Static psql emulation cannot evaluate `\gset`, `\gexec` or `\if` conditions, or backquote shell commands. Some records differ from what psql really sent. This affects only coverage and SqlScript tests, not oracle correctness. The capture build is the ground truth, but it needs a patched PostgreSQL in a separate install.
- Unrepresentable inputs cannot be compared with the oracle: NUL (U+0000), invalid UTF-8 and .NET lone surrogates. The C# behaviour for them must be specified separately and tested without the oracle.
- The LALR grammar oracle can be trusted only where it is certain: no flagged action rule reduced before the decision, and no lexer error. Bugs in it could mask parser bugs. Mitigation: validate it at 100% against the real oracle on the whole recorded corpus on every import.
- Golden-file size and churn: about 12-15 MB of static corpora plus generated suites. Mitigation: one file per source, hashes for lexer streams, generator specs instead of text for huge inputs, and fuzz corpora regenerated from seeds with only minimized findings committed. `.gitattributes` must mark `*.pgo -text`, or CR characters in records get corrupted.
- Header and symbol clashes. gram.h declares about 530 enumerators (`OFF`, `TIME`, `Op`, `NULL_P`, ...); hence the split between pgo_lex.c and pgo_main.c. Backend-private APIs (gramparse.h, base_yylex, log_min_messages semantics) may change during the 19 beta cycle, and the module must be rebuilt and self-tested on each bump.
- emit_log_hook only fires for output_to_server messages. The approach depends on PG 19's string-valued, per-backend-type `log_min_messages` being settable through set_config_option. If that changes, NOTICE capture silently stops; selftest vectors 22 and 23 detect this.
- Toolchain dependence. The oracle uses WSL bison 3.8.2 and flex 2.6.4 instead of tarball-generated files. Behaviour should be identical for this grammar (same default-reduction policy), but the tables in GrammarTools must always come from the same build as the oracle; enforced via BUILDINFO.
- Test-suite runtime and maintenance: about 800 theory rows and more than 150k records. Comparisons must stay allocation-light (target under 15 s), and known-diffs must not rot; listed ids that start matching fail the test.
- Licensing: committing PostgreSQL-derived SQL and doc examples requires including the PostgreSQL License notice (permissive) in the Oracle folder.

### testVectors (25)

#### testVectors [1]

**input**: SELECT NULL IS NULL IS NULL

**expected**: Accepted. IS NULL is a postfix rule, so %nonassoc IS never applies.

#### testVectors [2]

**input**: SELECT 1 select

**expected**: Accepted. SELECT is RESERVED_KEYWORD but BARE_LABEL, so it becomes the column alias "select".

#### testVectors [3]

**input**: SELECT x NOT NULL

**expected**:

ERROR 42601, cursorpos 14: syntax error at or near "NULL". NOT stays NOT because NULL is not BETWEEN/IN/LIKE/ILIKE/SIMILAR, and it is consumed as a bare label.

#### testVectors [4]

**input**: WITH ordinality AS (SELECT 1) SELECT * FROM ordinality

**expected**: Accepted. WITH becomes WITH_LA, and gram.y has `with_clause: WITH_LA cte_list`.

#### testVectors [5]

**input**: SELECT 1 WITH ORDINALITY

**expected**:

ERROR 42601, cursorpos 10: syntax error at or near "WITH". The token text is only WITH even though the filter looked ahead.

#### testVectors [6]

**input**: SELECT * FROM NOT 'abc

**expected**:

ERROR 42601, cursorpos 19: unterminated quoted string at or near "'abc". The base_yylex lookahead after NOT lexes the string before the parser can report NOT; compare `SELECT * FROM AND 'abc`, which gives syntax error at or near "AND", cursorpos 15.

#### testVectors [7]

**input**: SELECT 1 U&'x' UESCAPE '!'

**expected**:

ERROR 42601, cursorpos 10: syntax error at or near "U&'x' UESCAPE '!'". The three tokens are merged into one, and the error text runs to the end of the escape literal.

#### testVectors [8]

**input**: SELECT U&'\0041' UESCAPE '+'

**expected**: ERROR 42601, cursorpos 26: invalid Unicode escape character at or near "'+'"

#### testVectors [9]

**input**: SELECT U&'\D800'

**expected**: ERROR 42601, cursorpos 16: invalid Unicode surrogate pair (no "at or near" part).

#### testVectors [10]

**input**: SELECT U&'''\0000'

**expected**:

ERROR 42601, cursorpos 12: invalid Unicode escape value. PostgreSQL computes the position from the de-escaped literal; the backslash is really at 13.

#### testVectors [11]

**input**: SELECT E'\u00'

**expected**: ERROR 22025, cursorpos 10: invalid Unicode escape; HINT: Unicode escapes must be \uXXXX or \UXXXXXXXX.

#### testVectors [12]

**input**: SELECT E'\000'

**expected**: ERROR 22021, no cursor position (cursorpos 0): invalid byte sequence for encoding "UTF8": 0x00

#### testVectors [13]

**input**: SELECT 0b102

**expected**:

ERROR 42601, cursorpos 8: trailing junk after numeric literal at or near "0b102". integer_junk (5 chars) beats bininteger (4 chars).

#### testVectors [14]

**input**: SELECT 1..2

**expected**: ERROR 42601, cursorpos 9: syntax error at or near "..". numericfail lexes this as ICONST DOT_DOT ICONST.

#### testVectors [15]

**input**: SELECT 'a' 'b'

**expected**: ERROR 42601, cursorpos 12: syntax error at or near "'b'". String continuation needs a newline.

#### testVectors [16]

**input**: SELECT '😀' x y

**expected**: ERROR 42601, cursorpos 14: syntax error at or near "y". Positions count code points: UTF-16 would give 15 and bytes 17.

#### testVectors [17]

**input**: SELECT 1 + -- trailing comment

**expected**: ERROR 42601, cursorpos 31: syntax error at end of input. The EOF location is after the comment.

#### testVectors [18]

**input**: CREATE TABLE a[1] (x int)

**expected**:

ERROR 42601, cursorpos 19: syntax error at or near "(". check_qualified_name's parser_yyerror reports at the lookahead token.

#### testVectors [19]

**input**: SELECT a.*.b FROM t

**expected**: ERROR 42601, cursorpos 14: improper use of "*" at or near "FROM"

#### testVectors [20]

**input**: SELECT 1 FETCH FIRST ROW WITH TIES x

**expected**:

ERROR 42601, cursorpos 26: WITH TIES cannot be specified without ORDER BY clause. Default reductions run insertSelectOptions before the syntax error at x is detected.

#### testVectors [21]

**input**: SELECT sum(x) OVER (ROWS UNBOUNDED FOLLOWING) FROM t

**expected**: ERROR 42P20, cursorpos 26: frame start cannot be UNBOUNDED FOLLOWING

#### testVectors [22]

**input**: CREATE GLOBAL TEMP TABLE t (x int)

**expected**: Accepted, with WARNING 01000, cursorpos 8: GLOBAL is deprecated in temporary table creation

#### testVectors [23]

**input**: 'SELECT 1 AS ' || repeat('a', 64)

**expected**: Accepted, with NOTICE 42622 and no cursor position: identifier "<64 a>" will be truncated to "<63 a>"

#### testVectors [24]

**input**: [mode RAW_PARSE_PLPGSQL_EXPR] SELECT 1

**expected**:

ERROR 42601, cursorpos 1: syntax error at or near "SELECT". PLpgSQL_Expr starts at opt_distinct_clause, without the SELECT keyword.

#### testVectors [25]

**input**: 'SELECT ' || repeat('(', 9994) || '1' || repeat(')', 9994)

**expected**:

ERROR 42601, cursorpos 10003: memory exhausted at or near ")". This is bison's YYMAXDEPTH=10000; with 9993 parentheses the input is accepted.


### planChanges (20)

- Established facts: replace the readline and pkg-config bullets. libreadline-dev (8.3) and pkg-config are now installed in WSL, and /usr/bin/pkg-config finds ICU 78.2, readline 8.3 and zlib 1.3.1. Configure with `--prefix=... --enable-debug --with-icu --with-readline --with-zlib`, and drop `--without-readline` and the explicit ICU_CFLAGS/ICU_LIBS. Keep PATH sanitization: WSL interop still appends /mnt/c entries, including `C:\Program Files\PostgreSQL\18\bin` and Strawberry Perl.
- Established facts: add PostgreSQL 19 lexer settings. standard_conforming_strings can only be true and escape_string_warning no longer exists. The only setting that affects lexing is backslash_quote (plus the client encoding for safe_encoding). The C# lexer therefore needs no standard-strings-off mode; add an optional BackslashQuote option and a matching oracle profile.
- Fix the bison report instruction. In bison 3.8, `bison -v` omits the 'resolved as' lines; use `bison --report=state,solved`. On REL_19_STABLE this reports 1455 precedence resolutions: 643 reduce, 631 shift and 181 nonassociative errors. Generate the report in build.sh and commit `gram.output.gz` with GrammarTools.
- Verification §1: replace the build description with tools/oracle/{oracle-env.sh, build.sh, oracle.sh, capture.sh, selftest.sql, patches/}. There are two variants: `oracle` (pristine, port 54319, socket only) and the optional `capture` (raw_parser_hook patch, port 54320). Rebuilds are driven by a stamp; build.sh exports gram.c, gram.h, kwlist.h, gram.output and BUILDINFO; the build is gated by a self-test of the 25 vectors.
- Module API: rename the functions to pgo_parse(batch bytea, tree_format), pgo_parse_one, pgo_lex(batch, with_values) and pgo_bench(batch, npasses), plus pgo_token_names, pgo_lex_rows and SQL wrappers for file paths. Use the PGOB1 length-prefixed batch format with a per-record mode. Outputs add errsource (gram.y/scan.l line and function), ordered notices, and stmts (CommandTag plus code-point spans). The optional tree uses nodeToString or nodeToStringWithLocations with a separate tree_error column. NOTICE capture uses emit_log_hook with a scoped log_min_messages=notice, because in PG 19 log_min_messages is a per-backend-type string GUC. Only pgo_lex.c includes gramparse.h and gram.h.
- Driver: OracleRunner calls `wsl.exe -d Ubuntu-26.04 --exec /bin/bash <repo>/tools/oracle/oracle.sh <cmd>` through ProcessStartInfo.ArgumentList, with WSL_UTF8=1. It never goes through a shell or Git Bash. Batch files go in artifacts/oracle/work and are passed as /mnt/c paths; results come back as COPY text on stdout. Up to 16 parallel shards run with retry and crash bisection. Add an IOracleHost abstraction so Linux CI can run the same scripts natively.
- Expectations: add committed `.pgo` golden files, one per source file, under tests/PostgreSQL.Parser.Tests/Oracle/. Records are length-prefixed and keyed by a content-hash id (first 64 bits of SHA-256 over mode and text). Annotation lines are `=ok/=err/=notice/=hint/=detail`, `~stmts`, `~lex <core> <base>`, `~src` and `~tree`. Add `.gitattributes *.pgo -text`, Oracle/known-diffs.tsv that fails the test when a listed id starts matching, and one xunit theory row per file.
- Lexer tests: define a canonical token dump shared by the C module and the C# tests. It contains bison token names, code-point extents and lexer values, with interleaved NOTICE and ERROR events. Main corpora store core and base SHA-256 hashes; a curated lexer.pgo stores full dumps. The M1 gate covers both streams.
- Diagnostics: change 'Diagnostics[0] is the PostgreSQL error' to 'the first Error-severity diagnostic'. NOTICE and WARNING diagnostics (identifier truncation 42622, GLOBAL deprecated 01000) are compared as an ordered list. They are deferred and suppressed exactly like lexer errors: only for tokens PostgreSQL actually fetched, including the one-token lookahead of the parser.c filter.
- Parser design: add a hazard about action-check timing. Bison's default reductions complete constructs and run gram.y checks before a syntax error on the following token is detected; for example `SELECT 1 FETCH FIRST ROW WITH TIES x` reports the WITH TIES error. Require checks at construct completion, matching bison's reductions, and add a generated action-timing suite.
- Parser stability: replace 'hard nesting cap >= PostgreSQL's effective limit' with exact emulation of the bison stack limit. YYMAXDEPTH is 10000 entries. Measured maximum nesting: parens 9993, NOT 9995, unary minus 9995, array brackets 9993, function calls 4996, scalar subqueries 3329, CASE 1999. Overflow reports `memory exhausted at or near "<tok>"` (42601) at an exact token. Add an LALR-stack-height counter to the recursive-descent parser, a depth conformance suite at N_max and N_max+1, and make sure the large-stack re-run handles at least 10k nesting.
- Position quirks to port: str_udeescape reports positions computed from the de-escaped literal (`SELECT U&'''\0000'` gives 12, not 13). End-of-input errors point after trailing comments and whitespace. NAMEDATALEN truncation is byte-based via pg_mbcliplen (32×'ä' becomes 31×'ä'). Cursor positions are 1-based code points, so astral characters count once.
- GrammarTools: add an LALR grammar oracle. Import the bison tables from the oracle build's gram.c (6574 states, 3477 rules, YYLAST 124811) into a committed gram.tables.json.gz, and port bison 3.8 yacc.c to C# together with the base_yylex filter. Use it for corpus production coverage, coverage-sentence validation, the LR-state error suite (about 40–50k inputs), depth limits, action timing, fuzz screening and in-process minimization. Validate it at 100% against the real oracle wherever it reports certainty.
- Grammar coverage: generate one minimal sentence per production (minLen, cheapest context, terminal realization table including the *_LA trigger constraints and MODE tokens, action hints mined from strcmp/numeric tests in actions), generate-and-test with the grammar oracle, validate with the real oracle, and fall back to manual overrides. Measure coverage on the PostgreSQL side through grammar-oracle reduction traces, not only through C# code coverage.
- Corpus: implement a psql-19 emulator for extraction. It must handle `--` and whitespace suppression before the first token, keep `/* */` comments, `\;` joining, :var/:'var'/:\"var\"/:{?var} with PQescapeLiteral rules, \set/\getenv with a fixed environment, the \g family re-sending the previous buffer when the current one is empty, \r, \i/\ir, \if with all branches, and COPY/\copy FROM STDIN data blocks, which psql 19 consumes even when the COPY fails. Add sources: whole extension scripts with @extschema@ and MODULE_PATHNAME substituted, src/backend/catalog/*.sql, src/tutorial, isolation spec blocks with the first-`}` rule, doc programlistings filtered by <userinput> and prompts, and func-doc `<literal>…</literal><returnvalue>` examples turned into SELECT statements. Read REL_19 blobs at the oracle's pinned commit.
- Optional capture build (before M10): run installcheck for regress, isolation, plpgsql, contrib and modules against a raw_parser_hook build. It records every raw_parser input with its mode, a top-level flag and application_name. Use it as ground truth for SqlScript.Split and as the corpus for RAW_PARSE_TYPE_NAME and PLPGSQL_EXPR/ASSIGN1-3 long before M12.
- Script API (product): copy psql 19's init_idents logic exactly (first 8 unquoted words outside parentheses). Detect COPY…FROM STDIN|STDOUT anywhere in idents[1..6], per `;`-subcommand plus the trailing one. Count BEGIN/CASE/END only when the words start with CREATE [OR REPLACE] FUNCTION|PROCEDURE, with CASE counting only inside BEGIN. The statement text includes the terminating ';' and the data block ends at a `\.` line.
- Add structural checks before a full AST oracle. From M4, compare statement spans and CommandTags against `~stmts`. In M3, compare projected reduction traces for expressions: in a PGPARSER_TRACE build, the C# precedence climber emits gram.y rule numbers, which must equal the grammar oracle's reduction sequence projected onto the same rules. Optionally add a later milestone for raw-parse-tree equivalence (a C# nodeToString writer compared with recorded `~tree` hashes).
- Milestones: M0 adds oracle build and self-test, grammar-table import with oracle validation, corpus extraction and recording, the report command and the `.pgo` infrastructure. M1 gates on the core and base canonical dumps. M3 adds the depth suite and expression trace projection. M10 and M11 gate on the LR-state error suite, the action-timing suite and an empty known-diffs.tsv.
- Benchmarks: compare against pgo_bench on identical PGOB batches (warm-up pass, per-record memory-context reset, errors counted) and report MB/s plus ns per statement for both.
