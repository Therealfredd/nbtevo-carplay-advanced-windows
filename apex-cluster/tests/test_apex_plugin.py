import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

HARNESS = r"""
#include "apex_plugin.h"
#include <cstdio>
using namespace apex;
static int g_calls = 0;
static bool mockCall(u16, const u8 *, unsigned) { g_calls++; return true; }
static void frames(ApexMode &m, u32 t) {
  u8 sp[8] = {0,0,0x00,0x19,0,0,0,0};   // 100 km/h
  u8 cm[5] = {0,0,0,0,0x00};            // comfort
  m.onVehicleFrame(t, kIdSpeed, sp, 8);
  m.onVehicleFrame(t, kIdDriveMode, cm, 5);
}
int main() {
  // 1) OFF BY DEFAULT: feeding + ticking does nothing, CarPlay untouched
  { ApexMode m(mockCall); frames(m, 0); g_calls = 0;
    int r = m.onTick(1000, false);
    printf("off_result=%d off_calls=%d\n", r, g_calls); }     // 0 (kUnchanged), 0
  // 2) ON + handles learned + comfort + idle: draws through the plugin's call()
  { ApexMode m(mockCall); m.setEnabled(true); m.setHandles(defaults()); frames(m, 1000);
    g_calls = 0; int r = m.onTick(1000, false);
    printf("draw_result=%d draw_calls_gt0=%d\n", r, g_calls > 0 ? 1 : 0); }  // 1 (kDrew), 1
  // 3) ON + nav owns the cell: yields (blank), never draws speed
  { ApexMode m(mockCall); m.setEnabled(true); m.setHandles(defaults()); frames(m, 1000);
    int r = m.onTick(1000, true);
    printf("nav_result=%d\n", r); }                            // 2 (kBlanked)
  // 4) ON but no handles yet (no nav has run): stays blank
  { ApexMode m(mockCall); m.setEnabled(true); frames(m, 1000);
    int r = m.onTick(1000, false);
    printf("nohandles_result=%d\n", r); }                      // 2 (kBlanked)
  return 0;
}
"""


def results():
    for cc in ("clang++", "g++"):
        if shutil.which(cc):
            src = os.path.join(ROOT, "_plugin_harness.cpp")
            exe = os.path.join(ROOT, "_plugin_harness")
            with open(src, "w") as f:
                f.write(HARNESS)
            subprocess.run([cc, "-std=c++14", "-O2", "-I", os.path.join(ROOT, "src"), src,
                            "-o", exe], check=True)
            out = subprocess.run([exe], capture_output=True, text=True).stdout
            os.remove(src)
            os.remove(exe)
            r = {}
            for line in out.split():
                k, _, v = line.partition("=")
                r[k] = v
            return r
    sys.exit("need clang++ or g++")


def test_plugin_mode():
    r = results()
    assert r["off_result"] == "0" and r["off_calls"] == "0"   # off: silent, CarPlay unchanged
    assert r["draw_result"] == "1" and r["draw_calls_gt0"] == "1"  # on+idle+comfort: draws
    assert r["nav_result"] == "2"       # nav owns the cell: yields (blank), never a speed
    assert r["nohandles_result"] == "2"  # no nav run yet: blank, cannot draw


if __name__ == "__main__":
    test_plugin_mode()
    print("ok")
