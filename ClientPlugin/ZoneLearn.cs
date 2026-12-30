using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using VRage.FileSystem;

namespace SDX2_SystemMap;

/// <summary>
/// Secure regions the server names but sends no shape for (a corporation's space round its station, such as Tycho's):
/// learnt by flying. Each time the server says you crossed into or out of one, the crossing point's distance from the
/// nearest station you know becomes a radius sample. Kept in your own Storage folder only: the station by name and the
/// radius, no coordinates.
/// </summary>
internal static class ZoneLearn
{
    private sealed class Entry { public string Station; public double Sum; public int Count; }
    private static readonly Dictionary<string, Entry> learned = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    private static bool loaded, hadPrev;
    private static string prevRegion = "";
    private static V3 prevPos;
    private const double MaxStep = 200e3, MaxStationDist = 3000e3;

    private static string FilePath => Path.Combine(MyFileSystem.UserDataPath ?? "", "Storage", "SDX2_SystemMap_Zones.txt");

    /// <summary>The nation zones have their shape from the server; only the others are learnt.</summary>
    public static bool Learnable(string region) => !string.IsNullOrEmpty(region)
        && region.IndexOf("High Sec", StringComparison.OrdinalIgnoreCase) < 0 && region.IndexOf("Low Sec", StringComparison.OrdinalIgnoreCase) < 0;

    public static void Reset() { hadPrev = false; prevRegion = ""; }

    /// <summary>Call once a second with the region you are in ("" outside all) and where you are.</summary>
    public static void Track(string region, bool hasPos, V3 pos)
    {
        Load();
        region = region ?? "";
        if (!hasPos) { hadPrev = false; return; }
        if (hadPrev && region != prevRegion && V3.Distance(prevPos, pos) < MaxStep)
        {
            var at = V3.Lerp(prevPos, pos, 0.5);
            if (Learnable(region)) Sample(region, at);
            if (Learnable(prevRegion)) Sample(prevRegion, at);
        }
        hadPrev = true; prevRegion = region; prevPos = pos;
    }

    private static void Sample(string region, V3 at)
    {
        learned.TryGetValue(region, out var e);
        SystemData.Station st = e != null ? Find(e.Station) : null;
        if (st == null) st = SystemData.StationNear(at, MaxStationDist);
        if (st == null) { Plugin.Log("crossed " + region + " with no known station near: not learnt"); return; }
        if (e == null || !string.Equals(e.Station, st.Name, StringComparison.OrdinalIgnoreCase)) learned[region] = e = new Entry { Station = st.Name };
        e.Sum += V3.Distance(st.Pos, at); e.Count++;
        Plugin.Log("learnt " + region + " round " + st.Name + ": " + Math.Round(e.Sum / e.Count / 1000) + " km from " + e.Count + " crossing(s)");
        Save();
    }

    private static SystemData.Station Find(string name)
    {
        foreach (var s in SystemData.Stations) if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }

    /// <summary>The learnt zones round stations you know.</summary>
    public static void AddTo(List<MapSnapshot.Zone> zones, string here)
    {
        Load();
        foreach (var kv in learned)
        {
            var st = Find(kv.Value.Station);
            if (st == null || kv.Value.Count == 0) continue;
            zones.Add(new MapSnapshot.Zone { Name = kv.Key, Pos = st.Pos, Outer = kv.Value.Sum / kv.Value.Count, Learned = kv.Value.Count, Here = string.Equals(kv.Key, here, StringComparison.OrdinalIgnoreCase) });
        }
    }

    private static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var p = line.Split('\t');
                if (p.Length < 4 || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var sum) || !int.TryParse(p[3], out var n)) continue;
                learned[p[0]] = new Entry { Station = p[1], Sum = sum, Count = n };
            }
        }
        catch (Exception e) { Plugin.Log("can't read learnt zones: " + e.Message); }
    }

    private static void Save()
    {
        try
        {
            var lines = new List<string>();
            foreach (var kv in learned) lines.Add(kv.Key + "\t" + kv.Value.Station + "\t" + kv.Value.Sum.ToString("R", CultureInfo.InvariantCulture) + "\t" + kv.Value.Count);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, lines);
        }
        catch (Exception e) { Plugin.Log("can't save learnt zones: " + e.Message); }
    }
}
