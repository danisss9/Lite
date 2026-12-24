using Lite.Extensions;
using Lite.Interaction;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Lite.Rendering;
using SkiaSharp;

namespace Lite;

internal static partial class Drawer
{
    /// <summary>§17.5.1 layers 2 and 3: column-group, then column backgrounds, over the
    /// table's background and under the row groups, rows and cells (which paint as children).
    /// Columns generate no box of their own (display maps to none), so they paint from here.</summary>
    private static void PaintColumnBackgrounds(SKCanvas canvas, LayoutNode table)
    {
        void Paint(LayoutNode n)
        {
            if (n.GetVisibility() != Visibility.Visible) return;
            // §17.5.1, separated borders model: a column/group background covers exactly the
            // cells originating in it (border-spacing gaps stay on the table's layer), while a
            // collapsed table's columns paint their full band on the grid lines.
            var cellArea = TableEngine.TryGetCellAreaBackgrounds(table, n, out var rects) ? rects : null;
            if (cellArea is null && (n.Box.ContentBox.Width <= 0 || n.Box.ContentBox.Height <= 0)) return;
            var color = n.GetBackgroundColor();
            if (color.Alpha > 0)
            {
                using var paint = new SKPaint { Color = color };
                if (cellArea is not null)
                    foreach (var rect in cellArea) canvas.DrawRect(rect, paint);
                else
                    canvas.DrawRect(n.Box.ContentBox, paint);
            }
            if (cellArea is not null)
            {
                canvas.Save();
                using var clipPath = new SKPath();
                foreach (var rect in cellArea) clipPath.AddRect(rect);
                canvas.ClipPath(clipPath);
                DrawBackgroundImage(canvas, n, n.Box, Bounds(cellArea));
                canvas.Restore();
            }
            else
                DrawBackgroundImage(canvas, n, n.Box);
        }
        foreach (var group in table.Children.Where(TableEngine.IsColumnGroup)) Paint(group);
        foreach (var child in table.Children)
        {
            if (TableEngine.IsColumn(child)) Paint(child);
            else if (TableEngine.IsColumnGroup(child))
                foreach (var col in child.Children.Where(TableEngine.IsColumn)) Paint(col);
        }
    }

    /// <summary>The rectangle around a layer's cell areas: §17.5.1, a cell that spans outside its
    /// row or column takes the layer's image along, still positioned against the layer's box.</summary>
    private static SKRect Bounds(IReadOnlyList<SKRect> areas) => areas.Aggregate(SKRect.Empty, (all, area) => all.IsEmpty ? area : SKRect.Union(all, area));

    // ---- Linear gradient ----

    /// <summary>Paints a gradient as the background image it is: 'background-size' sizes one tile,
    /// which is placed and repeated like a url() image's (CSS Backgrounds 3 §3).
    /// <paramref name="paintArea"/> overrides where it paints, as for a url() image; by default
    /// that is the canvas for the root element and the border box for any other.</summary>
    private static void DrawLinearGradient(SKCanvas canvas, BoxDimensions box, LayoutNode node, LinearGradient gradient,
        SKRect? paintArea = null)
    {
        paintArea ??= CanvasPaintArea(node);
        var clipArea = paintArea ?? box.BorderBox;
        var area = BackgroundPositioningArea(node, box.PaddingBox);

        // A gradient has no dimensions or ratio of its own (CSS Images 3 §3), so an 'auto'
        // component, 'cover' and 'contain' all take the positioning area's (§5.3).
        using var _ = CssUnits.ForFont(node);
        var fontSize = node.GetFontSize();
        var (sizeW, sizeH) = node.GetBackgroundSize(gradient.Layer);
        float Side(string size, float total) =>
            size is "auto" or "cover" or "contain" ? total : ResolveBgDimension(size, total, fontSize);
        var tileW = Side(sizeW, area.Width);
        var tileH = Side(sizeH, area.Height);
        if (!(tileW > 0f && tileH > 0f)) return;
        (tileW, tileH) = (MathF.Max(tileW, MinTile), MathF.Max(tileH, MinTile));

        using var shader = LinearGradientShader(gradient, tileW, tileH);
        using var paint = new SKPaint { Shader = shader };
        var tile = new SKRect(0f, 0f, tileW, tileH);
        PaintBackgroundTiles(canvas, node, area, clipArea, rounded: paintArea is null, tileW, tileH, fontSize, gradient.Layer,
            dest =>
            {
                canvas.Save();
                canvas.Translate(dest.Left, dest.Top);
                canvas.DrawRect(tile, paint);
                canvas.Restore();
            });
    }

