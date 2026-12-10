using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>
/// A route another plugin hands the map to draw. The map plans nothing: it draws the line and the points as given.
/// The other plugin sets it with <c>AppDomain.CurrentDomain.SetData("Protogen.SystemMap.Route", object[])</c>, or null
/// to clear. Primitives only, so the two plugins share no types:
/// <list type="bullet">
/// <item>[0] int version = 1</item>
/// <item>[1] string owner (the plugin's name)</item>
/// <item>[2] string title (the destination's name)</item>
/// <item>[3] double[] line: x, y, z triples in world metres, in flight order from the ship</item>
/// <item>[4] object[] points, each object[] { double x, double y, double z, string label, int kind }</item>
/// <item>[5] long stamp: DateTime.UtcNow.Ticks when it was set. Older than <see cref="StaleSeconds"/>: not drawn.</item>
/// </list>
/// </summary>
public sealed class ShownRoute
{
    public const string Key = "Protogen.SystemMap.Route";
    public const int Version = 1;
    public const double StaleSeconds = 5;
    public const int MaxLine = 4000, MaxPoints = 200;
    /// <summary>Point kinds.</summary>
    public const int Waypoint = 0, Detour = 1, Flip = 2, Stop = 3, Bend = 4;

    public string Owner = "", Title = "";
    public readonly List<V3> Line = new List<V3>();
    public readonly List<Point> Points = new List<Point>();
    public struct Point { public V3 Pos; public string Label; public int Kind; }

    /// <summary>Reads what was handed over; null when there is nothing, it is of another version, malformed or stale.</summary>
    public static ShownRoute Read(object data, long nowTicks)
    {
        try
        {
            if (!(data is object[] r) || r.Length < 6) return null;
            if (!(r[0] is int v) || v != Version) return null;
            if (!(r[5] is long stamp) || (nowTicks - stamp) / (double)TimeSpan.TicksPerSecond > StaleSeconds) return null;
            if (!(r[3] is double[] line) || line.Length < 6) return null;
            var s = new ShownRoute { Owner = Text(r[1] as string, 40), Title = Text(r[2] as string, 60) };
            int n = Math.Min(line.Length / 3, MaxLine);
            for (int i = 0; i < n; i++)
            {
                var p = new V3(line[i * 3], line[i * 3 + 1], line[i * 3 + 2]);
                if (!Finite(p)) return null;
                s.Line.Add(p);
            }
            if (r[4] is object[] pts)
                foreach (var o in pts)
                {
                    if (s.Points.Count >= MaxPoints) break;
                    if (!(o is object[] q) || q.Length < 5 || !(q[0] is double x) || !(q[1] is double y) || !(q[2] is double z)) continue;
                    var p = new V3(x, y, z);
                    if (!Finite(p)) continue;
                    s.Points.Add(new Point { Pos = p, Label = Text(q[3] as string, 40), Kind = q[4] is int k ? k : Waypoint });
                }
            return s;
        }
        catch { return null; }
    }

    private static bool Finite(V3 p) => !(double.IsNaN(p.X + p.Y + p.Z) || double.IsInfinity(p.X + p.Y + p.Z));

    /// <summary>Another plugin's text, kept short and on one line.</summary>
    private static string Text(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char ch in s) { if (sb.Length >= max) break; sb.Append(char.IsControl(ch) ? ' ' : ch); }
        return sb.ToString().Trim();
    }
}
