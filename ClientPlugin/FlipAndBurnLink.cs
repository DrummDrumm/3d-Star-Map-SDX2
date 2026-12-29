using System;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using HarmonyLib;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>
/// The link to SDX2's Flip and Burn mod (workshop 2832248541).
///  - Its public mod API (channel 9806650): true high-speed velocity, whether the N list is open.
///  - Read-only reflection for what the API doesn't offer: the destination picked in the N list (Hud._selection),
///    whether its search box has focus, and the grid's speed state.
/// Nothing is written to Flip and Burn: no destination, point or setting. The plugin closes the N list when the full
/// map opens (as pressing N does), and moves Flip and Burn's marker labels off the map's own boxes (<see cref="ModLabels"/>).
/// </summary>
internal static class FlipAndBurnLink
{
    private const long Channel = 9806650;
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static bool registered;
    public static bool ApiReady { get; private set; }
    private static Func<IMyCubeGrid, Vector3D> getVelocity;
    private static Func<bool> isNavMenuOpen;
    private static Action<bool, bool> setNavMenuOpen;

    // reflection (found once the mod's scripts are loaded)
    private static bool found;
    private static double nextSearch;
    private static FieldInfo sessionHud, hudSelection, hudNavMenu, sessionTerritories, clientHostile, zoneVolume, zoneFaction;
    private static PropertyInfo menuSearching;
    private static MethodInfo getAs;
    private static Type speedControllerType;

    public static bool Found => found;

    public static void Load()
    {
        if (registered || MyAPIGateway.Utilities == null) return;
        registered = true;
        utilities = MyAPIGateway.Utilities;
        utilities.RegisterMessageHandler(Channel, OnMessage);
        utilities.SendModMessage(Channel, "init");
    }

    // MyAPIGateway.Utilities is cleared when a world closes, but the object behind it lives on: unregister on the one
    // the handler was registered on, or it stays there and the next world gets a second one
    private static IMyUtilities utilities;

    public static void Unload()
    {
        if (registered) try { utilities?.UnregisterMessageHandler(Channel, OnMessage); } catch { }
        utilities = null;
        registered = false; ApiReady = false; found = false; nextSearch = 0;
        sessionTerritories = clientHostile = zoneVolume = zoneFaction = null; // mods are recompiled per world
        getVelocity = null; isNavMenuOpen = null; setNavMenuOpen = null;
    }

    private static void OnMessage(object obj)
    {
        if (ApiReady || !(obj is Dictionary<string, Delegate> d)) return;
        try
        {
            getVelocity = d.TryGetValue("GetVelocity", out var a) ? a as Func<IMyCubeGrid, Vector3D> : null;
            isNavMenuOpen = d.TryGetValue("IsNavMenuOpen", out var b) ? b as Func<bool> : null;
            setNavMenuOpen = d.TryGetValue("SetNavMenuOpen", out var c) ? c as Action<bool, bool> : null;
            ApiReady = true;
            Plugin.Log("Flip and Burn API connected");
        }
        catch (Exception e) { Plugin.Log("Flip and Burn API failed: " + e.Message); }
    }

    /// <summary>Looks for the F&amp;B scripts every few seconds until found (mods compile while the world loads).</summary>
    public static void Search(double now)
    {
        if (found || now < nextSearch || MyScriptManager.Static == null) return;
        nextSearch = now + 5;
        try
        {
            foreach (var asm in MyScriptManager.Static.Scripts.Values)
            {
                var hud = asm.GetType("FlipAndBurn.Hud", false);
                var session = asm.GetType("FlipAndBurn.Session", false);
                if (hud == null || session == null) continue; // other mods carry copies of F&B's API in the same namespace
                hudSelection = hud.GetField("_selection", Any);
                sessionHud = session.GetField("Hud", Any);
                if (hudSelection == null || sessionHud == null) continue;
                hudNavMenu = hud.GetField("_navMenu", Any);
                sessionTerritories = session.GetField("Territories", Any);
                clientHostile = zoneVolume = zoneFaction = null;
                menuSearching = asm.GetType("FlipAndBurn.NavigationMenu", false)?.GetProperty("Searching", Any);
                speedControllerType = asm.GetType("FlipAndBurn.SpeedController", false);
                try
                {
                    foreach (var m in typeof(MyComponentBase).GetMethods())
                        if (speedControllerType != null && m.Name == "GetAs" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0) { getAs = m.MakeGenericMethod(speedControllerType); break; }
                }
                catch (Exception e) { Plugin.Log("Flip and Burn speed state unavailable: " + e.Message); }
                ModLabels.Patch(asm);
                found = true;
                Plugin.Log("Flip and Burn found in " + asm.GetName().Name);
                return;
            }
        }
        catch (Exception e) { Plugin.Log("Flip and Burn search failed: " + e.Message); }
    }

