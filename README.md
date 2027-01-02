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

**Helicopters and tiltrotors with the keys:** hold a pitch or roll key to lean, let go to level out. Flying slowly,
letting go also stops the aircraft; faster than about 125 km/h the nose stays where you let go, so it keeps cruising,
and only the bank levels. It works with mouse aim off (F8) and while your keys override mouse aim. A tiltrotor goes
back to the game's own controls as its rotors swing forward. Angles, speed of response and an off switch are under
"9. Helicopter Keys" in `nowt.mouseflight.cfg`.

**How much mouse aim rolls:** a small move of the mouse to the side is flown with the rudder first, and the wings follow
gently; bigger turns still roll and pull. A slow helicopter, or a tiltrotor with its rotors up, turns on its rotor mast
and only starts to bank into turns with speed. Two settings from 0 (as flat as it can) to 1 (banks for everything), both
0.4 at first: "4. Flight Feel > Roll Amount" for planes, "5. Helicopter Tuning > Roll Amount" for helicopters. Both are also on the Mods tab of the settings.

**Tiltrotors with mouse aim:** while the rotors point up, the nose goes where the mouse points: down to speed up, up
to slow down. In the hover it goes to 35 degrees at most ("4. Jet Tuning > Tiltrotor Max Pitch"). With the mouse near
the horizon and flying slowly, the aircraft stops and holds its position.

**Project Wingman Mk.1 with its skids out:** it hovers and levels itself, so mouse aim only turns it. W and S drive it forward
and back, A and D slide it sideways, arrow up and down climb and sink.

Flights start in the chase (third-person) view. To start in the cockpit as the game does, turn off "3. Camera > Start In Chase View".

If the plane ends up deep in a stall (angle of attack well past the controller's limit), mouse aim stops chasing the
aim point, pushes the nose toward the flight path and stops any spin, then hands back once the wing flies again
("4. Flight Feel > Stall Recovery": Auto, Release to let go of the stick instead, or Off). If an aircraft rocks or
bobs its nose, the oscillation guard turns that axis down for that aircraft type ("6. Advanced > Oscillation Guard").
After updating, setting "4. Flight Feel > Reset Learned Flight Data" once clears response data learned in stalls.

Held keys go straight to the game's fly-by-wire. On a jet whose own angle-of-attack limiter is too weak to matter (the
F-16M King Viper), a slow, nose-high pull could flip it into a stall it can't leave, so NOWT holds a held pull under the
limit mouse aim uses ("4. Flight Feel > Key Stall Protection"). Other aircraft, and the F-16M with its Stability Assist
off, take the full pull as before. If a jet ever does flip, the log gets one line, "flipped", with the last three seconds.

### HUD (NOWT-UI)
| Control | Action |
|---|---|
| H | Show / hide objective markers |
| I | Hide / show everything drawn over the view: NOWT's HUD, the game's and other mods' ("Hide HUD Key") |
| N | Cycle minimap zoom (2 / 4 / 8 / 16 km) |
| F9 | Write a HUD debug dump to the log |

With the HUD hidden, aiming, locks and radio voices go on as usual. It shows again while a menu, the big map or the chat
is open, and comes back for good with your next aircraft or mission.

With guns selected and a target locked, the chase view shows a gun lead pip like the game's cockpit one: a ring where
to point the gun so the rounds meet the target. Put the nose marker on it and fire; its dot fills in when the shot is
good. While it shows, the nose marker sits on the gun line at the target's range so the two line up from behind the
aircraft ("Gun Lead Pip" in `nowt.ui.cfg`).

The enemy your lock button would take has its name under its marker, so you know what you lock when several stand close
together ("Next Target Name" in `nowt.ui.cfg`).

A thin arc around your aircraft points toward each missile aimed at you: the top is ahead of the view, the bottom behind
it. It is faint and green while the missile is far, and longer and brighter as it comes: yellow while it closes in, red
when it is about to hit. The letters beside it say what it is: IR for a heat seeker, RDR for a radar missile ("Missile Arcs" in `nowt.ui.cfg`).

When a radar missile is aimed at you, the chase view shows the game's notch cue: a tall box where to put the flight
path marker to beam the missile's radar (the launching radar for a semi-active missile). The one whose radar is on you
is bright, with its seeker and distance; up to two more show dim. Like the game's, the box pulses yellow and red
(green and yellow while the missile is still searching) until your flight path is lined up with it. Lined up it holds
steady yellow, and turns steady green once the missile really has no lock on you ("Notch Cue" in `nowt.ui.cfg`). Beaming
makes chaff and jamming far more effective but rarely breaks a lock by itself.

