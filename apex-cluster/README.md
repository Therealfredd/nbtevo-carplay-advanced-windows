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

## Two honest limits before you build on this

1. **It is not a live gauge.** The navigation cell redraws by swapping whole pictures, roughly **once a
   second**, and shares the cell with the built-in navigation (our text waits for the nav's text to go
   quiet). So the speed **ticks about once a second**, it does not sweep. Your real dials already show
   live speed smoothly; this panel is for slower, nav-style content. There is no way found to make it
   faster on this hardware.

2. **The live data source is the open piece.** The reference engine reads **no vehicle data at all** -
   it redraws maneuver pictures from the iPhone's CarPlay messages, and only while CarPlay navigation
   is active. A real Apex build needs two things it does not provide:
   - a **drive-mode** read - reported on **CAN `3A7` byte 4 low nibble** (0/3 comfort, 4 sport, 5
     sport+, 7 eco pro+), which reaches the graphics unit as link msg `0x6D`;
   - a **vehicle-speed** read - the head unit knows it (the nav's speed-camera distance bar counts down
     with it), but no public code here taps it.
   Neither path is verified on a specific car yet. `DataSource` in `src/apex_demo.cpp` is the stub that
   stands in for both; wiring it to the head unit is the next real step.

Because of (2), the panel also only has a cell to draw into while the navigation's HUDTerminal
instances exist (the navigation owns them; this code reuses them, it never creates them, exactly as
the reference engine does).

## Build and preview (on a PC, no car needed)

```sh
clang++ -std=c++14 -O2 -I src src/apex_demo.cpp -o apex_demo
./apex_demo 62 1        # speed 62, comfort on -> prints the call list, writes apex_cell.ppm
python3 tools/apex_preview.py   # writes docs/apex_cell.png
```

`src/apex.h` is pure code (no libc but `memset`, no floating point, no division by a variable) so the
same source renders on a PC and compiles for the head unit's libc.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), the same as the work it is based on. See [NOTICE](NOTICE).
