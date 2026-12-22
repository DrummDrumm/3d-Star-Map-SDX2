using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>
/// The 2nd Screen tab: the map's own second-screen settings, and the second screen it shares with the other Protogen
/// plugins (<see cref="SecondScreenHub"/>): the monitor as it is laid out, each plugin's window a box (the map's in the
/// theme's colour, the others in blue). Drag a box to move it, an edge or corner to size it, the wheel to scale it,
/// right-click for its automatic place, as in the other plugins' 2nd Screen tabs and the editor on the second screen.
/// Under it, each plugin's window shown or hidden and its second screen on or off.
/// </summary>
internal sealed partial class SettingsScreen
{
    /// <summary>Where the second screen's picture goes (screen-local normalized: left, top, width, height); null off the tab.</summary>
    private Vector4? secondPreview;
    private readonly SecondScreenHub.Editor secondEditor = new SecondScreenHub.Editor();
    private RectangleF secondArea; // the area below the row of buttons in the picture, in screen pixels
    private string secondHover;
    private static int pluginsPage; // of PLUGINS ON IT
    /// <summary>From the window's bottom edge up to the middle of the last row above its buttons.</summary>
    private const float ListClear = 0.125f;
    private int secondScreen; // which monitor in use the picture shows (0: the leader's)

    private static readonly string[] SideKeys = { "right", "left", "top", "bottom" };

    private void SecondPage(MapSettings s, float top, float leftL, float leftC, float rightL, float rightC)
    {
        Column(leftL, leftC, top);
        Section("SECOND SCREEN");
        Check("Map on a second screen", "The full map in its own window on another monitor, with touch (drag, pinch, tap; hold to set the destination). It never takes focus from the game. Opens with each world.",
            s.SecondScreen, v => { SecondScreen.Set(v); RecreateControls(false); });
        if (SecondScreen.Inactive) { Label(SecondScreen.NeedsMonitor + ": it opens by itself once one is connected.", null); y += RowH; }
        var mons = SecondScreenHub.Choices();
        var monNames = new List<string>(); int monAt = 0;
        for (int i = 0; i < mons.Count; i++) { monNames.Add(mons[i].Value); if (mons[i].Key == (s.SecondScreenDevice ?? "")) monAt = i; }
        Combo("Monitor", "Which monitor the map's window stands on. Never the one the game is on. Auto: the last one it was on, else the first free one.", monNames, monAt,
            i => SecondScreen.SetMonitor(mons[i].Key));
        var sides = new List<string> { "Right", "Left", "Top", "Bottom" };
        Combo("Others' side", "Where the other Protogen plugins' windows stand beside the map on a shared second screen, until you place them yourself.",
            sides, Math.Max(0, Array.IndexOf(SideKeys, s.SecondScreenSide)), i => { s.SecondScreenSide = SideKeys[i]; SecondScreen.Relayout(); });

        var hub = SecondScreen.Hub;
        Section("SHARED SECOND SCREEN");
        ButtonPair(("Edit on 2nd screen", "Puts the layout editor over the second screen: drag each window to move it, an edge or corner to size it. Done (top right) ends it. The Edit layout button in the second screen's row of buttons does the same.", () =>
            {
                if (System.Windows.Forms.Screen.AllScreens.Length < 2) note = "The editor needs a second monitor: it would cover the game.";
                else if (!hub.StartEdit()) note = SecondScreenHub.EditingAny ? "The layout is already being edited on the second screen." : "No second screen is on to edit.";
                else note = "Editing the layout on the second screen: Done (top right) ends it.";
            }),
            ("Reset layout", "Every window back to its automatic place: the map takes the rest of the monitor, the others share a column beside it.", () =>
            {
                SecondScreenHub.ResetLayout();
                SecondScreen.Relayout();
                note = "Every window is back in its automatic place.";
            }));
        Section("PLUGINS ON IT");
        var all = hub.All();
        if (all.Count == 0) { Label("No Protogen plugin with a second screen is loaded.", null); y += RowH; }
        // down to the buttons along the bottom of the window, and no further: a list longer than that is cut into pages
        int rows = Math.Max(2, (int)Math.Floor((H / 2 - ListClear - y) / RowH) + 1);
        int per = all.Count <= rows ? Math.Max(1, all.Count) : rows - 1; // one row is kept for the page buttons
        int pages = Math.Max(1, (all.Count + per - 1) / per);
        int at = pluginsPage = Math.Max(0, Math.Min(pages - 1, pluginsPage));
        foreach (var m in all.GetRange(at * per, Math.Min(per, all.Count - at * per)))
        {
            var mm = m;
            bool on = mm.Read("On", mm.Wanted);
            string state = !on ? "off" : !mm.Wanted ? "on" : mm.Shown ? "shown" : "hidden";
            Label(Short(mm.Name, 18) + ": " + state, mm.Name + "'s second-screen window.");
            ButtonPair(
                (mm.Wanted ? (mm.Shown ? "Hide" : "Show") : null, "Shows or hides its window for now (not saved: the next world opens it again).", () => { try { mm.SetShown(!mm.Shown); } catch { } }),
                (on ? "Turn off" : "Turn on", "Switches " + mm.Name + "'s second screen on or off (saved in its own settings).",
                    () => { if (!mm.Write("On", !on)) note = "Switch " + mm.Name + " in its own settings (update it for this)."; }), controlX);
        }
        if (pages > 1)
        {
            Label("Page " + (at + 1) + " of " + pages, all.Count + " second-screen windows.");
            ButtonPair((at > 0 ? "Previous" : null, "The windows before these.", () => pluginsPage = at - 1),
                (at < pages - 1 ? "Next" : null, "More windows.", () => pluginsPage = at + 1), controlX);
        }
        EndColumn();

        // the left column's panel reaches past rightL here (its buttons span the whole row): start this one clear of it
        Column(rightL + 0.025f, rightC, top);
        Section("LAYOUT");
        var screens = SecondScreen.Hub.Previews();
        if (screens.Count > 1)
        {
            // one button per monitor in use: which one the picture shows
            secondScreen = Math.Min(secondScreen, screens.Count - 1);
            float x0 = labelX, bw = (W / 2 - 0.085f) / screens.Count;
            for (int i = 0; i < screens.Count; i++)
            {
                int k = i;
                Controls.Add(new MyGuiControlButton(new Vector2(x0 + bw * i + bw / 2, y), text: new StringBuilder(screens[i].Title + (i == 0 ? " (main row)" : "")),
                    toolTip: "Show this monitor's windows in the picture.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
                    onButtonClick: _ => { secondScreen = k; RecreateControls(false); })
                    { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(bw - 0.006f, 0.036f), Checked = i == secondScreen });
            }
            y += RowH;
        }
        else secondScreen = 0;
        float pw = W / 2 - 0.085f, ph = pw * 0.6f;
        secondPreview = new Vector4(labelX, y - RowH * 0.3f, pw, ph);
        y += ph + RowH * 0.1f;
        Label("Drag a window to move it; edge or corner: size; wheel: scale.", null);
        y += RowH * 0.55f;
        Label("Right-click: its automatic place again.", null);
        y += RowH * 0.7f;
        EndColumn();
    }

