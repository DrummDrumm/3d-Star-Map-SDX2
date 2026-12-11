using System;
using System.IO;

namespace SDX2_SystemMap;

/// <summary>
/// Housekeeping for the ships' own settings files (one .ini per ship name, in one folder): a ship's file is marked
/// used each time its settings are taken up, and files last used <see cref="UnusedDays"/> days or more before the
/// most recently used one are deleted when the plugin starts, so the folder doesn't grow without end. The age is
/// measured against the newest file, not today's date, so time away from the game doesn't count: after a long break
/// nothing is removed until a ship has been used again. A ship whose file was removed starts again from the set for
/// all ships. Game-free so it can be tested.
/// </summary>
public static class ShipFiles
{
    public const int UnusedDays = 30;

    /// <summary>Marks a ship's file as used now (its last-write time is what counts as last use).</summary>
    public static void Touch(string path, DateTime nowUtc)
    {
        try { if (File.Exists(path)) File.SetLastWriteTimeUtc(path, nowUtc); } catch { }
    }

    /// <summary>
    /// Deletes the .ini files directly in <paramref name="dir"/> last used more than <paramref name="days"/> days
    /// before the most recently used one; returns how many. The newest file is always kept. Nothing else is touched:
    /// no other file type, no subfolder. Never throws.
    /// </summary>
    public static int Purge(string dir, int days = UnusedDays)
    {
        int n = 0;
        try
        {
            if (string.IsNullOrEmpty(dir) || days <= 0 || !Directory.Exists(dir)) return 0;
            var files = new System.Collections.Generic.List<string>();
            var newest = DateTime.MinValue;
            foreach (var f in Directory.GetFiles(dir, "*.ini", SearchOption.TopDirectoryOnly))
            {
                if (!f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue; // "*.ini" also matches ".ini~" style names
                files.Add(f);
                try { var t = File.GetLastWriteTimeUtc(f); if (t > newest) newest = t; } catch { }
            }
            if (files.Count < 2 || newest == DateTime.MinValue) return 0;
            var cutoff = newest.AddDays(-days);
            foreach (var f in files)
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(f) >= cutoff) continue;
                    File.Delete(f);
                    n++;
                }
                catch { }
            }
        }
        catch { }
        return n;
    }
}
