using System;
using System.Collections.Generic;
using System.Reflection;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>
/// The Route Planner plugin's API (<c>SDX2_RoutePlanner.RouteApi</c>), found by name and called by reflection, so the
/// two plugins share no code and neither needs the other. The map plans nothing: a pick on the map hands the planner
/// a changed list of stops, and the map draws what the planner publishes back (<see cref="RouteHook"/>).
/// Without the planner loaded nothing here does anything. Game thread only.
/// </summary>
internal static class PlannerLink
{
    private const string TypeName = "SDX2_RoutePlanner.RouteApi";
    private const int MinVersion = 2;
    private const BindingFlags Pub = BindingFlags.Public | BindingFlags.Static;

    private static Type api;
    private static double nextSearch;
    private static MethodInfo set, stops, clear, removeDetour, restoreDetours, bend, straighten;
    private static MemberInfo ready;
    private static Func<float, float, bool> overMapPanel;
    private static MethodInfo flightInfo;
    private static PropertyInfo flightInfoHud;

    /// <summary>The most stops (waypoints + destination) the planner takes.</summary>
    public static int MaxStops { get; private set; } = 9;

    public static void Reset() { api = null; nextSearch = 0; activeAt = -1; active = false; flight = null; flightAt = -1; }

    /// <summary>The planner is loaded and offers the calls the map needs.</summary>
    public static bool Loaded
    {
        get
        {
            if (api != null) return true;
            if (Plugin.Now < nextSearch) return false;
            nextSearch = Plugin.Now + 3;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t;
                    try { t = asm.GetType(TypeName, false); } catch { continue; }
                    if (t == null || !(Value(t, "Version") is int v) || v < MinVersion) continue;
                    var s = t.GetMethod("Set", Pub); var st = t.GetMethod("Stops", Pub); var cl = t.GetMethod("Clear", Pub);
                    if (s == null || st == null || cl == null || s.GetParameters().Length != 4 || st.GetParameters().Length != 2) continue;
                    set = s; stops = st; clear = cl;
                    ready = (MemberInfo)t.GetProperty("Ready", Pub) ?? t.GetField("Ready", Pub);
                    removeDetour = Find(t, "RemoveDetour", 2); restoreDetours = Find(t, "RestoreDetours", 1);
                    bend = Find(t, "Bend", 3); straighten = Find(t, "Straighten", 2);
                    var over = Find(t, "OverMapPanel", 2);
                    overMapPanel = over == null ? null : Delegate.CreateDelegate(typeof(Func<float, float, bool>), over, false) as Func<float, float, bool>;
                    flightInfo = Find(t, "FlightInfo", 4);
                    var hud = t.GetProperty("FlightInfoOnHud", Pub);
                    flightInfoHud = hud != null && hud.PropertyType == typeof(bool) && hud.CanRead && hud.CanWrite ? hud : null;
                    if (Value(t, "MaxStops") is int m && m > 0) MaxStops = m;
                    api = t;
                    Plugin.Log("Route Planner found: map picks go to it (API version " + v + ")");
                    return true;
                }
            }
            catch (Exception e) { Plugin.LogThrottled("route planner search failed: " + e.Message); }
            return false;
        }
    }

    private static MethodInfo Find(Type t, string name, int args)
    {
        var m = t.GetMethod(name, Pub);
        return m != null && m.GetParameters().Length == args && m.ReturnType == typeof(bool) ? m : null;
    }

    private static object Value(Type t, string name)
    {
        try
        {
            var f = t.GetField(name, Pub);
            if (f != null) return f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null);
            return t.GetProperty(name, Pub)?.GetValue(null);
        }
        catch { return null; }
    }

    /// <summary>The planner can take a route now (an SDX2 world, not paused, a ship under control).</summary>
    public static bool Ready
    {
        get
        {
            if (!Loaded) return false;
            try { return ready is PropertyInfo p ? p.GetValue(null) is bool b && b : ready is FieldInfo f ? f.GetValue(null) is bool c && c : true; }
            catch (Exception e) { Failed("Ready", e); return false; }
        }
    }

    private static double activeAt = -1;
    private static bool active;
    /// <summary>
    /// The planner is loaded and switched on now (<see cref="Ready"/>, looked up twice a second): what the map shows
    /// of its controls (key help, hints, the TAP button) goes by this, so none of it is up while the planner is off.
    /// </summary>
    public static bool Active
    {
        get
        {
            if (Plugin.Now - activeAt >= 0.5 || Plugin.Now < activeAt) { activeAt = Plugin.Now; active = Ready; }
            return active;
        }
    }

    /// <summary>The point (screen pixels) is on a panel the planner draws over the full map: nothing under it is hovered.</summary>
    public static bool OverMapPanel(float x, float y)
    {
        if (!Loaded || overMapPanel == null) return false;
        try { return overMapPanel(x, y); }
        catch (Exception e) { Failed("OverMapPanel", e); return false; }
    }

    /// <summary>The route being flown, in figures worked out by the planner: shown as given.</summary>
    internal sealed class Flight { public string Status = ""; public string[] Labels, Values; public bool[] Warn; }
    private static Flight flight;
    private static double flightAt = -1;

    /// <summary>The route's figures, read four times a second; null with no route, or with a planner that has none.</summary>
    public static Flight FlightInfo
    {
        get
        {
            if (!Loaded || flightInfo == null) return null;
            if (Plugin.Now - flightAt < 0.25 && Plugin.Now >= flightAt) return flight;
            flightAt = Plugin.Now; flight = null;
            try
            {
                var a = new object[4];
                if (flightInfo.Invoke(null, a) is bool ok && ok && a[1] is string[] l && a[2] is string[] v && a[3] is bool[] w && v.Length == l.Length && w.Length == l.Length)
                    flight = new Flight { Status = a[0] as string ?? "", Labels = l, Values = v, Warn = w };
            }
            catch (Exception e) { Failed("FlightInfo", e); }
            return flight;
        }
    }

    public static bool CanFlightInfoHud => Loaded && flightInfoHud != null;
    /// <summary>The same figures on the HUD, drawn and remembered by the planner.</summary>
    public static bool FlightInfoOnHud
    {
        get
        {
            if (!CanFlightInfoHud) return false;
            try { return flightInfoHud.GetValue(null) is bool b && b; }
            catch (Exception e) { Failed("FlightInfoOnHud", e); return false; }
        }
        set
        {
            if (!CanFlightInfoHud) return;
            try { flightInfoHud.SetValue(null, value); }
            catch (Exception e) { Failed("FlightInfoOnHud", e); }
        }
    }

    public static bool CanRemoveDetours => Loaded && removeDetour != null;
    public static bool CanRestoreDetours => Loaded && restoreDetours != null;
    public static bool CanBend => Loaded && bend != null;
    public static bool CanStraighten => Loaded && straighten != null;

    /// <summary>The pilot's waypoints in order, then the destination, as the planner has them; false with no route.</summary>
    public static bool Stops(List<V3> pos, List<string> names)
    {
        pos.Clear(); names.Clear();
        if (!Loaded) return false;
        try
        {
            var a = new object[] { null, null };
            if (!(stops.Invoke(null, a) is bool ok) || !ok || !(a[0] is Vector3D[] p) || p.Length == 0) return false;
            var n = a[1] as string[];
            for (int i = 0; i < p.Length; i++) { pos.Add(new V3(p[i].X, p[i].Y, p[i].Z)); names.Add(n != null && i < n.Length && n[i] != null ? n[i] : ""); }
            return true;
        }
        catch (Exception e) { Failed("Stops", e); pos.Clear(); names.Clear(); return false; }
    }

    /// <summary>Hands the planner the stops (the last is the destination). Opens nothing. Returns whether it took them.</summary>
    public static bool Set(string title, List<V3> pos, List<string> names, out string warning)
    {
        warning = null;
        if (!Loaded) return false;
        try
        {
            var p = new Vector3D[pos.Count];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector3D(pos[i].X, pos[i].Y, pos[i].Z);
            var a = new object[] { title ?? "", p, names.ToArray(), null };
            bool ok = set.Invoke(null, a) is bool b && b;
            warning = a[3] as string;
            if (ok) RouteHook.ReadNow();
            return ok;
        }
        catch (Exception e) { Failed("Set", e); return false; }
    }

    /// <summary>Clears the planner's route (Flip and Burn's own pick is not touched).</summary>
    public static bool Clear()
    {
        if (!Loaded) return false;
        try { bool ok = clear.Invoke(null, null) is bool b && b; RouteHook.ReadNow(); return ok; }
        catch (Exception e) { Failed("Clear", e); return false; }
    }

    public static bool RemoveDetour(V3 at, out string warning) => Call(removeDetour, "RemoveDetour", out warning, Vec(at));
    public static bool RestoreDetours(out string warning) => Call(restoreDetours, "RestoreDetours", out warning);
    public static bool Bend(V3 legPoint, V3 to, out string warning) => Call(bend, "Bend", out warning, Vec(legPoint), Vec(to));
    public static bool Straighten(V3 bendPoint, out string warning) => Call(straighten, "Straighten", out warning, Vec(bendPoint));

    private static object Vec(V3 p) => new Vector3D(p.X, p.Y, p.Z);

    /// <summary>A call whose last argument is "out string warning".</summary>
    private static bool Call(MethodInfo m, string name, out string warning, params object[] args)
    {
        warning = null;
        if (!Loaded || m == null) return false;
        try
        {
            var a = new object[args.Length + 1];
            Array.Copy(args, a, args.Length);
            bool ok = m.Invoke(null, a) is bool b && b;
            warning = a[args.Length] as string;
            if (ok) RouteHook.ReadNow();
            return ok;
        }
        catch (Exception e) { Failed(name, e); return false; }
    }

    private static void Failed(string what, Exception e) =>
        Plugin.LogThrottled("route planner " + what + " failed: " + ((e as TargetInvocationException)?.InnerException ?? e).Message);
}

