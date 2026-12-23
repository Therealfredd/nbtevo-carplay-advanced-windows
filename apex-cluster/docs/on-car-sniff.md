# Finding the live speed + drive-mode signals on the car (listening only)

The Apex panel needs two values on the head unit: **vehicle speed** and **drive mode**. The decoders
for both are written and PC-tested (`src/candata.h`); what is unknown is whether, and how, the **NBT
Evo head unit** can see them. This is the plan to find that out on the car.

> [!IMPORTANT]
> **Nothing here changes the car.** Every step is read-only: listen, log, undo. Do it with the **car
> parked**, handbrake on, and **engine running or a charger connected**. SSH on the head unit closes
> again at the next restart, so leaving SSH on is not a permanent change. Write logs only to a **USB
> stick (FAT32)** or to `/dev/shmem` (head-unit RAM, wiped at restart), never to the system itself.
> Do not code or flash anything.
>
> Commands marked **[UNVERIFIED]** have not been confirmed on an NBT Evo from here. Treat them as
> "try and see", and stop if a command is not found or errors, rather than forcing it.

There are two separate questions, and two captures that answer them.

---

## Part 1 - Is the encoding right on *your* car? (external, fully standard)

This confirms the `candata.h` decode against your actual F33, independent of the head unit. It proves
the signal exists on the bus; it does **not** prove the head unit can read it (Part 2 does that).

**You need:** a laptop and a CAN interface on the OBD port (a BMW ENET cable does **not** carry raw
CAN; you need a K+DCAN or a proper CAN/OBD adapter), plus a capture tool (SavvyCAN, BusMaster, or
`candump` on Linux with a SocketCAN adapter).

**Drive mode - `0x3A7` (can be done parked):**
1. Start the capture, logging all frames with timestamps.
2. Leave the drive-mode switch in **Comfort**, wait 5 s.
3. Press to **Sport**, wait 5 s. Then **Sport+** (if fitted), then **Eco Pro**, 5 s each. Note the
   wall-clock time of each press.
4. Stop the capture.
5. In the log, look at message **`0x3A7`, byte 4 low nibble**: it should read `0`/`3` in Comfort, `4`
   in Sport, `5` in Sport+, `7` in Eco Pro+. If it is a different ID or byte on your car, that is
   exactly what we want to learn.

**Speed - `0x1A1` (needs the car to move):** speed is 0 while parked, so to see it change you need a
short, low-speed roll in a safe private space, with a second person, **or** skip it and we take the
encoding as read (it is well documented). If you do capture it: watch `0x1A1`, bytes 2-3
little-endian, divided by 64 = km/h.

**Undo:** unplug the adapter. Nothing was written.

**Bring back:** the capture file (or just the `0x3A7` rows with the times you pressed the switch), and
the `0x1A1` rows if you rolled.

---

## Part 2 - Can the *head unit* see them? (on the NBT Evo, over SSH)

This is the one that decides the project, and the one I could not verify from here. The head unit is a
**MOST** node: it already receives some vehicle signals that way (it gets the clock from a MOST
message, and knows speed for the nav's speed-camera bar). The goal is to catch speed and drive mode
arriving at the head unit.

1. **Turn SSH on** with the bavarian-ssh-client *Enable SSH* button only. Connect:
   `ssh root@169.254.199.99` (the ENET address the Windows app uses). **[UNVERIFIED password/flow for
   your unit]**
2. **Prepare a RAM log**, so nothing touches the disk:
   ```sh
   : > /dev/shmem/sniff.log        # a fresh empty file in RAM
   ```
3. **Find the service that holds vehicle signals.** Look, read-only, at the running processes and at
   any signal/property store: **[UNVERIFIED - exact names differ]**
   ```sh
   pidin a 2>/dev/null | grep -i -E 'vehicle|signal|kombi|cid|most'   # list processes
   ls -l /dev/shmem /pps 2>/dev/null                                   # QNX often exposes a PPS tree
   ```
   On QNX, live signals are often under a **PPS** path (`/pps/...`) you can `cat` read-only. If a
   `/pps` tree exists, that is the most promising place for speed and a drive-mode value.
4. **Watch a value change.** With a candidate found, read it repeatedly while a helper toggles the
   drive-mode switch, and append to the RAM log: **[UNVERIFIED path]**
   ```sh
   while true; do cat /pps/<candidate> >> /dev/shmem/sniff.log 2>/dev/null; sleep 1; done
   ```
   Press the switch Comfort -> Sport a few times; note the times. Ctrl-C to stop.
5. **If nothing obvious is exposed**, the reliable route is to log the MOST traffic the head unit
   already receives, which is a small addition to the plugin's existing MOST logging (a dev step, not
   a stock command) - that is what I would build next from the capture, rather than have you run it
   blind.
6. **Copy the log off** to a FAT32 USB stick (the only writable external path the findings confirm),
   then delete the RAM copy:
   ```sh
   cp /dev/shmem/sniff.log /<usb-mount>/sniff.log && rm /dev/shmem/sniff.log
   ```
   **[UNVERIFIED USB mount path]**

**Undo:** everything was in RAM or on your USB stick. Restart the head unit (or just let it sleep) and
SSH closes and `/dev/shmem` clears on its own. No coding touched.

**Bring back:** `sniff.log`, and the times you toggled the switch.

---

## What happens with what you bring back

- Part 1 confirms (or corrects) the CAN decode for your car - a quick change to `candata.h` if needed.
- Part 2 tells us whether the head unit can see speed + mode at all:
  - **If yes** (a PPS value or a MOST signal moves with the switch / with speed): I wire `feed()` to
    it and the panel can run in comfort mode as designed.
  - **If no**: the fallback is to draw the panel only while CarPlay navigation is active, using data
    already flowing - a smaller result, which I would put to you before building.

Nothing in this plan is irreversible, and none of it has to run until you choose to.
