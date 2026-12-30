using System;
using System.Collections.Generic;
using Sandbox.Game.Gui;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Input;

namespace SDX2_SystemMap;

/// <summary>
/// The map window on the game screen: beside Flip and Burn's N list, or pinned in a screen corner.
///  - Opening the N list shows the map window (ShowMapWithNav); Shift+M cycles map window, full map, off. M alone stays the game's symmetry key.
///  - The map marks the destination picked in the N list. It writes nothing to Flip and Burn and plans no route.
///  - A route another plugin hands over (<see cref="ShownRoute"/>) is drawn as given.
///  - Over the map window while the cursor is free: drag orbits, right-drag pans, the wheel zooms, a middle click re-frames.
/// </summary>
internal static class SidePreview
{
    public static readonly MapSnapshot Snap = new MapSnapshot();
    public static bool Visible;

    private static readonly MapScene scene = new MapScene { Compact = true };
    private static readonly GameCanvas canvas = new GameCanvas();
    private static readonly PanelUi ui = new PanelUi();
    private static readonly HeadingFollow previewHeading = new HeadingFollow();
    private static double lastDraw;
    private static bool reframe, navOpen, autoShown;
    private static Box followBox; // the preview's FOLLOW button (last frame)
    private static Box frameBox;  // its FRAME ROUTE button (last frame; empty with no route shown)

    /// <summary>The route another plugin handed over to be drawn (null = none).</summary>
    public static ShownRoute Shown => RouteHook.Current;

    /// <summary>Where you are going: the shown route's end, else the destination picked in Flip and Burn's list.</summary>
    public static bool Dest(out string name, out V3 pos)
    {
        var r = Shown;
        if (r != null && r.Line.Count > 1) { name = r.Title.Length > 0 ? r.Title : "Destination"; pos = r.Line[r.Line.Count - 1]; Remember(name, pos); return true; }
        if (Snap.FnbTargetName != null) { name = Snap.FnbTargetName; pos = Snap.FnbTarget; Remember(name, pos); return true; }
        // the route just ended: if the ship has arrived (near its end and slow), the view stays on that destination
        if (lastName != null && heldName == null && Plugin.Settings.DestViewHold && Snap.HasShip && V3.Distance(Snap.ShipPos, lastPos) < ArriveRadius && Snap.ShipVel.Length < ArriveSpeed)
            { heldName = lastName; heldPos = lastPos; }
        lastName = null;
        if (heldName != null && (!Snap.HasShip || V3.Distance(Snap.ShipPos, heldPos) > Math.Max(ArriveRadius, Plugin.Settings.DestViewRangeKm * 1000))) heldName = null;
        name = heldName; pos = heldPos;
        return name != null;
    }

    /// <summary>The destination the view stays on after arriving; held until you fly out of range, set another, open the map or leave.</summary>
    private static string lastName, heldName;
    private static V3 lastPos, heldPos;
    private const double ArriveRadius = 25e3, ArriveSpeed = 100;
    private static void Remember(string name, V3 pos) { if (name != lastName && name != hiddenFor) DestHidden = false; lastName = name; lastPos = pos; heldName = null; }
    public static void DropHeld() { heldName = null; lastName = null; }

    /// <summary>The destination view put away with its key, until pressed again or another destination is set.</summary>
    public static bool DestHidden { get; private set; }
    private static string hiddenFor;
    private static void ToggleDestView()
    {
        if (!DestHidden && Dest(out var name, out _)) { DestHidden = true; hiddenFor = name; DropHeld(); Notify("Destination view hidden.", true); }
        else { DestHidden = false; hiddenFor = null; Notify("Destination view on.", true); }
    }

    public static void Reset()
    {
        Visible = false; autoShown = false; Snap.FnbTargetName = null; DropHeld(); DestHidden = false; hiddenFor = null;
        ui.Focus = -1;
        RouteHook.Reset(); PlannerLink.Reset();
    }

    /// <summary>Drawing quality, everywhere it applies: the sprite canvas, the map's curves, the destination view.</summary>
    public static void ApplyQuality(bool ultra)
    {
        GameCanvas.Ultra = ultra;
        MapScene.Detail = ultra ? 2 : 1;
        DestinationView.Ultra = ultra;
    }

    /// <summary>Another set of settings came into use (a different ship's): the map takes them up.</summary>
    public static void SettingsSwapped()
    {
        var s = Plugin.Settings;
        ApplySettings(s);
        reframe = true;
        if (s.Pip) { Visible = true; autoShown = false; }
        else if (!navOpen && !MapScreen.IsOpen) Visible = false;
        OwnShipIcon.Refresh();
    }

    public static void ApplySettings(MapSettings s)
    {
        scene.Opt = s.Options;
        MapScene.DefaultGridKm = s.DefaultGridKm;
        MapScene.ShipIconFromShip = s.ShipIconFromShip;
        ApplyQuality(s.Ultra);
        scene.Cam.Yaw = s.Yaw; scene.Cam.Pitch = s.Pitch;
    }

