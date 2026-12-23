// apex_demo.cpp - host build. Renders the Apex panel with apex.h, writes the picture cell to a
// PPM image, and prints the HUDTerminal call sequence. This is the program skeleton: on the head
// unit the TerminalSink below would send each call over MOST (as hud.h's call() does) instead of
// rasterising, and DataSource would read the live speed + drive mode.
//
//   clang++ -std=c++14 -O2 -I src src/apex_demo.cpp -o apex_demo && ./apex_demo 62
//
#include "apex.h"
#include "candata.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <vector>

using namespace apex;

// ---- a Sink that rasterises the picture cell (for the preview and the host test) ------------
struct RasterSink : Sink {
  std::vector<u8> buf;  // palette index per pixel, 255 = background
  u8 cur = kWhite;
  int log = 1;
  RasterSink() : buf(kCellW * kCellH, 255) {}
  void fillRectPx(int x0, int y0, int x1, int y1, u8 c) {
    if (x0 > x1) { int t = x0; x0 = x1; x1 = t; }
    if (y0 > y1) { int t = y0; y0 = y1; y1 = t; }
    for (int y = y0; y <= y1; y++)
      for (int x = x0; x <= x1; x++)
        if (x >= 0 && x < kCellW && y >= 0 && y < kCellH) buf[y * kCellW + x] = c;
  }
  void poly(u16, const s16 *xy, int n) override {
    // every polygon we emit is an axis-aligned rectangle (type 3, 4 points)
    int x0 = xy[0], y0 = xy[1], x1 = xy[0], y1 = xy[1];
    for (int i = 1; i < n; i++) {
      if (xy[2 * i] < x0) x0 = xy[2 * i];
      if (xy[2 * i] > x1) x1 = xy[2 * i];
      if (xy[2 * i + 1] < y0) y0 = xy[2 * i + 1];
      if (xy[2 * i + 1] > y1) y1 = xy[2 * i + 1];
    }
    fillRectPx(x0, y0, x1, y1, cur);
    if (log) printf("AddPolygon   handle=%u points=%d fill=%u\n", 0u, n, cur);
  }
  void fill(u16, u8 c) override { cur = c; if (log) printf("SetFillColor index=%u\n", c); }
  void clear(u16 h) override { if (log) printf("RemoveAll    handle=%u\n", h); }
  void lineWidth(u16, u8 w) override { if (log) printf("SetLineWidth %u\n", w); }
  void swap(u16 a, u16 b) override { if (log) printf("SwitchVisibility %u <-> %u\n", a, b); }
  void visible(u16 h, u8 on) override { if (log) printf("SetVisibility handle=%u on=%u\n", h, on); }
  void text(u16 h, const char *t) override { if (log) printf("SetText      handle=%u \"%s\"\n", h, t); }
};

// ---- the live data the panel needs. THIS IS THE OPEN INTEGRATION POINT (see README) ----------
// The reference engine reads no vehicle data; it draws maneuver pictures from the iPhone. A real
// build must feed speed + drive mode from the head unit. Drive mode is reported on CAN 3A7 byte 4
// low nibble (0/3 comfort, 4 sport, 5 sport+, 7 eco pro+) and reaches the graphics unit as link
// msg 0x6D; vehicle speed is known to the head unit (the navigation's camera-distance bar uses
// it). Neither path is verified on a specific car yet, so this stub stands in for both.
struct DataSource {
  virtual int speedMph() = 0;      // 0..999
  virtual bool comfortMode() = 0;  // true only in Comfort (or Comfort+)
  virtual ~DataSource() {}
};
struct StubData : DataSource {
  int sp; bool c;
  StubData(int s, bool comfort) : sp(s), c(comfort) {}
  int speedMph() override { return sp; }
  bool comfortMode() override { return c; }
};

static void writePPM(const RasterSink &r, const char *path) {
  // palette index -> RGB for the preview only (the cluster uses its own theme colours)
  auto rgb = [](u8 i, int &R, int &G, int &B) {
    switch (i) {
      case kWhite:  R = 248; G = 248; B = 245; break;
      case kOrange: R = 251; G = 116; B = 59; break;
      case kGrey:   R = 139; G = 146; B = 152; break;
      default:      R = 5;  G = 6;  B = 7;  break;  // background
    }
  };
  FILE *f = fopen(path, "wb");
  fprintf(f, "P6\n%d %d\n255\n", kCellW, kCellH);
  for (int p = 0; p < kCellW * kCellH; p++) {
    int R, G, B; rgb(r.buf[p], R, G, B);
    u8 px[3] = { (u8)R, (u8)G, (u8)B }; fwrite(px, 1, 3, f);
  }
  fclose(f);
}

// run as `apex_demo can` to drive the panel from decoded CAN frames instead of the stub, showing
// how the real build feeds CanDataSource (candata.h) from the vehicle tap.
static void feedSample(CanDataSource &src) {
  u8 speed100[8] = { 0, 0, 0x00, 0x19, 0, 0, 0, 0 };  // 0x1A1: 100 km/h
  u8 comfort[5]  = { 0, 0, 0, 0, 0x00 };               // 0x3A7: comfort
  src.feed(kIdSpeed, speed100, 8);
  src.feed(kIdDriveMode, comfort, 5);
}

int main(int argc, char **argv) {
  int speed;
  bool comfort;
  if (argc > 1 && strcmp(argv[1], "can") == 0) {
    CanDataSource src(/*useMph=*/true);
    feedSample(src);
    speed = src.speed();
    comfort = src.comfortMode();
  } else {
    speed = argc > 1 ? atoi(argv[1]) : 62;
    comfort = argc > 2 ? atoi(argv[2]) != 0 : true;
    StubData data(speed, comfort);
    speed = data.speedMph();
    comfort = data.comfortMode();
  }

  RasterSink sink;
  Handles h = defaults();
  printf("--- HUDTerminal calls for speed=%d comfort=%d ---\n", speed, comfort ? 1 : 0);
  render(sink, h, speed, comfort);
  writePPM(sink, "apex_cell.ppm");
  printf("--- wrote apex_cell.ppm (%dx%d) ---\n", kCellW, kCellH);
  return 0;
}
