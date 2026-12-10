using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Batch 7 route lane R4: every flow kind (and every widened flow reading) passes a
/// correct render and rejects deliberately broken renders of its own family (fail closed, no
/// false passes).</summary>
public static class Css21FlowRouteChecksTests
{
    private static WptRunner.RunResult Read(VisualCheck check, string sentence, string css, string body)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>{css}</style></head><body><p>{sentence}</p>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        return VisualChecks.Evaluate(check, new RenderSet(bitmap, null, null), page.Root, sentence, "r4-test");
    }

    private static void Passes(WptRunner.RunResult r, string what) => True(r.Passed, $"{what}: {r.Detail}");

    private static void NotPassed(WptRunner.RunResult r, string what) => True(!r.Passed, $"{what} must not pass: {r.Detail}");

    [Test]
    public static void FlowRoute_EdgeBoxReadsTheStatedPageEdge()
    {
        const string sentence = "Test passes if there is a box at the top of the page.";
        var top = new VisualCheck("edge-box", Edge: "top");
        const string css = "p { margin-top: 1.5in } div { background: green; position: absolute; width: 100px; height: 40px; top: 0 }";
        Passes(Read(top, sentence, css, "<div></div>"), "box at the top");
        NotPassed(Read(top, sentence, css.Replace("top: 0", "top: auto"), "<div></div>"), "box at its static position");
        NotPassed(Read(top, sentence, css.Replace("background: green;", ""), "<div></div>"), "no box painted");
        NotPassed(Read(top, sentence, css, "<div></div><div style='top: 300px'></div>"), "two boxes");
        var bottom = new VisualCheck("edge-box", Edge: "bottom", Color: "green", Shape: "stripe");
        const string stripe = "div { background: green; position: absolute; bottom: 0; display: inline }";
        Passes(Read(bottom, "Test passes if there is a green stripe at the bottom of the page.", stripe, "<div>Filler Text</div>"),
            "stripe at the bottom");
        NotPassed(Read(bottom, "Test passes if there is a green stripe at the bottom of the page.", stripe.Replace("bottom: 0", "top: 300px"),
            "<div>Filler Text</div>"), "stripe above the bottom");
        NotPassed(Read(bottom with { Color = "blue" }, "Test passes if there is a blue stripe at the bottom of the page.", stripe,
            "<div>Filler Text</div>"), "stripe of another colour");
        var right = new VisualCheck("edge-box", Edge: "right", Variant: "side");
        const string floated = "div { background: green; float: right; width: 1in; height: 1in }";
        Passes(Read(right, "Test passes if there is a box on the right side of the page.", floated, "<div></div>"), "float on the right");
        NotPassed(Read(right, "Test passes if there is a box on the right side of the page.", floated.Replace("right", "none"), "<div></div>"),
            "unfloated box on the left");
    }

    [Test]
    public static void FlowRoute_EdgeBoxReadsTheMarkerBullet()
    {
        const string sentence = "Test passes if there is a box at the bottom of the page and there is a marker bullet on the left-hand side of the box.";
        var check = new VisualCheck("edge-box", Edge: "bottom", Bullet: "left");
        const string css = "body { margin-left: 1em } div { background: green; position: absolute; bottom: 0; display: list-item; width: 1in; height: 1in }";
        Passes(Read(check, sentence, css, "<div></div>"), "outside marker on the left");
        NotPassed(Read(check, sentence, css + " div { list-style: none }", "<div></div>"), "no marker");
        NotPassed(Read(check, sentence, css + " div { list-style-position: inside }", "<div></div>"), "marker inside the box");
        var inside = new VisualCheck("edge-box", Edge: "left", Variant: "side", Bullet: "inside");
        const string css2 = "div { background: green; position: absolute; left: 0; display: list-item; list-style-position: inside; width: 1in; height: 1in }";
        const string s2 = "Test passes if there is a box at the left side of the page and there is a marker bullet inside the box.";
        Passes(Read(inside, s2, css2, "<div></div>"), "inside marker");
        NotPassed(Read(inside, s2, css2 + " div { list-style: none }", "<div></div>"), "no marker inside");
        // box-generation-003: the marker sits on the page's background, not the box's.
        var blue = new VisualCheck("edge-box", Color: "blue", Bullet: "left");
        const string s3 = "Test passes if there is a marker to the left of the \"Filler Text\" and the marker does not have a blue background.";
        const string css3 = "body { margin-left: 50px } div { background: blue; display: list-item }";
        Passes(Read(blue, s3, css3, "<div>Filler Text</div>"), "marker on the page background");
        NotPassed(Read(blue, s3, css3 + " div { margin-left: -40px; padding-left: 40px }", "<div>Filler Text</div>"),
            "marker on the box's blue background");
        NotPassed(Read(blue, s3, css3 + " div { list-style-position: inside }", "<div>Filler Text</div>"), "marker inside the blue box");
        // clear-applies-to-010: the cleared box sits below the floated instructions.
        var below = new VisualCheck("edge-box", Edge: "below", Color: "blue", Shape: "square", Mode: "filled", Bullet: "left");
        const string s4 = "Test passes if there is a filled blue square below this text and a marker bullet on its left-hand side.";
        const string css4 = "body { margin-left: 2em } p { float: left } div { background: blue; color: blue; display: list-item; clear: both; width: 1in; height: 1in }";
        Passes(Read(below, s4, css4, "<div>L</div>"), "cleared square");
        NotPassed(Read(below, s4, css4.Replace("clear: both;", ""), "<div>L</div>"), "uncleared square beside the float");
    }

    [Test]
    public static void FlowRoute_BoxRelationReadsFillBelowAndAbove()
    {
        const string s1 = "Test passes if the blue box fills the entire area of the orange box.";
        var fills = new VisualCheck("box-relation", ColorA: "blue", ColorB: "orange", Relation: "fills");
        const string css1 = "#wrapper { border: 3px solid orange } #div1 { background: blue; left: 1in; top: 1in; position: static }";
        const string body = "<div id=wrapper><div id=div1>Filler Text</div></div>";
        Passes(Read(fills, s1, css1, body), "static box fills its wrapper");
        NotPassed(Read(fills, s1, css1.Replace("static", "relative"), body), "relatively offset box");
        NotPassed(Read(fills, s1, css1 + " #div1 { margin: 0 20px }", body), "box narrower than the wrapper");
        NotPassed(Read(fills, s1, css1.Replace("background: blue;", ""), body), "no blue box");
        const string s2 = "Test passes if the blue box is completely shifted below the orange box.";
        var below = new VisualCheck("box-relation", ColorA: "blue", ColorB: "orange", Relation: "below");
        Passes(Read(below, s2, css1.Replace("static", "relative"), body), "relative offset below the wrapper");
        NotPassed(Read(below, s2, css1, body), "static box inside the wrapper");
        NotPassed(Read(below, s2, css1.Replace("static", "relative").Replace("top: 1in", "top: 10px"), body), "offset too small");
        const string s3 = "Test passes if there is a green box above a blue box below.";
        var above = new VisualCheck("box-relation", ColorA: "green", ColorB: "blue", Relation: "above");
        const string css3 = "div { background: green; width: 1in } div div { height: 1in } #div1 { visibility: hidden } #div2 { background: blue }";
        const string body3 = "<div><div id=div1>FAIL</div><div id=div2></div></div>";
        Passes(Read(above, s3, css3, body3), "hidden box leaves its space");
        NotPassed(Read(above, s3, css3.Replace("visibility: hidden", "display: none"), body3), "no green box at all");
        NotPassed(Read(above, s3, css3 + " #div2 { position: relative; top: -1in }", body3), "blue box over the green");
    }

    [Test]
    public static void FlowRoute_ColorBandsReadsTheBorderedInterior()
    {
        const string sentence = "The following square should contain exactly two bands, one yellow, one lime, with no red visible.";
        var check = new VisualCheck("color-bands", Colors: ["yellow", "lime"]);
        const string css = "table { border-spacing: 0; font-size: 50px; border: solid; background: red } td { padding: 0; width: 1em } " +
                           ".a { background: yellow; height: 1em } .b { background: lime; height: 1em }";
        string Table(string cell) => $"<table><tr><td>{cell}</td><td>{cell}</td></tr></table>";
        Passes(Read(check, sentence, css, Table("<div class=a></div><div class=b></div>")), "yellow over lime");
        NotPassed(Read(check, sentence, css, Table("<div class=a style='margin-bottom: 1em'></div><div class=b></div>")),
            "a red band between them");
        NotPassed(Read(check, sentence, css, Table("<div class=a style='height: 2em'></div>")), "only yellow");
        NotPassed(Read(check, sentence, css + " .c { background: orange; height: 1em }",
            Table("<div class=a></div><div class=c></div><div class=b></div>")), "a third band");
        NotPassed(Read(check, sentence, css, "<table><tr><td><div class=a></div><div class=b></div></td>" +
            "<td><div class=b></div><div class=a></div></td></tr></table>"), "columns that disagree");
    }

    [Test]
    public static void FlowRoute_SameWidthCenteredReadsBothBoxes()
    {
        const string sentence = "Test passes if the blue and orange boxes below are the same width, and they are horizontally centered inside the black box.";
        var check = new VisualCheck("same-width-corner", ColorB: "orange", Variant: "centered");
        const string css = "#div1 { border: solid black; height: 2in; width: 2in } .b { background: blue; width: 15px; height: 15px; margin: 0 auto } " +
                           ".o { background: orange; width: 15px; height: 15px; margin: 0 auto }";
        const string body = "<div id=div1><div class=b></div><div class=o></div></div>";
        Passes(Read(check, sentence, css, body), "both centred");
        NotPassed(Read(check, sentence, css.Replace(".b { background: blue; width: 15px; height: 15px; margin: 0 auto }",
            ".b { background: blue; width: 15px; height: 15px; margin: 0 }"), body), "blue box on the left");
        NotPassed(Read(check, sentence, css + " .o { width: 30px }", body), "orange box wider");
    }

    [Test]
    public static void FlowRoute_LinesSpacedReadsMarkerPositionsAndRings()
    {
        const string s1 = "Test passes if there is space between the blue and orange lines below and there is a marker bullet between the blue and orange lines.";
        var between = new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange", Marker: true, Bullet: "between");
        const string css1 = "div { height: 200px; width: 200px } #div1 { border-left: 10px solid blue } div div { border-left: 10px solid orange; display: list-item; margin-left: 50px }";
        Passes(Read(between, s1, css1, "<div id=div1><div></div></div>"), "marker between the lines");
        NotPassed(Read(between, s1, css1.Replace("margin-left: 50px", "margin-left: 0"), "<div id=div1><div></div></div>"), "no margin");
        NotPassed(Read(between, s1, css1 + " div div { list-style: none }", "<div id=div1><div></div></div>"), "no marker");
        const string s2 = "Test passes if there is space between the blue and orange lines below and there is a marker bullet to the left-hand side of the orange line.";
        var leftOfB = new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange", Marker: true, Bullet: "left-of-b");
        const string css2 = "div { height: 200px; width: 200px } #div1 { border-top: 10px solid blue; margin-left: 50px } div div { border-top: 10px solid orange; display: list-item; margin-top: 50px }";
        Passes(Read(leftOfB, s2, css2, "<div id=div1><div></div></div>"), "marker left of the orange line");
        NotPassed(Read(leftOfB, s2, css2 + " div div { list-style: none }", "<div id=div1><div></div></div>"), "no marker");
        NotPassed(Read(leftOfB, s2, css2.Replace("margin-top: 50px", "margin-top: 0"), "<div id=div1><div></div></div>"), "no margin");
        // Four-sided rings (padding-applies-to-008, margin-applies-to-010).
        const string s3 = "Test passes if there is space between the blue and orange lines on all four sides.";
        var rings = new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange", Variant: "rings");
        const string css3 = "p { margin-bottom: 100px } div { display: inline } #div1 { border: 10px solid blue; padding: 50px } div div { border: 10px solid orange }";
        Passes(Read(rings, s3, css3, "<div id=div1><div>Filler Text</div></div>"), "inline rings with padding");
        NotPassed(Read(rings, s3, css3.Replace("padding: 50px", "padding: 0"), "<div id=div1><div>Filler Text</div></div>"), "no padding");
        NotPassed(Read(rings, s3, css3.Replace("padding: 50px", "padding: 50px 0"), "<div id=div1><div>Filler Text</div></div>"),
            "padding on two sides only");
        const string s4 = "Test passes if there is space between the blue and orange lines below and there is a marker bullet on the left-hand side of the orange box.";
        var ringMarker = new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange", Marker: true, Bullet: "left-of-b");
        const string css4 = "#wrapper { border: 10px solid blue; position: absolute } #test { border: 10px solid orange; display: list-item; height: 200px; width: 200px; margin: 50px }";
        Passes(Read(ringMarker, s4, css4, "<div id=wrapper><div id=test></div></div>"), "ring marker between the rings");
        NotPassed(Read(ringMarker, s4, css4.Replace("margin: 50px", "margin: 0"), "<div id=wrapper><div id=test></div></div>"), "no margin");
        NotPassed(Read(ringMarker, s4, css4 + " #test { list-style: none }", "<div id=wrapper><div id=test></div></div>"), "no marker");
    }
}
