using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §17.5.2 / §17.4 table width regressions: anonymous children measured with
/// their host cell's box edges, and absolutely positioned tables stretched by their offsets.</summary>
public static class TableSizingTests
{
    private static LayoutNode Layout(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    /// <summary>Registers the vendored Ahem face before any test here resolves a family list
    /// (the resolution is cached per process), so the Ahem metrics do not depend on another
    /// test class having registered it first.</summary>
    static TableSizingTests() => FontRegistry.RegisterFile(Path.Combine(AppContext.BaseDirectory,
        "..", "..", "..", "..", "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));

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
    public static void RtlTable_LaysItsFirstColumnRightMost()
    {
        // §17.5: "the direction of the table's columns is given by the table's 'direction'" —
        // under rtl the first cell of a row is the right-most, its <col> width and background
        // follow it, and the collapsed borders resolve between PHYSICAL neighbours
        // (direction-applies-to-013/014, bidi-table-001, border-conflict-element-029).
        var root = Layout(
            "<!DOCTYPE html><style>table{border-spacing:0;direction:rtl} td{padding:0}</style>" +
            "<table><col style='width:60px'><col style='width:20px'>" +
            "<tr><td id='a'>a</td><td id='b'>b</td></tr></table>");
        var a = Find(root, "TD", "a")!.Box.BorderBox;
        var b = Find(root, "TD", "b")!.Box.BorderBox;
        True(a.Left > b.Left, $"first cell at {a.Left} should sit right of the second at {b.Left}");
        True(MathF.Abs(a.Width - 60f) < 0.5f, $"first cell is {a.Width}px wide, expected its column's 60px");
        True(MathF.Abs(b.Right - a.Left) < 0.5f, $"cells should abut: second ends {b.Right}, first starts {a.Left}");
    }

    [Test]
    public static void AnonymousCell_InheritsLineHeightThroughItsRow()
    {
        // §17.2.1: the anonymous cell around a 'table-row' paragraph's text inherits the
        // 'line-height: 1' the row itself inherited from the 'font' shorthand above it, so its
        // line is 32px like the block paragraph's, not the font's 'normal' box (bidi-009a/b).
        var root = Layout(
            "<!DOCTYPE html><style>div{font:32px/1 serif} p{margin:0}</style>" +
            "<div id='row'><p style='display:table-row'>abc</p></div>" +
            "<div id='block'><p>abc</p></div>");
        var block = Find(root, "DIV", "block")!.Box.ContentBox.Height;
        var row = Find(root, "DIV", "row")!.Box.ContentBox.Height;
        True(MathF.Abs(block - 32f) < 0.01f, $"block paragraph line is {block}px, expected 32");
        True(MathF.Abs(row - 32f) < 0.01f, $"table-row paragraph line is {row}px, expected 32");
    }

    [Test]
    public static void CellWithGeneratedContent_IsAsWideAsItsText()
    {
        // content-037/080: a ::before (and the #text the cell's own text moves into) share the
        // cell's style object — measuring them added the cell's 5px borders again per child.
        float CellWidth(string cell) => Find(Layout(
            "<!DOCTYPE html><style>td{border:5px solid black;padding:0} td:before{content:attr(abbr)}</style>" +
            $"<table><tr>{cell}</tr></table>"), "TD")!.Box.ContentBox.Width;
        var pseudo = CellWidth("<td abbr=\"PASS\"></td>");
        var mixed = CellWidth("<td abbr=\"\">PASS</td>");
        True(Math.Abs(pseudo - mixed) < 0.5f, $"generated and literal text must size the cell alike: {pseudo} vs {mixed}");
        var text = Find(Layout("<!DOCTYPE html><style>td{border:5px solid black;padding:0}</style>" +
            "<table><tr><td>PASS</td></tr></table>"), "TD")!.Box.ContentBox.Width;
        True(Math.Abs(pseudo - text) < 0.5f, $"the cell must be as wide as its text ({text}), got {pseudo}");
    }

    [Test]
    public static void AbsPosTableWithBothOffsets_KeepsItsAutoTableWidth()
    {
        // no_red_3x3_monospace_table-ref: left/right size only the table wrapper; the table box
        // stays content-sized instead of spreading its columns across the containing block.
        var root = Layout("<!DOCTYPE html><style>div{position:relative;width:600px}" +
            "table{position:absolute;left:1px;right:1px;border-spacing:0} td{padding:0}</style>" +
            "<div><table id=\"t\"><tr><td>a</td><td>b</td></tr></table></div>");
        var t = Find(root, "TABLE", "t");
        True(t is not null, "table missing");
        True(t!.Box.ContentBox.Width < 100f, $"the table must stay content-sized, got {t.Box.ContentBox.Width}");
        True(Math.Abs(t.Box.ContentBox.Left - 9f) < 0.5f, $"the table must sit at left:1px (9), got {t.Box.ContentBox.Left}");
    }

    [Test]
    public static void CollapsedRowBorder_GivesTheRowHalfItsWidth()
    {
        // border-bottom-applies-to-004: an empty row whose collapsed bottom border is 4px is 2px
        // tall (half the border lies in the cells), and the table holds the other half.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} #t{display:table;border-collapse:collapse;width:100px}" +
            "#r{display:table-row;border-bottom:4px solid green} .c{display:table-cell}</style>" +
            "<div id=\"t\"><div id=\"r\"><div class=\"c\"></div><div class=\"c\"></div></div></div>");
        var row = Find(root, "DIV", "r");
        var table = Find(root, "DIV", "t");
        True(row is not null && table is not null, "nodes missing");
        True(Math.Abs(row!.Box.BorderBox.Height - 2f) < 0.01f, $"row must be 2px tall, got {row.Box.BorderBox.Height}");
        True(Math.Abs(table!.Box.BorderBox.Height - 4f) < 0.01f, $"table must be 4px tall, got {table.Box.BorderBox.Height}");
    }

    [Test]
    public static void TableBackground_DoesNotCoverTheTopCaption()
    {
        // caption-side-applies-to-009: §17.4 puts the caption in the table wrapper, OUTSIDE the
        // table box — the table's background paints only on the band below the caption, or the
        // caption's text renders on top of it.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table;background:blue} #c{display:table-caption}" +
            ".r{display:table-row} .cell{display:table-cell;width:100px;height:50px;background:blue}</style>" +
            "<div id=\"t\"><div id=\"c\">cap</div><div class=\"r\"><div class=\"cell\"></div></div></div>");
        var bitmap = Drawer.DrawToBitmap(200, 200, root, new Viewport { ViewportHeight = 200 });
        using (bitmap)
        {
            True(bitmap.GetPixel(60, 10) == SkiaSharp.SKColors.White,
                $"the caption band must not take the table's blue, got {bitmap.GetPixel(60, 10)}");
            True(bitmap.GetPixel(60, 40) == SkiaSharp.SKColors.Blue,
                $"the table box below the caption must be blue, got {bitmap.GetPixel(60, 40)}");
        }
    }

    [Test]
    public static void TableHeight_StretchesRows_CellWidthExcludesEdges_BottomAlignMovesContent()
    {
        // background-043-ref: table { height: 206px } with td { width: 200px; border: 3px;
        // vertical-align: bottom } — a 206x206 cell whose 15px content sits at its bottom.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0;height:206px}" +
            " td{border:3px solid black;padding:0;vertical-align:bottom;width:200px} span{display:inline-block;height:15px;width:10px}</style>" +
            "<table><tr><td id=\"c\"><span id=\"s\"></span></td></tr></table>");
        var cell = Find(root, "TD", "c");
        var span = Find(root, "SPAN", "s");
        True(cell is not null && span is not null, "nodes missing");
        True(Math.Abs(cell!.Box.BorderBox.Width - 206f) < 0.01f, $"cell must be 206px wide, got {cell.Box.BorderBox.Width}");
        True(Math.Abs(cell.Box.BorderBox.Height - 206f) < 0.01f, $"cell must fill the 206px table, got {cell.Box.BorderBox.Height}");
        True(span!.Box.BorderBox.Bottom > 190f, $"bottom-aligned content must sit at the cell bottom, got {span.Box.BorderBox.Bottom}");
    }

    [Test]
    public static void FixedLayout_SplitsLeftoverEquallyAndColumnsPaintBackgrounds()
    {
        // fixed-table-layout-003a01/017: the first-row cell's width fixes its column, the other
        // columns share the rest equally whatever their padding, and a col background paints.
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>body{margin:0} table{table-layout:fixed;width:400px;border-spacing:0}" +
            " td{padding:0 60px;height:20px} #t{width:80px} col.o{background:orange}</style>" +
            "<table><col class=\"o\"/><col/><col/><tr><td></td><td id=\"t\"></td><td></td></tr></table>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var t = Find(page.Root, "TD", "t");
        True(t is not null, "cell missing");
        True(Math.Abs(t!.Box.BorderBox.Left - 100f) < 0.01f && Math.Abs(t.Box.BorderBox.Width - 200f) < 0.01f,
            $"tested cell must span 100..300, got {t.Box.BorderBox}");
        using var bitmap = Drawer.DrawToBitmap(400, 100, page.Root, new Viewport { ViewportHeight = 100 });
        True(bitmap.GetPixel(50, 10) == new SkiaSharp.SKColor(255, 165, 0), $"the first column must paint orange, got {bitmap.GetPixel(50, 10)}");
    }

