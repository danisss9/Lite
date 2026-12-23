using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Engine faults the CSS 2.1 reference pages exposed in the list, outline, table and
/// form-control cases.</summary>
public static class Css21ListAndControlTests
{
    private static LayoutNode Page(string css, string body)
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><html><head><style>body{{margin:0}} {css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? TryFind(LayoutNode node, Func<LayoutNode, bool> match) =>
        match(node) ? node : node.Children.Select(c => TryFind(c, match)).FirstOrDefault(n => n is not null);

    private static LayoutNode Find(LayoutNode node, string id) => TryFind(node, n => n.Id == id) ?? throw new Exception($"no #{id}");

    private static void Near(float wanted, float actual, string what) =>
        True(Math.Abs(wanted - actual) < 0.5f, $"{what}: {actual}, not {wanted}");

    [Test]
    public static void RightToLeftList_IndentsItsStartSide()
    {
        SKRect Item(string css, string list = "<ul id=u><li id=a>x</li></ul>") => Find(Page(css, list), "a").Box.BorderBox;
        void Is(SKRect box, float left, float right, string what) { Near(left, box.Left, what + " left"); Near(right, box.Right, what + " right"); }
        Is(Item(""), 40, 800, "ltr");
        Is(Item("body{direction:rtl}"), 0, 760, "inherited rtl");
        Is(Item("", "<ul id=u dir=rtl><li id=a>x</li></ul>"), 0, 760, "dir attribute");
        Is(Item("body{direction:rtl} ul{padding:0}"), 0, 800, "author padding");
        Is(Item("body{direction:rtl} ul{padding-left:10px}"), 10, 760, "author left side only");
        Is(Item("body{direction:rtl}", "<ul id=u style='padding-right:5px'><li id=a>x</li></ul>"), 0, 795, "style attribute");
        Is(Item("body{direction:rtl}", "<dl><dd id=a>x</dd></dl>"), 0, 760, "definition");
    }

    [Test]
    public static void RightToLeftInsideMarker_StandsAtTheRightEndOfTheFirstLine()
    {
        var root = Page("ul{direction:rtl;padding:0;margin:0;list-style-position:inside}", "<ul><li id=a>first line<br>x</li></ul>");
        var marker = TryFind(root, n => n.TagName == "#pseudo-marker")!.Box.ContentBox;
        Near(800, marker.Right, "marker");
        Near(0, marker.Top, "marker line");
    }

    [Test]
    public static void Outline_OfAnAncestorCoversTheOneInsideIt()
    {
        SKColor Ring(string css) { using var bitmap = Paint(css + " #o,#i{height:20px;width:20px;margin:0} body{padding:20px}", "<div id=o><div id=i></div></div>"); return bitmap.GetPixel(15, 30); }
        True(Ring("#o{outline:10px solid blue} #i{outline:10px solid orange}") == SKColors.Blue, "the outer outline is on top");
        True(Ring("#i{outline:10px solid orange}") == SKColors.Orange, "the inner one paints alone");
    }

    [Test]
    public static void Outline_DrawsEveryStyleLikeABorder()
    {
        foreach (var style in new[] { "dotted", "dashed", "groove", "ridge", "inset", "outset" })
        {
            using var outline = Paint($"div{{position:absolute;left:30px;top:30px;width:60px;height:40px;outline:8px {style} green}}", "<div></div>");
            using var border = Paint($"div{{position:absolute;left:22px;top:22px;width:60px;height:40px;border:8px {style} green}}", "<div></div>");
            True(outline.Bytes.AsSpan().SequenceEqual(border.Bytes), $"a {style} outline differs from the same border");
        }
    }

    private static SKBitmap Paint(string css, string body)
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><html><head><style>body{{margin:0}} {css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 200, 150);
        return Drawer.DrawToBitmap(200, 150, page.Root, new Viewport { ViewportHeight = 150 });
    }

