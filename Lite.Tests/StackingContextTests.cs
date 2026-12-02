using Lite;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §9.9.1 / Appendix E stacking regressions: a positioned box with
/// 'z-index: auto' is a stacking item without being a stacking context, so its positioned
/// descendants join the parent context and its relative offset still moves them.</summary>
public static class StackingContextTests
{
    private static LayoutNode Layout(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? Find(LayoutNode node, string tag, string? id = null)
    {
        if (node.TagName == tag && (id is null || node.Id == id)) return node;
        foreach (var c in node.Children)
        {
            var found = Find(c, tag, id);
            if (found is not null) return found;
        }
        return null;
    }

    [Test]
    public static void AutoZIndexParent_DoesNotTrapNegativeZChild()
    {
        // z-index-abspos-001: the red abs-pos child with z-index:-1 of a green abs-pos parent
        // with z-index:auto belongs to the ROOT stacking context (§9.9.1: 'auto' "does not
        // establish a new local stacking context"; Appendix E step 8) and paints in step 2 —
        // below the parent's step-3 background. No red may be visible.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}</style>" +
            "<div style=\"position:absolute; top:20px; left:20px; width:400px; height:150px; background:green\">" +
            "<div style=\"position:absolute; top:0; left:0; width:300px; height:100px; background:red; z-index:-1\"></div>" +
            "</div>");
        var bitmap = Drawer.DrawToBitmap(500, 200, root, new Viewport { ViewportHeight = 200 });
        using (bitmap)
        {
            True(bitmap.GetPixel(200, 100) == SKColors.Green,
                $"parent background must be green at 200,100, got {bitmap.GetPixel(200, 100)}");
            for (var y = 0; y < 200; y += 5)
                for (var x = 0; x < 500; x += 5)
                    True(bitmap.GetPixel(x, y) != SKColors.Red,
                        $"no red may be visible anywhere, found red at {x},{y}");
        }
    }

