using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>
/// Changes to a route's stops (the pilot's waypoints in order, then the destination) made by picks on the map.
/// The map plans nothing: it takes the stops the Route Planner has, changes the list here and hands it back.
/// Game-free so it can be tested.
/// </summary>
public static class RouteEdit
{
    /// <summary>How near (m) a point on the map must be to a stop to be that stop.</summary>
    public const double MatchTol = 5;
    /// <summary>The name of a point placed in space (not a world, station or GPS point): such a stop may be dragged.</summary>
    public const string FreePrefix = "Waypoint ";

    /// <summary>The stop at p (within tol), or -1.</summary>
    public static int Find(IList<V3> stops, V3 p, double tol = MatchTol)
    {
        int best = -1; double bestD = tol;
        for (int i = 0; i < stops.Count; i++)
        {
            double d = V3.Distance(stops[i], p);
            if (d <= bestD) { bestD = d; best = i; }
        }
        return best;
    }

    /// <summary>A point placed in space by the map, not a named place.</summary>
    public static bool IsFree(string name) =>
        name != null && name.StartsWith(FreePrefix, StringComparison.Ordinal) && int.TryParse(name.Substring(FreePrefix.Length), out _);

    /// <summary>"Waypoint N" with the lowest N no stop has yet.</summary>
    public static string NextName(IList<string> names)
    {
        for (int n = 1; ; n++)
        {
            string s = FreePrefix + n;
            bool used = false;
            foreach (var x in names) if (x == s) { used = true; break; }
            if (!used) return s;
        }
    }

    /// <summary>The destination becomes pos: the last stop is replaced (the waypoints stay), or it is the first stop.</summary>
    public static void SetDestination(List<V3> stops, List<string> names, V3 pos, string name)
    {
        if (stops.Count == 0) { stops.Add(pos); names.Add(name); return; }
        // a waypoint made the destination is no longer a waypoint too
        int was = Find(stops, pos);
        if (was >= 0 && was < stops.Count - 1) { stops.RemoveAt(was); names.RemoveAt(was); }
        stops[stops.Count - 1] = pos; names[names.Count - 1] = name;
    }

    /// <summary>
    /// A new waypoint at pos, put into the leg of ship → waypoints → destination where it adds the least distance.
    /// Returns its index, or -1 when there is no destination yet or the route is full.
    /// </summary>
    public static int Insert(V3 ship, List<V3> stops, List<string> names, V3 pos, string name, int max)
    {
        if (stops.Count == 0 || stops.Count >= max) return -1;
        var chain = new List<V3>(stops.Count + 1) { ship };
        chain.AddRange(stops);
        int at = RouteClick.InsertIndex(chain, pos);
        stops.Insert(at, pos); names.Insert(at, name);
        return at;
    }

    /// <summary>Takes stop i out. Removing the destination makes the last waypoint the destination.</summary>
    public static bool Remove(List<V3> stops, List<string> names, int i)
    {
        if (i < 0 || i >= stops.Count) return false;
        stops.RemoveAt(i); names.RemoveAt(i);
        return true;
    }
}
