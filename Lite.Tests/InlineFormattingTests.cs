using Lite;
using Lite.Layout;
using Lite.Models;
using Lite.Extensions;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// CSS 2.1 inline formatting context and line box unit tests (lane 6.A).
/// </summary>
public static class InlineFormattingTests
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

    private static LayoutNode Layout(string html)
    {
        FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    [Test]
    public static void WhiteSpaceCollapse_FirstInlineKeepsSpace_FollowingSpacesDropAcrossStrut()
    {
        // CSS 2.1 §16.6.1: collapsible spaces following another collapsible space across inline
        // boundaries (including across an empty inline strut) collapse away, while the first
        // inline keeps its own trailing space.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<div><span id='a'>X </span> <span id='empty'> </span> <span id='b'> X</span></div>" +
            "</body></html>");
        var a = FindNode(root, n => n.Id == "a")!;
        var b = FindNode(root, n => n.Id == "b")!;
        True(Math.Abs(a.Box.ContentBox.Width - 40f) < 0.5f,
            $"first span keeps its trailing space (2em = 40px), got {a.Box.ContentBox.Width}");
        True(Math.Abs(b.Box.ContentBox.Left - 40f) < 0.5f,
            $"second span starts right after first span's space (x=40), got {b.Box.ContentBox.Left}");
        True(Math.Abs(b.Box.ContentBox.Width - 20f) < 0.5f,
            $"second span's leading space collapsed away (1em = 20px), got {b.Box.ContentBox.Width}");
    }

    [Test]
    public static void MixedChildrenPre_PreservesNewlinesAndSpaces()
    {
        // CSS 2.1 §16.6: text nodes inside a mixed-children element with white-space: pre
        // must preserve newlines and spaces (not collapse them via CollapseWhitespace).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<pre id='p'><span>A</span>\n<span>B</span></pre>" +
            "</body></html>");
        var pre = FindNode(root, n => n.Id == "p")!;
        var spans = pre.Children.Where(c => c.TagName == "SPAN").ToList();
        True(spans.Count == 2, $"expected 2 spans, got {spans.Count}");
        True(spans[1].Box.ContentBox.Top > spans[0].Box.ContentBox.Top + 10f,
            $"second span should sit on a new line below first (y0={spans[0].Box.ContentBox.Top}, y1={spans[1].Box.ContentBox.Top})");
    }

    [Test]
    public static void TextIndentIntrinsic_PositiveAndNegative_WithPreAndZeroWidthSpace()
    {
        // CSS 2.1 §16.1 + §10.3.5: text-indent (positive and negative) shifts the first line's
        // intrinsic min-content and max-content widths; <pre> newlines break lines, U+200B has
        // zero width, and leaf inline elements include their own horizontal margins.
        var root = Layout(
            "<!DOCTYPE html><html><body style='font-size:12px'>" +
            "<style>body > div, body > pre { float:left; clear:left; height:2em; border:3px solid; } span.ib { display:inline-block; height:1em; width:1em; }</style>" +
            "<div id='d1' style='text-indent:-3em'><span class='ib' style='width:1em'></span>&#8203;<span class='ib' style='width:3em'></span>&#8203;<span class='ib' style='width:3em'></span></div>" +
            "<div id='d2' style='text-indent:3em'><span class='ib' style='width:1em'></span>&#8203;<span class='ib' style='width:2em'></span></div>" +
            "<pre id='p1' style='text-indent:3em'><span class='ib' style='width:1em'></span>\n<span class='ib' style='width:2em'></span></pre>" +
            "<div id='m1'><span style='margin-left:3em'>X</span></div>" +
            "</body></html>");
        var d1 = FindNode(root, n => n.Id == "d1")!;
        var d2 = FindNode(root, n => n.Id == "d2")!;
        var p1 = FindNode(root, n => n.Id == "p1")!;
        var m1 = FindNode(root, n => n.Id == "m1")!;
        True(Math.Abs(d1.Box.ContentBox.Width - 48f) < 0.5f,
            $"d1 max-content = (-3+1+3+3)em = 48px, got {d1.Box.ContentBox.Width}");
        True(Math.Abs(d2.Box.ContentBox.Width - 72f) < 0.5f,
            $"d2 max-content = (3+1+2)em = 72px, got {d2.Box.ContentBox.Width}");
        True(Math.Abs(p1.Box.ContentBox.Width - 48f) < 0.5f,
            $"p1 max-content = max(3+1, 2)em = 48px, got {p1.Box.ContentBox.Width}");
        True(m1.Box.ContentBox.Width > 36f,
            $"m1 includes leaf span's 3em margin-left (>36px), got {m1.Box.ContentBox.Width}");
    }

    [Test]
    public static void FirstLineStyles_ScopingAcrossBlockBrAndInlineBlock()
    {
        // CSS 2.1 §5.12.1: ::first-line does not apply after a preceding block child or <br>,
        // while an inline-block on the parent's first line inherits ::first-line for all of its lines.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<style>.fl:first-line { color: green; } .ib { display: inline-block; }</style>" +
            "<div id='afterBlock' class='fl'><div>&nbsp;</div>After block</div>" +
            "<div id='afterBr' class='fl'><br/>After br</div>" +
            "<div id='withIb' class='fl'><span class='ib'>Line1<br/>Line2</span></div>" +
            "</body></html>");
        var afterBlock = FindNode(root, n => n.Id == "afterBlock")!;
        var afterBlockText = afterBlock.Children.Last(c => c.TagName == "#text");
        True(BoxEngine.FirstLineStylesOf(afterBlockText, out _) is null,
            "text after a block sibling is not on parent's first formatted line");

        var afterBr = FindNode(root, n => n.Id == "afterBr")!;
        var afterBrText = afterBr.Children.Last(c => c.TagName == "#text");
        True(BoxEngine.FirstLineStylesOf(afterBrText, out _) is null,
            "text after <br> is on line 2 and must not receive parent's ::first-line");

        var withIb = FindNode(root, n => n.Id == "withIb")!;
        var ibSpan = withIb.Children.First(c => c.TagName == "SPAN");
        var ibLine2 = ibSpan.Children.Last(c => c.TagName == "#text");
        var fl = BoxEngine.FirstLineStylesOf(ibLine2, out var allLines);
        True(fl is not null && allLines,
            "text inside an inline-block on parent's first line inherits ::first-line for all lines");
    }

    [Test]
    public static void WhiteSpacePre_TabStopsAdvanceTo8SpaceMultiples()
    {
        // CSS 2.1 §16.6.1: tabs (U+0009) in preserved whitespace advance to multiples of 8 space widths.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:16px/1 Ahem'>" +
            "<div id='d' style='white-space:pre'>XX&#09;XX</div>" +
            "</body></html>");
        var d = FindNode(root, n => n.Id == "d")!;
        using var font = TextMeasure.CreateFont(d);
        var w = TextMeasure.MeasureWithSpacing("XX\tXX", font, 0f, 0f);
        // 2em ("XX") + 6em (tab to 8em stop) + 2em ("XX") = 10em = 160px.
        True(Math.Abs(w - 160f) < 0.5f, $"expected 10em = 160px for 'XX\\tXX' in 16px Ahem, got {w}");
    }

    [Test]
    public static void WhiteSpaceCollapse_LineEndSpaceBeforeClosingEdgesIsRemoved()
    {
        // CSS 2.1 §16.6.1 step 4: a collapsible space at the end of a line is removed even when
        // closing inline-box edges follow it, so the wrapper's border closes up on the last glyph
        // (border-color-012, block-in-inline-append-002's references).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<div><span id='o' style='border-right:10px solid'><span id='t'>XX </span> </span></div>" +
            "</body></html>");
        var t = FindNode(root, n => n.Id == "t")!;
        var o = FindNode(root, n => n.Id == "o")!;
        True(Math.Abs(t.Box.ContentBox.Width - 40f) < 0.5f,
            $"the leaf span's line-end space is removed (2em = 40px), got {t.Box.ContentBox.Width}");
        var outerRight = o.InlineFragmentBoxes is { Count: > 0 } frags
            ? frags[^1].BorderBox.Right
            : o.Box.BorderBox.Right;
        True(Math.Abs(outerRight - 50f) < 0.5f,
            $"the wrapper's right border closes on the glyphs (40 + 10 = 50), got {outerRight}");
    }
    [Test]
    public static void LineHeight_RelativeLengthInheritsAsComputedPixels()
    {
        // CSS 2.1 §10.8.1: a length or percentage 'line-height' computes to an absolute length on
        // the declaring element, and that length is inherited. A 50px child under
        // 'font-size: 10px; line-height: 1em' keeps 10px lines; a 40px child under
        // 'font-size: 20px; line-height: 200%' keeps 40px lines (line-height-125, c548-ln-ht-003).
        // The child declares font longhands, NOT the 'font' shorthand — §15.8 resets line-height
        // to 'normal' on an element whose shorthand omits /<line-height>, which would cut the
        // inheritance the case exercises (line-height-125's .test uses font-size for the same
        // reason).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div style='font-size:10px;line-height:1em'><div id='a' style='font-size:50px;font-family:Ahem'>X</div></div>" +
            "<div style='font:20px Ahem;line-height:200%'><div id='b' style='font-size:200%'>X</div></div>" +
            "<div style='font:20px Ahem;line-height:2'><div id='c' style='font-size:200%'>X</div></div>" +
            "</body></html>");
        var a = FindNode(root, n => n.Id == "a")!;
        var b = FindNode(root, n => n.Id == "b")!;
        var c = FindNode(root, n => n.Id == "c")!;
        True(Math.Abs(a.GetLineHeight(a.GetFontSize()) - 10f) < 0.5f,
            $"'1em' on a 10px ancestor inherits as 10px, got {a.GetLineHeight(a.GetFontSize())}");
        True(Math.Abs(b.GetLineHeight(b.GetFontSize()) - 40f) < 0.5f,
            $"'200%' on a 20px ancestor inherits as 40px, got {b.GetLineHeight(b.GetFontSize())}");
        True(Math.Abs(c.GetLineHeight(c.GetFontSize()) - 80f) < 0.5f,
            $"a number still inherits as the factor (2 x 40px = 80px), got {c.GetLineHeight(c.GetFontSize())}");
        True(Math.Abs(a.Box.ContentBox.Height - 10f) < 0.5f,
            $"the 50px child's line box is 10px tall, got {a.Box.ContentBox.Height}");
    }

    private static string GreenTile() =>
        "url(data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(
            Path.Combine(Lite.Conformance.Harness.ConformancePaths.Vendor,
                "css21-official-20110323", "html4", "support", "green15x15.png"))) + ")";

    private static (int Green, int Red) CountColors(SKBitmap bitmap, SKRect area)
    {
        True(area.Width > 3 && area.Height > 3, $"the painted area should be laid out, got {area}");
        var green = 0;
        var red = 0;
        for (var y = Math.Max(1, (int)area.Top + 1); y < Math.Min(bitmap.Height - 1, (int)area.Bottom - 1); y++)
            for (var x = Math.Max(1, (int)area.Left + 1); x < Math.Min(bitmap.Width - 1, (int)area.Right - 1); x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red == 0 && c.Green == 128 && c.Blue == 0) green++;
                if (c.Red == 255 && c.Green == 0 && c.Blue == 0) red++;
            }
        return (green, red);
    }

    [Test]
    public static void AnonymousText_DoesNotPaintHostBackground()
    {
        // CSS 2.1 §9.2.1.1 / §6.2.1: an anonymous inline box (the parser's #text) inherits the
        // inheritable properties and takes the INITIAL value for every non-inherited one — its
        // background is transparent, never the host's. The text child resolved the host's
        // shared style object's 'background-color' and painted it over each line fragment's
        // content area, erasing the block's background image under every text run
        // (c548-ln-ht-003's glyph-row stripes). Both painting paths are checked: a wrapped
        // text child (per-line fragments) and a single-line one.
        var greenTile = GreenTile();
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "#w{background-color:red;font:20px Ahem;width:100px}" +
            "#s{background-color:red;font:20px Ahem;width:300px}</style></head>" +
            "<body><div id=w>aa aa aa</div><div id=s>aa aa</div></body></html>",
            isSrcdoc: true, "http://test/", 400, 300);
        var wrapped = FindNode(page.Root, n => n.Id == "w")!;
        var single = FindNode(page.Root, n => n.Id == "s")!;
        foreach (var n in new[] { wrapped, single })
        {
            n.StyleOverrides["background-image"] = greenTile;
            n.StyleOverrides["background-repeat"] = "repeat";
        }
        using var bitmap = Drawer.DrawToBitmap(400, 300, page.Root, new Viewport { ViewportHeight = 300 });
        foreach (var (box, name) in new[] { (wrapped.Box.ContentBox, "wrapped"), (single.Box.ContentBox, "single-line") })
        {
            var (green, red) = CountColors(bitmap, box);
            True(green > 0, $"the block's background image should show under the text ({name})");
            True(red == 0, $"the text child must not paint the host's red background ({name}), got {red} red px");
        }
    }
    [Test]
    public static void VerticalAlignTop_TextHangsOnHostBaseline()
    {
        // CSS 2.1 §10.8.1 / §9.2.1.1: the bare text inside a 'vertical-align: top' span is an
        // anonymous inline box with the initial 'vertical-align: baseline', so it sits on the
        // span's baseline beside a taller child; it does not top-align on its own
        // (anonymous-inline-inherit-001).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<div><span style='vertical-align:top'><span id='big' style='font-size:100px'>A</span><span id='x'>x</span></span></div>" +
            "<div><span style='vertical-align:top'><span id='big2' style='font-size:100px'>A</span>x</span></div>" +
            "</body></html>");
        var big = FindNode(root, n => n.Id == "big")!;
        var x = FindNode(root, n => n.Id == "x")!;
        var big2 = FindNode(root, n => n.Id == "big2")!;
        var bare = big2.Parent!.Children.First(c => c.TagName == "#text" && (c.Text ?? "").Contains('x'));
        // Ahem's baseline is 0.8em below the top: 80px for the 100px 'A', 16px for the 20px 'x'.
        var bigBaseline = big.Box.ContentBox.Top + 80f;
        var xBaseline = x.Box.ContentBox.Top + 16f;
        True(Math.Abs(bigBaseline - xBaseline) < 0.5f,
            $"the span child 'x' shares the host's baseline ({bigBaseline}), got {xBaseline}");
        var big2Baseline = big2.Box.ContentBox.Top + 80f;
        var bareBaseline = bare.Box.ContentBox.Top + 16f;
        True(Math.Abs(big2Baseline - bareBaseline) < 0.5f,
            $"the bare text 'x' shares the host's baseline ({big2Baseline}), got {bareBaseline}");
    }

    [Test]
    public static void InlineBackground_DoesNotStretchOverAShiftedChildsFont()
    {
        // CSS 2.1 §10.6.1 / §10.8.1: a non-replaced inline box's content area is its OWN font's
        // ascent + descent about its OWN baseline. A child with its own 'vertical-align: top'
        // sits off that baseline, so it only widens the parent's background, never deepens
        // it: the 'top' span's background reached 0.2em of the child's 80px font below its own
        // 64px content area (first-line-pseudo-014; -015 is the 'bottom' mirror).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<p style='margin:0;font:64px/1 Ahem'><span id='top' style='vertical-align:top;background:red'>X" +
            "<span id='inner' style='font-size:80px;vertical-align:top'>X</span>X</span></p>" +
            "<p style='margin:0;font:16px/1 Ahem'><span id='bottom' style='vertical-align:bottom;background:red'>X" +
            "<span style='font-size:80px;vertical-align:bottom'>p</span>X</span></p>" +
            "</body></html>");
        var top = FindNode(root, n => n.Id == "top")!;
        True(top.InlineFragmentBoxes is { Count: 1 }, $"#top paints one fragment, got {top.InlineFragmentBoxes?.Count ?? 0}");
        var topBox = top.InlineFragmentBoxes![0].ContentBox;
        True(Math.Abs(topBox.Height - 64f) < 0.5f, $"#top's content area is its own 64px font, got {topBox}");
        True(Math.Abs(topBox.Width - 208f) < 0.5f, $"#top still covers its shifted child's width (64+80+64), got {topBox}");
        var bottom = FindNode(root, n => n.Id == "bottom")!;
        var bottomBox = bottom.InlineFragmentBoxes![0].ContentBox;
        True(Math.Abs(bottomBox.Height - 16f) < 0.5f, $"#bottom's content area is its own 16px font, got {bottomBox}");
        var line = bottom.Parent!.Box.ContentBox;
        True(Math.Abs(bottomBox.Bottom - line.Bottom) < 0.5f,
            $"#bottom's content area sits at the line box's bottom ({line.Bottom}), got {bottomBox}");
    }

    [Test]
    public static void InlineBlock_BaselinesOnItsLastLineBox()
    {
        // CSS 2.1 §10.8.1: the baseline of an inline-block is the baseline of its LAST in-flow
        // line box. The first-line read aligned a multi-line inline-block on its top line
        // (vertical-align-baseline-003: the wrapped box rode above the arrows' baseline).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<div><span id='a'>--</span>" +
            "<span id='ib' style='display:inline-block;width:5em'>XXXXX XXXXX XXXXX</span>" +
            "<span id='b'>--</span></div>" +
            "</body></html>");
        var ib = FindNode(root, n => n.Id == "ib")!;
        // The arrows are single-line inline boxes carrying their own text.
        var a = FindNode(root, n => n.Id == "a")!;
        var b = FindNode(root, n => n.Id == "b")!;
        // Ahem's baseline sits 0.8em below a line top.
        var neighbourBaseline = a.Box.ContentBox.Top + 16f;
        True(Math.Abs(neighbourBaseline - (b.Box.ContentBox.Top + 16f)) < 0.5f,
            "the two arrow spans share the line's baseline");
        // The inline-block wrapped to several 5em-wide lines: its LAST line's baseline must
        // coincide with the neighbours' (the first line's would sit ~(n-1) line-heights above).
        var ibLastBaseline = BoxEngine.FindLastBaselineY(ib)
            ?? throw new Exception("FindLastBaselineY returned null for the inline-block");
        True(Math.Abs(ibLastBaseline - neighbourBaseline) < 0.5f,
            $"the inline-block's last line box shares the surrounding baseline ({neighbourBaseline}), got {ibLastBaseline}");
        True(ib.Box.ContentBox.Height > 40f, $"the test box wrapped to more than one line, height {ib.Box.ContentBox.Height}");
    }

    [Test]
    public static void JustifyRtl_UnstretchedLinesAlignToTheStartEdge()
    {
        // CSS 2.1 §16.2 / CSS Text 3 §7.1: a 'justify' line that is not stretched (the last line,
        // or the only line of nowrap text) aligns to the START edge, which is the right edge under
        // 'direction: rtl' (text-align-white-space-006/008). It was painted from the left edge.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body{margin:0}" +
            "div{direction:rtl;font:20px/1 Ahem;width:200px;text-align:justify;color:green}</style></head>" +
            "<body><div id=n style='white-space:nowrap'>XX XX</div>" +
            "<div id=w>XXX XXX XXX</div></body></html>",
            isSrcdoc: true, "http://test/", 400, 300);
        FontRegistry.RegisterFile(Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        using var bitmap = Drawer.DrawToBitmap(400, 300, page.Root, new Viewport { ViewportHeight = 300 });
        var n = FindNode(page.Root, x => x.Id == "n")!.Box.ContentBox;
        var w = FindNode(page.Root, x => x.Id == "w")!.Box.ContentBox;
        // nowrap 'XX XX' is 100px wide: it occupies [100, 200), the left half stays empty.
        var (rightGreen, _) = CountColors(bitmap, new SKRect(n.Left + 140, n.Top, n.Left + 200, n.Top + 20));
        var (leftGreen, _) = CountColors(bitmap, new SKRect(n.Left, n.Top, n.Left + 90, n.Top + 20));
        True(rightGreen > 0 && leftGreen == 0,
            $"the nowrap justify line sits at the right edge (left green {leftGreen}, right green {rightGreen})");
        // Line 2 of the wrapped block ('XXX', the last line) also sits at the right edge.
        var (lastRight, _) = CountColors(bitmap, new SKRect(w.Left + 140, w.Top + 20, w.Left + 200, w.Top + 40));
        var (lastLeft, _) = CountColors(bitmap, new SKRect(w.Left, w.Top + 20, w.Left + 130, w.Top + 40));
        True(lastRight > 0 && lastLeft == 0,
            $"the last justify line sits at the right edge (left green {lastLeft}, right green {lastRight})");
    }

    [Test]
    public static void OverflowingRtlLine_IsStartAlignedAndOverflowsLeft()
    {
        // CSS Text 3 §7.1 (CSS 2.1 §16.2): content too long for its line box is start-aligned
        // and overflows the END edge. Under 'direction: rtl' the start edge is the right one, so
        // an unbreakable 14em run in a 12em box ends at the right edge and overflows on the left
        // (text-align-white-space-005's underlay). LTR overflow still starts at the left edge.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<div style='direction:rtl;width:240px'><span id=a>xxxxxxx</span><span id=b>xxxxxxx</span></div>" +
            "<div style='width:240px;text-align:right'><span id=c>xxxxxxx</span><span id=d>xxxxxxx</span></div>" +
            "</body></html>");
        var b = FindNode(root, n => n.Id == "b")!;
        var a = FindNode(root, n => n.Id == "a")!;
        var c = FindNode(root, n => n.Id == "c")!;
        True(Math.Abs(a.Box.BorderBox.Left + 40f) < 0.5f && Math.Abs(b.Box.BorderBox.Left - 100f) < 0.5f,
            $"the rtl run starts at -40 so it ends at the right edge (240), got a.left={a.Box.BorderBox.Left}, b.left={b.Box.BorderBox.Left}");
        True(Math.Abs(c.Box.BorderBox.Left) < 0.5f,
            $"the ltr overflowing run stays start-aligned at 0 despite text-align:right, got {c.Box.BorderBox.Left}");
    }

    [Test]
    public static void TextIndent_LeadingSpaceDoesNotWrapTheFirstLine()
    {
        // CSS 2.1 §16.6.1 / §16.1: a collapsible space at the start of a line is removed, so it
        // cannot push the first word off an indented first line. ' BlockA ' after a 6em indent
        // fills a 12em line exactly; fitted WITH its leading space it wrapped, the first
        // formatted line went out empty and the word lost its indent (text-indent-014).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:20px/1 Ahem'>" +
            "<div id=d style='width:240px;text-indent:120px'><span id=s> BlockA </span><div>BlockB</div></div>" +
            "</body></html>");
        var span = FindNode(root, n => n.Id == "s")!;
        True(Math.Abs(span.Box.BorderBox.Left - 120f) < 0.5f && Math.Abs(span.Box.BorderBox.Top) < 0.5f,
            $"the first word sits on the first line at the 120px indent, got ({span.Box.BorderBox.Left}, {span.Box.BorderBox.Top})");
    }

    [Test]
    public static void TextIndent_RtlIndentsFromTheRightEdge()
    {
        // CSS 2.1 §16.1: 'text-indent' indents the first line from the START edge, which is the
        // right edge under 'direction: rtl'; a negative value hangs the line out past it. The
        // rtl block's first line was painted flush right, the indent ignored
        // (text-indent-rtl-001/002).
        static SKBitmap Render(string indent)
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><style>body{margin:0}</style>" +
                $"<div style='direction:rtl;width:200px;font:20px/1 Ahem;text-indent:{indent}'>XX</div>",
                isSrcdoc: true, "http://test/", 300, 40);
            BoxEngine.Layout(page.Root, 300, 40);
            return Drawer.DrawToBitmap(300, 40, page.Root, new Viewport { ViewportHeight = 40 });
        }
        static bool Ink(SKBitmap b, int x) => b.GetPixel(x, 10).Red < 128;

        using var positive = Render("40px");
        True(Ink(positive, 125) && Ink(positive, 155) && !Ink(positive, 115) && !Ink(positive, 165)
             && !Ink(positive, 195),
            "a 40px indent puts the 40px line at 120..160, clear of the right edge");
        using var negative = Render("-40px");
        True(Ink(negative, 205) && Ink(negative, 235) && !Ink(negative, 195) && !Ink(negative, 245),
            "a -40px indent hangs the line out to 200..240, past the right edge");
    }

    [Test]
    public static void ShrinkToFit_FloatBesideInlineContentSumsIntoMaxContent()
    {
        // CSS 2.1 §10.3.5 / §9.5 / §16.1: a float met among inline content sits BESIDE the line,
        // so the shrink-to-fit max-content is float + text-indent + line content, and the indent
        // belongs to the first unit of line content, not to the whitespace before the float
        // (text-indent-012: 50 + 100 + 50 = 200px). Stacking the float against the run gave
        // 50px and wrapped the inline-block under the float.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id=t style='position:absolute;text-indent:100px;font:50px/1 Ahem'> " +
            "<div style='float:left;width:50px;height:50px'></div> " +
            "<div id=b style='display:inline-block;width:50px;height:50px'></div> </div>" +
            "<div id=u style='position:absolute;top:200px'><div style='float:left;width:50px;height:10px'></div>" +
            "<div style='float:left;width:60px;height:10px'></div></div>" +
            "</body></html>");
        var t = FindNode(root, n => n.Id == "t")!;
        var b = FindNode(root, n => n.Id == "b")!;
        var u = FindNode(root, n => n.Id == "u")!;
        True(Math.Abs(t.Box.ContentBox.Width - 200f) < 0.5f,
            $"float + indent + inline-block = 200px, got {t.Box.ContentBox.Width}");
        True(Math.Abs(b.Box.BorderBox.Left - 150f) < 0.5f && Math.Abs(b.Box.BorderBox.Top - t.Box.ContentBox.Top) < 0.5f,
            $"the inline-block stays on the first line at 150px, got ({b.Box.BorderBox.Left}, {b.Box.BorderBox.Top})");
        True(Math.Abs(u.Box.ContentBox.Width - 110f) < 0.5f,
            $"two floats side by side sum to 110px, got {u.Box.ContentBox.Width}");
    }

    [Test]
    public static void ShrinkToFit_BoundarySpaceKeepsTheFontOfItsOwnBox()
    {
        // CSS 2.1 §16.6.1 / §10.3.5: a collapsible space between inline boxes is rendered in the
        // font of the box it belongs to, so the shrink-to-fit max-content counts it at that width.
        // In a 'font-size: 0' float the space between two 50px spans is 0px wide: the float is
        // 100px, as its line lays out. Measured in the next span's font it ran 150px and left a
        // 50px red strip (table-vertical-align-baseline-009). A 50px space before a 10px span is
        // 50px: 50 + 50 + 10 = 110px.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font-family:Ahem;line-height:1'>" +
            "<div id=z style='float:left;font-size:0'>" +
            "<span style='font-size:50px'>X</span> <span style='font-size:50px'>X</span></div>" +
            "<div id=w style='float:left;clear:left;font-size:0'>" +
            "<span style='font-size:50px'>X </span><span style='font-size:10px'>X</span></div>" +
            "</body></html>");
        var z = FindNode(root, n => n.Id == "z")!;
        var w = FindNode(root, n => n.Id == "w")!;
        True(Math.Abs(z.Box.ContentBox.Width - 100f) < 0.5f,
            $"two 50px glyphs around a 0px space = 100px, got {z.Box.ContentBox.Width}");
        True(Math.Abs(w.Box.ContentBox.Width - 110f) < 0.5f,
            $"50px glyph + 50px space + 10px glyph = 110px, got {w.Box.ContentBox.Width}");
    }

    [Test]
    public static void AbsPos_SpecifiedZeroWidthDoesNotShrinkToFit()
    {
        // CSS 2.1 §10.3.7: shrink-to-fit applies only when 'width' is 'auto'. An absolutely
        // positioned box with 'width: 0' keeps a zero content width; its float overflows it and
        // drops below the image's line (inlines-013), instead of the box growing to hold both.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id=c style='position:absolute;width:0;font:20px/1 Ahem'>" +
            "<span style='display:inline-block;width:1px;height:1px'></span> " +
            "<div id=f style='float:left'>XXXX</div></div>" +
            "</body></html>");
        var c = FindNode(root, n => n.Id == "c")!;
        var f = FindNode(root, n => n.Id == "f")!;
        True(Math.Abs(c.Box.ContentBox.Width) < 0.5f, $"'width: 0' is a used width of 0, got {c.Box.ContentBox.Width}");
        True(f.Box.BorderBox.Top >= c.Box.ContentBox.Top + 19.5f,
            $"the float drops below the first line, got top {f.Box.BorderBox.Top}");
    }
    [Test]
    public static void WordSpacing_WidensTheFitOfAWrappedBlockText()
    {
        // CSS 2.1 §16.4: 'word-spacing' widens every space the painter draws, so line breaking
        // fits the spaced width. Each space here is 1em + 3em, so '1 2' fills the 6em box exactly
        // and the eight glyphs take four lines. Fitted on the bare advances '1 2 3' (5em) fitted
        // and the box held three lines (border-001-ref's stray stripe at 10em).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id=d style='font:25px/1 Ahem;width:6em;word-spacing:3em'>1 2 3 4 5 6 7 8</div>" +
            "</body></html>");
        var d = FindNode(root, n => n.Id == "d")!;
        True(Math.Abs(d.Box.BorderBox.Height - 100f) < 0.5f,
            $"four 25px lines of two glyphs each, got height {d.Box.BorderBox.Height}");
    }

    [Test]
    public static void WordSpacing_CountsInTheShrinkToFitWidth()
    {
        // CSS 2.1 §16.4 / §10.3.9: the shrink-to-fit width of an inline-block takes its text's
        // max-content as laid out, word-spacing included: 'XXXXX XXXXXX' with a 10em
        // word-spacing is 5 + 11 + 6 = 22em wide and stays on one line. Measured without it the
        // box was 12em and the spaced line wrapped inside it (word-spacing-applies-to-005).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0;font:16px/1 Ahem'>" +
            "<span id=s style='display:inline-block;word-spacing:10em'>XXXXX XXXXXX</span>" +
            "</body></html>");
        var s = FindNode(root, n => n.Id == "s")!;
        True(Math.Abs(s.Box.BorderBox.Width - 352f) < 0.5f && Math.Abs(s.Box.BorderBox.Height - 16f) < 0.5f,
            $"one 22em (352px) line, got {s.Box.BorderBox.Width}x{s.Box.BorderBox.Height}");
    }

    [Test]
    public static void FirstLineFont_BreaksAndSizesTheFirstLine()
    {
        // CSS 2.1 §5.12.1: ::first-line may set the font and 'line-height' of the block's first
        // formatted line. That line is broken in the 40px font ('XX XX' fills the 200px box) and
        // is 40px tall; the rest wraps in the block's 20px font. Ignoring the font, all three
        // words fit one 20px line (first-line-selector-007/008).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>#d::first-line { font: 40px/1 Ahem }</style></head>" +
            "<body style='margin:0'><div id=d style='font:20px/1 Ahem;width:200px'>XX XX XX</div></body></html>");
        var d = FindNode(root, n => n.Id == "d")!;
        True(Math.Abs(d.Box.BorderBox.Height - 60f) < 0.5f,
            $"a 40px first line holding 'XX XX' and a 20px second line, got height {d.Box.BorderBox.Height}");
    }

    [Test]
    public static void WhitespaceOnlySpan_KeepsTheFirstCollapsibleSpace()
    {
        // CSS 2.1 §16.6.1: '<span> </span>' holds a collapsible space; of consecutive collapsible
        // spaces across inline boxes the FIRST survives and the rest are removed. The green
        // span's space must be the one laid out (20px, inside the green box), the red span's
        // collapses, and the second X follows at 40px (white-space-normal-007).
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'><div style='font:20px/1 Ahem'>" +
            "X<span id=g style='background:lime'> </span><span id=r style='background:red'> </span><span id=x>X</span>" +
            "</div></body></html>");
        var g = FindNode(root, n => n.Id == "g")!;
        var r = FindNode(root, n => n.Id == "r")!;
        var x = FindNode(root, n => n.Id == "x")!;
        True(Math.Abs(g.Box.BorderBox.Width - 20f) < 0.5f, $"the green span holds the space, got width {g.Box.BorderBox.Width}");
        // The space is the span's own content, so the fragment its background paints spans it.
        var fragment = g.InlineFragmentBoxes?.Count == 1 ? g.InlineFragmentBoxes[0].PaddingBox.Width : -1f;
        True(Math.Abs(fragment - 20f) < 0.5f, $"the green span's painted fragment covers the space, got {fragment}");
        True(r.Box.BorderBox.Width < 0.5f, $"the red span's space collapses, got width {r.Box.BorderBox.Width}");
        True(Math.Abs(x.Box.BorderBox.Left - 40f) < 0.5f, $"the second X follows one space, got x {x.Box.BorderBox.Left}");
    }

    [Test]
    public static void FirstLine_ReachesAFloatNestedInAnInlineButNotOneInTheBlock()
    {
        // CSS 2.1 §5.12.1: a float placed directly in the block is not on its first formatted
        // line, so ::first-line does not style it (first-line-floats-001); a float inside an
        // inline that IS on the first line inherits through that inline (first-line-floats-002).
        static SkiaSharp.SKColor InkOf(string css, string body)
        {
            FontRegistry.RegisterFile(
                Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
            var page = Parser.ParseChildPage(
                $"<!DOCTYPE html><html><head><style>body {{ margin: 0; font: 20px/1 Ahem }} {css}</style></head>" +
                $"<body>{body}</body></html>", isSrcdoc: true, "http://test/", 800, 600);
            using var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
            return bitmap.GetPixel(10, 10);
        }
        var nested = InkOf("div { color: red } div::first-line { color: lime }",
            "<div><span><span style='float: left'>X</span></span></div>");
        True(nested == SkiaSharp.SKColors.Lime, $"the nested float takes the first-line colour, got {nested}");
        var direct = InkOf("div { color: lime } div::first-line { color: red }",
            "<div><span style='float: left'>X</span></div>");
        True(direct == SkiaSharp.SKColors.Lime, $"a float directly in the block keeps the block's colour, got {direct}");
    }

    [Test]
    public static void InlineBlock_PreMeasuresItsContentAtItsUsedWidth()
    {
        // CSS 2.1 §10.3.9 / §10.6.6: an auto-height inline-block is as tall as its content laid
        // out at its used (shrink-to-fit) width. 'X', a 2em inline-block and 'X' are 80px on one
        // 44px line (40px box on the baseline plus the strut's 4px descent). Pre-measured at the
        // content width less the 1em borders again, they wrapped to three lines, 84px
        // (vertical-align-122).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 20px/1 Ahem }" +
            " .w { display: inline-block; border: 1em solid } .w > div { display: inline-block; width: 2em; height: 2em }" +
            "</style></head><body><div><div class=w id=w>X<div></div><span>X</span></div></div></body></html>");
        var w = FindNode(root, n => n.Id == "w")!;
        True(Math.Abs(w.Box.ContentBox.Width - 80f) < 0.5f && Math.Abs(w.Box.ContentBox.Height - 44f) < 0.5f,
            $"one 80x44 line, got {w.Box.ContentBox.Width}x{w.Box.ContentBox.Height}");
    }

    [Test]
    public static void InlineBlock_CollapsedWhitespaceAroundReplacedChild_DoesNotMoveBaseline()
    {
        // CSS 2.1 §10.8.1: an inline-block bases on its last line box; §16.6.1: the newline and
        // indent around its only (replaced) child collapse away and generate no box. The 84px
        // wrappers hold a 40px canvas under a 1em border, so the baseline one is 60px above its
        // baseline and the 'middle' one centres 8px (half the Ahem x-height) above it: 10px
        // lower. The collapsed text's unplaced box top read as the content top and gave the
        // baseline wrapper a 20px-too-tall ascent, so the middle one sat 30px lower
        // (vertical-align-122).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 20px/1 Ahem }" +
            " .w { display: inline-block; border: 1em solid } .w > canvas { width: 4em; height: 2em }" +
            "</style></head><body><div><div class=w id=a>\n    <canvas></canvas>\n  </div>" +
            "<div class=w id=b style='vertical-align: middle'>\n    <canvas></canvas>\n  </div></div></body></html>");
        var a = FindNode(root, n => n.Id == "a")!.Box.BorderBox;
        var b = FindNode(root, n => n.Id == "b")!.Box.BorderBox;
        True(Math.Abs(a.Height - 84f) < 0.5f, $"an 84px wrapper, got {a.Height}");
        True(Math.Abs(b.Top - a.Top - 10f) < 0.5f, $"the middle wrapper 10px lower, got {b.Top - a.Top}");
    }

    [Test]
    public static void TextAlignLast_AlignsTheLastLineOfEachBlockInInlinePiece()
    {
        // CSS Text 3 §7.2: 'text-align-last' (inherited) aligns a block container's last line;
        // §9.2.1.1 splits the span around the block, so the line before the block ends a run
        // and is a last line too. 'XX XX' wraps in 3em: line 1 'XX' starts at 0, line 2 'XX'
        // sits flush right (x = 20px of the 60px band) — before, inside and after the block
        // (block-in-inline-align-last-001).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 20px/1 Ahem }" +
            " section { width: 3em; text-align-last: right }" +
            "</style></head><body><section><span><b id=a>XX XX</b><div><b id=b>XX XX</b></div><b id=c>XX XX</b></span></section></body></html>");
        foreach (var id in new[] { "a", "b", "c" })
        {
            var node = FindNode(root, n => n.Id == id)!;
            var frags = node.InlineFragments;
            True(frags is { Count: 2 }, $"#{id} wraps to two lines, got {frags?.Count}");
            True(Math.Abs(frags![0].Rect.Left) < 0.5f, $"#{id} line 1 starts at 0, got {frags[0].Rect.Left}");
            True(Math.Abs(frags[1].Rect.Left - 20f) < 0.5f, $"#{id} last line flush right at 20, got {frags[1].Rect.Left}");
        }
    }

    [Test]
    public static void SplitInline_EmptyLastPieceWithCancellingEdgeKeepsItsLine()
    {
        // CSS 2.1 §9.2.1.1 / §9.4.2: the piece of a broken inline after its block holds only
        // white space, but its 200px 'border-right' is non-zero, so the piece keeps a line box
        // (one 200px Ahem line) even though the -200px 'margin-right' cancels its width. The
        // piece was dropped for a zero net edge, and its line had no height (margin-right-114).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0 }</style></head><body>" +
            "<div id=d style='width: 200px'>\n  <span style='font: 200px/1 Ahem; border-right: 200px solid green; margin-right: -200px'>\n" +
            "    <div></div>\n  </span>\n</div></body></html>");
        var d = FindNode(root, n => n.Id == "d")!.Box.ContentBox;
        True(Math.Abs(d.Height - 200f) < 0.5f, $"the last piece's 200px line, got {d.Height}");
    }

    [Test]
    public static void OverflowingNoWrapInline_KeepsItsFullContentWidth()
    {
        // CSS 2.1 §10.6.1 / §11.1: an unbreakable inline run wider than its containing block
        // overflows it rather than clamping its content box to the block's width (blocks-018/019's
        // green span clipped at 10em, content-174's :before background clipped at 5em).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 20px/1 Ahem }" +
            " div { width: 5em } span { white-space: nowrap; background: green }" +
            "</style></head><body><div><span id=s>XXXXXXXXXX</span></div></body></html>");
        var s = FindNode(root, n => n.Id == "s")!.Box.ContentBox;
        True(Math.Abs(s.Width - 200f) < 0.5f, $"full 10em (200px) inline box, got {s.Width}");
    }

    [Test]
    public static void ShrinkToFit_NormalSpacesAroundPreSpaces_CountEverySurvivingSpace()
    {
        // CSS 2.1 §16.6.1: a collapsible space adjacent to a preserved ('white-space: pre') space
        // is not removed. A shrink-to-fit float holding '[<normal> </normal><pre> </pre>...]' must
        // count all 5 interior spaces (7em = 140px total), matching '[     ]' (white-space-mixed-002).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 20px/1 Ahem }" +
            " .f { float: left } .n { white-space: normal } .p { white-space: pre }" +
            "</style></head><body>" +
            "<div id=d class='f n'>[<span class=n> </span><span class=p> </span><span class=n> </span><span class=p> </span><span class=n> </span>]</div>" +
            "</body></html>");
        var d = FindNode(root, n => n.Id == "d")!.Box.ContentBox;
        True(Math.Abs(d.Width - 140f) < 0.5f, $"7em (140px) shrink-to-fit width, got {d.Width}");
        True(Math.Abs(d.Height - 20f) < 0.5f, $"single 20px line without wrapping, got {d.Height}");
    }

    [Test]
    public static void WhiteSpacePre_NoBreakBeforePreservedSpaceAndNoBlankTrailingNewlineLine()
    {
        // CSS 2.1 §9.4.2 / §16.6 / UAX #14 LB7 (× SP): a normal space followed by a preserved
        // 'white-space: pre' space is not a wrap opportunity (no break before a preserved space),
        // and a trailing newline at the end of a 'pre' block generates no extra line box
        // (white-space-mixed-001).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 20px/1 Ahem }" +
            " .pre { white-space: pre; width: 6em } .n { white-space: normal }" +
            "</style></head><body>" +
            "<div id=d class=pre>x<span class=n> </span>  xxxxxx\n</div>" +
            "</body></html>");
        var d = FindNode(root, n => n.Id == "d")!.Box.ContentBox;
        True(Math.Abs(d.Height - 20f) < 0.5f, $"one 20px line (no wrap before pre space and no blank trailing line), got {d.Height}");
    }

    [Test]
    public static void InlineContentArea_KeepsPrimaryFontHeightWhenFallbackWidensNormalLine()
    {
        // CSS 2.1 §10.6.1 / §10.8.1: under 'line-height: normal', a line that falls back to a face
        // with taller ascent/descent grows the line box, but the inline element's own content area
        // (its background/border box) keeps its primary font's ascent and descent about the line's
        // baseline (content-height-004).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0 }" +
            " span { font: 50px Ahem, Arial, sans-serif }" +
            "</style></head><body><span id=a>aa</span><span id=b>a\u611B</span></body></html>");
        var a = FindNode(root, n => n.Id == "a")!;
        var b = FindNode(root, n => n.Id == "b")!;
        var areaA = BoxEngine.InlineContentArea(a, a.Box.ContentBox);
        var areaB = BoxEngine.InlineContentArea(b, b.Box.ContentBox);
        True(Math.Abs(areaA.Height - areaB.Height) < 0.5f,
            $"primary-font content area height must not grow with fallback face: {areaA.Height} vs {areaB.Height}");
    }

    [Test]
    public static void InlineWrapperFragment_NegativeMarginDoesNotInflateBoxWidth()
    {
        // CSS 2.1 §8.3 / §8.4: an inline wrapper whose negative margin makes its edge advance <= 0
        // does not fold an inverted edge span into its union rect; FlushWrapperFragments must not
        // subtract that negative advance a second time (containing-block-017/018's #tl-control and
        // #br-control were 65px wide instead of 30px).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0; font: 16px/1 Ahem }" +
            " #tl { margin-left: -50px; margin-right: 20px; padding: 20px 15px; border-top: 30px solid red }" +
            " #br { margin-left: 20px; margin-right: -50px; padding: 20px 15px; border-bottom: 30px solid red }" +
            "</style></head><body><div style='padding-left: 100px'><span id=tl></span>XXXX<span id=br></span></div></body></html>");
        var tl = FindNode(root, n => n.Id == "tl")!.InlineFragmentBoxes![0].BorderBox;
        var br = FindNode(root, n => n.Id == "br")!.InlineFragmentBoxes![0].BorderBox;
        True(Math.Abs(tl.Width - 30f) < 0.5f, $"#tl border box must be 30px wide, got {tl.Width}");
        True(Math.Abs(br.Width - 30f) < 0.5f, $"#br border box must be 30px wide, got {br.Width}");
    }

    [Test]
    public static void RelativeInlineWithOnlyFloatChild_RecordsItsPaddingBoxFragment()
    {
        // CSS 2.1 §10.1: a relatively positioned inline holding only white space and a float
        // (containing an abspos box) still generates a fragment spanning its padding box so the
        // abspos descendant resolves 'left: 0; right: 0' to 100px (abspos-float-with-inline-container).
        var root = Layout(
            "<!DOCTYPE html><html><head><style>body { margin: 0 }" +
            " span { position: relative; padding-left: 100px }" +
            " #f { float: left } #a { position: absolute; top: 0; left: 0; right: 0; height: 100px }" +
            "</style></head><body><div><span id=s>\n  <div id=f><div id=a></div></div>\n</span></div></body></html>");
        var s = FindNode(root, n => n.Id == "s")!;
        True(s.InlineFragmentBoxes is { Count: 1 }, $"span records one fragment, got {s.InlineFragmentBoxes?.Count}");
        True(Math.Abs(s.InlineFragmentBoxes![0].PaddingBox.Width - 100f) < 0.5f,
            $"span padding box is 100px wide, got {s.InlineFragmentBoxes[0].PaddingBox.Width}");
        var a = FindNode(root, n => n.Id == "a")!.Box.BorderBox;
        True(Math.Abs(a.Width - 100f) < 0.5f, $"abspos box stretches to 100px, got {a.Width}");
    }

    [Test]
    public static void TextBlockOutline_PaintsAfterLaterSiblingContentInAppendixEStep10()
    {
        // CSS 2.1 Appendix E step 10: a <p> element's outline queues via PaintOutline and draws
        // after later in-flow siblings in the same stacking context, matching <div> outlines
        // (Drawer.Text.cs:52).
        const string html =
            "<!DOCTYPE html><html><head><style>body { margin: 0 }" +
            " p { margin: 0; width: 40px; height: 20px; outline: 10px solid rgb(0, 128, 0) }" +
            " div { width: 40px; height: 20px; background: rgb(255, 0, 0) }" +
            "</style></head><body><p>A</p><div></div></body></html>";
        var doc = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 100, 100);
        BoxEngine.Layout(doc.Root, 100, 100);
        using var bmp = Drawer.DrawToBitmap(100, 100, doc.Root, new Viewport { ViewportHeight = 100 });
        // At (20, 25), the <p>'s 10px bottom outline overlaps the following red <div>; Appendix E
        // step 10 paints the outline on top of the <div>'s background, so the pixel must be green.
        var px = bmp.GetPixel(20, 25);
        True(px.Green > 100 && px.Red < 50,
            $"outline on <p> must paint over following sibling's background (green), got {px}");
    }

    [Test]
    public static void LeadingSpaceAfterACollapsibleSpace_DoesNotForceTheWrap()
    {
        // CSS 2.1 §16.6.1: a collapsible space following another one (across inline boundaries,
        // here past a whitespace-only span) is removed, so it cannot push the next word off a
        // line it fits: 'XXXX <span> </span> XXXX' is exactly 9em. It was fitted with its
        // leading space and wrapped (white-space-normal-004's last line).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} div{font-family:Ahem;font-size:20px;" +
            "line-height:1;width:180px}</style><div id='d'>XXXX <span> </span> XXXX</div>");
        var d = FindNode(root, n => n.Id == "d")!.Box.ContentBox;
        True(Math.Abs(d.Height - 20f) < 0.5f, $"one 20px line, got {d.Height}px");
    }

    [Test]
    public static void Nobr_MapsToNowrap_SoItsRunWrapsAsOneUnitAndItsFloatObeysRule6()
    {
        // WHATWG HTML §15.3.4 (Rendering, phrasing content): the UA style sheet must carry
        // 'nobr { white-space: nowrap }' (with 'nobr wbr { white-space: normal }'). Without the
        // mapping <nobr> soft-wraps like a plain inline: WPT floats-line-wrap-shifted-001 broke
        // INSIDE its <nobr>, left '2222' on the first line and dropped the float below THAT
        // line instead of below the line holding the nobr box — CSS 2.1 §9.5.1 rule 6: a
        // float's outer top may not be higher than any line-box containing a box generated by
        // an element earlier in the source document.
        var root = Layout(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div style='font:10px/1 Ahem;width:12ch'>" +
            "<span id='t1'>1111</span> <nobr><span id='t2'>2222</span> " +
            "<div id='f' style='float:left;width:12ch;height:1em'></div> " +
            "<span id='t3'>3333</span></nobr></div></body></html>");
        var nobr = FindNode(root, n => n.TagName == "NOBR")!;
        True(nobr.GetWhiteSpace() == WhiteSpace.NoWrap,
            $"the UA sheet maps <nobr> to white-space: nowrap, got {nobr.GetWhiteSpace()}");
        var t1 = FindNode(root, n => n.Id == "t1")!;
        var t2 = FindNode(root, n => n.Id == "t2")!;
        var t3 = FindNode(root, n => n.Id == "t3")!;
        var f = FindNode(root, n => n.Id == "f")!;
        // Ahem: 1em = 10px per glyph, line-height 10px, 12ch = 120px. '1111' (40px) ends line 1
        // at the only break opportunity — the space before <nobr>; the nobr run cannot fit
        // beside it and wraps to line 2 as ONE unit (no break between '2222' and '3333').
        True(Math.Abs(t1.Box.BorderBox.Top) < 0.5f,
            $"'1111' starts line 1 at y 0, got {t1.Box.BorderBox.Top}");
        True(Math.Abs(t2.Box.BorderBox.Top - 10f) < 0.5f && Math.Abs(t3.Box.BorderBox.Top - 10f) < 0.5f,
            $"the whole nobr run wraps to line 2 together (t2 y {t2.Box.BorderBox.Top}, t3 y {t3.Box.BorderBox.Top})");
        // §9.5.1 rule 6: the full-width float sits BELOW line 2 — the line box holding the nobr
        // box of an element earlier in source — not directly below line 1.
        True(Math.Abs(f.Box.BorderBox.Top - 20f) < 0.5f,
            $"the float clears the nobr line box (y 20), got {f.Box.BorderBox.Top}");
    }

}
