using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §8.5.3 border styles: the initial style is none (used width 0), and
/// 'inherit' takes the parent's style.</summary>
public static class BorderStyleTests
{
    [Test]
    public static void UnstyledSides_HaveNoBorder_AndInheritTakesTheParentStyle()
    {
        // border-left-002: 'border-left: dashed; border-width: 5px' is a left border only.
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>#a{border-left:dashed;border-width:5px}" +
            " body{border-top-style:dotted;border-top-width:0} #b{border-top-style:inherit;border-top-width:10px}</style>" +
            "<div id=\"a\">x</div><div id=\"b\">y</div>", isSrcdoc: true, "http://test/", 800, 600);
        LayoutNode? Find(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(f => f is not null);
        var a = Find(page.Root, "a")!;
        var b = Find(page.Root, "b")!;
        var w = a.GetBorderWidth();
        if (w.Left != 5f || w.Top != 0f || w.Right != 0f || w.Bottom != 0f)
            throw new Exception($"only the left side may have width, got {w.Top},{w.Right},{w.Bottom},{w.Left}");
        if (b.GetBorderStyleTop() != BorderStyle.Dotted) throw new Exception($"inherit must take dotted, got {b.GetBorderStyleTop()}");
    }

    [Test]
    public static void GrooveAndRidge_WithDefaultBlackColor_DifferFromSolid()
    {
        // CSS 2.1 §8.5.3: groove and ridge borders with the default black color must shade
        // their two bevel halves differently so they do not collapse into a solid black border
        // (groove-default.html, ridge-default.html).
        static SkiaSharp.SKBitmap Render(string borderStyle)
        {
            var page = Parser.ParseChildPage(
                $"<!DOCTYPE html><style>body{{margin:0}} div{{width:60px;height:60px;border:10px {borderStyle}}}</style><div></div>",
                isSrcdoc: true, "http://test/", 120, 120);
            BoxEngine.Layout(page.Root, 120, 120);
            return Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        }

        using var groove = Render("groove");
        using var ridge = Render("ridge");
        // Top border spans y=[0..10), outer half at y=2, inner half at y=7 (mid-x=40).
        var gOuter = groove.GetPixel(40, 2);
        var gInner = groove.GetPixel(40, 7);
        var rOuter = ridge.GetPixel(40, 2);
        var rInner = ridge.GetPixel(40, 7);
        if (gOuter == gInner)
            throw new Exception($"groove top border halves must differ on default black, both were {gOuter}");
        if (rOuter == rInner)
            throw new Exception($"ridge top border halves must differ on default black, both were {rOuter}");
        if (gOuter == rOuter && gInner == rInner)
            throw new Exception("groove and ridge must invert their light/dark bevel halves");
    }

