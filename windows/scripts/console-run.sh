#!/usr/bin/env bash
# Runs an installer action in its own console window, for the steps that ask you questions (HUD probe).
#   bash console-run.sh <action> [installer options...]
tools=$(cd "$(dirname "$(cygpath -u "$0")")" && pwd)
bash "$tools/run-installer.sh" "$@"
echo
read -r -p 'Finished. Press Enter to close this window. ' _
