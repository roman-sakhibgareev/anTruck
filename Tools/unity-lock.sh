#!/usr/bin/env bash
# Cross-session lock for the Unity editor of this project. See Docs/Design/UNITY_LOCK.md.
#
#   bash Tools/unity-lock.sh acquire <label> [--wait SEC] [--ttl MIN]   hold across a sequence
#   bash Tools/unity-lock.sh release <label>                            (--force breaks anyone's lock)
#   bash Tools/unity-lock.sh status
#   bash Tools/unity-lock.sh run <label> [--wait SEC] -- <command...>   lock for ONE command
#
# Lock = directory Temp/UnityLock (mkdir is atomic) with an 'info' file. Temp/ is gitignored.
# Same label re-acquiring is allowed (re-entrant, refreshes the lease), so `run` inside an
# acquired sequence just works.  Stale: lease expired (acquire), or owner pid gone / >60 min (run).
set -u
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
LOCK="$ROOT/Temp/UnityLock"
INFO="$LOCK/info"
mkdir -p "$ROOT/Temp"

now() { date +%s; }
field() { sed -n "s/^$1=//p" "$INFO" 2>/dev/null | head -1; }

# 0 = lock is held by someone live, 1 = free/stale (and removed)
holder_alive() {
  [ -d "$LOCK" ] || return 1
  if [ ! -f "$INFO" ]; then   # creator is between mkdir and writing info
    local age=$(( $(now) - $(stat -c %Y "$LOCK" 2>/dev/null || echo 0) ))
    [ "$age" -lt 15 ] && return 0
    rm -rf "$LOCK"; return 1
  fi
  local pid mode exp since
  pid=$(field pid); mode=$(field mode); exp=$(field expires); since=$(field since)
  if [ "$mode" = run ]; then
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null && [ $(( $(now) - ${since:-0} )) -lt 3600 ]; then return 0; fi
  else
    [ "${exp:-0}" -gt "$(now)" ] && return 0
  fi
  echo "[unity-lock] breaking stale lock of '$(field owner)' ($(field cmd))" >&2
  rm -rf "$LOCK"; return 1
}

write_info() { # label mode ttlmin cmd
  local t=$(now)
  { echo "owner=$1"; echo "mode=$2"; echo "pid=$$"; echo "since=${SINCE:-$t}"
    echo "expires=$(( t + $3 * 60 ))"; echo "cmd=$4"; } > "$INFO.tmp" && mv -f "$INFO.tmp" "$INFO"
}

try_take() { # label mode ttl cmd ; returns 0 on success
  if [ -d "$LOCK" ] && [ "$(field owner)" = "$1" ]; then SINCE=$(field since); write_info "$1" "$2" "$3" "$4"; return 0; fi
  holder_alive && return 1
  if mkdir "$LOCK" 2>/dev/null; then SINCE=; write_info "$1" "$2" "$3" "$4"; return 0; fi
  return 1
}

wait_take() { # label mode ttl cmd waitsec
  local deadline=$(( $(now) + $5 )) shown=0
  until try_take "$1" "$2" "$3" "$4"; do
    if [ "$(now)" -ge "$deadline" ]; then
      echo "[unity-lock] TIMEOUT after $5 s; held by '$(field owner)' since $(date -d @"$(field since)" +%T 2>/dev/null) running: $(field cmd)" >&2
      return 1
    fi
    if [ $shown -eq 0 ] || [ $(( $(now) % 30 )) -eq 0 ]; then
      echo "[unity-lock] waiting: Unity is in use by '$(field owner)' ($(field cmd)); $(( deadline - $(now) )) s left" >&2; shown=1
    fi
    sleep 2
  done
}

cmd="${1:-status}"; shift || true
case "$cmd" in
  acquire)
    label="${1:?label required}"; shift
    wait=900; ttl=20
    while [ $# -gt 0 ]; do case "$1" in --wait) wait=$2; shift 2;; --ttl) ttl=$2; shift 2;; *) shift;; esac; done
    wait_take "$label" held "$ttl" "sequence (acquire)" "$wait" || exit 2
    echo "[unity-lock] acquired by '$label' (lease $ttl min; re-run acquire to extend, release when done)";;
  release)
    label="${1:-}"; force=0; [ "${2:-}" = --force ] && force=1; [ "$label" = --force ] && { force=1; label=; }
    [ -d "$LOCK" ] || { echo "[unity-lock] not locked"; exit 0; }
    if [ $force -eq 1 ] || [ "$(field owner)" = "$label" ]; then rm -rf "$LOCK"; echo "[unity-lock] released"
    else echo "[unity-lock] held by '$(field owner)', not '$label' (use --force to break)" >&2; exit 3; fi;;
  status)
    if holder_alive; then
      echo "LOCKED by '$(field owner)' mode=$(field mode) since $(date -d @"$(field since)" +%T) lease-left=$(( $(field expires) - $(now) ))s cmd: $(field cmd)"
    else echo "FREE"; fi;;
  run)
    label="${1:?label required}"; shift
    wait=900
    while [ $# -gt 0 ] && [ "$1" != -- ]; do case "$1" in --wait) wait=$2; shift 2;; *) shift;; esac; done
    [ "${1:-}" = -- ] && shift
    [ $# -gt 0 ] || { echo "no command" >&2; exit 64; }
    if [ -d "$LOCK" ] && [ "$(field owner)" = "$label" ] && [ "$(field mode)" = held ]; then
      "$@"; exit $?   # inside own acquired sequence: just run, keep lock
    fi
    wait_take "$label" run 60 "$*" "$wait" || exit 2
    trap 'rm -rf "$LOCK"' EXIT
    "$@"; exit $?;;
  *) echo "usage: acquire|release|status|run (see header)" >&2; exit 64;;
esac
