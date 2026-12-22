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
        // Batch 8 (lane FSV, 1f685033) closed §18.4's double outline: "two solid lines" plus the
        // gap between them fill the outline width, so a 'double' outline now paints two rings and
        // the passing render nests two boxes (outline-style-005, batch 7's hand-in). The reading
        // stays fail-closed the other way: one ring, two colours or a filled box still fail.
        const string two = "<div class=o><div class=i></div></div>";
        const string rings = ".o { border: 3px solid blue; padding: 3px; width: 1in } .i { border: 3px solid blue; height: 1in }";
        Passes(Read(nested, sentence, rings, two), "two nested boxes");
        Fails(Read(nested, sentence, rings.Replace(".i { border: 3px solid blue;", ".i {"), two), "one box");
        Fails(Read(nested, sentence, rings.Replace(".i { border: 3px solid blue;", ".i { border: 3px solid green;"), two), "boxes of two colours");
        Passes(Read(nested, sentence, css.Replace("5px", "9px") + "double }", div), "double outline paints two rings");
        Fails(Read(nested, sentence, css.Replace("5px", "9px") + "solid }", div), "solid outline paints one ring");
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

    [Test]
    public static void VisualRoute_BorderedReadsTheBackgroundUnderTheBorder()
    {
        const string sentence = "Test passes if the box below is orange with a black border.";
        var solid = new VisualCheck("subject-box", Variant: "bordered", Shape: "solid", Color: "orange", ColorA: "black");
        const string div = "<div>Filler Text</div>";
        const string css = "div { background: orange; border: solid black; padding: 30px; margin: 20px }";
        Passes(Read(solid, sentence, css, div), "orange box with a black border");
        Fails(Read(solid, sentence, css.Replace("solid black", "solid blue"), div), "blue border");
        Fails(Read(solid, sentence, css.Replace("background: orange;", ""), div), "no background");
        Fails(Read(solid, sentence, css.Replace("border: solid black;", ""), div), "no border");
        Fails(Read(solid, sentence, css.Replace("solid black", "dotted black"), div), "dotted border read as solid");

        const string dots = "Test passes if the background of the \"Filler Text\" below is orange, everything within the black border as well as the spaces between the dots of the border.";
        var dotted = new VisualCheck("subject-box", Variant: "bordered", Shape: "dotted", Color: "orange", ColorA: "black");
        const string dottedCss = "div { background: orange; border: 10px dotted black; margin: 30px }";
        Passes(Read(dotted, dots, dottedCss, div), "dotted border over the orange background");
        Passes(Read(dotted with { ColorA = null }, dots, dottedCss, div), "dotted border, border colour unstated");
        Fails(Read(dotted, dots, dottedCss.Replace("dotted", "solid"), div), "solid border has no orange gaps");
        Fails(Read(dotted, dots, "div { border: 10px dotted black; margin: 30px } span { background: orange }",
            "<div><span>Filler Text</span></div>"), "the gaps show the canvas");
        Fails(Read(dotted, dots, dottedCss.Replace("dotted black", "dotted blue"), div), "blue dots");
        Fails(Read(dotted, dots, "div { background: orange; margin: 30px }", div), "no border");
    }

    [Test]
    public static void VisualRoute_NestedFillReadsTheInnerMarginArea()
    {
        const string sentence = "Test passes if there is an orange box within a white box within a black box.";
        var check = new VisualCheck("subject-box", Variant: "nested-fill", Colors: ["orange", "white", "black"]);
        const string body = "<div id=\"o\"><div>Filler Text</div></div>";
        const string css = "#o { border: solid black } #o div { background: orange; margin: 30px }";
        Passes(Read(check, sentence, css, body), "orange within white within black");
        Passes(Read(check with { Edge = "wide" }, sentence, css, body), "a wide outer box");
        Fails(Read(check with { Edge = "wide" }, sentence, css + " #o { width: 100px }", body), "a narrow outer box is not wide");
        Fails(Read(check, sentence, css.Replace("margin: 30px", "margin: 0"), body), "no white area");
        Fails(Read(check, sentence, css + " #o { background: orange }", body), "the area is orange, not white");
        Fails(Read(check, sentence, css.Replace("border: solid black", "border: solid blue"), body), "blue outer border");
        Fails(Read(check, sentence, css.Replace("background: orange;", ""), body), "inner box not filled");
        Fails(Read(check, sentence, css, "<div id=\"o\">Filler Text</div>"), "no nested element");
    }

    [Test]
    public static void VisualRoute_TextWithinAndPageBoxReadTheCanvas()
    {
        const string within = "Test passes if this text is within the green box.";
        var text = new VisualCheck("subject-box", Variant: "text-within", Color: "green");
        Passes(Read(text, within, "p { background: green; padding: 5px }", ""), "text on a green box");
        Fails(Read(text, within, "", ""), "no green box");
        Fails(Read(text, within, "p { background: green; height: 4px }", ""), "text overflows the green box");

        const string page = "Test passes if the background of the entire page is green and there is a blue box on the page.";
        var box = new VisualCheck("subject-box", Variant: "page-box", Color: "green", ColorA: "blue");
        Passes(Read(box, page, "html { background: green } body { background: blue }", ""), "green canvas, blue body");
        Passes(Read(box, page, "html { background: green } body { background: blue; color: white }", ""), "white text in the blue box");
        Fails(Read(box, page, "html { background: green } div { background: blue; height: 10px; width: 100px }",
            "<div></div><div style=\"margin: 20px 0 0 300px\"></div>"), "two blue boxes apart");
        Fails(Read(box, page, "body { background: blue }", ""), "the body's background propagates to the canvas");
        Fails(Read(box, page, "html { background: green }", ""), "no blue box");
        Fails(Read(box, page, "html { background: green } body { background: blue } div { background: white; height: 20px }", "<div></div>"),
            "a white area on the page");

        const string root = "The whole area of this page should be blue and only this text should be in a bright green box.";
        var lime = new VisualCheck("subject-box", Variant: "page-box", Color: "blue", ColorA: "lime", Mode: "text");
        const string rootCss = "html { background-color: blue } body { background-color: lime; margin: 100px }";
        Passes(Read(lime, root, rootCss, ""), "the instruction text on a lime box on a blue canvas");
        Fails(Read(lime, root, "body { background-color: lime; margin: 100px }", ""), "lime canvas");
        Fails(Read(lime, root, rootCss + " p { position: relative; top: 300px }", ""), "text outside the lime box");
    }

    [Test]
    public static void VisualRoute_StackWordAndSmallSquare()
    {
        const string stackSentence = "Test passes if there is a short blue box above a taller orange box below.";
        var stack = new VisualCheck("subject-box", Variant: "stack", Colors: ["blue", "orange"]);
        const string div = "<div></div>";
        const string two = "<div id=\"a\"></div><div id=\"b\"></div>";
        const string css = "div { width: 1in; margin-left: 2em } #a { background: blue; height: 30px } #b { background: orange; height: 1in }";
        Passes(Read(stack, stackSentence, css, two), "short blue on a taller orange");
        Fails(Read(stack, stackSentence, css.Replace("height: 30px", "height: 2in"), two), "blue taller than orange");
        Fails(Read(stack, stackSentence, css.Replace("#a { background: blue", "#a { background: orange")
            .Replace("#b { background: orange", "#b { background: blue"), two), "orange above blue");
        Fails(Read(stack, stackSentence, css + " #b { margin-top: 10px }", two), "the boxes do not touch");
        Fails(Read(stack, stackSentence, css.Replace("#a { background: blue; height: 30px }", "#a { height: 30px }"), two), "no blue box");
        var marked = stack with { Marker = true, Side = "left" };
        const string listCss = "div { width: 1in; margin-left: 2em } #a { background: blue; height: 30px; display: list-item } #b { background: orange; height: 1in }";
        Passes(Read(marked, stackSentence, listCss, two), "stack with a marker");
        Fails(Read(marked, stackSentence, css, two), "stack without a marker");

        const string wordSentence = "Test passes if there is the word \"PASS\" in orange inside a filled blue rectangle.";
        var word = new VisualCheck("subject-box", Variant: "word-in-box", Color: "blue", ColorA: "orange", Count: 4);
        const string wordCss = "div { background: blue; color: orange; font: bold 90px sans-serif; width: 300px; height: 150px; margin-left: 20px }";
        Passes(Read(word, wordSentence, wordCss, "<div>PASS</div>"), "PASS in orange on blue");
        Passes(Read(word, wordSentence, wordCss.Replace("bold 90px sans-serif", "100px serif"), "<div>PASS</div>"), "large serif letters with wide counters");
        Fails(Read(word, wordSentence, wordCss, "<div>P</div>"), "one letter does not span the box");
        Fails(Read(word, wordSentence, wordCss + " div { text-indent: 200px; overflow: visible }", "<div>PASS</div>"), "the word runs out of the box");
        Fails(Read(word, wordSentence, wordCss, "<div></div>"), "no word");
        Fails(Read(word, wordSentence, wordCss.Replace("color: orange", "color: white"), "<div>PASS</div>"), "white letters");
        Fails(Read(word, wordSentence, wordCss.Replace("background: blue;", ""), "<div>PASS</div>"), "no blue rectangle");

        const string squareSentence = "Test passes if there is one and only 1 small filled blue square.";
        var small = new VisualCheck("subject-box", Variant: "box", Mode: "filled", Span: "square", Edge: "small", Color: "blue");
        const string squareCss = "div { background: blue; width: 15px; height: 15px; margin-left: 20px }";
        Passes(Read(small, squareSentence, squareCss, div), "a 15px blue square");
        Fails(Read(small, squareSentence, squareCss.Replace("15px; height: 15px", "1in; height: 1in"), div), "a 1in square is not small");
        Fails(Read(small, squareSentence, squareCss, div + div.Replace("<div>", "<div style=\"margin-top: 5px\">")), "two squares");
    }

    [Test]
    public static void VisualRoute_OutlinePairAndOverlap()
    {
        const string sentence = "Test passes if there is a black outline closely surrounding the \"Filler Text\". That outline needs to be is the same size, style and color as the outline surrounding the blue box and there is no red visible on the page.";
        var pair = new VisualCheck("outline-pair", Color: "black");
        const string body = "<div id=\"parent\"><div id=\"test\">Filler text</div></div>";
        const string css = "body { background: white } #test { outline: red solid 15px; outline: inherit } " +
                           "#parent { outline: dotted; padding: 50px; border: 2px solid blue }";
        Passes(Read(pair, sentence, css, body), "the child inherits its parent's dotted outline");
        Fails(Read(pair, sentence, css.Replace("outline: inherit", "outline: none"), body), "the child has no outline");
        Fails(Read(pair, sentence, css.Replace("outline: red solid 15px; outline: inherit", "outline: red dotted 3px"), body), "a red outline");
        Fails(Read(pair, sentence, css.Replace("outline: red solid 15px; outline: inherit", "outline: black dotted 8px"), body), "a wider child outline");
        Fails(Read(pair, sentence, css.Replace("outline: red solid 15px; outline: inherit", "outline: black solid 3px"), body), "a solid child outline");
        Fails(Read(pair, sentence, css.Replace("#parent { outline: dotted;", "#parent { outline: dotted green;"), body), "green outlines, not black");
        var dotted = new VisualCheck("outline-pair", Shape: "dotted", Color: "green");
        const string greenCss = "#test { border: 3px solid blue; outline: red solid 10px; outline: inherit } " +
                                "#parent { outline: green dotted 10px; padding: 50px; border: 3px solid blue; margin: 12px }";
        Passes(Read(dotted, sentence, greenCss, body), "two dotted green outlines");
        Fails(Read(dotted, sentence, greenCss.Replace("green dotted 10px", "green solid 10px"), body), "solid, not dotted");

        const string overlapSentence = "Test passes if the \"Filler Text\" below is overlapped by the blue box.";
        var overlap = new VisualCheck("outline-overlap", Color: "blue");
        const string overlapBody = "<div>Filler Text<br><span>&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;</span></div>";
        // The overlap reading counts the columns where the outline's top edge cuts the filler
        // text's glyph ink, so the render must not depend on the OS's default face: on the macOS
        // runner the default sans left only 9 ink columns under the edge against the 10 required
        // (the Windows and Linux defaults clear it). Ahem paints every glyph as a solid em box
        // and the engine reads its metrics from the font's own hhea table, so the 8px outline
        // lands mid-glyph on the line above, on integer rows, on every platform. The font sits
        // on the body so the instruction paragraph above is integer-aligned too.
        FontRegistry.RegisterFile(Path.Combine(
            Lite.Conformance.Harness.ConformancePaths.Vendor, "wpt", "fonts", "Ahem.ttf"));
        const string overlapCss = "body { font: 16px Ahem } ";
        Passes(Read(overlap, overlapSentence, overlapCss + "span { outline: 8px solid blue }", overlapBody), "the outline overlaps the line above");
        Fails(Read(overlap, overlapSentence, overlapCss + "span { border: 8px solid white }", overlapBody), "no outline");
        Fails(Read(overlap, overlapSentence, overlapCss + "span { outline: 8px solid blue } div { line-height: 60px }", overlapBody), "the outline stays clear of the text");
    }
}
