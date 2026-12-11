using System;
using System.IO;

namespace SDX2_SystemMap;

/// <summary>
/// Housekeeping for the ships' own settings files (one .ini per ship name, in one folder): a ship's file is marked
/// used each time its settings are taken up, and files not used for <see cref="UnusedDays"/> days are deleted when
/// the plugin starts, so the folder doesn't grow without end. A ship whose file was removed starts again from the
/// set for all ships. Game-free so it can be tested.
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
    /// ago; returns how many. Nothing else is touched: no other file type, no subfolder. Never throws.
    /// </summary>
    public static int Purge(string dir, DateTime nowUtc, int days = UnusedDays)
    {
        int n = 0;
        try
        {
            if (string.IsNullOrEmpty(dir) || days <= 0 || !Directory.Exists(dir)) return 0;
            var cutoff = nowUtc.AddDays(-days);
            foreach (var f in Directory.GetFiles(dir, "*.ini", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (!f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue; // "*.ini" also matches ".ini~" style names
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
