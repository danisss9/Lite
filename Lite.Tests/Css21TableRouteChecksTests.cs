using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Batch 7 route lane R1: every table kind reads a passing render and rejects
/// deliberately broken renders of its own family (fail closed, no false passes).</summary>
public static class Css21TableRouteChecksTests
{
    private static (SkiaSharp.SKBitmap Bitmap, LayoutNode Root) Page(string css, string body)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>{css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        return (bitmap, page.Root);
    }

    private static WptRunner.RunResult Read(VisualCheck check, string sentence, string css, string body)
    {
        var (bitmap, root) = Page(css, $"<p>{sentence}</p>{body}");
        return VisualChecks.Evaluate(check, new RenderSet(bitmap, null, null), root, sentence, "r1-test");
    }

    private static void Passes(WptRunner.RunResult r, string what) => True(r.Passed, $"{what}: {r.Detail}");

    private static void Fails(WptRunner.RunResult r, string what) =>
        True(r.Cat == WptRunner.Cat.Fail, $"{what} must fail, got {r.Cat}: {r.Detail}");

    private static void NotPassed(WptRunner.RunResult r, string what) => True(!r.Passed, $"{what} must not pass: {r.Detail}");

    [Test]
    public static void TableRoute_CaptionPositionReadsTheCaptionAgainstTheGrid()
    {
        const string sentence = "Test passes if the word ABOVE is above the box.";
        var check = new VisualCheck("caption-position", Needle: "above", Side: "above", Variant: "box");
        const string table = "<table><caption>ABOVE</caption><tr><td></td></tr></table>";
        const string css = "table { background: blue } td { width: 2in; height: 1in }";
        Passes(Read(check, sentence, css, table), "caption on top");
        Fails(Read(check, sentence, css + " caption { caption-side: bottom }", table), "caption below the box");
        Fails(Read(check, sentence, "td { width: 2in; height: 1in }", table), "no box painted");
        Fails(Read(check with { BoxColor = "orange" }, sentence, css, table), "box of another colour");
        NotPassed(Read(check, sentence, css, "<div>ABOVE</div><table><tr><td></td></tr></table>"), "text outside a caption");
        var wide = new VisualCheck("caption-position", Needle: "filler text", Side: "below", Variant: "box", Edge: "right");
        const string css2 = "table { background: blue; caption-side: bottom } td { width: 100px; height: 50px }";
        Passes(Read(wide, sentence, css2, "<table><caption>Filler Text Filler Text Filler Text</caption><tr><td></td></tr></table>"),
            "caption wrapped inside the table width");
        Fails(Read(wide, sentence, css2 + " caption { white-space: nowrap; position: relative; left: 60px }",
            "<table><caption>Filler Text Filler Text Filler Text</caption><tr><td></td></tr></table>"), "caption past the right edge");
        // Whatever the font: reading only the caption's own box missed this in most of them.
        Fails(Read(wide, sentence, css2 + " caption { font-family: Courier New, monospace; white-space: nowrap; position: relative; left: 60px }",
            "<table><caption>Filler Text Filler Text Filler Text</caption><tr><td></td></tr></table>"), "the same in a monospaced font");
    }

    [Test]
    public static void TableRoute_CaptionPositionGridReadsColourAndShape()
    {
        const string sentence = "Test passes if blue text appears above the three-by-three grid below.";
        var check = new VisualCheck("caption-position", Needle: "simple table", Side: "above", Variant: "grid",
            Color: "blue", Rows: 3, Cols: 3);
        string Grid(int rows) => "<table><caption>simple table</caption>" +
            string.Concat(Enumerable.Repeat("<tr><td>Cell</td><td>Cell</td><td>Cell</td></tr>", rows)) + "</table>";
        const string css = "caption { color: blue } td { border: solid black }";
        Passes(Read(check, sentence, css, Grid(3)), "blue caption over a 3x3 grid");
        Fails(Read(check, sentence, "td { border: solid black }", Grid(3)), "black caption");
        Fails(Read(check, sentence, css, Grid(2)), "two rows");
    }

