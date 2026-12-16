using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §16.3.1 with the <c>text-decoration-color</c> extension: a decoration line
/// takes the colour of the box that declares it, unless that box states a colour of its own —
/// content-070's reference paints an <c>ins</c>'s underline black over its green text.</summary>
public static class TextDecorationColorTests
{
    private static SkiaSharp.SKBitmap Render(string css, string body)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><style>body{{margin:0}} {css}</style>{body}",
            isSrcdoc: true, "http://test/", 200, 80);
        BoxEngine.Layout(page.Root, 200, 80);
        return Drawer.DrawToBitmap(200, 80, page.Root, new Viewport { ViewportHeight = 80 });
    }

    /// <summary>The darkest pixel of the row under the baseline: the underline's own colour where
    /// the line is stated, so the reading does not depend on where the glyphs happen to fall.</summary>
    private static SkiaSharp.SKColor UnderlineColour(SkiaSharp.SKBitmap bitmap)
    {
        var best = SkiaSharp.SKColors.Transparent;
        var bestLuma = int.MaxValue;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                var luma = (pixel.Red + pixel.Green + pixel.Blue) / 3;
                if (pixel.Alpha == 0 || luma >= bestLuma) continue;
                // The underline is a solid row: it must span the whole line to win.
                var run = 0;
                for (var x2 = 0; x2 < bitmap.Width; x2++)
                    if (bitmap.GetPixel(x2, y).Red == pixel.Red && bitmap.GetPixel(x2, y).Green == pixel.Green &&
                        bitmap.GetPixel(x2, y).Blue == pixel.Blue) run++;
                if (run < 40) continue;
                best = pixel;
                bestLuma = luma;
            }
        return best;
    }

    [Test]
    public static void TextDecorationColor_StatesTheColourOfTheLine()
    {
        // The reference's shape: a green 'ins' whose underline is stated black.
        using var stated = Render("ins { color: green; text-decoration-color: black }", "<ins>2000-01-01T00:00:00-08:00</ins>");
        var statedLine = UnderlineColour(stated);
        if (statedLine.Red > 60 || statedLine.Green > 60 || statedLine.Blue > 60)
            throw new Exception($"the stated black underline must be black, got {statedLine}");

        // Without it, §16.3.1 takes the decorating box's own colour: the same green 'ins' draws a
        // green line (the test page's own shape, whose ::before is green and whose 'ins' colour is
        // the initial black — see the case below).
        using var unstated = Render("ins { color: green }", "<ins>2000-01-01T00:00:00-08:00</ins>");
        var unstatedLine = UnderlineColour(unstated);
        if (unstatedLine.Green < 100 || unstatedLine.Red > 60)
            throw new Exception($"an unstated decoration colour must be the box's green, got {unstatedLine}");

        // 'currentColor' is the initial value and resolves to the box's own colour.
        using var current = Render("ins { color: green; text-decoration-color: currentColor }",
            "<ins>2000-01-01T00:00:00-08:00</ins>");
        var currentLine = UnderlineColour(current);
        if (currentLine.Green < 100 || currentLine.Red > 60)
            throw new Exception($"currentColor must resolve to the box's green, got {currentLine}");

        // The declaring box wins over the run's colour: a green ::before inside a black 'ins'
        // keeps the 'ins''s line (content-070's test half).
        using var inherited = Render("ins { text-decoration-color: black } ins:before { content: '2000-01-01T00:00:00-08:00'; color: green }",
            "<ins></ins>");
        var inheritedLine = UnderlineColour(inherited);
        if (inheritedLine.Red > 60 || inheritedLine.Green > 60 || inheritedLine.Blue > 60)
            throw new Exception($"the 'ins''s black line must not take the green ::before's colour, got {inheritedLine}");
    }
}
