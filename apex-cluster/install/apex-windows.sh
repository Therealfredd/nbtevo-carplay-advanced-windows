#!/usr/bin/env bash
# apex-windows.sh - the Windows-side driver, in the style of the nbtevo repo's
# carplay-advanced-windows.sh: runs under Git for Windows' bash, stages the daemon to the head unit
# over the ENET cable, then runs install.sh there. (A packaged .exe GUI, as the nbtevo repo ships
# separately, is a later step; this is the installer it would wrap.)
#
# PLACEHOLDER / UNVERIFIED on a real car, and it REFUSES TO APPLY until the on-car sniff is confirmed.
#
#   ./apex-windows.sh                      # checks + dry run (changes nothing)
#   APEX_SNIFF_CONFIRMED=1 ./apex-windows.sh --apply   # stage + install
set -euo pipefail
HOST=${APEX_HOST:-169.254.199.99}
USER=${APEX_USER:-root}
SRC=${APEX_BIN:-./apexd}                 # the head-unit build of the daemon (cross-compiled)
STAGE=${APEX_SRC:-/dev/shmem/apexd}      # RAM path on the head unit; install.sh reads it
HERE=$(cd "$(dirname "$0")" && pwd)
APPLY=0; [ "${1:-}" = "--apply" ] && APPLY=1
say() { echo "apex-windows: $*"; }

# 1. prerequisites (Git for Windows provides ssh/scp)
for t in ssh scp; do command -v "$t" >/dev/null 2>&1 || { say "missing '$t' (install Git for Windows)"; exit 1; }; done
say "checking the car at $HOST:22 ..."
if ! ssh -o BatchMode=no -o ConnectTimeout=5 "$USER@$HOST" true 2>/dev/null; then
  say "cannot reach the head unit (ENET cable? SSH enabled with bavarian-ssh-client?)"; exit 1
fi

# 2. refuse to apply until the sniff is confirmed
if [ $APPLY -eq 1 ] && [ "${APEX_SNIFF_CONFIRMED:-0}" != "1" ]; then
  say "REFUSING to apply: run the on-car sniff first (docs/on-car-sniff.md), then set APEX_SNIFF_CONFIRMED=1."
  exit 2
fi

if [ $APPLY -eq 0 ]; then
  say "DRY RUN (nothing changed). Would:"
  say "  1. scp $SRC -> $USER@$HOST:$STAGE"
  say "  2. ssh ... APEX_SNIFF_CONFIRMED=1 ksh -s < install.sh --apply"
  say "Running the remote dry run now:"
  ssh "$USER@$HOST" 'ksh -s' < "$HERE/install.sh"
  exit 0
fi

# 3. stage the binary first (this is what a piped install alone cannot do), then install
[ -f "$SRC" ] || { say "no $SRC - cross-compile the daemon for the head unit first"; exit 1; }
say "staging $SRC -> $HOST:$STAGE"
scp "$SRC" "$USER@$HOST:$STAGE"
say "running install.sh on the head unit"
ssh "$USER@$HOST" "APEX_SNIFF_CONFIRMED=1 APEX_SRC=$STAGE ksh -s" < "$HERE/install.sh" --apply
say "done. uninstall with:  ssh $USER@$HOST 'ksh -s' < $HERE/uninstall.sh"
