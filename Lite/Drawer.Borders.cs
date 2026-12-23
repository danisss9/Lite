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
    // -------------------------------------------------------------------------
    // Shadows
    // -------------------------------------------------------------------------

    private static void DrawBoxShadows(SKCanvas canvas, BoxDimensions box, LayoutNode node)
    {
        var shadows = node.GetBoxShadows();
        if (shadows.Count == 0) return;

        var (rx, ry) = node.GetBorderRadius(box.PaddingBox.Width, box.PaddingBox.Height);

        // Paint shadows in reverse order (last layer first, per CSS spec)
        for (int i = shadows.Count - 1; i >= 0; i--)
        {
            var s = shadows[i];
            if (s.Inset) continue;   // inset shadows not yet supported

            var sigma = s.Blur / 2f;
            var shadowRect = SKRect.Inflate(box.PaddingBox, s.Spread, s.Spread);
            shadowRect.Offset(s.OffsetX, s.OffsetY);
            var srx = Math.Max(0, rx + s.Spread);
            var sry = Math.Max(0, ry + s.Spread);

            using var paint = new SKPaint
            {
                Color = s.Color,
                IsAntialias = true,
                MaskFilter = sigma > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma) : null,
            };

            if (srx > 0 || sry > 0) canvas.DrawRoundRect(shadowRect, srx, sry, paint);
            else canvas.DrawRect(shadowRect, paint);
        }
    }

    // -------------------------------------------------------------------------
    // Shared helpers
    // -------------------------------------------------------------------------

    private static void DrawBorders(SKCanvas canvas, BoxDimensions box, LayoutNode node)
    {
        var bw = box.Border;
        var (rx, ry) = node.GetBorderRadius(box.BorderBox.Width, box.BorderBox.Height);

        if (rx > 0 || ry > 0)
        {
            // With border-radius draw a single stroked rounded rect using top-border values
            var maxWidth = Math.Max(Math.Max(bw.Top, bw.Right), Math.Max(bw.Bottom, bw.Left));
            if (maxWidth <= 0) return;
            var style = node.GetBorderStyleTop();
            if (style == BorderStyle.None || style == BorderStyle.Hidden) return;
            if (style is BorderStyle.Groove or BorderStyle.Ridge)
            {
                // §8.5.3: 'groove' looks carved into the canvas and 'ridge' coming out of it.
                // As on a square box (DrawBorderSide), the outer half of the top and left
                // sides takes the dark shade and the outer half of the bottom and right sides
                // the light one ('groove'; 'ridge' swaps them), the inner halves the opposite.
                // The two halves are rounded rings, each split along the box's diagonal from
                // its top-right to its bottom-left corner. One solid stroke read as a single
                // band (border-style-010: a black groove with 'border-radius: 20px').
                var baseColor = node.GetBorderTopColor();
                var dark = DarkenColor(baseColor, 0.6f);
                var light = LightenColor(baseColor, 1.4f);
                var outerLead = style == BorderStyle.Groove ? dark : light;
                var outerTrail = style == BorderStyle.Groove ? light : dark;
                var half = maxWidth / 2f;
                var bb = box.BorderBox;
                using var leading = new SKPath();
                leading.MoveTo(bb.Left, bb.Bottom);
                leading.LineTo(bb.Left, bb.Top);
                leading.LineTo(bb.Right, bb.Top);
                leading.Close();
                using var trailing = new SKPath();
                trailing.MoveTo(bb.Right, bb.Top);
                trailing.LineTo(bb.Right, bb.Bottom);
                trailing.LineTo(bb.Left, bb.Bottom);
                trailing.Close();
                foreach (var (ringInset, leadColor, trailColor) in new[]
                         {
                             (half / 2f, outerLead, outerTrail),
                             (half * 1.5f, outerTrail, outerLead),
                         })
                {
                    var ring = SKRect.Inflate(bb, -ringInset, -ringInset);
                    if (ring.Width <= 0 || ring.Height <= 0) continue;
                    foreach (var (clip, ringColor) in new[] { (leading, leadColor), (trailing, trailColor) })
                    {
                        using var rp = new SKPaint
                        {
                            Color = ringColor, Style = SKPaintStyle.Stroke, StrokeWidth = half, IsAntialias = true,
                        };
                        canvas.Save();
                        canvas.ClipPath(clip, SKClipOperation.Intersect, antialias: true);
                        canvas.DrawRoundRect(ring, Math.Max(0, rx - ringInset), Math.Max(0, ry - ringInset), rp);
                        canvas.Restore();
                    }
                }
                return;
            }
            using var p = new SKPaint
            {
                Color = node.GetBorderTopColor(),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = maxWidth,
                IsAntialias = true,
            };
            ApplyBorderStyle(p, style);
            var inset = maxWidth / 2f;
            var r = SKRect.Inflate(box.BorderBox, -inset, -inset);
            if (r.Width <= 0 || r.Height <= 0) return;
            canvas.DrawRoundRect(r, Math.Max(0, rx - inset), Math.Max(0, ry - inset), p);
            return;
        }

        // Collapsed tables: each edge paints the §17.6.2.1 dominant border, which may come
        // from an adjoining cell or the table rather than this node's own properties.
        var cw = node.CollapsedEdgeBorders;
        (float width, BorderStyle style, SKColor color) Top() =>
            cw is { } && cw.TryGetValue("top", out var t) ? (t.Width, t.Style, t.Color) : (bw.Top, node.GetBorderStyleTop(), node.GetBorderTopColor());
        (float width, BorderStyle style, SKColor color) Right() =>
            cw is { } && cw.TryGetValue("right", out var r) ? (r.Width, r.Style, r.Color) : (bw.Right, node.GetBorderStyleRight(), node.GetBorderRightColor());
        (float width, BorderStyle style, SKColor color) Bottom() =>
            cw is { } && cw.TryGetValue("bottom", out var b) ? (b.Width, b.Style, b.Color) : (bw.Bottom, node.GetBorderStyleBottom(), node.GetBorderBottomColor());
        (float width, BorderStyle style, SKColor color) Left() =>
            cw is { } && cw.TryGetValue("left", out var l) ? (l.Width, l.Style, l.Color) : (bw.Left, node.GetBorderStyleLeft(), node.GetBorderLeftColor());
        var topE = Top(); var rightE = Right(); var bottomE = Bottom(); var leftE = Left();

        // §17.6.2: collapsed borders are centred on the grid lines. A collapsed cell's border box
        // holds half of each winning border, so its edges ARE the grid lines: paint each winner
        // centred there (the half outside is the neighbour's or the table's half), running past
        // the corners far enough to meet the crossing borders.
        if (cw is not null)
        {
            var g = box.BorderBox;
            // §17.6.2.1: where a vertical edge meets a WIDER horizontal one, the wider border
            // wins the junction, so the vertical stops at the horizontal band's edge instead of
            // painting through it (collapsing-table-borders-011..014: each 1px black inner cell
            // edge crossed the 10px blue row-group border at every column junction).
            static bool Wider((float width, BorderStyle style, SKColor color) h, float side) =>
                h.width > side && h.style is not (BorderStyle.None or BorderStyle.Hidden);
            // Of equal borders the one further to the top wins (§17.6.2.1), and that is the corner's
            // colour as well: a vertical edge below a horizontal one that goes on in the colour of
            // the vertical edge above starts under it (border-conflict-element-021a's row groups).
            bool Continues((float width, BorderStyle style, SKColor color) side, EdgeBorder? above) =>
                topE.width == side.width && topE.style == BorderStyle.Solid && side.style == BorderStyle.Solid && topE.color != side.color &&
                above is { } over && over.Style == BorderStyle.Solid && over.Width == side.width && over.Color == topE.color;
            float VTop((float width, BorderStyle style, SKColor color) side, EdgeBorder? above) =>
                Wider(topE, side.width) || Continues(side, above) ? g.Top + topE.width / 2 : g.Top - topE.width / 2;
            float VBottom(float side) => Wider(bottomE, side) ? g.Bottom - bottomE.width / 2 : g.Bottom + bottomE.width / 2;
            // The same at the end of a horizontal edge under a wider vertical one from the row above
            // (border-conflict-example-001: a 1px red line under the corner of a 5px blue cell).
            bool Yields(EdgeBorder? above) =>
                above is { } over && over.Width > topE.width && over.Style is not (BorderStyle.None or BorderStyle.Hidden);
            var (aboveLeft, aboveRight) = node.CollapsedEdgesAbove;
            DrawBorderSide(canvas, Yields(aboveLeft) ? g.Left + aboveLeft!.Value.Width / 2 : g.Left - leftE.width / 2, g.Top,
                            Yields(aboveRight) ? g.Right - aboveRight!.Value.Width / 2 : g.Right + rightE.width / 2, g.Top,
                            topE.width, topE.color, topE.style, leading: true, collapsed: true, dashesFrom: g.Left - topE.width / 2);
            DrawBorderSide(canvas, g.Right, VTop(rightE, node.CollapsedEdgesAbove.Right), g.Right, VBottom(rightE.width),
                            rightE.width, rightE.color, rightE.style, leading: false, collapsed: true, dashesFrom: g.Top - rightE.width / 2);
            DrawBorderSide(canvas, g.Left - leftE.width / 2, g.Bottom, g.Right + rightE.width / 2, g.Bottom,
                            bottomE.width, bottomE.color, bottomE.style, leading: false, collapsed: true, dashesFrom: g.Left - bottomE.width / 2);
            DrawBorderSide(canvas, g.Left, VTop(leftE, node.CollapsedEdgesAbove.Left), g.Left, VBottom(leftE.width),
                            leftE.width, leftE.color, leftE.style, leading: true, collapsed: true, dashesFrom: g.Top - leftE.width / 2);
            return;
        }

        var outer = node.CollapsedOuterEdges;
        LayoutNode? tableNode = null;
        if (outer is not null)
            for (var a = node.Parent; a is not null; a = a.Parent)
                if (a.GetDisplay() == DisplayType.Table) { tableNode = a; break; }
        var tableBox = tableNode?.Box.BorderBox ?? box.BorderBox;
        // §17.6.3: the 3D styles take their collapsing-model look on a collapsed table's own border.
        var collapsedModel = outer is not null
                             || (node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable && TableEngine.IsBorderCollapse(node));

        var topY = outer?.Contains("top") == true ? tableBox.Top : box.BorderBox.Top;
        var bottomY = outer?.Contains("bottom") == true ? tableBox.Bottom : box.BorderBox.Bottom;
        var leftX = outer?.Contains("left") == true ? tableBox.Left : box.BorderBox.Left;
        var rightX = outer?.Contains("right") == true ? tableBox.Right : box.BorderBox.Right;

        // §8.5.3: where two 'double' sides meet, the inner lines join each other at the inner
        // corner instead of running through to the outer line (c5522-ibrdr-000).
        static float Join((float width, BorderStyle style, SKColor color) side) =>
            side.style == BorderStyle.Double && side.width >= 3f ? side.width - DoubleLine(side.width) : 0f;
        DrawBorderSide(canvas, leftX, topY + topE.width / 2,
                        rightX, topY + topE.width / 2,
                        topE.width, topE.color, topE.style, leading: true, collapsed: collapsedModel, Join(leftE), Join(rightE));
        DrawBorderSide(canvas, rightX - rightE.width / 2, topY,
                        rightX - rightE.width / 2, bottomY,
                        rightE.width, rightE.color, rightE.style, leading: false, collapsed: collapsedModel, Join(topE), Join(bottomE));
        DrawBorderSide(canvas, leftX, bottomY - bottomE.width / 2,
                        rightX, bottomY - bottomE.width / 2,
                        bottomE.width, bottomE.color, bottomE.style, leading: false, collapsed: collapsedModel, Join(leftE), Join(rightE));
        DrawBorderSide(canvas, leftX + leftE.width / 2, topY,
                        leftX + leftE.width / 2, bottomY,
                        leftE.width, leftE.color, leftE.style, leading: true, collapsed: collapsedModel, Join(topE), Join(bottomE));
    }

    /// <summary>The thickness of each line of a 'double' border: a third of it, in whole rows.</summary>
    private static int DoubleLine(float width) => Math.Max(1, Math.Max(3, (int)MathF.Round(width)) / 3);

    /// <param name="leading">The side is the box's top or left side (the 3D styles shade by side).</param>
    /// <param name="collapsed">The side is a border of the collapsing model (§17.6.3).</param>
    /// <param name="innerStart">How far the inner line of a 'double' side stays from its start.</param>
    /// <param name="innerEnd">How far the inner line of a 'double' side stays from its end.</param>
    /// <param name="dashesFrom">Where the first dash starts, if not at the side's start. Both cells beside
    /// a collapsed border draw it, over lengths that depend on the borders each meets, and their
    /// dashes have to fall on each other (border-conflict-example-001).</param>
    private static void DrawBorderSide(SKCanvas canvas, float x1, float y1, float x2, float y2,
                                        float width, SKColor color, BorderStyle style,
                                        bool leading = false, bool collapsed = false,
                                        float innerStart = 0f, float innerEnd = 0f, float? dashesFrom = null)
    {
        if (width <= 0 || style == BorderStyle.None || style == BorderStyle.Hidden) return;

        // §17.6.3: in the collapsing border model 'inset' is drawn the same as 'ridge' and
        // 'outset' the same as 'groove' — there is no separated box to embed or raise.
        if (collapsed && style is BorderStyle.Inset or BorderStyle.Outset)
            style = style == BorderStyle.Inset ? BorderStyle.Ridge : BorderStyle.Groove;

        if (style == BorderStyle.Double && width >= 3f)
        {
            // CSS 2.1 §8.5.3: 'double' is two solid sub-lines separated by a gap; the two
            // lines and the gap together fill the border width. Paint each sub-line as a
            // crisp filled band on whole device rows (as a solid side is), not as two centred
            // antialiased strokes: a one-pixel stroke at a fractional position spreads over
            // two rows at about half coverage each, the rows then join across the gap and the
            // pair reads as a single grey 'solid' band (border-style-003/004/007/008's
            // "bottom reads solid, not double"). Integer thirds keep the two lines and the
            // gap equal, and a width too small for three rows stays a single solid band.
            var horizontal = Math.Abs(y1 - y2) < 0.01f;
            var centre = horizontal ? y1 : x1;
            var start = (int)MathF.Round(centre - width / 2f);
            var end = (int)MathF.Round(centre + width / 2f);
            if (end - start < 3) end = start + Math.Max(3, (int)MathF.Round(width));
            var line = Math.Max(1, (end - start) / 3);
            using var fill = new SKPaint { Color = color, IsAntialias = false };
            if (horizontal)
            {
                var left = Math.Min(x1, x2);
                var right = Math.Max(x1, x2);
                canvas.DrawRect(leading ? new SKRect(left, start, right, start + line)
                    : new SKRect(left + innerStart, start, right - innerEnd, start + line), fill);
                canvas.DrawRect(leading ? new SKRect(left + innerStart, end - line, right - innerEnd, end)
                    : new SKRect(left, end - line, right, end), fill);
            }
            else
            {
                var top = Math.Min(y1, y2);
                var bottom = Math.Max(y1, y2);
                canvas.DrawRect(leading ? new SKRect(start, top, start + line, bottom)
                    : new SKRect(start, top + innerStart, start + line, bottom - innerEnd), fill);
                canvas.DrawRect(leading ? new SKRect(end - line, top + innerStart, end, bottom - innerEnd)
                    : new SKRect(end - line, top, end, bottom), fill);
            }
            return;
        }

        if (style == BorderStyle.Groove || style == BorderStyle.Ridge)
        {
            var halfW = width / 2f;
            var isHorizontal = Math.Abs(y1 - y2) < 0.01f;
            var dark = DarkenColor(color, 0.6f);
            var light = LightenColor(color, 1.4f);
            var c1 = style == BorderStyle.Groove ? dark : light;
            var c2 = style == BorderStyle.Groove ? light : dark;
            using var p1 = new SKPaint { Color = c1, StrokeWidth = halfW, IsAntialias = true };
            using var p2 = new SKPaint { Color = c2, StrokeWidth = halfW, IsAntialias = true };
            if (isHorizontal)
            {
                canvas.DrawLine(x1, y1 - halfW / 2f, x2, y2 - halfW / 2f, p1);
                canvas.DrawLine(x1, y1 + halfW / 2f, x2, y2 + halfW / 2f, p2);
            }
            else
            {
                canvas.DrawLine(x1 - halfW / 2f, y1, x2 - halfW / 2f, y2, p1);
                canvas.DrawLine(x1 + halfW / 2f, y1, x2 + halfW / 2f, y2, p2);
            }
            return;
        }

        if (style == BorderStyle.Inset || style == BorderStyle.Outset)
        {
            // §8.5.3: 'inset' makes the box look embedded in the canvas: its top and left sides
            // are the shaded ones and its bottom and right sides the lit ones; 'outset' is the
            // opposite. The side used to be inferred from the line's own coordinates, but that
            // test (y1 < (y1 + y2) / 2 + 1) is true for every side, so all four sides took the
            // top/left shade and the box read as a flat solid ring
            // (border-style-inset/outset-001/002).
            bool darken = style == BorderStyle.Inset ? leading : !leading;
            var c = darken ? DarkenColor(color, 0.6f) : LightenColor(color, 1.4f);
            using var p = new SKPaint { Color = c, StrokeWidth = width, IsAntialias = true };
            canvas.DrawLine(x1, y1, x2, y2, p);
            return;
        }

        // A solid side is an axis-aligned rectangle, so fill it directly instead of stroking a
        // centred line. A stroke spreads width/2 to each side of the centre and antialiases the
        // result, which leaves a soft fringe on the two long edges; a background of the same size
        // is a crisp rect fill. CSS 2.1 reftests constantly compare a bordered box against a
        // background-filled one, so the fringe alone fails them. Dashed/dotted still need the
        // stroke path effect.
        if (style == BorderStyle.Solid)
        {
            var half = width / 2f;
            var rect = Math.Abs(y1 - y2) < 0.01f
                ? new SKRect(Math.Min(x1, x2), y1 - half, Math.Max(x1, x2), y1 + half)   // horizontal
                : new SKRect(x1 - half, Math.Min(y1, y2), x1 + half, Math.Max(y1, y2));  // vertical
            // Snapped to whole device pixels like the background fill above, so a border and an
            // equally-sized background agree pixel for pixel on a fractional boundary.
            using var fill = new SKPaint { Color = color, IsAntialias = false };
            canvas.DrawRect(rect, fill);
            return;
        }

        using var paint = new SKPaint { Color = color, StrokeWidth = width, IsAntialias = true };
        var phase = dashesFrom is { } origin ? (Math.Abs(y1 - y2) < 0.01f ? x1 : y1) - origin : 0f;
        var period = width * (style == BorderStyle.Dotted ? 2 : 5);
        ApplyBorderStyle(paint, style, (phase % period + period) % period);
        canvas.DrawLine(x1, y1, x2, y2, paint);
    }

    private static void ApplyBorderStyle(SKPaint paint, BorderStyle style, float phase = 0f)
    {
        switch (style)
        {
            case BorderStyle.Dotted:
                // CSS 2.1 §8.5.3: 'dotted' paints a series of evenly spaced dots, the border
                // width setting the dot size. The gap is UA-defined, but browsers use a dot
                // and a gap of the same length; a [w, 2w] cycle inks only a third of the band
                // and reads as no border at all when a reading samples the middle of a side
                // (border-style-002/006, border-style-shorthand-001..004, the outline ring of
                // outline-style-applies-to-008). A [w, w] cycle keeps the dots square.
                paint.PathEffect = SKPathEffect.CreateDash([paint.StrokeWidth, paint.StrokeWidth], phase);
                break;
            case BorderStyle.Dashed:
                paint.PathEffect = SKPathEffect.CreateDash([paint.StrokeWidth * 3, paint.StrokeWidth * 2], phase);
                break;
        }
    }

    private static SKColor DarkenColor(SKColor c, float factor)
    {
        return new SKColor(
            (byte)Math.Clamp(c.Red * factor, 0, 255),
            (byte)Math.Clamp(c.Green * factor, 0, 255),
            (byte)Math.Clamp(c.Blue * factor, 0, 255),
            c.Alpha);
    }

    // CSS 2.1 §8.5.3: 3D border styles ('groove', 'ridge', 'inset', 'outset') derive
    // light and dark bevel shades from the border color. Multiplicative scaling alone leaves
    // black (#000000) unchanged, making default-color groove/ridge borders indistinguishable
    // from solid (groove-default, ridge-default). Lift near-black colors toward white so the
    // two bevel halves stay visually distinct while preserving pure-channel scaling on hues.
    private static SKColor LightenColor(SKColor c, float factor)
    {
        if (c.Red + c.Green + c.Blue < 96)
        {
            const float lift = 0.4f;
            return new SKColor(
                (byte)Math.Clamp(c.Red + (255 - c.Red) * lift, 0, 255),
                (byte)Math.Clamp(c.Green + (255 - c.Green) * lift, 0, 255),
                (byte)Math.Clamp(c.Blue + (255 - c.Blue) * lift, 0, 255),
                c.Alpha);
        }
        return new SKColor(
            (byte)Math.Clamp(c.Red * factor, 0, 255),
            (byte)Math.Clamp(c.Green * factor, 0, 255),
            (byte)Math.Clamp(c.Blue * factor, 0, 255),
            c.Alpha);
    }

    // ---- CSS filter ----

    private static SKPaint? BuildFilterPaint(LayoutNode node)
    {
        var raw = node.GetFilter();
        if (raw == null) return null;

        SKImageFilter? imageFilter = null;
        SKColorFilter? colorFilter = null;

        // Parse each filter function
        var span = raw.AsSpan();
        while (span.Length > 0)
        {
            span = span.TrimStart();
            var parenIdx = span.IndexOf('(');
            if (parenIdx < 0) break;
            var funcName = span[..parenIdx].Trim().ToString().ToLowerInvariant();
            var closeIdx = span.IndexOf(')');
            if (closeIdx < 0) break;
            var argStr = span[(parenIdx + 1)..closeIdx].ToString().Trim();
            span = span[(closeIdx + 1)..];

            switch (funcName)
            {
                case "blur":
                    if (StyleExtensions.TryParseLengthPx(argStr, out var sigma))
                    {
                        var blur = SKImageFilter.CreateBlur(sigma, sigma);
                        imageFilter = imageFilter != null ? SKImageFilter.CreateCompose(imageFilter, blur) : blur;
                    }
                    break;
                case "grayscale":
                    {
                        var amt = ParseFilterAmount(argStr, 1f);
                        amt = Math.Clamp(amt, 0f, 1f);
                        var inv = 1f - amt;
                        var cf = SKColorFilter.CreateColorMatrix([
                            0.2126f + 0.7874f * inv, 0.7152f - 0.7152f * inv, 0.0722f - 0.0722f * inv, 0, 0,
                            0.2126f - 0.2126f * inv, 0.7152f + 0.2848f * inv, 0.0722f - 0.0722f * inv, 0, 0,
                            0.2126f - 0.2126f * inv, 0.7152f - 0.7152f * inv, 0.0722f + 0.9278f * inv, 0, 0,
                            0, 0, 0, 1, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
                case "sepia":
                    {
                        var amt = ParseFilterAmount(argStr, 1f);
                        amt = Math.Clamp(amt, 0f, 1f);
                        var inv = 1f - amt;
                        var cf = SKColorFilter.CreateColorMatrix([
                            0.393f + 0.607f * inv, 0.769f - 0.769f * inv, 0.189f - 0.189f * inv, 0, 0,
                            0.349f - 0.349f * inv, 0.686f + 0.314f * inv, 0.168f - 0.168f * inv, 0, 0,
                            0.272f - 0.272f * inv, 0.534f - 0.534f * inv, 0.131f + 0.869f * inv, 0, 0,
                            0, 0, 0, 1, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
                case "brightness":
                    {
                        var b = ParseFilterAmount(argStr, 1f);
                        var cf = SKColorFilter.CreateColorMatrix([
                            b, 0, 0, 0, 0,
                            0, b, 0, 0, 0,
                            0, 0, b, 0, 0,
                            0, 0, 0, 1, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
                case "contrast":
                    {
                        var c = ParseFilterAmount(argStr, 1f);
                        var t = (1f - c) / 2f;
                        var cf = SKColorFilter.CreateColorMatrix([
                            c, 0, 0, 0, t,
                            0, c, 0, 0, t,
                            0, 0, c, 0, t,
                            0, 0, 0, 1, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
                case "saturate":
                    {
                        var s = ParseFilterAmount(argStr, 1f);
                        var inv = 1f - s;
                        var cf = SKColorFilter.CreateColorMatrix([
                            0.2126f + 0.7874f * s, 0.7152f - 0.7152f * s, 0.0722f - 0.0722f * s, 0, 0,
                            0.2126f - 0.2126f * s, 0.7152f + 0.2848f * s, 0.0722f - 0.0722f * s, 0, 0,
                            0.2126f - 0.2126f * s, 0.7152f - 0.7152f * s, 0.0722f + 0.9278f * s, 0, 0,
                            0, 0, 0, 1, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
                case "hue-rotate":
                    {
                        if (StyleExtensions.TryParseAngle(argStr, out var deg2))
                        {
                            var rad = deg2 * MathF.PI / 180f;
                            var cos = MathF.Cos(rad);
                            var sin = MathF.Sin(rad);
                            var cf = SKColorFilter.CreateColorMatrix([
                                0.213f + cos * 0.787f - sin * 0.213f, 0.715f - cos * 0.715f - sin * 0.715f, 0.072f - cos * 0.072f + sin * 0.928f, 0, 0,
                                0.213f - cos * 0.213f + sin * 0.143f, 0.715f + cos * 0.285f + sin * 0.140f, 0.072f - cos * 0.072f - sin * 0.283f, 0, 0,
                                0.213f - cos * 0.213f - sin * 0.787f, 0.715f - cos * 0.715f + sin * 0.715f, 0.072f + cos * 0.928f + sin * 0.072f, 0, 0,
                                0, 0, 0, 1, 0
                            ]);
                            colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                        }
                    }
                    break;
                case "invert":
                    {
                        var amt = ParseFilterAmount(argStr, 1f);
                        amt = Math.Clamp(amt, 0f, 1f);
                        var cf = SKColorFilter.CreateColorMatrix([
                            1f - 2f * amt, 0, 0, 0, amt,
                            0, 1f - 2f * amt, 0, 0, amt,
                            0, 0, 1f - 2f * amt, 0, amt,
                            0, 0, 0, 1, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
                case "opacity":
                    {
                        var a = ParseFilterAmount(argStr, 1f);
                        a = Math.Clamp(a, 0f, 1f);
                        var cf = SKColorFilter.CreateColorMatrix([
                            1, 0, 0, 0, 0,
                            0, 1, 0, 0, 0,
                            0, 0, 1, 0, 0,
                            0, 0, 0, a, 0
                        ]);
                        colorFilter = colorFilter != null ? SKColorFilter.CreateCompose(cf, colorFilter) : cf;
                    }
                    break;
            }
        }

        if (imageFilter == null && colorFilter == null) return null;

        var paint = new SKPaint { IsAntialias = true };
        if (colorFilter != null)
        {
            var cfImage = SKImageFilter.CreateColorFilter(colorFilter);
            imageFilter = imageFilter != null ? SKImageFilter.CreateCompose(imageFilter, cfImage) : cfImage;
        }
        paint.ImageFilter = imageFilter;
        return paint;
    }

    private static float ParseFilterAmount(string arg, float defaultIfEmpty)
    {
        arg = arg.Trim();
        if (string.IsNullOrEmpty(arg)) return defaultIfEmpty;
        if (arg.EndsWith('%'))
        {
            if (float.TryParse(arg[..^1].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var pct))
                return pct / 100f;
        }
        if (float.TryParse(arg, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var val))
            return val;
        return defaultIfEmpty;
    }

    // ---- Outline drawing ----

    /// <summary>Fills the ring between <paramref name="outer"/> and <paramref name="inner"/>
    /// as four axis-aligned rectangles.</summary>
    private static void FillRing(SKCanvas canvas, SKRect outer, SKRect inner, SKPaint fill)
    {
        canvas.DrawRect(new SKRect(outer.Left, outer.Top, outer.Right, inner.Top), fill);
        canvas.DrawRect(new SKRect(outer.Left, inner.Bottom, outer.Right, outer.Bottom), fill);
        canvas.DrawRect(new SKRect(outer.Left, inner.Top, inner.Left, inner.Bottom), fill);
        canvas.DrawRect(new SKRect(inner.Right, inner.Top, outer.Right, inner.Bottom), fill);
    }

    private static void DrawOutline(SKCanvas canvas, BoxDimensions box, LayoutNode node)
    {
        var style = node.GetOutlineStyle();
        if (style == BorderStyle.None) return;
        var width = node.GetOutlineWidth();
        if (width <= 0) return;
        var color = node.GetOutlineColor();
        var offset = node.GetOutlineOffset();

        // A solid outline is the same filled ring a solid border is (see DrawBorderSide): the
        // outline-width tests compare an outline against an equal border, and a centred stroke
        // rasterises a different fringe at fractional offsets.
        if (style == BorderStyle.Solid)
        {
            var inner = SKRect.Inflate(box.BorderBox, offset, offset);
            var outer = SKRect.Inflate(inner, width, width);
            using var fill = new SKPaint { Color = color, IsAntialias = false };
            FillRing(canvas, outer, inner, fill);
            return;
        }

        if (style == BorderStyle.Double && width >= 3f)
        {
            // §18.4 with §8.5.3: a 'double' outline is two solid lines and a gap that together
            // fill the outline width. Painted as one stroke it read as a single solid ring
            // (outline-style-005's "two boxes"). Each line is its own closed ring on whole
            // device pixels, in equal integer thirds like a double border side, so the two
            // rings stay apart at the corners too.
            var inner = SKRect.Inflate(box.BorderBox, offset, offset);
            inner = new SKRect(MathF.Round(inner.Left), MathF.Round(inner.Top),
                               MathF.Round(inner.Right), MathF.Round(inner.Bottom));
            var total = Math.Max(3, (int)MathF.Round(width));
            var line = Math.Max(1, total / 3);
            var outer = SKRect.Inflate(inner, total, total);
            using var fill = new SKPaint { Color = color, IsAntialias = false };
            FillRing(canvas, outer, SKRect.Inflate(outer, -line, -line), fill);
            FillRing(canvas, SKRect.Inflate(inner, line, line), inner, fill);
            return;
        }

        // §18.4: "The 'outline-style' property accepts the same values as 'border-style'", so every
        // other style is painted by the border painter, side by side, on the ring outside the box.
        var ring = SKRect.Inflate(box.BorderBox, offset + width, offset + width);
        var half = width / 2f;
        DrawBorderSide(canvas, ring.Left, ring.Top + half, ring.Right, ring.Top + half, width, color, style, leading: true);
        DrawBorderSide(canvas, ring.Right - half, ring.Top, ring.Right - half, ring.Bottom, width, color, style);
        DrawBorderSide(canvas, ring.Left, ring.Bottom - half, ring.Right, ring.Bottom - half, width, color, style);
        DrawBorderSide(canvas, ring.Left + half, ring.Top, ring.Left + half, ring.Bottom, width, color, style, leading: true);
    }
}
