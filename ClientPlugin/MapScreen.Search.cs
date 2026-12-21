using System;
using System.Collections.Generic;
using VRage.Input;

namespace SDX2_SystemMap;

/// <summary>
/// The full map's search (Ctrl+F or the SEARCH button): type part of a name, and the worlds, moons, sectors, stations
/// and GPS points that have it are listed. Enter or a click flies the view there; Shift+Enter or Shift+click makes it
/// the destination (with the Route Planner). Up / Down choose, Esc closes the search (a second Esc the map).
/// While it is open the map's letter keys type instead.
/// </summary>
internal sealed partial class MapScreen
{
    private const int SearchMax = 8, QueryMax = 40;
    private bool searchOpen;
    private string query = "";
    private List<MapSearch.Hit> hits = new List<MapSearch.Hit>();
    private int sel;
    private Box searchBox;
    private readonly PanelUi searchUi = new PanelUi();
    private double backAt, searchOpenedAt;

    private void OpenSearch() { searchOpen = true; searchOpenedAt = Plugin.Now; Refind(); }
    private void CloseSearch() { searchOpen = false; searchBox = default; }

    private void Refind()
    {
        hits = MapSearch.Find(query, SidePreview.Snap, SearchMax);
        sel = Math.Max(0, Math.Min(sel, hits.Count - 1));
    }

    /// <summary>The keys while the search is open: typing, Backspace (held: repeats), Up / Down, Enter.</summary>
    private void SearchKeys(IMyInput input)
    {
        bool changed = false;
        foreach (char ch in input.TextInput)
            if (!char.IsControl(ch) && query.Length < QueryMax) { query += ch; changed = true; }
        double now = Plugin.Now;
        if (input.IsNewKeyPressed(MyKeys.Back)) { backAt = now + 0.45; changed |= Backspace(input.IsAnyCtrlKeyPressed()); }
        else if (input.IsKeyPress(MyKeys.Back) && now >= backAt) { backAt = now + 0.05; changed |= Backspace(false); }
        if (changed) { sel = 0; Refind(); }
        if (hits.Count > 0)
        {
            if (input.IsNewKeyPressed(MyKeys.Down)) sel = (sel + 1) % hits.Count;
            if (input.IsNewKeyPressed(MyKeys.Up)) sel = (sel + hits.Count - 1) % hits.Count;
            if (input.IsNewKeyPressed(MyKeys.Enter)) Go(hits[sel], input.IsAnyShiftKeyPressed());
        }
    }

    /// <summary>One character off the end (with Ctrl: the whole text).</summary>
    private bool Backspace(bool all)
    {
        if (query.Length == 0) return false;
        query = all ? "" : query.Substring(0, query.Length - 1);
        return true;
    }

    /// <summary>The view goes to the place (the search closes); dest: it becomes the route's destination instead.</summary>
    private void Go(MapSearch.Hit h, bool dest)
    {
        if (dest && PlannerLink.Loaded) { Toast(RoutePicks.SetDestination(h.Name, h.Kind, h.Pos)); CloseSearch(); return; }
        follow = false;
        scene.Cam.FlyTo(h.Pos, h.View);
        Toast(h.Name + " (" + h.Kind + ")");
        CloseSearch();
    }

    /// <summary>The search box under the title bar, its results below it; sets searchBox.</summary>
    private void DrawSearch(Box box, float mx, float my, IMyInput input)
    {
        if (!searchOpen) { searchBox = default; return; }
        var th = MapTheme.Current;
        bool focus = HasFocus && !padMode && input != null;
        searchUi.Input(canvas, mx, my, focus && input.IsLeftMousePressed(), focus && input.IsNewLeftMousePressed(), focus && input.IsNewLeftMouseReleased());
        float px = Math.Max(14f, box.H / 52f), pad = px * 0.8f, w = Math.Min(box.W * 0.4f, px * 30), rowH = px * 1.9f;
        float x = box.X + (box.W - w) / 2, y = Math.Max(scene.TitleBottom, showStrip.Bottom) + px * 0.8f;
        int rows = Math.Max(1, hits.Count);
        var b = new Box(x, y, w, PanelStyle.HeaderH(px) + rowH + pad * 0.5f + rows * rowH + pad * 1.6f + px * 1.2f);
        searchBox = b;
        PanelStyle.Frame(canvas, b, px / 12f, px, "SEARCH", "ESC CLOSE", th.ApPanel);
        float cy = b.Y + PanelStyle.HeaderH(px);
        // the text line, with a blinking caret
        canvas.Rect(x + pad, cy, w - pad * 2, rowH, th.Bg.WithAlpha(0.6f));
        bool blink = ((int)((Plugin.Now - searchOpenedAt) * 2)) % 2 == 0;
        string shown = query.Length == 0 ? "Type a name" : query;
        canvas.Text(shown, x + pad * 1.5f, cy + rowH * 0.22f, px, query.Length == 0 ? th.ApDim : th.ApText);
        if (blink) canvas.Rect(x + pad * 1.5f + (query.Length == 0 ? 0 : canvas.TextWidth(query, px)) + 2, cy + rowH * 0.15f, Math.Max(1.5f, px / 9f), rowH * 0.7f, th.Accent);
        cy += rowH + pad * 0.5f;
        if (hits.Count == 0)
            canvas.Text(query.Length == 0 ? "Worlds, moons, sectors, stations and GPS points" : "Nothing called that", x + pad, cy + rowH * 0.22f, px * 0.9f, th.ApDim);
        var ship = SidePreview.Snap.HasShip ? SidePreview.Snap.ShipPos : (V3?)null;
        for (int i = 0; i < hits.Count; i++)
        {
            var h = hits[i];
            var r = new Box(x + pad, cy + i * rowH, w - pad * 2, rowH * 0.92f);
            bool over = searchUi.Over(r);
            if (over && searchUi.Pressed) sel = i;
            canvas.Rect(r.X, r.Y, r.W, r.H, i == sel ? th.Accent.WithAlpha(0.28f) : over ? th.Accent.WithAlpha(0.14f) : th.Bg.WithAlpha(0.25f));
            canvas.Text(MapScene.ShortName(h.Name), r.X + pad * 0.6f, r.Y + r.H * 0.2f, px, th.ApText);
            string right = h.Kind + (ship is V3 s ? "  " + Fmt.Dist(V3.Distance(s, h.Pos)) : "");
            canvas.Text(right, r.Right - pad * 0.6f, r.Y + r.H * 0.24f, px * 0.85f, th.ApDim, TextAnchor.Right);
            if (over && searchUi.Released) { Go(h, input != null && input.IsAnyShiftKeyPressed()); return; }
        }
        string keys = "Enter: go" + (PlannerLink.Active ? "   Shift+Enter or Shift+click: destination" : "") + "   Up / Down: choose";
        canvas.Text(keys, x + pad, b.Bottom - pad * 0.6f - px * 1.0f, px * 0.8f, th.ApDim);
    }
}
