using Lite;
using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The look-same check on bidi-border-collapse-003: the two tables match pixel for
/// pixel, and any repainted border, background, size or text fails. The case once needed a
/// ruling allowance (batch 10 row 14) because the serif's fractional line height put the tables'
/// baselines on different device rows; line metrics are whole pixels now.</summary>
public static class LookSameCheckTests
{
    private const string OfficialPath = "css21-official/html4/bidi-border-collapse-003.htm";
    private const string WptPath = "css/CSS2/tables/bidi-border-collapse-003.xht";
    private const string Sentence = "The two tables should be identical:";

    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "Lite.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    /// <summary>Renders the page exactly as the suite does: the tracked vendor file, the
    /// UA default font (the platform serif on this machine), 800x600.</summary>
    private static (SKBitmap Bitmap, LayoutNode Root) BorderCollapsePage()
    {
        var html = File.ReadAllText(Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor",
            "css21-official-20110323", "html4", "bidi-border-collapse-003.htm"));
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        return (bitmap, page.Root);
    }

    private static WptRunner.RunResult Judge(SKBitmap bitmap, LayoutNode root, string path) =>
        VisualChecks.Evaluate(new VisualCheck("look-same"), new RenderSet(bitmap, null, null), root, Sentence, path);

    private static SKRectI FirstBandBox(SKBitmap bitmap, LayoutNode root)
    {
        var top = VisualChecks.InstructionBottom(root, Sentence) ?? 0;
        var bands = VisualChecks.LookSameBands(VisualChecks.Components(bitmap, top, out _));
        True(bands.Count == 2, $"the page must cluster to two bands, got {bands.Count}");
        return VisualChecks.BandBox(bands[0]);
    }

    /// <summary>The first table's aqua cell (td.left whose box lies in the first band).</summary>
    private static LayoutNode FirstAquaCell(LayoutNode root, SKRectI band)
    {
        LayoutNode? found = null;
        void Walk(LayoutNode node)
        {
            if (found is null && node.TagName == "TD" &&
                node.Attributes.GetValueOrDefault("class", "") == "left" &&
                node.Box.ContentBox.Top >= band.Top && node.Box.ContentBox.Bottom <= band.Bottom)
                found = node;
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return found ?? throw new InvalidOperationException("aqua cell not found");
    }

    [Test]
    public static void BorderCollapsePage_PassesWithoutAnAllowance()
    {
        var (bitmap, root) = BorderCollapsePage();
        using (bitmap)
        {
            var official = Judge(bitmap, root, OfficialPath);
            True(official.Passed, $"official route: {official.Cat} {official.Detail}");
            var wpt = Judge(bitmap, root, WptPath);
            True(wpt.Passed, $"wpt route: {wpt.Cat} {wpt.Detail}");
            True(!wpt.Detail.Contains("ruling", StringComparison.Ordinal), $"no allowance is needed: {wpt.Detail}");
        }
    }

    [Test]
    public static void BorderCollapsePage_BorderColorMutationStillFails()
    {
        var (bitmap, root) = BorderCollapsePage();
        using (bitmap)
        {
            var ba = FirstBandBox(bitmap, root);
            // A real collapsed-border bug: the first table's left border paints purple instead
            // of fuchsia. Every non-text pixel must stay bit-exact, so this must still fail.
            for (var y = ba.Top; y < ba.Bottom; y++)
                for (var x = ba.Left; x < ba.Left + 5; x++)
                    bitmap.SetPixel(x, y, new SKColor(128, 0, 128));
            var result = Judge(bitmap, root, OfficialPath);
            True(result.Cat == WptRunner.Cat.Fail, $"border mutation must still fail, got {result.Cat}: {result.Detail}");
        }
    }

    [Test]
    public static void BorderCollapsePage_BackgroundMutationStillFails()
    {
        var (bitmap, root) = BorderCollapsePage();
        using (bitmap)
        {
            var ba = FirstBandBox(bitmap, root);
            var cell = FirstAquaCell(root, ba);
            // A real background bug: the first table's aqua cell paints yellow, hue-preserving
            // over the glyph ink so only the background hue changes.
            var box = cell.Box.PaddingBox;
            for (var y = (int)MathF.Floor(box.Top); y < (int)MathF.Ceiling(box.Bottom); y++)
                for (var x = (int)MathF.Floor(box.Left); x < (int)MathF.Ceiling(box.Right); x++)
                {
                    var c = bitmap.GetPixel(x, y);
                    if (c.Red == 0 && c.Green == c.Blue)
                        bitmap.SetPixel(x, y, c.Green == 255
                            ? new SKColor(255, 255, 0)
                            : new SKColor(c.Green, c.Green, 0));
                }
            var result = Judge(bitmap, root, OfficialPath);
            True(result.Cat == WptRunner.Cat.Fail, $"background mutation must still fail, got {result.Cat}: {result.Detail}");
        }
    }

    [Test]
    public static void BorderCollapsePage_GeometryMutationStillFails()
    {
        var (bitmap, root) = BorderCollapsePage();
        using (bitmap)
        {
            var ba = FirstBandBox(bitmap, root);
            // A real geometry bug: the first table renders two device rows taller than the
            // second.
            for (var y = ba.Bottom; y < ba.Bottom + 2; y++)
                for (var x = ba.Left; x < ba.Right; x++)
                    bitmap.SetPixel(x, y, bitmap.GetPixel(x, ba.Bottom - 1));
            var result = Judge(bitmap, root, OfficialPath);
            True(result.Cat == WptRunner.Cat.Fail, $"geometry mutation must still fail, got {result.Cat}: {result.Detail}");
        }
    }

    [Test]
    public static void BorderCollapsePage_TextContentMutationStillFails()
    {
        var (bitmap, root) = BorderCollapsePage();
        using (bitmap)
        {
            var ba = FirstBandBox(bitmap, root);
            // A real text difference inside the line boxes that no single one-row vertical
            // shift explains: a black band across the first table's last compared text row.
            for (var x = ba.Left + 32; x < ba.Left + 92; x++)
                bitmap.SetPixel(x, ba.Top + 24, new SKColor(0, 0, 0));
            var result = Judge(bitmap, root, OfficialPath);
            True(result.Cat == WptRunner.Cat.Fail, $"text-content mutation must still fail, got {result.Cat}: {result.Detail}");
        }
    }
}