The label on the notch box and the missile radar say what a radar missile sees, straight from the game: **NO LOCK** while
its radar can't find you, **LOST YOU** for 3 seconds after it gives up. It needs 2 to 4 seconds without a lock to give up,
and until then it can find you again. After that it still flies to where it expects you, with a working fuse, so turn away
when you see LOST YOU.

Under the minimap, ECM shows its strength now, such as **ECM 40%**. It follows the capacitor: full while that is well
charged, then falling as it empties. A weak jammer only works very close to a perfect notch, so save it for the last few
seconds and let the capacitor refill in between.

Under the minimap, the countermeasure that answers the missile coming at you turns amber: FLR for a heat seeker, ECM for
a radar missile. It pulses until you have it selected, then stays steady. The nearest missile decides; with both sorts
within 5 km, both light up. Neither helps against optical, laser and anti-radiation missiles ("Countermeasure Advice" in
`nowt.ui.cfg`).

Incoming missiles can also show on the minimap, off by default since the missile radar already lists them: a dart
pointing the way each one flies, a line from you to it, and its seeker and seconds to impact ("Minimap Missile Tracks"
in `nowt.ui.cfg`).

With the game's 3D HUD on, the chase view also gets back what 0.35 draws only on the cockpit glass: the landing
lineup (runway outline and glideslope), the airbase / taxi marker, mission objective markers, the laser-guided and
bomb sights, turret gun sights and the name of a friendly aircraft you look at. The cockpit keeps the 3D HUD's own.

On the flight HUD, green is what the aircraft measures and the map; what somebody says and what something is called
(radio, messages, kills, objective names) is white, in the menus' font. The map you pick an airbase on stands on a solid
dark background.

Objective and airbase labels make room for the HUD's own pieces, such as the weapon line and the minimap, and for each
other. Only the text moves: the arrow or dot stays on its point. On the minimap an objective's name shows
where there is room for it; of those off the map only the nearest is named, the others are diamonds at the edge. On the
full-screen map (M) the names move clear of each other and of the markers.

A green flight path marker (circle with wings) shows where the aircraft is actually going, in the chase view too, so
you can notch a missile while you look around. NOWT hides the game's own velocity vector, so this puts it back. Turn it
off with "8. Crosshair > Show Flight Path Marker" in `nowt.mouseflight.cfg`.

