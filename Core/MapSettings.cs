using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SDX2_SystemMap;

/// <summary>Plain key=value settings file (Storage\SDX2_SystemMap.ini). Game-free so it can be tested.</summary>
public sealed class MapSettings
{
    /// <summary>Key bindings (<see cref="KeyCombo"/>; "None" unbinds). The map key cycles map window → full map → off.
    /// M alone is left to the game (its symmetry key).</summary>
    public string KeyMap = "Shift+M", KeyPin = "Alt+M", KeySettings = "Ctrl+Alt+OemQuestion", KeySecondScreen = "Ctrl+Alt+M", KeyDestView = "None";
    /// <summary>Controller bindings (<see cref="PadCombo"/>; "None" unbinds): the full map; then, on the full map and on the
    /// map window under the cursor, focus, follow ship, frame, turn with ship, whole system, destination and waypoint.</summary>
    public string PadFullMap = "J06+J07", PadFocus = "J10,J01", PadFollow = "J03", PadFrame = "J04", PadTurn = "J09",
        PadSystem = "J05+J06+J10", PadDest = "RT", PadWaypoint = "LT", PadDestView = "None";
    /// <summary>Show the map, preview, pinned map and HUD lines only while you sit in a cockpit, seat or remote control.</summary>
    public bool OnlyInCockpit = false;
    /// <summary>Default zoom with no route: the grid size round your ship, km (one of <see cref="GridChoicesKm"/>).</summary>
    public double DefaultGridKm = DefaultGridDefault;
    public const double DefaultGridDefault = 2000;
    public static readonly double[] GridChoicesKm = { 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };
    /// <summary>Show the map window whenever F&amp;B's N list opens.</summary>
    public bool ShowMapWithNav = true;
    /// <summary>Preview window beside the N list: right (default) or left.</summary>
    public bool PreviewLeft = false;
    /// <summary>The map window and the destination view move aside from other plugins' HUD panels that are up.</summary>
    public bool AvoidPanels = true;
    public float PreviewSize = 1f;
    /// <summary>The side preview stays centred on your ship (its FOLLOW button). On at the start of each session; not saved.</summary>
    public bool PreviewFollow = true;
    /// <summary>While a view follows your ship it turns so your forward movement points up the screen (U in the full map).</summary>
    public bool FollowHeading = true;
    /// <summary>Your ship's map icon: made from the blocks of the ship you fly, else the drawn one for its class.</summary>
    public bool ShipIconFromShip = false;
    /// <summary>The side of the ship that icon shows: 0 top, 1 right, 2 bottom, 3 left; <see cref="ShipMask.Auto"/> picks top or right, whichever looks down its thinner dimension.</summary>
    public int ShipIconSide = ShipMask.Auto;
    /// <summary>Each ship keeps its own settings (a file per ship name); off: one set for all ships. Read from the main file only.</summary>
    public bool PerShip = true;
    /// <summary>Ultra drawing quality: smooth-edged lines and circles, shapes on whole pixels, rounder curves, a sharper destination view.</summary>
    public bool Ultra = false;
    /// <summary>Picture-in-picture: the preview stays on screen in a corner while you fly (Alt+key, cockpit toolbar action; Q in the full map moves it).</summary>
    public bool Pip = false;
    /// <summary>Show Flip and Burn's real speed on the HUD speed dial (stops it flickering to 150 m/s).</summary>
    public bool FixSpeedometer = true;
    /// <summary>Each theme's palette: another theme's name to use its colours (missing: its own).</summary>
    public readonly System.Collections.Generic.Dictionary<string, string> Palettes = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each theme's own colours over its palette: theme → slot key (<see cref="MapTheme.Slots"/>) → 0xRRGGBB.</summary>
    public readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>> Colors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each theme's destination-view overlay (missing: the theme's own).</summary>
    public readonly System.Collections.Generic.Dictionary<string, FeedOverlay> Overlays = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Screen noise on the overlays that have it (grids, scan lines, specks).</summary>
    public bool FeedNoise = true;

    /// <summary>The overlay <paramref name="theme"/> uses.</summary>
    public FeedOverlay OverlayOf(MapTheme theme)
    {
        theme = theme?.Base ?? MapTheme.Classic;
        return Overlays.TryGetValue(theme.Name, out var o) ? o : DestOverlay.Default(theme.Style);
    }

    /// <summary>The theme <paramref name="name"/> as this player has it: its palette and their colours.</summary>
    public MapTheme Look(string name)
    {
        var look = MapTheme.Find(name);
        Palettes.TryGetValue(look.Name, out var pal);
        Colors.TryGetValue(look.Name, out var cols);
        return MapTheme.Make(look, pal != null ? MapTheme.Find(pal) : null, cols);
    }

    /// <summary>The theme's colours for editing (made when missing).</summary>
    public System.Collections.Generic.Dictionary<string, int> ColorsOf(string theme)
    {
        theme = MapTheme.Find(theme).Name;
        if (!Colors.TryGetValue(theme, out var d)) Colors[theme] = d = new System.Collections.Generic.Dictionary<string, int>();
        return d;
    }

    /// <summary>Puts the chosen theme (with its palette and colours) in use.</summary>
    public void ApplyLook()
    {
        MapTheme.Current = Look(Theme);
    }
    /// <summary>Keep the game on controller mode (glyphs, menus) when it would flip to keyboard/mouse with no key, button, movement or scroll behind it.</summary>
    /// <summary>PiP corner: TR, TL, BR or BL.</summary>
    public string PipCorner = "TR";
    /// <summary>PiP size factor (0.5 to 2).</summary>
    public float PipSize = 1f;
    /// <summary>The pinned map's top left where the player dragged it, as fractions of the display; below 0 = in its corner.</summary>
    public float PipX = -1, PipY = -1;
    /// <summary>The map window's top left where the player dragged it, as fractions of the display; below 0 = beside the N list.</summary>
    public float PreviewX = -1, PreviewY = -1;
    /// <summary>The pinned map is shown in third person only (hidden while the camera is in first person).</summary>
    public bool PipThirdPerson;
    /// <summary>The pinned map, while it follows your ship, zooms by the ship's speed (<see cref="MapScene.SpeedViewDistance"/>).</summary>
    public bool PipSpeedZoom = true;
    /// <summary>Within the set range (up to 30 km) of the route's destination, a live view of it from your ship comes up in a corner.</summary>
    public bool DestView = true;
    /// <summary>The destination view's corner (it takes the other side when the pinned map is in the same one) and size factor (0.5 to 2).</summary>
    public string DestViewCorner = "TL";
    public float DestViewSize = 1f;
    /// <summary>How near the destination the view comes up (km, 1 to 30).</summary>
    public double DestViewRangeKm = 10;
    /// <summary>The view takes the map preview's place while it's up (the preview comes back after).</summary>
    public bool DestViewReplacesMap = false;
    /// <summary>After you arrive (the route ends near its end, slow), the view stays on that destination until you fly off.</summary>
    public bool DestViewHold = true;
    /// <summary>The map's look: a theme's name (K in the full map).</summary>
    public string Theme = "Classic";
    /// <summary>The full map on a second screen (its own window), opened with each world.</summary>
    public bool SecondScreen = false;
    /// <summary>Which monitor it goes on: 0 = the first that isn't the main one, else 1-based.</summary>
    public int SecondScreenMonitor = 0;
    /// <summary>The monitor picked for the second screen (its Windows DeviceName); "" = Auto. Replaces SecondScreenMonitor's number.</summary>
    public string SecondScreenDevice = "";
    /// <summary>The monitor it was last on (its Windows device name): it opens there again while that monitor is
    /// connected. Picking a screen in the settings clears it.</summary>
    public string SecondScreenLast = "";
    /// <summary>How the window last was ("full" = filling its monitor, "window", or empty = never opened) and
    /// where it last stood as a normal window ("x,y,w,h,max").</summary>
    public string SecondScreenMode = "", SecondScreenWindow = "";
    /// <summary>Where the other Protogen plugins' windows stand beside the map on a shared second screen: left, right, top, bottom.</summary>
    public string SecondScreenSide = "right";
    public double Yaw = 0.9, Pitch = 0.62;
    public MapOptions Options = new MapOptions();

    public static MapSettings Load(string path)
    {
        var s = new MapSettings();
        string legacyKey = null; bool keys = false, swapped = false;
        var names = new System.Collections.Generic.List<(string K, string V)>(); // theme-keyed lines, read once the file's version is known
        try
        {
            if (!File.Exists(path)) return s;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.StartsWith("#") || eq < 1) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "PreviewKey": legacyKey = v; break; // older files: one key with Shift/Ctrl/Alt/Ctrl+Shift
                    case "KeyMap": s.KeyMap = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeyPin": s.KeyPin = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeySettings": s.KeySettings = KeyCombo.Parse(v).ToString(); keys = true; break;
                    case "KeySecondScreen": s.KeySecondScreen = KeyCombo.Parse(v).ToString(); break;
                    case "KeyDestView": s.KeyDestView = KeyCombo.Parse(v).ToString(); break;
                    case "PadDestView": s.PadDestView = PadCombo.Parse(v).ToString(); break;
                    case "DestViewHold": s.DestViewHold = B(v, true); break;
                    case "PadFullMap": s.PadFullMap = PadCombo.Parse(v).ToString(); break;
                    case "PadFocus": s.PadFocus = PadCombo.Parse(v).ToString(); break;
                    case "PadFollow": s.PadFollow = PadCombo.Parse(v).ToString(); break;
                    case "PadFrame": s.PadFrame = PadCombo.Parse(v).ToString(); break;
                    case "PadTurn": s.PadTurn = PadCombo.Parse(v).ToString(); break;
                    case "PadSystem": s.PadSystem = PadCombo.Parse(v).ToString(); break;
                    case "PadDest": s.PadDest = PadCombo.Parse(v).ToString(); break;
                    case "PadWaypoint": s.PadWaypoint = PadCombo.Parse(v).ToString(); break;
                    case "SecondScreen": s.SecondScreen = B(v, false); break;
                    case "SecondScreenDevice": s.SecondScreenDevice = v.Trim(); break;
                    case "SecondScreenMonitor": s.SecondScreenMonitor = (int)Math.Max(0, Math.Min(16, D(v, 0))); break;
                    case "SecondScreenLast": s.SecondScreenLast = v.Trim(); break;
                    case "SecondScreenMode": s.SecondScreenMode = v.Trim(); break;
                    case "SecondScreenSide": s.SecondScreenSide = SideOk(v.Trim()); break;
                    case "SecondScreenWindow": s.SecondScreenWindow = v.Trim(); break;
                    case "ShowMapWithNav": s.ShowMapWithNav = B(v, true); break;
                    case "OnlyInCockpit": s.OnlyInCockpit = B(v, false); break;
                    case "FollowHeading": s.FollowHeading = B(v, true); break;
                    case "ShipIconFromShip": case "RealShipIcons": s.ShipIconFromShip = B(v, false); break;
                    case "ShipIconSide": { int side = (int)D(v, ShipMask.Auto); s.ShipIconSide = side >= 0 && side <= 3 ? side : ShipMask.Auto; break; }
                    case "PerShip": s.PerShip = B(v, true); break;
                    case "Ultra": s.Ultra = B(v, false); break;
                    case "DefaultGridKm": s.DefaultGridKm = NearestGrid(D(v, DefaultGridDefault)); break;
                    case "PreviewLeft": s.PreviewLeft = B(v, false); break;
                    case "AvoidPanels": s.AvoidPanels = B(v, true); break;
                    case "PreviewSize": s.PreviewSize = (float)D(v, 1); break;
                    case "Pip": s.Pip = B(v, false); break;
                    case "FixSpeedometer": s.FixSpeedometer = B(v, true); break;
                    case "PipCorner": s.PipCorner = SideLayout.Corner(v) ?? "TR"; break;
                    case "PipThirdPerson": s.PipThirdPerson = B(v, false); break;
                    case "PipSpeedZoom": s.PipSpeedZoom = B(v, true); break;
                    case "PipSize": s.PipSize = (float)D(v, 1); break;
                    case "PipX": s.PipX = (float)D(v, -1); break;
                    case "PreviewX": s.PreviewX = (float)D(v, -1); break;
                    case "PreviewY": s.PreviewY = (float)D(v, -1); break;
                    case "PipY": s.PipY = (float)D(v, -1); break;
                    case "DestView": s.DestView = B(v, true); break;
                    case "DestViewCorner": s.DestViewCorner = SideLayout.Corner(v) ?? "TL"; break;
                    case "DestViewSize": s.DestViewSize = (float)D(v, 1); break;
                    case "DestViewRangeKm": s.DestViewRangeKm = D(v, 10); break;
                    case "DestViewReplacesMap": s.DestViewReplacesMap = B(v, false); break;
                    case "FeedNoise": s.FeedNoise = B(v, true); break;
                    case "ThemeNames": swapped = D(v, 1) >= 2; break;
                    case "Theme": names.Add((k, v)); break;
                    case "Yaw": s.Yaw = D(v, s.Yaw); break;
                    case "Pitch": s.Pitch = D(v, s.Pitch); break;
                    case "Grid": s.Options.Grid = B(v, true); break;
                    case "Orbits": s.Options.Orbits = B(v, true); break;
                    case "Sectors": s.Options.Sectors = B(v, true); break;
                    case "Stations": s.Options.Stations = B(v, true); break;
                    case "Gps": s.Options.Gps = B(v, true); break;
                    case "Labels": s.Options.Labels = B(v, true); break;
                    case "Moons": s.Options.Moons = B(v, true); break;
                    case "Trail": s.Options.Trail = B(v, true); break;
                    default:
                        // Palette.<theme>=<theme>; Color.<theme>.<slot>=#RRGGBB
                        if (k.StartsWith("Palette.", StringComparison.OrdinalIgnoreCase) || k.StartsWith("Overlay.", StringComparison.OrdinalIgnoreCase)
                            || k.StartsWith("Color.", StringComparison.OrdinalIgnoreCase)) names.Add((k, v));
                        break;
                }
            }
            // A file from before the OPA and Belter names changed places (no ThemeNames=2) keeps each look it chose.
            string N(string name) => swapped ? name : string.Equals(name, "OPA", StringComparison.OrdinalIgnoreCase) ? "Belter"
                : string.Equals(name, "Belter", StringComparison.OrdinalIgnoreCase) ? "OPA" : name;
            foreach (var (k, v) in names)
            {
                if (k == "Theme") s.Theme = MapTheme.Find(N(v)).Name;
                else if (k.StartsWith("Palette.", StringComparison.OrdinalIgnoreCase))
                {
                    var th = MapTheme.Find(N(k.Substring(8))).Name; var pal = MapTheme.Find(N(v)).Name;
                    if (pal != th) s.Palettes[th] = pal;
                }
                else if (k.StartsWith("Overlay.", StringComparison.OrdinalIgnoreCase))
                {
                    string o = swapped ? v : v.ToLowerInvariant() switch { "opatag" => "BelterTag", "opascrap" => "BelterScrap", "beltercontact" => "OpaContact", _ => v };
                    if (DestOverlay.TryParse(o, out var ov)) s.Overlays[MapTheme.Find(N(k.Substring(8))).Name] = ov;
                }
                else
                {
                    var parts = k.Split('.');
                    if (parts.Length == 3 && MapTheme.ParseHex(v, out int rgb) && Array.Exists(MapTheme.AllSlots, x => x.Key == parts[2]))
                        s.ColorsOf(N(parts[1]))[parts[2]] = rgb;
                }
            }
        }
        catch { }
        if (!keys && !string.IsNullOrWhiteSpace(legacyKey))
        {
            string k = KeyCombo.Parse(legacyKey).Key ?? "M";
            s.KeyMap = "Shift+" + k; s.KeyPin = "Alt+" + k;
        }
        if (double.IsNaN(s.Yaw) || double.IsInfinity(s.Yaw)) s.Yaw = 0.9;
        if (double.IsNaN(s.Pitch) || double.IsInfinity(s.Pitch)) s.Pitch = 0.62;
        s.Pitch = Math.Max(OrbitCamera.MinPitch, Math.Min(OrbitCamera.MaxPitch, s.Pitch));
        s.PreviewSize = Math.Max(0.5f, Math.Min(1.5f, float.IsNaN(s.PreviewSize) ? 1 : s.PreviewSize));
        s.PipSize = Math.Max(0.5f, Math.Min(2f, float.IsNaN(s.PipSize) ? 1 : s.PipSize));
        if (float.IsNaN(s.PreviewX) || float.IsNaN(s.PreviewY) || s.PreviewX < 0 || s.PreviewY < 0 || s.PreviewX > 1 || s.PreviewY > 1) s.PreviewX = s.PreviewY = -1;
        if (float.IsNaN(s.PipX) || float.IsNaN(s.PipY) || s.PipX < 0 || s.PipY < 0 || s.PipX > 1 || s.PipY > 1) s.PipX = s.PipY = -1;
        s.DestViewSize = Math.Max(0.5f, Math.Min(2f, float.IsNaN(s.DestViewSize) ? 1 : s.DestViewSize));
        s.DestViewRangeKm = SDX2_SystemMap.DestView.ClampRangeKm(s.DestViewRangeKm);
        return s;
    }

    public void Save(string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# SDX2 3D Star Map settings. Keys are Ctrl/Shift/Alt plus a game key name (M, F8, OemQuestion...), or None.");
        sb.AppendLine("# Pad* are controller buttons J01..J16, LT, RT joined by + (held, the last pressed), other ways after a comma, or None.");
        void L(string k, object v) => sb.Append(k).Append('=').AppendLine(Convert.ToString(v, CultureInfo.InvariantCulture));
        L("KeyMap", KeyMap); L("KeyPin", KeyPin); L("KeySettings", KeySettings); L("KeySecondScreen", KeySecondScreen); L("KeyDestView", KeyDestView); L("PadDestView", PadDestView); L("DestViewHold", DestViewHold);
        L("PadFullMap", PadFullMap); L("PadFocus", PadFocus); L("PadFollow", PadFollow); L("PadFrame", PadFrame); L("PadTurn", PadTurn);
        L("PadSystem", PadSystem); L("PadDest", PadDest); L("PadWaypoint", PadWaypoint);
        L("SecondScreen", SecondScreen); L("SecondScreenMonitor", SecondScreenMonitor); L("SecondScreenDevice", SecondScreenDevice); L("SecondScreenLast", SecondScreenLast);
        L("SecondScreenMode", SecondScreenMode); L("SecondScreenWindow", SecondScreenWindow); L("SecondScreenSide", SecondScreenSide);
        L("OnlyInCockpit", OnlyInCockpit); L("AvoidPanels", AvoidPanels); L("FollowHeading", FollowHeading); L("ShipIconFromShip", ShipIconFromShip); L("ShipIconSide", ShipIconSide); L("PerShip", PerShip); L("Ultra", Ultra); L("DefaultGridKm", DefaultGridKm); L("ShowMapWithNav", ShowMapWithNav); L("PreviewLeft", PreviewLeft); L("PreviewSize", PreviewSize); L("Theme", Theme);
        L("Pip", Pip); L("FixSpeedometer", FixSpeedometer); L("PipCorner", PipCorner); L("PipSize", PipSize); L("PipX", PipX); L("PipY", PipY); L("PreviewX", PreviewX); L("PreviewY", PreviewY); L("PipThirdPerson", PipThirdPerson); L("PipSpeedZoom", PipSpeedZoom); L("DestView", DestView); L("DestViewCorner", DestViewCorner); L("DestViewSize", DestViewSize); L("DestViewRangeKm", DestViewRangeKm); L("DestViewReplacesMap", DestViewReplacesMap); L("FeedNoise", FeedNoise);
        L("Yaw", Yaw); L("Pitch", Pitch);
        L("Grid", Options.Grid); L("Orbits", Options.Orbits); L("Sectors", Options.Sectors); L("Stations", Options.Stations);
        L("Gps", Options.Gps); L("Labels", Options.Labels); L("Moons", Options.Moons); L("Trail", Options.Trail);
        L("ThemeNames", 2);
        foreach (var kv in Palettes) L("Palette." + kv.Key, kv.Value);
        foreach (var kv in Overlays) L("Overlay." + kv.Key, kv.Value);
        foreach (var th in Colors)
            foreach (var kv in th.Value) L("Color." + th.Key + "." + kv.Key, MapTheme.Hex(MapColor.Rgb(kv.Value)));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>The grid choice nearest to <paramref name="km"/> (by ratio).</summary>
    public static double NearestGrid(double km)
    {
        if (double.IsNaN(km) || km <= 0) return DefaultGridDefault;
        double best = GridChoicesKm[0];
        foreach (var g in GridChoicesKm) if (Math.Abs(Math.Log(g / km)) < Math.Abs(Math.Log(best / km))) best = g;
        return best;
    }

    private static bool B(string v, bool def) => bool.TryParse(v, out var b) ? b : def;
    private static double D(string v, double def) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : def;

    /// <summary>A side for the shared second screen: left, right, top or bottom (anything else: right).</summary>
    public static string SideOk(string v) => v == "left" || v == "top" || v == "bottom" ? v : "right";
}
