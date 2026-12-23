using Lite;
using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;
using Lite.Models;
using Lite.Extensions;
using Lite.Layout;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The checks for conditions no reference page can draw accept what the case's sentence
/// describes and reject renders that break it (VisualChecks.Plain.cs).</summary>
public static class Css21PlainChecksTests
{
    private const string Sentence = "Test passes if it does.";

    private static WptRunner.Cat Judge(VisualCheck check, string css, string body, string sentence = Sentence)
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><html><head><style>{css}</style></head><body><p>{sentence}</p>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        using var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        return VisualChecks.Evaluate(check, new RenderSet(bitmap, null, null), page.Root, Sentence, "css/CSS2/x.xht").Cat;
    }

    private static void Expect(WptRunner.Cat wanted, WptRunner.Cat actual, string what) =>
        True(wanted == actual, $"{what}: {actual}, not {wanted}");

    [Test]
    public static void NothingBelow_AcceptsOnlyAnEmptyPage()
    {
        var check = new VisualCheck("nothing-below");
        Expect(WptRunner.Cat.Pass, Judge(check, "", "<div></div>"), "an empty box");
        Expect(WptRunner.Cat.Fail, Judge(check, "", "<div>inherit</div>"), "a word");
        Expect(WptRunner.Cat.Fail, Judge(check, "i{position:absolute;left:400px;top:300px;width:1px;height:1px;background:#fefefe}", "<i></i>"), "one faint pixel");
        True(Judge(check, "", "", sentence: "") != WptRunner.Cat.Pass, "a page without its instructions");
    }

    [Test]
    public static void OneCharacterBoxes_RejectSecondCharactersAndBrokenBoxes()
    {
        var check = new VisualCheck("one-character-boxes", Count: 3);
        const string css = "div{border:1px solid black;height:1.2em;padding-left:1em}";
        Expect(WptRunner.Cat.Pass, Judge(check, css, "<div></div><div>W</div><div>\uFFFD</div>"), "empty and single characters");
        Expect(WptRunner.Cat.Fail, Judge(check, css, "<div></div><div>W</div><div>WW</div>"), "two characters");
        Expect(WptRunner.Cat.Fail, Judge(check, css, "<div></div><div>W</div>"), "a missing box");
        Expect(WptRunner.Cat.Fail, Judge(check, css + "div+div{border-bottom:0}", "<div></div><div>W</div><div></div>"), "a missing side");
    }

    [Test]
    public static void HalfDottedBorder_NeedsAllFourSidesOnTheLeftHalf()
    {
        var check = new VisualCheck("half-dotted-border", ColorA: "black", ColorB: "green");
        WptRunner.Cat Half(string inner) => Judge(check, "#b{position:absolute;left:8px;top:60px;width:110px;height:100px;background:black}" +
            "#i{position:absolute;left:0;top:0;width:47px;height:90px;border:5px dotted green;" + inner + "}", "<div id=b><div id=i></div></div>");
        Expect(WptRunner.Cat.Pass, Half(""), "a dotted border on the left half");
        Expect(WptRunner.Cat.Fail, Half("border-style:solid"), "a solid border");
        Expect(WptRunner.Cat.Fail, Half("border-style:dashed"), "a dashed border");
        Expect(WptRunner.Cat.Fail, Half("border-color:red"), "another colour");
        Expect(WptRunner.Cat.Fail, Half("width:100px"), "a border around the whole box");
        Expect(WptRunner.Cat.Fail, Half("width:20px"), "a border around a quarter");
        Expect(WptRunner.Cat.Fail, Half("left:50px"), "the right half");
        foreach (var side in new[] { "top", "right", "bottom", "left" })
            Expect(WptRunner.Cat.Fail, Half($"border-{side}-color:transparent"), $"no {side} side");
        Expect(WptRunner.Cat.Fail, Half("background:navy"), "a painted inside");
    }

    [Test]
    public static void OutlineAround_ReadsAWholeRingAtTheViewportEdge()
    {
        // outline-020: a justified line ends at the content edge, so its last word's outline ends
        // exactly at the viewport's. A ring the edge cuts is still not judged.
        var check = new VisualCheck("outline-around", ColorA: "orange", ColorB: "blue", Count: 1);
        WptRunner.Cat Ring(int left) => Judge(check, $"i{{position:absolute;left:{left}px;top:100px;width:80px;height:20px;background:blue;outline:8px solid orange}}", "<i></i>");
        Expect(WptRunner.Cat.Pass, Ring(300), "a ring inside the page");
        Expect(WptRunner.Cat.Pass, Ring(712), "a ring that ends at the edge");
        Expect(WptRunner.Cat.Unsupported, Ring(715), "a ring the edge cuts");
    }
}
