// candata.h - decode the two live values the Apex panel needs from vehicle frames.
//
// PARSER ONLY. Given a frame (id + bytes), it returns speed and drive mode. Getting those frames
// on the head unit is the open, car-side piece (see README): the NBT Evo is a MOST node that reads
// vehicle signals over MOST (it gets the clock from MOST fkt 515, and knows speed for the nav's
// speed-camera bar), so on the car the likely tap is a MOST signal, found by sniffing what the head
// unit already receives - as the time message was found. The raw K-CAN decode below is the
// reference encoding and the fallback if the vehicle bus is tapped directly (gateway / ENET).
//
// Pure code, integer only (the head unit's libc has no float and no `%`/`/` helper for a variable
// divisor is fine here: all divisors are constants). Host-testable: tests/test_candata.py.
#pragma once

namespace apex {

typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned u32;

// ---- drive mode (Fahrerlebnisschalter) ------------------------------------------------------
enum DriveMode { kModeUnknown = -1, kComfort = 0, kSport = 1, kSportPlus = 2, kEcoPro = 3, kEcoProPlus = 4 };

// CAN 0x3A7, byte 4 low nibble: 0/3 comfort, 4 sport, 5 sport+, 7 eco pro+ (eco pro = 1/2 seen).
const u32 kIdDriveMode = 0x3A7;
inline DriveMode decodeDriveMode(u32 id, const u8 *d, int n) {
  if (id != kIdDriveMode || n < 5) return kModeUnknown;
  switch (d[4] & 0x0F) {
    case 0: case 3: return kComfort;
    case 1: case 2: return kEcoPro;
    case 4:         return kSport;
    case 5:         return kSportPlus;
    case 7:         return kEcoProPlus;
    default:        return kModeUnknown;
  }
}
inline bool isComfort(DriveMode m) { return m == kComfort; }

// ---- vehicle speed --------------------------------------------------------------------------
// CAN 0x1A1 "wheel speed", bytes 2..3 little-endian, value / 64 = km/h (F/G-series K-CAN).
const u32 kIdSpeed = 0x1A1;
inline int decodeSpeedKmh(u32 id, const u8 *d, int n) {  // -1 = not this frame
  if (id != kIdSpeed || n < 4) return -1;
  u32 raw = (u32)d[2] | ((u32)d[3] << 8);
  return (int)(raw / 64);
}
// km/h -> mph, integer (x0.62137): kmh * 1000 / 1609, rounded.
inline int kmhToMph(int kmh) { return (kmh * 1000 + 804) / 1609; }

// ---- a DataSource that keeps the latest decoded values ---------------------------------------
// Feed it every frame the tap delivers (feed()); the panel reads speed + comfort from it each tick.
struct CanDataSource {
  int lastKmh;
  DriveMode mode;
  bool useMph;   // the car's unit setting (UK = mph)
  CanDataSource(bool mph = true) : lastKmh(0), mode(kModeUnknown), useMph(mph) {}
  void feed(u32 id, const u8 *d, int n) {
    int kmh = decodeSpeedKmh(id, d, n);
    if (kmh >= 0) lastKmh = kmh;
    DriveMode m = decodeDriveMode(id, d, n);
    if (m != kModeUnknown) mode = m;
  }
  int speed() const { return useMph ? kmhToMph(lastKmh) : lastKmh; }
  bool comfortMode() const { return isComfort(mode); }
};

}  // namespace apex