    [Test]
    public static void AutoZIndexRelativeAncestor_ReplaysItsOffsetForPositionedDescendants()
    {
        // A z-index:auto relative ancestor no longer paints its positioned descendants inside
        // its own subtree (Appendix E step 8: they join the parent context), so its §9.4.3
        // offset is replayed over them when they paint from the context root — the red box
        // moves down with its shifted parent and the unshifted spot stays white.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}</style>" +
            "<div style=\"position:relative; top:25px; height:60px; width:200px\">" +
            "<div style=\"position:absolute; top:0; left:0; width:40px; height:40px; background:red\"></div>" +
            "</div>");
        var bitmap = Drawer.DrawToBitmap(300, 200, root, new Viewport { ViewportHeight = 200 });
        using (bitmap)
        {
            True(bitmap.GetPixel(10, 30) == SKColors.Red,
                $"red box must sit 25px down (at 10,30), got {bitmap.GetPixel(10, 30)}");
            True(bitmap.GetPixel(10, 5) == SKColors.White.WithAlpha((byte)255),
                $"unshifted spot at 10,5 must stay background, got {bitmap.GetPixel(10, 5)}");
        }
    }

    [Test]
    public static void FixedAncestor_IsTheContextRootForItsPositionedDescendants()
    {
        // containing-block-010: an abs-pos square inside a static div inside a fixed div is
        // laid out against the fixed div (§10.1 nearest positioned ancestor) and must be
        // painted: the context walk stops at fixed boxes (they never join an ancestor's z
        // lists — PaintFixedNodes owns them), so the fixed box is the only root that can
        // collect its own positioned descendants, at its step 8.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#div1{border:solid black;margin:50px;position:fixed;top:0}" +
            "div div{height:96px;width:96px}" +
            "#div2{margin:50px}" +
            "#div3{background:blue;right:0;position:absolute;top:0}</style>" +
            "<div id=\"div1\"><div id=\"div2\"><div id=\"div3\"></div></div></div>");
        var bitmap = Drawer.DrawToBitmap(800, 600, root, new Viewport { ViewportHeight = 600 });
        using (bitmap)
        {
            // div1's padding box starts at 53,53 and is 196 wide; div3 sits at its top-right.
            True(bitmap.GetPixel(200, 80) == SKColors.Blue,
                $"the abspos square must paint inside the fixed box, got {bitmap.GetPixel(200, 80)}");
            True(bitmap.GetPixel(700, 60) == SKColors.White.WithAlpha((byte)255),
                $"nothing may paint at the page's top-right corner, got {bitmap.GetPixel(700, 60)}");
        }
    }

    [Test]
    public static void AutoZIndexClippedAncestor_ClipsItsPositionedDescendants()
    {
        // clipping-009: a 'z-index: auto' abs-pos box with 'clip: rect()' no longer paints its
        // abs-pos child itself (Appendix E step 8: the child joins the parent context), but
        // §11.1.2's clip still covers every descendant, so the child paints under that clip.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}</style>" +
            "<div style=\"position:absolute; top:0; left:0; width:100px; height:100px; background:green; clip:rect(0px 100px 100px 0px)\">" +
            "<div style=\"position:absolute; margin:100px 0 0 100px; width:100px; height:100px; background:red\"></div>" +
            "</div>");
        var bitmap = Drawer.DrawToBitmap(300, 300, root, new Viewport { ViewportHeight = 300 });
        using (bitmap)
        {
            True(bitmap.GetPixel(50, 50) == SKColors.Green,
                $"the clipped box paints green at 50,50, got {bitmap.GetPixel(50, 50)}");
            True(bitmap.GetPixel(150, 150) != SKColors.Red,
                $"the abs-pos child outside the clip must not paint, got {bitmap.GetPixel(150, 150)}");
        }
    }

    [Test]
    public static void FixedDescendantOfFixedOverflowBox_PaintsAtItsViewportAnchor()
    {
        // clipping-006: §10.1 — a fixed box is not the containing block of its own position:fixed
        // descendant (only a transform/filter would be), so the green child anchors to the
        // VIEWPORT at left:100/top:70 and is NOT clipped by the parent's overflow:hidden; the
        // red in-flow child IS clipped (its containing block is the parent). The green child of
        // a fixed parent was laid out and then painted by nobody.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#p{position:fixed; overflow:hidden; width:100px; height:100px}" +
            "#red{width:100px; height:100px; margin:100px 0 0 100px; background:red}" +
            "#g{position:fixed; left:100px; top:70px; width:100px; height:100px; background:green}</style>" +
            "<div id=\"p\"><div id=\"red\"></div><div id=\"g\"></div></div>");
        var bitmap = Drawer.DrawToBitmap(400, 300, root, new Viewport { ViewportHeight = 300 });
        using (bitmap)
        {
            True(bitmap.GetPixel(150, 120) == SKColors.Green,
                $"the fixed child must paint at its viewport anchor (150,120), got {bitmap.GetPixel(150, 120)}");
            for (var y = 0; y < 300; y += 7)
                for (var x = 0; x < 400; x += 7)
                    True(bitmap.GetPixel(x, y) != SKColors.Red,
                        $"no red may be visible anywhere (the parent's overflow clips its own child), found red at {x},{y}");
        }
    }

    [Test]
    public static void FixedDescendantOfClippedFixedParent_StaysInsideTheClip()
    {
        // clipping-010: §11.1.2 — the 'clip: rect()' of a fixed box applies to its descendants
        // too, so the red fixed child of the clipped green fixed parent must be clipped (like
        // the parent's own in-flow child is), even though PaintFixedNodes paints it as a
        // separate viewport-anchored box.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#p{position:fixed; width:100px; height:100px; background:green; clip:rect(0px 100px 100px 0px)}" +
            "#inflow{width:100px; height:100px; margin:100px 0 0 100px; background:red}" +
            "#fx{position:fixed; width:100px; height:100px; margin:100px 0 0 100px; background:red}</style>" +
            "<div id=\"p\"><div id=\"inflow\"></div><div id=\"fx\"></div></div>");
        var bitmap = Drawer.DrawToBitmap(400, 300, root, new Viewport { ViewportHeight = 300 });
        using (bitmap)
        {
            True(bitmap.GetPixel(50, 50) == SKColors.Green,
                $"the clipped parent paints green at 50,50, got {bitmap.GetPixel(50, 50)}");
            for (var y = 0; y < 300; y += 7)
                for (var x = 0; x < 400; x += 7)
                    True(bitmap.GetPixel(x, y) != SKColors.Red,
                        $"both red children are outside the parent's clip, found red at {x},{y}");
        }
    }

    [Test]
    public static void FixedBox_PaintsInTreeOrderAmongTheRootContextsPositionedBoxes()
    {
        // left/right-offset-position-fixed-001: Appendix E step 8 paints the root context's
        // positioned 'z-index: auto' boxes in tree order, fixed ones included, so the green
        // absolute square that follows the red fixed one covers it. A fixed box still paints at
        // its viewport anchor while the page is scrolled, and a 'z-index: -1' fixed box paints
        // in step 2, under the in-flow block background of step 3.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            ".sq{width:100px;height:100px}" +
            "#red{position:fixed;left:0;top:0;background:red}" +
            "#green{position:absolute;left:0;top:300px;background:green}" +
            "#tall{height:2000px;padding-top:100px}" +
            "#under{position:fixed;left:200px;top:0;z-index:-1;background:red}" +
            "#cover{margin-left:200px;width:100px;height:2000px;background:blue}</style>" +
            "<div id=\"red\" class=\"sq\"></div><div id=\"under\" class=\"sq\"></div>" +
            "<div id=\"green\" class=\"sq\"></div><div id=\"tall\"><div id=\"cover\"></div></div>");
        var viewport = new Viewport { ViewportHeight = 300 };
        viewport.ContentHeight = 2200;
        viewport.ScrollTo(300);
        var bitmap = Drawer.DrawToBitmap(400, 300, root, viewport);
        using (bitmap)
        {
            True(bitmap.GetPixel(50, 50) == SKColors.Green,
                $"the later absolute green square must cover the fixed red one at its viewport anchor, got {bitmap.GetPixel(50, 50)}");
            True(bitmap.GetPixel(250, 50) == SKColors.Blue,
                $"a z-index:-1 fixed box must paint under the in-flow blue block, got {bitmap.GetPixel(250, 50)}");
        }
    }

    private static SKBitmap Paint(string html, int width, int height)
    {
        var root = Layout(html);
        return Drawer.DrawToBitmap(width, height, root, new Viewport { ViewportHeight = height });
    }

    private static bool ShowsInk(SKBitmap bitmap, Func<SKColor, bool> ink, int step = 1)
    {
        for (var y = 0; y < bitmap.Height; y += step)
            for (var x = 0; x < bitmap.Width; x += step)
                if (ink(bitmap.GetPixel(x, y))) return true;
        return false;
    }

    private static bool IsReddish(SKColor c) => c.Red > 150 && c.Green < 110 && c.Blue < 110;

    [Test]
    public static void BlockInZIndexedInline_PaintsAtTheInlinesZIndex()
    {
        // zindex-affects-block-in-inline: the block broken out of a 'z-index: 2' relative span
        // (§9.2.1.1) paints with the span's content, above the 'z-index: 1' red box it is moved
        // over, not in the root's in-flow layer under it.
        using var bitmap = Paint("<!DOCTYPE html><style>body{margin:0}</style>" +
            "<div style=\"position:relative;z-index:1;background:red;width:100px;height:100px\"></div>" +
            "<span style=\"position:relative;z-index:2;top:-100px\"><div style=\"background:green;width:100px;height:100px\"></div></span>",
            200, 200);
        True(!ShowsInk(bitmap, IsReddish), "the green block must cover the red z-index:1 box");
    }

    [Test]
    public static void Outline_PaintsOverTheInlineContentAfterIt()
    {
        // outline-layout-002, Appendix E step 10: an outline paints "over everything above it in
        // the stacking context", once all of that context's content has painted. The first span's
        // 50px white outline reaches past its text, under the red text of the inline after it; it
        // used to paint in place, at its step-5 turn, and the red showed through.
        using var bitmap = Paint("<!DOCTYPE html><style>body{margin:0;font:20px serif}" +
            "#s1{outline:50px solid white}#s2{color:red}</style>" +
            "<p style=\"margin:0\"><span id=\"s1\">Filler</span><span id=\"s2\">F</span></p>", 300, 200);
        True(!ShowsInk(bitmap, IsReddish), "no red may be visible: the outline covers the text after it");
    }

    [Test]
    public static void Outline_PaintsOverAStackingContextsLaterBoxes()
    {
        // z-index-020, Appendix E step 10: an in-flow block's outline (step 3 box) paints after
        // the positioned descendants of its stacking context — here the z-index:1 box that step 7
        // paints over the whole container. The lime ring is the outline, 10px around the block;
        // inside the ring the later box stays on top.
        using var bitmap = Paint("<!DOCTYPE html><style>body{margin:0}" +
            "#c{position:relative;z-index:0;width:100px;height:100px;background:silver}" +
            "#o{height:40px;margin:0 20px;outline:10px solid lime}" +
            "#z{position:absolute;top:0;left:0;width:100px;height:100px;background:red;z-index:1}</style>" +
            "<div id=\"c\"><div id=\"o\"></div><div id=\"z\"></div></div>", 200, 200);
        True(bitmap.GetPixel(15, 20) == SKColors.Lime,
            $"the outline's left band paints over the z-index:1 box at 15,20, got {bitmap.GetPixel(15, 20)}");
        True(bitmap.GetPixel(85, 20) == SKColors.Lime,
            $"the outline's right band paints over it at 85,20, got {bitmap.GetPixel(85, 20)}");
        True(bitmap.GetPixel(50, 20) == SKColors.Red,
            $"inside the ring the z-index:1 box stays on top at 50,20, got {bitmap.GetPixel(50, 20)}");
    }

    [Test]
    public static void StackingContextsOwnOutline_PaintsOverItsDescendants()
    {
        // Appendix E step 10 draws the outline of "this box" — the element forming the stacking
        // context — last of all, above its own descendants. The positioned child runs past its
        // parent on every side (step 8); the parent's 10px outline, outside its border box, still
        // covers it where they meet.
        using var bitmap = Paint("<!DOCTYPE html><style>body{margin:0}" +
            "#c{position:relative;z-index:0;width:100px;height:100px;margin:20px;outline:10px solid lime}" +
            "#k{position:absolute;top:-5px;left:-5px;width:200px;height:200px;background:red}</style>" +
            "<div id=\"c\"><div id=\"k\"></div></div>", 250, 250);
        True(bitmap.GetPixel(15, 70) == SKColors.Lime,
            $"the context's own outline paints over its child at 15,70, got {bitmap.GetPixel(15, 70)}");
        True(bitmap.GetPixel(70, 125) == SKColors.Lime,
            $"and at 70,125, got {bitmap.GetPixel(70, 125)}");
        True(bitmap.GetPixel(70, 70) == SKColors.Red,
            $"inside the box the child stays on top at 70,70, got {bitmap.GetPixel(70, 70)}");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
