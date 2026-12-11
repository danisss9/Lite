using Lite.Conformance.Wpt;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

// Lane R4: block flow, margins and padding, width and height, floats, clear, positioning,
// z-index and the viewport.
internal static partial class VisualChecks
{
    /// <summary>Batch 7 route lane R4: the flow kinds <see cref="Evaluate"/> dispatches into
    /// <see cref="FlowCheck"/>. Each reads one family of route-queue sentences and fails closed
    /// (unsupported) when the structure the sentence names is not on the page.</summary>
    internal static readonly HashSet<string> FlowKinds = ["edge-box", "box-relation", "color-bands"];

    private static WptRunner.RunResult FlowCheck(VisualCheck check, RenderSet renders, SKBitmap bitmap, LayoutNode root,
        int top, string sentence, string path) => check.Kind switch
    {
        "edge-box" => EdgeBox(check, bitmap, root, top, sentence),
        "box-relation" => BoxRelation(check, bitmap, top),
        "color-bands" => ColorBands(check, bitmap, top),
        _ => throw new InvalidDataException($"Unknown flow check kind: {check.Kind}"),
    };

    private static string FlowDescribe(VisualCheck check) => check.Kind switch
    {
        "edge-box" => $"a {(check.Color is null ? "" : check.Color + " ")}{check.Shape ?? "box"} " +
                      (check.Edge switch
                      {
                          "below" => "below the text",
                          null => "below the instructions",
                          var e => check.Variant == "side" ? $"on the {e} side of the page" : $"at the {e} of the page",
                      }) +
                      (check.Bullet switch
                      {
                          "left" => ", a marker bullet on its left",
                          "inside" => ", a marker bullet inside it",
                          _ => "",
                      }),
        "color-bands" => $"the bordered box holds exactly {check.Colors?.Count} full-width bands, one each of {string.Join(", ", check.Colors ?? [])}",
        "box-relation" => check.Relation switch
        {
            "fills" => $"the {check.ColorA} box fills the entire area inside the {check.ColorB} box",
            "below" => $"the {check.ColorA} box lies completely below the {check.ColorB} box",
            "above" => $"the {check.ColorA} box sits above the {check.ColorB} box",
            _ => $"the {check.ColorA} and {check.ColorB} boxes ({check.Relation})",
        },
        _ => check.Kind,
    };

    /// <summary>"The following square should contain exactly two bands, one yellow, one lime"
    /// (margin-collapse-117/118: §8.3.1, a child's bottom margin does not collapse through a parent
    /// with a fixed height). The subject is the largest component below the instructions, a border
    /// ring; its interior (inner edges read through the middle row and column) must be filled row by
    /// row: every interior row one colour over at least 98% of its width, consecutive rows of one
    /// colour making a band. The bands, top to bottom, must be exactly the stated colours, each once
    /// and each at least 2px tall (the order is not stated, so any order passes).</summary>
    private static WptRunner.RunResult ColorBands(VisualCheck check, SKBitmap bitmap, int top)
    {
        if (check.Colors is not { Count: > 0 } colors)
            return new(WptRunner.Cat.Unsupported, "Visual check: color-bands names no colours", 0, 0);
        var assertion = FlowDescribe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        if (components.Count == 0) return FlowFail(check, "nothing below the instructions");
        var ring = components.OrderByDescending(c => (long)c.Width * c.Height).First();
        var ringColor = ring.Color;
        int midX = (ring.Left + ring.Right) / 2, midY = (ring.Top + ring.Bottom) / 2;
        int Inner(int x, int y, int dx, int dy)
        {
            var seen = false;
            for (; x >= ring.Left && x < ring.Right && y >= ring.Top && y < ring.Bottom; x += dx, y += dy)
            {
                var isRing = Distance(bitmap.GetPixel(x, y), ringColor) <= InkThreshold;
                if (isRing) seen = true;
                else if (seen) return dx != 0 ? x : y;
            }
            return int.MinValue;
        }
        var (left, right) = (Inner(ring.Left, midY, 1, 0), Inner(ring.Right - 1, midY, -1, 0) + 1);
        var (topIn, bottomIn) = (Inner(midX, ring.Top, 0, 1), Inner(midX, ring.Bottom - 1, 0, -1) + 1);
        if (left == int.MinValue || topIn == int.MinValue || right - left < 4 || bottomIn - topIn < 4)
            return FlowFail(check, "the box below the instructions is not a bordered box with an interior");
        var bands = new List<(SKColor Color, int Rows)>();
        for (var y = topIn; y < bottomIn; y++)
        {
            var counts = new Dictionary<uint, int>();
            for (var x = left; x < right; x++)
            {
                var p = (uint)bitmap.GetPixel(x, y);
                counts[p] = counts.GetValueOrDefault(p) + 1;
            }
            var (color, n) = counts.MaxBy(kv => kv.Value);
            if (n < (right - left) * 98 / 100)
                return FlowFail(check, $"interior row y={y} is not one colour ({n} of {right - left} pixels)");
            var c = new SKColor(color);
            if (bands.Count > 0 && Distance(bands[^1].Color, c) <= InkThreshold) bands[^1] = (bands[^1].Color, bands[^1].Rows + 1);
            else bands.Add((c, 1));
        }
        // Antialiased seams one row tall are not bands.
        var real = bands.Where(b => b.Rows >= 2).ToList();
        if (bands.Count - real.Count > real.Count)
            return FlowFail(check, "the interior is not made of bands");
        var named = real.Select(b => colors.FirstOrDefault(name => Matches(name, b.Color))).ToList();
        if (real.Count != colors.Count || named.Any(n => n is null) || named.Distinct().Count() != colors.Count)
            return FlowFail(check, $"{real.Count} band(s): {string.Join(", ", real.Select(b => $"{b.Color} x{b.Rows}"))}");
        return Passed(assertion);
    }

    /// <summary>"The blue box fills the entire area of the (hollow) orange box" (position-001:
    /// §9.4.3, 'static' ignores the offsets), "the blue box is completely shifted below the orange
    /// box" (position-002: a relative offset moves the box, not its container), "a green box above a
    /// blue box" (visibility-001). The subjects are the largest component of each stated colour below
    /// the instructions. 'fills': B is a ring, and A's bounds equal B's interior (B's inner edges, read
    /// along A's middle row and column) within 1px on every side. 'below': A starts at or under B's
    /// bottom. 'above': A ends at or above B's top, and the two overlap horizontally by at least half
    /// the narrower box.</summary>
    private static WptRunner.RunResult BoxRelation(VisualCheck check, SKBitmap bitmap, int top)
    {
        var assertion = FlowDescribe(check);
        if (check.ColorA is not { } nameA || check.ColorB is not { } nameB || check.Relation is not { } relation)
            return new(WptRunner.Cat.Unsupported, "Visual check: box-relation names two colours and a relation", 0, 0);
        // 'below' and 'above' read only vertical extents, so a box that runs past the viewport's
        // right edge (position-002's relative offset) still decides them; 'fills' needs whole boxes.
        var components = Components(bitmap, top, out var clipped);
        if (clipped && relation == "fills")
            return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        Component Largest(string name) => components.Where(c => Matches(name, c.Color))
            .OrderByDescending(c => (long)c.Width * c.Height).FirstOrDefault();
        var (a, b) = (Largest(nameA), Largest(nameB));
        if (a.Width == 0 || b.Width == 0)
            return FlowFail(check, $"no {(a.Width == 0 ? nameA : nameB)} box below the instructions");
        switch (relation)
        {
            case "fills":
            {
                if (!b.Contains(a))
                    return FlowFail(check, $"the {nameA} box ({a.Left},{a.Top})..({a.Right},{a.Bottom}) is not inside the {nameB} box");
                int midX = (a.Left + a.Right) / 2, midY = (a.Top + a.Bottom) / 2;
                int Inner(int x, int y, int dx, int dy)
                {
                    // Walk from B's outer edge inward across B's own line; the first pixel past it
                    // is the interior's edge.
                    var seen = false;
                    for (; x >= b.Left && x < b.Right && y >= b.Top && y < b.Bottom; x += dx, y += dy)
                    {
                        var isB = Matches(nameB, bitmap.GetPixel(x, y));
                        if (isB) seen = true;
                        else if (seen) return dx != 0 ? x : y;
                    }
                    return int.MinValue;
                }
                var (left, right) = (Inner(b.Left, midY, 1, 0), Inner(b.Right - 1, midY, -1, 0) + 1);
                var (topIn, bottomIn) = (Inner(midX, b.Top, 0, 1), Inner(midX, b.Bottom - 1, 0, -1) + 1);
                if (left == int.MinValue || topIn == int.MinValue)
                    return FlowFail(check, $"the {nameB} box is not hollow");
                if (Math.Abs(a.Left - left) > 1 || Math.Abs(a.Right - right) > 1 || Math.Abs(a.Top - topIn) > 1 || Math.Abs(a.Bottom - bottomIn) > 1)
                    return FlowFail(check, $"the {nameA} box spans ({a.Left},{a.Top})..({a.Right},{a.Bottom}), the {nameB} box's interior ({left},{topIn})..({right},{bottomIn})");
                return Passed(assertion);
            }
            case "below":
                return a.Top >= b.Bottom
                    ? Passed(assertion)
                    : FlowFail(check, $"the {nameA} box starts at y={a.Top}, above the {nameB} box's bottom y={b.Bottom}");
            case "above":
            {
                var overlap = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
                if (a.Bottom > b.Top + EdgeTolerance)
                    return FlowFail(check, $"the {nameA} box ends at y={a.Bottom}, below the {nameB} box's top y={b.Top}");
                return overlap >= Math.Min(a.Width, b.Width) / 2
                    ? Passed(assertion)
                    : FlowFail(check, "the boxes are not stacked one above the other");
            }
            default:
                return new(WptRunner.Cat.Unsupported, $"Visual check: unknown box relation '{relation}'", 0, 0);
        }
    }

    private static WptRunner.RunResult FlowFail(VisualCheck check, string detail) => Fail2(FlowDescribe(check), detail);

