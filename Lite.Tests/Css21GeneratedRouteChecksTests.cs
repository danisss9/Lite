using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Batch 7 route lane R5: every generated-content/list/selector kind reads a passing
/// render and rejects deliberately broken renders of its own family (fail closed, no false
/// passes). The paint log is collected around the render, as the harness collects it.</summary>
public static class Css21GeneratedRouteChecksTests
{
    private static WptRunner.RunResult Render(VisualCheck check, string sentence, string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        Lite.Rendering.PaintLog.Begin();
        SkiaSharp.SKBitmap bitmap;
        List<Lite.Rendering.PaintLog.Entry> paint;
        try
        {
            bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        }
        finally
        {
            paint = Lite.Rendering.PaintLog.End();
        }
        return VisualChecks.Evaluate(check, new RenderSet(bitmap, null, null, paint), page.Root, sentence, "r5-test");
    }

    private static WptRunner.RunResult Read(VisualCheck check, string sentence, string css, string body) =>
        Render(check, sentence,
            $"<!DOCTYPE html><html><head><style>{css}</style></head><body><p>{sentence}</p>{body}</body></html>");

    private static void Passes(WptRunner.RunResult r, string what) => True(r.Passed, $"{what}: {r.Cat} {r.Detail}");

    private static void Fails(WptRunner.RunResult r, string what) =>
        True(r.Cat == WptRunner.Cat.Fail, $"{what} must fail, got {r.Cat}: {r.Detail}");

    private static void NotPassed(WptRunner.RunResult r, string what) => True(!r.Passed, $"{what} must not pass: {r.Detail}");

    [Test]
    public static void GeneratedRoute_PaintedExactReadsTheMarkerGlyphsExactly()
    {
        const string sentence = "Test passes if there is a lowercase letter 'i.' below.";
        var check = new VisualCheck("painted-exact", Needles: ["i."]);
        const string css = "body { margin-left: 50px } div { display: list-item; list-style-type: ";
        Passes(Read(check, sentence, css + "lower-roman }", "<div>&nbsp;</div>"), "lower-roman marker");
        Fails(Read(check, sentence, css + "upper-roman }", "<div>&nbsp;</div>"), "upper-roman marker (case is stated)");
        Fails(Read(check, sentence, css + "decimal }", "<div>&nbsp;</div>"), "decimal marker");
        Fails(Read(check, sentence, css + "lower-roman }", "<div>x</div>"), "an extra glyph after the marker");
        Fails(Read(check, sentence, css + "none }", "<div>&nbsp;</div>"), "no marker");
        // A glyph the face lacks paints the missing-glyph box, not the letter.
        var georgian = new VisualCheck("painted-exact", Needles: ["ა."]);
        NotPassed(Read(georgian, sentence, "div { font-family: Ahem }", "<div>ა.</div>"), "a missing-glyph box");
        // Several alternatives, each complete.
        var either = new VisualCheck("painted-exact", Needles: ["Filler Text", "GENERATED"]);
        const string only = "Test passes if only the words \"Filler Text\" or the word \"GENERATED\" appear below.";
        Passes(Read(either, only, "", "<div>Filler Text</div>"), "the element's own text");
        Fails(Read(either, only, "div:before { content: 'GENERATED' }", "<div>Filler Text</div>"), "both texts");
        Fails(Read(either, only, "", "<div>Filler</div>"), "a partial text");
    }

    [Test]
    public static void GeneratedRoute_PaintedExactBoxAndDigitVariants()
    {
        const string emptySentence = "Test passes if box below is empty.";
        var empty = new VisualCheck("painted-exact", Needles: [""], Shape: "box");
        const string box = "div { border: 2px solid black; height: 30px }";
        Passes(Read(empty, emptySentence, box, "<div></div>"), "an empty box");
        Fails(Read(empty, emptySentence, box + " div:before { content: 'Q' }", "<div></div>"), "a letter in the box");
        Fails(Read(empty, emptySentence, "", "<div></div>"), "no box at all");
        var squares = new VisualCheck("painted-exact", Needles: ["■ ■.■"], Shape: "box");
        const string squareSentence = "Test passes if there are squares \"■\" and \"■.■\" in the box below.";
        Passes(Read(squares, squareSentence, "#b { border: 2px solid black }",
            "<div id=b><div>■</div><div>■.■</div></div>"), "the stated squares");
        Fails(Read(squares, squareSentence, "#b { border: 2px solid black }",
            "<div id=b><div>1</div><div>1.1</div></div>"), "decimal counters");
        const string order = "ul, li { margin: 0; padding: 0 } li { list-style: inside decimal } li:before { content: '2' } li:after { content: '4' }";
        const string ascending = "The numbers [1, 2, 3, 4] below must be in ascending order.";
        var digits = new VisualCheck("painted-exact", Needles: ["1234"], Variant: "digits");
        Passes(Read(digits, ascending, order, "<ul><li>3</li></ul>"), "1 2 3 4");
        Fails(Read(digits, ascending, order.Replace("'2'", "'5'"), "<ul><li>3</li></ul>"), "1 5 3 4");
        Fails(Read(digits, ascending, order.Replace("inside decimal", "none"), "<ul><li>3</li></ul>"), "no marker number");
    }

