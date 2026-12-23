import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def build():
    out = os.path.join(ROOT, "apex_demo")
    for cc in ("clang++", "g++"):
        if shutil.which(cc):
            subprocess.run(
                [cc, "-std=c++14", "-O2", "-I", os.path.join(ROOT, "src"),
                 os.path.join(ROOT, "src", "apex_demo.cpp"), "-o", out],
                check=True,
            )
            return out
    sys.exit("need clang++ or g++")


def run(sp, c):
    return subprocess.run([build(), str(sp), str(c)], cwd=ROOT,
                          capture_output=True, text=True).stdout


def test_comfort_on_draws_speed_then_swaps():
    o = run(62, 1)
    assert "RemoveAll" in o
    assert o.count("AddPolygon") >= 7                 # "62": two 7-seg digits + accent
    assert "SetFillColor index=5" in o                # orange accent
    assert o.index("RemoveAll") < o.index("SwitchVisibility")  # draw before swap
    assert 'SetText      handle=2 "COMFORT"' in o
    assert 'SetText      handle=4 "mph"' in o


def test_comfort_off_clears_and_hides():
    o = run(62, 0)
    assert "RemoveAll" in o and "SetVisibility handle=1 on=0" in o
    assert "AddPolygon" not in o                       # nothing of ours drawn


if __name__ == "__main__":
    test_comfort_on_draws_speed_then_swaps()
    test_comfort_off_clears_and_hides()
    print("ok")
