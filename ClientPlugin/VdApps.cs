using System;
using System.Collections.Generic;
using System.Diagnostics;
using ProtogenVirtualDisplays.Api;
using VRage;
using VRage.Game.ModAPI;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>
/// The map's app on the Virtual Displays plugin's in-cockpit screens: the system map following your ship.
/// Optional: without Virtual Displays nothing happens. Drawn on this PC only, from what the map already knows.
/// </summary>
internal static class VdApps
{
    /// <summary>Provider id that Virtual Displays matches by name: keep it, players don't see it.</summary>
    public const string Name = "SDX2 System Map";
    public const string MapKey = "map.preview";
    private static VirtualDisplaysApi api;
    private static readonly GameCanvas canvas = new GameCanvas();
    private static readonly Stopwatch clock = Stopwatch.StartNew();

    private static readonly List<MyTuple<string, string, string>> apps = new List<MyTuple<string, string, string>>
    {
        new MyTuple<string, string, string>(MapKey, "MAP - 3D Star Map", "The 3D Star Map round your ship (follows it), as in the map window"),
    };

    /// <summary>Listed outside an SDX2 world (where the map doesn't run): nothing.</summary>
    private static readonly List<MyTuple<string, string, string>> none = new List<MyTuple<string, string, string>>();

    /// <summary>A map per screen (each keeps its own camera).</summary>
    private sealed class View
    {
        public readonly MapScene Scene = new MapScene { Compact = true, Mini = true };
        public double Last;
        public bool Framed;
    }

    private static readonly Dictionary<(int, string), View> views = new Dictionary<(int, string), View>();

    public static void Load()
    {
        if (api != null) return;
        try
        {
            api = new VirtualDisplaysApi();
            api.Load(() =>
            {
                api.AddApps(Name, _ => WorldGate.Active ? apps : none, Draw); api.SetAppWheel(Name, Wheel);
            });
        }
        catch (Exception e) { Plugin.LogThrottled("Virtual Displays link failed: " + e.Message); api = null; }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
        views.Clear();
    }

    private static bool Draw(IMyCubeBlock seat, string key, int slot, Vector4 rect, float opacity)
    {
        if (key != MapKey) return false;
        var box = new Box(rect.X, rect.Y, rect.Z, rect.W);
        if (box.W < 32 || box.H < 24) return true;
        canvas.PushClip(box.X, box.Y, box.W, box.H);
        try
        {
            if (!WorldGate.Active) Note(canvas, box, "3D STAR MAP", "Not an SDX2 world");
            else if (PlayGuard.Blocked && !PlayGuard.ViewOnly) Note(canvas, box, "3D STAR MAP", "Paused");
            else Map(box, slot, key, opacity);
        }
        catch (Exception e) { Plugin.LogThrottled("virtual screen draw failed: " + e.Message); }
        finally { canvas.PopClip(); }
        return true;
    }

    /// <summary>The mouse wheel over a map screen (Virtual Displays' cursor): up zooms in, down out.</summary>
    private static bool Wheel(IMyCubeBlock seat, string key, int slot, double notches)
    {
        if (key != MapKey) return false;
        if (!views.TryGetValue((slot, key), out var v)) return true;
        v.Scene.Cam.Zoom(notches);
        return true;
    }

    internal static void Note(IMapCanvas canvas, Box b, string title, string msg)
    {
        var th = MapTheme.Current;
        float px = Math.Max(10, b.H / 12);
        canvas.Text(title, b.X + b.W / 2, b.Y + b.H / 2 - px * 1.4f, px, th.Accent, TextAnchor.Center);
        canvas.Text(msg, b.X + b.W / 2, b.Y + b.H / 2 + px * 0.2f, px * 0.8f, th.Dim, TextAnchor.Center);
    }

    private static void Map(Box box, int slot, string key, float opacity)
    {
        if (!views.TryGetValue((slot, key), out var v))
        {
            if (views.Count > 12) views.Clear();
            views[(slot, key)] = v = new View();
            v.Scene.TitleText = "3D STAR MAP";
        }
        double now = clock.Elapsed.TotalSeconds, dt = v.Last > 0 ? Math.Min(0.25, now - v.Last) : 0;
        v.Last = now;
        var snap = SidePreview.Snap;
        var sc = v.Scene;
        sc.Snap = snap; sc.Shown = SidePreview.Shown;
        sc.Opt = Plugin.Settings.Options;
        sc.Backing = float.IsNaN(opacity) ? 1f : opacity; // the screen's background setting: none = the map's lines only
        sc.MouseX = sc.MouseY = float.NaN; sc.Help = "";
        sc.Cam.Setup(box.X, box.Y, box.W, box.H);
        if (!v.Framed) { sc.Cam.Yaw = Plugin.Settings.Yaw; sc.Cam.Pitch = Plugin.Settings.Pitch; sc.FrameDefault(true); v.Framed = true; }
        if (snap.HasShip) { sc.Cam.GoalTarget = snap.ShipPos; sc.Cam.Target = snap.ShipPos; }
        sc.Cam.Tick(dt);
        sc.Draw(canvas, box);
    }
}
