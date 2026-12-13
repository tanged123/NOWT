# HUD layout and theme

The rules every NOWT-UI flight HUD panel follows. They replace one-off positions and per-panel styling, so the HUD
reads as one quiet instrument set: personality comes from the aircraft and the world, not the panels.

![Target layout](images/hud-layout-target.jpg)

*Target layout on a 3440x1440 screen (mockup: the camera pictures and damage diagram are cut from a game
screenshot). The coloured top edge on the missile card is not part of the rules.*

All sizes are reference pixels on NOWT's 1920x1080 HUD board; they scale with the screen height.

## Grid

- **Screen margin 32**: a panel's outer edge sits 32 from the screen edge it is pinned to.
- **Gap 8** inside a group, **16** between groups.
- Every panel belongs to a zone. Nothing floats outside one.

| Zone | Pinned to | Width | Holds |
|---|---|---|---|
| L1 Flight | top-left | 400 | one panel: speed, altitude; Mach, G, AoA, fuel; throttle |
| L2 Kill feed | under L1 | 520 | kill feed lines, plain text on the world |
| BL Systems | bottom-left, over the weapons | 320+ | one row, bottom-aligned, 8 apart: a systems card (countermeasures and capacitor, split by thin rules), then nozzle, gear and brake panels while they show; all 62 high |
| BL Weapons | bottom-left | 320 | one card: selected weapon as the bright top row, the rest as dim rows |
| TC Cameras | top centre, top at 32 | 2 x 396 | missile camera left, target camera right, 396 x 236 each, 16 apart; one alone is centred |
| R1 Threats | top-right | 300 | missile radar card: most urgent missile's seeker, name and time to impact on top, then the scope, then one row per other missile |
| R2 Damage | under R1 | 300 | the game's own damage diagram for your aircraft |
| R3 Map | bottom-right | 300 | game message stack, then the minimap card with its map / heading header inside |
| BC Status | bottom centre | fits text | status messages and receipts |
| C Crosshair | screen centre | 400 x 500 | range bar, missile warning, hit feed |
| Comms | bottom centre, bottom 180 up (Corners); top-left (Centre tapes) | 1000 / 500 | radio subtitles (NO Aces High's AWACS and aces): speaker label over the line, newest at the bottom |

## Flight data layouts

Setting **Flight Data Layout** picks one of two layouts. Everything else stays in its zone.

- **CentreTapes** (default): zone L1 is replaced by line work round the crosshair (`CentreTapes`). Speed and height
  above ground sit in open 150 x 46 boxes 214 either side of the centre, Mach / G / AoA under the speed, climb rate
  and height above sea under the height. Each box has a 240-high scrolling tape on its inner side (ticks every
  10 km/h or kt, 50 m or 100 ft; every fifth long) with a caret at the current value, and a slim bar beside it:
  fuel on the left, throttle on the right (amber past the afterburner detent at 85%). A 400-wide heading tape
  hangs 300 below the top, under the camera pair. The free top-left corner takes the radio subtitles, and the
  kill feed sits under them.
- **Corners**: the flight block at the top-left (zone L1), radio subtitles at the bottom centre.

Helicopters always use Corners, since the heli HUD has its own centre altimeter.

## Panels

The HUD is open symbology on the world, not a set of cards: a combat flight sim, not a spreadsheet.

- **No panel fills.** Values, labels and feeds sit straight on the scene. Every label gets a soft dark shadow
  (`Ui.ShadowAll`, run over the HUD and feed layers once a second) so it reads over bright cloud.
- The only fills left: a faint scrim behind the minimap's own drawing (`HudScrim`), and solid amber or orange tags
  for real danger (a missile's seeker, NO ESCAPE / TOO CLOSE).
- Parts of a group are split by spacing or a thin rule, never by boxes. Frames are thin light-blue lines (`HudLine`).
- Selection is bright text and a small marker. Unselected items are dim plain rows. No selection fills.
- No slants and no coloured edge strips.

## Type

- Barlow, the game's regular-width UI font, with tabular figures.
- Labels: small uppercase, tracked 0.09 em, light blue, above the value.
- Values: 42 (speed, altitude), 24 (other flight values), 15 to 18 (notices, feed). Units small and light blue after the number.
- Names and messages keep the game's mixed case.

## Colour (`Ui.Hud*` in `src/NOWT.Core/Ui/Ui.cs`)

| Token | Value | Means |
|---|---|---|
| `HudOpen` | clear | panels: no fill |
| `HudScrim` | `#060B10` at 45% | only behind the minimap's drawing |
| `HudLine` | `#C1D2E3` at 75% | thin frame lines and corner marks |
| `HudInk` | `#0C151F` | text on a solid amber or orange tag |
| `HudPaper` | `#F3F7FA` | values |
| `HudLabel` | `#C1D2E3` | labels and units |
| `HudCaution` | `#EFBB69` | caution (AoA, G, fuel over their limits; afterburner), focus, your side's speakers on the radio |
| `Orange` | `#FF7A45` | danger only: incoming missiles, failures, past a hard limit, enemy speakers on the radio |
| `HudRule` | `#465565` | rules, empty tracks |
| `HudGauge` | `#A2C6DE` | filled part of a slim gauge; your side's names |
| `HudPeach` | `#FFCD8B` | other names in the kill feed |

## Money

The balance is hidden in flight (**Funds In Flight = Receipt**, the default). When money changes, the status line that
reports it (for example "Rearmed 100% complete - cost: $415.0k") shows the game's confirmed new balance after it and
stays at least 4 s. **Counter** keeps the old always-on counter.

## Status

- Done: theme tokens, L1 flight panel with the throttle folded in, L2 kill feed, BC receipts, BL systems row and
  weapons card (sizes in `src/NOWT.Core/Ui/BottomLeftLayout.cs`), R1 threats card with the threat type first, TC camera pair
  (sizes in `src/NOWT.Core/Ui/CameraPair.cs`), R3 message stack and minimap card with its header inside.
- R2 is the game's own damage diagram, moved into place by `StatusDisplayMover`; it keeps the game's look.
