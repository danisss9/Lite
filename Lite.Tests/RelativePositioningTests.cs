using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Lite.Scripting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §9.4.3 relative-positioning regressions: the over-constrained case where
/// neither 'left' nor 'right' is 'auto' — the containing block's 'direction' picks the winner.</summary>
public static class RelativePositioningTests
{
    private static LayoutNode Layout(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? Find(LayoutNode node, string id)
    {
        if (node.Id == id) return node;
        foreach (var c in node.Children)
        {
            var found = Find(c, id);
            if (found is not null) return found;
        }
        return null;
    }

    [Test]
    public static void PercentageTop_UnderAnAutoHeightContainingBlockComputesToAuto()
    {
        // top-115, §9.3.2 with §10.5: a percentage 'top' on a relatively positioned box whose
        // containing block's height depends on its content computes to 'auto' (no shift); under
        // a containing block with a specified height it resolves against that height.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}.r{position:relative;top:50%;height:10px}</style>" +
            "<div><div class=\"r\" id=\"a\"></div></div>" +
            "<div style=\"height:200px\"><div class=\"r\" id=\"b\"></div></div>");
        var a = Find(root, "a");
        var b = Find(root, "b");
        True(a is not null && b is not null, "nodes missing");
        var (_, ady) = BoxEngine.RelativeOffset(a!);
        var (_, bdy) = BoxEngine.RelativeOffset(b!);
        True(ady == 0f, $"'top: 50%' under an auto-height block must not shift, got {ady}");
        True(Math.Abs(bdy - 100f) < 0.5f, $"'top: 50%' under a 200px block must shift 100, got {bdy}");
    }

