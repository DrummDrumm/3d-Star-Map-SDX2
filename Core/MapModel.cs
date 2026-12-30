using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>Everything the map shows that comes from the game this frame (the plugin fills it; tests make one up).</summary>
public sealed class MapSnapshot
{
    public bool HasShip;
    public string ShipName = "YOU";
    public V3 ShipPos, ShipVel;
    /// <summary>The way your cockpit (or you) face.</summary>
    public V3 ShipFwd;
    public bool InCockpit;
    /// <summary>The game's camera is in first person.</summary>
    public bool FirstPerson;
    /// <summary>Your faction's tag ("" = none) and the ship's SDX2 core class (Skiff with no core; "" = not a grid): the map's short name.</summary>
    public string FactionTag = "", ShipClass = "";

    /// <summary>Longest ship name the map labels; a longer one is shown as faction tag and core class.</summary>
    public const int MaxShipName = 20;
    /// <summary>On SDX2 a ship without a core is classed (and called) a Skiff.</summary>
    public const string Skiff = "Skiff";

    /// <summary>The ship's name for the map's label: as it is up to <see cref="MaxShipName"/> characters, else the faction
    /// tag and core class ("OPA Hauler", "OPA Skiff"); with no class (not a ship), the name cut short with "...".</summary>
    public static string ShortShipName(string name, string tag, string cls, int max = MaxShipName)
    {
        name = (name ?? "").Trim();
        if (name.Length <= max) return name;
        string s = ((tag ?? "").Trim() + " " + (cls ?? "").Trim()).Trim();
        if (s.Length > 0 && (cls ?? "").Trim().Length > 0) return s.Length <= max ? s : s.Substring(0, max - 3).TrimEnd() + "...";
        return name.Substring(0, max - 3).TrimEnd() + "...";
    }

    /// <summary>The class an SDX2 core block gives ("sdx_shipcoreHauler" → "Hauler", "…StationAdmin" → "Station Admin");
    /// the NoCore block is a Skiff; "" for a block that isn't a core.</summary>
    public static string CoreClass(string subtype)
    {
        const string p = "sdx_shipcore";
        if (subtype == null || !subtype.StartsWith(p, StringComparison.OrdinalIgnoreCase) || subtype.Length == p.Length) return "";
        var raw = subtype.Substring(p.Length);
        if (raw.Equals("NoCore", StringComparison.OrdinalIgnoreCase)) return Skiff;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < raw.Length; i++) { if (i > 0 && char.IsUpper(raw[i]) && char.IsLower(raw[i - 1])) sb.Append(' '); sb.Append(raw[i]); }
        return sb.ToString();
    }
    /// <summary>Your character's entity id (0 = none) and whether it's dead: a change means you respawned.</summary>
    public long CharacterId;
    public bool Dead;

    /// <summary>Flip and Burn: found and its API answered.</summary>
    public bool FnbReady;
    /// <summary>Flip and Burn's speed state for this grid ("HighSpeed", "Normal", ...), or "" when unknown.</summary>
    public string FnbState = "";
    /// <summary>The destination picked in F&amp;B's navigation list (null = none).</summary>
    public string FnbTargetName;
    public V3 FnbTarget;
    public readonly List<Marker> Gps = new List<Marker>();
    /// <summary>Where the ship has been since you took it (or since the world loaded).</summary>
    public readonly ShipTrail Trail = new ShipTrail();
    /// <summary>The ship's measured change of velocity, for the line ahead: is it braking, and how hard.</summary>
    public readonly ShipBurn Burn = new ShipBurn();
    /// <summary>Your own points of interest: the GPS points you named place.POI, shown on the HUD or not.</summary>
    public readonly List<Marker> Marked = new List<Marker>();
    /// <summary>The server's points of interest that aren't discovered stations (from SDX2's GameCore mod, the ones in the N list).</summary>
    public readonly List<Poi> Pois = new List<Poi>();
    public struct Poi { public string Name; public V3 Pos; public bool Unknown; }
    /// <summary>The server's territory zones (from SDX2's GameCore mod): spheres with an inner and an outer radius.</summary>
    public readonly List<Zone> Zones = new List<Zone>();
    /// <summary>The secure region you are in, as the server says (empty outside them).</summary>
    public string SecureHere = "";
    public struct Zone { public string Name; public V3 Pos; public double Inner, Outer; public bool Secure, Here, Hostile; public int Learned; }
    public struct Marker
    {
        public string Name; public V3 Pos; public MapColor Color;
    }
}

/// <summary>What can be shown or hidden (keys in the full-screen map, saved in the settings).</summary>
public sealed class MapOptions
{
    public bool Grid = true, Orbits = true, Sectors = true, Stations = true, Gps = true, Labels = true, Moons = true;
    /// <summary>The ship's trail (where it has been) and the line ahead (where its velocity takes it).</summary>
    public bool Trail = true;
}

/// <summary>Something on screen the mouse can point at.</summary>
public struct Pick
{
    public string Name, Kind, Detail; public V3 Pos; public float X, Y, R;
}
