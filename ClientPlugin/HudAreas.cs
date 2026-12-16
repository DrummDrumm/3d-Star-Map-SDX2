using System;
using System.Collections.Generic;
using VRage;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>
/// The map's side of the shared HUD areas (<see cref="HudAreasApi"/>): tells the other Protogen Systems plugins where the
/// map draws on the HUD, and reads where they draw, so each settings window can show the others' panels as outlines and
/// the player can keep them apart. The plugins meet in the AppDomain, so it works in the main menu too.
/// </summary>
internal static class HudAreas
{
    private static HudAreasApi api;
    private static readonly List<MyTuple<string, Vector4, bool>> mine = new List<MyTuple<string, Vector4, bool>>();
    private static readonly List<MyTuple<string, Vector4, bool>> temporary = new List<MyTuple<string, Vector4, bool>>();
    private static readonly List<MyTuple<string, string, Vector4, bool, string, bool>> none = new List<MyTuple<string, string, Vector4, bool, string, bool>>();

    public static void Load()
    {
        try { api = new HudAreasApi("3D Star Map", Mine, "3D Star Map settings (" + Binds.Settings.Display + ")", Temporary, Move); api.Load(); }
        catch (Exception e) { api = null; Plugin.Log("HUD areas: not shared with the other plugins: " + e.Message); }
        try { HudAreasVanilla.Load(); } catch (Exception e) { Plugin.Log("HUD areas: the game's own HUD isn't listed: " + e.Message); }
    }

    /// <summary>Another plugin (Virtual Displays' HUD tab) moves or resizes one of the map's areas. Never throws.</summary>
    private static void Move(string name, Vector4 rect)
    {
        try { SidePreview.MoveArea(name, rect); } catch (Exception e) { Plugin.LogThrottled("HUD areas: move failed: " + e.Message); }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
    }

    /// <summary>The map's own areas now: (name, rect as fractions of the display, drawn right now). Never throws.</summary>
    public static List<MyTuple<string, Vector4, bool>> Mine()
    {
        mine.Clear();
        try { SidePreview.HudAreas(mine, false); } catch { mine.Clear(); }
        return mine;
    }

    /// <summary>What the map only shows for a while (the destination view), at its place even while it isn't up. Never throws.</summary>
    public static List<MyTuple<string, Vector4, bool>> Temporary()
    {
        temporary.Clear();
        try { SidePreview.HudAreas(temporary, true); } catch { temporary.Clear(); }
        return temporary;
    }

    private static readonly List<Box> taken = new List<Box>();
    private static readonly List<Box> noBoxes = new List<Box>();
    private static double takenAt = double.MinValue;

    /// <summary>
    /// Where the other plugins draw on the HUD right now, in pixels, for the map's windows to keep clear of (off with the
    /// setting: none). Not the game's own HUD, which the windows' places already allow for, and not what fills the screen.
    /// Asked a few times a second, not every frame.
    /// </summary>
    public static List<Box> Taken(float w, float h)
    {
        if (!Plugin.Settings.AvoidPanels || w <= 0 || h <= 0) return noBoxes;
        double now = Plugin.Now;
        if (now - takenAt < 0.25 && now >= takenAt) return taken;
        takenAt = now;
        taken.Clear(); gameHud.Clear();
        foreach (var a in Others())
        {
            var r = a.Item3;
            if (!a.Item4 || r.Z <= 0 || r.W <= 0 || r.Z * r.W > 0.9f) continue;
            if (a.Item1 != HudAreasVanilla.Owner) taken.Add(new Box(r.X * w, r.Y * h, r.Z * w, r.W * h));
            else if (a.Item2 != "Chat") gameHud.Add(new Box(r.X * w, r.Y * h, r.Z * w, r.W * h)); // (the chat's box is mostly empty)
        }
        return taken;
    }

    private static readonly List<Box> gameHud = new List<Box>();

    /// <summary>The game's own HUD parts drawn right now, in pixels: what a window that has to move aside also keeps off.</summary>
    public static List<Box> GameHud(float w, float h)
    {
        Taken(w, h);
        return Plugin.Settings.AvoidPanels ? gameHud : noBoxes;
    }

    /// <summary>The other plugins' areas now: (owner, name, rect, drawn right now, where the player moves it or "", temporary).</summary>
    public static List<MyTuple<string, string, Vector4, bool, string, bool>> Others()
    {
        try { return api?.Others() ?? none; } catch { return none; }
    }
}
