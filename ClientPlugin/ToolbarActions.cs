using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;

namespace SDX2_SystemMap;

/// <summary>
/// Toolbar actions on every cockpit, seat and remote control (drag them from the G menu onto the ship's toolbar):
///   "3D Star Map: pin preview on/off" (picture-in-picture) and "3D Star Map: full map".
/// They run only on this client; the server just stores the toolbar slot. Registered each world load (the game
/// clears terminal actions when a world closes).
///
/// They are added only after the game has made its own controls for that kind of block. Nothing here changes a block. Adding an action to a
/// kind of block the game hasn't set up yet starts that kind's list, and the game then takes its own controls as
/// made and never adds them: the thrusters lost their On/Off switch, override slider and every action that way
/// (2026-12-06, after a sector change, when the actions were added before any ship had arrived).
/// </summary>
internal static class ToolbarActions
{
    private const string Icon = @"Textures\GUI\Icons\Actions\Toggle.dds";

    private static bool seatsWanted;
    private static double seatsSeen = -1;
    /// <summary>How long the game's own controls have to have been there before ours are added (they are made in one go; this is slack).</summary>
    private const double Settle = 1.0;

    /// <summary>A world has started: the actions are wanted. They are added by <see cref="Update"/> once it is safe.</summary>
    public static void Register()
    {
        Forget();
        seatsWanted = true;
        seatsSeen = -1;
    }

    /// <summary>Every frame: adds each set of actions once the game's own controls for that kind of block exist.</summary>
    public static void Update(double now)
    {
        if (!seatsWanted) return;
        try
        {
            if (seatsWanted && Ready(Sandbox.Game.Gui.MyTerminalControlFactory.AreControlsCreated<Sandbox.Game.Entities.MyShipController>(), ref seatsSeen, now))
            {
                seatsWanted = false;
                AddSeatActions();
            }
        }
        catch (Exception e) { seatsWanted = false; Plugin.Log("toolbar actions not added: " + e.Message); }
    }

    private static bool Ready(bool made, ref double seen, double now)
    {
        if (!made) { seen = -1; return false; }
        if (seen < 0) seen = now;
        return now - seen >= Settle;
    }

    private static void AddSeatActions()
    {
        try
        {
            var tc = MyAPIGateway.TerminalControls;
            if (tc == null) return;
            var pip = tc.CreateAction<IMyShipController>("SDX2Map_Pip");
            pip.Name = new StringBuilder("3D Star Map: pin preview on/off");
            pip.Icon = Icon;
            pip.ValidForGroups = false;
            pip.Action = b => SidePreview.Notify(SidePreview.TogglePip(), true);
            pip.Writer = (b, sb) => sb.Append(SidePreview.PinnedNow && SidePreview.Visible ? "Map On" : "Map Off");
            tc.AddAction<IMyShipController>(pip);

            var map = tc.CreateAction<IMyShipController>("SDX2Map_Full");
            map.Name = new StringBuilder("3D Star Map: full map");
            map.Icon = @"Textures\GUI\Icons\Actions\SwitchOn.dds";
            map.ValidForGroups = false;
            map.Action = b => MapScreen.Open(); // says "paused" itself in admin mode
            map.Writer = (b, sb) => sb.Append("Map");
            tc.AddAction<IMyShipController>(map);

        }
        catch (Exception e) { Plugin.Log("toolbar actions not added: " + e.Message); }
    }

    /// <summary>A world closing.</summary>
    public static void Forget() { seatsWanted = false; }
}
