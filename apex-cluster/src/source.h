// source.h - the one swappable place the live data comes from.
//
// The daemon asks a Source for a reading each tick. A Source returns false when it has no fresh,
// valid data - the daemon then draws NOTHING (blank), so a missing or stale signal never shows a
// wrong speed. Two implementations:
//   SimSource  - synthesises a plausible comfort + speed, for PC testing (no car).
//   CanSource  - wraps CanDataSource (candata.h); fed real frames by the car-side tap, it goes
//                stale (returns false) if no frame has arrived recently.
// Swapping the whole data origin is picking one of these in apexd.cpp - nothing else changes.
#pragma once

#include "candata.h"

namespace apex {

struct Source {
  // nowMs: a monotonic millisecond clock. On a fresh, valid reading, set speed (in the car's unit)
  // and comfort, and return true. Return false to blank the panel.
  virtual bool read(u32 nowMs, int &speed, bool &comfort) = 0;
  virtual ~Source() {}
};

// ---- PC simulator: always fresh; a slow triangle speed, comfort on -------------------------
struct SimSource : Source {
  bool read(u32 nowMs, int &speed, bool &comfort) override {
    u32 t = (nowMs / 1000) % 120;            // 0..119 s
    int v = t < 60 ? (int)t : (int)(120 - t);  // 0..60..0
    speed = v + 8;                           // 8..68
    comfort = true;
    return true;
  }
};

// ---- real source: decoded frames + a staleness guard ---------------------------------------
// The car-side tap calls feed() with every vehicle frame it delivers; the daemon calls read().
// If no frame has updated speed or mode within staleMs, read() returns false and the panel blanks.
struct CanSource : Source {
  CanDataSource can;
  u32 lastMs;
  bool seen;
  u32 staleMs;
  CanSource(bool useMph = true, u32 stale = 2000)
      : can(useMph), lastMs(0), seen(false), staleMs(stale) {}

  void feed(u32 nowMs, u32 id, const u8 *d, int n) {
    int before = can.lastKmh;
    DriveMode bm = can.mode;
    can.feed(id, d, n);
    if (can.lastKmh != before || can.mode != bm || !seen) {
      // a relevant frame arrived (speed or mode present in it)
      if (decodeSpeedKmh(id, d, n) >= 0 || decodeDriveMode(id, d, n) != kModeUnknown) {
        lastMs = nowMs;
        seen = true;
      }
    }
  }
  bool read(u32 nowMs, int &speed, bool &comfort) override {
    if (!seen || nowMs - lastMs > staleMs) return false;  // missing or stale -> blank
    speed = can.speed();
    comfort = can.comfortMode();
    return true;
  }
};

}  // namespace apex
