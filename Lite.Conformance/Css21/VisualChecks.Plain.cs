using Lite.Conformance.Wpt;
using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

/// <summary>Conditions no reference page can draw: a page with nothing on it but its
/// instructions, and boxes whose content is left to the user agent.
/// <list type="bullet">
/// <item><c>nothing-below</c>: "there is nothing displayed below" — every pixel under the
/// instructions is the page's background colour.</item>
/// <item><c>one-character-boxes</c>: "there is only a single character in each box below or the
/// box is empty" (control-characters-001/002) — exactly <c>Count</c> bordered boxes paint all
/// four of their sides, and what each holds is no wider than one character. Which glyph a
/// control character shows is the user agent's choice, so no reference can name it.</item>
/// <item><c>half-dotted-border</c>: "the left half of the black box below has green dotted
/// border" (column-border-001/002) — the dots run along the box's left, top and bottom edges and
/// down its middle, and nowhere else. How many dots a side holds is the user agent's choice.</item>
/// </list></summary>
internal static partial class VisualChecks
{
    internal static readonly HashSet<string> PlainKinds = ["nothing-below", "one-character-boxes", "half-dotted-border"];

    internal static string PlainDescribe(VisualCheck check) => check.Kind switch
    {
        "nothing-below" => "nothing is displayed below the instructions",
        "half-dotted-border" => $"a dotted {check.ColorB} border runs around the left half of the {check.ColorA} box",
        _ => $"{check.Count} bordered boxes hold at most one character each",
    };

    private static WptRunner.RunResult PlainCheck(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = PlainDescribe(check);
        var background = bitmap.GetPixel(0, 0);
        // The instructions themselves must be on the page, or a blank render would pass.
        if (top <= 0 || !AnyInk(bitmap, new SKRectI(0, 0, bitmap.Width, top), background))
            return new(WptRunner.Cat.Unsupported, "Visual check: the instructions were not found on the page", 0, 0);
        if (check.Kind == "nothing-below")
            return PaintedBounds(bitmap, new SKRectI(0, top, bitmap.Width, bitmap.Height), background) is { } ink
                ? Fail2(assertion, $"something paints at ({ink.Left},{ink.Top})..({ink.Right},{ink.Bottom})")
                : Passed(assertion);

        if (check.Kind == "half-dotted-border")
            return HalfDottedBorder(check, bitmap, top, background) is { } failure ? Fail2(assertion, failure) : Passed(assertion);

        var boxes = new List<LayoutNode>();
        void Collect(LayoutNode node)
        {
            if (node.TagName == "DIV" && node.Box.BorderBox.Top >= top - 1) boxes.Add(node);
            foreach (var child in node.Children) Collect(child);
        }
        Collect(root);
        if (boxes.Count != check.Count) return Fail2(assertion, $"{boxes.Count} boxes, not {check.Count}");
        foreach (var node in boxes)
        {
            var outer = SKRectI.Round(node.Box.BorderBox);
            var inner = SKRectI.Round(node.Box.PaddingBox);
            var where = $"the box at y={outer.Top}";
            if (outer.Top < 0 || outer.Bottom > bitmap.Height || outer.Left < 0 || outer.Right > bitmap.Width)
                return new(WptRunner.Cat.Unsupported, $"Visual check: {where} reaches outside the viewport", 0, 0);
            if (inner.Left <= outer.Left || inner.Top <= outer.Top || inner.Right >= outer.Right || inner.Bottom >= outer.Bottom)
                return Fail2(assertion, $"{where} has no border");
            for (var x = outer.Left; x < outer.Right; x++)
                if (bitmap.GetPixel(x, outer.Top) == background || bitmap.GetPixel(x, outer.Bottom - 1) == background)
                    return Fail2(assertion, $"{where} has a gap in its border at x={x}");
            for (var y = outer.Top; y < outer.Bottom; y++)
                if (bitmap.GetPixel(outer.Left, y) == background || bitmap.GetPixel(outer.Right - 1, y) == background)
                    return Fail2(assertion, $"{where} has a gap in its border at y={y}");
            // One character is at most an em wide, plus the antialiased pixel at either side.
            var em = node.GetFontSize();
            if (PaintedBounds(bitmap, inner, background) is { } content && content.Width > em + 2f)
                return Fail2(assertion, $"{where} holds {content.Width}px of ink, more than one {em}px character");
        }
        return Passed(assertion);
    }

