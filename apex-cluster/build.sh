#!/bin/sh
# build.sh - build the host (PC) binaries and run the tests. No car needed.
#
#   ./build.sh            # build apex_demo + apexd for this PC, run all tests
#
# Head-unit build: the daemon is pure C++ and compiles the same way, but for the NBT Evo it must be
# cross-compiled with the head unit's toolchain (as the nbtevo repo's own build.sh does) and the MOST
# transport (most_sink.h HeadUnitTransport) wired up. That target is UNVERIFIED here.
set -eu
CXX=${CXX:-clang++}
command -v "$CXX" >/dev/null 2>&1 || CXX=g++
HERE=$(cd "$(dirname "$0")" && pwd)

echo "building with $CXX"
"$CXX" -std=c++14 -O2 -I "$HERE/src" "$HERE/src/apex_demo.cpp" -o "$HERE/apex_demo"
"$CXX" -std=c++14 -O2 -I "$HERE/src" "$HERE/src/apexd.cpp" -o "$HERE/apexd"

echo "running tests"
for t in test_apex test_candata test_apexd test_apex_plugin; do
  python3 "$HERE/tests/$t.py"
done
echo "ok: apex_demo and apexd built, tests pass"