    private static object Hud => found ? sessionHud.GetValue(null) : null;

    /// <summary>
    /// The zones Flip and Burn counts as hostile to you (Session.Territories.ClientHostile): faction tag, centre and
    /// radius. Read only. Flip and Burn reorders its list while drawing, so the result is sorted by tag and position.
    /// </summary>
    public static List<(string Tag, V3 Pos, double Radius)> HostileZones()
    {
        var res = new List<(string Tag, V3 Pos, double Radius)>();
        try
        {
            var all = found ? sessionTerritories?.GetValue(null) : null;
            if (all == null) return res;
            clientHostile ??= all.GetType().GetField("ClientHostile", Any);
            if (!(clientHostile?.GetValue(all) is System.Collections.IEnumerable zones)) return res;
            foreach (var z in new List<object>(System.Linq.Enumerable.Cast<object>(zones)))
            {
                if (z == null) continue;
                zoneVolume ??= z.GetType().GetField("Volume", Any);
                zoneFaction ??= z.GetType().GetField("Faction", Any);
                if (!(zoneVolume?.GetValue(z) is BoundingSphereD v) || v.Radius <= 0) continue;
                res.Add(((zoneFaction?.GetValue(z) as IMyFaction)?.Tag ?? "", new V3(v.Center.X, v.Center.Y, v.Center.Z), v.Radius));
            }
        }
        catch (Exception e) { Plugin.LogThrottled("reading Flip and Burn's hostile zones failed: " + (e.InnerException ?? e).Message); }
        res.Sort((a, b) => a.Tag != b.Tag ? string.CompareOrdinal(a.Tag, b.Tag) : a.Pos.X.CompareTo(b.Pos.X));
        return res;
    }

    private static Type selType;
    private static PropertyInfo selName, selPos;
    private static FieldInfo selRing;

    /// <summary>The destination picked in F&amp;B's N list.</summary>
    public static bool TryGetSelection(out string name, out Vector3D pos)
    {
        name = null; pos = default;
        try
        {
            var sel = Hud == null ? null : hudSelection.GetValue(Hud);
            if (sel == null) return false;
            var t = sel.GetType();
            if (t != selType)
            {
                // looked up once per kind of destination, not every frame
                selName = t.GetProperty("Name", Any); selRing = t.GetField("SelectedPosition", Any); selPos = t.GetProperty("Position", Any);
                selType = t;
            }
            name = selName?.GetValue(sel) as string ?? "Destination";
            // an asteroid ring is picked at its point nearest the camera
            var ring = selRing?.GetValue(sel) as Vector3D?;
            pos = ring ?? (Vector3D)selPos.GetValue(sel);
            return true;
        }
        catch { return false; }
    }

    public static bool IsNavMenuOpen()
    {
        try { return isNavMenuOpen?.Invoke() ?? false; } catch { return false; }
    }

    /// <summary>True while F&amp;B's search box takes typing (our key must not fire then).</summary>
    public static bool IsSearching()
    {
        try
        {
            var menu = Hud == null || hudNavMenu == null ? null : hudNavMenu.GetValue(Hud);
            return menu != null && menuSearching != null && (bool)menuSearching.GetValue(menu);
        }
        catch { return false; }
    }


