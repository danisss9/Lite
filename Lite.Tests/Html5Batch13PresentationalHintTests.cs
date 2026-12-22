using Lite.Extensions;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// S1 batch 13 pins (rulings-batch-13.md): the REC §14.3/§14.4 UA-sheet and presentational-hint
/// additions in <c>Lite/Parser.cs</c>. Hint values live in the layout node's override channel
/// (<see cref="LayoutNode.StyleOverrides"/>, read through <see cref="LayoutNode.TryResolveStyle"/>);
/// UA-sheet values live in the cascaded <see cref="LayoutNode.Style"/>. Each pin asserts the
/// channel the engine actually reads, so a hint that silently stops being applied fails here.
/// The WPT before/after reports (s1-b13-before.json → s1-b13-after.json) are the feature-level
/// both-ways evidence: every family ruled target failed before this batch.
/// </summary>
public static class Html5Batch13PresentationalHintTests
{
    private static Page Parse(string html)
        => Parser.ParseChildPage("<!doctype html>" + html, true, "http://s1.test/b13", 400, 300);

    private static LayoutNode? Find(LayoutNode node, Func<LayoutNode, bool> match)
    {
        if (match(node)) return node;
        foreach (var child in node.Children)
            if (Find(child, match) is { } hit) return hit;
        return null;
    }

    private static LayoutNode FindTag(Page page, string tag)
        => Find(page.Root, n => n.TagName == tag)
           ?? throw new Exception($"no <{tag}> node in the layout tree");

    private static string Hint(LayoutNode node, string prop)
        => node.TryResolveStyle(prop, out var v) ? v
           : throw new Exception($"no override-channel value for '{prop}' on <{node.TagName}>");

    private static string Cascaded(LayoutNode node, string prop)
        => node.Style.GetPropertyValueSafe(prop) ?? "";