/// <summary>
/// What a pick on the map asks of the Route Planner: each reads the planner's stops, changes the list
/// (<see cref="RouteEdit"/>) and hands it back, and returns a line saying what happened.
/// </summary>
internal static class RoutePicks
{
    private static readonly List<V3> pos = new List<V3>();
    private static readonly List<string> names = new List<string>();

    private const string NoPlanner = "The map plans no routes: load the Route Planner plugin for that";
    private const string NotReady = "The Route Planner isn't ready (sit in a ship's seat)";

    /// <summary>Null when the planner can take a change, else why not.</summary>
    private static string Blocked => PlayGuard.Blocked ? "Paused" : !PlannerLink.Loaded ? NoPlanner : !PlannerLink.Ready ? NotReady : null;

    /// <summary>A line for the map's key help, only while the planner is loaded and switched on: 0 mouse, 1 controller, 2 touch.</summary>
    public static string Help(int mode)
    {
        if (!PlannerLink.Active) return "";
        const string s = MapScene.Sep;
        string t = mode == 1 ? "RT destination" + s + "LT add / remove waypoint"
            : mode == 2 ? "Hold, let go: destination" + s + "TAP button: taps set the destination or waypoints" + s + "Drag a waypoint: move it"
            : "Shift+click destination" + s + "Shift+right-click add / remove waypoint" + s + "Drag a waypoint: move it" + s + "Right-click destination: clear"
              + (PlannerLink.CanRestoreDetours ? s + "R restore detours" : "");
        return "\nROUTE|" + t;
    }

