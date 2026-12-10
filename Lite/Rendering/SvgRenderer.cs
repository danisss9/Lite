using System.Globalization;
using Lite.Models;
using SkiaSharp;

namespace Lite.Rendering;

/// <summary>Renders SVG elements using SkiaSharp.</summary>
internal static class SvgRenderer
{
    internal static void Render(SKCanvas canvas, LayoutNode svgNode)
    {
        var box = svgNode.Box;
        canvas.Save();
        // Replaced content is pixel-snapped: from a fractional origin (y = 70.75 under a text
        // paragraph) the viewport clip's edge antialiased into a partial last row.
        canvas.Translate(MathF.Round(box.ContentBox.Left), MathF.Round(box.ContentBox.Top));
        // An embedded SVG's viewport clips its content (the UA sheet's overflow: hidden on
        // svg:not(:root)): a 100px rect in a 50px-tall svg shows only its top 50px.
        canvas.ClipRect(new SKRect(0, 0, box.ContentBox.Width, box.ContentBox.Height));

        // The user coordinate system's viewport: the viewBox when there is one, else the
        // content box. Percentage lengths resolve against it (SVG 1.1 §7.10).
        var viewport = new SKSize(box.ContentBox.Width, box.ContentBox.Height);
        if (svgNode.Attributes.TryGetValue("viewBox", out var viewBox))
        {
            var parts = viewBox.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4 &&
                TryParseF(parts[0], out var vx) && TryParseF(parts[1], out var vy) &&
                TryParseF(parts[2], out var vw) && TryParseF(parts[3], out var vh) &&
                vw > 0 && vh > 0)
            {
                ApplyViewBox(canvas, box.ContentBox.Width, box.ContentBox.Height, vx, vy, vw, vh,
                    GetAttr(svgNode, "preserveAspectRatio", null));
                viewport = new SKSize(vw, vh);
            }
        }

        var outer = _viewport;
        _viewport = viewport;
        try
        {
            foreach (var child in svgNode.Children)
                RenderElement(canvas, child);
        }
        finally
        {
            _viewport = outer;
        }

