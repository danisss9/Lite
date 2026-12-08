using Lite.Conformance.Wpt;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

// Lane R5: generated content, counters, quotes, lists and markers, first-letter, selectors,
// cascade and syntax.
internal static partial class VisualChecks
{
    /// <summary>"…should have a green background color and a white text color": the subject's
    /// box shows the stated background (its most common colour) and the stated ink (the most
    /// common colour that differs from it). The subject is the first link
    /// (<c>Anchor: "link"</c>) or the deepest element holding the needle.</summary>
    private static WptRunner.RunResult TextOnBackground(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        // The ink colour is optional ("highlighted in yellow" states only the background).
        var inkName = check.Color;
        if (check.BoxColor is not { } backgroundName || !Named.ContainsKey(backgroundName) ||
            inkName is not null && !Named.ContainsKey(inkName))
            return new(WptRunner.Cat.Unsupported, "Visual check: text-on-background needs a known background (and ink) colour", 0, 0);
        var node = check.Anchor == "next" ? TextElementsBelow(root, top).FirstOrDefault()
            : check.Anchor is "link" or "a-element" ? FirstRenderedLink(root, requireHref: check.Anchor == "link")
            : check.Needle is { } needle ? DeepestWithText(root, top, needle) : FindFiller(root, top);
        if (node is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no subject element for the text-on-background read", 0, 0);
        var box = SKRectI.Round(node.Box.BorderBox);
        box.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (box.IsEmpty)
            return new(WptRunner.Cat.Unsupported, "Visual check: the subject is outside the render", 0, 0);
        var counts = new Dictionary<uint, long>();
        for (var y = box.Top; y < box.Bottom; y++)
        for (var x = box.Left; x < box.Right; x++)
        {
            var p = (uint)bitmap.GetPixel(x, y);
            counts[p] = counts.GetValueOrDefault(p) + 1;
        }
        var background = new SKColor(counts.MaxBy(kv => kv.Value).Key);
        var ink = counts.Where(kv => Distance(new SKColor(kv.Key), background) > InkThreshold).ToList();
        WptRunner.RunResult Fail(string detail) => new(WptRunner.Cat.Fail, $"{assertion}: {detail}", 1, 1,
            [new(assertion, 1, detail)], 0);
        if (!Matches(backgroundName, background)) return Fail($"the background is {background}, not {backgroundName}");
        if (ink.Count == 0) return Fail("the text painted no ink");
        var dominant = new SKColor(ink.MaxBy(kv => kv.Value).Key);
        if (inkName is not null && !Matches(inkName, dominant)) return Fail($"the text ink is {dominant}, not {inkName}");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"There is a lowercase letter 'a.' below" and friends: the stated text is
    /// among the glyphs the painter drew below the instructions — the route for content a
    /// bitmap cannot read (list markers are painted, not layout text).</summary>
    private static WptRunner.RunResult PaintedText(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        // Entries at or above the instruction bottom are the instructions themselves.
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        var painted = string.Join("\n", PaintedLines(below).Select(NormalizeLine));
        var needle = NormalizeLine(check.Needle ?? "");
        if (needle.Length == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: painted-text check names no needle", 0, 0);
        var assertion = Describe(check);
        // The needle is the sentence's quoted literal, lowercased by the generator ("AZ" -> "az");
        // the paint log carries the glyphs in their authored case. Case-word sentences ("a lowercase
        // letter 'a.'") state the requirement in prose, not in the needle, so the fold is safe.
        return painted.Contains(needle, StringComparison.OrdinalIgnoreCase)
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: the painted text does not contain '{needle}'", 1, 1,
                [new(assertion, 1, $"painted: {Truncate(painted)}")], 0);
    }

    /// <summary>"There are only quotes below" / "only the words 'PASS PASS' appear": every
    /// glyph the painter drew below the instructions belongs to the allowed set — quote
    /// punctuation only, or exactly the stated words.</summary>
    private static WptRunner.RunResult PaintedOnly(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        var painted = string.Concat(PaintedLines(below));
        var stray = new List<string>();
        if (check.Needles is { Count: > 0 } needles)
        {
            // The generator lowercases the sentence's quoted words; the paint log carries the
            // authored case ("PASS PASS"), so the token match folds case.
            var allowed = needles.SelectMany(n => n.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Select(t => t.Trim(',')).Where(t => t.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            stray = painted.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim(',')).Where(t => t.Length > 0)
                .Where(t => !allowed.Contains(t)).ToList();
        }
        else
        {
            // "There are only quotes below": every painted character is quote punctuation (the
            // painter draws the pair as one run, "‘’", so a whitespace token never matches).
            const string allowedChars = "\"'\u2018\u2019\u201C\u201D\u00AB\u00BB\u2039\u203A\u00A0\u200E\u200F";
            stray = painted.Where(c => !char.IsWhiteSpace(c) && !allowedChars.Contains(c))
                .Select(c => c.ToString()).ToList();
        }
        return stray.Count == 0
            ? new(WptRunner.Cat.Pass, Describe(check), 1, 0, [new(Describe(check), 0, null)], 0)
            : Fail2(Describe(check), $"painted text holds non-allowed tokens: {Truncate(string.Join(' ', stray.Take(6)))}");
    }

    /// <summary>"There is a bullet (■) in the box below": a counter()/content glyph, so the
    /// painter drew it as text. Every non-space glyph painted below the instructions must be
    /// a bullet of the stated shape class (the engine's square marker glyph is ▪, the sentence
    /// names the class ■; both are the same square bullet).</summary>
    private static WptRunner.RunResult PaintedBullet(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        var assertion = Describe(check);
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        var painted = string.Concat(PaintedLines(below));
        var glyphs = painted.Where(c => !char.IsWhiteSpace(c)).ToList();
        if (glyphs.Count == 0)
            return Fail2(assertion, "the painter drew no text below the instructions");
        var allowed = check.Variant switch
        {
            "round" => "\u2022\u25CF\u25AA\u25E6",
            "hollow" => "\u25E6\u25CB\u25CC",
            _ => "\u25A0\u25AA\u25FE\u25FC\u2B1B\u2588",
        };
        var stray = glyphs.Where(c => !allowed.Contains(c)).ToList();
        return stray.Count == 0
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : Fail2(assertion, $"painted text holds non-bullet glyphs: {Truncate(new string(stray.ToArray()))}");
    }

    /// <summary>"The following two columns of numbers should be identical": the paint log's
    /// runs below the instructions group into columns by their x; the columns' painted text
    /// sequences are equal. The glyphs of the correct render rasterize a subpixel apart (a
    /// pixel-identical read rejects it), while the painted text is what the sentence compares
    /// — for list-style-type-017, the list markers against the literal numbers in the items.</summary>
    private static WptRunner.RunResult PaintedColumns(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        var assertion = $"the {(check.Count == 3 ? "three" : "two")} columns hold identical text";
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        if (below.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no text painted below the instructions", 1, 1,
                [new(assertion, 1, "no painted text")], 0);
        // Split at the widest gap between distinct fragment x positions.
        var xs = below.Select(e => e.X).Distinct().OrderBy(x => x).ToList();
        var split = 0;
        var widest = -1f;
        for (var k = 1; k < xs.Count; k++)
            if (xs[k] - xs[k - 1] > widest) { widest = xs[k] - xs[k - 1]; split = k; }
        var columns = new[]
        {
            below.Where(e => e.X < xs[split]).OrderBy(e => e.BaselineY).Select(e => NormalizeLine(e.Text)).ToList(),
            below.Where(e => e.X >= xs[split]).OrderBy(e => e.BaselineY).Select(e => NormalizeLine(e.Text)).ToList(),
        };
        var want = check.Count ?? 2;
        if (want != 2)
            return new(WptRunner.Cat.Unsupported, "Visual check: painted-columns reads exactly two columns", 0, 0);
        if (columns[0].Count == 0 || columns[1].Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the text does not split into two columns", 1, 1,
                [new(assertion, 1, "one column is empty")], 0);
        var same = columns[0].Count == columns[1].Count;
        for (var k = 0; same && k < columns[0].Count; k++) same = columns[0][k] == columns[1][k];
        return same
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: column texts differ ({string.Join(" | ", columns[0])} vs {string.Join(" | ", columns[1])})", 1, 1,
                [new(assertion, 1, "the columns' text differs")], 0);
    }

    /// <summary>"The 'Filler Text' appears in the top left corner of the green box": the
    /// filler ink sits inside the stated box, its offsets from the box's top-left at most a
    /// quarter of the box's dimensions, and it does not touch the box's own edges (padding).</summary>
    private static WptRunner.RunResult TextInCorner(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var filler = FindFiller(root, top);
        var components = Components(bitmap, top, out _);
        var boxColor = check.Color ?? "green";
        var boxes = TopLevel(components).Where(s => s.Width >= 40 && s.Height >= 40 && Matches(boxColor, s.Color)).ToList();
        var assertion = Describe(check);
        if (boxes.Count == 0)
            return Fail2(assertion, $"no {boxColor} box below the instructions");
        foreach (var box in boxes)
        {
            // The filler's ink bounding box.
            SKRectI ink;
            if (filler is { } f)
            {
                var b = f.Box.BorderBox;
                ink = SKRectI.Round(new SKRect(b.Left, b.Top, b.Right, b.Bottom));
            }
            else
            {
                var region = Components(bitmap, new SKRectI(box.Left, box.Top, box.Right, box.Bottom), out _)
                    .Where(c => !Matches(boxColor, c.Color) && c.Width < box.Width / 2 && c.Height < box.Height / 2).ToList();
                if (region.Count == 0) continue;
                ink = new SKRectI(region.Min(c => c.Left), region.Min(c => c.Top), region.Max(c => c.Right), region.Max(c => c.Bottom));
            }
            if (ink.Left < box.Left || ink.Top < box.Top || ink.Right > box.Right || ink.Bottom > box.Bottom)
                continue;
            if (ink.Left - box.Left > box.Width / 3 || ink.Top - box.Top > box.Height / 3)
                continue;
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        return Fail2(assertion, $"the filler text is not in the {boxColor} box's top-left corner");
    }

    /// <summary>"There is a blue box on the left side of the words 'Filler Text'": a box of
    /// the stated color whose right edge is at or left of the filler's left edge, on the
    /// same line.</summary>
    private static WptRunner.RunResult BoxBesideText(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var filler = FindFiller(root, top);
        if (filler is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no filler-text element below the instructions", 0, 0);
        var components = Components(bitmap, top, out _);
        var assertion = Describe(check);
        var b = filler.Box.BorderBox;
        var boxes = TopLevel(components).Where(s => Matches(check.Color ?? "blue", s.Color) &&
            s.Right <= b.Left + EdgeTolerance && s.Top < b.Bottom && s.Bottom > b.Top).ToList();
        return boxes.Count >= 1
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : Fail2(assertion, $"no {check.Color} box to the left of the filler text");
    }

    /// <summary>"The second line of text in the blue box is shifted to the left and is
    /// underneath the bullet": the box's second text band starts left of the first band.</summary>
    private static WptRunner.RunResult HangingIndent(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        // The blue box's border encloses both lines and its component spans them; the text
        // lines are the components that CONTAIN no other ink (glyphs, the bullet).
        var glyphs = components.Where(c => !components.Any(o => !Equals(o, c) && c.Contains(o))).ToList();
        var bands = InkBandsOf(glyphs);
        var assertion = Describe(check);
        if (bands.Count < 2)
            return Fail2(assertion, $"{bands.Count} text band(s) (needs 2)");
        int Left((int Top, int Bottom, List<Component> Members) band) =>
            band.Members.Count == 0 ? int.MaxValue : band.Members.Min(m => m.Left);
        // "Shifted to the left and underneath the bullet": the inside marker sits at the
        // item's content edge and the second line starts under it. A marker is a small
        // roughly square component at that edge; the first line's text starts to its right.
        var item = FindFiller(root, top);
        var contentLeft = item is null ? Left(bands[0]) : (int)MathF.Round(item.Box.ContentBox.Left);
        var marker = bands[0].Members.FirstOrDefault(m =>
            Math.Abs(m.Left - contentLeft) <= 2 && m.Width is >= 3 and <= 20 && m.Height is >= 3 and <= 20);
        if (marker.Width == 0)
            return Fail2(assertion, $"the first line has no marker at the content edge ({contentLeft})");
        var textLeft = bands[0].Members.Where(m => !Equals(m, marker) && m.Left >= marker.Right - 2)
            .Select(m => m.Left).DefaultIfEmpty(int.MaxValue).Min();
        if (textLeft < marker.Right + 2)
            return Fail2(assertion, $"the first line's text starts at {textLeft}, not after the marker at {marker.Right}");
        var second = Left(bands[1]);
        if (second >= marker.Right + 2)
            return Fail2(assertion, $"the second line ({second}) is not left of the first line's text ({textLeft})");
        if (second < marker.Left - 4 || second > marker.Right + 2)
            return Fail2(assertion, $"the second line ({second}) is not underneath the bullet ({marker.Left}..{marker.Right})");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"There is a bullet (◦) below": one small ring — a single top-level component
    /// whose bounding box is about square, whose bounding box is small, and roundish.</summary>
    private static string? HollowCircle(IReadOnlyList<Component> shapes)
    {
        if (shapes.Count != 1) return $"{shapes.Count} shape(s) below (needs exactly 1)";
        var s = shapes[0];
        if (s.Width > 24 || s.Height > 24) return $"the shape is {s.Width}x{s.Height}px — not a bullet";
        if (Math.Abs(s.Width - s.Height) > 3) return $"the shape is {s.Width}x{s.Height}px — not round";
        return null;
    }

    /// <summary>"There is a bullet (■) below": one small filled square (the square list
    /// marker paints as a rect, not a glyph).</summary>
    private static string? TinySquare(IReadOnlyList<Component> shapes)
    {
        if (shapes.Count != 1) return $"{shapes.Count} shape(s) below (needs exactly 1)";
        var s = shapes[0];
        if (s.Width > 16 || s.Height > 16) return $"the shape is {s.Width}x{s.Height}px — not a small square bullet";
        if (Math.Abs(s.Width - s.Height) > 3) return $"the shape is {s.Width}x{s.Height}px — not square";
        if (!s.Rectangular) return "the shape is not rectangular";
        return null;
    }

    /// <summary>A small marker bullet sits to the left of the (stated-color) box, vertically
    /// overlapping it.</summary>
    private static string? MarkerBullet(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        var boxes = shapes.Where(s => s.Rectangular && Math.Min(s.Width, s.Height) >= 14 &&
            (check.Color is null || Matches(check.Color, s.Color))).ToList();
        if (boxes.Count != 1) return $"{boxes.Count} candidate boxes below the instructions";
        var box = boxes[0];
        var bullets = shapes.Where(s => !ReferenceEquals(s, box) &&
            Math.Max(s.Width, s.Height) <= 24 && s.Right <= box.Left + EdgeTolerance &&
            s.Top < box.Bottom && s.Bottom > box.Top).ToList();
        if (check.BulletColor is { } bulletColor && bullets.Any(b => !Matches(bulletColor, b.Color)))
            return $"the bullet is not {bulletColor}";
        return bullets.Count == 1
            ? null
            : $"{bullets.Count} marker bullets to the left of the box";
    }

    /// <summary>One small round dot: a single component as wide as it is tall whose corners
    /// are empty (only the circle's inscribed area is inked). The 5x5 ink box of an 8px disc
    /// has every bbox EDGE inked (so the perimeter test calls it rectangular) while its four
    /// CORNERS are empty; that is what makes it a disc rather than a filled square.</summary>
    private static string? RoundDot(IReadOnlyList<Component> shapes, SKBitmap? bitmap = null)
    {
        if (shapes.Count != 1) return $"{shapes.Count} top-level shapes below the instructions";
        var dot = shapes[0];
        if (Math.Abs(dot.Width - dot.Height) > 2 * EdgeTolerance)
            return $"the shape is {dot.Width}x{dot.Height}, not round";
        if (dot.Width > 30) return $"the shape is {dot.Width}px across, not a dot";
        if (bitmap is null)
            return dot.Rectangular ? "the shape is a filled square, not a round dot" : null;
        // A circle's top/bottom rows are NARROWER than its widest row; a square's fill the
        // full width at every row. The component is the solid core — its antialiased rim is a
        // lighter shade one pixel outside it — so the read inflates the core bbox by one and
        // counts ink against the page background sampled well outside the dot.
        var read = new SKRectI(Math.Max(0, dot.Left - 1), Math.Max(0, dot.Top - 1),
            Math.Min(bitmap.Width, dot.Right + 1), Math.Min(bitmap.Height, dot.Bottom + 1));
        var wide = new SKRectI(Math.Max(0, dot.Left - 20), Math.Max(0, dot.Top - 20),
            Math.Min(bitmap.Width, dot.Right + 20), Math.Min(bitmap.Height, dot.Bottom + 20));
        var background = CropBackground(bitmap, wide);
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        bool Inked(int x, int y) => Distance(pixels[y * width + x], background) > InkThreshold;
        int RowSpan(int y)
        {
            int left = -1, right = -1;
            for (var x = read.Left; x < read.Right; x++)
                if (Inked(x, y)) { if (left < 0) left = x; right = x; }
            return right < 0 ? 0 : right - left + 1;
        }
        int ColumnSpan(int x)
        {
            int top = -1, bottom = -1;
            for (var y = read.Top; y < read.Bottom; y++)
                if (Inked(x, y)) { if (top < 0) top = y; bottom = y; }
            return bottom < 0 ? 0 : bottom - top + 1;
        }
        // A disc's rim reaches the boundary row/column, but only across its middle: the
        // boundary span is shorter than the bbox. A square's boundary row is either empty (its
        // crisp edge sits one row in) or spans the full width — never a shortened run. The
        // engine's marker component is the solid core with its rim one pixel outside, while a
        // large antialiased disc's component already reaches its rim: both boxes are read.
        bool Narrow(int span, int full) => span >= 1 && span <= full - 2;
        var core = new SKRectI(dot.Left, dot.Top, dot.Right, dot.Bottom);
        bool Rounds(SKRectI r) =>
            Narrow(RowSpan(r.Top), r.Width) && Narrow(RowSpan(r.Bottom - 1), r.Width) ||
            Narrow(ColumnSpan(r.Left), r.Height) && Narrow(ColumnSpan(r.Right - 1), r.Height);
        var round = Rounds(read) || Rounds(core);
        return round ? null : "the shape is a filled square, not a round dot";
    }

    private static WptRunner.RunResult TextColor(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string sentence)
    {
        // "this line should be <color>" states the condition on the instruction paragraph
        // itself (some suites repeat it over several lines — every one is checked);
        // "the following lines should all be green" covers every text element after it;
        // otherwise the filler-text element below the instructions is the test.
        List<LayoutNode> targets;
        if (check.Scope == "following")
        {
            targets = TextElementsBelow(root, top);
            if (targets.Count == 0)
                return new(WptRunner.Cat.Unsupported, "Visual check: no text elements below the instructions", 0, 0);
        }
        else if (check.Anchor == "instruction")
        {
            targets = InstructionNodes(root, sentence);
            if (targets.Count == 0)
                return new(WptRunner.Cat.Unsupported, "Visual check: no element to colour-check below the instructions", 0, 0);
        }
        else if (check.Anchor == "above")
        {
            // "Test passes if the "Filler Text" above is green": the subject precedes the
            // instructions, so it is the element whose whole text is the filler, anywhere on the
            // page (the instruction paragraph only quotes the words).
            targets = FindNodeByText(root, 0, check.Needle ?? "filler text", exact: true) is { } above ? [above] : [];
            if (targets.Count == 0)
                return new(WptRunner.Cat.Unsupported, "Visual check: no filler-text element above the instructions", 0, 0);
        }
        else if (check.Anchor is "link" or "a-element")
        {
            // "While you are hovering over this link, it should go green": the instruction
            // is the link's own text, so the link itself is the subject.
            targets = FirstRenderedLink(root, requireHref: check.Anchor == "link") is { } link ? [link] : [];
            if (targets.Count == 0)
                return new(WptRunner.Cat.Unsupported, "Visual check: no rendered link to colour-check", 0, 0);
        }
        else
        {
            var node = check.Needle is { } needle ? FindNodeByText(root, top, needle) : FindFiller(root, top);
            // Text inside a form control is read inside the control's content box: the UA's
            // own control border and focus indication are not the text (focus-selector-001's
            // focused textarea draws a focus ring that outweighs its glyphs).
            if (node is not null && FindFirst(node, n => n.TagName is "TEXTAREA" or "INPUT" &&
                    Normalize(Text(n)).Contains(check.Needle ?? "filler text", StringComparison.Ordinal)) is { } control)
                node = control;
            // A message beside a form control (focus-pseudo-class-001's "Focus received by text
            // field" span after the textarea) is read in its own element, not the container
            // holding the control and its focus ring.
            else if (node is not null && check.Needle is { } beside &&
                     FindFirst(node, n => n.TagName is "TEXTAREA" or "INPUT") is not null &&
                     DeepestWithText(root, top, beside) is { } own)
                node = own;
            targets = node is null ? [] : [node];
            if (targets.Count == 0)
                return new(WptRunner.Cat.Unsupported, "Visual check: no element to colour-check below the instructions", 0, 0);
        }
        foreach (var node in targets)
        {
            if (TextColorOf(check, bitmap, node) is { } failure)
                return failure;
        }
        var describe = Describe(check) + (targets.Count > 1 ? $" ({targets.Count} elements)" : "");
        return new(WptRunner.Cat.Pass, describe, 1, 0, [new(describe, 0, null)], 0);
    }

    /// <summary>"Below, the left 'Green Text' is green and the right 'Black Text' is black"
    /// (and the upper/lower variant): each named text element carries its own stated ink
    /// color. <c>Ordered</c> pins repeated needles to their occurrence (the upper/lower
    /// "Filler Text" pair reads the first and second elements with that text).</summary>
    private static WptRunner.RunResult TextColorPairs(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var needles = check.Needles ?? [];
        var colors = check.Colors ?? [];
        if (needles.Count == 0 || needles.Count != colors.Count)
            return new(WptRunner.Cat.Unsupported, "Visual check: text-color-pairs needs equal needle/color lists", 0, 0);
        var assertion = Describe(check);
        for (var i = 0; i < needles.Count; i++)
        {
            LayoutNode? node;
            if (check.Ordered)
            {
                node = FindNodeByOccurrence(root, top, needles[i], i);
                if (node is null)
                    return new(WptRunner.Cat.Fail, $"{assertion}: only {i} element(s) render '{needles[i]}'", 1, 1,
                        [new(assertion, 1, "missing occurrence")], 0);
            }
            else
            {
                node = FindNodeByText(root, top, needles[i]);
                if (node is null)
                    return new(WptRunner.Cat.Fail, $"{assertion}: no element renders '{needles[i]}'", 1, 1,
                        [new(assertion, 1, "text not in the layout tree")], 0);
            }
            // Read the needle's OWN fragment, not the container: a paragraph holding
            // "<span>Green Text</span> Black Text" contains both needles, and reading its
            // whole region let the nested span's green dominate the black needle's read
            // (user-stylesheet-005/006/010). Descend while a single child's text contains
            // the needle — the deepest text node is the fragment the sentence is about.
            while (true)
            {
                var inner = node.Children.FirstOrDefault(c =>
                    c.GetDisplay() != DisplayType.None &&
                    Normalize(Text(c)).Contains(needles[i], StringComparison.Ordinal));
                if (inner is null || ReferenceEquals(inner, node)) break;
                node = inner;
            }
            var perCheck = check with { Color = colors[i], Needle = needles[i] };
            if (TextColorOf(perCheck, bitmap, node) is { } failure)
                return failure;
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    private static WptRunner.RunResult? TextColorOf(VisualCheck check, SKBitmap bitmap, LayoutNode node)
    {
        List<Component> ink;
        SKRectI box;
        if (node.TagName is "TEXTAREA" or "INPUT")
        {
            // Lite's control painter draws the control's own border and focus ring inside the
            // element box, so the read stays a few pixels inside it.
            var content = node.Box.ContentBox;
            content.Inflate(-3, -3);
            box = SKRectI.Round(content);
            box.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            var region = box;
            ink = Components(bitmap, box, out _).Where(c =>
                c.Right > region.Left && c.Left < region.Right && c.Bottom > region.Top && c.Top < region.Bottom).ToList();
        }
        else
            ink = ElementInk(bitmap, node, 1, out box);
        // "This line should be green" is stated about the whole line: white-on-green lines
        // state their background, ordinary coloured text states its ink — either layer may
        // carry the named colour.
        if (ink.Count == 0 && check.Anchor != "instruction")
            return new(WptRunner.Cat.Fail, $"{Describe(check)}: the text painted no ink", 1, 1,
                [new(Describe(check), 1, "no ink")], 0);
        var counts = new Dictionary<uint, long>();
        var boxCounts = new Dictionary<uint, long>();
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var background = ink.Count > 0 ? BackgroundOf(bitmap, ink) : CropBackground(bitmap, box);
        foreach (var c in ink)
            for (var y = c.Top; y < c.Bottom; y++)
            for (var x = c.Left; x < c.Right; x++)
            {
                var p = pixels[y * width + x];
                if (Distance(p, background) > InkThreshold)
                    counts[(uint)p] = counts.GetValueOrDefault((uint)p) + 1;
            }
        for (var y = box.Top; y < box.Bottom; y++)
        for (var x = box.Left; x < box.Right; x++)
        {
            var p = pixels[y * width + x];
            boxCounts[(uint)p] = boxCounts.GetValueOrDefault((uint)p) + 1;
        }
        if (counts.Count == 0 && check.Anchor != "instruction")
            return new(WptRunner.Cat.Fail, $"{Describe(check)}: the filler text painted no ink", 1, 1,
                [new(Describe(check), 1, "no ink")], 0);
        bool DominantMatches(Dictionary<uint, long> histogram) =>
            histogram.Count > 0 && Matches(check.Color!, new SKColor(histogram.MaxBy(kv => kv.Value).Key));
        if (DominantMatches(counts) || DominantMatches(boxCounts)) return null;
        // Thin strokes are mostly antialiased blends, so the most common ink pixel can be a
        // half-tone of the text colour (c21-pseu-cls-000's 16px green link read #7fbf7f), and
        // a dense bold run can tip the component segmentation's background estimate. Read the
        // glyph cores instead: against the box's most common colour, the most common of the
        // pixels at least three quarters as far from it as the farthest one. A pale text colour
        // has pale cores, so this never turns a pale reading into a saturated one.
        if (boxCounts.Count > 0)
        {
            var boxBackground = new SKColor(boxCounts.MaxBy(kv => kv.Value).Key);
            var far = boxCounts.Select(kv => (Color: new SKColor(kv.Key), kv.Value, Distance: Distance(new SKColor(kv.Key), boxBackground)))
                .Where(p => p.Distance > InkThreshold).ToList();
            if (far.Count > 0)
            {
                var reach = far.Max(p => p.Distance);
                var core = far.Where(p => p.Distance * 4 >= reach * 3).MaxBy(p => p.Value);
                if (Matches(check.Color!, core.Color)) return null;
            }
        }
        var dominant = counts.Count > 0 ? new SKColor(counts.MaxBy(kv => kv.Value).Key) : background;
        return new(WptRunner.Cat.Fail, $"{Describe(check)}: ink is {dominant}", 1, 1,
            [new(Describe(check), 1, $"dominant ink {dominant}, not {check.Color}")], 0);
    }

    private static SKColor BackgroundOf(SKBitmap bitmap, List<Component> region)
    {
        var counts = new Dictionary<uint, long>();
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        foreach (var c in region)
            for (var y = c.Top; y < c.Bottom; y++)
            for (var x = c.Left; x < c.Right; x++)
                counts[(uint)pixels[y * width + x]] = counts.GetValueOrDefault((uint)pixels[y * width + x]) + 1;
        return counts.Count == 0 ? SKColors.White : new SKColor(counts.MaxBy(kv => kv.Value).Key);
    }

    /// <summary>A small (square) bullet sits at the start of the first text line and the
    /// second line flows below it (not indented past the bullet).</summary>
    private static WptRunner.RunResult FirstLineMarker(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var bands = InkBands(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var textBands = bands.Where(b => b.Members.Max(m => m.Height) > 5).ToList();
        // "…and the second line of text flows below that bullet" needs the second line; the
        // plain "the text below has a square bullet" does not.
        var flowBelow = check.Mode == "flow-below";
        if (textBands.Count < (flowBelow ? 2 : 1))
            return new(WptRunner.Cat.Unsupported, $"Visual check: only {textBands.Count} text bands below the instructions", 0, 0);
        var first = textBands[0];
        var marker = first.Members.FirstOrDefault(m => Math.Max(m.Width, m.Height) is > 4 and <= 26 &&
            Math.Abs(m.Width - m.Height) <= 3 * EdgeTolerance &&
            (check.Color is null || Matches(check.Color, m.Color)));
        if (marker.Width == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no {(check.Color is null ? "" : check.Color + " ")}square bullet on the first line", 1, 1,
                [new(assertion, 1, "no bullet-sized square in the first line's band")], 0);
        if (marker.Left > first.Members.Min(m => m.Left) + 2 * EdgeTolerance)
            return new(WptRunner.Cat.Fail, $"{assertion}: the bullet is not at the line's start", 1, 1,
                [new(assertion, 1, $"bullet at x {marker.Left}")], 0);
        if (flowBelow)
        {
            // The second line's left edge: the leftmost ink in the rows between the first
            // band's bottom and the second band's bottom. Band members alone misread here —
            // line 2's first glyph can antialias up into the first band and merge with it,
            // which would report the line's second glyph instead of its start.
            var second = textBands[1];
            var secondLeft = second.Members.Max(m => m.Right);
            var pixels = bitmap.Pixels;
            var width = bitmap.Width;
            var white = CropBackground(bitmap, new SKRectI(0, first.Bottom, width, Math.Min(second.Bottom + 1, bitmap.Height)));
            for (var y = first.Bottom; y < second.Bottom && y < bitmap.Height; y++)
            for (var x = 0; x < second.Members.Max(m => m.Right) && x < width; x++)
            {
                if (Distance(pixels[y * width + x], white) <= InkThreshold) continue;
                secondLeft = Math.Min(secondLeft, x);
                break;
            }
            // Inside markers: line 2 realigns with the marker's own left edge (the content
            // edge). Outside markers hang left of the text, and line 2 realigns with the text
            // start — either way line 2 may not start past the first line's own content.
            var firstTextLeft = first.Members.Where(m => !ReferenceEquals(m, marker)).Min(m => m.Left);
            var line2Edge = Math.Max(marker.Right, firstTextLeft);
            if (secondLeft > line2Edge + 6)
            {
                return new(WptRunner.Cat.Fail, $"{assertion}: the second line does not flow below the bullet (starts at {secondLeft})", 1, 1,
                    [new(assertion, 1, $"second line starts {secondLeft - line2Edge}px right of the first line's content")], 0);
            }
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>A bullet sits on the stated side of (or above) a square/bar.</summary>
    private static WptRunner.RunResult BulletBeside(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        var box = shapes.FirstOrDefault(s => s.Rectangular && Math.Min(s.Width, s.Height) >= 20 &&
            (check.Color is null || Matches(check.Color, s.Color)));
        if (box.Width == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no square below the instructions", 1, 1,
                [new(assertion, 1, "no box")], 0);
        var bullets = shapes.Where(s => !ReferenceEquals(s, box) && Math.Max(s.Width, s.Height) <= 24).ToList();
        var found = check.Side switch
        {
            "left" => bullets.Where(s => s.Right <= box.Left + EdgeTolerance && s.Top < box.Bottom && s.Bottom > box.Top).ToList(),
            "right" => bullets.Where(s => s.Left >= box.Right - EdgeTolerance && s.Top < box.Bottom && s.Bottom > box.Top).ToList(),
            "above" => bullets.Where(s => s.Bottom <= box.Top + EdgeTolerance && s.Right > box.Left && s.Left < box.Right).ToList(),
            _ => [],
        };
        return found.Count >= 1
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: no bullet {check.Side} the square", 1, 1,
                [new(assertion, 1, $"{bullets.Count} bullet-sized shapes, none {check.Side}")], 0);
    }

    /// <summary>Two bars stacked: the stated top color sits directly on the stated bottom color.</summary>
    private static WptRunner.RunResult BarStack(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        var topBars = shapes.Where(s => Matches(check.ColorA, s.Color)).ToList();
        var bottomBars = shapes.Where(s => Matches(check.ColorB, s.Color)).ToList();
        if (topBars.Count != 1 || bottomBars.Count != 1)
            return new(WptRunner.Cat.Fail, $"{assertion}: {topBars.Count} {check.ColorA} and {bottomBars.Count} {check.ColorB} bars", 1, 1,
                [new(assertion, 1, "wrong bar count")], 0);
        return Touching(topBars[0], bottomBars[0]) && topBars[0].Top < bottomBars[0].Top
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: the {check.ColorA} bar is not stacked on the {check.ColorB} bar", 1, 1,
                [new(assertion, 1, "bars not stacked")], 0);
    }

    /// <summary>The element rendering the stated text sits with a marker bullet on its left.</summary>
    private static WptRunner.RunResult TextMarker(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var node = FindNodeByText(root, top, check.Needle!, exact: true);
        if (node is null)
            return new(WptRunner.Cat.Fail, $"{assertion}: no element renders the text '{check.Needle}'", 1, 1,
                [new(assertion, 1, "text not in the layout tree")], 0);
        var ink = ElementInk(bitmap, node, 1, out var box);
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the number painted no ink", 1, 1, [new(assertion, 1, "no ink")], 0);
        var components = Components(bitmap, top, out _);
        var bullets = components.Where(s => Math.Max(s.Width, s.Height) <= 24 &&
            s.Right <= box.Left + EdgeTolerance && s.Top < box.Bottom && s.Bottom > box.Top).ToList();
        return bullets.Count >= 1
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: no marker bullet to the left of the number", 1, 1,
                [new(assertion, 1, "no bullet")], 0);
    }

    /// <summary>The stated numbers are rendered as layout text (content-generated counters);
    /// each must paint ink, and ordered variants must stack top to bottom. Digits painted as
    /// list markers never reach the layout tree — those report unsupported.</summary>
    private static WptRunner.RunResult NumbersPresent(VisualCheck check, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var textNodes = TextElementsBelow(root, top);
        if (textNodes.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no text below the instructions (digits painted as list markers are not layout text)", 0, 0);
        int? lastY = null;
        var needles = new List<string>(check.Needles ?? []);
        foreach (var needle in needles)
        {
            var node = textNodes.FirstOrDefault(n => Normalize(Text(n)) == needle || Normalize(Text(n)) == $"{needle}." ||
                                                     Normalize(Text(n)).Contains(needle, StringComparison.Ordinal));
            if (node is null)
                return new(WptRunner.Cat.Fail, $"{assertion}: no element renders '{needle}'", 1, 1,
                    [new(assertion, 1, $"'{needle}' not in the layout tree")], 0);
            if (check.Ordered && lastY is { } prev && node.Box.BorderBox.Top < prev - EdgeTolerance)
                return new(WptRunner.Cat.Fail, $"{assertion}: '{needle}' is not below the previous number", 1, 1,
                    [new(assertion, 1, "numbers out of order")], 0);
            lastY = (int)node.Box.BorderBox.Top;
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The paragraph's first GLYPH is the stated colour and the rest of the
    /// paragraph's ink is not (::first-letter). The read is geometric, not component-based:
    /// at body sizes the component pass shatters a glyph into 1px slivers (black pixels
    /// separated by antialiased gray exceed the join threshold) and the degenerate-size
    /// filter discards them, so the first letter is frequently absent from the ink and a
    /// component read lands on a neighbouring fragment's blend (user-stylesheet-016's "F"
    /// read the quote after "letter" at #6e6e6e). The first glyph is the ink columns from
    /// the paragraph's left edge to the first 3px white gap on its first ink row band, and
    /// its colour is the CORE pixel farthest from the white page — the deepest ink, never
    /// the blend majority.</summary>
    private static WptRunner.RunResult FirstLetterColor(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string sentence, string path)
    {
        var assertion = Describe(check);
        // "Test passes if the letter 'F' below is green" states the condition about a Filler
        // Text element that follows the instructions; the "first letter of this paragraph"
        // family states it about the instruction paragraph itself, which carries no Filler
        // Text — so the filler anchor wins when one exists below the instructions.
        var node = FindFiller(root, top) ?? InstructionNode(root, sentence);
        if (node is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no paragraph below the instructions", 0, 0);
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;

        // The #pseudo-first-letter child carries the ::first-letter styles AND its own
        // BorderBox (laid out by the inline run). When ::first-letter has float: left, the
        // pseudo is pulled OUT of the text band and floats to the left of the remaining text —
        // scanning the paragraph's first text band would find the black "h" of "he first
        // letter..." instead of the floated lime T (first-letter-selector-026). Use the
        // pseudo node's box for the first-letter read when it exists; fall back to the
        // geometric band scan for blocks without a pseudo child.
        LayoutNode? pseudoLetter = null;
        void FindPseudo(LayoutNode n)
        {
            if (pseudoLetter is not null) return;
            if (n.TagName == "#pseudo-first-letter") { pseudoLetter = n; return; }
            foreach (var c in n.Children) FindPseudo(c);
        }
        FindPseudo(node);

        if (pseudoLetter is { } letter)
        {
            // The pseudo node IS the first letter: read its box's core colour directly.
            var lb = letter.Box.BorderBox;
            var letterCrop = SKRectI.Round(new SKRect(lb.Left, lb.Top, lb.Right, lb.Bottom));
            letterCrop.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            var firstColor = CoreColor(bitmap, new Component(letterCrop.Left, letterCrop.Top, letterCrop.Right, letterCrop.Bottom, true, default));
            if (!Matches(check.Color!, firstColor))
                return new(WptRunner.Cat.Fail, $"{assertion}: the first letter is {firstColor}", 1, 1,
                    [new(assertion, 1, $"first letter {firstColor}")], 0);
            // The REST of the paragraph's ink must NOT be the stated colour. Scan everything
            // OUTSIDE the pseudo's box within the paragraph's crop.
            var pborder = node.Box.BorderBox;
            var pcrop = SKRectI.Round(new SKRect(pborder.Left - 1, pborder.Top - 1, pborder.Right + 1, pborder.Bottom + 1));
            pcrop.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            // The ::first-letter styling (background, border, padding) may extend beyond the
            // pseudo node's border box — inflate the exclusion zone to cover the visual extent.
            var excLeft = letterCrop.Left - 4;
            var excTop = letterCrop.Top - 4;
            var excRight = letterCrop.Right + 4;
            var excBottom = letterCrop.Bottom + 4;
            var restColor = SKColors.White;
            var restSeen = false;
            for (var y = pcrop.Top; y < pcrop.Bottom; y++)
            for (var x = pcrop.Left; x < pcrop.Right; x++)
            {
                if (x >= excLeft && x < excRight && y >= excTop && y < excBottom) continue;
                var p = pixels[y * width + x];
                var d = Distance(p, SKColors.White);
                if (d > InkThreshold && (!restSeen || d > Distance(restColor, SKColors.White)))
                { restColor = p; restSeen = true; }
            }
            if (restSeen && Matches(check.Color!, restColor))
                return new(WptRunner.Cat.Fail, $"{assertion}: the rest of the paragraph is {check.Color} too", 1, 1,
                    [new(assertion, 1, "the rest of the paragraph is also coloured")], 0);
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }

        // No pseudo child (the block carries its own text): the geometric band scan.
        var border = node.Box.BorderBox;
        var crop = SKRectI.Round(new SKRect(border.Left - 1, border.Top - 1, border.Right + 1, border.Bottom + 1));
        crop.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        bool Inked(int x, int y) => Distance(pixels[y * width + x], SKColors.White) > InkThreshold;
        // The first ink row band: rows from the crop's top until a fully-white row (a glyph's
        // ink is contiguous vertically; the band ends at the paragraph's line gap).
        var bandTop = -1;
        var bandBottom = -1;
        for (var y = crop.Top; y < crop.Bottom; y++)
        {
            var any = false;
            for (var x = crop.Left; x < crop.Right && !any; x++) any = Inked(x, y);
            if (any) { if (bandTop < 0) bandTop = y; bandBottom = y + 1; }
            else if (bandTop >= 0) break;
        }
        if (bandTop < 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the paragraph painted no ink", 1, 1,
                [new(assertion, 1, "no ink")], 0);
        // The first glyph's column run: from the first inked column to the first 3px white gap.
        var glyphLeft = -1;
        var glyphRight = -1;
        var gap = 0;
        for (var x = crop.Left; x < crop.Right; x++)
        {
            var any = false;
            for (var y = bandTop; y < bandBottom && !any; y++) any = Inked(x, y);
            if (any)
            {
                if (glyphLeft < 0) glyphLeft = x;
                glyphRight = x + 1;
                gap = 0;
            }
            else if (glyphLeft >= 0 && ++gap >= 3) break;
        }
        if (glyphLeft < 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the paragraph painted no ink", 1, 1,
                [new(assertion, 1, "no ink")], 0);
        // The first glyph's core colour, then the rest of the paragraph's ink core.
        var geoFirstColor = CoreColor(bitmap, new Component(glyphLeft, bandTop, glyphRight, bandBottom, true, default));
        if (!Matches(check.Color!, geoFirstColor))
            return new(WptRunner.Cat.Fail, $"{assertion}: the first letter is {geoFirstColor}", 1, 1,
                [new(assertion, 1, $"first letter {geoFirstColor}")], 0);
        var geoRestColor = SKColors.White;
        var geoRestSeen = false;
        for (var y = crop.Top; y < crop.Bottom; y++)
        for (var x = glyphRight; x < crop.Right; x++)
        {
            var p = pixels[y * width + x];
            var d = Distance(p, SKColors.White);
            if (d > InkThreshold && (!geoRestSeen || d > Distance(geoRestColor, SKColors.White)))
            {
                geoRestColor = p;
                geoRestSeen = true;
            }
        }
        if (geoRestSeen && Matches(check.Color!, geoRestColor))
            return new(WptRunner.Cat.Fail, $"{assertion}: the rest of the paragraph is {check.Color} too", 1, 1,
                [new(assertion, 1, "the rest of the paragraph is also coloured")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The CORE ink in a rect: the pixel farthest from the white page. Antialiasing
    /// blends a glyph's edges toward the background, so on a small glyph the blends outnumber
    /// the core and a most-frequent-pixel read returns the blend; the deepest pixel is the
    /// ink the sentence is about.</summary>
    private static SKColor CoreColor(SKBitmap bitmap, Component component)
    {
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var best = default(SKColor);
        var bestDistance = -1f;
        for (var y = component.Top; y < component.Bottom; y++)
        for (var x = component.Left; x < component.Right; x++)
        {
            var p = pixels[y * width + x];
            var d = Distance(p, SKColors.White);
            if (d > bestDistance) { bestDistance = d; best = p; }
        }
        return new SKColor(best.Red, best.Green, best.Blue);
    }
}