    /// <summary>The planner has a route.</summary>
    public static bool HasRoute => PlannerLink.Loaded && PlannerLink.Stops(pos, names);

    /// <summary>The planner's route as it is drawn (for placing a point on its line), or null.</summary>
    public static V3[] Line => HasRoute && RouteHook.Current is ShownRoute r && r.Line.Count > 1 ? r.Line.ToArray() : null;

    private static string Done(string what, bool ok, string warning) =>
        !ok ? (string.IsNullOrEmpty(warning) ? "The Route Planner didn't take it" : warning) : string.IsNullOrEmpty(warning) ? what : what + " (" + warning + ")";

    private static string Hand(string what)
    {
        bool ok = PlannerLink.Set(names[names.Count - 1], pos, names, out var warning);
        return Done(what, ok, warning);
    }

    public static string SetDestination(string name, string kind, V3 p)
    {
        if (Blocked is string why) return why;
        if (kind == "Your ship") return "That's your ship";
        PlannerLink.Stops(pos, names);
        RouteEdit.SetDestination(pos, names, p, string.IsNullOrEmpty(name) ? RouteEdit.NextName(names) : name);
        return Hand("Destination: " + MapScene.ShortName(names[names.Count - 1]));
    }

    /// <summary>A point in space as the destination or a waypoint gets the next free "Waypoint N".</summary>
    public static string InsertWaypoint(string name, V3 p)
    {
        if (Blocked is string why) return why;
        if (!PlannerLink.Stops(pos, names)) return SetDestination(name, "Waypoint", p);
        if (pos.Count >= PlannerLink.MaxStops) return "The route is full (" + PlannerLink.MaxStops + " stops)";
        var ship = SidePreview.Snap.HasShip ? SidePreview.Snap.ShipPos : pos[0];
        string n = string.IsNullOrEmpty(name) ? RouteEdit.NextName(names) : name;
        if (RouteEdit.Insert(ship, pos, names, p, n, PlannerLink.MaxStops) < 0) return "Can't add a waypoint there";
        return Hand("Waypoint added: " + MapScene.ShortName(n));
    }

