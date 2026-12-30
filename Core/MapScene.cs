using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>
/// Draws the 3D system map into a box on an IMapCanvas: stars, an ecliptic grid, orbits, the Belt, Nexus sector
/// spheres, worlds at true size, trade stations, GPS markers, the ship with its velocity, and the Flip and Burn route
/// plan (burn / coast / brake legs, flip point, T+ marks, sector borders, close passes). Compact = the side preview
/// window; otherwise the full-screen map with its larger route panel.
/// </summary>
public sealed partial class MapScene
{
    // palette: from the current theme (MapTheme.Current)
    private static MapTheme T => MapTheme.Current;
    private static bool Proto => T.Style == ThemeStyle.Protogen;
    /// <summary>The chart look (hex texture, Sol crosshair, hexagon stations, triangle contacts, boxed labels, chamfered frame): OPA and UNN.</summary>
    private static bool Chart => T.Style == ThemeStyle.Contact || T.Style == ThemeStyle.Naval;
    /// <summary>The nav HUD's lock reticle, destination crosshair, ruler ticks and red Belt arcs: Protogen and UNN.</summary>
    private static bool Lock => T.Style == ThemeStyle.Protogen || T.Style == ThemeStyle.Naval;
    private static bool Naval => T.Style == ThemeStyle.Naval;
    /// <summary>The honeycomb grid: the green OPA chart only (UNN keeps a large square grid).</summary>
    private static bool Hex => T.Style == ThemeStyle.Contact;
    private static MapColor Bg => T.Bg;
    private static MapColor GridCol => T.Grid;
    private static MapColor OrbitCol => T.Orbit;
    private static MapColor TextCol => T.Text;
    private static MapColor DimText => T.Dim;
    private static MapColor PanelBg => T.PanelBg;
    private static MapColor Accent => T.Accent;
    private static MapColor ShipCol => T.Ship;
    public static MapColor ShipColor => T.Ship;
    private static MapColor StationCol => T.Station;
    public static MapColor BurnCol => T.Burn;
    public static MapColor CoastCol => T.Coast;
    public static MapColor BrakeCol => T.Brake;
    private static MapColor BorderCol => T.Border;
    private static MapColor WarnCol => T.Warn;
    public static MapColor DetourCol => T.Detour;
    public static MapColor WaypointCol => T.Waypoint;

    public OrbitCamera Cam = new OrbitCamera();
    public MapSnapshot Snap = new MapSnapshot();
    /// <summary>A route another plugin handed over to be drawn (null = none): the map plans nothing itself.</summary>
    public ShownRoute Shown;
    /// <summary>A waypoint being placed or raised / lowered in the full map (null = none), drawn with a line from GhostBase.</summary>
    public V3? Ghost;
    public V3 GhostBase;
    /// <summary>Guide lines through GhostBase while one of your points is dragged: 0 none, 1 no line picked yet (up /
    /// down, X and Z all shown), 2 up / down picked, 3 X, 4 Z (the picked one bright, the others faint).</summary>
    public int GhostGuide;
    /// <summary>The Route Planner is loaded: the route's points say how to change them.</summary>
    public bool Editable;
    /// <summary>Pick kinds of a shown route's points.</summary>
    public const string WaypointKind = "Your waypoint", DetourKind = "Detour", FlipKind = "Flip point", BendKind = "Bend", RoutePointKind = "Route point";
    /// <summary>Where you are going, for the marker: the shown route's end, else Flip and Burn's destination.</summary>
    private V3? Dest => Shown != null && Shown.Line.Count > 0 ? Shown.Line[Shown.Line.Count - 1] : Snap.FnbTargetName != null ? Snap.FnbTarget : (V3?)null;
    private string DestName => Shown != null && Shown.Line.Count > 0 && Shown.Title.Length > 0 ? Shown.Title : Snap.FnbTargetName;
    public MapOptions Opt = new MapOptions();
    public bool Compact;
    /// <summary>Picture-in-picture (with Compact): a short route summary only, no legend or key help.</summary>
    public bool Mini;
    /// <summary>
    /// How solid the map's own backing is, 0..1 (a Virtual Displays screen's background setting): 1 draws as usual, 0
    /// leaves out the backdrop and the dark bars so the game shows through; between, the backdrop at that strength and
    /// the bars at 0.25 + 0.75 × it.
    /// </summary>
    public float Backing = 1f;
    private MapColor Back => Bg.WithAlpha(Math.Max(0f, Math.Min(1f, Backing)));
    private MapColor PanelBack => Backing <= 0f ? PanelBg.WithAlpha(0f) : PanelBg.WithAlpha(0.25f + 0.75f * Math.Min(1f, Backing));
    /// <summary>The title bar's text in place of the usual one (null: the usual).</summary>
    public string TitleText;
    /// <summary>Mouse position (screen px) for hover highlight and tooltip; NaN = none.</summary>
    public float MouseX = float.NaN, MouseY = float.NaN;
    /// <summary>How near (in UI units) the mouse must be to pick a marker: wider for a finger on a touchscreen.</summary>
    public float HoverReach = 10;
    /// <summary>
    /// Key help for the bottom bar, set by the plugin: one group per line ('\n'), each "LABEL|item · item · ...". Groups
    /// are drawn as their own rows under the legend, wrapped at the " · " between items to fit the width.
    /// </summary>
    public string Help = "";
    /// <summary>The separator between help items.</summary>
    public const string Sep = "  ·  ";

    public readonly List<Pick> Picks = new List<Pick>();
    public Pick? Hovered;
    /// <summary>The bottom of the title bar (screen px), set by Draw: room for the plugin's own buttons below it.</summary>
    public float TitleBottom;

    private IMapCanvas c;
    private Box view;
    private Box full;        // the whole window: the map (view) plus, in the side window, the info strip below it
    private float u;         // UI scale: 1 at a 720 px tall map
    public float Unit => u;
    /// <summary>The map's part of the box last drawn: in the side window the info strip below it is left out.</summary>
    public Box MapArea => view;
    private double planeY;   // the grid's height: the ecliptic, or the target's height when far from it
    private readonly List<Box> taken = new List<Box>();
    private readonly List<LabelReq> labels = new List<LabelReq>();

    private struct LabelReq
    {
        public string Text, Key; public float X, Y, R, Px; public MapColor Col; public int Prio, Order; public bool Boxed, Leader;
    }
    /// <summary>The spot (0 right, 1 left, 2 above, 3 below) each keyed label took last frame: tried first, so it doesn't hop.</summary>
    private readonly Dictionary<string, int> lastSpot = new Dictionary<string, int>();
    private readonly System.Text.StringBuilder widthText = new System.Text.StringBuilder();

    public void Draw(IMapCanvas canvas, Box box)
    {
        c = canvas; view = full = box;
        // the side window: the route info and key bar hang below the map instead of covering its bottom.
        // The window is the map plus last frame's strip (SideLayout.Box adds it), so the scale comes from the map's part
        bool strip = Compact && !Mini;
        SetScale(box.W, strip ? Math.Max(box.H * 0.45f, box.H - Strip) : box.H);
        Strip = strip ? StripHeight(box.W) : 0;
        // once more with this frame's strip: when the key bar's text has just changed, last frame's strip is not this one's
        if (strip) { SetScale(box.W, Math.Max(box.H * 0.45f, box.H - Strip)); Strip = StripHeight(box.W); }
        view = new Box(box.X, box.Y, box.W, Math.Max(box.H * 0.45f, box.H - Strip));
        Cam.Setup(view.X, view.Y, view.W, view.H);
        planeY = Math.Abs(Cam.Target.Y) < Cam.Distance * 0.8 ? 0 : Cam.Target.Y;
        Picks.Clear(); taken.Clear(); labels.Clear(); Hovered = null;

        // in a cut-corner bezel the map's lines start under the title bar and keep inside the bezel's inner line (the
        // title bar covers that strip anyway), so little of them reaches the cut corners
        float top = Framed ? 12 * u * 1.35f * 1.5f : 0, side = Framed ? 4 * u : 0;
        Fill(view, Back); // the whole bezel, out to its line
        c.PushClip(view.X + side, view.Y + top, view.W - 2 * side, view.H - top);
        Stars();
        if (Opt.Grid) { if (Hex) HexGrid(); else Grid(); }
        if (Lock) ProtoCross();
        if (Chart) ChartBack();
        if (Opt.Orbits) Orbits();
        if (Opt.Sectors) SectorSpheres();
        if (Opt.Sectors) Zones();
        Worlds();
        AsteroidFields();
        if (Opt.Stations) Stations();
        if (Opt.Stations) Pois();
        if (Opt.Stations) OwnPois();
        if (Opt.Gps) GpsMarkers();
        ShownRouteLines();
        Destination();
        GhostMarker();
        if (Opt.Trail) Course();
        Ship();
        BeltPick();
        FindHover();
        PlaceLabels();
        // the title bar and the info strip: drawn on their own, so the map's clip (under the title bar) doesn't hide them
        c.PopClip();
        float inset = Framed ? 4 * u : 0; // their text stays inside the bezel's inner line
        c.PushClip(full.X + inset, full.Y, full.W - 2 * inset, full.H);
        if (full.H > view.H) Fill(new Box(full.X, view.Bottom, full.W, full.Bottom - view.Bottom), Back);
        Panels();
        c.PopClip();
        if (Compact) Frame();
    }

    // ------------------------------------------------------------------ helpers

    private bool P(V3 w, out float x, out float y) => Cam.Project(w, out x, out y, out _);

    private bool OnView(float x, float y, float m = 0) => x >= view.X - m && x <= view.Right + m && y >= view.Y - m && y <= view.Bottom + m;

    /// <summary>A world-space segment, clipped to the near plane.</summary>
    private void Seg(V3 a, V3 b, float w, MapColor col)
    {
        double near = Cam.Near * 1.01, da = Cam.Depth(a), db = Cam.Depth(b);
        if (da < near && db < near) return;
        if (da < near) a = V3.Lerp(a, b, (near - da) / (db - da));
        else if (db < near) b = V3.Lerp(b, a, (near - db) / (da - db));
        if (!P(a, out var ax, out var ay) || !P(b, out var bx, out var by)) return;
        if (Math.Max(ax, bx) < view.X || Math.Min(ax, bx) > view.Right || Math.Max(ay, by) < view.Y || Math.Min(ay, by) > view.Bottom) return;
        ScreenLine(ax, ay, bx, by, w, col);
    }

    /// <summary>A screen line, trimmed to a sane length (far-off endpoints would overflow the sprite maths).</summary>
    private void ScreenLine(float ax, float ay, float bx, float by, float w, MapColor col)
    {
        float lim = 4 * Math.Max(view.W, view.H);
        if (Math.Abs(ax - bx) > lim || Math.Abs(ay - by) > lim)
        {
            // pull both ends toward the view centre along the line
            float mx = view.X + view.W / 2, my = view.Y + view.H / 2;
            Clamp(ref ax, ref ay, bx, by, mx, my, lim);
            Clamp(ref bx, ref by, ax, ay, mx, my, lim);
        }
        c.Line(ax, ay, bx, by, w, col);
    }

    private static void Clamp(ref float x, ref float y, float ox, float oy, float mx, float my, float lim)
    {
        float dx = x - mx, dy = y - my;
        if (Math.Abs(dx) <= lim && Math.Abs(dy) <= lim) return;
        float t = 1;
        float ex = x - ox, ey = y - oy;
        // walk from (x,y) toward (ox,oy) until inside the limit box
        for (int i = 0; i < 40 && (Math.Abs(x - mx) > lim || Math.Abs(y - my) > lim); i++) { t *= 0.5f; x = ox + ex * t; y = oy + ey * t; }
    }

