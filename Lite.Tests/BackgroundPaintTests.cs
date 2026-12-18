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
