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
| Daemon | `src/apexd.cpp` | the loop: read source, draw in comfort, blank otherwise, **yield to the nav**, redraw only on change |
| Install / uninstall | `install/` | staging placeholder + a Windows-bash driver (`apex-windows.sh`); reversible, refuses to apply until the sniff is confirmed |

### Where Apex runs on the car (important)

Reading the engine settled the architecture: the cluster can be drawn on **only through the host
CarPlay process's own MOST stream** and the HUDTerminal handles the plugin **learns** from the
navigation (`hud.h` `send()`/`request()` read the host client object directly; a standalone process
has none of that). So on the car **Apex is a mode inside the plugin**, and `PluginTransport` forwards
each draw to the plugin's own `call()`. That is also how it inherits the plugin's
**navigation priority**: the BMW navigation and CarPlay guidance own the cell, so Apex **yields** -
`apexd.cpp` blanks whenever the nav is drawing (`--nav` shows this). Nav/CarPlay always wins.

The portable half - renderer, decoders, daemon logic, blank-on-stale, yield-to-nav - runs end to end
on a PC today and is where the plugin picks Apex up. The car-only pieces are each one interface:
`CanSource.feed()` (the signal tap) and `PluginTransport`'s `pluginCall` (set when built into the
plugin).

**Uninstall leaves everything else as it was**: `install/uninstall.sh` removes **only** our tagged
start line (it does not restore the whole boot script, so a later CarPlay-plugin change is kept), stops
the daemon, and deletes our own folder. The installer **refuses to apply** until `APEX_SNIFF_CONFIRMED=1`.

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
python3 tests/test_apex.py      # renderer: draw order, comfort-off clears
python3 tests/test_candata.py   # decoders: 0x1A1 speed, 0x3A7 drive mode
```

### What is tested here vs still needs the car

| Part | State |
|---|---|
| Panel renderer (`apex.h`) - HUDTerminal call sequence, 7-seg digits, comfort gate | PC-tested + preview |
| Signal decoders (`candata.h`) - speed `0x1A1`, drive mode `0x3A7` | PC-tested |
| Daemon (`apexd.cpp`) - loop, comfort gate, redraw-on-change, **blank when stale**, **yield to nav** | PC-tested (`--sim`, `--stale`, `--nav`) |
| MOST call encoding (`most_sink.h` `MostSink`) | built; the send reuses the plugin's `call()` |
| Getting the frames on the NBT Evo (`CanSource.feed`, the MOST/CAN tap) | **needs the car** (sniff first) |
| Building Apex into the plugin so it can send (`PluginTransport.pluginCall`) | **needs the car / plugin integration** |
| Install / uninstall on the head unit | reversible by design, refuses to apply, **untested on the car** |

**What is assumed, not yet proven on a car:** that the head unit can read speed + drive mode at all,
the exact signal it reads them from, and the head-unit paths in `install/`. And the real send happens
**inside the plugin**, which is the integration step, not a standalone daemon. The app is built so that
if the sniff changes any of these, only the one isolated piece changes - the renderer, daemon,
blank-on-stale and yield-to-nav stay as they are.

`src/apex.h` is pure code (no libc but `memset`, no floating point, no division by a variable) so the
same source renders on a PC and compiles for the head unit's libc.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), the same as the work it is based on. See [NOTICE](NOTICE).
