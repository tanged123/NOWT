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
| Mouse Wheel | Throttle up / down |
| Hold Left Shift | Afterburner |
| Pitch / roll / yaw keys or stick | Fly manually while held; mouse aim takes over again on release |
| F10 | Start / stop recording flight telemetry |
| F11 | Show / hide the flight debug overlay |

### HUD (NOWT-UI)
| Control | Action |
|---|---|
| H | Show / hide objective markers |
| N | Cycle minimap zoom (2 / 4 / 8 / 16 km) |
| F9 | Write a HUD debug dump to the log |

### Weapons and menus (NOWT-Tweaks)
| Control | Action |
|---|---|
| Hold Left Ctrl + lock | Add a lock instead of replacing the current one |
| Hold lock button | Drop all locks |
| Esc | Go back one step in menus |
| Mouse Wheel / Left-drag on the big map | Zoom / pan the map (when the game's binds are missing) |

## Screen shapes (ultrawide, 16:10, 4:3)

The HUD is laid out on a 1920x1080 board and scaled so the whole board fits any screen: wider screens get extra
width, taller screens extra height, and every panel keeps its distance from the edge or centre it belongs to.
In `nowt.core.cfg` (or the NOWT settings page, "HUD Layout"):

| Setting | What it does |
|---|---|
| HUD Scale | Size of the HUD (1 = as designed). |
| Limit HUD Width | On ultrawide screens, keep the HUD in a centred area so the corner panels stay near the centre of view. |
| Max HUD Aspect | Widest shape of that area: 1.78 = 16:9, 2.39 = 21:9, 3.56 = 32:9. |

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
