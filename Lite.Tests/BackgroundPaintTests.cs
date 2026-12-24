using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Lane 6.H: background layers on inline-level and list-item boxes. CSS 2.1 §14.2:
/// the background image paints and repeats over the element's padding box — for an inline box
/// that is the content area line layout assembled; a list item is an ordinary block box for
/// this layer.</summary>
public static class BackgroundPaintTests
{
    private static string GreenTile()
    {
        var file = Path.Combine(Lite.Conformance.Harness.ConformancePaths.Vendor,
            "css21-official-20110323", "html4", "support", "green15x15.png");
        return "url(data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(file)) + ")";
    }

    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Attributes.TryGetValue("id", out var value) && value == id) return node;
        foreach (var child in node.Children)
            if (FindById(child, id) is { } hit) return hit;
        return null;
    }

    private static (int Green, int Red) Count(SKBitmap bitmap, SKRect area)
    {
        True(area.Width > 3 && area.Height > 3, $"the painted area should be laid out, got {area}");
        var left = Math.Max(1, (int)area.Left + 1);
        var top = Math.Max(1, (int)area.Top + 1);
        var right = Math.Min(bitmap.Width - 1, (int)area.Right - 1);
        var bottom = Math.Min(bitmap.Height - 1, (int)area.Bottom - 1);
        var green = 0;
        var red = 0;
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red == 0 && c.Green == 128 && c.Blue == 0) green++;
                if (c.Red == 255 && c.Green == 0 && c.Blue == 0) red++;
            }
        return (green, red);
    }

    [Test]
    public static void InlineBackgroundImage_PaintsOverTheContentArea()
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{display:inline;font:96px/1 serif;background-color:red}</style></head>" +
            "<body><div id=t>&nbsp;&nbsp;&nbsp;</div></body></html>",
            isSrcdoc: true, "http://test/", 400, 200);
        var node = FindById(page.Root, "t")!;
        node.StyleOverrides["background-image"] = GreenTile();
        node.StyleOverrides["background-repeat"] = "repeat";

        using var bitmap = Drawer.DrawToBitmap(400, 200, page.Root, new Viewport { ViewportHeight = 200 });
        var (green, red) = Count(bitmap, BoxEngine.InlineContentArea(node, node.Box).PaddingBox);
        True(green > 0, "the inline background image should paint over its content area");
        Equal(0, red);
    }

    [Test]
    public static void ListItemBackgroundImage_PaintsOverItsBox()
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{display:list-item;width:60px;height:60px;background-color:red}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 400, 200);
        var node = FindById(page.Root, "t")!;
        node.StyleOverrides["background-image"] = GreenTile();
        node.StyleOverrides["background-repeat"] = "repeat";

        using var bitmap = Drawer.DrawToBitmap(400, 200, page.Root, new Viewport { ViewportHeight = 200 });
        var (green, red) = Count(bitmap, node.Box.PaddingBox);
        True(green > 0, "the list item's background image should paint over its padding box");
        Equal(0, red);
    }

    [Test]
    public static void SvgBackgroundImage_SizesAgainstPositioningAreaAndRasterizes()
    {
        var svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 2 1'>" +
                  "<rect width='2' height='1' fill='green'/></svg>";
        var uri = "url(data:image/svg+xml;base64," +
                  Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg)) + ")";

        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{width:100px;height:100px;background-color:red}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 200, 200);
        var node = FindById(page.Root, "t")!;
        node.StyleOverrides["background-image"] = uri;
        node.StyleOverrides["background-repeat"] = "no-repeat";

        // Ratio 2:1 with no intrinsic width/height: concrete size in 100×100 is 100×50 (CSS Images 3 §5.3).
        using var bitmap = Drawer.DrawToBitmap(200, 200, page.Root, new Viewport { ViewportHeight = 200 });
        var (topGreen, topRed) = Count(bitmap, new SKRect(0, 0, 100, 50));
        var (botGreen, botRed) = Count(bitmap, new SKRect(0, 50, 100, 100));
        True(topGreen > 0, "the SVG background should fill the top 100×50 band");
        Equal(0, topRed);
        Equal(0, botGreen);
        True(botRed > 0, "no-repeat 2:1 SVG should leave the bottom 100×50 band showing the red background");
    }

    [Test]
    public static void BackgroundPosition_ExUsesFontMeasuredXHeight()
    {
        FontRegistry.RegisterFile(Path.Combine(
            Lite.Conformance.Harness.ConformancePaths.Vendor, "wpt", "fonts", "Ahem.ttf"));
        // Ahem's x-height is 0.8em (16px at 20px font-size), so 7.5ex is 120px, not 75px (0.5em).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{font:20px/1 Ahem;width:135px;height:40px;background-color:red}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 200, 100);
        var node = FindById(page.Root, "t")!;
        node.StyleOverrides["background-image"] = GreenTile();
        node.StyleOverrides["background-repeat"] = "no-repeat";
        node.StyleOverrides["background-position"] = "7.5ex 0px";

        using var bitmap = Drawer.DrawToBitmap(200, 100, page.Root, new Viewport { ViewportHeight = 100 });
        var (atMeasured, _) = Count(bitmap, new SKRect(120, 0, 135, 15));
        var (atHalfEm, _) = Count(bitmap, new SKRect(75, 0, 90, 15));
        True(atMeasured > 0, "7.5ex in 20px Ahem should place the 15×15 tile at x=120");
        Equal(0, atHalfEm);
    }

    [Test]
    public static void BackgroundImage_PaintsIntoBorderAreaBehindTransparentBorder()
    {
        // CSS 2.1 §14.2: the padding box is the positioning origin, while the background image
        // paints and tiles into the border box (so it shows through transparent/dotted borders).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{width:60px;height:60px;border:10px solid transparent;background-color:red}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        var node = FindById(page.Root, "t")!;
        node.StyleOverrides["background-image"] = GreenTile();
        node.StyleOverrides["background-repeat"] = "repeat";

        using var bitmap = Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        var (borderGreen, borderRed) = Count(bitmap, new SKRect(0, 0, 80, 10));
        True(borderGreen > 0, "the tiled background image should paint across the top border area");
        Equal(0, borderRed);
    }

    [Test]
    public static void NonHtmlRoot_DoesNotPropagateBodyBackgroundToCanvas()
    {
        // CSS 2.1 §14.2: only an HTML/XHTML html root propagates its body child's background
        // to the canvas; a generic XML root leaves the canvas at its default (white).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}</style></head><body></body></html>",
            isSrcdoc: true, "http://test/", 200, 120);
        var genericRoot = new LayoutNode(null, "GENERIC", "", page.Root.Style);
        var body = new LayoutNode(null, "BODY", "", page.Root.Style);
        body.StyleOverrides["display"] = "block";
        body.StyleOverrides["background-color"] = "red";
        body.StyleOverrides["height"] = "20px";
        genericRoot.Children.Add(body);
        body.Parent = genericRoot;

        using var bitmap = Drawer.DrawToBitmap(200, 120, genericRoot, new Viewport { ViewportHeight = 120 });
        var (_, bodyRed) = Count(bitmap, new SKRect(0, 0, 200, 20));
        var (_, canvasRed) = Count(bitmap, new SKRect(0, 60, 200, 120));
        True(bodyRed > 0, "the body element itself should still paint its own red background");
        Equal(0, canvasRed);
    }

    [Test]
    public static void BackgroundShorthand_DataUriWithSemicolonSurvivesCascade()
    {
        // CSS 2.1 §4.1.1: ';' inside url(data:image/png;base64,...) is part of the URI token,
        // not a declaration separator.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            $"#t{{width:60px;height:60px;background:red {GreenTile()} repeat}}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        var node = FindById(page.Root, "t")!;

        using var bitmap = Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        var (green, red) = Count(bitmap, node.Box.PaddingBox);
        True(green > 0, "the data:image/png;base64 background image should survive declaration splitting and paint green");
        Equal(0, red);
    }

    [Test]
    public static void BackgroundShorthand_ResetsEarlierBackgroundColorToTransparent()
    {
        // CSS 2.1 §14.2.1: a valid `background` shorthand first resets all individual background
        // properties (including background-color) to their initial values (transparent).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{background-color:red;background:bottom fixed;width:60px;height:60px}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        var node = FindById(page.Root, "t")!;

        using var bitmap = Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        var (_, red) = Count(bitmap, node.Box.PaddingBox);
        Equal(0, red);
    }

    [Test]
    public static void Canvas_PaintsItsBackgroundAndAnUndrawnBitmapIsTransparent()
    {
        // HTML §4.12.5: a canvas bitmap starts transparent black; CSS 2.1 §14.2: the canvas
        // element's own background paints under it like any replaced box's. An undrawn canvas
        // used to paint opaque white with no background (clear-on-replaced-element).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0;background:red}" +
            "#t{display:block;width:60px;height:40px;background:green}</style></head>" +
            "<body><canvas id=t></canvas></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        var node = FindById(page.Root, "t")!;

        using var bitmap = Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        var (green, red) = Count(bitmap, node.Box.ContentBox);
        True(green > 0, "the canvas's green background should show through its transparent bitmap");
        Equal(0, red);
    }

    [Test]
    public static void InputAuthorBackground_PaintsOverTheNativeFace()
    {
        // CSS 2.1 §8.1 / §14.2: an input's author background paints to its padding edge like any
        // box's. The text control's native white face was painted over it unconditionally, so
        // blocks-026's `border: 100px solid green; background: green` input showed a white hole
        // inside its green border.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{display:block;width:60px;height:40px;padding:10px;border:10px solid green;background:green}" +
            "#n{display:block;width:60px;height:40px;padding:10px;border:10px solid green}</style></head>" +
            "<body><input id=t type=text><input id=n type=text></body></html>",
            isSrcdoc: true, "http://test/", 160, 160);
        var authored = FindById(page.Root, "t")!;
        var native = FindById(page.Root, "n")!;

        using var bitmap = Drawer.DrawToBitmap(160, 160, page.Root, new Viewport { ViewportHeight = 160 });
        var box = authored.Box.PaddingBox;
        var (green, red) = Count(bitmap, box);
        True(green == ((int)box.Width - 2) * ((int)box.Height - 2),
            $"the author background should fill the input's padding box ({box}), got {green} green pixels");
        Equal(0, red);
        var (nativeGreen, _) = Count(bitmap, native.Box.ContentBox);
        Equal(0, nativeGreen);
    }

    [Test]
    public static void LinearGradient_LengthStopsAndFixupMakeHardEdges()
    {
        // CSS Images 3 §3.4.3: a length position is a fraction of the gradient line, a stop
        // below an earlier one is raised to it, and unpositioned stops spread between their
        // positioned neighbours. Lengths were dropped and every stop spread evenly over the line.
        var node = new LayoutNode(null, "DIV", "", Parser.ParseFragment("<div></div>")[0].Style);
        node.StyleOverrides["background-image"] =
            "linear-gradient(to bottom, red 30px, green 30px, green 50px, red 10px, blue, green)";
        var gradient = node.GetLinearGradient()!;
        var positions = Drawer.ResolveStopPositions(gradient, 100f);
        float[] expected = [0.3f, 0.3f, 0.5f, 0.5f, 0.75f, 1f];
        Equal(expected.Length, positions.Length);
        for (var i = 0; i < expected.Length; i++)
            True(Math.Abs(positions[i] - expected[i]) < 1e-4f, $"stop {i} should sit at {expected[i]}, got {positions[i]}");
    }

    /// <summary>Renders a 60×60 box with an authored (cascaded) background declaration.</summary>
    private static (LayoutNode Node, SKBitmap Bitmap) RenderAuthored(string declaration)
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            $"#t{{width:60px;height:60px;{declaration}}}</style></head>" +
            "<body><div id=t></div></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        var bitmap = Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        return (FindById(page.Root, "t")!, bitmap);
    }

    /// <summary>CSS Images 3 §3.1: without an angle or side a linear gradient runs "to bottom".
    /// The ends also hold when 20px tiles are centred in the 60px box: a tile edge meets each side.</summary>
    private static void RunsRedToBlueDownward(string declaration)
    {
        var (_, bitmap) = RenderAuthored(declaration);
        using (bitmap)
        {
            var top = bitmap.GetPixel(30, 1);
            var bottom = bitmap.GetPixel(30, 58);
            True(top.Red > 200 && top.Blue < 55, $"'{declaration}' should start red at the top, got {top}");
            True(bottom.Blue > 200 && bottom.Red < 55, $"'{declaration}' should end blue at the bottom, got {bottom}");
            foreach (var y in new[] { 1, 30, 58 })
                True(bitmap.GetPixel(2, y) == bitmap.GetPixel(57, y), $"'{declaration}' should not vary along row {y}");
        }
    }

    [Test]
    public static void LinearGradient_WithoutAnAngleRunsTopToBottom()
    {
        // Computing the missing angle threw a NullReferenceException that ended the whole render.
        RunsRedToBlueDownward("background:linear-gradient(red, blue)");
        RunsRedToBlueDownward("background-image:linear-gradient(red, blue)");
    }

    [Test]
    public static void LinearGradient_WithoutAnAngleAcceptsAPosition() =>
        RunsRedToBlueDownward("background:linear-gradient(red, blue) 0 0");

    [Test]
    public static void LinearGradient_WithoutAnAngleAcceptsARepeat() =>
        RunsRedToBlueDownward("background:linear-gradient(red, blue) no-repeat");

    [Test]
    public static void LinearGradient_WithoutAnAngleAcceptsAPositionAndSize() =>
        RunsRedToBlueDownward("background:linear-gradient(red, blue) center / 20px 20px");

    [Test]
    public static void LinearGradient_InTheShorthandIsTheImageNotTheColor()
    {
        // CSS Images 3 §3: a gradient is an <image>. The shorthand split read it as the colour and
        // reset the image to 'none', so nothing painted even with an angle.
        var (_, bitmap) = RenderAuthored("background:linear-gradient(90deg, red, blue)");
        using (bitmap)
        {
            var left = bitmap.GetPixel(1, 30);
            var right = bitmap.GetPixel(58, 30);
            True(left.Red > 200 && left.Blue < 55, $"90deg should start red at the left, got {left}");
            True(right.Blue > 200 && right.Red < 55, $"90deg should end blue at the right, got {right}");
        }

        // The first layer is the topmost, so a later gradient does not displace it.
        var layered = Parser.SplitBackgroundShorthand("url(x.png) , linear-gradient(red, blue)")!;
        Equal("url(x.png)", layered.Single(l => l.Prop == "background-image").Val);
    }

    private const string ComputedStops = "rgba(255, 0, 0, 1), rgba(0, 0, 255, 1))";

    private static string ComputedImage(string gradient)
    {
        var (node, bitmap) = RenderAuthored($"background-image:{gradient}");
        bitmap.Dispose();
        return node.Style.GetPropertyValueSafe("background-image") ?? "";
    }

    [Test]
    public static void LinearGradient_ComputedValueKeepsAMissingAngleMissing()
    {
        Equal("linear-gradient(" + ComputedStops, ComputedImage("linear-gradient(red, blue)"));
        Equal("repeating-linear-gradient(" + ComputedStops, ComputedImage("repeating-linear-gradient(red, blue)"));
    }

    [Test]
    public static void RadialGradient_ComputesWithoutASize()
    {
        // Every form that leaves the width, the height or both out.
        foreach (var options in new[] { "", "circle, ", "10px, ", "closest-side, ", "circle at 10px 10px, " })
        {
            var computed = ComputedImage($"radial-gradient({options}red, blue)");
            True(computed.StartsWith("radial-gradient(") && computed.EndsWith(ComputedStops),
                $"radial-gradient({options}…) should compute, got '{computed}'");
        }
    }

    [Test]
    public static void ConicGradient_ComputesWithoutAnAngleOrACenter()
    {
        Equal("conic-gradient(" + ComputedStops, ComputedImage("conic-gradient(red, blue)"));
        foreach (var options in new[] { "from 90deg", "at 10px 10px" })
        {
            var computed = ComputedImage($"conic-gradient({options}, red, blue)");
            True(computed.StartsWith("conic-gradient(" + options.Split(' ')[0]) && computed.EndsWith(ComputedStops),
                $"conic-gradient({options}, …) should compute, got '{computed}'");
        }
    }

    private static bool IsRed(SKColor c) => c.Red > 200 && c.Blue < 55 && c.Green < 55;
    private static bool IsBlue(SKColor c) => c.Blue > 200 && c.Red < 55 && c.Green < 55;

    /// <summary>Each 20px tile in the column at <paramref name="x"/> runs red to blue downward.</summary>
    private static void TilesDownward(SKBitmap bitmap, string declaration, int x, params int[] tops)
    {
        foreach (var top in tops)
        {
            var start = bitmap.GetPixel(x, top + 1);
            var end = bitmap.GetPixel(x, top + 18);
            True(IsRed(start), $"'{declaration}': the tile at ({x}, {top}) should start red, got {start}");
            True(IsBlue(end), $"'{declaration}': the tile at ({x}, {top}) should end blue, got {end}");
        }
    }

    [Test]
    public static void LinearGradient_TilesAtItsBackgroundSize()
    {
        // CSS Backgrounds 3 §3.9: 'background-size' sizes a gradient's tile, and 'repeat' (the
        // initial value) fills the box with it. One 60px ramp painted instead.
        foreach (var declaration in new[]
                 {
                     "background:linear-gradient(red, blue) center / 20px 20px",
                     "background:linear-gradient(red, blue);background-size:20px 20px",
                     "background-image:linear-gradient(red, blue);background-size:auto 20px",
                     "font-size:10px;background-image:linear-gradient(red, blue);background-size:2em 2em",
                 })
        {
            var (_, bitmap) = RenderAuthored(declaration);
            using (bitmap)
                foreach (var x in new[] { 2, 30, 57 }) TilesDownward(bitmap, declaration, x, 0, 20, 40);
        }

        // The line runs across the tile, not across the box.
        var (_, across) = RenderAuthored("background:linear-gradient(90deg, red, blue) 0 0 / 50% 100%");
        using (across)
            foreach (var left in new[] { 0, 30 })
            {
                True(IsRed(across.GetPixel(left + 1, 30)), $"the tile at {left} should start red");
                True(IsBlue(across.GetPixel(left + 28, 30)), $"the tile at {left} should end blue");
            }
    }

    [Test]
    public static void LinearGradient_HonoursPositionAndRepeat()
    {
        void Paints(string declaration, int x, int y, int columns, int rows)
        {
            var (_, bitmap) = RenderAuthored(declaration);
            using (bitmap)
            {
                TilesDownward(bitmap, declaration, x + 10, Enumerable.Range(0, rows).Select(r => y + 20 * r).ToArray());
                for (var py = 0; py < 60; py++)
                    for (var px = 0; px < 60; px++)
                    {
                        var inside = px >= x && px < x + 20 * columns && py >= y && py < y + 20 * rows;
                        True(bitmap.GetPixel(px, py) != SKColors.White == inside,
                            $"'{declaration}': ({px}, {py}) should be {(inside ? "painted" : "bare")}");
                    }
            }
        }

        Paints("background:linear-gradient(red, blue) center / 20px 20px no-repeat", 20, 20, 1, 1);
        Paints("background:linear-gradient(red, blue) right 10px / 20px 20px no-repeat", 40, 10, 1, 1);
        Paints("background:linear-gradient(red, blue) 0 100% / 20px 20px repeat-x", 0, 40, 3, 1);
        Paints("background-image:linear-gradient(red, blue);background-size:20px 20px;" +
               "background-position:20px 0;background-repeat:repeat-y", 20, 0, 1, 3);
        // A gradient's own layer supplies its values.
        Paints("background-image:linear-gradient(red, blue), url(x.png);background-size:20px 20px, 5px;" +
               "background-position:40px 20px, 0 0;background-repeat:no-repeat, repeat", 40, 20, 1, 1);
        Paints("background:linear-gradient(red, blue) 40px 20px / 20px 20px no-repeat, url(x.png) 0 0 / 5px", 40, 20, 1, 1);
    }

    [Test]
    public static void LinearGradient_WithoutADefiniteSizeFillsThePositioningArea()
    {
        // CSS Images 3 §5.3: a gradient has no dimensions or ratio of its own, so 'auto', 'cover'
        // and 'contain' all take the whole positioning area.
        foreach (var size in new[] { "auto", "cover", "contain", "100%", "100% auto" })
            RunsRedToBlueDownward($"background:linear-gradient(red, blue);background-size:{size}");
    }

    [Test]
    public static void LinearGradient_RepeatsIntoTheBorderArea()
    {
        // CSS 2.1 §14.2: the padding box is the positioning origin and the border box is painted,
        // for a gradient as for a url() image.
        const string declaration = "border:20px solid transparent;background:linear-gradient(red, blue) 0 0 / 20px 20px";
        var (_, bitmap) = RenderAuthored(declaration);
        using (bitmap)
            foreach (var x in new[] { 5, 50, 95 }) TilesDownward(bitmap, declaration, x, 0, 20, 40, 60, 80);
    }

    [Test]
    public static void LinearGradient_InAStyleAttributeTakesAOneValueSize()
    {
        // The omitted height is 'auto'; the computed style reports it as "NaNpx".
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}</style></head><body><div id=t style=\"width:60px;" +
            "height:60px;background-image:linear-gradient(90deg, red, blue);background-size:20px\"></div></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        using var bitmap = Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        foreach (var left in new[] { 0, 20, 40 })
            foreach (var y in new[] { 1, 58 })
            {
                True(IsRed(bitmap.GetPixel(left + 1, y)), $"the tile at ({left}, {y}) should start red, got {bitmap.GetPixel(left + 1, y)}");
                True(IsBlue(bitmap.GetPixel(left + 18, y)), $"the tile at ({left}, {y}) should end blue, got {bitmap.GetPixel(left + 18, y)}");
            }
    }

    private static SKBitmap RenderPage(string css)
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><html><head><style>{css}</style></head><body></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        return Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
    }

    [Test]
    public static void BodyGradient_PaintsOnTheCanvas()
    {
        // CSS 2.1 §14.2: the body's background becomes the canvas's and is positioned against the
        // root's box, here 60px high with the body's margins, which it repeats from.
        foreach (var property in new[] { "background", "background-image" })
        {
            using var bitmap = RenderPage($"body{{margin:10px;height:40px;{property}:linear-gradient(red, blue)}}");
            foreach (var x in new[] { 1, 60, 118 })
                foreach (var top in new[] { 0, 60 })
                {
                    True(IsRed(bitmap.GetPixel(x, top + 1)), $"{property}: ({x}, {top + 1}) should be red, got {bitmap.GetPixel(x, top + 1)}");
                    True(IsBlue(bitmap.GetPixel(x, top + 58)), $"{property}: ({x}, {top + 58}) should be blue, got {bitmap.GetPixel(x, top + 58)}");
                }
        }
    }

    [Test]
    public static void BodyGradient_TilesOverTheWholeCanvas()
    {
        const string background = "background:linear-gradient(red, blue) 0 0 / 20px 20px";
        using var bitmap = RenderPage($"body{{margin:10px;height:40px;{background}}}");
        foreach (var x in new[] { 1, 60, 118 }) TilesDownward(bitmap, background, x, 0, 20, 40, 60, 80, 100);
    }

    [Test]
    public static void RootGradient_KeepsTheBodyBackgroundInTheBodyBox()
    {
        // §14.2: only a root whose background is transparent with no image takes the body's.
        // Lite paints no radial or conic gradient, but the root still has an image then.
        foreach (var image in new[] { "linear-gradient(red, blue)", "radial-gradient(red, blue)", "conic-gradient(red, blue)" })
        {
            using var bitmap = RenderPage($"html{{height:120px;background:{image}}}" +
                "body{margin:20px;height:40px;background:lime}");
            for (var y = 0; y < 120; y++)
                for (var x = 0; x < 120; x++)
                {
                    var inBody = x is >= 20 and < 100 && y is >= 20 and < 60;
                    True(bitmap.GetPixel(x, y) == new SKColor(0, 255, 0) == inBody,
                        $"html {image}: ({x}, {y}) should {(inBody ? "" : "not ")}be the body's lime, got {bitmap.GetPixel(x, y)}");
                }
            if (!image.StartsWith("linear")) continue;
            True(IsRed(bitmap.GetPixel(5, 1)), $"the root's gradient should start red, got {bitmap.GetPixel(5, 1)}");
            True(IsBlue(bitmap.GetPixel(5, 118)), $"the root's gradient should end blue, got {bitmap.GetPixel(5, 118)}");
        }
    }

    /// <summary>Renders a 60×60 box whose background comes from its style attribute, in a 120px
    /// viewport, after running <paramref name="script"/>.</summary>
    private static SKBitmap RenderInline(string style, string sheet = "", string? script = null)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>body{{margin:0}}#t{{width:60px;height:60px}}{sheet}</style></head>" +
            $"<body><div id=t style=\"{style}\"></div></body></html>",
            isSrcdoc: true, "http://test/", 120, 120);
        if (script is not null)
            page.Engine!.RawEngine.Execute($"{{ const el = document.getElementById('t'); {script} }}");
        return Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
    }

    /// <summary>The image covers <paramref name="expected"/> in the 60×60 box and nothing else.</summary>
    private static void PaintsInline(SKRectI expected, string style, string sheet = "", string? script = null)
    {
        using var bitmap = RenderInline(style, sheet, script);
        var painted = SKRectI.Empty;
        var count = 0;
        for (var y = 0; y < 60; y++)
            for (var x = 0; x < 60; x++)
            {
                if (bitmap.GetPixel(x, y) == SKColors.White) continue;
                var pixel = new SKRectI(x, y, x + 1, y + 1);
                painted = count++ == 0 ? pixel : SKRectI.Union(painted, pixel);
            }
        var label = $"style=\"{style.Replace(GreenTile(), "url(tile)")}\" {sheet.Replace(GreenTile(), "url(tile)")} {script}";
        True(painted == expected && count == expected.Width * expected.Height,
            $"{label}: should paint {expected}, got {count} pixels in {painted}");
    }

    private const string Ramp = "linear-gradient(red, blue)";

    [Test]
    public static void InlineBackgroundShorthand_PlacesAndRepeatsTheImage()
    {
        // The style attribute reaches the painter through the computed style, whose
        // 'background-position' and 'background-repeat' read back empty.
        PaintsInline(new SKRectI(30, 20, 45, 35), $"background:{GreenTile()} 30px 20px no-repeat");
        PaintsInline(new SKRectI(0, 20, 60, 35), $"background:{GreenTile()} 30px 20px repeat-x");
        PaintsInline(new SKRectI(30, 20, 50, 40), $"background:{Ramp} 30px 20px / 20px 20px no-repeat");
        PaintsInline(new SKRectI(30, 0, 50, 60), $"background:{Ramp} 30px 20px / 20px 20px repeat-y");
    }

    [Test]
    public static void InlineBackgroundLonghands_PlaceAndRepeatTheImage()
    {
        PaintsInline(new SKRectI(30, 20, 45, 35),
            $"background-image:{GreenTile()};background-position:30px 20px;background-repeat:no-repeat");
        PaintsInline(new SKRectI(30, 0, 45, 60),
            $"background-image:{GreenTile()};background-position:30px 20px;background-repeat:repeat-y");
        PaintsInline(new SKRectI(30, 20, 50, 40),
            $"background-image:{Ramp};background-size:20px 20px;background-position:30px 20px;background-repeat:no-repeat");
        PaintsInline(new SKRectI(0, 20, 60, 40),
            $"background-image:{Ramp};background-size:20px 20px;background-position:30px 20px;background-repeat:repeat-x");
    }

    [Test]
    public static void InlineBackground_ResolvesPercentagesAgainstTheBox()
    {
        // CSS Backgrounds 3 §3.6, §3.9: against the positioning area; the computed style used the
        // viewport, which is twice as wide.
        PaintsInline(new SKRectI(0, 0, 30, 15), $"background:{GreenTile()} 0 0 / 50% 25% no-repeat");
        PaintsInline(new SKRectI(0, 0, 30, 15), $"background-image:{Ramp};background-size:50% 25%;background-repeat:no-repeat");
        PaintsInline(new SKRectI(45, 45, 60, 60), $"background:{GreenTile()} 100% 100% no-repeat");
        PaintsInline(new SKRectI(45, 0, 60, 15), $"background:{GreenTile()} right top no-repeat");
        PaintsInline(new SKRectI(20, 20, 40, 40), $"background:{Ramp} center / 20px 20px no-repeat");
        PaintsInline(new SKRectI(10, 40, 30, 60),
            $"background-image:{Ramp};background-size:20px 20px;background-position:25% 100%;background-repeat:no-repeat");
    }

    [Test]
    public static void InlineBackground_ResolvesFontRelativeLengthsAgainstTheElement()
    {
        PaintsInline(new SKRectI(30, 20, 50, 40),
            $"font-size:10px;background:{Ramp} 3em 2em / 2em 2em no-repeat");
    }

    [Test]
    public static void InlineBackground_GivesEachLayerItsOwnPositionAndRepeat()
    {
        // The first layer names neither; the second one's must not move up to it.
        PaintsInline(new SKRectI(0, 0, 60, 60), $"background:{Ramp}, url(x.png) 30px 20px no-repeat");
        PaintsInline(new SKRectI(0, 0, 60, 60), $"background:{Ramp}, url(x.png) 0 0 / 5px no-repeat");
        PaintsInline(new SKRectI(0, 0, 60, 60), "", $"#t{{background:{Ramp}, url(x.png) 30px 20px / 5px no-repeat}}");
        PaintsInline(new SKRectI(30, 20, 50, 40), $"background:{Ramp} 30px 20px / 20px 20px no-repeat, url(x.png)");
        PaintsInline(new SKRectI(30, 20, 50, 40), $"background:url(x.png), {Ramp} 30px 20px / 20px 20px no-repeat");
    }

    [Test]
    public static void InlineBackground_CascadesAgainstRules()
    {
        // CSS 2.1 §6.4.3: the attribute beats a normal rule; §6.4.2: an !important rule beats a
        // normal attribute declaration, and an !important attribute declaration beats both.
        var inline = $"background:{GreenTile()} 30px 20px no-repeat";
        PaintsInline(new SKRectI(30, 20, 45, 35), inline, "#t{background-position:5px 5px;background-repeat:repeat-x}");
        PaintsInline(new SKRectI(5, 5, 20, 20), inline, "#t{background-position:5px 5px!important}");
        PaintsInline(new SKRectI(0, 20, 60, 35), inline, "#t{background-repeat:repeat-x!important}");
        PaintsInline(new SKRectI(30, 20, 45, 35), inline + "!important",
            "#t{background-position:5px 5px!important;background-repeat:repeat-x!important}");
        // A rule that starts to match later cascades the same way.
        PaintsInline(new SKRectI(5, 5, 20, 20), inline, ".a{background-position:5px 5px!important}", "el.className = 'a';");
        // Longhands the attribute leaves out come from the rule.
        PaintsInline(new SKRectI(5, 20, 20, 35), "background-repeat:no-repeat", $"#t{{background:{GreenTile()} 5px 20px}}");
        PaintsInline(new SKRectI(30, 20, 45, 35), "background-position:30px 20px", $"#t{{background:{GreenTile()} no-repeat}}");
    }

    [Test]
    public static void InlineBackground_FollowsScriptedStyles()
    {
        var inline = $"background:{GreenTile()} 30px 20px no-repeat";
        PaintsInline(new SKRectI(0, 20, 60, 35), inline, script: "el.style.backgroundRepeat = 'repeat-x';");
        PaintsInline(new SKRectI(5, 5, 20, 20), inline, script: "el.style.backgroundPosition = '5px 5px';");
        PaintsInline(new SKRectI(5, 5, 20, 20), $"background-image:{GreenTile()}",
            script: "el.style.backgroundPosition = '5px 5px'; el.style.setProperty('background-repeat', 'no-repeat');");
    }

    [Test]
    public static void InlineBackground_LeavesWithTheRemovedDeclaration()
    {
        // CSSOM §6.6.1: removing a declaration takes it out of the style attribute, so the cascade
        // runs without it.
        var inline = $"background:{GreenTile()} 30px 20px no-repeat";
        PaintsInline(SKRectI.Empty, "background-color:red;width:20px", script: "el.style.backgroundColor = ''; el.style.width = '';");
        PaintsInline(SKRectI.Empty, inline, script: "el.style.background = '';");
        PaintsInline(SKRectI.Empty, inline, script: "el.style.removeProperty('background');");
        PaintsInline(SKRectI.Empty, inline, script: "el.style.cssText = '';");
        PaintsInline(SKRectI.Empty, inline, script: "el.removeAttribute('style');");
        // The rule the declaration hid applies again.
        PaintsInline(new SKRectI(0, 0, 60, 60), "background-color:white", "#t{background-color:red}", "el.style.backgroundColor = '';");
        PaintsInline(new SKRectI(5, 5, 20, 20), inline, $"#t{{background:{GreenTile()} 5px 5px no-repeat}}", "el.style.background = '';");
        // One longhand of a shorthand: the rest of the shorthand stays.
        PaintsInline(new SKRectI(0, 20, 60, 35), $"background:{GreenTile()} 0 20px no-repeat", script: "el.style.backgroundRepeat = 'repeat-x';");
        PaintsInline(new SKRectI(30, 20, 45, 35), inline + " red", script: "el.style.backgroundColor = '';");
    }

    [Test]
    public static void InlineBackground_ScriptedShorthandReplacesEveryLonghand()
    {
        var inline = $"background:{GreenTile()} 30px 20px no-repeat";
        foreach (var write in new[] { "el.style.background = 'green';", "el.style.setProperty('background', 'green');",
                     "el.style.cssText = 'background: green';" })
        {
            using var bitmap = RenderInline(inline, script: write);
            foreach (var (x, y) in new[] { (2, 2), (35, 25), (57, 57) })
                True(bitmap.GetPixel(x, y) == new SKColor(0, 128, 0), $"{write} paints the whole box green, got {bitmap.GetPixel(x, y)} at {x},{y}");
        }
        PaintsInline(new SKRectI(5, 5, 20, 20), "background-color:red;background-size:40px 40px",
            script: $"el.style.background = '{GreenTile()} 5px 5px no-repeat';");
        PaintsInline(new SKRectI(5, 5, 25, 25), "", script: $"el.style.background = '{Ramp} 5px 5px / 20px 20px no-repeat';");
        PaintsInline(new SKRectI(30, 20, 50, 40), "background-color:red",
            script: $"el.style.background = 'url(x.png), {Ramp} 30px 20px / 20px 20px no-repeat';");
        // A later longhand write goes on top of the shorthand.
        PaintsInline(new SKRectI(5, 0, 20, 60), "",
            script: $"el.style.background = '{GreenTile()} 5px 0 no-repeat'; el.style.backgroundRepeat = 'repeat-y';");
    }

    [Test]
    public static void InlineBackground_FollowsTheStyleAttribute()
    {
        using (var bitmap = RenderInline("", script: "el.setAttribute('style', 'background-color:blue;width:20px');"))
            True(bitmap.GetPixel(10, 30) == SKColors.Blue && bitmap.GetPixel(30, 30) == SKColors.White,
                $"the new attribute paints 20px of blue, got {bitmap.GetPixel(10, 30)} and {bitmap.GetPixel(30, 30)}");
        PaintsInline(new SKRectI(5, 5, 20, 20), "background-color:red;width:20px",
            script: $"el.setAttribute('style', 'background:{GreenTile()} 5px 5px no-repeat');");
        PaintsInline(new SKRectI(0, 0, 20, 60), $"background:{GreenTile()} 30px 20px no-repeat",
            script: "el.style.backgroundColor = 'red'; el.setAttribute('style', 'background-color:blue;width:20px');");
    }

    [Test]
    public static void InlineBackground_BeatsARuleThatStartsToMatch()
    {
        var inline = $"background:{GreenTile()} 30px 20px no-repeat";
        const string rule = ".a{background-repeat:repeat;background-position:0 0}";
        PaintsInline(new SKRectI(30, 20, 45, 35), inline, rule, "el.className = 'a';");
        PaintsInline(new SKRectI(30, 20, 45, 35), "", rule, $"el.style.background = '{GreenTile()} 30px 20px no-repeat'; el.className = 'a';");
        PaintsInline(new SKRectI(30, 20, 45, 35), "", rule, $"el.setAttribute('style', '{inline}'); el.className = 'a';");
        // CSS 2.1 §6.4.2: an !important attribute declaration also beats an !important rule.
        PaintsInline(new SKRectI(30, 20, 45, 35), inline + "!important",
            ".a{background-repeat:repeat!important;background-position:0 0!important}", "el.className = 'a';");
    }

    [Test]
    public static void InlineBackground_ScriptedStylesLoseToImportantRules()
    {
        const string blue = "#t{background-color:blue!important}";
        foreach (var write in new[] { "el.style.backgroundColor = 'red';", "el.style.background = 'red';",
                     "el.style.backgroundColor = 'red'; el.style.backgroundColor = '';", "el.setAttribute('style', 'background:red');" })
        {
            using var bitmap = RenderInline("background-color:yellow", blue, write);
            True(bitmap.GetPixel(30, 30) == SKColors.Blue, $"{write} must not beat the !important rule, got {bitmap.GetPixel(30, 30)}");
        }
        using var important = RenderInline("", blue, "el.style.setProperty('background-color', 'red', 'important');");
        True(important.GetPixel(30, 30) == SKColors.Red, $"an !important inline declaration wins, got {important.GetPixel(30, 30)}");
    }

    [Test]
    public static void TinyTiles_PaintInsteadOfRepeatingWithoutEnd()
    {
        foreach (var image in new[] { "linear-gradient(lime, lime)", GreenTile() })
            foreach (var size in new[] { "0.05px 0.05px", "0.00001px 100%" })
            {
                SKColor? pixel = null;
                var paint = new Thread(() =>
                {
                    using var bitmap = RenderInline($"background-image:{image};background-size:{size}");
                    pixel = bitmap.GetPixel(30, 30);
                }) { IsBackground = true };
                paint.Start();
                True(paint.Join(30_000), $"{size}: painting should end");
                True(pixel is { Green: > 0, Red: 0 }, $"{size}: the image should cover the box, got {pixel}");
            }
    }

    private static string Longhands(string shorthand) =>
        string.Join("; ", Parser.SplitBackgroundShorthand(shorthand)!
            .Where(l => l.Prop is "background-position" or "background-size" or "background-color")
            .Select(l => $"{l.Prop["background-".Length..]}: {l.Val}"));

    [Test]
    public static void BackgroundShorthand_ReadsTheSizeAfterTheSlash()
    {
        // CSS Backgrounds 3 §3.10: <bg-position> [ / <bg-size> ]?. The '/' was read as the colour
        // and the size as the rest of the position.
        Equal("position: center; color: transparent; size: 20px 20px", Longhands("linear-gradient(red, blue) center / 20px 20px"));
        Equal("position: center; color: transparent; size: 20px 20px", Longhands("url(a/b.png) center/20px 20px no-repeat"));
        Equal("position: left top; color: green; size: 50% auto", Longhands("green url(a.png) left top / 50% auto"));
        Equal("position: 0 0; color: rgb(0 128 0 / 50%); size: cover", Longhands("url(a.png) 0 0 / cover rgb(0 128 0 / 50%)"));
        // Without a size the split names none: a rule's text can lose the 'background-size' that
        // follows its shorthand, so an 'auto' here would override it.
        Equal("position: 0 0; color: green", Longhands("url(a.png) 0 0 green"));
        // The painted (first) image's layer supplies the position and size, the last one the colour.
        Equal("position: 1px 2px; color: green; size: 3px 4px", Longhands("url(a.png) 1px 2px / 3px 4px, url(b.png) 5px 6px / 7px 8px green"));
        Equal("position: 1px 2px; color: transparent; size: auto", Longhands("url(a.png) 1px 2px, url(b.png) 5px 6px / 7px 8px"));
    }

    [Test]
    public static void BackgroundShorthand_SizesAndPlacesAUrlImage()
    {
        var (_, bitmap) = RenderAuthored($"background:red {GreenTile()} center / 30px 30px no-repeat");
        using (bitmap)
        {
            var (green, red) = Count(bitmap, new SKRect(15, 15, 45, 45));
            True(green > 0, "the image should paint 30px square in the middle of the box");
            Equal(0, red);
            var (outside, _) = Count(bitmap, new SKRect(0, 0, 60, 15));
            var (below, _) = Count(bitmap, new SKRect(0, 45, 60, 60));
            Equal(0, outside + below);
        }
    }

    [Test]
    public static void RadialGradient_ComputedCenterKeepsItsY()
    {
        var computed = ComputedImage("radial-gradient(circle at 10px 20px, red, blue)");
        True(computed.Contains("at 10px 20px"), $"the center should stay at 10px 20px, got '{computed}'");
    }

    [Test]
    public static void FirstLineBackground_PaintsOnlyTheFirstLineBandOnAnOwnTextParagraph()
    {
        // CSS 2.1 §5.12.1: p:first-line { background: green } paints the FIRST line's band —
        // the line's inline content extent — and no later line. A <p> whose content is folded
        // own text (no element children) lays out through BoxEngine's own-text path and paints
        // through PaintTextBlock; neither used to record or paint the band, so the paragraph
        // rendered its first-line colour on no background at all (c25-pseudo-elmnt-000's
        // white-on-white paragraphs).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#t{width:150px;font:16px/20px serif}" +
            "p:first-line{background:green}</style></head>" +
            "<body><p id=t>Hello first line and a second line that wraps onto more lines</p></body></html>",
            isSrcdoc: true, "http://test/", 400, 200);
        var node = FindById(page.Root, "t")!;

        using var bitmap = Drawer.DrawToBitmap(400, 200, page.Root, new Viewport { ViewportHeight = 200 });

        // Layout half (layout runs during the draw): the own-text path must record the band edges.
        True(node.FirstLineEdges.HasValue,
            $"the own-text layout path should record the ::first-line band edges (flstyles={(node.FirstLineStyles?.Count ?? -1)} children={node.Children.Count} textlen={node.DisplayText.Length})");
        var edges = node.FirstLineEdges!.Value;
        True(edges.Height > 0 && edges.ContentRight > edges.ContentLeft,
            $"the recorded band should have extent, got {edges}");

        var content = node.Box.ContentBox;
        var lineHeight = edges.Height;
        int GreenIn(float top, float bottom)
        {
            var green = 0;
            for (var y = (int)top + 1; y < (int)bottom - 1; y++)
                for (var x = (int)content.Left + 1; x < (int)content.Right - 1; x++)
                {
                    var c = bitmap.GetPixel(x, y);
                    if (c.Red == 0 && c.Green == 128 && c.Blue == 0) green++;
                }
            return green;
        }
        // Paint half: the band paints on the first line...
        var firstLine = GreenIn(content.Top, content.Top + lineHeight);
        True(firstLine > 100, $"the first line should show the green band, got {firstLine} green px");
        // ...and on no later line (the paragraph wraps to several lines at 150px).
        var laterLines = GreenIn(content.Top + lineHeight, content.Bottom);
        Equal(0, laterLines);
    }
}
