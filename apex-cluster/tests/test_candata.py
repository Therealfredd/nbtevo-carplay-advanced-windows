import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

HARNESS = r"""
#include "candata.h"
#include <cstdio>
using namespace apex;
int main() {
  // speed 0x1A1: bytes 2..3 little-endian / 64 km/h. 100 km/h -> raw 6400 = 0x1900 -> d2=0x00,d3=0x19
  unsigned char s[8] = {0,0,0x00,0x19,0,0,0,0};
  printf("kmh=%d\n", decodeSpeedKmh(0x1A1, s, 8));            // 100
  printf("mph=%d\n", kmhToMph(decodeSpeedKmh(0x1A1, s, 8)));  // 62
  printf("other=%d\n", decodeSpeedKmh(0x200, s, 8));          // -1
  unsigned char m0[5] = {0,0,0,0,0x00}; printf("mode0=%d\n", decodeDriveMode(0x3A7, m0, 5)); // 0 comfort
  unsigned char m4[5] = {0,0,0,0,0x04}; printf("mode4=%d\n", decodeDriveMode(0x3A7, m4, 5)); // 1 sport
  unsigned char m5[5] = {0,0,0,0,0x05}; printf("mode5=%d\n", decodeDriveMode(0x3A7, m5, 5)); // 2 sport+
  CanDataSource src(true);
  src.feed(0x1A1, s, 8);
  src.feed(0x3A7, m0, 5);
  printf("srcspeed=%d\n", src.speed());                       // 62
  printf("srccomfort=%d\n", src.comfortMode() ? 1 : 0);       // 1
  src.feed(0x3A7, m4, 5);
  printf("srcafter=%d\n", src.comfortMode() ? 1 : 0);         // 0
  return 0;
}
"""


def _results():
    for cc in ("clang++", "g++"):
        if shutil.which(cc):
            src = os.path.join(ROOT, "_candata_harness.cpp")
            exe = os.path.join(ROOT, "_candata_harness")
            with open(src, "w") as f:
                f.write(HARNESS)
            subprocess.run(
                [cc, "-std=c++14", "-O2", "-I", os.path.join(ROOT, "src"), src, "-o", exe],
                check=True,
            )
            out = subprocess.run([exe], capture_output=True, text=True).stdout
            os.remove(src)
            os.remove(exe)
            return dict(line.split("=", 1) for line in out.strip().splitlines())
    sys.exit("need clang++ or g++")


def test_decoders():
    r = _results()
    assert r["kmh"] == "100"
    assert r["mph"] == "62"
    assert r["other"] == "-1"
    assert r["mode0"] == "0"       # comfort
    assert r["mode4"] == "1"       # sport
    assert r["mode5"] == "2"       # sport+
    assert r["srcspeed"] == "62"   # 100 km/h -> 62 mph
    assert r["srccomfort"] == "1"  # comfort
    assert r["srcafter"] == "0"    # not comfort after sport


if __name__ == "__main__":
    test_decoders()
    print("ok")
