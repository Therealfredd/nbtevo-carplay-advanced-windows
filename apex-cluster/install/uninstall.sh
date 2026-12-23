#!/bin/ksh
# uninstall.sh - remove the Apex daemon and put the head unit back as it was.
#
# ASSUMED / UNVERIFIED on a real NBT Evo (see install.sh). Reverses install.sh: stops the daemon,
# removes the start line, restores the backed-up boot script, and deletes our data dir.
#
#   ssh root@169.254.199.99 'ksh -s' < uninstall.sh
set -u
D=${APEX_DIR:-/var/opt/hmi/data/rw/apexcluster}
BOOT=${APEX_BOOT:-/bin/start_screen.sh}
BIN=apexd
TAG="apex-cluster start (remove to uninstall)"
BK=$D/backup
say() { echo "apex-uninstall: $*"; }

# 1. stop a running daemon (best effort)
if command -v pidin >/dev/null 2>&1; then
  pid=$(pidin -p $BIN 2>/dev/null | grep $BIN | head -1 | awk '{print $1}' 2>/dev/null)
  [ -n "${pid:-}" ] && kill $pid 2>/dev/null && say "stopped $BIN (pid $pid)"
fi
[ -z "${pid:-}" ] && say "no running $BIN found (that is fine)"

# 2. restore the boot script from backup if we have it; else just strip our tagged line
if [ -f $BK/$(basename $BOOT).orig ]; then
  cp $BK/$(basename $BOOT).orig $BOOT && say "restored $BOOT from backup"
elif grep -q "$TAG" $BOOT 2>/dev/null; then
  grep -v "$TAG" $BOOT > $BOOT.apextmp && cat $BOOT.apextmp > $BOOT && rm -f $BOOT.apextmp \
    && say "removed the start line from $BOOT"
else
  say "nothing to change in $BOOT"
fi

# 3. remove our files
[ -d $D ] && rm -rf $D && say "removed $D"
say "done. The head unit is back as it was. Restart to be sure the daemon is not running."
