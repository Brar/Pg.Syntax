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
