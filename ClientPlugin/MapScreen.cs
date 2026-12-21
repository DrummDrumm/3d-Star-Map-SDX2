using System;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>
/// The full-screen interactive map (Shift+M). Drag: orbit. Right-drag: pan. Wheel: zoom. Click a world, station,
/// GPS or route point: focus the view on it. S: follow your ship (toggle). U: turn with the ship. F: frame. H: whole system.
/// Ctrl+F: search by name. G/O/X/T/P/L/J: grid, orbits, sectors, stations, GPS, labels, moons. K: theme. Q: pinned map's corner. Esc or the map key: close.
/// Controller: right stick cursor, left stick moves the map, R3 or A focuses (buttons rebindable on the Keys tab), B closes the map like Esc.
/// The map only shows: nothing is set or planned from it.
/// </summary>
internal sealed partial class MapScreen : MyGuiScreenBase
{
    private static MapScreen open;
    public static bool IsOpen => open != null;
    /// <summary>The full map is the screen in front (no pop-up over it).</summary>
    public static bool HasFocus => open != null && MyScreenManager.GetScreenWithFocus() == open;

    private readonly MapScene scene = new MapScene();
    private readonly GameCanvas canvas = new GameCanvas();
    private double lastDraw;
    private bool framed;
    private readonly MapMouse mouse = new MapMouse();
    private string toast; private double toastUntil;
    /// <summary>The view stays centred on your ship (S): the same setting as the preview's FOLLOW SHIP.</summary>
    private static bool follow { get => Plugin.Settings.PreviewFollow; set => Plugin.Settings.PreviewFollow = value; }
    private readonly HeadingFollow heading = new HeadingFollow();
    private bool Turning => follow && Plugin.Settings.FollowHeading;
    private bool panelGrab; // a press that started on the buttons
    private bool bHere;     // B went down while the map had the controller (B closes it when let go)

    public static void Open()
    {
        if (open != null) return;
        if (PlayGuard.Blocked) { SidePreview.Notify(SidePreview.Paused, false); return; }
        open = new MapScreen();
        open.Closed += (s, unloading) => { open = null; Plugin.SaveSettings(); };
        MyGuiSandbox.AddScreen(open);
    }

    public static void Close() { try { open?.CloseScreen(); } catch { } }

    private MapScreen() : base(new Vector2(0.5f, 0.5f), null, Vector2.One, false, null, 0f, 0f)
    {
        EnabledBackgroundFade = false;
        CloseButtonEnabled = false;
        m_closeOnEsc = false; // Esc is handled in HandleInput, before anything else sees it
        DrawMouseCursor = true;
        m_canShareInput = false;
        scene.Opt = Plugin.Settings.Options;
        var c = SidePreview.Camera;
        scene.Cam.Yaw = c.Yaw; scene.Cam.Pitch = c.Pitch;
        mouse.Toast = Toast;
        mouse.Following = () => follow;
        mouse.Unfollow = () => follow = false;
        mouse.Heading = heading;
        mouse.Turning = () => Turning;
    }

    // Virtual Displays and Damage Control hide their HUD panels while this screen has the focus, and know it by this name: keep it
    public override string GetFriendlyName() => "SDX2SystemMap";

    /// <summary>K: the next look (Classic, Tachi, UNN, Belter), saved.</summary>
    public static string NextTheme()
    {
        Plugin.Settings.Theme = MapTheme.Current.Next().Name;
        Plugin.Settings.ApplyLook();
        var t = MapTheme.Current;
        Plugin.SaveSettings();
        return "Map theme: " + t.Name + " (" + t.Blurb + ")";
    }

    private static string On(bool b) => b ? "on" : "off";

