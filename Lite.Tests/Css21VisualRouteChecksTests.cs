using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Batch 7 route lane R3: every border/outline/background route kind reads a passing
/// render and rejects deliberately broken renders of its own family (fail closed, no false
/// passes).</summary>
public static class Css21VisualRouteChecksTests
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
        return VisualChecks.Evaluate(check, new RenderSet(bitmap, null, null), root, sentence, "r3-test");
    }

    private static void Passes(WptRunner.RunResult r, string what) => True(r.Passed, $"{what}: {r.Detail}");

    private static void Fails(WptRunner.RunResult r, string what) =>
        True(r.Cat == WptRunner.Cat.Fail, $"{what} must fail, got {r.Cat}: {r.Detail}");

    private static void NotPassed(WptRunner.RunResult r, string what) => True(!r.Passed, $"{what} must not pass: {r.Detail}");

    [Test]
    public static void VisualRoute_SubjectBoxReadsTheMarkerAndTheHollowSquare()
    {
        const string sentence = "Test passes if there is a hollow green square and a marker bullet on its left-hand side.";
        var check = new VisualCheck("subject-box", Variant: "box", Color: "green", Mode: "hollow", Span: "square",
            Marker: true, Side: "left");
        const string div = "<div></div>";
        const string css = "div { border: green solid 4px; display: list-item; height: 1in; margin-left: 50px; width: 1in }";
        Passes(Read(check, sentence, css, div), "hollow square list item");
        Fails(Read(check, sentence, css.Replace("display: list-item;", ""), div), "no marker");
        Fails(Read(check, sentence, css + " div { background: green }", div), "filled square");
        Fails(Read(check, sentence, css.Replace("width: 1in", "width: 2in"), div), "a rectangle, not a square");
        Fails(Read(check, sentence, css.Replace("green solid", "blue solid"), div), "blue square");
        Fails(Read(check, sentence, css + " div { list-style-position: inside }", div), "marker inside the box");
    }

    [Test]
    public static void VisualRoute_SubjectBoxReadsTheMarkerAboveOrBelowTheSquare()
    {
        const string sentence = "Test passes if there is a filled black square and if there is a marker bullet on the left-hand side above the square.";
        var above = new VisualCheck("subject-box", Variant: "box", Color: "black", Mode: "filled", Span: "square",
            Marker: true, Side: "above");
        const string div = "<div></div>";
        const string bottom = "div { border-bottom: 1in solid black; display: list-item; margin-left: 2em; width: 1in }";
        const string top = "div { border-top: 1in solid black; display: list-item; margin-left: 2em; width: 1in }";
        Passes(Read(above, sentence, bottom, div), "bottom border: marker above the square");
        Fails(Read(above, sentence, top, div), "top border: marker below the square");
        Passes(Read(above with { Side = "below" }, sentence, top, div), "top border: marker below the square");
        Fails(Read(above with { Side = "left" }, sentence, top, div), "marker not beside the square");
        Fails(Read(above, sentence, "div { border: 10px solid black; display: list-item; margin-left: 2em; width: 1in; height: 1in }", div),
            "hollow square is not filled");
    }

    [Test]
    public static void VisualRoute_SubjectBoxReadsRingsAndNestedBoxes()
    {
        const string sentence = "Test passes if there is a dotted box below.";
        var dotted = new VisualCheck("subject-box", Variant: "ring", Shape: "dotted");
        const string div = "<div></div>";
        const string css = "div { height: 1in; width: 1in; margin-left: 30px; outline: 5px blue ";
        Passes(Read(dotted, sentence, css + "dotted }", div), "dotted outline");
        Fails(Read(dotted, sentence, css + "solid }", div), "solid outline");
        Fails(Read(dotted, sentence, css + "dashed }", div), "dashed outline");
        True(Read(dotted, sentence, "div { height: 1in; width: 1in; outline: 15px green dotted }", div).Cat == WptRunner.Cat.Unsupported,
            "an outline past the page's left edge is unreadable");
        var nested = new VisualCheck("subject-box", Variant: "nested", Count: 2);
        // Lite paints a double OUTLINE solid and a double border's bands crossing at the
        // corners (outline-style-005, handed in), so the passing render nests two boxes.
        const string two = "<div class=o><div class=i></div></div>";
        const string rings = ".o { border: 3px solid blue; padding: 3px; width: 1in } .i { border: 3px solid blue; height: 1in }";
        Passes(Read(nested, sentence, rings, two), "two nested boxes");
        Fails(Read(nested, sentence, rings.Replace(".i { border: 3px solid blue;", ".i {"), two), "one box");
        Fails(Read(nested, sentence, rings.Replace(".i { border: 3px solid blue;", ".i { border: 3px solid green;"), two), "boxes of two colours");
        Fails(Read(nested, sentence, css.Replace("5px", "9px") + "double }", div), "double outline painted solid");
        Fails(Read(nested, sentence, "div { height: 1in; width: 1in; background: blue }", div), "filled box");
    }

    [Test]
    public static void VisualRoute_SubjectBoxReadsFilledAlternativesAndNarrowBoxes()
    {
        const string sentence = "Test passes if there is a filled orange square or a filled black square.";
        var either = new VisualCheck("subject-box", Variant: "box", Mode: "filled", Span: "square", Colors: ["orange", "black"]);
        const string div = "<div></div>";
        Passes(Read(either, sentence, "div { width: 100px; height: 100px; background: black }", div), "black square");
        Passes(Read(either, sentence, "div { width: 100px; height: 100px; background: orange }", div), "orange square");
        Fails(Read(either, sentence, "div { width: 100px; height: 100px; background: blue }", div), "blue square");
        Fails(Read(either, sentence, "div { width: 100px; height: 100px; border: 10px solid black }", div), "hollow square");
        var narrow = new VisualCheck("subject-box", Variant: "box", Color: "green", Edge: "narrow");
        const string sentence2 = "Test passes if there is a green box below that does not span the entire width of the page.";
        Passes(Read(narrow, sentence2, "div { display: inline; outline: 10px solid green; margin-left: 20px }", "<div>Filler Text</div>"), "inline box");
        Fails(Read(narrow, sentence2, "div { outline: 10px solid green; margin: 0 20px }", "<div>Filler Text</div>"), "block spanning the page");
    }

    [Test]
    public static void VisualRoute_BevelReadsTheThreeDimensionalStyles()
    {
        const string sentence = "Test passes if the box below looks like it is embedded into the surface of the page.";
        var inset = new VisualCheck("bevel", Variant: "inset");
        const string div = "<div></div>";
        const string css = "div { width: 150px; height: 80px; border: 10px orange ";
        Passes(Read(inset, sentence, css + "inset }", div), "inset");
        Fails(Read(inset, sentence, css + "outset }", div), "outset is not inset");
        Fails(Read(inset, sentence, css + "solid }", div), "solid is not inset");
        Passes(Read(inset with { Variant = "outset" }, sentence, css + "outset }", div), "outset");
        var groove = new VisualCheck("bevel", Variant: "groove");
        Passes(Read(groove, sentence, css.Replace("10px", "20px") + "groove }", div), "groove");
        Fails(Read(groove, sentence, css.Replace("10px", "20px") + "ridge }", div), "ridge is not groove");
        Fails(Read(groove, sentence, css.Replace("10px", "20px") + "inset }", div), "inset is not groove");
        Passes(Read(groove with { Variant = "ridge" }, sentence, css.Replace("10px", "20px") + "ridge }", div), "ridge");
        var pair = new VisualCheck("bevel", Variant: "ridge", Count: 2, Mode: "identical");
        const string two = "<div></div><p>&nbsp;</p><div class=b></div>";
        Passes(Read(pair, sentence, css.Replace("10px", "20px") + "ridge }", two), "two identical ridges");
        Fails(Read(pair, sentence, css.Replace("10px", "20px") + "ridge } .b { border-width: 12px }", two), "different widths");
        Fails(Read(pair, sentence, css.Replace("10px", "20px") + "ridge }", div), "one box");
    }

    [Test]
    public static void VisualRoute_LineReadingsKeepTheStatedOrderThicknessAndCount()
    {
        const string sentence = "Test passes if the three lines get thicker from top to bottom.";
        var thicker = new VisualCheck("lines-thicker", Count: 3);
        const string divs = "<div id=a></div><div id=b></div><div id=c></div>";
        const string css = "div { height: 20px } #a { border-top: thin solid green } #b { border-top: medium solid green } #c { border-top: thick solid green }";
        Passes(Read(thicker, sentence, css, divs), "thin, medium, thick");
        Fails(Read(thicker, sentence, css.Replace("#a { border-top: thin", "#a { border-top: thick").Replace("#c { border-top: thick", "#c { border-top: thin"), divs),
            "thick, medium, thin");
        Fails(Read(thicker, sentence, css.Replace("#b { border-top: medium", "#b { border-top: thin"), divs), "thin, thin, thick");
        var thin = new VisualCheck("solid-line", Color: "black", Dimension: "vertical", Mode: "thin", Variant: "short");
        const string line = "<div></div>";
        const string s2 = "Test passes if there is a short thin vertical black line.";
        Passes(Read(thin, s2, "div { border-left: thin solid black; height: 1in }", line), "thin vertical line");
        Fails(Read(thin, s2, "div { border-left: thick solid black; height: 1in }", line), "thick line read as thin");
        Fails(Read(thin with { Mode = "thick" }, s2, "div { border-left: thin solid black; height: 1in }", line), "thin line read as thick");
        Fails(Read(thin, s2, "div { border-top: thin solid black; width: 1in }", line), "horizontal line");
        var dashes = new VisualCheck("line-style", Shape: "dashed", Color: "blue", Count: 2);
        const string s3 = "Test passes if there are two dashed blue lines.";
        const string nest = "<div id=a><div></div></div>";
        Passes(Read(dashes, s3, "#a { border-top: dashed blue; padding-top: 10px } #a div { border-top: inherit }", nest), "two dashed lines");
        Fails(Read(dashes, s3, "#a { border-top: dashed blue; padding-top: 10px }", nest), "one dashed line");
        Fails(Read(dashes, s3, "#a { border-top: dotted blue; padding-top: 10px } #a div { border-top: inherit }", nest), "two dotted lines");
    }

    [Test]
    public static void VisualRoute_EdgeAlignedReadsTheDoubleBandsAgainstTheReference()
    {
        const string sentence = "Test passes if the top edge of the top-most black box is aligned with the top of the blue box and the bottom edge of the bottom-most black box is aligned with the bottom edge of the blue box.";
        var check = new VisualCheck("edge-aligned", ColorA: "black", ColorB: "blue");
        const string body = "<div class=w><div id=t></div><div id=r></div></div>";
        const string css = "div.w { position: relative; width: 1in } #t { border-top: 1in double black } " +
                           "#r { background: blue; height: 1in; left: 1.1in; position: absolute; top: 0; width: 1in }";
        Passes(Read(check, sentence, css, body), "double border beside the reference");
        Fails(Read(check, sentence, css.Replace("top: 0;", "top: 10px;"), body), "reference shifted down");
        Fails(Read(check, sentence, css.Replace("double", "solid"), body), "one band only");
    }

    [Test]
    public static void VisualRoute_LineMarkerReadsTheStatedOrientation()
    {
        const string sentence = "Test passes if there is a short horizontal green line and a marker bullet on its left-hand side.";
        var check = new VisualCheck("line-marker", Color: "green", Dimension: "horizontal");
        const string div = "<div></div>";
        Passes(Read(check, sentence, "div { border-top: 5px solid green; display: list-item; margin-left: 2em; width: 1in }", div), "horizontal line");
        Fails(Read(check, sentence, "div { border-left: 5px solid green; display: list-item; margin-left: 2em; height: 1in }", div), "vertical line");
        Fails(Read(check, sentence, "div { border-top: 5px solid green; margin-left: 2em; width: 1in }", div), "no marker");
    }
}
