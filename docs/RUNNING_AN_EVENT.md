# Running Jezero VR at an event

This guide is for anyone showing Jezero VR to the public with a Quest 3 and a
Windows PC. It is based on how it ran at Imperial College London's RSM175 event.
Nothing here needs Unity or code. The last section is a one-page sheet for the
helpers on the day.

## Before the day

**Equipment**
- A Windows PC with a VR-capable GPU (an NVIDIA RTX 2060 SUPER is known to work)
  and a USB 3 port.
- A Meta Quest 3 with both Touch Plus controllers, a **USB Link cable** (USB 3,
  ideally 3 m or longer), and spare AA batteries.
- A monitor that visitors and queuers can see. The PC window mirrors what the
  headset wearer sees.
- Optional: a battery strap or power bank for the headset (see "Power" below),
  face-interface covers and cleaning wipes.

**Software (allow an hour, with internet)**
1. Download the Windows build from the project's [Releases](../../../releases),
   unzip it to a local folder, and put a desktop shortcut to `JezeroVR.exe` on
   the desktop.
2. Install **Meta Horizon Link** on the PC and sign in with the Meta account used
   on the headset. In Link's **Settings > General**, make sure Link is the
   **active OpenXR runtime** and **Unknown sources** is allowed. Jezero VR does
   not come from the Meta store.
3. Update the headset and the Link app now, not on the day.
4. Do a full dry run with the cable you'll actually use: start Link in the
   headset, launch Jezero VR, and check the table appears and every control works.
5. Set up the headset's boundary for the space you'll use. Visitors stand and
   lean, so a clear area of about 2 × 2 m around the table spot is enough.

**On the day the PC can be offline.** The app needs no internet connection.

## Setting up (each morning)

1. Turn the PC on and sign in.
2. Plug the Quest 3 into the PC with the Link cable.
3. Open **Meta Horizon Link** on the PC and leave it open all day.
4. Put the headset on. In the headset: **Quick Settings → Link → Launch**. You
   should end up in the grey/blue Link home space.
5. Double-click **Jezero VR** on the PC. The Mars tabletop appears in the headset
   after about 30 seconds (the model stays hidden until all the terrain has loaded).

Start Link in the headset *before* opening Jezero VR. If Jezero VR opens first,
it shows on the monitor only.

The table places itself in front of whoever puts the headset on, at a height
suited to their eye level, about a second after it's worn.

## Running sessions

- **Session length:** 3–5 minutes per visitor works well for a queue. People
  understand the model within a minute.
- **Brief visitors before the headset goes on:** "Lean in to zoom. The right
  stick spins it. Hold a trigger for place names. Press A to change the map." The
  information panel in the headset repeats this.
- **Seated or shorter visitors:** push the left thumbstick left to lower the
  table, or use **Recentre table** on the panel.
- **Between visitors:** point at **Reset visit** on the panel and press A. This
  restores the view, rotation and size. Restarting the app does the same.
- **Hygiene:** wipe the face interface and controllers between visitors, or use
  disposable covers.

## Power

The Quest 3 charges slowly, or not at all, while running over a Link cable. A
full battery lasts roughly two hours of continuous use. Use a battery strap or
power bank, or swap headsets and let one rest during quiet periods.

## One-page sheet for helpers

### Visitor controls

| Control | Does |
|---|---|
| Lean in / step closer | Zoom in. Detail sharpens as you get closer. |
| Right thumbstick left/right | Rotate the model |
| Left thumbstick up/down | Make the model bigger / smaller |
| Left thumbstick left/right | Lower / raise the table |
| Hold either trigger | Show place names |
| **A** button | Press the panel button you are pointing at, otherwise switch map view |
| **B** button | Bring the information panel next to you |

### If something goes wrong

| Problem | Fix |
|---|---|
| Picture on monitor but not in headset | Close Jezero VR (Alt+F4 on the PC). In the headset, start Link. Double-click Jezero VR again. |
| Headset shows black / frozen / "Link disconnected" | Unplug and replug the cable at the headset, start Link again in the headset, then restart Jezero VR. |
| App frozen or behaving oddly | Alt+F4 on the PC, then double-click Jezero VR again. |
| Model huge, tiny or at an odd height | Point at **Reset visit** on the panel and press A, or restart the app. |
| Table in the wrong place | **Recentre table** on the panel, with the visitor standing where they'll stay. |
| Controllers not showing | Press a button on each controller to wake it. Check the batteries. |
| Still stuck | Restart the PC, then repeat the morning setup steps. |

### Please don't

- Sign out of Meta Horizon Link or the PC's Windows account during the event.
- Accept app or Windows updates during the event.
- Move or rename the Jezero VR folder.

More fixes are in [TROUBLESHOOTING.md](TROUBLESHOOTING.md).
