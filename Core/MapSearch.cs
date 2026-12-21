using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>
/// The full map's search: the worlds, moons, sectors, asteroid fields, stations and GPS points whose name has the
/// typed text in it, best matches first. Game-free so it can be tested.
/// </summary>
public static class MapSearch
{
    public struct Hit
    {
        public string Name, Kind; public V3 Pos;
        /// <summary>How far away the view goes to show it.</summary>
        public double View;
    }

    private static readonly List<(Hit Hit, int Rank)> found = new List<(Hit, int)>();

    /// <summary>Up to max places whose name has query in it (any case): a name that is the query first, then those
    /// starting with it, then a word starting with it, then any; nearer the ship first among equals.</summary>
    public static List<Hit> Find(string query, MapSnapshot snap, int max)
    {
        var list = new List<Hit>();
        query = (query ?? "").Trim();
        if (query.Length == 0) return list;
        found.Clear();
        foreach (var w in SystemData.Worlds)
        {
            if (w.IsObstacle || w.IsField) continue;
            Add(query, w.Name, w.IsStar ? "Star" : w.IsPlanet ? "World" : w.IsAsteroid ? "Asteroid" : "Moon", w.Pos, Math.Max(w.Radius * 18, 6e5));
        }
        foreach (var s in SystemData.Sectors)
            Add(query, s.Name, s.Name == "Trojans" || s.Name == "Greeks" ? MapScene.FieldKind : "Sector " + s.Dx, s.Center, s.Radius * 3.2);
        Add(query, "The Belt", MapScene.BeltKind, SystemData.Belt.Center, SystemData.Belt.Minor * 8);
        foreach (var s in SystemData.Stations) Add(query, s.Name, "Station", s.Pos, 3e5);
        if (snap != null)
        {
            foreach (var p in snap.Pois) Add(query, p.Name, "Point of interest", p.Pos, 3e5);
            foreach (var m in snap.Marked) Add(query, m.Name, "Your point of interest", m.Pos, 3e5);
            foreach (var m in snap.Gps) Add(query, m.Name, "GPS", m.Pos, 3e5);
        }
        var ship = snap != null && snap.HasShip ? snap.ShipPos : (V3?)null;
        found.Sort((a, b) =>
        {
            if (a.Rank != b.Rank) return a.Rank.CompareTo(b.Rank);
            if (ship is V3 s) return V3.Distance(a.Hit.Pos, s).CompareTo(V3.Distance(b.Hit.Pos, s));
            return string.Compare(a.Hit.Name, b.Hit.Name, StringComparison.OrdinalIgnoreCase);
        });
        // one entry per place: a GPS point on a station is the station already
        foreach (var f in found)
        {
            if (list.Count >= max) break;
            if (list.Exists(h => string.Equals(h.Name, f.Hit.Name, StringComparison.OrdinalIgnoreCase) && V3.Distance(h.Pos, f.Hit.Pos) < 20e3)) continue;
            list.Add(f.Hit);
        }
        return list;
    }

    /// <summary>0 the whole name, 1 its start, 2 a word's start, 3 anywhere; -1 not in it.</summary>
    public static int Rank(string query, string name)
    {
        if (string.IsNullOrEmpty(name)) return -1;
        int i = name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return -1;
        if (i == 0) return name.Length == query.Length ? 0 : 1;
        for (int k = i; k >= 0; k = k + 1 < name.Length ? name.IndexOf(query, k + 1, StringComparison.OrdinalIgnoreCase) : -1)
            if (!char.IsLetterOrDigit(name[k - 1])) return 2;
        return 3;
    }

    private static void Add(string query, string name, string kind, V3 pos, double view)
    {
        int r = Rank(query, name);
        if (r >= 0) found.Add((new Hit { Name = name, Kind = kind, Pos = pos, View = view }, r));
    }
}