    /// <summary>The shader of one <paramref name="w"/> × <paramref name="h"/> gradient tile with its
    /// top left corner at the origin.</summary>
    private static SKShader LinearGradientShader(LinearGradient gradient, float w, float h)
    {
        var cx = w / 2f;
        var cy = h / 2f;

        // Convert CSS angle to radians (CSS 0deg = to top, clockwise)
        var rad = (float)((gradient.AngleDeg - 90) * Math.PI / 180.0);
        // Gradient line length: project the box diagonal onto the gradient direction
        var diagLen = (float)(Math.Abs(w * Math.Cos(rad)) + Math.Abs(h * Math.Sin(rad))) / 2f;

        var startX = cx - diagLen * (float)Math.Cos(rad);
        var startY = cy - diagLen * (float)Math.Sin(rad);
        var endX = cx + diagLen * (float)Math.Cos(rad);
        var endY = cy + diagLen * (float)Math.Sin(rad);

        var count = gradient.Stops.Count;
        var colors = new SKColor[count];
        for (var i = 0; i < count; i++) colors[i] = gradient.Stops[i].Color;
        var positions = ResolveStopPositions(gradient, 2f * diagLen);

        // Skia takes stop offsets in [0, 1] of the start→end segment; stops before the start or
        // past the end move the segment's ends instead.
        float first = positions[0], last = positions[^1];
        if ((first < 0f || last > 1f) && last > first)
        {
            float sx = startX, sy = startY, dx = endX - startX, dy = endY - startY;
            startX = sx + dx * first; startY = sy + dy * first;
            endX = sx + dx * last; endY = sy + dy * last;
            for (var i = 0; i < count; i++) positions[i] = (positions[i] - first) / (last - first);
        }

        return SKShader.CreateLinearGradient(
            new SKPoint(startX, startY),
            new SKPoint(endX, endY),
            colors,
            positions,
            SKShaderTileMode.Clamp);
    }

    /// <summary>CSS Images 3 §3.4.3, color stop "fixup": a length position is a fraction of the
    /// gradient line (<paramref name="lineLength"/> long); a first or last stop without a position
    /// sits at 0% or 100%; a position below an earlier one is raised to it (equal positions make a
    /// hard edge: "red 30px, green 30px"); a run of stops without positions spreads evenly
    /// between the positioned stops around it. Lengths used to be dropped and every unpositioned
    /// stop spread over the whole line, so hard stops blurred into ramps
    /// (floats-clear/clear-on-replaced-element).</summary>
    internal static float[] ResolveStopPositions(LinearGradient gradient, float lineLength)
    {
        var count = gradient.Stops.Count;
        var resolved = new float?[count];
        for (var i = 0; i < count; i++)
        {
            var (_, fraction, pixels) = gradient.Stops[i];
            resolved[i] = fraction ?? (pixels is { } px && lineLength > 0f ? px / lineLength : null);
        }
        resolved[0] ??= 0f;
        if (count > 1) resolved[^1] ??= 1f;
        var maxSoFar = resolved[0]!.Value;
        for (var i = 1; i < count; i++)
            if (resolved[i] is { } p) resolved[i] = maxSoFar = Math.Max(p, maxSoFar);

        var positions = new float[count];
        for (var i = 0; i < count; )
        {
            if (resolved[i] is { } p) { positions[i] = p; i++; continue; }
            var runEnd = i;
            while (resolved[runEnd] is null) runEnd++;
            float from = positions[i - 1], to = resolved[runEnd]!.Value;
            var steps = runEnd - i + 1;
            for (var k = i; k < runEnd; k++) positions[k] = from + (to - from) * (k - i + 1) / steps;
            i = runEnd;
        }
        return positions;
    }

    // ---- Background image ----

    private static void DrawBackgroundImage(SKCanvas canvas, LayoutNode node, BoxDimensions box) =>
        DrawBackgroundImage(canvas, node, box, CanvasPaintArea(node));

    /// <summary>Where the root element's background paints, or null for any other element.</summary>
    private static SKRect? CanvasPaintArea(LayoutNode node) => ReferenceEquals(node, _canvasRoot) ? _canvasArea : null;

    /// <summary>This frame's root element and the canvas it covers (§14.2: the root's
    /// background — its own, or the body's propagated one — covers the entire canvas).</summary>
    private static LayoutNode? _canvasRoot;
    private static SKRect _canvasArea;

