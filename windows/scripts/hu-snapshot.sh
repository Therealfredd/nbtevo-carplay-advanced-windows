#!/usr/bin/env bash
# Read-only snapshot of the NBT Evo head unit to <data folder>\Snapshots\<time>-<label>\ on this PC.
#   bash hu-snapshot.sh <label> [root@169.254.199.99]
# One SSH login streams every file (hu-snapshot-remote.ksh, run on hu-omap from /dev/shmem, which is RAM: nothing is written to the
# head unit's disks); the app itself (CPA_EXE --parse-snapshot) checks each file's size and records its SHA-256.
# Login: as the installer (askpass with the head unit's root password; CPA_SSH_PASSWORD overrides it).
export PATH="/usr/bin:/mingw64/bin:$PATH"
set -u
LABEL=${1:-snapshot}
HOST=${2:-root@169.254.199.99}
SSH_PASSWORD=${CPA_SSH_PASSWORD:-'ts&SK412'}
RTMP=${CPA_REMOTE_TMP:-/dev/shmem}                 # tests: another folder
RSH=${CPA_REMOTE_SHELL:-/bin/ksh}                  # tests: another shell
AUTH_OPTS=${CPA_SSH_AUTH_OPTS:--o PreferredAuthentications=keyboard-interactive,password}

tools=$(cd "$(dirname "$(cygpath -u "$0")")" && pwd)
die() { echo; echo "  ERROR: $*" >&2; exit 1; }
[ -n "${CPA_EXE:-}" ] && [ -n "${CPA_DATA:-}" ] || die 'Run this from the CarPlay Advanced app (CPA_EXE and CPA_DATA are not set).'
data=$(cygpath -u "$CPA_DATA")

WORK=$(mktemp -d /tmp/cpasnap.XXXXXX) || die 'Cannot create a temporary folder.'
trap 'rm -rf "$WORK"' 0
cat > "$WORK/askpass" <<'ASKPASS'
#!/bin/sh
printf '%s\n' "$CPA_ASKPASS_PASSWORD"
ASKPASS
chmod 700 "$WORK/askpass"
# shellcheck disable=SC2086
remote() {
    env CPA_ASKPASS_PASSWORD="$SSH_PASSWORD" SSH_ASKPASS="$WORK/askpass" SSH_ASKPASS_REQUIRE=force DISPLAY=none \
        ssh -o LogLevel=ERROR $AUTH_OPTS -o NumberOfPasswordPrompts=1 -o StrictHostKeyChecking=accept-new \
        -o HostKeyAlgorithms=+ssh-rsa -o ConnectTimeout=15 ${CPA_SSH_OPTS:-} "$HOST" "$1"
}

stamp=$(date +%Y%m%d-%H%M%S)
OUT="$data/Snapshots/$stamp-$LABEL"
echo "Head unit snapshot (read only) -> Snapshots\\$stamp-$LABEL"

echo '==> Connecting'
remote true < /dev/null || die "Cannot log in to $HOST (SSH enabled? password right?)."
node=$(remote 'uname -n' < /dev/null | tr -d '\r') || die 'The head unit does not answer.'
case "$node" in
    hu-omap|hu-omap.*) ON= ;;
    hu-jacinto|hu-jacinto.*) ON='on -f hu-omap ' ;;
    *) if [ -n "${CPA_ALLOW_ANY_NODE:-}" ]; then ON=; else die "Unexpected node '$node'; expected an NBT Evo (hu-jacinto or hu-omap)."; fi ;;
esac
echo "  Connected to $node."

echo '==> Sending the read-only snapshot helper to the head unit RAM (/dev/shmem)'
RSCRIPT=$RTMP/cpa-snapshot.ksh
remote "${ON}$RSH -c 'cat > $RSCRIPT'" < "$tools/hu-snapshot-remote.ksh" || die 'Upload of the helper failed.'
remote "${ON}/bin/cat $RSCRIPT" < /dev/null | cmp -s - "$tools/hu-snapshot-remote.ksh" || die 'The helper arrived damaged.'
echo '  Helper checked.'

echo '==> Copying (this can take a few minutes; nothing on the head unit is changed)'
mkdir -p "$OUT" || die "Cannot create $OUT"
# "| cat |": Git's ssh writing straight into a native Windows program hangs; through Git's own cat it does not.
remote "${CPA_TEST_ROOT:+CPA_ROOT=$CPA_TEST_ROOT }${ON}$RSH $RSCRIPT" < /dev/null 2> "$WORK/remote.err" \
    | cat | "$(cygpath -u "$CPA_EXE")" --parse-snapshot "$(cygpath -w "$OUT")"
rcs=("${PIPESTATUS[@]}")
rcs=("${rcs[0]}" "${rcs[2]}")                       # ssh, parser
remote "${ON}/bin/rm -f $RSCRIPT" < /dev/null > /dev/null 2>&1 || echo "  Note: $RSCRIPT is left in the head unit RAM (gone at the next restart)."
if [ -s "$WORK/remote.err" ]; then
    cp "$WORK/remote.err" "$OUT/head-unit-messages.txt"
    echo "  Note: the head unit printed messages (saved in head-unit-messages.txt):"
    sed -n '1,10p' "$WORK/remote.err" | sed 's/^/    /'
fi
if [ "${rcs[1]}" -ne 0 ] || [ ! -f "$OUT/COMPLETE" ]; then
    mv "$OUT" "$OUT-INCOMPLETE" 2>/dev/null || :
    die "The snapshot is incomplete (saved as $stamp-$LABEL-INCOMPLETE; do not rely on it). Run it again."
fi
[ "${rcs[0]}" -eq 0 ] || echo "  Note: ssh ended with code ${rcs[0]}, but the stream arrived whole."
echo
echo "  DONE: snapshot complete in Snapshots\\$stamp-$LABEL"
echo "  Keep this folder. Copy it to a USB stick or cloud drive as well."
exit 0
