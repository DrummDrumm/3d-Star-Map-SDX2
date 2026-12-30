#if !LINUX // Windows only (WinForms, GDI+, user32): see LinuxStubs.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SDX2_SystemMap;

/// <summary>
/// The full map on a second screen (setting "Map on a second screen", or its key): a window of its own
/// (<see cref="MapWindow"/>) showing the same map as the full map, with its own view. The game thread draws it here
/// (30 frames a second at most) into a <see cref="DrawList"/>; the window plays it back on its own thread.
/// Touch: drag orbit, pinch zoom, two fingers move pan / twist turn, tap focus. A mouse on that screen works as in the
/// full map. The buttons down its side do what the full map's keys do.
/// </summary>
internal static class SecondScreen
{
    private const double FrameTime = 1 / 30.0;
    private static MapWindow win;
    /// <summary>The map, touch and buttons.</summary>
    private static readonly MapSurface surface = new MapSurface(() => Plugin.Settings.PreviewFollow, v => Plugin.Settings.PreviewFollow = v)
    {
        Full = () => win != null && win.Full,
        SetFull = f => win?.SetFull(f),
        Shift = () => MapWindow.ShiftHeld,
    };
    private static GdiCanvas measurer;
    private static Func<string, float, float> measure;
    private static double lastFrame;
    private static bool opening, closedHere;

    public static bool IsOpen => win != null && !win.Gone;

    // ---- the shared second screen with the other Protogen plugins (Damage Control, Docking Solutions)
    private static bool hubHidden;
    private static Rectangle hubPlace;
    private static SecondScreenHub.Box hubBar;
    internal const string HubName = "3D Star Map";
    internal static readonly SecondScreenHub Hub = new SecondScreenHub(HubName, SecondScreenHub.MapOrder,
        () => Plugin.Settings.SecondScreen && WorldGate.Active && Available, () => IsOpen, ShowFromHub, () => 0, PlaceFromHub, () => IsOpen && (win.Full || sharedFull), HubGet, HubSet);

    /// <summary>The window was made to fill its place because the screen is shared (its own WINDOW mode comes back after).</summary>
    private static bool sharedFull;

    /// <summary>A monitor other than the game's (read every half second). Without one the second screen stays inactive: no
    /// window, no leading; the setting is kept and it opens by itself once one is there.</summary>
    public static bool Available { get; private set; } = SecondScreenHub.Available;

    /// <summary>The setting is on but there is only one monitor.</summary>
    public static bool Inactive => Plugin.Settings.SecondScreen && !Available;
    public const string NeedsMonitor = "Needs a second monitor";

    /// <summary>The Monitor setting (a DeviceName, "" for Auto): saved, and the window moves there now.</summary>
    public static void SetMonitor(string device) => HubSet("Monitor", device ?? "");

    /// <summary>A layout change from the settings: laid out again at once.</summary>
    public static void Relayout() { nextLead = 0; }

    /// <summary>Virtual Displays' second-screen tab reads the map's settings here ("Share": none, the map takes the rest).</summary>
    private static object HubGet(string key)
    {
        var s = Plugin.Settings;
        switch (key)
        {
            case "On": return s.SecondScreen;
            case "Fill": return s.SecondScreenMode != "window"; // the saved setting (while shared every window fills)
            case "Monitor": return s.SecondScreenDevice ?? "";
            case "Device": return IsOpen && !string.IsNullOrEmpty(win.Display) ? win.Display : PickScreen()?.Device ?? "";
            case "Side": return s.SecondScreenSide;
        }
        return null;
    }

    /// <summary>Virtual Displays' tab changes one (game thread): saved as the map's own settings page does, applied now.</summary>
    private static void HubSet(string key, object value)
    {
        var s = Plugin.Settings;
        switch (key)
        {
            case "On": if (value is bool on) Set(on); break;
            case "Fill":
                if (!(value is bool fill)) break;
                s.SecondScreenMode = fill ? "full" : "window"; Plugin.SaveSettings();
                if (!sharedFull) win?.SetFull(fill); nextLead = 0;
                break;
            case "Monitor":
                {
                    if (!(value is string d)) break;
                    s.SecondScreenDevice = d; s.SecondScreenMonitor = 0; s.SecondScreenLast = ""; Plugin.SaveSettings();
                    if (IsOpen) { Close(); Open(); } // opens on the monitor picked
                    nextLead = 0;
                    break;
                }
            case "Side":
                if (!(value is string side)) break;
                s.SecondScreenSide = MapSettings.SideOk(side); Plugin.SaveSettings(); nextLead = 0;
                break;
        }
    }

