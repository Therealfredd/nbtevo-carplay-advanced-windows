// apex.h - draws the "Apex" comfort panel in a BMW F-series 6WB cluster's navigation area.
//
// This is a new work in the style of nbtevo-carplay-advanced (st1ng) / the F33 6WB findings
// (PirouetteFlip): it builds the same HUDTerminal draw calls the BMW navigation uses, over MOST,
// into the cluster's picture + text cells. It is PURE CODE (no libc but memset, no floating point,
// no division by a variable) so the same source renders on a PC for the preview and compiles for
// the head unit's libc (which has no __aeabi_idiv). See README.md for the hardware limits.
//
// Layout (live-only, nothing that can't show a true value):
//   picture cell (221 x 158): the current SPEED as big 7-segment digits + a thin orange accent bar
//   unit  text cell          : "mph"      (follows the car's unit setting)
//   street text cell         : "COMFORT"  (the live drive mode; the panel only shows in comfort)
#pragma once

namespace apex {

typedef short s16;
typedef unsigned u32;
typedef unsigned char u8;
typedef unsigned short u16;

// ---- HUDTerminal method ids (as in hud.h) ---------------------------------------------------
enum {
  kSetVisibility    = 0x204,
  kSwitchVisibility = 0x20E,
  kSetText          = 0x210,
  kSetLineWidth     = 0x219,
  kSetFillColor     = 0x21B,
  kAddPolygon       = 0x21D,
  kRemoveAll        = 0x220,
};

// ---- palette indexes (follow the cluster theme; day/night differ, see colours-6wb) ----------
// These are the cluster's own palette slots, not RGB. 4 = white, the orange/effect slot = 5.
enum { kWhite = 4, kOrange = 5, kGrey = 2 };

// The picture cell is 221 x 158, origin top-left, y down (drawing-rules: fill, cell edges,
// edge pixels filled). A filled convex rectangle is the terminal's polygon type 3.
const int kCellW = 221, kCellH = 158;

// ---- a sink the caller gives us: one call per emitted HUDTerminal method -------------------
// handle = the cell's instance handle (learnt from the navigation, see hudhandles in hud.h).
// The caller owns the transport; render*() never touches MOST itself, so it stays testable.
struct Sink {
  virtual void poly(u16 handle, const s16 *xy, int points) = 0;  // kAddPolygon, type 3
  virtual void fill(u16 handle, u8 paletteIndex) = 0;            // kSetFillColor
  virtual void clear(u16 handle) = 0;                           // kRemoveAll
  virtual void lineWidth(u16 handle, u8 w) = 0;                 // kSetLineWidth
  virtual void swap(u16 bufA, u16 bufB) = 0;                    // kSwitchVisibility
  virtual void visible(u16 handle, u8 on) = 0;                  // kSetVisibility
  virtual void text(u16 handle, const char *utf8) = 0;         // kSetText
  virtual ~Sink() {}
};

// the handles the panel draws on (from the navigation's set-up; defaults match frames 1-3)
struct Handles {
  u16 frame, bufA, bufB, street, unit;
};
inline Handles defaults() {
  Handles h = { 1, 5, 6, 2, 4 };
  return h;
}

// ---- 7-segment digit, scaled; emits filled rectangles into the current buffer ---------------
// box w x h, stroke t. bit 0 = a (top) .. bit 6 = g (middle), same table as hudshapes.h digit().
inline void rect(Sink &s, u16 h, int x0, int y0, int x1, int y1) {
  s16 xy[8] = { (s16)x0, (s16)y0, (s16)x1, (s16)y0, (s16)x1, (s16)y1, (s16)x0, (s16)y1 };
  s.poly(h, xy, 4);
}

inline void digit(Sink &s, u16 h, int x, int y, int w, int ht, int t, int d) {
  static const u8 kSeg[10] = { 0x3f, 0x06, 0x5b, 0x4f, 0x66, 0x6d, 0x7d, 0x07, 0x7f, 0x6f };
  unsigned m = kSeg[d];
  int r = x + w - t;
  int m1 = y + (ht - t) / 2, m2 = m1 + t;
  if (m & 0x01) rect(s, h, x, y, x + w, y + t);                 // a top
  if (m & 0x40) rect(s, h, x, m1, x + w, m2);                   // g middle
  if (m & 0x08) rect(s, h, x, y + ht - t, x + w, y + ht);       // d bottom
  if ((m & 0x06) == 0x06) {
    rect(s, h, r, y, x + w, y + ht);                            // b + c right side
  } else {
    if (m & 0x02) rect(s, h, r, y, x + w, m2);                  // b upper right
    if (m & 0x04) rect(s, h, r, m1, x + w, y + ht);             // c lower right
  }
  if ((m & 0x30) == 0x30) {
    rect(s, h, x, y, x + t, y + ht);                            // f + e left side
  } else {
    if (m & 0x20) rect(s, h, x, y, x + t, m2);                  // f upper left
    if (m & 0x10) rect(s, h, x, m1, x + t, y + ht);             // e lower left
  }
}

inline int digitsOf(int n) { return n >= 100 ? 3 : n >= 10 ? 2 : 1; }

// draw a 0..999 number centred horizontally in the cell at vertical top y
inline void number(Sink &s, u16 h, int n, int y, int w, int ht, int t, int gap) {
  if (n < 0) n = 0;
  if (n > 999) n = 999;
  int k = digitsOf(n);
  int total = k * w + (k - 1) * gap;
  int x = (kCellW - total) / 2;
  int div[3] = { 100, 10, 1 };
  int start = 3 - k;
  for (int i = 0; i < k; i++) {
    int d = (n / div[start + i]) % 10;
    digit(s, h, x, y, w, ht, t, d);
    x += w + gap;
  }
}

// ---- the panel ------------------------------------------------------------------------------
// comfortOn false -> clear our drawing and hide the frame (hand the area back to the navigation).
// speedMph is whatever the data source read this tick; the caller throttles how often it redraws
// (the nav cell swaps about once a second and is shared with the navigation - see README).
inline void render(Sink &s, const Handles &h, int speedMph, bool comfortOn,
                   const char *unitLabel = "mph", const char *modeLabel = "COMFORT") {
  if (!comfortOn) {
    s.clear(h.bufA);
    s.clear(h.bufB);
    s.text(h.street, "");
    s.text(h.unit, "");
    s.visible(h.frame, 0);
    return;
  }
  // draw into the hidden buffer, then swap (double-buffered, as the navigation does)
  u16 buf = h.bufB;
  s.clear(buf);
  s.lineWidth(buf, 0);                       // filled polygons, no outline
  s.fill(buf, kWhite);
  const int W = 54, H = 96, T = 16, G = 12;  // big speed digits in the 221 x 158 cell
  number(s, buf, speedMph, (kCellH - H) / 2 - 10, W, H, T, G);
  // thin orange accent bar under the number (decoration, clearly not a gauge)
  s.fill(buf, kOrange);
  int bx = (kCellW - 90) / 2;
  rect(s, buf, bx, (kCellH + H) / 2 - 2, bx + 90, (kCellH + H) / 2 + 2);
  s.swap(h.bufA, buf);
  s.visible(h.frame, 1);
  s.text(h.unit, unitLabel);
  s.text(h.street, modeLabel);
}

}  // namespace apex
