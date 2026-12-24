using Lite;
using Lite.Conformance.Css21;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Engine faults the CSS 2.1 reference pages exposed in the font, cascade, table, float
/// and form-control cases.</summary>
public static class Css21FontAndFlowTests
{
    private static LayoutNode Page(string css, string body)
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><html><head><style>body{{margin:0}} {css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode Find(LayoutNode node, string id) => TryFind(node, id) ?? throw new Exception($"no #{id}");

    private static LayoutNode? TryFind(LayoutNode node, string id) =>
        node.Id == id ? node : node.Children.Select(c => TryFind(c, id)).FirstOrDefault(n => n is not null);

    /// <summary>Two families this machine has: names that are not installed drop out of the list.</summary>
    private static readonly string[] Installed = SkiaSharp.SKFontManager.Default.FontFamilies
        .Where(f => System.Text.RegularExpressions.Regex.IsMatch(f, "^[A-Za-z]+( [A-Za-z]+)*$") && f != PlatformFonts.UserDefault)
        .OrderBy(f => f is "Tahoma" or "Arial" ? 0 : 1).ThenByDescending(f => f, StringComparer.Ordinal).Take(2).ToArray();

    private static string Families(string css, string body = "<p id=a>x</p>") =>
        string.Join("|", Find(Page(css, body), "a").GetFontFamilies());

    private static void Same(string wanted, string actual, string what) => True(wanted == actual, $"{what}: {actual}, not {wanted}");

    [Test]
    public static void FontFamily_ReservedWordsInsideNamesAndLists()
    {
        // §15.3: 'inherit' alone is the keyword; beside other families it voids the declaration,
        // and inside an unquoted multi-word name it is an ordinary word.
        if (Installed.Length < 2) return; // nothing to tell apart
        var (first, other) = (Installed[0], Installed[1]);
        var good = $"p{{font-family:{first}}}";
        Same(first, Families(good), "the plain declaration");
        Same(first, Families(good + $"p{{font-family:{other},inherit}}"), "a lone reserved word in a list");
        Same(first, Families(good + $"p{{font-family:--foo,{other}}}"), "an identifier starting with two hyphens");
        True(Families(good + $"p{{font-family:not inherit,{other}}}") != first, "a multi-word name containing the word is valid");
        Same(first, Families($"body{{font-family:{first}}} p{{font-family:{other}}} p{{font-family:inherit}}"), "the keyword itself");
    }

    [Test]
    public static void Font_SystemFontKeywordSetsEveryProperty()
    {
        var node = Find(Page("p{font:italic bold 30px Tahoma} p{font:caption}", "<p id=a>x</p>"), "a");
        True(node.GetFontSize() == 12f, $"size {node.GetFontSize()}");
        True(!node.GetFontItalic(), "still italic");
        True(TextMeasure.ComputedFontWeight(node) == 400, $"weight {TextMeasure.ComputedFontWeight(node)}");
        True(node.GetFontFamilies()[0] != "Tahoma", "the family stayed");
    }

    [Test]
    public static void CourierNew_HasAFaceWhereItIsNotInstalled()
    {
        // Linux has no Courier New: the name then stands for the monospaced face, and once for null.
        Same(PlatformFonts.CourierNew, Families("p{font-family:Courier New,serif}").Split('|')[0], "the first family");
        True(PlatformFonts.CourierNew is "Courier New" || PlatformFonts.CourierNew == PlatformFonts.Monospace,
            $"Courier New stands for '{PlatformFonts.CourierNew}'");
        True(Find(Page("p{font-family:Courier New;float:left}", "<p id=a>text</p>"), "a").Box.BorderBox.Width > 0f, "the text has no width");
    }

    [Test]
    public static void DefaultFont_AppliesOnlyWhereNoFamilyIsNamed()
    {
        if (Installed.Length < 2) return; // nothing to tell apart
        var (first, other) = (Installed[0], Installed[1]);
        var before = PlatformFonts.UserDefault;
        try
        {
            PlatformFonts.UserDefault = first;
            Same(first, Families(""), "no family named");
            Same(other, Families($"p{{font-family:{other}}}"), "a named family wins");
        }
        finally { PlatformFonts.UserDefault = before; }
    }

    [Test]
    public static void Cascade_OrdersEveryPropertyBySpecificityAndImportance()
    {
        LayoutNode Box(string css) => Find(Page(css, "<div id=a class=c style='width:50px'>x</div>"), "a");
        True(Box(".c{border:none} *{border:3px solid red}").GetBorderWidth().Top == 0f, "a class beats a later universal rule");
        True(Box("*{border:3px solid red} .c{border:none}").GetBorderWidth().Top == 0f, "and an earlier one");
        True(Box(".c{border:none} *{border:3px solid red !important}").GetBorderWidth().Top == 3f, "importance beats specificity");
        True(Box("div{border:3px solid red} div{border:1px solid red}").GetBorderWidth().Top == 1f, "the later of two equal rules wins");
    }

    [Test]
    public static void TableCell_WidthIsNeverBelowItsLongestWord()
    {
        float Cell(string css, string attributes = "") => Find(Page("td{padding:0} table{border-spacing:0} " + css,
            $"<table><tr><td id=a {attributes}>Filler Filler</td></tr></table>"), "a").Box.BorderBox.Width;
        var word = Find(Page("span{position:absolute}", "<span id=a>Filler</span>"), "a").Box.BorderBox.Width;
        var natural = Cell("");
        True(word > 30f && natural > word * 1.8f, $"word {word}, natural {natural}");
        True(Math.Abs(Cell("td{width:10px}") - word) < 1.5f, $"10px cell {Cell("td{width:10px}")}, word {word}");
        True(Math.Abs(Cell("td{width:0}") - word) < 1.5f, $"zero cell {Cell("td{width:0}")}, word {word}");
        True(Math.Abs(Cell("td{width:200px}") - 200f) < 0.5f, $"wide cell {Cell("td{width:200px}")}");
        // HTML's cell width is a nonzero dimension: 0 says nothing.
        True(Math.Abs(Cell("", "width=0") - natural) < 0.5f, $"width=0 cell {Cell("", "width=0")}, natural {natural}");
    }

    [Test]
    public static void FloatedText_MovesBelowAFloatThatLeavesNoRoomForAWord()
    {
        // §9.5: a shortened line box too small for its content shifts down past the float.
        LayoutNode Text(int width) => Find(Page($"#f{{float:left;width:{width}px;height:50px}} #w{{width:200px}} p{{margin:0;line-height:20px}}",
            "<div id=w><div id=f></div><p id=a>Fillertext</p></div>"), "a");
        True(Math.Abs(Text(20).Box.ContentBox.Height - 20f) < 0.5f, $"beside a narrow float: {Text(20).Box.ContentBox.Height}");
        True(Math.Abs(Text(190).Box.ContentBox.Height - 70f) < 0.5f, $"below a wide float: {Text(190).Box.ContentBox.Height}");
        True(Math.Abs(Text(300).Box.ContentBox.Height - 70f) < 0.5f, $"below a float wider than the block: {Text(300).Box.ContentBox.Height}");
    }

    [Test]
    public static void Caption_AlignAttributePlacesTheCaptionNotItsText()
    {
        var root = Page("", "<table id=t><caption id=a align=bottom>c</caption><tr><td id=d>cell</td></tr></table>");
        True(Find(root, "a").Box.BorderBox.Top >= Find(root, "d").Box.BorderBox.Bottom, "align=bottom puts the caption below");
        var right = Find(Page("", "<table><caption id=a align=right>c</caption><tr><td>cell</td></tr></table>"), "a");
        True(right.GetTextAlign() == TextAlign.Center, $"align=right left the text {right.GetTextAlign()}");
    }

    [Test]
    public static void Textarea_HonoursRowsColsAndTheAuthorsBorder()
    {
        SKRect Box(string attributes) => Find(Page("textarea{border:1px solid blue;padding:0}", $"<textarea id=a {attributes}></textarea>"), "a").Box.ContentBox;
        True(Math.Abs(Box("rows=10").Height - 2 * Box("rows=5").Height) < 0.5f, $"rows: {Box("rows=10").Height}, {Box("rows=5").Height}");
        True(Box("cols=5").Width < Box("cols=20").Width, $"cols: {Box("cols=5").Width}, {Box("cols=20").Width}");
        True(Box("rows=0 cols=x") == Box(""), "invalid counts are ignored");
        True(Box("rows=2 cols=20") == Box(""), $"the defaults are 20 columns and 2 rows: {Box("")}");

        var page = Parser.ParseChildPage("<style>body{margin:0} textarea{display:block;border:4px solid blue;padding:0;width:100px;height:50px}</style><textarea></textarea>",
            isSrcdoc: true, "http://test/", 200, 100);
        using var bitmap = Drawer.DrawToBitmap(200, 100, page.Root, new Viewport { ViewportHeight = 100 });
        True(bitmap.GetPixel(2, 30) == SKColors.Blue, $"left border {bitmap.GetPixel(2, 30)}");
        True(bitmap.GetPixel(50, 56) == SKColors.Blue, $"bottom border {bitmap.GetPixel(50, 56)}");
        True(bitmap.GetPixel(50, 5) == SKColors.White, $"inside {bitmap.GetPixel(50, 5)}");
    }

    [Test]
    public static void SlantedBox_IgnoresItsOwnPaleEdgeRowOnly()
    {
        var box = new VisualChecks.Component(8, 119, 60, 160, false, SKColors.Black);
        VisualChecks.Component Row(int left, int top, int right, int height) => new(left, top, right, top + height, false, SKColors.Gray);
        True(VisualChecks.SlantedBox([Row(11, 118, 50, 2), box]) is null, "the box's edge row");
        True(VisualChecks.SlantedBox([Row(11, 118, 50, 3), box]) is not null, "a thicker bar");
        True(VisualChecks.SlantedBox([Row(11, 110, 50, 2), box]) is not null, "a line away from the box");
        True(VisualChecks.SlantedBox([Row(2, 118, 70, 2), box]) is not null, "a line longer than the box");
        True(VisualChecks.SlantedBox([]) is not null, "nothing");
    }
}
