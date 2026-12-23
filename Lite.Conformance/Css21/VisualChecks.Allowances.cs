using Lite.Extensions;
using Lite.Models;
using Lite.Rendering;
using SkiaSharp;

namespace Lite.Conformance.Css21;

/// <summary>Ruling-recorded judging allowances (docs/css21-phase6/rulings-batch10.md). Each
/// allowance is scoped to the exact case path its ruling names and fails closed: when any gate
/// does not hold, the stated check's own verdict stands.</summary>
internal static partial class VisualChecks
{
    /// <summary>Routes a failed stated check through the ruling-recorded allowances.</summary>
    internal static bool TryRulingAllowance(VisualCheck check, SKBitmap bitmap, int top, LayoutNode root,
        string path, IReadOnlyList<Component> components, out string note) =>
        TryFauxBoldFringeAllowance(check, bitmap, top, root, path, components, out note);

    /// <summary>Batch 10 row 3 — css/CSS2/fonts/font-weight-016.xht (§15.6, font-boldness):
    /// 'font-weight: 600' needs a bold face; Ahem ships one, so Skia synthesises the bold by
    /// widening the glyph ink symmetrically. The white .overlap box covers the normal-weight
    /// red run exactly, so the bold green run peeks out as a thin U-shaped fringe (measured:
    /// one device column on each side plus the bottom row) instead of the single narrow
    /// vertical line the 2012-era reference browsers painted. The ruling accepts the render
    /// when all of these hold:
    /// (a) the covered red ink reads 0 px — no saturated red-hue pixel anywhere in the render;
    /// (b) exactly one red own-text run exists in the layout tree, and every green component's
    ///     bbox fits within that run's ink dimensions + 2 device columns per side (a size
    ///     match: the two runs sit on different lines, so position is not compared);
    /// (c) the green pixels form a thin symmetric frame — every ink pixel of the component
    ///     within 2 columns/rows of its bbox's left/right/bottom edge, the left and right
    ///     slivers equally wide, no ink inside the frame — and every component below the
    ///     instructions is green (stray ink of any other colour fails closed).</summary>
    private static bool TryFauxBoldFringeAllowance(VisualCheck check, SKBitmap bitmap, int top,
        LayoutNode root, string path, IReadOnlyList<Component> components, out string note)
    {
        note = "";
        if (check.Kind != "solid-line" || check.Color != "green") return false;
        if (!path.Replace('\\', '/').EndsWith("css/CSS2/fonts/font-weight-016.xht",
                StringComparison.OrdinalIgnoreCase))
            return false;

        int width = bitmap.Width, height = bitmap.Height;
        var pixels = bitmap.Pixels;

        // (a) The covered red ink reads 0 px.
        var redPixels = 0;
        for (var i = 0; i < pixels.Length; i++)
            if (IsHueInk(pixels[i], "red")) redPixels++;
        if (redPixels > 0) return false;

        // (b) The covered run's ink dimensions, from the layout tree; an ambiguous reference
        // (not exactly one red own-text run) fails closed.
        var runs = RedOwnTextRuns(root);
        if (runs.Count != 1) return false;
        var maxW = (int)Math.Ceiling(runs[0].W) + 4; // ≤ 2 device columns per side
        var maxH = (int)Math.Ceiling(runs[0].H) + 4;

        // Every component below the instructions must be green ink.
        if (components.Count == 0) return false;
        foreach (var c in components)
            if (!IsHueInk(c.Color, "green")) return false;

        // The region background, as Components() computes it (dominant colour below `top`).
        var counts = new Dictionary<uint, int>();
        for (var y = top; y < height; y++)
        for (var x = 0; x < width; x++)
            counts[(uint)pixels[y * width + x]] = counts.GetValueOrDefault((uint)pixels[y * width + x]) + 1;
        var background = counts.Count == 0 ? SKColors.White : (SKColor)counts.MaxBy(kv => kv.Value).Key;

        foreach (var c in components)
        {
            // Component Right/Bottom are exclusive; work in inclusive pixel coordinates.
            int l = c.Left, t = c.Top, r = c.Right - 1, b = c.Bottom - 1;
            if (r - l + 1 > maxW || b - t + 1 > maxH) return false;
            var ink = new List<(int X, int Y)>();
            for (var y = Math.Max(t, top); y <= b && y < height; y++)
            for (var x = Math.Max(l, 0); x <= r && x < width; x++)
            {
                var px = pixels[y * width + x];
                if (Distance(px, background) <= InkThreshold) continue;
                if (!IsHueInk(px, "green")) return false; // stray non-green ink inside the frame
                ink.Add((x, y));
            }
            if (ink.Count == 0) return false;
            // (c) Thin frame: every pixel hugs the left/right/bottom bbox edge (≤ 2 px) …
            foreach (var (x, y) in ink)
                if (x - l > 2 && r - x > 2 && b - y > 2) return false;
            // … and the left/right slivers are equally wide (columns carrying ink above the
            // bottom band), so the extension is symmetric, not a one-sided spill.
            var leftCols = SliverColumns(ink, l, Math.Min(l + 2, r), b - 3);
            var rightCols = SliverColumns(ink, Math.Max(r - 2, l), r, b - 3);
            if (leftCols == 0 || leftCols != rightCols) return false;
        }
        note = $"covered red run {(int)Math.Ceiling(runs[0].W)}x{(int)Math.Ceiling(runs[0].H)} reads 0 px; " +
            $"{components.Count} green component(s) within +2 device columns per side, symmetric thin frame";
        return true;
    }

