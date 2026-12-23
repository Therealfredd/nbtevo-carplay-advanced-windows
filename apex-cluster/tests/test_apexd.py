import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def build():
    out = os.path.join(ROOT, "apexd")
    for cc in ("clang++", "g++"):
        if shutil.which(cc):
            subprocess.run(
                [cc, "-std=c++14", "-O2", "-I", os.path.join(ROOT, "src"),
                 os.path.join(ROOT, "src", "apexd.cpp"), "-o", out],
                check=True,
            )
            return out
    sys.exit("need clang++ or g++")


def run(*args):
    return subprocess.run([build(), *args], cwd=ROOT, capture_output=True, text=True).stdout


def test_sim_draws_live_comfort():
    o = run("--sim")
    lines = [l for l in o.splitlines() if "DRAW" in l]
    assert len(lines) > 10                      # speed changes each second
    assert "mode=COMFORT" in o and "frameOn=1" in o
    speeds = [int(l.split("speed=")[1].split()[0]) for l in lines]
    assert speeds[0] != speeds[1]               # it tracks a changing value


def test_stale_blanks_not_wrong_speed():
    o = run("--stale")
    rows = o.strip().splitlines()
    assert "shown=speed" in rows[0]             # draws while fresh
    assert any("shown=blank" in r for r in rows)  # blanks once stale
    # once blank it stays blank (no resurrected old speed)
    after = rows[[i for i, r in enumerate(rows) if "shown=blank" in r][0]:]
    assert all("shown=blank" in r for r in after)


def test_nav_priority_yields():
    o = run("--nav")
    rows = o.strip().splitlines()
    # while navActive=1 the panel is blank (nav/CarPlay owns the cell)
    for r in rows:
        if "navActive=1" in r:
            assert "shown=blank" in r
    # and it draws again once nav lets go
    assert any("navActive=0" in r and "shown=speed" in r for r in rows)


if __name__ == "__main__":
    test_sim_draws_live_comfort()
    test_stale_blanks_not_wrong_speed()
    test_nav_priority_yields()
    print("ok")
