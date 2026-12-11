using Lite;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §18.4 outlines: they apply to all elements, paint outside the border edge
/// and take the border styles' looks.</summary>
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
}