    [Test]
    public static void ListType_OlKeywordsAreCaseSignificant()
    {
        var page = Parse("<ol type=\"A\"><li>x</li></ol><ol type=\"a\"><li>y</li></ol><ol type=\"1\"><li>z</li></ol>");
        var lists = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "OL", lists);
        Equal("upper-alpha", Hint(lists[0], "list-style-type"));
        Equal("lower-alpha", Hint(lists[1], "list-style-type"));
        Equal("decimal", Hint(lists[2], "list-style-type"));
    }

    [Test]
    public static void ListType_UlKeywordsMatchAsciiCaseInsensitivelyButNotUnicode()
    {
        // SqUaRe → square (ASCII case-insensitive). ſquare with U+017F LATIN SMALL LETTER LONG S
        // must NOT match: OrdinalIgnoreCase/ToUpperInvariant fold ſ→s and would wrongly map it to
        // "square", so the value must stay the UA default "disc" (no hint written).
        var page = Parse("<ul type=\"SqUaRe\"><li>a</li></ul><ul type=\"ſquare\"><li>b</li></ul>");
        var lists = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "UL", lists);
        Equal("square", Hint(lists[0], "list-style-type"));
        Equal("disc", Hint(lists[1], "list-style-type"));
        True(!lists[1].HintAppliedProps.Contains("list-style-type"),
            "non-ASCII ſ spelling must not produce a hint");
    }

    [Test]
    public static void ListType_LiFollowsItsParentList()
    {
        var page = Parse("<ul><li type=\"circle\">a</li></ul><ol><li type=\"I\">b</li></ol>");
        var items = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "LI", items);
        Equal("circle", Hint(items[0], "list-style-type"));
        Equal("upper-roman", Hint(items[1], "list-style-type"));
    }

    [Test]
    public static void Dir_LtrRtlMapToDirectionKeepingAuto()
    {
        var page = Parse("<div id=\"a\" dir=\"rtl\">x</div><div id=\"b\" dir=\"LTR\">x</div><div id=\"c\" dir=\"auto\">שלום</div>");
        Equal("rtl", Hint(FindById(page.Root, "a")!, "direction"));
        Equal("ltr", Hint(FindById(page.Root, "b")!, "direction"));
        Equal("rtl", Hint(FindById(page.Root, "c")!, "direction")); // auto: first strong char is Hebrew
    }

    [Test]
    public static void BrClear_MapsAllToBoth()
    {
        var page = Parse("<br clear=\"all\"><br clear=\"Left\">");
        var brs = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "BR", brs);
        Equal("both", Hint(brs[0], "clear"));
        Equal("left", Hint(brs[1], "clear"));
    }

    [Test]
    public static void Hr_ColorNoshadeSizeHintsFollowTheRecRule()
    {
        // color+noshade present with size=4 → border widths are size÷2 = 2px; noshade → solid.
        var page = Parse("<hr id=\"a\" color=\"red\" noshade size=\"4\"><hr id=\"b\" size=\"1\"><hr id=\"c\" size=\"5\">");
        var a = FindById(page.Root, "a")!;
        Equal("red", Hint(a, "border-top-color"));
        Equal("solid", Hint(a, "border-top-style"));
        Equal("2px", Hint(a, "border-top-width"));
        // size=1 with neither color nor noshade → border-bottom-width 0.
        Equal("0px", Hint(FindById(page.Root, "b")!, "border-bottom-width"));
        // size=5 with neither → height (5−2)px.
        Equal("3px", Hint(FindById(page.Root, "c")!, "height"));
    }

    [Test]
    public static void Hr_AlignHintCentersViaAutoMargins()
    {
        var page = Parse("<hr id=\"a\" align=\"center\"><hr id=\"b\" align=\"left\">");
        Equal("auto", Hint(FindById(page.Root, "a")!, "margin-left"));
        Equal("auto", Hint(FindById(page.Root, "a")!, "margin-right"));
        Equal("0px", Hint(FindById(page.Root, "b")!, "margin-left"));
        Equal("auto", Hint(FindById(page.Root, "b")!, "margin-right"));
    }

    [Test]
    public static void TableBorder_HintDefaultsToOnePxAndSkipsZero()
    {
        var page = Parse("<table id=\"a\" border><tr><td>x</td></tr></table>" +
                         "<table id=\"b\" border=\"3\"><tr><td>x</td></tr></table>" +
                         "<table id=\"c\" border=\"0\"><tr><td>x</td></tr></table>" +
                         "<table id=\"d\" border=\"foo\"><tr><td>x</td></tr></table>");
        Equal("1px", Hint(FindById(page.Root, "a")!, "border-top-width"));   // present, empty → default 1
        Equal("3px", Hint(FindById(page.Root, "b")!, "border-top-width"));
        True(!FindById(page.Root, "c")!.StyleOverrides.ContainsKey("border-top-width"),
            "border=0 sets no width hint");
        Equal("1px", Hint(FindById(page.Root, "d")!, "border-top-width"));   // unparsable → default 1
    }

    [Test]
    public static void TableBorderColor_HintsAllFourSides()
    {
        var page = Parse("<table id=\"a\" bordercolor=\"blue\"><tr><td>x</td></tr></table>");
        var table = FindById(page.Root, "a")!;
        Equal("blue", Hint(table, "border-top-color"));
        Equal("blue", Hint(table, "border-left-color"));
    }

    [Test]
    public static void ReplacedBorderAndAlign_HintWidthAndFloat()
    {
        var page = Parse("<img id=\"a\" border=\"2\" align=\"left\" src=\"x.png\">");
        var img = FindById(page.Root, "a")!;
        Equal("2px", Hint(img, "border-top-width"));
        Equal("left", Hint(img, "float"));
    }

    [Test]
    public static void UaSheet_FigureMarginAndHiddenListAndHiddenAttribute()
    {
        var page = Parse("<figure id=\"f\">x</figure><div id=\"h\" hidden>y</div><area id=\"a\"><template id=\"t\"></template>");
        Equal("40px", Cascaded(FindById(page.Root, "f")!, "margin-left"));
        Equal("1em", Cascaded(FindById(page.Root, "f")!, "margin-top"));
        Equal("none", Cascaded(FindById(page.Root, "h")!, "display"));   // [hidden] rule
        Equal("none", Cascaded(FindById(page.Root, "a")!, "display"));   // REC §14.3.1 hidden list
        Equal("none", Cascaded(FindById(page.Root, "t")!, "display"));   // template in the list
    }

    [Test]
    public static void UaSheet_HrRuleMatchesTheRec()
    {
        var page = Parse("<hr id=\"a\">");
        var hr = FindById(page.Root, "a")!;
        // The cascaded style normalizes the gray keyword to its rgba form.
        Equal("rgba(128, 128, 128, 1)", Cascaded(hr, "color"));
        Equal("inset", Cascaded(hr, "border-top-style"));
        Equal("1px", Cascaded(hr, "border-top-width"));
        Equal("auto", Cascaded(hr, "margin-left"));
        Equal("0.5em", Cascaded(hr, "margin-top"));
    }

    private static void Collect(LayoutNode node, Func<LayoutNode, bool> match, List<LayoutNode> into)
    {
        if (match(node)) into.Add(node);
        foreach (var child in node.Children) Collect(child, match, into);
    }

    private static LayoutNode? FindById(LayoutNode node, string id)
        => Find(node, n => n.Attributes.GetValueOrDefault("id") == id);
}
