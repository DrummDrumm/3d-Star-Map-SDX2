using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>
/// Where the side preview window goes: beside Flip and Burn's navigation list, which is a fixed 600 x 500 window in
/// the screen centre (RichHud "high DPI" units: 1 unit = 1 px up to 1080p, scaled up above that).
/// </summary>
public static class SideLayout
{
    public const float FnbListW = 600, FnbListH = 500;

    /// <summary>RichHud's high-DPI scale for a screen height.</summary>
    public static float HudScale(float screenH) => Math.Max(1f, screenH / 1080f);

    /// <summary>The F&amp;B list's screen rectangle.</summary>
    public static Box FnbList(float screenW, float screenH)
    {
        float s = HudScale(screenH);
        return new Box(screenW / 2 - FnbListW * s / 2, screenH / 2 - FnbListH * s / 2, FnbListW * s, FnbListH * s);
    }

    /// <summary>A corner code (TR, TL, BR, BL) from a name like "top right", "tr" or "bottom-left"; null if it isn't one.</summary>
    /// <summary>The next corner clockwise: TR → BR → BL → TL → TR.</summary>
    public static string NextCorner(string c) => c == "TR" ? "BR" : c == "BR" ? "BL" : c == "BL" ? "TL" : "TR";

    public static string Corner(string name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant().Replace("-", " ").Replace("_", " ");
        switch (n)
        {
            case "tr": case "top right": case "topright": case "right top": return "TR";
            case "tl": case "top left": case "topleft": case "left top": return "TL";
            case "br": case "bottom right": case "bottomright": case "right bottom": return "BR";
            case "bl": case "bottom left": case "bottomleft": case "left bottom": return "BL";
        }
        return null;
    }

    /// <summary>
    /// The picture-in-picture window in a corner (TR/TL/BR/BL). scale = size factor (0.5 to 2). The top corners sit below
    /// the bottom corners sit above the toolbar.
    /// </summary>
    public static Box Pip(float screenW, float screenH, float scale, string corner) => Pip(screenW, screenH, scale, corner, -1, -1);

    /// <summary>The same, or at a place of the player's own: fx, fy = its top left as fractions of the display (below 0 = in its corner), kept on the display.</summary>
    public static Box Pip(float screenW, float screenH, float scale, string corner, float fx, float fy)
    {
        float s = Math.Max(0.5f, Math.Min(2f, scale));
        float w = Math.Min(screenW * 0.45f, screenH * 0.36f * s), h = Math.Min(screenH * 0.6f, w * 0.85f);
        if (fx >= 0 && fy >= 0)
            return new Box(Math.Max(0, Math.Min(screenW - w, fx * screenW)), Math.Max(0, Math.Min(screenH - h, fy * screenH)), w, h);
        float margin = screenH * 0.02f;
        bool left = corner == "TL" || corner == "BL", bottom = corner == "BR" || corner == "BL";
        float x = left ? margin : screenW - w - margin;
        float y = bottom ? screenH - h - screenH * 0.14f : screenH * 0.1f;
        return new Box(x, y, w, h);
    }

    /// <summary>The pinned map's size factor that makes it this wide (px), within its limits.</summary>
    public static float PipScale(float screenH, float width) => Math.Max(0.5f, Math.Min(2f, width / Math.Max(1f, screenH * 0.36f)));

    /// <summary>The side window's size factor that makes it this wide (px) on that side of the list, within its limits.</summary>
    public static float WindowScale(float screenW, float screenH, bool left, float width)
    {
        var list = FnbList(screenW, screenH);
        float margin = screenH * 0.022f, gap = screenH * 0.022f;
        float room = left ? list.X - gap - margin : screenW - list.Right - gap - margin;
        return Math.Max(0.5f, Math.Min(1.5f, width / Math.Max(1f, Math.Min(room, screenH * 0.75f))));
    }

    /// <summary>A window of own's size with its top left at fx, fy (fractions of the display), kept on the display.</summary>
    public static Box Placed(Box own, float screenW, float screenH, float fx, float fy) =>
        new Box(Math.Max(0, Math.Min(screenW - own.W, fx * screenW)), Math.Max(0, Math.Min(screenH - own.H, fy * screenH)), own.W, own.H);

