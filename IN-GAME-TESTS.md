# SDX2 3D Star Map: in-game test checklist

Route planning was taken out of the map on 2026-12-10. The map is now only the 3D map: it plans nothing, flies
nothing and writes nothing to Flip and Burn. **None of the items below has been seen in game since that change.**
The older checklist (routes, the burn guide, water, the autopilot script) went with the code; it is in the git
history.

Use a single-player SDX2 creative world, sitting in a cockpit.

## Opening and closing

- [ ] Shift+M: map window, then full-screen map, then off.
- [ ] Alt+M pins the small map; again unpins it. Q in the full map moves it to the next corner.
- [ ] N opens Flip and Burn's list with the map window beside it; closing the list closes the window (unless pinned).
- [ ] Ctrl+M does nothing (it is no longer one of the map's keys).
- [ ] Esc closes the map window or the full map and the pause menu does not open. With neither up, Esc is the game's.
- [ ] Opening the full map while the N list is up closes the list.
- [ ] RB + Select on a controller opens and closes the full map. LB + Select does nothing.
- [ ] The toolbar actions *pin the map* and *full map* work from a cockpit toolbar.

## The map

- [ ] Drag turns, right-drag moves, wheel zooms, click focuses, hover shows a name and distance.
- [ ] F frames the ship again; S follows the ship; U turns the view with the ship; K changes the theme.
- [ ] The show toggles work from their keys and from the title bar's buttons.
- [ ] Worlds, the Belt, the Trojans and Greeks, sector borders, your GPS points and your ship are drawn.
- [ ] A station appears only when its `region.place.STN` GPS point is in your GPS list.
- [ ] Flying, a trail follows the ship and a dashed line runs ahead with time dots; turning bends the trail and
      swings the line. `V` (and the TRAIL button) hides and shows both; the setting survives a restart.
- [ ] Pointing at a planet at speed, the line ahead stops on it in the warning colour with "hits ... in ...".
- [ ] After a Nexus sector change, a respawn or taking another ship, the trail starts again with no line across the map.
- [ ] A GPS point named `Wreck.POI` or `Belt.Old Wreck.POI` is marked with a ringed cross in its GPS colour and
      labelled with the place alone, also when it is hidden on the HUD; renaming or deleting it updates the map.
- [ ] No route line, no burn / coast / brake legend, no route panel, no HUD markers and no MANUAL line anywhere.

## Flip and Burn

- [ ] Pick a destination in the N list: the map marks it, names it in the title and F frames the ship and it.
- [ ] The list closes on the pick, as Flip and Burn does by itself (the map no longer keeps it open).
- [ ] Picking in the list is the only way to change the destination: nothing on the map changes it.
- [ ] Flip and Burn's own marker labels do not sit under the map's boxes.
- [ ] The HUD speed dial shows the real speed above 150 m/s (`FixSpeedometer`).

## Destination view

- [ ] Within the set range of the picked destination the camera picture appears in its corner, and goes when the
      destination is cleared or far away.

## Routes from another plugin

- [ ] With the Route Planner plugin loaded and a route planned there, the map draws its line and points, marks the
      line's end as the destination and frames it.
- [ ] Clearing the route there, or unloading that plugin, removes the line from the map within about 5 seconds.
- [ ] Without the Route Planner the map shows no route and logs no errors.

## Picking on the map (Route Planner loaded)

- [ ] The key help gains a ROUTE line; without the planner it is not there.
- [ ] Shift+click a world, station or GPS point: the planner's route goes there and the map draws it within a moment.
- [ ] Shift+right-click on empty space with no route: a point in space becomes the destination.
- [ ] Shift+right-click a place, the route's line and empty space: a waypoint is added each time, in the nearest leg.
- [ ] Shift+right-click one of your waypoints removes it. On the destination, and right-click on it, clears the route.
- [ ] Drag a waypoint: the guide lines show; up / down, along X and along Z each work; Space switches; letting go
      near the start moves nothing. The route follows after letting go, with no snap back.
- [ ] Shift+right-drag places a waypoint across the plane, and moves one of yours across it.
- [ ] A destination placed in space can be dragged; a station or world destination cannot.
- [ ] Delete clears the route. A tenth stop is refused with a message.
- [ ] Detours: Shift+right-click removes one and R restores them, or a message says it is the planner's.
- [ ] Bends: dragging a flip point bends the leg, or nothing happens when the planner does not offer it.
- [ ] Controller: RT sets the destination, LT adds or removes a waypoint.
- [ ] Second screen: hold then let go sets the destination; the TAP button cycles focus, destination, waypoints.
- [ ] Without the Route Planner: Shift+click says the map plans no routes, and nothing else happens.
- [ ] AFK or admin mode: picks do nothing.

## Other screens

- [ ] Second screen (Ctrl+Alt+M): the map on the other monitor; drag, pinch, two-finger move and twist, tap to focus.
      Its side buttons do what the full map's keys do. No destination list and no route buttons (TAP only with the
      Route Planner loaded).
- [ ] Virtual Displays: one app, *MAP - 3D Star Map*; the route and route-info apps are gone.

## Settings

- [ ] The window has the pages Map, Keys, Look, Destination view and Help; no Route and HUD page.
- [ ] Keys lists Map, Pin the map, Plugin settings list, Second screen and Mouse cursor.
- [ ] Defaults resets everything without an error.
- [ ] A settings file from before the change loads without errors (its old route settings are ignored).

## Switching off

- [ ] In a world without Flip and Burn: no keys, no map; only the settings window opens.
- [ ] Admin mode or spectator: everything hidden. AFK: displays stay current, keys and mouse do nothing.
- [ ] The game log has no `SDX2_SystemMap` errors after a session.