    [Test]
    public static void EmptyCellsInherit_OnTheCell_ResolvesTheKeyword()
    {
        // empty-cells-003: tr { empty-cells: hide } with .empty { empty-cells: inherit } — the
        // raw keyword sat in the override channel and read back as not-hide, so the cell painted.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table;background:green;border-spacing:0}" +
            ".r{display:table-row;empty-cells:hide}" +
            ".e{display:table-cell;background:red;empty-cells:inherit;width:40px;height:20px}" +
            ".ok{display:table-cell;width:40px;height:20px}</style>" +
            "<div id=\"t\"><div class=\"r\"><div class=\"e\"></div><div class=\"ok\"></div></div></div>");
        var bitmap = Drawer.DrawToBitmap(200, 100, root, new Viewport { ViewportHeight = 100 });
        using (bitmap)
            True(bitmap.GetPixel(10, 10) == SkiaSharp.SKColors.Green,
                $"the inherited hide must suppress the empty cell, got {bitmap.GetPixel(10, 10)}");
    }

    [Test]
    public static void EmptyCellsHide_KeepsNbspAndPreWhitespaceCells()
    {
        // empty-cells-005: an NBSP run is content (CSS white space is only space/tab/LF/CR/FF);
        // empty-cells-006: under pre, even a white-space-only run renders — both cells paint.
        var nbsp = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table;background:green;border-spacing:0}" +
            ".c{display:table-cell;empty-cells:hide;background:red;width:40px;height:20px}</style>" +
            "<div id=\"t\"><div class=\"r\"><div class=\"c\">&nbsp;&nbsp;</div></div></div>");
        using (var bitmap = Drawer.DrawToBitmap(200, 100, nbsp, new Viewport { ViewportHeight = 100 }))
            True(bitmap.GetPixel(10, 10) == SkiaSharp.SKColors.Red,
                $"an NBSP-only cell is not empty, got {bitmap.GetPixel(10, 10)}");
        var pre = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table;background:green;border-spacing:0}" +
            ".c{display:table-cell;empty-cells:hide;background:red;width:40px;height:20px;white-space:pre}</style>" +
            "<div id=\"t\"><div class=\"r\"><div class=\"c\">  </div></div></div>");
        using (var bitmap = Drawer.DrawToBitmap(200, 100, pre, new Viewport { ViewportHeight = 100 }))
            True(bitmap.GetPixel(10, 10) == SkiaSharp.SKColors.Red,
                $"a pre white-space-only cell is not empty, got {bitmap.GetPixel(10, 10)}");
    }

    [Test]
    public static void EmptyCellsHide_DoesNotApplyInTheCollapsingModel()
    {
        // empty-cells-in-collapsed-border-model-001: §17.6.1.1 scopes empty-cells to the
        // separated-borders model; a collapsed table's empty cell still paints.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table;background:green;border-collapse:collapse;empty-cells:hide}" +
            ".c{display:table-cell;background:red;width:40px;height:20px}</style>" +
            "<div id=\"t\"><div class=\"r\"><div class=\"c\"></div></div></div>");
        var bitmap = Drawer.DrawToBitmap(200, 100, root, new Viewport { ViewportHeight = 100 });
        using (bitmap)
            True(bitmap.GetPixel(10, 10) == SkiaSharp.SKColors.Red,
                $"a collapsed table ignores empty-cells: hide, got {bitmap.GetPixel(10, 10)}");
    }

    [Test]
    public static void ReplacedSize_UsesSpecifiedZeroNotTheIntrinsicFallback()
    {
        // empty-cells-007/008: img { height: 0; width: 0 } inside a hidden-empty check — the
        // specified 0 read back as 'auto' and the 1x1 intrinsic fell in.
        var root = Layout("<!DOCTYPE html><img src=\"missing.png\" width=\"1\" height=\"1\" " +
                          "style=\"width:0;height:0\">");
        var img = Find(root, "IMG");
        True(img is not null, "img missing");
        True(img!.Box.ContentBox.Width == 0f && img.Box.ContentBox.Height == 0f,
            $"a specified 0x0 must be used as-is, got {img.Box.ContentBox.Width}x{img.Box.ContentBox.Height}");
    }

    [Test]
    public static void FloatedSpan_WithNoDisplayDeclaration_PaintsAsBlock()
    {
        // floats-027: two empty floated spans (no display rule anywhere → computed display "")
        // must blockify and paint their backgrounds; the raw "" short-circuited the blockify and
        // the painter's inline path (no fragments for a float) painted nothing.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#c{border:5px solid black;width:100px;height:100px}" +
            "#b{background:blue;float:right;width:40px;height:40px}" +
            "#o{background:orange;float:left;width:40px;height:40px}</style>" +
            "<div id=\"c\"><span id=\"b\"></span><span id=\"o\"></span></div>");
        var bitmap = Drawer.DrawToBitmap(200, 200, root, new Viewport { ViewportHeight = 200 });
        using (bitmap)
        {
            True(bitmap.GetPixel(100, 30) == SkiaSharp.SKColors.Blue,
                $"the right-floated span must paint blue, got {bitmap.GetPixel(100, 30)}");
            True(bitmap.GetPixel(30, 30) == SkiaSharp.SKColors.Orange,
                $"the left-floated span must paint orange, got {bitmap.GetPixel(30, 30)}");
        }
    }

    [Test]
    public static void OverflowOnTable_ClipsTheTableBoxNotTheWrapper()
    {
        // §11.1.1 erratum s.11.1.1b (s-11-1-1b-001/003): 'overflow: hidden' on a table clips to
        // the table box, so a cell's content overflowing upward into the top caption's margin
        // band is hidden; 'auto'/'scroll' on a table box mean 'visible'.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0;margin-top:40px}" +
            " #h{overflow:hidden} #a{overflow:auto} caption{margin-bottom:10px} td{padding:0}" +
            " div{width:20px;height:25px;border-top:10px solid red;margin-top:-15px;background:black}</style>" +
            "<table id=\"h\"><caption></caption><tr><td><div></div></td></tr></table>" +
            "<table id=\"a\"><tr><td><div></div></td></tr></table>");
        var hidden = Find(root, "TABLE", "h")!;
        var auto = Find(root, "TABLE", "a")!;
        True(auto.GetOverflow() == OverflowType.Visible, $"'auto' on a table box must be 'visible', got {auto.GetOverflow()}");
        True(hidden.GetOverflow() == OverflowType.Hidden, "'hidden' on a table must stay 'hidden'");
        using var bitmap = Drawer.DrawToBitmap(100, 200, root, new Viewport { ViewportHeight = 200 });
        // Table #h: wrapper at 40, table box at 50 (caption margin), the div's red border at 35..45.
        var top = hidden.Box.BorderBox.Top;
        True(bitmap.GetPixel(10, (int)top + 7) == SkiaSharp.SKColors.White,
            $"the caption band must not show the cell's overflow, got {bitmap.GetPixel(10, (int)top + 7)}");
        True(bitmap.GetPixel(10, (int)top + 12) == SkiaSharp.SKColors.Black,
            $"the table box must show the cell's content, got {bitmap.GetPixel(10, (int)top + 12)}");
        // Table #a ('auto' = 'visible'): the red border above the table box paints.
        var aTop = auto.Box.BorderBox.Top;
        True(bitmap.GetPixel(10, (int)aTop - 10) == SkiaSharp.SKColors.Red,
            $"an 'auto' table must not clip its overflow, got {bitmap.GetPixel(10, (int)aTop - 10)}");
    }

    [Test]
    public static void TableCellAndRow_IgnoreMargins()
    {
        // §17.5: "Internal table elements do not have margins." A cell's declared margins must
        // not inset or shift it — s-11-1-1b-005's BODY cell was 4px wide (8px UA margins in a
        // 20px cell) and s-11-1-1b-006's -15px cell margin lifted the black square.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} #t{display:table;border-spacing:0}" +
            " #r{display:table-row;margin-top:11px}" +
            " #c{display:table-cell;width:20px;height:20px;margin:7px 9px -15px 3px}</style>" +
            "<div id=\"t\"><div id=\"r\"><div id=\"c\"></div></div></div>");
        var table = Find(root, "DIV", "t")!;
        var row = Find(root, "DIV", "r")!;
        var cell = Find(root, "DIV", "c")!;
        True(Math.Abs(cell.Box.BorderBox.Left - table.Box.ContentBox.Left) < 0.01f,
            $"a cell's left margin must be ignored, cell {cell.Box.BorderBox.Left} vs table {table.Box.ContentBox.Left}");
        True(Math.Abs(cell.Box.BorderBox.Top - row.Box.BorderBox.Top) < 0.01f,
            $"a cell's top margin must be ignored, cell {cell.Box.BorderBox.Top} vs row {row.Box.BorderBox.Top}");
        True(Math.Abs(cell.Box.BorderBox.Width - 20f) < 0.01f,
            $"horizontal margins must not shrink the cell, got {cell.Box.BorderBox.Width}");
        True(Math.Abs(table.Box.BorderBox.Height - 20f) < 0.01f,
            $"vertical margins must not move the rows, table height {table.Box.BorderBox.Height}");
        True(Math.Abs(row.Box.BorderBox.Top - table.Box.ContentBox.Top) < 0.01f,
            $"a row's top margin must be ignored, row {row.Box.BorderBox.Top} vs table {table.Box.ContentBox.Top}");
    }

    [Test]
    public static void TableOverflowOnRootOrBody_PropagatesToTheViewport()
    {
        // §11.1.1: the root element's 'overflow' applies to the viewport (and the first BODY
        // child's when the root is 'visible'); "the element from which the value is propagated
        // must then have a used value for 'overflow' of 'visible'". s-11-1-1b-005/006 make the
        // propagating element itself a table, whose box must not clip on top of the viewport.
        var htmlTable = Layout("<!DOCTYPE html><style>html{display:table;overflow:hidden;margin:0}" +
            " body{display:table-cell;margin:0}</style><p>x</p>");
        var html = Find(htmlTable, "HTML")!;
        True(html.GetOverflow() == OverflowType.Visible,
            $"HTML's used overflow must be 'visible', got {html.GetOverflow()}");
        True(BoxEngine.ViewportOverflow(htmlTable) == OverflowType.Hidden,
            "the viewport must still apply HTML's 'hidden'");

        var bodyTable = Layout("<!DOCTYPE html><style>html{margin:0}" +
            " body{display:table;overflow:scroll;margin:0} div{display:table-cell}</style><div>x</div>");
        var body = Find(bodyTable, "BODY")!;
        True(body.GetOverflow() == OverflowType.Visible,
            $"BODY's used overflow must be 'visible', got {body.GetOverflow()}");
        True(BoxEngine.ViewportOverflow(bodyTable) == OverflowType.Scroll,
            "the viewport must still apply BODY's 'scroll'");
    }

    [Test]
    public static void CaptionSide_IsInheritedFromTheTable()
    {
        // §17.4: 'caption-side' is inherited, so the caption takes the table's value
        // (caption-side-applies-to-006/007: 'caption-side: bottom' on display:table /
        // inline-table left our caption on top because only its own style was read).
        string CaptionTop(string tableRule, string captionRule)
        {
            var root = Layout("<!DOCTYPE html><style>body{margin:0} #t{" + tableRule + "}" +
                " #c{display:table-caption" + captionRule + "} #r{display:table-row}" +
                " #x{display:table-cell;width:20px;height:20px}</style>" +
                "<div id=\"t\"><div id=\"c\">cap</div><div id=\"r\"><div id=\"x\"></div></div></div>");
            return Find(root, "DIV", "c")!.Box.BorderBox.Top.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        float Top(string rule, string cap) => float.Parse(CaptionTop(rule, cap), System.Globalization.CultureInfo.InvariantCulture);
        var bottom = Top("display:table;caption-side:bottom", "");
        var bottomInline = Top("display:inline-table;caption-side:bottom", "");
        var top = Top("display:table", "");
        var ownTop = Top("display:table;caption-side:bottom", ";caption-side:top");
        True(bottom > 0f && Math.Abs(bottom - bottomInline) < 0.01f,
            $"table and inline-table must both put the inherited 'bottom' caption below, got {bottom} and {bottomInline}");
        // Both captions sit below their 20px cell: the position includes the caption's height.
        True(Math.Abs(bottom - 20f) < 0.01f, $"the inherited 'bottom' caption must start below the 20px cell, top {bottom}");
        True(Math.Abs(bottom - top - 20f) < 0.01f, $"the caption's side must change its position by the cell height, {top} -> {bottom}");
        True(Math.Abs(ownTop - top) < 0.01f, $"the caption's own 'top' must win over the table's 'bottom', got {ownTop} vs {top}");
    }

    [Test]
    public static void InlineTablePercentWidth_ResolvesAgainstTheContainingBlock()
    {
        // §10.2 / §17.4: 'width: 100%' on a CSS inline-table is the content width of the
        // containing block, so a 3px border makes it 406 wide in 400 — like its display:table
        // twin (text-align-applies-to-006 vs -007; Chromium agrees). The HTML TABLE element is
        // border-box and stays 400.
        float Width(string element)
        {
            var root = Layout("<!DOCTYPE html><style>body{margin:0} #w{width:400px}" +
                " #t{width:100%;border:3px solid} .r{display:table-row} .c{display:table-cell}</style>" +
                "<div id=\"w\">" + element + "</div>");
            return (Find(root, "DIV", "t") ?? Find(root, "TABLE", "t"))!.Box.BorderBox.Width;
        }
        var block = Width("<div id=\"t\" style=\"display:table\"><div class=\"r\"><div class=\"c\">x</div></div></div>");
        var inline = Width("<div id=\"t\" style=\"display:inline-table\"><div class=\"r\"><div class=\"c\">x</div></div></div>");
        var html = Width("<table id=\"t\" style=\"display:inline-table\"><tr><td>x</td></tr></table>");
        True(Math.Abs(block - 406f) < 0.5f, $"display:table must be 100% + borders = 406, got {block}");
        True(Math.Abs(inline - 406f) < 0.5f, $"display:inline-table must be 100% + borders = 406, got {inline}");
        True(Math.Abs(html - 400f) < 0.5f, $"an HTML TABLE keeps its border-box width 400, got {html}");
    }

    [Test]
    public static void FixedLayoutCell_ClampsToItsColumnArea()
    {
        // §17.5.2.1: a cell's border box is its column area. A fixed-layout table whose
        // percentage+padding cell consumes the whole table width hands the auto columns 0, and
        // such a column's cell paints nothing even though it keeps 25px/50px of padding
        // (fixed-table-layout-025/028/030/031: no red beside the filled green square).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0;table-layout:fixed;width:100px}" +
            "td{padding:50px 25px} #g{background:green;width:50%} .r{background:red}</style>" +
            "<table><tr><td class=\"r\"></td><td id=\"g\"></td><td class=\"r\"></td></tr></table>");
        var green = Find(root, "TD", "g");
        True(green is not null, "the green cell is missing");
        True(Math.Abs(green!.Box.BorderBox.Left - 0f) < 0.5f && Math.Abs(green.Box.BorderBox.Width - 100f) < 0.5f,
            $"the percentage+padding cell must own the whole 100px column, got {green.Box.BorderBox}");
        var reds = new System.Collections.Generic.List<LayoutNode>();
        void Collect(LayoutNode n)
        {
            if (n.TagName == "TD" && n.Id != "g") reds.Add(n);
            foreach (var c in n.Children) Collect(c);
        }
        Collect(root);
        True(reds.Count == 2, $"two red cells expected, got {reds.Count}");
        foreach (var red in reds)
            True(red.Box.BorderBox.Width < 0.5f,
                $"a zero-width column's cell paints no padding ({red.Box.BorderBox.Width}px)");
        True(Math.Abs(reds[0].Box.BorderBox.Left - 0f) < 0.5f && Math.Abs(reds[1].Box.BorderBox.Left - 100f) < 0.5f,
            $"the starved cells sit on their column edges, got {reds[0].Box.BorderBox.Left} / {reds[1].Box.BorderBox.Left}");
    }

    [Test]
    public static void CollapsedRowBorder_StaysOnTheRowsOuterEdges()
    {
        // §17.6.2.1: a row's left/right borders run along the row's OUTER edges, so they join
        // the first/last cell's edge — never the interior verticals between the row's own
        // cells (border-collapse-dynamic-row-001: the yellow 11px row frame frames the row;
        // the interior verticals stay the cells' green 10px).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-collapse:collapse;border-spacing:0}" +
            "td{border:10px solid green;padding:0} #target{border:solid yellow 11px}</style>" +
            "<table><tr><td>c11</td><td>c12</td></tr>" +
            "<tr id=\"target\"><td>c21</td><td>c22</td></tr></table>");
        var row = Find(root, "TR", "target")!;
        var cells = row.Children.Where(c => c.TagName == "TD").ToList();
        True(cells.Count == 2, "two cells expected");
        var first = cells[0].CollapsedEdgeBorders!;
        var last = cells[1].CollapsedEdgeBorders!;
        True(Math.Abs(first["left"].Width - 11f) < 0.5f && first["left"].Color == SKColors.Yellow,
            $"the row's wider border wins the row's left edge, got {first["left"]}");
        True(Math.Abs(first["right"].Width - 10f) < 0.5f && first["right"].Color == SKColors.Green,
            $"an interior vertical stays the cells' own border, got {first["right"]}");
        True(Math.Abs(last["right"].Width - 11f) < 0.5f && last["right"].Color == SKColors.Yellow,
            $"the row's wider border wins the row's right edge, got {last["right"]}");
        True(Math.Abs(last["left"].Width - 10f) < 0.5f && last["left"].Color == SKColors.Green,
            $"the other interior vertical stays the cells' own border, got {last["left"]}");
    }

    [Test]
    public static void InlineBorderWidthMutation_ReachesTheCollapsedGeometry()
    {
        // §6.4.3 / §17.6.2: element.style.borderWidth = "20px" is an author declaration, so the
        // collapsed-border resolution and the cell geometry it drives must read it — the middle
        // row's winning edges are 20px wide and each adjoining cell holds half of one
        // (border-collapse-dynamic-row-002's bulging frame). Cascade- and hint-stamped
        // overrides stay excluded from the border-width read (Acid2's shared-style boxes).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-collapse:collapse;border-spacing:0}" +
            "td{border:10px solid green;padding:0} #target{border:solid green 2px}</style>" +
            "<table><tr><td>c11</td><td>c12</td></tr>" +
            "<tr id=\"target\"><td>c21</td><td>c22</td></tr></table>");
        var row = Find(root, "TR", "target")!;
        // Simulate el.style.borderWidth = "20px" exactly as JsStyle.Set does: the shorthand
        // expands into the longhands and the cascade marking clears (an inline author
        // declaration is not retracted by a re-resolution, §6.4.3).
        foreach (var side in new[] { "top", "right", "bottom", "left" })
        {
            row.StyleOverrides[$"border-{side}-width"] = "20px";
            row.CascadeAppliedProps.Remove($"border-{side}-width");
        }
        BoxEngine.Layout(root, 800, 600);
        var own = row.GetOwnBorderWidth();
        True(Math.Abs(own.Left - 20f) < 0.5f,
            $"the mutated row's own left width reads 20, got {own.Left} (top {own.Top} right {own.Right} bottom {own.Bottom})");
        var cells = row.Children.Where(c => c.TagName == "TD").ToList();
        True(cells.Count == 2, "two cells expected");
        var resolved = cells[0].CollapsedEdgeBorders!;
        True(Math.Abs(resolved["left"].Width - 20f) < 0.5f,
            $"the resolution gives the row's 20px the west edge, got {resolved["left"].Width}");
        True(Math.Abs(resolved["right"].Width - 10f) < 0.5f,
            $"the interior vertical stays the cells' own border, got {resolved["right"].Width}");
        // Each cell holds half of each winning edge: 10 beside the row's 20px frame, 5 beside
        // the interior verticals' 10px. The table's own west half stays row 0's (the cells'
        // 10px winner there); the middle row's extra half lives in ITS cells, which is what
        // pushes the 20px band half out of the table frame (the reference's bulge).
        True(Math.Abs(cells[0].Box.Border.Left - 10f) < 0.5f && Math.Abs(cells[0].Box.Border.Top - 10f) < 0.5f,
            $"the west cell holds half of the 20px edges, got L{cells[0].Box.Border.Left} T{cells[0].Box.Border.Top}");
        True(Math.Abs(cells[1].Box.Border.Right - 10f) < 0.5f && Math.Abs(cells[1].Box.Border.Left - 5f) < 0.5f,
            $"the east cell holds half of its east 20px and west 10px edges, got L{cells[1].Box.Border.Left} R{cells[1].Box.Border.Right}");
    }

    [Test]
    public static void CaptionBox_SpansTheTablesBorderBox()
    {
        // §17.4: the caption box and the table box are siblings in the wrapper — the caption
        // sits at the table's border box top and spans its border box width, clearing the
        // table's own collapsed frame half-borders (border-collapse-offset-002's caption sat
        // 2px low and 4px narrow inside the 4px frame borders).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} caption{border:4px solid green}" +
            "table{border-collapse:collapse;border-spacing:0} td{border:4px solid orange;padding:0}</style>" +
            "<table><caption>caption</caption><tr><td>cell</td></tr></table>");
        var caption = Find(root, "CAPTION")!;
        var table = Find(root, "TABLE")!;
        var cb = caption.Box.BorderBox;
        var tb = table.Box.BorderBox;
        True(Math.Abs(cb.Left - tb.Left) < 0.5f && Math.Abs(cb.Right - tb.Right) < 0.5f,
            $"the caption spans the table's border box width, got {cb.Left}..{cb.Right} vs {tb.Left}..{tb.Right}");
        True(Math.Abs(cb.Top - tb.Top) < 0.5f,
            $"the caption sits at the table's border box top, got {cb.Top} vs {tb.Top}");
        True(cb.Bottom <= Find(root, "TD")!.Box.BorderBox.Top + 0.5f,
            "the caption lies above the first row");

        // The separated model clears the table's padding too: the callers hand LayoutTable the
        // table's content origin, so the caption must move back over border AND padding
        // (caption-vs-table-box-001's caption sat 16px low and offset inside the 1em padding).
        var padded = Layout("<!DOCTYPE html><style>body{margin:0} #t{display:table;border:1px solid black;padding:16px}" +
            "#c{display:table-caption;border:1px solid black} .r{display:table-row} .cell{display:table-cell}</style>" +
            "<div id=\"t\"><div id=\"c\">Filler Text</div><div class=\"r\"><div class=\"cell\">Filler Text</div></div></div>");
        var cap = Find(padded, "DIV", "c")!;
        var tbl = Find(padded, "DIV", "t")!;
        var capB = cap.Box.BorderBox;
        var tblB = tbl.Box.BorderBox;
        True(Math.Abs(capB.Left - tblB.Left) < 0.5f && Math.Abs(capB.Right - tblB.Right) < 0.5f,
            $"the caption spans the padded table's border box width, got {capB.Left}..{capB.Right} vs {tblB.Left}..{tblB.Right}");
        True(Math.Abs(capB.Top - tblB.Top) < 0.5f,
            $"the caption sits at the padded table's border box top, got {capB.Top} vs {tblB.Top}");
    }

    [Test]
    public static void CollapsedRowGroupTie_TopmostGroupWins()
    {
        // §17.6.2.1: two row groups of equal width and style tie at their shared edge — the
        // group furthest to the top wins, so the second group's red border-top loses to the
        // first group's black border-bottom (border-conflict-element-021: no red visible).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-collapse:collapse;border-spacing:0}" +
            "tbody{border:5px solid black} .collapsing{border-top:5px solid red} td{padding:0}</style>" +
            "<table><tbody><tr><td>a</td></tr></tbody>" +
            "<tbody class=\"collapsing\"><tr><td>b</td></tr></tbody></table>");
        var bodies = new System.Collections.Generic.List<LayoutNode>();
        void Collect(LayoutNode n)
        {
            if (n.TagName == "TBODY") bodies.Add(n);
            foreach (var c in n.Children) Collect(c);
        }
        Collect(root);
        True(bodies.Count == 2, $"two tbodies expected, got {bodies.Count}");
        var secondRow = bodies[1].Children.First(c => c.TagName == "TR").Children.First(c => c.TagName == "TD");
        var resolved = secondRow.CollapsedEdgeBorders!;
        True(resolved["top"].Color == SKColors.Black && Math.Abs(resolved["top"].Width - 5f) < 0.5f,
            $"the topmost group's black border wins the shared edge, got {resolved["top"].Width}px {resolved["top"].Color}");
        True(resolved["top"].Color != SKColors.Red, "no red on the shared edge");
    }

    [Test]
    public static void CollapsedRowSpanningCell_ClipsTheCollapsedSlice()
    {
        // §17.5.1: a cell spanning a 'visibility: collapse' row paints only the visible rows'
        // slices — the intersecting slice is clipped (row-visibility-003: the red 'F' in the
        // second line painted the collapsed row's slice in full; no red may survive).
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "td{padding:0;font:80px Ahem;color:green;vertical-align:top}" +
            "tr:first-child td{height:100px}" +
            "#cr{visibility:collapse} .int{color:red}</style>" +
            "<table><tr><td></td><td rowspan=\"2\">P<span class=\"int\">F</span></td></tr>" +
            "<tr id=\"cr\"><td></td></tr></table>");
        LayoutNode? spanner = null;
        void Find2(LayoutNode n)
        {
            if (n.TagName == "TD" && n.CollapsedRowClip is not null) spanner = n;
            foreach (var c in n.Children) Find2(c);
        }
        Find2(root);
        True(spanner is not null, "the spanning cell is missing");
        True(spanner!.CollapsedRowClip is { Count: > 0 }, "the spanning cell carries a row clip");
        foreach (var (start, end) in spanner.CollapsedRowClip!)
            True(end <= spanner.Box.BorderBox.Height + 0.5f, $"the clip interval lies inside the cell, got {start}..{end}");
        True(Math.Abs(spanner.CollapsedRowClip[0].End - 100f) < 1f,
            $"the visible slice is the first row's 100px, got 0..{spanner.CollapsedRowClip[0].End}");
    }

    [Test]
    public static void OnlyTheFirstHeaderAndFooterGroup_MoveToTheEdges()
    {
        // §17.2: only the first 'table-header-group' renders as a header and only the first
        // 'table-footer-group' as a footer; later ones are row groups in source order
        // (table-header-group-005 / table-footer-group-005: rows read 1..6 top to bottom).
        static string Group(string display, string label) =>
            $"<div style='display:{display}'><div style='display:table-row'>" +
            $"<div id='c{label}' style='display:table-cell'>{label}</div></div></div>";
        var root = Layout("<!DOCTYPE html><div style='display:table'>" +
            Group("table-row-group", "2") + Group("table-header-group", "1") +
            Group("table-footer-group", "7") + Group("table-header-group", "3") +
            Group("table-row-group", "4") + Group("table-footer-group", "5") +
            Group("table-row-group", "6") + "</div>");
        var tops = new[] { "1", "2", "3", "4", "5", "6", "7" }
            .Select(l => Find(root, "DIV", "c" + l)!.Box.BorderBox.Top).ToArray();
        for (var i = 1; i < tops.Length; i++)
            True(tops[i] > tops[i - 1] + 0.5f,
                $"row {i + 1} (top {tops[i]}) should sit below row {i} (top {tops[i - 1]}): {string.Join(", ", tops)}");
    }

    [Test]
    public static void TableWidth_NeverBelowItsCaptionOrColumns()
    {
        // §17.5.2.2: the used width is the greater of 'width' and what the columns need; the
        // widest caption's minimum floors it too (CSS Tables 3 CAPMIN;
        // anonymous-table-box-width-001's 100px caption over an empty cell).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0} td{padding:0}" +
            "caption{width:100px} #it{display:inline-table;width:30px;border-spacing:10px}" +
            "#it span{display:table-cell;width:40px}</style>" +
            "<table id='t'><caption></caption><tr><td></td></tr></table>" +
            "<div><span id='it'><span></span><span></span></span></div>");
        var t = Find(root, "TABLE", "t")!.Box.ContentBox;
        True(Math.Abs(t.Width - 100f) < 0.5f, $"the auto table widens to its 100px caption, got {t.Width}");
        var it = Find(root, "SPAN", "it")!.Box.ContentBox;
        True(Math.Abs(it.Width - 110f) < 0.5f,
            $"the 30px inline-table holds 2x40px columns and 3x10px spacing = 110px, got {it.Width}");
    }

    [Test]
    public static void FixedTableWidth_GrowsToItsColumnsPlusSpacing()
    {
        // §17.5.2.1: "the table width is the greater of the value of the table's 'width'
        // property and the sum of the column widths (plus cell spacing or borders)"
        // (separated-border-model-004c: 70px set, 20+20 columns + 3x20 spacing = 100px).
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#t{display:table;table-layout:fixed;width:70px;border-spacing:20px}" +
            "#t>div{display:table-row} #t>div>div{display:table-cell;width:20px}</style>" +
            "<div id='t'><div><div></div><div></div></div></div>");
        var t = Find(root, "DIV", "t")!.Box.ContentBox;
        True(Math.Abs(t.Width - 100f) < 0.5f, $"the fixed table grows to 100px, got {t.Width}");
    }

    [Test]
    public static void CollapsedCellTie_UnderRtl_TheRightCellWins()
    {
        // §17.6.2.1 rule 4: equal width, style and element type → the cell further to the
        // right wins under 'direction: rtl' (border-conflict-element-002: the red right borders
        // lose to their right-hand neighbours' black left borders).
        var root = Layout("<!DOCTYPE html><style>table{border-collapse:collapse;direction:rtl}" +
            "td{border:5px solid black;padding:0;width:20px;height:20px} .r{border-right-color:red}</style>" +
            "<table><tr><td id='first'></td><td id='second' class='r'></td></tr></table>");
        // Under rtl the first cell is the right-most: the second cell's right edge is shared
        // with the first cell's left edge.
        var second = Find(root, "TD", "second")!.CollapsedEdgeBorders!;
        var first = Find(root, "TD", "first")!.CollapsedEdgeBorders!;
        True(second["right"].Color == SKColors.Black, $"the shared edge is the right cell's black, got {second["right"].Color}");
        True(first["left"].Color == SKColors.Black, $"both sides agree on black, got {first["left"].Color}");
    }

    [Test]
    public static void CollapsedRow_GivesUpItsHeightAndSpacing()
    {
        // §17.5.5: a 'visibility: collapse' row is removed and its space made available
        // (row-visibility-001: the green row moves up into the red row's place). Chromium:
        // rows 50 / collapsed / 50 with 10px spacing sit at 10, 60 (0 tall), 70; a cell
        // spanning the collapsed row ends where the visible row does.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:10px}" +
            "td{padding:0;height:50px;width:50px} #c{visibility:collapse}</style>" +
            "<table id='t'><tr><td id='a'></td><td id='s' rowspan='2'></td></tr>" +
            "<tr id='c'><td></td></tr><tr><td id='b'></td></tr></table>");
        var a = Find(root, "TD", "a")!.Box.BorderBox;
        var b = Find(root, "TD", "b")!.Box.BorderBox;
        var s = Find(root, "TD", "s")!.Box.BorderBox;
        var c = Find(root, "TR", "c")!.Box.BorderBox;
        True(Math.Abs(a.Top - 10f) < 0.5f && Math.Abs(b.Top - 70f) < 0.5f,
            $"the visible rows sit at 10 and 70, got {a.Top} and {b.Top}");
        True(c.Height < 0.5f, $"the collapsed row is 0 tall, got {c.Height}");
        True(Math.Abs(s.Bottom - 60f) < 0.5f, $"the spanning cell ends with the first row at 60, got {s.Bottom}");
        var t = Find(root, "TABLE", "t")!.Box.BorderBox;
        True(Math.Abs(t.Height - 130f) < 0.5f, $"the table is 130px tall, got {t.Height}");
    }

    [Test]
    public static void AnonymousCell_InheritsTheTablesScriptedStyle()
    {
        // §17.2.1: anonymous boxes inherit from their enclosing non-anonymous box — including a
        // value a script set on it (table-anonymous-text-indent: `style.textIndent = '20px'`).
        var page = Parser.ParseChildPage("<!DOCTYPE html><div id='t' style='display:table'>" +
            "<div style='display:table-cell'>a</div>bare text</div>", isSrcdoc: true, "http://test/", 800, 600);
        var table = Find(page.Root, "DIV", "t")!;
        table.StyleOverrides["text-indent"] = "20px";
        BoxEngine.Layout(page.Root, 800, 600);
        var anon = Find(table, "#anon-cell");
        True(anon is not null, "the bare text sits in an anonymous cell");
        True(Math.Abs(anon!.GetTextIndent(100f, 16f) - 20f) < 0.01f,
            $"the anonymous cell inherits text-indent 20px, got {anon.GetTextIndent(100f, 16f)}");
    }

    [Test]
    public static void MisparentedCaption_JoinsTheAnonymousTable()
    {
        // §17.2.1 3.2: a 'table-caption' beside a misparented 'table-cell' is wrapped in the
        // same anonymous table and placed as its caption (caption-position-001: ABOVE over the
        // cat), not laid out as a block after the cell.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} .c{display:table-cell;margin:0}" +
            ".t{display:table-caption;caption-side:top;margin:0}</style>" +
            "<div id='d'><p class='c' id='cell'>cell</p> <p class='t' id='cap'>caption</p></div>");
        var cell = Find(root, "P", "cell")!;
        var cap = Find(root, "P", "cap")!;
        True(cap.Parent?.TagName == "#anon-table", $"the caption's parent is {cap.Parent?.TagName}, not the anonymous table");
        True(cap.Box.BorderBox.Bottom <= cell.Box.BorderBox.Top + 0.5f,
            $"the top caption ({cap.Box.BorderBox.Top}..{cap.Box.BorderBox.Bottom}) sits above the cell ({cell.Box.BorderBox.Top})");
    }

    [Test]
    public static void AnonymousTableBoxes_DoNotPaintTheParentsBorder()
    {
        // §17.2.1: anonymous table boxes take the initial value of the non-inherited properties —
        // their stamped 'border-*-width: 0' must win over the bordered parent's shared style
        // object (caption-position-001's anonymous row framed the cell in the div's border).
        var root = Layout("<!DOCTYPE html><style>div{border:5px solid black}" +
            "p{display:table-cell;margin:0}</style><div><p>x</p></div>");
        var row = Find(root, "#anon-row");
        True(row is not null, "the misparented cell gets an anonymous row");
        var b = row!.GetBorderWidth();
        True(b.Top == 0f && b.Right == 0f && b.Bottom == 0f && b.Left == 0f,
            $"the anonymous row has no border, got {b.Top}/{b.Right}/{b.Bottom}/{b.Left}");
    }

    [Test]
    public static void CollapsedTablePadding_IsIgnoredByShrinkToFit()
    {
        // §17.6.2: a collapsing-model table has no padding, so a float wrapping it is as wide as
        // the table's 100px width (collapsing-border-model-013/014 measured 300px / 200px).
        var root = Layout("<!DOCTYPE html><style>div{float:left} table{border-collapse:collapse;" +
            "width:100px;height:100px;padding:100px}</style>" +
            "<div id='a'><table style='box-sizing:content-box'></table></div>" +
            "<div id='b'><table style='box-sizing:border-box'></table></div>");
        var a = Find(root, "DIV", "a")!.Box.ContentBox;
        var b = Find(root, "DIV", "b")!.Box.ContentBox;
        True(Math.Abs(a.Width - 100f) < 0.5f, $"content-box: the float is 100px wide, got {a.Width}");
        True(Math.Abs(b.Width - 100f) < 0.5f, $"border-box: the float is 100px wide, got {b.Width}");
    }

    [Test]
    public static void BaselineShiftedCell_DoesNotGrowTheLastRow()
    {
        // §17.5.3: baseline alignment moves a cell's content down; the row grows only when the
        // SHIFTED content no longer fits. Measuring the stretched content box grew the last row
        // by every shift (collapsing-border-model-010b: 105px for a 100px table).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0}" +
            "td{padding:0;font:20px/1 Ahem;vertical-align:baseline} #p{padding-top:10px}</style>" +
            "<table id='t'><tr><td id='p'>X</td><td>X</td></tr></table>");
        var t = Find(root, "TABLE", "t")!.Box.BorderBox;
        True(Math.Abs(t.Height - 30f) < 0.5f, $"the row is 10 + 20 = 30px tall, got {t.Height}");
    }

    [Test]
    public static void BorderSpacingEx_UsesTheTablesOwnFontXHeight()
    {
        // §4.3.2: 'ex' is the x-height of the element's font. 'border-spacing: 7.5ex' resolved
        // with the unscoped 0.5em fallback (75px under 20px Ahem) while a sibling's 'width:
        // 7.5ex' in the same font used Ahem's own 0.8em x-height (border-spacing-083/084).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} div,table{font:20px Ahem}" +
            "td{padding:0}</style><div id='d' style='width:7.5ex;height:1px'></div>" +
            "<table id='t' style='border-spacing:7.5ex'><tr><td id='c'>X</td></tr></table>");
        var marker = Find(root, "DIV", "d")!.Box.ContentBox.Width;
        var table = Find(root, "TABLE", "t")!.Box.BorderBox;
        var cell = Find(root, "TD", "c")!.Box.BorderBox;
        True(Math.Abs(marker - 75f) > 1f, $"the premise: Ahem's ex is not 0.5em, got a {marker}px marker");
        True(Math.Abs(cell.Left - table.Left - marker) < 0.5f,
            $"the spacing is the marker's {marker}px, got {cell.Left - table.Left}");
    }

    [Test]
    public static void SpanningCell_CoversTheGuttersBetweenItsColumns()
    {
        // §17.5.2.2 with §17.6.1: a colspan=3 cell covers its three columns AND the two
        // border-spacing gutters between them, so its 'width: 100px' leaves 60px for the
        // columns. Dividing the whole 100px over the columns painted the cell 140px wide
        // (border-spacing-095).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} td{padding:0}</style>" +
            "<table style='border-spacing:20px'><tr><td id='c' colspan='3' style='width:100px'>" +
            "<div style='height:100px'></div></td></tr></table>");
        var cell = Find(root, "TD", "c")!.Box.BorderBox;
        True(Math.Abs(cell.Width - 100f) < 0.5f, $"the spanning cell is 100px wide, got {cell.Width}");
    }

    [Test]
    public static void Table_LaysOutEveryCaption()
    {
        // §17.4 / CSS Tables 3 §3.4: every caption box takes part in the table wrapper, stacked in
        // document order. Only the first was laid out, so a second 'display: table-caption'
        // painted nothing (border-spacing-applies-to-015).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} .c{display:table-caption;width:100px;" +
            "height:100px;border:10px solid blue}</style>" +
            "<div style='display:table'><div class='c' id='a'></div><div class='c' id='b'></div></div>" +
            "<table id='t' style='border-spacing:0'><caption id='x' style='height:30px'></caption>" +
            "<caption id='y' style='height:40px'></caption><tr><td id='r' style='padding:0'>X</td></tr></table>");
        var a = Find(root, "DIV", "a")!.Box.BorderBox;
        var b = Find(root, "DIV", "b")!.Box.BorderBox;
        True(b.Height > 0f && Math.Abs(b.Top - a.Bottom) < 0.5f, $"the second caption stacks under the first: {a} then {b}");
        var x = Find(root, "CAPTION", "x")!.Box.BorderBox;
        var y = Find(root, "CAPTION", "y")!.Box.BorderBox;
        var cell = Find(root, "TD", "r")!.Box.BorderBox;
        True(Math.Abs(y.Top - x.Bottom) < 0.5f && Math.Abs(y.Height - 40f) < 0.5f, $"the captions stack: {x} then {y}");
        True(Math.Abs(cell.Top - y.Bottom) < 0.5f, $"the rows start under both captions: {y} then {cell}");
    }

    [Test]
    public static void SeparatedRows_SpanTheGridNotTheOuterSpacing()
    {
        // §17.5.1 / §17.6.1: the outer border-spacing is the table's own layer, so a row and its
        // row group span the cells' area. A row group widened by the outer spacing positioned its
        // 'top right' background image 2px right of the cells (background-position-applies-to-001a).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} td{padding:0;width:20px;height:10px}</style>" +
            "<table style='border-spacing:10px'><tbody id='g'><tr id='r'><td id='a'></td><td id='b'></td></tr>" +
            "</tbody></table>");
        var a = Find(root, "TD", "a")!.Box.BorderBox;
        var b = Find(root, "TD", "b")!.Box.BorderBox;
        foreach (var (tag, id) in new[] { ("TBODY", "g"), ("TR", "r") })
        {
            var box = Find(root, tag, id)!.Box.BorderBox;
            True(Math.Abs(box.Left - a.Left) < 0.5f && Math.Abs(box.Right - b.Right) < 0.5f,
                $"the {tag} spans the cells {a.Left}..{b.Right}, got {box.Left}..{box.Right}");
        }
    }

    [Test]
    public static void ReplacedElement_WithATableInternalDisplay_IsInline()
    {
        // CSS Display 3 §2.4: a replaced element with a layout-internal display is used as
        // 'inline'. An <img> styled 'table-column(-group)' generated no box at all, since a
        // column renders none of its contents (outline-applies-to-016/017). A replaced cell keeps
        // its cell role (table-cell-002).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} img{width:50px;height:40px}</style>" +
            "<div style='display:table'><img id='col' style='display:table-column'>" +
            "<img id='grp' style='display:table-column-group'></div>" +
            "<div style='display:table'><img id='cell' style='display:table-cell'></div>");
        foreach (var id in new[] { "col", "grp" })
        {
            var img = Find(root, "IMG", id)!;
            True(img.GetDisplay() == DisplayType.Inline, $"the {id} image is inline, got {img.GetDisplay()}");
            True(Math.Abs(img.Box.BorderBox.Width - 50f) < 0.5f && Math.Abs(img.Box.BorderBox.Height - 40f) < 0.5f,
                $"the {id} image has its 50x40 box, got {img.Box.BorderBox}");
        }
        var cell = Find(root, "IMG", "cell")!;
        True(cell.GetDisplay() == DisplayType.TableCell, $"the cell image stays a cell, got {cell.GetDisplay()}");
    }

    [Test]
    public static void CellMaxContent_KeepsTheSpacesAtInlineEdges()
    {
        // §16.6.1: the spaces at the edges of '<span> X </span>' collapse with their neighbours'
        // but stay in the line, so the cell's max-content is "X X X" (5em), not "XXX". Re-joining
        // each leaf's words dropped them and the cell wrapped (white-space-normal-004).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} td{padding:0;font-family:Ahem;font-size:20px;line-height:1}</style>" +
            "<table style='border-spacing:0'><tr><td id='c'><span>X</span><span> X </span>X <span> </span> X</td></tr></table>");
        var c = Find(root, "TD", "c")!.Box.ContentBox;
        True(Math.Abs(c.Width - 140f) < 0.5f, $"the cell is 'X X X X' = 140px wide, got {c.Width}");
    }

    [Test]
    public static void CellIntrinsicWidth_CountsReplacedAndFixedWidthChildren()
    {
        // §10.3.2 / §17.5.2.2: an <img> without width attributes contributes its intrinsic
        // width (line-height-123's cell measured 0px), and a block with a fixed 'width'
        // contributes that width, not its unwrapped text (c42-ibx-pad-000's 200px div).
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>body{margin:0} td{padding:0}" +
            " table{border-spacing:0} #d{width:60px;font-family:Ahem;font-size:20px}</style>" +
            "<table><tr><td id='a'><img id='i'></td><td id='b'><div id='d'>X X X X X X X X</div></td></tr></table>",
            isSrcdoc: true, "http://test/", 800, 600);
        var img = Find(page.Root, "IMG", "i")!;
        img.IntrinsicWidth = 30;
        img.IntrinsicHeight = 15;
        BoxEngine.Layout(page.Root, 800, 600);
        var a = Find(page.Root, "TD", "a")!.Box.ContentBox;
        var b = Find(page.Root, "TD", "b")!.Box.ContentBox;
        True(Math.Abs(a.Width - 30f) < 0.5f, $"the image cell is 30px wide, got {a.Width}");
        True(Math.Abs(b.Width - 60f) < 0.5f, $"the fixed-width block's cell is 60px wide, got {b.Width}");
    }

    [Test]
    public static void Caption_HonoursMinAndMaxWidth()
    {
        // §10.4: min-width and max-width apply to a table caption (max/min-width-applies-to-015).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} .t{display:table} .r{display:table-row}" +
            " .c{display:table-cell} .cap{display:table-caption;height:10px}</style>" +
            "<div class='t'><div class='cap' id='max' style='width:300px;max-width:96px'></div><div class='r'><div class='c'></div></div></div>" +
            "<div class='t'><div class='cap' id='min' style='width:0;min-width:96px'></div><div class='r'><div class='c'></div></div></div>");
        foreach (var id in new[] { "max", "min" })
        {
            var w = Find(root, "DIV", id)!.Box.ContentBox.Width;
            True(Math.Abs(w - 96f) < 0.5f, $"the {id}-width caption is 96px wide, got {w}");
        }
    }

    [Test]
    public static void CellAndInlineTable_HonourMinAndMaxWidth()
    {
        // CSS Tables 3 §3.10 / §10.4: a cell's 'width: 3in; max-width: 1in' sizes a 1in column
        // and an empty cell's 'min-width: 1in' a 1in one (max/min-width-applies-to-007); an
        // inline-table's 'width: 3in; max-width: 1in' is 1in (max-width-applies-to-014).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} .t{display:table} .r{display:table-row}" +
            " .c{display:table-cell;height:10px}</style>" +
            "<div class='t'><div class='r'><div class='c' id='max' style='width:288px;max-width:96px'></div></div></div>" +
            "<div class='t'><div class='r'><div class='c' id='min' style='min-width:96px'></div></div></div>" +
            "<div class='t' id='it' style='display:inline-table;width:288px;max-width:96px'><div class='r'><div class='c'></div></div></div>");
        foreach (var id in new[] { "max", "min", "it" })
        {
            var w = Find(root, "DIV", id)!.Box.BorderBox.Width;
            True(Math.Abs(w - 96f) < 0.5f, $"the {id} box is 96px wide, got {w}");
        }
    }

    [Test]
    public static void FloatedTableInternalBox_IsWrappedInAnAnonymousCell()
    {
        // §9.7 + §17.2.1: a floated 'table-column-group' or 'table-caption' child of a table is a
        // block, so it is wrapped in an anonymous row and cell and floats inside it.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} .t{display:table;width:400px}" +
            " .r{display:table-row} .c{display:table-cell} .f{float:right;width:50px;height:20px}</style>" +
            "<div class='t'><div class='f' id='g' style='display:table-column-group'></div><div class='r'><div class='c'></div></div></div>" +
            "<div class='t'><div class='f' id='k' style='display:table-caption'></div><div class='r'><div class='c'></div></div></div>");
        foreach (var id in new[] { "g", "k" })
        {
            var node = Find(root, "DIV", id)!;
            var box = node.Box.BorderBox;
            True(node.Parent?.TagName == "#anon-cell", $"the floated {id} sits in an anonymous cell, got {node.Parent?.TagName}");
            True(Math.Abs(box.Width - 50f) < 0.5f && Math.Abs(box.Right - 400f) < 0.5f,
                $"the floated {id} is 50px at the table's right edge, got {box.Left}..{box.Right}");
        }
    }

    [Test]
    public static void LoneCaption_GetsAnAnonymousTableBesideAFloat()
    {
        // §17.2.1 3.2: a 'table-caption' outside a table gets an anonymous table; that table is
        // the block-level box beside the float, so the caption's 'clear' acts only inside it
        // (clear-applies-to-015).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} p{float:left;width:300px;height:50px;margin:0}" +
            " #cap{display:table-caption;clear:both;width:96px;height:96px}</style><p></p><div id='cap'></div>");
        var cap = Find(root, "DIV", "cap")!;
        True(cap.Parent?.TagName == "#anon-table", $"the caption is wrapped, parent {cap.Parent?.TagName}");
        True(Math.Abs(cap.Box.BorderBox.Left - 300f) < 0.5f && Math.Abs(cap.Box.BorderBox.Top) < 0.5f,
            $"the caption sits beside the float at (300, 0), got ({cap.Box.BorderBox.Left}, {cap.Box.BorderBox.Top})");
    }

    [Test]
    public static void ShrinkToFit_CountsTheCaptionMinimum()
    {
        // §17.4 / CSS Tables 3 CAPMIN: a float around an empty-celled table whose caption has a
        // 10px border and a 50px right margin is 60px wide (margin-right-applies-to-015).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} #w{float:left}" +
            " #cap{display:table-caption;border-right:10px solid blue;margin-right:50px;height:20px}</style>" +
            "<div id='w'><div style='display:table'><div id='cap'></div><div style='display:table-row'>" +
            "<div style='display:table-cell'></div></div></div></div>");
        var w = Find(root, "DIV", "w")!.Box.BorderBox.Width;
        True(Math.Abs(w - 60f) < 0.5f, $"the float is 60px wide, got {w}");
    }

    [Test]
    public static void AutoHeightCell_LeavesPercentageHeightsAuto()
    {
        // §10.5: in an auto-height cell (auto row, auto table) a child's 'height: 20%' computes
        // to 'auto' (blocks-025); a cell with a specified height is a basis for it.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0} td{padding:0}" +
            " .a{width:80px;height:80px} .p{width:10px;height:20%}</style>" +
            "<table><tr><td><div class='a'></div><div class='p' id='auto'></div></td></tr></table>" +
            "<table><tr><td style='height:100px'><div class='p' id='def'></div></td></tr></table>");
        var auto = Find(root, "DIV", "auto")!.Box.BorderBox.Height;
        True(Math.Abs(auto) < 0.5f, $"the percentage height in an auto cell is auto (0), got {auto}");
        var def = Find(root, "DIV", "def")!.Box.BorderBox.Height;
        True(Math.Abs(def - 20f) < 0.5f, $"the percentage height in a 100px cell is 20px, got {def}");
    }

    [Test]
    public static void EmptyCellInlineTable_BaselineIsTheCellsContentBottom()
    {
        // §17.5.3: a cell with no line box has its baseline at the bottom of its content edge,
        // so an inline-table of empty cells sits on the first row's cell bottom and the strut's
        // descent stays inside the table: two stacked 54px tables with a 16px top margin are
        // 70px apart (margin-collapse-134-ref), not 70 + the strut descent.
        const string t = "<table style='display:inline-table;border:3px solid;border-spacing:0;margin:16px 0 0 16px'>" +
            "<tr><td style='height:16px;width:128px;padding:0'></td></tr><tr><td style='height:16px;padding:0'></td></tr>" +
            "<tr><td style='height:16px;padding:0'></td></tr></table>";
        var root = Layout("<!DOCTYPE html><style>body{margin:0}</style><div style='width:160px'>" +
            t.Replace("<table ", "<table id='a' ") + t.Replace("<table ", "<table id='b' ") + "</div>");
        var a = Find(root, "TABLE", "a")!.Box.BorderBox;
        var b = Find(root, "TABLE", "b")!.Box.BorderBox;
        True(Math.Abs(a.Height - 54f) < 0.5f, $"each table is 54px tall, got {a.Height}");
        True(Math.Abs(b.Top - a.Top - 70f) < 0.5f, $"the second line's table is 70px lower, got {b.Top - a.Top}");
    }

    [Test]
    public static void VerticalAlign_CellWithOwnHeight_AlignsItsContent()
    {
        // §17.5.3 (data-alignment-001/003): 'height: 10em' floors the cell, not its content, so
        // 'bottom' and 'middle' still move the one-line content inside the 160px cell.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0}" +
            " td{height:160px;width:160px;padding:0;font:20px/20px Ahem} #b{vertical-align:bottom} #m{vertical-align:middle}</style>" +
            "<table><tr><td id='b'><span id='bs'>X</span></td><td id='m'><span id='ms'>X</span></td></tr></table>");
        var b = Find(root, "TD", "b")!.Box.BorderBox;
        var bs = Find(root, "SPAN", "bs")!.Box.BorderBox;
        True(Math.Abs(bs.Bottom - b.Bottom) < 1f, $"bottom: the text ends at the cell bottom {b.Bottom}, got {bs.Bottom}");
        var ms = Find(root, "SPAN", "ms")!.Box.BorderBox;
        True(Math.Abs(ms.Top - 70f) < 1f, $"middle: the 20px line is centred at 70, got {ms.Top}");
    }

    [Test]
    public static void VerticalAlign_RowSpanningCell_AlignsOverItsSpan()
    {
        // §17.5.3 (table-height-algorithm-016/018): a rowspan cell's box runs over both rows,
        // and 'bottom' pins its content to the second row's bottom.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0}" +
            " td{padding:0;font:20px/20px Ahem;vertical-align:bottom} tr{height:50px}</style>" +
            "<table><tr><td></td><td rowspan='2' id='c'><span id='s'>X</span></td></tr><tr><td>X</td></tr></table>");
        var c = Find(root, "TD", "c")!.Box.BorderBox;
        var s = Find(root, "SPAN", "s")!.Box.BorderBox;
        True(Math.Abs(c.Height - 100f) < 1f, $"the cell spans both 50px rows, got {c.Height}");
        True(Math.Abs(s.Bottom - c.Bottom) < 1f, $"the text ends at the span's bottom {c.Bottom}, got {s.Bottom}");
    }

    [Test]
    public static void VerticalAlign_MiddleShiftKeepsTheMaxContentLineWhole()
    {
        // table-height-algorithm-017: the middle shift re-lays the content at the commit's own
        // width; a width one rounding step narrower wrapped the max-content line in two.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{height:100px}" +
            " td{border:1px solid black;vertical-align:middle} #m{font-size:20pt} #s{font-size:10pt} #l{font-size:30pt}</style>" +
            "<table><tr><td><div id='s'>Filler Text</div></td><td><div id='m'>Filler Text</div></td>" +
            "<td><div id='l'>Filler Text</div></td></tr></table>");
        foreach (var id in new[] { "s", "m", "l" })
        {
            var div = Find(root, "DIV", id)!;
            var lines = div.Box.ContentBox.Height;
            True(lines < div.GetFontSize() * 1.6f, $"#{id} must stay on one line, got {lines}px");
        }
    }

    [Test]
    public static void WrapText_ToleratesFloatNoiseAtTheExactLineWidth()
    {
        // table-height-algorithm-017: a column sized to a line's exact max-content width reads
        // back a few millionths narrower through SKRect (Right - Left); the painter re-wraps at
        // that width and must keep the line whole, as the layout did.
        using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 26.666666f);
        var w = TextMeasure.WrapText("Filler Text", 10000f, font)[0].Width;
        var lines = TextMeasure.WrapText("Filler Text", w - 0.00001f, font);
        True(lines.Count == 1, $"the line must not wrap a float ulp short of its width, got {lines.Count} lines");
        True(TextMeasure.WrapText("Filler Text", w - 1f, font).Count == 2, "a whole pixel short still wraps");
    }

    [Test]
    public static void CollapsedJunction_WiderRowGroupBorderWinsOverInnerCellEdges()
    {
        // §17.6.2.1 (collapsing-table-borders-011): the 10px blue thead border is continuous;
        // the 1px black inner cell edges stop at its band instead of crossing it.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-collapse:collapse;margin:20px}" +
            " td{border:1px solid black;width:50px;height:50px;padding:0} thead{border:10px solid blue}</style>" +
            "<table><thead><tr><td id='a'></td><td></td></tr></thead><tbody><tr><td></td><td></td></tr></tbody></table>");
        var a = Find(root, "TD", "a")!.Box.BorderBox;
        using var bitmap = Drawer.DrawToBitmap(300, 300, root, new Viewport { ViewportHeight = 300 });
        var x = (int)MathF.Round(a.Right);
        for (var y = (int)MathF.Ceiling(a.Top - 4); y <= (int)MathF.Floor(a.Top + 4); y++)
            True(bitmap.GetPixel(x, y) == SkiaSharp.SKColors.Blue, $"the junction at ({x},{y}) must be blue, got {bitmap.GetPixel(x, y)}");
        var mid = (int)MathF.Round((a.Top + a.Bottom) / 2);
        True(bitmap.GetPixel(x, mid) == SkiaSharp.SKColors.Black, $"the inner edge still paints below the band, got {bitmap.GetPixel(x, mid)}");
    }

    [Test]
    public static void CollapsedCellHeight_AddsNoHalfBordersToItsHeight()
    {
        // §17.6.2 (border-applies-to-007): a collapsed 1in x 1in cell with its own medium
        // border is as tall as it is wide; its specified height is a content minimum and the
        // half-borders sit outside it, as they do for its width.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            " #t{border-collapse:collapse;display:table;table-layout:fixed} #r{display:table-row}" +
            " #c{border:solid green;display:table-cell;height:1in;width:1in}</style>" +
            "<div id='t'><div id='r'><div id='c'></div></div></div>");
        var c = Find(root, "DIV", "c")!.Box.BorderBox;
        True(Math.Abs(c.Height - c.Width) < 0.5f, $"the cell is square, got {c.Width} x {c.Height}");
        var t = Find(root, "DIV", "t")!.Box.BorderBox;
        True(Math.Abs(t.Height - t.Width) < 0.5f, $"the table is square, got {t.Width} x {t.Height}");
    }

    [Test]
    public static void ColumnWidth_IsTheColumnsPreferredWidth()
    {
        // §17.5.2.2 (vertical-align-baseline-003's reference): 'col { width: 80px }' over a
        // long line keeps the column 80px wide in an auto-width table; the line wraps inside it.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0} td{padding:0}" +
            " col#m{width:80px}</style><table><col><col id='m'><col>" +
            "<tr><td>a</td><td id='c'>Filler Text Filler Text Filler Text Filler Text</td><td>b</td></tr></table>");
        var c = Find(root, "TD", "c")!.Box.BorderBox;
        True(Math.Abs(c.Width - 80f) < 0.5f, $"the column is its 80px width, got {c.Width}");
        True(c.Height > 30f, $"the text wraps inside it, got height {c.Height}");
    }

    [Test]
    public static void IntrinsicWidth_ForcedBreaksEndTheLineInsideAnInlineBox()
    {
        // §16.6 (content-173): preserved newlines in a ::before end its line; only its last
        // line shares a line box with the ::after's first line, so the cell is as wide as the
        // widest line (4ch), not the two boxes' widest lines summed (8ch).
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0}" +
            " td{padding:0;font:16px/16px monospace} div{white-space:pre}" +
            " div::before{content:'aaaa\\A b'} div::after{content:'c\\A dddd'}</style>" +
            "<table><tr><td id='c'><div></div></td></tr></table>" +
            "<span id='w' style='font:16px monospace;white-space:pre'>aaaa</span>");
        var c = Find(root, "TD", "c")!.Box.BorderBox;
        var w = Find(root, "SPAN", "w")!.Box.BorderBox;
        True(Math.Abs(c.Width - w.Width) < 1f, $"the cell is one 4ch line wide ({w.Width}), got {c.Width}");
    }

    [Test]
    public static void IntrinsicMinWidth_GluesGeneratedTextWithNoBreakBetween()
    {
        // §16.6 (before-after-table-parts-001): 'content: counter(c) url(…) open-quote "Before"'
        // with an image that cannot load (§12.2: ignored) renders the one word '0"Before' from
        // three generated texts, so a 1px-wide table's cell is as wide as that literal word,
        // not as its widest part.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0;width:1px}" +
            " td{padding:0;font:16px sans-serif} #g::before{content:counter(c) url(none.png) open-quote 'Before'}" +
            " #g{quotes:'\\0022' '\\0022'}</style>" +
            "<table><tr><td id='g'></td></tr></table><table><tr><td id='l'>0\"Before</td></tr></table>");
        var g = Find(root, "TD", "g")!.Box.ContentBox.Width;
        var l = Find(root, "TD", "l")!.Box.ContentBox.Width;
        True(Math.Abs(g - l) < 0.5f, $"the generated word is as wide as the literal one ({l}), got {g}");
    }

    [Test]
    public static void SeparatedRowBorders_AreNotPainted()
    {
        // §17.6.1: in the separated model "rows, columns, row groups, and column groups cannot
        // have borders"; a red row border paints nothing, the cell's own border still does.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0}" +
            " tbody{border:4px solid red} tr{border:4px solid red} col{border:4px solid red}" +
            " td{padding:0;width:40px;height:40px;border:2px solid blue}</style>" +
            "<table><col><tbody><tr><td></td></tr></tbody></table>");
        using var bitmap = Drawer.DrawToBitmap(100, 100, root, new Viewport { ViewportHeight = 100 });
        var red = 0;
        for (var y = 0; y < 100; y++)
        for (var x = 0; x < 100; x++)
        {
            var c = bitmap.GetPixel(x, y);
            if (c.Red > 200 && c.Green < 60 && c.Blue < 60) red++;
        }
        True(red == 0, $"no row, row-group or column border paints, got {red} red pixels");
        var blue = bitmap.GetPixel(1, 20);
        True(blue.Blue > 200 && blue.Red < 60, $"the cell's own border paints, got {blue}");
    }

    [Test]
    public static void InlineFit_ToleratesFloatNoiseAtTheLineEnd()
    {
        // before-after-table-parts-001: a box sized to its line's max-content width reads back a
        // few millionths narrower at a fractional page x, and the run's last word wrapped. The
        // line fit allows TextMeasure.WrapSlack (0.001px): 0.0004px short still fits one line.
        const string style = "<!DOCTYPE html><style>body{margin:0;font:16px sans-serif} #b{display:inline-block}</style>";
        const string text = "<span>1\"Before gen</span><span>rowgroup genblock</span>";
        var natural = Find(Layout(style + "<div id='b'>" + text + "</div>"), "DIV", "b")!.Box.ContentBox;
        var root = Layout(style + $"<div id='b' style='width:{(natural.Width - 0.0004f).ToString(System.Globalization.CultureInfo.InvariantCulture)}px'>" + text + "</div>");
        var b = Find(root, "DIV", "b")!.Box.ContentBox;
        True(Math.Abs(b.Height - natural.Height) < 0.5f, $"the run stays one line ({natural.Height}), got {b.Height}");
    }

    [Test]
    public static void CollapsedColumn_GivesUpItsWidthAndSpacing()
    {
        // §17.5.5 (column-visibility-004): a 'visibility: collapse' column is removed from the
        // display and its space made available, so the columns after it move left over its
        // width and spacing, and an auto-width table shrinks by them.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:2px;float:left}" +
            " td{padding:0;width:50px;height:20px} .c{visibility:collapse}</style>" +
            "<table id='t'><col><col class='c'><col><col>" +
            "<tr><td></td><td id='span' colspan='2'></td><td></td></tr>" +
            "<tr><td></td><td></td><td id='third'></td><td></td></tr></table>");
        var third = Find(root, "TD", "third")!.Box.BorderBox;
        True(Math.Abs(third.Left - 54f) < 0.5f, $"the third column starts at 2+50+2, got {third.Left}");
        var span = Find(root, "TD", "span")!.Box.BorderBox;
        True(Math.Abs(span.Left - 54f) < 0.5f && Math.Abs(span.Width - 50f) < 0.5f,
            $"the cell spanning the collapsed column keeps only the visible one, got {span.Left}+{span.Width}");
        var table = Find(root, "TABLE", "t")!.Box.BorderBox;
        True(Math.Abs(table.Width - 158f) < 0.5f, $"the table is three columns wide (158px), got {table.Width}");
    }

    [Test]
    public static void CollapsedColumn_ClippedOutOfASpanningCellsContent()
    {
        // §17.5.5 (column-visibility-004's shape): a cell spanning a collapsed column is not
        // reflowed — its content keeps the full span's layout and the slice over the collapsed
        // column is clipped. 'F' sits over the removed column and must not paint; 'P' starts at
        // the surviving column's left edge and paints all of it (98 of its 100px here was the
        // content sliding one 'border-spacing' too far left).
        FontRegistry.RegisterFile(System.IO.Path.Combine(
            Lite.Conformance.Harness.ConformancePaths.Vendor, "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>body{margin:0} table{font:40px/1 Ahem;border-spacing:2px}" +
            " td{padding:0;width:40px;height:40px;color:green} .x{color:red}" +
            " .c{visibility:collapse}</style>" +
            "<table><col><col class='c'><col><col><tr><td></td>" +
            "<td colspan='2'><span class='x'>F</span>P</td><td></td></tr>" +
            "<tr><td></td><td class='x'>F</td><td></td><td></td></tr></table>",
            isSrcdoc: true, "http://test/", 400, 200);
        BoxEngine.Layout(page.Root, 400, 200);
        using var bitmap = Drawer.DrawToBitmap(400, 200, page.Root, new Viewport { ViewportHeight = 200 });
        int redMinX = int.MaxValue, redMaxX = -1, greenMinX = int.MaxValue, greenMaxX = -1;
        for (var y = 0; y < 60; y++)
        for (var x = 0; x < 400; x++)
        {
            var c = bitmap.GetPixel(x, y);
            if (c.Red > 100 && c.Green < 100 && c.Blue < 100) { redMinX = Math.Min(redMinX, x); redMaxX = Math.Max(redMaxX, x); }
            if (c.Green > 100 && c.Red < 100 && c.Blue < 100) { greenMinX = Math.Min(greenMinX, x); greenMaxX = Math.Max(greenMaxX, x); }
        }
        True(redMaxX < 0, $"the slice over the collapsed column does not paint (red at {redMinX}..{redMaxX})");
        True(Math.Abs(greenMinX - 44f) <= 1f && Math.Abs(greenMaxX - 82f) <= 1f,
            $"the surviving column paints 44..83, got {greenMinX}..{greenMaxX}");
    }

    [Test]
    public static void BaselineShift_FitsInsideACellsSpecifiedHeight()
    {
        // §17.5.3 (table-valign-001): a 'height: 100px' cell whose one 20px line moves down to a
        // 40px neighbour's baseline still fits its 100px row; the specified height floors the
        // cell, not its content, so the row does not grow by the shift.
        var root = Layout("<!DOCTYPE html><style>.container{float:left} .control{width:10px;height:100px}" +
            " table, .control{font-size:20px;float:left;border-spacing:0} td{padding:0}" +
            " .baseline td{vertical-align:baseline} .one{height:100px} .two{font-size:2em}</style>" +
            "<p>There must be a blue box below and no red.</p><div class='container'><div class='control'></div>" +
            "<table id='t' class='baseline'><tr><td class='one'>A</td><td class='two'>B</td></tr></table></div>");
        var cells = new List<LayoutNode>();
        void Collect(LayoutNode n) { if (n.TagName == "TD") cells.Add(n); foreach (var c in n.Children) Collect(c); }
        Collect(Find(root, "TABLE", "t")!);
        foreach (var td in cells)
            True(Math.Abs(td.Box.BorderBox.Height - 100f) < 0.5f, $"the row stays 100px tall, got a {td.Box.BorderBox.Height}px cell");
    }

    [Test]
    public static void CollapsedTable_HoldsHalfTheWidestBorderAtEachOuterEdge()
    {
        // §17.6.2.1 (border-collapse-006): borders are centred on the grid lines, so the table's
        // left and right edges each hold half of the border resolved at that edge — the widest
        // one among every cell that meets it, not the first row's. A 150px left border on row 1
        // and a 100px right border on row 2 make the column max(75, 50) = 75 wide between an
        // outer 75 and an outer 50, so the table is 200 wide. Reading the right edge from row 1
        // alone left the table 150 wide and its right half unpainted.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-collapse:collapse;" +
            "background:green} td{padding:0;background:red}</style>" +
            "<table id='t'><tr><td id='one' style='border-left:150px solid green'><div id='d1' style='width:0'></div></td></tr>" +
            "<tr><td id='two' style='border-right:100px solid green'><div id='d2' style='width:25px'></div></td></tr></table>");
        var table = Find(root, "TABLE", "t")!.Box.BorderBox;
        True(Math.Abs(table.Width - 200f) < 0.5f, $"the table is 75 + 75 + 50 wide, got {table.Width}");
        var one = Find(root, "TD", "one")!.Box.BorderBox;
        True(Math.Abs(one.Left - 75f) < 0.5f && Math.Abs(one.Width - 75f) < 0.5f,
            $"the column spans 75..150, got {one.Left}+{one.Width}");
        var d2 = Find(root, "DIV", "d2")!.Box.BorderBox;
        True(Math.Abs(d2.Width - 25f) < 0.5f, $"row 2 has 75-50 = 25px left over, got {d2.Width}");
    }

    [Test]
    public static void PercentageTableHeight_ResolvesAgainstASpecifiedContainingBlock()
    {
        // §10.5 (table-anonymous-block-015): 'height: 50%' in a 400px div is 200px; in an
        // auto-height div it computes to 'auto'.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0;height:50%} td{padding:0}</style>" +
            "<div style='height:400px'><table id='a'><tr><td>X</td></tr></table></div>" +
            "<div><table id='b'><tr><td id='bc'>X</td></tr></table></div>");
        var a = Find(root, "TABLE", "a")!.Box.BorderBox;
        True(Math.Abs(a.Height - 200f) < 0.5f, $"the table is half its 400px containing block, got {a.Height}");
        var b = Find(root, "TABLE", "b")!.Box.BorderBox;
        var bc = Find(root, "TD", "bc")!.Box.BorderBox;
        True(Math.Abs(b.Height - bc.Height) < 0.5f && b.Height < 50f, $"an auto containing block leaves the table at its content, got {b.Height}");
    }

    [Test]
    public static void RowSpan_EndsWithItsRowGroup()
    {
        // §17.2.1/§17.5 (table-visual-layout-016): a rowspan="2" cell in a tbody's last row
        // cannot reach into the next tbody; that group's own cell gets its box.
        var root = Layout("<!DOCTYPE html><style>body{margin:0} table{border-spacing:0} td{padding:0;width:20px;height:20px}</style>" +
            "<table><tbody><tr><td id='a' rowspan='2'></td><td></td></tr></tbody>" +
            "<tbody><tr><td id='b'></td><td></td></tr></tbody></table>");
        var a = Find(root, "TD", "a")!.Box.BorderBox;
        var b = Find(root, "TD", "b")!.Box.BorderBox;
        True(Math.Abs(a.Height - 20f) < 0.5f, $"the spanning cell stops at its group's end, got height {a.Height}");
        True(Math.Abs(b.Left - a.Left) < 0.5f && Math.Abs(b.Top - a.Bottom) < 0.5f,
            $"the next group's cell takes the first column below it, got {b} under {a}");
    }

    [Test]
    public static void TableCaption_AutoWidthWithAutoMarginsFillsTheWrapper()
    {
        // CSS 2.1 §17.4 + §10.3.3: a table-caption's containing block is the table wrapper, and
        // with 'width: auto' any 'auto' horizontal margins resolve to 0 — the caption fills the
        // wrapper's width. GetSize solved the constant 'auto' margin as (total - size)/2 (a
        // centring heuristic for fixed-width boxes), which shrank root-box-002's html:before
        // caption to its min-content width and left the table's red border-top showing.
        var captionStyle = Parser.ParseFragment("<div style='margin-top:0;margin-right:auto;margin-bottom:-1.2em;margin-left:auto;padding:0'></div>")[0].Style;
        var caption = new LayoutNode(null, "CAPTION", "cap", captionStyle);
        caption.StyleOverrides["display"] = "table-caption";
        var cellStyle = Parser.ParseFragment("<div style='width:100px;height:20px;padding:0'></div>")[0].Style;
        var row = new LayoutNode(null, "TR", "", Parser.ParseFragment("<div></div>")[0].Style);
        row.StyleOverrides["display"] = "table-row";
        foreach (var text in new[] { "a", "b" })
        {
            var cell = new LayoutNode(null, "TD", text, cellStyle);
            cell.StyleOverrides["display"] = "table-cell";
            row.AddChild(cell);
        }
        var table = new LayoutNode(null, "TABLE", "",
            Parser.ParseFragment("<div style='width:200px;border-spacing:0'></div>")[0].Style);
        table.StyleOverrides["display"] = "table";
        table.AddChild(caption);
        table.AddChild(row);

        TableEngine.LayoutTable(table, 0, 0, 200, 800, 600);

        True(Math.Abs(caption.Box.ContentBox.Width - 200f) < 0.01f,
            $"the auto-width caption should fill the 200px wrapper, got {caption.Box.ContentBox.Width}");
        True(caption.Box.Margin.Left == 0f && caption.Box.Margin.Right == 0f,
            $"auto horizontal margins should resolve to 0, got {caption.Box.Margin.Left}/{caption.Box.Margin.Right}");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