    private void Dashed(float ax, float ay, float bx, float by, float w, MapColor col, float dash, float gap)
    {
        float dx = bx - ax, dy = by - ay, len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        if (len > 6000) { ScreenLine(ax, ay, bx, by, w, col.WithAlpha(0.5f)); return; }
        float ux = dx / len, uy = dy / len;
        for (float s = 0; s < len; s += dash + gap)
        {
            float e = Math.Min(len, s + dash);
            c.Line(ax + ux * s, ay + uy * s, ax + ux * e, ay + uy * e, w, col);
        }
    }

    /// <summary>A horizontal circle (orbit, ring) in world space.</summary>
    private void Ring3(V3 centre, double r, int n, float w, MapColor col)
    {
        V3 last = default;
        for (int i = 0; i <= n; i++)
        {
            double a = i * 2 * Math.PI / n;
            var p = centre + new V3(r * Math.Cos(a), 0, r * Math.Sin(a));
            if (i > 0) Seg(last, p, w, col);
            last = p;
        }
    }

    /// <summary>Ultra drawing quality: curves get this many times their usual segments (1, or 2).</summary>
    public static int Detail = 1;

    private void ScreenCircle(float x, float y, float r, float w, MapColor col, int n = 48)
    {
        n *= Detail;
        float lx = 0, ly = 0;
        for (int i = 0; i <= n; i++)
        {
            double a = i * 2 * Math.PI / n;
            float qx = x + r * (float)Math.Cos(a), qy = y + r * (float)Math.Sin(a);
            if (i > 0 && (OnView(lx, ly, 2) || OnView(qx, qy, 2))) c.Line(lx, ly, qx, qy, w, col);
            lx = qx; ly = qy;
        }
    }

    private void Diamond(float x, float y, float s, MapColor col) => c.Rect(x - s / 2, y - s / 2, s, s, col, (float)(Math.PI / 4));

    /// <summary>Dashed line from a point down (or up) to the grid plane, with a dot where it lands: shows height.</summary>
    private void Stalk(V3 w, MapColor col)
    {
        if (!Opt.Grid) return;
        var foot = new V3(w.X, planeY, w.Z);
        if (!P(w, out var ax, out var ay) || !P(foot, out var bx, out var by)) return;
        if (Math.Abs(ay - by) < 3 * u) return;
        Dashed(ax, ay, bx, by, Math.Max(1, 0.8f * u), col, 3 * u, 3 * u);
        c.Disc(bx, by, 1.6f * u, col);
    }

    /// <summary>The waypoint being dragged: a ring where it'll go, a line up / down from where it started, its height change.</summary>
    private void GhostMarker()
    {
        if (!Ghost.HasValue) return;
        var g = Ghost.Value; var col = WaypointCol;
        if (GhostGuide != 0)
        {
            // the three lines the drag can follow, each a tenth of the view's distance either way, named at its end
            double len = Math.Max(1, V3.Distance(Cam.Eye, GhostBase)) * 0.18;
            GuideLine(new V3(0, len, 0), "UP", GhostGuide == 2, GhostGuide == 1, col);
            GuideLine(new V3(len, 0, 0), "X", GhostGuide == 3, GhostGuide == 1, col);
            GuideLine(new V3(0, 0, len), "Z", GhostGuide == 4, GhostGuide == 1, col);
            if (GhostGuide == 1)
            {
                if (P(GhostBase, out var px, out var py)) { ScreenCircle(px, py, 9 * u, 2 * u, col, 24); Label("drag along a line (Space: up / level)", px, py, 11 * u, col, 0, 11 * u, true); }
                return;
            }
        }
        Seg(GhostBase, g, Math.Max(1, 1.4f * u), col.WithAlpha(0.85f));
        if (P(GhostBase, out var bx, out var by)) c.Disc(bx, by, 2.2f * u, col.WithAlpha(0.7f));
        Stalk(g, col.WithAlpha(0.5f));
        if (!P(g, out var x, out var y)) return;
        ScreenCircle(x, y, 9 * u, 2 * u, col, 24);
        c.Disc(x, y, 3 * u, col);
        double h = g.Y - GhostBase.Y;
        double across = Math.Sqrt((g.X - GhostBase.X) * (g.X - GhostBase.X) + (g.Z - GhostBase.Z) * (g.Z - GhostBase.Z));
        string axis = GhostGuide == 3 ? " along X" : GhostGuide == 4 ? " along Z" : " across";
        string text = across > Math.Abs(h) ? Fmt.Dist(across) + axis : Math.Abs(h) < 1 ? "level" : Fmt.Dist(Math.Abs(h)) + (h > 0 ? " up" : " down");
        Label(text, x, y, 11 * u, col, 0, 11 * u, true);
    }

    private void Label(string text, float x, float y, float r, MapColor col, int prio, float px = 0, bool boxed = false, string key = null, bool leader = false) =>
        labels.Add(new LabelReq { Text = text, Key = key, X = x, Y = y, R = r, Col = col, Prio = prio, Order = labels.Count, Px = px > 0 ? px : 11 * u, Boxed = boxed, Leader = leader });

    /// <summary>The text's width with every digit as 0, so a label with a changing number (speed, distance) keeps its size
    /// and doesn't shift about as the digits change.</summary>
    private float StableWidth(string text, float px)
    {
        widthText.Clear();
        foreach (char ch in text) widthText.Append(ch >= '0' && ch <= '9' ? '0' : ch);
        return Math.Max(c.TextWidth(text, px), c.TextWidth(widthText.ToString(), px));
    }

    private void AddPick(string name, string kind, string detail, V3 pos, float x, float y, float r) =>
        Picks.Add(new Pick { Name = name, Kind = kind, Detail = detail, Pos = pos, X = x, Y = y, R = r });

    // ------------------------------------------------------------------ layers

    private void Stars()
    {
        var rnd = new Random(1977);
        for (int i = 0; i < 260; i++)
        {
            double z = rnd.NextDouble() * 2 - 1, a = rnd.NextDouble() * Math.PI * 2, s = Math.Sqrt(1 - z * z);
            var dir = new V3(s * Math.Cos(a), z, s * Math.Sin(a));
            float bright = (float)(0.25 + 0.6 * rnd.NextDouble());
            if (dir.Dot(Cam.Forward) < 0.2) continue;
            if (!P(Cam.Eye + dir * (Cam.Distance * 1e4), out var x, out var y) || !OnView(x, y)) continue;
            c.Disc(x, y, (0.6f + bright) * u * 0.8f, MapColor.White.WithAlpha(bright * 0.7f * T.Stars));
        }
    }

    /// <summary>One of the drag guide's lines through GhostBase, d each way: bright when picked, plain while none is, faint otherwise.</summary>
    private void GuideLine(V3 d, string name, bool picked, bool open, MapColor col)
    {
        var lc = col.WithAlpha(picked ? 0.9f : open ? 0.55f : 0.16f);
        Seg(GhostBase - d, GhostBase + d, Math.Max(1, (picked ? 1.8f : 1.1f) * u), lc);
        if ((picked || open) && P(GhostBase + d, out var x, out var y) && OnView(x, y, 4)) c.Text(name, x + 4 * u, y - 5 * u, 9 * u, lc);
    }

    private static double Nice(double v)
    {
        double e = Math.Pow(10, Math.Floor(Math.Log10(v))), f = v / e;
        return (f < 1.5 ? 1 : f < 3.5 ? 2 : f < 7.5 ? 5 : 10) * e;
    }

    private double gridStep;
    /// <summary>The bottom bar's top last frame (the chart's 180 bearing sits above it).</summary>
    private float barTop;

    private void Grid()
    {
        gridStep = GridStepFor(Cam.Distance);
        if (Naval) { LargeGrid(); return; }
        const int n = 10;
        double cx = Math.Round(Cam.Target.X / gridStep) * gridStep, cz = Math.Round(Cam.Target.Z / gridStep) * gridStep;
        float w = Math.Max(1f, 0.7f * u);
        for (int i = -n; i <= n; i++)
        {
            bool major = Math.Abs(Math.Round((cx / gridStep + i)) % 5) < 0.5;
            float fade = 1 - Math.Abs(i) / (float)(n + 1);
            var colX = GridCol.WithAlpha((major ? 0.42f : 0.2f) * fade);
            Seg(new V3(cx + i * gridStep, planeY, cz - n * gridStep), new V3(cx + i * gridStep, planeY, cz + n * gridStep), w, colX);
            bool majorZ = Math.Abs(Math.Round((cz / gridStep + i)) % 5) < 0.5;
            var colZ = GridCol.WithAlpha((majorZ ? 0.42f : 0.2f) * fade);
            Seg(new V3(cx - n * gridStep, planeY, cz + i * gridStep), new V3(cx + n * gridStep, planeY, cz + i * gridStep), w, colZ);
        }
    }

    /// <summary>
    /// UNN plotting chart: a large square grid, each square two grid steps across, drawn as bright chart lines with a
    /// faint line halfway between them, fading toward its edges.
    /// </summary>
    private void LargeGrid()
    {
        gridStep = Nice(gridStep * 2);
        const int n = 8;
        double cx = Math.Round(Cam.Target.X / gridStep) * gridStep, cz = Math.Round(Cam.Target.Z / gridStep) * gridStep, ext = (n + 0.5) * gridStep;
        float w = Math.Max(1f, 1.1f * u), wf = Math.Max(1f, 0.7f * u);
        for (int i = -n; i <= n; i++)
        {
            float fade = 1 - Math.Abs(i) / (float)(n + 1.5f);
            var col = MapColor.Lerp(GridCol, OrbitCol, 0.45f).WithAlpha(0.6f * fade);
            Seg(new V3(cx + i * gridStep, planeY, cz - ext), new V3(cx + i * gridStep, planeY, cz + ext), w, col);
            Seg(new V3(cx - ext, planeY, cz + i * gridStep), new V3(cx + ext, planeY, cz + i * gridStep), w, col);
            if (i == n) continue;
            var half = GridCol.WithAlpha(0.22f * fade);
            double h = (i + 0.5) * gridStep;
            Seg(new V3(cx + h, planeY, cz - ext), new V3(cx + h, planeY, cz + ext), wf, half);
            Seg(new V3(cx - ext, planeY, cz + h), new V3(cx + ext, planeY, cz + h), wf, half);
        }
    }

    /// <summary>The contact chart's hex size across the flat sides: half a grid step.</summary>
    private double HexWidth => gridStep / 2;

    /// <summary>
    /// Contact chart: the grid as a honeycomb on the grid plane (the theme mockup's hex pattern), each hex half a grid step
    /// across its flat sides, centred on the camera's target and fading toward its edges like the square grid.
    /// </summary>
    private void HexGrid()
    {
        gridStep = GridStepFor(Cam.Distance);
        const int n = 14;
        double wd = HexWidth, r = wd / Math.Sqrt(3), dz = r * 1.5;
        int row0 = (int)Math.Round(Cam.Target.Z / dz), col0 = (int)Math.Round(Cam.Target.X / wd);
        float w = Math.Max(1f, 0.9f * u);
        // pointy hexes: corners at 30 + 60k degrees; each hex draws three edges in a row, its neighbours the other three
        var cs = new V3[7];
        for (int k = 0; k < 7; k++) { double a = (30 + 60 * k) * Math.PI / 180; cs[k] = new V3(r * Math.Cos(a), 0, r * Math.Sin(a)); }
        for (int j = -n; j <= n; j++)
        {
            int row = row0 + j;
            double cz = row * dz, off = (row & 1) != 0 ? wd / 2 : 0;
            for (int i = -n; i <= n; i++)
            {
                var centre = new V3((col0 + i) * wd + off, planeY, cz);
                float d = Math.Max(Math.Abs(i), Math.Abs(j)) / (float)(n + 1), fade = 1 - d * d;
                var col = OrbitCol.WithAlpha(0.34f * fade);
                for (int k = 0; k < 3; k++) Seg(centre + cs[k], centre + cs[k + 1], w, col);
            }
        }
    }