    [Test]
    public static void GeneratedRoute_PaintedExactAboveReadsOneLineAboveTheInstructions()
    {
        const string said = "Test passes if there is a sentence above which says \"The test has passed.\"";
        var above = new VisualCheck("painted-exact", Needles: ["The test has passed."], Variant: "above");
        WptRunner.RunResult ReadAbove(string before) =>
            Render(above, said, $"<!DOCTYPE html><html><body>{before}<p>{said}</p></body></html>");
        Passes(ReadAbove("<div>The test has</div><div>The test has passed.</div>"), "one line says it");
        Fails(ReadAbove("<div>The test has</div>"), "no line says it");
        Fails(ReadAbove("<div>The test has failed.</div>"), "another sentence");
    }

    [Test]
    public static void GeneratedRoute_MarkerTextMatchPairsEachMarkerWithItsItem()
    {
        const string sentence = "Test passes if the numbering in the two columns is the same.";
        var check = new VisualCheck("marker-text-match");
        const string css = "ol { list-style-type: lower-alpha; padding-left: 8em }";
        Passes(Read(check, sentence, css, "<ol><li>a</li><li>b</li><li>c</li></ol>"), "a b c");
        Fails(Read(check, sentence, css, "<ol><li>a</li><li>c</li><li>c</li></ol>"), "the second item reads c");
        Fails(Read(check, sentence, css.Replace("lower-alpha", "decimal"), "<ol><li>a</li><li>b</li></ol>"), "decimal markers");
        Fails(Read(check, sentence, css.Replace("lower-alpha", "none"), "<ol><li>a</li><li>b</li></ol>"), "no markers");
        NotPassed(Read(check, sentence, css, "<ol><li>a</li></ol>"), "one item is not two columns");
    }

    [Test]
    public static void GeneratedRoute_MarkerLeftReadsTheNumberOrItsAbsence()
    {
        var number = new VisualCheck("marker-left", Variant: "number");
        const string sentence = "Test passes if there is a number on the left side of the words \"Filler Text\".";
        const string css = "body { margin: 50px } div { display: list-item; list-style-type: ";
        Passes(Read(number, sentence, css + "decimal }", "<div>Filler Text</div>"), "decimal marker");
        Fails(Read(number, sentence, css + "disc }", "<div>Filler Text</div>"), "a disc is not a number");
        Fails(Read(number, sentence, css + "lower-alpha }", "<div>Filler Text</div>"), "a letter is not a number");
        Fails(Read(number, sentence, css + "none }", "<div>Filler Text</div>"), "no marker");
        var none = new VisualCheck("marker-left", Variant: "none");
        const string sentence2 = "Test passes if there is no character or bullet to the left of the text \"Filler Text\".";
        Passes(Read(none, sentence2, css + "none }", "<div>Filler Text</div>"), "no marker");
        Fails(Read(none, sentence2, css + "square }", "<div>Filler Text</div>"), "a square bullet");
        Fails(Read(none, sentence2, css + "decimal }", "<div>Filler Text</div>"), "a number");
        Fails(Read(none, sentence2, css + "none } div:before { content: 'x ' }", "<div>Filler Text</div>"),
            "a generated character before the text");
    }

    [Test]
    public static void GeneratedRoute_MarkerAlignedNeedsTheStatedMarkersOnOneEdge()
    {
        const string sentence = "Test passes if the letter 'I' in the list below is either left or right aligned.";
        var check = new VisualCheck("marker-aligned", Needles: ["I.", "II.", "III."]);
        const string list = "<ol><li></li><li></li><li></li></ol>";
        Passes(Read(check, sentence, "ol { list-style-type: upper-roman }", list), "right-aligned roman markers");
        Fails(Read(check, sentence, "ol { list-style-type: decimal }", list), "decimal markers");
        Fails(Read(check, sentence, "ol { list-style-type: upper-roman } li:nth-child(2) { margin-left: 30px }", list),
            "the second marker pushed right");
    }

