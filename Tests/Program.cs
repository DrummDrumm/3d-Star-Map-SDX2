using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using SDX2_SystemMap;
using SDX2_SystemMap.Tests;

/// <summary>Offline checks and preview renders. Run: dotnet run --project Tests [-- outDir]</summary>
internal static class Program
{
    private static int fails, checks;

    private static void Check(bool ok, string what)
    {
        checks++;
        if (!ok) { fails++; Console.WriteLine("FAIL  " + what); }
        else if (Environment.GetEnvironmentVariable("SHOWALL") == "1") Console.WriteLine("ok    " + what);
    }

    private static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    /// <summary>
    /// Made-up station GPS points for the checks and previews (the plugin knows only the stations in a player's own GPS
    /// list). Placed by rule from the worlds, not at the server's real spots: on a world's ground, just off it, or out
    /// in a field.
    /// </summary>
    private static List<KeyValuePair<string, V3>> TestStations()
    {
        var list = new List<KeyValuePair<string, V3>>();
        void At(string gps, V3 pos) => list.Add(new KeyValuePair<string, V3>(gps, pos));
        void On(string gps, string world, V3 dir, double height) { var w = SystemData.FindWorld(world); At(gps, w.Pos + dir.Normalized * (w.Radius + height)); }
        On("Belt.2Pallas.STN", "Pallas", new V3(1, 0.4, -0.3), 0);
        On("Belt.Eros.STN", "Eros", new V3(0.2, 1, 0.3), 2500);
        On("Belt.Hygeia.STN", "Hygeia", new V3(-0.5, 0.3, 1), -2000); // inside it
        At("Belt.Tycho.STN", new V3(-6010e3, -100e3, 6010e3));        // out in the Belt
        On("Belt.Vesta.STN", "Vesta", new V3(1, 0.2, 0.6), 2000);
        On("Ve.Andromeda.STN", "Venus", new V3(-1, -0.1, -0.8), 60e3);
        On("JU.Ganymede.STN", "Ganymede", new V3(0.6, -0.3, -1), 0);
        On("JU.IoHeliumRef.STN", "Io", new V3(0.3, 0.9, 0.4), 0);
        On("SA.Enceladus.STN", "Enceladus", new V3(-0.2, 1, 0.1), 0);
        On("SA.Iapetus.STN", "Iapetus", new V3(-0.4, 0.2, -1), 5000);
        On("SA.Mimas.STN", "Mimas", new V3(1, -0.1, -0.5), 4000);
        On("SA.Rhea.STN", "Rhea", new V3(-0.5, -0.9, -0.2), 0);
        On("NE.TriDALab.STN", "Triton", new V3(-1, 0.3, 0.2), 0);
        At("Greek.Achilles.STN", new V3(-14488887 + 500e3, -20e3, 3882285 - 150e3));
        At("Tro.Paris.STN", new V3(-6339273 - 200e3, 40e3, -13594616 + 600e3));
        At("CE.Aventine.STN", SystemData.FindWorld("Ceres").Pos + new V3(-400e3, 250e3, -200e3));
        return list;
    }

    private static int Main(string[] args)
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string outDir = args.Length > 0 ? args[0] : Path.Combine(root, "previews");
        Directory.CreateDirectory(outDir);
        SystemData.SetKnownStations(TestStations()); // the plugin has none built in: these stand in for a player's GPS points
        {
            var tg = new TriggerState();
            tg.Sample(1, false, false); tg.Sample(2, true, true);
            bool rtFired = tg.NewDown("RT"); tg.Sample(2, true, true); bool ltFired = tg.NewDown("LT");
            Check(rtFired && ltFired, "pad triggers: RT and LT read in one update both see their press");
            tg.Sample(3, true, true);
            Check(!tg.NewDown("LT") && !tg.NewDown("RT") && tg.Down("LT"), "pad triggers: held triggers fire once");
            var pc = PadCombo.Parse("J06+J07");
            Check(pc.ToString() == "J06+J07" && pc.Display == "RB+View", "pad binding: RB + View reads and shows");
            var two = PadCombo.Parse("R3 or A");
            Check(two.ToString() == "J10,J01" && two.Display == "R3 or A", "pad binding: two ways, by Xbox names");
            Check(PadCombo.Parse("None").IsNone && PadCombo.Parse("J99").IsNone && PadCombo.Parse("").ToString() == "None", "pad binding: none, or nothing usable");
            Check(PadCombo.Parse("Select+RB").ToString() == "J07+J06" && PadCombo.Parse("lt").ToString() == "LT", "pad binding: Select and trigger names, order kept");
            var of = PadCombo.Of(new[] { "J06", "J05" }, "J10");
            Check(of.ToString() == "J05+J06+J10", "pad binding: a captured chord puts LB, RB first, the pressed button last");
            Check(PadCombo.Parse("J05+J06+J10").Overlaps(PadCombo.Parse("J06+J05+J10")) && !PadCombo.Parse("J10").Overlaps(PadCombo.Parse("J05+J06+J10")),
                "pad binding: the same chord in any order is the same; R3 alone is not LB+RB+R3");
            var ms = new MapSettings();
            Check(PadCombo.Parse(ms.PadFullMap).Display == "RB+View" && PadCombo.Parse(ms.PadFocus).Display == "R3 or A" && PadCombo.Parse(ms.PadSystem).Display == "LB+RB+R3",
                "pad binding: the defaults are the buttons the map used before");
        }
        {
            Check(MapSearch.Rank("mars", "Mars") == 0 && MapSearch.Rank("mar", "Mars") == 1 && MapSearch.Rank("sta", "Tycho Station") == 2 && MapSearch.Rank("ars", "Mars") == 3 && MapSearch.Rank("x", "Mars") < 0,
                "search: whole name, then start, then a word's start, then anywhere");
            var sn = new MapSnapshot();
            sn.Gps.Add(new MapSnapshot.Marker { Name = "Marshmallow cache", Pos = new V3(1, 2, 3) });
            var f = MapSearch.Find("mars", sn, 8);
            Check(f.Count >= 2 && f[0].Name == "Mars" && f.Exists(h => h.Name == "Marshmallow cache" && h.Kind == "GPS") && f.FindIndex(h => h.Name == "Mars") < f.FindIndex(h => h.Name == "Marshmallow cache"),
                "search: Mars before a GPS point that starts with it, both listed");
            Check(f.FindAll(h => h.Name == "Mars").Count == 1, "search: Mars the world and Mars the sector are one entry");
            Check(MapSearch.Find("  ", sn, 8).Count == 0 && MapSearch.Find("e", sn, 3).Count == 3, "search: nothing for blank text, no more than asked");
            var c = MapSearch.Find("ceres", null, 8);
            Check(c.Count > 0 && c[0].View > 0, "search: works with no ship and gives a view distance");
        }

        Sectors();
        Camera();
        Labels();
        Course();
        ShipFilePurge();
        PadFocus();
        ShownRoutes();
        WaypointClicks();
        Render(outDir, "");
        MapTheme.Current = MapTheme.Tachi;
        Render(outDir, "-hud");
        MapTheme.Current = MapTheme.Unn;
        Render(outDir, "-unn");
        MapTheme.Current = MapTheme.Belter;
        Render(outDir, "-belter");
        MapTheme.Current = MapTheme.Protogen;
        Render(outDir, "-protogen");
        MapTheme.Current = MapTheme.Opa;
        Render(outDir, "-opa");
        ShipIconSheet(outDir);
        FeedSheet(outDir);
        MapTheme.Current = MapTheme.Classic;
        Themes();
        HoverOnTop();
        ZonesDrawn();
        TurnWithShip();
        ShipLabelSteady();
        Touch();
        Recorded(outDir);