    /// <summary><paramref name="paintArea"/> overrides where the image paints (and repeats):
    /// the canvas background (§14.2) is positioned against the root box but "covers the entire
    /// canvas", so it paints over the whole page, not just the root's border box. Otherwise
    /// §14.2 positions the image against the padding box and clips/tiles it to the border box.</summary>
    private static void DrawBackgroundImage(SKCanvas canvas, LayoutNode node, BoxDimensions box, SKRect? paintArea) =>
        DrawBackgroundImageIn(canvas, node, box.PaddingBox, paintArea, box.BorderBox);

    /// <summary>Paints an element's background image against an explicit positioning area —
    /// the padding box of a box, or the content area of one inline fragment (§14.2: an inline
    /// box's background covers the content area the line assembled, not its line-height
    /// fragment box). <paramref name="borderBox"/> is the box's border area, which clips and
    /// bounds tiling per §14.2 ("the background of the content, padding and border areas of a
    /// box") while <paramref name="paddingBox"/> stays the positioning origin.</summary>
    internal static void DrawBackgroundImageIn(SKCanvas canvas, LayoutNode node, SKRect paddingBox,
        SKRect? paintArea = null, SKRect? borderBox = null)
    {
        var imageUrl = node.GetBackgroundImage();
        if (imageUrl == null) return;
        var bitmap = ResourceLoader.FetchImage(imageUrl, node.DocumentState?.BaseUrl, node.DocumentState?.Session);
        // An SVG image has no raster size of its own: it is sized against the positioning area
        // below and rasterized at that size.
        var vector = bitmap is null
            ? ResourceLoader.FetchSvgImage(imageUrl, node.DocumentState?.BaseUrl, node.DocumentState?.Session)
            : null;
        if (bitmap == null && vector == null) return;

        var (sizeW, sizeH) = node.GetBackgroundSize();
        var clipArea = paintArea ?? borderBox ?? paddingBox;
        var area = BackgroundPositioningArea(node, paddingBox);

        // Resolve image draw size and position in the element's font scope so 'ex' uses the
        // font's measured x-height rather than the unscoped 0.5em fallback (CSS 2.1 §4.3.2, §14.2.1).
        using var _ = CssUnits.ForFont(node);
        float fontSize = node.GetFontSize();
        float drawW, drawH;
        if (vector is not null)
        {
            (drawW, drawH) = VectorDrawSize(vector, sizeW, sizeH, area, fontSize);
            if (drawW <= 0 || drawH <= 0) return;
            bitmap = vector.Rasterize(drawW, drawH);
        }
        else if (sizeW == "cover" || sizeW == "contain")
        {
            var scaleX = area.Width / bitmap!.Width;
            var scaleY = area.Height / bitmap.Height;
            var scale = sizeW == "cover" ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
            drawW = bitmap.Width * scale;
            drawH = bitmap.Height * scale;
        }
        else
        {
            drawW = sizeW != "auto" ? ResolveBgDimension(sizeW, area.Width, fontSize) : bitmap!.Width;
            drawH = sizeH != "auto" ? ResolveBgDimension(sizeH, area.Height, fontSize) : bitmap!.Height;
        }
        if (bitmap is null) return;

        PaintBackgroundTiles(canvas, node, area, clipArea, rounded: paintArea is null, drawW, drawH, fontSize, layer: 0,
            dest => canvas.DrawBitmap(bitmap, dest));
    }

    /// <summary>The area a background image is positioned against and sized by: the padding box, or
    /// for <c>background-attachment: fixed</c> the viewport (in document
    /// coordinates the canvas is translated by -scrollY, so the viewport's top-left sits at
    /// y = scrollY; the accumulated SCROLLABLE-BOX scroll offsets shift the viewport back
    /// down in local space, and a fixed background must compensate them — CSS 2.1 §14.2.1:
    /// scrolling any ancestor box does not move the image). The painted background is still
    /// clipped to the element's box, but its placement is independent of where the
    /// element scrolled to.</summary>
    private static SKRect BackgroundPositioningArea(LayoutNode node, SKRect paddingBox) => node.IsBackgroundFixed()
        ? new SKRect(_bgFixedScrollX, _viewportScrollY + _bgFixedScrollY,
                     _bgFixedScrollX + _viewportWidth, _viewportScrollY + _bgFixedScrollY + _viewportHeight)
        : paddingBox;

    /// <summary>The smallest side of a tile, in px: a size that is not zero never rounds down to
    /// zero (CSS Backgrounds 3 §3.9), and 'background-size: 0.01px' would repeat without end.</summary>
    private const float MinTile = 1f;