    /// <summary>
    /// Admin mode or AFK (<see cref="PlayGuard"/>): close the full map and hide the preview. Visible is kept, so it
    /// all comes back as it was.
    /// </summary>
    public static void Pause()
    {
        if (MapScreen.IsOpen) MapScreen.Close();
        mouse.Reset(scene);
    }

    /// <summary>Every frame while AFK: the full map and the pinned preview stay up as a read-only view; no input is taken.</summary>
    public static void ViewUpdate(double now)
    {
        cursorFree = false;
        mouse.Reset(scene);
        GameState.Fill(Snap, now);
        RouteHook.Update(now);
    }

    /// <summary>Every frame, from Plugin.Update.</summary>
    public static void Update(double now)
    {
        GameState.Fill(Snap, now);
        if (Snap.HasShip) Snap.Trail.Record(Snap.ShipName, Snap.ShipPos, now); else Snap.Trail.Clear();
        if (Snap.HasShip) Snap.Burn.Record(Snap.ShipName, Snap.ShipVel, now); else Snap.Burn.Clear();
        RouteHook.Update(now);
        bool was = navOpen;
        navOpen = FlipAndBurnLink.IsNavMenuOpen();
        // the full map is up: F&B's list (Rich HUD) would stay drawn under it and take the map's clicks as picks, so
        // it closes (as pressing N does)
        if (navOpen && MapScreen.IsOpen) { FlipAndBurnLink.CloseNavMenu(); navOpen = false; }
        if (navOpen && !was)
        {
            if (Plugin.Settings.ShowMapWithNav && !Visible) { Visible = true; autoShown = true; reframe = true; }
        }
        else if (!navOpen && was)
        {
            if (autoShown && !Pinned) Visible = false;
            autoShown = false;
        }

        if (OutOfCockpit) { if (MapScreen.IsOpen) MapScreen.Close(); mouse.Reset(scene); return; }
        HandleKeys();
        HoldCursor(now);
        cursorFree = GameOrCursor() && (navOpen || holding || RichHudCursor.Shown);
        ClaimCursor(now);
        if (Visible && cursorFree) { HandleMouse(); MapKeys(); }
        else mouse.Reset(scene);
    }

    private static bool holding; // the shared mouse cursor is up

    private const string CursorOwner = "ProtogenSystemMap";
    private static bool claimHeld; // this plugin holds the shared cursor's claim
    private static bool clicksOurs = true; // the mouse buttons and wheel are ours to act on this frame
    private static double hudDrawnAt; // when the HUD panels were last drawn (their boxes are from then)

    /// <summary>
    /// What is drawn on the HUD lies over the Virtual Displays screens, so while the shared cursor is over the side map
    /// or one of our panels (or a drag of ours is going) this plugin holds the cursor's claim: the screen underneath then
    /// leaves the click alone. Where another plugin's panel holds it, our clicks wait. Let go as the cursor leaves.
    /// </summary>
    private static void ClaimCursor(double now)
    {
        bool want = false;
        if (cursorFree && SharedCursor.IsUp)
        {
            Mouse(out float mx, out float my);
            want = mouse.Busy || followPress || framePress || ui.Dragging != null || OverMap() || Visible && !PipHidden && (followBox.Contains(mx, my) || frameBox.Contains(mx, my));
        }
        if (want) { claimHeld = SharedCursor.Claim(CursorOwner); clicksOurs = claimHeld; return; }
        if (claimHeld) SharedCursor.Release(CursorOwner);
        claimHeld = false;
        clicksOurs = true;
    }

    /// <summary>
    /// The mouse key all the Protogen plugins share (Ctrl+Alt unless changed), held: a cursor comes up and takes the mouse
    /// off the ship, so you can use the map without turning the ship.
    /// </summary>
    private static void HoldCursor(double now)
    {
        // with the N list or another Rich HUD menu open the mouse is free already
        bool wanted = KeysFree() && !navOpen && !RichHudCursor.Shown && Visible && !PipHidden;
        holding = SharedCursor.Offer(wanted);
    }

    /// <summary>The mouse cursor is free on the game screen: F&amp;B's N list or another Rich HUD menu is open.</summary>
    private static bool cursorFree;

    /// <summary>The game screen has focus (no menu, terminal or pop-up over it).</summary>
    private static bool InGame => GameOrCursor() || MyScreenManager.GetScreenWithFocus()?.GetType().Name == "MyGuiScreenChat"; // chat typing keeps the map up

    private static bool GameOrCursor() => MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay || SharedCursor.IsUp;

    /// <summary>Our keys fire only on the plain game screen, with chat and F&amp;B's search box closed.</summary>
    public static bool KeysFree() =>
        GameOrCursor()
        && !(MyAPIGateway.Gui?.ChatEntryVisible ?? false)
        && !FlipAndBurnLink.IsSearching();

