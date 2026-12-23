#!/bin/ksh
# uninstall.sh - remove the Apex daemon and leave everything else exactly as it was.
#
# It removes ONLY our tagged start line from the boot script (it does NOT restore the whole file from
# backup, so any later change by the CarPlay plugin or anything else is preserved), stops the daemon,
# and deletes our data dir.
#
#   ssh root@169.254.199.99 'ksh -s' < uninstall.sh
set -u
D=${APEX_DIR:-/var/opt/hmi/data/rw/apexcluster}
BOOT=${APEX_BOOT:-/bin/start_screen.sh}
BIN=apexd
TAG="apex-cluster start (remove to uninstall)"
say() { echo "apex-uninstall: $*"; }

# 1. stop a running daemon (best effort)
pid=""
if command -v pidin >/dev/null 2>&1; then
  pid=$(pidin -p $BIN 2>/dev/null | grep $BIN | head -1 | awk '{print $1}' 2>/dev/null)
  [ -n "${pid:-}" ] && kill "$pid" 2>/dev/null && say "stopped $BIN (pid $pid)"
fi
[ -z "${pid:-}" ] && say "no running $BIN found (that is fine)"

# 2. remove ONLY our tagged line from the boot script; touch nothing else in it
if [ -f "$BOOT" ] && grep -q "$TAG" "$BOOT" 2>/dev/null; then
  tmp="$BOOT.apextmp.$$"
  grep -v "$TAG" "$BOOT" > "$tmp" && cat "$tmp" > "$BOOT" && rm -f "$tmp" \
    && say "removed our start line from $BOOT (nothing else changed)" \
    || { rm -f "$tmp"; say "could not edit $BOOT; our line left in place"; }
else
  say "no apex line in $BOOT (nothing to remove)"
fi

# 3. remove our files (our dir only)
[ -d "$D" ] && rm -rf "$D" && say "removed $D"
say "done. Only Apex was removed; the rest of the head unit is untouched. Restart to be sure."
