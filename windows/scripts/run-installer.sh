#!/usr/bin/env bash
# Runs the Windows edition of the installer (carplay-advanced-windows.sh) under Git for Windows' bash, with Git's own ssh first
# on PATH (not C:\Windows\System32\OpenSSH), and keeps a log of the whole run.
#   bash run-installer.sh <action> [installer options...]
# Set by the app: CPA_DATA (Windows path of the data folder: Backups\, Logs\, Snapshots\).
export PATH="/usr/bin:/mingw64/bin:$PATH"
me=$(cygpath -u "$0")
tools=${me%/*}
root=${tools%/*}
data=$(cygpath -u "${CPA_DATA:?CPA_DATA is not set}")
cd "$root/repo" || { echo "ERROR: the installer files are missing ($root/repo)"; exit 1; }
mkdir -p "$data/Logs" "$data/Backups"
export CPA_LOCAL_BACKUPS="$data/Backups"
log="$data/Logs/$(date +%Y%m%d-%H%M%S)-$1.log"
echo "(This run is logged to Logs\\${log##*/})"
sh ./carplay-advanced-windows.sh "$@" 2>&1 | tee "$log"
rc=${PIPESTATUS[0]}
echo "(exit code $rc)"
exit "$rc"
