// apexd.cpp - the Apex daemon. Each tick it reads the Source and draws the panel in comfort mode,
// blanks it otherwise, and only redraws when the shown state changes (the cluster cell swap is
// costly and about once a second - see README). The data source (source.h) and the draw transport
// (most_sink.h) are each one swappable piece; this file is the loop that joins them.
//
// PC build (no car):
//   clang++ -std=c++14 -O2 -I src src/apexd.cpp -o apexd
//   ./apexd --sim      # SimSource: prints the draw decision each tick
//   ./apexd --stale    # CanSource fed once then starved: shows it blanks when data goes stale
//
// On the head unit the same step() runs with a real clock, a CanSource fed by the vehicle tap, and
// MostSink(HeadUnitTransport) as the Sink. Those two car-side pieces are stubbed/unverified today.
#include "apex.h"
#include "source.h"
#include "most_sink.h"
#include <cstdio>
#include <cstring>

using namespace apex;

// what is currently shown, so we redraw only on a change
struct DrawState {
  bool have = false;
  bool blank = true;
  int speed = -1;
};

// one tick of the daemon. Pure logic, testable. Returns a short decision string for the sim.
// navActive: the navigation or CarPlay guidance is drawing in this cell right now. The nav owns the
// cell (hud.h: "the BMW navigation has priority"), so Apex yields - it blanks and lets them draw.
inline const char *step(Source &src, const Handles &h, Sink &sink, DrawState &st, u32 nowMs,
                        bool navActive = false) {
  int speed = 0;
  bool comfort = false;
  bool fresh = src.read(nowMs, speed, comfort);
  // blank on: missing/stale data, not in comfort, or the nav/CarPlay owning the cell.
  bool blank = !fresh || !comfort || navActive;
  if (blank) {
    if (!st.have || !st.blank) {
      render(sink, h, 0, false);
      st.blank = true;
      st.have = true;
      return "BLANK";
    }
    return "blank (unchanged)";
  }
  if (!st.have || st.blank || st.speed != speed) {
    render(sink, h, speed, true);
    st.blank = false;
    st.speed = speed;
    st.have = true;
    return "DRAW";
  }
  return "draw (unchanged)";
}

// a Sink that just records the last panel the daemon drew, for the sim/test
struct RecordSink : Sink {
  int polys = 0;        // since the last clear
  bool frameOn = false;
  char mode[32] = "";
  void poly(u16, const s16 *, int) override { polys++; }
  void fill(u16, u8) override {}
  void clear(u16) override { polys = 0; }
  void lineWidth(u16, u8) override {}
  void swap(u16, u16) override {}
  void visible(u16, u8 on) override { frameOn = on != 0; }
  void text(u16 h, const char *s) override { if (h == 2) { int k = 0; while (s[k] && k < 31) { mode[k] = s[k]; k++; } mode[k] = 0; } }
};

static int runSim() {
  SimSource src;
  Handles h = defaults();
  RecordSink sink;
  DrawState st;
  int last = -1;
  for (u32 t = 0; t <= 130000u; t += 1000) {
    const char *d = step(src, h, sink, st, t);
    if (strncmp(d, "DRAW", 4) == 0 && st.speed != last) {
      printf("t=%3us  %-5s speed=%d frameOn=%d mode=%s polys>0:%d\n",
             t / 1000, d, st.speed, sink.frameOn ? 1 : 0, sink.mode, sink.polys > 0 ? 1 : 0);
      last = st.speed;
    }
  }
  return 0;
}

static int runStale() {
  CanSource src(/*useMph=*/true, /*stale=*/2000);
  Handles h = defaults();
  RecordSink sink;
  DrawState st;
  // one comfort + 100 km/h frame at t=0, then nothing: it must blank once stale.
  u8 sp[8] = { 0, 0, 0x00, 0x19, 0, 0, 0, 0 };
  u8 cm[5] = { 0, 0, 0, 0, 0x00 };
  src.feed(0, kIdSpeed, sp, 8);
  src.feed(0, kIdDriveMode, cm, 5);
  for (u32 t = 0; t <= 5000u; t += 1000) {
    const char *d = step(src, h, sink, st, t);
    printf("t=%us  decision=%-16s shown=%s\n", t / 1000, d,
           st.blank ? "blank" : "speed");
  }
  return 0;
}

// nav priority: comfort + fresh, but the navigation owns the cell -> Apex yields (blank), then draws
// again once the nav lets go.
static int runNav() {
  SimSource src;
  Handles h = defaults();
  RecordSink sink;
  DrawState st;
  bool nav[6] = { false, true, true, false, false, false };
  for (int i = 0; i < 6; i++) {
    const char *d = step(src, h, sink, st, (u32)i * 1000, nav[i]);
    printf("t=%ds  navActive=%d  decision=%-16s shown=%s\n", i, nav[i] ? 1 : 0, d,
           st.blank ? "blank" : "speed");
  }
  return 0;
}

int main(int argc, char **argv) {
  if (argc > 1 && strcmp(argv[1], "--stale") == 0) return runStale();
  if (argc > 1 && strcmp(argv[1], "--sim") == 0) return runSim();
  if (argc > 1 && strcmp(argv[1], "--nav") == 0) return runNav();
  printf("usage: apexd --sim | --stale | --nav\n");
  printf("(the real head-unit loop uses a CanSource fed by the vehicle tap and\n");
  printf(" MostSink(HeadUnitTransport); both car-side pieces are stubbed today.)\n");
  return 0;
}
