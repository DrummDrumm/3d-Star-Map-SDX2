using System;
using HarmonyLib;

namespace SDX2_SystemMap;

/// <summary>
/// While the buttons under the N list have the controller (<see cref="SidePreview.PadInput"/>), the game screen's own
/// input is skipped: A, B, the D-pad and the sticks don't reach the ship, the character or the toolbar. The ship is
/// told to hold still (as the game does while its input is off).
/// A prefix on MyGuiScreenGamePlay.HandleUnhandledInput, applied by Plugin.PatchLate.
/// </summary>
internal static class GamePlayInputPatch
{
    internal static bool Prefix()
    {
        try
        {
            if (!WorldGate.Active) return true;
            // the full map's chord (RB + View unless rebound) is ours: the game's action on its last button stays shut
            bool chord = GamePad.SelectShortcutHeld();
            if (!SidePreview.PadInput() && !chord) return true;
            Sandbox.Game.World.MySession.Static?.ControlledEntity?.MoveAndRotate(VRageMath.Vector3.Zero, VRageMath.Vector2.Zero, 0f);
            return false;
        }
        catch (Exception e) { Plugin.LogThrottled("controller input hold failed: " + e.Message); return true; }
    }
}