    /// <summary>Its button on the shared row: hides or shows the window, the setting stays on.</summary>
    private static void ShowFromHub(bool on)
    {
        hubHidden = !on;
        if (on) { closedHere = false; if (Available) Open(); } else Close();
    }

    private static void PlaceFromHub(string device, int x, int y, int w, int h)
    {
        hubPlace = new Rectangle(x, y, w, h);
        win?.PlaceAt(hubPlace);
    }

    private static double nextLead;

    /// <summary>Every frame: clicks on the shared row; every half second, as the leader, lays the shared screen out.</summary>
    private static void HubUpdate(double now)
    {
        Hub.Tick();
        if (IsOpen) while (win != null && win.BarClicks.TryDequeue(out var p)) Hub.Click(p.X, p.Y, hubBar);
        if (now < nextLead) return;
        nextLead = now + 0.5;
        try
        {
            // keep to the last place given (one that came before the window's handle existed is applied now)
            if (IsOpen && Hub.Placed && !hubPlace.IsEmpty) win.PlaceAt(hubPlace);
            // no monitor but the game's: inactive (the window closes, the setting stays); nothing leads
            Migrate();
            Available = SecondScreenHub.Available;
            // a normal window dragged onto the game's monitor goes back once the mouse button is up
            if (IsOpen && !win.Full && win.Display == SecondScreenHub.GameDevice && Control.MouseButtons == MouseButtons.None && PickScreen() is SecondScreenHub.Mon back)
                win.MoveToScreen(ToRect(back.Bounds));
            if (!Available && IsOpen) Close();
            if (!Available || !Plugin.Settings.SecondScreen || !Hub.Leads())
            {
                win?.SetBar(Rectangle.Empty, null);
                Hub.EndLead(); // not leading: closes a bar window this plugin had open
                return;
            }
            var s = PickScreen();
            if (s == null) { win?.SetBar(Rectangle.Empty, null); Hub.EndLead(); return; }
            var b = s.Bounds;
            var ms = Hub.Lead(s.Device, b.X, b.Y, b.W, b.H, Plugin.Settings.SecondScreenSide, barInWindow: IsOpen);
            // on a shared screen every shown window fills its place; alone it goes back to the mode it was saved in
            bool shared = Hub.Shared;
            if (IsOpen && shared && !win.Full) { win.SetFull(true); sharedFull = true; }
            else if (IsOpen && !shared && sharedFull) { sharedFull = false; if (Plugin.Settings.SecondScreenMode == "window") win.SetFull(false); }
            if (IsOpen && win.Full && Hub.BarInWindow && Hub.Placed && !hubPlace.IsEmpty)
            {
                var d = Hub.Bar; // desktop pixels: into the window's own
                hubBar = new SecondScreenHub.Box(d.X - hubPlace.X, d.Y - hubPlace.Y, d.W, d.H);
                win.SetBar(new Rectangle(hubBar.X, hubBar.Y, hubBar.W, hubBar.H), SecondScreenHub.Buttons(hubBar, ms));
            }
            else win?.SetBar(Rectangle.Empty, null);
            if (!Hub.Placed) win?.PlaceAt(Rectangle.Empty);
        }
        catch (Exception e) { Plugin.LogThrottled("shared second screen failed: " + e.Message); }
    }

    private static Screen Find(string device)
    {
        if (string.IsNullOrEmpty(device)) return null;
        foreach (var a in Screen.AllScreens) if (a.DeviceName == device) return a;
        return null;
    }

    /// <summary>The setting / key: open or close it (saved, so it comes back with the next world).</summary>
    public static void Set(bool on)
    {
        Plugin.Settings.SecondScreen = on;
        Plugin.SaveSettings();
        hubHidden = false;
        if (on) { closedHere = false; if (Available) Open(); }
        else Close();
    }

    public static void Toggle()
    {
        Set(Available ? !IsOpen : !Plugin.Settings.SecondScreen); // one monitor: the key switches the setting
        if (Inactive) { SidePreview.Notify("Second screen: on. " + NeedsMonitor); return; }
        SidePreview.Notify(IsOpen ? "Second screen: on" + (win.Full ? "" : " (one monitor: windowed)") : Plugin.Settings.SecondScreen ? "Second screen: can't open a window" : "Second screen: off");
    }

