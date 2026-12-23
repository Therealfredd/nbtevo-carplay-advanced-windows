// apexd.cpp - PC harness for the Apex tick (apex_tick.h). On the car the SAME tick runs inside the
// plugin via ApexMode (apex_plugin.h); there is no standalone daemon on the head unit. This harness
// exists only to exercise and show the logic on a PC.
//
//   clang++ -std=c++14 -O2 -I src src/apexd.cpp -o apexd
//   ./apexd --sim     # SimSource: draws the changing speed in comfort
//   ./apexd --stale   # data stops -> blanks (never a wrong speed)
//   ./apexd --nav     # nav owns the cell -> Apex yields (blank), then draws again
#include "apex_tick.h"
#include <cstdio>
#include <cstring>

using namespace apex;

// a Sink that records the last panel drawn, for the harness
struct RecordSink : Sink {
  int polys = 0;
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

static const char *word(TickResult r) {
  return r == kDrew ? "DRAW" : r == kBlanked ? "BLANK" : "unchanged";
}

static int runSim() {
  SimSource src; Handles h = defaults(); RecordSink sink; DrawState st;
  int last = -1;
  for (u32 t = 0; t <= 130000u; t += 1000) {
    TickResult r = apexTick(src, h, sink, st, t, /*navActive=*/false, /*handlesKnown=*/true);
    if (r == kDrew && st.speed != last) {
      printf("t=%3us  DRAW  speed=%d frameOn=%d mode=%s polys>0:%d\n",
             t / 1000, st.speed, sink.frameOn ? 1 : 0, sink.mode, sink.polys > 0 ? 1 : 0);
      last = st.speed;
    }
  }
  return 0;
}

static int runStale() {
  CanSource src(true, 2000); Handles h = defaults(); RecordSink sink; DrawState st;
  u8 sp[8] = { 0, 0, 0x00, 0x19, 0, 0, 0, 0 };
  u8 cm[5] = { 0, 0, 0, 0, 0x00 };
  src.feed(0, kIdSpeed, sp, 8);
  src.feed(0, kIdDriveMode, cm, 5);
  for (u32 t = 0; t <= 5000u; t += 1000) {
    TickResult r = apexTick(src, h, sink, st, t, false, true);
    printf("t=%us  decision=%-10s shown=%s\n", t / 1000, word(r), st.blank ? "blank" : "speed");
  }
  return 0;
}

static int runNav() {
  SimSource src; Handles h = defaults(); RecordSink sink; DrawState st;
  bool nav[6] = { false, true, true, false, false, false };
  for (int i = 0; i < 6; i++) {
    TickResult r = apexTick(src, h, sink, st, (u32)i * 1000, nav[i], true);
    printf("t=%ds  navActive=%d  decision=%-10s shown=%s\n", i, nav[i] ? 1 : 0, word(r),
           st.blank ? "blank" : "speed");
  }
  return 0;
}

int main(int argc, char **argv) {
  if (argc > 1 && strcmp(argv[1], "--stale") == 0) return runStale();
  if (argc > 1 && strcmp(argv[1], "--sim") == 0) return runSim();
  if (argc > 1 && strcmp(argv[1], "--nav") == 0) return runNav();
  printf("usage: apexd --sim | --stale | --nav  (PC harness; on the car Apex runs in the plugin)\n");
  return 0;
}
