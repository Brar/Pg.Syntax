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
