using System;
using System.Collections.Generic;
using System.Text;

namespace SDX2_SystemMap;

/// <summary>
/// A controller binding as the settings file stores it: buttons joined by '+' (all held, the last one pressed new),
/// other ways to do the same after ',': "J06+J07" (RB + View), "J10,J01" (R3 or A), "RT", or "None" (unbound).
/// Buttons are the game's names J01..J16 and the triggers LT / RT. LB and RB must be held exactly as the binding has
/// them (so R3 and LB+RB+R3 are two bindings). Game-free so it can be tested.
/// </summary>
public sealed class PadCombo
{
    /// <summary>Each way to fire it: its buttons, the one pressed new last.</summary>
    public readonly List<string[]> Ways = new List<string[]>();
    public bool IsNone => Ways.Count == 0;
    public static PadCombo None => new PadCombo();

    public const string LB = "J05", RB = "J06";

    private static readonly string[,] Names =
    {
        { "J01", "A" }, { "J02", "B" }, { "J03", "X" }, { "J04", "Y" }, { "J05", "LB" }, { "J06", "RB" }, { "J07", "View" },
        { "J08", "Menu" }, { "J09", "L3" }, { "J10", "R3" }, { "LT", "LT" }, { "RT", "RT" },
    };

    /// <summary>A button's name on an Xbox pad: J01 → "A", J13 → "Button 13".</summary>
    public static string ButtonName(string b)
    {
        for (int i = 0; i < Names.GetLength(0); i++) if (Names[i, 0] == b) return Names[i, 1];
        return b != null && b.Length == 3 && b[0] == 'J' ? "Button " + int.Parse(b.Substring(1)) : b ?? "";
    }

    /// <summary>J01..J16, LT, RT, or an Xbox name ("A", "rb", "View", "Select", "Back", "Start"); null if none of those.</summary>
    public static string Button(string s)
    {
        s = (s ?? "").Trim();
        if (s.Equals("LT", StringComparison.OrdinalIgnoreCase)) return "LT";
        if (s.Equals("RT", StringComparison.OrdinalIgnoreCase)) return "RT";
        if (s.Length >= 2 && (s[0] == 'J' || s[0] == 'j') && int.TryParse(s.Substring(1), out int n) && n >= 1 && n <= 16) return "J" + n.ToString("00");
        if (s.Equals("Select", StringComparison.OrdinalIgnoreCase) || s.Equals("Back", StringComparison.OrdinalIgnoreCase)) return "J07";
        if (s.Equals("Start", StringComparison.OrdinalIgnoreCase)) return "J08";
        for (int i = 0; i < Names.GetLength(0); i++) if (Names[i, 1].Equals(s, StringComparison.OrdinalIgnoreCase)) return Names[i, 0];
        return null;
    }

    /// <summary>Reads "J06+J07,J01" or "RB+View or A"; a way with an unknown button is left out; nothing usable is None.</summary>
    public static PadCombo Parse(string text)
    {
        var c = new PadCombo();
        if (string.IsNullOrWhiteSpace(text)) return c;
        foreach (var way in text.Replace(" or ", ",").Split(','))
        {
            var parts = new List<string>();
            bool bad = false;
            foreach (var p in way.Split('+'))
            {
                if (p.Trim().Length == 0) continue;
                var b = Button(p);
                if (b == null) { bad = true; break; }
                if (!parts.Contains(b)) parts.Add(b);
            }
            if (bad || parts.Count == 0) continue;
            var arr = parts.ToArray();
            if (!c.Ways.Exists(w => Same(w, arr))) c.Ways.Add(arr);
        }
        return c;
    }

    /// <summary>One way from the buttons held (held, in any order) and the one just pressed: LB, RB first, then the rest.</summary>
    public static PadCombo Of(IEnumerable<string> held, string pressed)
    {
        var parts = new List<string>();
        foreach (var b in new[] { LB, RB }) foreach (var h in held) if (h == b && b != pressed && !parts.Contains(b)) parts.Add(b);
        foreach (var h in held) if (h != pressed && !parts.Contains(h)) parts.Add(h);
        if (pressed != null) parts.Add(pressed);
        var c = new PadCombo();
        if (parts.Count > 0) c.Ways.Add(parts.ToArray());
        return c;
    }

    private static bool Same(string[] a, string[] b)
    {
        if (a.Length != b.Length || a[a.Length - 1] != b[b.Length - 1]) return false;
        foreach (var x in a) if (Array.IndexOf(b, x) < 0) return false;
        return true;
    }

    /// <summary>Fires on any of the same ways (each one's buttons, the same last).</summary>
    public bool Overlaps(PadCombo o)
    {
        foreach (var a in Ways) foreach (var b in o.Ways) if (Same(a, b)) return true;
        return false;
    }

    /// <summary>The settings-file form: "J06+J07,J01", or "None".</summary>
    public override string ToString() => IsNone ? "None" : Join(",", "+", s => s);

    /// <summary>For the screen: "RB+View or A", or "unbound".</summary>
    public string Display => IsNone ? "unbound" : Join(" or ", "+", ButtonName);

    private string Join(string ways, string plus, Func<string, string> name)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Ways.Count; i++)
        {
            if (i > 0) sb.Append(ways);
            for (int k = 0; k < Ways[i].Length; k++) { if (k > 0) sb.Append(plus); sb.Append(name(Ways[i][k])); }
        }
        return sb.ToString();
    }
}
