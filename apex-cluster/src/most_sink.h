// most_sink.h - the one swappable place the drawing goes out to the cluster.
//
// apex::render() (apex.h) emits its draw steps into an apex::Sink. MostSink turns each step into a
// HUDTerminal method call and hands it to a Transport. Two transports:
//   PcLogTransport - counts the calls, for PC testing.
//   PluginTransport - forwards each call to the host plugin's own MOST send on the car.
//
// IMPORTANT (confirmed by reading st1ng/nbtevo-carplay-advanced hud.h): the cluster is reached only
// through the HOST CarPlay process's existing CDSII MOST stream and the HUDTerminal host + handles
// the plugin LEARNS by observing the navigation (hud.h send()/request() read the host client object
// at fixed offsets; hudhandles learns the frame/buffer/text handles). A STANDALONE process has none
// of that and cannot send. So on the car, Apex is a MODE INSIDE THE PLUGIN, and PluginTransport
// forwards to the plugin's own `call(fkt, data, n)` - it does not open its own link. That is also how
// Apex inherits the plugin's navigation priority (see apexd.cpp / README): the BMW navigation and
// CarPlay guidance own the cell; Apex only draws when they are not.
#pragma once

#include "apex.h"

namespace apex {

const u16 kFunctionBlock = 0x82;  // HUDTerminal (reference; the plugin's send() sets this)

struct Transport {
  // fkt: method id (apex::kAddPolygon etc). payload: the method's data bytes (handle first, BE).
  virtual void send(u16 fkt, const u8 *payload, int n) = 0;
  virtual ~Transport() {}
};

inline void put16(u8 *p, u16 v) { p[0] = (u8)(v >> 8); p[1] = (u8)v; }  // big-endian, as hud.h's be16

struct MostSink : Sink {
  Transport &tx;
  explicit MostSink(Transport &t) : tx(t) {}

  void poly(u16 h, const s16 *xy, int points) override {
    u8 d[6 + 4 * 8];
    if (points > 8) points = 8;
    put16(d + 0, h);
    put16(d + 2, 0);      // item (append)
    d[4] = 3;            // filled convex polygon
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

// ---- PC transport: count the calls (apex_demo's RasterSink is what shows the picture) --------
struct PcLogTransport : Transport {
  int n = 0;
  void send(u16, const u8 *, int) override { n++; }
};

// ---- car transport: forward to the host plugin's own MOST send ------------------------------
// The plugin provides a C function with the shape of hud.h's call(): it already holds the learned
// host + handles + nav-priority gate. Apex hands it each method; the plugin puts it on the wire.
// This is a thin adapter, NOT a second link. The function pointer is set when Apex is built into the
// plugin; until then it is null and nothing is sent (the daemon runs on PC only).
typedef bool (*PluginCall)(u16 fkt, const u8 *d, unsigned n);

struct PluginTransport : Transport {
  PluginCall pluginCall;
  explicit PluginTransport(PluginCall c = 0) : pluginCall(c) {}
  void send(u16 fkt, const u8 *payload, int n) override {
    if (pluginCall) pluginCall(fkt, payload, (unsigned)n);
    // else: not built into the plugin yet - see README "needs the car".
  }
};

}  // namespace apex
