# NOWT

Mod for Nuclear Option (BepInEx 5).

## Controls

All keys can be changed in the settings (`BepInEx\config\nowt.*.cfg`, or F1 in game with ConfigurationManager).

### Flight (NOWT-MouseFlight)
| Control | Action |
|---|---|
| Mouse | Move the aim point; the plane flies to it |
| F8 | Turn mouse aim on / off |
| Hold C | Free look (look around without moving the aim) |
| Hold Right Mouse | Zoom |
| Mouse Wheel | Throttle up / down in steps (each direction can be rebound to a key, a mouse button or the other wheel direction) |
| Hold Left Shift | Afterburner |
| Pitch / roll / yaw keys or stick | Fly manually while held; mouse aim takes over again on release |
| F10 | Start / stop recording flight telemetry |
| F11 | Show / hide the flight debug overlay |

Flights start in the chase (third-person) view. To start in the cockpit as the game does, turn off "3. Camera > Start In Chase View".

A green flight path marker (circle with wings) shows where the aircraft is actually going, in the chase view too, so
you can notch a missile while you look around. Turn it off with "8. Crosshair > Show Flight Path Marker".

If the plane ends up deep in a stall (angle of attack well past the controller's limit), mouse aim stops chasing the
aim point, pushes the nose toward the flight path and stops any spin, then hands back once the wing flies again
("4. Flight Feel > Stall Recovery": Auto, Release to let go of the stick instead, or Off). If an aircraft rocks or
bobs its nose, the oscillation guard turns that axis down for that aircraft type ("6. Advanced > Oscillation Guard").
After updating, setting "4. Flight Feel > Reset Learned Flight Data" once clears response data learned in stalls.

### HUD (NOWT-UI)
| Control | Action |
|---|---|
| H | Show / hide objective markers |
| N | Cycle minimap zoom (2 / 4 / 8 / 16 km) |
| F9 | Write a HUD debug dump to the log |
| . (period) | Show your next missile in flight on the missile camera (after the last one, close it) |

When a missile comes at you, a small card just above the crosshair shows its seeker (IR, SARH, ARH ...) and type,
distance, time to impact and clock position ("8 O'CLOCK LOW"), plus how many more are coming, and a small chevron
by the crosshair points at it. The seeker chip turns orange and blinks under 5 s to impact or once a radar
missile's own seeker locks (**Missile Warning** in `nowt.ui.cfg`).
The threats card in the top-right corner leads with the same thing: the most urgent missile's seeker in an orange
tag, its name and seconds to impact, then its distance and clock position, the scope, and one row per other missile.

Your balance stays hidden in flight. When money changes (rearm, repair), the status message at the bottom centre shows
the cost with your new balance for a few seconds (**Funds In Flight** = Counter brings back the always-on counter).
The HUD's layout and theme rules are in [docs/hud-layout.md](docs/hud-layout.md).

### Weapons and menus (NOWT-Tweaks)
| Control | Action |
|---|---|
| Lock button, T, minimap | Select several targets, as in the game |
| Hold Left Ctrl + lock | With **One Lock At A Time** on: add a lock instead of replacing the current one |
| Hold lock button | With **Hold Select To Drop Locks** on: drop all locks (instead of the game's hold-to-paint) |
| Esc | Go back one step in menus |
| Mouse Wheel / Left-drag on the big map | Zoom / pan the map (when the game's binds are missing) |

G effects show in every view, not just the cockpit, and build up gradually: the edges close in, then the colour drains, then the picture dims to black (**3. Pilot** in `nowt.tweaks.cfg`).

### Missile locks (NOWT-LockOverhaul)
Air-to-air heat-seeking and radar missiles need a lock before they fire. Everything else fires the game's way:
surface-attack missiles (unless **Surface Missile Locks** is on), datalink and other special seekers, seekers added
by mods, and any weapon named in **Game Firing For** (names are in `LogOutput.log` on lines starting `Weapon '`).
Delete `NOWT.LockOverhaul.dll` to keep the game's own firing for everything.

| Control | Action |
|---|---|
| Fire | Start a lock on a target inside the seeker circle (heat: the target you selected, else the one nearest the nose; radar: only the target you selected) |
| Fire again once locked | Launch (the lock stays for the next missile) |
| Hold 1 | Narrow the seeker circle to pick one plane out of a crowd |
| Lock Toggle Key (unset by default) | Turn the lock sequence on or off in flight; off is the game's own select-and-fire |

**Several targets:** select them the game's way (lock button, T or the minimap), then press Fire. Every selected
target inside the seeker circle gets its own lock circle. Once locks finish, one press of Fire launches a missile at
every locked target (**Salvo Fire**; off = one missile per press, at each locked target in turn). Selected targets
that come into the circle later start locking on your next press.

**Seeker circle and lock time:** the big circle is **Seeker Circle Angle** (8 degrees from the nose to its edge;
radar missiles use **Radar Circle Angle**, 12). Holding **1** shrinks it to **Narrow Circle Angle** (2.5). A target
must stay inside for **Lock Time** (0.5 s, longer when it flies low against the ground). Set **Lock Time** to 0 for
the game's instant feel: one press locks what is in the circle and fires.

**Turning the lock sequence off:** set **Enabled** to off in `nowt.lockoverhaul.cfg` (or the NOWT settings page,
Mods tab), or give **Lock Toggle Key** a key and press it in flight. With it off, every missile fires the game's
way. **Multi-Target Locks** off goes back to one lock at a time.

Flares throw a heat lock off for a moment (firing then wastes the missile), low targets are harder to lock, and
enemy radar locks on you show on the missile radar.

## Missile camera

When you launch a missile, a live picture from it opens at the top of the screen, left of the target camera:
brackets on the missile's target, the range and time to impact, and the missile's speed. When it hits (HIT) or is
gone (SIGNAL LOST) the picture holds for 2 seconds, then shows your next missile in flight or closes. In
`nowt.ui.cfg` (or the NOWT settings page, Mods tab):

| Setting | What it does |
|---|---|
| Missile Camera Panel | Turns the panel on or off. |
| Missile Camera Key | Steps to your next missile in flight (default `.`). |
| Missile Camera Follows New Launches | Off: the panel opens only with the key. |
| Camera Panel Frame Rate | Most pictures a second the missile camera renders, default 30. |
| Missile Camera View | Seeker (out of the nose) or Chase (behind and above). |
| Missile Camera Field Of View / Resolution / Draw Distance | Picture zoom, size and how far it draws. Lower resolution and distance cost less. |

The picture looks like the cockpit's target screen: it is drawn like the game's target camera, with the same boxed
screen text. The camera renders only while the panel shows a missile in flight.

**Target Camera Hides Your Aircraft** (on by default) keeps your own wings and fuselage out of the target camera's
picture, on the HUD panel and the cockpit screen, so they can't block the target and turn the picture dark grey.

## Screen shapes (ultrawide, 16:10, 4:3)

The HUD is laid out on a 1920x1080 board and scaled so the whole board fits any screen: wider screens get extra
width, taller screens extra height, and every panel keeps its distance from the edge or centre it belongs to.
In `nowt.core.cfg` (or the NOWT settings page, "HUD Layout"):

| Setting | What it does |
|---|---|
| HUD Scale | Size of the HUD (1 = as designed). |
| Limit HUD Width | On ultrawide screens, keep the HUD in a centred area so the corner panels stay near the centre of view. |
| Max HUD Aspect | Widest shape of that area: 1.78 = 16:9, 2.39 = 21:9, 3.56 = 32:9. |

## HUD styles and other mods

| Style | How |
|---|---|
| NOWT | The default. |
| Vanilla (the game's own HUD) | Turn off **New HUD** (`nowt.ui.cfg`, or NOWT settings → HUD Style). Mouse aim and its crosshair stay. |
| UI Plus | Install UI Plus: it runs the HUD and NOWT's HUD and screens stand down (**Defer To UI Plus**). |
| UI Plus, shared | Also turn on **Share HUD With UI Plus** (`nowt.core.cfg`): UI Plus styles the game's HUD (Arcade, Thunder, Native...) and NOWT keeps only the parts ticked under **4. With UI Plus** in `nowt.ui.cfg`, by default its spawn and hangar screens. Hide anything you keep from NOWT in UI Plus's layout editor so it isn't drawn twice. |

Other mods NOWT works with (each can be switched off under **3. Mod Compatibility** in `nowt.core.cfg`):

| Mod | What NOWT does |
|---|---|
| Ground Control (RTS) | Stands down in its Commander view (no mouse aim, HUD, Esc, map or camera handling) and leaves its Toggle Commander key (F8) to it. Give NOWT's mouse-aim toggle another key if you use both. |
| Ace Combat Reloads | The weapons panel shows reserves ("12+24") and reload progress bars. |
| NO Aces High | NOWT's bottom panels rise above its squadron health bars (and its threat gauge, if you move it to the bottom), and the target camera drops below the gauge at the top centre, while they show. During its cinematic squadron intro, NOWT's HUD, crosshair and G effects stand down. Its threat gauge and squadron health bars are drawn as NOWT cards at the spots set in its layout (**Restyle NO Aces High** in `nowt.ui.cfg`; off keeps its own look, with the gauge text kept on one line). Its **ACES** button appears in NOWT's main menu. |

## Building

The mod builds against the game's own DLLs, so it needs a Nuclear Option install with BepInEx 5:

```
dotnet build NOWT.sln -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option\\"
```

Add `-p:Deploy=false` to build without copying the DLLs into `BepInEx\plugins\NOWT`.

Logic that doesn't touch Unity or the game (layout maths and similar) lives in its own files and is unit
tested without the game; CI runs these tests on every pull request:

```
dotnet test tests/NOWT.Tests
```

## Credits

The missile camera panel builds on ideas from two other Nuclear Option mods:

- [Missile Cam](https://github.com/Talamander/no-missile-cam) by Talamander (MIT licence): finding your own
  missiles in flight by owner id and holding the view after an impact.
- Missile Screen by byt[0]rpilot ([source](https://github.com/the-cat-d/MissileScreen)): a camera riding the missile,
  shown on a screen with the target boxed over it. Missile Screen has no licence, so NOWT uses it as a design
  reference only and copies none of its code.
