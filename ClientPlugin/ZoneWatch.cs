using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.World;

namespace SDX2_SystemMap;

/// <summary>
/// The territory zones and secure regions SDX2's GameCore mod (workshop 3580646967) holds for you, as the server sends
/// them: Session.ClientTerritoryZones (centre, inner and outer radius per zone) and Session.ClientSecureRegions (the
/// regions' names, and the one you are in). A zone whose territory is a secure region is drawn as one. Read only, as
/// <see cref="PoiWatch"/>; nothing is asked of the server.
/// </summary>
internal static class ZoneWatch
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static bool found, failed;
    private static double nextSearch;
    private static FieldInfo zonesField, regionsField;
    private static string lastSeen = "";

    public static void Reset() { ZoneLearn.Reset(); lastSeen = ""; found = false; failed = false; nextSearch = 0; }

    /// <summary>Fills <paramref name="zones"/>; returns the name of the secure region you are in, or "".</summary>
    public static string Read(double now, List<MapSnapshot.Zone> zones, bool hasPos, V3 shipPos)
    {
        zones.Clear();
        try
        {
            if (!found && !failed && now >= nextSearch && MyScriptManager.Static != null)
            {
                nextSearch = now + 5;
                foreach (var asm in MyScriptManager.Static.Scripts.Values)
                {
                    var t = asm.GetType("GameCore.Session", false);
                    zonesField = t?.GetField("ClientTerritoryZones", Any);
                    if (zonesField == null) continue;
                    regionsField = t.GetField("ClientSecureRegions", Any);
                    found = true;
                    Plugin.Log("GameCore territory zones found in " + asm.GetName().Name);
                    break;
                }
            }
            if (!found) return "";
            // secure regions: territory id → name, and the one you are in
            var names = new Dictionary<string, string>();
            string here = "", hereId = "";
            var regions = regionsField?.GetValue(null);
            if (regions != null)
            {
                if (Get(Get(regions, "Domain"), "Entities") is IEnumerable rows)
                    foreach (var r in rows)
                    {
                        if (r == null) continue;
                        string id = Get(r, "TerritoryId") as string, name = Get(r, "Name") as string;
                        if (!string.IsNullOrEmpty(id)) names[id] = string.IsNullOrEmpty(name) ? id : name;
                    }
                var cur = Get(regions, "CurrentRegion");
                if (cur != null) { hereId = Get(cur, "TerritoryId") as string ?? ""; here = Get(cur, "Name") as string ?? hereId; }
            }
            if (Get(zonesField.GetValue(null), "Zones") is IEnumerable all)
                foreach (var z in all)
                {
                    if (z == null) continue;
                    string tid = Get(z, "TerritoryId") as string ?? "", zid = Get(z, "ZoneId") as string ?? "";
                    bool secure = names.TryGetValue(tid, out var rn);
                    var pos = new V3((double)Get(z, "X"), (double)Get(z, "Y"), (double)Get(z, "Z"));
                    double outer = (double)Get(z, "OuterRadius");
                    // the server's zones are the nations' high-security space (the rest of a nation's sector is low security)
                    string where = NearestWorld(pos, outer);
                    zones.Add(new MapSnapshot.Zone
                    {
                        Name = secure && rn.IndexOf("High", StringComparison.OrdinalIgnoreCase) >= 0 ? rn : (where != null ? where + " high security" : secure ? rn : (string.IsNullOrEmpty(zid) ? tid : zid)),
                        Pos = pos,
                        Inner = (double)Get(z, "InnerRadius"),
                        Outer = outer,
                        Secure = true,
                        Here = secure && tid == hereId,
                    });
                }
            int fromServer = zones.Count;
            foreach (var h in FlipAndBurnLink.HostileZones())
            {
                bool dup = false; // the server already sent this zone: mark it hostile instead of drawing it twice
                for (int i = 0; i < fromServer; i++)
                    if (V3.Distance(zones[i].Pos, h.Pos) < 0.2 * Math.Max(h.Radius, zones[i].Outer)) { var s = zones[i]; s.Hostile = true; zones[i] = s; dup = true; }
                if (dup) continue;
                string where = NearestWorld(h.Pos, h.Radius);
                zones.Add(new MapSnapshot.Zone { Name = (h.Tag.Length > 0 ? h.Tag + " high security" : "High security") + (where != null ? " (" + where + ")" : ""), Pos = h.Pos, Outer = h.Radius, Hostile = true });
            }
            ZoneLearn.Track(here, hasPos, shipPos);
            ZoneLearn.AddTo(zones, here);
            string seen = zones.Count + " zones (" + string.Join(", ", zones.ConvertAll(q => q.Name + " " + Math.Round(q.Outer / 1000) + " km")) + "), " + names.Count + " secure regions" + (here.Length > 0 ? ", in " + here : "");
            if (seen != lastSeen) { lastSeen = seen; Plugin.Log("GameCore territory data: " + seen + (names.Count > 0 ? " (" + string.Join(", ", names.Values) + ")" : "")); }
            return here;
        }
        catch (Exception e)
        {
            zones.Clear();
            if (e is NullReferenceException || e is InvalidCastException) { failed = true; found = false; Plugin.Log("GameCore's zone data has changed: no zones on the map"); }
            else Plugin.LogThrottled("zone read failed: " + (e.InnerException ?? e).Message);
            return "";
        }
    }

    /// <summary>The world a zone is around: the nearest one inside its sphere, or null.</summary>
    private static string NearestWorld(V3 pos, double radius)
    {
        string best = null; double bd = radius;
        foreach (var w in SystemData.Worlds)
        {
            double d = V3.Distance(w.Pos, pos);
            if (d < bd) { bd = d; best = w.Name; }
        }
        return best;
    }

    private static object Get(object o, string name)
    {
        if (o == null) return null;
        var t = o.GetType();
        var f = t.GetField(name, Any);
        if (f != null) return f.GetValue(o);
        return t.GetProperty(name, Any)?.GetValue(o);
    }
}
