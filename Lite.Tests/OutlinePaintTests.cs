using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §18.4 outlines (they apply to all elements, paint outside the border edge
/// and take the border styles' looks) and the §8.5.3 shaded border styles.</summary>
public static class OutlinePaintTests
{
    private static SKBitmap Render(string css, string body)
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" + css + "</style></head><body>" + body + "</body></html>",
            isSrcdoc: true, "http://test/", 400, 200);
        return Drawer.DrawToBitmap(400, 200, page.Root, new Viewport { ViewportHeight = 200 });
    }

    [Test]
    public static void ListItem_PaintsItsOutline()
    {
        // §18.4: outlines apply to all elements; a display:list-item box painted only its
        // marker (outline-applies-to-010).
        using var bitmap = Render("#t{display:list-item;margin:20px 0 0 40px;width:50px;height:50px;outline:solid blue 5px}",
            "<div id=t></div>");
        True(bitmap.GetPixel(37, 40) == SKColors.Blue, $"the outline's left side at x 37, got {bitmap.GetPixel(37, 40)}");
        True(bitmap.GetPixel(60, 17) == SKColors.Blue, $"the outline's top side at y 17, got {bitmap.GetPixel(60, 17)}");
        True(bitmap.GetPixel(60, 40) != SKColors.Blue, "the box's inside stays unpainted");
    }

    [Test]
    public static void DoubleOutline_PaintsTwoSeparateRings()
    {
        // §18.4 + §8.5.3: a 'double' outline of 'medium' (3px) width is a 1px line, a 1px gap
        // and a 1px line; one 3px stroke read as a single box (outline-style-005).
        using var bitmap = Render("#t{margin:20px;width:50px;height:50px;outline:double blue}",
            "<div id=t></div>");
        // The border box spans x 20..70; the outline rings sit at x 17 and x 19, the gap at 18.
        True(bitmap.GetPixel(17, 45) == SKColors.Blue, $"outer ring at x 17, got {bitmap.GetPixel(17, 45)}");
        True(bitmap.GetPixel(18, 45) != SKColors.Blue, $"gap at x 18, got {bitmap.GetPixel(18, 45)}");
        True(bitmap.GetPixel(19, 45) == SKColors.Blue, $"inner ring at x 19, got {bitmap.GetPixel(19, 45)}");
        True(bitmap.GetPixel(18, 18) != SKColors.Blue, "the rings stay apart at the corner");
    }

    [Test]
    public static void DottedOutline_StartsItsDotsOnWholePixels()
    {
        // outline-016: with an odd width the dots' ends were half-covered grey pixels.
        using var bitmap = Render("#t{margin:20px;width:49px;height:49px;outline:dotted 3px black}", "<div id=t></div>");
        for (var x = 17; x < 72; x++)
        foreach (var y in new[] { 18, 70 })
        {
            var p = bitmap.GetPixel(x, y);
            True(p.Red is 0 or 255, $"pixel {x},{y} is {p}, neither dot nor gap");
        }
    }

    [Test]
    public static void ClippingCell_StillShowsItsBorders()
    {
        // border-collapse-004: 'overflow' clips a cell's content, not its border, whose outer half
        // lies beyond the cell's own box in the collapsing model (§17.6.2).
        foreach (var model in new[] { "collapse", "separate" })
        {
            using var bitmap = Render($"table{{border-collapse:{model};border-spacing:0}} td{{border-left:20px solid blue;overflow:hidden;width:50px;height:50px;padding:0}}",
                "<table><tr><td></td></tr></table>");
            foreach (var x in new[] { 1, 10, 18 })
                True(bitmap.GetPixel(x, 25) == SKColors.Blue, $"{model}: the border at x {x} is {bitmap.GetPixel(x, 25)}");
        }
    }

    [Test]
    public static void HiddenOutlineStyle_IsInvalidSoTheEarlierStyleStands()
    {
        // §18.4: 'outline-style' takes the border styles except 'hidden'. The declaration is
        // invalid and ignored, so 'solid' stands (outline-style-hidden-001).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>#a { outline-style: solid; outline-style: hidden }" +
            "#b { outline: hidden 5px green } #c { outline: solid 5px green; outline: 5px hidden green }</style>" +
            "<body><div id=a>a</div><div id=b>b</div><div id=c>c</div></body>",
            isSrcdoc: true, "http://test/", 400, 200);
        LayoutNode? Find(LayoutNode n, string id) { if (n.Id == id) return n; foreach (var c in n.Children) if (Find(c, id) is { } f) return f; return null; }
        True(Find(page.Root, "a")!.GetOutlineStyle() == BorderStyle.Solid, $"#a keeps solid, got {Find(page.Root, "a")!.GetOutlineStyle()}");
        True(Find(page.Root, "b")!.GetOutlineStyle() == BorderStyle.None, $"#b's shorthand is invalid, got {Find(page.Root, "b")!.GetOutlineStyle()}");
        True(Find(page.Root, "c")!.GetOutlineStyle() == BorderStyle.Solid, $"#c keeps the earlier shorthand, got {Find(page.Root, "c")!.GetOutlineStyle()}");
    }

    [Test]
    public static void RoundedGrooveBorder_ShadesItsHalvesBySide()
    {
        // §8.5.3: a groove's top/left outer half is dark and its bottom/right outer half light;
        // with 'border-radius' the border painted as one solid band (border-style-010).
        using var bitmap = Render("#t{margin:10px;width:100px;height:100px;border:20px groove black;border-radius:20px}",
            "<div id=t></div>");
        // Border box 10..150. The top side's outer half is y 10..20, its inner half y 20..30;
        // the bottom side's outer half y 140..150, its inner half y 130..140.
        var topOuter = bitmap.GetPixel(80, 14);
        var topInner = bitmap.GetPixel(80, 26);
        var bottomOuter = bitmap.GetPixel(80, 145);
        var bottomInner = bitmap.GetPixel(80, 134);
        True(topOuter.Red < topInner.Red, $"top: outer {topOuter} darker than inner {topInner}");
        True(bottomOuter.Red > bottomInner.Red, $"bottom: outer {bottomOuter} lighter than inner {bottomInner}");
    }

    [Test]
    public static void DoubleBorder_InnerLinesMeetAtTheCorners()
    {
        // §8.5.3: two lines and the space between them; each is a closed ring.
        using var bitmap = Render("#t{margin:20px;width:50px;height:50px;border:9px double black}", "<div id=t></div>");
        for (var i = 20; i < 88; i++)
        foreach (var (x, y) in new[] { (i, 20), (i, 87), (20, i), (87, i) })
        {
            True(bitmap.GetPixel(x, y).Red < 20, $"the outer ring is open at {x},{y}");
            if (i is >= 26 and < 82)
            {
                var (ix, iy) = (x == 20 ? 26 : x == 87 ? 81 : x, y == 20 ? 26 : y == 87 ? 81 : y);
                True(bitmap.GetPixel(ix, iy).Red < 20, $"the inner ring is open at {ix},{iy}");
            }
        }
        for (var i = 24; i < 84; i++) True(bitmap.GetPixel(i, 24).Red > 235, $"the gap is inked at {i},24");
    }
}