    /// <summary>Places a <paramref name="drawW"/> × <paramref name="drawH"/> image by
    /// 'background-position' in <paramref name="area"/> and repeats it by 'background-repeat' over
    /// <paramref name="clipArea"/>, which clips it (to the element's rounded corners when
    /// <paramref name="rounded"/>). Runs in the element's font scope.</summary>
    private static void PaintBackgroundTiles(SKCanvas canvas, LayoutNode node, SKRect area, SKRect clipArea, bool rounded,
        float drawW, float drawH, float fontSize, int layer, Action<SKRect> drawTile)
    {
        var repeat = node.GetBackgroundRepeat(layer);
        var (posX, posY) = node.GetBackgroundPosition(layer);
        (drawW, drawH) = (MathF.Max(drawW, MinTile), MathF.Max(drawH, MinTile));

        // Resolve position
        float offX = ResolveBgPosition(posX, area.Width, drawW, fontSize);
        float offY = ResolveBgPosition(posY, area.Height, drawH, fontSize);

        canvas.Save();
        var (rx, ry) = rounded ? node.GetBorderRadius(clipArea.Width, clipArea.Height) : (0f, 0f);
        if (rx > 0 || ry > 0)
            canvas.ClipRoundRect(new SKRoundRect(clipArea, rx, ry), antialias: true);
        else
            canvas.ClipRect(clipArea);

        bool repeatX = repeat is "repeat" or "repeat-x";
        bool repeatY = repeat is "repeat" or "repeat-y";

        // Repeated tiles cover the painted area: the box's border box (§14.2) or, for the
        // canvas background, the whole page.
        var tiled = clipArea;
        float startX = repeatX ? area.Left + offX - (float)Math.Ceiling((area.Left + offX - tiled.Left) / drawW) * drawW : area.Left + offX;
        float startY = repeatY ? area.Top + offY - (float)Math.Ceiling((area.Top + offY - tiled.Top) / drawH) * drawH : area.Top + offY;
        float endX = repeatX ? tiled.Right : startX + drawW;
        float endY = repeatY ? tiled.Bottom : startY + drawH;

        for (float py = startY; py < endY; py += drawH)
        {
            for (float px = startX; px < endX; px += drawW)
            {
                drawTile(new SKRect(px, py, px + drawW, py + drawH));
                if (!repeatX) break;
            }
            if (!repeatY) break;
        }

        canvas.Restore();
    }

    /// <summary>The size an SVG background image paints at. CSS 2.1 §14.2.1 places the image
    /// in the background positioning area; an image without intrinsic dimensions takes its
    /// size from that area, by CSS Images 3 §5.3's default sizing algorithm (the default object
    /// size is the positioning area), and <c>cover</c>/<c>contain</c> scale its intrinsic
    /// ratio to the area (css3-background §3.9).</summary>
    private static (float Width, float Height) VectorDrawSize(Lite.Media.SvgImage image, string sizeW, string sizeH,
        SKRect area, float fontSize)
    {
        if (sizeW is "cover" or "contain")
        {
            if (image.Ratio is not { } ratio) return (area.Width, area.Height);
            var wide = area.Width / area.Height > ratio;
            // contain fits the ratio inside the area; cover fills it, overflowing one axis.
            return wide == (sizeW == "contain")
                ? (area.Height * ratio, area.Height)
                : (area.Width, area.Width / ratio);
        }
        float? w = sizeW != "auto" ? ResolveBgDimension(sizeW, area.Width, fontSize) : null;
        float? h = sizeH != "auto" ? ResolveBgDimension(sizeH, area.Height, fontSize) : null;
        return image.ConcreteSize(w, h, area.Width, area.Height);
    }

    private static float ResolveBgDimension(string val, float total, float fontSize)
    {
        val = val.Trim();
        if (val.EndsWith("px") && float.TryParse(val[..^2], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var px)) return px;
        if (val.EndsWith('%') && float.TryParse(val[..^1], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var pct)) return pct / 100f * total;
        // Non-px lengths (em, pt, …) resolve through the shared unit table against the
        // element's font size; percentages already resolved above.
        if (CssUnits.TryParse(val, fontSize, total, total, total, out var length)) return length;
        return total;
    }

    private static float ResolveBgPosition(string val, float areaSize, float imageSize, float fontSize)
    {
        val = val.Trim();
        // A percentage aligns pct% of the image with pct% of the area — the offset basis is
        // (area − image), not the area itself (CSS 2.1 §14.2.1).
        if (val.EndsWith('%') && float.TryParse(val[..^1], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var pct))
            return (areaSize - imageSize) * pct / 100f;
        if (CssUnits.TryParse(val, fontSize, areaSize, areaSize, areaSize, out var length))
            return length;
        return val switch
        {
            "left" or "top" => 0f,
            "center" => (areaSize - imageSize) / 2f,
            "right" or "bottom" => areaSize - imageSize,
            _ => 0f,
        };
    }
}