    /// <summary>The key help, in groups (one row each in the bottom bar).</summary>
    private string Help
    {
        get
        {
            const string s = MapScene.Sep;
            var o = scene.Opt;
            // the controller was used last: its buttons instead (the game's own switch, as its controller icons)
            if (padMode) return "VIEW|Right stick cursor" + s + "Left stick move map" + s + "RB+LB + right stick turn / tilt" + s + "RB+LB + left stick zoom" + s + SidePreview.Pad(Binds.PadFocus, "focus") + SidePreview.Pad(Binds.PadFollow, "follow ship: " + On(follow)) + SidePreview.Pad(Binds.PadTurn, "turn with ship: " + On(Plugin.Settings.FollowHeading)) + SidePreview.Pad(Binds.PadFrame, "frame") + SidePreview.Pad(Binds.PadSystem, "whole system", false) + "\n"
                + "MAP|B back" + s + SidePreview.Pad(Binds.PadFullMap, "close") + "Grid, orbits, labels, theme and the rest: keyboard" + s + "Buttons: Keys tab";
            return "VIEW|Drag orbit" + s + "Right-drag pan" + s + "Wheel zoom" + s + "Click focus" + s + "S follow ship: " + On(follow) + s + "U turn with ship: " + On(Plugin.Settings.FollowHeading) + s + "F frame" + s + "H whole system" + s + "Ctrl+F search" + "\n"
                + "SHOW|G grid: " + On(o.Grid) + s + "O orbits: " + On(o.Orbits) + s + "X sectors: " + On(o.Sectors) + s + "T stations: " + On(o.Stations) + s + "P GPS: " + On(o.Gps) + s + "L labels: " + On(o.Labels) + s + "V trail: " + On(o.Trail) + s + "J moons: " + On(o.Moons) + s + "K theme: " + MapTheme.Current.Name + s + "Q pinned map corner" + s + "Esc close";
        }
    }

    public override void HandleInput(bool receivedFocusInThisUpdate)
    {
        var input = MyInput.Static;
        // Esc first: the base screen's own Esc handling is off, so it can't fall through to the game's main menu
        if (input != null && input.IsNewKeyPressed(MyKeys.Escape) && State == MyGuiScreenState.OPENED) { if (searchOpen) CloseSearch(); else CloseScreen(); return; }
        // B: the same, when it's let go (as the game's message boxes do), so nothing under the map sees it come up as new
        if (!receivedFocusInThisUpdate && GamePad.BPressed) bHere = true;
        if (bHere && GamePad.BReleased && State == MyGuiScreenState.OPENED) { bHere = false; CloseScreen(); return; }
        if (!GamePad.BDown && !GamePad.BReleased) bHere = false;
        base.HandleInput(receivedFocusInThisUpdate);
        if (input == null || receivedFocusInThisUpdate) return;
        if (input.IsAnyCtrlKeyPressed() && input.IsNewKeyPressed(MyKeys.F)) { if (searchOpen) CloseSearch(); else OpenSearch(); return; }
        if (searchOpen)
        {
            // the keys type into the search: only the mouse moves the map
            SearchKeys(input);
            MouseInput(input, false);
            return;
        }
        if (Binds.Map.Pressed()) { SidePreview.CycleOff(); CloseScreen(); return; } // the map key's last step: off
        // the controller: the full map's binding (RB + View) closes it again
        var pad = GamePad.Pressed();
        if (pad == GamePad.Shortcut.FullMap) { CloseScreen(); return; }
        PadInput();
        var o = scene.Opt;
        if (input.IsNewKeyPressed(MyKeys.F)) { follow = false; scene.FrameDefault(false); }
        if (PlannerLink.Loaded && input.IsNewKeyPressed(MyKeys.Delete)) Toast(RoutePicks.ClearRoute());
        if (PlannerLink.CanRestoreDetours && input.IsNewKeyPressed(MyKeys.R)) Toast(RoutePicks.RestoreDetours());
        if (input.IsNewKeyPressed(MyKeys.H)) { follow = false; scene.Cam.FlyTo(V3.Zero, 6e7); }
        if (input.IsNewKeyPressed(MyKeys.S)) ToggleFollow();
        if (input.IsNewKeyPressed(MyKeys.U)) ToggleTurn();
        if (input.IsNewKeyPressed(MyKeys.G)) o.Grid = !o.Grid;
        if (input.IsNewKeyPressed(MyKeys.O)) o.Orbits = !o.Orbits;
        if (input.IsNewKeyPressed(MyKeys.X)) o.Sectors = !o.Sectors;
        if (input.IsNewKeyPressed(MyKeys.T)) o.Stations = !o.Stations;
        if (input.IsNewKeyPressed(MyKeys.P)) o.Gps = !o.Gps;
        if (input.IsNewKeyPressed(MyKeys.L)) o.Labels = !o.Labels;
        if (input.IsNewKeyPressed(MyKeys.J)) o.Moons = !o.Moons;
        if (input.IsNewKeyPressed(MyKeys.V)) o.Trail = !o.Trail;
        if (input.IsNewKeyPressed(MyKeys.K)) Toast(NextTheme());
        if (input.IsNewKeyPressed(MyKeys.Q)) Toast(SidePreview.NextPipCorner());
        MouseInput(input, true);
    }

