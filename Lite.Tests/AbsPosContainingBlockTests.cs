using Lite;
using Lite.Models;
using Lite.Layout;
using Lite.Extensions;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §10.1 containing-block regressions from the abspos / containing-block-initial
/// families: the root element itself positioned, positioned inline ancestors, and body background
/// propagation through anonymous table wrappers (§14.2).</summary>
public static class AbsPosContainingBlockTests
{
    private static LayoutNode Layout(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? Find(LayoutNode node, string tag, string? id = null)
    {
        if (node.TagName == tag && (id is null || node.Id == id)) return node;
        foreach (var c in node.Children)
        {
            var found = Find(c, tag, id);
            if (found is not null) return found;
        }
        return null;
    }

    [Test]
    public static void AbsInBlockInRelativeInline_IsContainedByTheInline()
    {
        // abspos-in-block-in-inline-in-relpos-inline, §10.1: the block broken out of the relative
        // span (§9.2.1.1) is not positioned, so the span stays the containing block of the abs
        // box inside it — the bounding box of its first and last fragments (one 100px
        // inline-block on each side of the block), not the 800px initial containing block.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}.ib{display:inline-block;width:100px;height:1px}" +
            "#t{position:absolute;width:100%;height:10px}</style>" +
            "<div><span style=\"position:relative\"><div class=\"ib\"></div><span><div><div id=\"t\"></div></div></span>" +
            "<div class=\"ib\"></div></span></div>");
        var t = Find(root, "DIV", "t");
        True(t is not null, "node missing");
        True(Math.Abs(t!.Box.ContentBox.Width - 100f) < 0.5f,
            $"100% of the relative span's §10.1 box must be 100px, got {t.Box.ContentBox.Width}");
    }

    [Test]
    public static void AbsPosRoot_ResolvesAgainstInitialContainingBlock()
    {
        // abspos-containing-block-initial-004a: html itself is position:absolute at 100,100
        // inside the initial containing block; the positioned pass must resolve it.
        var root = Layout("<!DOCTYPE html><html style=\"position:absolute; left:100px; top:100px;" +
            "width:100px; height:100px; border:10px solid black; margin:0\"><body></body></html>");
        var box = root.Box.ContentBox;
        True(box.Left == 110f && box.Top == 110f,
            $"html border box must sit at 110,110 (content 100,100 + border 10), got {box.Left},{box.Top}");
        True(box.Width == 100f && box.Height == 100f, $"html content box must be 100x100, got {box.Width}x{box.Height}");
    }

    [Test]
    public static void AbsPosInlineContainingBlock_IsTheInlineExtent()
    {
        // abspos-inline-003: the abs-pos span's containing block is the RELATIVE inline span
        // around it (§10.1) — its padding box, where the line fragment landed.
        var root = Layout("<!DOCTYPE html><style>p{font:16px monospace;margin:0}</style>" +
            "<p><span>filler text </span>The test has <span id=\"t\"><span id=\"a\" " +
            "style=\"position:absolute; top:0; left:0\">PASSED</span><span>FAILED</span></span>.</p>");
        var a = Find(root, "SPAN", "a");
        var t = Find(root, "SPAN", "t");
        True(a is not null && t is not null, "nodes missing");
        // The abs box's top-left must coincide with the .test span's fragment top-left.
        True(Math.Abs(a!.Box.ContentBox.Left - t!.Box.ContentBox.Left) < 1f &&
             Math.Abs(a.Box.ContentBox.Top - t.Box.ContentBox.Top) < 1f,
            $"abs box {a.Box.ContentBox.Location} must align with the inline CB fragment {t.Box.ContentBox.Location}");
    }

    [Test]
    public static void BodyBackground_PropagatesThroughAnonymousTableWrappers()
    {
        // abspos-containing-block-initial-004e: html display:table wraps BODY in anonymous
        // table boxes; §14.2 still propagates the DOM body's background to the canvas.
        var root = Layout("<!DOCTYPE html><html style=\"display:table\"><body " +
            "style=\"position:absolute; left:100px; top:100px; width:100px; height:100px; " +
            "border:10px solid black; background:yellow; margin:0\"></body></html>");
        var bitmap = Drawer.DrawToBitmap(200, 200, root, new Viewport { ViewportHeight = 200 });
        using (bitmap)
        {
            // The canvas must be yellow (propagated) away from the box, not the UA white.
            True(bitmap.GetPixel(180, 180) == SKColors.Yellow,
                $"canvas must take the body's propagated yellow, got {bitmap.GetPixel(180, 180)}");
        }
    }