    /// <summary>
    /// The pilot's waypoint a pick on the map stands for, in the stops just read: the one at p, or (for a waypoint as
    /// drawn, which for a station or a place on a world is where the route passes, short of the place itself) the
    /// one of that name, the nearest if two share it. -1 when it is none of them.
    /// </summary>
    private static int Waypoint(string name, V3 p, bool drawn)
    {
        int i = RouteEdit.Find(pos, p);
        if (i >= 0) return i < pos.Count - 1 ? i : -1;
        if (!drawn || string.IsNullOrEmpty(name)) return -1;
        double best = double.MaxValue;
        for (int k = 0; k < pos.Count - 1; k++)
            if (names[k] == name && V3.Distance(pos[k], p) < best) { best = V3.Distance(pos[k], p); i = k; }
        return i;
    }

    /// <summary>Removes the pilot's waypoint the pick stands for; null when it is none of them.</summary>
    public static string RemoveWaypoint(string name, V3 p, bool drawn)
    {
        if (!PlannerLink.Loaded || !PlannerLink.Stops(pos, names)) return null;
        int i = Waypoint(name, p, drawn);
        if (i < 0) return null;
        if (Blocked is string why) return why;
        string n = names[i];
        RouteEdit.Remove(pos, names, i);
        return Hand("Waypoint removed: " + MapScene.ShortName(n));
    }

    /// <summary>The pilot's waypoint at p (as drawn), for a drag: its exact place in the planner's list.</summary>
    public static bool UserWaypoint(string name, V3 p, out V3 at)
    {
        at = p;
        if (Blocked != null || !PlannerLink.Stops(pos, names)) return false;
        int i = Waypoint(name, p, true);
        if (i < 0) return false;
        at = pos[i];
        return true;
    }

    public static string MoveWaypoint(V3 from, V3 to)
    {
        if (Blocked is string why) return why;
        if (!PlannerLink.Stops(pos, names)) return "No route";
        int i = RouteEdit.Find(pos, from);
        if (i < 0 || i >= pos.Count - 1) return "That waypoint is gone";
        pos[i] = to;
        return Hand("Moved " + MapScene.ShortName(names[i]) + " " + Fmt.Dist(V3.Distance(from, to)));
    }

    /// <summary>The destination is a point placed in space (it may be dragged); at = where the planner has it.</summary>
    public static bool OwnDestination(out V3 at)
    {
        at = default;
        if (Blocked != null || !PlannerLink.Stops(pos, names) || !RouteEdit.IsFree(names[names.Count - 1])) return false;
        at = pos[pos.Count - 1];
        return true;
    }

    public static string MoveDestination(V3 to)
    {
        if (Blocked is string why) return why;
        if (!PlannerLink.Stops(pos, names)) return "No route";
        var from = pos[pos.Count - 1];
        pos[pos.Count - 1] = to;
        return Hand("Moved the destination " + Fmt.Dist(V3.Distance(from, to)));
    }

    public static string ClearRoute()
    {
        if (PlayGuard.Blocked) return "Paused";
        if (!PlannerLink.Loaded) return NoPlanner;
        if (!PlannerLink.Stops(pos, names)) return "No route to clear";
        return PlannerLink.Clear() ? "Route cleared" : "The Route Planner didn't clear it";
    }

    public static string RemoveDetour(string name, V3 p)
    {
        if (Blocked is string why) return why;
        if (!PlannerLink.CanRemoveDetours) return "Detours are the Route Planner's: change them there";
        bool ok = PlannerLink.RemoveDetour(p, out var w);
        return Done("Detour removed: " + MapScene.ShortName(name) + (PlannerLink.CanRestoreDetours ? " (R brings detours back)" : ""), ok, w);
    }

    public static string RestoreDetours()
    {
        if (Blocked is string why) return why;
        if (!PlannerLink.CanRestoreDetours) return "Detours are the Route Planner's: change them there";
        bool ok = PlannerLink.RestoreDetours(out var w);
        return Done("Detours restored", ok, w);
    }

    public static string Bend(V3 legPoint, V3 to)
    {
        if (Blocked is string why) return why;
        bool ok = PlannerLink.Bend(legPoint, to, out var w);
        return Done("Leg bent " + Fmt.Dist(Math.Abs(to.Y - legPoint.Y)) + (to.Y >= legPoint.Y ? " up" : " down"), ok, w);
    }

    public static string Straighten(V3 bendPoint)
    {
        if (Blocked is string why) return why;
        if (!PlannerLink.CanStraighten) return "Bends are the Route Planner's: change them there";
        bool ok = PlannerLink.Straighten(bendPoint, out var w);
        return Done("Leg straightened", ok, w);
    }
}