    private static void HandleKeys()
    {
        var input = MyInput.Static;
        if (input == null || !KeysFree()) return;
        // each binding fires only with exactly its modifiers, so plain M stays the game's symmetry key
        if (Binds.Map.Pressed()) CycleView();
        else if (Binds.Pin.Pressed()) Notify(TogglePip(), true);
        else if (Binds.DestView.Pressed()) ToggleDestView();
        else switch (GamePad.Pressed())
        {
            case GamePad.Shortcut.DestView: ToggleDestView(); break;
            case GamePad.Shortcut.FullMap: autoShown = false; MapScreen.Open(); break;
        }
    }

    /// <summary>
    /// Esc (or the controller's B) on the game screen: closes what we have up (the map window, unless it is
    /// pinned) and returns true, so the game's pause menu stays shut. False with nothing to close: Esc is the game's.
    /// </summary>
    public static bool EscapeClose()
    {
        if (!WorldGate.Active || (PlayGuard.Blocked && !PlayGuard.ViewOnly)) return false;
        if (!(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay) || (MyAPIGateway.Gui?.ChatEntryVisible ?? false)) return false;
        if (navOpen || FlipAndBurnLink.IsNavMenuOpen()) return false; // the list is Flip and Burn's own to close
        if (Visible && !Pinned) { Visible = false; autoShown = false; return true; }
        return false;
    }

    /// <summary>Frame the map window again on its next draw (after the default zoom changes).</summary>
    public static void Reframe() => reframe = true;

    /// <summary>The map key (Shift+M): map window → full map → off (the full map's map key does the last step).</summary>
    private static void CycleView()
    {
        autoShown = false;
        if (!Visible) { Visible = true; reframe = true; return; }
        MapScreen.Open();
    }

    /// <summary>The help row under the map: each bound key and what it does.</summary>
    private static string KeysHelp()
    {
        var sb = new System.Text.StringBuilder("KEYS|");
        void Add(KeyCombo b, string what) { if (b.IsNone) return; if (sb.Length > 5) sb.Append(MapScene.Sep); sb.Append(b.Display).Append(' ').Append(what); }
        Add(Binds.Map, "map, full map, off"); Add(Binds.Pin, "pin");
        sb.Append(MapScene.Sep).Append(SharedCursor.Binding).Append(" (hold) mouse");
        return sb.ToString();
    }

    /// <summary>The map key in the full map: close it and hide the map window, ending the cycle.</summary>
    public static void CycleOff()
    {
        Visible = false;
        autoShown = false;
    }

    public static void Notify(string text, bool ok = true)
    {
        if (string.IsNullOrEmpty(text)) return;
        try { MyAPIGateway.Utilities.ShowNotification(text, 4000, ok ? "White" : "Red"); } catch { }
        SecondScreen.Echo(text, ok); // a click there gets its answer there too (the HUD may be on another screen)
        if (!ok) Plugin.Log("notice: " + text);
    }

    /// <summary>Mouse in screen pixels (works under RichHud's cursor, where the GUI cursor isn't updated).</summary>
    public static void Mouse(out float x, out float y)
    {
        var input = MyInput.Static;
        var full = MyGuiManager.GetFullscreenRectangle();
        var area = input.GetMouseAreaSize();
        var p = input.GetMousePosition();
        x = area.X > 0 ? p.X / area.X * full.Width : p.X;
        y = area.Y > 0 ? p.Y / area.Y * full.Height : p.Y;
    }

    /// <summary>Picture-in-picture: the preview in a screen corner while F&amp;B's list is closed.</summary>
    private static bool InPip => Pinned && !navOpen;
    private static bool Pinned => Plugin.Settings.Pip;
    public static bool PinnedNow => Pinned;
    /// <summary>The pinned map is in its corner on screen now.</summary>
    public static bool PipOnScreen => InPip && Visible && !PipHidden;
    /// <summary>The pinned map is put away for now: "Third person only" is on and the camera is in first person.</summary>
    private static bool PipHidden => InPip && Plugin.Settings.PipThirdPerson && Snap.FirstPerson;
    public static bool InGameScreen => InGame;
    /// <summary>The preview's window this frame when it gave its place to the destination view (null when it didn't).</summary>
    public static Box? GivenUp { get; private set; }

    /// <summary>The full map closed (Esc, the map key): a preview that was pinned stays pinned. Otherwise the map key's "off" stands.</summary>
    public static void FullMapClosed()
    {
        if (!Plugin.Settings.Pip) return;
        Visible = true; autoShown = false; reframe = true;
    }
    private static bool wasPip;

