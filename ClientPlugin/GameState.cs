using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using VRage.Game.ModAPI;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>Reads the ship, your GPS list and Flip and Burn into a MapSnapshot. Slow parts are refreshed once a second.</summary>
internal static class GameState
{
    private static readonly List<IMyGps> gps = new List<IMyGps>();
    private static double nextSlow;
    private static string state = "", shipClass = "", factionTag = "";

    private static V3 V(Vector3D v) => new V3(v.X, v.Y, v.Z);

    public static void Fill(MapSnapshot s, double now)
    {
        var session = MySession.Static;
        s.HasShip = false; s.InCockpit = false; s.FirstPerson = false; s.CharacterId = 0; s.Dead = false;
        if (session == null) return;
        try { s.FirstPerson = session.CameraController?.IsInFirstPersonView ?? false; } catch { }
        var me = session.LocalCharacter;
        if (me != null) { s.CharacterId = me.EntityId; s.Dead = me.IsDead; }
        var controlled = session.ControlledEntity;
        var top = controlled?.Entity?.GetTopMostParent();
        var grid = top as MyCubeGrid;
        bool slow = now >= nextSlow;
        if (slow) nextSlow = now + 1;

        if (top != null)
        {
            s.HasShip = true;
            s.InCockpit = controlled is MyShipController;
            s.ShipName = grid != null ? grid.DisplayName : "You";
            s.ShipPos = V(top.PositionComp.GetPosition());
            s.ShipFwd = V(controlled.Entity.WorldMatrix.Forward);
            s.ShipVel = grid != null ? V(FlipAndBurnLink.Velocity(grid)) : V(top.Physics?.LinearVelocity ?? Vector3.Zero);
            if (slow)
            {
                state = grid != null ? FlipAndBurnLink.State(grid) : "";
                shipClass = grid != null ? ReadCoreClass(grid) : "";
                OwnShipIcon.Update(grid, controlled as MyShipController, shipClass);
                try { factionTag = session.Factions?.TryGetPlayerFaction(session.LocalPlayerId)?.Tag ?? ""; } catch { factionTag = ""; }
            }
        }
        s.ShipClass = top != null ? shipClass : ""; s.FactionTag = factionTag;
        s.FnbState = state;
        s.FnbReady = FlipAndBurnLink.Found || FlipAndBurnLink.ApiReady;

        if (FlipAndBurnLink.TryGetSelection(out var name, out var pos)) { s.FnbTargetName = name; s.FnbTarget = V(pos); }
        else s.FnbTargetName = null;

        if (slow)
        {
            s.Gps.Clear(); s.Marked.Clear();
            gps.Clear();
            try { session.Gpss?.GetGpsList(session.LocalPlayerId, gps); } catch { }
            // the stations you know: the station GPS points in your list (shown on the HUD or not), and the stations
            // among the server's points of interest you have discovered (the ones in the N list)
            var known = new List<KeyValuePair<string, V3>>();
            foreach (var g in gps) if (SystemData.IsStationGps(g.Name)) known.Add(new KeyValuePair<string, V3>(g.Name, V(g.Coords)));
            SystemData.SetKnownStations(known, PoiWatch.Stations(now, s.Pois));
            s.SecureHere = ZoneWatch.Read(now, s.Zones, s.HasShip, s.ShipPos);
            foreach (var g in gps)
            {
                // your own points of interest (named place.POI), shown on the HUD or not, as the stations are
                if (SystemData.IsPoiGps(g.Name)) s.Marked.Add(new MapSnapshot.Marker { Name = g.Name, Pos = V(g.Coords), Color = new MapColor(g.GPSColor.R, g.GPSColor.G, g.GPSColor.B) });
                if (!g.ShowOnHud) continue;
                s.Gps.Add(new MapSnapshot.Marker { Name = g.Name, Pos = V(g.Coords), Color = new MapColor(g.GPSColor.R, g.GPSColor.G, g.GPSColor.B) });
            }
        }
    }

    /// <summary>The class of the grid's SDX2 core block; with no core it's a Skiff.</summary>
    private static string ReadCoreClass(MyCubeGrid grid)
    {
        try
        {
            foreach (var b in grid.GetFatBlocks())
            {
                var c = MapSnapshot.CoreClass(b.BlockDefinition.Id.SubtypeName);
                if (c.Length > 0) return c;
            }
        }
        catch (System.Exception e) { Plugin.LogThrottled("core read failed: " + e.Message); }
        return MapSnapshot.Skiff;
    }
}
