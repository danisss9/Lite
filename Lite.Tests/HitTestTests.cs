using Lite;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Hit testing in paint order (<see cref="Viewport.HitTest"/>): CSSOM View §5 hit-tests
/// the boxes in the order CSS 2.1 Appendix E paints them.</summary>
public static class HitTestTests
{
    private static LayoutNode Layout(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static string Hit(LayoutNode root, float x, float y)
    {
        var node = new Viewport { ViewportWidth = 800, ViewportHeight = 600 }.HitTest(root, x, y);
        return node is null ? "(null)" : node.Id is { Length: > 0 } id ? id : node.TagName;
    }

    [Test]
    public static void NegativeZIndexFloat_IsBelowItsParentsBlock()
    {
        // Appendix E: a 'z-index: -1' stacking context paints at step 2, under the in-flow
        // block that contains it (step 3) — hit-test-floats-003 (tree order picked the float).
        var root = Layout("<style>body{margin:0}</style><div id='target' style='width:100px;height:100px'>" +
            "<div id='error' style='float:left;position:relative;z-index:-1;width:100px;height:100px'></div></div>");
        Equal("target", Hit(root, 50, 50));
    }

    [Test]
    public static void FloatOverflowingAnOverflowHiddenBox_IsClipped()
    {
        // §11.1.1: the float's part outside the 'overflow: hidden' box is clipped and is not
        // a hit target (hit-test-floats-005).
        var root = Layout("<style>body{margin:0}</style><div id='target' style='height:200px'>" +
            "<div style='overflow:hidden;width:100px;height:100px'>" +
            "<div id='error' style='float:left;width:100px;height:200px'></div></div></div>");
        Equal("target", Hit(root, 50, 150));
        Equal("error", Hit(root, 50, 50));
    }

    [Test]
    public static void Float_IsAboveALaterInFlowBlock()
    {
        // Appendix E step 4 (floats) paints over step 3 (in-flow blocks), whatever the tree
        // order: the float covers the following block (block-in-inline-hittest-float-002).
        var root = Layout("<style>body{margin:0}</style><div>" +
            "<div id='float' style='float:left;width:200px;height:20px'></div>" +
            "<div id='normal' style='height:10px'></div></div>");
        Equal("float", Hit(root, 50, 5));
    }

    [Test]
    public static void BlockBrokenOutOfAnInline_HitsTheInlineInItsMarginArea()
    {
        // §9.2.1.1: the block sits in an anonymous box that belongs to the inline, so the inline
        // is hit in the block's margin area and the block inside its border box
        // (block-in-inline-hittest-margin, -002).
        var root = Layout("<style>body{margin:0}</style><a id='link' href='#'>" +
            "<div id='box' style='width:100px;height:100px;margin:100px'></div></a>");
        Equal("box", Hit(root, 150, 150));
        Equal("link", Hit(root, 80, 150));
    }

    [Test]
    public static void NegativeZIndexBlockBrokenOutOfAnInline_StaysInsideTheInline()
    {
        // The anonymous wrapper of a block broken out of an inline is an in-flow block (step 3)
        // even when the block itself paints at step 2, so the hit stays in the link
        // (block-in-inline-hittest-relpos-zindex, its last section).
        var root = Layout("<style>body{margin:0}</style><section><a id='link' href='#'>" +
            "<div id='t' style='position:relative;z-index:-1;width:100px;height:10px'></div></a></section>");
        Equal("link", Hit(root, 50, 5));
    }
}