    /// <summary>How much of a box other things cover: the summed overlap with each, in square pixels (0 = clear of them all).</summary>
    public static float Covered(Box b, IReadOnlyList<Box> taken)
    {
        float sum = 0;
        if (taken == null) return 0;
        foreach (var t in taken)
        {
            float w = Math.Min(b.Right, t.Right) - Math.Max(b.X, t.X), h = Math.Min(b.Bottom, t.Bottom) - Math.Max(b.Y, t.Y);
            if (w > 0 && h > 0) sum += w * h;
        }
        return sum;
    }

    /// <summary>
    /// The side window clear of what else is drawn on the HUD. Covered where it is, it slides up or down beside the list
    /// to a clear spot, shrinking as far as <see cref="MinFit"/> of its size to find one; the side of the list where it
    /// stays largest wins (its own side on a tie). With no clear spot on either side it stays where less of it is covered.
    /// </summary>
    public static Box Box(float screenW, float screenH, float scale, bool left, float strip, IReadOnlyList<Box> taken) => Box(screenW, screenH, scale, left, (w, h) => strip, taken);

    /// <summary>
    /// The same, with the strip's height asked for each width tried (strip(width, map height)): a narrower window wraps
    /// its key bar over more lines, so the strip of the window as last drawn is not the strip of the one being placed.
    /// Taking last frame's made the window hop between two places every frame.
    /// </summary>
    public static Box Box(float screenW, float screenH, float scale, bool left, Func<float, float, float> strip, IReadOnlyList<Box> taken)
    {
        var own = Box(screenW, screenH, scale, left, strip, 1f);
        if (taken == null || taken.Count == 0 || Covered(own, taken) <= 0) return own;
        Box best = own; float bestFit = 0;
        foreach (bool side in new[] { left, !left })
            for (float fit = 1f; fit >= MinFit - 0.001f; fit -= 0.05f)
            {
                var b = Box(screenW, screenH, scale, side, strip, fit);
                if (!Slide(ref b, taken, screenH)) continue;
                if (fit > bestFit + 0.001f) { bestFit = fit; best = b; }
                break;
            }
        if (bestFit > 0) return best;
        var other = Box(screenW, screenH, scale, !left, strip, 1f);
        return Covered(other, taken) < Covered(own, taken) ? other : own;
    }

    /// <summary>The smallest the side window gets to fit between other panels, as a share of its set size.</summary>
    public const float MinFit = 0.6f;

    /// <summary>Moves a box up or down to the clear spot nearest where it is; false if there is none on screen.</summary>
    private static bool Slide(ref Box b, IReadOnlyList<Box> taken, float screenH)
    {
        if (Covered(b, taken) <= 0) return true;
        float margin = screenH * 0.022f, gap = screenH * 0.01f, at = b.Y, bestY = float.NaN;
        foreach (var t in taken)
            foreach (float y in new[] { t.Bottom + gap, t.Y - gap - b.H })
            {
                if (y < margin || y + b.H > screenH - margin) continue;
                if (Covered(new Box(b.X, y, b.W, b.H), taken) > 0) continue;
                if (float.IsNaN(bestY) || Math.Abs(y - at) < Math.Abs(bestY - at)) bestY = y;
            }
        if (float.IsNaN(bestY)) return false;
        b.Y = bestY;
        return true;
    }

    /// <summary>The side window: right of the list (or left with left = true), its map 70% of the screen tall. scale = user size factor.
    /// strip = the info strip that hangs below the map (MapScene.Strip): the window grows by it, staying centred and on screen.</summary>
    public static Box Box(float screenW, float screenH, float scale, bool left = false, float strip = 0) => Box(screenW, screenH, scale, left, (w, h) => strip, 1f);

    private static Box Box(float screenW, float screenH, float scale, bool left, Func<float, float, float> stripFor, float fit)
    {
        var list = FnbList(screenW, screenH);
        float margin = screenH * 0.022f, gap = screenH * 0.022f;
        float room = left ? list.X - gap - margin : screenW - list.Right - gap - margin;
        float w = Math.Max(240, Math.Min(room, screenH * 0.75f) * Math.Max(0.5f, Math.Min(1.5f, scale)));
        w = Math.Min(w, Math.Max(240, room)) * fit; // (fit: shrunk to sit between other panels)
        float h = Math.Min(screenH * 0.7f, w * 1.15f);
        float x = left ? list.X - gap - w : list.Right + gap;
        float strip = stripFor != null ? stripFor(w, h) : 0;
        h = Math.Min(h + Math.Max(0, strip), screenH - 2 * margin);
        return new Box(x, (screenH - h) / 2, w, h);
    }
}
