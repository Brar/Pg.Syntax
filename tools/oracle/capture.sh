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