    [Test]
    public static void BlockLevelControl_KeepsItsOwnSize()
    {
        foreach (var control in new[] { "<input id=a type=button value=abc>", "<input id=a>", "<textarea id=a rows=3></textarea>", "<select id=a></select>", "<button id=a>abc</button>" })
        {
            var line = Find(Page("", control), "a").Box.BorderBox;
            var block = Find(Page("#a{display:block;margin-left:auto;margin-right:auto}", control), "a").Box.BorderBox;
            True(block.Height > 5f && Math.Abs(block.Height - line.Height) < 1.5f, $"{control}: block height {block.Height}, on a line {line.Height}");
            True(block.Width < 400f, $"{control}: stretched to {block.Width}");
            Near(400, block.MidX, control + " centre");
        }
        Near(300, Find(Page("#a{display:block;width:300px}", "<input id=a>"), "a").Box.ContentBox.Width, "a specified width");
    }

    [Test]
    public static void Button_ShowsItsValueEvenWhenEmpty()
    {
        string Label(string control) => FormLayout.ButtonLabel(TryFind(Page("", control), n => n.TagName is "INPUT" or "BUTTON")!);
        Equal("", Label("<input type=button>"));
        Equal("", Label("<input type=submit value=''>"));
        Equal("Submit", Label("<input type=submit>"));
        Equal("Reset", Label("<input type=reset>"));
        Equal("", Label("<button></button>"));
        Equal("a b", Label("<button>a b</button>"));
    }

    [Test]
    public static void SpecifiedColumns_ShareTheRestOfAWiderTable()
    {
        var root = Page("table{width:300px;border-spacing:0} td{padding:0}", "<table><tr><td id=a style='width:50px'></td><td id=b style='width:100px'></td></tr></table>");
        Near(100, Find(root, "a").Box.BorderBox.Width, "first column");
        Near(200, Find(root, "b").Box.BorderBox.Width, "second column");
        // An auto table is no wider than its columns.
        Near(50, Find(Page("table{border-spacing:0} td{padding:0}", "<table><tr><td id=a style='width:50px'></td></tr></table>"), "a").Box.BorderBox.Width, "auto table");
    }

    [Test]
    public static void AbsoluteBox_GivesItsCellNoWidth()
    {
        var root = Page("table{border-spacing:0} td{padding:0} p{position:absolute}", "<table><tr><td id=a style='width:20px'><p>Fillertextword</p></td></tr></table>");
        Near(20, Find(root, "a").Box.BorderBox.Width, "cell");
    }

    [Test]
    public static void InlineBlock_WithBreaksSitsOnItsLastLine()
    {
        // §10.8.1: the text beside the box shares the baseline of its last line, whatever the
        // box's own border and padding.
        var root = Page("p{margin:0;font:16px/16px Arial} span{display:inline-block;border:16px solid;padding:0 0 16px}", "<p id=p>has <span>a<br>b<br>c</span></p>");
        var beside = Find(root, "p").Children.First(c => c.TagName == "#text").Box.ContentBox;
        Near(48, beside.Top, "the text beside the box");
    }

    [Test]
    public static void XmlAttributes_KeepNoBreakSpacesAtTheirEdges()
    {
        static string Text(string xml, out bool changed) =>
            System.Text.Encoding.Latin1.GetString(XmlAttributeSpaces.Protect(System.Text.Encoding.Latin1.GetBytes(xml), out changed));
        Equal("<a v=\"&#xFDD0;&#xFDD0;\" w='&#xFDD0;x&#xA0;y&#xFDD0;'/>", Text("<a v=\"&#xA0;&#160;\" w='&#xA0;x&#xA0;y&#xA0;'/>", out var changed));
        True(changed, "changed");
        Equal("<a v=\"x\">&#xA0;</a>", Text("<a v=\"x\">&#xA0;</a>", out changed));
        True(!changed, "unchanged");
    }
}