    /// <summary>The mouse on the map, unless on the buttons or the search. keys: Space may toggle a dragged point.</summary>
    private void MouseInput(IMyInput input, bool keys)
    {
        var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        bool left = input.IsLeftMousePressed();
        bool overPanel = !padMode && (showStrip.Contains(m.X, m.Y) || searchBox.Contains(m.X, m.Y));
        if (input.IsNewLeftMousePressed()) panelGrab = overPanel;
        if (overPanel || panelGrab)
        {
            // the buttons have the mouse: no orbit, pick or zoom underneath
            if (!left) panelGrab = false;
            mouse.Handle(scene, input, m.X, m.Y, false);
            return;
        }
        var mi = SDX2_SystemMap.MouseInput.From(input);
        if (!keys) mi.Toggle = false;
        mouse.Handle(scene, mi, m.X, m.Y, !padMode);
    }

    private void ToggleFollow()
    {
        follow = !follow;
        var sn = SidePreview.Snap;
        if (follow && sn.HasShip) scene.Cam.FlyTo(sn.ShipPos, Math.Min(scene.Cam.GoalDistance, MapScene.ShipViewDistance));
        Toast(!follow ? "Follow ship: off" : sn.HasShip ? "Follow ship: on" : "Follow ship: on (sit in a cockpit)");
    }

    private void ToggleTurn()
    {
        Plugin.Settings.FollowHeading = !Plugin.Settings.FollowHeading; heading.Offset = 0; Plugin.SaveSettings();
        string key = padMode ? "X" : "S";
        Toast(Plugin.Settings.FollowHeading ? (follow ? "Turn with ship: on (travel points up)" : "Turn with ship: on (when following: " + key + ")") : "Turn with ship: off");
    }

    // at full stick: radians, wheel notches and screen heights a second
    private const double PadTurnRate = 1.8, PadZoomRate = 6, PadCursorRate = 0.75, PadPanRate = 0.7;
    private double lastPadInput;
    /// <summary>The controller was used last: its cursor and button help are shown instead of the mouse's.</summary>
    private bool padMode;
    private float padX, padY;

