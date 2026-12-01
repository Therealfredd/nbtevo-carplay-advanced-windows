#!/usr/bin/env bash
# How the Windows app runs a helper script: no terminal (stdin from /dev/null, so nothing ever waits for an answer), stderr
# merged into stdout, which the app shows live.
#   bash app-run.sh <script next to this one> [args...]
export PATH="/usr/bin:/mingw64/bin:$PATH"
export NO_COLOR=1
tools=$(cd "$(dirname "$(cygpath -u "$0")")" && pwd)
script=$1; shift
exec bash "$tools/$script" "$@" < /dev/null 2>&1