    private static string Short(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, Math.Max(1, n - 1)) + "..";

    /// <summary>Two half-width buttons from x (default: the label's place) on this row; a null text leaves its place empty.</summary>
    private void ButtonPair((string Text, string Tip, Action Click) a, (string Text, string Tip, Action Click) b, float? from = null)
    {
        float x0 = from ?? labelX + 0.01f, x1 = controlX + SliderW + 0.06f;
        float bw = (x1 - x0) / 2;
        int i = 0;
        foreach (var (t, tip, click) in new[] { a, b })
        {
            if (t != null)
            {
                var c = click;
                Controls.Add(new MyGuiControlButton(new Vector2(x0 + bw * i + bw / 2, y), text: new StringBuilder(t), toolTip: tip,
                    originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
                    onButtonClick: _ => { try { c(); } catch (Exception e) { Plugin.LogThrottled("second screen setting failed: " + e.Message); } RecreateControls(false); })
                    { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(bw - 0.006f, 0.036f) });
            }
            i++;
        }
        y += RowH;
    }

    /// <summary>The monitor in the picture: the row of buttons, the windows as boxes, their handles; and the mouse on them.</summary>
    private void DrawSecond(Vector4 pv)
    {
        var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X, pv.Y));
        var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X + pv.Z, pv.Y + pv.W));
        float bw = br.X - tl.X, bh = br.Y - tl.Y;
        var c = previewCanvas;
        var th = MapTheme.Current;
        float px = Math.Max(9f, bh / 18f);
        var hub = SecondScreen.Hub;
        var screens = hub.Previews();
        if (screens.Count == 0)
        {
            secondArea = default;
            secondEditor.Set(new List<SecondScreenHub.Editor.Item>());
            c.Rect(tl.X, tl.Y, bw, bh, MapColor.Rgb(0x05080C, 235));
            c.Text("No second screen is on.", tl.X + bw / 2, tl.Y + bh / 2 - px / 2, px, th.Dim, TextAnchor.Center);
            return;
        }
        var sp = screens[Math.Min(secondScreen, screens.Count - 1)];
        float aspect = sp.Aspect; var bar = sp.Bar; var area = sp.Area; var boxes = sp.Boxes;
        float dw = Math.Min(bw, bh * aspect), dh = dw / aspect;
        float ox = (float)Math.Round(tl.X + (bw - dw) / 2), oy = (float)Math.Round(tl.Y + (bh - dh) / 2);
        var screen = new Box(ox, oy, dw, dh);
        c.Rect(ox, oy, dw, dh, MapColor.Rgb(0x05080C, 235));
        LayoutFrame(screen, th.Dim, 1f);
        if (bar != null && bar.W > 0 && bar.H > 0)
        {
            c.Rect(ox + bar.X * dw, oy + bar.Y * dh, bar.W * dw, bar.H * dh, MapColor.Rgb(0x1E2832, 230));
            c.Text("plugin buttons  ·  Edit layout", ox + bar.X * dw + 4, oy + bar.Y * dh + 1, Math.Max(8f, Math.Min(px * 0.8f, bar.H * dh * 0.8f)), MapColor.Rgb(0x96B4C8));
        }
        secondArea = new RectangleF(ox + area.X * dw, oy + area.Y * dh, area.W * dw, area.H * dh);
        SecondInput();
        secondEditor.Set(SecondScreenHub.EditorItems(area, boxes));
        var a = secondArea;
        var blue = MapColor.Rgb(0x6EB4FF);
        foreach (var it in secondEditor.Items)
        {
            var b = new Box((float)Math.Round(a.X + it.Box.X * a.Width), (float)Math.Round(a.Y + it.Box.Y * a.Height),
                (float)Math.Round(it.Box.W * a.Width), (float)Math.Round(it.Box.H * a.Height));
            bool mine = it.Name == SecondScreen.HubName, hot = it.Name == secondHover || (secondEditor.Busy && it.Name == secondEditor.Picked);
            var col = mine ? th.Accent : blue;
            c.Rect(b.X, b.Y, b.W, b.H, col.WithAlpha(mine ? 0.22f : 0.15f));
            LayoutFrame(b, col.WithAlpha(hot ? 1f : 0.85f), hot ? 2f : 1f);
            float tp = Math.Max(8f, Math.Min(px, b.H * 0.14f));
            c.Text(Short(it.Name, Math.Max(4, (int)(b.W / (tp * 0.55f)))), b.X + b.W / 2, b.Y + b.H / 2 - tp, tp, col, TextAnchor.Center);
            c.Text(it.Custom ? (int)Math.Round(it.Box.W * 100) + "% x " + (int)Math.Round(it.Box.H * 100) + "%" : "automatic",
                b.X + b.W / 2, b.Y + b.H / 2 + tp * 0.2f, tp * 0.8f, th.Dim, TextAnchor.Center);
            float hs = Math.Max(4f, px * 0.5f);
            c.Rect(b.Right - hs, b.Bottom - hs, hs, hs, col);
        }
    }

    /// <summary>The mouse on the picture: drag to move, an edge or corner to size, the wheel to scale, right-click for automatic.</summary>
    private void SecondInput()
    {
        var input = MyInput.Static;
        if (input == null || secondArea.Width <= 0 || secondArea.Height <= 0) { secondHover = null; return; }
        var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        float fx = (m.X - secondArea.X) / secondArea.Width, fy = (m.Y - secondArea.Y) / secondArea.Height;
        float hx = 6f / secondArea.Width, hy = 6f / secondArea.Height;
        if (secondEditor.Busy)
        {
            if (input.IsLeftMousePressed()) { secondEditor.Move(fx, fy); return; }
            secondEditor.Up();
            SecondScreen.Relayout();
            return;
        }
        secondHover = secondEditor.EdgesAt(fx, fy, hx, hy, out var item) != 0 ? item?.Name : null;
        if (secondHover == null) return;
        if (input.IsNewLeftMousePressed()) { secondEditor.Down(fx, fy, hx, hy); return; }
        if (input.IsNewRightMousePressed())
        {
            SecondScreenHub.ClearPart(secondHover);
            SecondScreen.Relayout();
            note = secondHover + " is back in its automatic place.";
            RecreateControls(false);
            return;
        }
        int wheel = input.DeltaMouseScrollWheelValue();
        if (wheel != 0)
        {
            secondEditor.Picked = secondHover;
            if (secondEditor.Scale(wheel > 0 ? 1.1f : 1 / 1.1f)) SecondScreen.Relayout();
        }
    }
}
