using Lite;
using Lite.Layout;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Inline SVG painting: named colours, no phantom stroke, viewport clipping.</summary>
public static class SvgRenderTests
{
    [Test]
    public static void InlineSvgRect_PaintsItsNamedFillEdgeToEdgeAndClipsToTheViewport()
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><body style=\"margin:0\"><svg height=\"50\" style=\"position:absolute;left:10px;top:10px\">" +
            "<rect x=\"0\" y=\"0\" width=\"200\" height=\"100\" fill=\"blue\"/></svg></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        using var bitmap = Drawer.DrawToBitmap(400, 200, page.Root, new Viewport { ViewportHeight = 200 });
        // fill="blue" used to paint black, and a missing stroke drew a white 1px outline.
        True(bitmap.GetPixel(10, 10) == SKColors.Blue, $"corner must be solid blue, got {bitmap.GetPixel(10, 10)}");
        True(bitmap.GetPixel(100, 59) == SKColors.Blue, $"inside must be blue, got {bitmap.GetPixel(100, 59)}");
        True(bitmap.GetPixel(100, 61) == SKColors.White, $"the 50px viewport must clip the rect, got {bitmap.GetPixel(100, 61)}");
    }

    [Test]
    public static void InlineSvg_PercentLengthsAndViewBoxMeetFollowTheViewport()
    {
        // SVG 1.1 §7.10: a percentage length is a percentage of the viewport (the viewBox when
        // there is one); §7.8: the viewBox maps in with one uniform scale, centred
        // (xMidYMid meet). A 100x200 viewBox in a 60x60 svg is drawn 30x60 from x=15, and its
        // rects at x=-50% and x=100% (of the viewBox's 100 user units) fill the 15px bands either
        // side. Percentages used to read 0 and the viewBox stretched to 60x60.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><body style=\"margin:0\">" +
            "<div style=\"width:60px;height:60px\"><svg viewBox=\"0 0 100 200\" width=\"100%\" height=\"100%\" style=\"display:block\">" +
            "<rect x=\"-50%\" y=\"0\" width=\"50%\" height=\"100%\" fill=\"green\"/>" +
            "<rect x=\"100%\" y=\"0\" width=\"50%\" height=\"100%\" fill=\"blue\"/></svg></div>" +
            "<div style=\"width:60px;height:60px\"><svg width=\"100%\" height=\"100%\" style=\"display:block\">" +
            "<rect x=\"0\" y=\"0\" width=\"100%\" height=\"100%\" fill=\"green\"/></svg></div></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        using var bitmap = Drawer.DrawToBitmap(200, 200, page.Root, new Viewport { ViewportHeight = 200 });
        var green = new SKColor(0, 128, 0);
        True(bitmap.GetPixel(5, 30) == green, $"the left band (x 0..15) is the x=-50% rect, got {bitmap.GetPixel(5, 30)}");
        True(bitmap.GetPixel(30, 30) == SKColors.White, $"the viewBox's own 30px (x 15..45) is empty, got {bitmap.GetPixel(30, 30)}");
        True(bitmap.GetPixel(55, 30) == SKColors.Blue, $"the right band (x 45..60) is the x=100% rect, got {bitmap.GetPixel(55, 30)}");
        True(bitmap.GetPixel(30, 90) == green && bitmap.GetPixel(58, 118) == green,
            $"width/height 100% without a viewBox fill the 60x60 viewport, got {bitmap.GetPixel(30, 90)} / {bitmap.GetPixel(58, 118)}");
    }

    [Test]
    public static void InlineSvg_PaintsItsOwnBorderAndPaddingAroundTheDrawing()
    {
        // CSS 2.1 §8.3–§8.5 on a replaced box: the <svg>'s border paints outside its padding,
        // and the drawing sits in the content box (inline-svg-margin-padding-border).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><body style=\"margin:0\"><svg viewBox=\"0 0 100 100\" " +
            "style=\"display:block;width:60px;height:60px;padding:10px;border:10px solid blue\">" +
            "<rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"green\"/></svg></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        using var bitmap = Drawer.DrawToBitmap(200, 200, page.Root, new Viewport { ViewportHeight = 200 });
        True(bitmap.GetPixel(5, 50) == SKColors.Blue, $"the 10px border paints, got {bitmap.GetPixel(5, 50)}");
        True(bitmap.GetPixel(15, 50) == SKColors.White, $"the padding is clear, got {bitmap.GetPixel(15, 50)}");
        True(bitmap.GetPixel(50, 50) == new SKColor(0, 128, 0), $"the drawing fills the content box, got {bitmap.GetPixel(50, 50)}");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