    /// <summary>"There is a box at the top/bottom of the page", "… a green stripe on the right side of
    /// the page", "… a filled blue square below this text and a marker bullet on its left-hand side"
    /// (the *-applies-to-008/010 family: §9.3.2 box offsets, §9.5 floats, §9.5.2 clear on a
    /// positioned, floated or list-item box). The subject is the one sizable component of the stated
    /// colour (without a colour: of the one element with an opaque background, read from the layout
    /// tree) anywhere on the page, since an offset box may sit above the instructions. Its painted
    /// bounds must reach the stated page edge ('at': within 1px; 'side': in that half of the page and
    /// within 10px of the edge, the body margin), or lie below the instruction text. A marker bullet
    /// is a small ink cluster (2..24px) on the box's left within 40px, level with the box, on a
    /// background that is not the box's (§12.5.1: an outside marker sits outside the principal box),
    /// or inside the box near its left edge for 'inside'.</summary>
    private static WptRunner.RunResult EdgeBox(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string sentence)
    {
        var assertion = FlowDescribe(check);
        int width = bitmap.Width, height = bitmap.Height;
        var all = Components(bitmap, new SKRectI(0, 0, width, height), out _);
        List<Component> boxes;
        Func<SKColor, bool> isFill;
        if (check.Color is { } name)
        {
            isFill = c => Matches(name, c);
            boxes = TopLevel(all.Where(c => isFill(c.Color) && (long)c.Width * c.Height >= 100).ToList());
        }
        else
        {
            // "A box" names no colour: the one sizable shape (20x20 or more) on the page outside
            // the instruction paragraph (a glyph of the instructions is smaller).
            var instructions = InstructionNode(root, sentence) is { } node ? SKRectI.Round(node.Box.BorderBox) : SKRectI.Empty;
            boxes = TopLevel(all).Where(c => (long)c.Width * c.Height >= 400 && Math.Min(c.Width, c.Height) >= 8 &&
                !instructions.IntersectsWith(new SKRectI(c.Left, c.Top, c.Right, c.Bottom))).ToList();
            var fill = boxes.Count == 1 ? boxes[0].Color : SKColors.Empty;
            isFill = c => Distance(c, fill) <= 8;
        }
        if (boxes.Count != 1)
            return FlowFail(check, $"{boxes.Count} box(es) of the stated colour on the page (want 1)");
        var box = boxes[0];
        switch (check.Shape)
        {
            case "square" when Math.Abs(box.Width - box.Height) > 2 || box.Width < 10:
                return FlowFail(check, $"the box is {box.Width}x{box.Height}, not a square");
            case "stripe" or "bar" when Math.Max(box.Width, box.Height) < 3 * Math.Min(box.Width, box.Height):
                return FlowFail(check, $"the box is {box.Width}x{box.Height}, not a stripe");
        }
        if (check.Mode == "filled" && !box.Rectangular)
            return FlowFail(check, "the box is not filled");
        var placed = (check.Edge, check.Variant) switch
        {
            ("top", _) => box.Top <= 1,
            ("bottom", _) => box.Bottom >= height - 1,
            ("left", "side") => box.Left <= 10 && box.Right <= width / 2,
            ("right", "side") => box.Right >= width - 10 && box.Left >= width / 2,
            ("left", _) => box.Left <= 1,
            ("right", _) => box.Right >= width - 1,
            ("below" or null, _) => box.Top >= top - EdgeTolerance,
            _ => false,
        };
        if (!placed)
            return FlowFail(check, $"the box spans ({box.Left},{box.Top})..({box.Right},{box.Bottom}) in the {width}x{height} page");
        if (check.Bullet is "left" or "inside")
        {
            var region = check.Bullet == "left"
                ? new SKRectI(Math.Max(0, box.Left - 40), box.Top, box.Left, box.Bottom)
                : new SKRectI(box.Left + 1, box.Top + 1, box.Left + (box.Width + 1) / 2, box.Bottom - 1);
            if (region.Width < 3 || region.Height < 3)
                return FlowFail(check, "no room for a marker bullet beside the box");
            var background = CropBackground(bitmap, region);
            if (check.Bullet == "left" && isFill(background))
                return FlowFail(check, "the space left of the box carries the box's background");
            // Left of the box every piece counts (a marker takes the item's colour, which may be the
            // box's); inside it, the box's own fill is the background.
            var inRegion = Components(bitmap, region, out _, keepThin: true)
                .Where(c => (check.Bullet == "left" || !isFill(c.Color)) && c.Width * c.Height >= 4).ToList();
            var bullets = inRegion.Where(c => Math.Max(c.Width, c.Height) <= 24 && Math.Min(c.Width, c.Height) >= 2).ToList();
            if (bullets.Count == 0)
                return FlowFail(check, $"no marker bullet {(check.Bullet == "left" ? "on the left of" : "inside")} the box");
            if (inRegion.Count > bullets.Count + 2)
                return FlowFail(check, $"{inRegion.Count} ink pieces where the marker bullet should be");
        }
        return Passed(assertion);
    }