        canvas.Restore();
    }

    /// <summary>The viewport the element being drawn resolves its percentage lengths against.</summary>
    [ThreadStatic] private static SKSize _viewport;

    /// <summary>SVG 1.1 §7.7–§7.8: maps the viewBox onto the <paramref name="width"/> x
    /// <paramref name="height"/> viewport. 'preserveAspectRatio' defaults to <c>xMidYMid meet</c>:
    /// one uniform scale, the viewBox fitted whole and aligned in the middle; <c>slice</c> scales
    /// it to cover instead; <c>none</c> stretches each axis on its own. Stretching unconditionally
    /// drew a 100x200 viewBox in a 60x60 svg twice as wide as its content
    /// (inline-svg-intrinsic-size-100-percent-1).</summary>
    private static void ApplyViewBox(SKCanvas canvas, float width, float height,
        float vx, float vy, float vw, float vh, string? preserveAspectRatio)
    {
        var words = (preserveAspectRatio ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var i = words.Length > 0 && words[0] == "defer" ? 1 : 0;
        var align = words.Length > i ? words[i] : "xMidYMid";
        var slice = words.Length > i + 1 && words[i + 1] == "slice";
        if (align == "none")
        {
            canvas.Scale(width / vw, height / vh);
            canvas.Translate(-vx, -vy);
            return;
        }
        var scale = slice ? Math.Max(width / vw, height / vh) : Math.Min(width / vw, height / vh);
        var dx = width - vw * scale;
        var dy = height - vh * scale;
        float tx = align.Contains("xMid") ? dx / 2 : align.Contains("xMax") ? dx : 0f;
        float ty = align.Contains("YMid") ? dy / 2 : align.Contains("YMax") ? dy : 0f;
        canvas.Translate(tx, ty);
        canvas.Scale(scale);
        canvas.Translate(-vx, -vy);
    }

    private static void RenderElement(SKCanvas canvas, LayoutNode node)
    {
        // Handle transform
        canvas.Save();
        if (node.Attributes.TryGetValue("transform", out var transform))
            ApplyTransform(canvas, transform);

        switch (node.TagName)
        {
            case "RECT": RenderRect(canvas, node); break;
            case "CIRCLE": RenderCircle(canvas, node); break;
            case "ELLIPSE": RenderEllipse(canvas, node); break;
            case "LINE": RenderLine(canvas, node); break;
            case "POLYLINE": RenderPolyline(canvas, node, false); break;
            case "POLYGON": RenderPolyline(canvas, node, true); break;
            case "PATH": RenderPath(canvas, node); break;
            case "TEXT": RenderText(canvas, node); break;
            case "G":
                foreach (var child in node.Children)
                    RenderElement(canvas, child);
                break;
            case "SVG": // nested SVG
                foreach (var child in node.Children)
                    RenderElement(canvas, child);
                break;
        }

        canvas.Restore();
    }

    private static void RenderRect(SKCanvas canvas, LayoutNode node)
    {
        var x = GetLengthX(node, "x");
        var y = GetLengthY(node, "y");
        var w = GetLengthX(node, "width");
        var h = GetLengthY(node, "height");
        if (w <= 0 || h <= 0) return;
        var rx = GetLengthX(node, "rx");
        var ry = GetLengthY(node, "ry");
        if (ry == 0) ry = rx;
        if (rx == 0) rx = ry;

        var rect = SKRect.Create(x, y, w, h);
        FillAndStroke(canvas, node, p =>
        {
            if (rx > 0 || ry > 0)
                canvas.DrawRoundRect(rect, rx, ry, p);
            else
                canvas.DrawRect(rect, p);
        });
    }

    private static void RenderCircle(SKCanvas canvas, LayoutNode node)
    {
        var cx = GetLengthX(node, "cx");
        var cy = GetLengthY(node, "cy");
        var r = GetLength(node, "r", NormalizedDiagonal());
        if (r <= 0) return;
        FillAndStroke(canvas, node, p => canvas.DrawCircle(cx, cy, r, p));
    }

    private static void RenderEllipse(SKCanvas canvas, LayoutNode node)
    {
        var cx = GetLengthX(node, "cx");
        var cy = GetLengthY(node, "cy");
        var rx = GetLengthX(node, "rx");
        var ry = GetLengthY(node, "ry");
        if (rx <= 0 || ry <= 0) return;
        FillAndStroke(canvas, node, p => canvas.DrawOval(cx, cy, rx, ry, p));
    }

    private static void RenderLine(SKCanvas canvas, LayoutNode node)
    {
        var x1 = GetLengthX(node, "x1");
        var y1 = GetLengthY(node, "y1");
        var x2 = GetLengthX(node, "x2");
        var y2 = GetLengthY(node, "y2");
        using var paint = CreateStrokePaint(node);
        canvas.DrawLine(x1, y1, x2, y2, paint);
    }

    private static void RenderPolyline(SKCanvas canvas, LayoutNode node, bool close)
    {
        if (!node.Attributes.TryGetValue("points", out var pointsStr)) return;
        var points = ParsePoints(pointsStr);
        if (points.Length < 2) return;

        using var path = new SKPath();
        path.MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
            path.LineTo(points[i]);
        if (close) path.Close();

        FillAndStroke(canvas, node, p => canvas.DrawPath(path, p));
    }

    private static void RenderPath(SKCanvas canvas, LayoutNode node)
    {
        if (!node.Attributes.TryGetValue("d", out var d)) return;
        var path = SKPath.ParseSvgPathData(d);
        if (path == null) return;

        FillAndStroke(canvas, node, p => canvas.DrawPath(path, p));
        path.Dispose();
    }

    private static void RenderText(SKCanvas canvas, LayoutNode node)
    {
        var x = GetLengthX(node, "x");
        var y = GetLengthY(node, "y");
        var text = node.DisplayText;
        if (string.IsNullOrEmpty(text)) text = string.Concat(node.Children.Select(c => c.DisplayText));

        var fontSize = 16f;
        if (node.Attributes.TryGetValue("font-size", out var fs) && TryParseF(fs.Replace("px", ""), out var parsedFs))
            fontSize = parsedFs;
        fontSize = Math.Max(1f, fontSize);

        using var font = new SKFont(SKTypeface.Default, fontSize);
        using var paint = new SKPaint { IsAntialias = true };
        paint.Color = ParseColor(GetAttr(node, "fill", "black"));
        canvas.DrawText(text, x, y, font, paint);
    }

    // ---- Helpers ----

    private static void FillAndStroke(SKCanvas canvas, LayoutNode node, Action<SKPaint> draw)
    {
        var fillStr = GetAttr(node, "fill", "black");
        var strokeStr = GetAttr(node, "stroke", null);
        var fillOpacity = GetAttrF(node, "fill-opacity", 1);
        var strokeOpacity = GetAttrF(node, "stroke-opacity", 1);
        var opacity = GetAttrF(node, "opacity", 1);

        if (fillStr != "none")
        {
            using var paint = new SKPaint
            {
                Style = SKPaintStyle.Fill,
                Color = ParseColor(fillStr).WithAlpha((byte)(fillOpacity * opacity * 255)),
                IsAntialias = true
            };
            draw(paint);
        }

        // A missing stroke attribute reads back as "" — which used to paint a stroke of
        // Transparent.WithAlpha(255), i.e. opaque WHITE, round every shape.
        if (!string.IsNullOrEmpty(strokeStr) && strokeStr != "none")
        {
            using var paint = CreateStrokePaint(node);
            paint.Color = ParseColor(strokeStr).WithAlpha((byte)(strokeOpacity * opacity * 255));
            draw(paint);
        }
    }

    private static SKPaint CreateStrokePaint(LayoutNode node)
    {
        var strokeWidth = GetAttrF(node, "stroke-width", 1);
        var strokeColor = GetAttr(node, "stroke", "black");
        return new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            Color = ParseColor(strokeColor),
            IsAntialias = true,
            StrokeCap = GetAttr(node, "stroke-linecap", "butt") switch
            {
                "round" => SKStrokeCap.Round,
                "square" => SKStrokeCap.Square,
                _ => SKStrokeCap.Butt
            },
            StrokeJoin = GetAttr(node, "stroke-linejoin", "miter") switch
            {
                "round" => SKStrokeJoin.Round,
                "bevel" => SKStrokeJoin.Bevel,
                _ => SKStrokeJoin.Miter
            }
        };
    }

    private static void ApplyTransform(SKCanvas canvas, string transform)
    {
        var idx = 0;
        while (idx < transform.Length)
        {
            // Find function name
            var fnStart = idx;
            while (idx < transform.Length && transform[idx] != '(') idx++;
            if (idx >= transform.Length) break;
            var fn = transform[fnStart..idx].Trim();
            idx++; // skip '('
            var argStart = idx;
            while (idx < transform.Length && transform[idx] != ')') idx++;
            var args = transform[argStart..idx].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            idx++; // skip ')'

            switch (fn)
            {
                case "translate":
                    if (args.Length >= 1 && TryParseF(args[0], out var tx))
                    {
                        TryParseF(args.Length > 1 ? args[1] : "0", out var ty);
                        canvas.Translate(tx, ty);
                    }
                    break;
                case "scale":
                    if (args.Length >= 1 && TryParseF(args[0], out var sx))
                    {
                        TryParseF(args.Length > 1 ? args[1] : args[0], out var sy);
                        canvas.Scale(sx, sy);
                    }
                    break;
                case "rotate":
                    if (args.Length >= 1 && TryParseF(args[0], out var angle))
                    {
                        if (args.Length >= 3 && TryParseF(args[1], out var rcx) && TryParseF(args[2], out var rcy))
                        {
                            canvas.Translate(rcx, rcy);
                            canvas.RotateDegrees(angle);
                            canvas.Translate(-rcx, -rcy);
                        }
                        else
                        {
                            canvas.RotateDegrees(angle);
                        }
                    }
                    break;
                case "skewX":
                    if (TryParseF(args[0], out var skx))
                        canvas.Skew((float)Math.Tan(skx * Math.PI / 180), 0);
                    break;
                case "skewY":
                    if (TryParseF(args[0], out var sky))
                        canvas.Skew(0, (float)Math.Tan(sky * Math.PI / 180));
                    break;
                case "matrix":
                    if (args.Length == 6 &&
                        TryParseF(args[0], out var a) && TryParseF(args[1], out var b) &&
                        TryParseF(args[2], out var c) && TryParseF(args[3], out var dd) &&
                        TryParseF(args[4], out var e) && TryParseF(args[5], out var f))
                    {
                        var matrix = new SKMatrix(a, c, e, b, dd, f, 0, 0, 1);
                        canvas.Concat(in matrix);
                    }
                    break;
            }
        }
    }

    internal static SKColor ParseColor(string? color)
    {
        if (string.IsNullOrEmpty(color) || color == "none") return SKColors.Transparent;

        if (SKColor.TryParse(color, out var parsed)) return parsed;
        // Named colours: SKColor.TryParse only reads hex, so fill="blue" painted black.
        if (Lite.Extensions.StyleExtensions.ParseCssColor(color) is { } named) return named;

        // rgb(r, g, b) / rgba(r, g, b, a)
        if (color.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
        {
            var inner = color[(color.IndexOf('(') + 1)..color.IndexOf(')')];
            var parts = inner.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length >= 3)
            {
                var r = ParseColorComponent(parts[0]);
                var g = ParseColorComponent(parts[1]);
                var bl = ParseColorComponent(parts[2]);
                var a = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var av) ? (byte)(av * 255) : (byte)255;
                return new SKColor(r, g, bl, a);
            }
        }

        // hsl(h, s%, l%) / hsla(h, s%, l%, a)
        if (color.StartsWith("hsl", StringComparison.OrdinalIgnoreCase))
        {
            return ParseHsl(color);
        }

        return SKColors.Black;
    }

    internal static SKColor ParseHsl(string hsl)
    {
        var inner = hsl[(hsl.IndexOf('(') + 1)..hsl.IndexOf(')')];
        var parts = inner.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 3) return SKColors.Black;

        if (!TryParseF(parts[0].Replace("deg", ""), out var h)) return SKColors.Black;
        if (!TryParseF(parts[1].Replace("%", ""), out var s)) return SKColors.Black;
        if (!TryParseF(parts[2].Replace("%", ""), out var l)) return SKColors.Black;
        float a = 1f;
        if (parts.Length >= 4) TryParseF(parts[3].Replace("%", ""), out a);
        if (a > 1) a /= 100f; // percent alpha

        h = ((h % 360) + 360) % 360;
        s /= 100f; l /= 100f;

        var c = (1f - Math.Abs(2f * l - 1f)) * s;
        var x = c * (1f - Math.Abs(h / 60f % 2 - 1f));
        var m = l - c / 2f;

        float r1, g1, b1;
        if (h < 60)       { r1 = c; g1 = x; b1 = 0; }
        else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
        else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
        else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
        else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
        else              { r1 = c; g1 = 0; b1 = x; }

        return new SKColor(
            (byte)((r1 + m) * 255),
            (byte)((g1 + m) * 255),
            (byte)((b1 + m) * 255),
            (byte)(a * 255));
    }

    private static byte ParseColorComponent(string s)
    {
        s = s.Trim();
        if (s.EndsWith('%') && float.TryParse(s[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
            return (byte)(pct / 100f * 255);
        return byte.TryParse(s, out var v) ? v : (byte)0;
    }

    private static SKPoint[] ParsePoints(string pointsStr)
    {
        var nums = pointsStr.Split(new[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        var points = new List<SKPoint>();
        for (int i = 0; i + 1 < nums.Length; i += 2)
        {
            if (TryParseF(nums[i], out var x) && TryParseF(nums[i + 1], out var y))
                points.Add(new SKPoint(x, y));
        }
        return points.ToArray();
    }

    private static string GetAttr(LayoutNode node, string name, string? defaultValue)
    {
        return node.Attributes.TryGetValue(name, out var v) ? v : defaultValue ?? "";
    }

    private static float GetAttrF(LayoutNode node, string name, float defaultValue = 0)
    {
        if (!node.Attributes.TryGetValue(name, out var v)) return defaultValue;
        v = v.Replace("px", "").Trim();
        return TryParseF(v, out var f) ? f : defaultValue;
    }

    /// <summary>An SVG length attribute in user units: a number, px, or a percentage of
    /// <paramref name="basis"/> (SVG 1.1 §7.10: a percentage of the viewport's width for an
    /// x-axis length, of its height for a y-axis one, and of its normalized diagonal for any
    /// other). A percentage read as 0 before, so 'width="100%"' drew nothing
    /// (inline-svg-intrinsic-size-100-percent-2).</summary>
    private static float GetLength(LayoutNode node, string name, float basis, float defaultValue = 0)
    {
        if (!node.Attributes.TryGetValue(name, out var v)) return defaultValue;
        v = v.Trim();
        if (v.EndsWith('%'))
            return TryParseF(v[..^1].Trim(), out var pct) ? pct / 100f * basis : defaultValue;
        return GetAttrF(node, name, defaultValue);
    }

    private static float GetLengthX(LayoutNode node, string name) => GetLength(node, name, _viewport.Width);

    private static float GetLengthY(LayoutNode node, string name) => GetLength(node, name, _viewport.Height);

    private static float NormalizedDiagonal() =>
        MathF.Sqrt(_viewport.Width * _viewport.Width + _viewport.Height * _viewport.Height) / MathF.Sqrt(2f);

    private static bool TryParseF(string s, out float value) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