        Console.WriteLine($"{checks - fails}/{checks} checks passed");
        return fails == 0 ? 0 : 1;
    }

    private static void Sectors()
    {
        Check(SystemData.SectorAt(SystemData.FindWorld("Earth").Pos).Dx == "DX4", "Earth is in DX4");
        Check(SystemData.SectorAt(new V3(8.5e6, 0, 0)).Dx == "DX6", "on the Belt's ring: DX6");
        Check(SystemData.SectorAt(new V3(8.5e6, 600e3, 0)).Dx == "DX1", "above the Belt's tube: DX1");
        Check(SystemData.SectorAt(V3.Zero).Dx == "DX1", "Sol: DX1");
        var beltSector = Array.Find(SystemData.Sectors, x => x.Dx == "DX6");
        Check(SystemData.Belt.Major == beltSector.Radius && SystemData.Belt.Minor == beltSector.HalfWidth, "Skylark's Belt torus matches DX6's sector");
        Check(SystemData.SectorAt(SystemData.Belt.Center + new V3(SystemData.Belt.Major, SystemData.Belt.Minor * 0.9, 0)).Dx == "DX6", "inside the Skylark tube: DX6");
        Check(SystemData.SectorAt(SystemData.FindWorld("Ceres").Pos).Dx == "DX5", "Ceres sphere wins over the Belt torus");
        foreach (var s in SystemData.Stations)
            Check(SystemData.SectorAt(s.Pos).Dx != "", "station " + s.Name + " has a sector");
        Check(SystemData.SectorAt(SystemData.Stations[3].Pos).Dx == "DX6", "Tycho Station is in the Belt");
    }

    private static void Camera()
    {
        var cam = new OrbitCamera { Target = new V3(1e6, 2e5, -3e6), Distance = 5e5 };
        cam.Setup(0, 0, 1000, 600);
        Check(cam.Project(cam.Target, out var x, out var y, out var d) && Near(x, 500, 0.01) && Near(y, 300, 0.01) && Near(d, 5e5, 1), "target projects to the centre");
        Check(!cam.Project(cam.Eye - cam.Forward * 10, out _, out _, out _), "behind the camera isn't drawn");
        cam.Project(cam.Target + new V3(0, 1e4, 0), out _, out var yUp, out _);
        Check(yUp < 300, "up is up on screen");
        var before = cam.Target; cam.Pan(100, 0);
        cam.Setup(0, 0, 1000, 600);
        cam.Project(before, out var bx, out _, out _);
        Check(Near(bx, 600, 1), "pan by 100 px moves the old centre 100 px " + bx);
        cam.FlyTo(V3.Zero, 1e7);
        for (int i = 0; i < 200; i++) cam.Tick(1 / 60.0);
        Check(Near(cam.Distance, 1e7, 1e4) && cam.Target.Length < 1e3, "fly-to settles");
        cam.Zoom(100);
        for (int i = 0; i < 400; i++) cam.Tick(1 / 60.0);
        Check(cam.Distance >= OrbitCamera.MinDistance - 1, "zoom stops at the minimum");
        // the wheel: the game's total reset to 0 on focus loss (Windows key) isn't a huge zoom either way
        Check(OrbitCamera.WheelNotches(0, 6000) == 0 && OrbitCamera.WheelNotches(6000, 0) == 0, "wheel: the total's reset on focus loss is ignored");
        Check(OrbitCamera.WheelNotches(6120, 6000) == 1 && OrbitCamera.WheelNotches(120, 0) == 1 && OrbitCamera.WheelNotches(-120, 0) == -1, "wheel: a notch zooms one step");
        Check(OrbitCamera.WheelNotches(9000, 1200) == OrbitCamera.MaxWheelNotches, "wheel: one frame zooms at most a few notches");
        Check(MapScene.FocusDistance(new Pick { Name = "Earth", Kind = "Planet" }) > SystemData.FindWorld("Earth").Radius * 15
            && MapScene.FocusDistance(new Pick { Name = "Trojans", Kind = MapScene.FieldKind }) > 1500e3 * 3, "click focus stands back far enough to see a world or field whole");
    }

    private static void ShipFilePurge()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "starmap-shipfiles-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir, "sub"));
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        string F(string name, int daysAgo)
        {
            string p = System.IO.Path.Combine(dir, name);
            System.IO.File.WriteAllText(p, "x");
            System.IO.File.SetLastWriteTimeUtc(p, now.AddDays(-daysAgo));
            return p;
        }
        string old = F("Old Ship.ini", 31), recent = F("Recent.ini", 29), revived = F("Revived.ini", 90), other = F("notes.txt", 400), deep = F(System.IO.Path.Combine("sub", "Deep.ini"), 400);
        ShipFiles.Touch(revived, now);
        int n = ShipFiles.Purge(dir);
        Check(n == 1 && !System.IO.File.Exists(old), "ship files: one not used for 30 days is removed");
        Check(System.IO.File.Exists(recent) && System.IO.File.Exists(revived), "ship files: a recent one, and an old one taken up again, are kept");
        Check(System.IO.File.Exists(other) && System.IO.File.Exists(deep), "ship files: other file types and subfolders are left alone");
        Check(ShipFiles.Purge(System.IO.Path.Combine(dir, "missing")) == 0 && ShipFiles.Purge(null) == 0 && ShipFiles.Purge(dir, 0) == 0, "ship files: no folder or no limit removes nothing");
        // time away from the game doesn't count: ages are measured against the newest file, not today
        System.IO.File.Delete(recent); System.IO.File.Delete(revived);
        string daily = F("Daily.ini", 400), week = F("Week Before.ini", 407), stale = F("Stale.ini", 431);
        Check(ShipFiles.Purge(dir) == 1 && System.IO.File.Exists(daily) && System.IO.File.Exists(week) && !System.IO.File.Exists(stale),
            "ship files: after a long break only what was stale before it is removed");
        System.IO.File.Delete(week);
        Check(ShipFiles.Purge(dir) == 0 && System.IO.File.Exists(daily), "ship files: a lone file is never removed, however old");
        try { System.IO.Directory.Delete(dir, true); } catch { }
    }

    private static void Course()
    {
        var tr = new ShipTrail();
        tr.Record("A", new V3(0, 0, 0), 0);
        tr.Record("A", new V3(50, 0, 0), 5);      // not far enough
        tr.Record("A", new V3(5000, 0, 0), 0.2);  // too soon
        Check(tr.Points.Count == 1, "trail: a point only once the ship has moved on, and not more than twice a second");
        tr.Record("A", new V3(5000, 0, 0), 6);
        tr.Record("A", new V3(9000, 0, 0), 7);
        Check(tr.Points.Count == 3, "trail: points are added as it flies");
        tr.Record("A", new V3(9e6, 0, 0), 8);
        Check(tr.Points.Count == 1 && tr.Points[0].X == 9e6, "trail: a jump (sector change, respawn) starts it again");
        tr.Record("A", new V3(9e6 + 1000, 0, 0), 9);
        tr.Record("B", new V3(9e6 + 2000, 0, 0), 10);
        Check(tr.Points.Count == 1, "trail: another ship starts it again");
        for (int i = 0; i < 2 * ShipTrail.Max; i++) tr.Record("B", new V3(9e6 + 3000 + i * 500.0, 0, 0), 11 + i);
        Check(tr.Points.Count <= ShipTrail.Max && tr.Points[0].X == 9e6 + 2000 && tr.Points[tr.Points.Count - 1].X == 9e6 + 3000 + (2 * ShipTrail.Max - 1) * 500.0,
            "trail: capped by thinning the older part; its start and newest point are kept");

        Check(ShipCourse.Horizon(0.5, 1e6) == 0 && ShipCourse.Horizon(1000, 1e6) == 3600 && ShipCourse.Horizon(1000, 1e8) == 5e4 && ShipCourse.Horizon(1, 1e12) == 7 * 86400,
            "course: drawn an hour ahead, longer when the view is wide, a week at most, not at all when still");
        var mars = SystemData.FindWorld("Mars");
        var from = mars.Pos + new V3(mars.Radius + 1e6, 0, 0);
        var hit = ShipCourse.Hit(from, new V3(-1000, 0, 0), 3600, out double when);
        Check(hit == mars && Math.Abs(when - 1000) < 1, "course: flying straight at a world, it is hit when its surface is reached");
        Check(ShipCourse.Hit(from, new V3(1000, 0, 0), 3600, out _) == null && ShipCourse.Hit(from, new V3(-1000, 0, 0), 900, out _) == null
            && ShipCourse.Hit(from, new V3(0, 1000, 0), 3600, out _) == null, "course: flying away, past it or not there within the time is clear");

        var burn = new ShipBurn();
        burn.Record("A", new V3(1000, 0, 0), 0);
        Check(!burn.Retro(out _, out _, out _), "burn: nothing is known from one reading");
        for (int i = 1; i <= 40; i++) burn.Record("A", new V3(1000 - i * 0.25 * 10, 0, 0), i * 0.25); // 10 m/s² against the course
        Check(burn.Retro(out double dec, out double stopS, out double stopM) && Math.Abs(dec - 10) < 0.01 && Math.Abs(stopS - 90) < 0.1 && Math.Abs(stopM - 900 * 900 / 20.0) < 50,
            "burn: a steady retro burn gives its slowing, and the time and distance to rest");
        Check(Math.Abs(ShipBurn.Along(900, 10, 90) - 40500) < 1e-6 && ShipBurn.Along(900, 10, 500) == 40500 && Math.Abs(ShipBurn.Along(900, 10, 10) - 8500) < 1e-6
            && Math.Abs(ShipBurn.TimeTo(900, 10, 8500) - 10) < 1e-6 && ShipBurn.TimeTo(900, 10, 1e9) == 90, "burn: distance against time while braking, both ways, never past the stop");
        Check(!ShipBurn.Retro(new V3(1000, 0, 0), new V3(10, 0, 0), out _, out _, out _) && !ShipBurn.Retro(new V3(1000, 0, 0), new V3(-2, 10, 0), out _, out _, out _)
            && !ShipBurn.Retro(new V3(1000, 0, 0), new V3(-0.2, 0, 0), out _, out _, out _) && !ShipBurn.Retro(new V3(0.5, 0, 0), new V3(-5, 0, 0), out _, out _, out _),
            "burn: speeding up, turning, drifting or standing still is not a retro burn");
        burn.Record("B", new V3(1000, 0, 0), 10.2);
        Check(!burn.Retro(out _, out _, out _), "burn: another ship starts the measuring again");
        burn.Record("B", new V3(990, 0, 0), 11.2); burn.Record("B", new V3(500, 0, 0), 20);
        Check(!burn.Retro(out _, out _, out _), "burn: a gap in the readings starts it again");
    }

    private static void Labels()
    {
        Check(SystemData.IsPoiGps("Belt.Old Wreck.POI", out var p3) && p3 == "Old Wreck" && SystemData.IsPoiGps("Wreck.poi", out var p2) && p2 == "Wreck", "poi gps: place.POI and region.place.POI, any case");
        Check(!SystemData.IsPoiGps("POI") && !SystemData.IsPoiGps(".POI") && !SystemData.IsPoiGps("a.b.c.POI") && !SystemData.IsPoiGps("Belt.Tycho.STN") && !SystemData.IsPoiGps("My POI") && !SystemData.IsPoiGps(null), "poi gps: other names are not");
        Check(MapScene.ShortName("Belt.Old Wreck.POI") == "Old Wreck" && MapScene.ShortName("Wreck.POI") == "Wreck", "poi gps: the short name is the place");
        Check(Fmt.Dist(850) == "850 m" && Fmt.Dist(12400) == "12.4 km" && Fmt.Dist(1250e3) == "1,250 km" && Fmt.Dist(12.5e6) == "12.50 Mm", "distance text");
        Check(Fmt.Time(45) == "45 s" && Fmt.Time(725) == "12 m 05 s" && Fmt.Time(11520) == "3 h 12 m", "time text");
        Check(Fmt.Speed(950) == "950 m/s" && Fmt.Speed(50000) == "50.00 km/s", "speed text");
    }

    private static string Km(double m) => (m / 1000).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " km";

    /// <summary>The controller's D-pad focus between buttons.</summary>
    private static void PadFocus()
    {
        // the focus moves by direction between boxes: a 2 x 2 grid
        var grid = new List<PanelUi.Item>
        {
            new PanelUi.Item { Box = new Box(0, 0, 100, 30), Enabled = true },
            new PanelUi.Item { Box = new Box(120, 0, 100, 30), Enabled = true },
            new PanelUi.Item { Box = new Box(0, 50, 100, 30), Enabled = true },
            new PanelUi.Item { Box = new Box(120, 50, 100, 30), Enabled = false },
        };
        Check(PanelUi.Next(grid, 0, PanelUi.PadDir.Right) == 1 && PanelUi.Next(grid, 0, PanelUi.PadDir.Down) == 2, "pad: right and down go to the neighbours");
        Check(PanelUi.Next(grid, 1, PanelUi.PadDir.Down) == 2, "pad: down skips a disabled button and takes the nearest one below");
        Check(PanelUi.Next(grid, 0, PanelUi.PadDir.Up) == 0 && PanelUi.Next(grid, 0, PanelUi.PadDir.Left) == 0, "pad: nothing that way: the focus stays");

    }

    /// <summary>The server's zones draw as rings, a secure region's under its own name.</summary>
    private static void ZonesDrawn()
    {
        var earth = SystemData.FindWorld("Earth");
        var snap = new MapSnapshot();
        snap.Zones.Add(new MapSnapshot.Zone { Name = "Tycho Manufacturing Space", Pos = earth.Pos, Outer = 600e3, Learned = 2 });
        snap.Zones.Add(new MapSnapshot.Zone { Name = "UN High Security", Pos = earth.Pos, Inner = 200e3, Outer = 400e3, Secure = true, Here = true });
        snap.Zones.Add(new MapSnapshot.Zone { Name = "MCRN high security (Mars)", Pos = earth.Pos + new V3(-2e6, 0, 0), Outer = 300e3, Hostile = true });
        snap.Zones.Add(new MapSnapshot.Zone { Name = "zone-7", Pos = earth.Pos + new V3(2e6, 0, 0), Inner = 0, Outer = 100e3 });
        var scene = new MapScene { Snap = snap };
        scene.Cam.Setup(0, 0, 1920, 1080);
        scene.Cam.FlyTo(earth.Pos, 6e6); scene.Cam.Snap();
        scene.Opt.Sectors = true;
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            Check(scene.Picks.Exists(q => q.Name == "UN High Security" && q.Kind == "High security") && scene.Picks.Exists(q => q.Name == "zone-7" && q.Kind == "Territory zone") && scene.Picks.Exists(q => q.Name == "MCRN high security (Mars)" && q.Kind == "High security (hostile to you)") && scene.Picks.Exists(q => q.Name == "Tycho Manufacturing Space" && q.Kind == "Low security (learnt from 2 crossings)"),
                "zones: secure regions, territory zones and hostile high security are drawn and pickable");
        }
    }

    /// <summary>What is on top under the mouse is what gets picked.</summary>
    private static void HoverOnTop()
    {
        // Ganymede Station drawn over Jupiter's disc: hovering the station picks the station, not Jupiter
        var jup = SystemData.FindWorld("Jupiter");
        var scene = new MapScene { Snap = new MapSnapshot() };
        scene.Cam.Yaw = 0.9; scene.Cam.Pitch = 0.62;
        scene.Cam.Setup(0, 0, 1920, 1080);
        scene.Cam.FlyTo(jup.Pos, jup.Radius * 30); scene.Cam.Snap();
        scene.Opt.Stations = true;
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            var st = scene.Picks.Find(q => q.Name == "Ganymede Station" && (q.Kind == "Trade station" || q.Kind == "Ground facility"));
            var pl = scene.Picks.Find(q => q.Name == "Jupiter");
            if (st.Name == null || pl.Name == null) { Check(false, "hover: station and Jupiter on screen"); return; }
            // put the mouse on the station but inside Jupiter's disc if they overlap; else just on the station
            scene.MouseX = st.X; scene.MouseY = st.Y;
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            Check(scene.Hovered is Pick h && h.Name == "Ganymede Station", "hover: a station on top of a planet is picked first");
            scene.MouseX = pl.X; scene.MouseY = pl.Y;
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            Check(scene.Hovered is Pick h2 && h2.Name == "Jupiter", "hover: the planet's centre still picks the planet");
        }
    }

    private static void Themes()
    {
        Check(MapTheme.Find("tachi") == MapTheme.Tachi && MapTheme.Find("Solar HUD") == MapTheme.Tachi && MapTheme.Find("nonsense") == MapTheme.Classic, "themes: found by name, unknown = Classic");
        {
            // palettes: a theme's shapes with another's colours, the player's colours over them, built-ins untouched
            var t = MapTheme.Make(MapTheme.Tachi, MapTheme.Unn, new Dictionary<string, int> { ["Burn"] = 0x123456 });
            Check(t.Style == ThemeStyle.Tachi && t.Name == "Tachi" && t.Base == MapTheme.Tachi, "palette: keeps the theme's name and style");
            Check(t.Accent.R == MapTheme.Unn.Accent.R && t.Burn.R == 0x12 && t.Burn.B == 0x56 && MapTheme.Tachi.Burn.R != 0x12, "palette: other theme's colours, own colour on top, built-in unchanged");
            Check(t.Bg.A == MapTheme.Unn.Bg.A && t.Next() == MapTheme.Unn, "palette: opacity kept, K moves to the next built-in");
            bool slots = true; foreach (var (k, _) in MapTheme.Slots) slots &= t.Set(k, t.Get(k));
            Check(slots && MapTheme.ParseHex("#abc", out int h3) && h3 == 0xAABBCC && !MapTheme.ParseHex("zz", out _), "palette: every slot set and read, hex parsed");
            var ms = new MapSettings { Theme = "Protogen" };
            ms.Palettes["Protogen"] = "Belter"; ms.ColorsOf("Protogen")["Ship"] = 0xFF00FF;
            var f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sdx2map-palette-test.cfg");
            ms.Save(f);
            var back = MapSettings.Load(f);
            var look = back.Look("Protogen");
            Check(look.Style == ThemeStyle.Protogen && look.Accent.R == MapTheme.Belter.Accent.R && look.Ship.R == 255 && look.Ship.G == 0,
                "palette: palette and colours saved per theme");
            Check(back.Look("Tachi").Accent.R == MapTheme.Tachi.Accent.R, "palette: other themes keep their own");
            // a file saved before OPA and Belter changed names keeps the looks it chose
            System.IO.File.WriteAllText(f, "Theme=OPA\nNoseStyle=Belter\nPalette.Tachi=Belter\nOverlay.OPA=OpaScrap\nOverlay.Belter=BelterContact\nColor.OPA.Ship=#FF00FF\n");
            var old = MapSettings.Load(f);
            Check(old.Theme == "Belter" && old.Palettes["Tachi"] == "OPA" && old.OverlayOf(MapTheme.Belter) == FeedOverlay.BelterScrap
                && old.OverlayOf(MapTheme.Opa) == FeedOverlay.OpaContact && old.ColorsOf("Belter")["Ship"] == 0xFF00FF, "themes: an older file's OPA and Belter choices follow the looks");
            old.Save(f); var again = MapSettings.Load(f);
            Check(again.Theme == "Belter" && again.Palettes["Tachi"] == "OPA" && again.OverlayOf(MapTheme.Belter) == FeedOverlay.BelterScrap, "themes: a file saved since is read as written");
        }
        Check(MapTheme.Classic.Next() == MapTheme.Tachi && MapTheme.Tachi.Next() == MapTheme.Unn && MapTheme.Unn.Next() == MapTheme.Belter && MapTheme.Belter.Next() == MapTheme.Protogen && MapTheme.Protogen.Next() == MapTheme.Opa && MapTheme.Opa.Next() == MapTheme.Classic, "themes: Next cycles through all six");
        Check(MapTheme.Find("opa") == MapTheme.Opa && MapTheme.Match("green") == MapTheme.Opa && MapTheme.Opa.Style == ThemeStyle.Contact && !MapTheme.Opa.Hud, "themes: OPA found by name and colour, the contact chart style");
        Check(MapTheme.Find("protogen") == MapTheme.Protogen && MapTheme.Match("cyan") == MapTheme.Protogen && MapTheme.Protogen.Style == ThemeStyle.Protogen && !MapTheme.Protogen.Hud, "themes: Protogen found by name and colour, its own style");
        Check(MapTheme.Find("unn") == MapTheme.Unn && MapTheme.Find("Belter") == MapTheme.Belter, "themes: UNN and Belter found by name");
        Check(MapTheme.Match("mcrn") == MapTheme.Tachi && MapTheme.Match("navy") == MapTheme.Unn && MapTheme.Match("un") == MapTheme.Unn
            && MapTheme.Match("belt") == MapTheme.Belter && MapTheme.Match("ceres") == MapTheme.Opa && MapTheme.Match("salvage") == MapTheme.Belter && MapTheme.Match("classic") == MapTheme.Classic && MapTheme.Match("purple") == null, "themes: faction words pick a theme");
        Check(MapTheme.Unn.Style == ThemeStyle.Naval && MapTheme.Belter.Style == ThemeStyle.Belter && MapTheme.Tachi.Hud && !MapTheme.Unn.Hud, "themes: each has its own style");
        var dir = Path.Combine(Path.GetTempPath(), "sdx2map-theme-test.ini");
        var st = new MapSettings { Theme = "Tachi" }; st.Save(dir);
        Check(MapSettings.Load(dir).Theme == "Tachi", "themes: saved and loaded");
        // picture-in-picture
        var pst = new MapSettings { Pip = true, PipCorner = "BL", PipSize = 1.4f, PipThirdPerson = true }; pst.Save(dir);
        var pl = MapSettings.Load(dir);
        Check(pl.Pip && pl.PipCorner == "BL" && Math.Abs(pl.PipSize - 1.4f) < 1e-4 && pl.PipThirdPerson && !new MapSettings().PipThirdPerson, "pip: saved and loaded");
        Check(pl.PipX < 0 && pl.PipY < 0, "pip: in its corner unless it was dragged somewhere");
        pst.PipX = 0.3f; pst.PipY = 0.4f; pst.Save(dir); pl = MapSettings.Load(dir);
        Check(Math.Abs(pl.PipX - 0.3f) < 1e-4 && Math.Abs(pl.PipY - 0.4f) < 1e-4, "pip: the place it was dragged to is saved and loaded");
        pst.PipX = -1; pst.PipY = -1; pst.Save(dir);
        Check(MapScene.GridStepFor(MapScene.ShipViewDistance) == 2e6, "no route: the view round your ship has a 2000 km grid");
        foreach (var g in MapSettings.GridChoicesKm)
        {
            MapScene.DefaultGridKm = g;
            Check(Math.Abs(MapScene.GridStepFor(MapScene.ShipViewDistance) - g * 1e3) < 1e-3 * g, "default zoom: " + g + " km shows a " + g + " km grid");
        }
        MapScene.DefaultGridKm = MapSettings.DefaultGridDefault;
        Check(MapSettings.NearestGrid(1800) == 2000 && MapSettings.NearestGrid(70) == 50 && MapSettings.NearestGrid(-3) == 2000 && MapSettings.NearestGrid(1e9) == 20000, "default zoom: odd values snap to a choice");
        new MapSettings { DefaultGridKm = 500 }.Save(dir);
        Check(MapSettings.Load(dir).DefaultGridKm == 500, "default zoom: saved and loaded");
        // key bindings
        var kc = KeyCombo.Parse("shift+ctrl+m");
        Check(kc.Ctrl && kc.Shift && !kc.Alt && kc.Key == "m" && kc.ToString() == "Ctrl+Shift+m", "keys: parse any order and case");
        Check(KeyCombo.Parse("Ctrl+Alt+OemQuestion").Display == "Ctrl+Alt+/" && KeyCombo.Parse("Ctrl+Alt+/").Key == "OemQuestion", "keys: / shown and read back");
        Check(KeyCombo.Parse("Alt+5").Key == "D5" && KeyCombo.Parse("Alt+D5").Display == "Alt+5", "keys: digits");
        Check(KeyCombo.Parse("ExtraButton1").Display == "Mouse 4" && KeyCombo.Parse("mouse5").Key == "ExtraButton2" && KeyCombo.Parse("Shift+Mouse 4").ToString() == "Shift+ExtraButton1", "keys: side mouse buttons");
        Check(KeyCombo.Parse("None").IsNone && KeyCombo.Parse("Ctrl+").IsNone && KeyCombo.Parse("").ToString() == "None" && KeyCombo.Parse("None").Display == "unbound", "keys: unbound");
        Check(KeyCombo.Parse("Shift+M").Equals(KeyCombo.Parse("shift+m")) && !KeyCombo.Parse("Shift+M").Equals(KeyCombo.Parse("Ctrl+Shift+M")), "keys: equality is exact on modifiers");
        var kd = new MapSettings();
        Check(kd.KeyMap == "Shift+M" && kd.KeyPin == "Alt+M", "keys: defaults leave M alone to the game");
        var ks = new MapSettings { KeyMap = "F8", KeySecondScreen = "None" }; ks.Save(dir);
        var kl = MapSettings.Load(dir);
        Check(!kd.OnlyInCockpit, "only-in-cockpit: off by default");
        new MapSettings { OnlyInCockpit = true }.Save(dir);
        Check(MapSettings.Load(dir).OnlyInCockpit, "only-in-cockpit: saved and loaded");
        ks.Save(dir); kl = MapSettings.Load(dir);
        Check(kl.KeyMap == "F8" && kl.KeySecondScreen == "None" && kl.KeyPin == "Alt+M", "keys: saved and loaded");
        File.WriteAllText(dir, "PreviewKey=N" + Environment.NewLine);
        var ko = MapSettings.Load(dir);
        Check(ko.KeyMap == "Shift+N" && ko.KeyPin == "Alt+N", "keys: an old PreviewKey carries over");
        Check(SideLayout.Corner("top left") == "TL" && SideLayout.Corner("br") == "BR" && SideLayout.Corner("Bottom-Left") == "BL" && SideLayout.Corner("middle") == null, "pip: corner names");
        Check(SideLayout.NextCorner("TR") == "BR" && SideLayout.NextCorner("BR") == "BL" && SideLayout.NextCorner("BL") == "TL" && SideLayout.NextCorner("TL") == "TR" && SideLayout.NextCorner(null) == "TR", "pip: Q cycles the corners");
        {
            // a background inside a cut-corner frame: nothing in the cut corners, all of the middle filled
            var rec = new RecordCanvas();
            var fb = new Box(100, 50, 400, 200);
            PanelStyle.FillInside(rec, fb, fb, 14, 34, new MapColor(0, 0, 0, 200));
            bool inside = true; double area = 0;
            foreach (var r in rec.Rects)
            {
                area += r.W * r.H;
                foreach (var (px2, py2) in new[] { (r.X, r.Y), (r.X + r.W, r.Y), (r.X, r.Y + r.H), (r.X + r.W, r.Y + r.H) })
                {
                    float dl = px2 - fb.X, dr = fb.Right - px2, dt = py2 - fb.Y, db = fb.Bottom - py2;
                    if (dl + dt < 14 - 0.01f || dr + dt < 34 - 0.01f || dr + db < 14 - 0.01f || dl + db < 14 - 0.01f) inside = false;
                }
            }
            double want = 400.0 * 200 - 3 * 14 * 14 / 2.0 - 34 * 34 / 2.0;
            Check(inside && Math.Abs(area - want) / want < 0.02 && rec.Rects.Count < 80, "panels: a background stays inside its cut-corner frame");
            rec.Rects.Clear();
            PanelStyle.FillInside(rec, new Box(100, 50, 400, 20), fb, 14, 34, new MapColor(0, 0, 0, 200));
            bool clipped = true; foreach (var r in rec.Rects) if (r.Y < 50 || r.Y + r.H > 70.01f || r.X + r.W > fb.Right - (34 - (r.Y - 50)) + 0.01f) clipped = false;
            Check(clipped && rec.Rects.Count > 0, "panels: a title bar in the frame's top keeps inside its cut corners");
        }
        // the destination view: within the set range (30 km at most) of an active route's destination, a camera block's lens, its own corner
        Check(DestView.Shown(true, true, 9e3) && DestView.Shown(true, true, 30e3), "destination view: shown within 30 km");
        Check(!DestView.Shown(true, true, 30.1e3) && !DestView.Shown(false, true, 5e3) && !DestView.Shown(true, false, 5e3) && !DestView.Shown(true, true, double.NaN), "destination view: hidden past 30 km, switched off, with no route or no distance");
        Check(DestView.Shown(true, true, 2.9e3, 3e3) && !DestView.Shown(true, true, 3.1e3, 3e3) && !DestView.Shown(true, true, 30.5e3, 50e3), "destination view: the range setting, never past 30 km");
        Check(DestView.Nearness(20e3, 4e3, 3e3) == 4e3 && DestView.Nearness(12e3, double.NaN, 3e3) == 9e3 && DestView.Nearness(1e3, 2e3) == 1e3 && DestView.Nearness(1e3, 5e3, 3e3) == 0, "destination view: a world's surface or the route's stop (outside its well), whichever is nearer");
        Check(DestView.ClampRangeKm(0.2) == 1 && DestView.ClampRangeKm(45) == 30 && DestView.ClampRangeKm(4.5) == 4.5 && DestView.ClampRangeKm(double.NaN) == 30, "destination view: range kept to 1-30 km");
        {
            var ms = new MapSettings { DestViewRangeKm = 4, DestViewReplacesMap = true };
            string ini = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sdx2map_destview_test.ini");
            ms.Save(ini); var back = MapSettings.Load(ini); System.IO.File.Delete(ini);
            Check(back.DestViewRangeKm == 4 && back.DestViewReplacesMap && !new MapSettings().DestViewReplacesMap && new MapSettings().DestViewRangeKm == 10, "destination view: range and map-place settings saved and loaded (off and 10 km by default)");
        }
        Check(Math.Abs(DestView.FitFov(100, 10e3) - DestView.MinFov) < 1e-9, "destination view: a small station 10 km off zooms no further than a camera block (0.1 rad)");
        { double f = DestView.FitFov(500, 3e3); Check(f > DestView.MinFov && f < DestView.MaxFov && Math.Abs(Math.Tan(f / 2) * 3e3 - 500 * DestView.Margin) < 1, "destination view: a big station near frames it with room"); }
        Check(DestView.FitFov(2e3, 1e3) == DestView.MaxFov && DestView.FitFov(0, 5e3) == DestView.PointFov && DestView.FitFov(100, 0) == DestView.PointFov, "destination view: right on it = widest lens; nothing to frame = the default lens");
        {
            var dv = DestView.Window(1920, 1080, 1, "TL", "TR", true);
            Check(dv.X < 960 && dv.Y >= 0 && dv.Right <= 1920 && dv.Bottom <= 1080 && Math.Abs(dv.W / dv.H - 16f / 9f) < 0.01f, "destination view: 16:9 in its corner, on screen");
            var moved = DestView.Window(1920, 1080, 1, "TR", "TR", true);
            Check(moved.X < 960 && Math.Abs(moved.Y - dv.Y) < 0.5f, "destination view: the pinned map's corner taken = the other side");
            var kept = DestView.Window(1920, 1080, 1, "TR", "TR", false);
            Check(kept.Right > 960, "destination view: the map not pinned = its own corner");
            {
                var pip = new[] { new Box(20, 100, 576, 324) }; // another plugin's picture, top left
                var aside = DestView.Window(1920, 1080, 1, "TL", "TR", false, pip);
                Check(aside.X > 960 && Math.Abs(aside.Y - dv.Y) < 0.5f && SideLayout.Covered(aside, pip) == 0, "destination view: another panel in its corner = the other side");
                var down = DestView.Window(1920, 1080, 1, "TL", "TR", true, pip);
                Check(down.X < 960 && down.Y > 540, "destination view: its corner taken and the pinned map beside it = the row below");
                Check(DestView.Window(1920, 1080, 1, "BR", "TR", false, pip).Equals(DestView.Window(1920, 1080, 1, "BR", "TR", false)), "destination view: a panel elsewhere leaves it in its corner");
                var all = new[] { new Box(0, 0, 1920, 400), new Box(0, 400, 960, 680), new Box(960, 400, 960, 300) };
                var least = DestView.Window(1920, 1080, 1, "TL", "TR", false, all);
                Check(least.X > 960 && least.Y > 540, "destination view: three corners taken = the free one");
                // every corner has a panel in it, the middle of the top edge is free
                var corners = new[] { new Box(0, 0, 600, 400), new Box(1320, 0, 600, 400), new Box(0, 600, 600, 480), new Box(1500, 600, 420, 480) };
                var between = DestView.Window(1920, 1080, 1, "TL", "TR", false, corners);
                Check(SideLayout.Covered(between, corners) == 0 && between.X > 600 && between.Y < 300 && between.Right <= 1920 && between.Bottom <= 1080,
                    "destination view: a panel in every corner = the free spot nearest its own");
                var hud = new[] { new Box(1400, 850, 520, 230) }; // the game's ship status, bottom right
                var offHud = DestView.Window(1920, 1080, 1, "TL", "TR", false, new[] { pip[0], new Box(1320, 0, 600, 400), new Box(0, 600, 600, 480) }, hud);
                Check(SideLayout.Covered(offHud, hud) == 0 && SideLayout.Covered(offHud, pip) == 0, "destination view: moved aside, it keeps off the game's HUD too");
                Check(DestView.Window(1920, 1080, 1, "BR", "TR", false, pip, hud).Equals(DestView.Window(1920, 1080, 1, "BR", "TR", false)), "destination view: left in its corner, the game's HUD doesn't move it");
                {
                    // as tested at 1456 x 819: a picture top left, the map window under it, panels top right and in both bottom corners
                    var up = new[] { new Box(10, 5, 443, 247), new Box(205, 258, 278, 354), new Box(1143, 115, 245, 183), new Box(940, 497, 240, 318), new Box(10, 617, 300, 190) };
                    var aim = new[] { DestView.Aim(1456, 819) };
                    var spot = DestView.Window(1456, 819, 1, "TL", "TR", false, up, aim);
                    Check(SideLayout.Covered(spot, up) == 0 && SideLayout.Covered(spot, aim) == 0 && !spot.Contains(728, 187) && !spot.Contains(728, 409),
                        "destination view: moved aside, it stays off the middle of the view (the crosshair)");
                }
                {
                    // the same four panels (as shares of the screen) at other screen shapes and sizes, and window sizes
                    bool onScreen = true, noWorse = true, clearWhenRoom = true, windowOn = true, windowNoWorse = true, windowSize = true;
                    foreach (var size in new[] { (1280f, 720f), (1280f, 1024f), (1366f, 768f), (1456f, 819f), (1920f, 1080f), (1920f, 1200f), (2560f, 1080f), (2560f, 1440f), (3440f, 1440f), (3840f, 2160f) })
                    {
                        float sw = size.Item1, sh = size.Item2;
                        var four = new[] { new Box(0.007f * sw, 0.006f * sh, 0.304f * sw, 0.302f * sh), new Box(0.785f * sw, 0.14f * sh, 0.168f * sw, 0.223f * sh),
                                           new Box(0.646f * sw, 0.607f * sh, 0.165f * sw, 0.388f * sh), new Box(0.007f * sw, 0.753f * sh, 0.206f * sw, 0.232f * sh) };
                        var mid = new[] { DestView.Aim(sw, sh) };
                        foreach (float sc in new[] { 0.5f, 1f, 1.5f, 2f })
                            foreach (string cn in new[] { "TL", "TR", "BL", "BR" })
                            {
                                var plain = DestView.Window(sw, sh, sc, cn, "TR", false);
                                var d = DestView.Window(sw, sh, sc, cn, "TR", false, four, mid);
                                if (d.X < 0 || d.Y < 0 || d.Right > sw || d.Bottom > sh || Math.Abs(d.W - plain.W) > 0.5f) onScreen = false;
                                if (SideLayout.Covered(d, four) > SideLayout.Covered(plain, four) + 0.5f) noWorse = false;
                                if (sc <= 1f && SideLayout.Covered(d, four) > 0) clearWhenRoom = false;
                            }
                        foreach (float sc in new[] { 0.5f, 1f, 1.5f })
                            foreach (bool lf in new[] { false, true })
                            {
                                var plain = SideLayout.Box(sw, sh, sc, lf, 40);
                                var wb = SideLayout.Box(sw, sh, sc, lf, 40, four);
                                if (wb.X < 0 || wb.Y < 0 || wb.Right > sw || wb.Bottom > sh) windowOn = false;
                                if (SideLayout.Covered(wb, four) > SideLayout.Covered(plain, four) + 0.5f) windowNoWorse = false;
                                if (wb.W > plain.W + 0.5f && wb.W > SideLayout.Box(sw, sh, sc, !lf, 40).W + 0.5f) windowSize = false;
                            }
                    }
                    Check(onScreen, "destination view: at ten screen sizes and four window sizes it stays on screen and keeps its size");
                    Check(noWorse, "destination view: at every size, moving never leaves more of it covered than staying");
                    Check(clearWhenRoom, "destination view: at every screen size, up to its normal size it finds a spot clear of four panels");
                    Check(windowOn && windowSize, "map window: at ten screen sizes it stays on screen and never grows");
                    Check(windowNoWorse, "map window: at every size, moving never leaves more of it covered than staying");
                }
                // 1456 x 819 as tested: a panel top right over the window, a picture top left
                var w0 = SideLayout.Box(1456, 819, 1, false, 0);
                var both = new[] { new Box(1143, 115, 245, 183), new Box(10, 5, 443, 247) };
                var fitted = SideLayout.Box(1456, 819, 1, false, 0, both);
                Check(SideLayout.Covered(w0, both) > 0 && SideLayout.Covered(fitted, both) == 0 && fitted.X > 728 && fitted.Bottom <= 819 && fitted.W >= w0.W * SideLayout.MinFit - 0.5f,
                    "map window: panels on both sides = it slides or shrinks to a clear spot on its own side");
                var wall = new[] { new Box(1040, 0, 416, 819), new Box(0, 0, 440, 400) };
                var crossed = SideLayout.Box(1456, 819, 1, false, 0, wall);
                Check(crossed.Right < 728 && SideLayout.Covered(crossed, wall) == 0, "map window: its side walled off = a clear spot on the other side");
                var right = SideLayout.Box(1920, 1080, 1, false, 0);
                var panel = new[] { new Box(right.X + 40, right.Y + 40, 300, 300) };
                var flipped = SideLayout.Box(1920, 1080, 1, false, 0, panel);
                Check(flipped.Right < 960 && flipped.Equals(SideLayout.Box(1920, 1080, 1, true, 0)), "map window: a panel on its side of the list = the other side");
                Check(SideLayout.Box(1920, 1080, 1, false, 0, new Box[0]).Equals(right) && SideLayout.Box(1920, 1080, 1, false, 0, new[] { new Box(0, 0, 1920, 1080) }).Equals(right),
                    "map window: nothing in the way, or both sides covered alike = its own side");
            }
            var dvBig = DestView.Window(1920, 1080, 2, "BL", "TR", true); var dvSmall = DestView.Window(1920, 1080, 0.5f, "BL", "TR", true);
            Check(dvBig.W > dvSmall.W && dvBig.Bottom <= 1080 && dvBig.W <= 1920 * 0.45f + 0.5f, "destination view: size factor, still on screen");
            foreach (var fr in new[] { dv, dvBig, dvSmall })
            {
                float fu = DestView.Unit(fr), cs = 14 * fu, cb = 34 * fu;
                var pc = DestView.Picture(fr, fu, cs, cb); var sq = DestView.Picture(fr, fu, 0, 0);
                bool inside = (fr.Right - pc.Right) + (pc.Y - fr.Y) >= cb - 0.01f && (pc.X - fr.X) + (pc.Y - fr.Y) >= cs && 2 * (fr.Bottom - pc.Bottom) >= cs
                    && pc.Y - fr.Y >= DestView.TitleH(fu) - 0.01f && pc.W > fr.W * 0.8f && pc.H > fr.H * 0.6f;
                Check(inside && sq.W >= pc.W && sq.X > fr.X, "destination view: the picture sits under the title, its corners inside the frame's cut corners");
            }
        }
        var tr = SideLayout.Pip(1920, 1080, 1, "TR"); var bl = SideLayout.Pip(1920, 1080, 1, "BL"); var big = SideLayout.Pip(1920, 1080, 2, "TR");
        Check(tr.Right <= 1920 && tr.X > 960 && tr.Y > 0 && bl.X < 100 && bl.Bottom < 1080 && bl.Y > tr.Y && big.W > tr.W && big.Bottom <= 1080, "pip: corners on screen, size grows");
        var put = SideLayout.Pip(1920, 1080, 1, "TR", 0.25f, 0.5f); var off = SideLayout.Pip(1920, 1080, 1, "TR", 0.99f, 0.99f);
        Check(Math.Abs(put.X - 480) < 0.5f && Math.Abs(put.Y - 540) < 0.5f && put.W == tr.W && put.H == tr.H && off.Right <= 1920.01f && off.Bottom <= 1080.01f
            && SideLayout.Pip(1920, 1080, 1, "TR", -1, 0.5f).Equals(tr), "pip: goes where it is dragged, kept on the display; not dragged = its corner");
        var free = SideLayout.Placed(tr, 1920, 1080, 0.1f, 0.2f); var edge = SideLayout.Placed(tr, 1920, 1080, 1f, 1f);
        Check(Math.Abs(free.X - 192) < 0.5f && Math.Abs(free.Y - 216) < 0.5f && free.W == tr.W && free.H == tr.H && Math.Abs(edge.Right - 1920) < 0.5f && Math.Abs(edge.Bottom - 1080) < 0.5f,
            "map window: goes where it is dragged at its own size, kept on the display");
        Check(Math.Abs(SideLayout.PipScale(1080, big.W) - 2) < 1e-3 && Math.Abs(SideLayout.PipScale(1080, tr.W) - 1) < 1e-3 && SideLayout.PipScale(1080, 5) == 0.5f && SideLayout.PipScale(1080, 5000) == 2f,
            "pip: resized by its width, within its size limits");
        {
            var w1 = SideLayout.Box(1920, 1080, 1, false, 0); var w07 = SideLayout.Box(1920, 1080, 0.7f, true, 0);
            Check(Math.Abs(SideLayout.WindowScale(1920, 1080, false, w1.W) - 1) < 1e-3 && Math.Abs(SideLayout.WindowScale(1920, 1080, true, w07.W) - 0.7f) < 1e-3
                && SideLayout.WindowScale(1920, 1080, false, 1) == 0.5f && SideLayout.WindowScale(1920, 1080, false, 9000) == 1.5f, "map window: resized by its width, within its size limits");
            // the strip under the map is taller the narrower the window: the place found must not depend on the strip of
            // the window as it was last drawn (it hopped between two places every frame)
            Func<float, float, float> strip = (w, h) => w < 500 ? 160 : 60;
            var panel = new[] { new Box(1300, 700, 620, 380), new Box(0, 700, 620, 380) };
            var a = SideLayout.Box(1920, 1080, 1, false, strip, panel);
            bool steady = true; var last = a;
            for (int i = 0; i < 6; i++) { var b = SideLayout.Box(1920, 1080, 1, false, strip, panel); if (!b.Equals(last)) steady = false; last = b; }
            Check(steady && SideLayout.Covered(a, panel) <= 0 && a.H <= 1080, "map window: its place between panels is the same every frame, whatever its key bar's height");
            Check(SideLayout.Box(1920, 1080, 1, false, (w, h) => 40f, null).Equals(SideLayout.Box(1920, 1080, 1, false, 40)), "map window: a strip asked per width is the plain strip when it doesn't change");
        }
        MapTheme.Current = MapTheme.Tachi;
        Check(MapScene.BurnCol.R == MapTheme.Tachi.Burn.R, "themes: the scene reads the current theme");
        MapTheme.Current = MapTheme.Classic;
    }

    private static void WaypointClicks()
    {
        // the ray is the inverse of Project
        var cam = new OrbitCamera { Target = new V3(1e6, 2e5, -3e6), Distance = 5e5, Pitch = 0.6, Yaw = 0.4 };
        cam.Setup(0, 0, 1000, 600);
        var w = new V3(1.05e6, 2.2e5, -2.97e6);
        cam.Project(w, out var sx, out var sy, out var depth);
        var back = cam.Eye + cam.Ray(sx, sy) * (depth / cam.Ray(sx, sy).Dot(cam.Forward));
        Check(V3.Distance(back, w) < 1, "waypoint: screen ray goes back through the projected point");
        Check(RouteClick.PlaneHit(cam.Eye, cam.Ray(500, 300), cam.Target.Y, out var hit) && V3.Distance(hit, cam.Target) < 1, "waypoint: centre ray meets the target's plane at the target");

        // a click on the route's line lands on it; off it, level with the nearest route point
        var a = new V3(0.9e6, 2e5, -3e6); var b = new V3(1.1e6, 2e5, -3e6);
        var mid = new V3(1.0e6, 2e5, -3e6);
        cam.Project(mid, out var mx, out var my, out _);
        Check(RouteClick.Place(cam, new[] { a, b }, mx + 3, my, 12, out var on, out var onRoute) && onRoute && Math.Abs(on.Y - 2e5) < 1 && Math.Abs(on.Z + 3e6) < 1, "waypoint: click near the line is on it");
        Check(RouteClick.Place(cam, new[] { a, b }, mx, my + 120, 12, out var off, out var onRoute2) && !onRoute2 && Math.Abs(off.Y - 2e5) < 1, "waypoint: click off the line is level with the route");

        // height drag: the mouse above / below the base point on screen lifts / lowers it along the vertical
        var hbase = new V3(1.0e6, 2e5, -3e6);
        var up = new V3(1.0e6, 2.5e5, -3e6); cam.Project(up, out var ux, out var uy, out _);
        Check(RouteClick.HeightOnVertical(cam.Eye, cam.Ray(ux, uy), hbase, out var hup) && Math.Abs(hup.Y - 2.5e5) < 10 && Math.Abs(hup.X - 1e6) < 1e-3 && Math.Abs(hup.Z + 3e6) < 1e-3, "waypoint height: drag up lands 50 km above, same X/Z");
        var down = new V3(1.0e6, 1.2e5, -3e6); cam.Project(down, out var ddx, out var ddy, out _);
        Check(RouteClick.HeightOnVertical(cam.Eye, cam.Ray(ddx, ddy), hbase, out var hdn) && Math.Abs(hdn.Y - 1.2e5) < 10, "waypoint height: drag down lands 80 km below");
        Check(RouteClick.HeightOnVertical(cam.Eye, cam.Ray(ux, uy - 5000), hbase, out var hcap, 1e5) && Math.Abs(hcap.Y - (2e5 + 1e5)) < 1e-3, "waypoint height: capped at the limit");
        Check(!RouteClick.HeightOnVertical(new V3(0, 1e6, 0), new V3(0, -1, 0), new V3(10, 0, 0), out var hflat) && hflat.Y == 0, "waypoint height: straight-down view can't tell height");
        cam.Project(hbase, out var bsx, out var bsy, out _);
        Check(RouteClick.HeightOnVertical(cam.Eye, cam.Ray(bsx, bsy), hbase, out var hsame) && Math.Abs(hsame.Y - 2e5) < 1, "waypoint height: no drag, no change");

        // slot that adds the least distance
        var chain = new List<V3> { new V3(0, 0, 0), new V3(100e3, 0, 0), new V3(200e3, 0, 0) };
        Check(RouteClick.InsertIndex(chain, new V3(50e3, 1e3, 0)) == 0, "waypoint: goes into the first leg");
        Check(RouteClick.InsertIndex(chain, new V3(150e3, -1e3, 0)) == 1, "waypoint: goes into the second leg");


        // the stops handed to the Route Planner: the pilot's waypoints in order, then the destination
        var ship = new V3(5e6, 0, 0);
        var stops = new List<V3>(); var names = new List<string>();
        Check(RouteEdit.Insert(ship, stops, names, ship + new V3(1e5, 0, 0), "x", 9) == -1, "route stops: no waypoint before there is a destination");
        RouteEdit.SetDestination(stops, names, ship + new V3(300e3, 0, 0), "Dest");
        Check(stops.Count == 1 && names[0] == "Dest", "route stops: the first pick is the destination");
        Check(RouteEdit.Insert(ship, stops, names, ship + new V3(200e3, 0, 0), RouteEdit.NextName(names), 9) == 0
            && RouteEdit.Insert(ship, stops, names, ship + new V3(100e3, 0, 0), RouteEdit.NextName(names), 9) == 0, "route stops: two waypoints added");
        Check(stops.Count == 3 && names[0] == "Waypoint 2" && names[1] == "Waypoint 1" && names[2] == "Dest", "route stops: the nearer waypoint is flown first, the destination stays last");
        Check(RouteEdit.Find(stops, ship + new V3(100e3, 3, 0)) == 0 && RouteEdit.Find(stops, ship + new V3(100e3, 50, 0)) == -1, "route stops: a point is a stop only within a few metres");
        RouteEdit.SetDestination(stops, names, ship + new V3(0, 0, 400e3), "Other");
        Check(stops.Count == 3 && names[2] == "Other" && names[0] == "Waypoint 2", "route stops: a new destination keeps the waypoints");
        RouteEdit.SetDestination(stops, names, stops[1], "Waypoint 1");
        Check(stops.Count == 2 && names[0] == "Waypoint 2" && names[1] == "Waypoint 1", "route stops: a waypoint made the destination is not flown twice");
        Check(RouteEdit.Remove(stops, names, 0) && stops.Count == 1 && !RouteEdit.Remove(stops, names, 4), "route stops: a waypoint removed");
        Check(RouteEdit.NextName(new List<string> { "Waypoint 1", "Waypoint 3" }) == "Waypoint 2", "route stops: the lowest free name");
        Check(SystemData.IsStationGps("Belt.Tycho.STN", out var t1) && t1 == "Tycho Station" && SystemData.IsStationGps("Ceres.Ceres Station.STN", out var t2) && t2 == "Ceres Station" && SystemData.IsStationGps("Earth.Lovell City.STN", out var t3) && t3 == "Lovell City" && SystemData.IsStationGps("Mars.Mariner Valley.STN", out var t4) && t4 == "Mariner Valley" && SystemData.IsStationGps("Mars.Tharsis.STN", out var t5) && t5 == "Tharsis Station", "stations: names that already say what they are get no extra \"Station\"");
        Check(RouteEdit.IsFree("Waypoint 4") && !RouteEdit.IsFree("Waypoint Station") && !RouteEdit.IsFree("Belt.Tycho.STN") && !RouteEdit.IsFree(null), "route stops: only a point placed in space may be dragged");
        var full = new List<V3>(); var fullNames = new List<string>();
        for (int i = 0; i < 9; i++) { full.Add(ship + new V3((i + 1) * 1e5, 0, 0)); fullNames.Add("S" + i); }
        Check(RouteEdit.Insert(ship, full, fullNames, ship + new V3(5e4, 0, 0), "x", 9) == -1 && full.Count == 9, "route stops: a full route takes no more");
    }

    private static void ShipLabelSteady()
    {
        Check(MapSnapshot.ShortShipName("Rocinante", "OPA", "Corvette") == "Rocinante"
              && MapSnapshot.ShortShipName("SDX2- Comet Shuttle_testing", "OPA", "Hauler") == "OPA Hauler"
              && MapSnapshot.ShortShipName("SDX2- Comet Shuttle_testing", "", "Hauler") == "Hauler"
              && MapSnapshot.ShortShipName("SDX2- Comet Shuttle_testing", "OPA", MapSnapshot.Skiff) == "OPA Skiff"
              && MapSnapshot.ShortShipName("SDX2- Comet Shuttle_testing", "OPA", "") == "SDX2- Comet Shutt..."
              && MapSnapshot.ShortShipName("SDX2- Comet Shuttle_testing", "", "").Length <= MapSnapshot.MaxShipName,
              "ship label: names up to 20 characters as they are; longer: faction tag + core class, or cut short when there's no class (not a ship)");
        Check(MapSnapshot.CoreClass("sdx_shipcoreHauler") == "Hauler" && MapSnapshot.CoreClass("sdx_shipcoreStationAdmin") == "Station Admin"
              && MapSnapshot.CoreClass("sdx_shipcoreNoCore") == "Skiff" && MapSnapshot.CoreClass("LargeBlockGyro") == "" && MapSnapshot.CoreClass(null) == "",
              "ship class: from the SDX2 core block's subtype (NoCore: Skiff; not a core block: none)");
        var snap = new MapSnapshot { HasShip = true, ShipName = "SDX2- Comet Shuttle_testing", FactionTag = "OPA", ShipClass = "Hauler", ShipPos = new V3(-1.2e6, 0, 9e6) };
        var scene = new MapScene { Snap = snap, Compact = true, Mini = true, Help = "" };
        scene.Cam.Setup(0, 0, 300, 260);
        scene.Cam.Target = scene.Cam.GoalTarget = snap.ShipPos; scene.Cam.Distance = scene.Cam.GoalDistance = 2e6;
        scene.MouseX = float.NaN;
        var spots = new List<(float X, float Y)>();
        double[] speeds = { 44690, 44740, 45110, 41111, 48888, 45110, 39999 };
        foreach (var sp in speeds)
        {
            snap.ShipVel = new V3(0, 0, -sp);
            var c = new PropCanvas();
            scene.Draw(c, new Box(0, 0, 300, 260));
            var t = c.Texts.Find(x => x.Text.StartsWith("OPA Hauler"));
            spots.Add(t.Text == null ? (float.NaN, float.NaN) : (t.X, t.Y));
        }
        Check(spots.TrueForAll(q => !float.IsNaN(q.X)) && spots.TrueForAll(q => Math.Abs(q.X - spots[0].X) < 0.01f && Math.Abs(q.Y - spots[0].Y) < 0.01f),
              "pinned map: the ship's name is drawn every frame in the same spot as the speed changes (" + string.Join(" ", spots.ConvertAll(q => q.X.ToString("0.0"))) + ")");
    }

    private static void TurnWithShip()
    {
        // the ship's travel ends up straight up the screen, whatever the tilt and wherever the view was turned
        var ship = new V3(2e6, 1e5, -4e6);
        foreach (var vel in new[] { new V3(3000, 200, 0), new V3(-500, 0, -2500), new V3(0, -40, 900), new V3(-700, 0, 700) })
        {
            var cam = new OrbitCamera { Target = ship, Distance = 2e5, Pitch = 0.5, Yaw = 2.7 };
            new HeadingFollow().Update(cam, vel, new V3(1, 0, 0), 0);
            cam.Setup(0, 0, 1000, 600);
            cam.Project(ship, out var sx, out var sy, out _);
            cam.Project(ship + new V3(vel.X, 0, vel.Z).Normalized * 5e4, out var ax, out var ay, out _);
            Check(Math.Abs(ax - sx) < 0.5 && ay < sy - 10 && Near(cam.Pitch, 0.5, 1e-12), "turn with ship: travel " + vel + " points up the screen, tilt kept");
        }
        // nearly stopped: the way the ship faces
        var c2 = new OrbitCamera { Target = ship, Distance = 2e5, Pitch = 0.5 };
        new HeadingFollow().Update(c2, new V3(1, 3, 0), new V3(0, 0, -1), 0);
        Check(Near(c2.Yaw, HeadingFollow.YawFor(new V3(0, 0, -1)), 1e-9), "turn with ship: slow, so the ship's facing is used");
        Check(!HeadingFollow.HeadingOf(new V3(0, 400, 0), new V3(0, 1, 0), out _), "turn with ship: straight up or down: no turn");
        // smooth, the short way round, and a drag is kept on top
        var hf = new HeadingFollow();
        var c3 = new OrbitCamera { Yaw = HeadingFollow.YawFor(new V3(1, 0, 0)) - 0.2 };
        hf.Update(c3, new V3(1000, 0, 0), V3.Zero, 0.1);
        double moved = Math.IEEERemainder(c3.Yaw - (HeadingFollow.YawFor(new V3(1, 0, 0)) - 0.2), Math.PI * 2);
        Check(moved > 0.02 && moved < 0.2, "turn with ship: catches up smoothly, the short way");
        hf.Turned(0.5);
        hf.Update(c3, new V3(1000, 0, 0), V3.Zero, 0);
        Check(Near(Math.IEEERemainder(c3.Yaw - HeadingFollow.YawFor(new V3(1, 0, 0)), Math.PI * 2), 0.5, 1e-9), "turn with ship: your own turn stays on top");
    }

    /// <summary>The second screen's touch gestures, in the map's mouse terms.</summary>
    private static void Touch()
    {
        var g = new TouchGestures();
        g.Down(1, 100, 100, 0);
        var f = g.Step(0.01);
        Check(f.X == 100 && !f.Left && !f.NewLeft, "touch: the first frame only says where the finger is");
        f = g.Step(0.04);
        Check(f.Left && f.NewLeft && !f.Shift, "touch: then it presses");
        g.Up(1, 102, 101);
        f = g.Step(0.07);
        Check(f.LeftReleased && !f.Shift && !f.Left, "touch: a tap lets go as a plain click (focus)");
        Check(!g.Touching, "touch: idle after the tap");

        g.Down(2, 50, 50, 1); g.Up(2, 50, 50);
        var a = g.Step(1.01); var b = g.Step(1.04); var c = g.Step(1.07);
        Check(!a.NewLeft && b.NewLeft && c.LeftReleased, "touch: a tap within one frame still presses, then lets go");

        g.Down(3, 200, 200, 2); g.Step(2.01); g.Step(2.04);
        f = g.Step(2.7);
        Check(f.HoldStarted && f.Left, "touch: held still, it says so");
        g.Up(3, 201, 200);
        f = g.Step(2.75);
        Check(f.LeftReleased && f.Shift, "touch: let go after a hold: Shift+click (set destination)");

        g.Down(4, 200, 200, 3); g.Step(3.01); g.Step(3.04);
        g.Move(4, 260, 200); f = g.Step(3.07);
        Check(f.Left && f.X == 260, "touch: a drag holds the press");
        g.Up(4, 260, 200); f = g.Step(3.8);
        Check(f.LeftReleased && !f.Shift, "touch: a drag never sets the destination");

        g.Mode = TapMode.Destination;
        g.Down(5, 10, 10, 4); g.Step(4.01); g.Step(4.04); g.Up(5, 10, 10); f = g.Step(4.07);
        Check(f.LeftReleased && f.Shift, "touch: TAP DESTINATION makes a tap a Shift+click");

        g.Mode = TapMode.Waypoint;
        g.Down(6, 10, 10, 5); g.Step(5.01); f = g.Step(5.04);
        Check(f.NewRight && f.Right && f.Shift && !f.Left, "touch: TAP WAYPOINTS presses Shift+right");
        g.Up(6, 10, 10); f = g.Step(5.07);
        Check(f.RightReleased && !f.Right, "touch: and lets go of it");
        g.Mode = TapMode.Focus;

        g.Down(7, 100, 300, 6); g.Step(6.01); g.Step(6.04);
        g.Down(8, 300, 300, 6.05); f = g.Step(6.07);
        Check(f.Cancel && g.Pinching && !f.LeftReleased, "touch: a second finger drops the press without a click");
        g.Move(7, 0, 300); g.Move(8, 400, 300); f = g.Step(6.1);
        Check(Near(f.Spread, 2, 1e-6) && Near(f.PanX, 0, 1e-6) && Near(f.Twist, 0, 1e-6), "touch: spreading two fingers zooms by their spread " + f.Spread);
        g.Move(7, 50, 350); g.Move(8, 450, 350); f = g.Step(6.13);
        Check(Near(f.PanX, 50, 1e-4) && Near(f.PanY, 50, 1e-4) && Near(f.Spread, 1, 1e-6), "touch: moving both pans by their middle");
        g.Move(8, 50, 750); f = g.Step(6.16);
        Check(Near(f.Twist, Math.PI / 2, 1e-6), "touch: turning one round the other twists " + f.Twist);
        g.Up(8, 50, 750); f = g.Step(6.2);
        Check(!g.Pinching && !f.NewLeft && !f.Left, "touch: one finger left after a pinch does nothing");
        g.Move(7, 90, 350); f = g.Step(6.23);
        Check(!f.Left && float.IsNaN(f.X), "touch: still nothing until every finger is up");
        g.Up(7, 90, 350); g.Step(6.26);
        g.Down(9, 5, 5, 7); g.Step(7.01); f = g.Step(7.04);
        Check(f.NewLeft, "touch: a fresh finger presses again");
    }

    /// <summary>The second screen records the map on the game thread and plays it back in its window: the same picture.</summary>
    private static void Recorded(string outDir)
    {
        var snap = new MapSnapshot { HasShip = true, ShipName = "Rocinante", ShipPos = SystemData.FindWorld("Ceres").Pos + new V3(300e3, 0, 0), ShipVel = new V3(500, 0, 0) };
        MapScene Scene()
        {
            var sc = new MapScene { Snap = snap, Help = "TOUCH|Drag orbit" + MapScene.Sep + "Pinch zoom" };
            sc.Cam.Yaw = 0.9; sc.Cam.Pitch = 0.62; sc.Cam.Setup(0, 0, 1280, 800); sc.FrameDefault(true); sc.MouseX = float.NaN;
            return sc;
        }
        using var direct = new Bitmap(1280, 800);
        using (var g = Graphics.FromImage(direct)) { g.Clear(Color.Black); Scene().Draw(new GdiMapCanvas(g), new Box(0, 0, 1280, 800)); }
        using var played = new Bitmap(1280, 800);
        using var mbmp = new Bitmap(1, 1);
        using var mg = Graphics.FromImage(mbmp);
        var measure = new GdiMapCanvas(mg);
        var list = new DrawList { Measure = measure.TextWidth };
        list.Clear(1280, 800);
        Scene().Draw(list, new Box(0, 0, 1280, 800));
        Check(list.Count > 100, "recorded frame has the map in it (" + list.Count + " calls)");
        using (var g = Graphics.FromImage(played)) { g.Clear(Color.Black); list.Replay(new GdiMapCanvas(g)); }
        int diff = 0;
        for (int y = 0; y < 800; y += 2) for (int x = 0; x < 1280; x += 2) if (direct.GetPixel(x, y) != played.GetPixel(x, y)) diff++;
        Check(diff < 50, "played back frame matches the direct one (" + diff + " pixels differ)");
        played.Save(Path.Combine(outDir, "second-screen.png"), ImageFormat.Png);
    }

    /// <summary>Every destination-view overlay in the theme it belongs to, on the stand-in picture (previews/feed-overlays.png).</summary>
    private static void FeedSheet(string outDir)
    {
        var rows = new (FeedOverlay O, MapTheme T)[]
        {
            (FeedOverlay.TachiLock, MapTheme.Tachi), (FeedOverlay.TachiArcs, MapTheme.Tachi), (FeedOverlay.UnnPlot, MapTheme.Unn),
            (FeedOverlay.BelterTag, MapTheme.Belter), (FeedOverlay.BelterScrap, MapTheme.Belter), (FeedOverlay.ProtoHex, MapTheme.Protogen),
            (FeedOverlay.ProtoRing, MapTheme.Protogen), (FeedOverlay.OpaContact, MapTheme.Opa), (FeedOverlay.ClassicCorners, MapTheme.Classic),
            (FeedOverlay.ClassicRulers, MapTheme.Classic),
        };
        float bw = 560, bh = 315, gap = 20;
        using var bmp = new Bitmap((int)(2 * bw + 3 * gap), (int)(5 * (bh + gap) + gap));
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(System.Drawing.Color.FromArgb(40, 44, 52));
        var c = new GdiMapCanvas(g);
        var was = MapTheme.Current;
        for (int i = 0; i < rows.Length; i++)
        {
            MapTheme.Current = rows[i].T;
            var box = new Box(gap + (i % 2) * (bw + gap), gap + (i / 2) * (bh + gap), bw, bh);
            DestView.DrawWindow(c, box, rows[i].T, "Pallas Station", 4820, rows[i].O, true, 1.3, true, null, true, standIn: true);
        }
        MapTheme.Current = was;
        bmp.Save(Path.Combine(outDir, "feed-overlays.png"), ImageFormat.Png);
        foreach (var t in MapTheme.All) Check(DestOverlay.Default(t.Style) != FeedOverlay.None, "feed overlay: " + t.Name + " has one of its own");
        var ms = new MapSettings { FeedNoise = false };
        ms.Overlays["Tachi"] = FeedOverlay.TachiArcs; ms.Overlays["Classic"] = FeedOverlay.None; ms.ColorsOf("Unn")["OvLine"] = 0x123456;
        string ini = Path.Combine(Path.GetTempPath(), "sdx2map_overlay_test.ini");
        ms.Save(ini); var back = MapSettings.Load(ini); File.Delete(ini);
        Check(!back.FeedNoise && back.OverlayOf(MapTheme.Tachi) == FeedOverlay.TachiArcs && back.OverlayOf(MapTheme.Classic) == FeedOverlay.None
            && back.OverlayOf(MapTheme.Belter) == FeedOverlay.BelterTag && new MapSettings().FeedNoise, "feed overlay: choice per theme and noise saved and loaded (theme's own by default)");
        var unn = back.Look("UNN");
        Check(unn.OverlayLine.R == 0x12 && unn.OverlayLine.B == 0x56 && unn.OverlayTrim.R == MapTheme.Unn.Trim.R && MapTheme.Tachi.OverlayLine.R == MapTheme.Tachi.Accent.R,
            "feed overlay: colours default to the theme's accent and trim, and take the player's own");
        var rec = new RecordCanvas();
        foreach (var (o, _) in DestOverlay.Styles)
        {
            int before = rec.Count;
            DestOverlay.Draw(rec, new Box(0, 0, 400, 225), o, MapTheme.Tachi, 1, "X", 1000, true, true, 0);
            Check(o == FeedOverlay.None ? rec.Count == before : rec.Count > before, "feed overlay draws: " + o);
        }
    }

    /// <summary>Every class's ship icon in every theme, with each theme's trajectory marker (previews/ship-icons.png).</summary>
    private static void ShipIconSheet(string outDir)
    {
        var themes = new[] { MapTheme.Classic, MapTheme.Tachi, MapTheme.Unn, MapTheme.Belter, MapTheme.Protogen, MapTheme.Opa };
        float rowH = 220, w = 1800;
        using var bmp = new Bitmap((int)w, (int)(rowH * (themes.Length + 2)));
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var c = new GdiMapCanvas(g);
        var was = MapTheme.Current;
        for (int i = 0; i < themes.Length; i++)
        {
            MapTheme.Current = themes[i];
            new MapScene().ShipSheet(c, 0, i * rowH, w, rowH);
        }
        // the icons taken from real ships, in two themes
        MapTheme.Current = MapTheme.Classic; new MapScene().ShipSheet(c, 0, themes.Length * rowH, w, rowH, true);
        MapTheme.Current = MapTheme.Protogen; new MapScene().ShipSheet(c, 0, (themes.Length + 1) * rowH, w, rowH, true);
        MapTheme.Current = was;
        bmp.Save(Path.Combine(outDir, "ship-icons.png"), ImageFormat.Png);
        foreach (var cls in new[] { "Skiff", "Barge", "Hauler", "Picket", "Corvette", "Frigate", "Cruiser", "Battleship", "Carrier", "Dreadnought", "Outpost", "Installation", "Station Admin" })
            Check(ShipIcons.For(cls) != null, "ship icon for " + cls);
        foreach (var cls in new[] { "Skiff", "Barge", "Hauler", "Picket", "Corvette", "Frigate", "Installation" })
        {
            var sm = ShipIcons.Sampled(cls);
            Check(sm != null && sm.Runs.Count > 5 && sm.Details.Length >= 8 && sm.From != null, "real ship icon for " + cls + " (" + sm?.From + ")");
        }
        Check(ShipIcons.Pick("Cruiser", true) == ShipIcons.For("Cruiser"), "no real Cruiser sampled: the drawn icon");
        var sq2 = ShipIcons.FromMask("T", "t", new[] { "##", "##" });
        Check(sq2.Runs.Count == 2 && sq2.Details.Length == 8, "real ship icon: a 2x2 mask is two runs and a 4-sided outline");
        Check(ShipIcons.For("") == null && ShipIcons.For("Nonsense") == null, "no class: the plain marker");
        // the icon from the ship you fly: a flat hull (nose along -Z) with a pod on its right and a fin on top at the tail
        var hull = new List<ShipMask.Cells>
        {
            new ShipMask.Cells(-4, 0, 0, 4, 1, 29), new ShipMask.Cells(-1, 0, -6, 1, 1, -1),
            new ShipMask.Cells(5, 0, 10, 6, 1, 15), new ShipMask.Cells(0, 2, 24, 0, 5, 29),
        };
        var fwdAxis = (0, 0, -1); var upAxis = (0, 1, 0);
        Check(ShipMask.AutoSide(hull, fwdAxis, upAxis) == 0, "own ship icon: a flat ship is shown from the top");
        var topM = ShipMask.Build(hull, fwdAxis, upAxis, 0); var botM = ShipMask.Build(hull, fwdAxis, upAxis, 2);
        var rightM = ShipMask.Build(hull, fwdAxis, upAxis, 1); var leftM = ShipMask.Build(hull, fwdAxis, upAxis, 3);
        Check(topM[0].Length == ShipMask.Length && topM.Length == 11, "own ship icon: " + ShipMask.Length + " cells nose to tail, 11 across");
        int Hull(string r) { int n = 0; foreach (char ch in r) if (ch == '#') n++; return n; }
        int noseCol = 0, tailCol = 0; foreach (var r in topM) { if (r[0] == '#') noseCol++; if (r[r.Length - 1] == '#') tailCol++; }
        Check(noseCol > 0 && noseCol < tailCol, "own ship icon: the narrow nose is at column 0 (" + noseCol + " rows against " + tailCol + " at the tail)");
        bool mirrored = topM.Length == botM.Length; for (int i = 0; mirrored && i < topM.Length; i++) mirrored = topM[i] == botM[topM.Length - 1 - i];
        Check(mirrored, "own ship icon: the bottom is the top mirrored");
        Check(Hull(topM[topM.Length - 1]) + Hull(topM[topM.Length - 2]) < Hull(topM[topM.Length / 2]) && Hull(topM[0]) >= Hull(topM[topM.Length - 1]), "own ship icon: from the top the pod is on the right (the last rows)");
        mirrored = rightM.Length == leftM.Length; for (int i = 0; mirrored && i < rightM.Length; i++) mirrored = rightM[i] == leftM[rightM.Length - 1 - i];
        Check(mirrored && string.Join("", rightM) != string.Join("", topM), "own ship icon: the left side is the right side mirrored, and not the top");
        Check(ShipMask.Build(hull, fwdAxis, upAxis, ShipMask.Auto)[3] == topM[3] && ShipMask.Build(new List<ShipMask.Cells>(), fwdAxis, upAxis, 0) == null, "own ship icon: auto is the top here; no blocks, no icon");
        var wide = ShipMask.Build(new List<ShipMask.Cells> { new ShipMask.Cells(0, 0, 0, 39, 0, 9) }, fwdAxis, upAxis, 0);
        Check(wide.Length == ShipMask.Length && wide[0].Length == 9, "own ship icon: a ship wider than long keeps its proportions (" + wide.Length + " x " + wide[0].Length + ")");
        var wideShape = ShipIcons.FromMask("T", "t", wide);
        float maxX = 0, maxY = 0; foreach (var (x0, x1, yy) in wideShape.Runs) { maxX = Math.Max(maxX, Math.Max(Math.Abs(x0), Math.Abs(x1))); maxY = Math.Max(maxY, Math.Abs(yy)); }
        Check(maxX < 0.3f && maxY > 0.9f && maxY <= 1.01f, "own ship icon: the wide ship's icon spans its beam, not its length");
        {
            string sf = Path.Combine(Path.GetTempPath(), "sdx2map-ship.ini");
            new MapSettings { ShipIconFromShip = true, ShipIconSide = 2, PerShip = false }.Save(sf);
            var back = MapSettings.Load(sf);
            Check(back.ShipIconFromShip && back.ShipIconSide == 2 && !back.PerShip, "settings keep the ship icon's side and the all-ships switch");
            File.WriteAllText(sf, "RealShipIcons=True\nShipIconSide=9\n");
            back = MapSettings.Load(sf);
            Check(back.ShipIconFromShip && back.ShipIconSide == ShipMask.Auto && back.PerShip, "an older file's real-ship icons become the current ship's; a bad side is auto; each ship its own by default");
            File.Delete(sf);
        }
        {
            using var sb = new Bitmap(1200, 330);
            using var sg = Graphics.FromImage(sb);
            sg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var sc = new GdiMapCanvas(sg);
            var masks = new[] { topM, rightM, botM, leftM };
            for (int i = 0; i < 4; i++)
                new MapScene().ShipPreview(sc, ShipIcons.FromMask("Hauler", "Test ship", masks[i]), i * 300, 0, 296, 330, "Test ship: " + ShipMask.SideNames[i].ToLowerInvariant(), null);
            sb.Save(Path.Combine(outDir, "ship-icon-sides.png"), ImageFormat.Png);
        }
        // the fill rows: a square from -1 to 1 is 2 wide on every row
        var sq = new (float X, float Y)[] { (-1, -1), (1, -1), (1, 1), (-1, 1) };
        var row = ShipIcons.Row(sq, 0.3f);
        Check(row.Count == 2 && Math.Abs(row[0] + 1) < 1e-5 && Math.Abs(row[1] - 1) < 1e-5, "ship icon fill: a row across a square");
    }

    /// <summary>A route as another plugin would hand it over: a line from the ship with a detour, a flip and a stop.</summary>
    private static object[] HandedRoute(V3 ship, V3 dest, long stamp)
    {
        var mid = V3.Lerp(ship, dest, 0.35) + new V3(0, 220e3, 0);
        var flip = V3.Lerp(mid, dest, 0.5);
        var line = new List<double>();
        foreach (var q in new[] { ship, mid, flip, dest }) { line.Add(q.X); line.Add(q.Y); line.Add(q.Z); }
        return new object[]
        {
            ShownRoute.Version, "Route Planner", "Belt.Tycho.STN", line.ToArray(),
            new object[]
            {
                new object[] { mid.X, mid.Y, mid.Z, "Over Earth", ShownRoute.Detour },
                new object[] { flip.X, flip.Y, flip.Z, "Flip", ShownRoute.Flip },
                new object[] { dest.X, dest.Y, dest.Z, "Stop", ShownRoute.Stop },
            },
            stamp,
        };
    }

    /// <summary>The route another plugin hands the map: read as given, refused when it is stale, of another version or malformed.</summary>
    private static void ShownRoutes()
    {
        long now = 638_000_000_000_000_000;
        V3 a = new V3(1e6, 2e5, -3e6), b = new V3(9e6, -1e5, 4e6);
        var good = ShownRoute.Read(HandedRoute(a, b, now), now);
        Check(good != null && good.Owner == "Route Planner" && good.Title == "Belt.Tycho.STN" && good.Line.Count == 4 && good.Points.Count == 3
            && V3.Distance(good.Line[0], a) < 1e-6 && V3.Distance(good.Line[3], b) < 1e-6 && good.Points[0].Kind == ShownRoute.Detour && good.Points[2].Label == "Stop",
            "shown route: read as handed over");
        Check(ShownRoute.Read(null, now) == null && ShownRoute.Read("text", now) == null && ShownRoute.Read(new object[] { 1, "x" }, now) == null, "shown route: nothing, or not a route: none");
        Check(ShownRoute.Read(HandedRoute(a, b, now - (long)(4 * TimeSpan.TicksPerSecond)), now) != null
            && ShownRoute.Read(HandedRoute(a, b, now - (long)(6 * TimeSpan.TicksPerSecond)), now) == null, "shown route: not refreshed for 5 s: dropped");
        var other = HandedRoute(a, b, now); other[0] = 2;
        Check(ShownRoute.Read(other, now) == null, "shown route: another version is not drawn");
        var bad = HandedRoute(a, b, now); bad[3] = new[] { 1.0, 2.0, double.NaN, 4.0, 5.0, 6.0 };
        var shortLine = HandedRoute(a, b, now); shortLine[3] = new[] { 1.0, 2.0, 3.0 };
        var wrong = HandedRoute(a, b, now); wrong[3] = "line";
        Check(ShownRoute.Read(bad, now) == null && ShownRoute.Read(shortLine, now) == null && ShownRoute.Read(wrong, now) == null, "shown route: a broken line is refused");
        var pts = HandedRoute(a, b, now);
        pts[4] = new object[] { "junk", new object[] { 1.0, 2.0 }, new object[] { double.PositiveInfinity, 0.0, 0.0, "x", 0 }, new object[] { 5.0, 6.0, 7.0, null, "kind" } };
        var gotPts = ShownRoute.Read(pts, now);
        Check(gotPts != null && gotPts.Points.Count == 1 && gotPts.Points[0].Label == "" && gotPts.Points[0].Kind == ShownRoute.Waypoint, "shown route: broken points are skipped, the line still drawn");
        var noPts = HandedRoute(a, b, now); noPts[4] = null;
        Check(ShownRoute.Read(noPts, now)?.Points.Count == 0, "shown route: a line alone is enough");
        var texts = HandedRoute(a, b, now); texts[1] = new string('o', 200); texts[2] = "two" + (char)10 + "lines";
        var gotT = ShownRoute.Read(texts, now);
        Check(gotT != null && gotT.Owner.Length == 40 && gotT.Title == "two lines", "shown route: another plugin's texts are cut short and kept on one line");
        var big = HandedRoute(a, b, now); big[3] = new double[(ShownRoute.MaxLine + 50) * 3];
        Check(ShownRoute.Read(big, now)?.Line.Count == ShownRoute.MaxLine, "shown route: a very long line is cut at the limit");
    }

    private static void Render(string outDir, string sfx)
    {
        var earth = SystemData.FindWorld("Earth").Pos;
        var tychoPos = SystemData.Stations[3].Pos;
        var ship = earth - (tychoPos - earth).Normalized * 420e3 + new V3(0, 30e3, 0);
        var snap = new MapSnapshot
        {
            HasShip = true, ShipName = "Rocinante", ShipPos = ship, ShipVel = new V3(900, 40, 2600), FnbReady = true, FnbState = "HighSpeed",
            FnbTargetName = "Belt.Tycho.STN", FnbTarget = tychoPos,
        };
        // where it has been: a gentle curve in to where it is now
        for (int i = 60; i >= 1; i--) snap.Trail.Points.Add(ship - new V3(900, 40, 2600) * (i * 25.0) + new V3(i * i * 180.0, i * i * 40.0, 0));
        snap.Gps.Add(new MapSnapshot.Marker { Name = "Ice Field", Pos = earth + new V3(500e3, -80e3, 300e3), Color = MapColor.Rgb(0x75C9FF) });
        snap.Gps.Add(new MapSnapshot.Marker { Name = "Old Wreck", Pos = earth + new V3(-200e3, 60e3, 420e3), Color = MapColor.Rgb(0xFFB060) });
        // a point of interest of your own: a GPS point named place.POI, in the GPS list too when it is shown on the HUD
        var poi = new MapSnapshot.Marker { Name = "Belt.Ice Cache.POI", Pos = V3.Lerp(ship, tychoPos, 0.6) + new V3(0, -300e3, 250e3), Color = MapColor.Rgb(0xFF70D0) };
        snap.Marked.Add(poi); snap.Gps.Add(poi);
        long now = 638_000_000_000_000_000;
        var shown = ShownRoute.Read(HandedRoute(ship, tychoPos, now), now);
        string help = "VIEW|Drag orbit" + MapScene.Sep + "Right-drag pan" + MapScene.Sep + "Wheel zoom" + MapScene.Sep + "Click focus";

        // 1) full screen: the destination picked in Flip and Burn's list, then with a route another plugin handed over
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(30, 34, 40));
            var scene = new MapScene { Snap = snap, Help = help };
            scene.Cam.Yaw = 0.9; scene.Cam.Pitch = 0.62;
            scene.Cam.Setup(0, 0, 1920, 1080);
            scene.FrameDefault(true);
            scene.MouseX = float.NaN;
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            Check(scene.Picks.Exists(p => p.Kind == "Destination" && p.Name == "Belt.Tycho.STN"), "full map" + sfx + ": Flip and Burn's destination is marked and pickable");
            Check(!scene.Picks.Exists(p => p.Kind == MapScene.DetourKind || p.Kind == MapScene.FlipKind || p.Kind == MapScene.WaypointKind), "full map" + sfx + ": no route drawn unless one is handed over");
            Check(scene.Picks.Exists(p => p.Kind == MapScene.OwnPoiKind && p.Name == "Ice Cache" && p.Detail.StartsWith("Belt.Ice Cache.POI")) && !scene.Picks.Exists(p => p.Kind == "GPS" && p.Name == "Belt.Ice Cache.POI"),
                "full map" + sfx + ": a GPS point named place.POI is drawn once, as your point of interest");
            Check(scene.Picks.Exists(p => p.Kind == MapScene.TrailKind), "full map" + sfx + ": the trail's start is marked");
            scene.Opt.Stations = false; scene.Opt.Trail = false;
            scene.Draw(new MeasureCanvas(), new Box(0, 0, 1920, 1080));
            Check(!scene.Picks.Exists(p => p.Kind == MapScene.TrailKind || p.Kind == "Course" || p.Kind == MapScene.ImpactKind), "full map" + sfx + ": no trail or line ahead with the layer off");
            scene.Opt.Trail = true;
            Check(!scene.Picks.Exists(p => p.Kind == MapScene.OwnPoiKind) && scene.Picks.Exists(p => p.Kind == "GPS" && p.Name == "Belt.Ice Cache.POI"), "full map" + sfx + ": with stations hidden it is a plain GPS point again");
            scene.Opt.Stations = true;
            bmp.Save(Path.Combine(outDir, "full-map" + sfx + ".png"), ImageFormat.Png);

            g.Clear(Color.FromArgb(30, 34, 40));
            scene.Shown = shown;
            scene.FrameDefault(true);
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            Check(scene.Picks.Exists(p => p.Kind == MapScene.DetourKind && p.Name == "Over Earth" && p.Detail == "from Route Planner") && scene.Picks.Exists(p => p.Kind == MapScene.FlipKind) && scene.Picks.Exists(p => p.Kind == "Destination"),
                "full map" + sfx + ": a handed-over route's points and end are drawn and pickable");
            bmp.Save(Path.Combine(outDir, "full-map-shown-route" + sfx + ".png"), ImageFormat.Png);
            // with the Route Planner loaded the points say how to change them, and the drag guide draws in every state
            scene.Editable = true;
            scene.Draw(new MeasureCanvas(), new Box(0, 0, 1920, 1080));
            Check(scene.Picks.Exists(p => p.Kind == MapScene.DetourKind && p.Detail.Contains("Shift+right-click")), "full map" + sfx + ": with the planner loaded a detour says how to remove it");
            scene.Editable = false;
            if (sfx == "")
            {
                scene.GhostBase = shown.Line[1]; scene.Ghost = shown.Line[1] + new V3(0, 150e3, 0);
                bool guideOk = true;
                try { for (int gg = 0; gg <= 4; gg++) { scene.GhostGuide = gg; g.Clear(Color.FromArgb(30, 34, 40)); scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080)); } } catch { guideOk = false; }
                Check(guideOk, "drag guide: draws with no line picked and with each line picked");
                scene.GhostGuide = 2; g.Clear(Color.FromArgb(30, 34, 40)); scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
                bmp.Save(Path.Combine(outDir, "full-map-height-drag.png"), ImageFormat.Png);
                scene.Ghost = null; scene.GhostGuide = 0;
            }
            // with no destination in Flip and Burn's list, the shown route's end is the destination
            var keepName = snap.FnbTargetName; snap.FnbTargetName = null;
            scene.Draw(new MeasureCanvas(), new Box(0, 0, 1920, 1080));
            var endPick = scene.Picks.Find(p => p.Kind == "Destination");
            Check(endPick.Name != null && V3.Distance(endPick.Pos, tychoPos) < 1, "full map" + sfx + ": the shown route's end is marked without Flip and Burn");
            scene.Shown = null;
            scene.Draw(new MeasureCanvas(), new Box(0, 0, 1920, 1080));
            Check(!scene.Picks.Exists(p => p.Kind == "Destination" || p.Kind == MapScene.DetourKind), "full map" + sfx + ": nothing picked and nothing handed over: no destination");
            snap.FnbTargetName = keepName;

            if (sfx == "")
            {
                Check(MapScene.ShortName("Tycho Station") == "Tycho" && MapScene.ShortName("Andromeda Station") == "Andromeda" && MapScene.ShortName("Belt.Tycho.STN") == "Tycho"
                      && MapScene.ShortName("JU.Ganymede.STN") == "Ganymede" && MapScene.ShortName("Waypoint 1") == "Waypoint 1" && MapScene.ShortName("Station") == "Station", "short destination names");
                // local orbits: moons round Saturn, stations round their moons
                Check(MapScene.StationParent(Array.Find(SystemData.Stations, s => s.Name == "Andromeda Station").Pos)?.Name == "Venus", "orbits: Andromeda Station orbits Venus");
                Check(MapScene.StationParent(Array.Find(SystemData.Stations, s => s.Name == "Ganymede Station").Pos)?.Name == "Ganymede", "orbits: Ganymede Station orbits Ganymede");
                Check(MapScene.StationParent(Array.Find(SystemData.Stations, s => s.Name == "Tycho Station").Pos) == null, "orbits: Tycho Station is out in the Belt");
                var saturn = SystemData.FindWorld("Saturn").Pos;
                scene.Cam.Target = scene.Cam.GoalTarget = saturn; scene.Cam.Distance = scene.Cam.GoalDistance = 3e6;
                g.Clear(Color.FromArgb(30, 34, 40));
                scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
                bmp.Save(Path.Combine(outDir, "full-map-orbits-saturn.png"), ImageFormat.Png);
                var enc = SystemData.FindWorld("Enceladus").Pos;
                scene.Cam.Target = scene.Cam.GoalTarget = enc; scene.Cam.Distance = scene.Cam.GoalDistance = 60e3;
                g.Clear(Color.FromArgb(30, 34, 40));
                scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
                bmp.Save(Path.Combine(outDir, "full-map-orbits-station.png"), ImageFormat.Png);
            }
        }

        // the whole inner system (the Tachi's reference view)
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            var scene = new MapScene { Snap = snap, Help = "" };
            scene.Cam.Yaw = 0.9; scene.Cam.Pitch = 0.5;
            scene.Cam.Setup(0, 0, 1920, 1080);
            scene.Cam.FlyTo(V3.Zero, 3.2e7); scene.Cam.Snap();
            scene.MouseX = float.NaN;
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            bmp.Save(Path.Combine(outDir, "system" + sfx + ".png"), ImageFormat.Png);
            Check(scene.Picks.Exists(p => p.Kind == MapScene.FieldKind && p.Name == "Trojans") && scene.Picks.Exists(p => p.Kind == MapScene.FieldKind && p.Name == "Greeks"), "system" + sfx + ": the Trojans and Greeks are pickable");
            // the mouse on the Belt picks the spot on its middle line under it
            var spot = new V3(Math.Cos(2.0), 0, Math.Sin(2.0)) * SystemData.Belt.Major;
            scene.Cam.Project(spot, out var bx, out var by, out _);
            scene.MouseX = bx; scene.MouseY = by;
            scene.Draw(new MeasureCanvas(), new Box(0, 0, 1920, 1080));
            Check(scene.Hovered is Pick bp && bp.Kind == MapScene.BeltKind && V3.Distance(bp.Pos, spot) < SystemData.Belt.Minor, "system" + sfx + ": the Belt under the mouse is picked at that spot");
            scene.MouseX = float.NaN;
            var pc = new PropCanvas();
            scene.Draw(pc, new Box(0, 0, 1920, 1080));
            Check(pc.Texts.Exists(t => t.Text == MapScene.ShortName(snap.FnbTargetName)), "system" + sfx + ": the destination's short name is drawn by its mark");
        }
        // a field close up: its rocks fill the view
        if (sfx == "" || sfx == "-opa" || sfx == "-protogen")
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            var scene = new MapScene { Snap = snap, Help = "" };
            scene.Cam.Yaw = 0.9; scene.Cam.Pitch = 0.5;
            scene.Cam.Setup(0, 0, 1920, 1080);
            var tro = Array.Find(SystemData.Sectors, s => s.Name == "Trojans");
            scene.Cam.FlyTo(tro.Center, MapScene.FocusDistance(new Pick { Name = "Trojans", Kind = MapScene.FieldKind })); scene.Cam.Snap();
            scene.MouseX = float.NaN;
            scene.Draw(new GdiMapCanvas(g), new Box(0, 0, 1920, 1080));
            bmp.Save(Path.Combine(outDir, "field" + sfx + ".png"), ImageFormat.Png);
        }

        // 2) side window beside a mock of F&B's 600x500 navigation list
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(52, 60, 70));
            using (var b = new SolidBrush(Color.FromArgb(230, 34, 48, 52))) g.FillRectangle(b, 660, 290, 600, 500);
            using (var b = new SolidBrush(Color.FromArgb(230, 60, 80, 70))) g.FillRectangle(b, 660, 290, 600, 40);
            using (var f = new Font("Segoe UI", 20, GraphicsUnit.Pixel))
            {
                g.DrawString("Navigation  (Flip and Burn's N list)", f, Brushes.White, 672, 296);
                string[] rows = { "Earth", "  Luna", "Belt.Tycho.STN   ← selected", "Belt.Vesta.STN", "Mars", "Ice Field (GPS)" };
                for (int i = 0; i < rows.Length; i++) g.DrawString(rows[i], f, i == 2 ? Brushes.LightGreen : Brushes.Gainsboro, 690, 350 + i * 34);
            }
            var scene = new MapScene { Snap = snap, Compact = true, Help = "VIEW|Right-drag orbit" + MapScene.Sep + "Wheel zoom" + MapScene.Sep + "Middle-click re-frame" + (char)10 + "KEYS|Shift+M map, full map, off" + MapScene.Sep + "Alt+M pin" };
            var box = SideBox(1920, 1080, scene, new GdiMapCanvas(g));
            scene.Cam.Yaw = 0.9; scene.Cam.Pitch = 0.62;
            scene.Cam.Setup(box.X, box.Y, box.W, box.H - scene.Strip);
            scene.FrameDefault(true);
            scene.MouseX = scene.Picks.Count > 0 ? scene.Picks[0].X : float.NaN;
            scene.Draw(new GdiMapCanvas(g), box);
            bmp.Save(Path.Combine(outDir, "side-preview" + sfx + ".png"), ImageFormat.Png);
        }

        // 2b) picture-in-picture: the map pinned top right over a plain game view
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(52, 60, 70));
            var scene = new MapScene { Snap = snap, Shown = shown, Compact = true, Mini = true, Help = "" };
            var box = SideLayout.Pip(1920, 1080, 1, "TR");
            scene.Cam.Yaw = 0.9; scene.Cam.Pitch = 0.62;
            scene.Cam.Setup(box.X, box.Y, box.W, box.H);
            scene.FrameDefault(true);
            scene.MouseX = float.NaN;
            scene.Draw(new GdiMapCanvas(g), box);
            bmp.Save(Path.Combine(outDir, "pip" + sfx + ".png"), ImageFormat.Png);
        }
        // the side window as the key bar's text changes (the cursor comes up): placed with this frame's text, the
        // map is the same size in the first frame as in the ones after it
        using (var bmp = new Bitmap(1920, 1080))
        using (var g = Graphics.FromImage(bmp))
        {
            var cv = new GdiMapCanvas(g);
            var scene = new MapScene { Snap = snap, Shown = shown, Compact = true, Help = "VIEW  M full map" };
            scene.MouseX = float.NaN;
            Func<float, float, float> strip = (mw, mh) => scene.StripFor(mw, mh);
            for (int i = 0; i < 3; i++) scene.Draw(cv, SideLayout.Box(1920, 1080, 1f, false, strip, null));
            var shortArea = scene.MapArea;
            scene.Help = "VIEW  Drag orbit  -  Right-drag pan  -  Wheel zoom  -  Click focus  -  Middle-click re-frame  -  S follow ship  -  U turn with ship  -  F frame  -  H whole system  -  G grid  -  O orbits  -  X sectors  -  T stations  -  P GPS  -  L labels  -  V trail  -  J moons  -  K theme";
            scene.Draw(cv, SideLayout.Box(1920, 1080, 1f, false, strip, null));
            var first = scene.MapArea;
            for (int i = 0; i < 3; i++) scene.Draw(cv, SideLayout.Box(1920, 1080, 1f, false, strip, null));
            var settled = scene.MapArea;
            Check(Math.Abs(first.H - settled.H) < 1.5f && Math.Abs(first.Y - settled.Y) < 1.5f && first.W == settled.W, "map window: when the key bar's text changes the map is its new size at once, not a frame later");
            Check(Math.Abs(shortArea.H - settled.H) < 1.5f || scene.Strip > 0, "map window: the strip under the map is measured");
        }
        Console.WriteLine("previews written to " + outDir);
    }

    /// <summary>Same layout rule as the plugin's SidePreview: right of centre, clear of F&amp;B's 600 px wide list.</summary>
    /// <summary>The side window as the plugin lays it out: the map box, grown by the info strip that hangs below it.</summary>
    private static Box SideBox(float w, float h, MapScene scene, IMapCanvas c) => SideLayout.Box(w, h, 1f, false, scene.MeasureStrip(c, SideLayout.Box(w, h, 1f)));
}

