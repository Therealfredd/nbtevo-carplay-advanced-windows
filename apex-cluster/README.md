# 6wb-apex-comfort-cluster

Draws an **"Apex"** panel in the navigation area of a BMW F-series **6WB** digital cluster (iDrive 6 /
NBT Evo), in **comfort mode**: the current **speed** as big 7-segment digits with an orange accent,
the unit (`mph`), and the drive-mode label (`COMFORT`).

It is a new work in the style of [st1ng/nbtevo-carplay-advanced](https://github.com/st1ng/nbtevo-carplay-advanced)
and the F33 6WB drawing findings in
[PirouetteFlip/bmw-evo-id6-carplay-advanced-6wb](https://github.com/PirouetteFlip/bmw-evo-id6-carplay-advanced-6wb):
it builds the same **HUDTerminal** draw calls the BMW navigation uses, over MOST, into the cluster's
picture and text cells.

> [!WARNING]
> **Use this entirely at your own risk, only on a car you own, never while driving.** It changes how
> the head unit drives the cluster. A mistake, an unsupported software build, a flat battery or a
> pulled cable can leave the head unit or cluster not working, and may affect your warranty. It comes
> with no warranty and no promise of support. This is unofficial and not made, checked or supported by
> the original authors, BMW, MINI, Apple or Harman.

## What it does (and what the hardware allows)

The cluster draws its own **dials, scales, needles and background** from signed firmware. SSH on the
head unit **cannot** touch those. The only area the head unit can draw into is the **navigation area
between the dials** - a picture cell (221 x 158) and a few text cells - in the cluster's **fixed
palette** (a handful of theme colours, day/night differ, not per drive mode). So this panel is flat
shapes and text, not a re-skinned gauge.

`src/apex.h` renders the panel into those cells:

| Cell | Content |
|---|---|
| picture (221 x 158) | current speed, big 7-segment digits + a thin orange accent bar |
| unit text | `mph` (follows the car's unit setting) |
| street text | `COMFORT` (the live drive mode) |

`render(sink, handles, speedMph, comfortOn)` emits the ordered HUDTerminal calls through a `Sink` the
caller owns (so the transport is swappable and the renderer is testable). When `comfortOn` is false it
clears our drawing and hands the area back to the navigation.

## The app

| Piece | File | What |
|---|---|---|
| Renderer | `src/apex.h` | builds the panel's HUDTerminal calls |
| Decoders | `src/candata.h` | speed (`0x1A1`) + drive mode (`0x3A7`) from vehicle frames |
| Data source | `src/source.h` | **one swappable place** for the live data: `SimSource` (PC) or `CanSource` (car). Blanks when data is **missing or stale** - never a wrong speed. |
| Draw transport | `src/most_sink.h` | `MostSink` turns each draw step into a MOST call: `PcLogTransport` (PC) or `PluginTransport` (car) |
| Tick | `src/apex_tick.h` | the decision, one tick: draw in comfort, blank otherwise, **yield to the nav**, redraw only on change |
| Plugin mode | `src/apex_plugin.h` | `ApexMode`: the **off-by-default** mode the plugin drives (see `docs/INTEGRATION.md`) |
| PC harness | `src/apexd.cpp` | exercises the tick on a PC (`--sim`, `--stale`, `--nav`); there is no daemon on the car |

### Where Apex runs on the car (important)

Reading the engine settled the architecture: the cluster can be drawn on **only from inside the
plugin** (`librghook.so` in `mm-ipod`), through its own MOST stream and the HUDTerminal handles it
**learns** from the navigation. A standalone process has none of that, so there is **no daemon** -
**Apex is an off-by-default mode inside the plugin** (`ApexMode`), and `PluginTransport` forwards each
draw to the plugin's own `call()`. With the switch off, nothing in Apex runs and CarPlay is unchanged.
It inherits the plugin's **navigation priority**: the nav and CarPlay guidance own the cell, so Apex
**yields** and blanks whenever they draw (`--nav` shows this). Nav/CarPlay always wins.
`docs/INTEGRATION.md` has the four hook points and the menu switch.

**Hard limit:** the plugin draws only while an **iPhone is on CarPlay** and only **after a navigation
has run** (that is when the handles exist). So Apex shows only with a phone connected, post-nav, in
comfort, when the cell is idle. It **cannot** do "comfort mode in general" (no phone / before any nav).
`ApexMode` enforces this: it stays blank until the handles are learned.

## Two honest limits before you build on this

1. **It is not a live gauge.** The navigation cell redraws by swapping whole pictures, roughly **once a
   second**, and shares the cell with the built-in navigation (our text waits for the nav's text to go
   quiet). So the speed **ticks about once a second**, it does not sweep. Your real dials already show
   live speed smoothly; this panel is for slower, nav-style content. There is no way found to make it
   faster on this hardware.

2. **The live data source is split into a done part and an open part.** The reference engine reads
   **no vehicle data at all** - it redraws maneuver pictures from the iPhone's CarPlay messages, only
   while CarPlay navigation is active. The two values Apex needs are:
   - **drive mode** - CAN `3A7`, byte 4 low nibble (0/3 comfort, 4 sport, 5 sport+, 7 eco pro+);
   - **vehicle speed** - CAN `1A1`, bytes 2-3 little-endian, value / 64 = km/h (converted to mph).

   `src/candata.h` **decodes both** and keeps the latest values (`CanDataSource`). That decoder is
   **done and PC-tested** (`tests/test_candata.py`): given the frames, it yields 62 mph + comfort.

   What is **not** done, and needs the car: **getting those frames on the head unit.** The NBT Evo is
   a MOST node that reads vehicle signals over MOST (it gets the clock from MOST `fkt 515`, and knows
   speed for the nav's speed-camera bar), so the likely tap is a MOST signal, found by **sniffing what
   the head unit already receives** - exactly how the time message was found. The raw K-CAN decode
   above is the reference encoding and the fallback if the vehicle bus is tapped directly (gateway /
   ENET). Until that sniff is done on a car, `feed()` has nothing real to feed.

Because of (2), the panel also only has a cell to draw into while the navigation's HUDTerminal
instances exist (the navigation owns them; this code reuses them, it never creates them, exactly as
the reference engine does).

## Build and preview (on a PC, no car needed)

```sh
clang++ -std=c++14 -O2 -I src src/apex_demo.cpp -o apex_demo
./apex_demo 62 1        # speed 62, comfort on -> prints the call list, writes apex_cell.ppm
./apex_demo can         # same, driven by decoded sample CAN frames (CanDataSource)
python3 tools/apex_preview.py   # writes docs/apex_cell.png
./build.sh                      # builds the host binaries and runs every test
```

### What is tested here vs still needs the car

| Part | State |
|---|---|
| Panel renderer (`apex.h`) - HUDTerminal call sequence, 7-seg digits, comfort gate | PC-tested + preview |
| Signal decoders (`candata.h`) - speed `0x1A1`, drive mode `0x3A7` | PC-tested |
| Tick (`apex_tick.h`) - comfort gate, redraw-on-change, **blank when stale**, **yield to nav** | PC-tested (`--sim`, `--stale`, `--nav`) |
| Plugin mode (`apex_plugin.h` `ApexMode`) - **off by default**, draws via a mock `call()`, blank until handles known | PC-tested (`test_apex_plugin.py`) |
| MOST call encoding (`most_sink.h` `MostSink`) | built; the send reuses the plugin's `call()` |
| The vehicle-signal tap feeding `onVehicleFrame` | **needs the car** (sniff first) |
| The four plugin hook calls + the menu switch + a head-unit cross-compile | **needs the plugin build / car** |

**What is assumed, not yet proven on a car:** that the head unit can read speed + drive mode at all,
and the exact signal. The real send happens **inside the plugin** (`docs/INTEGRATION.md`); that wiring
and a head-unit cross-compile could not be done here (no QNX/ARM toolchain, no car). The code is built
so that if the sniff changes anything, only the one isolated piece changes - the renderer, tick,
blank-on-stale and yield-to-nav stay as they are.

`src/apex.h` is pure code (no libc but `memset`, no floating point, no division by a variable) so the
same source renders on a PC and compiles for the head unit's libc.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), the same as the work it is based on. See [NOTICE](NOTICE).
