// most_sink.h - the one swappable place the drawing goes out to the cluster.
//
// apex::render() (apex.h) emits its draw steps into an apex::Sink. MostSink turns each step into a
// HUDTerminal method call and hands the bytes to a Transport. Two transports:
//   PcLogTransport    - prints each call, for PC testing.
//   HeadUnitTransport - sends it over MOST on the car. The actual send is the ONE piece that needs
//                       the car and the head unit's MOST API; it is a clearly-marked stub here.
//
// The call content (which method, handle, colour, polygon points) mirrors the proven engine
// (st1ng/nbtevo-carplay-advanced hud.h: StartResultAck, op 6, to the owner of function block
// 0x82 / instance 0). The OUTER MOST parcel framing is the head unit's MOST API's job, not built
// here - that is why HeadUnitTransport is a stub until the car side is confirmed.
#pragma once

#include "apex.h"

namespace apex {

const u16 kFunctionBlock = 0x82;  // HUDTerminal
const u8  kOpStartResultAck = 6;

// a transport carries one HUDTerminal method call (by its method id) to the cluster
struct Transport {
  // fkt: method id (apex::kAddPolygon etc). payload: the method's data bytes (handle first).
  virtual void send(u16 fkt, const u8 *payload, int n) = 0;
  virtual ~Transport() {}
};

inline void put16(u8 *p, u16 v) { p[0] = (u8)(v >> 8); p[1] = (u8)v; }  // big-endian, as the parcels are

struct MostSink : Sink {
  Transport &tx;
  explicit MostSink(Transport &t) : tx(t) {}

  void poly(u16 h, const s16 *xy, int points) override {
    // AddPolygon: [handle][item=0][type=3][count][x,y ...], coords 16-bit
    u8 d[6 + 4 * 8];  // apex polygons are rectangles (4 points); cap generously
    if (points > 8) points = 8;
    put16(d + 0, h);
    put16(d + 2, 0);              // item (append)
    d[4] = 3;                    // filled convex polygon
    d[5] = (u8)points;
    for (int i = 0; i < points; i++) {
      put16(d + 6 + 4 * i + 0, (u16)xy[2 * i]);
      put16(d + 6 + 4 * i + 2, (u16)xy[2 * i + 1]);
    }
    tx.send(kAddPolygon, d, 6 + 4 * points);
  }
  void fill(u16 h, u8 idx) override { u8 d[3]; put16(d, h); d[2] = idx; tx.send(kSetFillColor, d, 3); }
  void clear(u16 h) override { u8 d[2]; put16(d, h); tx.send(kRemoveAll, d, 2); }
  void lineWidth(u16 h, u8 w) override { u8 d[3]; put16(d, h); d[2] = w; tx.send(kSetLineWidth, d, 3); }
  void swap(u16 a, u16 b) override { u8 d[4]; put16(d, a); put16(d + 2, b); tx.send(kSwitchVisibility, d, 4); }
  void visible(u16 h, u8 on) override { u8 d[3]; put16(d, h); d[2] = on; tx.send(kSetVisibility, d, 3); }
  void text(u16 h, const char *s) override {
    u8 d[2 + 64]; put16(d, h);
    int k = 0; while (s[k] && k < 63) { d[2 + k] = (u8)s[k]; k++; } d[2 + k] = 0;
    tx.send(kSetText, d, 2 + k + 1);
  }
};

// ---- PC transport: print the calls --------------------------------------------------------
struct PcLogTransport : Transport {
  int n = 0;
  void send(u16 fkt, const u8 *d, int len) override {
    (void)d; n++;
    // kept terse; apex_demo.cpp's RasterSink is the one that shows the picture
  }
};

// ---- head-unit transport: send over MOST. THE ONE CAR-SIDE STUB ----------------------------
// On the NBT Evo this must send a StartResultAck (op 6) for function block 0x82 / instance 0 to the
// cluster, through the head unit's MOST messaging API (the same path the navigation and the
// reference engine use). That API and the exact parcel framing are NOT confirmed from here, so this
// returns without sending. Wiring it is the car-side step; until then the daemon runs only with
// PcLogTransport or a capture Sink.
struct HeadUnitTransport : Transport {
  u16 instance;
  explicit HeadUnitTransport(u16 inst = 0) : instance(inst) {}
  void send(u16 fkt, const u8 *payload, int n) override {
    (void)fkt; (void)payload; (void)n;
    // TODO[needs car]: wrap (fkt, kOpStartResultAck, kFunctionBlock, instance, payload) in a MOST
    // parcel and send it on the head unit's MOST link. UNVERIFIED until confirmed on the car.
  }
};

}  // namespace apex
