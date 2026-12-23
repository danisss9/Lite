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

/// <summary>Engine faults the last CSS 2.1 reference pages exposed: first lines, embedded documents,
/// Arabic, and pages that change after they load.</summary>
public static class Css21FirstLineAndFrameTests
{
    private static Page Parse(string css, string body) => Parser.ParseChildPage(
        $"<!DOCTYPE html><html><head><style>body{{margin:0}} {css}</style></head><body>{body}</body></html>",
        isSrcdoc: true, "http://test/", 800, 600);

    private static LayoutNode? TryFind(LayoutNode node, Func<LayoutNode, bool> match) =>
        match(node) ? node : node.Children.Select(c => TryFind(c, match)).FirstOrDefault(n => n is not null);

    private static LayoutNode Find(LayoutNode node, string id) => TryFind(node, n => n.Id == id) ?? throw new Exception($"no #{id}");

    private static SKBitmap Paint(Page page, int width = 200, int height = 150)
    {
        BoxEngine.Layout(page.Root, width, height);
        return Drawer.DrawToBitmap(width, height, page.Root, new Viewport { ViewportHeight = height });
    }

    private static int Count(SKBitmap bitmap, SKRectI area, Func<SKColor, bool> match)
    {
        var n = 0;
        for (var y = area.Top; y < area.Bottom; y++)
            for (var x = area.Left; x < area.Right; x++)
                if (match(bitmap.GetPixel(x, y))) n++;
        return n;
    }

    [Test]
    public static void AnActiveLink_TakesTheRulesBorder()
    {
        // active-selector-002: the pressed link's border was left out.
        var page = Parse("a:active { border: 5px solid green; background: green }", "<a id=t href='#x'>link</a>");
        BoxEngine.Layout(page.Root, 800, 600);
        var box = Find(page.Root, "t").Box.BorderBox;
        PseudoClassState.UpdateHover(page.Root, box.Left + 2, box.MidY);
        PseudoClassState.SetActive(page.Root, box.Left + 2, box.MidY);
        BoxEngine.Layout(page.Root, 800, 600);
        Equal("5", Find(page.Root, "t").GetBorderWidth().Left.ToString());
        PseudoClassState.ClearHover();
    }

    [Test]
    public static void ASpaceInAnElementOfItsOwn_IsUnderlined()
    {
        // §16.3.1: the decoration reaches all inline content, spaces included (c543-txt-decor-000).
        using var plain = Paint(Parse("p{margin:0;font:20px Arial;text-decoration:underline}", "<p>ab cd</p>"));
        using var split = Paint(Parse("p{margin:0;font:20px Arial;text-decoration:underline}", "<p>ab<span> </span>cd</p>"));
        True(plain.Pixels.SequenceEqual(split.Pixels), "the underline goes on under the space");
    }

    [Test]
    public static void ARuleFont_SurvivesAClassChangeOnAPre()
    {
        // floats-137: the pre fell back to the user-agent sheet's monospace.
        var page = Parse(".x{font:20px Arial} .b pre{display:none} .c .x{color:red}", "<div id=d class=b><pre id=t class=x>text</pre></div>");
        var before = Find(page.Root, "t").GetFontFamily();
        page.Engine.RawEngine.Execute("document.getElementById('d').className='c'; document.getElementById('d').offsetWidth; document.getElementById('d').className='';");
        Equal(before, Find(page.Root, "t").GetFontFamily());
        Equal("20", Find(page.Root, "t").GetFontSize().ToString());
    }

    [Test]
    public static void AStyleRulesProperties_AreAllLive()
    {
        // background-position-201 moves its boxes by rule.style.left and .backgroundPosition.
        var page = Parse("#t{position:absolute;left:0;width:10px;height:10px}", "<div id=t></div>");
        page.Engine.RawEngine.Execute("document.styleSheets[0].cssRules[1].style.left='30px';");
        BoxEngine.Layout(page.Root, 800, 600);
        Equal("30", Find(page.Root, "t").Box.BorderBox.Left.ToString());
    }

    [Test]
    public static void AScriptedClick_ShowsTheListenerTheNewCheckedState()
    {
        // HTML's pre-activation steps run before the listeners (inline-formatting-context-010b).
        var page = Parse("span{display:none}", "<span id=s>x</span><input type=checkbox id=c onclick=\"document.getElementById('s').style.display = this.checked ? 'inline' : 'none'\">");
        page.Engine.RawEngine.Execute("document.getElementById('c').click();");
        Equal("Inline", Find(page.Root, "s").GetDisplay().ToString());
    }

    private static bool Is(SKColor c, int r, int g, int b) => c.Red == r && c.Green == g && c.Blue == b;