    /// <summary>
    /// The controller in the full map. Right stick: the cursor; left stick: moves the map; R3 or A: focus;
    /// X / Y / L3: follow, frame, turn with ship. With RB + LB held the right stick turns and tilts, the left stick
    /// zooms, R3 shows the whole system.
    /// </summary>
    private void PadInput()
    {
        double now = Plugin.Now, dt = Math.Min(0.1, now - lastPadInput);
        lastPadInput = now;
        bool read = GamePad.ReadMap(out var p), was = padMode;
        padMode = read && GamePad.Active;
        if (!padMode || dt <= 0) return;
        var full = MyGuiManager.GetFullscreenRectangle();
        if (!was)
        {
            // the cursor starts where the mouse is
            var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
            padX = m.X; padY = m.Y;
            mouse.Reset(scene);
        }
        if (p.Bumpers)
        {
            // the same way round as a mouse drag: stick right is a drag to the right, stick up a drag up
            if (p.Rx != 0 || p.Ry != 0)
            {
                double yaw = -p.Rx * PadTurnRate * dt;
                scene.Cam.Orbit(yaw, p.Ry * PadTurnRate * dt);
                if (Turning) heading.Turned(yaw);
            }
            if (p.Ly != 0) scene.Cam.Zoom(-p.Ly * PadZoomRate * dt);
        }
        else
        {
            // the cursor: slow near the centre of the stick for small moves
            double c = full.Height * PadCursorRate * dt;
            padX += (float)(p.Rx * Math.Abs(p.Rx) * c); padY += (float)(p.Ry * Math.Abs(p.Ry) * c);
            if (p.Lx != 0 || p.Ly != 0)
            {
                float k = (float)(full.Height * PadPanRate * dt);
                scene.Cam.Pan(-p.Lx * k, -p.Ly * k); // the view goes the way the stick is pushed
                if (follow) { follow = false; Toast("Follow ship: off (moved the map)"); }
            }
        }
        // the buttons (rebindable on the Keys tab); LB and RB must be held as the binding has them
        if (GamePad.Fired(Binds.PadSystem)) { follow = false; scene.Cam.FlyTo(V3.Zero, 6e7); }
        if (GamePad.Fired(Binds.PadDest)) mouse.PadSelect(scene);
        if (GamePad.Fired(Binds.PadWaypoint)) mouse.PadWaypoint(scene, padX, padY);
        if (GamePad.Fired(Binds.PadFocus)) mouse.PadFocus(scene);
        if (GamePad.Fired(Binds.PadFollow)) ToggleFollow();
        if (GamePad.Fired(Binds.PadFrame)) { follow = false; scene.FrameDefault(false); }
        if (GamePad.Fired(Binds.PadTurn)) ToggleTurn();
        padX = Math.Max(0, Math.Min(full.Width - 1, padX)); padY = Math.Max(0, Math.Min(full.Height - 1, padY));
    }

    /// <summary>The controller's select cursor: a small cross with a gap in the middle.</summary>
    private void DrawPadCursor(float unit)
    {
        float r = unit * 1.1f, g = unit * 0.35f, w = Math.Max(2f, unit * 0.14f);
        var dark = MapColor.Rgb(0x05090E, 200); var col = MapColor.Rgb(0xFFFFFF);
        for (int pass = 0; pass < 2; pass++)
        {
            float lw = pass == 0 ? w * 2.2f : w; var cc = pass == 0 ? dark : col;
            canvas.Line(padX - r, padY, padX - g, padY, lw, cc); canvas.Line(padX + g, padY, padX + r, padY, lw, cc);
            canvas.Line(padX, padY - r, padX, padY - g, lw, cc); canvas.Line(padX, padY + g, padX, padY + r, lw, cc);
        }
    }

    /// <summary>The show toggles' and theme's buttons (the mouse's; the controller doesn't step through them).</summary>
    private readonly PanelUi showUi = new PanelUi();
    private Box showStrip;

    private void ShowStrip(Box box, float mx, float my, IMyInput input)
    {
        if (input == null) { showStrip = default; return; }
        bool focus = HasFocus && !padMode;
        showUi.Input(canvas, mx, my, focus && input.IsLeftMousePressed(), focus && input.IsNewLeftMousePressed(), focus && input.IsNewLeftMouseReleased());
        var o = scene.Opt;
        var items = new (string Text, bool On, Action Click)[]
        {
            ("GRID", o.Grid, () => o.Grid = !o.Grid),
            ("ORBITS", o.Orbits, () => o.Orbits = !o.Orbits),
            ("SECTORS", o.Sectors, () => o.Sectors = !o.Sectors),
            ("STATIONS", o.Stations, () => o.Stations = !o.Stations),
            ("GPS", o.Gps, () => o.Gps = !o.Gps),
            ("LABELS", o.Labels, () => o.Labels = !o.Labels),
            ("MOONS", o.Moons, () => o.Moons = !o.Moons),
            ("TRAIL", o.Trail, () => o.Trail = !o.Trail),
            ("FOLLOW", follow, ToggleFollow),
            ("TURN", Plugin.Settings.FollowHeading, ToggleTurn),
            ("FRAME", false, () => { follow = false; scene.FrameDefault(false); }),
            ("SYSTEM", false, () => { follow = false; scene.Cam.FlyTo(V3.Zero, 6e7); }),
            ("THEME", false, () => Toast(NextTheme())),
            ("SEARCH", searchOpen, () => { if (searchOpen) CloseSearch(); else OpenSearch(); }),
        };
        // in the title bar, between the title and the sector
        float h = box.H * 0.024f, px = h * 0.52f, gap = h * 0.12f, width = -gap;
        foreach (var b in items) width += canvas.TextWidth(b.Text, px) + h * 0.7f + gap;
        float x = box.X + (box.W - width) / 2, y = box.Y + box.H * 0.004f;
        showStrip = new Box(x, y, width, h);
        var accent = MapColor.Rgb(0x4FC3F7);
        foreach (var b in items)
        {
            float w = canvas.TextWidth(b.Text, px) + h * 0.7f;
            if (showUi.Button(new Box(x, y, w, h), b.Text, px, accent, b.On)) b.Click();
            x += w + gap;
        }
    }

