#!/bin/ksh
# install.sh - put the Apex daemon on an NBT Evo head unit, reversibly.
#
# ASSUMED / UNVERIFIED on a real NBT Evo. It mirrors the safety pattern of the nbtevo plugin
# (back up every file before changing it, a start hook that is a single removable line, a bootloop
# guard), but the head-unit paths, the start mechanism and the daemon's MOST transport are NOT
# confirmed on the car. Run only after the on-car sniff (docs/on-car-sniff.md) and a review. It
# writes nothing to the car until you pass --apply; by default it prints the plan (dry run).
#
#   ssh root@169.254.199.99 'ksh -s' < install.sh            # dry run: show the plan
#   ssh root@169.254.199.99 'ksh -s' < install.sh --apply    # do it
set -u
APPLY=0; [ "${1:-}" = "--apply" ] && APPLY=1

D=${APEX_DIR:-/var/opt/hmi/data/rw/apexcluster}         # our data dir (RAM-backed links aside)
BOOT=${APEX_BOOT:-/bin/start_screen.sh}                 # the boot script we add one line to
BIN=apexd                                               # the daemon binary (built by build.sh)
TAG="# apex-cluster start (remove to uninstall)"
BK=$D/backup

say() { echo "apex-install: $*"; }
plan() { say "PLAN: $*"; }

# 1. checks (read-only)
[ "$(id -u 2>/dev/null)" = "0" ] || { say "must run as root on the head unit"; exit 1; }
[ -f ./$BIN ] || { say "no ./$BIN here - build it first (see build.sh); UNVERIFIED cross-compile"; exit 1; }
[ -f $BOOT ] || { say "boot script $BOOT not found (ASSUMED path); stopping to stay safe"; exit 1; }

if [ $APPLY -eq 0 ]; then
  plan "mkdir -p $D $BK"
  plan "back up $BOOT -> $BK/$(basename $BOOT).orig (only if not already backed up)"
  plan "copy ./$BIN -> $D/$BIN"
  plan "add one line to $BOOT to start the daemon at boot (tagged, removable):"
  plan "    [ -x $D/$BIN ] && $D/$BIN >/dev/null 2>&1 &   $TAG"
  say  "dry run only. Re-run with --apply to make these changes. uninstall.sh reverses them."
  exit 0
fi

# 2. apply, backing up before any change
mkdir -p $D $BK || { say "cannot make $D"; exit 1; }
[ -f $BK/$(basename $BOOT).orig ] || cp $BOOT $BK/$(basename $BOOT).orig || { say "backup failed; aborting"; exit 1; }
say "backed up $BOOT -> $BK/$(basename $BOOT).orig"
cp ./$BIN $D/$BIN && chmod 755 $D/$BIN || { say "copy of $BIN failed; aborting"; exit 1; }
say "installed $D/$BIN"

# add the start line once (idempotent)
if grep -q "$TAG" $BOOT 2>/dev/null; then
  say "start line already present; left as is"
else
  printf '[ -x %s ] && %s >/dev/null 2>&1 &   %s\n' "$D/$BIN" "$D/$BIN" "$TAG" >> $BOOT \
    && say "added start line to $BOOT" || say "could not edit $BOOT (it may be read-only; see boot.sh's relink note)"
fi
say "done. Restart the head unit to start the daemon. uninstall.sh puts $BOOT back and removes $D."