    /// <summary>The saved monitor number (before DeviceNames were saved) turned into its DeviceName, once.</summary>
    private static void Migrate()
    {
        var s = Plugin.Settings;
        if (s.SecondScreenMonitor < 1) return;
        try
        {
            var all = Screen.AllScreens;
            if (s.SecondScreenMonitor <= all.Length && string.IsNullOrEmpty(s.SecondScreenDevice)) s.SecondScreenDevice = all[s.SecondScreenMonitor - 1].DeviceName;
            s.SecondScreenMonitor = 0;
            Plugin.SaveSettings();
        }
        catch { }
    }

    private static Rectangle ToRect(SecondScreenHub.Box b) => new Rectangle(b.X, b.Y, b.W, b.H);

    private static void Open()
    {
        if (IsOpen || opening) return;
        opening = true;
        try
        {
            // the monitor it was last on (moved there, or opened there), if it's still connected; else the one picked
            // in the settings; else the first that isn't the main one
            Migrate();
            var s = PickScreen();
            if (s == null) return; // no monitor but the game's
            // as it was last: filling the monitor or a normal window (the first time: a window on the main monitor, filling any other)
            string mode = Plugin.Settings.SecondScreenMode;
            win = MapWindow.Start(ToRect(s.Bounds), mode != "window", Plugin.Settings.SecondScreenWindow);
            seen = s.Device;
            if (win == null) { Plugin.Log("second screen: the window didn't start"); return; }
            lastFrame = 0; surface.Reset(); sharedFull = false;
            Hub.Replaced(); nextLead = 0;
            measurer ??= GdiCanvas.Measurer();
            measure ??= measurer.TextWidth;
        }
        catch (Exception e) { Plugin.Log("second screen failed to open: " + e); win = null; }
        finally { opening = false; }
    }

    /// <summary>The monitor for the window and the shared layout: the one picked in the settings, else the last it was on,
    /// else the first that may be used; never the game's. Null when there is none.</summary>
    private static SecondScreenHub.Mon PickScreen() => SecondScreenHub.Pick(Plugin.Settings.SecondScreenDevice, Plugin.Settings.SecondScreenLast);

    private static void Close()
    {
        surface.Answer(false);
        win?.CloseSoon();
        win = null;
        try { AppDomain.CurrentDomain.SetData(MapNote, null); } catch { }
    }

    // Sharing the monitor with Damage Control's second screen. The two plugins don't know each other's code: each
    // leaves a short note in the process. This one says which monitor its window is on and whether it fills it
    // ("device|1 or 0|ticks"); Damage Control says which monitor and how wide a strip it wants
    // ("device|side|pixels|ticks"). While this window fills that monitor it leaves the strip free.
    private const string MapNote = "Protogen.SecondScreen.Map", SideNote = "Protogen.SecondScreen.Side";
    private static double nextShare;

    private static void Share(double now)
    {
        if (now < nextShare) return;
        nextShare = now + 0.5;
        try
        {
            string d = win.Display ?? "";
            long ticks = DateTime.UtcNow.Ticks;
            AppDomain.CurrentDomain.SetData(MapNote, d + "|" + (win.Full ? "1" : "0") + "|" + ticks);
            string side = ""; int px = 0;
            var p = (AppDomain.CurrentDomain.GetData(SideNote) as string)?.Split('|');
            // (a note older than a few seconds: that window has gone)
            if (p != null && p.Length >= 4 && p[0] == d && int.TryParse(p[2], out int want) && long.TryParse(p[3], out long t)
                && Math.Abs(ticks - t) < TimeSpan.TicksPerSecond * 4) { side = p[1]; px = want; }
            if (Hub.Shared || Hub.Placed) { side = ""; px = 0; } // the shared screen lays it out instead
            win.Reserve(side, px);
        }
        catch { }
    }

    /// <summary>The world is closing: the window goes, the setting stays (it opens again with the next world).</summary>
    public static void Reset() { Close(); closedHere = false; hubHidden = false; sharedFull = false; try { Hub.EndEdit(); Hub.EndLead(); } catch { } }