    private void Toast(string text) { toast = text; toastUntil = Plugin.Now + 4; }

    public override bool Draw()
    {
        try
        {
            double now = Plugin.Now, dt = lastDraw == 0 ? 0 : Math.Min(0.1, now - lastDraw);
            lastDraw = now;
            var full = MyGuiManager.GetFullscreenRectangle();
            var box = new Box(0, 0, full.Width, full.Height);
            scene.Snap = SidePreview.Snap; scene.Shown = SidePreview.Shown; scene.Editable = PlannerLink.Active;
            scene.Cam.Setup(box.X, box.Y, box.W, box.H);
            if (!framed) { scene.FrameDefault(true); framed = true; }
            if (follow && scene.Snap.HasShip) { scene.Cam.GoalTarget = scene.Snap.ShipPos; scene.Cam.Target = scene.Snap.ShipPos; }
            if (Turning && scene.Snap.HasShip) heading.Update(scene.Cam, scene.Snap.ShipVel, scene.Snap.ShipFwd, dt);
            scene.Cam.Tick(dt);
            var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
            // the controller's cursor points at the map instead of the mouse while the controller is in use
            float hx = padMode ? padX : m.X, hy = padMode ? padY : m.Y;
            bool overPanel = !padMode && panelGrab;
            overPanel |= !padMode && (showStrip.Contains(hx, hy) || searchBox.Contains(hx, hy));
            // the Route Planner's panels over the map: what is under them isn't hovered (a drag already going on goes on)
            overPanel |= !padMode && !mouse.Busy && PlannerLink.OverMapPanel(hx, hy);
            scene.MouseX = overPanel ? float.NaN : hx; scene.MouseY = overPanel ? float.NaN : hy;
            scene.Help = Help + RoutePicks.Help(padMode ? 1 : 0);
            var input = MyInput.Static;
            scene.Draw(canvas, box);
            GamePad.Take(); // no buttons for the D-pad here: a push now doesn't move a focus later
            ShowStrip(box, m.X, m.Y, input);
            DrawSearch(box, m.X, m.Y, input);
            if (padMode) DrawPadCursor(Math.Max(14f, full.Height / 50f));
            if (toast != null && now < toastUntil)
            {
                float px = Math.Max(14f, full.Height / 50f), w = canvas.TextWidth(toast, px) + px * 2;
                canvas.Rect((box.W - w) / 2, box.H * 0.12f, w, px * 1.8f, MapColor.Rgb(0x0A121C, 230));
                canvas.Text(toast, box.W / 2, box.H * 0.12f + px * 0.38f, px, MapColor.Rgb(0xD8E6F0), TextAnchor.Center);
            }
        }
        catch (Exception e) { Plugin.LogThrottled("map draw failed: " + e); }
        return base.Draw();
    }

    public override bool CloseScreen(bool isUnloading = false)
    {
        Plugin.Settings.Yaw = scene.Cam.Yaw; Plugin.Settings.Pitch = scene.Cam.Pitch;
        if (!isUnloading) SidePreview.FullMapClosed();
        return base.CloseScreen(isUnloading);
    }
}
