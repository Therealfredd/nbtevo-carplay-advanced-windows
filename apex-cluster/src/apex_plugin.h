// apex_plugin.h - Apex as an OFF-BY-DEFAULT mode inside the CarPlay plugin.
//
// The plugin owns one ApexMode. It is off by default, so with the switch off nothing here runs and
// CarPlay behaves exactly as before. When on, the plugin calls:
//   onVehicleFrame(...)  as it sees speed / drive-mode signals (the car-side tap, still to be wired)
//   setHandles(...)      once it has learned the HUDTerminal handles from the navigation
//   onTick(...)          each HUD tick, with navActive = "the nav/CarPlay is drawing now"
// ApexMode draws the speed panel into the idle nav cell in comfort mode, through the plugin's own
// call() (PluginTransport), and yields whenever the nav draws. It never touches CarPlay's drawing.
//
// LIMIT (see README): the plugin draws only inside mm-ipod (iPhone on CarPlay) and the handles exist
// only after a navigation has run. So handlesKnown is false until then, and ApexMode stays blank -
// Apex cannot run with no phone or before any nav.
#pragma once

#include "apex_tick.h"
#include "most_sink.h"

namespace apex {

struct ApexMode {
  bool enabled;          // the menu switch; OFF BY DEFAULT
  bool handlesKnown;
  Handles handles;
  CanSource source;      // fed by the plugin's vehicle-signal reads; blanks when stale
  PluginTransport tx;    // forwards to the plugin's call()
  MostSink sink;
  DrawState state;

  explicit ApexMode(PluginCall pluginCall = 0, bool useMph = true)
      : enabled(false), handlesKnown(false), handles(defaults()),
        source(useMph), tx(pluginCall), sink(tx) {}

  void setEnabled(bool on) {
    enabled = on;
    if (!on) state.reset();  // next time on, start fresh
  }
  void setHandles(const Handles &h) { handles = h; handlesKnown = true; }
  void onVehicleFrame(u32 nowMs, u32 id, const u8 *d, int n) {
    if (enabled) source.feed(nowMs, id, d, n);
  }
  // returns what it did this tick (for logs/tests). Does nothing when off.
  TickResult onTick(u32 nowMs, bool navActive) {
    if (!enabled) return kUnchanged;
    return apexTick(source, handles, sink, state, nowMs, navActive, handlesKnown);
  }
};

}  // namespace apex
