using Lite;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// CSS 2.1 §16.2 / UAX #9 §3.4 per-line reordering for WRAPPING inline runs that carry
/// explicit formatting characters or embed/override scopes, and §8.6 visual-order edges for
/// boxes such a reordering splits WITHIN one line. Line breaks are found on the logical
/// stream; each committed line box then reorders independently (L1/L2) and a split box's
/// outer sides stay on its outer visual fragments while the join sides mask.
/// </summary>
public static class BidiPerLineTests
{
    private static LayoutNode? FindNode(LayoutNode n, Func<LayoutNode, bool> pred) =>
        pred(n) ? n : n.Children.Select(c => FindNode(c, pred)).FirstOrDefault(r => r is not null);

    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "Lite.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    private static LayoutNode Layout(string bodyHtml)
    {
        Lite.Layout.FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" + bodyHtml + "</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static void Near(float expected, float actual, string what) =>
        True(Math.Abs(expected - actual) < 0.5f, $"{what}: expected {expected}, got {actual}");

    // The shared wrapped scenario: a 60px (6-Ahem-glyph) band holding an outer wrapper span w
    // (2px side borders, 5px side padding) around leaf span s whose text opens an RLO scope
    // that stays open across the span boundary and closes (PDF) in the anonymous text after
    // it. Logical stream: AAA RLO XYZ | PQR PDF ' STU' — 12 glyphs against a 6-glyph band, so
    // line 1 overflows ("including overflow", as bidi-002 puts it) and line 2 takes STU.
    private const string WrappedScopeHtml =
        "<div style='width:60px;font:10px/1 Ahem;margin:0'>" +
        "<span id='w' style='border-left:2px solid;border-right:2px solid;padding:0 5px'>" +
        "<span id='s'>AAA&#x202E;XYZ</span></span>PQR&#x202C; STU</div>";

    [Test]
    public static void WrappingScope_ReordersEachLineAcrossInlineBoundary()
    {
        // §16.2 / UAX #9 §3.4: the break falls on the logical stream (line 1 = the overflowing
        // 'AAAXYZPQR ' slice, line 2 = 'STU'), then EACH line reorders on its own. Line 1's
        // level-1 run (XYZ + PQR) reverses as one run across the span boundary, so leaf span s
        // splits into two fragments on line 1 — 'AAA' at the line start and the reversed 'ZYX'
        // after the foreign 'RQP' — while line 2 stays logical.
        var root = Layout(WrappedScopeHtml);
        var s = FindNode(root, n => n.Id == "s")!;
        var texts = FindNode(root, n => n.TagName == "#text" && (n.DisplayText ?? "").Contains("PQR"))!;

        True(s.InlineFragments is { Count: 2 } f0, $"span s should split into 2 fragments on line 1, got {s.InlineFragments?.Count}");
        Equal("AAA", s.InlineFragments![0].Text);
        Equal("ZYX", s.InlineFragments[1].Text);
        Near(7f, s.InlineFragments[0].Rect.Left, "AAA fragment x (after w's 7px leading edge)");
        Near(30f, s.InlineFragments[0].Rect.Width, "AAA fragment width");
        Near(67f, s.InlineFragments[1].Rect.Left, "ZYX fragment x (after edge 7 + AAA 30 + RQP 30)");
        Near(30f, s.InlineFragments[1].Rect.Width, "ZYX fragment width");

        True(texts.InlineFragments is { Count: 2 } f1, $"the anonymous text should hold RQP (line 1) and STU (line 2), got {texts.InlineFragments?.Count}");
        Equal("RQP", texts.InlineFragments![0].Text);
        Near(37f, texts.InlineFragments[0].Rect.Left, "RQP fragment x (between AAA and ZYX)");
        Equal("STU", texts.InlineFragments[1].Text);
        Near(0f, texts.InlineFragments[1].Rect.Left, "STU fragment x (line 2 starts at the band start)");
    }

    [Test]
    public static void WrappingScope_SplitBoxMasksJoinSidesWithinLine()
    {
        // §8.6: "render the margins, borders and padding in visual order (not logical order)".
        // The reordering splits wrapper w WITHIN line 1 (its content runs AAA…ZYX around the
        // foreign RQP), so w paints two fragment boxes on that one line: the first keeps the
        // leading (left) border/padding and masks the join side, the second keeps the trailing
        // (right) side and masks its join — exactly the shape bidi-002's reference models with
        // its two one-sided control spans.
        var root = Layout(WrappedScopeHtml);
        var w = FindNode(root, n => n.Id == "w")!;

        True(w.InlineFragmentBoxes is { Count: 2 } boxes, $"wrapper w should paint 2 fragment boxes on line 1, got {w.InlineFragmentBoxes?.Count}");
        var first = w.InlineFragmentBoxes![0];
        var second = w.InlineFragmentBoxes[1];
        Near(2f, first.Border.Left, "first fragment keeps the left border");
        Near(0f, first.Border.Right, "first fragment masks the join (right) side");
        Near(5f, first.Padding.Left, "first fragment keeps the left padding");
        Near(0f, first.Padding.Right, "first fragment masks the join padding");
        Near(0f, second.Border.Left, "second fragment masks the join (left) side");
        Near(2f, second.Border.Right, "second fragment keeps the right border");
        Near(0f, second.Padding.Left, "second fragment masks the join padding");
        Near(5f, second.Padding.Right, "second fragment keeps the right padding");
        Near(7f, first.ContentBox.Left, "first fragment content starts after the leading edge");
        Near(37f, first.ContentBox.Right, "first fragment content ends at AAA's right edge");
        Near(67f, second.ContentBox.Left, "second fragment content starts at ZYX's left edge");
        Near(97f, second.ContentBox.Right, "second fragment content ends before the trailing edge");
    }

    [Test]
    public static void SingleLineScope_KeepsWholeStreamReorderPath()
    {
        // Control: the same scope content in a band that fits one line must NOT take the
        // per-line path — the paragraph-level pass reorders the whole stream instead
        // ('AAAXYZPQR STU' → 'AAARQPZYX STU'), fragments and positions unchanged.
        var root = Layout(
            "<div style='width:500px;font:10px/1 Ahem;margin:0'>" +
            "<span id='s'>AAA&#x202E;XYZ</span>PQR&#x202C; STU</div>");
        var s = FindNode(root, n => n.Id == "s")!;
        var texts = FindNode(root, n => n.TagName == "#text" && (n.DisplayText ?? "").Contains("PQR"))!;

        True(s.InlineFragments is { Count: 2 }, $"single-line span s should split into 2 fragments, got {s.InlineFragments?.Count}");
        Equal("AAA", s.InlineFragments![0].Text);
        Equal("ZYX", s.InlineFragments[1].Text);
        Near(0f, s.InlineFragments[0].Rect.Left, "AAA x");
        Near(60f, s.InlineFragments[1].Rect.Left, "ZYX x (after AAA 30 + RQP 30)");
        Equal("RQP", texts.InlineFragments![0].Text);
        Near(30f, texts.InlineFragments[0].Rect.Left, "RQP x");
        Equal(" STU", texts.InlineFragments[1].Text);
        Near(90f, texts.InlineFragments[1].Rect.Left, "' STU' x");
    }

    [Test]
    public static void NonBidiWrappingRun_KeepsLogicalOrder()
    {
        // Control: a plain wrapping run (no bidi content, no scopes) must not engage the
        // per-line path at all — fragments stay in logical order, one per line, each at the
        // band start.
        var root = Layout(
            "<div style='width:60px;font:10px/1 Ahem;margin:0'>" +
            "<span id='s'>AAA BBB CCC</span></div>");
        var s = FindNode(root, n => n.Id == "s")!;

        True(s.InlineFragments is { Count: 3 } f, $"plain wrapping should give 3 line fragments, got {s.InlineFragments?.Count}");
        Equal("AAA", s.InlineFragments![0].Text.TrimEnd());
        Equal("BBB", s.InlineFragments[1].Text.TrimEnd());
        Equal("CCC", s.InlineFragments[2].Text.TrimEnd());
        Near(0f, s.InlineFragments[0].Rect.Left, "line 1 x");
        Near(0f, s.InlineFragments[1].Rect.Left, "line 2 x");
        Near(0f, s.InlineFragments[2].Rect.Left, "line 3 x");
    }
}