    [Test]
    public static void BlockInRelativeInline_AddsTheInlineShiftToItsOwn()
    {
        // dynamic-top-change-005b, §9.2.1.1: "When such an inline box is affected by relative
        // positioning, any resulting translation also affects the block-level box contained in
        // the inline box." A block that is relative itself moves by its own offset AND the span's
        // (50 + 50), and a static block takes the span's shift through nested inlines.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#s{position:relative;top:50px}#r{display:block;position:relative;top:50px;height:10px}" +
            "#o{position:relative;left:30px}#t{position:relative;top:7px}</style>" +
            "<div><span id=\"s\"><span id=\"r\"></span></span></div>" +
            "<div><span id=\"o\"><span><span id=\"t\"><div id=\"b\">x</div></span></span></span></div>");
        var r = Find(root, "r");
        var b = Find(root, "b");
        True(r is not null && b is not null, "nodes missing");
        var (rdx, rdy) = BoxEngine.RelativeOffset(r!);
        True(rdx == 0f && Math.Abs(rdy - 100f) < 0.5f, $"#r must shift 0,100 (own 50 + span 50), got {rdx},{rdy}");
        var (bdx, bdy) = BoxEngine.RelativeOffset(b!);
        True(Math.Abs(bdx - 30f) < 0.5f && Math.Abs(bdy - 7f) < 0.5f,
            $"#b must shift 30,7 (both relative inlines it was broken out of), got {bdx},{bdy}");
    }

    [Test]
    public static void PositionedFloatInRelativeInline_AddsBothOffsets()
    {
        // block-in-inline-relpos-002, §9.2.1.1 with §9.4.3: relative positioning of
        // the broken inline also translates its hoisted floats. A float with its own
        // 'position: relative; right: 4em' gets that offset AND the inline's 'left: 2em'.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}</style>" +
            "<div style=\"width:200px\"><span style=\"position:relative;left:40px\">" +
            "<div style=\"height:10px\"></div>" +
            "<div id=\"left\" style=\"float:left;width:40px;height:10px\"></div>" +
            "<div id=\"right\" style=\"float:right;position:relative;right:80px;width:40px;height:10px\"></div>" +
            "</span></div>");
        var left = Find(root, "left");
        var right = Find(root, "right");
        True(left is not null && right is not null, "floats missing");
        True(BoxEngine.RelativeOffset(left!).Dx == 40f,
            $"the static float takes the inline's 40px shift, got {BoxEngine.RelativeOffset(left!).Dx}");
        True(BoxEngine.RelativeOffset(right!).Dx == -40f,
            $"own right:-80 plus inline left:40 must be -40, got {BoxEngine.RelativeOffset(right!).Dx}");
    }

    [Test]
    public static void OverConstrainedLeftRight_ContainingBlockDirectionPicksWinner()
    {
        // position-relative-010/032/035, relpos-calcs-006: with both offsets set the position
        // is over-constrained (§9.4.3 rule 4) — ltr keeps 'left', rtl keeps 'right' ('left' is
        // ignored). The vertical pair stays 'top' over 'bottom'.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            ".c{width:300px;height:60px}" +
            ".r{position:relative;left:100px;right:100px;top:10px;bottom:10px;width:50px;height:20px}" +
            "#rtl{direction:rtl}</style>" +
            "<div class=\"c\" id=\"ltr\"><div class=\"r\" id=\"in-ltr\"></div></div>" +
            "<div class=\"c\" id=\"rtl\"><div class=\"r\" id=\"in-rtl\"></div></div>");
        var inLtr = Find(root, "in-ltr");
        var inRtl = Find(root, "in-rtl");
        True(inLtr is not null && inRtl is not null, "nodes missing");
        var ltr = BoxEngine.RelativeOffset(inLtr!);
        var rtl = BoxEngine.RelativeOffset(inRtl!);
        True(ltr.Dx == 100f, $"ltr must apply 'left' (100), got {ltr.Dx}");
        True(rtl.Dx == -100f, $"rtl must apply negative 'right' (-100), got {rtl.Dx}");
        True(ltr.Dy == 10f && rtl.Dy == 10f, $"'top' (10) must win over 'bottom', got {ltr.Dy},{rtl.Dy}");
    }

    [Test]
    public static void OverConstrainedLeftRight_InlineAncestorDirectionDoesNotCount()
    {
        // §10.1 item 2: a relatively positioned inline's containing block is its nearest BLOCK
        // container ancestor, so an intermediate inline's 'direction' must not decide the
        // over-constrained pair — the outer div's ltr keeps 'left'.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}#c{width:300px;height:60px}" +
            ".r{position:relative;left:100px;right:100px;width:50px;height:20px}" +
            "#i{direction:rtl}</style>" +
            "<div id=\"c\"><span id=\"i\"><div class=\"r\" id=\"in\"></div></span></div>");
        var node = Find(root, "in");
        True(node is not null, "node missing");
        True(BoxEngine.RelativeOffset(node!).Dx == 100f,
            $"the block container's ltr must keep 'left' (100), got {BoxEngine.RelativeOffset(node!).Dx}");
    }

    [Test]
    public static void FixedAutoLeft_TakesTheShiftedStaticPositionOfItsFlowColumn()
    {
        // §9.3.2 + §10.1: 'left: auto' on a fixed box is its static position — the flow position
        // it would have had. The containing block of a fixed box is the viewport, so the §9.4.3
        // paint-time shift of a relatively positioned ancestor never reaches it; the static
        // position must carry that shift itself (left-offset-position-fixed-001: the red fixed
        // box has to land on the shifted column, under the green absolute box).
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            "#col{position:relative;left:300px;width:200px;height:50px}" +
            "#fixed{position:fixed;left:auto;width:100px;height:100px;background:red}" +
            "#abs{position:absolute;left:300px;width:100px;height:100px;background:green}" +
            "</style><div id=\"col\"><div id=\"fixed\"></div></div><div id=\"abs\"></div>");
        var fixedNode = Find(root, "fixed");
        True(fixedNode is not null, "node missing");
        True(Math.Abs(fixedNode!.Box.ContentBox.Left - 300f) < 0.5f,
            $"a fixed box's auto 'left' must take the relpos ancestor's shifted static position " +
            $"(300), got {fixedNode.Box.ContentBox.Left}");
    }

    [Test]
    public static void InheritedTop_TakesTheParentSComputedValue()
    {
        // dynamic-top-change-001: 'top: inherit' (§6.2 Inheritance) resolves to the parent's
        // computed value, chaining up through 'inherit' ancestors. Through the real page
        // pipeline the cascade kept the raw keyword, so every inherited offset read as
        // 'auto' — the relative #parent inherited no shift and the abs-pos #red fell back to
        // its static position, leaving the red square visible beside the green one that must
        // cover it (onload sets #grandparent's 'top' and forces a layout with offsetWidth).
        // Srcdoc/ParseChildPage-style parsing resolves the keyword, so this goes through the
        // served-page pipeline the way the conformance harness does.
        var page = "<!DOCTYPE html><html><head><style>" +
            ".testDiv { position: absolute; width: 100px; height: 100px; }" +
            "#green { top: 4em; background: green; }" +
            "#red { top: inherit; background: red; }" +
            "#parent { top: inherit; position: relative; }" +
            "#grandparent { position: relative; }" +
            "</style><script>window.onload = function() {" +
            "document.body.offsetWidth;" +
            "document.getElementById(\"grandparent\").style.top = \"2em\"; }</script>" +
            "</head><body><div id=\"grandparent\"><div id=\"parent\">" +
            "<div id=\"red\" class=\"testDiv\"></div></div>" +
            "<div id=\"green\" class=\"testDiv\"></div></div></body></html>";
        var builder = TestWebServer.CreateBuilder();
        var app = builder.Build();
        app.Run(ctx => { ctx.Response.ContentType = "text/html"; return ctx.Response.WriteAsync(page); });
        app.Start();
        try
        {
            var root = Parser.TraversePage(new NavigationRequest(app.Urls.Single() + "/"), 800, 600).Root;
            var engine = JsEngine.Instance ?? throw new InvalidOperationException("no engine");
            for (var i = 0; i < 120 && (engine.HasPendingTreeTasks || engine.HasPendingTreeRAF); i++)
            {
                engine.DrainTree();
                engine.FlushMicrotasksTree();
                engine.FlushRAFTree(i * 16);
            }
            var bitmap = Drawer.DrawToBitmap(800, 600, root, new Viewport { ViewportHeight = 600 });
            using (bitmap)
            {
                // onload moves both squares to the same spot; the green one (later in doc
                // order) covers the red one exactly — no red anywhere.
                for (var y = 0; y < 600; y += 4)
                    for (var x = 0; x < 800; x += 8)
                        True(bitmap.GetPixel(x, y) != SKColors.Red,
                            $"no red may be visible after onload's 'top' change, found red at {x},{y}");
            }
        }
        finally
        {
            app.StopAsync().Wait();
        }
    }

    [Test]
    public static void InheritedOffset_ResolvesEmAgainstTheDeclaringAncestorsFont()
    {
        // inherit-static-offset-003, §6.2.1: 'inherit' takes the parent's COMPUTED value. The
        // static parent's 'top/left: 3.125em' computes against ITS OWN 16px font to 50px; the
        // relative child (font-size: 6.25em = 100px) must inherit 50px, not re-parse the
        // substituted '3.125em' against its own 100px font (312.5px). Goes through the real
        // served-page pipeline (TestWebServer + TraversePage) exactly like the conformance
        // harness, where AngleSharp's cascade copies the parent's specified value into the
        // child's declaration and the layout-time detection must tell the substitution apart
        // from an authored value.
        var page = "<!DOCTYPE html><html><head><style>" +
            "#parent { position: static; top: 3.125em; left: 3.125em; width: 100px; height: 100px; }" +
            "#child { position: relative; top: inherit; left: inherit; font-size: 6.25em; width: 50px; height: 50px; }" +
            "</style></head><body><div id=\"parent\"><div id=\"child\"></div></div></body></html>";
        var builder = TestWebServer.CreateBuilder();
        var app = builder.Build();
        app.Run(ctx => { ctx.Response.ContentType = "text/html"; return ctx.Response.WriteAsync(page); });
        app.Start();
        try
        {
            var root = Parser.TraversePage(new NavigationRequest(app.Urls.Single() + "/"), 800, 600).Root;
            BoxEngine.Layout(root, 800, 600);
            var child = FindId(root, "child");
            True(child is not null, "child missing");
            True(Math.Abs(child!.GetFontSize() - 100f) < 0.5f,
                $"the child's own font must be 100px for the basis difference to bite, got {child.GetFontSize()}");
            var (dx, dy) = BoxEngine.RelativeOffset(child);
            True(Math.Abs(dx - 50f) < 0.5f && Math.Abs(dy - 50f) < 0.5f,
                $"the inherited '3.125em' must compute against the declaring parent's 16px font " +
                $"(50px), not the inheritor's 100px font (312.5px); got ({dx},{dy})");
        }
        finally
        {
            app.StopAsync().Wait();
        }
    }

    private static LayoutNode? FindId(LayoutNode node, string id)
    {
        if (node.Id == id) return node;
        foreach (var c in node.Children)
            if (FindId(c, id) is { } found) return found;
        return null;
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