    /// <summary>
    /// Where the map draws on the HUD, for the other plugins' settings previews (<see cref="SDX2_SystemMap.HudAreas"/>):
    /// name, x / y / width / height as fractions of the display, and whether it is drawn right now. The map's windows
    /// are listed where the settings put them even while hidden. temporary: what only comes up for a while instead
    /// (the destination view), where it was last drawn.
    /// </summary>
    public static void HudAreas(List<VRage.MyTuple<string, VRageMath.Vector4, bool>> list, bool temporary)
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        float w = full.Width, h = full.Height;
        if (w <= 0 || h <= 0) return;
        var s = Plugin.Settings;
        bool drawn = Plugin.Now - hudDrawnAt < 0.5;
        if (!temporary)
        {
            bool mapUp = drawn && Visible && !PipHidden && GivenUp == null;
            if (s.Pip || InPip) AddArea(list, PinnedArea, SideLayout.Pip(w, h, s.PipSize, s.PipCorner, s.PipX, s.PipY), mapUp && InPip, w, h);
            AddArea(list, WindowArea, NavBox(w, h), mapUp && !InPip, w, h);
            return;
        }
        var dest = DestinationView.Shown;
        if (s.DestView)
            AddArea(list, "Destination view", dest.W > 0 ? dest : DestWindow(w, h), dest.W > 0, w, h);
    }

    private static readonly List<Box> destTaken = new List<Box>();
    private static readonly List<Box> destSoft = new List<Box>();

    /// <summary>Where the destination view goes in its own corner: clear of the other plugins' panels that are up, of the pinned map and of the map window.</summary>
    public static Box DestWindow(float w, float h)
    {
        var s = Plugin.Settings;
        destTaken.Clear();
        destTaken.AddRange(SDX2_SystemMap.HudAreas.Taken(w, h));
        if ((destTaken.Count > 0 || s.PipX >= 0) && PipOnScreen) destTaken.Add(SideLayout.Pip(w, h, s.PipSize, s.PipCorner, s.PipX, s.PipY));
        // the map's own side window while it is up (it may itself have moved to the only free space)
        if (s.AvoidPanels && Visible && !PipHidden && !InPip && GivenUp == null && Plugin.Now - hudDrawnAt < 0.5) destTaken.Add(WindowBox());
        // once it has to move it also keeps off the game's own HUD, and off the middle of the view where the crosshair
        // and the ship's heading marks are (it never moves out of its own corner for these)
        destSoft.Clear();
        destSoft.AddRange(SDX2_SystemMap.HudAreas.GameHud(w, h));
        if (s.AvoidPanels) destSoft.Add(DestView.Aim(w, h));
        return DestView.Window(w, h, s.DestViewSize, s.DestViewCorner, s.PipCorner, PipOnScreen && s.PipX < 0, destTaken, destSoft);
    }

    private static void AddArea(List<VRage.MyTuple<string, VRageMath.Vector4, bool>> list, string name, Box b, bool visible, float w, float h)
    {
        if (b.W > 0 && b.H > 0) list.Add(VRage.MyTuple.Create(name, new VRageMath.Vector4(b.X / w, b.Y / h, b.W / w, b.H / h), visible));
    }

    private static readonly Func<float, float, float> StripFor = (mapW, mapH) => scene.StripFor(mapW, mapH);

    public const string PinnedArea = "Pinned map", WindowArea = "Map window (N list)";

    /// <summary>
    /// Puts one of the map's HUD areas at rect (fractions of the display): from the map's own settings picture and,
    /// through the shared HUD areas, from Virtual Displays' HUD tab. The pinned map goes where it is put, at the size
    /// its width gives; the map window too, and it goes back beside the N list when put near its place there.
    /// Both within their size limits and on the display. Other names are ignored. save: write the settings now.
    /// </summary>
    public static void MoveArea(string name, VRageMath.Vector4 rect, bool save = true)
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        float w = full.Width, h = full.Height;
        if (w <= 0 || h <= 0 || float.IsNaN(rect.X + rect.Y + rect.Z + rect.W)) return;
        var s = Plugin.Settings;
        if (name == PinnedArea)
        {
            if (rect.Z > 0) s.PipSize = SideLayout.PipScale(h, rect.Z * w);
            var b = SideLayout.Pip(w, h, s.PipSize, s.PipCorner, Math.Max(0, Math.Min(1, rect.X)), Math.Max(0, Math.Min(1, rect.Y)));
            s.PipX = b.X / w; s.PipY = b.Y / h;
        }
        else if (name == WindowArea)
        {
            // no width given: only moved. A width with its place unchanged: only resized, and it stays where it is.
            var now = NavBox(w, h);
            bool sized = rect.Z > 0;
            bool moved = !sized || Math.Abs(rect.X - now.X / w) > 0.002f || Math.Abs(rect.Y - now.Y / h) > 0.002f;
            float half = (sized ? rect.Z : now.W / w) / 2;
            if (moved) s.PreviewLeft = rect.X + half < 0.5f;
            if (sized) s.PreviewSize = SideLayout.WindowScale(w, h, s.PreviewLeft, rect.Z * w);
            if (moved)
            {
                // let go near its place beside the N list: it is back there (and keeps clear of other panels again)
                var home = SideLayout.Box(w, h, s.PreviewSize, s.PreviewLeft, StripFor, null);
                if (Math.Abs(rect.X - home.X / w) < 0.02f && Math.Abs(rect.Y - home.Y / h) < 0.03f) s.PreviewX = s.PreviewY = -1;
                else
                {
                    var b = SideLayout.Placed(home, w, h, Math.Max(0, Math.Min(1, rect.X)), Math.Max(0, Math.Min(1, rect.Y)));
                    s.PreviewX = b.X / w; s.PreviewY = b.Y / h;
                }
            }
        }
        else return;
        if (save) Plugin.SaveSettings();
    }

    private static Box WindowBox()
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        var s = Plugin.Settings;
        return InPip ? SideLayout.Pip(full.Width, full.Height, s.PipSize, s.PipCorner, s.PipX, s.PipY)
            : NavBox(full.Width, full.Height);
    }

    /// <summary>The map window: where the player dragged it, else beside the N list (there it keeps clear of other panels).</summary>
    private static Box NavBox(float w, float h)
    {
        var s = Plugin.Settings;
        if (s.PreviewX >= 0 && s.PreviewY >= 0)
            return SideLayout.Placed(SideLayout.Box(w, h, s.PreviewSize, s.PreviewLeft, StripFor, null), w, h, s.PreviewX, s.PreviewY);
        return SideLayout.Box(w, h, s.PreviewSize, s.PreviewLeft, StripFor, SDX2_SystemMap.HudAreas.Taken(w, h));
    }

    /// <summary>Picture-in-picture on or off (Alt+key, the cockpit toolbar action). Returns the message to show.</summary>
    public static string SetPip(bool on)
    {
        if (PlayGuard.Blocked) return Paused;
        Plugin.Settings.Pip = on;
        if (on) { Visible = true; autoShown = false; }
        else if (!navOpen) Visible = false;
        reframe = true;
        Plugin.SaveSettings();
        return on ? "Map pinned (" + CornerName(Plugin.Settings.PipCorner) + ")." + (Binds.Pin.IsNone ? "" : " " + Binds.Pin.Display + " to unpin.")
                  : "Map unpinned.";
    }

    public static string TogglePip() => SetPip(!(Pinned && Visible));

    public static string Paused => "3D Star Map is paused (" + PlayGuard.Reason + ").";

    /// <summary>The next corner for the pinned preview (Q in the full map): top right, bottom right, bottom left, top left.</summary>
    public static string NextPipCorner()
    {
        var s = Plugin.Settings;
        s.PipCorner = SideLayout.NextCorner(s.PipCorner);
        s.PipX = s.PipY = -1; // back from a place of the player's own to the corners
        return SetPip(true);
    }

    public static string CornerName(string c) => c == "TL" ? "top left" : c == "BR" ? "bottom right" : c == "BL" ? "bottom left" : "top right";

    /// <summary>Show the pinned preview when a world loads with PiP on.</summary>
    public static void Start()
    {
        Plugin.Settings.PreviewFollow = true; // each session starts centred on your ship
        if (Plugin.Settings.Pip) { Visible = true; reframe = true; }
    }

    /// <summary>The full map's mouse controls, in the preview while the N list is open and the mouse is over it.</summary>
    private static readonly MapMouse mouse = new MapMouse
    {
        Toast = t => Notify(t),
        Following = () => Plugin.Settings.PreviewFollow,
        Unfollow = () => Plugin.Settings.PreviewFollow = false,
        Turning = () => Plugin.Settings.PreviewFollow && Plugin.Settings.FollowHeading,
        Heading = previewHeading,
    };

    /// <summary>The mouse is over the preview's map (not its FOLLOW button or F&amp;B's list), with the cursor free.</summary>
    private static bool OverMap()
    {
        if (!Visible || PipHidden || !cursorFree || MapScreen.IsOpen || OutOfCockpit || GivenUp != null) return false;
        Mouse(out float mx, out float my);
        var full = MyGuiManager.GetFullscreenRectangle();
        return WindowBox().Contains(mx, my) && !followBox.Contains(mx, my) && !frameBox.Contains(mx, my) && !(navOpen && SideLayout.FnbList(full.Width, full.Height).Contains(mx, my));
    }

    private static bool followPress; // the left button went down on FOLLOW SHIP
    private static bool framePress;  // ... on FRAME ROUTE

    /// <summary>A route is on the map to frame: the planner's, or the autopilot list's.</summary>
    private static bool HasRoute => Shown != null && Shown.Line.Count > 1;

    /// <summary>The whole route in view (as F does while one is shown). Following the ship ends: it would pull the view back.</summary>
    private static void FrameRoute()
    {
        if (!HasRoute) return;
        if (Plugin.Settings.PreviewFollow) { Plugin.Settings.PreviewFollow = false; Plugin.SaveSettings(); }
        scene.FrameDefault(false);
    }

    private static void ToggleFollow()
    {
        bool f = Plugin.Settings.PreviewFollow = !Plugin.Settings.PreviewFollow;
        if (f && Snap.HasShip) scene.Cam.FlyTo(Snap.ShipPos, Math.Min(scene.Cam.GoalDistance, MapScene.ShipViewDistance));
        Plugin.SaveSettings();
    }

    private const double PadTurnRate = 1.8, PadZoomRate = 6, PadPanRate = 0.7; // as the full map's
    private static double lastPadMap;

    /// <summary>From the game screen's input (each update): true when the controller was used on the map window, so the
    /// game screen doesn't act on the same press or stick.</summary>
    public static bool PadInput() => navOpen && !MapScreen.IsOpen && !OutOfCockpit && !PlayGuard.Blocked && GamePad.Active && PadMap();

    /// <summary>
    /// The controller on the map window while the N list is open and the cursor (Rich HUD's: right stick, LB clicks)
    /// is over the map: the left stick moves the map, R3 focuses, X / Y / L3 follow, frame and turn with ship; with
    /// RB + LB held the right stick turns and tilts, the left stick zooms, R3 shows the whole system.
    /// </summary>
    private static bool PadMap()
    {
        double now = Plugin.Now, dt = Math.Min(0.1, now - lastPadMap);
        lastPadMap = now;
        if (!GamePad.ReadMap(out var p) || dt <= 0 || !Visible || !OverMap()) return false;
        var s = Plugin.Settings;
        bool used = false;
        bool x = GamePad.Fired(Binds.PadFollow), y = GamePad.Fired(Binds.PadFrame), r3 = GamePad.Fired(Binds.PadFocus), whole = GamePad.Fired(Binds.PadSystem);
        if (whole) { s.PreviewFollow = false; scene.Cam.FlyTo(V3.Zero, 6e7); }
        if (p.Bumpers)
        {
            if (p.Rx != 0 || p.Ry != 0)
            {
                double yaw = -p.Rx * PadTurnRate * dt;
                scene.Cam.Orbit(yaw, p.Ry * PadTurnRate * dt);
                if (s.PreviewFollow && s.FollowHeading) previewHeading.Turned(yaw);
                used = true;
            }
            if (p.Ly != 0) { scene.Cam.Zoom(-p.Ly * PadZoomRate * dt); used = true; }
        }
        else
        {
            if (p.Lx != 0 || p.Ly != 0)
            {
                float k = (float)(MyGuiManager.GetFullscreenRectangle().Height * PadPanRate * dt);
                scene.Cam.Pan(-p.Lx * k, -p.Ly * k);
                if (s.PreviewFollow) { s.PreviewFollow = false; Notify("Follow ship: off (moved the map)"); }
                used = true;
            }
            Mouse(out float pmx, out float pmy);
            if (GamePad.Fired(Binds.PadDest)) mouse.PadSelect(scene);
            if (GamePad.Fired(Binds.PadWaypoint)) mouse.PadWaypoint(scene, pmx, pmy);
            if (r3) mouse.PadFocus(scene);
            if (x) { ToggleFollow(); Notify(!s.PreviewFollow ? "Follow ship: off" : Snap.HasShip ? "Follow ship: on" : "Follow ship: on (sit in a cockpit)"); }
            if (y) { s.PreviewFollow = false; scene.FrameDefault(false); }
            if (GamePad.Fired(Binds.PadTurn))
            {
                s.FollowHeading = !s.FollowHeading; previewHeading.Offset = 0; Plugin.SaveSettings();
                Notify(s.FollowHeading ? (s.PreviewFollow ? "Turn with ship: on (travel points up)" : "Turn with ship: on (when following: " + Binds.PadFollow.Display + ")") : "Turn with ship: off");
                used = true;
            }
        }
        return used || x || y || r3 || whole;
    }

    private static void HandleMouse()
    {
        var input = MyInput.Static;
        Mouse(out float mx, out float my);
        bool over = OverMap() && clicksOurs; // (not while another plugin's panel has the shared cursor)
        mouse.Handle(scene, input, mx, my, over || mouse.Busy);
        bool onFollow = Visible && clicksOurs && followBox.Contains(mx, my);
        if (input.IsNewLeftMousePressed()) followPress = onFollow;
        if (input.IsNewLeftMouseReleased())
        {
            if (followPress && onFollow) ToggleFollow();
            followPress = false;
        }
        bool onFrame = Visible && clicksOurs && frameBox.Contains(mx, my);
        if (input.IsNewLeftMousePressed()) framePress = onFrame;
        if (input.IsNewLeftMouseReleased())
        {
            if (framePress && onFrame) FrameRoute();
            framePress = false;
        }
        if (over && input.IsNewMiddleMousePressed()) { reframe = true; Plugin.Settings.PreviewFollow = false; }
    }

    /// <summary>The preview's help while the cursor is free: the mouse controls and keys (keys while the mouse is over it).</summary>
    private static string PreviewHelp(string keys)
    {
        const string s = MapScene.Sep;
        var o = Plugin.Settings.Options;
        string On(bool b) => b ? "on" : "off";
        // the controller was used last: its buttons instead
        if (GamePad.Active) return "VIEW|Right stick cursor (LB clicks)" + s + "Left stick move map" + s + "RB+LB + right stick turn / tilt" + s + "RB+LB + left stick zoom" + s + Pad(Binds.PadFocus, "focus") + Pad(Binds.PadFollow, "follow ship") + Pad(Binds.PadTurn, "turn with ship: " + On(Plugin.Settings.FollowHeading)) + Pad(Binds.PadFrame, "frame") + Pad(Binds.PadSystem, "whole system", false) + "\n"
            + keys;
        return "VIEW|Drag orbit" + s + "Right-drag pan" + s + "Wheel zoom" + s + "Click focus" + s + "Middle-click re-frame" + s + "S follow ship" + s + "U turn with ship: " + On(Plugin.Settings.FollowHeading) + s + "F frame" + s + "H whole system\n"
            + "SHOW|G grid: " + On(o.Grid) + s + "O orbits: " + On(o.Orbits) + s + "X sectors: " + On(o.Sectors) + s + "T stations: " + On(o.Stations) + s + "P GPS: " + On(o.Gps) + s + "L labels: " + On(o.Labels) + s + "V trail: " + On(o.Trail) + s + "J moons: " + On(o.Moons) + s + "K theme: " + MapTheme.Current.Name + s + "Keys work with the mouse over the map\n"
            + keys;
    }

    /// <summary>"R3 focus  ·  " for the key help; nothing when unbound.</summary>
    internal static string Pad(PadCombo c, string what, bool sep = true) => c.IsNone ? "" : c.Display + " " + what + (sep ? MapScene.Sep : "");

    /// <summary>The full map's keys, while the mouse is over the preview (not while Flip and Burn's search box takes typing).</summary>
    private static void MapKeys()
    {
        var input = MyInput.Static;
        if (input == null || !OverMap() || !KeysFree() || input.IsAnyCtrlKeyPressed() || input.IsAnyAltKeyPressed()) return;
        var s = Plugin.Settings; var o = s.Options;
        bool save = true;
        if (input.IsNewKeyPressed(MyKeys.F)) { s.PreviewFollow = false; scene.FrameDefault(false); }
        else if (input.IsNewKeyPressed(MyKeys.H)) { s.PreviewFollow = false; scene.Cam.FlyTo(V3.Zero, 6e7); }
        else if (input.IsNewKeyPressed(MyKeys.S))
        {
            s.PreviewFollow = !s.PreviewFollow;
            if (s.PreviewFollow && Snap.HasShip) scene.Cam.FlyTo(Snap.ShipPos, Math.Min(scene.Cam.GoalDistance, MapScene.ShipViewDistance));
            Notify(!s.PreviewFollow ? "Follow ship: off" : Snap.HasShip ? "Follow ship: on" : "Follow ship: on (sit in a cockpit)");
        }
        else if (input.IsNewKeyPressed(MyKeys.U))
        {
            s.FollowHeading = !s.FollowHeading; previewHeading.Offset = 0;
            Notify(s.FollowHeading ? (s.PreviewFollow ? "Turn with ship: on (travel points up)" : "Turn with ship: on (when following: S)") : "Turn with ship: off");
        }
        else if (input.IsNewKeyPressed(MyKeys.G)) o.Grid = !o.Grid;
        else if (input.IsNewKeyPressed(MyKeys.O)) o.Orbits = !o.Orbits;
        else if (input.IsNewKeyPressed(MyKeys.X)) o.Sectors = !o.Sectors;
        else if (input.IsNewKeyPressed(MyKeys.T)) o.Stations = !o.Stations;
        else if (input.IsNewKeyPressed(MyKeys.P)) o.Gps = !o.Gps;
        else if (input.IsNewKeyPressed(MyKeys.L)) o.Labels = !o.Labels;
        else if (input.IsNewKeyPressed(MyKeys.J)) o.Moons = !o.Moons;
        else if (input.IsNewKeyPressed(MyKeys.V)) o.Trail = !o.Trail;
        else if (input.IsNewKeyPressed(MyKeys.K)) Notify(MapScreen.NextTheme());
        else save = false;
        if (save) Plugin.SaveSettings();
    }

    /// <summary>OnlyInCockpit is on and you're not in a ship controller: nothing drawn, no keys. Visible and the pin are
    /// kept, so it all comes back when you sit down.</summary>
    public static bool OutOfCockpit => Plugin.Settings.OnlyInCockpit && !Snap.InCockpit;

    /// <summary>Drawn after the game screen (GamePlayDrawPatch), on the main thread. Not over the pause menu, the
    /// terminal or a pop-up. While Rich HUD's cursor shows, a cursor is drawn over the map too (its own goes under).</summary>
    public static void Draw()
    {
        double now = Plugin.Now, dt = Math.Min(0.1, Math.Max(0, now - lastDraw));
        lastDraw = now;
        GivenUp = null;
        if (MapScreen.IsOpen || OutOfCockpit || !InGame) return;
        if (PlayGuard.Blocked && !PlayGuard.ViewOnly) return; // AFK: everything is still shown, read-only (no keys, mouse, prompts or writes)
        hudDrawnAt = now;
        DrawAll(now, dt);
        if (!cursorFree || !RichHudCursor.Shown) return; // the shared cursor is the game's own, drawn on top already
        Mouse(out float cx, out float cy);
        if (Visible && !PipHidden && GivenUp == null && WindowBox().Contains(cx, cy))
            RichHudCursor.Draw(cx, cy, MyGuiManager.GetFullscreenRectangle().Height);
    }

    /// <summary>The plugin's own boxes on the flight HUD this frame, which other mods' marker labels are moved off
    /// (<see cref="ModLabels"/>); <see cref="KeepClearAt"/> is when they were set.</summary>
    public static readonly List<Box> KeepClear = new List<Box>();
    public static double KeepClearAt;

    private static void DrawAll(double now, double dt)
    {
        KeepClear.Clear(); KeepClearAt = now;
        if (DestinationView.Shown.W > 0) KeepClear.Add(DestinationView.Shown);
        var full = MyGuiManager.GetFullscreenRectangle();
        float sw = full.Width, sh = full.Height;
        float px = Math.Max(14f, sh / 52f);
        var input = MyInput.Static;
        float mx = float.NaN, my = float.NaN;
        if (cursorFree) Mouse(out mx, out my);
        bool click = cursorFree && clicksOurs;
        ui.Input(canvas, mx, my, click && input.IsLeftMousePressed(), click && input.IsNewLeftMousePressed(), click && input.IsNewLeftMouseReleased());
        var hs = Plugin.Settings;

        // the destination view may take the preview's place (the setting; not while F&B's list is open)
        if (Visible && !PipHidden && !navOpen && hs.DestViewReplacesMap && DestinationView.Wanted(InGame)) { GivenUp = WindowBox(); followBox = default; frameBox = default; }
        else if (Visible && !PipHidden)
        {
            bool pip = InPip;
            if (pip != wasPip) { wasPip = pip; reframe = true; }
            scene.Snap = Snap; scene.Shown = Shown; scene.Editable = !pip && PlannerLink.Active; scene.Mini = pip;
            // the key bar is set before the window is placed: its height is part of the window's, and with last frame's
            // text the map was drawn for one frame at the wrong size each time the cursor came up or went away
            string keys = KeysHelp();
            if (pip) { scene.MouseX = mx; scene.MouseY = my; scene.Help = ""; }
            else if (cursorFree) { scene.MouseX = mx; scene.MouseY = my; scene.Help = PreviewHelp(keys) + RoutePicks.Help(GamePad.Active ? 1 : 0); }
            else { scene.MouseX = scene.MouseY = float.NaN; scene.Help = keys; }
            var box = WindowBox();
            // the camera covers the map only (last frame's), not the info strip that hangs below it
            var area = scene.MapArea;
            if (area.X != box.X || area.Y != box.Y || area.W != box.W || area.H > box.H || area.H <= 0) area = box;
            scene.Cam.Setup(area.X, area.Y, area.W, area.H);
            if (reframe) { scene.FrameDefault(true); reframe = false; }
            bool follow = Plugin.Settings.PreviewFollow;
            if (follow && Snap.HasShip) { scene.Cam.GoalTarget = Snap.ShipPos; scene.Cam.Target = Snap.ShipPos; }
            if (pip && follow && Snap.HasShip && Plugin.Settings.PipSpeedZoom)
            {
                // zoom by speed; a new goal only once it is 8% off, so small speed changes don't keep the view creeping
                double want = MapScene.SpeedViewDistance(Snap.ShipVel.Length);
                if (Math.Abs(want - scene.Cam.GoalDistance) > scene.Cam.GoalDistance * 0.08) scene.Cam.GoalDistance = want;
            }
            if (follow && Snap.HasShip && Plugin.Settings.FollowHeading) previewHeading.Update(scene.Cam, Snap.ShipVel, Snap.ShipFwd, dt);
            scene.Cam.Tick(dt);
            scene.Draw(canvas, box);
            KeepClear.Add(box);
            // FOLLOW toggle, top right of the preview (clickable while the cursor is free)
            float fpx = px * 0.75f;
            string ft = "FOLLOW SHIP";
            float fw = canvas.TextWidth(ft, fpx) + fpx * 1.6f, fh = fpx * 1.7f;
            followBox = new Box(box.Right - fw - fpx * 0.6f, scene.TitleBottom + fpx * 0.5f, fw, fh);
            if (cursorFree)
            {
                // a click is handled in HandleMouse; A on it (the controller's focus) here
                if (ui.Button(followBox, ft, fpx, MapScene.ShipColor, follow) && !ui.Released) ToggleFollow();
            }
            else if (follow)
            {
                canvas.Rect(followBox.X, followBox.Y, fw, fh, MapColor.Rgb(0x0A121C, 200));
                canvas.Text(ft, followBox.X + fpx * 0.8f, followBox.Y + fpx * 0.35f, fpx, MapScene.ShipColor);
            }
            // FRAME ROUTE under it, only while a route is shown and the cursor is there to click it
            if (cursorFree && HasRoute)
            {
                string rt = "FRAME ROUTE";
                float rw = canvas.TextWidth(rt, fpx) + fpx * 1.6f;
                frameBox = new Box(box.Right - rw - fpx * 0.6f, followBox.Bottom + fpx * 0.4f, rw, fh);
                if (ui.Button(frameBox, rt, fpx, MapScene.PlanCol, false) && !ui.Released) FrameRoute();
            }
            else frameBox = default;
        }
        else { followBox = default; frameBox = default; }
    }

    /// <summary>The full map picks its camera up from the preview's.</summary>
    public static OrbitCamera Camera => scene.Cam;
}