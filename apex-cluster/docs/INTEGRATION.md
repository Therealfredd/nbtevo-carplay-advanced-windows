# Building Apex into the CarPlay plugin

Apex has no standalone daemon: the cluster can only be drawn on from inside the plugin (`librghook.so`
in `mm-ipod`), reusing its MOST link, its learned HUDTerminal handles and its navigation-priority
gate. So Apex is an **off-by-default mode** the plugin drives. With the switch off, nothing in Apex
runs and CarPlay is exactly as before.

## The one object

The plugin owns a single `apex::ApexMode` (`src/apex_plugin.h`), built with the plugin's own `call()`:

```cpp
// once, where the HUD client is set up:
static bool apexCall(apex::u16 fkt, const apex::u8 *d, unsigned n) { return call(fkt, d, n); }
apex::ApexMode g_apex(apexCall);
```

Then four hook points in the plugin:

| When | Call |
|---|---|
| The menu switch changes (off by default) | `g_apex.setEnabled(on)` |
| The HUDTerminal handles are learned from the nav (`g_learnt[slot]`) | `g_apex.setHandles(h)` with the learned frame/buffer/text handles |
| A speed / drive-mode signal is seen (the car-side tap, still to be wired) | `g_apex.onVehicleFrame(nowMs, id, data, n)` |
| Each HUD tick | `g_apex.onTick(nowMs, navActive)` where `navActive` is the plugin's existing "another client is drawing" state (`held()` / `g_navMs`) |

`onTick` draws the speed panel into the idle nav cell in comfort mode, blanks on stale/missing data or
out of comfort, and yields whenever the nav draws. It only ever draws when enabled, so existing
behaviour is untouched when off.

## The menu switch

Add one checkbox to the CarPlay Advanced Settings menu (off by default), wired to `setEnabled`, using
the plugin's menu machinery (`plugin/CarPlayMenu.xml`, `src/texts.py`, `src/cpm.cpp` - see the
`hmi-menu` skill). That is how Apex is "installed": it ships inside the plugin and the owner turns it
on.

## The hard limit (tell the owner plainly)

The plugin draws only inside `mm-ipod`, i.e. **while an iPhone is connected over CarPlay**, and the
handles exist only **after a navigation has run** since connect. So Apex can show the panel only when:

1. an iPhone is on CarPlay, **and**
2. a navigation has run (handles learned), **and**
3. the nav is not drawing right now (cell idle), **and**
4. the car is in comfort mode.

It **cannot** run with no phone connected, or before any navigation has run. "Comfort mode in general"
(just driving, no phone) is not reachable through this plugin. `ApexMode` enforces this: `onTick`
stays blank until `setHandles` has been called.

## What is built and what still needs the car

- **Built + PC-tested:** the renderer, the decoders, the tick logic (draw / blank-on-stale /
  yield-to-nav), and `ApexMode` wired to a mock `call()` (`tests/test_apex_plugin.py`).
- **Still needs the car / the plugin build:** the actual vehicle-signal tap feeding `onVehicleFrame`
  (see `on-car-sniff.md`), the four hook calls added to the plugin, the menu checkbox, and a
  cross-compile of the plugin with the head unit's toolchain. None of that could be compiled or run
  here (no QNX/ARM head-unit toolchain, no car).