    /// <summary>
    /// A yes/no question from a click on the second screen (engage with the drives off, low water,
    /// take control...): asked there, over the map, instead of in the game window. False when the click came from elsewhere.
    /// </summary>
    public static bool Ask(string caption, string text, string yes, string no, Action<bool> done)
    {
        var s = MapSurface.Current;
        if (s == null) return false;
        s.Ask(caption, text, yes, no, done);
        return true;
    }

    /// <summary>The plugin's HUD notices shown on the second screen too.</summary>
    public static void Echo(string text, bool ok)
    {
        if (IsOpen) surface.Echo(text, ok);
    }

    /// <summary>Every frame, from Plugin.Update (also while paused: it then says so).</summary>
    public static void Update(double now)
    {
        if (!PlayGuard.Blocked && Binds.SecondScreen.Pressed()) Toggle();
        // a click or touch on the window counts as being here: AFK ends, and the click is acted on (next frame at the latest)
        if (win != null && win.TakePoke() && PlayGuard.ViewOnly) { PlayGuard.NoteInput(now); PlayGuard.Update(now); }
        HubUpdate(now);
        if (win == null)
        {
            if (Plugin.Settings.SecondScreen && Available && !closedHere && !hubHidden && WorldGate.Active) { Open(); if (win == null) closedHere = true; }
            return;
        }
        if (win.Gone)
        {
            // closed with its own close button (or Alt+F4): hidden, its button on the row brings it back; with one monitor
            // there is no row, so there the setting goes off
            win = null; closedHere = true;
            try { AppDomain.CurrentDomain.SetData(MapNote, null); } catch { }
            hubHidden = true;
            return;
        }
        if (now - lastFrame < FrameTime) return;
        Remember();
        if (!sharedFull) RememberWindow();
        Share(now);
        if (PlayGuard.ViewOnly && !win.Inputs.IsEmpty)
        {
            PlayGuard.NoteInput(now); // a touch here is input too: back from AFK, and the queue is read next frame
            return;
        }
        var list = win.TakeFree();
        if (list == null) return; // the window is still drawing the last one
        double dt = lastFrame == 0 ? 0 : Math.Min(0.2, now - lastFrame);
        lastFrame = now;
        int w = win.ClientW, h = win.ClientH, top = Math.Min(h - 1, win.BarBottom);
        list.Clear(w, h); list.Measure = measure;
        try
        {
            if (PlayGuard.Blocked && !PlayGuard.ViewOnly || SidePreview.OutOfCockpit)
            {
                surface.Drop(win.Inputs);
                if (SidePreview.OutOfCockpit) surface.Answer(false); // out of the seat: nothing it asked about can go ahead
                Message(list, w, h, SidePreview.OutOfCockpit ? "Sit in a cockpit, seat or remote control to see the map." : SidePreview.Paused);
            }
            else
            {
                surface.Frame(list, new Box(0, top, w, h - top), now, dt, !PlayGuard.ViewOnly, win.Inputs);
            }
        }
        catch (Exception e) { Plugin.LogThrottled("second screen draw failed: " + e); }
        win.Publish(list);
    }

    /// <summary>When the window is moved to another monitor, that one is kept in the settings: it opens there next time.</summary>
    private static void Remember()
    {
        string d = win.Display;
        if (string.IsNullOrEmpty(d) || d == seen) return;
        seen = d; // only a move counts: a screen picked in the settings isn't overruled by where the window stands now
        if (d == Plugin.Settings.SecondScreenLast) return;
        Plugin.Settings.SecondScreenLast = d;
        Plugin.SaveSettings();
    }
    private static string seen = "";

    /// <summary>Filling a monitor or a normal window, and where the normal window stands: kept too.</summary>
    private static void RememberWindow()
    {
        var s = Plugin.Settings;
        string mode = win.Full ? "full" : "window", at = win.Windowed;
        if (mode == s.SecondScreenMode && (at.Length == 0 || at == s.SecondScreenWindow)) return;
        s.SecondScreenMode = mode; if (at.Length > 0) s.SecondScreenWindow = at;
        Plugin.SaveSettings();
    }

    private static void Message(DrawList c, int w, int h, string text)
    {
        float t = Math.Max(16f, h / 40f);
        c.Rect(0, 0, w, h, MapColor.Rgb(0x05080C));
        c.Text(text, w / 2f, h / 2f - t / 2, t, MapColor.Rgb(0xB8C6D0), TextAnchor.Center);
    }
}
#endif