/// <summary>A canvas that draws nothing, with proportional digits ('1' narrow), remembering where text went.</summary>
internal sealed class PropCanvas : IMapCanvas
{
    public readonly List<(string Text, float X, float Y)> Texts = new List<(string, float, float)>();
    public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { }
    public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { }
    public void Disc(float cx, float cy, float r, MapColor col) { }
    public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) => Texts.Add((text, x, y));
    public float TextWidth(string text, float px) { float w = 0; foreach (char ch in text) w += (ch == '1' ? 0.3f : ch == '0' ? 0.6f : 0.55f) * px; return w; }
    public void PushClip(float x, float y, float w, float h) { }
    public void PopClip() { }
}

/// <summary>A canvas that draws nothing and remembers where text went (for clicking things by their label).</summary>
internal sealed class MeasureCanvas : IMapCanvas
{
    private readonly List<(string Text, float X, float Y)> texts = new List<(string, float, float)>();
    public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { }
    public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { }
    public void Disc(float cx, float cy, float r, MapColor col) { }
    public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) => texts.Add((text, x, y));
    public float TextWidth(string text, float px) => text.Length * px * 0.5f;
    public void PushClip(float x, float y, float w, float h) { }
    public void PopClip() { }
    /// <summary>Where the n-th text equal to s was drawn in the last frame (texts reset when one is found again from the start).</summary>
    public (float X, float Y) Find(string s, int n)
    {
        int k = 0;
        for (int i = texts.Count - 1; i >= 0; i--) if (texts[i].Text == "ROUTE PLAN  to Far") { texts.RemoveRange(0, i); break; }
        foreach (var t in texts) if (t.Text == s && k++ == n) return (t.X, t.Y);
        return (-1000, -1000);
    }
}

/// <summary>A canvas that remembers its rects (for checking where backgrounds go).</summary>
internal sealed class RecordCanvas : IMapCanvas
{
    public readonly List<Box> Rects = new List<Box>();
    public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { Rects.Add(new Box(x, y, w, h)); Count++; }
    public int Count;
    public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) => Count++;
    public void Disc(float cx, float cy, float r, MapColor col) => Count++;
    public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) => Count++;
    public float TextWidth(string text, float px) => text.Length * px * 0.5f;
    public void PushClip(float x, float y, float w, float h) { }
    public void PopClip() { }
}
