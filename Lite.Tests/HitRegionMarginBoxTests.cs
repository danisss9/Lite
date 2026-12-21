using Lite;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Where a text block's pointer region actually is: its <em>border</em> box, not its margin box.
/// </summary>
/// <remarks>
/// <para>
/// <c>PaintTextBlock</c> (H1–H6, P, LABEL) was the only painter in this engine that registered a
/// region from <c>box.MarginBox</c>. CSS 2.1 §8.1 makes a margin outside the element, so a
/// paragraph with a 100px bottom margin answered for everything in that 100px — mousedown,
/// mouseup, click, the hover target and the input-action dispatch all landed on the paragraph,
/// which is why <c>uievents/order-of-events/mouse-events/click-on-body.html</c> wanted
/// <c>&lt;body&gt;</c> and got <c>&lt;p id=guineapig&gt;</c>.
/// </para>
/// <para>
/// These tests read the <b>regions the painter produced</b>, not what a click resolves to. That is
/// deliberate: the consumer side has a filter of its own (<c>BrowserWindow.RegionClaimsPoint</c>,
/// <c>HitRegion.CursorAt</c>) that refuses the claim shape "inside the margin box, outside the
/// border box", so a click-level assertion cannot tell a correct registration from a registration
/// the filter is covering for. Geometry can — and it keeps the filter what it should be, defence in
/// depth rather than the mechanism.
/// </para>
/// </remarks>
public static class HitRegionMarginBoxTests
{
    private const int Width = 640;
    private const int Height = 480;
    private const string PagePrefix = "<!doctype html><body style=\"margin:0\">";

    private sealed record Painted(Dictionary<string, LayoutNode> ById, List<HitRegion> Regions);

    /// <summary>Paints once and returns the nodes (resolved <b>before</b> the paint, because painting
    /// re-runs layout and rebuilds the tree) together with the regions it registered.</summary>
    private static Painted Paint(string html)
    {
        var page = Parser.ParseChildPage(PagePrefix + html + "</body>", isSrcdoc: true,
            "http://hit.test/", Width, Height);

        var byId = new Dictionary<string, LayoutNode>(StringComparer.Ordinal);
        Collect(page.Root, byId);

        var (_, regions) = Drawer.Draw(Width, Height, page.Root,
            new Lite.Layout.Viewport { ViewportHeight = Height });
        return new Painted(byId, regions);
    }

    private static void Collect(LayoutNode node, Dictionary<string, LayoutNode> byId)
    {
        if (node.Attributes.GetValueOrDefault("id") is { Length: > 0 } id) byId[id] = node;
        foreach (var child in node.Children) Collect(child, byId);
    }

    private static LayoutNode Node(Painted painted, string id) =>
        painted.ById.TryGetValue(id, out var node)
            ? node
            : throw new InvalidOperationException($"no <#{id}> in the layout tree");

    private static HitRegion RegionOf(Painted painted, LayoutNode node) =>
        painted.Regions.FirstOrDefault(r => r.NodeKey == node.NodeKey)
        ?? throw new InvalidOperationException($"no hit region registered for <{node.TagName}>#{node.Attributes.GetValueOrDefault("id")}");

    private static void Near(float expected, float actual, string what) =>
        True(Math.Abs(expected - actual) <= 1.5f, $"{what}: expected {expected:0.#} but got {actual:0.#}");

    [Test]
    public static void ParagraphRegion_IsTheBorderBox_AndTheMarginIsNotInIt()
    {
        var painted = Paint(
            "<p id='t' style='margin:0 0 80px 0;padding:0'>paragraph</p><p id='after'>&nbsp;</p>");
        var target = Node(painted, "t");
        var region = RegionOf(painted, target);

        Near(target.Box.BorderBox.Bottom, region.Bounds.Bottom, "region bottom must be the border box bottom");
        // The fixture really exposes a margin, and it really is excluded: this is the assertion the
        // old registration failed by exactly the margin height.
        True(target.Box.MarginBox.Bottom - target.Box.BorderBox.Bottom >= 79f,
            $"the fixture must expose a real bottom margin (got {target.Box.MarginBox.Bottom - target.Box.BorderBox.Bottom:0.#})");
        Near(target.Box.MarginBox.Bottom - 80f, region.Bounds.Bottom, "region bottom excludes the margin");
    }

    [Test]
    public static void TextInsideTheBlock_IsInsideTheBlockRegion()
    {
        // The failure mode this guards is over-shrinking: a click on the paragraph's own TEXT has to
        // land on the paragraph. The border box contains the content box, so the centre of the text
        // run must be inside the region — checked geometrically, not through the consumer's filter.
        var painted = Paint(
            "<p id='t' style='margin:20px;padding:10px 30px'>Some text to click on</p>");
        var target = Node(painted, "t");
        var region = RegionOf(painted, target);
        var content = target.Box.ContentBox;
        var textPoint = new SKPoint((content.Left + content.Right) / 2f, (content.Top + content.Bottom) / 2f);

        True(region.Bounds.Contains(textPoint),
            $"a point over the text ({textPoint.X:0.#},{textPoint.Y:0.#}) must be inside the region");
        // Padding is part of the element, so its edge is inside too — this is what "do not shrink to
        // the content box" means in practice.
        True(region.Bounds.Contains(new SKPoint(content.Left - 5f, textPoint.Y)),
            "the padding edge must still be inside the region");
    }

    [Test]
    public static void TheMarginGap_BelongsToNobody_NotTheParagraph()
    {
        var painted = Paint(
            "<p id='t' style='margin:0 0 100px 0'>paragraph</p><p id='after'>&nbsp;</p>");
        var target = Node(painted, "t");
        var region = RegionOf(painted, target);
        var gap = new SKPoint((target.Box.BorderBox.Left + target.Box.BorderBox.Right) / 2f,
                              target.Box.BorderBox.Bottom + 50f);

        True(gap.Y <= target.Box.MarginBox.Bottom, "the probe point must be inside the margin strip");
        True(!region.Bounds.Contains(gap), $"the margin gap must not be part of the paragraph");
    }

    [Test]
    public static void HeadingAndLabelUseTheSameRule()
    {
        // The painter is shared by H1-H6, P and LABEL, so one of each catches a partial edit back to
        // the margin box.
        var painted = Paint(
            "<h1 id='h' style='margin:0 0 40px 0'>heading</h1>" +
            "<label id='l' style='display:block;margin:0 0 40px 0'>label</label>" +
            "<p id='after'>&nbsp;</p>");

        foreach (var id in new[] { "h", "l" })
        {
            var node = Node(painted, id);
            var region = RegionOf(painted, node);
            Near(node.Box.BorderBox.Bottom, region.Bounds.Bottom, $"<{node.TagName}> region bottom");
        }
    }
}
