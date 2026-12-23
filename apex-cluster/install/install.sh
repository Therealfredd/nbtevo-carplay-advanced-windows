#!/bin/ksh
# install.sh - place the Apex daemon on an NBT Evo head unit, reversibly.
#
# PLACEHOLDER / UNVERIFIED. The working car-side path is Apex built INTO the CarPlay plugin, which
# already has the MOST link, the learned HUDTerminal handles and the navigation-priority gate (see
# README and most_sink.h) - a standalone daemon cannot send to the cluster. This script installs the
# daemon shell only, for when a build can send; it draws nothing until PluginTransport is wired.
#
# It REFUSES TO APPLY until you confirm the on-car sniff has been done, by setting
# APEX_SNIFF_CONFIRMED=1. Without --apply it only prints the plan.
#
#   # from the PC, after staging apexd to the head unit (install/apex-windows.sh does this):
#   ssh root@169.254.199.99 APEX_SNIFF_CONFIRMED=1 'ksh -s' < install.sh            # dry run
#   ssh root@169.254.199.99 APEX_SNIFF_CONFIRMED=1 'ksh -s' < install.sh --apply    # apply
set -u
APPLY=0; [ "${1:-}" = "--apply" ] && APPLY=1

D=${APEX_DIR:-/var/opt/hmi/data/rw/apexcluster}   # our data dir
BOOT=${APEX_BOOT:-/bin/start_screen.sh}           # the boot script we add one line to
SRC=${APEX_SRC:-/dev/shmem/apexd}                 # where the wrapper staged the binary (RAM)
BIN=apexd
TAG="# apex-cluster start (remove to uninstall)"
DISABLE=$D/disabled
BK=$D/backup

say() { echo "apex-install: $*"; }

# refuse to apply until the sniff is confirmed
if [ $APPLY -eq 1 ] && [ "${APEX_SNIFF_CONFIRMED:-0}" != "1" ]; then
  say "REFUSING to apply: the on-car sniff is not confirmed (set APEX_SNIFF_CONFIRMED=1)."
  say "See docs/on-car-sniff.md. Nothing changed."
  exit 2
fi

# checks (read-only)
[ "$(id -u 2>/dev/null)" = "0" ] || { say "must run as root on the head unit"; exit 1; }
[ -f "$SRC" ] || { say "staged binary not found at $SRC - stage it first (see apex-windows.sh)"; exit 1; }
[ -f "$BOOT" ] || { say "boot script $BOOT not found (ASSUMED path); stopping to stay safe"; exit 1; }

START_LINE="[ -x $D/$BIN ] && [ ! -f $DISABLE ] && $D/$BIN >/dev/null 2>&1 &   $TAG"

if [ $APPLY -eq 0 ]; then
  say "PLAN (dry run; nothing changed):"
  say "  mkdir -p $D $BK"
  say "  copy $BOOT -> $BK/$(basename "$BOOT").orig (reference only; uninstall does NOT restore it wholesale)"
  say "  copy $SRC -> $D/$BIN"
  say "  append one tagged, removable line to $BOOT:"
  say "    $START_LINE"
  say "  (the line backgrounds the daemon with & so it cannot block boot, and skips it if $DISABLE exists)"
  say "Re-run with --apply and APEX_SNIFF_CONFIRMED=1 to make these changes. uninstall.sh reverses them."
  exit 0
fi

# apply, backing up a reference copy before any change
mkdir -p "$D" "$BK" || { say "cannot make $D"; exit 1; }
[ -f "$BK/$(basename "$BOOT").orig" ] || cp "$BOOT" "$BK/$(basename "$BOOT").orig"
cp "$SRC" "$D/$BIN" && chmod 755 "$D/$BIN" || { say "copy of $BIN failed; aborting"; exit 1; }
say "installed $D/$BIN"
if grep -q "$TAG" "$BOOT" 2>/dev/null; then
  say "start line already present; left as is"
else
  printf '%s\n' "$START_LINE" >> "$BOOT" \
    && say "added start line to $BOOT" \
    || say "could not edit $BOOT (it may be read-only; see boot.sh's relink note)"
fi
say "done. Restart the head unit to start the daemon. uninstall.sh removes it cleanly."
