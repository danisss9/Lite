using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §15.3 per-character font matching: a run keeps its primary face; only the
/// characters it lacks take a fallback face (fonts-012).</summary>
public static class MixedFontTests
{
    private static string? _ahemFamily;

    /// <summary>Registers the vendored Ahem face and returns its family name; null when the
    /// vendored fonts are absent (the runner OS provision).</summary>
    private static string? Ahem()
    {
        if (_ahemFamily is not null) return _ahemFamily;
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf");
        if (!File.Exists(path)) return null;
        FontRegistry.RegisterFile(path);
        using var tf = SKTypeface.FromFile(path);
        _ahemFamily = tf!.FamilyName;
        return _ahemFamily;
    }

    [Test]
    public static void MixedFontRun_KeepsPrimaryFaceAndFallsBackPerCharacter()
    {
        var ahem = Ahem();
        if (ahem is null)
        {
            True(true, "vendored Ahem not present");
            return;
        }
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>.test { font: 40px/1 Ahem; }</style></head>" +
            "<body><p class=\"test\" id=\"p\">XXXX &#x0130; FAIL</p></body></html>",
            isSrcdoc: true, "http://test/", 800, 600).Root;
        var p = Find(page, "p")!;
        using var font = TextMeasure.CreateFont(p);
        // The whole-run switch used to move the run out of Ahem because a fallback face covered
        // every character: the Ahem squares the test compares against were destroyed.
        True(font.Typeface.FamilyName.Equals(ahem, StringComparison.OrdinalIgnoreCase),
            "the run's face stays the primary family");
        // XXXX (4 em) + space + İ + space + FAIL (4 em): the İ advances in ITS face, not as an
        // Ahem em square (1em = 40px) and not as zero.
        var (ls, wsp) = TextMeasure.SpacingOf(p);
        var width = TextMeasure.MeasureWithSpacing("XXXX İ FAIL", font, ls, wsp, node: p);
        var fallbackFace = TextMeasure.FaceForChar('İ', font, p);
        True(!fallbackFace.FamilyName.Equals(ahem, StringComparison.OrdinalIgnoreCase),
            "Ahem has no İ: the character must take a fallback face");
        using var fallbackFont = new SKFont(fallbackFace, 40f);
        var expected = font.MeasureText("XXXX") + font.MeasureText(" ")
                     + fallbackFont.MeasureText("İ") + font.MeasureText(" ") + font.MeasureText("FAIL");
        True(Math.Abs(width - expected) < 0.01f, $"width {width} vs {expected}");
        True(Math.Abs(width - 10 * 40f) > 0.01f,
            $"the İ must not advance like an Ahem em square (width {width}, 10em = 400)");
        // The segmentation agrees with the measure, and a covered run stays one segment.
        var runs = TextMeasure.MixedRuns("XXXX İ FAIL", font, p);
        True(runs.Count >= 3, $"the İ splits the run (got {runs.Count} segments)");
        True(runs[0].Face.FamilyName.Equals(ahem, StringComparison.OrdinalIgnoreCase), "the XXXX segment keeps Ahem");
        var covered = TextMeasure.MixedRuns("XXXX FAIL", font, p);
        True(covered.Count == 1 && covered[0].Face.FamilyName.Equals(ahem, StringComparison.OrdinalIgnoreCase),
            "a fully covered run stays one primary-face segment");
        // The inline item's laid-out width uses the same per-character advances (an inline
        // span's content box is its measured text run).
        var inlinePage = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head></head><body>" +
            "<div><span id=\"s\" style=\"font: 40px/1 Ahem\">XXXX &#x0130; FAIL</span></div>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600).Root;
        BoxEngine.Layout(inlinePage, 800, 600);
        var span = Find(inlinePage, "s")!;
        True(Math.Abs(span.Box.ContentBox.Width - width) < 0.01f,
            $"inline item width {span.Box.ContentBox.Width} vs measured {width}");
    }

    [Test]
    public static void MixedFontRun_PrimarySegmentsKeepTheGridFittedAhemEdges()
    {
        // A run that falls back for one character draws each segment with its own font, the
        // primary face's included. Those segments must rasterize like the primary font: Ahem
        // is drawn with aliased (grid-fitted) edges, or the boxes beside an en quad Ahem lacks
        // antialias their fractional 0.8em top row (white-space-processing-054).
        var ahem = Ahem();
        if (ahem is null)
        {
            True(true, "vendored Ahem not present");
            return;
        }
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body><div id=\"d\" style=\"font: 16px/1 Ahem\">XX&#x2000;XX</div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600).Root;
        var d = Find(page, "d")!;
        using var font = TextMeasure.CreateFont(d);
        True(font.Edging == SKFontEdging.Alias, "the primary Ahem font is aliased");
        foreach (var (seg, face) in TextMeasure.MixedRuns("XX XX", font, d))
        {
            if (!face.FamilyName.Equals(ahem, StringComparison.OrdinalIgnoreCase)) continue;
            using var segment = TextMeasure.SegmentFont(face, font.Size, TextMeasure.ComputedFontWeight(d));
            True(segment.Edging == SKFontEdging.Alias, $"the Ahem segment '{seg}' is drawn aliased too");
        }
    }

    private static LayoutNode? Find(LayoutNode node, string id)
    {
        if (node.Attributes.GetValueOrDefault("id") == id) return node;
        foreach (var child in node.Children)
            if (Find(child, id) is { } hit) return hit;
        return null;
    }
}