    [Test]
    public static void FirstLine_StylesOnlyTheFirstLineOfInlineChildren()
    {
        // §5.12.1, c23-first-line-000: text inside a span goes on to the second line in its own colour.
        using var bitmap = Paint(Parse("p{margin:0;width:100px;font:20px/20px Ahem;color:blue} p:first-line{color:lime}", "<p><b style='font-weight:normal'>xxxx xxxx</b></p>"));
        True(Is(bitmap.GetPixel(10, 10), 0, 255, 0), "the first line has the first-line colour");
        True(Is(bitmap.GetPixel(10, 30), 0, 0, 255), "the second line has the paragraph's");
    }

    [Test]
    public static void ALinkAroundAnElement_PaintsItsBackgroundAndBorder()
    {
        // active-selector-002: '<a><span>' has its box in its line fragments.
        using var bitmap = Paint(Parse("p{margin:0;padding:20px;font:20px/20px Ahem} a{background:lime;border:5px solid blue;color:transparent}", "<p><a href='#x'><span>xx</span></a></p>"));
        True(Is(bitmap.GetPixel(35, 30), 0, 255, 0), "the background");
        True(Is(bitmap.GetPixel(22, 30), 0, 0, 255), "the left border");
    }

    [Test]
    public static void ALinkElementShownByAPage_IsNotUnderlined()
    {
        var page = Parse("", "<link id=t href='#' style='display:inline'>");
        True(!Find(page.Root, "t").IsUnderline(), "only <a> is underlined by default");
    }

    [Test]
    public static void ATransparentNestedPage_ShowsTheFramesBackground()
    {
        // background-iframes-001: a document without a background lets its iframe's show.
        using var clear = Paint(Parse("iframe{display:block;border:0;width:50px;height:50px;background:lime}", "<iframe srcdoc='<p>'></iframe>"));
        True(Is(clear.GetPixel(40, 40), 0, 255, 0), "the iframe's background shows");
        using var filled = Paint(Parse("iframe{display:block;border:0;width:50px;height:50px;background:red}", "<iframe srcdoc='<body style=background:lime>'></iframe>"));
        True(Is(filled.GetPixel(40, 40), 0, 255, 0), "a document's own background covers it");
    }

    [Test]
    public static void AnObjectOfTypeHtml_IsAReplacedPage()
    {
        // root-canvas-001: the object's document has a canvas of its own, 300 by 150 pixels by default.
        var page = Parse("object{display:block}", "<object id=t type='text/html' data='data:text/html,<body style=background:lime>'>FAIL</object>");
        using var bitmap = Paint(page, 400, 300);
        var box = Find(page.Root, "t").Box.ContentBox;
        Equal("300 150", $"{box.Width} {box.Height}");
        True(Is(bitmap.GetPixel(290, 140), 0, 255, 0), "the document fills the object");
    }

    [Test]
    public static void ABlockFramesContent_PaintsAboveALaterBlock()
    {
        // Appendix E, cross-domain-iframe-paint-order: a block-level frame's background belongs to the
        // blocks' step and its content to the inline step.
        using var bitmap = Paint(Parse("iframe{display:block;border:0;box-sizing:border-box;width:100px;height:100px;padding:30px;background:red} #n{width:100px;height:100px;margin-top:-100px;background:lime}",
            "<iframe srcdoc='<body style=background:blue>'></iframe><div id=n></div>"));
        True(Is(bitmap.GetPixel(10, 10), 0, 255, 0), "the later block covers the frame's background");
        True(Is(bitmap.GetPixel(50, 50), 0, 0, 255), "and not its document");
    }

    [Test]
    public static void AStyleAssignment_SetsTheWholeAttribute()
    {
        // overflow-propagation-001b: 'element.style = "…"' forwards to cssText.
        var page = Parse("", "<div id=t></div>");
        page.Engine.RawEngine.Execute("document.getElementById('t').style = 'width: 40px; height: 10px';");
        BoxEngine.Layout(page.Root, 800, 600);
        Equal("40", Find(page.Root, "t").Box.BorderBox.Width.ToString());
    }

    [Test]
    public static void ABackgroundsRepeat_SurvivesARuleEdit()
    {
        // background-position-201: after an edit the image tiled again.
        var page = Parse("#t{background:url(x.png) no-repeat;background-position:0% 100%}", "<div id=t></div>");
        page.Engine.RawEngine.Execute("document.styleSheets[0].cssRules[1].style.backgroundPosition='50% 0%';");
        Equal("no-repeat", Find(page.Root, "t").StyleOverrides.GetValueOrDefault("background-repeat"));
    }

    [Test]
    public static void NestedLists_TakeTheOtherBullets()
    {
        var page = Parse("", "<ul><li>a<ul><li id=b>b<ul><li id=c>c</ul></ul></ul><ol><li><ul><li id=d>d</ul></ol>");
        Equal("Circle Square Circle", string.Join(' ', new[] { "b", "c", "d" }.Select(id => Find(page.Root, id).GetListStyleType().ToString())));
    }

