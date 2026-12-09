using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The first line box's edges that inline layout records on its block container
/// (<see cref="LayoutNode.FirstLineEdges"/>): the band the floats leave the line (§9.5), the
/// content extent after 'text-align' / 'direction' (§16.2), and the line's top and baseline.
/// An 'outside' list marker (§12.5.1) reads them.</summary>
public static class LineEdgesTests
{
    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Attributes.TryGetValue("id", out var v) && v == id) return node;
        foreach (var child in node.Children)
            if (FindById(child, id) is { } hit) return hit;
        return null;
    }

    private static void Near(float expected, float actual) =>
        True(Math.Abs(expected - actual) < 0.01f, $"expected {expected}, got {actual}");

    private static LayoutNode Lay(string body)
    {
        FontRegistry.RegisterFile(Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" + body + "</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "Lite.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    [Test]
    public static void FirstLine_BesideAFloat_RecordsTheShortenedBandAndCentredContent()
    {
        // §9.5: the float shortens the first line box to [100, 400]; §16.2: 'center' moves the
        // 40px of content to the middle of that band, so it starts at 100 + (300 - 40) / 2.
        var root = Lay(
            "<div style='width:400px;font:20px/30px Ahem'>" +
            "<div style='float:left;width:100px;height:50px'></div>" +
            "<p id='p' style='margin:0;text-align:center'><span>X</span>X</p></div>");
        var p = FindById(root, "p")!;
        var e = p.FirstLineEdges;
        True(e.HasValue);
        Near(100f, e!.Value.BandLeft);
        Near(400f, e.Value.BandRight);
        Near(230f, e.Value.ContentLeft);
        Near(270f, e.Value.ContentRight);
        Near(0f, e.Value.Top);
        Near(30f, e.Value.Height);
        // Ahem's ascent is 0.8em; the 30px line-height adds 5px of half-leading above it.
        Near(21f, e.Value.Baseline);
    }

    [Test]
    public static void FirstLine_Rtl_RecordsContentAtTheRightEdge()
    {
        // §16.2: with 'direction: rtl' and the initial 'text-align' the line's content sits
        // against the right edge of the full-width band.
        var root = Lay(
            "<div id='d' style='width:400px;direction:rtl;font:20px/20px Ahem'><span>XX</span>X</div>");
        var e = FindById(root, "d")!.FirstLineEdges;
        True(e.HasValue);
        Near(0f, e!.Value.BandLeft);
        Near(400f, e.Value.BandRight);
        Near(340f, e.Value.ContentLeft);
        Near(400f, e.Value.ContentRight);
    }

    [Test]
    public static void FirstLine_InsideABlockChild_IsNotRecordedOnTheOuterContainer()
    {
        // The outer div's first line box belongs to its block child (§9.4.1), which records it.
        var root = Lay("<div id='o' style='width:400px;font:20px/20px Ahem'><div id='i'><span>X</span></div></div>");
        True(!FindById(root, "o")!.FirstLineEdges.HasValue, "outer div recorded a first line");
        True(FindById(root, "i")!.FirstLineEdges.HasValue);
    }
}
