# Differential-Testing Oracle & Harness (PostgreSQL REL_19_STABLE in WSL Ubuntu-26.04)

> **Normative** (plan, M0 step 2), except where the real oracle disagrees: then the oracle wins and this file is corrected in the same change. The plan ([`../plan.md`](../plan.md)) wins over this file where they disagree.
>
> Source: workflow results [02-design-oracle](../planning/workflows/pgparser-crosscut-design/agents/02-design-oracle.md), [05-review-oracle](../planning/workflows/pgparser-crosscut-design/agents/05-review-oracle.md). Where the design and a review disagree, the review wins. Every review item is applied and listed under [Review items](#review-items) with the place it was applied.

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
- 89 `ereport(ERROR)`, 7 textual `parser_yyerror` (the `#define`, `base_yyerror` and five checks) and 4 `ereport(WARNING)` (the "GLOBAL is deprecated" warning). The plan counts the 94 check sites: the 89 errors and the five checks. One more `elog(ERROR)` in `SplitColQualList` guards a state the grammar cannot produce (found in M0 step 5).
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
   - The authoritative one is real PostgreSQL in WSL (or on native Linux), through the `pg_parse_oracle` module.
   - The second is an in-process grammar oracle (bison tables plus a C# port of `yacc.c`) in `tests/Pg.Syntax.GrammarTools`. It is used for:
     - screening, coverage, generation and minimization;
     - depth and timing analysis.
   - The grammar oracle is never authoritative alone (it is never ground truth), and it is itself validated against the real oracle on the whole corpus. Every committed expectation is recorded by the real oracle (section 5.1).
2. **The oracle is stateless to call.** Every call is one `wsl.exe --exec /bin/bash tools/oracle/oracle.sh <cmd> …`, which starts the server if needed (single-flight, under `flock`).
   - For a run, the runner starts the server once and keeps the distro alive until the run ends (section 3.1).
   - Batches travel as files under `artifacts/oracle/work` (reached as `/mnt/c/...`).
   - Results come back as COPY text on stdout.
3. **Expectations are committed golden files (`.pgo`), keyed by content hash.** `dotnet test` needs neither WSL nor `refs/`.

---

## 1. WSL oracle build

### 1.1 Layout

**Linux side** (`$HOME/pgparser`, i.e. on ext4, for speed):

```
$HOME/pgparser/
  oracle/                 variant "oracle"  (pristine PG_COMMIT; port 54319)
    src/postgresql/       git-archive extraction + contrib/pg_parse_oracle (in-tree build)
    inst/                 --prefix
    data/                 PGDATA (UTF8, C locale); data/pgo.conf is rewritten by every build
    INITDB                the commit data/ was initdb'ed from
    run/                  unix socket dir (listen_addresses = ''), start.lock
    log/                  configure/make/initdb/server logs
    artifacts/            gram.y gram.c gram.h gram.output kwlist.h BUILDINFO  -> imported by GrammarTools
                          (written only after the self-test passed)
    STAMP                 "pg=<commit> module=<sha> variant=oracle configure=… bison=3.8.2 flex=2.6.4 gcc=…"
  capture/                variant "capture" (raw_parser hook patch; port 54320): the M0 corpus source (section 1.5)
  trace/                  variant "trace" (YYDEBUG trace patch; port 54321): reduction traces and stack heights (section 1.6)
```

**Repo side** (`tools/oracle/`):

```
tools/oracle/
  oracle-env.sh   build.sh   oracle.sh   capture.sh   deparse.sql   selftest.sql
  patches/0001-raw_parser-hook.patch   patches/0002-yydebug-trace.patch
  pg_parse_oracle/   Makefile  pg_parse_oracle.control  pg_parse_oracle--1.0.sql
                     pgo.h  pgo_main.c  pgo_lex.c  pgo_trace.c  gen_token_names.pl
```

The pinned commit comes from `vendor/postgresql/PG_COMMIT`, and the source from any clone that contains it (`refs/postgresql`).

The root `.gitattributes` has `*.sh text eol=lf`, `*.pgo -text` and `tools/oracle/** text eol=lf`. A CRLF in a shell script, Makefile or patch breaks the build, and contributors may use `core.autocrlf=true`.

**The listings below are the files.** Each code block that shows a file of `tools/oracle` is marked in this document's source with `<!-- listing: path -->`, and `python tools/planning/sync_listings.py check` fails if a block differs from its file. The files win: after changing one, run `sync_listings.py update` (M0 step 5).

### 1.2 `tools/oracle/oracle-env.sh`

<!-- listing: tools/oracle/oracle-env.sh -->
```bash
# sourced by build.sh / oracle.sh / capture.sh  (HERE = tools/oracle), after they unset every PG* variable
PGO_HOME=${PGO_HOME:-$HOME/pgparser}
PGO_VARIANT=${PGO_VARIANT:-oracle}                       # oracle | capture | trace
REPO=$(cd "$HERE/../.." && pwd)                          # Windows checkout as /mnt/c/..., or the Linux checkout
PGREPO=${PGO_PGREPO:-$REPO/refs/postgresql}              # any clone that contains PG_COMMIT
PG_COMMIT=${PGO_COMMIT:-$(tr -d '[:space:]' <"$REPO/vendor/postgresql/PG_COMMIT")}   # the pin (plan)
BASE=$PGO_HOME/$PGO_VARIANT
SRC=$BASE/src/postgresql; PREFIX=$BASE/inst; PGDATA=$BASE/data; SOCK=$BASE/run; LOGDIR=$BASE/log
case $PGO_VARIANT in oracle) PORT=54319 ;; capture) PORT=54320 ;; trace) PORT=54321 ;;
  *) echo "bad PGO_VARIANT" >&2; exit 64 ;; esac
JOBS=${PGO_JOBS:-$(nproc)}
export PGCLIENTENCODING=UTF8
```

### 1.3 `tools/oracle/build.sh`

<!-- listing: tools/oracle/build.sh -->
```bash
#!/usr/bin/env bash
# Build, install, initdb and self-test the PostgreSQL parse oracle at PG_COMMIT (vendor/postgresql/PG_COMMIT).
#   wsl.exe -d Ubuntu-26.04 --exec /bin/bash /mnt/c/Users/brar/dev/PostgreSQL.Parser/tools/oracle/build.sh [--force]
#   (PGO_VARIANT=capture|trace for the capture or YYDEBUG trace build; PGO_CASSERT=1 adds --enable-cassert)
# Packages: bison flex gcc make perl pkg-config libreadline-dev libicu-dev zlib1g-dev util-linux (flock)
set -Eeuo pipefail
umask 022
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin    # no /mnt/c interop tools
export LANG=C.UTF-8 LC_ALL=C.UTF-8
unset $(compgen -e | grep -E '^PG' | grep -vE '^PGO_' || true)              # PGHOST, PGOPTIONS, PGSERVICE, ...
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
. "$HERE/oracle-env.sh"
FORCE=0; [[ ${1:-} == --force ]] && FORCE=1

for t in git bison flex gcc make perl tar patch pkg-config sha256sum flock; do
  command -v "$t" >/dev/null || { echo "missing tool: $t" >&2; exit 1; }
done
pkg-config --exists icu-uc icu-i18n readline zlib || { echo "missing ICU/readline/zlib -dev" >&2; exit 1; }
BISONV=$(bison --version | awk 'NR==1{print $NF}'); FLEXV=$(flex --version | awk '{print $2}')
[[ $BISONV == 3.8.2 && $FLEXV == 2.6.4 ]] || {   # state numbers, gram.output and the committed tables depend on them
  echo "need bison 3.8.2 and flex 2.6.4, found bison $BISONV and flex $FLEXV" >&2; exit 1; }

COMMIT=$(git -C "$PGREPO" rev-parse --verify "$PG_COMMIT^{commit}")
CONFIGURE=(--enable-debug --with-icu --with-readline --with-zlib)        # no NLS => English messages
if [[ ${PGO_CASSERT:-0} == 1 ]]; then CONFIGURE+=(--enable-cassert); fi  # only PGO_CASSERT=1 enables it
MODSUM=$(cd "$HERE" && find . -type f -print0 | sort -z | xargs -0 sha256sum | sha256sum | cut -c1-16)  # every tools/oracle file
STAMP="pg=$COMMIT module=$MODSUM variant=$PGO_VARIANT configure=$(IFS=,; echo "${CONFIGURE[*]}") bison=$BISONV flex=$FLEXV gcc=$(gcc -dumpfullversion)"
if [[ $FORCE == 0 && -f $BASE/STAMP && $(<"$BASE/STAMP") == "$STAMP" ]]; then echo "up to date: $STAMP"; exit 0; fi

if [[ -x $PREFIX/bin/pg_ctl ]] && "$PREFIX/bin/pg_ctl" -D "$PGDATA" status >/dev/null 2>&1; then
  "$PREFIX/bin/pg_ctl" -D "$PGDATA" -m fast -w stop
fi
rm -rf "$SRC" "$BASE/STAMP" "$BASE/artifacts"; mkdir -p "$SRC" "$LOGDIR" "$SOCK" "$BASE/artifacts"
git -C "$PGREPO" archive --format=tar "$COMMIT" | tar -x -C "$SRC"          # clean tree, LF, exact commit
cp -r "$HERE/pg_parse_oracle" "$SRC/contrib/pg_parse_oracle"
case $PGO_VARIANT in
  capture) patch -s -d "$SRC" -p1 < "$HERE/patches/0001-raw_parser-hook.patch" ;;
  trace)   patch -s -d "$SRC" -p1 < "$HERE/patches/0002-yydebug-trace.patch" ;;
esac

cd "$SRC"
./configure --prefix="$PREFIX" "${CONFIGURE[@]}" >"$LOGDIR/configure.log"
make -s -j"$JOBS" YFLAGS='--report=state,solved' >"$LOGDIR/make.log" 2>&1   # YFLAGS keeps gram.c's -d; writes gram.output
make -s install                         >"$LOGDIR/install.log" 2>&1
make -s -C contrib -j"$JOBS" install    >"$LOGDIR/contrib.log" 2>&1
make -s -C contrib/pg_parse_oracle install >>"$LOGDIR/contrib.log" 2>&1
if [[ $PGO_VARIANT == capture ]]; then                                      # their installcheck needs them installed
  make -s -C src/test/modules -j"$JOBS" install >"$LOGDIR/modules.log" 2>&1
fi

# A new initdb whenever the cluster was not created from this commit: a catversion bump before GA would
# otherwise make the server refuse the old data directory. The cluster holds nothing of value.
# PostgreSQL's test suites expect to run as the bootstrap superuser, named like the OS user (privileges, sequence,
# and the connections dblink and postgres_fdw open from inside the server). So the capture cluster is created that
# way, and gets a role postgres for these scripts.
SUPERUSER=postgres
if [[ $PGO_VARIANT == capture ]]; then SUPERUSER=$(id -un); fi
if [[ ! -f $PGDATA/PG_VERSION || $(cat "$BASE/INITDB" 2>/dev/null) != "$COMMIT $SUPERUSER" ]]; then
  rm -rf "$PGDATA"
  "$PREFIX/bin/initdb" -D "$PGDATA" -E UTF8 --no-locale -U "$SUPERUSER" -A trust --no-instructions -N >"$LOGDIR/initdb.log"
  echo "include 'pgo.conf'" >>"$PGDATA/postgresql.conf"
  printf '%s\n' "$COMMIT $SUPERUSER" >"$BASE/INITDB"
fi
{ # rewritten on every build, so a change here takes effect without a new initdb; durability stays at the defaults
  cat <<EOF
# --- pg_parse_oracle (written by build.sh) ---
listen_addresses = ''
port = $PORT
unix_socket_directories = '$SOCK$([[ $PGO_VARIANT == capture ]] && echo ', /tmp' || true)'   # /tmp: dblink, postgres_fdw tests
max_connections = 64
shared_buffers = 256MB
autovacuum = $([[ $PGO_VARIANT == capture ]] && echo on || echo off)
max_stack_depth = 7MB            # WSL ulimit -s = 8MB; helps nodeToString on deep trees
restart_after_crash = on
lc_messages = 'C'
log_min_messages = warning
log_line_prefix = '%m [%p] %a '
EOF
  if [[ $PGO_VARIANT == capture ]]; then
    mkdir -p "$BASE/capture"
    printf "shared_preload_libraries = 'pg_parse_oracle'\npg_parse_oracle.capture_dir = '%s'\n" "$BASE/capture"
  fi
} >"$PGDATA/pgo.conf"
"$PREFIX/bin/pg_ctl" -D "$PGDATA" -l "$LOGDIR/server.log" -w -t 120 start >/dev/null
if [[ $SUPERUSER != postgres ]]; then
  "$PREFIX/bin/psql" -X -q -v ON_ERROR_STOP=1 -h "$SOCK" -p "$PORT" -U "$SUPERUSER" -d postgres <<'SQL'
SELECT NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'postgres') AS missing \gset
\if :missing
CREATE ROLE postgres SUPERUSER LOGIN;
\endif
SQL
fi
PSQL=("$PREFIX/bin/psql" -X -q -v ON_ERROR_STOP=1 -h "$SOCK" -p "$PORT" -U postgres)
"${PSQL[@]}" -d postgres -tA -c "SELECT 1 FROM pg_database WHERE datname = 'oracle'" | grep -q 1 \
  || "${PSQL[@]}" -d postgres -c "CREATE DATABASE oracle TEMPLATE template0 ENCODING 'UTF8' LOCALE 'C'"
"${PSQL[@]}" -d oracle -c "DROP EXTENSION IF EXISTS pg_parse_oracle" -c "CREATE EXTENSION pg_parse_oracle"
"${PSQL[@]}" -d oracle -v variant="$PGO_VARIANT" -f "$HERE/selftest.sql"   # the gate (section 2.7); exits 3 on failure

# Grammar artefacts, exported only after the self-test passed: exactly the tables this binary executes
A=$BASE/artifacts
cp src/backend/parser/gram.y src/backend/parser/gram.c src/backend/parser/gram.h src/backend/parser/gram.output \
   src/include/parser/kwlist.h "$A/"
printf '%s\n' "$STAMP" >"$A/BUILDINFO"
printf '%s\n' "$STAMP" >"$BASE/STAMP"
echo "oracle ready: $STAMP"
```

A build takes about 45 seconds on 32 cores (measured in M0 step 5). A rebuild happens only when `PG_COMMIT`, any file under `tools/oracle` (scripts, module, patches, self-test), the variant, the configure flags or the toolchain changes. `initdb -E UTF8 --no-locale` reruns whenever the commit or the superuser name changes.

The capture variant differs in two settings, both found when the capture first ran (M0 step 5):
- **Its bootstrap superuser is named like the OS user**, and a role `postgres` is added for these scripts. PostgreSQL's suites assume they run as the bootstrap superuser: with a second superuser, `privileges` and `sequence` fail, and the connections that `dblink` and `postgres_fdw` open from inside the server use the OS user name.
- **It also listens in `/tmp`**, where those in-server connections look for the socket.

The source comes from `git archive` rather than a release tarball. WSL bison regenerates `gram.c` and flex regenerates `scan.c`, so the exported tables are by construction the ones the oracle runs. `make YFLAGS='--report=state,solved'` writes `gram.output` next to `gram.c` in the same bison run (Makefile.global appends `$(YFLAGS)` to `BISONFLAGS`, so gram.c's target-specific `-d` is kept); `--report=state,solved` is needed because plain `-v` omits the "resolved as" lines. build.sh asserts bison 3.8.2 and flex 2.6.4, because state numbers, `gram.output` and the committed tables depend on the exact versions.

### 1.4 `tools/oracle/oracle.sh`

The same script works under WSL or on native Linux CI.

<!-- listing: tools/oracle/oracle.sh -->
```bash
#!/usr/bin/env bash
#   oracle.sh start|stop|status|stamp
#   oracle.sh info                                                    -> server_version|module version
#   oracle.sh parse BATCH.pgob [TREE_FORMAT 0|1|2] [BACKSLASH_QUOTE]  -> COPY text on stdout
#   oracle.sh lex   BATCH.pgob [hash|full] [BACKSLASH_QUOTE]          -> COPY text on stdout
#   oracle.sh lexpl BATCH.pgob [hash|full] [BACKSLASH_QUOTE]          -> the core lexer over PL/pgSQL's reserved keywords
#   oracle.sh trace BATCH.pgob [BACKSLASH_QUOTE] [full|end]           -> COPY text on stdout (PGO_VARIANT=trace);
#                                                                        end: only the tail of each trace (its Z line)
#   oracle.sh bench BATCH.pgob [PASSES] [BACKSLASH_QUOTE]             -> one COPY text row
#   oracle.sh sql                                                     -> SQL from stdin against db "oracle"
#   oracle.sh artifact gram.y|gram.c|gram.h|gram.output|kwlist.h|BUILDINFO -> the build's grammar artefact on stdout
#   oracle.sh crashlog PID                                            -> the postmaster's log line if that backend crashed
#   oracle.sh capture-export                                          -> the capture directory as tar (PGO_VARIANT=capture)
# Exit codes: 0 ok, 2 connection lost during the query (possible backend crash), 3 SQL error, 4 not built,
#             5 cannot start or connect, 64 usage. Any other code (e.g. wsl.exe's own) is an infrastructure failure.
set -Eeuo pipefail
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin LANG=C.UTF-8 LC_ALL=C.UTF-8
unset $(compgen -e | grep -E '^PG' | grep -vE '^PGO_' || true)    # e.g. PGOPTIONS='-c backslash_quote=off' on CI
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/oracle-env.sh"
is_running() { "$PREFIX/bin/pg_ctl" -D "$PGDATA" status >/dev/null 2>&1; }
ready() {   # accepting connections; also waits out crash recovery
  local i; for ((i = 0; i < 240; i++)); do
    "$PREFIX/bin/pg_isready" -q -h "$SOCK" -p "$PORT" -d oracle -U postgres && return 0; sleep 0.5
  done; return 1; }
start() {   # single-flight: concurrent shards serialize on the lock and re-check inside it
  [[ -f $BASE/STAMP ]] || { echo "oracle not built" >&2; exit 4; }
  # 9>&-: the server must not inherit the lock's descriptor, or it holds the lock for as long as it runs.
  ( flock -w 300 9 || exit 5
    is_running || "$PREFIX/bin/pg_ctl" -D "$PGDATA" -l "$LOGDIR/server.log" -w -t 120 start >/dev/null 9>&- || exit 5
  ) 9>"$SOCK/start.lock" || exit 5
  ready || { echo "oracle does not accept connections" >&2; exit 5; }; }
q() { "$PREFIX/bin/psql" -X -q -v ON_ERROR_STOP=1 -h "$SOCK" -p "$PORT" -U postgres -d oracle "$@"; }
pid() { printf '%s\n' 'SELECT pg_backend_pid() AS pgo_pid \gset' '\warn pgo-backend-pid :pgo_pid'; }  # crash evidence
cmd=${1:-}; shift || true
case $cmd in
  start)  start ;;
  stop)   ! is_running || "$PREFIX/bin/pg_ctl" -D "$PGDATA" -m fast -w stop >/dev/null ;;
  status) is_running && echo running || echo stopped; cat "$BASE/STAMP" 2>/dev/null || true ;;
  stamp)  [[ -f $BASE/STAMP ]] || { echo "oracle not built" >&2; exit 4; }; cat "$BASE/STAMP" ;;
  info)   start; q -At -c "SELECT current_setting('server_version'), extversion FROM pg_extension WHERE extname = 'pg_parse_oracle'" ;;
  parse)  start; { pid; cat <<'SQL'; } | q -v batch="$1" -v tree="${2:-0}" -v bq="${3:-safe_encoding}"
COPY (SELECT id, mode, ok, sqlstate, cursorpos, internalpos, message, detail, hint, errsource,
             notices, stmts, tree, tree_error
        FROM pgo_parse(pg_read_binary_file(:'batch'), :tree, :'bq')) TO STDOUT;
SQL
    ;;
  lex)    start
    if [[ ${2:-hash} == full ]]; then { pid; cat <<'SQL'; } | q -v batch="$1" -v bq="${3:-safe_encoding}"
COPY (SELECT id, mode, core, base FROM pgo_lex(pg_read_binary_file(:'batch'), true, :'bq')) TO STDOUT;
SQL
    else { pid; cat <<'SQL'; } | q -v batch="$1" -v bq="${3:-safe_encoding}"
COPY (SELECT id, mode, left(encode(sha256(convert_to(core, 'UTF8')), 'hex'), 16),
                       left(encode(sha256(convert_to(base, 'UTF8')), 'hex'), 16)
        FROM pgo_lex(pg_read_binary_file(:'batch'), true, :'bq')) TO STDOUT;
SQL
    fi ;;
  lexpl)  start; { pid; cat <<'SQL'; } | q -v batch="$1" -v what="${2:-hash}" -v bq="${3:-safe_encoding}"
COPY (SELECT id, mode, CASE WHEN :'what' = 'full' THEN core ELSE left(encode(sha256(convert_to(core, 'UTF8')), 'hex'), 16) END
        FROM pgo_lex_pl(pg_read_binary_file(:'batch'), true, :'bq')) TO STDOUT;
SQL
    ;;
  trace)  start; { pid; cat <<'SQL'; } | q -v batch="$1" -v bq="${2:-safe_encoding}" -v what="${3:-full}"
COPY (SELECT id, mode, ok, sqlstate, cursorpos, internalpos, message,
             CASE WHEN :'what' = 'end' THEN right(trace, 64) ELSE trace END
        FROM pgo_parse(pg_read_binary_file(:'batch'), 0, :'bq', true)) TO STDOUT;
SQL
    ;;
  bench)  start; { pid; cat <<'SQL'; } | q -v batch="$1" -v n="${2:-10}" -v bq="${3:-safe_encoding}"
COPY (SELECT * FROM pgo_bench(pg_read_binary_file(:'batch'), :n, :'bq')) TO STDOUT;
SQL
    ;;
  sql)    start; q ;;
  artifact)
    [[ -f $BASE/STAMP ]] || { echo "oracle not built" >&2; exit 4; }
    case ${1:-} in
      gram.y|gram.c|gram.h|gram.output|kwlist.h|BUILDINFO) cat "$BASE/artifacts/$1" ;;
      *) echo "usage: oracle.sh artifact gram.y|gram.c|gram.h|gram.output|kwlist.h|BUILDINFO" >&2; exit 64 ;;
    esac ;;
  crashlog)   # "server process (PID n) was terminated by signal 11: Segmentation fault"; the latest, as PIDs repeat
    [[ ${1:-} =~ ^[0-9]+$ ]] || { echo "usage: oracle.sh crashlog PID" >&2; exit 64; }
    { grep -F "(PID $1) was terminated by signal" "$LOGDIR/server.log" || true; } | tail -n 1 ;;
  capture-export)
    [[ $PGO_VARIANT == capture && -f $BASE/capture/SUITES ]] || { echo "no finished capture (run capture.sh)" >&2; exit 4; }
    tar -C "$BASE/capture" -cf - . ;;
  *) echo "usage: oracle.sh start|stop|status|stamp|info|parse|lex|lexpl|trace|bench|sql|artifact|crashlog|capture-export" >&2; exit 64 ;;
esac
```

- psql reads the script from stdin (the here-document), so `:'batch'` is quoted correctly whatever the path contains.
- Exit codes: `2` means the connection was lost during the query, which may be a backend crash (section 3.4); `3` means a SQL error; `4` not built; `5` the server could not be started or does not accept connections (checked with `pg_isready` before any SQL is sent); `64` usage. Every other code is an infrastructure failure, which the runner retries after `start`.
- Before the query, each session prints `pgo-backend-pid <pid>` on stderr, so a crash can be matched with the server.log line for that PID.
- `start` is single-flight: concurrent calls serialize on `flock "$SOCK/start.lock"` and re-check inside the lock, so a cold start with 16 shards starts one postmaster. It then waits until the server accepts connections, which also covers crash recovery.
- `PG*` variables (except the script's own `PGO_*`) are unset, so the session cannot inherit, for example, `PGOPTIONS='-c backslash_quote=off'`.
- WSL may stop an idle distro, but every command calls `start` first, and during a run the runner keeps the distro alive (section 3.1), so stopping is harmless.
- `artifact <name>` writes one of the build's grammar artefacts to stdout. `OracleRunner grammar import` reads them this way, which works the same under WSL and on native Linux (M0 step 5; section 3.2).

### 1.5 `capture` variant (M0; the corpus source): `patches/0001-raw_parser-hook.patch`

This variant records **every** `raw_parser()` input with its mode, `backslash_quote` and client encoding during real test runs. It is the corpus source of M0 (section 4) and the ground truth for `SqlScript` (section 4.7). That covers:
- top-level queries, i.e. exactly what psql sends;
- SPI/PL/pgSQL `RAW_PARSE_PLPGSQL_*` inputs;
- `RAW_PARSE_TYPE_NAME` from `parseTypeString`;
- SQL function bodies, extension scripts and internally generated SQL.

The patch only observes; it does not change behaviour. It lives in a separate install so the pristine oracle stays untouched.

<!-- listing: tools/oracle/patches/0001-raw_parser-hook.patch -->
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

`capture.sh` does the following:
1. Restarts the server with an empty `$BASE/capture`, so no backend still holds a file of an earlier run.
2. Sets `PGHOST` and `PGPORT`, and no `PGUSER`: the suites run as the bootstrap superuser, which is named like the OS user (section 1.3).
3. Runs the suites, each with `make -k … installcheck`: `src/test/regress` (`installcheck-parallel`), `src/test/isolation`, `src/pl/plpgsql/src`, `contrib` and `src/test/modules`. The capture build has installed `src/test/modules` (section 1.3), so their `CREATE EXTENSION` and extension scripts run. A failing suite does not stop the capture; only the inputs matter.
4. `dump`: dumps the regression database (`pg_dump --schema-only`) and replays the dump with psql into a fresh database `pgo_restore` under `PGAPPNAME=pgo/pg_dump`, so the capture records exactly what psql sends (the dump starts with `\restrict`). Errors during the replay are tolerated.
5. `deparse`: writes the deparsed definitions of the regression database to `$BASE/capture/deparse.tsv` with `deparse.sql`, one row per object (kind, identity, definition): `pg_get_viewdef`, `pg_get_ruledef`, `pg_get_triggerdef`, and `pg_get_functiondef` for the functions outside `pg_catalog` and for `pg_catalog`'s functions with an SQL-standard body. This session is not captured itself (`PGOPTIONS` switches `capture_dir` off).
6. Stops the server, so every backend has closed its file, and leaves the `cap-<pid>-<start>.pgoc` files (section 2.5), `deparse.tsv` and `SUITES` (one line per suite with its counts) for the runner (section 4.7).

Suites can be named as arguments to run a subset.

<!-- listing: tools/oracle/capture.sh -->
```bash
#!/usr/bin/env bash
# Record every raw_parser() input of PostgreSQL's own test suites with the capture build (oracle.md 1.5).
#   wsl.exe -d Ubuntu-26.04 --exec /bin/bash /mnt/c/Users/brar/dev/PostgreSQL.Parser/tools/oracle/capture.sh [SUITE...]
#   Suites, in this order by default: regress isolation plpgsql contrib modules dump deparse
# Leaves cap-<pid>-<start>.pgoc files, deparse.tsv, ENVIRONMENT and SUITES in $PGO_HOME/capture/capture, and the suites' own
# output in $PGO_HOME/capture/log. Test failures are tolerated: only the inputs matter.
set -Eeuo pipefail
umask 022
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin LANG=C.UTF-8 LC_ALL=C.UTF-8
unset $(compgen -e | grep -E '^PG' | grep -vE '^PGO_' || true)
export PGO_VARIANT=capture
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/oracle-env.sh"
[[ -f $BASE/STAMP ]] || { echo "capture build missing: run PGO_VARIANT=capture build.sh first" >&2; exit 4; }
SUITES=("$@"); [[ ${#SUITES[@]} -gt 0 ]] || SUITES=(regress isolation plpgsql contrib modules dump deparse)
CAP=$BASE/capture
BIN=$PREFIX/bin

# A fresh capture directory, and no backend that still holds a file of the previous run.
if "$BIN/pg_ctl" -D "$PGDATA" status >/dev/null 2>&1; then "$BIN/pg_ctl" -D "$PGDATA" -m fast -w stop >/dev/null; fi
rm -rf "$CAP"; mkdir -p "$CAP" "$LOGDIR"
"$BIN/pg_ctl" -D "$PGDATA" -l "$LOGDIR/server.log" -w -t 120 start >/dev/null

# The suites run as the bootstrap superuser, which build.sh named like the OS user for this variant, as in
# PostgreSQL's own installcheck. No PGUSER: libpq's default is that name.
export PGHOST=$SOCK PGPORT=$PORT
suite() {   # suite NAME DIR TARGET: one installcheck; its failures do not stop the capture
  local name=$1 dir=$2 target=$3 rc=0
  make -C "$SRC/$dir" -k "$target" >"$LOGDIR/capture-$name.log" 2>&1 || rc=$?
  printf '%s\tmake=%s\tok=%s\tfailed=%s\n' "$name" "$rc" \
    "$(grep -cE '^ok ' "$LOGDIR/capture-$name.log" || true)" \
    "$(grep -cE '^not ok ' "$LOGDIR/capture-$name.log" || true)" | tee -a "$CAP/SUITES"
}
for s in "${SUITES[@]}"; do
  case $s in
    regress)   suite regress   src/test/regress   installcheck-parallel ;;
    isolation) suite isolation src/test/isolation installcheck ;;
    plpgsql)   suite plpgsql   src/pl/plpgsql/src installcheck ;;
    contrib)   suite contrib   contrib            installcheck ;;
    modules)   suite modules   src/test/modules   installcheck ;;
    dump)      # what psql sends when it replays a dump of the regression database (application pgo/pg_dump)
      rc=0
      { "$BIN/pg_dump" --schema-only -d regression -f "$CAP/regression.dump.sql" \
          && "$BIN/psql" -X -q -d postgres -c 'DROP DATABASE IF EXISTS pgo_restore' -c 'CREATE DATABASE pgo_restore' \
          && { PGAPPNAME=pgo/pg_dump "$BIN/psql" -X -q -d pgo_restore -f "$CAP/regression.dump.sql" || true; }
      } >"$LOGDIR/capture-dump.log" 2>&1 || rc=$?
      printf 'dump\trc=%s\n' "$rc" | tee -a "$CAP/SUITES" ;;
    deparse)   # one row per object: kind, identity, definition (COPY text). Not captured itself.
      rc=0
      PGOPTIONS='-c pg_parse_oracle.capture_dir=' "$BIN/psql" -X -q -v ON_ERROR_STOP=1 -d regression \
        -f "$HERE/deparse.sql" >"$CAP/deparse.tsv" 2>"$LOGDIR/capture-deparse.log" || rc=$?
      printf 'deparse\trc=%s\trows=%s\n' "$rc" "$(wc -l <"$CAP/deparse.tsv")" | tee -a "$CAP/SUITES" ;;
    *) echo "unknown suite: $s" >&2; exit 64 ;;
  esac
done

# Stop the server, so every backend has written and closed its file before the runner reads them.
"$BIN/pg_ctl" -D "$PGDATA" -m fast -w stop >/dev/null
# What the captured texts contain of this machine: the superuser's name and the paths of this build. The runner
# replaces them with neutral names, so the corpus does not depend on who recorded it (oracle.md 4.7).
printf 'user=%s\nbase=%s\n' "$(id -un)" "$BASE" >"$CAP/ENVIRONMENT"
printf 'capture\tfiles=%s\tbytes=%s\n' "$(find "$CAP" -name 'cap-*.pgoc' | wc -l)" \
  "$(find "$CAP" -name 'cap-*.pgoc' -printf '%s\n' | awk '{s += $1} END {print s + 0}')" | tee -a "$CAP/SUITES"
```

<!-- listing: tools/oracle/deparse.sql -->
```sql
-- capture.sh: the deparsed definitions of the current database, one row per object (kind, identity, definition).
-- A definition that cannot be produced is skipped, so one odd object does not lose the rest.
CREATE FUNCTION pg_temp.pgo_def(kind text, id oid) RETURNS text LANGUAGE plpgsql AS $$
BEGIN
  RETURN CASE kind
    WHEN 'view' THEN pg_get_viewdef(id)
    WHEN 'rule' THEN pg_get_ruledef(id)
    WHEN 'function' THEN pg_get_functiondef(id)
    WHEN 'trigger' THEN pg_get_triggerdef(id)
  END;
EXCEPTION WHEN OTHERS THEN
  RETURN NULL;
END $$;

COPY (
  SELECT o.kind, o.identity, d.definition
    FROM (
      SELECT 'view' AS kind, c.oid, c.oid::regclass::text AS identity
        FROM pg_class c WHERE c.relkind IN ('v', 'm')
      UNION ALL
      SELECT 'rule', r.oid, r.rulename || ' ON ' || r.ev_class::regclass::text
        FROM pg_rewrite r WHERE r.rulename <> '_RETURN'
      UNION ALL
      -- every function outside pg_catalog, and pg_catalog's SQL-standard bodies (system_functions.sql)
      SELECT 'function', p.oid, p.oid::regprocedure::text
        FROM pg_proc p
       WHERE p.prokind <> 'a'
         AND (p.pronamespace <> 'pg_catalog'::regnamespace OR p.prosqlbody IS NOT NULL)
      UNION ALL
      SELECT 'trigger', t.oid, t.tgname || ' ON ' || t.tgrelid::regclass::text
        FROM pg_trigger t WHERE NOT t.tgisinternal
    ) o
   CROSS JOIN LATERAL (SELECT pg_temp.pgo_def(o.kind, o.oid) AS definition) d
   WHERE d.definition IS NOT NULL
   ORDER BY o.kind, o.identity, d.definition
) TO STDOUT;
```

**First run** (M0 step 5, 2026-11-12; 87 seconds): every suite passes (regress 239 tests, isolation 133, plpgsql 13, contrib 132, modules 55). The capture holds 1,212 files, none with a bad magic or a truncated record, with 124,177 records: 66,423 distinct inputs and 12.3 MB of text, plus 678 deparsed definitions. All six parse modes occur (default 110,180; type name 2,560; PL/pgSQL expression 9,235; assignments 2,007, 181 and 14), 101,922 records are top-level queries, every record has `backslash_quote = safe_encoding`, and six records come from sessions with a client encoding other than UTF8 (LATIN1 and EUC_JP). Turning these files into the corpus is M0 step 6 (section 4.7).

### 1.6 `trace` variant (YYDEBUG): `patches/0002-yydebug-trace.patch`

This variant compiles `gram.c` with `YYDEBUG` and hands bison's trace output to the module. It yields, per record, the **reduction trace with token spans** and **bison's stack heights**:
- the structural gates compare the C# parser's projected reductions with the committed traces (section 6.9);
- the C# stack-depth accounting (`LrPush`/`LrMark`/`LrReduce`, `docs/design/syntax-tree.md`) is diffed against the stack heights, which catches miscounts without deep inputs;
- the grammar oracle's reduction sequences are validated against it (section 6.2);
- triage and the milestone gate sets use the states it reports (section 7).

`YYDEBUG` does not change parsing: with `base_yydebug = 0` the trace calls do nothing, and the self-test runs on this build too. The patch only adds the trace plumbing. It changes gram.y on line 3 only, so this build's gram.y line numbers, `yyrline` and errsource lines equal the oracle build's; `YYFPRINTF` comes from parser.h, which gram.y includes before bison's `#ifndef YYFPRINTF`, and only gram.c (the one parser compiled with `YYDEBUG`) uses it:

<!-- listing: tools/oracle/patches/0002-yydebug-trace.patch -->
```diff
--- a/src/backend/parser/gram.y
+++ b/src/backend/parser/gram.y
@@ -1,6 +1,6 @@
 %{
 
-/*#define YYDEBUG 1*/
+#define YYDEBUG 1	/* pg_parse_oracle trace builds only; YYFPRINTF comes from parser.h */
 /*-------------------------------------------------------------------------
  *
  * gram.y
--- a/src/include/parser/parser.h
+++ b/src/include/parser/parser.h
@@ -59,6 +59,13 @@ extern PGDLLIMPORT int backslash_quote;
 /* Primary entry point for the raw parsing functions */
 extern List *raw_parser(const char *str, RawParseMode mode);
 
+/* pg_parse_oracle trace builds only: gram.c's YYDEBUG output goes to a hook */
+#define PGO_HAVE_RAW_PARSER_TRACE 1
+#define YYFPRINTF raw_parser_trace_printf	/* used only where YYDEBUG is set, i.e. in gram.c */
+typedef void (*raw_parser_trace_hook_type) (const char *fmt, va_list args);
+extern PGDLLIMPORT raw_parser_trace_hook_type raw_parser_trace_hook;
+extern int	raw_parser_trace_printf(FILE *stream, const char *fmt,...) pg_attribute_printf(2, 3);
+
 /* Utility functions exported by gram.y (perhaps these should be elsewhere) */
 extern List *SystemFuncName(char *name);
 extern TypeName *SystemTypeName(char *name);
--- a/src/backend/parser/parser.c
+++ b/src/backend/parser/parser.c
@@ -30,6 +30,21 @@ static bool check_uescapechar(unsigned char escape);
 static char *str_udeescape(const char *str, char escape,
 						   int position, core_yyscan_t yyscanner);
 
+raw_parser_trace_hook_type raw_parser_trace_hook = NULL;
+
+/* YYFPRINTF of trace builds: hands bison's trace to the hook, if any */
+int
+raw_parser_trace_printf(FILE *stream, const char *fmt,...)
+{
+	va_list		args;
+
+	if (raw_parser_trace_hook == NULL)
+		return 0;
+	va_start(args, fmt);
+	raw_parser_trace_hook(fmt, args);
+	va_end(args);
+	return 0;
+}
 
 /*
  * raw_parser
```

**Canonical trace** (`pgo_parse(…, with_trace => true)`, column `trace`; module code in section 2.5). One line per event. `k` is the index of the token in the base stream (section 5.2); in a non-default RawParseMode the MODE_* token comes first, as `k = -1` with an empty span. Heights count the states on bison's stack, the quantity `YYMAXDEPTH` limits.

| Line | Meaning |
|---|---|
| `F k` | token k fetched (`Reading a token`) |
| `S k h p` | token k shifted; `h` = stack height after the push; `p` = peak height since the previous shift, this push included |
| `R r a b h` | the action of rule `r` (table index, section 6.1) completed; it covers tokens `a..b` (inclusive; `- -` when empty); `h` = height before the pop |
| `Z s k h r` | end: last state entered, current lookahead (`-` if none), height, and the rule whose action raised the error (`-` if none). After a syntax error or `memory exhausted`, `s` is the error state. |

The hook dispatches on the format strings of bison 3.8.2's `yacc.c` (build.sh pins the version):

| `YYFPRINTF` call in `yacc.c` | Handling |
|---|---|
| `"Reading a token\n"` | `F k` with the next token index |
| `"Entering state %d\n"`, then `"Stack now"`, `" %d"` × n, `"\n"` | state and height n; updates the peak; completes a pending shift (`S`) |
| `"%s "` with the title `"Shifting"` | pushes the span `(k, k)` of the lookahead; the `S` line follows with the new height |
| `"Reducing stack by rule %d (line %d):\n"`, then `"   $%d = "` × n | the rule (yacc.c prints the report number; + 1 gives the table index) and its RHS length n |
| `"%s "` with the title `"-> $$ ="` | the action succeeded: pops n spans, emits `R` with their union, pushes it |

All other trace output (symbol values, `Next token is`, `Now at end of input.`) is ignored. `Z` is appended after raw_parser returns or raises.

**Committed trace data** (plan, Verification 4: "trace data for the structural gates"). `OracleRunner trace` runs the accepted natural-corpus records and the coverage sentences through this build. Per record id it keeps the `R` lines projected onto the structural rule set (operators, set operations, joins and clauses; defined by GrammarTools, with the set's hash in the file header) and the `(h, p)` pair of every `S` line, gzipped under `tests/Pg.Syntax.GrammarTools/Data/REL_19/traces/`. They count toward the 50 MB cap. Depth-boundary inputs need no heights: their `.pgo` records pin the token that exhausts the stack.

---

## 2. The C module `pg_parse_oracle` (in-tree under `contrib/`)

It is split so that **only `pgo_lex.c` includes the backend-private `gramparse.h`/`gram.h`.** gram.h declares about 530 enumerators such as `NULL_P`, `OFF`, `TIME` and `Op`, so keeping it out of the other translation units avoids clashes with extra headers.

### 2.1 `Makefile`, `.control`, `gen_token_names.pl`

<!-- listing: tools/oracle/pg_parse_oracle/Makefile -->
```make
# contrib/pg_parse_oracle/Makefile -- in-tree only (needs gramparse.h / generated gram.h)
MODULE_big = pg_parse_oracle
OBJS = pgo_main.o pgo_lex.o pgo_trace.o
PGFILEDESC = "pg_parse_oracle - differential-testing oracle for raw_parser()"
EXTENSION = pg_parse_oracle
DATA = pg_parse_oracle--1.0.sql
EXTRA_CLEAN = pgo_tokens.h
PG_CPPFLAGS = -I$(top_builddir)/src/backend/parser -I$(top_srcdir)/src/backend/parser \
	-I$(top_builddir)/src/pl/plpgsql/src

subdir = contrib/pg_parse_oracle
top_builddir = ../..
include $(top_builddir)/src/Makefile.global
include $(top_srcdir)/contrib/contrib-global.mk

$(top_builddir)/src/backend/parser/gram.h:
	$(MAKE) -C $(top_builddir)/src/backend/parser gram.h

pgo_tokens.h: $(top_builddir)/src/backend/parser/gram.h $(srcdir)/gen_token_names.pl
	$(PERL) $(srcdir)/gen_token_names.pl $< > $@

# PL/pgSQL's reserved keyword list, generated where plpgsql is built.
$(top_builddir)/src/pl/plpgsql/src/pl_reserved_kwlist_d.h:
	$(MAKE) -C $(top_builddir)/src/pl/plpgsql/src pl_reserved_kwlist_d.h

pgo_lex.o: pgo_tokens.h $(top_builddir)/src/pl/plpgsql/src/pl_reserved_kwlist_d.h
```

<!-- listing: tools/oracle/pg_parse_oracle/pg_parse_oracle.control -->
```
# pg_parse_oracle.control
comment = 'differential-testing oracle for raw_parser() and the core lexer (test clusters only)'
default_version = '1.0'
module_pathname = '$libdir/pg_parse_oracle'
relocatable = true
superuser = true
trusted = false
```

<!-- listing: tools/oracle/pg_parse_oracle/gen_token_names.pl -->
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

<!-- listing: tools/oracle/pg_parse_oracle/pg_parse_oracle--1.0.sql -->
```sql
\echo Use "CREATE EXTENSION pg_parse_oracle" to load this file. \quit

-- One row per record.  ok IS NULL => record not parsed (invalid UTF-8, NUL, bad mode or flags).
-- backslash_quote is the profile (per-record overrides come from the batch flags); internalpos must be 0.
CREATE FUNCTION pgo_parse(batch bytea, tree_format int DEFAULT 0,
    backslash_quote text DEFAULT 'safe_encoding', with_trace bool DEFAULT false,
    OUT id int, OUT mode int, OUT ok bool, OUT sqlstate text, OUT cursorpos int, OUT internalpos int,
    OUT message text, OUT detail text, OUT hint text, OUT errsource text,
    OUT notices text, OUT stmts text, OUT tree text, OUT tree_error text, OUT trace text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_parse' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_parse_one(src text, mode int DEFAULT 0, tree_format int DEFAULT 0,
    backslash_quote text DEFAULT 'safe_encoding', with_trace bool DEFAULT false,
    OUT id int, OUT mode_out int, OUT ok bool, OUT sqlstate text, OUT cursorpos int, OUT internalpos int,
    OUT message text, OUT detail text, OUT hint text, OUT errsource text,
    OUT notices text, OUT stmts text, OUT tree text, OUT tree_error text, OUT trace text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_parse_one' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_lex(batch bytea, with_values bool DEFAULT true,
    backslash_quote text DEFAULT 'safe_encoding',
    OUT id int, OUT mode int, OUT core text, OUT base text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_lex' LANGUAGE C STRICT VOLATILE;

-- The core lexer over PL/pgSQL's reserved keywords (pl_scanner.c): keyword tokens are named K_<WORD>.
CREATE FUNCTION pgo_lex_pl(batch bytea, with_values bool DEFAULT true,
    backslash_quote text DEFAULT 'safe_encoding',
    OUT id int, OUT mode int, OUT core text)
RETURNS SETOF record AS 'MODULE_PATHNAME', 'pgo_lex_pl' LANGUAGE C STRICT VOLATILE;

CREATE FUNCTION pgo_bench(batch bytea, npasses int DEFAULT 10,
    backslash_quote text DEFAULT 'safe_encoding',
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

REVOKE ALL ON FUNCTION pgo_parse(bytea,int,text,bool), pgo_parse_one(text,int,int,text,bool),
                       pgo_lex(bytea,bool,text), pgo_lex_pl(bytea,bool,text), pgo_bench(bytea,int,text),
                       pgo_lex_rows(bytea) FROM PUBLIC;
```

**Output conventions**

- **Pinned settings.** Every call pins, in a GUC nest level: `backslash_quote` (the **profile** parameter, default `safe_encoding`, PostgreSQL's default; a record can override it through its batch flags, section 3.3), `lc_messages = 'C'`, and the message levels that NOTICE capture needs. It requires a UTF8 database and a UTF8 client encoding, because scan.l's `\'` check consults `pg_get_client_encoding()` under `safe_encoding`.
- **`cursorpos`** is PostgreSQL's own value: a 1-based **code-point** index, or 0 when there is no position. `scanner_errposition` already converts bytes to characters.
- **`internalpos`** must be 0. A nonzero value (from the error or a captured NOTICE/WARNING) means a caller's error-context callback moved the cursor position (section 2.6); the self-test and the runner treat it as an oracle failure.
- **Text columns are valid UTF-8.** PostgreSQL can put invalid UTF-8 into a message, for example a lone UTF-8 lead byte (L-09 in `docs/design/lexer.md`). Every byte that does not start a valid UTF-8 sequence becomes U+FFFD, one per byte, so recordings are deterministic and the runner can decode strictly.
- **`errsource`** is `file:line function` from `ErrorData`. Because of bison/flex `#line`, `file` is `gram.y` or `scan.l` with the original line numbers, for example `gram.y:13578 base_yyparse` (the `LIMIT #,#` check) or `gram.y:19367 insertSelectOptions` (`multiple LIMIT clauses not allowed`). These are gram.y lines at `PG_COMMIT`; gcc 15 gives `__LINE__` the line of the `ereport(` that starts the call. It is used for triage only, not as a pass/fail criterion. Golden files keep only the function (plus the rule for gram.y actions); the full value goes to an uncommitted sidecar (section 5.1).
- **`notices`** is a sequence of lines `!NOTICE|!WARNING <sqlstate> <cursorpos> <escaped message>\n`, in emission order. It covers NOTICE 42622 identifier truncation and WARNING 01000 "GLOBAL is deprecated…".
- **`stmts`** is `TAG|start|end;…`.
  - `TAG` comes from `GetCommandTagName(CreateCommandTag(rawstmt->stmt))`, which is pure on raw trees.
  - start and end are 0-based code points of `RawStmt.stmt_location`. The end is `stmt_location + stmt_len`, which is the `;` position (exclusive), or the end of the string when `stmt_len == 0`.
  - In type mode the value is `TYPENAME|start|end`.
- **`tree`** is the output of `nodeToString` (format 1) or `nodeToStringWithLocations` (format 2, byte offsets).
  - It is serialized under its own `PG_TRY`, because `outNode()` calls `check_stack_depth()`.
  - A serialization failure goes to `tree_error` and never flips `ok`.
- **`trace`** is the canonical trace of section 1.6 when `with_trace` is set. Only the trace build has it; elsewhere `with_trace` raises an error.

### 2.3 `pgo.h`

<!-- listing: tools/oracle/pg_parse_oracle/pgo.h -->
```c
#ifndef PGO_H
#define PGO_H
#include "lib/stringinfo.h"

#define PGO_MAGIC		"PGOB1\0\0\0"
#define PGO_MAGIC_LEN	8
#define PGO_HDR_LEN		12		/* u32 id, u8 mode, u8 flags, u16 pad, u32 len (little-endian);
								 * flags bits 0-1: backslash_quote override (0 = the call's
								 * profile, 1 off, 2 on, 3 safe_encoding); other bits are 0 */

typedef struct PgoRecord
{
	int32		id;
	int			mode;			/* RawParseMode 0..5 */
	int			bq;				/* BACKSLASH_QUOTE_* override, or -1: the call's profile */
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
#define PGO_STREAM_CORE 0		/* core_yylex() with SQL's keywords */
#define PGO_STREAM_BASE 1		/* base_yylex(): the stream the SQL parser reads */
#define PGO_STREAM_PL	2		/* core_yylex() with PL/pgSQL's reserved keywords, as pl_scanner.c runs it */
extern void pgo_lex_stream(const PgoRecord *r, int stream, bool with_values, StringInfo out);
extern int	pgo_token_count(void);
extern void pgo_token_at(int i, int *code, const char **name);
/* pgo_trace.c: canonical trace (section 1.6); pgo_trace_begin raises an error unless this is the trace build */
extern void pgo_trace_begin(StringInfo out, int mode);
extern void pgo_trace_end(void);	/* appends the Z line and stops tracing; no-op when not tracing */
#endif
```

### 2.4 `pgo_lex.c`: the only file that sees gram.h

<!-- listing: tools/oracle/pg_parse_oracle/pgo_lex.c -->
```c
#include "postgres.h"

#include "common/keywords.h"
#include "common/kwlookup.h"
#include "gramparse.h"			/* base_yy_extra_type, base_yylex(), gram.h token codes */
#include "parser/scanner.h"
#include "pgo.h"

/*
 * PL/pgSQL's reserved keywords: the list pl_scanner.c hands to scanner_init().
 * The generated header defines it as static data (src/pl/plpgsql/src).  Its
 * tokens get codes of our own, above every token of gram.h, and are dumped as
 * K_<WORD>, the names pl_reserved_kwlist.h gives them.
 */
#include "pl_reserved_kwlist_d.h"

#define PGO_PL_TOKEN_BASE 20000
static uint16 pgo_pl_tokens[RESERVEDPLKEYWORDS_NUM_KEYWORDS];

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
	if (tok >= PGO_PL_TOKEN_BASE && tok < PGO_PL_TOKEN_BASE + RESERVEDPLKEYWORDS_NUM_KEYWORDS)
	{
		snprintf(buf, buflen, "K_%s", GetScanKeyword(tok - PGO_PL_TOKEN_BASE, &ReservedPLKeywords));
		for (char *p = buf + 2; *p; p++)
			*p = pg_toupper((unsigned char) *p);
		return buf;
	}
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
 * The caller sets backslash_quote (scanner_init copies it).
 */
void
pgo_lex_stream(const PgoRecord *r, int stream, bool with_values, StringInfo out)
{
	MemoryContext cxt = CurrentMemoryContext;
	PgoPosMap	map;

	pgo_posmap_init(&map, r->text, r->len);
	pgo_notice_sink = out;
	PG_TRY();
	{
		base_yy_extra_type extra;
		core_yyscan_t scanner;

		error_context_stack = NULL;		/* no caller callbacks (section 2.6); PG_CATCH/PG_END_TRY restore it */
		if (stream == PGO_STREAM_PL)
		{
			for (int i = 0; i < RESERVEDPLKEYWORDS_NUM_KEYWORDS; i++)
				pgo_pl_tokens[i] = PGO_PL_TOKEN_BASE + i;
			scanner = scanner_init(r->text, &extra.core_yy_extra, &ReservedPLKeywords, pgo_pl_tokens);
		}
		else
			scanner = scanner_init(r->text, &extra.core_yy_extra, &ScanKeywords, ScanKeywordTokens);
		extra.have_lookahead = false;	/* what raw_parser() does for RAW_PARSE_DEFAULT */
		for (;;)
		{
			YYSTYPE		lval;
			YYLTYPE		lloc = 0;
			int			tok;
			int			len;

			tok = stream == PGO_STREAM_BASE ? base_yylex(&lval, &lloc, scanner)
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

<!-- listing: tools/oracle/pg_parse_oracle/pgo_main.c -->
```c
/*-------------------------------------------------------------------------
 * pgo_main.c -- pg_parse_oracle: SQL-callable oracle around raw_parser().
 *
 * Errors from raw_parser()/core_yylex()/base_yylex() are caught with
 * PG_TRY/PG_CATCH and swallowed WITHOUT a subtransaction.  That is safe only
 * because in a UTF8 database the raw parsing path acquires nothing but palloc'd
 * memory (no locks, buffers, files, catalog/syscache access; reentrant flex
 * scanner and pure bison parser, so no static state), errfinish() resets the
 * interrupt holdoff counters, and FlushErrorState() resets the error stack.
 *
 * The CALLER's error context must not run: errfinish() calls every callback
 * on error_context_stack before it longjmps (and before NOTICEs reach
 * emit_log_hook), and the callbacks of SPI, PL/pgSQL and SQL functions turn
 * cursorpos into internalpos.  Restoring the stack in PG_CATCH is too late.
 * So every PG_TRY around the parser sets error_context_stack = NULL first;
 * PG_CATCH and PG_END_TRY restore the caller's stack (elog.h), and the
 * scanner's own errposition callbacks push onto the empty stack.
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
static int	pgo_notice_internalpos = 0;	/* first nonzero internalpos of a captured NOTICE/WARNING */
static emit_log_hook_type pgo_prev_emit_log_hook = NULL;

static Datum pgo_text_datum(const char *s);

#define PGO_TEXT(i, s)	(values[i] = pgo_text_datum(s), nulls[i] = false)
#define PGO_INT(i, v)	(values[i] = Int32GetDatum(v), nulls[i] = false)
#define PGO_BOOL(i, v)	(values[i] = BoolGetDatum(v), nulls[i] = false)

/* ------------------------------ helpers ------------------------------ */

/* text datum in which every byte that does not start a valid UTF-8 sequence became U+FFFD */
static Datum
pgo_text_datum(const char *s)
{
	int			len = strlen(s);
	StringInfoData buf;

	if (pg_verify_mbstr(PG_UTF8, s, len, true))
		return CStringGetTextDatum(s);
	initStringInfo(&buf);
	for (int i = 0; i < len;)
	{
		int			l = pg_utf_mblen((const unsigned char *) s + i);

		if (l <= len - i && pg_utf8_islegal((const unsigned char *) s + i, l))
		{
			appendBinaryStringInfo(&buf, s + i, l);
			i += l;
		}
		else
		{
			appendStringInfoString(&buf, "\xEF\xBF\xBD");	/* U+FFFD, one per byte */
			i++;
		}
	}
	return CStringGetTextDatum(buf.data);
}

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
	if (pg_get_client_encoding() != PG_UTF8)	/* scan.l's \' check consults it */
		ereport(ERROR, (errcode(ERRCODE_FEATURE_NOT_SUPPORTED),
						errmsg("pg_parse_oracle requires client_encoding UTF8")));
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
	r->bq = (h[5] & 3) - 1;		/* 0 -> -1 (profile), 1 -> OFF, 2 -> ON, 3 -> SAFE_ENCODING */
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
	else if ((h[5] & ~3) != 0)
		r->invalid = "invalid flags";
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
		if (pgo_notice_internalpos == 0)
			pgo_notice_internalpos = edata->internalpos;	/* asserted 0 via the internalpos column */
		edata->output_to_server = false;	/* hook may only turn this off: keep log clean */
	}
	if (pgo_prev_emit_log_hook)
		pgo_prev_emit_log_hook(edata);
}

/*
 * emit_log_hook only sees messages with output_to_server set.  In PG 19
 * log_min_messages is a string GUC (optionally per backend type), so set it
 * through the GUC machinery, scoped to this call by a GUC nest level.
 * client_min_messages=error keeps NOTICE/WARNING away from psql.  The settings
 * that affect raw parsing are pinned in the same level: lc_messages and
 * backslash_quote (the profile; scanner_init() copies it).  Per-record
 * overrides assign the backslash_quote variable directly; the GUC level
 * restores it at pgo_pop_gucs() or at abort.
 */
static int
pgo_push_gucs(bool capture_notices, const char *bq)
{
	int			nest = NewGUCNestLevel();

	(void) set_config_option("log_min_messages", capture_notices ? "notice" : "error",
							 PGC_SUSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("client_min_messages", "error",
							 PGC_USERSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("lc_messages", "C",
							 PGC_SUSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	(void) set_config_option("backslash_quote", bq,		/* an invalid profile raises an error */
							 PGC_USERSET, PGC_S_SESSION, GUC_ACTION_SAVE, true, 0, false);
	return nest;
}

static void
pgo_pop_gucs(int nest)
{
	AtEOXact_GUC(true, nest);
}

/* ------------------------------- parse ------------------------------- */

#define PGO_PARSE_NCOLS 15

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
pgo_parse_record(const PgoRecord *r, int tree_format, bool with_trace, Datum *values, bool *nulls)
{
	MemoryContext reccxt = CurrentMemoryContext;
	StringInfoData notices;
	StringInfoData trace;
	List	   *volatile tree = NIL;
	ErrorData  *volatile edata = NULL;
	PgoPosMap	map;

	initStringInfo(&notices);
	pgo_notice_sink = &notices;
	pgo_notice_internalpos = 0;
	if (with_trace)
	{
		initStringInfo(&trace);
		pgo_trace_begin(&trace, r->mode);
	}
	PG_TRY();
	{
		error_context_stack = NULL;		/* no caller callbacks (section 2.6); PG_CATCH/PG_END_TRY restore it */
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
	if (with_trace)
	{
		pgo_trace_end();
		PGO_TEXT(14, trace.data);
	}

	pgo_posmap_init(&map, r->text, r->len);
	PGO_BOOL(2, edata == NULL);
	PGO_INT(5, edata != NULL && edata->internalpos != 0 ? edata->internalpos : pgo_notice_internalpos);
	if (edata != NULL)
	{
		PGO_TEXT(3, unpack_sql_state(edata->sqlerrcode));
		PGO_INT(4, edata->cursorpos);
		PGO_TEXT(6, edata->message ? edata->message : "");
		if (edata->detail)
			PGO_TEXT(7, edata->detail);
		if (edata->hint)
			PGO_TEXT(8, edata->hint);
		PGO_TEXT(9, psprintf("%s:%d %s", edata->filename ? edata->filename : "?",
							 edata->lineno, edata->funcname ? edata->funcname : "?"));
	}
	if (notices.len > 0)
		PGO_TEXT(10, notices.data);
	if (edata == NULL)
	{
		PGO_TEXT(11, pgo_stmt_summary(tree, &map));
		if (tree_format > 0)
		{
			char	   *err = NULL;
			char	   *s = pgo_tree_to_string(tree, tree_format, &err);

			if (s != NULL)
				PGO_TEXT(12, s);
			else
				PGO_TEXT(13, err);
		}
	}
}

static Datum
pgo_parse_impl(FunctionCallInfo fcinfo, bytea *batch, int tree_format, const char *bq, bool with_trace)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;
	MemoryContext reccxt;
	PgoBatch	b;
	int			nest;
	int			profile_bq;

	if (tree_format < 0 || tree_format > 2)
		ereport(ERROR, (errcode(ERRCODE_INVALID_PARAMETER_VALUE),
						errmsg("tree_format must be 0 (none), 1 (nodeToString) or 2 (with locations)")));
	pgo_check_environment();
	InitMaterializedSRF(fcinfo, 0);
	pgo_batch_init(&b, batch);
	reccxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle record", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(true, bq);
	profile_bq = backslash_quote;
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
				PGO_TEXT(6, r.invalid);			/* ok stays NULL */
			else
			{
				backslash_quote = r.bq >= 0 ? r.bq : profile_bq;	/* scanner_init() copies it */
				pgo_parse_record(&r, tree_format, with_trace, values, nulls);
			}
			tuplestore_putvalues(rsinfo->setResult, rsinfo->setDesc, values, nulls);	/* copies */
			MemoryContextSwitchTo(oldcxt);
		}
	}
	PG_FINALLY();
	{
		pgo_notice_sink = NULL;		/* on error the xact abort also unwinds the GUC level */
		pgo_trace_end();			/* no-op unless an error left a trace open */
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
	return pgo_parse_impl(fcinfo, PG_GETARG_BYTEA_PP(0), PG_GETARG_INT32(1),
						  text_to_cstring(PG_GETARG_TEXT_PP(2)), PG_GETARG_BOOL(3));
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
	p[4] = (unsigned char) mode;				/* flags stay 0: the call's profile */
	pgo_put_u32(p + 8, (uint32) len);
	memcpy(p + PGO_HDR_LEN, VARDATA_ANY(src), len);
	return pgo_parse_impl(fcinfo, batch, PG_GETARG_INT32(2),
						  text_to_cstring(PG_GETARG_TEXT_PP(3)), PG_GETARG_BOOL(4));
}

/* -------------------------------- lex -------------------------------- */

/* pl: one stream, the core lexer over PL/pgSQL's reserved keywords; else the SQL lexer's two streams */
static Datum
pgo_lex_impl(FunctionCallInfo fcinfo, bool pl)
{
	ReturnSetInfo *rsinfo = (ReturnSetInfo *) fcinfo->resultinfo;
	bytea	   *batch = PG_GETARG_BYTEA_PP(0);
	bool		with_values = PG_GETARG_BOOL(1);
	char	   *bq = text_to_cstring(PG_GETARG_TEXT_PP(2));
	MemoryContext reccxt;
	PgoBatch	b;
	int			nest;
	int			profile_bq;

	pgo_check_environment();
	InitMaterializedSRF(fcinfo, 0);
	pgo_batch_init(&b, batch);
	reccxt = AllocSetContextCreate(CurrentMemoryContext, "pg_parse_oracle lex", ALLOCSET_DEFAULT_SIZES);
	nest = pgo_push_gucs(true, bq);
	profile_bq = backslash_quote;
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

				backslash_quote = r.bq >= 0 ? r.bq : profile_bq;	/* scanner_init() copies it */
				initStringInfo(&core);
				initStringInfo(&base);
				pgo_lex_stream(&r, pl ? PGO_STREAM_PL : PGO_STREAM_CORE, with_values, &core);
				if (!pl)
					pgo_lex_stream(&r, PGO_STREAM_BASE, with_values, &base);
				values[2] = pgo_text_datum(core.data);
				values[3] = pgo_text_datum(base.data);		/* the function's row type has no such column if pl */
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

PG_FUNCTION_INFO_V1(pgo_lex);
Datum
pgo_lex(PG_FUNCTION_ARGS)
{
	return pgo_lex_impl(fcinfo, false);
}

PG_FUNCTION_INFO_V1(pgo_lex_pl);
Datum
pgo_lex_pl(PG_FUNCTION_ARGS)
{
	return pgo_lex_impl(fcinfo, true);
}

/* ------------------------------- bench ------------------------------- */

static int64
pgo_bench_pass(const PgoRecord *recs, int nrecs, MemoryContext parsecxt, int profile_bq)
{
	int64		errors = 0;

	for (int i = 0; i < nrecs; i++)
	{
		MemoryContext oldcxt = MemoryContextSwitchTo(parsecxt);
		volatile bool failed = false;

		backslash_quote = recs[i].bq >= 0 ? recs[i].bq : profile_bq;
		PG_TRY();
		{
			error_context_stack = NULL;		/* as in pgo_parse_record (section 2.6) */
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
	char	   *bq = text_to_cstring(PG_GETARG_TEXT_PP(2));
	TupleDesc	tupdesc;
	PgoBatch	b;
	PgoRecord  *recs;
	int			nrecs = 0, cap = 1024, nest, profile_bq;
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
	nest = pgo_push_gucs(false, bq);				/* no NOTICE/WARNING noise anywhere */
	profile_bq = backslash_quote;
	(void) pgo_bench_pass(recs, nrecs, parsecxt, profile_bq);	/* warm-up */
	INSTR_TIME_SET_CURRENT(start);
	for (int pass = 0; pass < npasses; pass++)
		errors += pgo_bench_pass(recs, nrecs, parsecxt, profile_bq);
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

/*
 * File cap-<pid>-<backend start, MyStartTimestamp>.pgoc: a reused PID starts a new file.
 * It begins with the magic "PGOC1\0\0\0"; then one record per raw_parser() call:
 *   u32 seq | u8 mode | u8 toplevel | u8 backslash_quote | u8 client encoding (pg_enc)
 *   | u8 applen | u8 0 | u16 0 | u32 len | app | text          (16-byte header, little-endian)
 * One write() per record; a backend killed mid-write leaves a truncated last record, which
 * the reader drops.  Never ereport from here.
 */
static void
pgo_raw_parser_hook(const char *str, RawParseMode mode)
{
	if (pgo_capture_dir != NULL && pgo_capture_dir[0] != '\0')
	{
		if (pgo_capture_fd == -1)		/* first call in this backend; -2: gave up */
		{
			char		path[MAXPGPATH];

			snprintf(path, sizeof(path), "%s/cap-%d-" INT64_FORMAT ".pgoc", pgo_capture_dir,
					 (int) MyProcPid, (int64) MyStartTimestamp);
			pgo_capture_fd = open(path, O_WRONLY | O_CREAT | O_EXCL | O_APPEND | PG_BINARY, 0600);
			if (pgo_capture_fd < 0)
				pgo_capture_fd = -2;
			else if (write(pgo_capture_fd, "PGOC1\0\0\0", 8) != 8)
			{
				close(pgo_capture_fd);
				pgo_capture_fd = -2;
			}
		}
		if (pgo_capture_fd >= 0)
		{
			const char *app = application_name ? application_name : "";
			size_t		applen = Min(strlen(app), 255);
			size_t		len = strlen(str);
			size_t		total = 16 + applen + len;
			unsigned char *buf = palloc_extended(total, MCXT_ALLOC_NO_OOM);

			if (buf != NULL)
			{
				memset(buf, 0, 16);
				pgo_put_u32(buf, pgo_capture_seq++);
				buf[4] = (unsigned char) mode;
				buf[5] = (str == debug_query_string);	/* top-level: exec_simple_query/exec_parse_message */
				buf[6] = (unsigned char) backslash_quote;	/* what scanner_init() is about to copy */
				buf[7] = (unsigned char) pg_get_client_encoding();
				buf[8] = (unsigned char) applen;
				pgo_put_u32(buf + 12, (uint32) len);
				memcpy(buf + 16, app, applen);
				memcpy(buf + 16 + applen, str, len);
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

**`pgo_trace.c`** (section 1.6; it needs no gram.h):

<!-- listing: tools/oracle/pg_parse_oracle/pgo_trace.c -->
```c
/*-------------------------------------------------------------------------
 * pgo_trace.c -- the canonical reduction trace (section 1.6), condensed from
 * bison's YYDEBUG output in trace builds (patches/0002-yydebug-trace.patch).
 * The hook dispatches on the format strings of bison 3.8.2's yacc.c.
 *-------------------------------------------------------------------------
 */
#include "postgres.h"

#include "parser/parser.h"
#include "pgo.h"

#ifdef PGO_HAVE_RAW_PARSER_TRACE

extern int	base_yydebug;			/* gram.c; gram.h declares it only when YYDEBUG is set */

typedef struct PgoSpan
{
	int			first;				/* base-token indices; -1: empty */
	int			last;
} PgoSpan;

static struct
{
	StringInfo	out;				/* NULL: not tracing */
	int			next;				/* index of the next fetched token (-1: the MODE_* token) */
	int			lookahead;
	bool		have_lookahead, in_stack, shift_pending;
	int			state, height, peak, rule, nrhs;
	PgoSpan    *spans;				/* mirror of bison's symbol stack */
	int			nspans, maxspans;
} pt;

static void
pgo_trace_push(PgoSpan s)
{
	if (pt.nspans == pt.maxspans)
	{
		pt.maxspans = Max(64, pt.maxspans * 2);
		pt.spans = pt.spans ? repalloc_array(pt.spans, PgoSpan, pt.maxspans)
			: palloc_array(PgoSpan, pt.maxspans);
	}
	pt.spans[pt.nspans++] = s;
}

static void
pgo_trace_hook(const char *fmt, va_list args)
{
	if (strcmp(fmt, "Reading a token\n") == 0)
	{
		pt.lookahead = pt.next++;
		pt.have_lookahead = true;
		appendStringInfo(pt.out, "F %d\n", pt.lookahead);
	}
	else if (strcmp(fmt, "Entering state %d\n") == 0)
		pt.state = va_arg(args, int);
	else if (strcmp(fmt, "Stack now") == 0)
	{
		pt.in_stack = true;
		pt.height = 0;
	}
	else if (pt.in_stack && strcmp(fmt, " %d") == 0)
		pt.height++;
	else if (pt.in_stack && strcmp(fmt, "\n") == 0)
	{
		pt.in_stack = false;
		pt.peak = Max(pt.peak, pt.height);
		if (pt.shift_pending)
		{
			appendStringInfo(pt.out, "S %d %d %d\n", pt.lookahead, pt.height, pt.peak);
			pt.shift_pending = false;
			pt.peak = 0;
		}
	}
	else if (strcmp(fmt, "Reducing stack by rule %d (line %d):\n") == 0)
	{
		pt.rule = va_arg(args, int) + 1;	/* report number -> table index (section 6.1) */
		pt.nrhs = 0;
	}
	else if (strcmp(fmt, "   $%d = ") == 0)
		pt.nrhs++;
	else if (strcmp(fmt, "%s ") == 0)
	{
		const char *title = va_arg(args, const char *);

		if (strcmp(title, "Shifting") == 0)
		{
			pgo_trace_push((PgoSpan) {pt.lookahead, pt.lookahead});	/* MODE_* token: {-1, -1} */
			pt.have_lookahead = false;
			pt.shift_pending = true;
		}
		else if (strcmp(title, "-> $$ =") == 0)		/* the action completed */
		{
			PgoSpan		u = {-1, -1};

			for (int i = pt.nspans - pt.nrhs; i < pt.nspans; i++)
			{
				if (pt.spans[i].first < 0)
					continue;
				if (u.first < 0)
					u.first = pt.spans[i].first;
				u.last = pt.spans[i].last;
			}
			if (u.first < 0)
				appendStringInfo(pt.out, "R %d - - %d\n", pt.rule, pt.height);
			else
				appendStringInfo(pt.out, "R %d %d %d %d\n", pt.rule, u.first, u.last, pt.height);
			pt.nspans -= pt.nrhs;
			pgo_trace_push(u);
			pt.rule = 0;
		}
	}
}

void
pgo_trace_begin(StringInfo out, int mode)
{
	memset(&pt, 0, sizeof(pt));
	pt.out = out;
	pt.next = mode == RAW_PARSE_DEFAULT ? 0 : -1;		/* raw_parser injects the MODE_* token first */
	raw_parser_trace_hook = pgo_trace_hook;
	base_yydebug = 1;
}

void
pgo_trace_end(void)
{
	char		la[16] = "-", rule[16] = "-";

	if (pt.out == NULL)
		return;
	base_yydebug = 0;
	raw_parser_trace_hook = NULL;
	if (pt.have_lookahead)
		snprintf(la, sizeof(la), "%d", pt.lookahead);
	if (pt.rule != 0)							/* announced, but its action raised */
		snprintf(rule, sizeof(rule), "%d", pt.rule);
	appendStringInfo(pt.out, "Z %d %s %d %s\n", pt.state, la, pt.height, rule);
	pt.out = NULL;
}

#else							/* not a trace build */

void
pgo_trace_begin(StringInfo out, int mode)
{
	ereport(ERROR, (errcode(ERRCODE_FEATURE_NOT_SUPPORTED),
					errmsg("with_trace needs the trace build (PGO_VARIANT=trace)")));
}

void
pgo_trace_end(void)
{
}

#endif
```

### 2.6 Correctness notes for the module

**Error handling**
- **The caller's error context is isolated.** `errfinish()` runs every callback on `error_context_stack` before it longjmps, and NOTICE/WARNING pass through the same callbacks before `emit_log_hook`. SPI's `_SPI_error_callback` (spi.c) and `sql_exec_error_callback` (functions.c) turn any cursor position into `internalpos`, so a call through PL/pgSQL, a DO block or a LANGUAGE sql function would record `cursorpos = 0`. Restoring the stack in `PG_CATCH` is too late, because the callbacks have run by then. Every `PG_TRY` around `scanner_init`/`raw_parser` (in `pgo_parse_record`, `pgo_lex_stream` and `pgo_bench_pass`) therefore sets `error_context_stack = NULL` first; `PG_CATCH` and `PG_END_TRY` restore the caller's stack. The scanner's own errposition callbacks still work, because they push onto the empty stack. The `internalpos` column (asserted to be 0) and the self-test's DO-block and SQL-function runs (section 2.7) prove the isolation.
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

**Pinned settings**
- `backslash_quote`, `lc_messages`, `client_min_messages` and `log_min_messages` are set in a GUC nest level for the duration of a call (section 2.2). A per-record `backslash_quote` override assigns the variable that `scanner_init()` copies; the nest level restores it at the end of the call or at abort.
- A UTF8 database and a UTF8 client encoding are required. Session state from the environment (`PGOPTIONS` and other `PG*` variables) cannot leak in: the scripts unset them, and the call pins every setting that raw parsing reads.

**Encoding**
- Records are validated (UTF-8, no NUL) before parsing. A real server rejects such input at the protocol layer before `raw_parser`, so these records are marked "not representable" and excluded from comparison.
- The C# lexer receives UTF-16, so lone surrogates are also excluded.
- Text outputs are sanitized: every byte that does not start a valid UTF-8 sequence becomes U+FFFD (`pgo_text_datum`), because PostgreSQL can print a lone UTF-8 lead byte in a message.

**Robustness**
- A crashing input kills the backend. The postmaster restarts (`restart_after_crash = on`) and the runner follows the crash protocol of section 3.4.
- One possible source of crashes: unbounded recursion in error paths such as `exprLocation` on a 10⁶-term left-deep `ORDER BY` expression.

### 2.7 `tools/oracle/selftest.sql`: the design's vectors as a build gate

The comparison runs at **top level**, where nothing but the module sits between psql and `raw_parser`. The same vectors then run inside a DO block (PL/pgSQL, SPI) and inside a LANGUAGE sql function, and the rows must be identical: this proves that no caller error context reaches the results (section 2.6). A failure prints the failing rows and ends psql with exit code 3, so build.sh stops before it exports artifacts or writes the STAMP. `detail` is compared too.

<!-- listing: tools/oracle/selftest.sql -->
```sql
-- build.sh runs this at top level: psql -X -v ON_ERROR_STOP=1 -v variant=<oracle|capture|trace> -d oracle -f selftest.sql
\set ON_ERROR_STOP 1
CREATE TEMP TABLE pgo_vectors (n int, mode int, src text, ok bool, sqlstate text, pos int,
                               message text, hint text, notices text,
                               detail text, bq text NOT NULL DEFAULT 'safe_encoding');
INSERT INTO pgo_vectors (n, mode, src, ok, sqlstate, pos, message, hint, notices) VALUES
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
INSERT INTO pgo_vectors (n, mode, src, ok, sqlstate, pos, message, hint, notices, detail, bq) VALUES
 (26,0,'CREATE PUBLICATION p FOR t', false,'42601',26,'invalid publication object list',NULL,NULL,
       'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.','safe_encoding'),
 (27,0,'SELECT E''\''''', true,NULL,NULL,NULL,NULL,NULL,NULL,'safe_encoding'),
 (28,0,'SELECT E''\''''', false,'22P06',8,'unsafe use of \'' in a string literal',
       'Use '''' to write quotes in strings. \'' is insecure in client-only encodings.',NULL,NULL,'off');

-- 1. Top level.
CREATE TEMP VIEW pgo_run AS
  SELECT v.n, p.ok, p.sqlstate, p.cursorpos, p.internalpos, p.message, p.detail, p.hint, p.notices
    FROM pgo_vectors v CROSS JOIN LATERAL pgo_parse_one(v.src, v.mode, 0, v.bq) p;
CREATE TEMP TABLE pgo_top AS SELECT * FROM pgo_run;
-- 2. Inside PL/pgSQL (SPI) and inside a LANGUAGE sql function: identical rows required.
CREATE TEMP TABLE pgo_do (LIKE pgo_top);
DO $$ BEGIN INSERT INTO pgo_do SELECT * FROM pgo_run; END $$;
CREATE FUNCTION pg_temp.pgo_run_sql() RETURNS SETOF pgo_top
  LANGUAGE sql VOLATILE AS 'SELECT * FROM pgo_run';                  -- VOLATILE: never inlined
CREATE TEMP TABLE pgo_sqlfn AS SELECT * FROM pg_temp.pgo_run_sql();

CREATE TEMP TABLE pgo_fail (probe text, n int);
INSERT INTO pgo_fail
  SELECT 'expected', t.n FROM pgo_top t JOIN pgo_vectors v USING (n)
   WHERE t.ok IS DISTINCT FROM v.ok OR t.sqlstate IS DISTINCT FROM v.sqlstate
      OR coalesce(t.cursorpos, 0) <> coalesce(v.pos, 0) OR coalesce(t.internalpos, 0) <> 0
      OR t.message IS DISTINCT FROM v.message OR t.detail IS DISTINCT FROM v.detail
      OR t.hint IS DISTINCT FROM v.hint OR t.notices IS DISTINCT FROM v.notices;
INSERT INTO pgo_fail SELECT 'DO block', n
  FROM ((TABLE pgo_top EXCEPT ALL TABLE pgo_do) UNION ALL (TABLE pgo_do EXCEPT ALL TABLE pgo_top)) d;
INSERT INTO pgo_fail SELECT 'SQL function', n
  FROM ((TABLE pgo_top EXCEPT ALL TABLE pgo_sqlfn) UNION ALL (TABLE pgo_sqlfn EXCEPT ALL TABLE pgo_top)) s;

-- 3. Trace build: tracing changes no outcome, and every trace ends with its Z line.
SELECT :'variant' = 'trace' AS is_trace \gset
\if :is_trace
CREATE TEMP TABLE pgo_traced AS
  SELECT v.n, p.ok, p.sqlstate, p.cursorpos, p.internalpos, p.message, p.detail, p.hint, p.notices
    FROM pgo_vectors v CROSS JOIN LATERAL pgo_parse_one(v.src, v.mode, 0, v.bq, true) p
   WHERE p.trace ~ '(^|\n)Z [^\n]*\n$';
INSERT INTO pgo_fail SELECT 'trace build', n
  FROM ((TABLE pgo_top EXCEPT ALL TABLE pgo_traced) UNION ALL (TABLE pgo_traced EXCEPT ALL TABLE pgo_top)) t;
\endif

SELECT count(*) > 0 AS failed FROM pgo_fail \gset
\if :failed
SELECT f.probe, t.* FROM pgo_fail f JOIN pgo_top t USING (n) ORDER BY f.n, f.probe;   -- into the build log
DO $$ BEGIN RAISE EXCEPTION 'pg_parse_oracle self-test failed'; END $$;              -- ON_ERROR_STOP: exit 3
\endif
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
        return p.ExitCode;    // 0 ok, 2 connection lost (possible crash), 3 SQL error, 4 not built,
                              // 5 cannot start/connect, 64 usage; anything else: infrastructure failure
    }

    // Once per run, before fan-out: keep the distro (and with it the postmaster) alive until the run ends,
    // then start the server once. Dispose kills the keep-alive process.
    public async Task<IAsyncDisposable> BeginRunAsync(CancellationToken ct)
    {
        var psi = new ProcessStartInfo("wsl.exe") { UseShellExecute = false };
        foreach (var a in (string[])["-d", distro, "--exec", "/bin/sleep", "infinity"]) psi.ArgumentList.Add(a);
        var keepAlive = Process.Start(psi) ?? throw new InvalidOperationException("wsl.exe failed to start");
        var err = new StringBuilder();
        int rc = await RunAsync("start", [], Stream.Null, err, ct);
        if (rc != 0)
        {
            keepAlive.Kill();
            throw new OracleUnavailableException(rc, err.ToString());
        }
        return new ProcessKiller(keepAlive);
    }
}
```

Pitfalls handled:
- Never pass the command through `wsl.exe <cmdline>` without `--exec`.
- Never spawn from Git Bash (MSYS path mangling). If unavoidable, set `MSYS_NO_PATHCONV=1`.
- Read stdout as bytes.
- The first call may boot the VM, which takes 1–3 s.
- WSL stops an idle distro when no `wsl.exe` is attached, which would make cold starts with many shards common. `BeginRunAsync` keeps a `wsl.exe --exec /bin/sleep infinity` alive for the whole run and starts the server once before the shards fan out. `LocalLinuxHost` needs no keep-alive and only calls `start`.
- The distro name is configurable (`PGO_WSL_DISTRO`, default `Ubuntu-26.04`).

### 3.2 File exchange

- **Batches.** The runner writes `<repo>/artifacts/oracle/work/<run-id>/b0001.pgob`; `artifacts/` is gitignored. It passes the `/mnt/c/...` path. The server process reads it through `pg_read_binary_file`, which is allowed because the session is superuser.
- **Why /mnt/c.** The 9P throughput (hundreds of MB/s for sequential reads) is ample for batches of 2 MB.
- **Results.** These come back on stdout, so nothing is written to `/mnt/c` from Linux.
- **`\\wsl.localhost\Ubuntu-26.04\home\brar\pgparser\…` is read-only diagnostics** (`server.log`, the build logs). The runner never writes into the Linux filesystem from Windows.
- **Importing grammar artefacts.** `OracleRunner grammar import` fetches the artefacts with `oracle.sh artifact <name>` (stdout, as for results) and converts them (section 6.2). It needs no path into the Linux filesystem, so it works the same on native Linux (M0 step 5).

### 3.3 Formats

**`PGOB1` batch writer.** The first 8 bytes are `PGOB1\0\0\0`. Each record is `u32 id | u8 mode | u8 flags | u16 0 | u32 len | len bytes UTF-8`. Flags bits 0–1 override the call's `backslash_quote` profile for this record (0 = profile, 1 = off, 2 = on, 3 = safe_encoding); the other bits are 0. Captured records carry their own setting this way (section 4.7).

```csharp
static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);
static void WriteBatch(Stream s, IEnumerable<(int Id, byte Mode, byte Flags, string Text)> records)
{
    Span<byte> h = stackalloc byte[12];
    s.Write("PGOB1\0\0\0"u8);
    foreach (var (id, mode, flags, text) in records)
    {
        byte[] utf8 = StrictUtf8.GetBytes(text);     // lone surrogates throw -> record marked "unrepresentable"
        h.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(h, id);
        h[4] = mode;
        h[5] = flags;                                // backslash_quote override, 0 = the call's profile
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], utf8.Length);
        s.Write(h); s.Write(utf8);
    }
}
```

Batch ids are local (0…n−1). The runner maps them back to content-hash ids.

**Output** is COPY text format: one row per line, fields separated by TAB, `\N` for NULL.
- Escapes are `\\ \b \f \n \r \t \v`. COPY never emits raw CR or LF inside a field.
- `parse` columns: `id, mode, ok(t|f|\N), sqlstate, cursorpos, internalpos, message, detail, hint, errsource, notices, stmts, tree, tree_error`. A nonzero `internalpos` is an oracle failure (section 2.6), never a recorded expectation.
- `trace` columns: `id, mode, ok, sqlstate, cursorpos, internalpos, message, trace` (section 1.6).
- `lex` columns: `id, mode, corehash, basehash`, or the full `core, base` dumps in `full` mode.
- `bench`: one row.
- stderr starts with `pgo-backend-pid <pid>` (section 1.4).

The reader splits on `\n` and then on `\t`, unescapes each field, and decodes as strict UTF-8.

### 3.4 Parallelism, retries, crash isolation

- Batches hold at most 5,000 records or 2 MB.
- Up to `J = min(16, cores/2)` `wsl.exe` processes run concurrently, each on its own psql session. They fan out only after `BeginRunAsync` has started the server once (section 3.1).
- **Throughput.** raw_parser parses tens of MB/s, so a full static corpus (~80k records) takes well under a minute wall-clock including lexer dumps.
- **Exit code 2 means the connection was lost during the query, possibly a backend crash.** A crash kills all in-flight sessions, because the postmaster reinitializes, and connections during the restart fail with "the database system is in recovery mode". Under concurrency, an exit 2 therefore says nothing about the batch itself. The crash protocol:
  1. After any exit 2, stop dispatching, let the in-flight shards finish, and wait for the server with `oracle.sh start` (which polls `pg_isready`, with a time limit).
  2. Re-run every failed batch serially (J = 1). A batch that fails again is bisected serially down to single records, waiting for readiness after every crash.
  3. A record is written as `=skip crash` only when it kills a fresh backend twice in isolation **and** server.log shows "terminated by signal" for that backend's PID (from the `pgo-backend-pid` line on stderr). The skip keeps the stderr text and the server.log excerpt.
  4. Skip counts are reported next to every statistic (section 7.1).
- **Exit code 3 (SQL error)** is reported as an infrastructure failure, for example a stale extension. So is a nonzero `internalpos`.
- **Exit code 4** (not built) stops the run. **Exit code 5** (cannot start or connect, detected before any SQL is sent) and every unmapped code (for example 1 or a `wsl.exe` code) are infrastructure failures: the runner retries after `oracle.sh start`, a bounded number of times, and then stops.
- **Stamp check.** `oracle.sh stamp` must show `pg=` equal to `vendor/postgresql/PG_COMMIT`, and the golden-file headers must name the same commit. A mismatch means a stale build (rebuild) or an unfinished bump of `PG_COMMIT` (re-record); `record` refuses to mix commits. Upstream movement of REL_19_STABLE is checked separately by `OracleRunner drift` (section 7.3).

**As built** (M0 step 6; `OracleClient`).
- The protocol is implemented as described. A record that crashes comes back as a row marked with the evidence (the backend's PID, psql's stderr and the postmaster's log line, fetched with `oracle.sh crashlog PID`); the recorder writes it as `=skip crash`. If the connection is lost twice in isolation but the log shows no terminated backend, the run fails: that is an infrastructure problem, not a skip.
- The evidence is printed by the run and is not written into the golden file, because it names process ids and times and the file must be the same on every recording.
- The exit codes are psql's own: 2 for a lost connection, 3 for a failed statement under `ON_ERROR_STOP`.
- PostgreSQL 19 words the log line "client backend (PID n) was terminated by signal 11: Segmentation fault"; `crashlog` matches on "(PID n) was terminated by signal".
- **Tested** with a host that plays the oracle (`CrashProtocolTests`: a poisoned record among 12,000, two in one batch, a loss for another reason, a loss without evidence, bounded retries), and on the real server: a backend was killed with SIGSEGV during a run over 60,000 records; the run reported one lost connection, ran the failed batches again and ended with the same answers as the committed files.
- No input of the corpus (170,551 records) crashes PostgreSQL 19.0.

### 3.5 Runner commands

Run it with `dotnet run --project tools/OracleRunner -- <command>`. The first group exists since M0 step 5; the second comes with M0 step 6 and later.

| Command | What it does |
|---|---|
| `oracle build [--variant oracle\|trace\|capture\|all] [--force]` | `build.sh`: build, initdb and self-test |
| `oracle start\|stop\|status [--variant v]` | `oracle.sh` |
| `oracle capture [suite…]` | `capture.sh`: runs PostgreSQL's suites on the capture build (section 1.5) |
| `parse [--mode m] [--lex] [--trace] [--tree] <sql>` | What the oracle says about one input: result, and on request the token dumps, the trace and the tree |
| `grammar import` | Imports the oracle build's artefacts into GrammarTools and checks them against each other (sections 6.1 and 6.2) |
| `grammar facts` | Prints the established facts from the committed data (section 6.0) |
| `grammar report [--out dir]` | Writes the analysis reports to `artifacts/grammar` (section 6.0) |
| `grammar validate` | Runs the coverage sentences on the oracle and the trace build and compares each with the grammar oracle (sections 6.2 and 6.3) |
| `grammar tune` | Finds with the oracle the rules each coverage sentence must avoid, and writes `coverage-bans.tsv` (section 6.3) |
| `grammar suites [--only lrstates\|keywords\|depth] [--offline]` | Generates the LR-state suite, the keyword matrix and the depth suite and checks them the same way (sections 6.4 and 6.6) |

| Command (since M0 step 6) | What it does |
|---|---|
| `extract [capture\|deparse\|static]` | Section 4: reads the capture (`oracle.sh capture-export`) and the static sources, records them and writes `capture/`, `deparse/` and `pg/` |
| `generate [coverage\|lrstates\|keywords\|depth\|actions\|mutants] [--seed n] [--count n]` | Section 6: records the suites into `generated/` and `fuzz/` |
| `vectors` | Records the test vectors of the normative documents (`vectors.pgo`, `lexer.pgo`) and compares each expectation with the oracle (plan, M0 step 6) |
| `trace` | One pass through the trace build: the trace data of the structural gates (section 1.6), the gate sets (`gates.tsv`, section 7.2) and the rules the corpus reduces; it compares every trace with the grammar oracle's |
| `record [--source folder]` | Asks the oracle again about the inputs of the committed files and rewrites them and the manifest, after the self-consistency checks (section 5.4) |
| `verify [--sample N] [--seed S] [--all]` | Records a sample again and fails on any difference from the committed files |
| `drift [--no-fetch]` | Compares gram.y, scan.l, parser.c, kwlist.h and psqlscan.l at `PG_COMMIT` with origin/REL_19_STABLE (section 7.3); also lists other files the designs cite |
| `report [--update-baseline]` | Section 7: the corpus statistics and the ratchet against `report-baseline.json` |
| `grammar milestones` | Derives every nonterminal's milestone from the seeds (section 7.2) |

| Command (later milestones) | What it does |
|---|---|
| `fuzz lexer`, `fuzz parser` `[--seed s] [--count n]` | Lexical fuzzing (M1); random walks and token mutants, the parser against PostgreSQL (M2; section 6.7) |
| `explain <id\|--sql text --mode m>` | Side by side: PG parse result + full lexer dumps + tree (format 2) vs the C# result vs the grammar-oracle trace around the error. Until then `parse --lex --trace --tree` shows PostgreSQL's side |
| `minimize <id>` | ddmin |
| `adopt <file>` | Records inputs on which the parser once differed, and neighbours of them, in `regressions.pgo` (section 6.7) |
| `bench` | `pgo_bench` vs the C# BenchmarkDotNet run on identical batches |

---

## 4. Corpus extraction with psql semantics

### 4.1 Sources

**The capture build is the corpus source** (plan, M0): everything psql, isolationtester, SPI or the server itself sends to `raw_parser` during installcheck is recorded exactly, with its mode, `backslash_quote` and client encoding (section 4.7). Static extraction covers only what installcheck does not run, and needs no psql fidelity: any split is a valid oracle input.

Static sources are read **as git blobs at the oracle's pinned commit** (`PG_COMMIT`, from `STAMP`, via `git cat-file --batch`). This keeps corpus and oracle in sync and avoids any working-tree CRLF issues.

| Source | Files | Unit |
|---|---|---|
| capture: installcheck of `src/test/regress`, `src/test/isolation`, `src/pl/plpgsql/src`, `contrib`, `src/test/modules` | live | every `raw_parser` call with its mode, `backslash_quote` and client encoding |
| capture: `pg_dump --schema-only` of the regression database, replayed with psql | live | as above |
| deparse output of the regression database (`deparse.tsv`) | live | one record per object |
| `contrib/*/*--*.sql` extension scripts | ~200 | whole script, with substitutions, **and** split statements |
| `src/backend/catalog/*.sql` | 3 | initdb's single-user split (section 4.6) |
| `src/tutorial/*.source` | — | simple splitter (section 4.2) |
| `src/test/mb/sql` (not in installcheck) | — | simple splitter, after converting each file from its encoding (named by the file) to UTF-8 |
| `doc/src/sgml/**/*.sgml` | 2695 programlistings | simple splitter after de-SGML |
| `doc/src/sgml/func/*.sgml` | ~1–2k examples | `SELECT <expr>` |

The psql scripts that installcheck runs (`src/test/regress/sql/*.sql` (241), `contrib/*/sql/*.sql` (214), `src/test/modules/*/sql/*.sql` (129), `src/pl/*/sql` and `src/pl/plpgsql/src/sql` (~66)) and the isolation specs (`*.spec`, 173) are not extracted statically for the corpus: the capture records what was really sent. They are the input of the M9 `SqlScript` gate (section 4.7a) and of the spec cross-check (section 4.3).

### 4.2 `PsqlScriptEmulator` (static, mirrors `mainloop.c` + `psqlscan.l` + `psqlscanslash.l`)

This is the specification of the product's psql-19 emulator (`src/Pg.Syntax/Scripting/`, `SqlScript.Split`; plan, Script API). It is gated against the capture in M9 (section 4.7a); M0 extraction does not depend on it. OracleRunner uses it for static psql scripts once it exists.

Every emitted string is a valid test input whatever psql would have done. **Extraction fidelity affects only coverage and the `SqlScript.Split` tests, never oracle correctness.**

**Simple splitter** (M0; for the docs and the tutorial): rules 1–4 below only. Lines that start with a meta-command are dropped, and there is no interpolation and no COPY data handling.

The rules below copy psql 19 exactly where that is possible statically.

**1. Line loop**
- Lines are split on `\n` only; `\r` stays part of the line, as with `fgets`.
- On line 1, a UTF-8 byte-order mark (`EF BB BF`) is stripped (`mainloop.c`; psql does this when its encoding is UTF8, which the emulator assumes).
- An empty line is skipped entirely, adding nothing to the buffer, unless the scanner is inside a quote or comment (`psql_scan_in_quote`). So `SELECT 1\n\n;\n` is sent as `SELECT 1\n;`.
- Before scanning a line, if the query buffer is non-empty, append `\n` and remember `added_nl_pos`.

**2. SQL scanning** reuses the product's psqlscan state machine:
- the same quote, comment and dollar-quote states as `scan.l`;
- `paren_depth`;
- `init_idents`, the first 8 unquoted identifiers outside parentheses;
- `begin_depth`, counted only when the first unquoted words outside parentheses form `CREATE [OR REPLACE] FUNCTION|PROCEDURE`. Inside such a statement `BEGIN` increments, `CASE` increments only when already ≥1, and `END` decrements if positive. Like everything `psqlscan_track_identifier` does, this happens **only at `paren_depth == 0`**: in `CREATE FUNCTION f() … BEGIN ATOMIC SELECT (x).end; END;` the `end` inside the parentheses is ignored.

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

**7. Meta-commands** start at an unquoted `\`. If nothing but the added newline was buffered, that newline is stripped. The name runs to whitespace or `\`. The rest of the line is consumed except after a `\\` separator, and `\!`, `\copy`, `\ef`, `\ev`, `\help` (`\h`), `\sf`, `\sv` and `\unrestrict` take the whole line.
- **Restricted mode:** `\restrict <key>` (pg_dump output starts with it) enters it, and `\unrestrict <key>` leaves it. In restricted mode every other meta-command fails, and the rest of its line is thrown away, as after any erroneous command.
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

The capture records what isolationtester really sends. This static reader is a cross-check: every block it extracts must appear among the captured top-level records.

These follow `specscanner.l` exactly.
- Outside blocks, `#` comments are skipped and `"…"` identifiers are honoured.
- A block starts at `{` (rule `"{"{space}*`) and ends at the **first** `}` (rule `{space}*"}"`). There is no nesting and no quote awareness.
- `space` is `[ \t\r\f]`, without `\n`. Only those characters are stripped directly after `{` and directly before `}`; newlines are kept. So `setup\n{\n  CREATE TABLE t (a int);\n}` is sent as `\n  CREATE TABLE t (a int);\n`.
- Each `setup`, `teardown` and `step` block becomes one record. It is sent as a single multi-statement string, as isolationtester does with `PQsendQuery`.

### 4.4 Doc programlistings

1. Decode `<![CDATA[…]]>` and entities: `&lt; &gt; &amp; &quot; &apos; &#N;`.
2. If the block contains `<userinput>`, keep only the `<userinput>` contents, joined by newlines.
3. Otherwise, if lines start with a psql prompt (`name=>`, `name=#`, `=>`, `=#`, `->`, `-#`), keep the text after the prompt and drop the output lines.
4. Strip tags: `<replaceable>x</replaceable>` becomes x, `<optional>` keeps its content, and `<co …/>` and `<lineannotation>…` are removed.
5. Keep the block only if its first word is in the FIRST set of gram.y's `stmt` (computed by GrammarTools), or is `(`, `WITH`, `VALUES`, `TABLE` or `EXPLAIN`.
6. Split with the simple splitter (section 4.2) and tag the records `doc`.

### 4.5 Function-doc examples

1. In `doc/src/sgml/func/*.sgml`, match `<literal>(?<e>…)</literal>\s*<returnvalue>` inside `<para>` elements that are not `role="func_signature"`.
2. Decode entities and strip inner tags.
3. Emit `SELECT <e>`, unless `e` already starts with SELECT, VALUES, WITH or TABLE.

### 4.6 Extension and catalog scripts

Do what `execute_extension_script` does:
1. Remove `^\\echo.*$` lines.
2. Substitute `@extschema@`→`public`, `@extschema:x@`→`public`, `@extowner@`→`postgres` and `MODULE_PATHNAME`→`$libdir/<ext>`.
3. Emit the **whole script as one record**, because the server parses it as one string, and also emit the split statements. They are cut at the whole-script record's `~stmts` spans, so no splitter is involved; if the script does not parse, the simple splitter cuts it. Whole-script records are counted separately from statements (section 7.1).

The capture already holds the scripts of the extensions that installcheck creates; the static extraction adds all other versions and upgrade scripts.

`src/backend/catalog/*.sql` is run by initdb through a single-user backend with `-j`: a query ends where a `;` is followed by an empty line (`postgres.c`, `InteractiveBackend`). The records are cut the same way.

### 4.7 Live capture (M0; the corpus source)

`capture.sh` produces `cap-<pid>-<start>.pgoc` files (section 2.5). The runner reads them, checks the `PGOC1` magic, drops a truncated last record, and converts them into `capture/<application_name>.pgo`. pg_regress sets `PGAPPNAME=pg_regress/<test>`, which gives per-test grouping; the dump replay runs as `pgo/pg_dump`. `deparse.tsv` becomes `deparse/regression.pgo`, one record per object.
- Each record keeps its mode and its effective `backslash_quote`: the captured value, except that `safe_encoding` under a client-only client encoding (SJIS, BIG5, GBK, UHC, GB18030) becomes `off`. That is the only effect of the client encoding on raw parsing (scan.l's `\'` check), so the oracle replays the record in a UTF8 session with this override (section 3.3).
- Records are deduplicated by id, keeping the first origin and whether it was top-level or nested. For the script gate, `record` also writes `<application_name>.seq`: the ordered top-level ids, duplicates included.

Uses:
- **(a)** The `toplevel` sequences per regress test are **ground truth for `SqlScript.Split`** (the M9 gate). The emulator's split of the static script must be an **ordered subsequence** of the captured top-level sequence, apart from records tagged `dynamic-var`/`cond`. Captured top-level queries without a static counterpart are psql's own (`\d*`, `\gdesc`, `\gexec` cells, `\lo_*`, `\sf` …, sent through `exec_simple_query` with the same application_name); they are skipped, and they must arrive between meta-commands. The gate reads the scripts at `PG_COMMIT`, so it runs where `refs/` exists (the oracle tier).
- **(b)** They are the only realistic corpus for `RAW_PARSE_TYPE_NAME` (via `parseTypeString`) and `RAW_PARSE_PLPGSQL_EXPR/ASSIGN1-3` (via `check_sql_expr` and SPI), which the parser makes public in M8.
- **(c)** They include `\gexec`- and `format()`-generated SQL.
- **(d)** The dump replay and the deparse output give canonical, deparsed spellings of almost every object type.

**As built** (M0 step 6; `extract`).
- **Files.** `pg_regress/<test>` goes to `capture/pg_regress/<test>.pgo`. The sessions of an isolation test (`isolation/<spec>/<session>`) go into one file, `capture/isolation/<spec>.pgo`, with the session name in front of the origin (`s1 top:5`). The pg_dump replay is `capture/pgo/pg_dump.pgo`. Everything else (pg_regress's own psql calls, the sessions that postgres_fdw and dblink open, whose names carry process ids, and backends without a name) goes to `capture/other/`.
- **One owner per input.** An input that several tests send is recorded once, in the first file in path order. Session order cannot decide this: pg_regress runs the tests of a group in parallel, so the order differs from run to run.
- **Neutral names.** The capture cluster's superuser is the OS user who recorded it, and file names in COPY and LOAD statements are paths of that machine's build. `capture.sh` writes both into `ENVIRONMENT`, and `extract` replaces them: the build's source directory becomes `/pg`, the rest of its base directory `/pgo`, and the user name, as a whole word, `postgres`. So the committed corpus does not depend on who recorded it. `extract` refuses a capture whose user name also occurs as a word in PostgreSQL's test scripts.
- **Sequences.** `.seq` files are written for the `pg_regress/<test>` applications only; that is what the script gate reads.
- **For M9.** Test names repeat across suites (several contrib modules have a test `init`), and the hook does not record the database. Such a test's sequence is the concatenation of its sessions. The ordered-subsequence check still holds for each script, but more weakly; recording the database name in the capture would separate them.
- **Stability.** Two captures of the same build differ in about a fifth of the files, because of process ids, OIDs and timing in the captured statements. The corpus is therefore recorded from one capture, and `record` afterwards re-records the committed inputs, not a new capture.
- **First corpus** (PostgreSQL 19.0): 1,247 session files with 128,583 calls give 68,614 distinct inputs in 525 files (68,425 accepted, 189 rejected); all six parse modes occur. Every call's text was valid UTF-8, and every `backslash_quote` was `safe_encoding` under a server-side client encoding, so no record needs an override.
- **Static sources** add 7,313 inputs in 524 files: extension scripts (also those of `src/test/modules` and `src/pl`), `src/backend/catalog/*.sql`, the tutorial, the multibyte tests (decoded from the encoding their name says; `euc_tw.sql` is left out, .NET has no decoder for it), and the program listings and function examples of the documentation. 432 of them are rejected, mostly psql output that follows a statement in a listing. `deparse/regression.pgo` has 673 objects.

---

## 5. Recorded expectations committed to the test project

### 5.1 Golden file format `.pgo` v1

**Location.** Files live in `tests/Pg.Syntax.Tests/Oracle/<corpus>/<relative-path>.pgo`, one file per source. Examples:
- `capture/pg_regress/select.pgo` (with `select.seq`, section 4.7), `capture/pg_regress/plpgsql.pgo`, `capture/pgo/pg_dump.pgo`
- `deparse/regression.pgo`
- `pg/contrib/hstore/hstore--1.4.sql.pgo`, `pg/doc/src/sgml/queries.sgml.pgo` (static sources)
- `generated/coverage.pgo`, `generated/lrstates.pgo`, `generated/keywords.pgo`, `generated/actions.pgo`, `generated/depth.pgo`
- `fuzz/mutants.pgo` (the fixed-seed token mutants, section 6.7)
- `regressions.pgo`, `vectors.pgo` (every OV/LV vector and grammar-spec test, plan M0 step 6), `lexer.pgo`

```
#pgo v1 source=capture:pg_regress/select
#pg REL_19_STABLE 5c839a2a08b9b87a349be97371fac6c5a2873b10 (19.0)
#oracle pg_parse_oracle 1.0 bison 3.8.2 flex 2.6.4
#profile backslash_quote=safe_encoding client_encoding=UTF8 lc_messages=C
@8f14e45fceea167a sql 10 top:118
SELECT 1 +
=err 42601 11 syntax error at end of input
~by pg
~lex 3f9a0c1d2e4b5a69 3f9a0c1d2e4b5a69
~src scanner_yyerror
@c9f0f895fb98ab91 sql 9 top:120
SELECT 1;
=ok
~by pg
~stmts SELECT|0|8
~lex 1b2c… 1b2c…
```

The header has no recording date, so re-recording an unchanged corpus is byte-identical.

**Record header** is `@<id> <mode>[/<bq>] <bytes> <origin>`.
- **id**: the first 16 hex characters of SHA-256 over `key-byte ‖ UTF-8 text`. The key byte is the RawParseMode (0–5) plus 16 × the `backslash_quote` override (0 = the file's `#profile`, 1 = off, 2 = on), so for records in the default profile it is just the mode byte.
- **mode**: one of `sql`, `type`, `expr`, `assign1`, `assign2`, `assign3`, followed by `/off` or `/on` when the record's effective `backslash_quote` differs from the `#profile` (section 4.7).
- **bytes**: the UTF-8 length of the text that follows. The text is length-prefixed and followed by one `\n`, so it may contain anything: CR, `@`, lines starting with `=`.
- For huge generated inputs `bytes` is `-` and the origin is a generator spec, for example `gen:depth(parens,9994)`. The test regenerates the text and checks the id.
- **origin**: `file:line` for static sources, `top:<n>` or `nested:<n>` (the n-th `raw_parser` call of that application) for the capture, and `gram.y:<line> r<rule> …` or a generator spec for generated records.

**Annotations**, in this order:
- `=ok`, `=err <sqlstate> <pos> <msg>` or `=skip <reason>`;
- `=detail`, `=hint`;
- `=notice <LEVEL> <sqlstate> <pos> <msg>`, repeated in order;
- `~by pg|lalr`: who produced the expectation. `record` writes only `pg` (real-oracle) records into committed files; `lalr` predictions exist only in screening and triage output under `artifacts/`. Gates and agreement statistics count only `pg` records.
- `~stmts`, `~lex <core16> <base16>`, `~src <function>[ r<rule>]`, and optionally `~tree <hash16>` (nodeToString without locations).
  - `~src` keeps only the function of `errsource` (for example `scanner_yyerror`, `insertSelectOptions`), plus the rule (table index, section 6.1) for errors raised in a gram.y action (`base_yyparse`), so a line shift in gram.y or scan.l does not rewrite the corpus. `record` writes the full `file:line function` to the uncommitted sidecar `artifacts/oracle/errsource/<corpus>/<relative-path>.tsv` for triage.

Text fields use the same escaping as the canonical dump: `\\ \n \r \t \xHH`.

**Long text fields.** A message, detail, hint or notice message longer than 256 UTF-8 bytes is written as `\L<bytes>:<sha16> <template>`: its byte length, the first 16 hex digits of the SHA-256 of its UTF-8 bytes, and its template (every `"…"` fragment replaced by `"%s"`, then cut to 256 bytes). `\L` cannot occur in an escaped field. The tests apply the same transform to the C# text. Without this, an unterminated 10 MB generated literal would put 10 MB into an `=err` line (`at or near "'aaaa…"`), defeating the generator spec.

**Manifest.** `record` writes `Oracle/manifest.tsv`: the stamp, and per file its SHA-256 and record count. `PgoCorpus` verifies it on load, so a hand-edited `.pgo` file fails the tests (`.pgo` files are written only by OracleRunner).

**Ordering.** Corpus files keep source (capture) order, so diffs read like the PG test file. Generated and fuzz files are sorted by id.

**Diffs.** A behaviour change in REL_19_STABLE shows up as changed `=` lines directly under the statement.

**`.gitattributes`:** `*.pgo -text diff linguist-generated=true`. `-text` is mandatory because records may contain CR.

**Committed** (plan, Verification 4): the `.pgo` files with `manifest.tsv` and the `.seq` files, `known-diffs.tsv`, `report-baseline.json`, `vendor/postgresql/`, and the GrammarTools data under `tests/Pg.Syntax.GrammarTools/Data/REL_19/`: `gram.tables.json.gz` (~0.4 MB), `gram.output.gz` (1.15 MB) and the trace data for the structural gates (section 1.6). Oracle builds, sidecars and triage stay in the gitignored `artifacts/`.

**Size** is about 12–15 MB for all static corpora, roughly 3 MB compressed in git. Lexer streams and long messages are stored as hashes (full dumps only in `lexer.pgo`), huge inputs as generator specs, and fuzz campaigns as seeds plus minimized findings. **Committed test data stays ≤ 50 MB.**

**As built** (M0 step 6; `PgoFile`, `PgoManifest`, `CorpusStore`). The format is as above, with these differences:
- **`~lex` has one hash** when the core and the base stream have the same dump, which is the usual case (`~lex 3f9a0c1d2e4b5a69`). It saves 17 bytes on most of 170,000 records.
- **`~tree` is not recorded.** Nothing can use it before a `PgNodeWriter` exists (section 6.9d); `record` can add it then.
- **`=skip crash`** carries no evidence; the run prints it (section 3.4).
- **`~src`** names the rule whenever an action was running when the error was raised, also where the error came through a helper or through `parser_yyerror` (`~src scanner_yyerror r1521`). The rule comes from the trace build, which every record passes.
- **Generator specs.** `gen:depth(rule,slot,depth)` is a nesting of the depth suite (section 6.6). `gen:concat(count*text,…)` is a concatenation of repeated texts, for the large vectors of the documents. A label can follow a spec (`gen:concat(…) # TV-056, OV-025`). The id proves that a rebuilt text is the recorded one.
- **Origins of vectors** name every vector that uses the input: `T-01-007, T-15-004`.
- **The manifest** also lists the `.seq` files, `capture/SUITES` and `fuzz/campaigns.json`. Next to it, and not in it, are the derived or hand-kept files `gates.tsv`, `corpus-rules.tsv`, `known-diffs.tsv` and `report-baseline.json`.
- **`.gitattributes`** marks every file the manifest pins as `-text`.
- **Size.** The corpus is 39 MB: the capture 18 MB, the generated suites 13 MB (the LR-state suite alone 11 MB), the mutants 5 MB, the static sources 3.3 MB, the rest 1 MB. With the GrammarTools data (3.4 MB, of which the trace data is 2.1 MB) the committed test data is 42.5 MB of the plan's 50 MB. A record costs about 150 bytes besides its text.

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
- **Invalid UTF-8** in a message, such as the lone lead byte PostgreSQL prints for L-09, appears as U+FFFD, one per byte (section 2.2). The C# dump renders it the same way.
- **Hash** is SHA-256 over the UTF-8 bytes, keeping the first 16 lowercase hex digits. The server computes it in SQL in `hash` mode.
- **Where full dumps are stored.** The main corpora keep only hashes. The curated `lexer.pgo` stores full dumps (`~core <bytes>\n<dump>\n~base <bytes>\n<dump>\n`). It covers all literal forms, operators, numeric junk, Unicode escapes and errors, and is generated plus mined from corpus tokens.
- **On a hash mismatch** the test prints the C# dump and the command to run: `OracleRunner explain <id>`.

### 5.3 Consumption in tests (no WSL, no `refs/`)

`PgoCorpus` loads the files, which are copied to the output with `<None Include="Oracle\**\*.pgo" CopyToOutputDirectory="PreserveNewest" />`, and verifies the ids and the manifest. `dotnet test` reads only committed files.

- **Theory granularity:** one theory row per `.pgo` file (~800 rows), each failing with an aggregated report. That keeps xunit discovery cheap.
- **`LexerOracleTests`:** compare `~lex` hashes, and full dumps for `lexer.pgo`.
- **`ParserOracleTests`:** compare `ok`, then the **first Error-severity diagnostic** as sqlstate, 1-based code-point position, message, detail and hint. Then compare the ordered `IsPostgresCompatible` NOTICE/WARNING list before it, then `~stmts` (spans + CommandTag mapping, report-only until M2).
- **`RoundTripTests`:** `ToFullString()` equals the text for every record.
- **`RecoveryTests`:** pairs `S_bad; S_ok` built from records with known outcomes. The `S_ok` subtree must equal the tree of `S_ok` parsed alone.
- **`StructuralTests`:** the projected reduction traces and stack heights against the committed trace data (section 6.9).
- **`GrammarOracleTests`:** seeded generated inputs compared with the in-process grammar oracle. These need no recordings, and records with uncertain action or lexer outcomes are skipped. They are a screening aid: a pass never counts toward a gate or the agreement statistics, and a disagreement is triaged against the real oracle.
- **Known differences:** `Oracle/known-diffs.tsv` (`id field since issue reason`). Listed mismatches are expected; a listed id that starts matching fails the test, so the list cannot rot. Milestone gates (M1–M8) require 100% on the gate set except listed entries, each with an issue; M9 empties the file (plan, exit rule).
- **Test aid** (plan, Verification 5): libpq's `reportErrorPosition` is ported, so whole `ERROR:`/`LINE n:`/caret blocks can be checked against the regress `expected/*.out` files. Those files live in `refs/`, so the check runs in the oracle tier (`OracleRunner verify --out`; decided by the user, 2026-11-05).

**As built** (M0 step 6). `PgoCorpus` reads the files from the repository (`tests/Pg.Syntax.Tests/Oracle`), like the vendored files, and does not copy them to the output: a thousand files, copied for Debug and again for Release, would triple the corpus on disk for nothing. It hands out a file only if it has the manifest's hash. The tests that exist in M0 check the corpus itself (`PgoCorpusTests`, `ReportBaselineTests`): the manifest lists exactly the files on disk, every file is byte for byte what the writer produces from its records, every id is the hash of its input, every generator spec rebuilds its input, every record has a gate set, and the trace data covers every accepted record. The comparing tests (`LexerOracleTests`, `ParserOracleTests` and the others above) come with the lexer and the parser.

**As built** (M1 and M2, 2026-12-23). Most of the comparing tests exist, some under other names:
- `LexerOracleTests` is as designed (M1).
- `ParserSpikeTests` is what `ParserOracleTests` was to be. It has one test per file and compares, on every record, the outcome, the first error (message, SQLSTATE, position, detail, hint), the notices before it and bison's steps. `SpikeRun` judges the whole corpus once, in parallel, for all tests that need it.
- `SyntaxTreeCorpusTests` takes the place of `RoundTripTests` and `StructuralTests`: `TreeValidator` checks that a tree has every character and every token in one place, and `TreeShape` compares its shape with bison's parse (section 6.9).
- `RecoveryTests` is as designed: it puts an accepted text behind every faulty text of the default mode that ends with nothing left open (and has at most 2,000 characters).
- `ParserModelTests` takes the place of `GrammarOracleTests`: random walks over bison's automaton, judged by the grammar oracle.
- Not built yet: the comparison with `~stmts`, and `verify --out`. The parser has had no known difference so far, so no test reads `known-diffs.tsv` but the one of its form.

### 5.4 Re-recording

- `record` rewrites the files and the manifest deterministically. It refuses to mix stamps: every file names `PG_COMMIT`.
- **Self-consistency checks.** Before writing, `record` fetches the full `pgo_lex` dumps of the batch and checks every result; a failure is an oracle bug, nothing is written, and the run fails:
  - for `syntax error at or near …` and `syntax error at end of input`, `cursorpos − 1` is the START of a base-stream token or of `$end`;
  - every `~stmts` span starts at a base-token start and ends at a token boundary or at the end of the text;
  - `internalpos` is 0;
  - where traces are recorded, the trace build's outcome equals the oracle's.

  These checks catch module bugs such as a wrong NUL-placement assumption in the token extents (section 2.4).
- `git diff tests/**/Oracle` is the review artefact for a bump of `PG_COMMIT`. A bump is one deliberate commit: rebuild, `record`, review the `.pgo` diff and the grammar-file diff, and update the affected docs (plan).

**As built** (M0 step 6; `Recorder`).
- Every record goes through the pristine build, both lexers and the trace build, so the last check runs on every record, not only on traced ones. For a sample of each run the server's own hashes of the dumps are compared with the hashes computed from the full dumps.
- The checks found one thing, in the first run: **a statement can have the location −1.** `~stmts` of the empty PL/pgSQL expression (mode `expr`, empty text) is `SELECT|-1|0`: bison gives an empty production the location −1, and `PLpgSQL_Expr` then consists of empty productions only. The check accepts −1 for a statement without tokens. The tree design must not assume that a statement's location is a token.
- `record` re-records the inputs of the committed files; `extract` and `generate` build inputs and record them in the same run. There is no intermediate file of unrecorded inputs.
- All 170,551 records were recorded again (`verify --all`) with identical results: the oracle is deterministic.

---

## 6. Grammar tools (test-only): generation, LALR grammar oracle, fuzzing

### 6.0 Scope (plan, Verification 2)

GrammarTools (`tests/Pg.Syntax.GrammarTools`) is test-only analysis and **never ground truth**: it selects, screens, generates and minimizes, and every committed expectation is recorded by the real oracle (`~by pg`, section 5.1). It reads gram.y plus the oracle build's report and tables (`OracleRunner grammar import`); the import stores everything the tests need under `Data/REL_19/`, so `dotnet test` needs no `refs/`.

It asserts the plan's Established facts from the oracle build: 6,574 states (2,948 consistent, 3,626 fetching a lookahead), 1,455 precedence resolutions (643 reduce, 631 shift, 181 %nonassoc explicit-error entries), 34 consistent states that perform an ε-reduction, 183 rules reduced in both consistent and lookahead states, 3,477 rules with `$accept`, 743 nonterminals (YYNNTS 744 with `$accept`), 94 check sites (89 `ereport(ERROR)` and five `parser_yyerror` checks), 499 keywords and YYMAXDEPTH 10000. `GrammarFacts` computes them, `OracleRunner grammar facts` prints them, and `GrammarFactsTests` asserts them (all hold on the oracle build of M0 step 5).

**Committed data** (`tests/Pg.Syntax.GrammarTools/Data/`, embedded in the assembly):
- `REL_19/gram.tables.json.gz` (0.2 MB): the tables of `gram.c`, the token enum of `gram.h`, the keywords, and what the gram.y reader found: the right-hand sides, `%prec`, the action text with its flags and calls, the helper functions and the check sites. Its stamp is the part of the build's `BUILDINFO` the tables depend on: `pg=<commit> bison=3.8.2 flex=2.6.4`.
- `REL_19/gram.output.gz` (1.1 MB): bison's report, from which `Automaton` reads the states.
- `REL_19/coverage-bans.tsv` and `REL_19/coverage-manual.tsv` (section 6.3).
- `pure-helpers.txt`: the reviewed whitelist of section 6.1.

**Reports** (`OracleRunner grammar report` writes them to the gitignored `artifacts/grammar`; they are derived from the committed data):

| File | Content |
|---|---|
| `facts.txt` | The established facts |
| `check-sites.tsv` | Every `ereport`, `parser_yyerror` and `elog(ERROR)` of gram.y with its message, SQLSTATE and position argument, and the rules that reach it |
| `trigger-policies.tsv` | Per rule with a check, a warning or an empty right-hand side: the states that reduce it, and whether the lookahead has been read there (`LastShifted`, `Lookahead`, or `depends-on-context`); one row per (production × helper call) |
| `context-dependent-reductions.tsv` | For each reduction whose lookahead depends on the context: the call sites, that is the rule reduced just before and its trigger |
| `epsilon-states.tsv` | The 34 consistent states that reduce an empty rule |
| `rules-in-both-kinds-of-state.tsv` | The 183 rules reduced in consistent and in lookahead states |
| `explicit-errors.tsv` | The 181 `%nonassoc` error entries, each with the rules with a check that default reductions reach from its state ("above" it) |
| `multi-reduce-states.tsv` | The states that can reduce several rules of which one has a check, with bison's default |
| `conflict-states.tsv` | The states with precedence resolutions: which tokens shift, reduce or are errors |
| `ll1-conflicts.tsv` | Per nonterminal and set of alternatives, the tokens on which they are all predicted, keywords summarized per category |

`OracleRunner grammar validate` and `grammar suites` write the generated inputs there too (`coverage.tsv`, `lrstates.tsv`, `keywords.tsv`, `depth.tsv`).

**Not built in M0 step 5** (they need what step 6 records): token mutants (section 6.7; their seeds are the corpus), the action-timing suite (section 6.5) and the milestone gate sets (section 7.2; they also need a nonterminal-to-milestone map, which nobody has written yet).

It produces:
- LL(1) conflicts with keyword categories expanded, and the contexts of conflict states;
- the explicit-error table with the check-bearing productions above each entry;
- the consistent-state trigger policies, including the per-call-site rules (`docs/design/syntax-tree.md`);
- recursive cycles and YYMAXDEPTH boundary sentences (section 6.6);
- one minimal sentence per production (section 6.3);
- the LR-state error suite over the 3,626 fetching states and the keyword × name-position matrix (section 6.4);
- token mutants (section 6.7);
- the milestone gate sets (section 7.2).

### 6.1 gram.y reader

**Scope.** It handles the prologue, the declarations (`%token <t>`, `%type`, `%left/%right/%nonassoc`, `%union`, `%pure-parser`, `%expect`, `%name-prefix`, `%locations`, `%parse-param`, `%lex-param`), the rules and the epilogue. It reads the `gram.y` the oracle was built from (copied to the artefacts), and `grammar import` stores its per-rule metadata with the tables.

**Actions** `{…}` are captured with balanced braces, skipping C strings, character literals and comments. `/*EMPTY*/` marks an empty alternative.

**Numbering.** One convention everywhere (GrammarTools, origins, traces, triage): the **yacc.c table index**. Index 0 is padding, index 1 is `$accept: parse_toplevel $end`, and the rules follow in source order, so the arrays have 3478 entries and there are 3476 real rules. gram.output and bison's YYDEBUG trace print report numbers, which are the table index − 1 (`0 $accept`, `1 parse_toplevel: stmtmulti`); `grammar import` and the trace module (section 1.6) add 1. There are no mid-rule actions.

**Cross-check.** The reader must reproduce `yyr1`, `yyr2` and `yyrline` from the imported tables exactly (indices 1–3477), plus the 3477 rules and 744 nonterminals. For example, `yyr1[2]`/`yyrline[2]` is `parse_toplevel` at gram.y:924, which gram.output prints as rule 1. A failure means the reader is wrong.
- `yyrline` is the line of the alternative's first token of any kind: a symbol, `%prec` or the action. An alternative without any token has the line of the `:` or `|` before it (found in M0 step 5: `stmt`'s empty alternative has its action on the next line).
- The import also reads the states from `gram.output` and checks them against the tables: every state must react to every terminal and nonterminal as `yacc.c` would with the tables (`Automaton.VerifyAgainstTables`). The report was made with `--report=state,solved`, so it lists kernel items only.

**Per-rule metadata:**
- `%prec`;
- action text;
- `ErrorFlags`: the action contains `ereport(ERROR`, `parser_yyerror`, or calls any function that is **not on a reviewed whitelist of pure helpers** (`makeNode`, `lappend`, `list_make*`, `makeString`, …). Raising helpers such as `check_qualified_name`, `check_func_name`, `check_indirection`, `makeColumnRef`, `makeRangeVarFrom*`, `insertSelectOptions`, `SplitColQualList`, `processCASbits`, `mergeTableFuncParameters`, `makeOrderedSetArgs`, `parsePartitionStrategy` and `preprocess_pub*` are therefore flagged. A blacklist would make the grammar oracle wrongly "certain" as soon as one raising helper is missing. The whitelist is re-validated on every import: a function new to gram.y fails the import until it is reviewed;
- `WarnFlags`;
- **action hints**: literals compared with `$n` (`strcmp($2, "permissive")`, `pg_strcasecmp`) and numeric tests on `$n` (`if ($2 < 1)`). Not extracted in M0 step 5: the coverage sentences get by without them (section 6.3), and the action-timing suite starts from the recorded spec tests (section 6.5).

**As built** (M0 step 5):
- The whitelist is `Data/pure-helpers.txt`, 65 names reviewed against the pinned commit. Error reporting itself (`ereport`, `elog`, `errcode`, `errmsg`, `errdetail`, `errhint`, `parser_errposition`, `parser_yyerror`) is not on it: the flags and the check sites account for those calls.
- gram.y's own 42 helper functions are classified by their bodies, transitively: a helper raises if it contains `ereport(ERROR`, `elog(ERROR` or `parser_yyerror`, or calls a helper that does.
- 86 rules can raise. The check sites number 100: 89 `ereport(ERROR)`, 4 `ereport(WARNING)`, 6 `parser_yyerror` calls (five checks and `base_yyerror`) and one `elog(ERROR)`.
- On the real oracle no unflagged rule ever raised: in 70,948 generated inputs (sections 6.3 and 6.4), every action error came from a rule with these flags.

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

**When it is exact.** It claims certainty only when no flagged action rule is reduced before the decision point and the lexer reports no error. Even then it only screens: every committed expectation comes from the real oracle (section 6.0). It runs over PG's base tokens (from `pgo_lex` dumps) wherever they are available, because over the C# lexer and filter it would share their bugs.

**Validation.** On the whole recorded corpus it must agree 100% with the real oracle wherever it claims certainty, and its reduction sequences must equal the trace build's (section 1.6) on every traced record. Both checks run on every import.

**As built** (M0 step 5). `LalrSimulator` is the port; it writes the same canonical trace as the trace build (section 1.6), so the comparison is string equality. `GrammarValidation` (OracleRunner) compares, per input: PostgreSQL's base tokens with the generator's; the pristine oracle's outcome with the trace build's; the two traces, completely if bison ran to its end and up to the raising rule if an action raised; and for a syntax error or an exhausted stack the message and the cursor position the simulator predicts. A rule whose action raised must carry the flags of section 6.1. The corpus does not exist before step 6, so the validation ran on the generated inputs:

| Inputs | Count | Result |
|---|---|---|
| Coverage sentences (section 6.3) | 3,476 | all agree |
| LR-state suite (section 6.4) | 60,985 | all agree; 54,225 syntax errors predicted with message and position |
| Keyword matrix (section 6.4) | 6,487 | all agree |
| Depth suite (section 6.6) | 1,356 | 664 cycles confirmed to the token; 112 stopped by a check first |

The validation on the recorded corpus follows with step 6, when `record` has run.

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
7. **Recording.** Every sentence goes through the real oracle. The origin is `gram.y:<line> r<rule> <lhs>: <rhs>`, with the rule's table index (section 6.1).
8. **Random sentences** use a depth cap D=8. Below D, alternatives are chosen weighted towards uncovered rules; at depth ≥ D the minLen alternative is always taken, which guarantees termination. There is also a 200-token cap.
9. **Coverage metric.** Rules reduced by the accepted corpus (measured by the grammar oracle on PG's base tokens), and also LR states and (state, token) table entries visited.

**As built** (M0 step 5; `CoverageGenerator`, `MinimalYields`). Steps 1 to 7 are implemented; random sentences (step 8) and the corpus metric (step 9) come with step 6. What the real oracle changed:
- **The lookahead filter is part of the expansion.** `MinimalYields.Expand` writes a sentential form left to right. After an `_LA` token the next terminal must be one of its followers, and after the plain keyword it must not be; for that, the shortest yield *with a given first terminal* is tabulated for every nonterminal. So `with_clause: WITH_LA cte_list` gets `WITH ORDINALITY AS ( SELECT ) DELETE FROM x1`. An `_LA` token weighs slightly more than other terminals, so that the shortest yield avoids it where it can.
- **Contexts.** If the cheapest context fails, the generator varies the parent occurrence on the two innermost levels (up to six each). 70 rules need that.
- **Checks.** The grammar oracle runs no actions, so a shortest sentence can violate a check before its rule is reduced (`CREATE ROLE CURRENT_ROLE`). The trace build names the rule whose action raised. `OracleRunner grammar tune` then bans that rule from the sentence if its nonterminal has another alternative, and otherwise the rules that built its parts, and repeats until PostgreSQL reduces every rule (four rounds). The result is `Data/REL_19/coverage-bans.tsv` (32 rules, for example "avoid `RoleSpec: CURRENT_ROLE`"); with it the generation is deterministic and needs no oracle.
- **Hand-written sentences** (`Data/REL_19/coverage-manual.tsv`, the design's manual overrides): three rules whose check needs a particular spelling, namely `PARTITION BY list (…)` and the string path of `JSON_TABLE`.
- **Two kinds of rule have no accepted sentence at all.** `opt_with: WITH_LA` is reduced only on the way to a syntax error, because nothing that may follow `opt_with` starts with TIME or ORDINALITY; its sentence is `CREATE ROLE x1 WITH TIME` (an error-path sentence). `stmt: CreateAssertionStmt` is never reduced by PostgreSQL, because the action below it always raises "CREATE ASSERTION is not yet implemented"; it is listed as unreachable, and the validation checks that it stays so.
- **Result:** 3,476 sentences for 3,476 rules. On the real oracle 3,405 are accepted, 70 are stopped by a check in or after their rule, and one is the error-path sentence; PostgreSQL reduces the rule of every sentence but the unreachable one.

### 6.4 LR-state error suite (systematic error positions)

Only the **3626 fetching states** read a lookahead; the 2948 consistent states (`yypact == YYPACT_NINF`) never fetch a token, so they cannot be "the state when the next token is fetched". The suite's denominator is therefore 3626. For each fetching state s:
1. Build an access string: BFS over shift and goto edges recovered from the tables, with nonterminals replaced by minYield, then verified by simulation that the parser is in state s when the next token is fetched.
2. Group the terminals by their action in s (`yytable`/`yydefact`: each shift target, each reduction, the default reduction, the explicit error) and append representatives of every group:
   - keywords from every keyword category (unreserved, col_name, type_func_name, reserved) × label kind (`BARE_LABEL`, `AS_LABEL`), where the group has them;
   - IDENT, ICONST, SCONST, `(`, `)`, `,`, `;`, Op, end of input;
   - the five filter-trigger keywords (NOT, NULLS, WITH, WITHOUT, FORMAT), each with and without its trigger follower.
3. **Expected result:** recorded by the real oracle, like every committed record. In 1238 of the 3626 fetching states bison performs a default reduction before it detects an error, which may run an action check. The grammar oracle's prediction (`syntax error at or near "<t>"` at t's position, or `at end of input`) is only a screening aid and a cross-check.
4. **Size.** Some 50–100k short inputs go into `generated/lrstates.pgo` (an estimate; a representative that adds no new (state, action group, category, label kind) combination is dropped, and the size counts toward the 50 MB cap). They exercise every error-detection point of the grammar.

**As built** (M0 step 5; `LrStateSuite`). The grouping of step 2 had to change, and the estimate of step 4 only holds with the change:
- Taken literally, with every shift target as its own group and every token as its own kind, the suite has **610,380 inputs** (21 MB of text): a keyword that is shifted has a target state of its own, so a state that expects a name has 499 groups.
- So **all shifts of a state count as one action**; the reductions (by rule), the error and the `%nonassoc` error stay apart. The kinds of token, per state: IDENT, ICONST, SCONST, `(`, `)`, `,`, `;`, Op and the end of input each by itself; the five filter keywords and their `_LA` forms each by itself where the state does not simply reject them; keywords by category where the state treats keywords differently, and by label kind too where it tells bare labels apart; all other tokens as one kind.
- The access string is the cheapest path over shifts and gotos (Dijkstra), written with `MinimalYields.Expand`. An input is kept if the grammar oracle, run on the tokens the text really lexes to, consults a (state, action, kind) combination that no earlier input reached.
- **Result: 60,985 inputs, 2.1 MB of text, for 75,597 combinations.** 207 more are impossible because of the lookahead filter (after WITH, the token TIME never arrives: the text lexes to WITH_LA). 1,795 are not reached: bison enters those states only after reductions on particular lookaheads, so the token cannot arrive there in the cheapest context.
- On the real oracle: 5,639 inputs are accepted, 54,225 end in a syntax error and 1,121 are stopped by a check first. The grammar oracle agrees on all of them.

**Keyword × name-position matrix.** Every kwlist keyword (499) × every name nonterminal (ColId, type_function_name, NonReservedWord, ColLabel, BareColLabel, attr_name, …), each in the minimal context sentence of that position (section 6.3): about 8k inputs in `generated/keywords.pgo`, recorded with the real oracle. A predicate that wrongly accepts, say, a type_func_name keyword such as LEFT as a ColId fails here, while the LR-state suite's representatives can miss it.

**As built** (M0 step 5; `KeywordMatrix`): the five name nonterminals ColId, type_function_name, NonReservedWord, ColLabel and BareColLabel, each in its three cheapest contexts (BareColLabel has one), give 13 positions and **6,487 inputs**. On the real oracle 5,538 are accepted and 948 are syntax errors; the grammar oracle agrees on all.

### 6.5 Action-timing suite

For every check site (the 89 errors, the five `parser_yyerror` checks and the 4 warnings), generate violating sentences using the action hints. Then append each junk follower (IDENT, ICONST, `)`, `;`, EOF). Every sentence is recorded by the real oracle (`generated/actions.pgo`).

**Changed in M0 step 5** (Claude's proposal, see `docs/planning/decisions.md`): the violating sentences come from the recorded spec tests instead of action hints. The grammar spec's tests violate each check on purpose, and once step 6 has recorded them, `~src` says which site each one hit. The suite is then every such input with each junk follower appended, and a check site that no recorded input hits shows as a gap. This needs the recordings, so it is built in step 6.

PG runs the check during a (default) reduction before it notices the junk. For example, `SELECT 1 FETCH FIRST ROW WITH TIES x` reports the WITH TIES error at 26, not a syntax error at `x`. The C# parser must order its checks the same way.

**As built** (M0 step 6; `generate actions`). 1,431 recorded inputs reach a check or a warning. The suite holds all of them from the documents and the natural corpus and the three shortest of the generated suites per site, each alone and with ` x1`, ` 1`, ` )` and ` ;` appended: 1,512 records.
- An error's site is the gram.y line of its `errsource`. A check that calls `parser_yyerror` reports from scan.l; its site is then found through the rule that was running and the message. `makeColumnRef` and `check_indirection` raise the same message from the same rules, so an input cannot be attributed to one of them; both are reached (`a.*.b` and `a[1].*.b`).
- Ten sites were reached by no recorded input. `action-seeds.tsv` (GrammarTools data, hand-written) holds an input for each of them.
- **One of the 94 check sites cannot be reached**: gram.y:19785 in `processCASbits`, the second "constraints cannot be marked DEFERRABLE". It needs a caller that passes `deferrable` but not `initdeferred`, and every caller passes both or neither; without `deferrable` the check above it has already raised. The seeds file records this, and the tool fails if an input ever reaches the site.
- So the suite reaches 97 of the 98 sites (89 errors, 5 `parser_yyerror` checks, 4 warnings), and the 98th is dead code.

### 6.6 Depth suite

For every self-embedding path found by the reader (paren expressions, NOT, unary operators, function arguments, subqueries, CASE, arrays, nested JOIN parentheses, …), find PG's maximum accepted N by binary search with the grammar oracle. Then record N and N+1 with the real oracle as `gen:depth(...)` specs.

The expected message is `memory exhausted at or near "<tok>"` with 42601 at the exact token. The C# stack-depth accounting is checked on ordinary inputs as well, against the trace build's stack heights (section 6.9c), so a miscount shows up without deep inputs.

**As built** (M0 step 5; `DepthSuite`). A cycle is a rule with one of its right-hand nonterminals from which the rule's own nonterminal can be derived again; one level adds the symbols before and after it. There is one cycle per (rule, recursive slot), 846 in all.
- Two shallow probes (depths 8 and 16) tell whether a level grows the stack. If not, the cycle is unbounded and is tried at 12,000 levels; otherwise a binary search finds the deepest accepted nesting.
- **580 cycles exhaust the stack, 196 never do** (left-recursive lists and operator chains), and 70 cannot be nested: the grammar does not accept eight levels of them, as with `%nonassoc` operators.
- The plan's maxima are reproduced: parentheses 9,993, NOT and unary minus 9,995, array brackets 9,993, function calls 4,996, scalar subqueries 3,329, and CASE in its result 1,998 levels inside the outermost CASE, which makes 1,999.
- On the real oracle, 664 cycles are confirmed: accepted at the limit and, where bounded, `memory exhausted` at the predicted token one level deeper. The other 112 are stopped by a check before the depth matters, for example `x1 [ ( … ) ]` in a relation name. `check_qualified_name` reports that as "syntax error at or near", like bison, so the message alone does not tell; for these cycles the same nesting at depth 8 goes through the trace build, which names the rule whose action raised.
- The inputs are large (100 MB as text for all cycles), so the oracle check compares outcomes without traces, and step 6 records them as generator specs.

### 6.7 Mutation fuzzing

**Seeds** are the accepted corpus records and the coverage sentences. Mutants are built from the C# token spans, or from PG's dumps before M1.

**Operators:**
- delete, duplicate or swap adjacent tokens;
- replace or insert a token from the vocabulary (all 499 keywords, punctuation, literal forms, operators, `U&''`, `$1`, `E''` escapes);
- truncate at token i;
- splice token ranges between statements;
- paren imbalance;
- insert a long identifier (≥64 bytes) to probe NOTICE ordering.

**Text realization.** Original inter-token text is kept. Inserted tokens get single spaces. The mutant is re-lexed, because its text defines its meaning.

**Lexical fuzzing** (plan, Verification 5): random characters and `_`/`$`/digit-heavy lexical fragments, run in-process against the literal scan.l reference model of `docs/design/lexer.md`, and in batches against `pgo_lex`. U+0000 and lone surrogates cannot reach the oracle (section 2.6); they are checked against the specified C# behaviour.

**Workflow:**
1. Run with a fixed seed and dedupe by id.
2. **Screen in-process:** C# parser vs grammar oracle, plus C# lexer vs the canonical rules. Screening only orders the work: the grammar oracle sees the tokens of the C# lexer and filter, so a C# lexer or filter bug can make both sides agree.
3. Send all disagreements, all uncertain results and a 2% random sample to `pgo_parse`, and **every** mutant to `pgo_lex` (hash mode at least), which catches lexer and filter bugs the screen shares.
4. **Novelty filter:** keep mutants that hit a new (LR state, token class) pair or new C# code coverage.
5. **Statistics** count only mutants validated by the real oracle (`~by pg`); a mutant that merely agrees with the grammar oracle counts for nothing.
6. Committed: every minimized disagreement ever found (`regressions.pgo`), the fixed-seed token mutants that form the mutant gate set (`fuzz/mutants.pgo`, about 20k, all recorded by the real oracle), and the seeds of the larger campaigns (`fuzz/campaigns.json`: generator version, RNG seed, count). Larger campaigns are regenerated from their seeds (plan: fuzz corpora as seeds plus minimized findings; the user confirmed this split on 2026-11-05).

**As built** (M0 step 6; `generate mutants`, `TokenMutator`). The mutant gate set exists: 20,000 mutants in `fuzz/mutants.pgo`, of which PostgreSQL accepts 3,708.
- Seeds are the accepted inputs of the natural corpus and the coverage sentences of at most 300 characters (72,407). The token ranges come from PostgreSQL's core lexer.
- Nine operators, chosen with equal probability: delete, duplicate, swap with the next token, replace, insert, truncate, splice a run of up to eight tokens from another seed, insert an unbalanced parenthesis, insert a 64-byte identifier. The vocabulary is the 499 keywords, the punctuation and operators, and every form of literal.
- The random numbers are SplitMix64 with seed 19, implemented in the tool, so the same mutants come out on every runtime. `fuzz/campaigns.json` names the campaign.
- Lexical fuzzing came with M1 ("M1 findings").

**As built** (M2, 2026-12-23; `fuzz parser`, `adopt`).
- **Inputs**: one half random walks over bison's automaton (`RandomWalks`): from a random state, reached by its cheapest path, on with tokens the automaton can use, mostly until one that does not fit. Some names, numbers and strings are those the actions of gram.y look at, and one text in twenty ends in a token the lexer refuses, which shows whether bison had read that far. One input in two hundred is a walk nested in SQL function bodies so deep that bison's stack runs out inside it. The other half are token mutants of the seeds above, with one to three changes each. The report names a version for the mix, the walks and the mutants; with the seed they repeat a campaign.
- **Every input goes to PostgreSQL**, 20,000 a second, so steps 2 and 3 of the workflow (screening, a sample) are not needed. Compared are the notices and the first error with its SQLSTATE, position, message, detail and hint.
- The campaign of record: seed 20261224, 10,000,000 inputs, 866,006 of them accepted by PostgreSQL and 44,680 ending in "memory exhausted", no difference. An earlier one of the same size (seed 20261223), before the walks at the stack limit were added, had no difference either. The walks had been compared with the grammar oracle before, in `ParserModelTests`, which every test run does; that is where the first differences were found.
- `fuzz parser --inputs <file>` compares inputs written by hand or by a script: per line a RawParseMode, a tab and the text, with the escapes of the canonical dumps. Systematic lists of this kind, 100 million inputs in all, found two mistakes that the random campaigns had missed.
- **`regressions.pgo`** holds the minimized findings with neighbouring cases that were already right: 221 inputs, 174 of them at the stack limit and named by a spec. `adopt` reads them from a file (label, mode, stack height at which the statement begins or 0, text with the escapes of the canonical dumps) and keeps what is there.
- Not built: the novelty filter (step 4), `minimize` and `explain`. The differences found so far were a few tokens long as they came.

### 6.8 Minimization

Token-level ddmin. For grammar-level mismatches the predicate is "C# outcome ≠ grammar-oracle outcome **and the grammar oracle is certain**", in-process; a candidate on which it is uncertain counts as not reproducing, so the minimization cannot drift into inputs the screen cannot judge. For lexer, action and notice mismatches it is the real oracle, with candidate sets batched per ddmin round. Every result is confirmed with the real oracle before `adopt`.

### 6.9 Structural checks beyond accept/reject

Accept/reject alone does not catch wrong tree shapes.

- **(a)** `~stmts`: statement spans and CommandTags, from M2 onwards.
- **(b) Projected reduction traces with token spans.** In a `PGSYNTAX_TRACE` test build, the C# parser emits, for every rule of the structural rule set (operators, set operations, joins and clauses: `a_expr: a_expr '+' a_expr`, `IS NULL`, unary rules, set-operation, join and clause rules, …), the rule's table index **with its token span** (first and last base-token index) when it builds the node. The trace build's committed trace (section 1.6), projected onto the same rule set, must be identical. Both are post-order, and the spans make the shape explicit. Without them, the check would miss associativity errors: for `SELECT a - b - c`, PostgreSQL reduces `a_expr: a_expr '-' a_expr` twice, and a parser that wrongly builds `a - (b - c)` emits the same two rule numbers. With spans, the right tree gives `R r 1 3`, `R r 1 5` and the wrong one `R r 3 5`, `R r 1 5`.
- **(c) LR stack heights.** The C# stack-depth accounting (`LrPush`/`LrMark`/`LrReduce`) reports, per shifted token, the height after the shift and the peak since the previous shift. Both must equal the `(h, p)` pairs of the trace build's `S` lines on every traced record (plan: "stack-height diffs against a YYDEBUG oracle build").
- **(d) Later and optional:** a C# `PgNodeWriter` reproducing `nodeToString` for raw trees, compared with the `~tree` hashes.

**As built** (M2, 2026-12-23; `TreeShape`, `BisonModel`).
- (a) is not built yet: the trees have the statements, but nothing compares them with `~stmts`.
- (b) works the other way round, and there is no `PGSYNTAX_TRACE` build. `tree-shape.txt` says which node stands for which nonterminal. Every reduction of such a nonterminal has a node over the same tokens, and every node covers what bison reduced to a nonterminal it stands for. This holds for all rules that have nodes, not only for the structural set; statements without nodes of their own are left out. The reductions are the grammar oracle's, whose trace equals the trace build's on every stored record. It is checked on every record of the corpus and on every random walk.
- (c) compares more than the heights at the shifts: every shift and every push of an empty rule in order, with the height after it and whether bison had read the next token, and for an action's error whether bison had read on (`docs/design/syntax-tree.md`, "M2 spike findings").

---

## 7. Statistics, reporting, triage

### 7.1 Metrics

The metrics are computed per source, per milestone area and per stratum, by `OracleRunner report`. The report runs the C# parser in-process over all `.pgo` files and writes `artifacts/oracle/report/{summary.md,summary.json}`, and appends to `trend.csv`.

- **Strata.** Natural (corpus records), generated (coverage, LR-state, keyword-matrix, action-timing and depth suites) and fuzz (mutants) are reported separately; whole-script records (extension scripts) form their own line, apart from the statements split out of them. There is no overall percentage across strata: the tens of thousands of LR-state inputs and fuzz mutants would swamp the ~171 natural rejections.
- **Denominators are explicit.** Every rate is published with its counts: records, `=skip` records (crashes, section 3.4), invalid records (`ok IS NULL`) and known-diff records. Only `~by pg` records count.
- **Accept/reject confusion matrix:** both accept; both reject; C# over-accepts (PG rejects); C# false-rejects (PG accepts).
- **For both-reject records:** exact first-diagnostic match, and separately sqlstate, message, message template (quoted fragments replaced by `%s`), position (exact plus a histogram of Δpos), detail and hint.
- **Other agreement rates:** notices (ordered list); lexer core and base hashes; stmts spans and tags; `~tree` hashes when present.
- **Coverage:** gram.y rules hit by the accepted corpus (out of 3476), LR states and table entries visited, LR-state error suite pass rate (out of the 3626 fetching states), and coverlet line/branch coverage of `Parsing/`.
- **Performance:** C# MB/s and allocations per statement against `pgo_bench` MB/s on the same batches.

### 7.2 Areas and gate sets

**Gate sets** follow the plan's exit rule. GrammarTools assigns each record, probe or sentence to the earliest milestone whose nonterminals cover both its oracle trace up to the first error (the trace build's reductions, or the grammar oracle's simulation over PG's base tokens where no trace is recorded) and every rule bison had begun by then, anywhere on its stack (user, 2026-12-22; before that only the items of its error state). Milestones M1–M8 require 100% on their gate set, except `known-diffs.tsv` entries, each with an issue; M9 empties the file. Before M9, the other records ratchet against `report-baseline.json` (section 7.3).

**Areas** are for reporting. A mismatch is attributed to the statement that contains PG's error position (via the `~stmts` spans, or the C# parser's statement boundaries for rejected records), not to the first statement of the record, so a failure deep inside an extension script or a `\;` chain lands where it occurs. The area is that statement's CommandTag (accepted) or leading keywords (rejected), mapped to the plan's milestones: SELECT/WITH/VALUES/TABLE → M2 and M3, INSERT/UPDATE/DELETE/MERGE → M4, CREATE/ALTER TABLE → M5, and so on.

**As built** (M0 step 6; `MilestoneMap`, `trace`).
- **The map** from nonterminals to milestones did not exist. On 2026-12-03 the user decided that Claude drafts it for review. `milestone-seeds.tsv` (GrammarTools data) names every statement of `stmt` and the parts of SELECT that the plan gives to M3 (WITH, grouping sets, the WINDOW clause, locking, INTO, JSON_TABLE, XMLTABLE); every other nonterminal belongs to the earliest milestone that reaches it from a seed. `milestones.tsv` is the derived table of all 743. **The user approved the map on 2026-12-04.**
- **A record's gate set** is the highest milestone among the nonterminals of the rules its trace reduces before the first error, of the rule whose action raised, and of the rules bison had begun by then anywhere on its stack (`RulesInProgress`: the kernel items of the top state, and below it, in the state where each such rule began, the kernel items that wait for a nonterminal which can begin with it; and between the two the rules whose first symbol is still being parsed, by the chain that needs the earliest milestone; applied on 2026-12-23). **Reductions over no tokens do not count**: every SELECT reduces the empty `into_clause` and `window_clause`, which would put every SELECT into M3. This reading of the plan's exit rule is Claude's proposal; the approval of the map did not name it.
- The traces are bison's own, from the trace build. The 1,373 records that are only named by a spec are replayed by the grammar oracle over PostgreSQL's tokens, with the trace build's last line for the end.
- `gates.tsv` holds one digit per record. The sets: M2 57,743, M3 2,563, M4 20,803, M5 22,977, M6 18,923, M7 31,972, M8 25,563 (180,544 records; 2026-12-23). M1, the lexer, is gated on the token streams of all records.

### 7.3 Triage workflow

1. **Failing test output.** `dotnet test` fails with an aggregated list showing id, origin, an input excerpt, PG's expectation and the C# result.
2. **Clustering.** `OracleRunner report --triage` clusters mismatches by `(kind, PG error function (~src), PG msg-template, C# msg-template, sign(Δpos), LALR error-state kernel nonterminal)`. The kernel items come from `gram.output`. Every bison syntax error, every `parser_yyerror`, every lexer `yyerror` and `memory exhausted` share the errsource `scanner_yyerror`, so syntax errors cluster on their error state (from the trace build, else the grammar oracle), not on errsource.
3. **Per-cluster report.** It writes `artifacts/oracle/triage/<cluster>.md` with:
   - the count;
   - the 5 shortest examples;
   - the gram.y snippet at `errsource` (from the uncommitted sidecar of section 5.1);
   - the trace window: states, reductions and token fetches near the error (the trace build's, else the grammar oracle's);
   - the C# parse-method path.
4. **Minimize.** `minimize` the representative, then `adopt` it into `regressions.pgo` after the fix.
5. **Gates and trend.** CI fails on any regression against the committed `report-baseline.json`. Trend lines show progress per milestone. Before M9, gates apply to the areas whose milestone is done, and the ratchet covers all other records (plan).
6. **Drift.** `OracleRunner drift` diffs gram.y, scan.l, parser.c, kwlist.h and psqlscan.l at `PG_COMMIT` against origin/REL_19_STABLE at each milestone start and nightly. Any change re-runs GrammarTools, re-records the oracle and updates the affected spec before work continues (plan). A bump of `PG_COMMIT` (for example to the `REL_19_0` tag) is one deliberate commit, and its changed expectations are reviewed through the `.pgo` git diff. Nightly, `verify` re-records a sample at `PG_COMMIT` and fails on any difference.

### 7.4 CI tiers (plan, Verification 7)

- **Every push** (GitHub-hosted runners): build and `dotnet test` without WSL or `refs/`, from the committed files only.
- **On demand, by hand** (this machine, which has the oracle; the user dropped the self-hosted runner and the nightly job on 2026-12-04): re-recording (`verify`) and the drift check (`drift`), the fuzz campaigns, the throughput gate and the full benchmark suite with the `pgo_bench` baseline. The checks that need `refs/` run here too: the `SqlScript` gate (from M9, section 4.7a) and `verify --out` (section 5.3), as the user decided on 2026-11-05.

**As built** (M0 step 6).
- `OracleRunner report` exists as far as M0 can measure: records, outcomes, parse modes and gate sets per stratum and source, and the rules of gram.y each stratum reduces (the natural corpus 2,474 of 3,476; with the generated suites 3,458). It writes `artifacts/oracle/report/summary.md` and `summary.json`.
- `report-baseline.json` holds the denominators per stratum and gate set and agreement 0. `report` fails when the baseline is not of this corpus or when agreement falls; `--update-baseline` rewrites it and never lowers agreement. A test keeps it in step with the corpus.
- `known-diffs.tsv` exists and is empty; a test checks its form.
- Triage, clustering and `trend.csv` need mismatches, so they come with M1 and M2. (2026-12-23: they are not built. The lexer and the parser have no difference on the corpus, so there is nothing to cluster.)
- `report` compares the token streams since M1 (`agree.tokens`). It does not run the parser: in `report-baseline.json` the agreement on outcomes, first errors, notices and statements is still 0, and so is that of the gate sets. `ParserSpikeTests` holds the parser to the corpus instead (section 5.3).
- `.github/workflows/nightly.yml` is the oracle tier: drift check, oracle builds, `verify --sample`, `grammar validate`, `report`. It has not run: the repository has no remote and no runner yet. The runner finds the PostgreSQL clone through `PGO_PGREPO`. **Removed on 2026-12-04**, when the user dropped the runner; its steps are the oracle tier that CLAUDE.md lists, run by hand.
- The per-push tier needs nothing new: `dotnet test` reads the committed files.

---

## 8. Test vectors

These are executable via `selftest.sql`. Positions are PostgreSQL `cursorpos`: 1-based code points, 0 means none. Like every design and spec vector, they are also recorded on the real oracle into `vectors.pgo` (plan, M0 step 6).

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
| 26 | `CREATE PUBLICATION p FOR t` | 42601 @26 `invalid publication object list`, detail `One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.` |
| 27 | `SELECT E'\''` (default profile: `backslash_quote = safe_encoding`, UTF8 client encoding) | accepted |
| 28 | profile `backslash_quote = off`: `SELECT E'\''` | 22P06 @8 `unsafe use of \' in a string literal`, hint `Use '' to write quotes in strings. \' is insecure in client-only encodings.` |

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

## Appendix: test vectors

Inputs are JSON string literals (exact, with escapes). M0 step 6 re-records every vector on the real oracle; where the oracle disagrees, the oracle wins.

**Recorded on 2026-12-03** against PostgreSQL 19.0 (`REL_19_0`) by `OracleRunner vectors`, into `tests/Pg.Syntax.Tests/Oracle/vectors.pgo`: all 28 expectations are PostgreSQL's. The same vectors are the build gate of §2.7.

- **OV-001** · input `"SELECT NULL IS NULL IS NULL"`  
  expected: `Accepted. IS NULL is a postfix rule, so %nonassoc IS never applies.`
- **OV-002** · input `"SELECT 1 select"`  
  expected: `Accepted. SELECT is RESERVED_KEYWORD but BARE_LABEL, so it becomes the column alias "select".`
- **OV-003** · input `"SELECT x NOT NULL"`  
  expected: `ERROR 42601, cursorpos 14: syntax error at or near "NULL". NOT stays NOT because NULL is not BETWEEN/IN/LIKE/ILIKE/SIMILAR, and it is consumed as a bare label.`
- **OV-004** · input `"WITH ordinality AS (SELECT 1) SELECT * FROM ordinality"`  
  expected: ``Accepted. WITH becomes WITH_LA, and gram.y has `with_clause: WITH_LA cte_list`.``
- **OV-005** · input `"SELECT 1 WITH ORDINALITY"`  
  expected: `ERROR 42601, cursorpos 10: syntax error at or near "WITH". The token text is only WITH even though the filter looked ahead.`
- **OV-006** · input `"SELECT * FROM NOT 'abc"`  
  expected: ``ERROR 42601, cursorpos 19: unterminated quoted string at or near "'abc". The base_yylex lookahead after NOT lexes the string before the parser can report NOT; compare `SELECT * FROM AND 'abc`, which gives syntax error at or near "AND", cursorpos 15.``
- **OV-007** · input `"SELECT 1 U&'x' UESCAPE '!'"`  
  expected: `ERROR 42601, cursorpos 10: syntax error at or near "U&'x' UESCAPE '!'". The three tokens are merged into one, and the error text runs to the end of the escape literal.`
- **OV-008** · input `"SELECT U&'\\0041' UESCAPE '+'"`  
  expected: `ERROR 42601, cursorpos 26: invalid Unicode escape character at or near "'+'"`
- **OV-009** · input `"SELECT U&'\\D800'"`  
  expected: `ERROR 42601, cursorpos 16: invalid Unicode surrogate pair (no "at or near" part).`
- **OV-010** · input `"SELECT U&'''\\0000'"`  
  expected: `ERROR 42601, cursorpos 12: invalid Unicode escape value. PostgreSQL computes the position from the de-escaped literal; the backslash is really at 13.`
- **OV-011** · input `"SELECT E'\\u00'"`  
  expected: `ERROR 22025, cursorpos 10: invalid Unicode escape; HINT: Unicode escapes must be \uXXXX or \UXXXXXXXX.`
- **OV-012** · input `"SELECT E'\\000'"`  
  expected: `ERROR 22021, no cursor position (cursorpos 0): invalid byte sequence for encoding "UTF8": 0x00`
- **OV-013** · input `"SELECT 0b102"`  
  expected: `ERROR 42601, cursorpos 8: trailing junk after numeric literal at or near "0b102". integer_junk (5 chars) beats bininteger (4 chars).`
- **OV-014** · input `"SELECT 1..2"`  
  expected: `ERROR 42601, cursorpos 9: syntax error at or near "..". numericfail lexes this as ICONST DOT_DOT ICONST.`
- **OV-015** · input `"SELECT 'a' 'b'"`  
  expected: `ERROR 42601, cursorpos 12: syntax error at or near "'b'". String continuation needs a newline.`
- **OV-016** · input `"SELECT '😀' x y"`  
  expected: `ERROR 42601, cursorpos 14: syntax error at or near "y". Positions count code points: UTF-16 would give 15 and bytes 17.`
- **OV-017** · input `"SELECT 1 + -- trailing comment"`  
  expected: `ERROR 42601, cursorpos 31: syntax error at end of input. The EOF location is after the comment.`
- **OV-018** · input `"CREATE TABLE a[1] (x int)"`  
  expected: `ERROR 42601, cursorpos 19: syntax error at or near "(". check_qualified_name's parser_yyerror reports at the lookahead token.`
- **OV-019** · input `"SELECT a.*.b FROM t"`  
  expected: `ERROR 42601, cursorpos 14: improper use of "*" at or near "FROM"`
- **OV-020** · input `"SELECT 1 FETCH FIRST ROW WITH TIES x"`  
  expected: `ERROR 42601, cursorpos 26: WITH TIES cannot be specified without ORDER BY clause. Default reductions run insertSelectOptions before the syntax error at x is detected.`
- **OV-021** · input `"SELECT sum(x) OVER (ROWS UNBOUNDED FOLLOWING) FROM t"`  
  expected: `ERROR 42P20, cursorpos 26: frame start cannot be UNBOUNDED FOLLOWING`
- **OV-022** · input `"CREATE GLOBAL TEMP TABLE t (x int)"`  
  expected: `Accepted, with WARNING 01000, cursorpos 8: GLOBAL is deprecated in temporary table creation`
- **OV-023** · input `"'SELECT 1 AS ' || repeat('a', 64)"`  
  expected: `Accepted, with NOTICE 42622 and no cursor position: identifier "<64 a>" will be truncated to "<63 a>"`
- **OV-024** · input `"[mode RAW_PARSE_PLPGSQL_EXPR] SELECT 1"`  
  expected: `ERROR 42601, cursorpos 1: syntax error at or near "SELECT". PLpgSQL_Expr starts at opt_distinct_clause, without the SELECT keyword.`
- **OV-025** · input `"'SELECT ' || repeat('(', 9994) || '1' || repeat(')', 9994)"`  
  expected: `ERROR 42601, cursorpos 10003: memory exhausted at or near ")". This is bison's YYMAXDEPTH=10000; with 9993 parentheses the input is accepted.`
- **OV-026** · input `"CREATE PUBLICATION p FOR t"` · *review OR-M2*  
  expected: `ERROR 42601, cursorpos 26: invalid publication object list; DETAIL: One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name. preprocess_pubobj_list reports at the first object, which has no TABLE or TABLES IN SCHEMA prefix.`
- **OV-027** · input `"SELECT E'\\''"` · *review OR-D12*  
  expected: `Accepted in the default profile (backslash_quote = safe_encoding with a UTF8 client encoding). Recorded as an error, it would reveal a leaked setting such as PGOPTIONS='-c backslash_quote=off'.`
- **OV-028** · input `"[backslash_quote off] SELECT E'\\''"` · *review OR-D12*  
  expected: `ERROR 22P06, cursorpos 8: unsafe use of \' in a string literal; HINT: Use '' to write quotes in strings. \' is insecure in client-only encodings. The position is the start of the literal (lexer_errposition uses the token start).`

## Appendix: risks

- Oracle drift: REL_19_STABLE keeps moving through beta and minor releases, and message or position fixes change expectations. Mitigation: the oracle builds the pinned `PG_COMMIT`; `OracleRunner drift` diffs the grammar files against origin at each milestone start and nightly; a bump is one deliberate commit (rebuild, record, review the .pgo and grammar-file diffs); build STAMP plus the `#pg` header in every .pgo file; `record` refuses to mix commits.
- Exact accept/reject parity on deep nesting requires emulating bison's 10000-entry stack. Measured limits: parens 9993, NOT 9995, unary minus 9995, function calls 4996, scalar subqueries 3329, CASE 1999. Overflow produces `memory exhausted at or near "<tok>"` at a specific token. A recursive-descent parser needs an LALR-stack-height counter that matches bison per construct; the trace build's stack heights and the depth suite's real-oracle records are the reference (the grammar oracle only screens), but residual divergence on pathological inputs is likely unless this is designed in from the M2 spike. The 256 MB large-stack fallback must also handle at least 10k nesting.
- Reduce-before-error ordering. LALR default reductions run gram.y action checks (insertSelectOptions, makeRangeVarFromQualifiedName, frame checks, ...) before a syntax error on the next token is detected. Example: `SELECT 1 FETCH FIRST ROW WITH TIES x` reports the WITH TIES error. The recursive-descent parser must complete constructs and run their checks at the same points. This is subtle and needs the action-timing suite plus fuzzing.
- Lexer errors and NOTICEs can be triggered one token early by the parser.c lookahead (NOT, WITH, WITHOUT, NULLS, FORMAT, U&...). They must be published or suppressed exactly when PostgreSQL fetches the token. Eager C# lexing makes it easy to emit spurious truncation NOTICEs for tokens PostgreSQL never lexed.
- The PostgreSQL position arithmetic has quirks that must be copied rather than 'fixed'. str_udeescape uses `in - str + position + 3` on the de-escaped literal, so the position is wrong after `''` or continuations. End-of-input errors point after trailing comments. NAMEDATALEN truncation counts UTF-8 bytes (pg_mbcliplen).
- WSL invocation pitfalls. `wsl.exe` without `--exec` re-parses arguments in a Linux shell; Git Bash MSYS path conversion mangles `/bin/bash`; wsl.exe's own messages are UTF-16 unless `WSL_UTF8=1`; the distro may idle-stop, and concurrent cold starts race (mitigated by the keep-alive and the single-flight start under `flock`). Interop PATH entries such as the Windows PostgreSQL 18 bin and Strawberry Perl can leak into builds if PATH is not sanitized, and `PG*` variables into sessions if they are not unset.
- Backend crashes on pathological inputs, for example unbounded `exprLocation` recursion in error paths on very deep left-nested expressions. A crash kills all concurrent oracle sessions, and connections fail while the postmaster recovers. Mitigation: the crash protocol of section 3.4 (pg_isready wait, serial retry and bisection, two isolated crashes plus server.log evidence before `=skip crash`, skip counts in every statistic). Crash-prone inputs then have no recorded expectation.
- Static psql emulation cannot evaluate `\gset`, `\gexec` or `\if` conditions, or backquote shell commands. Some records differ from what psql really sent. This affects only the SqlScript gate (compared as an ordered subsequence), not the corpus or oracle correctness: the corpus comes from the capture build, which needs a patched PostgreSQL in a separate install.
- Unrepresentable inputs cannot be compared with the oracle: NUL (U+0000), invalid UTF-8 and .NET lone surrogates. The C# behaviour for them must be specified separately and tested without the oracle.
- The LALR grammar oracle can be trusted only where it is certain: no flagged action rule reduced before the decision, and no lexer error. Bugs in it could mask parser bugs. Mitigation: validate it at 100% against the real oracle on the whole recorded corpus on every import; every committed expectation comes from the real oracle anyway (`~by pg`), so it only screens, selects and minimizes.
- Golden-file size and churn: about 12-15 MB of static corpora plus generated suites, within the 50 MB cap for committed test data. Mitigation: one file per source, hashes for lexer streams, template plus length plus hash for long messages, generator specs instead of text for huge inputs, and fuzz corpora regenerated from seeds with only minimized findings committed; no recording date and no source line numbers in the files, so re-recording is byte-identical and a gram.y line shift does not rewrite the corpus. `.gitattributes` must mark `*.pgo -text`, or CR characters in records get corrupted.
- Header and symbol clashes. gram.h declares about 530 enumerators (`OFF`, `TIME`, `Op`, `NULL_P`, ...); hence the split between pgo_lex.c and pgo_main.c. Backend-private APIs (gramparse.h, base_yylex, log_min_messages semantics) may change during the 19 beta cycle, and the module must be rebuilt and self-tested on each bump.
- emit_log_hook only fires for output_to_server messages. The approach depends on PG 19's string-valued, per-backend-type `log_min_messages` being settable through set_config_option. If that changes, NOTICE capture silently stops; selftest vectors 22 and 23 detect this.
- Toolchain dependence. The oracle uses WSL bison 3.8.2 and flex 2.6.4 instead of tarball-generated files. Behaviour should be identical for this grammar (same default-reduction policy), but state numbers and the committed tables depend on the exact versions, so build.sh asserts them, and the tables in GrammarTools must always come from the same build as the oracle; enforced via BUILDINFO.
- Test-suite runtime and maintenance: about 800 theory rows and more than 150k records. Comparisons must stay allocation-light (target under 15 s), and known-diffs must not rot; listed ids that start matching fail the test.
- Licensing: committing PostgreSQL-derived SQL and doc examples requires the PostgreSQL License notice (permissive). `THIRD-PARTY-NOTICES.md` carries PostgreSQL's COPYRIGHT text and covers the committed corpora (`.pgo`) (plan, Licensing).

## Review items

Every item of the review(s), verbatim, with the place it is applied.

### Review [05-review-oracle](../planning/workflows/pgparser-crosscut-design/agents/05-review-oracle.md)

**Verdict:** The design is technically strong, and all 25 gate vectors, the extras and the nesting limits are correct: I checked them against the REL_19 bison tables (bison 3.8.2 output piped to a yacc.c port), scan.l and parser.c. As written, though, the build gate always fails, because the self-test runs inside PL/pgSQL and SPI's error callback moves every cursor position to internalpos. Error-context isolation, the crash/start/initdb handling and the expectation-provenance issues must be fixed before M0 sign-off.

#### OR-D1 · critical

- **Issue:** The self-test, and any SQL-level wrapper around pgo_parse, records the wrong cursor position. selftest.sql runs pgo_parse_one inside a DO block, so the query executes through PL/pgSQL and SPI. _SPI_execute_plan keeps _SPI_error_callback on error_context_stack for the whole execution (spi.c 2429-2432 to 2825). errfinish() calls every context callback before the longjmp (elog.c:522). Whenever geterrposition() > 0, that callback runs errposition(0); internalerrposition(n) (spi.c:2974-2980). CopyErrorData() then returns cursorpos=0, and the real position sits in internalpos. NOTICE/WARNING go through the same callbacks before EmitErrorReport, so the hook also sees 0. sql_exec_error_callback (functions.c:1930) does the same for LANGUAGE sql wrappers. pgo_lex_rows is VOLATILE and is therefore never inlined, and the planned 'SQL wrappers for file paths' would be affected too. The module comment says that PG_CATCH restoring error_context_stack is enough; that is wrong because the caller's callbacks have already run by then.
- **Counterexample:** Vector #3 'SELECT x NOT NULL' inside the DO block: PG raises 42601 with errposition 14. _SPI_error_callback moves it, so p.cursorpos=0 and internalpos=14. The check `coalesce(p.cursorpos,0) <> 14` fires, RAISE EXCEPTION follows, psql exits 3, and build.sh aborts before it writes STAMP. The same happens on every build for #5-11, #13-21, #24 and #25. #22 fails because its notice is recorded as '!WARNING 01000 0 GLOBAL is deprecated…'. The gate can never pass, and someone who 'fixes' the expected values would lock in wrong data.
- **Fix:** In pgo_parse_record, pgo_lex_stream and pgo_bench_pass, isolate the parser from the caller's error context. Save error_context_stack, set it to NULL immediately before scanner_init/raw_parser, and restore it on the success path; PG_CATCH/PG_FINALLY already restore it on error. The scanner's own errposition callbacks still work because they push onto the empty stack. Add an internalpos output column and assert it is 0. Make selftest.sql compare at top level (e.g. SELECT count(\*) AS nfail … \\gset; \\if :nfail … \\quit with a nonzero exit). Then run the same vectors inside a DO block and inside a LANGUAGE sql function and require identical rows, to prove the result does not depend on the calling context.
- **Applied:** §1.3, §2.2, §2.4, §2.5, §2.6, §2.7, §3.3, §3.4. Every `PG_TRY` around `scanner_init`/`raw_parser` (`pgo_parse_record`, `pgo_lex_stream`, `pgo_bench_pass`) now sets `error_context_stack = NULL`, `pgo_parse`/`pgo_parse_one` return an `internalpos` column that the self-test and the runner assert to be 0, the module comment's wrong reasoning is corrected, and selftest.sql compares at top level (`\gset`, `\if`, exit 3) and requires identical rows from a DO block and a VOLATILE LANGUAGE sql function.

#### OR-D2 · major

- **Issue:** Crash triage under concurrency can mark innocent records as crashes. Exit code 2 from psql covers two cases: 'connection lost mid-query' and 'could not connect'. The second includes 'the database system is in recovery mode' during the postmaster restart after any crash, and 'too many clients'. When one backend crashes, the postmaster SIGQUITs every other backend. With up to 16 shards and an immediate retry-once-then-bisect policy, every in-flight batch can 'fail twice'.
- **Counterexample:** A real crash input exists in REL_19. `(SELECT 1 ORDER BY 1) ORDER BY 1+1+…+1` with about 10^6 terms makes insertSelectOptions call exprLocation(sortClause). exprLocation (nodeFuncs.c) has no check_stack_depth and recurses down the left spine, so the backend gets SIGSEGV with an 8 MB stack. The other 15 shards get exit 2, retry at once, and either hit recovery mode or are killed again when the guilty shard's retry crashes. All 16 shards then bisect concurrently, the steps keep killing each other, and innocent single records are committed as '=skip crash'. Their expectations are lost and they silently leave the statistics.
- **Fix:** After any exit 2, stop dispatching and wait for pg_isready with a time limit. Re-run the failed batches one at a time (J=1) and bisect serially. Write '=skip crash' only when one record kills a fresh backend twice in isolation and server.log shows 'terminated by signal' for that backend's PID. Make oracle.sh exit with its own code (e.g. 5) when it cannot connect before sending SQL, and report skip counts in every statistic.
- **Applied:** §1.4, §3.3, §3.4, §7.1. oracle.sh waits with `pg_isready` and exits 5 when it cannot start or connect, every session prints its backend PID on stderr, and the runner's crash protocol stops dispatching after an exit 2, retries and bisects serially (J = 1) and writes `=skip crash` only after two isolated crashes with server.log "terminated by signal" evidence for that PID, with skip counts next to every statistic.

#### OR-D3 · major

- **Issue:** Starting the server is racy, and some exit codes are not mapped. Every oracle.sh call runs `is_running || pg_ctl start` with no lock. The design acknowledges that WSL stops idle distros, which happens whenever no wsl.exe is attached. That makes cold starts with 16 concurrent shards common. Under set -e, a failed pg_ctl exits with 1, which is not in the documented 0/2/3/4 table. wsl.exe can also return its own codes when the distro fails to start.
- **Counterexample:** The distro has idled out. The runner launches 16 shards, all 16 see 'stopped', and all run pg_ctl start. The postmasters that lose the race fail on postmaster.pid ('lock file … already exists'), pg_ctl -w returns 1, and those shards end with exit 1, which the runner cannot classify. This repeats on every cold start.
- **Fix:** Wrap start() in `flock "$SOCK/start.lock"` and re-check is_running inside the lock. Have the runner call `oracle.sh start` once before fanning out. Keep the distro and the postmaster alive for the whole run with a `wsl.exe --exec sleep infinity` process that is killed at the end. Map every exit code not in the table to 'infrastructure failure, retry after start'.
- **Applied:** §0, §1.4, §3.1, §3.4. `start()` runs under `flock "$SOCK/start.lock"` and re-checks inside the lock, every exit code is mapped (5 cannot start or connect, 64 usage, any other code an infrastructure failure retried after `start`), and the runner starts the server once before fan-out and keeps a `wsl.exe --exec /bin/sleep infinity` alive for the whole run (`BeginRunAsync`).

#### OR-D4 · major

- **Issue:** build.sh reuses PGDATA when the major version matches, even after a REL_19_STABLE bump. It only compares PG_VERSION, so the data directory survives a catalog version change. CATALOG_VERSION_NO can still be bumped before GA, and the server then refuses to start. This is exactly the drift event the design's re-recording workflow is built around.
- **Counterexample:** REL_19_STABLE bumps catversion. The STAMP differs, so a rebuild runs, but PG_VERSION is still '19' and PGDATA is kept. pg_ctl start then fails with 'database files are incompatible with server … initialized with CATALOG_VERSION_NO X, but the server was compiled with … Y'. set -e aborts the build, and nothing can be recorded until someone deletes data/ by hand.
- **Fix:** Re-run initdb whenever the pg= commit in STAMP changes. The cluster holds nothing of value and initdb -N takes about 2 s. Alternatively, compare `pg_controldata | Catalog version number` with CATALOG_VERSION_NO in catversion.h. Also regenerate the postgresql.conf block on every build rather than only after initdb.
- **Applied:** §1.1, §1.3. build.sh re-runs initdb whenever data/ was not created from the current commit (recorded in `$BASE/INITDB`), which covers catversion bumps, and rewrites the conf block (`data/pgo.conf`, included from postgresql.conf) on every build.

#### OR-D5 · major

- **Issue:** The projected reduction traces (§6.9b) cannot detect associativity errors. The design claims that 'both are post-order, so equal sequences mean equal precedence and associativity'. A post-order sequence that contains only operator rules does not determine the tree when the same rule repeats.
- **Counterexample:** `SELECT a - b - c`. On the REL_19 tables, PG reduces columnref/c_expr/a_expr for a, then for b, then `a_expr: a_expr '-' a_expr` (gram.y:15256), then the leaves for c, then 15256 again. Projected onto operator rules, that is [15256, 15256]. A C# parser that wrongly builds a-(b-c) also emits [15256, 15256], so the check passes on a wrong tree.
- **Fix:** Emit each projected reduction with its token span (first/last base-token index, i.e. @$ and the end location), or include the leaf reductions (a_expr: c_expr and so on) together with each rule's arity. Compare the resulting sequences.
- **Applied:** §1.6, §6.9. The projected reduction traces carry token spans (`R r a b`) and are compared with the trace build's committed traces, and the text uses the review's `a - b - c` case to show why rule numbers alone miss associativity errors.

#### OR-D6 · major

- **Issue:** The provenance of expectations and agreement figures is mixed. In §6.4, LR-state records without a flagged rule are 'expected' to give the grammar oracle's prediction. §6.7 sends only disagreements, uncertain cases and a 2% sample of mutants to PostgreSQL. The grammar oracle is not independent of the product: it applies the C# base_yylex filter to tokens that come from the C# lexer after M1. So 'C# parser equals grammar oracle' does not mean 'equals PostgreSQL', and one C# lexer or filter bug can make both sides agree. Minimization against the grammar oracle can also drift into inputs where that oracle is no longer certain.
- **Counterexample:** Suppose a C# filter bug leaves NULLS as NULLS_P before FIRST in some context. The grammar oracle, fed the same filtered tokens, predicts the same outcome. The mutant is screened out as agreeing, is not in the 2% sample, and counts as a pass toward a '100%' gate. PostgreSQL itself would have given NULLS_LA and a different result.
- **Fix:** Record every committed expectation with the real oracle; raw_parser runs at tens of MB/s, so 50k LR-state inputs take seconds. Add a provenance field to each record (\~by pg|lalr) and compute PG-agreement statistics only from pg-provenance records. Run every mutant through pgo_lex in hash mode at least. Make the ddmin predicate also require that the grammar oracle is certain.
- **Applied:** §0, §5.1, §5.3, §6.0, §6.2, §6.4, §6.7, §6.8, §7.1, appendix risks. Every committed expectation is recorded by the real oracle and tagged `~by pg` (`lalr` predictions stay in uncommitted screening output), the grammar oracle only screens, selects and minimizes, every mutant also gets a `pgo_lex` hash, fuzz statistics count only PG-validated mutants, and the ddmin predicate requires grammar-oracle certainty.

#### OR-D7 · major

- **Issue:** The psql emulator diverges from psql 19 in ways that break its stated purpose as ground truth for SqlScript.Split. (a) mainloop.c drops empty lines unless psql_scan_in_quote() reports an open quote or comment, but rule 1 appends '\\n' for every line. (b) mainloop.c strips a UTF-8 BOM on line 1. (c) psqlscan_track_identifier returns early when paren_depth != 0, so BEGIN/CASE/END are counted only outside parentheses; rule 2 applies the paren condition only to init_idents. (d) Whole-line meta-commands also include \\sv, \\ef and \\ev, and restricted mode makes every command except \\unrestrict whole-line. (e) §4.7(a) says the static records must equal the captured top-level sequence, but that sequence also contains queries psql generates itself (\\d\*, \\gdesc, \\gexec cells, \\lo_\*, \\sf …), sent through exec_simple_query with the same application_name.
- **Counterexample:** (a) The file 'SELECT 1\\n\\n;\\n' is sent by psql as 'SELECT 1\\n;', but the emulator emits 'SELECT 1\\n\\n;'. The ids differ and the capture comparison fails. (c) In `CREATE FUNCTION f() … BEGIN ATOMIC SELECT (x).end; END;` psql ignores the 'end' inside the parentheses, while the emulator decrements begin_depth and splits early. (e) Any regress file containing `\d t` produces captured describe queries that no static record matches, so the 'must equal' rule fails for most of the regress suite.
- **Fix:** Add these rules to the emulator: skip line[0]=='\\0' unless the scanner is in a quote or comment state; strip a BOM on line 1; count BEGIN/CASE/END only at paren_depth 0; add \\sv, \\ef and \\ev to the whole-line set. Compare against the capture as an ordered subsequence, after removing captured top-level queries that have no static counterpart and arrive between meta-commands. Alternatively, have capture.sh run psql with ECHO_HIDDEN so internal queries can be identified.
- **Applied:** §4.2, §4.7. The emulator skips empty lines outside quotes and comments, strips a BOM on line 1, counts BEGIN/CASE/END only at paren depth 0, treats `\ef`, `\ev`, `\sv` and `\unrestrict` as whole-line and models restricted mode, and the capture comparison is an ordered subsequence that skips psql's own top-level queries (the ECHO_HIDDEN alternative was not needed).

#### OR-D8 · major

- **Issue:** The LR-state error suite (§6.4) both overstates and under-tests its coverage. 2948 of the 6574 states are consistent states (yypact == YYPACT_NINF): they never fetch a token, so 'parser is in state s when the next token is fetched' cannot hold for 45% of the states. In 1238 of the 3626 fetching states, a default reduction runs before an error is detected. The fixed token classes (one reserved and one unreserved keyword) do not exercise col_name_keyword, type_func_name_keyword or bare-label versus AS-label behaviour, which is exactly where a hand-written parser's name predicates go wrong.
- **Counterexample:** Take a state whose valid lookaheads include ColId. A col_name_keyword such as BETWEEN or ROW, or a type_func_name_keyword such as LEFT or ILIKE, behaves differently from both the reserved and the unreserved representative. A C# predicate that wrongly accepts type_func_name_keyword as ColId therefore passes every LR-state case. The suite's denominator of 6574 also makes its pass rate look lower than it really is.
- **Fix:** Use the 3626 fetching states as the denominator. For each fetching state, group the terminals by their yytable/yydefact action and pick representatives for each group from every keyword category × {BARE_LABEL, AS_LABEL}, plus the five filter-trigger keywords with and without their triggers. Add a separate matrix of every kwlist keyword × every name nonterminal (ColId, type_function_name, NonReservedWord, ColLabel, BareColLabel, attr_name, …), about 8k inputs, recorded with the real oracle.
- **Applied:** §6.0, §6.4, §7.1. The LR-state suite's denominator is the 3626 fetching states, its representatives are picked per action group across keyword category × label kind plus the five filter-trigger keywords with and without their followers, and the keyword × name-position matrix (about 8k inputs, real oracle) is added.

#### OR-D9 · minor

- **Issue:** §4.3 describes isolation-spec extraction wrongly. In specscanner.l, `space` is [ \\t\\r\\f] and does not include \\n. The rules are "{"{space}\* and \<sql>{space}\*"}", so newlines after '{' and before '}' are kept, and '{' does not need to be followed by whitespace. The design says 'leading and trailing whitespace is trimmed'.
- **Counterexample:** `setup\n{\n  CREATE TABLE t (a int);\n}` is sent by isolationtester as '\\n  CREATE TABLE t (a int);\\n'. The design's record would be 'CREATE TABLE t (a int);'. The id and all positions differ, including the end-of-input position.
- **Fix:** Copy the rules exactly: strip only [ \\t\\r\\f]\* directly after '{' and directly before '}', and keep newlines.
- **Applied:** §4.3. Isolation blocks follow specscanner.l exactly: only `[ \t\r\f]` directly after `{` and before `}` is stripped and newlines are kept, with the review's example.

#### OR-D10 · minor

- **Issue:** Rule numbers differ by one between gram.output and the yacc.c tables. The report (--report=state) numbers rules from 0, with `0 $accept`, `1 parse_toplevel: stmtmulti`. The yacc.c tables (yyr1, yyr2, yyrline, yydefact, -yytable) have a padding entry at index 0, so table index = report number + 1, and the arrays have 3478 entries. The design says 'rule 0 is $accept' for the reader cross-check, and its origins (`r<rule>`) and triage both use gram.output, so an off-by-one is built in.
- **Counterexample:** Piping REL_19 gram.y through bison 3.8.2: yyr1[2]/yyrline[2] is parse_toplevel at gram.y:924, while gram.output prints it as rule 1. A reader that numbers $accept as 0 and compares rule n with yyr1[n] fails the cross-check, or worse, mislabels every trace and triage link.
- **Fix:** Choose one numbering, preferably the table index. Convert gram.output numbers by adding 1 when importing, and document that index 0 is padding.
- **Applied:** §1.6, §6.1, §6.3. One numbering convention, the yacc.c table index (index 0 padding, 3478 entries), is used for the reader, origins, traces and triage; report numbers from gram.output and from the YYDEBUG trace are converted by adding 1.

#### OR-D11 · minor

- **Issue:** The golden files churn and can grow very large. The `#oracle … recorded <date>` header makes 're-record deterministically' false. `~src` stores gram.y/scan.l line numbers, so any backpatch to gram.y shifts thousands of lines. Every bison syntax error, every parser_yyerror (7 sites), every lexer yyerror and 'memory exhausted' has the same errsource, `scan.l:<n> scanner_yyerror`, so clustering on errsource lumps them all together. Messages of the form 'at or near "…"' and identifier-truncation notices contain the raw token text. For the planned 10 MB pathological literals that puts 10 MB into an =err or =notice line, which defeats the generator-spec scheme.
- **Counterexample:** An unterminated generated 10 MB literal gives `=err 42601 8 unterminated quoted string at or near "'aaaa…(10 MB)"`, so the .pgo line is 10 MB even though the text is stored as gen:…. A one-line change near the top of gram.y rewrites every `~src gram.y:NNNN` line in the corpus.
- **Fix:** Drop the recorded date. Move \~src to an uncommitted sidecar, or store it as function name plus rule id. Cluster syntax errors on the grammar oracle's error state instead of errsource. For messages or notices longer than N bytes, store the template, the length and a SHA-256 of the full text.
- **Applied:** §2.2, §5.1, §7.3, appendix risks. The `.pgo` header has no recording date, `~src` keeps only the function (plus the rule for gram.y actions) while `file:line` goes to an uncommitted sidecar, text fields longer than 256 bytes are stored as length, hash and template, and syntax errors cluster on their error state instead of errsource.

#### OR-D12 · minor

- **Issue:** Session state that affects lexing is not pinned. scanner_init() copies backslash_quote, and the \\' safe_encoding check uses pg_get_client_encoding(). pgo_push_gucs sets neither and does not check the client encoding. oracle.sh does not unset PGOPTIONS or other PG\* variables, which matters for LocalLinuxHost on CI. The planned BackslashQuote 'oracle profile' has no way to be selected.
- **Counterexample:** On CI with PGOPTIONS='-c backslash_quote=off', `SELECT E'\''` is recorded as 22P06 'unsafe use of \\' in a string literal' instead of being accepted. Every E'…\\'…' record then drifts without any change to the STAMP.
- **Fix:** In pgo_push_gucs, set backslash_quote explicitly, by default to safe_encoding, and accept it as an optional parameter for the profile. In pgo_check_environment, fail unless the client encoding is UTF8. Unset PG\* variables in oracle.sh, and record the profile in each .pgo header.
- **Applied:** §1.3, §1.4, §2.2, §2.5, §2.6, §3.3, §5.1, §8, appendix vectors. `pgo_push_gucs` pins `backslash_quote` (a profile parameter, default `safe_encoding`, with per-record overrides in the batch flags) and `lc_messages`, `pgo_check_environment` requires a UTF8 client encoding, the scripts unset `PG*` variables, the `.pgo` header records the profile, and OV-027/OV-028 pin the default and the `off` profile.

#### OR-D13 · minor

- **Issue:** Several build.sh details make the STAMP and the build state unreliable. MODSUM hashes neither build.sh nor oracle.sh, so changes to the configure flags or the postgresql.conf block do not trigger a rebuild, and the conf block is only appended after a fresh initdb. `${PGO_CASSERT:+--enable-cassert}` turns cassert on when PGO_CASSERT=0, even though the STAMP records cassert=0. Artifacts and BUILDINFO are exported before the self-test passes, so GrammarTools can import tables from a failed build. fsync=off, full_page_writes=off and synchronous_commit=off gain nothing for a read-only workload, but they risk corrupting the cluster when WSL terminates the VM.
- **Counterexample:** `PGO_CASSERT=0 build.sh` builds with --enable-cassert, yet the STAMP says cassert=0.
- **Fix:** Hash every file under tools/oracle into MODSUM. Use `[[ ${PGO_CASSERT:-0} == 1 ]]`. Export the artifacts only after the self-test passes. Keep the default durability settings.
- **Applied:** §1.1, §1.3. MODSUM hashes every file under tools/oracle, only `PGO_CASSERT=1` enables cassert, the artefacts and BUILDINFO are exported only after the self-test passed (stale ones are removed first), and fsync, synchronous_commit and full_page_writes stay at their defaults.

#### OR-D14 · minor

- **Issue:** Statistics attribute and count records misleadingly. A record's area is the CommandTag of its first statement, so whole extension scripts, isolation blocks and \\; chains are charged to their first statement's milestone. Extension scripts are counted twice, once as a whole-script record and once as split records. Records with =skip, ok IS NULL or known-diffs entries leave the denominators silently. Generated suites (\~45k LR-state inputs, 20k fuzz) outweigh the \~171 natural rejections in any 'overall' rate.
- **Counterexample:** A btree_gist extension script fails in an ALTER OPERATOR FAMILY statement deep inside. Because the script starts with CREATE FUNCTION, the failure is charged to the M6 'functions' area and blocks that gate, while the M7 area where the actual mismatch lives reports green.
- **Fix:** Attribute each mismatch to the statement that contains PG's error position, using \~stmts spans or the C# split. Count whole-script records separately. Publish explicit counts for skipped, invalid and known-diff records next to every rate. Report generated, fuzz and natural corpora as separate strata instead of one overall percentage.
- **Applied:** §4.6, §7.1, §7.2. Mismatches are attributed to the statement that contains PG's error position, whole-script records are counted separately, skipped, invalid and known-diff counts are published next to every rate, and the natural, generated and fuzz strata are reported separately without an overall percentage.

#### OR-D15 · minor

- **Issue:** The capture variant has gaps. src/test/modules are never installed, so their installcheck fails at CREATE EXTENSION and their extension scripts never reach raw_parser. When a PID is reused, the new backend appends to the old backend's cap-\<pid>.pgoc and seq restarts at 0. The files have no magic, and a backend killed mid-write leaves a truncated last record. ErrorFlags (§6.1) is a blacklist of helper names; a single helper missing from the list makes the grammar oracle wrongly 'certain'.
- **Counterexample:** `make -C src/test/modules installcheck` against an install that lacks those modules: test_ddl_deparse, test_regex and others fail at CREATE EXTENSION, so their extension-script statements never appear in the capture.
- **Fix:** Run `make -C src/test/modules install` before installcheck. Name capture files cap-\<pid>-\<backend start time>.pgoc, write a file magic, and make the reader tolerate a truncated tail. Flag every rule whose action calls any function not on a reviewed list of pure helpers (a whitelist), and re-validate that list on each import.
- **Applied:** §1.3, §1.5, §2.5, §4.7, §6.1. The capture build installs src/test/modules, capture files are named `cap-<pid>-<backend start>.pgoc` and start with a `PGOC1` magic, the reader drops a truncated last record, and `ErrorFlags` flags every call that is not on a reviewed whitelist of pure helpers, re-validated on each import.

#### OR-M1 · missing

> Isolate the error context in the module (save error_context_stack, set it to NULL, restore) and add an internalpos column asserted to be 0. Add a self-test that runs the same vectors at top level, inside a DO block and inside a LANGUAGE sql function, and requires identical rows.

- **Applied:** §2.4, §2.5, §2.6, §2.7. Applied together with OR-D1: error-context isolation, the `internalpos` column asserted to be 0, and the self-test at top level, in a DO block and in a LANGUAGE sql function with identical rows required.

#### OR-M2 · missing

> Add an errdetail vector and make the self-test compare `detail`; today it never does. Grammar acceptance was checked on the REL_19 tables, and message, detail and position come from the action's source: `CREATE PUBLICATION p FOR t` gives 42601 @26 'invalid publication object list', DETAIL 'One of TABLE or TABLES IN SCHEMA must be specified before a standalone table or schema name.'

- **Applied:** §2.7, §8, appendix vectors. selftest.sql now compares `detail`, and the `CREATE PUBLICATION p FOR t` vector (42601 @26 with its DETAIL; checked against gram.y at `PG_COMMIT`) is vector 26 and OV-026.

#### OR-M3 · missing

> Add an explicit server-readiness and crash protocol: pg_isready wait, serial retry and bisection, a distinct 'cannot connect' exit code, and server.log evidence before '=skip crash'.

- **Applied:** §1.4, §3.4. Applied together with OR-D2: the `pg_isready` wait, serial retry and bisection, exit code 5 for "cannot connect", and server.log evidence before `=skip crash`.

#### OR-M4 · missing

> Add a single-flight start (flock) and a keep-alive wsl.exe process for the duration of a run.

- **Applied:** §1.4, §3.1, §3.4. Applied together with OR-D3: the single-flight start under `flock` and the keep-alive `wsl.exe` process for the duration of a run.

#### OR-M5 · missing

> Re-run initdb when the commit or catversion changes.

- **Applied:** §1.3. Applied together with OR-D4: initdb reruns whenever the commit, and with it a possible catversion, changes.

#### OR-M6 · missing

> Add a provenance field (pg or lalr) to every expectation, and a manifest (per-file SHA-256 plus stamp) written by `record` and verified by the tests, so that hand edits to .pgo files are detected.

- **Applied:** §5.1, §5.3, §5.4. Every record carries `~by pg|lalr`, and `record` writes `Oracle/manifest.tsv` (stamp, per-file SHA-256 and record count), which `PgoCorpus` verifies on load, so a hand-edited `.pgo` file fails the tests.

#### OR-M7 · missing

> Add oracle self-consistency checks: for 'syntax error at or near'/'at end of input', the cursorpos must equal a base-stream token start or the $end position from pgo_lex, and the \~stmts spans must fall on token boundaries. These catch module bugs such as NUL-placement assumptions.

- **Applied:** §5.4. Before writing, `record` checks that syntax-error positions fall on a base-stream token start or `$end`, that `~stmts` spans fall on token boundaries, that `internalpos` is 0 and that the trace build agrees; a failure is an oracle bug and nothing is written.

#### OR-M8 · missing

> Add a backslash_quote parameter (an oracle profile) to pgo_parse/pgo_lex, and pin the default.

- **Applied:** §1.4, §2.2, §2.5, §3.3, §5.1. Applied together with OR-D12: `pgo_parse`, `pgo_parse_one`, `pgo_lex` and `pgo_bench` (and oracle.sh) take the `backslash_quote` profile, pinned to `safe_encoding` by default, with per-record overrides.

#### OR-M9 · missing

> Generate a keyword × name-position matrix from kwlist categories and label kinds, recorded by the real oracle.

- **Applied:** §6.4. Applied together with OR-D8: the keyword × name-position matrix (`generated/keywords.pgo`, about 8k inputs, recorded by the real oracle).

#### OR-M10 · missing

> Add corpus sources from the capture cluster: `pg_dump --schema-only`/pg_dumpall of the regression database, and pg_get_viewdef/ruledef/functiondef/triggerdef output. These provide canonical, deparsed spellings of almost every object type; a dump starts with `\restrict`, which the emulator must handle.

- **Applied:** §1.5, §4.1, §4.2, §4.7, §5.1. capture.sh replays `pg_dump --schema-only` of the regression database through psql under capture, so psql itself handles the leading `\restrict`, and writes the deparse output (`pg_get_viewdef`, `pg_get_ruledef`, `pg_get_functiondef`, `pg_get_triggerdef`) as records; the emulator models `\restrict`/`\unrestrict`. `pg_dumpall` is not used, because replaying it would collide with the existing roles and databases.

#### OR-M11 · missing

> Include token spans in the PGPARSER_TRACE projection.

- **Applied:** §1.6, §6.9. Applied together with OR-D5: the `PGSYNTAX_TRACE` projection (renamed from `PGPARSER_TRACE`) carries token spans.

#### OR-M12 · missing

> Define one rule-numbering convention (table index) for GrammarTools, origins and triage.

- **Applied:** §6.1. Applied together with OR-D10: the yacc.c table index is the one numbering convention for GrammarTools, origins, traces and triage.

#### OR-M13 · missing

> Store very long messages and notices in the golden files as template + length + hash.

- **Applied:** §5.1. Applied together with OR-D11: messages, details, hints and notices longer than 256 bytes are stored as `\L<bytes>:<sha16> <template>`.

#### OR-P1 · plan change

> Module: around raw_parser/core_yylex/base_yylex, set error_context_stack to NULL and restore it afterwards. Add an internalpos column asserted to be 0. Never call the oracle through PL/pgSQL, SPI or LANGUAGE sql without that isolation.

- **Status:** in plan (Verification 1, Module: `error_context_stack = NULL` around raw_parser with an `internalpos` column asserted to be 0; Self-test)

#### OR-P2 · plan change

> selftest.sql: compare at top level (\\gset + \\if + a nonzero exit), then repeat the vectors inside a DO block and a SQL function and require identical results. Add the CREATE PUBLICATION detail vector and compare detail.

- **Status:** in plan (Verification 1, Self-test: top level, inside DO and inside a SQL function, identical results required); the CREATE PUBLICATION detail vector itself is a design-level detail

#### OR-P3 · plan change

> oracle.sh: start() under flock with a re-check, unset PG\* variables, and a distinct exit code when no connection can be made. The runner calls start once and keeps a `wsl.exe --exec sleep infinity` alive during a run.

- **Status:** in plan (Verification 1, Driver: start under `flock` with a keep-alive, `PG*` variables unset); the distinct cannot-connect exit code is a design-level detail

#### OR-P4 · plan change

> Crash handling: after exit 2, pause, wait for pg_isready, retry failed batches with J=1, bisect serially, and require two isolated crashes plus server.log evidence before writing '=skip crash'.

- **Status:** in plan (Verification 1, Driver: crash protocol with pg_isready wait, serial retry and bisection, server.log evidence before marking a skip)

#### OR-P5 · plan change

> build.sh: run initdb whenever the pg= commit changes (or the catversion differs); always regenerate the conf block; include every tools/oracle file in MODSUM; make PGO_CASSERT=1 the only way to enable cassert; export artifacts only after the self-test passes; keep the default fsync, full_page_writes and synchronous_commit.

- **Status:** in plan (Verification 1, Build: initdb reruns when the commit changes, default durability settings, artefacts exported only after the self-test, a stamp with the configure flags and patches); MODSUM over every file, `PGO_CASSERT` and the regenerated conf block are design-level details

#### OR-P6 · plan change

> pgo_push_gucs: pin backslash_quote (default safe_encoding, optional parameter) and require a UTF8 client encoding.

- **Status:** in plan (Verification 1, Module: pinned `backslash_quote` with a profile parameter, a UTF8 client encoding, `lc_messages=C`)

#### OR-P7 · plan change

> Expectations: every committed record is produced by the real oracle and tagged with its provenance. The grammar oracle only selects, screens and minimizes. Fuzz statistics count only PG-validated mutants, and every mutant also gets a pgo_lex hash.

- **Status:** in plan (Verification 2: GrammarTools never ground truth; Verification 4: provenance per record, only real-oracle records count); the per-mutant `pgo_lex` hash and the fuzz-statistics rule are design-level details

#### OR-P8 · plan change

> §6.9b: project reduction traces with token spans (or with leaf reductions plus arity) so that associativity is checked.

- **Status:** in plan (Verification 5, Structural: projected reduction traces with token spans equal the oracle's committed traces)

#### OR-P9 · plan change

> §6.4: denominator = 3626 fetching states. Choose token representatives by grouping each state's terminals by table action, across keyword category × label kind × filter-trigger pairs. Add the keyword × name-position matrix.

- **Status:** in plan (Verification 2: the LR-state error suite over the 3,626 fetching states with representatives across keyword categories, label kinds and filter triggers; the keyword × name-position matrix)

#### OR-P10 · plan change

> §6.1/§6.2: use table rule numbering (report number + 1; index 0 is padding) everywhere. ErrorFlags becomes a whitelist of vetted pure helpers.

- **Status:** not in plan: the table rule numbering and the ErrorFlags whitelist are GrammarTools internals the plan does not cover (applied in this design)

#### OR-P11 · plan change

> §4.2 psql emulator: skip empty lines outside quotes and comments, strip a BOM on line 1, count BEGIN/CASE/END only at paren depth 0, add \\sv, \\ef and \\ev to the whole-line set, and handle \\restrict/\\unrestrict.

- **Status:** in plan (Script API, Splitting: BEGIN/CASE/END only at paren depth 0, empty-line and BOM handling, whole-line `\sv`, `\ef`, `\ev`, `\restrict`)

#### OR-P12 · plan change

> §4.7: the capture is compared with the static extraction as an ordered subsequence, after removing psql-internal queries. Install src/test/modules before installcheck. Name capture files by PID plus start time and tolerate a truncated tail.

- **Status:** not in plan: the plan makes the capture build the corpus source and the ground truth for SqlScript (Verification 1, Capture build; Script API) but not the ordered-subsequence comparison, the installation of src/test/modules or the capture-file naming (applied in this design)

#### OR-P13 · plan change

> §4.3: copy specscanner.l exactly, stripping only [ \\t\\r\\f] next to the braces and keeping newlines.

- **Status:** not in plan: isolation-spec extraction is not in the plan, where the capture build supplies the isolation corpus (applied in this design as a cross-check)

#### OR-P14 · plan change

> §5.1: drop the recorded date, move \~src to a sidecar or a function+rule id, and hash long messages and notices.

- **Status:** in plan, partly (Verification 4, Size: long messages stored as hashes); not in plan: dropping the recorded date and the `~src` change (applied in this design)

#### OR-P15 · plan change

> §7: attribute mismatches per statement using \~stmts spans, count whole-script records separately, publish skip, invalid and known-diff counts, and report generated, fuzz and natural corpora as separate strata.

- **Status:** in plan, partly (Verification 5: statistics per stratum with skipped and known-diff counts; Milestones, exit rule: GrammarTools gate sets); not in plan: per-statement attribution and separate whole-script counts (applied in this design)

### Plan alignment

Changes made because the design, even after the review fixes, disagreed with `docs/plan.md`:

- §0, §1.1, §1.2, §1.3, §3.4: the oracle builds the pinned `PG_COMMIT` from `vendor/postgresql/PG_COMMIT` (any clone that contains it) instead of `origin/REL_19_STABLE`, and the stamp check compares against that commit (plan: Context, pinned commit; Solution layout, `vendor/postgresql`; Verification 1, Build)
- §1.3: `gram.output` comes from `make YFLAGS='--report=state,solved'` instead of a separate bison run (plan: Verification 1, Build)
- §1.3, appendix risks: build.sh asserts bison 3.8.2 and flex 2.6.4 instead of relying on the default-reduction behaviour being stable across versions; the tool check includes `flock` and the package list util-linux (plan: Verification 1, Build)
- §1.1, §1.3: the STAMP records the configure flags; the root `.gitattributes` from M0 step 1 is taken as given (plan: Verification 1, Build; M0 step 1)
- §0, §1.1, §1.5, §4.1, §4.7: the capture build is no longer optional: it is built in M0 and is the corpus source, its records carry `backslash_quote` and the client encoding, and regress, isolation, plpgsql, contrib and modules come from the installcheck capture instead of static psql emulation (plan: Verification 1, Capture build; Verification 3, Corpora; M0 steps 5 and 6)
- §1.1, §1.6, §2.1, §2.2, §2.3, §2.5, §2.7: new YYDEBUG trace variant (patch 0002, `with_trace`, `pgo_trace.c`, the canonical trace with token spans and stack heights, its self-test) (plan: Verification 1, YYDEBUG trace variant; Parser, Bison stack-depth accounting; M0 step 5)
- §1.6, §5.1, §6.9: the structural gates compare with the trace build's committed traces, not with the grammar oracle, for operators, set operations, joins and clauses, and the LR stack heights are diffed per shifted token; the trace data is committed under `Data/REL_19/traces/` (plan: Verification 5, Structural; Verification 4, Committed; Parser)
- §2.2, §2.5, §2.6: `lc_messages = 'C'` is pinned per call (plan: Verification 1, Module, pinned settings)
- §2.2, §2.5, §2.6, §5.2: invalid UTF-8 in messages and dumps becomes U+FFFD (plan: Verification 1, Module, Outputs)
- §4.2, §4.4, §4.6: the psql-19 emulator is specified as the product's `Scripting/` emulator, gated against the capture in M9; M0 uses a simple splitter for the docs and the tutorial, extension scripts are cut at their `~stmts` spans and catalog scripts as initdb's single-user `-j` input (plan: Script API; Verification 3, Corpora; Solution layout, tools/OracleRunner; M9)
- §1.5, §4.1, §4.7, §5.1: a pg_dump and the deparse output of the regression database are corpus sources (plan: Verification 3, Corpora)
- §4.7: "before M12" is dropped (the plan has no M12); the TYPE_NAME and PL/pgSQL modes become public in M8 (plan: Verification 1, Capture build; Milestones, M8)
- §0, §2.2, §5.1, §5.3, §6.0, §6.1: `dotnet test` needs neither WSL nor `refs/`; the committed set (`.pgo`, manifest, `known-diffs.tsv`, `report-baseline.json`, `vendor/postgresql/`, the GrammarTools data with the trace data) and the import of everything the tests need (plan: Verification 4)
- §5.1, appendix risks: committed test data stays ≤ 50 MB, with the plan's size rules (plan: Verification 4, Size)
- §5.1, §6.7: fuzz campaigns are committed as seeds plus minimized findings (`fuzz/campaigns.json`, `regressions.pgo`); the fixed-seed token mutants (`fuzz/mutants.pgo`) are the mutant gate set, recorded like the other generated suites; lexical fuzzing against the literal scan.l reference model, with U+0000 and surrogates, is added (plan: Verification 4, Size; Verification 2, token mutants; Verification 5, Fuzzing)
- §5.3: the NOTICE/WARNING comparison covers the `IsPostgresCompatible` list, RecoveryTests require the `S_ok` subtree to equal `S_ok` parsed alone, and the ported `reportErrorPosition` test aid is added (plan: Verification 5)
- §5.3, §7.2: milestone gates allow `known-diffs.tsv` entries, each with an issue (new `issue` column), and M9 empties the file; previously the list had to be empty for the area (plan: Milestones, exit rule)
- §7.2: gate sets are computed by GrammarTools with the plan's exit rule, and the area-to-milestone mapping follows the plan's milestones (SELECT → M2/M3, DML → M4, CREATE/ALTER TABLE → M5; it was SELECT → M4, DML → M5) (plan: Milestones)
- §5.3, §6.9: `~stmts` is report-only until M2, not M4 (plan: Milestones, M2)
- §6.0: GrammarTools' scope: never ground truth, asserts the Established facts, and the plan's list of outputs (plan: Verification 2; Established facts; M0 exit)
- §6.4, §6.7: 499 keywords, not 500 (plan: Established facts)
- §3.4, §3.5, §5.4, §7.3, appendix risks: drift is handled through the pin: `OracleRunner drift` diffs the five grammar files against origin at each milestone start and nightly, and a bump of `PG_COMMIT` is one deliberate commit (plan: Context; Solution layout, Reference copy; Verification 7)
- §7.3, §7.4: before M9 the ratchet covers the records outside completed areas, and a new CI-tiers subsection lists the per-push and nightly work (plan: Verification 7)
- §8: the vectors are also recorded into `vectors.pgo` (plan: M0 step 6)
- Appendix risks: stack-depth accounting is designed in from the M2 spike, not from M3 (plan: Milestones, M2)
- Appendix risks: the licence notice is `THIRD-PARTY-NOTICES.md`, not a notice in the Oracle folder (plan: Licensing and packages)
- §0, §5.1, §6.0, §6.9: project names follow Pg.Syntax (`tests/Pg.Syntax.Tests`, `tests/Pg.Syntax.GrammarTools`, `src/Pg.Syntax/Scripting/`; `PGPARSER_TRACE` becomes `PGSYNTAX_TRACE`); the repository folder in paths and the WSL working directory `$HOME/pgparser` stay (plan: Solution layout; decision log, Pg.Syntax)
- §2.2: the `errsource` examples cite gram.y lines at `PG_COMMIT`: 13578 for the `LIMIT #,#` check and 19367 for `multiple LIMIT clauses not allowed`. The design had 13575, which is no `ereport` line at the pin, and 19370, the last line of that `ereport`, while gcc 15 reports the line where the call starts. The other gram.y citations (924, and 15256 in the review) were checked and are lines at the pin (plan: Context, pinned commit)

### User decisions (2026-11-05)

The user answered the open questions of M0 step 2 ([`../planning/decisions.md`](../planning/decisions.md)). Affecting this document:
- Q4: the corpus replays `pg_dump --schema-only` of the regression database only; `pg_dumpall` is not replayed (§1.5, §4.1; OR-M10).
- Q5: the fixed-seed token mutants (`fuzz/mutants.pgo`, about 20k) are committed in full; larger campaigns as seeds plus minimized findings (§6.7).
- Q6: the `SqlScript` gate and `verify --out` run in the nightly oracle tier (§5.3, §7).

### M0 step 5 findings (2026-11-12)

The oracle was built and run for the first time. What held, and what the real oracle changed in this document (each change is marked "M0 step 5" where it was made):

**Held as designed**
- All three variants build without a compiler warning, in about 45 seconds each. The two patches apply to the pinned commit as written.
- `selftest.sql` passes on all three: the 28 vectors of §8 at top level, in a DO block and in a SQL function, and on the trace build with tracing on. The self-test fails as intended when a vector is wrong (checked by changing one position).
- Bison's tables have the sizes of §0 (6,574 states, 3,477 rules, 547 tokens, 744 nonterminals, `YYLAST` 124,811; 1,455 "resolved as" lines).
- The canonical trace of §1.6 needed no change. The grammar oracle reproduces it line by line.

**Changed**
- §0, §6.0, §6.5: the site counts are stated precisely (94 check sites; the seven textual `parser_yyerror` include the `#define` and `base_yyerror`; one `elog(ERROR)`).
- §1.1 to §1.5: the listings are now the files of `tools/oracle`, checked by `sync_listings.py`. `capture.sh` and `deparse.sql` are written and listed; the capture cluster's superuser and socket directory changed so that every suite passes; `oracle.sh artifact` was added.
- §3.2, §3.5: artefacts come through `oracle.sh artifact`; the command table lists what exists.
- §6.0 to §6.6: "As built" paragraphs describe GrammarTools as implemented, with the results on the real oracle. The LR-state suite's grouping changed (the literal reading gives 610,380 inputs), the action-timing suite will start from the recorded spec tests, and two rules turned out to have no accepted sentence.

**Not yet run or built** (at the end of step 5; see the step 6 findings below): `pgo_bench` beyond a smoke call; the driver's crash protocol (§3.4); everything of §4, §5 and §7.

### M0 step 6 findings (2026-12-03)

The corpus was extracted and recorded, the documents' vectors were checked, and the reporting was started. Each change is marked "M0 step 6" where it was made.

**The pin moved to the release.** Upstream tagged `REL_19_0` on 2026-11-16. gram.y, scan.l, parser.c, kwlist.h and psqlscan.l are byte-identical to the earlier pin, so the user decided to re-pin before anything was recorded. The three builds were rebuilt, the grammar import gave the same tables, and the grammar oracle agreed again with PostgreSQL on the 72,304 generated inputs. `OracleRunner drift` now does the comparison.
- After the tag, `REL_19_STABLE` gained a `check_stack_depth()` call in `exprLocation` (nodeFuncs.c). It is not in 19.0. It will be in 19.1, and it can change what a deeply nested expression reports where gram.y asks for its location.

**Held as designed**
- The `.pgo` format, the manifest, the self-consistency checks and the crash protocol.
- The capture as the corpus source: every suite passes, and its inputs replay on the pristine build without an override.
- **Every vector of the documents**: all 600 tests of the grammar spec, the 190 lexer vectors that can reach PostgreSQL, the 28 vectors of §8 and the 66 inputs of the tree design's vectors have PostgreSQL's outcome, and its message, SQLSTATE and position where they state them. No expectation had to be corrected. The three open points of the grammar spec were asked directly, and the chunks are right.
- The grammar oracle: bison's own trace of each of the 169,352 stored records equals the grammar oracle's, line by line, on the natural corpus, the mutants and the vectors as on the generated suites.

**Changed or decided while building** (Claude's choices, see `docs/planning/decisions.md`, "M0 step 6")
- §3.4, §3.5: the crash protocol as built and tested; the command tables.
- §4.7: files per test, one owner per input, neutral names, the first corpus.
- §5.1, §5.3, §5.4: one `~lex` hash, no `~tree`, generator specs, files read from the repository; a statement location can be −1.
- §6.5: the suite from recordings; one check site of gram.y is dead code.
- §6.7: the mutant gate set.
- §7.2: the milestone map (approved by the user on 2026-12-04) and how a gate set is computed.
- §7.4: the report and the ratchet as far as M0 can measure.

**Not built in M0**, because it needs the C# lexer or parser: the comparing tests of §5.3, the screening and the larger campaigns of §6.7, `regressions.pgo`, `explain`, `minimize`, `adopt`, `bench`, triage and `trend.csv` (§7.3), and `verify --out`. `lexer.pgo` holds the lexer vectors; mining the corpus for further token forms is left to M1.

**Not verified**: the nightly workflow and the Linux host of OracleRunner have never run.

### M1 findings (2026-12-04)

The lexer exists, so the oracle is used against it for the first time. Additions and one repair:

- **`oracle.sh start` kept its own lock.** A server started through `start` inherited the lock's file descriptor and held the lock for as long as it ran; every later call then waited 300 seconds and failed. Until M1 every server had been started by a build, which takes another path. Fixed with `9>&-` on the `pg_ctl` call.
- **`pgo_lex_pl`** (`oracle.sh lexpl`, `OracleClient.LexPlpgsqlAsync`, `parse --plpgsql`): the canonical dump of `core_yylex` over PL/pgSQL's reserved keywords, as pl_scanner.c initializes the scanner. The module includes the generated `pl_reserved_kwlist_d.h`, gives the keywords token codes of its own above gram.h's, and names them `K_WORD`. `pgo_lex_stream` takes the stream (core, base, PL) as a number.
- **`fuzz lexer`**: the inputs of `LexerFuzzInputs` in batches of 50,000; the hashes of both streams are compared with the lexer's, the core stream also with the scan.l model's. `--record n` writes the first n inputs as `fuzz/lexer.pgo`; `--keywords plpgsql` runs the campaign over PL/pgSQL's keyword list instead. `fuzz/campaigns.json` has one line per committed campaign.
- **`bench`**: `pgo_bench` over the natural corpus in one batch, and beside it the lexer's throughput on the same texts.
- **`report`** lexes every record and counts those whose two token streams are PostgreSQL's: `agree.tokens` in `report-baseline.json`, per stratum. `known-diffs.tsv` is still empty.
- **`grammar import`** also stores scan.l and pl_reserved_kwlist.h (`Data/REL_19/*.gz`), read from the pinned commit of the clone: the lexer's reference model works on them where no clone exists.
- The corpus has 180,323 records (`fuzz/lexer.pgo` added); the grammar oracle agrees with bison's trace on all 179,124 stored ones.
- A-01 was asked of PostgreSQL through `oracle.sh sql` with `pgo_parse_one` and `repeat()`: the inputs of 512 MiB are built inside the server, so they need no batch file.

**Not verified**: the Linux host of OracleRunner has never run. The nightly workflow never ran either; it is removed, because the user dropped the self-hosted runner on 2026-12-04.

**CI during M1**: two runs failed, both on the Windows leg and both in `LexerScalingTests`. One was the test's fault (it counted the pool's working buffer when memory was short), the other the lexer's (quadratic time on operator characters between comments; lexer.md, "M1 findings"). `gh run view` answered HTTP 502 for these runs; the job's log is also reachable as `gh api repos/Brar/Pg.Syntax/commits/<sha>/check-runs` and then `gh api --allow-escape-sequences repos/Brar/Pg.Syntax/actions/jobs/<id>/logs`.

---

Baseline rendered by `tools/planning/m0_step2.py render`; review items applied by hand.
