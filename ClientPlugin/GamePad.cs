using System;
using Sandbox;
using VRage.Input;

namespace SDX2_SystemMap;

/// <summary>
/// The controller for the plugin's own buttons, read through the game's GUI bindings like its menus: D-pad (MOVE_*),
/// A (ACCEPT), B (CANCEL). The left stick moves focus too, where the stick isn't flying the ship. Moves are read once
/// per game update (<see cref="Poll"/>) and kept until a draw takes them, so a draw rate above the update rate doesn't
/// move twice.
/// </summary>
internal static class GamePad
{
    private const float StickOn = 0.6f, StickOff = 0.35f;
    private const double RepeatFirst = 0.45, RepeatNext = 0.16;
    private static PanelUi.PadDir pending, stickDir;
    private static double stickNext;

    /// <summary>A controller is connected and was used last (the game shows controller icons).</summary>
    public static bool Active
    {
        get
        {
            var i = MyInput.Static;
            return i != null && i.IsJoystickLastUsed && i.IsJoystickConnected();
        }
    }

    private static bool Gui(VRage.Utils.MyStringId control, MyControlStateType state) =>
        MyControllerHelper.IsControl(MyControllerHelper.CX_GUI, control, state);

    /// <summary>A held (the game's ACCEPT).</summary>
    public static bool ADown => Active && Gui(MyControlsGUI.ACCEPT, MyControlStateType.PRESSED);
    /// <summary>B went down / came up this update (the game's CANCEL).</summary>
    public static bool BPressed => Active && Gui(MyControlsGUI.CANCEL, MyControlStateType.NEW_PRESSED);
    public static bool BReleased => Active && Gui(MyControlsGUI.CANCEL, MyControlStateType.NEW_RELEASED);
    public static bool BDown => Active && Gui(MyControlsGUI.CANCEL, MyControlStateType.PRESSED);

    /// <summary>The controller's shortcut: the full map (RB + View unless rebound).</summary>
    public enum Shortcut { None, FullMap, DestView }

    /// <summary>The full map's binding fired this update. Read from the buttons themselves, whatever the game has bound to them.</summary>
    public static Shortcut Pressed() => Fired(Binds.PadFullMap) ? Shortcut.FullMap : Fired(Binds.PadDestView) ? Shortcut.DestView : Shortcut.None;

    // ---- the buttons, by the names bindings use (J01..J16, LT, RT)
    private static readonly TriggerState trig = new TriggerState();

    // Sampled once per game update (Plugin.Updates), so RT and LT read in the same update both see their own edge.
    private static void Triggers(IMyInput i)
    {
        if (!trig.Stale(Plugin.Updates)) return;
        // XInput's own axes, or the shared Z axis of an older pad (left = +, right = -)
        bool rt = Math.Max(Axis(i, MyJoystickAxesEnum.ZRight), Axis(i, MyJoystickAxesEnum.Zneg)) > 0.5f;
        bool lt = Math.Max(Axis(i, MyJoystickAxesEnum.ZLeft), Axis(i, MyJoystickAxesEnum.Zpos)) > 0.5f;
        trig.Sample(Plugin.Updates, lt, rt);
    }