    [Test]
    public static void GeneratedRoute_BoxesTextMatchComparesTheTwoBoxes()
    {
        const string sentence = "Test passes if the characters in the blue box exactly match the characters in the orange box.";
        var check = new VisualCheck("boxes-text-match", ColorA: "blue", ColorB: "orange");
        const string css = "#a { border: solid blue } #b { border: solid orange }";
        Passes(Read(check, sentence, css, "<div id=a>\"one 'two'\"</div><div id=b>\"one 'two'\"</div>"), "same characters");
        Fails(Read(check, sentence, css, "<div id=a>\"one 'two\"</div><div id=b>\"one 'two'\"</div>"), "a missing quote");
        Fails(Read(check, sentence, "#a { border: solid blue }", "<div id=a>x</div><div>x</div>"), "no orange box");
    }

    [Test]
    public static void GeneratedRoute_MarkerBackgroundAndColouredMarker()
    {
        const string sentence = "Test passes if the text has a blue background and the marker has an orange background.";
        var check = new VisualCheck("marker-background", BoxColor: "blue", ColorB: "orange");
        const string css = "#o { background: orange; margin-left: 50px; padding-left: 30px } #o div { display: list-item; background: blue }";
        const string body = "<div id=o><div>This text should have a blue background</div></div>";
        Passes(Read(check, sentence, css, body), "the marker on the orange padding");
        Fails(Read(check, sentence, css.Replace("background: orange; ", ""), body), "the marker on white");
        Fails(Read(check, sentence, css.Replace("background: blue", "background: white"), body), "white item background");
        Fails(Read(check, sentence, css + " #o div { list-style-type: none }", body), "no marker");

        const string sentence2 = "Test passes if the \"Filler Text\" below is green and if there is a green marker bullet on its left-hand side.";
        var marker = new VisualCheck("text-color-marker", Color: "green");
        const string css2 = "div { color: green; display: list-item; margin-left: 2em }";
        Passes(Read(marker, sentence2, css2, "<div>Filler Text</div>"), "green text, green bullet");
        Fails(Read(marker, sentence2, css2 + " div { list-style-type: none }", "<div>Filler Text</div>"), "no bullet");
        Fails(Read(marker, sentence2, css2 + " div { color: blue }", "<div>Filler Text</div>"), "blue text and bullet");
        Fails(Read(marker, sentence2, css2 + " div { list-style-type: square }", "<div>Filler Text</div>"), "a square marker");
    }

    [Test]
    public static void GeneratedRoute_FillShapeAndPageBar()
    {
        var hollow = new VisualCheck("hollow-shape", Color: "green");
        const string hollowSentence = "Test passes if there is a hollow green box below.";
        Passes(Read(hollow, hollowSentence, "div { border: 3px solid green; height: 100px }", "<div></div>"), "a green ring");
        Fails(Read(hollow, hollowSentence, "div { background: green; height: 100px }", "<div></div>"), "a filled green box");
        Fails(Read(hollow, hollowSentence, "div { border: 3px solid blue; height: 100px }", "<div></div>"), "a blue ring");
        Fails(Read(hollow, hollowSentence, "div { border: 3px solid green; height: 100px }", "<div>x</div>"), "a letter inside");
        var filled = new VisualCheck("filled-shape", Shape: "square");
        const string filledSentence = "Test passes if there is a filled square below.";
        Passes(Read(filled, filledSentence, "div { background: black; width: 1in; height: 0.5in }", "<div></div><div></div>"),
            "two halves make a square");
        Fails(Read(filled, filledSentence, "div { background: black; width: 1in; height: 0.5in }", "<div></div>"), "a half");
        Fails(Read(filled, filledSentence, "div { border: 3px solid black; width: 1in; height: 1in }", "<div></div>"), "a ring");
        var bar = new VisualCheck("page-bar", Color: "green");
        const string barSentence = "Test passes if there is a green bar across the page and no red.";
        Passes(Read(bar, barSentence, "form { background: green }", "<form><p>&nbsp;</p></form>"), "a full-width bar");
        Fails(Read(bar, barSentence, "form { background: red }", "<form><p>&nbsp;</p></form>"), "a red bar");
        Fails(Read(bar, barSentence, "form { background: green; width: 200px }", "<form><p>&nbsp;</p></form>"), "a short bar");
    }