    [Test]
    public static void TableRoute_CellTextAlignReadsTheSpecifiedContentBox()
    {
        const string sentence = "Test passes if the Filler Text is at the bottom of the box below.";
        var bottom = new VisualCheck("cell-text-align", Edge: "bottom");
        // The row height comes from a tall neighbour (Lite ignores 'vertical-align' in a cell
        // with its own 'height' - data-alignment-001, handed to TbG - so that shape cannot
        // make the passing render).
        const string table = "<table><tr><td><div style='height: 160px; width: 4px'></div></td><td class=f>Filler Text</td></tr></table>";
        const string css = "td { border: 1px solid black } .f { width: 10em; vertical-align: ";
        Passes(Read(bottom, sentence, css + "bottom }", table), "bottom-aligned");
        Fails(Read(bottom, sentence, css + "top }", table), "top-aligned");
        Fails(Read(bottom with { Edge = "middle" }, sentence, css + "bottom }", table), "bottom read as middle");
        Passes(Read(bottom with { Edge = "middle" }, sentence, css + "middle }", table), "middle-aligned");
        Fails(Read(bottom with { Edge = "top" }, sentence, css + "middle }", table), "middle read as top");
        Passes(Read(bottom with { Edge = "top" }, sentence, css + "top }", table), "top-aligned read as top");
        var right = new VisualCheck("cell-text-align", Side: "right");
        const string h = "td { border: 1px solid blue; width: 120px; height: 120px; text-align: ";
        const string single = "<table><tr><td>Filler Text</td></tr></table>";
        Passes(Read(right, sentence, h + "right }", single), "right-aligned");
        Fails(Read(right, sentence, h + "left }", single), "left read as right");
        Fails(Read(right with { Side = "center" }, sentence, h + "left }", single), "left read as centred");
        Passes(Read(right with { Side = "center" }, sentence, h + "center }", single), "centred");
        Passes(Read(right with { Side = "left" }, sentence, h + "left }", single), "left-aligned");
        NotPassed(Read(bottom, sentence, "", "<div>Filler Text</div>"), "text outside a cell");
    }

    [Test]
    public static void TableRoute_CellTextAlignJustifyReadsEveryLineButTheLast()
    {
        const string sentence = "Test passes if the Filler Text below is horizontally justified within the box.";
        var check = new VisualCheck("cell-text-align", Side: "justify");
        const string table = "<table><tr><td>Filler Text Filler Text</td></tr></table>";
        const string css = "td { border: 2px solid blue; height: 120px; width: 120px; text-align: ";
        Passes(Read(check, sentence, css + "justify }", table), "justified");
        Fails(Read(check, sentence, css + "left }", table), "ragged");
        NotPassed(Read(check, sentence, css + "justify } td { width: 400px }", table), "one line shows no justification");
    }

    [Test]
    public static void TableRoute_CellFillReadsLinesOfCells()
    {
        const string sentence = "Test passes if the two middle rows of the table are blue.";
        var check = new VisualCheck("cell-fill", Dimension: "row", Count: 2, Color: "blue");
        string Rows(params bool[] blue) => "<table>" + string.Concat(blue.Select(b =>
            $"<tr{(b ? " class=b" : "")}><td></td><td></td><td></td></tr>")) + "</table>";
        const string css = "td { border: 1px solid black; width: 2em; height: 2em } .b { background: blue }";
        Passes(Read(check, sentence, css, Rows(false, true, true, false)), "middle rows blue");
        Fails(Read(check, sentence, css, Rows(true, true, true, true)), "every row blue");
        Fails(Read(check, sentence, css, Rows(false, true, false, false)), "one middle row blue");
        Fails(Read(check, sentence, css, Rows(false, true, true)), "no symmetric middle");
        var cols = new VisualCheck("cell-fill", Dimension: "column", Colors: ["blue", "blue", "purple", "purple"]);
        const string colCss = "td { width: 2em; height: 2em } #a { background: blue } #b { background: purple }";
        const string colTable = "<table><colgroup id=a><col><col></colgroup><colgroup id=b><col><col></colgroup>" +
            "<tr><td></td><td></td><td></td><td></td></tr><tr><td></td><td></td><td></td><td></td></tr></table>";
        Passes(Read(cols, sentence, colCss, colTable), "column groups");
        Fails(Read(cols with { Colors = ["purple", "purple", "blue", "blue"] }, sentence, colCss, colTable), "groups swapped");
    }