    /// <summary>The button is down now.</summary>
    public static bool Down(string b)
    {
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected() || b == null) return false;
            if (b == "LT" || b == "RT") { Triggers(i); return trig.Down(b); }
            return Enum.TryParse(b, out MyJoystickButtonsEnum e) && i.IsJoystickButtonPressed(e);
        }
        catch { return false; }
    }

    /// <summary>The button went down this update.</summary>
    public static bool NewDown(string b)
    {
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected() || b == null) return false;
            if (b == "LT" || b == "RT") { Triggers(i); return trig.NewDown(b); }
            return Enum.TryParse(b, out MyJoystickButtonsEnum e) && i.IsJoystickButtonNewPressed(e);
        }
        catch { return false; }
    }

    /// <summary>All the controller's buttons by binding name: J01..J16, LT, RT.</summary>
    public static readonly string[] AllButtons = BuildAll();
    private static string[] BuildAll()
    {
        var a = new string[18];
        for (int k = 0; k < 16; k++) a[k] = "J" + (k + 1).ToString("00");
        a[16] = "LT"; a[17] = "RT";
        return a;
    }

    /// <summary>
    /// The binding fired this update: one of its ways has its last button new and the others held, with LB and RB
    /// held exactly as it has them (so R3 alone and LB+RB+R3 don't both fire).
    /// </summary>
    public static bool Fired(PadCombo c)
    {
        if (c == null || c.IsNone) return false;
        foreach (var way in c.Ways)
        {
            if (!NewDown(way[way.Length - 1])) continue;
            bool ok = true;
            for (int k = 0; k < way.Length - 1 && ok; k++) ok = Down(way[k]);
            if (ok && Array.IndexOf(way, PadCombo.LB) < 0 && Down(PadCombo.LB)) ok = false;
            if (ok && Array.IndexOf(way, PadCombo.RB) < 0 && Down(PadCombo.RB)) ok = false;
            if (ok) return true;
        }
        return false;
    }

    private static string chordHeld;

    /// <summary>
    /// From the game screen's input, each update: the full map's binding (when it is a chord of two or more buttons)
    /// fired and its last button hasn't been let go yet, plus the update it comes up in. The game screen skips its
    /// input meanwhile, so the game's own action on that button (View: the control panel) doesn't happen as well,
    /// whether it acts on the press or the release.
    /// </summary>
    public static bool SelectShortcutHeld()
    {
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected()) { chordHeld = null; return false; }
            var c = Binds.PadFullMap;
            foreach (var way in c.Ways)
                if (way.Length > 1 && Fired(OneWay(way))) chordHeld = way[way.Length - 1];
            bool was = chordHeld != null;
            if (chordHeld != null && !Down(chordHeld)) chordHeld = null;
            return was;
        }
        catch { chordHeld = null; return false; }
    }

    private static PadCombo OneWay(string[] way) { var p = new PadCombo(); p.Ways.Add(way); return p; }

    /// <summary>B (the game's J02) went down this update, read from the button itself: closes what Esc closes.</summary>
    public static bool BackPressed
    {
        get
        {
            try { var i = MyInput.Static; return i != null && i.IsJoystickConnected() && i.IsJoystickButtonNewPressed(MyJoystickButtonsEnum.J02); }
            catch { return false; }
        }
    }

    /// <summary>A new D-pad push this update (with the game's key repeat while held).</summary>
    public static PanelUi.PadDir Dpad()
    {
        if (!Active) return PanelUi.PadDir.None;
        const MyControlStateType r = MyControlStateType.NEW_PRESSED_REPEATING;
        return Gui(MyControlsGUI.MOVE_UP, r) ? PanelUi.PadDir.Up
            : Gui(MyControlsGUI.MOVE_DOWN, r) ? PanelUi.PadDir.Down
            : Gui(MyControlsGUI.MOVE_LEFT, r) ? PanelUi.PadDir.Left
            : Gui(MyControlsGUI.MOVE_RIGHT, r) ? PanelUi.PadDir.Right
            : PanelUi.PadDir.None;
    }

    /// <summary>Once per game update: the D-pad, and the left stick (pushed past 60%, repeating while held).</summary>
    public static void Poll(double now)
    {
        try
        {
            if (!Active) { pending = stickDir = PanelUi.PadDir.None; return; }
            var d = Dpad();
            if (d != PanelUi.PadDir.None) { pending = d; return; }
            var s = MapScreen.IsOpen ? PanelUi.PadDir.None : Stick(); // in the full map the left stick moves the map
            if (s == PanelUi.PadDir.None) { stickDir = s; return; }
            if (s != stickDir) { stickDir = s; stickNext = now + RepeatFirst; pending = s; }
            else if (now >= stickNext) { stickNext = now + RepeatNext; pending = s; }
        }
        catch (Exception e) { Plugin.LogThrottled("controller read failed: " + e.Message); }
    }

    private const float ViewDead = 0.2f;

    /// <summary>RB (J06) and LB (J05) both held, read from the buttons themselves.</summary>
    public static bool BothBumpers
    {
        get
        {
            try
            {
                var i = MyInput.Static;
                return i != null && i.IsJoystickConnected() && i.IsJoystickButtonPressed(MyJoystickButtonsEnum.J05) && i.IsJoystickButtonPressed(MyJoystickButtonsEnum.J06);
            }
            catch { return false; }
        }
    }

    /// <summary>The sticks and triggers for the full map, one update's worth.</summary>
    public struct MapSticks
    {
        /// <summary>RB + LB held: the sticks turn / tilt and zoom instead of moving the cursor and the map.</summary>
        public bool Bumpers;
        /// <summary>Left and right stick, -1..1 past a dead zone: X right = +1, Y down = +1.</summary>
        public float Lx, Ly, Rx, Ry;
        /// <summary>The right / left trigger went past half this update.</summary>
        public bool RtNew, LtNew;
    }

    private static bool rtWas, ltWas;

    /// <summary>Reads the sticks and triggers (call once per game update). False with no controller.</summary>
    public static bool ReadMap(out MapSticks p)
    {
        p = default;
        try
        {
            var i = MyInput.Static;
            if (i == null || !i.IsJoystickConnected()) { rtWas = ltWas = false; return false; }
            p.Bumpers = BothBumpers;
            p.Lx = Dead(Axis(i, MyJoystickAxesEnum.Xpos) - Axis(i, MyJoystickAxesEnum.Xneg));
            p.Ly = Dead(Axis(i, MyJoystickAxesEnum.Ypos) - Axis(i, MyJoystickAxesEnum.Yneg));
            p.Rx = Dead(Axis(i, MyJoystickAxesEnum.RotationXpos) - Axis(i, MyJoystickAxesEnum.RotationXneg));
            p.Ry = Dead(Axis(i, MyJoystickAxesEnum.RotationYpos) - Axis(i, MyJoystickAxesEnum.RotationYneg));
            // the triggers: XInput's own axes, or the shared Z axis of an older pad (left = +, right = -)
            bool rt = Math.Max(Axis(i, MyJoystickAxesEnum.ZRight), Axis(i, MyJoystickAxesEnum.Zneg)) > 0.5f;
            bool lt = Math.Max(Axis(i, MyJoystickAxesEnum.ZLeft), Axis(i, MyJoystickAxesEnum.Zpos)) > 0.5f;
            p.RtNew = rt && !rtWas; p.LtNew = lt && !ltWas;
            rtWas = rt; ltWas = lt;
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("controller read failed: " + e.Message); return false; }
    }

    private static float Axis(IMyInput i, MyJoystickAxesEnum a) => i.GetJoystickAxisStateForGameplay(a);

    /// <summary>A controller button went down this update, read from the button itself.</summary>
    public static bool New(MyJoystickButtonsEnum b)
    {
        try { var i = MyInput.Static; return i != null && i.IsJoystickConnected() && i.IsJoystickButtonNewPressed(b); }
        catch { return false; }
    }

    private static float Dead(float v)
    {
        float a = Math.Abs(v);
        if (a < ViewDead) return 0;
        return Math.Sign(v) * Math.Min(1f, (a - ViewDead) / (1f - ViewDead));
    }

    private static PanelUi.PadDir Stick()
    {
        var i = MyInput.Static;
        float up = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Yneg), down = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Ypos);
        float left = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Xneg), right = i.GetJoystickAxisStateForGameplay(MyJoystickAxesEnum.Xpos);
        float y = down - up, x = right - left;
        float on = stickDir == PanelUi.PadDir.None ? StickOn : StickOff; // held: let go a little before it counts as released
        if (Math.Abs(y) >= Math.Abs(x)) return Math.Abs(y) < on ? PanelUi.PadDir.None : y < 0 ? PanelUi.PadDir.Up : PanelUi.PadDir.Down;
        return Math.Abs(x) < on ? PanelUi.PadDir.None : x < 0 ? PanelUi.PadDir.Left : PanelUi.PadDir.Right;
    }

    /// <summary>The move since the last draw (taken once).</summary>
    public static PanelUi.PadDir Take()
    {
        var d = pending;
        pending = PanelUi.PadDir.None;
        return d;
    }
}