    /// <summary>Closes the N list (F&amp;B's own Close, as its close button does).</summary>
    public static void CloseNavMenu()
    {
        try
        {
            var menu = Hud == null || hudNavMenu == null ? null : hudNavMenu.GetValue(Hud);
            var close = menu?.GetType().GetMethod("Close", Any, null, Type.EmptyTypes, null);
            if (close != null) { close.Invoke(menu, null); return; }
            setNavMenuOpen?.Invoke(false, false);
        }
        catch (Exception e) { Plugin.LogThrottled("can't close Flip and Burn's list: " + (e.InnerException ?? e).Message); }
    }



    public static Vector3D Velocity(IMyCubeGrid grid)
    {
        try { if (getVelocity != null) return getVelocity(grid); } catch { }
        return grid?.Physics?.LinearVelocity ?? Vector3D.Zero;
    }

    /// <summary>The grid's F&amp;B speed state ("HighSpeed", "Normal", ...), or "".</summary>
    public static string State(IMyCubeGrid grid)
    {
        try
        {
            if (getAs == null || grid?.GameLogic == null) return "";
            var ctrl = getAs.Invoke(grid.GameLogic, null);
            var sync = ctrl?.GetType().GetField("State", Any)?.GetValue(ctrl);
            return sync?.GetType().GetProperty("Value", Any)?.GetValue(sync)?.ToString() ?? "";
        }
        catch { return ""; }
    }
}

/// <summary>
/// Flip and Burn's marker labels (a destination's name, range, time and retroburn countdown; "WARNING" for hostile
/// space or an asteroid) are each written right of their own point, so two points close on screen ran through each
/// other and through the plugin's boxes. They all come from Hud.DrawTargetLabel: a text-HUD message with an offset
/// 0.02 right and 2 ticks to live. The prefix on that message's constructor (F&amp;B's own copy of the text HUD API;
/// the constructor, as the small DrawTargetLabel may be inlined) moves each marker's lines together (<see cref="LabelSpread"/>).
/// </summary>
internal static class ModLabels
{
    private static readonly HashSet<Type> patched = new HashSet<Type>();

    public static void Patch(Assembly asm)
    {
        try
        {
            var msg = asm.GetType("Draygo.API.HudAPIv2+HUDMessage", false);
            if (msg == null || Plugin.Harmony == null || patched.Contains(msg)) return;
            ConstructorInfo ctor = null;
            foreach (var c in msg.GetConstructors())
            {
                var p = c.GetParameters();
                if (p.Length >= 4 && p[1].Name == "Origin" && p[1].ParameterType == typeof(Vector2D) && p[2].Name == "Offset"
                    && p[2].ParameterType == typeof(Vector2D?) && p[3].Name == "TimeToLive" && p[3].ParameterType == typeof(int)) ctor = c;
            }
            if (ctor == null) { Plugin.Log("Flip and Burn's label call has changed: its marker labels are not spread apart"); return; }
            Plugin.Harmony.Patch(ctor, prefix: new HarmonyMethod(typeof(ModLabels), nameof(Prefix)));
            patched.Add(msg);
            Plugin.Log("Flip and Burn's marker labels patched: kept apart");
        }
        catch (Exception e) { Plugin.Log("can't spread Flip and Burn's marker labels: " + e.Message); }
    }

    public static void Prefix(ref Vector2D Origin, Vector2D? Offset, int TimeToLive)
    {
        try
        {
            if (TimeToLive != 2 || !Offset.HasValue || Math.Abs(Offset.Value.X - 0.02) > 1e-4) return; // a marker label only
            var full = Sandbox.Graphics.MyGuiManager.GetFullscreenRectangle();
            float sw = full.Width, sh = full.Height;
            if (sw < 1 || sh < 1) return;
            var keep = Plugin.Now - SidePreview.KeepClearAt < 0.5 ? SidePreview.KeepClear : null;
            long frame = Sandbox.Game.World.MySession.Static?.GameplayFrameCounter ?? 0;
            float dy = LabelSpread.Shift(frame, (float)((Origin.X + 1) / 2 * sw), (float)((1 - Origin.Y) / 2 * sh), (float)Offset.Value.Y, sw, sh, keep);
            if (dy != 0) Origin.Y -= dy / sh * 2; // the text HUD's y runs up, -1 to 1
        }
        catch { }
    }
}