    private void Orbits()
    {
        float w = Math.Max(1f, 0.8f * u);
        int oi = 0;
        foreach (var r in SystemData.OrbitRadii())
        {
            if (T.Style == ThemeStyle.Belter) DashedRing3(V3.Zero, r, 240, w, OrbitCol.WithAlpha(0.45f), 5, 2);
            else if (Chart && oi % 2 == 0) DashedRing3(V3.Zero, r, 240, w, OrbitCol.WithAlpha(0.5f), 4, 3);
            else if (Chart) Ring3(V3.Zero, r, 160, Math.Max(1f, 1.1f * u), OrbitCol.WithAlpha(0.6f));
            else Ring3(V3.Zero, r, 160, w, OrbitCol.WithAlpha(T.Hud ? 0.5f : T.Style == ThemeStyle.Naval || Proto ? 0.42f : 0.32f));
            if (T.Hud) HudRing(r, oi);
            else if (T.Style == ThemeStyle.Naval) NavalRing(r);
            else if (T.Style == ThemeStyle.Belter) BelterRing(r, oi);
            oi++;
        }
        if (T.Style == ThemeStyle.Naval) BearingSpokes();
        LocalOrbits();
        var belt = SystemData.Sectors[SystemData.Sectors.Length - 2];
        var bc = T.SectorColor(belt.Color);
        BeltTorus3D(bc);
        if (Lock) BeltArcs(belt.Radius);
        if (Opt.Labels && Cam.Distance > 4e6 && P(new V3(belt.Radius, 0, 0).Flat + V3.Zero, out var x, out var y) && OnView(x, y))
            Label("DX6 THE BELT", x, y, 2, bc.WithAlpha(0.8f), 9, 10 * u);
    }

    private void SectorSpheres()
    {
        foreach (var s in SystemData.Sectors)
        {
            if (s.Shape != SystemData.SectorShape.Sphere) continue;
            double depth = Cam.Depth(s.Center);
            if (depth < Cam.Near) continue;
            if (!P(s.Center, out var x, out var y)) continue;
            float r = (float)(s.Radius * Cam.PixelsPerMetre(depth));
            if (r < 6 || r > 6 * Math.Max(view.W, view.H)) continue;
            if (x + r < view.X || x - r > view.Right || y + r < view.Y || y - r > view.Bottom) continue;
            var col = T.SectorColor(s.Color);
            if (r < 3000) c.Disc(x, y, r, col.WithAlpha(0.045f));
            ScreenCircle(x, y, r, Math.Max(1f, 1f * u), col.WithAlpha(0.5f), r > 400 ? 96 : 48);
            Ring3(s.Center, s.Radius, 64, Math.Max(1f, 0.7f * u), col.WithAlpha(0.16f));
            bool nation = false; // a sector holding a high-security zone: everything else in it is low security
            foreach (var z in Snap.Zones) if (z.Secure || z.Hostile) if (V3.Distance(z.Pos, s.Center) < s.Radius) { nation = true; break; }
            if (Opt.Labels && r > 26 * u) Label(s.Dx + " " + s.Name.ToUpperInvariant() + (nation ? " \u00b7 LOW SECURITY" : ""), x, y - r, 2, col.WithAlpha(0.85f), 8, 10 * u);
        }
    }

    /// <summary>
    /// The server's territory zones: the outer sphere as a ring, the inner as a fainter one. A secure region's zone
    /// (high security) in the warning colour, others in a sand colour; the one you are in is drawn brighter.
    /// </summary>
    private void Zones()
    {
        foreach (var z in Snap.Zones)
        {
            double depth = Cam.Depth(z.Pos);
            if (depth < Cam.Near || !P(z.Pos, out var x, out var y)) continue;
            double ppm = Cam.PixelsPerMetre(depth);
            float r = (float)(z.Outer * ppm), ri = (float)(z.Inner * ppm);
            if (r < 4 || r > 6 * Math.Max(view.W, view.H)) continue;
            if (x + r < view.X || x - r > view.Right || y + r < view.Y || y - r > view.Bottom) continue;
            if (z.Learned > 0) { LearnedZone(z, x, y, r); continue; }
            var col = z.Secure || z.Hostile ? WarnCol : new MapColor(200, 170, 90);
            float a = z.Here ? 1f : 0.7f;
            if (r < 3000) c.Disc(x, y, r, col.WithAlpha(0.04f * a));
            ScreenCircle(x, y, r, Math.Max(1f, 1.2f * u), col.WithAlpha(0.6f * a), r > 400 ? 96 : 48);
            if (ri > 3 && ri < r) ScreenCircle(x, y, ri, Math.Max(1f, 0.8f * u), col.WithAlpha(0.35f * a), ri > 400 ? 96 : 48);
            AddPick(z.Name, z.Hostile ? "High security (hostile to you)" : z.Secure ? "High security" : "Territory zone", "", z.Pos, x, y, Math.Min(r, 8 * u));
            if (Opt.Labels && r > 20 * u) Label(z.Name.ToUpperInvariant(), x, y + r, 2, col.WithAlpha(0.85f), 8, 10 * u);
        }
    }

    /// <summary>A secure region learnt by flying across its border: a dashed sand ring, as its size is measured, not sent.</summary>
    private void LearnedZone(MapSnapshot.Zone z, float x, float y, float r)
    {
        var col = new MapColor(200, 170, 90).WithAlpha(z.Here ? 0.9f : 0.6f);
        int n = r > 400 ? 96 : 48;
        for (int i = 0; i < n; i += 2)
        {
            double a0 = i * 2 * Math.PI / n, a1 = (i + 1) * 2 * Math.PI / n;
            ScreenLine(x + r * (float)Math.Cos(a0), y + r * (float)Math.Sin(a0), x + r * (float)Math.Cos(a1), y + r * (float)Math.Sin(a1), Math.Max(1f, 1.1f * u), col);
        }
        AddPick(z.Name, "Low security (learnt from " + z.Learned + (z.Learned == 1 ? " crossing)" : " crossings)"), "", z.Pos, x, y, Math.Min(r, 8 * u));
        if (Opt.Labels && r > 20 * u) Label(z.Name.ToUpperInvariant(), x, y + r, 2, col, 8, 10 * u);
    }

