<p align="center"><img src="Docs/images/protogen-systems-logo.png" alt="Protogen Systems" width="720"></p>

# 3D Star Map - SDX2

A standalone Pulsar client plugin: an interactive 3D map of the Sigma Draconis Expanse 2 system. It shows the
worlds, the asteroid fields, the sector borders, the nation high-security zones (the rest of a nation's sector is low security), your ship, your saved GPS points and the destination picked in
Flip and Burn's N list. It plans no routes and flies nothing. Written from scratch.

**Bugs, questions and feature requests:** join the [Protogen Systems Discord](https://discord.gg/7385kKGj8T), or open an
[issue on GitHub](https://github.com/DrummDrumm/3d-Star-Map-SDX2/issues). For a bug, say what you were doing and what happened, and
add a screenshot or your game log if you can (check the log for personal details before posting it).

## Summary

- **What it is:** a client-side Pulsar plugin for SDX2 that draws a 3D map of the system which you can turn, move
  and zoom. No station is built into the plugin: a station is drawn once its GPS point, `region.place.STN`, is
  in your own GPS list, or once it is one of the server's points of interest you have discovered.
- **Where you see it:** a map window beside the N list, a full-screen map, a pinned corner view, a camera picture of
  the destination, optionally a second monitor (with touch), and the Virtual Displays plugin's cockpit screens.
- **Routes:** the map plans none. Another plugin can hand it a line and points to draw (see
  [Routes from another plugin](#routes-from-another-plugin)); the companion Route Planner plugin does this.
  With that plugin loaded, picks on the map (destination, waypoints, dragging them) are passed to it
  (see [Picking on the map](#picking-on-the-map-with-the-route-planner)).
- **What it reads:** your own ship (position, speed, facing, core class, blocks for the icon), your GPS list,
  Flip and Burn's list, picked destination, state and speed, and the points of interest SDX2's GameCore mod
  (workshop 3580646967) has already sent your client: the same ones Flip and Burn's N list shows. Discovered
  stations among them are drawn as stations, other discovered points by name, and undiscovered ones as
  "Unknown Point of Interest" markers, as the N list shows them. For the destination camera view it also looks
  for the largest grid your client already has loaded within 2.5 km of the destination, to aim at.
- **What it writes:** nothing in the world. It changes no block, hands nothing to a programmable block and does not
  change Flip and Burn's selection. Its only touches on Flip and Burn are on your own screen: it closes the N list
  when you open the full-screen map, moves Flip and Burn's marker labels clear of the map's own, and can show Flip
  and Burn's real speed on the HUD speed dial.
- **What it does not read:** chat, asteroids, any other grid beyond the one at the destination described above,
  or anything from the Spectrum mod.
- **Server rules:** SDX2 staff ruled on 10 December 2026 that a plugin may not automate a grid, pass data to a
  programmable block, or read Spectrum. The autopilot hand-off and the Spectrum figures this plugin once had were
  removed for that reason, and route planning has since been moved out of the map altogether.
- **When it switches off:** it does nothing in worlds without SDX2's Flip and Burn mod, and hides everything in admin
  mode and spectator. When you are AFK the displays stay current, but keys and mouse do nothing.
- **Status:** in development, and listed on PluginHub: enable it from Pulsar's plugin list. To try changes before
  they reach the hub, run it from this repo with `Deploy-LocalDev.ps1` (see [Build, test, deploy](#build-test-deploy)). `IN-GAME-TESTS.md` lists what has not yet been checked in game.

## Previews

These are drawn by the test project from the plugin's own renderer (`dotnet run -c Release --project Tests`), not
captured in game.

The full-screen map with a destination picked in Flip and Burn's list (Classic theme):

![Full-screen map with a destination marked](Docs/images/full-map.png)

The same view with a route handed over by another plugin:

![Full-screen map drawing a route it was given](Docs/images/full-map-shown-route.png)

The full-screen map in the Protogen theme:

![Full-screen map, Protogen theme](Docs/images/full-map-protogen.png)

## In game

The plugin only runs in worlds that have SDX2's Flip and Burn mod (workshop 2832248541). Elsewhere it stays off:
no keys, no map, no toolbar actions, no speed-dial fix. Only its settings window opens.

- **Shift+M** cycles the map: map window, full-screen map, off. M alone stays the game's symmetry key. Every key can
  be rebound in the settings window.
- **Alt+M** pins a small map in a corner while you fly. **Q** in the full map moves it to the next corner.
- The map window also opens by itself beside Flip and Burn's N list (`ShowMapWithNav`).
- **Mouse:** drag to turn the view, right-drag to move it, wheel to zoom, click a world, station or GPS point to
  focus on it. Hover for its name and distance.
- **Search:** Ctrl+F (or SEARCH) on the full-screen map: type part of a name and the worlds, moons, sectors, stations and
  GPS points that have it are listed, nearest first among equal matches. Enter or a click flies the view there;
  Shift+Enter or Shift+click makes it the destination when the Route Planner is loaded. While the search is open the
  letter keys type; Esc closes the search, a second Esc the map.
- **Full-screen map keys:** F frames your ship and destination again, S follows the ship, U turns the view with the
  ship, K changes the theme. The show toggles (grid, orbits, labels and so on) are keys and also buttons in the title
  bar.
- **Esc**, or **B** on a controller, closes the map window (unless it's pinned) or the full-screen map and does not
  open the pause menu.
- **Trail and trajectory:** a line through where your ship has been since you took the seat (fainter the older it
  is, a small ring at its start), and a dashed line ahead along its present velocity with a dot at 1 m, 5 m, 15 m
  and so on. If the line ahead meets a planet or moon it stops there in the warning colour and says when. It is a
  straight projection of the current speed and heading, not a plan. While the ship is in a retro burn (slowing along
  its course by 0.5 m/s² or more, measured from its own change of speed) the line is the braking path instead: it
  ends in a ring where the ship comes to rest if the burn goes on as it is, with the time and distance to it. `V` shows and hides both. The trail is kept in
  memory only and starts again in another ship, after a sector change or a respawn.
- **Your own points of interest:** name a GPS point `place.POI` or `region.place.POI` (`Wreck.POI`,
  `Belt.Old Wreck.POI`) and the map marks it with a ringed cross in the GPS point's colour, labelled with the place
  alone. Like stations, they are read from your GPS list whether or not they are shown on the HUD, are shown and
  hidden with the stations layer, and stay visible from far out.
- **Destination:** the place picked in Flip and Burn's N list is marked on the map and named in its title. The map
  reads the pick and never changes it.
- **Destination view:** within range of the destination (10 km by default), a camera picture of it appears in a
  corner.
- **Keeping clear:** while another Protogen Systems plugin draws a HUD panel where the map window or the
  destination view would go, they move or shrink to a free spot (Settings, Map, *Keep clear of other panels*).
- **Frame route:** while a route is shown and the mouse cursor is up, the map window and the pinned map have a
  **FRAME ROUTE** button under FOLLOW SHIP. It brings the whole route into view and stops following the ship.
- **Placing the map:** in Settings, Map, the screen-layout picture shows the pinned map and the map window. Drag
  the pinned map or the map window anywhere (let the map window go near its place beside the N list and it is back there); pull the bottom right corner or
  use the wheel to resize. Virtual Displays' HUD tab can move and resize them the same way. Picking a corner (or
  `Q` in the full map) puts the pinned map back in a corner.
- **Toolbar:** *pin the map* and *full map* can be put on a cockpit's toolbar.

**Controller.** RB + Select opens the full-screen map (again closes it). The key help at the bottom shows the
controller's buttons while the controller is the input used last.

| Controller | Does |
|---|---|
| Right stick | moves the select cursor |
| Left stick | moves the map |
| R3 or A | focuses the view on what the cursor is on |
| X / Y | follow ship / frame again |
| L3 | turn with ship |
| RB + LB held | right stick turns and tilts the view, left stick zooms |
| RT / LT | with the Route Planner: destination / add or remove a waypoint |
| B | back |

Every button above except the sticks, RB + LB held and B can be changed on the settings' **Keys** tab, under
*CONTROLLER*: click a binding, then press the buttons (hold LB / RB first for a chord, as with RB + View). B cancels,
Delete or Backspace unbinds. They are saved as `PadFullMap`, `PadFocus`, `PadFollow`, `PadFrame`, `PadTurn`,
`PadSystem`, `PadDest` and `PadWaypoint` (`J01`..`J16`, `LT`, `RT` joined by `+`, other ways after a comma).

**Mouse cursor while flying.** Hold **Ctrl+Alt** for a mouse cursor: it takes the mouse off the ship, so you can
drag, zoom and click the map window without turning the ship; let go to return. The held key is shared by all the
Protogen Systems plugins and can be changed on the Keys tab (*Mouse cursor*); it is kept in
`%AppData%\SpaceEngineers\Storage\ProtogenCursor.cfg`.

**Second screen.** The full map in its own window on another monitor, with touch: drag to turn, pinch to zoom, two
fingers to move or twist, tap to focus. It never takes focus from the game (Ctrl+Alt+M; set it up on the 2nd Screen tab). With a Route
Planner that offers it and a route set, FLIGHT INFO shows the route's figures there and HUD INFO puts them on the HUD.

**Shared second screen.** When other Protogen Systems plugins (Damage Control, Docking Solutions, Virtual Displays)
also have a window on the second screen, they share it: a row of buttons across the top shows or hides each one, and
**Edit layout** there (or on the 2nd Screen tab) lets you drag and size each window. The 2nd Screen tab shows the
layout in small, where the windows can be moved and sized too; right-click one for its automatic place. The layout is
kept in the game's user data folder (`Storage\Protogen\SecondScreenLayout.txt`).

**Virtual Displays' screens.** With the **Protogen Systems - Virtual Displays** plugin loaded, its in-cockpit
screens get one app, *MAP - System map*: the map round your ship, following it. It says *Not an SDX2 world* outside
SDX2 and *Paused* in admin mode. Without Virtual Displays nothing changes.

### Routes from another plugin

The map draws a route only when another plugin hands it one. The other plugin sets a value in the process, and the
map reads it four times a second; the two share no code and neither needs the other.

```csharp
AppDomain.CurrentDomain.SetData("Protogen.SystemMap.Route", new object[]
{
    1,                       // [0] int: version
    "Route Planner",         // [1] string: the plugin's name
    "Tycho",                 // [2] string: title (the destination's name)
    new double[] { /* x, y, z, x, y, z ... */ },   // [3] the line, world metres, from the ship in flight order
    new object[]             // [4] points: { x, y, z, label, kind }  kind 0 waypoint, 1 detour, 2 flip, 3 stop, 4 bend
    {
        new object[] { 0.0, 0.0, 0.0, "Flip", 2 },
    },
    DateTime.UtcNow.Ticks,   // [5] long: when it was set
});
```

- Set it again at least every 2 seconds. A route older than 5 seconds is no longer drawn, so a plugin that stops or
  unloads leaves nothing behind. Set `null` to clear it at once.
- The map draws the line and the points as given, marks the line's end as the destination and frames it. It checks
  nothing about the route and does nothing with it but draw.
- Limits: 4000 line points, 200 points, short one-line texts. A route of another version or with a broken line is
  ignored.

### Picking on the map (with the Route Planner)

With the Route Planner plugin loaded, the map passes picks to it. The planner does the planning and publishes the
route back for the map to draw; the map itself still plans nothing. The map finds the planner's `RouteApi` by name
at run time, reads the stops it has (the pilot's waypoints in order, then the destination), changes that list and
hands it back. Without the Route Planner these controls do nothing but say so.

| On the map | Does |
|---|---|
| Shift+click a world, station or GPS point | makes it the destination |
| Shift+right-click | adds a waypoint there: a place, a spot on the route's line, or a point in space. On one of your waypoints or a detour: removes it. With no route yet: the destination |
| Drag one of your waypoints (or a destination placed in space) | moves it: guide lines show up / down and the X and Z axes, and the drag follows the line it runs closest to. Space switches between up / down and level |
| Shift+right-drag | places a waypoint, or moves one of yours, across the level plane |
| Right-click the destination, or Delete | clears the route |
| R | brings removed detours back |
| Drag a flip point or bend | bends that leg up or down; Shift+right-click a bend straightens it |
| Controller RT / LT | destination / add or remove a waypoint at the cursor |
| Second screen | hold on a place, then let go: destination. The TAP button makes taps set the destination or waypoints |

Removing detours and bending legs work only when the Route Planner offers those calls. The planner takes up to 9
stops.

### Your ship on the map

Your ship is drawn as a top-down silhouette of its SDX2 core class, with drive bells on its stern, turned the way the
ship faces (the Barge and Hauler lead with their square cargo blocks). The silhouette gets
shorter along its nose as the nose turns toward or away from the view. There is one silhouette for each class:
Skiff (no core), Barge, Hauler, Picket, Corvette, Frigate, Cruiser, Battleship, Carrier, Dreadnought, Outpost,
Installation and Station Admin. Bigger classes draw bigger.

Out from the icon, a trajectory marker shows where the ship is actually going (its velocity), so a ship flying
backwards or drifting sideways shows both. Each theme has its own marker:

| Theme | Trajectory marker |
|---|---|
| Classic | plain arrow |
| Tachi | segmented line ending in a double chevron |
| UNN | plotting vector with ruler ticks and a gold diamond |
| Belter | run of hazard chevrons |
| Protogen | thin line to a small crosshair reticle |
| OPA | dotted trail ending in a triangle |

**Ship icon: From Current Ship** (settings, Look page) makes the icon from the blocks of the ship you are flying, with
the nose along the Ship Core's forward (with no core: against the first fusion drive's flame). **Flip** steps through
its four sides (top, right side, bottom, left side) and the picture under it shows the icon as it will draw. Until you
flip, the side is the top or the right, whichever looks down the ship's thinner dimension. The icon follows the ship
as you build on it. `Core/ShipSamples.cs` still holds silhouettes sampled from ships in the SDX2 creative save
(`python Tools/ship-silhouettes.py "<save folder>"`); the tests draw them, the map no longer uses them.

## Settings

The settings window opens from Pulsar's plugin list, or in game with **Ctrl+Alt+/** (Pulsar's "Configure a plugin"
list, where you pick the map). Its pages are Map, Keys, Look, Destination view and Help.

**Settings for: Each ship / All ships** (bottom left of the settings window). With **Each ship**, every ship you sit
in keeps its own settings (keys, look, colours, icon side and the rest) in
`Storage\SDX2_SystemMap_Ships\<ship name>.ini`; a ship's file last used 30 days or more before your most recently used ship is deleted when the plugin starts (sitting in the ship counts as use; the 30 days are counted back from the ship you used last, not from today, and nothing is deleted while **All ships** is selected), so the
folder does not grow without end; a ship seen for the first time, or again after that, starts from the set for all ships, and
on foot the last ship's settings stay in use. **All ships** makes the settings on screen the one set used everywhere;
the ships' own files stay on disk and come back when you switch to **Each ship** again. Ships are told apart by
name, so two ships with the same name share their settings and a renamed ship starts afresh.

Everything is kept in `%AppData%\SpaceEngineers\Storage\SDX2_SystemMap.ini` (the set for all ships; each ship's own is a file of the same form in `Storage\SDX2_SystemMap_Ships`):
- `KeyMap` (`Shift+M`), `KeyPin` (`Alt+M`), `KeySecondScreen` (`Ctrl+Alt+M`), `KeySettings`
  (`Ctrl+Alt+OemQuestion`, which is Ctrl+Alt+/): Ctrl/Shift/Alt plus a game key name, a side mouse button
  (`Mouse 4` / `Mouse 5`, stored as `ExtraButton1` / `ExtraButton2`), or `None`. A key fires only with exactly its
  modifiers. In the window, click a key and press the new keys (Esc or controller B cancels, Backspace unbinds); a
  combo already in use moves over and the other action is unbound. If the keys are also one of the game's controls
  (your current game bindings), a pop-up asks before binding them, the key shows **(!)**, and each world load shows a
  red HUD warning until it's rebound. An older file's `PreviewKey=X` becomes Shift+X and Alt+X;
- `OnlyInCockpit` (off): the map and pinned map show, and the keys work, only while you sit in a cockpit, seat or
  remote control;
- `DefaultGridKm` (2000): how far out the map starts with no destination, as the size of a grid square round your
  ship (50, 100, 200, 500, 1000, 2000, 5000, 10000 or 20000 km);
- `ShowMapWithNav` (the map window opens with the N list), `FollowHeading` (on);
- `PreviewLeft`, `PreviewSize` (0.5–1.5);
- `FixSpeedometer` (on): the HUD speed dial shows Flip and Burn's real speed, so it doesn't flicker to 150 m/s;
- `Pip`, `PipCorner` (`TR`, `TL`, `BR`, `BL`), `PipSize` (0.5–2), `PreviewX` / `PreviewY` (-1; where the map window was dragged to, -1 = beside the N list), `PipX` / `PipY` (-1; where the pinned map was dragged to, as fractions of the display; -1 = in its corner), `PipThirdPerson` (off; on = the pinned map hides in first person);
- `SecondScreen` (off), `SecondScreenMonitor` (0 = auto, else screen 1, 2...), `SecondScreenLast` (the monitor the
  window was last moved to: it opens there again); while it fills its monitor it leaves a strip free for Protogen
  Systems Damage Control's second screen, when that plugin is set to share the screen (its Screen tab);
- `Theme`: `Classic`, `Tachi`, `UNN`, `Belter`, `Protogen` or `OPA` (K in the full map), with a palette and colours
  per theme;
- `ShipIconFromShip`, `ShipIconSide` (`-1` auto, `0` top, `1` right, `2` bottom, `3` left), `PerShip` (on; read from the main file only);
- `DestView` (on), `DestViewRangeKm` (10; 1–30), `DestViewReplacesMap` (off), `DestViewCorner` (`TL`), `DestViewSize`
  (0.5–2), `FeedNoise` (on): the destination view;
- `AvoidPanels` (on): the map window and the destination view move aside from other plugins' panels;
- the camera angle and the layer toggles.

Settings from older versions that no longer exist (route limits, the burn guide and so on) are ignored.

## Build, test, deploy

```
dotnet run -c Release --project Tests                    # the checks + previews\full-map.png, side-preview.png, pip.png
.\Deploy-LocalDev.ps1                                    # Interim (.NET 10, into Pulsar\Interim or else Pulsar\Legacy, as Pulsar does); -Edition Legacy for .NET 4.8
```

- `Core\` is game-free: maths, data, and the renderer against `IMapCanvas`. It's what the tests run.
- `ClientPlugin\` holds the game side: GameCanvas, GameState, FlipAndBurnLink, RouteHook,
  SidePreview, MapScreen, DestinationView, SecondScreen, Plugin.

Client plugins on SDX2 must come from Pulsar or be approved by staff: ask in #sigma-support before using it there.

## Disclaimer

Protogen Systems is an unofficial fan project. I made these plugins for my own personal use on the Sigma Draconis
Expanse 2 server; they are free, and anyone is welcome to use and enjoy them. The name is a nod to *The Expanse*.
This project is not affiliated with, endorsed by or sponsored by the creators or rights holders of *The Expanse*,
Keen Software House (Space Engineers), or the Sigma Draconis server. All trademarks belong to their respective owners.
