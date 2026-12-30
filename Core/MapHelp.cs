
namespace SDX2_SystemMap;

/// <summary>The settings window's Help tab: short instructions and explanations, as (heading, text) pairs. Keys named
/// here are the defaults; the Keys tab shows and changes them.</summary>
public static class MapHelp
{
    /// <summary>The topic on the Route Planner's controls: shown only when that plugin is loaded.</summary>
    public const string PlannerTopic = "PICKING ON THE MAP (WITH THE ROUTE PLANNER)";

    public static readonly (string Heading, string Text)[] Topics =
    {
        ("GETTING STARTED",
            "1. Sit in a cockpit and press Shift+M: the map window opens. Press it again for the full-screen map, and again to close.\n" +
            "2. Drag to turn the view, right-drag to move it, wheel to zoom. Click a world, station or GPS point to focus on it.\n" +
            "3. Pick a destination in Flip and Burn's N list and the map marks it. The map opens beside the list by itself (Map tab).\n" +
            "The map plans no routes and flies nothing. It only runs in worlds with SDX2's Flip and Burn mod. Elsewhere only this window opens."),

        ("THE MAP VIEWS",
            "- Map window: beside the N list. Shift+M cycles map window, full-screen map, off.\n" +
            "- Full-screen map: the whole system. F frames your ship and destination again, S follows the ship, U turns the view with the ship, " +
            "K changes the theme, Q moves the pinned map to the next corner.\n" +
            "- Pinned map: a small map kept in a corner while you fly (Alt+M).\n" +
            "- Destination view: a camera picture of where you're going, once you're within range of it.\n" +
            "- Second screen: the map on another monitor, with touch (Ctrl+Alt+M; set it up on the 2nd Screen tab, which also lays out a second screen shared with other Protogen plugins).\n" +
            "- Virtual Displays: the map is also an app (MAP) for that plugin's screens.\n" +
            "- Esc closes the map window or the full map without opening the pause menu."),

        ("WHAT THE MAP SHOWS",
            "- The Sun, planets, moons, the Belt, the Trojans and Greeks, and the Nexus sector borders.\n" +
            "- Nation high-security zones (from the server, and from Flip and Burn for the ones hostile to you), shown with the sector borders; the rest of a nation's sector is marked low security. Corporate space round a station (Tycho's, say) is learnt as you fly across its border, and drawn dashed.\n" +
            "- Your ship, where it points and where it is going.\n" +
            "- The ship's trail: a line through where it has been since you took the seat, fainter the older it is, with a small ring at its start. " +
            "Ahead of the ship a dashed line shows where its present speed and heading take it, with a dot at 1 m, 5 m, 15 m and so on. " +
            "If that line meets a planet or moon it stops there in the warning colour and says when. V shows and hides both.\n" +
            "- Your saved GPS points, and the places in Flip and Burn's list.\n" +
            "- Stations: none are built in. A station is drawn when its GPS point, named region.place.STN, is in your own GPS list, or when you have discovered it (it is then in Flip and Burn's N list).\n" +
            "- The server's points of interest, as the N list has them: discovered ones by name, undiscovered ones as Unknown.\n" +
            "- Your own points of interest: name a GPS point place.POI or region.place.POI (Wreck.POI, Belt.Old Wreck.POI). " +
            "The map marks it with a ringed cross in the GPS point's colour, named by the place, whether or not it is shown on the HUD.\n" +
            "- The destination picked in Flip and Burn's N list. The map reads that pick; it never changes it."),

        ("ROUTES FROM ANOTHER PLUGIN",
            "- The map plans no routes. Another plugin, such as the Route Planner, can hand it a line and points, and the map draws them as given.\n" +
            "- A route is only drawn while that plugin keeps it up to date; it goes away a few seconds after the plugin stops.\n" +
            "- With a route shown, its end is the destination the map marks and frames."),

        (PlannerTopic,
            "With the Route Planner plugin loaded, picks on the map are handed to it. The planner plans; the map draws what it sends back. Without it these do nothing.\n" +
            "- Shift+click a world, station or GPS point: it becomes the destination.\n" +
            "- Shift+right-click: add a waypoint there (a place, a spot on the route's line, or a point in space). On one of your waypoints or a detour: remove it. " +
            "With no route yet, it becomes the destination.\n" +
            "- Drag one of your waypoints: guide lines show up / down and the X and Z axes; the drag follows the line it runs closest to. Space switches between up / down and level.\n" +
            "- Shift+right-drag: place a waypoint, or move one of yours, across the level plane.\n" +
            "- Right-click the destination, or Delete: clear the route. R brings removed detours back.\n" +
            "- Controller: RT makes what the cursor is on the destination, LT adds or removes a waypoint.\n" +
            "- Second screen: hold on a place then let go to make it the destination; the TAP button makes taps set the destination or waypoints."),

        ("CONTROLLER",
            "- These are the default buttons; each can be changed on the Keys tab (CONTROLLER).\n" +
            "- RB + View (Select) opens the full-screen map.\n" +
            "- Full map: right stick moves the cursor, left stick moves the map. R3 focuses on what the cursor is on. " +
            "X follows the ship, Y frames it again, L3 turns with the ship.\n" +
            "- Hold RB + LB: right stick turns and tilts the view, left stick zooms.\n" +
            "- B is back, and closes what is up.\n" +
            "- The steady-controller and trigger fixes are now their own plugin, Protogen Systems Controller Fix."),

        ("YOUR SHIP AND THE LOOK",
            "- Your ship is drawn as a silhouette of its core class, turned the way it faces, with a marker showing where it's actually going.\n" +
            "- Ship icon: From Current Ship (Look tab) makes the icon from your ship's blocks; Flip steps through its four sides.\n" +
            "- Six themes: Classic, Tachi, UNN, Belter, Protogen, OPA. The Look tab changes the theme and its colours."),

        ("SETTINGS PER SHIP",
            "Settings for (bottom left of this window) picks whose settings you are changing:\n" +
            "- Each ship: every ship you sit in keeps its own settings, keys, colours and icon, saved under its name. A ship seen for the first time starts from the set for all ships.\n" +
            "- All ships: one set everywhere. Each ship's own are kept on disk and come back when you switch again.\n" +
            "Ships are told apart by name, so two ships with the same name share their settings."),

        ("KEYS (DEFAULTS)",
            "Shift+M: map window, full map, off.   Alt+M: pin the map.\n" +
            "Ctrl+Alt+M: second screen.   Ctrl+Alt (hold): mouse cursor.\n" +
            "Ctrl+Alt+/: the plugin settings list.\n" +
            "Change them on the Keys tab: click a key and press the new keys (Esc cancels, Backspace unbinds). A key shared with one of the game's controls shows (!)."),

        ("SERVERS, RULES AND PAUSES",
            "- Everything runs on your PC. The map reads your own ship, your GPS list and Flip and Burn's list.\n" +
            "- It writes to nothing in the world: no block, no programmable block, not Flip and Burn's selection. It flies nothing and reads nothing from the Spectrum mod.\n" +
            "- A pick on the map is only passed to the Route Planner plugin, when that is loaded; what the planner does with it is that plugin's.\n" +
            "- It hides everything in admin mode and spectator. When you're AFK the displays stay current, but keys and mouse do nothing."),

        ("IF SOMETHING'S WRONG",
            "- No map, no keys: the world has no Flip and Burn mod, you're in admin mode or spectator, or Only in cockpit is on and you're on foot.\n" +
            "- A station is missing: add its GPS point, named region.place.STN, to your GPS list, or discover it in game.\n" +
            "- A key does something else too: it is also one of the game's controls (it shows (!) on the Keys tab); rebind it.\n" +
            "- The settings file is Storage\\SDX2_SystemMap.ini in the game's AppData folder; ships' own settings are in Storage\\SDX2_SystemMap_Ships."),

        ("BUGS, QUESTIONS AND REQUESTS",
            "- Join the Protogen Systems Discord with the Discord button below, or at discord.gg/7385kKGj8T.\n" +
            "- For a bug, say what you were doing and what happened. A screenshot or your game log helps; check the log for personal details before you post it."),
    };
}