    private void Worlds()
    {
        var items = new List<(double Depth, SystemData.World W, float X, float Y, float R)>();
        foreach (var w in SystemData.Worlds)
        {
            double depth = Cam.Depth(w.Pos);
            if (depth < Cam.Near || !P(w.Pos, out var x, out var y)) continue;
            float tr = (float)(w.Radius * Cam.PixelsPerMetre(depth));
            float r = Math.Max(w.IsPlanet ? (w.Name == "Sol" ? 7 : 4.5f) * u : 2.2f * u, tr);
            if (!OnView(x, y, r + 40)) continue;
            if (!w.IsPlanet && !w.IsAsteroid)
            {
                if (!Opt.Moons) continue;
                var parent = SystemData.FindWorld(w.Parent);
                if (parent != null && P(parent.Pos, out var px, out var py))
                {
                    float pr = Math.Max(4.5f * u, (float)(parent.Radius * Cam.PixelsPerMetre(Cam.Depth(parent.Pos))));
                    float sep = (float)Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    if (sep < pr + 7 * u) continue;
                }
            }
            if (w.IsAsteroid && Cam.Distance > 3.5e7) continue;
            items.Add((depth, w, x, y, r));
        }
        items.Sort((a, b) => b.Depth.CompareTo(a.Depth)); // far first
        P(new V3(-19187, -19187, -19187), out var sx, out var sy);
        foreach (var it in items)
        {
            var w = it.W;
            if (w.IsPlanet && w.Name != "Sol") Stalk(w.Pos, w.Color.WithAlpha(0.35f));
            if (w.Name == "Sol")
            {
                if (T.Hud)
                {
                    // a hot glow and rings round it
                    c.Disc(it.X, it.Y, it.R * 7f, MapColor.Rgb(0xFF6A00).WithAlpha(0.05f));
                    c.Disc(it.X, it.Y, it.R * 4.5f, MapColor.Rgb(0xFF8A10).WithAlpha(0.09f));
                    c.Disc(it.X, it.Y, it.R * 2.6f, MapColor.Rgb(0xFFB030).WithAlpha(0.2f));
                    ScreenCircle(it.X, it.Y, it.R * 3.4f, Math.Max(1f, 1.2f * u), Accent.WithAlpha(0.7f), 64);
                    ScreenCircle(it.X, it.Y, it.R * 3.9f, Math.Max(1f, 0.8f * u), T.Fine.WithAlpha(0.35f), 64);
                }
                if (Naval)
                {
                    // the chart's thick centre ring with a fine one outside, gold plotting ticks on it
                    c.Disc(it.X, it.Y, it.R * 3.4f, OrbitCol.WithAlpha(0.06f));
                    ScreenCircle(it.X, it.Y, it.R * 2.6f, Math.Max(2f, 3.5f * u), OrbitCol.WithAlpha(0.9f), 64);
                    ScreenCircle(it.X, it.Y, it.R * 3.4f, Math.Max(1f, 1f * u), OrbitCol.WithAlpha(0.55f), 64);
                    Reticle(it.X, it.Y, it.R * 3.4f, T.Trim.WithAlpha(0.85f));
                }
                else if (Proto)
                {
                    // a magenta glow inside a cyan ring and a fine dashed one
                    c.Disc(it.X, it.Y, it.R * 4.5f, T.Trim.WithAlpha(0.06f));
                    c.Disc(it.X, it.Y, it.R * 2.6f, T.Trim.WithAlpha(0.14f));
                    ScreenCircle(it.X, it.Y, it.R * 3f, Math.Max(1f, 1.2f * u), Accent.WithAlpha(0.6f), 64);
                    DashedCircle(it.X, it.Y, it.R * 3.6f, Math.Max(1f, 0.8f * u), T.Fine.WithAlpha(0.35f), 48);
                }
                else if (Chart)
                {
                    // the contact plot's centre mark: a thick ring and a fine one outside it
                    c.Disc(it.X, it.Y, it.R * 3.4f, OrbitCol.WithAlpha(0.06f));
                    ScreenCircle(it.X, it.Y, it.R * 2.6f, Math.Max(2f, 3.5f * u), OrbitCol.WithAlpha(0.9f), 64);
                    ScreenCircle(it.X, it.Y, it.R * 3.4f, Math.Max(1f, 1f * u), OrbitCol.WithAlpha(0.55f), 64);
                }
                else if (T.Style == ThemeStyle.Belter)
                {
                    ScreenCircle(it.X, it.Y, it.R * 2.4f, Math.Max(1.5f, 2f * u), Accent.WithAlpha(0.85f), 6);
                    ScreenCircle(it.X, it.Y, it.R * 3.1f, Math.Max(1f, 0.9f * u), T.Trim.WithAlpha(0.5f), 6);
                }
                c.Disc(it.X, it.Y, it.R * 3.2f, w.Color.WithAlpha(0.08f));
                c.Disc(it.X, it.Y, it.R * 1.8f, w.Color.WithAlpha(0.18f));
                c.Disc(it.X, it.Y, it.R, w.Color);
            }
            else if (T.Hud && w.IsPlanet)
            {
                // bright, in their own colours: a shaded night side and a lit day side toward Sol
                float r = Math.Max(it.R, 6 * u);
                c.Disc(it.X, it.Y, r * 1.5f, w.Color.WithAlpha(0.12f));
                c.Disc(it.X, it.Y, r, MapColor.Lerp(w.Color, MapColor.Black, 0.45f));
                float dx = sx - it.X, dy = sy - it.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d > 1 && !float.IsNaN(d)) c.Disc(it.X + dx / d * r * 0.18f, it.Y + dy / d * r * 0.18f, r * 0.8f, w.Color);
                else c.Disc(it.X, it.Y, r * 0.9f, w.Color);
                c.Disc(it.X + dx / Math.Max(d, 1) * r * 0.4f, it.Y + dy / Math.Max(d, 1) * r * 0.4f, r * 0.25f, MapColor.Lerp(w.Color, MapColor.White, 0.5f).WithAlpha(0.7f));
            }
            else if (it.R > 4 * u)
            {
                c.Disc(it.X, it.Y, it.R, w.Color.WithAlpha(0.95f));
                c.Disc(it.X, it.Y, it.R * 0.9f, MapColor.Lerp(Bg, w.Color, 0.22f));
                // the day side: a brighter disc nudged toward Sol
                float dx = sx - it.X, dy = sy - it.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d > 1 && !float.IsNaN(d)) c.Disc(it.X + dx / d * it.R * 0.16f, it.Y + dy / d * it.R * 0.16f, it.R * 0.74f, MapColor.Lerp(Bg, w.Color, 0.5f));
            }
            else c.Disc(it.X, it.Y, it.R, w.Color);
            if ((T.Hud || Proto) && w.IsPlanet && w.Name != "Sol") ScreenCircle(it.X, it.Y, Math.Max(it.R, 6 * u) + 4.5f * u, Math.Max(1f, 1f * u), Accent.WithAlpha(0.6f), 32);
            if (Chart && w.IsPlanet && w.Name != "Sol")
            {
                // a ring and a dashed sphere of influence round each planet (UNN: gold plotting ticks on the ring)
                float rr = Math.Max(it.R, 4.5f * u);
                ScreenCircle(it.X, it.Y, rr + 5 * u, Math.Max(1f, 1f * u), OrbitCol.WithAlpha(0.8f), 32);
                DashedCircle(it.X, it.Y, rr + 15 * u, Math.Max(1f, 0.9f * u), OrbitCol.WithAlpha(0.5f), 40);
                if (Naval) Reticle(it.X, it.Y, rr + 5 * u, T.Trim.WithAlpha(0.85f));
            }
            if (T.Style == ThemeStyle.Belter && (w.IsPlanet && w.Name != "Sol" || w.IsAsteroid && it.R > 3 * u))
                ScreenCircle(it.X, it.Y, Math.Max(it.R, 4.5f * u) + 5 * u, Math.Max(1f, 1.3f * u), (w.IsPlanet ? T.Trim : Accent).WithAlpha(0.75f), 6);
            if (w.Name == "Saturn") SaturnRings(w, it.X, it.Y, it.R);
            string kind = w.IsPlanet ? (w.Name == "Sol" ? "Star" : "Planet") : w.IsAsteroid ? "Asteroid" : "Moon of " + w.Parent;
            AddPick(w.Name, kind, SystemData.SectorAt(w.Pos).Dx, w.Pos, it.X, it.Y, it.R);
            if (Opt.Labels) Label(w.Name, it.X, it.Y, it.R, w.IsPlanet ? MapColor.Lerp(w.Color, TextCol, 0.4f) : DimText, w.IsPlanet ? 5 : 11, (w.IsPlanet ? 12 : 10) * u);
        }
    }

    private void Stations()
    {
        foreach (var s in SystemData.Stations)
        {
            bool dest = Dest is V3 dp && V3.Distance(dp, s.Pos) < 50e3;
            if (!dest && Cam.Distance > 6e7) continue;
            if (!P(s.Pos, out var x, out var y) || !OnView(x, y, 10)) continue;
            var col = dest ? BrakeCol : StationCol;
            if (s.Above > 0) { GroundFacility(s, x, y, col, dest); continue; }
            if (Chart) { c.Disc(x, y, 6 * u, Bg); Hexagon(x, y, 7 * u, Math.Max(1f, 1.5f * u), col); }
            else
            {
                Diamond(x, y, 6.5f * u, col);
                Diamond(x, y, 3f * u, Bg);
            }
            AddPick(s.Name, "Trade station", s.Gps, s.Pos, x, y, 5 * u);
            if (Opt.Labels) Label(s.Name, x, y, 5 * u, col, dest ? 2 : 7, 10 * u); // wherever its icon shows
        }
    }

    /// <summary>
    /// A station on a world's ground: a square pad on a ground bar (level on screen), and a dashed line straight up to
    /// the point that far above it, marked with a ring.
    /// </summary>
    private void GroundFacility(SystemData.Station s, float x, float y, MapColor col, bool dest)
    {
        var world = SystemData.WorldUnder(s.Pos, 100e3);
        float px = 6.5f * u;
        c.Rect(x - px / 2, y - px / 2, px, px, col, 0);
        c.Rect(x - px * 0.22f, y - px * 0.22f, px * 0.44f, px * 0.44f, Bg, 0);
        c.Rect(x - px * 1.1f, y + px * 0.75f, px * 2.2f, Math.Max(1.2f, 1.4f * u), col, 0);
        if (world != null)
        {
            var top = s.Pos + (s.Pos - world.Pos).Normalized * s.Above;
            if (P(top, out var tx, out var ty) && Math.Abs(tx - x) + Math.Abs(ty - y) > 10 * u)
            {
                Dashed(x, y, tx, ty, Math.Max(1f, 1f * u), col.WithAlpha(0.6f), 4 * u, 3 * u);
                ScreenCircle(tx, ty, 3.5f * u, Math.Max(1f, 1.2f * u), col);
                AddPick(s.Name + " approach", "Approach", Fmt.Dist(s.Above) + " straight above " + s.Name, top, tx, ty, 4 * u);
            }
        }
        AddPick(s.Name, "Ground facility", s.Gps + (world != null ? "  on " + world.Name + "'s ground" : ""), s.Pos, x, y, 5 * u);
        if (Opt.Labels) Label(s.Name, x, y, 5 * u, col, dest ? 2 : 7, 10 * u); // wherever its icon shows
    }

    /// <summary>The server's points of interest: an undiscovered one a dim ring with a gap-toothed look (two arcs' worth of
    /// dots), a discovered one a small solid square. Shown and hidden with the stations.</summary>
    private void Pois()
    {
        foreach (var m in Snap.Pois)
        {
            bool dest = Dest is V3 dp && V3.Distance(dp, m.Pos) < 50e3;
            if (!dest && Cam.Distance > 6e7) continue;
            if (!P(m.Pos, out var x, out var y) || !OnView(x, y, 10)) continue;
            var col = dest ? BrakeCol : m.Unknown ? DimText : StationCol;
            if (m.Unknown)
            {
                ScreenCircle(x, y, 5 * u, Math.Max(1f, 1.3f * u), col, 20);
                c.Disc(x, y, 1.5f * u, col);
            }
            else { Diamond(x, y, 5f * u, col); Diamond(x, y, 2.2f * u, Bg); }
            AddPick(m.Name, m.Unknown ? "Undiscovered" : "Point of interest", "", m.Pos, x, y, 5 * u);
            if (Opt.Labels) Label(m.Unknown ? "Unknown" : m.Name, x, y, 5 * u, col, dest ? 2 : m.Unknown ? 13 : 9, 10 * u);
        }
    }

    /// <summary>Pick kind of a point of interest of your own (a GPS point named place.POI).</summary>
    public const string OwnPoiKind = "Your point of interest";

    /// <summary>
    /// Your own points of interest (GPS points named place.POI): a ring with four ticks in the GPS point's colour,
    /// named by the place alone. Shown and hidden with the stations, and from as far out as they are.
    /// </summary>
    private void OwnPois()
    {
        foreach (var m in Snap.Marked)
        {
            bool dest = Dest is V3 dp && V3.Distance(dp, m.Pos) < 50e3;
            if (!dest && Cam.Distance > 6e7) continue;
            if (!P(m.Pos, out var x, out var y) || !OnView(x, y, 10)) continue;
            var col = dest ? BrakeCol : m.Color;
            float r = 4.5f * u, t = 3.2f * u, w = Math.Max(1f, 1.4f * u);
            Stalk(m.Pos, col.WithAlpha(0.3f));
            c.Disc(x, y, r, Bg);
            ScreenCircle(x, y, r, w, col, 20);
            c.Line(x - r - t, y, x - r, y, w, col); c.Line(x + r, y, x + r + t, y, w, col);
            c.Line(x, y - r - t, x, y - r, w, col); c.Line(x, y + r, x, y + r + t, w, col);
            c.Disc(x, y, 1.4f * u, col);
            SystemData.IsPoiGps(m.Name, out var title);
            AddPick(title ?? m.Name, OwnPoiKind, m.Name + "  " + SystemData.SectorAt(m.Pos).Dx, m.Pos, x, y, 6 * u);
            if (Opt.Labels) Label(title ?? m.Name, x, y, 7 * u, col, dest ? 2 : 8, 10 * u);
        }
    }

    private void GpsMarkers()
    {
        foreach (var m in Snap.Gps)
        {
            if (Opt.Stations && SystemData.IsPoiGps(m.Name)) continue; // drawn as the point of interest it is
            if (Opt.Stations && SystemData.IsStationGps(m.Name)) continue; // drawn as the station it is
            if (!P(m.Pos, out var x, out var y) || !OnView(x, y, 10)) continue;
            Stalk(m.Pos, m.Color.WithAlpha(0.3f));
            if (Chart) Triangle(x, y, 6 * u, 0, -1, m.Color);
            else
            {
                c.Disc(x, y, 3.6f * u, m.Color);
                c.Disc(x, y, 1.8f * u, Bg);
            }
            AddPick(m.Name, "GPS", "", m.Pos, x, y, 4 * u);
            if (Opt.Labels && Cam.Distance < 3e6) Label(m.Name, x, y, 4 * u, m.Color, 12, 10 * u);
        }
    }


    public static MapColor HazardCol => T.Hazard;

    /// <summary>Pick kinds of the trail's start and of where the line ahead meets a world.</summary>
    public const string TrailKind = "Trail start", ImpactKind = "On course to hit", StopKind = "Comes to rest";

    /// <summary>
    /// Where the ship has been and where it is heading: the trail behind it (fainter the older it is, a small ring
    /// where it starts), and a dashed line ahead along its velocity with a tick at 1 m, 5 m, 15 m ... of flying on as
    /// it is. Where that line meets a world it stops, in the warning colour.
    /// </summary>
    private void Course()
    {
        if (!Snap.HasShip) return;
        var t = Snap.Trail.Points;
        if (t.Count > 0)
        {
            // at most ~600 pieces, whatever the trail's length; the newest end always joins the ship
            int step = Math.Max(1, t.Count / 600);
            float w = Math.Max(1.1f, 1.6f * u);
            V3 prev = t[0];
            for (int i = step; ; i += step)
            {
                bool last = i >= t.Count;
                var q = last ? Snap.ShipPos : t[i];
                double age = last ? 1 : i / (double)t.Count;
                Seg(prev, q, w, TrackCol.WithAlpha((float)(0.25 + 0.65 * age)));
                prev = q;
                if (last) break;
            }
            if (!Mini && P(t[0], out var sx, out var sy) && OnView(sx, sy, 4))
            {
                ScreenCircle(sx, sy, 3 * u, Math.Max(1f, 1.2f * u), TrackCol.WithAlpha(0.8f), 16);
                AddPick("Trail start", TrailKind, Fmt.Dist(V3.Distance(t[0], Snap.ShipPos)) + " back", t[0], sx, sy, 4 * u);
            }
        }

        double speed = Snap.ShipVel.Length;
        double horizon = ShipCourse.Horizon(speed, Cam.Distance);
        if (horizon <= 0) return;
        // in a retro burn the line is the braking path: it ends where the ship comes to rest if the burn goes on as it is
        bool retro = Snap.Burn.Retro(out double decel, out double stopS, out double stopM);
        if (retro && stopS > 7 * 86400) retro = false; // too gentle to mean anything on the map
        var dir = Snap.ShipVel / speed;
        V3 At(double s) => retro ? Snap.ShipPos + dir * ShipBurn.Along(speed, decel, s) : Snap.ShipPos + Snap.ShipVel * s;
        // Hit flies on at this speed: asked only as far as the ship gets, its time is then turned into braking time
        var hit = ShipCourse.Hit(Snap.ShipPos, Snap.ShipVel, retro ? stopM / speed : horizon, out double hitT);
        if (retro && hit != null) hitT = ShipBurn.TimeTo(speed, decel, hitT * speed);
        double end = hit != null ? hitT : retro ? stopS : horizon;
        var col = hit != null ? WarnCol : TrackCol;
        // dashes of even length in time: 48 across the line, every other one drawn
        const int n = 48;
        float lw = Math.Max(1f, 1.4f * u);
        for (int i = 0; i < n; i += 2) Seg(At(end * i / n), At(end * (i + 1) / n), lw, col.WithAlpha(0.7f));
        if (Mini) return;
        float lastX = float.NaN, lastY = 0;
        if (P(Snap.ShipPos, out var px, out var py)) { lastX = px; lastY = py; }
        foreach (double m in ShipCourse.Marks)
        {
            if (m > end) break;
            if (!P(At(m), out var x, out var y) || !OnView(x, y, 4)) continue;
            // a tick only once it is clear of the one before (and of the ship)
            if (!float.IsNaN(lastX) && Math.Abs(x - lastX) + Math.Abs(y - lastY) < 34 * u) continue;
            lastX = x; lastY = y;
            c.Disc(x, y, 2.4f * u, col);
            AddPick("In " + MarkText(m), "Course", retro ? Fmt.Dist(ShipBurn.Along(speed, decel, m)) + " ahead, slowing to " + Fmt.Speed(speed - decel * m)
                : Fmt.Dist(speed * m) + " ahead at " + Fmt.Speed(speed), At(m), x, y, 4 * u);
            if (Opt.Labels) Label(MarkText(m), x, y, 3 * u, col.WithAlpha(0.9f), 30, 9 * u);
        }
        if (hit != null && P(At(end), out var hx, out var hy) && OnView(hx, hy, 6))
        {
            ScreenCircle(hx, hy, 5 * u, Math.Max(1.2f, 1.6f * u), WarnCol, 18);
            AddPick(hit.Name, ImpactKind, "in " + Fmt.Time(end) + (retro ? " at " + Fmt.Speed(Math.Max(0, speed - decel * end)) + ", braking as now" : " at this speed and heading"), At(end), hx, hy, 6 * u);
            Label("hits " + hit.Name + " in " + Fmt.Time(end), hx, hy, 6 * u, WarnCol, 2, 10 * u, true);
        }
        else if (retro && hit == null && P(At(stopS), out var ex, out var ey) && OnView(ex, ey, 6))
        {
            // where the burn brings the ship to rest: a ring with a bar across the course
            ScreenCircle(ex, ey, 5 * u, Math.Max(1.2f, 1.6f * u), TrackCol, 18);
            c.Disc(ex, ey, 1.8f * u, TrackCol);
            AddPick("Stop", StopKind, "in " + Fmt.Time(stopS) + ", " + Fmt.Dist(stopM) + " ahead, braking at " + decel.ToString("0.0") + " m/s\u00b2 as now", At(stopS), ex, ey, 6 * u);
            Label("stops in " + Fmt.Time(stopS) + "  " + Fmt.Dist(stopM), ex, ey, 6 * u, TrackCol, 2, 10 * u, true);
        }
    }

    private static string MarkText(double s) => s < 3600 ? (s / 60).ToString("0") + " m" : s < 86400 ? (s / 3600).ToString("0") + " h" : (s / 86400).ToString("0") + " d";

    private void Ship()
    {
        if (!Snap.HasShip || !P(Snap.ShipPos, out var x, out var y)) return;
        Stalk(Snap.ShipPos, ShipCol.WithAlpha(0.6f));
        double speed = Snap.ShipVel.Length;
        var shape = (ShipIconFromShip ? OwnShip : null) ?? ShipIcons.For(Snap.ShipClass);
        float r = shape != null ? 13 * u * shape.Size : 9 * u;
        if (speed > 1)
        {
            // where it's going: the theme's trajectory marker along the velocity on screen, out from the icon
            double m = 10 * u / Cam.PixelsPerMetre(Cam.Depth(Snap.ShipPos));
            if (P(Snap.ShipPos + Snap.ShipVel / speed * m, out var vx, out var vy))
            {
                float dx = vx - x, dy = vy - y, l = (float)Math.Sqrt(dx * dx + dy * dy);
                // shorter as the velocity turns toward or away from the view
                if (l > 0.5f) CourseMarker(x, y, dx / l, dy / l, r + 3 * u, 40 * u * Math.Max(0.35f, Math.Min(1, l / (10 * u))), ShipCol);
            }
        }
        var (nx, ny, along) = ShipNose(x, y);
        if (shape != null)
        {
            // the class's silhouette, turned to the way the ship faces
            c.Disc(x, y, r * 1.05f, ShipCol.WithAlpha(0.1f));
            ShipShape(shape, x, y, r, nx, ny, along, ShipCol.WithAlpha(0.5f), ShipCol);
        }
        else if (Chart)
        {
            // a contact triangle pointing the way the ship faces
            c.Disc(x, y, 11 * u, ShipCol.WithAlpha(0.14f));
            Triangle(x, y, 9 * u, nx, ny, ShipCol);
        }
        else
        {
            c.Disc(x, y, 9 * u, ShipCol.WithAlpha(0.18f));
            ScreenCircle(x, y, 7 * u, Math.Max(1f, 1.4f * u), ShipCol, 24);
            c.Disc(x, y, 3 * u, ShipCol);
        }
        AddPick(Snap.ShipName, "Your ship", SystemData.SectorAt(Snap.ShipPos).Dx, Snap.ShipPos, x, y, 8 * u);
        // no label lies on the icon: its square is taken, and the ship's own label starts outside it
        float keep = shape != null ? r : 9 * u;
        taken.Add(new Box(x - keep, y - keep, 2 * keep, 2 * keep));
        Label(MapSnapshot.ShortShipName(Snap.ShipName, Snap.FactionTag, Snap.ShipClass) + (speed > 1 ? "  " + Fmt.Speed(speed) : ""), x, y, Math.Max(9 * u, keep), ShipCol, 1, 11 * u, true, "ship");
    }

    public static MapColor TrackCol => T.Track;
    public static MapColor PlanCol => T.Plan;

    /// <summary>The route another plugin handed over: its line as given, and its points with their labels.</summary>
    private void ShownRouteLines()
    {
        var r = Shown;
        if (r == null || r.Line.Count < 2) return;
        float w = Math.Max(1.2f, 1.8f * u);
        for (int i = 1; i < r.Line.Count; i++) Seg(r.Line[i - 1], r.Line[i], w, PlanCol.WithAlpha(0.9f));
        foreach (var pt in r.Points)
        {
            if (!P(pt.Pos, out var x, out var y) || !OnView(x, y, 8)) continue;
            var col = pt.Kind == ShownRoute.Waypoint ? WaypointCol : pt.Kind == ShownRoute.Detour ? DetourCol : pt.Kind == ShownRoute.Bend ? PlanCol : BrakeCol;
            if (pt.Kind == ShownRoute.Flip) { Diamond(x, y, 7 * u, col); Diamond(x, y, 3.5f * u, Bg); }
            else if (pt.Kind == ShownRoute.Bend) Diamond(x, y, 4.5f * u, col);
            else if (pt.Kind == ShownRoute.Stop) continue; // the destination marker stands there
            else { ScreenCircle(x, y, 6 * u, Math.Max(1.2f, 1.8f * u), col, 20); c.Disc(x, y, 2.2f * u, col); }
            string kind = pt.Kind == ShownRoute.Waypoint ? WaypointKind : pt.Kind == ShownRoute.Detour ? DetourKind : pt.Kind == ShownRoute.Flip ? FlipKind : pt.Kind == ShownRoute.Bend ? BendKind : RoutePointKind;
            string name = string.IsNullOrEmpty(pt.Label) ? kind : pt.Label;
            string how = !Editable ? "" : pt.Kind == ShownRoute.Waypoint ? "drag: up / down or sideways, Shift+right-click: remove" : pt.Kind == ShownRoute.Detour ? "Shift+right-click: remove" : "";
            AddPick(name, kind, how.Length > 0 ? how : r.Owner.Length > 0 ? "from " + r.Owner : "", pt.Pos, x, y, 7 * u);
            if (Opt.Labels && !string.IsNullOrEmpty(pt.Label)) Label(ShortName(pt.Label), x, y, 8 * u, col, 3, 10 * u);
        }
    }

    /// <summary>Where you are going: a ring and the name on the shown route's end, or on Flip and Burn's destination.</summary>
    private void Destination()
    {
        if (!(Dest is V3 d) || !P(d, out var x, out var y) || !OnView(x, y, 10)) return;
        if (Lock) LockReticle(x, y);
        else { ScreenCircle(x, y, 8 * u, Math.Max(1.4f, 2 * u), BrakeCol, 24); c.Disc(x, y, 2.6f * u, BrakeCol); }
        string name = ShortName(DestName ?? "Destination");
        AddPick(DestName ?? "Destination", "Destination", Shown != null && Shown.Line.Count > 0 ? "shown route" : "picked in Flip and Burn's list", d, x, y, 9 * u);
        taken.Add(new Box(x - 9 * u, y - 9 * u, 18 * u, 18 * u));
        Label(name, x, y, 10 * u, BrakeCol, 1, 11 * u, true);
    }

    // ------------------------------------------------------------------ hover, labels, panels

    private void FindHover()
    {
        if (float.IsNaN(MouseX) || !view.Contains(MouseX, MouseY)) return;
        // small markers (stations, GPS, moons) sit on top of big discs (planets, Sol): inside a disc counts as distance 0,
        // and among the things under the mouse the smallest wins, so a station over Jupiter can still be picked
        float best = float.MaxValue;
        foreach (var p in Picks)
        {
            float dx = p.X - MouseX, dy = p.Y - MouseY, d = (float)Math.Sqrt(dx * dx + dy * dy) - p.R;
            if (d >= HoverReach * u) continue;
            bool world = p.Kind == "Planet" || p.Kind == "Star" || p.Kind == FieldKind || p.Kind == BeltKind || p.Kind != null && p.Kind.StartsWith("Moon of");
            // a marker the mouse is on comes before any world; one only near the mouse ranks with the worlds
            float score = Math.Max(0, d) * 4 + p.R + (world || d > 3 * u ? 1000 : 0);
            if (score < best) { best = score; Hovered = p; }
        }
        if (Hovered is Pick h) ScreenCircle(h.X, h.Y, h.R + 5 * u, 1.5f * u, MapColor.White.WithAlpha(0.85f), 28);
    }

    private void PlaceLabels()
    {
        // by priority, then in the order asked (a stable order: equal ones don't swap from frame to frame)
        labels.Sort((a, b) => a.Prio != b.Prio ? a.Prio.CompareTo(b.Prio) : a.Order.CompareTo(b.Order));
        var tries = new Box[4];
        foreach (var l in labels)
        {
            float tw = StableWidth(l.Text, l.Px), th = l.Px, pad = 2 * u, gap = l.R + 3 * u;
            tries[0] = new Box(l.X + gap, l.Y - th / 2, tw, th); tries[1] = new Box(l.X - gap - tw, l.Y - th / 2, tw, th);
            tries[2] = new Box(l.X - tw / 2, l.Y - gap - th, tw, th); tries[3] = new Box(l.X - tw / 2, l.Y + gap, tw, th);
            int first = l.Key != null && lastSpot.TryGetValue(l.Key, out var ls) ? ls : 0, placed = -1;
            bool Try(Box t)
            {
                var tb = t.Inflate(pad);
                if (!view.Contains(tb.X, tb.Y) || !view.Contains(tb.Right, tb.Bottom)) return false;
                foreach (var o in taken) if (o.Overlaps(tb)) return false;
                taken.Add(tb);
                if (l.Boxed && Chart)
                {
                    // a tinted info box with a bar in the label's colour down its left side
                    c.Rect(tb.X - 3 * u, tb.Y, tb.W + 3 * u, tb.H, MapColor.Lerp(Bg, Accent, 0.28f).WithAlpha(0.8f));
                    c.Rect(tb.X - 3 * u, tb.Y, Math.Max(1.5f, 2f * u), tb.H, l.Col);
                }
                else if (l.Boxed) c.Rect(tb.X, tb.Y, tb.W, tb.H, MapColor.Black.WithAlpha(0.6f));
                c.Text(l.Text, t.X, t.Y, l.Px, l.Col);
                return true;
            }
            // each spot as it is, then (for a label on the view) pushed in from the view's edge, last spot first
            for (int pass = 0; pass < 2 && placed < 0; pass++)
                for (int k = 0; k < 4 && placed < 0; k++)
                {
                    int i = (first + k) % 4;
                    var t = tries[i];
                    if (pass == 1)
                    {
                        if (!view.Contains(l.X, l.Y)) break;
                        t = new Box(Math.Max(view.X + pad, Math.Min(view.Right - pad - t.W, t.X)), Math.Max(view.Y + pad, Math.Min(view.Bottom - pad - t.H, t.Y)), t.W, t.H);
                    }
                    if (Try(t)) placed = i;
                }
            // a label that matters (the destination) and found no room beside its mark: set it further out on a
            // diagonal, with a leader line from the mark's edge to it. Spots 4.. (the corner, then the distance out)
            if (placed < 0 && l.Leader && view.Contains(l.X, l.Y))
            {
                int lf = first >= 4 ? first - 4 : 0;
                for (int k = 0; k < 12 && placed < 0; k++)
                {
                    int i = (lf + k) % 12, corner = i % 4, step = i / 4;
                    float sx = corner == 0 || corner == 3 ? 1 : -1, sy = corner < 2 ? -1 : 1;
                    float d = gap + (10 + step * 14) * u, ex = l.X + sx * d * 0.7071f, ey = l.Y + sy * d * 0.7071f;
                    float stub = 6 * u, bx = sx > 0 ? ex + stub + 2 * u : ex - stub - 2 * u - tw;
                    if (!Try(new Box(bx, ey - th / 2, tw, th))) continue;
                    var lc = l.Col.WithAlpha(0.8f); float lw = Math.Max(1f, 1.2f * u);
                    c.Line(l.X + sx * l.R * 0.7071f, l.Y + sy * l.R * 0.7071f, ex, ey, lw, lc);
                    c.Line(ex, ey, ex + sx * stub, ey, lw, lc);
                    c.Disc(l.X + sx * l.R * 0.7071f, l.Y + sy * l.R * 0.7071f, Math.Max(1f, 1.4f * u), lc);
                    placed = 4 + i;
                }
            }
            if (l.Key != null) { if (placed >= 0) lastSpot[l.Key] = placed; else lastSpot.Remove(l.Key); }
        }
    }

    /// <summary>Height of the info strip that hangs below the side window's map (0 in picture-in-picture), as last drawn.</summary>
    public float Strip { get; private set; }

    /// <summary>Measures the info strip for a side window whose map fills mapBox, before the first Draw: SideLayout.Box then adds it below.</summary>
    public float MeasureStrip(IMapCanvas canvas, Box mapBox)
    {
        c = canvas;
        SetScale(mapBox.W, mapBox.H);
        return Strip = Compact && !Mini ? StripHeight(mapBox.W) : 0;
    }

    /// <summary>
    /// The strip's height for a side window whose map is that wide and tall, with the key bar as last drawn; nothing
    /// of the scene changes. 0 before the first Draw and in picture-in-picture.
    /// </summary>
    public float StripFor(float mapW, float mapH)
    {
        if (c == null || !Compact || Mini) return 0;
        float was = u;
        try { SetScale(mapW, mapH); return StripHeight(mapW); }
        finally { u = was; }
    }

    private void SetScale(float w, float h)
    {
        u = Math.Max(0.55f, Math.Min(2.2f, Math.Min(w * 1.35f, h) / 720f));
        if (Compact) u = Math.Max(u * 1.25f, 1f); // the side window is small: keep its text readable
    }

    /// <summary>Height of the side window's strip below the map: the key bar, as Panels lays it out.</summary>
    private float StripHeight(float width)
    {
        float px = 12 * u, lh = px * 1.35f;
        return HelpRows(px * 0.85f, width - px * 2).Count * lh * 1.05f + lh * 1.05f + px * 0.35f;
    }

    private void Panels()
    {
        float px = 12 * u, lh = px * 1.35f;
        // title bar
        string title = TitleText ?? (Mini ? "MAP" : Compact ? "3D STAR MAP" : "SDX2 3D STAR MAP");
        string sub = Dest.HasValue ? ShortName(DestName ?? "") : "";
        Fill(new Box(view.X, view.Y, view.W, lh * 1.5f), PanelBack);
        TitleBottom = view.Y + lh * 1.5f;
        Fill(new Box(view.X, view.Y + lh * 1.5f - 2 * u, view.W, 2 * u), Accent.WithAlpha(0.8f));
        if (T.Hud) for (float tx = view.X + px; tx < view.Right - px; tx += 9 * u) c.Rect(tx, view.Y + lh * 1.5f - 6 * u, 1, 4 * u, Accent.WithAlpha(0.45f));
        if (T.Style == ThemeStyle.Naval) c.Rect(view.X, view.Y + lh * 1.5f, view.W, Math.Max(1f, 1f * u), T.Trim.WithAlpha(0.7f));
        if (T.Style == ThemeStyle.Belter) PanelStyle.Foot(c, view.X + px, view.Y + lh * 1.5f + 2 * u, view.W - 2 * px, 8 * u);
        if (Lock) RulerTicks(view.X + px, view.Right - px, view.Y + lh * 1.5f + (Naval ? Math.Max(1f, u) : 0), 1);
        if (Chart) c.Rect(view.X + view.W * 0.22f, view.Y + lh * 1.5f, view.W * 0.33f, Math.Max(2f, 3f * u), Accent.WithAlpha(0.55f));
        c.Text(title, view.X + px, view.Y + lh * 0.3f, px * 1.05f, Accent);
        float tw = c.TextWidth(title, px * 1.05f);
        if (sub.Length > 0) c.Text(sub, view.X + px * 2 + tw, view.Y + lh * 0.3f, px, BrakeCol);
        if (Snap.HasShip && !Compact)
        {
            string here = "You: " + SystemData.SectorAt(Snap.ShipPos).Dx + " " + SystemData.SectorAt(Snap.ShipPos).Name + (Snap.FnbState.Length > 0 ? "   F&B: " + Snap.FnbState : "");
            c.Text(here, view.Right - px, view.Y + lh * 0.3f, px * 0.95f, DimText, TextAnchor.Right);
        }

        // the bottom bar's rows (legend, then the help groups), measured first so the panels above can sit on it
        float hpx = px * 0.85f, rowH = lh * 1.05f;
        var rows = Mini ? new List<(string Label, string Text)>() : HelpRows(hpx, view.W - px * 2);
        float barH = Mini ? 0 : rowH * (1 + rows.Count) + px * 0.35f;

        // bottom bar: the legend and scale on the first row, then one row per help group (label in the accent colour)
        float by = full.Bottom - barH;
        barTop = by;
        if (!Mini) { Fill(new Box(view.X, by, view.W, barH), PanelBack); Fill(new Box(view.X, by, view.W, 1), Accent.WithAlpha(0.35f)); }
        if (!Mini && Lock) RulerTicks(view.X + px, view.Right - px, by, -1);
        float ry = by + px * 0.25f, labelW = 0;
        foreach (var r in rows) if (r.Label != null) labelW = Math.Max(labelW, c.TextWidth(r.Label, hpx));
        if (!Mini && Opt.Grid && gridStep > 0) c.Text(Hex ? "hex " + Fmt.Dist(HexWidth) : "grid " + Fmt.Dist(gridStep), view.Right - px, ry + rowH * 0.1f, hpx, DimText, TextAnchor.Right);
        for (int i = 0; i < rows.Count; i++)
        {
            float y = ry + rowH * (i + 1) + rowH * 0.1f;
            if (rows[i].Label != null) c.Text(rows[i].Label, view.X + px, y, hpx, Accent.WithAlpha(0.9f));
            c.Text(rows[i].Text, view.X + px + (labelW > 0 ? labelW + px : 0), y, hpx, DimText);
        }

        // tooltip
        if (Hovered is Pick hp)
        {
            var tip = new List<string> { hp.Name, hp.Kind + (string.IsNullOrEmpty(hp.Detail) ? "" : "  ·  " + hp.Detail) };
            if (Snap.HasShip) tip.Add("from you " + Fmt.Dist(V3.Distance(Snap.ShipPos, hp.Pos)));
            if (!Compact) tip.Add("click: focus");
            float tpx = 11 * u, w = 0;
            foreach (var t in tip) w = Math.Max(w, c.TextWidth(t, tpx));
            w += tpx * 1.6f;
            float h = tip.Count * tpx * 1.3f + tpx * 0.6f;
            float tx = Math.Min(view.Right - w - 4, MouseX + 16 * u), ty = Math.Min(by - h - 4 * u, MouseY + 12 * u);
            c.Rect(tx, ty, w, h, PanelBack);
            c.Rect(tx, ty, w, 1.5f * u, Accent);
            for (int i = 0; i < tip.Count; i++) c.Text(tip[i], tx + tpx * 0.8f, ty + tpx * 0.3f + i * tpx * 1.3f, tpx, i == 0 ? TextCol : DimText);
        }
    }

    /// <summary>The help groups as rows: label (only on a group's first row) and items, wrapped to fit the width.</summary>
    private List<(string Label, string Text)> HelpRows(float hpx, float width)
    {
        var rows = new List<(string Label, string Text)>();
        if (string.IsNullOrEmpty(Help)) return rows;
        var groups = Help.Split('\n');
        float labelW = 0;
        foreach (var g in groups) { int bar = g.IndexOf('|'); if (bar > 0) labelW = Math.Max(labelW, c.TextWidth(g.Substring(0, bar), hpx)); }
        float room = width - (labelW > 0 ? labelW + 12 * u : 0);
        foreach (var g in groups)
        {
            int bar = g.IndexOf('|');
            string label = bar > 0 ? g.Substring(0, bar) : null, body = bar > 0 ? g.Substring(bar + 1) : g;
            string line = "";
            foreach (var item in body.Split(new[] { Sep }, StringSplitOptions.RemoveEmptyEntries))
            {
                string next = line.Length == 0 ? item : line + Sep + item;
                if (line.Length > 0 && c.TextWidth(next, hpx) > room) { rows.Add((label, line)); label = null; line = item; }
                else line = next;
            }
            if (line.Length > 0) rows.Add((label, line));
        }
        return rows;
    }

    /// <summary>
    /// A destination's short name for labels: "Tycho Station" → "Tycho", "Belt.Tycho.STN" → "Tycho" (a GPS name's
    /// middle part, without its region and STN), "Belt.Old Wreck.POI" → "Old Wreck", anything else as it is.
    /// </summary>
    public static string ShortName(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        string s = name.Trim();
        var parts = s.Split('.');
        if (parts.Length == 3 && parts[2].Trim().Equals("STN", StringComparison.OrdinalIgnoreCase) && parts[1].Trim().Length > 0) s = parts[1].Trim();
        else if (SystemData.IsPoiGps(s, out var poi)) s = poi;
        foreach (var tail in new[] { " Station", " Stn", " STN" })
            if (s.Length > tail.Length && s.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(0, s.Length - tail.Length).TrimEnd(); break; }
        return s.Length > 0 ? s : name;
    }

    private void Spoke(float cx, float cy, float a, float r0, float r1, float w, MapColor col)
    {
        double t = a * Math.PI / 180;
        float s = (float)Math.Sin(t), k = (float)Math.Cos(t);
        c.Line(cx + s * r0, cy - k * r0, cx + s * r1, cy - k * r1, w, col);
    }

    /// <summary>HUD corner brackets round a box.</summary>
    private void Brackets(Box b, float len, float w, MapColor col)
    {
        c.Rect(b.X, b.Y, len, w, col); c.Rect(b.X, b.Y, w, len, col);
        c.Rect(b.Right - len, b.Y, len, w, col); c.Rect(b.Right - w, b.Y, w, len, col);
        c.Rect(b.X, b.Bottom - w, len, w, col); c.Rect(b.X, b.Bottom - len, w, len, col);
        c.Rect(b.Right - len, b.Bottom - w, len, w, col); c.Rect(b.Right - w, b.Bottom - len, w, len, col);
    }

    /// <summary>A horizontal circle drawn as dashes: on segments, then off segments.</summary>
    private void DashedRing3(V3 centre, double r, int n, float w, MapColor col, int on, int off)
    {
        for (int i = 0; i < n; i++)
        {
            if (i % (on + off) >= on) continue;
            double a = i * 2 * Math.PI / n, b = (i + 1) * 2 * Math.PI / n;
            Seg(centre + new V3(r * Math.Cos(a), 0, r * Math.Sin(a)), centre + new V3(r * Math.Cos(b), 0, r * Math.Sin(b)), w, col);
        }
    }

    /// <summary>UNN: degree ticks round an orbit, every 10 degrees, longer every 30.</summary>
    private void NavalRing(double r)
    {
        for (int k = 0; k < 36; k++)
        {
            double a = k * Math.PI / 18, len = k % 3 == 0 ? 0.045 : 0.02;
            var p = new V3(r * Math.Cos(a), 0, r * Math.Sin(a));
            Seg(p * (1 - len), p * (1 + len * 0.4), Math.Max(1f, 0.9f * u), OrbitCol.WithAlpha(k % 3 == 0 ? 0.65f : 0.35f));
        }
    }

    /// <summary>UNN: faint bearing spokes from Sol every 30 degrees, labelled 000 to 330 at the outer orbit.</summary>
    private void BearingSpokes()
    {
        double outer = 0;
        foreach (var r in SystemData.OrbitRadii()) outer = Math.Max(outer, r);
        if (outer <= 0) return;
        double inner = outer * 0.02;
        for (int k = 0; k < 12; k++)
        {
            double a = k * Math.PI / 6;
            var d = new V3(Math.Cos(a), 0, Math.Sin(a));
            Seg(d * inner, d * outer, Math.Max(1f, 0.7f * u), T.Trim.WithAlpha(k % 3 == 0 ? 0.22f : 0.12f));
            if (Opt.Labels && P(d * outer * 1.03, out var x, out var y) && OnView(x, y))
                c.Text((k * 30).ToString("000"), x, y - 5 * u, 9 * u, T.Trim.WithAlpha(0.75f), TextAnchor.Center);
        }
    }

    /// <summary>UNN: four short ticks outside a ring (a plotting reticle).</summary>
    private void Reticle(float x, float y, float r, MapColor col)
    {
        float t = 4 * u, w = Math.Max(1f, 1.2f * u);
        c.Line(x + r, y, x + r + t, y, w, col); c.Line(x - r, y, x - r - t, y, w, col);
        c.Line(x, y + r, x, y + r + t, w, col); c.Line(x, y - r, x, y - r - t, w, col);
    }

    /// <summary>Belter: a few short thick orange hazard marks on an orbit (three per orbit, each orbit turned).</summary>
    private void BelterRing(double r, int i)
    {
        V3 At(double a) => new V3(r * Math.Cos(a), 0, r * Math.Sin(a));
        for (int m = 0; m < 3; m++)
        {
            double a0 = i * 1.3 + m * 2 * Math.PI / 3;
            for (int k = 0; k < 3; k++)
                Seg(At(a0 + k * 0.03), At(a0 + k * 0.03 + 0.02), Math.Max(2f, 3.2f * u), (k == 1 ? T.Trim : Accent).WithAlpha(0.85f));
        }
    }

    /// <summary>The Tachi's extra rings on an orbit: segmented thick arcs, fine dashes or a tick scale, in turn.</summary>
    private void HudRing(double r, int i)
    {
        const int n = 180;
        V3 At(double a) => new V3(r * Math.Cos(a), 0, r * Math.Sin(a));
        double step = 2 * Math.PI / n, turn = i * 0.9; // each orbit's pattern starts somewhere else
        switch (i % 3)
        {
            case 0: // thick red arcs with gaps
                for (int k = 0; k < n; k++)
                {
                    int m = k % 60;
                    if (m < 22 || m >= 30 && m < 36) Seg(At(turn + k * step), At(turn + (k + 1) * step), Math.Max(2f, 3.4f * u), Accent.WithAlpha(0.8f));
                }
                break;
            case 1: // fine bright dashes just outside the orbit
                for (int k = 0; k < n; k += 2)
                    Seg(At(turn + k * step) * 1.03, At(turn + (k + 1) * step) * 1.03, Math.Max(1f, 0.9f * u), T.Fine.WithAlpha(0.4f));
                break;
            default: // a tick scale: short radial marks, longer every tenth
                for (int k = 0; k < 120; k++)
                {
                    double a = turn + k * Math.PI / 60, len = k % 10 == 0 ? 0.06 : 0.025;
                    Seg(At(a), At(a) * (1 - len), Math.Max(1f, 0.9f * u), OrbitCol.WithAlpha(k % 10 == 0 ? 0.7f : 0.4f));
                }
                break;
        }
    }

    /// <summary>A screen circle drawn as n dashes (every other segment).</summary>
    private void DashedCircle(float x, float y, float r, float w, MapColor col, int n)
    {
        for (int i = 0; i < n; i += 2)
        {
            double a = i * 2 * Math.PI / n, b = (i + 1) * 2 * Math.PI / n;
            float ax = x + r * (float)Math.Cos(a), ay = y + r * (float)Math.Sin(a), bx = x + r * (float)Math.Cos(b), by = y + r * (float)Math.Sin(b);
            if (OnView(ax, ay, 2) || OnView(bx, by, 2)) c.Line(ax, ay, bx, by, w, col);
        }
    }

    /// <summary>A screen arc; angles in degrees clockwise from straight up.</summary>
    private void Arc(float x, float y, float r, float a0, float a1, float w, MapColor col, int n)
    {
        float lx = 0, ly = 0;
        for (int i = 0; i <= n; i++)
        {
            double a = (a0 + (a1 - a0) * i / n) * Math.PI / 180;
            float qx = x + r * (float)Math.Sin(a), qy = y - r * (float)Math.Cos(a);
            if (i > 0) c.Line(lx, ly, qx, qy, w, col);
            lx = qx; ly = qy;
        }
    }

    /// <summary>A chevron centred on (x, y) pointing along (dx, dy), arms s long.</summary>
    private void Chevron(float x, float y, float s, float dx, float dy, float w, MapColor col)
    {
        float tx = x + dx * s * 0.5f, ty = y + dy * s * 0.5f, bx = x - dx * s * 0.5f, by = y - dy * s * 0.5f;
        c.Line(tx, ty, bx - dy * s, by + dx * s, w, col);
        c.Line(tx, ty, bx + dy * s, by - dx * s, w, col);
    }

    /// <summary>Contact chart: a faint hex texture, plus marks on a square grid, and a crosshair through Sol with bearings at the edges.</summary>
    private void ChartBack()
    {
        float lw = Math.Max(1f, 0.8f * u);
        // the crosshair and bearings, through Sol when it's on the map (the hex grid is HexGrid, drawn as the map's grid)
        if (!P(V3.Zero, out var sx, out var sy) || !OnView(sx, sy)) return;
        var cc = Accent.WithAlpha(0.4f);
        c.Rect(view.X, sy, view.W, lw, cc);
        c.Rect(sx, view.Y, lw, view.H, cc);
        if (Compact) return;
        float bp = 10 * u, top = view.Y + 34 * u;
        foreach (var (text, bx, by) in new[] { ("000", sx, top), ("180", sx, (barTop > view.Y ? barTop : view.Bottom) - bp * 1.8f), ("270", view.X + 18 * u, sy - bp * 0.6f), ("090", view.Right - 18 * u, sy - bp * 0.6f) })
        {
            float w = c.TextWidth(text, bp) + 6 * u;
            c.Rect(bx - w / 2, by - u, w, bp * 1.25f, Bg);
            c.Text(text, bx, by, bp, TextCol.WithAlpha(0.85f), TextAnchor.Center);
        }
    }

    /// <summary>Contact chart: a pointy-top hexagon outline.</summary>
    private void Hexagon(float x, float y, float r, float w, MapColor col)
    {
        float lx = 0, ly = 0;
        for (int i = 0; i <= 6; i++)
        {
            double a = (i * 60 - 90) * Math.PI / 180;
            float qx = x + r * (float)Math.Cos(a), qy = y + r * (float)Math.Sin(a);
            if (i > 0) c.Line(lx, ly, qx, qy, w, col);
            lx = qx; ly = qy;
        }
    }

    /// <summary>Contact chart: a filled triangle centred on (x, y) pointing along (dx, dy), s from centre to tip.</summary>
    private void Triangle(float x, float y, float s, float dx, float dy, MapColor col)
    {
        float tx = x + dx * s, ty = y + dy * s, bx = x - dx * s * 0.55f, by = y - dy * s * 0.55f, hw = s * 0.75f;
        float ax = bx - dy * hw, ay = by + dx * hw, cx = bx + dy * hw, cy = by - dx * hw;
        // filled with lines from the tip across the base, then outlined
        float lw = Math.Max(1.5f, s * 0.28f);
        for (int i = 0; i <= 4; i++)
        {
            float f = i / 4f;
            c.Line(tx, ty, ax + (cx - ax) * f, ay + (cy - ay) * f, lw, col);
        }
        float ow = Math.Max(1f, 1.2f * u);
        c.Line(tx, ty, ax, ay, ow, col); c.Line(ax, ay, cx, cy, ow, col); c.Line(cx, cy, tx, ty, ow, col);
    }

    /// <summary>The window has the cut-corner bezel (a chart theme's map window, <see cref="FrameBorder"/>).</summary>
    private bool Framed => Compact && Chart;

    /// <summary>A background or bar: inside the bezel's cut corners when the window has one, else the plain rect.</summary>
    private void Fill(Box b, MapColor col)
    {
        if (Framed) PanelStyle.FillInside(c, b, full, 14 * u, 34 * u, col);
        else c.Rect(b.X, b.Y, b.W, b.H, col);
    }

    /// <summary>Contact chart: a box outline with its corners cut, the top-right one by big, the others by small.</summary>
    private void Chamfer(Box b, float small, float big, float w, MapColor col)
    {
        float l = b.X, t = b.Y, r = b.Right, bt = b.Bottom;
        var pts = new[] { (l + small, t), (r - big, t), (r, t + big), (r, bt - small), (r - small, bt), (l + small, bt), (l, bt - small), (l, t + small) };
        for (int i = 0; i < pts.Length; i++)
        {
            var (ax, ay) = pts[i]; var (bx, by) = pts[(i + 1) % pts.Length];
            c.Line(ax, ay, bx, by, w, col);
        }
    }

    /// <summary>Protogen: a ruler of ticks along a line, hanging down (dir 1) or standing up (dir -1), longer every fifth.</summary>
    private void RulerTicks(float x0, float x1, float y, int dir)
    {
        float step = 10 * u, w = Math.Max(1f, 1f * u);
        int k = 0;
        for (float x = x0; x <= x1; x += step, k++)
        {
            bool major = k % 5 == 0;
            float len = (major ? 7 : 3) * u;
            c.Rect(x, dir > 0 ? y : y - len, w, len, Accent.WithAlpha(major ? 0.85f : 0.45f));
        }
    }

    /// <summary>Protogen: a faint dashed crosshair across the map through the destination (or the view's centre).</summary>
    private void ProtoCross()
    {
        float x = view.X + view.W / 2, y = view.Y + view.H / 2;
        if (Dest is V3 dp && P(dp, out var tx, out var ty) && OnView(tx, ty)) { x = tx; y = ty; }
        var col = Accent.WithAlpha(0.2f);
        float w = Math.Max(1f, 0.8f * u), d = 6 * u;
        Dashed(view.X, y, view.Right, y, w, col, d, d);
        Dashed(x, view.Y, x, view.Bottom, w, col, d, d);
        float len = view.W + view.H, dx = (float)Math.Cos(0.61) * len, dy = (float)Math.Sin(0.61) * len;
        var faint = Accent.WithAlpha(0.1f);
        Dashed(x - dx, y - dy, x + dx, y + dy, w, faint, 4 * u, 8 * u);
        Dashed(x - dx, y + dy, x + dx, y - dy, w, faint, 4 * u, 8 * u);
    }

    /// <summary>Protogen: a solid red arc and a dashed one on the Belt.</summary>
    private void BeltArcs(double r)
    {
        V3 At(double a) => new V3(r * Math.Cos(a), 0, r * Math.Sin(a));
        const double step = 0.02;
        float w = Math.Max(2f, 2.6f * u);
        for (double a = 2.2; a < 3.9; a += step) Seg(At(a), At(a + step), w, WarnCol.WithAlpha(0.85f));
        int k = 0;
        for (double a = 5.2; a < 6.6; a += step, k++) if (k % 3 != 2) Seg(At(a), At(a + step), w, WarnCol.WithAlpha(0.55f));
    }

    /// <summary>Protogen: the lock reticle on the destination: range rings, a magenta wedge, a thick lock arc, chevrons and the TRAJECTORY VECTOR tag.</summary>
    private void LockReticle(float x, float y)
    {
        float lw = Math.Max(1f, 1f * u), mw = Math.Max(1f, 1.3f * u);
        DashedCircle(x, y, 106 * u, lw, Accent.WithAlpha(0.3f), 96);
        DashedCircle(x, y, 68 * u, mw, WarnCol.WithAlpha(0.8f), 72);
        DashedCircle(x, y, 48 * u, lw, Accent.WithAlpha(0.55f), 56);
        Arc(x, y, 41 * u, -35, 35, 11 * u, T.Trim.WithAlpha(0.35f), 14);
        Arc(x, y, 31 * u, 15, 300, Math.Max(2f, 4f * u), Accent, 48);
        Arc(x, y, 31 * u, 300, 375, Math.Max(2f, 4f * u), Accent.WithAlpha(0.15f), 12);
        ScreenCircle(x, y, 25 * u, lw, T.Trim.WithAlpha(0.8f), 40);
        ScreenCircle(x, y, 17 * u, mw, Accent, 40);
        c.Line(x - 5 * u, y, x + 5 * u, y, mw, T.Fine);
        c.Line(x, y - 5 * u, x, y + 5 * u, mw, T.Fine);
        Chevron(x, y - 11 * u, 4 * u, 0, -1, Math.Max(1.5f, 2f * u), Accent);
        for (int i = 0; i < 3; i++) Chevron(x, y - (100 - 9 * i) * u, 7 * u, 0, 1, Math.Max(1.5f, 2.4f * u), Accent.WithAlpha(0.4f + 0.3f * i));
        const string tag = "TRAJECTORY VECTOR";
        float px = 9.5f * u, tw = c.TextWidth(tag, px), ty = y - 76 * u;
        c.Text(tag, x, ty, px, T.Fine, TextAnchor.Center);
        Chevron(x - tw / 2 - 10 * u, ty + px * 0.55f, 5 * u, 1, 0, Math.Max(1.5f, 2.2f * u), Accent);
        Chevron(x + tw / 2 + 10 * u, ty + px * 0.55f, 5 * u, -1, 0, Math.Max(1.5f, 2.2f * u), Accent);
        taken.Add(new Box(x - tw / 2 - 16 * u, ty, tw + 32 * u, px * 1.2f));
        taken.Add(new Box(x - 32 * u, y - 32 * u, 64 * u, 64 * u));
    }

    private void Frame()
    {
        // the border goes round the whole window; a line splits the map from the info strip below it
        var map = view;
        view = full;
        FrameBorder();
        view = map;
        if (full.H > view.H) Fill(new Box(view.X, view.Bottom - Math.Max(1f, u) / 2, view.W, Math.Max(1f, u)), Accent.WithAlpha(0.7f));
    }

    private void FrameBorder() => WindowFrame(c, view, u);

    /// <summary>The cut-corner bezel's corners at size unit u (small, and the top-right's big): 0 when the theme has none.</summary>
    public static float CutSmall(float u) => Chart ? 14 * u : 0;
    public static float CutBig(float u) => Chart ? 34 * u : 0;

    /// <summary>A window's border in the current theme's style (the map window's; the destination view's too), size unit u.</summary>
    public static void WindowFrame(IMapCanvas c, Box view, float u)
    {
        float w = Math.Max(1f, 1.5f * u);
        if (Naval)
        {
            // the chart's chamfered bezel with a gold inner line, gold side bars and a gold strip along the top
            PanelStyle.Chamfer(c, view, 14 * u, 34 * u, w, Accent.WithAlpha(0.9f));
            PanelStyle.Chamfer(c, view.Inflate(-4 * u), 12 * u, 30 * u, Math.Max(1f, 0.8f * u), T.Trim.WithAlpha(0.55f));
            float bw = Math.Max(2f, 2.5f * u), bh = Math.Min(view.H * 0.18f, 60 * u);
            c.Rect(view.X, view.Y + view.H * 0.3f, bw, bh, T.Trim.WithAlpha(0.8f));
            c.Rect(view.X, view.Y + view.H * 0.7f - bh, bw, bh, T.Trim.WithAlpha(0.8f));
            c.Rect(view.X + 22 * u, view.Y, Math.Min(view.W * 0.25f, 70 * u), Math.Max(2f, 2.2f * u), T.Trim);
            return;
        }
        if (T.Style == ThemeStyle.Belter)
        {
            // a heavy orange border with teal notched corners
            float b = Math.Max(2f, 2.4f * u);
            c.Rect(view.X, view.Y, view.W, b, Accent); c.Rect(view.X, view.Bottom - b, view.W, b, Accent);
            c.Rect(view.X, view.Y, b, view.H, Accent); c.Rect(view.Right - b, view.Y, b, view.H, Accent);
            PanelStyle.Brackets(c, new Box(view.X - b, view.Y - b, view.W + 2 * b, view.H + 2 * b), 16 * u, Math.Max(2f, 2.6f * u), T.Trim);
            return;
        }
        if (Chart)
        {
            // a chamfered bezel: a bright inner outline and a dim outer one, the top-right corner cut deepest
            PanelStyle.Chamfer(c, view, 14 * u, 34 * u, w, Accent.WithAlpha(0.9f));
            PanelStyle.Chamfer(c, view.Inflate(-4 * u), 12 * u, 30 * u, Math.Max(1f, 0.8f * u), Accent.WithAlpha(0.35f));
            return;
        }
        if (Proto)
        {
            // a thin cyan border, corner brackets and a tick ruler along the top
            var dim = Accent.WithAlpha(0.45f);
            c.Rect(view.X, view.Y, view.W, 1, dim); c.Rect(view.X, view.Bottom - 1, view.W, 1, dim);
            c.Rect(view.X, view.Y, 1, view.H, dim); c.Rect(view.Right - 1, view.Y, 1, view.H, dim);
            PanelStyle.Brackets(c, view, 16 * u, Math.Max(2f, 2.2f * u), Accent);
            c.Rect(view.X + 22 * u, view.Y, Math.Min(view.W * 0.25f, 70 * u), Math.Max(2f, 2.2f * u), T.Trim);
            return;
        }
        if (T.Hud)
        {
            // a thin dim border with bright corner brackets
            var dim = Accent.WithAlpha(0.35f);
            c.Rect(view.X, view.Y, view.W, 1, dim); c.Rect(view.X, view.Bottom - 1, view.W, 1, dim);
            c.Rect(view.X, view.Y, 1, view.H, dim); c.Rect(view.Right - 1, view.Y, 1, view.H, dim);
            PanelStyle.Brackets(c, view, 18 * u, Math.Max(2f, 2.4f * u), Accent);
            return;
        }
        c.Rect(view.X, view.Y, view.W, w, Accent);
        c.Rect(view.X, view.Bottom - w, view.W, w, Accent);
        c.Rect(view.X, view.Y, w, view.H, Accent);
        c.Rect(view.Right - w, view.Y, w, view.H, Accent);
    }

    /// <summary>Frames the camera on the route (ship and destination), or on the ship, or on the whole system.</summary>
    /// <summary>The grid size of the view round your ship with no route (setting DefaultGridKm).</summary>
    public static double DefaultGridKm = MapSettings.DefaultGridDefault;
    /// <summary>Your ship's icon is the one made from its own blocks, <see cref="OwnShip"/> (setting ShipIconFromShip).</summary>
    public static bool ShipIconFromShip;
    /// <summary>The icon made from the ship you fly (null: none made, the class's drawn icon is used).</summary>
    public static ShipIcons.Shape OwnShip;
    /// <summary>
    /// How far back the pinned map sits for a ship at this speed (m/s): far enough to show about ten minutes of travel
    /// ahead, never closer than the usual ship view and never past the whole system.
    /// </summary>
    public static double SpeedViewDistance(double speed) =>
        Math.Max(ShipViewDistance, Math.Min(6e7, (double.IsNaN(speed) ? 0 : Math.Abs(speed)) * 600));

    /// <summary>Camera distance for that view: the grid is a nice step near distance / 3.5.</summary>
    public static double ShipViewDistance => DefaultGridKm * 1e3 * 3.5;

    /// <summary>Distance → grid step, as the grid draws it.</summary>
    public static double GridStepFor(double distance) => Nice(distance / 3.5);

    public void FrameDefault(bool snap)
    {
        if (Shown != null && Shown.Line.Count > 1) Cam.Frame(Shown.Line.ToArray(), 20e3);
        else if (Snap.HasShip && Dest is V3 d) Cam.Frame(new[] { Snap.ShipPos, d }, 20e3); // the ship and where it is going
        else if (Snap.HasShip) Cam.FlyTo(Snap.ShipPos, ShipViewDistance);
        else Cam.FlyTo(V3.Zero, 6e7);
        if (snap) Cam.Snap();
    }
}