    /// <summary>Whole-viewport judges for the page-scroll protocol: a stated-color box that
    /// must be fully visible after the scroll (once, always, or stuck at the top), or a named
    /// text the page must be scrollable to.</summary>
    private static WptRunner.RunResult PageScrollCheck(VisualCheck check, SKBitmap after, SKBitmap? before, LayoutNode root)
    {
        switch (check.Kind)
        {
            case "scroll-page-text":
                if (check.Needle is not { } needle || needle.Length == 0)
                    return new(WptRunner.Cat.Unsupported, "Visual check: scroll-to-text check names no needle", 0, 0);
                if (FindTextBelow(root, needle) is not { } textNode)
                    return new(WptRunner.Cat.Unsupported, "Visual check: the named text is not in the layout tree", 0, 0);
                // The layout boxes keep document coordinates; the page scroll brings the band
                // [ScrollY, ScrollY+height] x [ScrollX, ScrollX+width] into the viewport.
                var box = textNode.Box.BorderBox;
                var (sx, sy) = PageScrollExtent("page-bottom-right", root, after.Width, after.Height);
                var visible = box.Top >= sy - EdgeTolerance && box.Bottom <= sy + after.Height + EdgeTolerance &&
                              box.Left >= sx - EdgeTolerance && box.Right <= sx + after.Width + EdgeTolerance;
                return visible ? Pass($"the named text '{needle}' is inside the scrolled viewport")
                    : Fail($"the named text '{needle}' is not inside the scrolled viewport (box {box.Top}..{box.Bottom})");
            case "scroll-page-edges-visible":
            {
                if (ColorBounds(after, check.Color ?? "blue") is not { } bounds)
                    return Fail($"no {check.Color} ink is visible after scrolling");
                if (bounds.Left < 2 || bounds.Top < 2 || bounds.Right > after.Width - 2 || bounds.Bottom > after.Height - 2)
                    return Fail($"the {check.Color} box's edges reach the viewport edge ({bounds.Left},{bounds.Top})..({bounds.Right},{bounds.Bottom})");
                return Pass("all four edges of the box are inside the scrolled viewport");
            }
            case "scroll-page-always-visible":
            {
                if (ColorBounds(after, check.Color ?? "purple") is not { } afterBounds)
                    return Fail($"no {check.Color} ink is visible after scrolling");
                if (before is null) return new(WptRunner.Cat.Unsupported, "Visual check: no before render", 0, 0);
                if (ColorBounds(before, check.Color ?? "purple") is not { } beforeBounds)
                    return Fail($"no {check.Color} ink is visible before scrolling");
                foreach (var b in new[] { afterBounds, beforeBounds })
                    if (b.Left < 2 || b.Top < 2 || b.Right > after.Width - 2 || b.Bottom > after.Height - 2)
                        return Fail($"the {check.Color} box is clipped by the viewport ({b.Left},{b.Top})..({b.Right},{b.Bottom})");
                // "It should not be covered by the scrollbars, if any": the page's bars paint
                // along the right (vertical scroll) and bottom (horizontal scroll) edges.
                var (pageRight, pageBottom) = BoxEngine.PageExtent(root);
                var barStrip = (int)MathF.Ceiling(BoxEngine.ScrollGutter);
                foreach (var b in new[] { afterBounds, beforeBounds })
                    if (pageBottom > after.Height + 0.5f && b.Right >= after.Width - barStrip ||
                        pageRight > after.Width + 0.5f && b.Bottom >= after.Height - barStrip)
                        return Fail($"the {check.Color} box lies under the page scrollbar ({b.Left},{b.Top})..({b.Right},{b.Bottom})");
                return Pass("the box is completely visible before and after scrolling");
            }
            case "scroll-page-stuck-top":
            {
                if (ColorBounds(before, check.Color ?? "blue", bandHeight: 80) is not { } beforeTop)
                    return Fail($"no {check.Color} band at the top of the viewport before scrolling");
                if (ColorBounds(after, check.Color ?? "blue", bandHeight: 80) is not { } afterTop)
                    return Fail($"no {check.Color} band at the top of the viewport after scrolling");
                if (Math.Abs(beforeTop.Top - afterTop.Top) > EdgeTolerance || Math.Abs(beforeTop.Bottom - afterTop.Bottom) > EdgeTolerance)
                    return Fail($"the top band moved with the page (before {beforeTop.Top}..{beforeTop.Bottom}, after {afterTop.Top}..{afterTop.Bottom})");
                return Pass("the top band holds the same position before and after scrolling");
            }
            case "scroll-page-fixed-below":
            {
                // position-004: "the blue box shrinks to the size of its contents and is completely
                // shifted below the orange line; when scrolling the blue box stays at its same
                // position on the screen, all other content can scroll".
                if (before is null) return new(WptRunner.Cat.Unsupported, "Visual check: no before render", 0, 0);
                if (!Named.TryGetValue(check.Color ?? "", out var boxColor) || !Named.TryGetValue(check.ColorB ?? "", out var lineColor))
                    return new(WptRunner.Cat.Unsupported, "Visual check: stated colours are not named colours", 0, 0);
                var fixedBox = FindFirst(root, n => !n.TagName.StartsWith('#') && HasBackground(n, boxColor));
                if (fixedBox is null)
                    return new(WptRunner.Cat.Unsupported, $"Visual check: no {check.Color} box in the layout tree", 0, 0);
                // Shrink-to-fit: the content box is as wide as its text, measured with the box's own font.
                var content = fixedBox.Box.ContentBox;
                var words = string.Join(" ", (string.IsNullOrWhiteSpace(fixedBox.DisplayText)
                        ? string.Concat(fixedBox.Children.Where(c => c.TagName.StartsWith('#')).Select(c => c.DisplayText))
                        : fixedBox.DisplayText).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                using var font = Lite.Layout.TextMeasure.CreateFont(fixedBox);
                var textWidth = words.Length == 0 ? 0f : font.MeasureText(words);
                if (words.Length == 0 || MathF.Abs(textWidth - content.Width) > 2f)
                    return Fail($"the {check.Color} box is {content.Width:0.#}px wide, its text {textWidth:0.#}px");
                var (pageX, pageY) = PageScrollExtent("page-bottom", root, after.Width, after.Height);
                if (pageY <= 0f)
                    return new(WptRunner.Cat.Unsupported, "Visual check: the page does not scroll", 0, 0);
                if (ColorBoundsOf(before, boxColor) is not { } was || ColorBoundsOf(before, lineColor) is not { } line)
                    return Fail($"the {check.Color} box or the {check.ColorB} line is not visible before scrolling");
                if (was.Top <= line.Bottom)
                    return Fail($"the {check.Color} box (top {was.Top}) is not below the {check.ColorB} line (bottom {line.Bottom})");
                if (ColorBoundsOf(after, boxColor) is not { } now ||
                    Math.Abs(was.Left - now.Left) > EdgeTolerance || Math.Abs(was.Top - now.Top) > EdgeTolerance ||
                    Math.Abs(was.Right - now.Right) > EdgeTolerance || Math.Abs(was.Bottom - now.Bottom) > EdgeTolerance)
                    return Fail($"the {check.Color} box moved while the page scrolled {pageY:0}px");
                if (ColorBoundsOf(after, lineColor) is { } lineAfter && Math.Abs(lineAfter.Top - line.Top) <= EdgeTolerance)
                    return Fail($"the {check.ColorB} line did not scroll with the page");
                return Pass($"the {check.Color} box hugs its text below the {check.ColorB} line and stays put while the page scrolls");
            }
            case "scroll-page-square-visible":
            {
                // c5502-mrgn-r-002: "you can scroll to the right and see a green square" — the
                // page scrolls sideways and a whole stated-colour square shows (a cut square is
                // not square).
                if (!Named.TryGetValue(check.Color ?? "", out var squareColor))
                    return new(WptRunner.Cat.Unsupported, "Visual check: stated colour is not a named colour", 0, 0);
                var (scrolledX, scrolledY) = PageScrollExtent(check.Scroll?.To ?? "page-right", root, after.Width, after.Height);
                if (scrolledX <= 0f && scrolledY <= 0f)
                    return Fail("the page does not scroll");
                if (ColorBoundsOf(after, squareColor) is not { } sq || sq.Width < 7 || Math.Abs(sq.Width - sq.Height) > 1)
                    return Fail($"no whole {check.Color} square is visible after scrolling");
                return Pass($"a whole {check.Color} square ({sq.Width + 1}px) is visible after scrolling");
            }
            case "scroll-page-line-and-box":
            {
                // abspos-zero-width-001: "a blue line above this text and a green box visible when
                // the page is scrolled to its full extent vertically".
                if (before is null) return new(WptRunner.Cat.Unsupported, "Visual check: no before render", 0, 0);
                if (!Named.TryGetValue(check.Color ?? "", out var lineInk) || !Named.TryGetValue(check.ColorB ?? "", out var boxInk))
                    return new(WptRunner.Cat.Unsupported, "Visual check: stated colours are not named colours", 0, 0);
                var paragraph = FindFirst(root, n => n.TagName == "P");
                if (paragraph is null) return new(WptRunner.Cat.Unsupported, "Visual check: no paragraph to read above", 0, 0);
                if (ColorBoundsOf(before, lineInk, minHits: 20) is not { } lineBounds || lineBounds.Bottom > paragraph.Box.BorderBox.Top + 1)
                    return Fail($"no {check.Color} line above the text before scrolling");
                var (_, downY) = PageScrollExtent("page-bottom", root, after.Width, after.Height);
                if (downY <= 0f)
                    return Fail("the page does not scroll vertically");
                if (ColorBoundsOf(after, boxInk) is not { } boxBounds || boxBounds.Width < 7 || Math.Abs(boxBounds.Width - boxBounds.Height) > 1)
                    return Fail($"no whole {check.ColorB} box is visible after scrolling {downY:0}px");
                return Pass($"the {check.Color} line shows above the text and the {check.ColorB} box after scrolling {downY:0}px");
            }
            case "scroll-page-box-still":
            {
                // "The box below does not move when the page is scrolled": the page's first box
                // with an opaque background (the sentence names no colour) shows at the same
                // viewport position before and after the page scrolls to its end.
                if (before is null) return new(WptRunner.Cat.Unsupported, "Visual check: no before render", 0, 0);
                var subject = FindFirst(root, n => n.TagName is not ("HTML" or "BODY") && !n.TagName.StartsWith('#') &&
                    n.GetBackgroundColor().Alpha == 255 && n.Box.BorderBox.Width > 0 && n.Box.BorderBox.Height > 0);
                if (subject is null)
                    return new(WptRunner.Cat.Unsupported, "Visual check: no box with a background to follow", 0, 0);
                var (pageX, pageY) = PageScrollExtent("page-bottom", root, after.Width, after.Height);
                if (pageX <= 0f && pageY <= 0f)
                    return new(WptRunner.Cat.Unsupported, "Visual check: the page does not scroll", 0, 0);
                var color = subject.GetBackgroundColor();
                if (ColorBoundsOf(before, color) is not { } was)
                    return Fail("the box is not visible before scrolling");
                if (ColorBoundsOf(after, color) is not { } now)
                    return Fail("the box is not visible after scrolling");
                return Math.Abs(was.Left - now.Left) <= EdgeTolerance && Math.Abs(was.Top - now.Top) <= EdgeTolerance &&
                       Math.Abs(was.Right - now.Right) <= EdgeTolerance && Math.Abs(was.Bottom - now.Bottom) <= EdgeTolerance
                    ? Pass($"the box holds its viewport position while the page scrolls {pageY:0}px")
                    : Fail($"the box moved with the page ({was} before, {now} after a {pageY:0}px scroll)");
            }
            case "scroll-page-no-red":
                // The red scan already ran on the final (scrolled) render — reaching here
                // means it found none, which is the whole stated condition.
                return Pass("no failure red in the scrolled viewport");
            default:
                return new(WptRunner.Cat.Unsupported, $"Visual check: unknown page-scroll check '{check.Kind}'", 0, 0);
        }
    }

    /// <summary>Bounding rows/columns of the named color's ink, optionally restricted to the
    /// viewport's top band. Null when the coverage is negligible.</summary>
    private static SKRectI? ColorBounds(SKBitmap bitmap, string colorName, int bandHeight = 0) =>
        Named.TryGetValue(colorName, out var target) ? ColorBoundsOf(bitmap, target, bandHeight) : null;

    private static bool HasBackground(LayoutNode n, SKColor target) =>
        n.GetBackgroundColor() is { Alpha: 255 } bg && ChannelDistance(bg, target) <= 48;

    private static LayoutNode? ClippingAncestor(LayoutNode node)
    {
        for (var a = node.Parent; a is not null; a = a.Parent)
            if (a.TagName is not ("HTML" or "BODY") && a.GetOverflow() != OverflowType.Visible) return a;
        return null;
    }

    /// <summary>"The blue and orange boxes (including any scrolling mechanism) are the same
    /// size" (block-formatting-contexts-013/014): the stated-A box and the scroll box holding
    /// the stated-B content have the same border box, the scrolling mechanism inside it; both
    /// show in the render (the A ink spans its box, B ink appears inside the scroll box).</summary>
    private static WptRunner.RunResult ScrollboxSameSize(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        if (!Named.TryGetValue(check.ColorA ?? "", out var colorA) || !Named.TryGetValue(check.ColorB ?? "", out var colorB))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated colours are not named colours", 0, 0);
        var a = FindFirst(root, n => n.Box.BorderBox.Top >= top && HasBackground(n, colorA));
        var inner = FindFirst(root, n => n.Box.BorderBox.Top >= top && HasBackground(n, colorB));
        var scroller = inner is null ? null : ClippingAncestor(inner);
        if (a is null || scroller is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: the stated box or the scroll box is not in the layout tree", 0, 0);
        SKRect boxA = a.Box.BorderBox, boxB = scroller.Box.BorderBox;
        if (Math.Abs(boxA.Width - boxB.Width) > 1f || Math.Abs(boxA.Height - boxB.Height) > 1f)
            return Fail2(assertion, $"the {check.ColorA} box is {boxA.Width:0.#}x{boxA.Height:0.#}, the scroll box {boxB.Width:0.#}x{boxB.Height:0.#}");
        if (ColorBoundsOf(bitmap, colorA) is not { } inkA ||
            Math.Abs(inkA.Width + 1 - boxA.Width) > 2f || Math.Abs(inkA.Height + 1 - boxA.Height) > 2f)
            return Fail2(assertion, $"the {check.ColorA} box does not paint its laid-out size");
        var visibleB = SKRectI.Intersect(SKRectI.Round(boxB), new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (Coverage(bitmap, visibleB, c => ChannelDistance(c, colorB) <= 48) < 0.2)
            return Fail2(assertion, $"no {check.ColorB} content shows inside the scroll box");
        return Passed(assertion);
    }

    /// <summary>"The scrollbars are contained inside the blue box and each scrollbar has white
    /// space between it and the black box within" (overflow-scrollbar-001): the scroll box's
    /// stated-A border paints outside both bars, both bars paint, and a run of white background
    /// separates each bar from the stated-B child.</summary>
    private static WptRunner.RunResult ScrollbarGap(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        if (!Named.TryGetValue(check.ColorA ?? "", out var border) || !Named.TryGetValue(check.ColorB ?? "", out var innerColor))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated colours are not named colours", 0, 0);
        var inner = FindFirst(root, n => n.Box.BorderBox.Top >= top && HasBackground(n, innerColor));
        var box = inner is null ? null : ClippingAncestor(inner);
        if (box is null || BoxEngine.ShownScrollbars(box) is not (true, true))
            return new(WptRunner.Cat.Unsupported, "Visual check: no box with both scrollbars around the stated content", 0, 0);
        var pb = box.Box.PaddingBox;
        var bb = box.Box.BorderBox;
        var gutter = BoxEngine.ScrollGutter;
        var ib = inner!.Box.BorderBox;
        int midY = (int)((ib.Top + ib.Bottom) / 2);
        int midX = (int)((ib.Left + ib.Right) / 2);
        SKColor At(float x, float y) => bitmap.GetPixel(Math.Clamp((int)x, 0, bitmap.Width - 1), Math.Clamp((int)y, 0, bitmap.Height - 1));
        static bool White(SKColor c) => c.Red > 0xE0 && c.Green > 0xE0 && c.Blue > 0xE0 && ChannelSpread(c) < 8 && c.Red > 0xF8;
        // Containment: the stated border paints beyond each bar.
        if (ChannelDistance(At((pb.Right + bb.Right) / 2, midY), border) > 48 || ChannelDistance(At(midX, (pb.Bottom + bb.Bottom) / 2), border) > 48)
            return Fail2(assertion, $"the {check.ColorA} border does not paint outside the scrollbars");
        // The bars paint in their gutters (not the white page).
        if (White(At(pb.Right - gutter / 2, midY)) || White(At(midX, pb.Bottom - gutter / 2)))
            return Fail2(assertion, "a scrollbar does not paint");
        // White space between each bar and the stated box.
        int Gap(bool vertical)
        {
            int run = 0, best = 0;
            var (from, to) = vertical
                ? ((int)MathF.Ceiling(ib.Right) + 1, (int)(pb.Right - gutter) - 1)
                : ((int)MathF.Ceiling(ib.Bottom) + 1, (int)(pb.Bottom - gutter) - 1);
            for (var i = from; i <= to; i++)
            {
                run = White(vertical ? At(i, midY) : At(midX, i)) ? run + 1 : 0;
                best = Math.Max(best, run);
            }
            return best;
        }
        int gapRight = Gap(vertical: true), gapBottom = Gap(vertical: false);
        if (gapRight < 2 || gapBottom < 2)
            return Fail2(assertion, $"the white space between the bars and the {check.ColorB} box is {gapRight}px / {gapBottom}px");
        return Passed(assertion);
    }

    /// <summary>"There should be two white-on-green squares below, labelled A and B, with black
    /// borders. Scrollbars may be visible if they are visible identically in both cases"
    /// (stack-overflow-001): the first two bordered boxes below the instructions render
    /// identically outside their labels, each mostly green with white label ink and a black
    /// border.</summary>
    private static WptRunner.RunResult TwinSquares(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var boxes = new List<LayoutNode>();
        void Walk(LayoutNode n)
        {
            if (boxes.Count == 2) return;
            if (n.TagName is not ("HTML" or "BODY") && !n.TagName.StartsWith('#') && n.Box.BorderBox.Top >= top &&
                n.Box.Border.Top > 0 && n.Box.BorderBox.Width > 10) { boxes.Add(n); return; }
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        if (boxes.Count < 2)
            return new(WptRunner.Cat.Unsupported, "Visual check: two bordered boxes are not below the instructions", 0, 0);
        var bounds = new SKRectI(0, 0, bitmap.Width, bitmap.Height);
        var crops = boxes.Select(b => SKRectI.Intersect(SKRectI.Round(b.Box.BorderBox), bounds)).ToList();
        if (crops[0].Width != crops[1].Width || crops[0].Height != crops[1].Height || crops[0].Width < 10)
            return Fail2(assertion, $"the two squares differ in size ({crops[0]} vs {crops[1]})");
        static bool White(SKColor c) => c.Red > 0xE0 && c.Green > 0xE0 && c.Blue > 0xE0;
        static bool Green(SKColor c) => c.Green > 0x60 && c.Green > c.Red + 0x40 && c.Green > c.Blue + 0x40;
        // The labels: white ink inside each square, excluded (with a margin) from the comparison.
        var labels = new SKRectI[2];
        for (var i = 0; i < 2; i++)
        {
            var inside = SKRectI.Intersect(SKRectI.Round(boxes[i].Box.PaddingBox), bounds);
            int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, btm = int.MinValue, n = 0;
            for (var y = inside.Top; y < inside.Bottom; y++)
                for (var x = inside.Left; x < inside.Right; x++)
                    if (White(bitmap.GetPixel(x, y))) { n++; l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x); btm = Math.Max(btm, y); }
            if (n < 10) return Fail2(assertion, $"square {i + 1} shows no white label");
            if (Coverage(bitmap, inside, Green) < 0.5) return Fail2(assertion, $"square {i + 1} is not green");
            labels[i] = new SKRectI(l - 2 - crops[i].Left, t - 2 - crops[i].Top, r + 3 - crops[i].Left, btm + 3 - crops[i].Top);
            var edge = bitmap.GetPixel(crops[i].Left, crops[i].Top + crops[i].Height / 2);
            if (edge.Red > 0x40 || edge.Green > 0x40 || edge.Blue > 0x40) return Fail2(assertion, $"square {i + 1} has no black border");
        }
        long differ = 0, total = 0;
        for (var y = 0; y < crops[0].Height; y++)
            for (var x = 0; x < crops[0].Width; x++)
            {
                if (labels[0].Contains(x, y) || labels[1].Contains(x, y)) continue;
                total++;
                if (ChannelDistance(bitmap.GetPixel(crops[0].Left + x, crops[0].Top + y), bitmap.GetPixel(crops[1].Left + x, crops[1].Top + y)) > PixelTolerance)
                    differ++;
            }
        return total > 0 && differ <= total / 100
            ? Passed(assertion)
            : Fail2(assertion, $"the squares differ outside their labels ({differ} of {total} pixels)");
    }

    /// <summary>"The page has an active scrolling mechanism available to scroll the page and the
    /// word 'visible' is inside the box below" (overflow-visible-viewport-001): the viewport
    /// does not clip, the document overflows it, a page scrollbar thumb paints at the right
    /// edge, and the named text lies inside its parent box.</summary>
    private static WptRunner.RunResult PageScrollText(VisualCheck check, SKBitmap bitmap, LayoutNode root)
    {
        var assertion = Describe(check);
        if (BoxEngine.ViewportOverflow(root) == OverflowType.Hidden)
            return Fail2(assertion, "the viewport clips: the page offers no scrolling mechanism");
        var extent = BoxEngine.ScrollableExtent(root);
        var bottom = MathF.Max(root.Box.MarginBox.Bottom, extent?.Bottom ?? 0f);
        var right = MathF.Max(root.Box.MarginBox.Right, extent?.Right ?? 0f);
        if (bottom <= bitmap.Height + 0.5f && right <= bitmap.Width + 0.5f)
            return Fail2(assertion, "the document fits the viewport: nothing to scroll");
        long dark = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            var c = bitmap.GetPixel(bitmap.Width - 5, y);
            if (c.Red < 0xD0 && c.Green < 0xD0 && c.Blue < 0xD0 && ChannelSpread(c) < 24) dark++;
        }
        if (dark < 20)
            return Fail2(assertion, "no page scrollbar paints at the right edge");
        if (check.Needle is not { } needle || FindTextBelow(root, needle) is not { } text)
            return Fail2(assertion, $"the word '{check.Needle}' is not in the page");
        var parent = text.Parent;
        while (parent is not null && parent.TagName.StartsWith('#')) parent = parent.Parent;
        if (parent is null || !parent.Box.BorderBox.Contains(text.Box.BorderBox))
            return Fail2(assertion, $"the word '{needle}' is not inside its box");
        return Passed(assertion);
    }

    /// <summary>"This page should have a horizontal scroll bar" (c5505-mrgn-002): the page's
    /// content reaches past the viewport's right edge and a horizontal page scrollbar thumb
    /// paints along the bottom edge.</summary>
    private static WptRunner.RunResult PageHorizontalBar(VisualCheck check, SKBitmap bitmap, LayoutNode root)
    {
        var assertion = Describe(check);
        if (BoxEngine.ViewportOverflow(root) == OverflowType.Hidden)
            return Fail2(assertion, "the viewport clips: no scrolling mechanism");
        var (right, _) = BoxEngine.PageExtent(root);
        if (right <= bitmap.Width + 0.5f)
            return Fail2(assertion, $"the page's content ends at x={right:0.#}, inside the {bitmap.Width}px viewport");
        long dark = 0;
        var y = bitmap.Height - 5;
        for (var x = 0; x < bitmap.Width; x++)
        {
            var c = bitmap.GetPixel(x, y);
            if (c.Red < 0xD0 && c.Green < 0xD0 && c.Blue < 0xD0 && ChannelSpread(c) < 24) dark++;
        }
        return dark >= 20 ? Passed(assertion) : Fail2(assertion, "no horizontal page scrollbar paints along the bottom edge");
    }

    /// <summary>"A big blue square half the width of the window and centered / aligned flush with
    /// the right hand side" (c43-rpl-bbx-000/001): the stated colour's ink is a square half the
    /// viewport wide, centred on the viewport or ending at its right edge.</summary>
    private static WptRunner.RunResult ViewportHalfSquare(VisualCheck check, SKBitmap bitmap)
    {
        var assertion = Describe(check);
        if (!Named.TryGetValue(check.Color ?? "", out var ink))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated colour is not a named colour", 0, 0);
        if (ColorBoundsOf(bitmap, ink) is not { } b)
            return Fail2(assertion, $"no {check.Color} square paints");
        float w = b.Width + 1, h = b.Height + 1, half = bitmap.Width / 2f;
        if (MathF.Abs(w - half) > 2f)
            return Fail2(assertion, $"the square is {w:0}px wide, not half the {bitmap.Width}px window");
        if (MathF.Abs(w - h) > 2f)
            return Fail2(assertion, $"the box is {w:0}x{h:0}, not a square");
        var placed = check.Variant == "right"
            ? MathF.Abs(b.Right + 1 - bitmap.Width) <= 2f
            : MathF.Abs((b.Left + b.Right + 1) / 2f - half) <= 2f;
        return placed ? Passed(assertion)
            : Fail2(assertion, $"the square spans x={b.Left}..{b.Right + 1}, not {(check.Variant == "right" ? "flush right" : "centred")}");
    }

    /// <summary>"Four blocks side by side followed by a matching cross section of the four
    /// blocks" (c5525-fltmult-000): four coloured block fills in source order, then one row of
    /// four bars below them whose colours repeat the blocks' in order. The bars are the
    /// "cross section": each block's colour appears once, in the block's source order, not
    /// necessarily under that block (the fourth block wraps). A red block is BY DESIGN, so the
    /// reviewed route turns the failure-red scan off.</summary>
    private static WptRunner.RunResult CrossSection(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = "four blocks with a matching cross section";
        var components = Components(bitmap, top, out _);
        // A colour swatch, not the black border/ink: a saturated fill at least 50px each way.
        var blocks = components
            .Where(c => c.Width >= 50 && c.Height >= 50 && ChannelSpread(c.Color) > 40)
            .OrderBy(c => c.Top).ThenBy(c => c.Left).ToList();
        if (blocks.Count != 4)
            return Fail2(assertion, $"{blocks.Count} coloured block(s) below the instructions (needs 4)");
        var blockBottom = blocks.Max(c => c.Bottom);
        var bars = components
            .Where(c => c.Top >= blockBottom + 4 && c.Height <= 24 && c.Width >= 50 && ChannelSpread(c.Color) > 40)
            .OrderBy(c => c.Left).ToList();
        if (bars.Count != 4)
            return Fail2(assertion, $"{bars.Count} cross-section bar(s) below the blocks (needs 4)");
        for (var k = 0; k < 4; k++)
            if (ChannelDistance(blocks[k].Color, bars[k].Color) > PixelTolerance)
                return Fail2(assertion,
                    $"cross-section bar {k + 1} is {bars[k].Color}, the {k + 1}. block is {blocks[k].Color}");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"The horizontal and vertical scrolling mechanism is not available on the
    /// page": the engine offers no page scrolling on either axis — the viewport clips a
    /// propagated 'overflow: hidden' (§11.1.1) or the document fits it both ways — and no page
    /// scrollbar painted at the right edge.</summary>
    private static WptRunner.RunResult NoScrollbar(VisualCheck check, SKBitmap bitmap, LayoutNode root)
    {
        var assertion = Describe(check);
        var extent = root.Box.MarginBox;
        if (BoxEngine.ViewportOverflow(root) != OverflowType.Hidden &&
            (extent.Right > bitmap.Width + 0.5f || extent.Bottom > bitmap.Height + 0.5f))
            return Fail2(assertion, $"the page can scroll: the document extends to {extent.Right:0}x{extent.Bottom:0} " +
                $"in a {bitmap.Width}x{bitmap.Height} viewport that does not clip");
        // The page scrollbar paints as a translucent dark rounded bar at the right edge.
        long dark = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            var c = bitmap.GetPixel(bitmap.Width - 4, y);
            if (c.Red < 0xB0 && c.Green < 0xB0 && c.Blue < 0xB0 && ChannelSpread(c) < 24) dark++;
        }
        if (dark > bitmap.Height / 4)
            return Fail2(assertion, "a page scrollbar is visible at the right edge");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"A green square with inactive scrollbars", "…should have an active horizontal
    /// scrollbar": the first 'overflow: scroll' box below the instructions is read from the
    /// render. Each scrollbar is the gutter strip along the inside of the padding box's right
    /// (vertical) or bottom (horizontal) edge: a track is a strip visibly distinct from the content
    /// beside it over most of its length; a thumb is a run at least 20% darker than the strip's
    /// own track shade. An inactive scrollbar shows its track and no thumb; an active one a thumb. The
    /// stated colour is the box's most common colour.</summary>
    private static WptRunner.RunResult Scrollbars(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var box = FindFirst(root, n => n.TagName is not ("HTML" or "BODY") && !n.TagName.StartsWith('#') &&
            n.Box.BorderBox.Top >= top && n.GetOverflow() is OverflowType.Scroll or OverflowType.Auto && n.Box.PaddingBox.Width > 20 &&
            n.Box.PaddingBox.Height > 20);
        if (box is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no 'overflow: scroll' box below the instructions", 0, 0);
        var pb = SKRectI.Round(box.Box.PaddingBox);
        pb.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        WptRunner.RunResult Fail(string detail) => new(WptRunner.Cat.Fail, $"{assertion}: {detail}", 1, 1, [new(assertion, 1, detail)], 0);
        static double Luma(SKColor c) => 0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue;
        const int Bar = 6, Margin = 2;
        // Every shown scrollbar owns an opaque gutter trough (§11.1.1; Drawer.DrawElementScrollbar),
        // so bars read against the strip itself: a track is a strip visibly distinct from the
        // content beside it, a thumb a run 20%+ darker than the strip's brightest (track) shade.
        (double Track, double Thumb) Read(bool vertical)
        {
            var length = vertical ? pb.Height - Bar - 4 * Margin : pb.Width - Bar - 4 * Margin;
            if (length <= 0) return (0, 0);
            var samples = new List<(SKColor Bar, SKColor Reference)>(length);
            for (var i = 0; i < length; i++)
            {
                // The reference is the pixel just inside the bar: the content under a bar
                // varies along its length, so a reference further in can sit on other content.
                var (x, y, rx, ry) = vertical
                    ? (pb.Right - Margin - Bar / 2, pb.Top + 2 * Margin + i, pb.Right - Margin - Bar - 2, pb.Top + 2 * Margin + i)
                    : (pb.Left + 2 * Margin + i, pb.Bottom - Margin - Bar / 2, pb.Left + 2 * Margin + i, pb.Bottom - Margin - Bar - 2);
                if (x < 0 || y < 0 || rx < 0 || ry < 0 || x >= bitmap.Width || y >= bitmap.Height) continue;
                samples.Add((bitmap.GetPixel(x, y), bitmap.GetPixel(rx, ry)));
            }
            int tracked = 0, thumbed = 0;
            var brightest = samples.Count == 0 ? 0 : samples.Max(s => Luma(s.Bar));
            foreach (var s in samples)
            {
                if (ChannelDistance(s.Bar, s.Reference) > PixelTolerance) tracked++;
                if (brightest > 1 && Luma(s.Bar) <= 0.8 * brightest) thumbed++;
            }
            return (tracked / (double)length, thumbed / (double)length);
        }
        var (vTrack, vThumb) = Read(vertical: true);
        var (hTrack, hThumb) = Read(vertical: false);
        string Shares() => $"vertical track {vTrack:P0}/thumb {vThumb:P0}, horizontal track {hTrack:P0}/thumb {hThumb:P0}";
        // An inactive or merely present pair of scrollbars needs both tracks; an active one
        // needs its thumb (an 'auto' box draws no track, only the thumb of an axis that scrolls).
        if (check.Variant is "inactive" or "present" or null && (vTrack < 0.8 || hTrack < 0.8))
            return Fail($"the box does not show both scrollbars ({Shares()})");
        var detail = check.Variant switch
        {
            "inactive" when vThumb > 0.02 || hThumb > 0.02 => "a scrollbar shows a thumb: it is active",
            "active-horizontal" when hThumb < 0.05 => "the horizontal scrollbar shows no thumb",
            "active-both" when hThumb < 0.05 || vThumb < 0.05 => "a scrollbar shows no thumb",
            _ => null,
        };
        if (detail is not null) return Fail($"{detail} ({Shares()})");
        if (check.Color is { } colorName)
        {
            var counts = new Dictionary<uint, long>();
            for (var y = pb.Top; y < pb.Bottom; y++)
            for (var x = pb.Left; x < pb.Right; x++)
            {
                var p = (uint)bitmap.GetPixel(x, y);
                counts[p] = counts.GetValueOrDefault(p) + 1;
            }
            var dominant = new SKColor(counts.MaxBy(kv => kv.Value).Key);
            if (!Named.ContainsKey(colorName) || !Matches(colorName, dominant))
                return Fail($"the box is {dominant}, not {colorName}");
        }
        return new(WptRunner.Cat.Pass, $"{assertion} ({Shares()})", 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"…should have active horizontal and vertical scrollbars": the box paints
    /// the harness's scrollbar bars (thin dark bars at its right and bottom edges).</summary>
    private static WptRunner.RunResult ScrollbarVisible(VisualCheck check, SKBitmap bitmap, LayoutNode root)
    {
        var assertion = Describe(check);
        var box = FindScrollBox(root);
        if (box is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no scrollable box rendered", 0, 0);
        var pb = box.Box.PaddingBox;
        int right = Math.Min((int)pb.Right - 4, bitmap.Width - 1);
        int bottom = Math.Min((int)pb.Bottom - 4, bitmap.Height - 1);
        long vBar = 0, hBar = 0;
        for (int y = (int)pb.Top; y < bottom; y++)
        {
            var c = bitmap.GetPixel(right, y);
            if (c.Red < 0xE0 && ChannelSpread(c) < 24) vBar++;
        }
        for (int x = (int)pb.Left; x < right; x++)
        {
            var c = bitmap.GetPixel(x, bottom);
            if (c.Red < 0xE0 && ChannelSpread(c) < 24) hBar++;
        }
        var height = bottom - (int)pb.Top;
        var width = right - (int)pb.Left;
        if (vBar < height / 4)
            return Fail2(assertion, $"no vertical scrollbar bar at the box's right edge ({vBar}/{height} dark rows)");
        if (hBar < width / 4)
            return Fail2(assertion, $"no horizontal scrollbar bar at the box's bottom edge ({hBar}/{width} dark columns)");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"The blue and orange boxes below are the same width, and the blue box is in
    /// the upper-left corner of the black box": both clauses, read from the components.</summary>
    internal static WptRunner.RunResult SameWidthCorner(VisualCheck check, SKBitmap bitmap, int top)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var assertion = Describe(check);
        var colorA = check.ColorA ?? "blue";
        var colorB = check.ColorB ?? "orange";
        // The boxes sit inside the black container, whose border ring encloses them, so they
        // are never top-level components: take each colour's outermost shapes among all the
        // components (block-replaced-width-003/004, inline-block-/inline-replaced-width-004).
        var aShapes = TopLevel(components.Where(s => Matches(colorA, s.Color)).ToList());
        var bShapes = TopLevel(components.Where(s => Matches(colorB, s.Color)).ToList());
        if (aShapes.Count != 1 || bShapes.Count != 1)
            return Fail2(assertion, $"{aShapes.Count} {colorA} and {bShapes.Count} {colorB} box(es)");
        if (Math.Abs(aShapes[0].Width - bShapes[0].Width) > EdgeTolerance)
            return Fail2(assertion, $"widths differ: {colorA} {aShapes[0].Width}px vs {colorB} {bShapes[0].Width}px");
        // The corner clause: the {colorA} box sits inside the (larger) black container's
        // upper-left region. The container is the smallest other-coloured shape enclosing it.
        var container = components.Where(s => !Matches(colorA, s.Color) && !Matches(colorB, s.Color) &&
            s.Width > aShapes[0].Width + 20 && s.Height > aShapes[0].Height + 20 && s.Contains(aShapes[0]))
            .OrderBy(s => (long)s.Width * s.Height).ToList();
        if (container.Count == 0)
            return Fail2(assertion, $"no container box around the {colorA} box");
        var host = container[0];
        // Batch 7 (R4), block-replaced-width-001: "… and they are horizontally centered inside the
        // black box": both boxes' centres within 2px of the container's horizontal centre.
        if (check.Variant == "centered")
        {
            var centre = (host.Left + host.Right) / 2.0;
            foreach (var (shape, name) in new[] { (aShapes[0], colorA), (bShapes[0], colorB) })
                if (!host.Contains(shape) || Math.Abs((shape.Left + shape.Right) / 2.0 - centre) > 2)
                    return Fail2(assertion, $"the {name} box ({shape.Left}..{shape.Right}) is not centred in the container ({host.Left}..{host.Right})");
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        if (aShapes[0].Left - host.Left > host.Width / 3 || aShapes[0].Top - host.Top > host.Height / 3)
            return Fail2(assertion, $"the {colorA} box is not in the container's upper-left corner");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The region between consecutive boxes (by vertical order, over their
    /// horizontal overlap) is painted in the stated color.</summary>
    private static string? SpaceBetween(VisualCheck check, IReadOnlyList<Component> shapes, SKBitmap bitmap)
    {
        if (shapes.Count < 2) return $"{shapes.Count} top-level shapes below the instructions";
        if (shapes.Any(s => !s.Rectangular)) return "a shape below the instructions is not rectangular";
        var ordered = shapes.OrderBy(s => s.Top).ToList();
        var want = Named[check.Color!];
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        for (var k = 0; k < ordered.Count - 1; k++)
        {
            var (above, below) = (ordered[k], ordered[k + 1]);
            var gapTop = above.Bottom;
            var gapBottom = below.Top;
            if (gapBottom <= gapTop) continue;
            var overlapLeft = Math.Max(above.Left, below.Left);
            var overlapRight = Math.Min(above.Right, below.Right);
            if (overlapRight <= overlapLeft) return $"boxes {k} and {k + 1} do not overlap horizontally";
            long checkedPixels = 0, matching = 0;
            for (var y = gapTop; y < gapBottom; y++)
            for (var x = overlapLeft; x < overlapRight; x++)
            {
                checkedPixels++;
                if (Distance(pixels[y * width + x], want) <= 24) matching++;
            }
            if (checkedPixels == 0 || matching < checkedPixels * 9 / 10)
                return $"the space between boxes {k} and {k + 1} is not {check.Color}";
        }
        return null;
    }

private static string? StackThree(VisualCheck check, IReadOnlyList<Component> shapes, IReadOnlyList<Component>? nested = null, SKBitmap? bitmap = null, int top = 0)
    {
        // The corpus's stack cases sit beside their instruction paragraph, whose glyphs fragment
        // into dozens of components. Find the stack among the shapes: rectangular shapes at
        // least half the widest shape's width (the stacked rectangles dominate; glyph fragments
        // are narrow), then the three-band read below on whatever candidates assemble.
        // Only rectangles taller than a hairline are candidate bands: a link's underline or a
        // line of glyphs in the closing paragraph, wider than the stack, excluded every real
        // band from the wide set (margin-collapse-107..109 once glyph baselines snap to device
        // pixels and the glyph ink turns crisp).
        var bands = shapes.Where(s => s.Rectangular && s.Height > 3f).ToList();
        var widest = bands.Count > 0 ? bands.Max(x => x.Width) : 0f;
        var wide = bands.Where(s => s.Rectangular && s.Width >= widest / 2f).ToList();
        if (wide.Count >= 3)
        {
            // The wide-candidate stack read is INLINED (not a recursive StackThree call):
            // the recursion re-enters the wide filter on 61-shape input and blows the stack.
            var wOrdered = wide.OrderBy(s => s.Top).ToList();
            var ok = true;
            for (var k = 0; k < 2; k++)
                if (wOrdered[k + 1].Top < wOrdered[k].Bottom - EdgeTolerance) { ok = false; break; }
            // The stated condition still includes even spacing when the check asks for it: the
            // fast path must not accept a lopsided stack that the three-shape read rejects.
            if (ok && wOrdered.Max(s => s.Width) - wOrdered.Min(s => s.Width) <= EdgeTolerance)
                return check.Even ? UnevenGaps(wOrdered) : null;
        }
        if (shapes.Count != 3) return $"{shapes.Count} top-level shapes below the instructions";
        if (shapes.Any(s => !s.Rectangular)) return "a shape below the instructions is not rectangular";
        var ordered = shapes.OrderBy(s => s.Top).ToList();
        for (var k = 0; k < 2; k++)
            if (ordered[k + 1].Top < ordered[k].Bottom - EdgeTolerance)
                return $"rectangle {k + 1} overlaps rectangle {k}";
        if (ordered.Max(s => s.Width) - ordered.Min(s => s.Width) > EdgeTolerance)
            return "rectangle widths differ: " + string.Join(", ", ordered.Select(s => s.Width));
        return check.Even ? UnevenGaps(ordered) : null;
    }

    /// <summary>The first three rectangles of a top-ordered stack are evenly spaced, or why not.</summary>
    private static string? UnevenGaps(IReadOnlyList<Component> ordered)
    {
        var gap0 = ordered[1].Top - ordered[0].Bottom;
        var gap1 = ordered[2].Top - ordered[1].Bottom;
        return Math.Abs(gap0 - gap1) > 2 * EdgeTolerance ? $"the gaps differ: {gap0}px and {gap1}px" : null;
    }

    /// <summary>Every "Filler Text" element's ink sits in one horizontal band — the elements
    /// share a line.</summary>
    private static WptRunner.RunResult OneLine(SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var fillers = FindAllNodesByText(root, top, "filler text");
        if (fillers.Count < 2)
            return new(WptRunner.Cat.Unsupported, $"Visual check: only {fillers.Count} filler-text elements below the instructions", 0, 0);
        var tops = new List<int>();
        var bottoms = new List<int>();
        foreach (var filler in fillers)
        {
            var ink = ElementInk(bitmap, filler, 1, out _);
            if (ink.Count == 0)
                return new(WptRunner.Cat.Fail, "the filler text painted no ink", 1, 1, [new("one line", 1, "no ink")], 0);
            tops.Add(ink.Min(c => c.Top));
            bottoms.Add(ink.Max(c => c.Bottom));
        }
        var overlap = Math.Min(bottoms.Max(), bottoms.Min()) - Math.Max(tops.Max(), tops.Min());
        return overlap > 0
            ? new(WptRunner.Cat.Pass, Describe(new VisualCheck("one-line")), 1, 0, [new("one line", 0, null)], 0)
            : new(WptRunner.Cat.Fail, "the filler texts sit on different lines", 1, 1,
                [new("one line", 1, $"vertical overlap {overlap}px")], 0);
    }

    /// <summary>The stated-color lines have space between them; an optional marker bullet
    /// sits left of the lines. The lines are vertical (a left/right border) or horizontal (a
    /// top/bottom border, the padding-top/bottom-applies-to family): both colours must share
    /// one orientation, and the space is read across it.</summary>
    private static WptRunner.RunResult LinesSpaced(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        // Batch 7 (R4): "space between the blue and orange lines on all four sides" reads two
        // nested rings, and a stated marker position other than "left of the lines".
        if (check.Variant == "rings")
            return RingsSpaced(check, bitmap, components, shapes, assertion);
        var a = shapes.Where(s => Matches(check.ColorA!, s.Color) && s.Height > 3 * s.Width).ToList();
        var b = shapes.Where(s => Matches(check.ColorB!, s.Color) && s.Height > 3 * s.Width).ToList();
        var horizontal = false;
        if (a.Count == 0 && b.Count == 0)
        {
            // No vertical line of either colour: read horizontal lines (border-top/bottom
            // strips, §8.4 padding between them). Only when NEITHER colour has a vertical line,
            // so a page whose vertical pair is half missing keeps failing on that.
            a = shapes.Where(s => Matches(check.ColorA!, s.Color) && s.Width > 3 * s.Height).ToList();
            b = shapes.Where(s => Matches(check.ColorB!, s.Color) && s.Width > 3 * s.Height).ToList();
            horizontal = true;
        }
        // Batch 7 (R4): a stated marker position over boxes bordered on all four sides (margin-
        // applies-to-010): the lines are the sides of two nested rings.
        if (a.Count == 0 && b.Count == 0 && check.Bullet is not null)
            return RingsSpaced(check, bitmap, components, shapes, assertion);
        if (a.Count == 0 || b.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: missing lines ({a.Count} {check.ColorA}, {b.Count} {check.ColorB})", 1, 1,
                [new(assertion, 1, "a stated line color is missing")], 0);
        var gap = horizontal ? VerticalSpacing(a, b) : Spacing(a, b);
        if (gap <= 2 * EdgeTolerance)
            return new(WptRunner.Cat.Fail, $"{assertion}: no space between the {check.ColorA} and {check.ColorB} lines ({gap}px)", 1, 1,
                [new(assertion, 1, $"gap {gap}px")], 0);
        if (check.Marker && check.Bullet is { } position)
        {
            if (MarkerAt(shapes, a, b, position, horizontal) is { } missing)
                return new(WptRunner.Cat.Fail, $"{assertion}: {missing}", 1, 1, [new(assertion, 1, missing)], 0);
        }
        else if (check.Marker)
        {
            var leftmost = a.Concat(b).Min(s => s.Left);
            var bullets = shapes.Where(s => Math.Max(s.Width, s.Height) <= 24 &&
                s.Right <= leftmost + EdgeTolerance).ToList();
            if (bullets.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: no marker bullet to the left of the lines", 1, 1,
                    [new(assertion, 1, "no bullet")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);

        static int Spacing(List<Component> a, List<Component> b)
        {
            // The nearest horizontal distance between any stated-colour pair: a margin that
            // failed to apply puts a pair flush together (gap 0); any overlap also reads 0.
            var best = int.MaxValue;
            foreach (var x in a)
            foreach (var y in b)
            {
                var gap = Math.Max(Math.Max(y.Left - x.Right, x.Left - y.Right), 0);
                if (gap < best) best = gap;
            }
            return best;
        }

        static int VerticalSpacing(List<Component> a, List<Component> b)
        {
            // Horizontal lines: the nearest vertical distance between a pair; flush or
            // overlapping lines read 0.
            var best = int.MaxValue;
            foreach (var x in a)
            foreach (var y in b)
            {
                var gap = Math.Max(Math.Max(y.Top - x.Bottom, x.Top - y.Bottom), 0);
                if (gap < best) best = gap;
            }
            return best;
        }
    }

    /// <summary>Batch 7 (R4): where a stated marker bullet sits against the stated lines of a
    /// <c>lines-spaced</c> check. "between" (margin-left/right-applies-to-010): horizontally between
    /// the nearest A/B pair of vertical lines and level with them; "left-of-a"/"left-of-b" ("on the
    /// left-hand side of the blue box / the orange line"): wholly left of that colour's leftmost line,
    /// within 40px of it and within 40px of the lines' vertical span (the notes say the bullet need not
    /// align with either line). A bullet is a 2..24px ink piece that is not one of the lines. Null when
    /// the bullet is there, else what is missing.</summary>
    private static string? MarkerAt(IReadOnlyList<Component> shapes, List<Component> a, List<Component> b, string position,
        bool horizontal)
    {
        var lines = a.Concat(b).ToList();
        var bullets = shapes.Where(s => !lines.Contains(s) && Math.Max(s.Width, s.Height) <= 24 && Math.Min(s.Width, s.Height) >= 2).ToList();
        int spanTop = lines.Min(s => s.Top), spanBottom = lines.Max(s => s.Bottom);
        switch (position)
        {
            case "between":
            {
                if (horizontal) return "the lines are horizontal: no marker can sit between them side by side";
                var pair = a.SelectMany(x => b.Select(y => (L: x.Left <= y.Left ? x : y, R: x.Left <= y.Left ? y : x)))
                    .Where(p => p.R.Left > p.L.Right).OrderBy(p => p.R.Left - p.L.Right).FirstOrDefault();
                if (pair.R.Width == 0) return "no pair of separated lines";
                return bullets.Any(s => s.Left >= pair.L.Right - EdgeTolerance && s.Right <= pair.R.Left + EdgeTolerance &&
                                        s.Top < Math.Max(pair.L.Bottom, pair.R.Bottom) && s.Bottom > Math.Min(pair.L.Top, pair.R.Top))
                    ? null : "no marker bullet between the lines";
            }
            case "left-of-a" or "left-of-b":
            {
                var edge = (position == "left-of-a" ? a : b).Min(s => s.Left);
                return bullets.Any(s => s.Right <= edge + EdgeTolerance && s.Right >= edge - 40 &&
                                        s.Bottom > spanTop - 40 && s.Top < spanBottom + 40)
                    ? null : "no marker bullet on the left-hand side of the stated line";
            }
            default:
                return $"unknown marker position '{position}'";
        }
    }

    /// <summary>Batch 7 (R4): "there is space between the blue and orange lines on all four sides"
    /// (padding-applies-to-008/010: §8.4 padding on an inline or list-item box). The A-colour ring
    /// must enclose the B-colour ring, and on each side a scan from A's outer edge inward, through
    /// the middle of B, crosses A's line, then at least 3px of neither colour, then B's line. With
    /// a marker (<c>Bullet</c> "left-of-a") a bullet sits left of the A ring, level with it.</summary>
    private static WptRunner.RunResult RingsSpaced(VisualCheck check, SKBitmap bitmap, IReadOnlyList<Component> all,
        IReadOnlyList<Component> shapes, string assertion)
    {
        WptRunner.RunResult Fail(string detail) => new(WptRunner.Cat.Fail, $"{assertion}: {detail}", 1, 1, [new(assertion, 1, detail)], 0);
        var ringA = all.Where(s => Matches(check.ColorA!, s.Color)).OrderByDescending(s => (long)s.Width * s.Height).FirstOrDefault();
        var ringB = all.Where(s => Matches(check.ColorB!, s.Color)).OrderByDescending(s => (long)s.Width * s.Height).FirstOrDefault();
        if (ringA.Width == 0 || ringB.Width == 0)
            return Fail("a stated line colour is missing");
        if (!ringA.Contains(ringB))
            return Fail($"the {check.ColorB} lines are not inside the {check.ColorA} lines");
        int midX = (ringB.Left + ringB.Right) / 2, midY = (ringB.Top + ringB.Bottom) / 2;
        int Gap(int x, int y, int dx, int dy)
        {
            bool seenA = false;
            var gap = 0;
            for (; x >= ringA.Left && x < ringA.Right && y >= ringA.Top && y < ringA.Bottom; x += dx, y += dy)
            {
                var c = bitmap.GetPixel(x, y);
                if (Matches(check.ColorB!, c)) return seenA ? gap : -1;
                if (Matches(check.ColorA!, c)) { if (gap > 0) return -1; seenA = true; continue; }
                if (seenA) gap++;
            }
            return -1;
        }
        var gaps = new[] { ("left", Gap(ringA.Left, midY, 1, 0)), ("right", Gap(ringA.Right - 1, midY, -1, 0)),
                           ("top", Gap(midX, ringA.Top, 0, 1)), ("bottom", Gap(midX, ringA.Bottom - 1, 0, -1)) };
        if (gaps.FirstOrDefault(g => g.Item2 < 3) is { Item1: { } side } bad)
            return Fail($"no space between the lines on the {side} ({string.Join(", ", gaps.Select(g => $"{g.Item1} {g.Item2}px"))})");
        if (check.Marker && check.Bullet is { } position)
        {
            // "left-of-a": left of the outer ring; "left-of-b": left of the inner ring, so between
            // the two rings' left sides.
            var (edge, floor, owner) = position switch
            {
                "left-of-a" => (ringA.Left, ringA.Left - 40, check.ColorA),
                "left-of-b" => (ringB.Left, ringA.Left, check.ColorB),
                _ => (int.MinValue, int.MinValue, null),
            };
            if (owner is null) return Fail($"no '{position}' marker reading for nested rings");
            if (!all.Any(s => !s.Equals(ringA) && !s.Equals(ringB) && Math.Max(s.Width, s.Height) <= 24 && Math.Min(s.Width, s.Height) >= 2 &&
                              s.Right <= edge + EdgeTolerance && s.Left >= floor && s.Top < ringB.Bottom && s.Bottom > ringB.Top))
                return Fail($"no marker bullet on the left-hand side of the {owner} box");
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>Every thin bar on the left has a same-coloured box of the same height among
    /// the boxes (margin-collapse-with-clearance targets).</summary>
    private static WptRunner.RunResult BarsMatch(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var thin = components.Where(s => s.Width <= 14 && s.Height >= 20 && Named.ContainsValue(s.Color)).ToList();
        // "The coloured bars on the LEFT ... the coloured boxes in the black box": a thin
        // component inside the black box is part of a box, not a bar. margin-collapse-clear-000's
        // silver box is the 10px padding-right strip of the parent that the orange child covers
        // elsewhere (§8.4), so it reads as a thin component inside the box. The black box is
        // the largest shape below the instructions; without one every thin shape is a bar.
        var container = components.Count > 0 ? components.MaxBy(s => (long)s.Width * s.Height) : default;
        var boxesLeft = components.Count > 0 && container.Width > 14 ? container.Left : int.MaxValue;
        var bars = thin.Where(s => s.Left < boxesLeft).ToList();
        if (bars.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no coloured bars below the instructions", 1, 1,
                [new(assertion, 1, "no bars")], 0);
        foreach (var bar in bars)
        {
            // A box is wider than a bar (14px+), or, when the visible part of the box is a
            // narrow strip, at least as wide as the bar, right of the bars and level with it:
            // same top and height within 2px, so it is the box the bar marks.
            var match = components.Where(s => !bars.Contains(s) && MatchesColor(s.Color, bar.Color) &&
                                              Math.Abs(s.Height - bar.Height) <= 2 &&
                                              (s.Width > 14 || (s.Width >= bar.Width && s.Left >= boxesLeft &&
                                                                Math.Abs(s.Top - bar.Top) <= 2))).ToList();
            if (match.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: the {bar.Color} bar ({bar.Width}x{bar.Height} at {bar.Left},{bar.Top}) has no matching box", 1, 1,
                    [new(assertion, 1, $"no same-colour {bar.Height}px box")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);

        static bool MatchesColor(SKColor a, SKColor b) => Distance(a, b) <= 24;
    }

    /// <summary>The stated-color box's ink reaches the bottom of the rendered viewport.</summary>
    private static WptRunner.RunResult ViewportBottom(VisualCheck check, SKBitmap bitmap)
    {
        var assertion = Describe(check);
        var height = bitmap.Height;
        var width = bitmap.Width;
        var pixels = bitmap.Pixels;
        // The box's ink is expected to touch the bottom edge — that is the stated condition,
        // so the scan reads the last rows directly instead of flagging them clipped.
        var inkAtBottom = 0;
        var colors = new Dictionary<uint, long>();
        for (var y = height - 3; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var p = pixels[y * width + x];
            if (p == 0 || (SKColor)p is { Red: 255, Green: 255, Blue: 255 }) continue;
            inkAtBottom++;
            colors[(uint)p] = colors.GetValueOrDefault((uint)p) + 1;
        }
        var dominant = colors.Count > 0 ? new SKColor(colors.MaxBy(kv => kv.Value).Key) : SKColors.White;
        return inkAtBottom > 50 && Matches(check.Color!, dominant)
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: the {check.Color} box does not reach the bottom of the viewport", 1, 1,
                [new(assertion, 1, $"bottom ink {inkAtBottom}px, dominant {dominant}")], 0);
    }

    /// <summary>A small square of the stated color sits at each corner of the stated box.</summary>
    private static WptRunner.RunResult Corners(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var pool = components;
        var box = pool.FirstOrDefault(s => s.Rectangular && Math.Min(s.Width, s.Height) >= 40 &&
            (check.BoxColor is null || Matches(check.BoxColor, s.Color)));
        if (box.Width == 0)
            box = pool.FirstOrDefault(s => !s.Rectangular && (long)s.Width * s.Height >= 10000 &&
                (check.BoxColor is null || Matches(check.BoxColor, s.Color)));
        // A square that carries a label (box-offsets-*-pos-001's white TL/TR/BL/BR) splits into
        // several components around the glyphs; its pieces touch or overlap, so count each
        // cluster of touching pieces once, by its bounding box. Every piece of the colour joins
        // (a larger shape too), and a cluster must still fit the 40px square bound, so a square
        // grown into a larger shape, or pieces spread over a larger area, never count.
        var squares = MergeTouching(pool.Where(s => Matches(check.Color!, s.Color)).ToList())
            .Where(s => Math.Max(s.Width, s.Height) <= 40).ToList();
        if (box.Width == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no box below the instructions", 1, 1, [new(assertion, 1, "no box")], 0);
        if (squares.Count != 4)
            return new(WptRunner.Cat.Fail, $"{assertion}: {squares.Count} {check.Color} squares (want 4)", 1, 1,
                [new(assertion, 1, "wrong square count")], 0);
        var covered = new List<string>();
        foreach (var (name, x, y) in new[] { ("upper-left", box.Left, box.Top), ("upper-right", box.Right, box.Top),
                                            ("lower-left", box.Left, box.Bottom), ("lower-right", box.Right, box.Bottom) })
        {
            // "At" a corner: the square covers the corner point (within 2px), whether it is
            // centred on it or sits inside it (box-offsets-*-pos-001: left/top/right/bottom: 0
            // put each 25px square inside the padding box's corner, its centre 12.5px away).
            if (squares.Any(s => s.Left - 2 <= x && x <= s.Right + 2 && s.Top - 2 <= y && y <= s.Bottom + 2))
                covered.Add(name);
        }
        return covered.Count == 4
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: corners not covered: {string.Join(", ", new[] { "upper-left", "upper-right", "lower-left", "lower-right" }.Except(covered))}", 1, 1,
                [new(assertion, 1, $"{covered.Count}/4 corners")], 0);
    }

    /// <summary>Components merged into clusters whose bounding boxes touch or overlap
    /// (within 1px), each cluster reported as one component spanning its pieces.</summary>
    internal static List<Component> MergeTouching(List<Component> pieces)
    {
        var clusters = pieces.Select(p => p).ToList();
        for (var merged = true; merged;)
        {
            merged = false;
            for (var i = 0; i < clusters.Count && !merged; i++)
                for (var j = i + 1; j < clusters.Count && !merged; j++)
                {
                    var (a, b) = (clusters[i], clusters[j]);
                    if (a.Left > b.Right + 1 || b.Left > a.Right + 1 || a.Top > b.Bottom + 1 || b.Top > a.Bottom + 1) continue;
                    clusters[i] = new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right),
                        Math.Max(a.Bottom, b.Bottom), a.Rectangular && b.Rectangular, a.Color);
                    clusters.RemoveAt(j);
                    merged = true;
                }
        }
        return clusters;
    }

    /// <summary>Two bars of colorA with a colorB bar of the same width between them.</summary>
    private static WptRunner.RunResult ThreeBars(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        var outer = shapes.Where(s => Matches(check.ColorA!, s.Color)).ToList();
        var middle = shapes.Where(s => Matches(check.ColorB!, s.Color)).ToList();
        if (outer.Count != 2 || middle.Count != 1)
            return new(WptRunner.Cat.Fail, $"{assertion}: {outer.Count} {check.ColorA} bars and {middle.Count} {check.ColorB} bar", 1, 1,
                [new(assertion, 1, "wrong bar counts")], 0);
        var widths = outer.Select(s => s.Width).Concat([middle[0].Width]).ToList();
        if (widths.Max() - widths.Min() > 2 * EdgeTolerance)
            return new(WptRunner.Cat.Fail, $"{assertion}: the bars' widths differ ({string.Join(", ", widths)})", 1, 1,
                [new(assertion, 1, "unequal bars")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>A thin line of the stated color sits directly above/below/left/right of the
    /// instruction paragraph, or of every occurrence of the stated word.</summary>
    private static WptRunner.RunResult TextBand(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string sentence, string path)
    {
        var assertion = Describe(check);
        List<LayoutNode> targets;
        if (check.Needle is { } needle)
        {
            // "every occurrence of the word" is the element that RENDERS the word, not every
            // ancestor whose recursive text contains it.
            targets = FindAllNodesByText(root, top, needle, deepest: true);
            if (targets.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: no occurrence of '{needle}' below the instructions", 1, 1,
                    [new(assertion, 1, "needle not found")], 0);
        }
        else
        {
            var node = InstructionNode(root, sentence);
            if (node is null)
                return new(WptRunner.Cat.Unsupported, "Visual check: no paragraph below the instructions", 0, 0);
            targets = [node];
        }
        foreach (var target in targets)
        {
            var ink = ElementInk(bitmap, target, 10, out var box);
            var text = ink.Where(c => c.Height > 5).ToList();
            if (text.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: the target painted no readable ink", 1, 1,
                    [new(assertion, 1, "no ink")], 0);
            int textTop = text.Min(c => c.Top), textBottom = text.Max(c => c.Bottom);
            int textLeft = text.Min(c => c.Left), textRight = text.Max(c => c.Right);
            bool IsBand(Component c) => c.Height <= 6 && c.Width >= (textRight - textLeft) / 3;
            bool IsColumn(Component c) => c.Width <= 6 && c.Height >= (textBottom - textTop) / 3;
            // The line may sit right above the word's own ink, or on the element's own border
            // edge: a tall cell centers its text, so the border-top that belongs to the word
            // can be 20px above the glyphs (c5518's second row).
            var edge = target.Box.BorderBox;
            var bands = ink.Where(c => check.Side is "above" or "below" ? IsBand(c) : IsColumn(c)).Where(c =>
                check.Side == "above" ? c.Bottom > textTop - 10 && c.Bottom <= textTop + 2 || Math.Abs(c.Bottom - edge.Top) <= 3 :
                check.Side == "below" ? c.Top >= textBottom - 2 && c.Top < textBottom + 10 || Math.Abs(c.Top - edge.Bottom) <= 3 :
                check.Side == "left" ? c.Right > textLeft - 10 && c.Right <= textLeft + 2 || Math.Abs(c.Right - edge.Left) <= 3 :
                c.Left >= textRight - 2 && c.Left < textRight + 10 || Math.Abs(c.Left - edge.Right) <= 3).ToList();
            if (check.Count is { } want && bands.Count < want)
                return new(WptRunner.Cat.Fail, $"{assertion}: {bands.Count} {check.Color} line(s) {check.Side} the text (want {want})", 1, 1,
                    [new(assertion, 1, $"{bands.Count}/{want} bands")], 0);
            if (check.Count is null && bands.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: no {check.Color} line {check.Side} the text", 1, 1,
                    [new(assertion, 1, "no band")], 0);
            if (check.Color is { } color && bands.Any(b => !Matches(color, b.Color)))
                return new(WptRunner.Cat.Fail, $"{assertion}: a line beside the text is not {color}", 1, 1,
                    [new(assertion, 1, "band color")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>Three overlapping boxes paint bottom-to-top in the stated colour order: each
    /// overlap region shows the higher box's colour.</summary>
    private static WptRunner.RunResult StackOrder(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var colors = check.Colors!;
        var boxes = new List<Component>();
        foreach (var name in colors)
        {
            var ofColor = components.Where(s => Matches(name, s.Color)).ToList();
            if (ofColor.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: no {name} box below the instructions", 1, 1,
                    [new(assertion, 1, $"{name} missing")], 0);
            boxes.Add(ofColor.OrderBy(s => -(long)s.Width * s.Height).First());
        }
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        for (var lower = 0; lower < boxes.Count - 1; lower++)
        {
            var topBox = boxes[lower + 1];
            var iLeft = Math.Max(boxes[lower].Left, topBox.Left);
            var iRight = Math.Min(boxes[lower].Right, topBox.Right);
            var iTop = Math.Max(boxes[lower].Top, topBox.Top);
            var iBottom = Math.Min(boxes[lower].Bottom, topBox.Bottom);
            if (iRight - iLeft <= 2 || iBottom - iTop <= 2)
                return new(WptRunner.Cat.Fail, $"{assertion}: the {colors[lower]} and {colors[lower + 1]} boxes do not overlap", 1, 1,
                    [new(assertion, 1, "no overlap")], 0);
            // Where the boxes overlap, the lower box's colour must be gone — the higher box
            // (or any even higher one) paints there. The overlap centre can be covered by a
            // third box, so the whole region is counted, not sampled.
            long lowerPixels = 0, total = 0;
            for (var y = iTop; y < iBottom; y++)
            for (var x = iLeft; x < iRight; x++)
            {
                total++;
                if (Distance(new SKColor((uint)pixels[y * width + x]), boxes[lower].Color) <= 32)
                    lowerPixels++;
            }
            if (lowerPixels > total / 50)
                return new(WptRunner.Cat.Fail, $"{assertion}: the {colors[lower]} box paints over the {colors[lower + 1]} box ({lowerPixels * 100 / total}% of the overlap)", 1, 1,
                    [new(assertion, 1, "wrong paint order")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }
}
