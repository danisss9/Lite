using Lite;
using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Batch 10 row 14 (user ruling 2026-12-21): the governed, path-scoped ruling allowance
/// for bidi-border-collapse-003's look-same check (VisualChecks.TryBidiBorderCollapsePhaseAllowance).
/// The investigation (session scratchpad bidi3-root-cause.md) proved the engine lays both tables
/// out with identical float geometry and paints the collapsed borders identically; the failure is
/// the UA-default serif's fractional normal line height (18.398438px at 16px) putting the two
/// stacked tables at different fractional Y offsets, so the paint-time baseline snap
/// (MathF.Round, whole device pixels as browsers place glyph runs) lands the two text baselines
/// one device row apart relative to the tables' integer ink bounding boxes. Controls proved
/// direction exonerated (identical RTL/RTL and LTR/LTR table pairs fail identically; the same
/// page with Arial forced compares pixel-exact). The allowance accepts only when the band boxes
/// match within EdgeTolerance, every non-text pixel is bit-exact, all text-line-box pixels align
/// under one global vertical shift of at most one row, and the unshifted text-phase count stays
/// within the text line boxes' own area — and it is scoped to exactly the two ruling-named paths.
/// These pins prove it accepts the ruling render on both paths and fails closed on a sibling
/// path, a border-color mutation, a background mutation, a geometry mutation beyond
/// EdgeTolerance, and a text-content mutation.</summary>
public static class BidiBorderCollapseAllowanceTests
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

    /// <summary>Renders the ruling page exactly as the suite does: the tracked vendor file, the
    /// UA default font (the platform serif on this machine), 800x600.</summary>
    private static (SKBitmap Bitmap, LayoutNode Root) RulingPage()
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
        True(bands.Count == 2, $"the ruling render must cluster to two bands, got {bands.Count}");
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
    public static void RulingAllowance_AcceptsTheRulingRenderOnBothNamedPaths()
    {
        var (bitmap, root) = RulingPage();
        using (bitmap)
        {
            var official = Judge(bitmap, root, OfficialPath);
            True(official.Passed, $"official route must pass under the ruling: {official.Cat} {official.Detail}");
            Contains("accepted under ruling", official.Detail);
            var wpt = Judge(bitmap, root, WptPath);
            True(wpt.Passed, $"wpt route must pass under the ruling: {wpt.Cat} {wpt.Detail}");
            Contains("accepted under ruling", wpt.Detail);
        }
    }

    [Test]
    public static void RulingAllowance_FailsClosedOutsideTheTwoNamedPaths()
    {
        var (bitmap, root) = RulingPage();
        using (bitmap)
        {
            // The same render on a sibling path gets no allowance: the stated check's own
            // verdict (the text-phase fringe over the two-row budget) stands.
            var sibling = Judge(bitmap, root, "css/CSS2/tables/bidi-border-collapse-004.xht");
            True(sibling.Cat == WptRunner.Cat.Fail, $"sibling path must still fail, got {sibling.Cat}: {sibling.Detail}");
            True(!sibling.Detail.Contains("accepted under ruling", StringComparison.Ordinal),
                $"no ruling note may appear outside the named paths: {sibling.Detail}");
        }
    }

    [Test]
    public static void RulingAllowance_BorderColorMutationStillFails()
    {
        var (bitmap, root) = RulingPage();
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
    public static void RulingAllowance_BackgroundMutationStillFails()
    {
        var (bitmap, root) = RulingPage();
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
    public static void RulingAllowance_GeometryMutationBeyondEdgeToleranceStillFails()
    {
        var (bitmap, root) = RulingPage();
        using (bitmap)
        {
            var ba = FirstBandBox(bitmap, root);
            // A real geometry bug: the first table renders two device rows taller than the
            // second — beyond the one-row EdgeTolerance the ruling names.
            for (var y = ba.Bottom; y < ba.Bottom + 2; y++)
                for (var x = ba.Left; x < ba.Right; x++)
                    bitmap.SetPixel(x, y, bitmap.GetPixel(x, ba.Bottom - 1));
            var result = Judge(bitmap, root, OfficialPath);
            True(result.Cat == WptRunner.Cat.Fail, $"geometry mutation must still fail, got {result.Cat}: {result.Detail}");
        }
    }

    [Test]
    public static void RulingAllowance_TextContentMutationStillFails()
    {
        var (bitmap, root) = RulingPage();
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