    [Test]
    public static void ArabicLetters_JoinAcrossInlineBoxes()
    {
        // bidi-first-letter-001: beh starts the word, alef ends that part of it, whichever box it is in.
        static bool Every(char letter, char form) => true;
        Equal("\uFE91\uFE8E\uFE8B\uFECC\uFE94", ArabicJoining.Join("\u0628\u0627\u0626\u0639\u0629", null, null, Every));
        Equal("\uFE92\uFE8E", ArabicJoining.Join("\u0628\u0627", '\u0628', null, Every));
        Equal("\uFEFB\u200D", ArabicJoining.Join("\u0644\u0627", null, null, Every));
        Equal("\u0628", ArabicJoining.Join("\u0628", null, null, static (_, _) => false));
        Equal("\u0628\u0627\u0626\u0639\u0629", Lite.Conformance.Css21.VisualChecks.NormalizeLine("\uFE91\uFE8E\uFE8B\uFECC\uFE94"));
    }

    private const string Table = "table{border-collapse:collapse;border-spacing:0} td{width:40px;height:40px;padding:0} ";

    [Test]
    public static void ACollapsedCorner_KeepsTheUpperBordersColour()
    {
        // §17.6.2.1, border-conflict-element-021a: of equal borders the one further to the top has the corner.
        using var bitmap = Paint(Parse(Table + "td{border:10px solid lime} .b td{border-color:blue}", "<table><tr><td><td></tr><tr class=b><td><td></tr></table>"));
        True(Is(bitmap.GetPixel(55, 55), 0, 255, 0), "the junction belongs to the first row");
        True(Is(bitmap.GetPixel(55, 70), 0, 0, 255), "the edge below it to the second");
    }

    [Test]
    public static void DashedCollapsedBorders_FallOnEachOther()
    {
        // border-conflict-example-001: both cells beside the edge draw it, meeting different borders.
        using var bitmap = Paint(Parse(Table + "td{border:2px solid white} #t{border:10px dashed blue}", "<table><tr><td><td><td></tr><tr><td><td id=t><td></tr><tr><td><td><td></tr></table>"));
        var row = Enumerable.Range(0, 150).Select(x => Is(bitmap.GetPixel(x, 48), 0, 0, 255)).ToList();
        var first = row.IndexOf(true);
        True(first >= 0, "the top edge is drawn");
        Equal(30, row.Skip(first).TakeWhile(on => on).Count());
    }

    [Test]
    public static void StyleSheetsAddedAndRemovedAfterLoad_Restyle()
    {
        // §6.4, cascade-import-dynamic-control.
        var page = Parse("p{color:red}", "<p id=t>x</p>");
        Equal("rgba(255, 0, 0, 1)|true|rgba(0, 0, 255, 1)", page.Engine.RawEngine.Evaluate("""
            var color = () => getComputedStyle(document.getElementById('t')).color, seen = color();
            document.querySelector('style').remove(); seen += '|' + (color() != 'rgba(255, 0, 0, 1)');
            var added = document.createElement('style');
            added.appendChild(document.createTextNode('body { color: blue; }'));
            document.head.appendChild(added); seen + '|' + color();
            """).ToString());
    }

    [Test]
    public static void AFrame_IsAnInlineReplacedBox()
    {
        // §9.2.2, §10.8.1, html-attribute-021: a frame stands on the baseline, so its line keeps the strut's descent.
        const string image = "<img src='data:image/gif;base64,R0lGODlhAQABAAAAACw=' style='width:300px;height:150px'>";
        const string sizes = "iframe{border:0}";
        var frame = Parse(sizes, "<div id=t><iframe></iframe></div>");
        var picture = Parse(sizes, $"<div id=t>{image}</div>");
        BoxEngine.Layout(frame.Root, 800, 600);
        BoxEngine.Layout(picture.Root, 800, 600);
        var height = Find(frame.Root, "t").Box.BorderBox.Height;
        True(height > 150f, $"no room for the descent: {height}");
        Equal($"{Find(picture.Root, "t").Box.BorderBox.Height}", $"{height}");
    }

    [Test]
    public static void BorderBoxSizing_HoldsForReplacedBoxes()
    {
        foreach (var placing in new[] { "", "display:block;", "float:left;", "position:absolute;" })
            foreach (var tag in new[] { "<iframe id=t></iframe>", "<img id=t src='data:image/gif;base64,R0lGODlhAQABAAAAACw='>" })
            {
                var page = Parse($"#t{{{placing}box-sizing:border-box;border:0;padding:30px;width:100px;height:100px}}", tag);
                BoxEngine.Layout(page.Root, 800, 600);
                var box = Find(page.Root, "t").Box.BorderBox;
                Equal("100 100", $"{box.Width} {box.Height}");
            }
    }

    [Test]
    public static void AnAbsoluteReplacedBoxsPercentageHeight_HasABasisOfZero()
    {
        // §10.5, absolute-replaced-height-007.
        var page = Parse("#c{position:relative}#t{position:absolute;border:0}", "<div id=c><iframe id=t height='50%'></iframe></div>");
        BoxEngine.Layout(page.Root, 800, 600);
        Equal("0", $"{Find(page.Root, "t").Box.BorderBox.Height}");
    }
}
