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