### Weapons and menus (NOWT-Tweaks)
| Control | Action |
|---|---|
| Lock button, T, minimap | Select several targets, as in the game |
| Hold Left Ctrl + lock | With **One Lock At A Time** on: add a lock instead of replacing the current one |
| Hold lock button | With **Hold Select To Drop Locks** on: drop all locks (instead of the game's hold-to-paint) |
| Caps Lock | Defensive target: drop all targets, select the nearest missile coming at you, and switch to the best weapon for shooting it down (a short range heat seeker first; **Switch To Counter Weapon**). Press again after firing to take the next nearest one you haven't fired at |
| Double tap lock button | With **Double Tap Lock For Defensive Target** on (for controllers): same as Caps Lock while a missile is coming at you |
| V (the game's Next Countermeasure key) | Switch countermeasure, now with a sound: two soft pops for flares, a rising electronic sweep for ECM |
| Hold Y | Release flares and jam with ECM at the same time, whichever is selected |
| U | Make the game's Countermeasures key (X) do both; press again for the selected one only |
| W, A, S, D while watching another unit | Take the camera around it: circle, closer, farther off (Left Shift is faster). The game's free camera binds, up and down too. Only without an aircraft of your own (**Keep Watched Unit**) |
| Space while watching another unit | Let go of it and stay in the free camera (**Let Go Key**) |
| Esc | Go back one step in menus |
| Mouse Wheel / Left-drag on the big map | Zoom / pan the map (when the game's binds are missing) |

Flares and ECM (**6. Countermeasures** in `nowt.tweaks.cfg`): firing both costs what it costs in the game, so flares run out and ECM drains the capacitor. An aircraft with only one of them uses that one. In multiplayer it works when you host. **Switch Sound Volume** at 0 turns the switch sounds off. **Jammer Volume** sets how loud your own ECM is while it jams; it is now as loud in the chase view as in the cockpit.

G effects show in every view, not just the cockpit, and build up gradually: the edges close in, then the colour drains, then the picture dims to black (**3. Pilot** in `nowt.tweaks.cfg`).

Pilot skill (**3. Pilot > Pilot Skill** in `nowt.tweaks.cfg`, or **Your pilot** on the Customize Mission page) sets how much G your pilot takes:

| Level | Can hold without blacking out | Blacks out at a steady 9 G after | At 13 G after |
|---|---|---|---|
| Rookie | 5.5 G | 5 s | 2 s |
| Experienced (default, vanilla) | 7 G | 10 s | 4 s |
| Veteran | 8.5 G | 49 s | 6 s |
| Ace | 10.5 G | never | 12 s |

The ADFX-02 Morgan, XFA-27 Scarface and CFA-44 Nosferatu slow the loss down by themselves: in those a pilot lasts about twice as long.

**Grows with rank** starts at rookie and reaches ace near the top rank as you rank up in a mission. The pick stays for every mission until you change it, and the hangar's check step shows the level you fly at. Only your own pilot has a G limit: AI pilots never black out in this game. In a multiplayer game someone else hosts, the game's own pilot flies.

Camera inertia (**4. Camera Inertia** in `nowt.tweaks.cfg`, idea from JUSTJ7780's Inertia mod): in the cockpit the view lags a little behind rolls, pitches and yaws and then catches up, like a head with weight; each axis has its own strength, plus a lag time and a cap. In chase view the camera drifts against G, so the aircraft moves in the frame when you pull, brake or slip, and NOWT's mouse aim chase camera sways into rolls. G moving your head inside the cockpit is left to the game's own cockpit camera inertia setting.

Above Mach 1 the game silences your engine while the camera is ahead of your aircraft. It fades back in when the view returns behind it, instead of starting with a boom (**1. General > Soft Engine Return** in `nowt.tweaks.cfg`).

Bigger air battles (**5. Battle Size** in `nowt.tweaks.cfg`): each side may have 3 times the AI aircraft the mission allows in the air, up to 16. The extra aircraft are ordinary launches from the faction's own stock. While the game runs below 50 frames per second no extra ones launch, and a mission can be left alone by name. In multiplayer only the host's setting counts. Set the multiplier to 1 for the mission's own number.

Customize Mission (Missions > Customize, or C) is a NOWT page with every setting of the game's own screen, in four parts, each with the number of changes in it; a changed
setting turns gold, right-click puts it back and the arrow keys fine-tune the one under the pointer. Starting rank and the
minimum ranks go as high as the installed mods' ranks do. **AI aircraft per side** goes up to 64 and shows the number really
in the air, with Battle Size already counted, so Escalation opens at 12, not 4. What you leave there is flown as it is: the
multiplier and the 16 a side don't apply to it. Below the minimum frame rate new aircraft wait at that number divided by
the multiplier (at most 16). **Faction arsenals**, under Faction,
keeps Boscali to western aircraft, ships and vehicles and Primeva to eastern ones. It is on in most missions and off in free
flight; it needs Equalizer 2.7.36 and is not shown for missions that pick each side's aircraft themselves.

While a mission loads, its name, map, time and description stand under the loading picture, with the progress bar.

Multiplayer is a NOWT server browser: search by name, mission or map, filter chips, columns that sort, and the picked
server's mission, players and ping beside the list, with its password field when it needs one. Enter or a double click
joins, R looks again. **Host a game** (H) picks the mission on the Missions page, where it can be customized too, then asks
for the name, players, who can join and a password. Finding, joining and hosting are still done by the game itself, and its
messages (joining, wrong password, server full) show as NOWT notices. If the page ever fails, the game's own browser is
shown.

On the full-screen map, the two faction buttons open NOWT panels: a side's score, funds, warheads and bases, then its
forces, reserves, losses, bases, players or totals. Aircraft and ships are listed by name, and only the ones that side has.

While the camera follows another unit, a band of live telemetry along the bottom shows how it is doing. It is as wide as what
the unit has to show. On its left is
the unit seen from above (for an aircraft, the damage picture its own pilot has, unless a mod left it that of another aircraft): parts turn yellow, then red as they
are hit and dark red when they are gone, and red marks on the ring show where missiles are coming from, brighter
the nearer they are, with their number and the distance of the nearest below. For an aircraft the ring is its radar warning
receiver too, with each radar's label at its bearing (radars that point nearly the same way share one): faint when it only sweeps past, green when it sees the aircraft,
amber when it has it targeted or locked, red when it guides a missile. Beside it are its name, side and kills, speed, height and G
with their last half minute, target and what it is doing, and for your own side (or everyone's, without a side) its
weapons, fuel and flares. Submarines show their depth, the state of the hull, flooding and what the crew is up to. A pilot who bailed out has only speed and height, and no picture. Missiles show their motor, time to impact and who fired them; ships, vehicles and buildings
their condition. With NO Aces High an ace is gold, with its
name in the squadron ("Ochre II"), pilot and squadron; the kill feed and Overwatch's labels call it the same. In a Theater Command match the band
shows the unit's order, price and what a builder is working on, once that mod's version reports them.
In that mod's command view the same band stands for the units you select, with a version of the mod that takes part. It is
smaller there, only as large as what the unit has to show, without the graphs and with its type under its call sign, and an ace's squadron
under that. Its
orders are where the keys were, with a slider for the height aircraft are sent to, and a weapon that can be fired by hand
has a **Fire** button. Several units show as one card per type, and a click on a card keeps only that type. A building shows
its stocks, upgrades and repairs. The band moves aside for the mod's windows. With **Spectator Panel** off, or an older
version, the mod shows its own bar.
After you are shot down, Home and End step through the other aircraft of the watched side, with Shift through the aces,
and the band names the key for the map, where you pick a base and go back to the hangar.
While you spectate without a side, the full-screen map has a header with the mission, the clock and **JOIN A SIDE**.
**Spectator Panel** in `nowt.ui.cfg` turns both off.

### Missile radar
The missile radar at the top right is also the radar warning receiver. Each radar sweeping you shows as a strobe on
the rim toward it plus a label: an aircraft's type code (FS-12), SAM, RDR or EW for ground radars, SHP for ships. The
label sits on a ring by how dangerous that radar is right now, not by its range: outer ring, it is sweeping you; middle,
it has you targeted or its radar missile locked on you (**Radar Lock Warning** in `nowt.tweaks.cfg`); inner, it is guiding a missile at you. The radar guiding the most urgent radar missile
also gets dashed beam lines through you, 90 degrees to it. Under the scope, four lights: SEEN (a radar has detected
you), TGT (one targets or locks you), MSL (a missile is coming) and HI / LO (the most urgent threat is well above or
below you). A missile's colour is the danger, on the scope and on the arcs around the aircraft: green far away, yellow at
about 4 km, red from 1 km. Its letters say what it is: IR for a heat seeker, ARH or SARH for a radar missile. The header
names the nearest missile's seeker. The threat rings and lights follow
KaceyTronic RWR's scope, redrawn in NOWT's style.

## Screen shapes (ultrawide, 16:10, 4:3)

The menus (hangar, spawn map, settings, missions, Workshop and the rest) reach the sides of a wider screen too, and
their panels keep their size there, so the aircraft gets the extra room. They follow the screen when its resolution
changes, also while the game runs.

The pause menu is one narrow column on the left, so the mission stays in view: the menu's entries, and under them the
score of both sides with their players. In multiplayer, right-click a player for their profile, mute, block and kick.

The Missions page keeps the sea battle in view too: the list with its search, groups and tags on the left, sorted as the
game lists it or by name, and the picked mission's picture, facts and description on the right.

The settings are one panel at the top left: the open tab's groups, and the picked group's options with one line each.
Point at an option to read what it does beside the panel. The key bindings have the same layout, with a search over
all actions and keys, and the picked action with its conflicts at the right.

On the airbase map the game's map is as tall as the screen allows. Your side's bases are listed on the left; the mission,
both sides' figures and the map's options are tabs on the right. The picked base's hangars are counted beside it on the map.

A message of the game's that comes up under one of these menus (the requisition queue, no free hangar, a friend's
invitation) shows as a NOWT notice; in the hangar, Enter or Esc closes it. Any other game or mod button you can see
beside the boxes can be clicked. In a mission, what other mods draw on the screen just to be read (Overwatch's captions,
NO Aces High's gauges, a weapon mod's readout) goes away while a menu is up or the UI is hidden, and comes back after.

The HUD is laid out on a 1920x1080 board and scaled so the whole board fits any screen: wider screens get extra
width, taller screens extra height, and every panel keeps its distance from the edge or centre it belongs to.
In `nowt.core.cfg` (or the NOWT settings page, "HUD Layout"):

| Setting | What it does |
|---|---|
| HUD Scale | Size of the HUD (1 = as designed). |
| Limit HUD Width | On ultrawide screens, keep the HUD in a centred area so the corner panels stay near the centre of view. |
| Max HUD Aspect | Widest shape of that area: 1.78 = 16:9, 2.39 = 21:9, 3.56 = 32:9. |

## Aircraft list (hangar)

The list is the encyclopedia's (see below): one aircraft to a row, with its outline from above, its name and its price, or
how many you have. The search and the filters for role, rank and nation stay in view over it. Every time you open
the hangar it lists every aircraft under its role, superplanes last; one click leaves a single role. Within a role the lowest rank comes first;
the word at the right sorts by price or name instead. What you can't
have now, for lack of rank and money or because this base doesn't offer it, is dim.

Variants of one aircraft share a row with a small arrow. A click opens it like a tree, with the versions under it, each with
its own price; a second click closes it. One family is open at a time. Those with the same letters and number, like the F-16M and F-16XL, find each other whichever mod they come from. With Modpack Balance 1.88.32 or newer its records add families with different designations, such as the Flankers, and ships and vehicles have families too: the encyclopedia and the mission editor show the AFV8 as one row that opens to its 15 versions. A type picked above the list shows only the versions of that type, and a search opens all it finds. In
`nowt.ui.cfg`:

| Setting | What it does |
|---|---|
| Aircraft Groups | Moves aircraft to another role, for the filters here and the groups in the encyclopedia: `KR-44 = Attack`. |
| Aircraft Families | Adds a relative with another designation, or gives one a line of its own: `Su-35 = Su-33, F-16XL = none`. |

At the right a dropdown says which loadout the aircraft carries. It opens a list of all there are for this aircraft:
the ones you saved, which have a ✕ to delete them, and ready-made ones named by their job (*Air to air*, *Strike*,
*Anti-ship* and so on). One click puts one on; its weapons stand under the dropdown.
The arrows under it step through the aircraft's liveries, and the aircraft wears each at once.
The same dropdown stands over the stations of the **Loadout** step. Change a station there and it says *Custom loadout*,
with **Save** beside it to keep that under a name.
With Modpack Balance 1.31 or later every armed aircraft has some and comes loaded for what it does best, until you
change its weapons yourself. Loadouts with cargo or troops bring them along. Vehicles come out of the base's supply, so a base
without a depot leaves them out. **FLY NOW** beside **NEXT** takes off with what hangs on the aircraft, without the other two
steps. **More** opens the rest of the description, and **H** hides the panels.

Step 2 lists the weapons of one station: a button for each type of weapon with how many there are, and a search through
all of them. What the pointer is on shows at the right.

A variant that the FS-20 Vortex or KR-67 Ifrit mod's settings switch off isn't listed.

## Weapon picker for the RTS mode

With a version of Theater Command that takes part, its Buy window opens this picker beside itself. It has the hangar's
weapons with their pictures and figures, the aircraft from above with a dot at each station, and one list of ready-made and
saved loadouts: what you save here is in the hangar and the encyclopedia too, and the other way round. A weapon the side
can't get is dim, with the reason beside its name. Every change goes to the Buy window at once, and the battle keeps running. The panel is as large as the
aircraft's loadouts, stations and weapons need, and its box about one weapon says whether that one is fitted or only pointed at.

## Stations and liveries (hangar)

Drag a station's card onto another to fit the same weapon there. The stations that can carry it stay bright; one that has
it only in another number gets the nearest. Right-click a card to empty it. Both work on a linked left and right pair too.

The livery list has a search field, and a star on each livery: the starred ones stand first. Stars are kept per aircraft
in `Starred liveries.txt`, beside the saved loadouts.

These, the name of the next target and the missile arcs are ideas from [UI Plus](https://github.com/deworadityapanji-ai/UIPlus) (MIT),
written anew for NOWT.

## Cargo (hangar)

On a transport with a custom cargo bay, **LOAD** opens the cargo panel. It lists what fits in groups: infantry, armour, light
vehicles, artillery, air defence, supply and containers. Pick one to see only that, or search by name or type. **Airdrop only**
leaves out what can't be dropped by parachute, and **By name** turns to **By weight**, heaviest first. Click a unit to load
it; what is loaded stands at the bottom.

The game puts each unit where it leaves the least room beside it
and never moves it again, so the order of loading decides how much fits. **ARRANGE** reloads the bay in a
better order, as short as it can, which leaves the most open floor. A unit that finds no room makes the panel do the same by
itself, and it goes in if any order it finds holds them all. Units are never turned, because the game can't.
In flight the rearmost unit still leaves first, so look at the bay drawing again if the drop order matters to you.

## Encyclopedia

The mouse wheel over the model brings the camera closer, on every page and in most hangars; over a list it scrolls. The next
model starts at the usual distance again.

The pages leave most of the screen to the model: a narrow list on the left, the name in one line below, and the facts on the
right, each only as tall as its content. **ABOUT** opens the description, and **H** hides the panels and brings them back,
as in the main menu.

Every page has the same list. The search and the filters stay in view over it, one click each: the groups, and for aircraft
also rank and nation. One that would find nothing is grey. The list opens with every group
under its name; pick one to see only that. The search looks through all of them. Every time you open the encyclopedia it
lists everything again.

Aircraft have a page of their own: the list is grouped by role, and the search also finds a nation, a mod or an
author. **Facts** shows the figures and, with Modpack Balance 1.11 or later, the mod an aircraft comes from and what
was rebalanced and why. The aircraft carries no weapons there, but it wears what belongs to its shape, such as a
radome or the YAL-1's laser turret, unless you took that off on the loadout page. **Loadout** hangs real weapons on
the aircraft: pick a station, then a weapon. Nothing is short of stock there, but what fits where is the same as in
the hangar. Loadouts saved here appear in the hangar's list and the other way round.

Vehicles, ships, buildings and missiles are listed in groups (tanks, air defence, destroyers, bombs and so on), sorted by
name or price. The search also finds a type, a mod or an author. Beside the unit are its figures and its weapons with
their reach and targets, and with Modpack Balance 1.15 or later its mod and what a launcher needs next to it.
The Submarine Pack's boats, which the game takes for aircraft, are listed with the ships and shown on the water.

## Kill feed

The kill feed in the top left corner keeps what matters in sight during a big battle:

- **On top, for 15 seconds**: aircraft shot down, ships sunk, NO Aces High's aces (marked "ace"), your own kills ("You shot down ...") and your death.
- **Below, for 8 seconds**: vehicles, buildings, repairs, pilots picked up, and missiles that you shot down or that were yours ("... intercepted your AGM-48").
- **At the bottom, faint**: every other missile and bomb shot down, as one running count per side ("3 enemy units intercepted AGM-48 ×4, Eyeball Mk.II ×2") that starts over every 30 seconds.

Alike kills by the same unit share a line with a count. Enemy units show in the colour the game's HUD marks them with; turn off **Kill Feed Side Colours** in `nowt.ui.cfg` for all white. The game's kill feed filters (Settings, Gameplay) still decide what is listed at all, and **Kill Feed** off brings back the game's own.

## Modpack version

If `BepInEx/modpack-version.txt` exists, the main menu's top bar shows the version on its first line in front of NOWT's
("MODPACK 1.0.0 · NOWT ..."). The modpack's installer writes that file; without it the bar shows only NOWT and the game. A second line
with the pack's name (up to 24 letters, digits, spaces and simple punctuation) replaces the word MODPACK.

## Main menu battle

With **3D World Background** on (`nowt.ui.cfg`, the default), a sea battle runs behind the main menu: two lines of ships some 12 km apart
and their fighters, picked from what you have installed, with the camera cutting between them. Each visit brings another
battle and time of day. It opens on a carrier with jets taking off, the shooting starts about 25 seconds later, and a menu left open moves on to a new one when a side has lost or after eight minutes. Nothing
nuclear is used. Turn off **Staged Sea Battle** for one of the game's own missions instead, which also takes over if a
battle can't be staged. Press H to hide the menu and watch. The map key does nothing there, nor on any loading screen before the map is there. `LogOutput.log` says who fights ("Main menu battle" lines).

## Test range

In the single-player missions **Modpack Test Range** and **Modpack Test Range Kaizen** (from the modpack) you can start already flying: pick **Air start** at the top of the airbase list, or its icon on the map (a climbing plane), then choose and arm an aircraft as usual. You appear over the middle of the range at 3,000 m (helicopters at 1,000 m).

Its pause menu has a **TEST RANGE** entry:

- **Dogfight**: every installed aircraft, grouped as in the hangar: pick one, how many (up to 16) and how good their pilots are. The list says which ones the game's AI can't fly and which have no air-to-air weapons. Or take a random fight: a modded jet, a superplane, a mixed group, a superplane or a bomber with escorts, or anything at all. Random picks avoid the aircraft you met lately. They come at you head-on from 12 km (6 km for slow ones), joining one after the other, up to 16 in the air at once. With the Submarine Pack installed you can hunt its submarines too: they start in the nearest deep water ahead of you, are marked once, and dive. They carry conventional weapons and shoot back.
- **Naval groups**: enemy warships to fight, also in the dogfight list: three patrol boats, a destroyer with a frigate, a cruiser with three escorts, or a battleship fleet of six. They start about 15 km ahead of you, shoot, and make for your side. Up to eight ships at once, and "End fights" takes them away. The types are picked from the mission's own enemy ships.
- **Flying ships**: giants that only the computer flies, in the dogfight list if their mods are installed (the AC-91 Palisade, and the Aigaion, Kottos and Gyges of the Macmillan superplanes). Each comes as an enemy 20 km ahead of you or on your side 3 to 6 km ahead, one of a kind at a time, and "End fights" takes them away. A friendly Aigaion is also an airfield: pick it on the map before your next flight to take off from it.
- **Submarines** (with the Submarine Pack): two patrol at the marker of that name, back a while after you sink them and unarmed like the other targets. "Submarine" in the dogfight list starts one ahead of you that shoots back.
- **Aces**: call in a NO Aces High squadron: easy, medium or hard, in random modded jets or superplanes, or a named one, in its usual size or with 1 to 16 aces. A bigger squadron repeats its wingmen, a smaller one keeps its leader. Squadrons called in a size of your own aren't remembered as rivals. Squadrons you switched off in the Aces menu never come at random; the list keeps them at the end, unless another squadron of the same name is on. In this mission aces come only when called.
- **On your side**: the switch above the button on both pages. Dogfight then sends friends instead, up to 16, who start 2 km behind you, and Aces a squadron that hunts for your side from 4 km behind you. Friendly aces need an enemy aircraft in the air, so start a fight first. Ships and submarines are only for the other side.
- **Targets**: turn respawning off, let every target shoot back, put damaged targets back, or end all fights.

Destroyed targets return after 30 seconds. Areas far behind you are cleared away and return when you do, so the whole
range never runs at once. In flight only the three nearest areas are marked; the map (M) shows them all. No other mission is affected.

## Other mods

NOWT works alongside these mods. Each integration can be turned off under **3. Mod Compatibility** in `nowt.core.cfg`.

| Mod | What NOWT does |
|---|---|
| Theater Command, Ground Control (RTS) | Stands down in its command view (no menus, mouse aim, HUD, Esc, map or camera handling) and comes back when it closes. With a version of Theater Command that takes part, Overwatch's radio captions with the last few calls, NO Aces High's squadron block and the squadron card stay up in the part of the screen its windows leave free; from Theater Command 0.35.0 on, which lists the aces itself, the block is left out. Leaves its Toggle Commander key to it (F5 in Theater Command, F8 in Ground Control; give NOWT's mouse-aim toggle another key if you use Ground Control). In missions made for it, the airbase screen has a COMMAND button in place of the mod's CMD button; nothing else of the mod is drawn over NOWT's menus. |
| Ace Combat Reloads | The weapons and countermeasure line shows each reserve ("12+24") and RLD while one reloads. |
| Mercator Family (0.1.5 or newer) | Its air refuelling guidance (station, which way to move, gap and closing speed, fuel flow) shows above the speed on NOWT's HUD. The mod writes it beside the game's fuel gauge, which NOWT hides. |
| NO Aces High | Its Aces menu is an entry on NOWT's main menu, with its own screen in NOWT's style: your record and medals, the squadrons installed, your rivals, and difficulty. In flight, its threat gauge is a line of NOWT's HUD under the countermeasures (the minimap rises a little to make room). While aces are up, that line shows both sides: ours on the left, theirs on the right, with how many are left and a bar for each ace, or for each squadron when a side has several. The same line stands at the bottom right while you watch other units, are shot down or have ejected. Also, its "squadron destroyed" card follows the HUD's style: the emblem and name large, uncovered by a sweep in the squadron's colour. The aces' radio lines show with the other radio captions in the top left corner, the callsign in its side's colour. With a voice pack in `BepInEx\plugins\AcesVoices` (not included), its pilots and controllers speak recorded lines, each pilot in their own voice, generated squadrons too; its own voice settings apply. The music gets a little quieter while one of them plays. While you command or watch without an aircraft, you hear the aces of your own side too (the mod sends their words only to the side they hunt), and lines meant for a hunted pilot are left out. Generated squadrons and controllers draw from all of an event's lines, more of them with a pack that has a `lines.txt`, and don't repeat a recent one, not even in the next mission. An ace that is hit says it is still flying only if it is: not with its fuel on fire or its jet coming apart. Turn off **Restyle NO Aces High** in `nowt.ui.cfg` to keep its own look at the spots set in its config; NOWT's panels then move clear of them. During its cinematic squadron intro, NOWT's HUD, crosshair and throttle readout stand down. |
| Overwatch | Its radio panel is a block of NOWT's HUD in the top left corner, in chase view too, with its captions under it (white words while you fly, on dark panels while you watch or command) and the kill feed below those (turn on **Radio Speaking Prompts** in `nowt.ui.cfg` if you talk to it and want to see what to say): tuned channel and signal, the channels you monitor and, while someone talks, who. The callsign of the friendly aircraft you look at joins the game's own label, and its task and assist points use the game's marker style. NO Aces High's aces take no part in it: they keep their own names and voices. **Radio Calls** in `nowt.ui.cfg` sets how much it says without being asked: Low (the default), Normal (as Overwatch has it) or Off; missile warnings and other urgent calls always play. Its tower doesn't repeat itself (it used to say "hold position" for as long as you sat on a catapult). Its "Radio services" status box stays hidden; a real problem, such as missing voice recordings, shows in the panel. Turn off **Restyle Overwatch** in `nowt.ui.cfg` to keep its own look. It doesn't call you Falcon 1-1: the callsign is cut from its recordings as they play and from their captions (turn on **Radio Says Your Callsign** to have it back). It stays quiet behind NOWT's 3D main menu, and F10 opens its radio menu instead of recording NOWT's flight telemetry. With NO Aces High too, Overwatch's calls wait while an ace's or their AWACS's recorded line plays (missile warnings don't), and the aces' AWACS calls go by Central Command, so there is only one AWACS. It lowers its voice for WSO Yappinator's back-seater as well. Every unit keeps one voice, at a pitch of its own, so two pilots with similar recordings can be told apart; a unit that is destroyed while it talks says nothing more, and it keeps its callsign on the radio. Friendly units' chatter plays in the background, a little under the rest, at **Radio Background Volume** in `nowt.ui.cfg` (0.8). All radio voices (Overwatch, the aces, Radio Director and the WSO) are about equally loud, and **Radio chatter** under Settings, Audio sets how loud they are together; the game's Master volume leaves them alone. Use an Overwatch build made for your game version. |
| Star Front | Its rocket countdown stands over the game messages in their look, instead of across the top edge. |
| StarFront | The hangar and the loadout picker show the real Mjolnir and Bifrost, not the white cylinders that hold their place until they are used. The Mjolnir stands under "Anti-satellite", as the only weapon that reaches a satellite. |
| Undertow and the Submarine Pack | The hangar lists their torpedoes, depth charges and sonobuoys under those names, and shows a model and the blast of Undertow's, which the mod keeps out of the game's own weapon data. |
| Modpack Balance | The hangar and the encyclopedia show each aircraft's nation (a real country, Boscali or Primeva, or an Ace Combat nation; none if nothing says whose it is), with a filter by nation; the encyclopedia also shows its guide's facts (see above). |
| WSO Yappinator | Pick the back-seater's voice pack, or turn it off, under Settings, Audio, **WSO Voice**, with a line of each to listen to; it changes without a restart. Every pack folder in the mod's folder is listed. Its back-seater's lines show with the other radio captions when the voice pack's folder has a `captions.txt` (not included): one recording per line, its file name, a tab and the words. It takes turns with the other radio voices: a line that comes up while somebody talks is said right after, if it still fits, and only danger interrupts Overwatch. Its recordings are read again after startup and whenever the game's sound system starts anew (another mod changes its setup, or the PC's sound output changes), which silences them. |
| Radio Director | The missions' spoken stories show with the other radio captions. They wait while an ace talks, and Overwatch's calls and the WSO wait for them (missile warnings don't). A ring on the map and the minimap marks what the voices report: a base taken or lost, a heavy missile, a ship lost, an ace squadron. |
| KaceyTronic RWR | Its scope and billboard hide while NOWT's HUD is up, since the missile radar shows the same threats (see above); its warning sound packs keep playing. Turn off with **Hide KaceyTronic RWR Display** in `nowt.ui.cfg`. |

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