    /// <summary>Saturated ink of the stated hue: <see cref="ShadeOf"/> alone reads achromatic
    /// pixels as every hue (HueDistance returns 0 below saturation 0.08), so the channel-spread
    /// guard keeps grays, blacks and whites out of the colour gates.</summary>
    private static bool IsHueInk(SKColor c, string name) => ChannelSpread(c) >= 48 && ShadeOf(name, c);

    /// <summary>How many columns in [from, to] carry ink at or above <paramref name="aboveBottom"/>
    /// (i.e. outside the bottom band) — the width of a side sliver.</summary>
    private static int SliverColumns(List<(int X, int Y)> ink, int from, int to, int aboveBottom)
    {
        var cols = 0;
        for (var x = from; x <= to; x++)
            if (ink.Any(p => p.X == x && p.Y <= aboveBottom)) cols++;
        return cols;
    }

    /// <summary>The red own-text runs of the layout tree (a block's folded text, OwnTextWidth set
    /// at layout) with their ink dimensions: the run's advance width and its content-box height.</summary>
    private static List<(float W, float H)> RedOwnTextRuns(LayoutNode root)
    {
        var runs = new List<(float, float)>();
        void Walk(LayoutNode node)
        {
            if (node.OwnTextWidth > 0f && !string.IsNullOrEmpty(node.DisplayText) &&
                node.Style is { } style &&
                IsHueInk(SvgRenderer.ParseColor(style.GetPropertyValueSafe("color")), "red"))
            {
                var h = node.Box.ContentBox.Height;
                runs.Add((node.OwnTextWidth, h > 0f ? h : node.GetFontSize()));
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return runs;
    }

    /// <summary>The ink bands a look-same check compares: two top-level shapes stand alone;
    /// otherwise the top-level shapes cluster by vertical gap (a gap &gt; 3px starts a new band),
    /// exactly as LookSame reads them. Exposed for the unit pins.</summary>
    internal static List<List<Component>> LookSameBands(IReadOnlyList<Component> components)
    {
        var shapes = TopLevel(components.ToList());
        if (shapes.Count == 2) return [[shapes[0]], [shapes[1]]];
        var ordered = shapes.OrderBy(s => s.Top).ThenBy(s => s.Left).ToList();
        var bands = new List<List<Component>>();
        foreach (var s in ordered)
        {
            if (bands.Count == 0) { bands.Add([s]); continue; }
            var band = bands[^1];
            if (s.Top - band.Max(b => b.Bottom) > 3) bands.Add([s]);
            else band.Add(s);
        }
        return bands;
    }

    /// <summary>The bounding box of one band (right/bottom exclusive, like <see cref="Component"/>).</summary>
    internal static SKRectI BandBox(IReadOnlyList<Component> band) => new(
        band.Min(s => s.Left), band.Min(s => s.Top), band.Max(s => s.Right), band.Max(s => s.Bottom));
}
