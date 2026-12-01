#!/usr/bin/env bash
# Sets the cluster layout the directions are drawn with: the plugin's switch file hud_layout on the head unit.
#   bash tools/hu-cluster-layout.sh 6wb|6wa|auto [root@169.254.199.99]
# 6wb / 6wa: always that layout. auto: removes the file (the plugin measures the cluster itself).
# Only this one file in the plugin's switch folder is written; it is read at the start of every CarPlay connection (mm-ipod)
# and every HMI start, so reconnect CarPlay afterwards. Uninstall removes the switch folder with the rest.
export PATH="/usr/bin:/mingw64/bin:$PATH"
set -u -o pipefail
LAYOUT=${1:-}
HOST=${2:-root@169.254.199.99}
SSH_PASSWORD=${CPA_SSH_PASSWORD:-'ts&SK412'}
AUTH_OPTS=${CPA_SSH_AUTH_OPTS:--o PreferredAuthentications=keyboard-interactive,password}
DIR=${CPA_SWITCH_DIR:-/var/opt/hmi/data/rw/carplaymenu}   # tests: another folder
SSH=${CPA_SSH_BIN:-ssh}                                      # tests: a stand-in
die() { echo; echo "  ERROR: $*" >&2; exit 1; }
case "$LAYOUT" in 6wb|6wa|auto) ;; *) die 'Usage: hu-cluster-layout.sh 6wb|6wa|auto [root@host]' ;; esac

WORK=$(mktemp -d /tmp/cpalayout.XXXXXX) || die 'Cannot create a temporary folder.'
trap 'rm -rf "$WORK"' 0
cat > "$WORK/askpass" <<'ASKPASS'
#!/bin/sh
printf '%s\n' "$CPA_ASKPASS_PASSWORD"
ASKPASS
chmod 700 "$WORK/askpass"
# shellcheck disable=SC2086
remote() {
    env CPA_ASKPASS_PASSWORD="$SSH_PASSWORD" SSH_ASKPASS="$WORK/askpass" SSH_ASKPASS_REQUIRE=force DISPLAY=none \
        "$SSH" -o LogLevel=ERROR $AUTH_OPTS -o NumberOfPasswordPrompts=1 -o StrictHostKeyChecking=accept-new \
        -o HostKeyAlgorithms=+ssh-rsa -o ConnectTimeout=15 ${CPA_SSH_OPTS:-} "$HOST" "$1" < /dev/null
}

echo "==> Cluster layout: $LAYOUT"
node=$(remote 'uname -n' | tr -d '\r') || die "Cannot log in to $HOST (SSH enabled? password right?)."
case "$node" in
    hu-omap|hu-omap.*) ON= ;;
    hu-jacinto|hu-jacinto.*) ON='on -f hu-omap ' ;;
    *) if [ -n "${CPA_ALLOW_ANY_NODE:-}" ]; then ON=; else die "Unexpected node '$node'; expected an NBT Evo."; fi ;;
esac
remote "${ON}/bin/ksh -c '[ -d $DIR ]'" || die "$DIR is not there: install CarPlay Advanced first."
if [ "$LAYOUT" = auto ]; then
    remote "${ON}/bin/ksh -c 'rm -f $DIR/hud_layout'" || die 'Could not remove the switch file.'
    remote "${ON}/bin/ksh -c '[ ! -f $DIR/hud_layout ]'" || die 'The switch file is still there.'
    echo "  Removed $DIR/hud_layout: the plugin measures the cluster itself again."
else
    remote "${ON}/bin/ksh -c 'echo $LAYOUT > $DIR/hud_layout'" || die 'Could not write the switch file.'
    got=$(remote "${ON}/bin/cat $DIR/hud_layout" | tr -d '\r\n') || die 'Could not read the switch file back.'
    [ "$got" = "$LAYOUT" ] || die "The switch file reads '$got', not '$LAYOUT'."
    echo "  $DIR/hud_layout = $LAYOUT (checked)."
fi
echo
echo '  DONE. Reconnect CarPlay (unplug and plug in the iPhone, or reconnect wireless CarPlay), then start a route.'
exit 0
