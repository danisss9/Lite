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
}
