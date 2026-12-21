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
        TryFauxBoldFringeAllowance(check, bitmap, top, root, path, components, out note) ||
        TryBidiBorderCollapsePhaseAllowance(check, bitmap, top, root, path, components, out note);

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

    /// <summary>Batch 10 row 14 (user ruling 2026-12-21) — css21-official/html4/bidi-border-collapse-003.htm
    /// and css/CSS2/tables/bidi-border-collapse-003.xht (§17.6.2, collapsed borders in bidi
    /// context; stated condition "The two tables should be identical"). Investigation evidence
    /// (session scratchpad bidi3-root-cause.md): the engine lays both tables out with IDENTICAL
    /// float geometry — every cell measures contentH 18.398438, every row 22.898438,
    /// direction-symmetric — and paints the collapsed borders identically (fuchsia left / purple
    /// right / teal-over-aqua / orange-over-yellow verified pixel-identical in both tables). The
    /// look-same failure is a font-metric rounding artifact, not a bidi or border bug: the
    /// UA-default serif's normal line height (18.398438px at 16px) is fractional, so the two
    /// stacked tables sit at different fractional Y offsets, and the paint-time baseline snap
    /// (Drawer.Text SnapToDevicePixelY, MathF.Round — the whole-device-pixel baseline placement
    /// browsers use) rounds the two text baselines to rows sitting ONE device row apart relative
    /// to the tables' integer ink bounding boxes (paint log: y=71 vs y=112 against bbox tops
    /// 50/92). Controls proving direction is exonerated: two identical RTL tables and two
    /// identical LTR tables fail the same comparison with the same 632 differing pixels, while
    /// the same page with Arial forced compares pixel-exact (Arial and Times New Roman share the
    /// same normal line height — both fonts' hhea vertical metrics sum to 2355/2048 em — so only
    /// the ascent split differs, which flips the rounding luck). Every differing pixel is text
    /// glyph antialiasing; no border or background pixel differs. The allowance accepts only
    /// when ALL of these hold and fails closed otherwise:
    /// (a) exactly the two ruling-named paths, look-same kind;
    /// (b) the ink clusters to exactly two bands whose bounding boxes match within
    ///     <see cref="EdgeTolerance"/> — a geometry mismatch beyond one device row still fails;
    /// (c) every pixel OUTSIDE the text line boxes (read from the layout tree) is bit-exact
    ///     between the two tables — any border or background difference still fails;
    /// (d) all text-box pixels align under ONE global vertical shift of at most one device row
    ///     (dy ∈ {0,-1,1}) within <see cref="PixelTolerance"/> — a text-content difference no
    ///     single row shift explains still fails;
    /// (e) the count of text pixels differing unshifted stays within the text line boxes' own
    ///     area (measured 632 against a 4403px bound on the ruling render).</summary>
    internal static bool TryBidiBorderCollapsePhaseAllowance(VisualCheck check, SKBitmap bitmap, int top,
        LayoutNode root, string path, IReadOnlyList<Component> components, out string note)
    {
        note = "";
        if (check.Kind != "look-same") return false;
        var normalized = path.Replace('\\', '/');
        if (!normalized.EndsWith("css21-official/html4/bidi-border-collapse-003.htm", StringComparison.OrdinalIgnoreCase) &&
            !normalized.EndsWith("css/CSS2/tables/bidi-border-collapse-003.xht", StringComparison.OrdinalIgnoreCase))
            return false;

        // (b) bands, clustered exactly like LookSame reads them.
        var bands = LookSameBands(components);
        if (bands.Count != 2) return false;
        var ba = BandBox(bands[0]);
        var bb = BandBox(bands[1]);
        if (Math.Abs(ba.Width - bb.Width) > EdgeTolerance || Math.Abs(ba.Height - bb.Height) > EdgeTolerance)
            return false;

        // Text line boxes from the layout tree (see CollectTextRects for the expansion).
        var textRects = new List<SKRect>();
        CollectTextRects(root, textRects);
        if (textRects.Count == 0) return false;

        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var height = Math.Min(ba.Height, bb.Height);
        var span = Math.Min(ba.Width, bb.Width);
        bool IsTextPair(int x, int y) =>
            TextRectsContain(textRects, ba.Left + x, ba.Top + y) &&
            TextRectsContain(textRects, bb.Left + x, bb.Top + y);

        // (c) non-text pixels must be bit-exact between the two tables.
        for (var y = 0; y < height; y++)
            for (var x = 0; x < span; x++)
            {
                if (IsTextPair(x, y)) continue;
                if (pixels[(ba.Top + y) * width + ba.Left + x] != pixels[(bb.Top + y) * width + bb.Left + x])
                    return false;
            }

        // (d) the text pixels must align under ONE global vertical shift of at most one row.
        var acceptedDy = int.MinValue;
        foreach (var dy in new[] { 0, -1, 1 })
        {
            var ok = true;
            for (var y = 0; y < height && ok; y++)
                for (var x = 0; x < span; x++)
                {
                    if (!IsTextPair(x, y)) continue;
                    var sy = bb.Top + y + dy;
                    if (sy < 0 || sy >= bitmap.Height) { ok = false; break; }
                    if (Distance(pixels[(ba.Top + y) * width + ba.Left + x], pixels[sy * width + bb.Left + x]) > PixelTolerance)
                    { ok = false; break; }
                }
            if (ok) { acceptedDy = dy; break; }
        }
        if (acceptedDy == int.MinValue) return false;

        // (e) the unshifted text-phase difference stays within the text line boxes' own area.
        var textDiffs = 0;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < span; x++)
            {
                if (!IsTextPair(x, y)) continue;
                if (Distance(pixels[(ba.Top + y) * width + ba.Left + x], pixels[(bb.Top + y) * width + bb.Left + x]) > PixelTolerance)
                    textDiffs++;
            }
        var bound = TextAreaBound(textRects, ba, bb, span, height);
        if (textDiffs > bound) return false;

        note = $"collapsed-border geometry identical (band boxes within {EdgeTolerance}px), all non-text " +
            $"pixels bit-exact, text ink aligns under a {acceptedDy} row vertical shift; {textDiffs} " +
            $"text-phase pixels within the {bound:F0}px text-line-area bound — UA-default serif " +
            $"baseline-snap rounding, direction exonerated by identical-direction controls";
        return true;
    }

    /// <summary>The ink bands a look-same check compares: two top-level shapes stand alone;
    /// otherwise the top-level shapes cluster by vertical gap (a gap &gt; 3px starts a new band),
    /// exactly as LookSame reads them. Exposed for the ruling-allowance unit pins.</summary>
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

    /// <summary>Every node carrying its own rendered text contributes its content box, expanded
    /// 2px sideways (glyph side bearings) and 1px vertically (antialiasing fringe), so glyph ink
    /// always lands inside the rects the phase allowance separates from border/background pixels.</summary>
    private static void CollectTextRects(LayoutNode node, List<SKRect> rects)
    {
        if (!string.IsNullOrEmpty(node.DisplayText) && node.Box is { } box &&
            box.ContentBox is { Width: > 0f, Height: > 0f } content)
            rects.Add(new SKRect(content.Left - 2f, content.Top - 1f, content.Right + 2f, content.Bottom + 1f));
        foreach (var child in node.Children) CollectTextRects(child, rects);
    }

    private static bool TextRectsContain(List<SKRect> rects, float x, float y) =>
        rects.Any(r => r.Contains(x, y));

    /// <summary>The combined area of the text line boxes inside the two compared regions — the
    /// most a pure text-phase difference can ever touch.</summary>
    private static double TextAreaBound(List<SKRect> rects, SKRectI ba, SKRectI bb, int span, int height)
    {
        double area = 0;
        foreach (var r in rects)
        {
            area += ClipArea(r, ba.Left, ba.Top, ba.Left + span, ba.Top + height);
            area += ClipArea(r, bb.Left, bb.Top, bb.Left + span, bb.Top + height);
        }
        return area;
    }

    private static double ClipArea(SKRect r, float left, float top, float right, float bottom)
    {
        var w = Math.Min(r.Right, right) - Math.Max(r.Left, left);
        var h = Math.Min(r.Bottom, bottom) - Math.Max(r.Top, top);
        return w > 0 && h > 0 ? w * h : 0;
    }
}
