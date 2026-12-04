using Lite;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Flex layout (CSS Flexible Box Layout Module Level 1, with the Box Alignment keywords
/// its longhands take): line packing along the cross axis and item placement along the main
/// axis.</summary>
public static class FlexTests
{
    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Attributes.TryGetValue("id", out var value) && value == id) return node;
        foreach (var child in node.Children)
        {
            var found = FindById(child, id);
            if (found is not null) return found;
        }
        return null;
    }

    [Test]
    public static void AlignContentStart_PacksWrappedLinesAtTheCrossStart()
    {
        // Flexbox 1 §8.4 with Box Alignment 3 §4.1: 'align-content: start' packs a wrapping flex
        // container's lines against its cross-start edge and leaves each line its own size; the
        // initial 'stretch' grows them to fill the container instead. A 30px-wide container holds
        // an item 14px wide and 12px tall and a second one too wide for that line: the second line
        // starts 12px down, not at a stretched 17.5. The declaration comes from a stylesheet rule:
        // AngleSharp.Css 1.0 has no grammar for the keyword and drops the whole declaration, so
        // the cascade reads it from the rule's source.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>" +
            ".wrap { display: inline-flex; flex-wrap: wrap; align-content: start; width: 30px; height: 40px; border: 1px solid gray }" +
            ".a { width: 7px; height: 8px; border: 1px solid purple; margin: 1px 3px 1px 2px }" +
            ".b { width: 58px; height: 15px; border: 1px solid blue; margin-left: -30px; flex: 1 auto }" +
            "</style></head><body style='margin:0'>" +
            "<div class='wrap' id='wrap'><div class='a' id='a'></div><div class='b' id='b'></div></div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var wrap = FindById(page.Root, "wrap")!;
        var a = FindById(page.Root, "a")!;
        var b = FindById(page.Root, "b")!;
        var top = wrap.Box.ContentBox.Top;
        True(Math.Abs(a.Box.BorderBox.Top - top - 1f) < 0.5f,
            $"the first item sits on the first line, behind its 1px top margin: expected 1, got {a.Box.BorderBox.Top - top}");
        True(Math.Abs(b.Box.BorderBox.Top - top - 12f) < 0.5f,
            $"the second line follows the first item's 12px margin box: expected 12, got {b.Box.BorderBox.Top - top}");
        True(Math.Abs(b.Box.BorderBox.Left - wrap.Box.ContentBox.Left + 30f) < 0.5f && Math.Abs(b.Box.BorderBox.Width - 60f) < 0.5f,
            $"the second item keeps its 60px border box and -30px margin, got {b.Box.BorderBox.Width} at {b.Box.BorderBox.Left - wrap.Box.ContentBox.Left}");
    }
    [Test]
    public static void AlignContentStart_ReachesAnElementStylingResolvesAgain()
    {
        // The same declaration, for an element the parse-time cascade never styled, or does not
        // keep styling. A node script creates is styled when it is inserted, and a class change
        // restyles a parsed one, from the engine's rule table — built from AngleSharp's serialized
        // declarations, which had dropped 'align-content: start'. The retraction of the previous
        // pass then found nothing to put back and the container fell to the initial 'stretch': its
        // second line started at the stretched 17.5 instead of 12. The reference of
        // floats-wrap-bfc-with-margin-001 builds its flex mock-ups from an onload script, so every
        // wrapped row of it moved.
        const string sheet = "<style>" +
            ".wrap { display: inline-flex; flex-wrap: wrap; align-content: start; width: 30px; height: 40px; border: 1px solid gray }" +
            ".a { width: 7px; height: 8px; border: 1px solid purple; margin: 1px 3px 1px 2px }" +
            ".b { width: 58px; height: 15px; border: 1px solid blue; margin-left: -30px; flex: 1 auto }" +
            "</style>";
        float SecondLineTop(string script, string body)
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><html><head>" + sheet + script + "</head><body style='margin:0' onload='go()'>" + body +
                "</body></html>", isSrcdoc: true, "http://test/", 800, 600);
            BoxEngine.Layout(page.Root, 800, 600);
            var wrap = FindById(page.Root, "wrap") ?? throw new InvalidOperationException("no #wrap");
            var b = FindById(page.Root, "b") ?? throw new InvalidOperationException("no #b");
            return b.Box.BorderBox.Top - wrap.Box.ContentBox.Top;
        }
        // Built by script at load, as the reference page does.
        var built = SecondLineTop(
            "<script>function go() {" +
            "var w = document.createElement('div'); w.className = 'wrap'; w.id = 'wrap'; document.body.appendChild(w);" +
            "var a = document.createElement('div'); a.className = 'a'; w.appendChild(a);" +
            "var b = document.createElement('div'); b.className = 'b'; b.id = 'b'; w.appendChild(b); }</script>", "");
        True(Math.Abs(built - 12f) < 0.5f,
            $"a script-built container packs its lines at the cross-start edge (second line at 12), got {built}");
        // Parsed, then resolved again by a class change.
        var restyled = SecondLineTop(
            "<script>function go() { var w = document.getElementById('wrap'); w.classList.add('x'); w.classList.remove('x'); }</script>",
            "<div class='wrap' id='wrap'><div class='a'></div><div class='b' id='b'></div></div>");
        True(Math.Abs(restyled - 12f) < 0.5f,
            $"a class change re-resolves the container and keeps 'align-content: start' (second line at 12), got {restyled}");
    }
    [Test]
    public static void ReversedLine_PlacesEachItemAfterThePreviousOuterBox()
    {
        // Flexbox 1 §9.5: a reversed line's items are laid from the main-end edge, each after the
        // previous item's outer box (14px, then 16px: a 5px margin, a 1px border, 9px and 1px).
        // The cursor used to step back by the item just placed, which only works while every item
        // is as wide — the item after the 14px box landed 2px inside where that box's margin box
        // ended — and justify-content's spacing was subtracted from the step instead of added.
        const string first = "<div id='first' style='width:7px;height:8px;border:1px solid purple;margin:1px 3px 1px 2px'></div>";
        const string second = "<div id='second' style='width:9px;height:15px;border:1px solid blue;margin-left:5px'></div>";
        (float FirstLeft, float SecondLeft, float SecondRight) Lay(int containerWidth, string extra)
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><html><head><style>.row { display: inline-flex; flex-direction: row-reverse; height: 40px; border: 1px solid gray }</style></head>" +
                $"<body style='margin:0'><div class='row' id='row' style='width:{containerWidth}px;{extra}'>{first}{second}</div></body></html>",
                isSrcdoc: true, "http://test/", 800, 600);
            BoxEngine.Layout(page.Root, 800, 600);
            var box = FindById(page.Root, "row")!.Box.ContentBox;
            var a = FindById(page.Root, "first")!.Box.BorderBox;
            var b = FindById(page.Root, "second")!.Box.BorderBox;
            return (a.Left - box.Left, b.Left - box.Left, b.Right - box.Left);
        }
        var exact = Lay(30, "");
        True(Math.Abs(exact.FirstLeft - 18f) < 0.5f,
            $"the first item's margin box is flush with the right edge (border box from 18), got {exact.FirstLeft}");
        True(Math.Abs(exact.SecondLeft - 5f) < 0.5f && Math.Abs(exact.SecondRight - 16f) < 0.5f,
            $"a 14px box and a 16px one fill 30px from the right: the second spans 5..16, got {exact.SecondLeft}..{exact.SecondRight}");
        var between = Lay(50, "justify-content: space-between");
        True(Math.Abs(between.FirstLeft - 38f) < 0.5f,
            $"space-between: the first item keeps the right edge (border box from 38), got {between.FirstLeft}");
        True(Math.Abs(between.SecondLeft - 5f) < 0.5f && Math.Abs(between.SecondRight - 16f) < 0.5f,
            $"space-between: the second item takes the left edge and spans 5..16, got {between.SecondLeft}..{between.SecondRight}");
    }
    [Test]
    public static void RowFlowsFromTheDirectionsStartEdge()
    {
        // Flexbox 1 §5.1 with CSS Writing Modes 3 §7.2: a row's main axis is the container's
        // inline axis, laid from its start edge — the right edge under 'direction: rtl'.
        // 'row-reverse' turns the axis around, so under rtl the two cancel and the line runs left
        // to right again. The engine started every row at the left edge unless it was reversed:
        // an rtl container's items came out in mirror order, and an rtl row-reverse line ran the
        // wrong way. The items are 14px and 16px wide outside (a 5px margin, a 1px border, 9px
        // and 1px), and fill the 30px line.
        const string first = "<div id='first' style='width:7px;height:8px;border:1px solid purple;margin:1px 3px 1px 2px'></div>";
        const string second = "<div id='second' style='width:9px;height:15px;border:1px solid blue;margin-left:5px'></div>";
        (float FirstLeft, float SecondLeft, float SecondRight) Lay(string direction, string flexDirection)
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><html><body style='margin:0'>" +
                $"<div style='direction:{direction}'><div id='row' " +
                $"style='display:inline-flex;flex-direction:{flexDirection};width:30px;height:40px;border:1px solid gray'>{first}{second}</div></div>" +
                "</body></html>",
                isSrcdoc: true, "http://test/", 800, 600);
            BoxEngine.Layout(page.Root, 800, 600);
            var box = FindById(page.Root, "row")!.Box.ContentBox;
            var a = FindById(page.Root, "first")!.Box.BorderBox;
            var b = FindById(page.Root, "second")!.Box.BorderBox;
            return (a.Left - box.Left, b.Left - box.Left, b.Right - box.Left);
        }
        var ltr = Lay("ltr", "row");
        True(Math.Abs(ltr.FirstLeft - 2f) < 0.5f && Math.Abs(ltr.SecondLeft - 19f) < 0.5f && Math.Abs(ltr.SecondRight - 30f) < 0.5f,
            $"ltr row: 2..11 then 19..30, got {ltr.FirstLeft}, {ltr.SecondLeft}..{ltr.SecondRight}");
        var rtl = Lay("rtl", "row");
        True(Math.Abs(rtl.FirstLeft - 18f) < 0.5f && Math.Abs(rtl.SecondLeft - 5f) < 0.5f && Math.Abs(rtl.SecondRight - 16f) < 0.5f,
            $"rtl row: 18..27 then 5..16, got {rtl.FirstLeft}, {rtl.SecondLeft}..{rtl.SecondRight}");
        var ltrReverse = Lay("ltr", "row-reverse");
        True(Math.Abs(ltrReverse.FirstLeft - 18f) < 0.5f && Math.Abs(ltrReverse.SecondLeft - 5f) < 0.5f,
            $"ltr row-reverse: 18 then 5, got {ltrReverse.FirstLeft}, {ltrReverse.SecondLeft}");
        var rtlReverse = Lay("rtl", "row-reverse");
        True(Math.Abs(rtlReverse.FirstLeft - 2f) < 0.5f && Math.Abs(rtlReverse.SecondLeft - 19f) < 0.5f,
            $"rtl row-reverse: 2 then 19, got {rtlReverse.FirstLeft}, {rtlReverse.SecondLeft}");
    }
}