    [Test]
    public static void GeneratedRoute_FigureLayoutReadsBulletsLettersAndTheBox()
    {
        const string sentence = "To pass, there must be a blue bullet (filled-in circle) to the left outside edge of a grey box. Also, …";
        var check = new VisualCheck("figure-layout", Needles:
        [
            "blue bullet outside-left grey box", "yellow bullet inside-left grey box", "yellow letter right-of yellow bullet",
            "blue letter below yellow bullet", "blue letter inside grey box",
        ]);
        const string css = "#test { background: silver; color: blue; display: list-item; font-size: 85px; margin: 100px }" +
                           " #test:before { color: yellow; content: 'T'; display: list-item; list-style-position: inside }";
        Passes(Read(check, sentence, css, "<div id=test>T</div>"), "the stated arrangement");
        Fails(Read(check, sentence, css + " #test { list-style-type: none }", "<div id=test>T</div>"), "no blue bullet");
        Fails(Read(check, sentence, css + " #test:before { list-style-type: square }", "<div id=test>T</div>"), "a square yellow marker");
        Fails(Read(check, sentence, css.Replace("color: yellow", "color: blue"), "<div id=test>T</div>"), "a blue first line");
        Fails(Read(check, sentence, css + " #test:before { list-style-position: outside }", "<div id=test>T</div>"),
            "the yellow bullet outside the box");

        var simple = new VisualCheck("figure-layout", Needles: ["bullet right-of blue square"]);
        const string simpleSentence = "To pass, there must be a bullet (filled-in circle) to the right of a square.";
        const string css2 = "#test { color: navy; display: list-item; font-size: 85px; list-style-position: inside }" +
                            " #test div { background: blue; float: left; height: 100px; width: 100px }";
        Passes(Read(simple, simpleSentence, css2, "<div id=test><div>&nbsp;</div></div>"), "bullet beside the float");
        Fails(Read(simple, simpleSentence, css2 + " #test div { float: right }", "<div id=test><div>&nbsp;</div></div>"),
            "bullet left of the square");
        Fails(Read(simple, simpleSentence, css2 + " #test { list-style-type: square }", "<div id=test><div>&nbsp;</div></div>"),
            "a square marker is not a bullet");

        var inside = new VisualCheck("figure-layout", Needles: ["white bullet inside navy box"]);
        const string insideSentence = "There must be a navy rectangle below, with a white bullet inside.";
        // The navy is the list's box, not the item's: Lite does not show an inside marker on a
        // list item that has its own background (handed to TbG), so the item's box cannot carry it.
        const string css3 = "#box { width: 200px; height: 100px; margin: 20px 100px; background: navy }" +
                            " #box div { display: list-item; color: white; font-size: 40px; list-style-position: inside; margin-left: 20px }";
        Passes(Read(inside, insideSentence, css3, "<div id=box><div>&nbsp;</div></div>"), "a white bullet on navy");
        Fails(Read(inside, insideSentence, css3 + " #box div { color: navy }", "<div id=box><div>&nbsp;</div></div>"), "a navy bullet");
        Fails(Read(inside, insideSentence, css3 + " #box div { list-style-position: outside; margin-left: 0 }",
            "<div id=box><div>&nbsp;</div></div>"), "the bullet outside the box");
        Fails(Read(inside, insideSentence, css3 + " #box div { list-style-type: none }", "<div id=box><div>o</div></div>"),
            "a round letter is not a bullet");
    }

    [Test]
    public static void GeneratedRoute_NearTextColourAdmitsOnlyRoundingSteps()
    {
        const string sentence = "This should be green";
        var check = new VisualCheck("text-color", Color: "green", Anchor: "instruction", Variant: "near");
        Passes(Render(check, sentence, $"<!DOCTYPE html><html><body><p style='color: rgb(0, 127, 0)'>{sentence}</p></body></html>"),
            "one step off green");
        Fails(Render(check, sentence, $"<!DOCTYPE html><html><body><p style='color: rgb(0, 100, 0)'>{sentence}</p></body></html>"),
            "dark green");
        Fails(Render(check, sentence, $"<!DOCTYPE html><html><body><p style='color: red'>{sentence}</p></body></html>"), "red");
        Fails(Render(check with { Variant = null }, sentence,
            $"<!DOCTYPE html><html><body><p style='color: rgb(0, 127, 0)'>{sentence}</p></body></html>"), "exact read without 'near'");
    }
}
