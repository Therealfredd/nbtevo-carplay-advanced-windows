// apex_tick.h - the Apex decision, one tick. This is the piece the plugin calls (and the PC harness
// in apexd.cpp). It draws the speed in comfort mode, blanks on missing/stale data or when not in
// comfort, and YIELDS to the navigation (the nav owns the cell). It redraws only when the shown
// state changes, because the cluster cell swap is costly (~1 s).
#pragma once

#include "apex.h"
#include "source.h"

namespace apex {

// what is currently shown, so we redraw only on a change
struct DrawState {
  bool have = false;
  bool blank = true;
  int speed = -1;
  void reset() { have = false; blank = true; speed = -1; }
};

enum TickResult { kUnchanged, kDrew, kBlanked };

// navActive: the navigation/CarPlay is drawing in this cell now -> Apex yields (blank).
// handlesKnown: the HUDTerminal handles have been learned from the navigation (see apex_plugin.h /
// README); with no handles there is nothing to draw into, so Apex stays blank.
inline TickResult apexTick(Source &src, const Handles &h, Sink &sink, DrawState &st,
                           u32 nowMs, bool navActive, bool handlesKnown) {
  int speed = 0;
  bool comfort = false;
  bool fresh = src.read(nowMs, speed, comfort);
  bool blank = !fresh || !comfort || navActive || !handlesKnown;
  if (blank) {
    if (!st.have || !st.blank) {
      render(sink, h, 0, false);
      st.blank = true;
      st.have = true;
      return kBlanked;
    }
    return kUnchanged;
  }
  if (!st.have || st.blank || st.speed != speed) {
    render(sink, h, speed, true);
    st.blank = false;
    st.speed = speed;
    st.have = true;
    return kDrew;
  }
  return kUnchanged;
}

}  // namespace apex