    private static string? HalfDottedBorder(VisualCheck check, SKBitmap bitmap, int top, SKColor background)
    {
        var (boxColor, dotColor) = (Named[check.ColorA!], Named[check.ColorB!]);
        if (PaintedBounds(bitmap, new SKRectI(0, top, bitmap.Width, bitmap.Height), background) is not { } box)
            return "nothing paints below the instructions";
        // Every pixel is the box's colour, the dots', or a blend of the two at a dot's rim.
        bool Dot(int x, int y) => ChannelDistance(bitmap.GetPixel(x, y), dotColor) <= 48;
        var (left, up, right, down) = (int.MaxValue, int.MaxValue, -1, -1);
        for (var y = box.Top; y < box.Bottom; y++)
            for (var x = box.Left; x < box.Right; x++)
            {
                if (Dot(x, y)) (left, up, right, down) = (Math.Min(left, x), Math.Min(up, y), Math.Max(right, x + 1), Math.Max(down, y + 1));
                else if (bitmap.GetPixel(x, y) == background) return $"the {check.ColorA} box has a hole at ({x},{y})";
            }
        if (right < 0) return $"no {check.ColorB} paints";
        // The side's thickness: how many columns in from the left hold dots, away from the corners.
        var (quarter, thickness) = ((down - up) / 4, 0);
        while (thickness < right - left && Enumerable.Range(up + quarter, Math.Max(1, 2 * quarter)).Any(y => Dot(left + thickness, y))) thickness++;
        if (thickness is < 2 or > 12) return $"the left side is {thickness}px thick";
        if (left > box.Left + 1 || up > box.Top + 1 || down < box.Bottom - 1)
            return $"the dots reach ({left},{up})..({right},{down}), not the edges of the box at ({box.Left},{box.Top})..({box.Right},{box.Bottom})";
        var middle = (box.Left + box.Right) / 2f;
        if (MathF.Abs(right - thickness / 2f - middle) > thickness) return $"the right side is at x={right}, the middle of the box at {middle}";
        for (var y = up + thickness; y < down - thickness; y++)
            for (var x = left + thickness; x < right - thickness; x++)
                if (ChannelDistance(bitmap.GetPixel(x, y), boxColor) > 0) return $"something paints inside the border at ({x},{y})";
        foreach (var (name, length, on) in new (string, int, Func<int, bool>)[]
                 {
                     ("top", right - left, i => Dot(left + i, up + thickness / 2)),
                     ("bottom", right - left, i => Dot(left + i, down - 1 - thickness / 2)),
                     ("left", down - up, i => Dot(left + thickness / 2, up + i)),
                     ("right", down - up, i => Dot(right - 1 - thickness / 2, up + i)),
                 })
        {
            // Dots, not a line and not dashes: many short pieces, spread over the whole side.
            var starts = Enumerable.Range(0, length).Where(i => on(i) && (i == 0 || !on(i - 1))).ToList();
            var inked = Enumerable.Range(0, length).Count(on);
            if (starts.Count < 5 || inked > length * 3 / 4 || inked / starts.Count > 2 * thickness)
                return $"the {name} side is {starts.Count} pieces covering {inked} of {length}px";
            if (starts.Zip(starts.Skip(1)).Any(pair => pair.Second - pair.First > 4 * thickness))
                return $"the {name} side has a gap";
        }
        return null;
    }

    private static bool AnyInk(SKBitmap bitmap, SKRectI region, SKColor background) =>
        PaintedBounds(bitmap, region, background) is not null;

    /// <summary>The bounding box of every pixel in the region that is not the background.</summary>
    private static SKRectI? PaintedBounds(SKBitmap bitmap, SKRectI region, SKColor background)
    {
        var (left, top, right, bottom) = (int.MaxValue, int.MaxValue, -1, -1);
        for (var y = region.Top; y < region.Bottom; y++)
            for (var x = region.Left; x < region.Right; x++)
                if (bitmap.GetPixel(x, y) != background)
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
        return right < 0 ? null : new SKRectI(left, top, right, bottom);
    }
}