    [Test]
    public static void DisplayTableHeight_IsTheContentHeightUnlessTheBoxIsATableElement()
    {
        // abspos-containing-block-initial-004c/d, 005b/d: §10.6 — 'height' is the content height
        // for a content-box 'display: table' box, so its rows fill 100px inside the 10px border,
        // in flow and absolutely positioned. Only an HTML TABLE is border-box sized (the same tag
        // rule as its width): its 100px height spans the border, leaving 80px of rows.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            ".t{width:100px;height:100px;border:10px solid black}" +
            "#a,#b{display:table}#b{position:absolute;top:200px}#c{position:absolute;top:400px;border-spacing:0}" +
            "</style><div id=\"a\" class=\"t\"><div>x</div></div><div id=\"b\" class=\"t\"><div>x</div></div>" +
            "<table id=\"c\" class=\"t\"><tr><td>x</td></tr></table>");
        var a = Find(root, "DIV", "a");
        var b = Find(root, "DIV", "b");
        var c = Find(root, "TABLE", "c");
        True(a is not null && b is not null && c is not null, "nodes missing");
        True(Math.Abs(a!.Children[0].Box.ContentBox.Height - 100f) < 0.5f,
            $"an in-flow display:table box's row must fill its 100px content height, got {a.Children[0].Box.ContentBox.Height}");
        True(Math.Abs(b!.Box.ContentBox.Height - 100f) < 0.5f,
            $"an abs display:table box with height:100px must be 100px tall inside its border, got {b.Box.ContentBox.Height}");
        True(Math.Abs(c!.Box.BorderBox.Height - 100f) < 0.5f,
            $"an HTML TABLE's height:100px must span its border box, got border box {c.Box.BorderBox.Height}");
    }

    [Test]
    public static void AbsPosRtl_StaticPositionHangsFromTheFlowRightEdge()
    {
        // absolute-non-replaced-width-002/012: left/right auto under rtl take the static
        // position, which is the RIGHT edge of the flow band — the box hugs #c's right inner
        // edge whether or not whitespace text surrounds it.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#c{direction:rtl;position:relative;width:200px;height:200px;border:5px solid black}" +
            "#a{position:absolute;width:50px;height:50px}</style>" +
            "<div id=\"c\">\n  <div id=\"a\"></div>\n</div>");
        var a = Find(root, "DIV", "a");
        True(a is not null, "node missing");
        True(Math.Abs(a!.Box.ContentBox.Right - 205f) < 0.5f,
            $"abs box must end at #c's inner right edge (205), got {a.Box.ContentBox.Right}");
    }

    [Test]
    public static void OverConstrainedAbsPos_UnderRtlKeepsRightAndIgnoresLeft()
    {
        // §10.3.7 (rule 2) and §10.3.8 (same rules for a replaced box): with 'left', 'width'
        // and 'right' all given and no auto margin the equation is over-constrained; under the
        // containing block's rtl 'right' wins and 'left' is ignored. Keeping 'left'
        // unconditionally put absolute-replaced-width-071/076's blue square one margin-left to
        // the right of the reference.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#cb{position:relative;direction:rtl;width:200px;height:100px}" +
            "#t{position:absolute;left:24px;right:24px;width:50px;height:20px;background:red}" +
            "</style><div id=\"cb\"><div id=\"t\"></div></div>");
        var t = Find(root, "DIV", "t");
        True(t is not null, "node missing");
        True(Math.Abs(t!.Box.ContentBox.Right - 176f) < 0.5f,
            $"an over-constrained rtl abs box must honour 'right' (right edge 176), got {t.Box.ContentBox.Right}");
    }

    [Test]
    public static void AbsPosMinMaxHeight_ClampsTheHeightItsChildrenResolveAgainst()
    {
        // absolute-non-replaced-max-001 / -min-001: §10.7 applies 'max-height' / 'min-height' to
        // the tentative height before the box's content is laid out, so a child's percentage
        // height resolves against the clamped height (the containing block's "new size").
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#max{position:absolute;width:80px;height:80px;max-width:40px;max-height:40px}" +
            "#min{position:absolute;left:100px;width:0;height:0;min-width:20px;min-height:20px}" +
            "#a{width:50%;height:50%}#b{width:100%;height:100%}</style>" +
            "<div id=\"max\"><div id=\"a\"></div></div><div id=\"min\"><div id=\"b\"></div></div>");
        var a = Find(root, "DIV", "a");
        var b = Find(root, "DIV", "b");
        True(a is not null && b is not null, "nodes missing");
        True(Math.Abs(a!.Box.ContentBox.Width - 20f) < 0.5f && Math.Abs(a.Box.ContentBox.Height - 20f) < 0.5f,
            $"50% of a max-clamped 40x40 abs box must be 20x20, got {a.Box.ContentBox.Size}");
        True(Math.Abs(b!.Box.ContentBox.Width - 20f) < 0.5f && Math.Abs(b.Box.ContentBox.Height - 20f) < 0.5f,
            $"100% of a min-clamped 20x20 abs box must be 20x20, got {b.Box.ContentBox.Size}");
    }

    [Test]
    public static void EmptyRelativeInline_IsContainingBlockAtItsLinePoint()
    {
        // toogle-abspos-on-relpos-inline-child: §10.1 — a relative span holding only white space
        // and an abs child generates no line fragment, but it is still an inline box at the
        // start of its line (the div's content corner, 58,58), so 'top/left: -50px' lands at
        // 8,8 — not at -50,-50 from the page origin.
        var root = Layout("<!DOCTYPE html><style>body{margin:8px}</style>" +
            "<div style=\"width:50px;height:50px;padding-left:50px;padding-top:50px\">" +
            " <span style=\"position:relative\"> <div id=\"v\" style=\"position:absolute;top:-50px;left:-50px;" +
            "width:100px;height:100px\"></div> </span></div>");
        var v = Find(root, "DIV", "v");
        True(v is not null, "node missing");
        True(Math.Abs(v!.Box.ContentBox.Left - 8f) < 0.5f && Math.Abs(v.Box.ContentBox.Top - 8f) < 0.5f,
            $"abs child of an empty relative span must sit at 8,8, got {v.Box.ContentBox.Location}");
    }

    [Test]
    public static void RtlAbsPosWithAutoOffsets_ShrinksToTheSpaceLeftOfItsStaticPosition()
    {
        // abspos-block-level-001: §10.3.7 shrink-to-fit with 'left' and 'right' both auto uses the
        // width the containing block leaves from the static position; under rtl the box grows
        // leftward from its right-edge static position, so a short text fits on one line.
        var root = Layout("<!DOCTYPE html><style>body{margin:0;font:16px serif}" +
            "#c{direction:rtl;width:600px}#a{position:absolute}</style>" +
            "<div id=\"c\"><div id=\"a\">Block-level abspos before inline content</div></div>");
        var a = Find(root, "DIV", "a");
        True(a is not null, "node missing");
        True(a!.Box.ContentBox.Height < 30f && Math.Abs(a.Box.ContentBox.Right - 600f) < 0.5f,
            $"the rtl abs box must be one line ending at 600, got {a.Box.ContentBox}");
    }

    [Test]
    public static void BlockLevelAbsAfterText_TakesTheNextLineAtTheContentEdge()
    {
        // abspos-007 / between-float-and-text, §10.3.7 / §10.6.4: the hypothetical box of an
        // abs <div> is a block, so after inline content it starts below that line, at the
        // content edge (in-flow blocks ignore floats, §9.5) — also when the abs box is nested in
        // an inline. Under rtl a block-level abs box before any content starts at the right edge.
        var root = Layout("<!DOCTYPE html><style>body{margin:0;font:20px/20px serif}" +
            "#f{float:left;width:50px;height:100px}.a{position:absolute;width:10px;height:10px}</style>" +
            "<div><div id=\"f\"></div><span>x<div class=\"a\" id=\"n\"></div></span></div>" +
            "<div style=\"margin-top:200px\">&nbsp;<div class=\"a\" id=\"b\"></div></div>" +
            "<div style=\"direction:rtl;width:400px\"><div class=\"a\" id=\"r\"></div><span>abc</span></div>");
        var n = Find(root, "DIV", "n");
        var b = Find(root, "DIV", "b");
        var r = Find(root, "DIV", "r");
        True(n is not null && b is not null && r is not null, "nodes missing");
        True(n!.Box.ContentBox.Left == 0f && Math.Abs(n.Box.ContentBox.Top - 20f) < 0.5f,
            $"nested abs after 'x' must sit at 0,20 (next line, content edge, over the float), got {n.Box.ContentBox.Location}");
        True(b!.Box.ContentBox.Left == 0f && Math.Abs(b.Box.ContentBox.Top - 240f) < 0.5f,
            $"abs after the nbsp line (220..240) must sit at 0,240, got {b.Box.ContentBox.Location}");
        True(Math.Abs(r!.Box.ContentBox.Right - 400f) < 0.5f,
            $"rtl block-level abs before content must end at the right edge 400, got {r.Box.ContentBox.Right}");
    }

    [Test]
    public static void BlockLevelAbsAfterAnInlineStartBorder_TakesTheNextLine()
    {
        // static-inside-inline-002, §9.4.2: an inline box's non-zero start border is content of
        // the line, so an abs <div> right after it (and before any text) starts below the line.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#s{line-height:50px;border-left:20px solid transparent;margin-left:-20px}" +
            "#a{position:absolute;width:10px;height:10px}</style>" +
            "<div><span id=\"s\"><div id=\"a\"></div>X</span></div>");
        var a = Find(root, "DIV", "a");
        True(a is not null, "node missing");
        True(Math.Abs(a!.Box.ContentBox.Top - 50f) < 0.5f, $"the abs box must start below the 50px line, got {a.Box.ContentBox.Top}");
    }

    [Test]
    public static void AbsPosTableChild_TakesTheTableStartAsItsStaticPosition()
    {
        // top-applies-to-005 / left-applies-to-005: §9.7 blockifies an abs-pos
        // 'table-column-group' child of a table; with one offset 'auto' on each axis its static
        // position (§10.3.7 / §10.6.4) is the start of the table's content area (40,30), not
        // the initial containing block's corner.
        var root = Layout("<!DOCTYPE html><style>body{margin:30px 40px}" +
            "#t{display:table}#r{display:table-row}#c{display:table-cell}" +
            "#a,#b{position:absolute;width:20px;height:20px}" +
            "#a{display:table-column-group;top:0}#b{display:table-caption;left:0}</style>" +
            "<div id=\"t\"><div id=\"a\"></div><div id=\"b\"></div><div id=\"r\"><div id=\"c\">x</div></div></div>");
        var a = Find(root, "DIV", "a");
        var b = Find(root, "DIV", "b");
        True(a is not null && b is not null, "nodes missing");
        True(Math.Abs(a!.Box.ContentBox.Left - 40f) < 0.5f && a.Box.ContentBox.Top == 0f,
            $"#a (top:0, left:auto) must sit at 40,0, got {a.Box.ContentBox.Location}");
        True(b!.Box.ContentBox.Left == 0f && Math.Abs(b.Box.ContentBox.Top - 30f) < 0.5f,
            $"#b (left:0, top:auto) must sit at 0,30, got {b.Box.ContentBox.Location}");
    }

    [Test]
    public static void AbsPosTableColumnGroupChild_PaintsItsOwnBorderBox()
    {
        // top-applies-to-005 / -006: §9.7 blockifies the abs-pos child's 'table-column-group'
        // (and 'table-column') display to 'block', so it is NOT a column of the table — its
        // background paints its own border box (§14.2), not the §17.5.1 cell-area band, which
        // clipped the green square to the table's own (18px-tall) box.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table}#a{display:table-column-group;position:absolute;top:0;left:auto;width:96px;height:96px;background:green}" +
            "</style><div id=\"t\"><div id=\"a\"></div><div id=\"r\"><div id=\"c\">x</div></div></div>");
        var bitmap = Drawer.DrawToBitmap(400, 200, root, new Viewport { ViewportHeight = 200 });
        using (bitmap)
        {
            True(bitmap.GetPixel(50, 10) == SKColors.Green && bitmap.GetPixel(50, 90) == SKColors.Green,
                $"the whole 96px green square must paint, got (50,10)={bitmap.GetPixel(50, 10)} (50,90)={bitmap.GetPixel(50, 90)}");
        }
    }

    private static LayoutNode LayoutAhem(string html)
    {
        FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "Lite.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    private static LayoutNode? FindNode(LayoutNode n, Func<LayoutNode, bool> pred) =>
        pred(n) ? n : n.Children.Select(c => FindNode(c, pred)).FirstOrDefault(r => r is not null);

    private const string SplitInlinePage = "<!DOCTYPE html><style>body{margin:0;font:20px Ahem}div{width:200px}" +
        "#test{border:5px solid silver;padding:10px;position:relative}" +
        ".position{height:30px;width:30px;position:absolute}" +
        "<DIR>.top-left{background:green;left:0;top:0}.bottom-right{background:green;bottom:0;right:0}</style>" +
        "<div><span id=\"test\">XXXXXXXX<span class=\"position bottom-right\">BR</span>" +
        "<span class=\"position top-left\">TL</span> YYYYY</span></div>";

    private static void Near(float actual, float expected, string what) =>
        True(Math.Abs(actual - expected) < 0.01f, $"{what} must be {expected}, got {actual}");

    [Test]
    public static void SplitInlineContainingBlock_TakesTheFirstFragmentsStartAndTheLastFragmentsEnd()
    {
        // containing-block-017 (§10.1): the containing block of an abs-pos box whose ancestor is
        // an inline split over lines is "the bounding box around the padding boxes of the first
        // and the last inline boxes". Its left edge is the FIRST fragment's start padding edge
        // (text start 15 − padding 10 = 5), its right edge the LAST fragment's end padding edge
        // (line 2 ends at 100, + padding = 110) — not the union of every fragment plus the
        // border, which ran from −15 to 190.
        var root = LayoutAhem(SplitInlinePage.Replace("<DIR>", ""));
        var test = FindNode(root, n => n.Id == "test");
        var tl = FindNode(root, n => n.GetPosition() == PositionType.Absolute && n.DisplayText == "TL");
        var br = FindNode(root, n => n.GetPosition() == PositionType.Absolute && n.DisplayText == "BR");
        True(test is not null && tl is not null && br is not null, "nodes missing");
        True(test!.InlineFragmentBoxes is { Count: 2 },
            $"#test must split over two lines, got {test.InlineFragmentBoxes?.Count ?? 0} fragments");
        var fragments = test.InlineFragmentBoxes!;
        var first = fragments[0].PaddingBox;
        var last = fragments[1].PaddingBox;
        Near(first.Left, 5f, "first fragment padding-box left");
        Near(last.Right, 110f, "last fragment padding-box right");
        Near(tl!.Box.ContentBox.Left, 5f, "top-left square's left (left: 0)");
        Near(tl.Box.ContentBox.Top, first.Top, "top-left square's top (top: 0)");
        Near(br!.Box.ContentBox.Right, 110f, "bottom-right square's right (right: 0)");
        Near(br.Box.ContentBox.Bottom, last.Bottom, "bottom-right square's bottom (bottom: 0)");
    }

    [Test]
    public static void SplitInlineContainingBlock_UnderRtlTakesTheFirstFragmentsEndEdge()
    {
        // containing-block-018 (§10.1 + §9.10): the block container is 'direction: rtl', so the
        // inline's lines run from the right: the containing block's right edge is the FIRST
        // fragment's end padding edge and its left edge the LAST fragment's start padding edge —
        // the same two fragments as under ltr, read from the other side. The old union rule
        // took the left edge from the first line (30 here: its text starts 15px further right
        // than line 2's, so the square at left: 0 sat 55px off). The edges are asserted against
        // the engine's own fragment boxes: under rtl those boxes still reserve the inline's
        // start padding on its left (lane T: FlushWrapperFragments), which this rule must follow,
        // not second-guess.
        var root = LayoutAhem(SplitInlinePage.Replace("<DIR>", "div{direction:rtl}"));
        var test = FindNode(root, n => n.Id == "test");
        var tl = FindNode(root, n => n.GetPosition() == PositionType.Absolute && n.DisplayText == "TL");
        var br = FindNode(root, n => n.GetPosition() == PositionType.Absolute && n.DisplayText == "BR");
        True(test is not null && tl is not null && br is not null, "nodes missing");
        True(test!.InlineFragmentBoxes is { Count: 2 },
            $"#test must split over two lines, got {test.InlineFragmentBoxes?.Count ?? 0} fragments");
        var fragments = test.InlineFragmentBoxes!;
        var first = fragments[0].PaddingBox;
        var last = fragments[1].PaddingBox;
        Near(first.Right, 200f, "first fragment padding-box right");
        Near(last.Left, 85f, "last fragment padding-box left");
        True(Math.Abs(first.Left - last.Left) > 20f && Math.Abs(first.Right - last.Right) > 1f,
            "the two lines must start and end at different x for this page to tell the two readings apart");
        Near(tl!.Box.ContentBox.Left, last.Left, "top square's left (left: 0) is the LAST fragment's start edge");
        Near(tl.Box.ContentBox.Top, first.Top, "top square's top (top: 0)");
        Near(br!.Box.ContentBox.Right, first.Right, "bottom square's right (right: 0) is the FIRST fragment's end edge");
        Near(br.Box.ContentBox.Bottom, last.Bottom, "bottom square's bottom (bottom: 0)");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