    [Test]
    public static void TableRoute_StackSequenceReadsHeaderAndFooterOrder()
    {
        const string sentence = "Test passes if the blue square below is stacked on top of the orange box.";
        var check = new VisualCheck("stack-sequence", ColorA: "blue", ColorB: "orange", Relation: "above");
        const string css = ".t { display: table } .g { display: table-row-group } .h { display: table-header-group; background: blue }" +
            " .f { display: table-footer-group; background: orange } .g { background: orange } .r { display: table-row }" +
            " .c { display: table-cell; width: 1in; height: 1in }";
        string Stack(string order) => "<div class=t>" + string.Concat(order.Select(k => k switch
        {
            'h' => "<div class=h><div class=r><div class=c></div></div></div>",
            'f' => "<div class=f><div class=r><div class=c></div></div></div>",
            _ => "<div class=g><div class=r><div class=c></div></div></div>",
        })) + "</div>";
        Passes(Read(check, sentence, css, Stack("fgh")), "header group renders first");
        Fails(Read(check with { Relation = "below" }, sentence, css, Stack("fgh")), "blue read as below");
        Fails(Read(check, sentence, css.Replace("table-header-group", "table-footer-group").Replace(".f { display: table-footer-group",
            ".f { display: table-header-group"), Stack("fgh")), "blue at the bottom");
        var some = check with { Relation = "below", Variant = "one-or-two" };
        const string css3 = "table { border-collapse: collapse } td { width: 1in; height: 1in; border: 1px solid black; padding: 0 }" +
            " .o { background: orange } .b { background: blue }";
        string Column(string cells) => "<table>" + string.Concat(cells.Select(c => $"<tr><td class={(c == 'b' ? "b" : "o")}></td></tr>")) + "</table>";
        Passes(Read(some, sentence, css3, Column("oobo")), "blue beneath two, one under it");
        Passes(Read(some, sentence, css3, Column("obo")), "blue beneath one, one under it");
        Fails(Read(some, sentence, css3, Column("ooob")), "nothing under the blue");
        Fails(Read(some, sentence, css3, Column("boo")), "blue on top");
    }

    [Test]
    public static void TableRoute_RowBorderReadsTheStatedEdgesOnly()
    {
        // The structure comes from a real 3x3 table; the stated blue edges are painted onto
        // the render, so each read sees exactly the alteration under test.
        const string sentence = "Test passes if there is a blue border around the topmost row of a three-by-three table.";
        var (render, root) = Page("table { border-collapse: collapse } td { border: 1px solid black; width: 50px; height: 50px }",
            $"<p>{sentence}</p><table>" + string.Concat(Enumerable.Repeat("<tr><td></td><td></td><td></td></tr>", 3)) + "</table>");
        var cells = new List<LayoutNode>();
        void Walk(LayoutNode n) { if (n.TagName == "TD") cells.Add(n); foreach (var c in n.Children) Walk(c); }
        Walk(root);
        True(cells.Count == 9, "nine cells");
        SkiaSharp.SKRect Row(int r) => SkiaSharp.SKRect.Union(cells[r * 3].Box.BorderBox, cells[r * 3 + 2].Box.BorderBox);
        var blue = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Blue, Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 6 };
        SkiaSharp.SKBitmap With(Action<SkiaSharp.SKCanvas> draw)
        {
            var copy = render.Copy();
            using var canvas = new SkiaSharp.SKCanvas(copy);
            draw(canvas);
            return copy;
        }
        WptRunner.RunResult Judge(VisualCheck check, SkiaSharp.SKBitmap bitmap) =>
            VisualChecks.Evaluate(check, new RenderSet(bitmap, null, null), root, sentence, "r1-test");
        var ring = new VisualCheck("row-border", Color: "blue", Edge: "all", Target: "first", Mode: "exclusive");
        Passes(Judge(ring, With(c => c.DrawRect(Row(0), blue))), "blue ring round the first row");
        Fails(Judge(ring, render), "no blue at all");
        Fails(Judge(ring, With(c => c.DrawRect(Row(1), blue))), "ring round the middle row");
        Fails(Judge(ring, With(c => { c.DrawRect(Row(0), blue); c.DrawRect(Row(2), blue); })), "blue elsewhere too");
        var r0 = Row(0);
        var notched = With(c =>
        {
            c.DrawRect(r0, blue);
            using var black = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, Style = SkiaSharp.SKPaintStyle.Fill };
            c.DrawRect(new SkiaSharp.SKRect(r0.MidX, r0.Top - 4, r0.MidX + 1, r0.Top + 4), black);
        });
        Fails(Judge(ring, notched), "a black notch through the blue edge");
        var top = ring with { Edge = "top", Target = "middle" };
        var r1 = Row(1);
        Passes(Judge(top, With(c => c.DrawLine(r1.Left, r1.Top, r1.Right, r1.Top, blue))), "blue across the middle row's top");
        Fails(Judge(top with { Edge = "bottom" }, With(c => c.DrawLine(r1.Left, r1.Top, r1.Right, r1.Top, blue))), "top read as bottom");
    }
}
