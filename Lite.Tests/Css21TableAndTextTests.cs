using Lite;
using Lite.Extensions;
using Lite.Interaction;
using Lite.Layout;
using Lite.Models;
using Lite.Platform;
using Lite.Scripting;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Engine faults the CSS 2.1 reference pages exposed in the table, white-space and
/// decoration cases.</summary>
public static class Css21TableAndTextTests
{
    private static Page Parse(string css, string body) => Parser.ParseChildPage(
        $"<!DOCTYPE html><html><head><style>body{{margin:0}} {css}</style></head><body>{body}</body></html>",
        isSrcdoc: true, "http://test/", 800, 600);

    private static LayoutNode Page(string css, string body)
    {
        var page = Parse(css, body);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? TryFind(LayoutNode node, Func<LayoutNode, bool> match) =>
        match(node) ? node : node.Children.Select(c => TryFind(c, match)).FirstOrDefault(n => n is not null);

    private static LayoutNode Find(LayoutNode node, string id) => TryFind(node, n => n.Id == id) ?? throw new Exception($"no #{id}");

    private static SKBitmap Paint(string css, string body)
    {
        var page = Parse(css, body);
        return Drawer.DrawToBitmap(200, 150, page.Root, new Viewport { ViewportHeight = 150 });
    }

    private static void Near(float wanted, float actual, string what) =>
        True(Math.Abs(wanted - actual) < 0.6f, $"{what}: {actual}, not {wanted}");

    [Test]
    public static void RowAndColumnBackgrounds_CoverASpanningCell()
    {
        // §17.5.1: a row or column covers the whole of the cells that start in it, "even if they span
        // outside".
        foreach (var model in new[] { "border-collapse:collapse", "border-spacing:0" })
        {
            using var row = Paint($"table{{{model}}} td{{padding:0;width:40px;height:40px}} #r{{background:blue}}",
                "<table><tr id=r><td rowspan=2></td><td></td></tr><tr><td></td></tr></table>");
            True(row.GetPixel(20, 20) == SKColors.Blue && row.GetPixel(20, 60) == SKColors.Blue, $"{model}: the row follows its cell down");
            True(row.GetPixel(60, 60) == SKColors.White, $"{model}: and not the next row's cell");
            foreach (var (direction, inside, outside) in new[] { ("ltr", 60, 60), ("rtl", 20, 20) })
            {
                using var column = Paint($"table{{{model};direction:{direction}}} td{{padding:0;width:40px;height:40px}} #c{{background:blue}}",
                    "<table><col id=c><col><tr><td colspan=2></td></tr><tr><td></td><td></td></tr></table>");
                True(column.GetPixel(inside, 20) == SKColors.Blue, $"{model} {direction}: the column follows its cell across");
                True(column.GetPixel(outside, 60) == SKColors.White, $"{model} {direction}: and not the next column's cell");
            }
        }
    }

    [Test]
    public static void HiddenEmptyCell_ShowsNoRowBackground()
    {
        SKColor Second(string hide)
        {
            using var bitmap = Paint($"table{{border-spacing:0;empty-cells:{hide}}} td{{padding:0;width:40px;height:40px}} tr{{background:blue}}",
                "<table><tr><td>x</td><td></td></tr></table>");
            return bitmap.GetPixel(60, 20);
        }
        True(Second("show") == SKColors.Blue, "a shown empty cell has the row's background");
        True(Second("hide") == SKColors.White, "a hidden one is transparent through it (17.5.1)");
    }

    [Test]
    public static void InlineTable_WithoutBaselineCells_SitsOnItsLowestContentEdge()
    {
        float Bottom(string align) => Find(Page($"table{{display:inline-table;border-spacing:0}} td{{padding:0 0 10px;height:50px;vertical-align:{align}}}",
            "<table id=t><tr><td>x</td></tr></table><span id=s>y</span>"), "t").Box.BorderBox.Bottom;
        float Baseline(string align)
        {
            var root = Page($"table{{display:inline-table;border-spacing:0}} td{{padding:0 0 10px;height:50px;vertical-align:{align}}}",
                "<table id=t><tr><td>x</td></tr></table><img id=i style='width:5px;height:5px'>");
            return Find(root, "t").Box.BorderBox.Bottom - Find(root, "i").Box.BorderBox.Bottom;
        }
        True(Bottom("bottom") > 0, "the table is laid out");
        Near(10, Baseline("bottom"), "the bottom content edge is 10px above the table's");
        True(Baseline("baseline") > 30, $"a baseline cell gives the first line's baseline: {Baseline("baseline")}");
    }

    [Test]
    public static void AnonymousCell_IsNotMiddleAligned()
    {
        var root = Page("table{border-spacing:0} td{padding:0;height:60px} #s{display:inline-block;width:5px;height:5px}",
            "<table><tbody><tr id=r><td>x</td></tr></tbody></table>" +
            "<div style='display:table'><div style='display:table-row;vertical-align:middle'><div style='display:table-cell;height:60px'></div><span id=s></span></div></div>");
        var s = Find(root, "s").Box.BorderBox;
        True(s.Top < 80, $"content of an anonymous cell starts at the top of the row: {s.Top}");
    }

    [Test]
    public static void TableWithoutRows_StandsBetweenItsCaptions()
    {
        var root = Page("table{height:40px;width:100px} caption{height:10px} #b{caption-side:bottom}",
            "<table><caption id=a></caption><caption id=b></caption></table><div id=after></div>");
        Near(0, Find(root, "a").Box.BorderBox.Top, "top caption");
        Near(50, Find(root, "b").Box.BorderBox.Top, "bottom caption");
        Near(60, Find(root, "after").Box.BorderBox.Top, "what follows");
    }

    [Test]
    public static void CollapsedColumn_LeavesTheOtherColumnsTheirWidths()
    {
        float Third(string css) => Find(Page("table{border-spacing:0} td{padding:0} " + css,
            "<table><col><col id=c><col><tr><td>Row 2</td><td>Some really very long data</td><td id=x>Some data</td></tr></table>"), "x").Box.BorderBox.Width;
        Near(Third(""), Third("#c{visibility:collapse}"), "third column");
    }

    [Test]
    public static void CollapsedRowAndColumn_ComeAndGoWithTheirClass()
    {
        var page = Parse(".c{visibility:collapse} .h{visibility:hidden}",
            "<table><col><col id=col><tr id=row><td id=a>A</td><td id=b>B</td></tr></table><div id=d><p id=p>x</p></div>");
        var engine = new BrowserWindow("http://test/").RunHeadless(new HeadlessHost(), page)!;
        void Classes(string col, string row, string div)
        {
            engine.Execute($"document.getElementById('col').className='{col}';document.getElementById('row').className='{row}';document.getElementById('d').className='{div}'");
            BoxEngine.Layout(page.Root, 800, 600);
        }
        Classes("c", "", "");
        True(Find(page.Root, "b").CollapsedByColumn, "the column's cell goes");
        Classes("", "c", "h");
        True(!Find(page.Root, "b").CollapsedByColumn, "and comes back");
        Equal("Collapse", Find(page.Root, "a").GetVisibility().ToString());
        Equal("Hidden", Find(page.Root, "p").GetVisibility().ToString());
        Classes("", "", "");
        Equal("Visible", Find(page.Root, "a").GetVisibility().ToString());
        Equal("Visible", Find(page.Root, "p").GetVisibility().ToString());
    }

    [Test]
    public static void RulesAttribute_DrawsLinesBetweenColumnsOnly()
    {
        using var bitmap = Paint("td{padding:0;width:40px;height:40px}", "<table rules=cols><tr><td></td><td></td></tr><tr><td></td><td></td></tr></table>");
        bool Dark(int x, int y) => Enumerable.Range(x - 2, 5).Any(at => bitmap.GetPixel(at, y) == SKColors.Black);
        True(Dark(40, 20) && Dark(40, 40) && Dark(40, 60), "a line runs between the columns, through both rows");
        True(!Dark(2, 20) && !Dark(82, 20), "none around the table");
        True(bitmap.GetPixel(20, 40) == SKColors.White, "none between the rows");
        var upper = Parser.ParseChildPage("<!DOCTYPE html><table id=t rules=NONE><tr><td>x</td></tr></table>", isSrcdoc: true, "http://test/", 800, 600);
        True(TableEngine.IsBorderCollapse(Find(upper.Root, "t")), "the value is case-insensitive");
    }

    [Test]
    public static void SpaceAfterAPreservedNewline_StartsItsLine()
    {
        var root = Page("div{font:16px/1 Ahem} .p{white-space:pre}", "<div><span class=p>#</span><span class=p>\n</span><span id=a>    #</span></div>");
        Near(16, Find(root, "a").Box.BorderBox.Width, "the collapsible spaces are dropped at the line start");
    }

    [Test]
    public static void WhiteSpaceOfAHoverRule_ProcessesTheTextAgain()
    {
        var root = Page("div{font:16px/1 Ahem;width:300px} div:hover span{white-space:pre}", "<div id=d><span id=a>X    X</span></div>");
        float Width() { BoxEngine.Layout(root, 800, 600); return Find(root, "a").Box.BorderBox.Width; }
        try
        {
            Near(48, Width(), "at rest");
            PseudoClassState.UpdateHover(root, 8, 8);
            Near(96, Width(), "hovered");
            PseudoClassState.ClearHover();
            Near(48, Width(), "at rest again");
        }
        finally { PseudoClassState.ClearHover(); }
    }

    [Test]
    public static void RelativeInline_PaintsItsBorder()
    {
        using var bitmap = Paint("span{position:relative;border:5px solid blue;margin:10px} div{padding:20px}", "<div><span>xxxx</span></div>");
        True(Enumerable.Range(0, 100).Any(y => bitmap.GetPixel(32, y) == SKColors.Blue), "the left border is painted");
    }

    [Test]
    public static void Underline_StaysOnOneRowUnderRaisedText()
    {
        foreach (var size in new[] { 14, 16, 17, 19 })
            foreach (var raise in new[] { "0.5em", "super", "0.33em" })
            {
                using var bitmap = Paint($"div{{color:orange;text-decoration:underline;font-size:{size}px;padding:10px}} span{{color:gray;vertical-align:{raise}}}",
                    "<div>aa <span>aa aa</span> aa</div>");
                bool Line(int x, int y) => bitmap.GetPixel(x, y) == new SKColor(255, 165, 0);
                var rows = Enumerable.Range(0, 60).Where(y => Enumerable.Range(12, 55).Count(x => Line(x, y)) > 15).ToList();
                // §16.3.1: one line at one height, under the raised text as beside it.
                True(rows.Count is 1 or 2 && rows.TrueForAll(y => Enumerable.Range(12, 55).All(x => Line(x, y))),
                    $"{size}px raised {raise}: broken on rows {string.Join(",", rows)}");
            }
    }

    [Test]
    public static void Button_FollowsItsFontPaddingAndBaseline()
    {
        LayoutNode Button(string css) => Find(Page("button{border:0;font:20px/30px Ahem} " + css, "<div id=d><button id=b>XX</button>X</div>"), "b");
        Near(40, Button("button{padding:0}").Box.BorderBox.Width, "author padding replaces the control's own");
        Near(30, Button("button{padding:0}").Box.BorderBox.Height, "one line of its own font");
        Near(56, Button("").Box.BorderBox.Width, "the control's own padding otherwise");
        var root = Page("div{font:20px/30px Ahem} button{border:0;padding:0;font:20px/30px Ahem}", "<div id=d><button>XX</button><span id=s>X</span></div>");
        Near(30, Find(root, "d").Box.BorderBox.Height, "the label shares the line's baseline");
    }

    [Test]
    public static void ListItem_ReordersItsOwnText()
    {
        Rendering.PaintLog.Begin();
        using var _ = Paint("li{direction:rtl;unicode-bidi:bidi-override;list-style:none}", "<ul><li>ABC</li></ul>");
        var log = Rendering.PaintLog.End();
        True(log.Any(e => e.Text.Contains("CBA")), "the text is painted right to left: " + string.Join("|", log.Select(e => e.Text)));
    }
}