    [Test]
    public static void DoubleBorder_PaintsTwoCrispSubLinesWithAGap()
    {
        // CSS 2.1 §8.5.3: a 'double' border is two solid lines with a gap; the two lines and
        // the gap fill the declared width. The sub-lines must be crisp (each one row here),
        // not antialiased strokes whose fringes join the two halves into one grey band
        // (border-style-003/004/007/008 read the merged band as 'solid').
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>body{margin:0} div{width:40px;height:40px;margin-top:10px;border:9px double black}</style><div></div>",
            isSrcdoc: true, "http://test/", 100, 100);
        BoxEngine.Layout(page.Root, 100, 100);
        using var bitmap = Drawer.DrawToBitmap(100, 100, page.Root, new Viewport { ViewportHeight = 100 });
        // 9px top border over y=[10..19): 3px line, 3px gap, 3px line (integer thirds).
        if (bitmap.GetPixel(20, 10) != SkiaSharp.SKColors.Black || bitmap.GetPixel(20, 12) != SkiaSharp.SKColors.Black)
            throw new Exception("the outer sub-line of a 9px double border must be a 3px solid band");
        if (bitmap.GetPixel(20, 14) != SkiaSharp.SKColors.White)
            throw new Exception("the gap between the sub-lines must stay unpainted");
        if (bitmap.GetPixel(20, 16) != SkiaSharp.SKColors.Black || bitmap.GetPixel(20, 18) != SkiaSharp.SKColors.Black)
            throw new Exception("the inner sub-line of a 9px double border must be a 3px solid band");
    }

    [Test]
    public static void DottedBorder_UsesEqualDotAndGapLengths()
    {
        // CSS 2.1 §8.5.3: 'dotted' is a series of evenly spaced dots, the border width giving
        // their size. Browsers space them with a gap of the same length; a sparser cycle inks
        // only a third of the band and the side reads as no border at all (border-style-002/006).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>body{margin:0} div{width:60px;height:20px;border-top:4px dotted black}</style><div></div>",
            isSrcdoc: true, "http://test/", 100, 100);
        BoxEngine.Layout(page.Root, 100, 100);
        using var bitmap = Drawer.DrawToBitmap(100, 100, page.Root, new Viewport { ViewportHeight = 100 });
        // A 4px dot then a 4px gap: x=[0..3] inked, x=[4..7] clear, x=[8..11] inked.
        if (bitmap.GetPixel(0, 1) != SkiaSharp.SKColors.Black || bitmap.GetPixel(3, 1) != SkiaSharp.SKColors.Black)
            throw new Exception("a 4px dot must ink its four columns");
        if (bitmap.GetPixel(4, 1) != SkiaSharp.SKColors.White || bitmap.GetPixel(7, 1) != SkiaSharp.SKColors.White)
            throw new Exception("a 4px gap must follow each 4px dot");
        if (bitmap.GetPixel(8, 1) != SkiaSharp.SKColors.Black)
            throw new Exception("the next dot must start after one gap length");
    }

    [Test]
    public static void ClipRect_AppliesOnlyToAbsolutelyPositionedElements()
    {
        // CSS 2.1 §11.1.2: 'clip' applies only to absolutely positioned elements
        // (position: absolute or fixed). Non-positioned and relatively positioned boxes
        // must ignore clip: rect(...) (clip-non-absolute-001).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>" +
            "#s{clip:rect(10px,25px,50px,10px)}" +
            "#r{position:relative;clip:rect(10px,25px,50px,10px)}" +
            "#a{position:absolute;clip:rect(10px,25px,50px,10px)}" +
            "#f{position:fixed;clip:rect(10px,25px,50px,10px)}" +
            "</style><div id=\"s\">x</div><div id=\"r\">x</div><div id=\"a\">x</div><div id=\"f\">x</div>",
            isSrcdoc: true, "http://test/", 400, 300);
        BoxEngine.Layout(page.Root, 400, 300);
        LayoutNode? Find(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(f => f is not null);
        if (Find(page.Root, "s")!.GetClipRect() is not null) throw new Exception("static element must not clip");
        if (Find(page.Root, "r")!.GetClipRect() is not null) throw new Exception("relative element must not clip");
        if (Find(page.Root, "a")!.GetClipRect() is null) throw new Exception("absolute element must clip");
        if (Find(page.Root, "f")!.GetClipRect() is null) throw new Exception("fixed element must clip");
    }

    [Test]
    public static void StyleClipProperty_OverridesStylesheetClipToAuto()
    {
        // CSS 2.1 §11.1.2: assigning element.style.clip = "auto" must override a stylesheet
        // clip: rect(...) so the element is no longer clipped (clip-001).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>#p{position:absolute;width:2px;height:2px;clip:rect(0,1px,1px,0)}</style>" +
            "<div id=\"p\"></div>",
            isSrcdoc: true, "http://test/", 200, 200);
        BoxEngine.Layout(page.Root, 200, 200);
        LayoutNode? Find(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(f => f is not null);
        var p = Find(page.Root, "p")!;
        if (p.GetClipRect() is null) throw new Exception("stylesheet clip: rect(...) must apply initially");
        new Lite.Scripting.Dom.JsStyle(p).clip = "auto";
        if (p.GetClipRect() is not null) throw new Exception("style.clip = 'auto' must clear the clip rect");
    }

    [Test]
    public static void UndeclaredBorderColor_IsTheElementsOwnColor()
    {
        // CSS 2.1 §8.5.2: the initial 'border-color' is the value of 'color'. c5511-brdr-tw-001:
        // 'border-style: solid; color: green' with no border-color paints a green border, and an
        // inherited 'color' counts too; a declared border-color still wins.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>#a{border-style:solid;color:green}" +
            " #w{color:blue} #b{border-style:solid} #c{border-style:solid;color:green;border-left-color:red}</style>" +
            "<div id=\"a\">x</div><div id=\"w\"><div id=\"b\">y</div></div><div id=\"c\">z</div>",
            isSrcdoc: true, "http://test/", 200, 200);
        BoxEngine.Layout(page.Root, 200, 200);
        LayoutNode? Find(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(f => f is not null);
        var a = Find(page.Root, "a")!;
        foreach (var (side, c) in new[] { ("top", a.GetBorderTopColor()), ("right", a.GetBorderRightColor()),
                     ("bottom", a.GetBorderBottomColor()), ("left", a.GetBorderLeftColor()) })
            if (c != new SkiaSharp.SKColor(0, 128, 0)) throw new Exception($"#a {side} border must be green, got {c}");
        var b = Find(page.Root, "b")!.GetBorderTopColor();
        if (b != new SkiaSharp.SKColor(0, 0, 255)) throw new Exception($"#b border must take the inherited blue color, got {b}");
        var cNode = Find(page.Root, "c")!;
        if (cNode.GetBorderLeftColor() != new SkiaSharp.SKColor(255, 0, 0)) throw new Exception("a declared border-left-color must win");
        if (cNode.GetBorderTopColor() != new SkiaSharp.SKColor(0, 128, 0)) throw new Exception("#c undeclared top border must be green");
    }

    [Test]
    public static void InlineBoxBorders_PaintInsideFloatsAndInlineBlocks()
    {
        // CSS 2.1 Appendix E steps 4 and 7.2.1.4: a float and an inline-block paint their content
        // as if they created a stacking context, so an inline box inside them paints through the
        // inline-content step, borders included (§8.5). Painted in plain document order, the
        // span's border was laid out but never drawn (bidi-010a's floated references). The counts
        // compare loosely: the boxes land on different sub-pixel offsets.
        static int CountRed(string body)
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><style>body{margin:0;font-size:20px} span{border:4px solid red}</style>" + body,
                isSrcdoc: true, "http://test/", 200, 100);
            BoxEngine.Layout(page.Root, 200, 100);
            using var bitmap = Drawer.DrawToBitmap(200, 100, page.Root, new Viewport { ViewportHeight = 100 });
            var red = 0;
            for (var y = 0; y < 100; y++)
                for (var x = 0; x < 200; x++)
                    if (bitmap.GetPixel(x, y) == SkiaSharp.SKColors.Red) red++;
            return red;
        }

        var inFlow = CountRed("<div>a<span>b</span>c</div>");
        if (inFlow == 0) throw new Exception("control: an in-flow inline box must paint its border");
        var inFloat = CountRed("<div style=\"float:left\">a<span>b</span>c</div>");
        if (inFloat < inFlow * 9 / 10) throw new Exception($"the border of an inline box in a float must paint like in flow ({inFloat} vs {inFlow} red pixels)");
        var inInlineBlock = CountRed("<div><b style=\"display:inline-block\">a<span>b</span>c</b></div>");
        if (inInlineBlock < inFlow * 9 / 10) throw new Exception($"the border of an inline box in an inline-block must paint like in flow ({inInlineBlock} vs {inFlow} red pixels)");
    }

    [Test]
    public static void InsetAndOutset_ShadeTheTopLeftAndBottomRightSidesOppositely()
    {
        // CSS 2.1 §8.5.3: 'inset' makes the box look embedded in the canvas (top/left sides
        // shaded, bottom/right lit) and 'outset' raised (the opposite). §17.6.3: in the collapsing
        // border model 'inset' draws as 'ridge' and 'outset' as 'groove'. The side used to be
        // guessed from the line's own coordinates, which held for all four sides, so every side
        // took the same shade (border-style-inset/outset-001/002).
        static SkiaSharp.SKBitmap Render(string html)
        {
            var page = Parser.ParseChildPage("<!DOCTYPE html><style>body{margin:0}</style>" + html,
                isSrcdoc: true, "http://test/", 120, 120);
            BoxEngine.Layout(page.Root, 120, 120);
            return Drawer.DrawToBitmap(120, 120, page.Root, new Viewport { ViewportHeight = 120 });
        }
        static int Luma(SkiaSharp.SKColor c) => c.Red + c.Green + c.Blue;

        // A 100x100 border box with 10px sides: sample each side at its middle.
        using var inset = Render("<div style=\"width:80px;height:80px;border:10px inset rgb(200,120,40)\"></div>");
        int iTop = Luma(inset.GetPixel(50, 5)), iLeft = Luma(inset.GetPixel(5, 50));
        int iBottom = Luma(inset.GetPixel(50, 95)), iRight = Luma(inset.GetPixel(95, 50));
        if (!(iTop < iBottom && iLeft < iRight))
            throw new Exception($"inset: top/left must be darker than bottom/right (top {iTop}, left {iLeft}, bottom {iBottom}, right {iRight})");

        using var outset = Render("<div style=\"width:80px;height:80px;border:10px outset rgb(200,120,40)\"></div>");
        int oTop = Luma(outset.GetPixel(50, 5)), oLeft = Luma(outset.GetPixel(5, 50));
        int oBottom = Luma(outset.GetPixel(50, 95)), oRight = Luma(outset.GetPixel(95, 50));
        if (!(oTop > oBottom && oLeft > oRight))
            throw new Exception($"outset: top/left must be lighter than bottom/right (top {oTop}, left {oLeft}, bottom {oBottom}, right {oRight})");

        // §17.6.3: a collapsed 'outset' cell border paints exactly as a collapsed 'groove' one.
        const string table = "<table style=\"border-collapse:collapse\"><tr><td style=\"width:40px;height:40px;padding:0;border:20px {0} rgb(200,120,40)\"></td></tr></table>";
        using var collapsedOutset = Render(table.Replace("{0}", "outset"));
        using var collapsedGroove = Render(table.Replace("{0}", "groove"));
        for (var y = 0; y < 90; y += 3)
            for (var x = 0; x < 90; x += 3)
                if (collapsedOutset.GetPixel(x, y) != collapsedGroove.GetPixel(x, y))
                    throw new Exception($"a collapsed outset border must paint as groove (differs at {x},{y})");
    }
}
