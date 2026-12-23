using Lite.Conformance.Wpt;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

// Lane R2: text, fonts, the line box, alignment and spacing, bidi text ink, first-line.
internal static partial class VisualChecks
{
    /// <summary>"However the lines wrap, the blue rectangles should always have their tops (or
    /// middles) on the same alignment as other blue rectangles on the line": every image below
    /// the instructions is read from its rendered ink (the stated colour inside its box), the
    /// images whose ink overlaps vertically share a line, and on each line the tops (or
    /// middles) agree within a pixel. Run at several window widths by the resize protocol.</summary>
    private static WptRunner.RunResult LineAlign(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var colorName = check.Color ?? "blue";
        if (!Named.ContainsKey(colorName))
            return new(WptRunner.Cat.Unsupported, $"Visual check: unknown colour '{colorName}'", 0, 0);
        var images = new List<LayoutNode>();
        void Walk(LayoutNode node)
        {
            if (node.TagName == "IMG" && node.Box.BorderBox.Top >= top && node.Box.BorderBox.Width > 0) images.Add(node);
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        var inks = new List<(int Top, int Bottom, int Left)>();
        foreach (var image in images)
        {
            var box = SKRectI.Round(image.Box.BorderBox);
            box.Inflate(1, 1);
            box.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            int? inkTop = null, inkBottom = null;
            for (var y = box.Top; y < box.Bottom; y++)
            for (var x = box.Left; x < box.Right; x++)
                if (Matches(colorName, bitmap.GetPixel(x, y))) { inkTop ??= y; inkBottom = y + 1; break; }
            if (inkTop is null)
                return new(WptRunner.Cat.Fail, $"{assertion}: an image at ({box.Left},{box.Top}) paints no {colorName}", 1, 1,
                    [new(assertion, 1, "image without its colour")], 0);
            inks.Add((inkTop.Value, inkBottom!.Value, box.Left));
        }
        if (inks.Count < 2)
            return new(WptRunner.Cat.Unsupported, $"Visual check: {inks.Count} image(s) below the instructions", 0, 0);
        // Lines: images whose ink overlaps vertically by more than the edge tolerance (a
        // line's tallest image may end a pixel into the next line's top band through
        // rounding, which must not chain two lines into one).
        var lines = new List<List<(int Top, int Bottom, int Left)>>();
        foreach (var ink in inks.OrderBy(i => i.Top))
        {
            var line = lines.FirstOrDefault(l => l.Any(o =>
                Math.Min(o.Bottom, ink.Bottom) - Math.Max(o.Top, ink.Top) > EdgeTolerance + 1));
            if (line is null) lines.Add([ink]); else line.Add(ink);
        }
        var middle = check.Variant == "middle";
        foreach (var line in lines.Where(l => l.Count > 1))
        {
            var keys = line.Select(i => middle ? (i.Top + i.Bottom) / 2.0 : i.Top).ToList();
            if (keys.Max() - keys.Min() > EdgeTolerance)
                return new(WptRunner.Cat.Fail, $"{assertion}: a line's images have {(middle ? "middles" : "tops")} at " +
                    string.Join(", ", keys.Select(k => k.ToString("0.#"))), 1, 1, [new(assertion, 1, "misaligned line")], 0);
        }
        var detail = $"{assertion} ({inks.Count} images on {lines.Count} line(s))";
        return new(WptRunner.Cat.Pass, detail, 1, 0, [new(detail, 0, null)], 0);
    }

    /// <summary>The bidi char-order family: the stated condition names the visual order the
    /// glyphs must paint in (read off the case's reference image by the reviewed expectation).
    /// The judge reconstructs the painted visual order of the line and compares sequences.</summary>
    private static WptRunner.RunResult PaintedOrder(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        // The reviewed expectation may name more than one line (the inner block's paragraph
        // and the outer override's paragraph, "\n"-separated): each expected line must appear
        // on its own painted line, in order.
        var expectedLines = (check.Needle ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeLine).Where(l => l.Length > 0).ToList();
        if (expectedLines.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: painted-order check carries no reviewed expectation", 0, 0);
        var expected = string.Join(" ", expectedLines);
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        var lines = PaintedLines(below).Select(NormalizeLine).ToList();
        // The bidi lines are the ones with non-ASCII script content; plain-ASCII lines are
        // surrounding text.
        var candidates = lines.Where(l => l.Any(c => c > 0x7F)).ToList();
        var assertion = Describe(check);
        if (candidates.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no painted line carries the bidi text", 0, 0);
        if (expectedLines.Count == 1)
            return candidates[0] == expectedLines[0]
                ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
                : new(WptRunner.Cat.Fail, $"{assertion}: painted order does not match the reviewed glyph order", 1, 1,
                    [new(assertion, 1, $"painted: {Truncate(candidates[0])} expected: {Truncate(expected)}")], 0);
        var next = 0;
        foreach (var line in candidates)
            if (next < expectedLines.Count && line == expectedLines[next]) next++;
        return next == expectedLines.Count
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: painted order does not match the reviewed glyph order", 1, 1,
                [new(assertion, 1, $"painted: {Truncate(string.Join(" | ", candidates))} expected: {Truncate(expected)}")], 0);
    }

    /// <summary>The c527 font sentences state the size, the style, the family, and the
    /// baseline pitch together. The paint log reads all four from what the painter drew:
    /// <c>Count</c> size, <c>Mode</c> bold/italic/smallcaps, <c>Edge</c> baseline pitch,
    /// <c>Shape</c> a concrete family name (generic families stay unjudged — the resolved
    /// concrete name is a UA choice).</summary>
    private static WptRunner.RunResult PaintedFont(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint,
        int top, string sentence, LayoutNode root)
    {
        var assertion = Describe(check);
        if (check.Variant == "lines-text-equal")
        {
            var lines = PaintedLines(paint?.Where(e => e.BaselineY > top).ToList())
                .Select(l => new string(l.Where(c => !char.IsWhiteSpace(c)).ToArray()))
                .Where(l => l.Length > 0).ToList();
            if (lines.Count < 2)
                return new(WptRunner.Cat.Unsupported, $"Visual check: only {lines.Count} painted line(s) below the instructions", 0, 0);
            for (var i = 1; i < lines.Count; i++)
                if (lines[i] != lines[0])
                    return Fail2(assertion, $"line {i + 1} '{Truncate(lines[i])}' differs from line 1 '{Truncate(lines[0])}'");
            return Passed($"{assertion} ({lines.Count} identical lines)");
        }
        if (check.Variant == "bidi-direction-002")
        {
            var entries = paint?.Where(e => e.BaselineY > top && e.Text.Trim().Length > 0).ToList() ?? [];
            var groups = GroupPaintByBaseline(entries);
            if (groups.Count < 2)
                return new(WptRunner.Cat.Unsupported, $"Visual check: only {groups.Count} painted line(s) below the instructions", 0, 0);
            var line0Text = string.Concat(groups[0].OrderBy(e => e.X).Select(e => e.Text)).Trim();
            var line1Text = string.Concat(groups[1].OrderBy(e => e.X).Select(e => e.Text)).Trim();
            var line0X = groups[0].Min(e => e.X);
            var line1X = groups[1].Min(e => e.X);
            // RTL line: right-aligned (X > 400) and ends visually on the left with '!' (or logically at end).
            // LTR line: left-aligned (X < 50) and ends visually on the right with '!'.
            if (line0X <= 400) return Fail2(assertion, $"first line is not right-aligned (x={line0X:F0})");
            if (!line0Text.StartsWith('!') && !line0Text.EndsWith('!'))
                return Fail2(assertion, $"first line '{line0Text}' does not have an exclamation mark at its end");
            if (line1X >= 50) return Fail2(assertion, $"second line is not left-aligned (x={line1X:F0})");
            if (!line1Text.EndsWith('!'))
                return Fail2(assertion, $"second line '{line1Text}' does not end with '!'");
            return Passed(assertion);
        }
        if (check.Variant == "above-right-excl")
        {
            var inst = InstructionNode(root, sentence);
            var instTop = inst is not null ? inst.Box.BorderBox.Top : top;
            var above = paint?.Where(e => e.BaselineY < instTop && e.Text.Trim().Length > 0).ToList() ?? [];
            if (above.Count == 0)
                return Fail2(assertion, "no painted text above the instructions");
            var text = string.Concat(above.OrderBy(e => e.X).Select(e => e.Text)).Trim();
            var x = above.Min(e => e.X);
            if (x <= 400) return Fail2(assertion, $"word above is not right-aligned (x={x:F0})");
            if (!text.StartsWith('!') && !text.EndsWith('!'))
                return Fail2(assertion, $"word above '{text}' has no exclamation mark at its end");
            return Passed(assertion);
        }
        // Every field the template reads must be a field a person would read. An empty check
        // (c527-font-003's "small and cursive, with double line spacing") or one whose only
        // stated face is small-caps (the painter draws small-caps without a paint-log entry,
        // so no judge can read the transform) proves nothing and stays unsupported, never a
        // pass.
        if (check is { Count: null, Mode: null, Edge: null, Shape: null })
            return new(WptRunner.Cat.Unsupported,
                "Visual check: the sentence states no font property the paint log records", 0, 0);
        if (check.Mode == "small-caps")
            return new(WptRunner.Cat.Unsupported,
                "Visual check: the paint log does not record the small-caps transform", 0, 0);
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        // The c527 family tests the instruction paragraph itself ("This text should be 13px
        // Helvetica …" — the sentence and the dummy runs are printed in the face under test),
        // so the tested runs are above the instruction node's bottom, not below it. Read the
        // runs inside the instruction node only when nothing at all was painted below it: no
        // other content can be the subject then.
        if (below.Count == 0 && paint is { Count: > 0 } && InstructionNode(root, sentence) is { } node)
        {
            var box = node.Box.BorderBox;
            below = paint.Where(e => e.BaselineY >= box.Top && e.BaselineY <= box.Bottom).ToList();
        }
        if (below.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: the paint log is empty below the instructions", 0, 0);
        if (check.Count is { } size)
        {
            var wrong = below.Where(e => Math.Abs(e.Size - size) > 0.6f).ToList();
            if (wrong.Count == below.Count)
                return Fail2(assertion, $"every painted run is {below[0].Size}px, the sentence states {size}px");
        }
        if (check.Mode is { } mode)
        {
            var mismatch = mode switch
            {
                "bold" => below.All(e => !e.Bold),
                "italic" => below.All(e => !e.Italic),
                "normal" => below.All(e => e.Bold || e.Italic),
                _ => false,
            };
            if (mismatch)
                return Fail2(assertion, $"no painted run resolved the stated {mode} face (families: {below[0].Typeface})");
        }
        if (check.Edge is { } pitchText && float.TryParse(pitchText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pitch))
        {
            var baselines = below.Select(e => e.BaselineY).Distinct().OrderBy(v => v).ToList();
            if (baselines.Count < 2)
                return new(WptRunner.Cat.Unsupported, "Visual check: only one painted line; no baseline pitch to read", 0, 0);
            var gaps = baselines.Zip(baselines.Skip(1), (a, b) => b - a).ToList();
            if (gaps.Any(g => Math.Abs(g - pitch) > 1.5f))
                return Fail2(assertion, $"baseline gaps [{string.Join(", ", gaps.Select(g => $"{g:F1}"))}] do not state {pitch}px");
        }
        if (check.Shape is { } family && family is not ("serif" or "sans-serif" or "cursive" or "monospace" or "fantasy"))
        {
            if (!below.Any(e => e.Typeface.Contains(family, StringComparison.OrdinalIgnoreCase)))
                return Fail2(assertion, $"no painted run uses '{family}' (families: {below[0].Typeface})");
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    private static List<List<Lite.Rendering.PaintLog.Entry>> GroupPaintByBaseline(List<Lite.Rendering.PaintLog.Entry> entries)
    {
        var groups = new List<List<Lite.Rendering.PaintLog.Entry>>();
        foreach (var e in entries.OrderBy(e => e.BaselineY))
        {
            if (groups.Count > 0 && MathF.Abs(e.BaselineY - groups[^1][0].BaselineY) <= 3f)
                groups[^1].Add(e);
            else
                groups.Add([e]);
        }
        return groups;
    }
    // ------------------------------------------------------------------

    /// <summary>"The Xs / boxed Xs below should always be perfectly aligned in a grid"
    /// (inlines-004/005/006): the stated items are the leaf spans below the instructions (an
    /// inline holding only text). Grouped into lines by their top, every line's left edges
    /// match the first line's, item for item, within a pixel; the wrap must give at least two
    /// lines (one line is no grid).</summary>
    private static WptRunner.RunResult GridAligned(VisualCheck check, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var items = new List<SKRect>();
        void Walk(LayoutNode n)
        {
            if (n.TagName == "SPAN" && n.Box.BorderBox.Top >= top && n.Box.BorderBox.Width > 0 &&
                n.Children.All(c => c.TagName.StartsWith('#')))
            {
                if (n.InlineFragments is { Count: > 1 } fragments) items.AddRange(fragments.Select(f => f.Item1));
                else items.Add(n.Box.BorderBox);
                return;
            }
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        if (items.Count < 4)
            return new(WptRunner.Cat.Unsupported, "Visual check: fewer than four grid items below the instructions", 0, 0);
        var rows = items.GroupBy(r => (int)MathF.Round(r.Top)).OrderBy(g => g.Key)
            .Select(g => g.OrderBy(r => r.Left).ToList()).ToList();
        if (rows.Count < 2)
            return Fail2(assertion, "the items fill a single line: no grid to compare");
        var first = rows[0];
        for (var r = 1; r < rows.Count; r++)
            for (var j = 0; j < rows[r].Count; j++)
            {
                if (j >= first.Count)
                    return Fail2(assertion, $"line {r + 1} holds more items ({rows[r].Count}) than the first ({first.Count})");
                if (MathF.Abs(rows[r][j].Left - first[j].Left) > 1f)
                    return Fail2(assertion, $"item {j + 1} of line {r + 1} starts at x={rows[r][j].Left:0.#}, " +
                                            $"the first line's at x={first[j].Left:0.#}");
            }
        return Passed($"{assertion} ({rows.Count} lines of {first.Count})");
    }

    /// <summary>"The first line (and only the first line) of the paragraph below has all
    /// characters of each word in uppercase" (first-line-selector-014/015, at each resize
    /// width): the first painted line below the instructions has letters and no lowercase
    /// letter, and the second has lowercase letters (the transform stopped at the line).</summary>
    private static WptRunner.RunResult FirstLineCase(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        var assertion = Describe(check);
        var lines = PaintedLines(paint?.Where(e => e.BaselineY > top).ToList())
            .Select(NormalizeLine).Where(l => l.Any(char.IsLetter)).ToList();
        if (lines.Count < 2)
            return new(WptRunner.Cat.Unsupported, "Visual check: fewer than two painted lines below the instructions", 0, 0);
        if (lines[0].Count(char.IsLetter) < 5 || lines[0].Any(char.IsLower))
            return Fail2(assertion, $"the first line is not all uppercase: '{Truncate(lines[0])}'");
        if (!lines[1].Any(char.IsLower))
            return Fail2(assertion, $"the second line is uppercase too: '{Truncate(lines[1])}'");
        return Passed(assertion);
    }

    /// <summary>"Each word should be enclosed in a blue rectangle and there should be no stray
    /// pieces of blue rectangle anywhere else on the page" (inlines-003, at each resize width):
    /// the stated-colour components below the instructions are exactly one ring per word span
    /// (each matching its span's border box within a few pixels) and nothing else.</summary>
    private static WptRunner.RunResult WordBoxes(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        if (check.Color is not { } colorName || !Named.ContainsKey(colorName))
            return new(WptRunner.Cat.Unsupported, "Visual check: the word-box check names no colour", 0, 0);
        var words = new List<SKRect>();
        void Walk(LayoutNode n)
        {
            if (n.TagName == "SPAN" && n.Box.BorderBox.Top >= top && n.Box.Border.Top > 0 &&
                n.Children.All(c => c.TagName.StartsWith('#')))
            {
                if (n.InlineFragments is { Count: > 1 })
                {
                    words.Add(SKRect.Empty);  // a word split across lines is not one rectangle
                    return;
                }
                // §10.6.1: the border wraps the content area, not the line-height box.
                words.Add(BoxEngine.InlineContentArea(n, n.Box).BorderBox);
                return;
            }
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        if (words.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no bordered word spans below the instructions", 0, 0);
        if (words.Any(w => w.IsEmpty))
            return Fail2(assertion, "a word's box is split across lines");
        var components = Components(bitmap, top, out var clipped);
        if (clipped)
            return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var rings = components.Where(c => Matches(colorName, c.Color)).ToList();
        if (rings.Count != words.Count)
            return Fail2(assertion, $"{rings.Count} {colorName} pieces paint for {words.Count} words");
        foreach (var w in words)
            if (!rings.Any(r => MathF.Abs(r.Left - w.Left) <= 3 && MathF.Abs(r.Right - w.Right) <= 3 &&
                                MathF.Abs(r.Top - w.Top) <= 3 && MathF.Abs(r.Bottom - w.Bottom) <= 3))
                return Fail2(assertion, $"no {colorName} rectangle matches the word box at ({w.Left:0},{w.Top:0})..({w.Right:0},{w.Bottom:0})");
        return Passed($"{assertion} ({words.Count} words)");
    }

    /// <summary>"There is a cat sitting on a green bar below": a green bar with the cat's
    /// black line-art strokes in the band directly above it.</summary>
    private static WptRunner.RunResult CatsOnBar(VisualCheck check, SKBitmap bitmap, int top)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        // The bar is whatever the paragraph's background shows below the image: in inlines-011/012
        // (an opaque 98x99 image in a 98px paragraph, 'font-size: 20px; line-height: 1') that is
        // the strut's descent less its half-leading (§10.8.1), 3-4px in any font — so a bar is
        // a stated-colour component at least 3px tall and wider than tall (inlines-001's is a 1em
        // image border, 98x16), and the cat must sit ON it: its strokes reach the rows directly
        // above the bar.
        var bars = TopLevel(components).Where(s => s.Width >= 40 && s.Height >= 3 && s.Width >= 2 * s.Height &&
                                                   Matches(check.Color ?? "green", s.Color)).ToList();
        var assertion = Describe(check);
        if (bars.Count == 0)
            return Fail2(assertion, $"no {check.Color} bar below the instructions");
        var clip = new SKRectI(0, 0, bitmap.Width, bitmap.Height);
        foreach (var bar in bars)
        {
            var above = SKRectI.Intersect(new SKRectI(bar.Left, Math.Max(0, bar.Top - 60), bar.Right, bar.Top), clip);
            var touching = SKRectI.Intersect(new SKRectI(bar.Left, Math.Max(0, bar.Top - 4), bar.Right, bar.Top), clip);
            if (BlackCoverage(bitmap, above) >= 0.02 && BlackCoverage(bitmap, touching) > 0)
                return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        return Fail2(assertion, "no cat strokes sitting on the bar");
    }

    /// <summary>"The width of … the first line of 'Filler Text' is larger than the second
    /// line": the first ink band below the instructions is wider than the next one. When a
    /// surrounding border joins every line into one band, re-read inside the border's interior.
    /// Also handles line-count, equal-width line pairs, and monotonic line darkness.</summary>
    private static WptRunner.RunResult FirstLineWider(VisualCheck check, SKBitmap bitmap, int top)
    {
        var bands = InkBands(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        if (bands.Count == 1)
        {
            var topShapes = TopLevel(Components(bitmap, top, out _));
            if (topShapes.Count == 1 && topShapes[0].Rectangular && topShapes[0].Width >= 40 && topShapes[0].Height >= 24)
            {
                var s = topShapes[0];
                var inner = new SKRectI(s.Left + 4, s.Top + 4, s.Right - 4, s.Bottom - 4);
                if (inner.Width > 0 && inner.Height > 0)
                    bands = InkBandsOf(Components(bitmap, inner, out _));
            }
        }
        var assertion = Describe(check);
        if (check.Variant == "line-count")
        {
            var want = check.Count ?? 2;
            return bands.Count >= want
                ? Passed($"{assertion} ({bands.Count} lines)")
                : Fail2(assertion, $"{bands.Count} text band(s) below the instructions (needs {want}+)");
        }
        if (check.Variant == "weight-monotonic")
        {
            if (bands.Count < 2)
                return Fail2(assertion, $"{bands.Count} text band(s) below the instructions (needs 2+)");
            // Normalize by band ink width so lines with different word lengths compare stroke density.
            var darkness = bands.Select(b =>
            {
                var w = Math.Max(1, b.Members.Max(m => m.Right) - b.Members.Min(m => m.Left));
                return BandDarkness(bitmap, b.Top, b.Bottom) / w;
            }).ToList();
            for (var i = 1; i < darkness.Count; i++)
                if (darkness[i] < darkness[i - 1] * 0.90)
                    return Fail2(assertion, $"line {i + 1} is lighter than line {i} ({darkness[i]:F1} < {darkness[i - 1]:F1})");
            if (darkness[^1] <= darkness[0] * 1.03)
                return Fail2(assertion, $"no darkness increase from first line ({darkness[0]:F1}) to last ({darkness[^1]:F1})");
            return Passed($"{assertion} ({bands.Count} lines)");
        }
        if (check.Variant == "same-width")
        {
            // Raw row-scan bands so 1px box-drawing lines (font-family-012) are not dropped by
            // the component size filter.
            var rowBands = RawRowBands(bitmap, top);
            var want = check.Count ?? 2;
            if (rowBands.Count != want)
                return Fail2(assertion, $"{rowBands.Count} bands below the instructions (needs {want})");
            var diff = Math.Abs(rowBands[0].Width - rowBands[1].Width);
            return diff <= 2
                ? Passed(assertion)
                : Fail2(assertion, $"line widths differ: {rowBands[0].Width}px vs {rowBands[1].Width}px");
        }
        if (bands.Count < 2)
            return Fail2(assertion, $"{bands.Count} text band(s) below the instructions (needs 2)");
        int Width((int Top, int Bottom, List<Component> Members) band) =>
            band.Members.Count == 0 ? 0 : band.Members.Max(m => m.Right) - band.Members.Min(m => m.Left);
        if (Width(bands[0]) <= Width(bands[1]))
            return Fail2(assertion, $"first line ({Width(bands[0])}px) is not wider than the second ({Width(bands[1])}px)");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    private static List<(int Top, int Bottom, int Left, int Right, int Width)> RawRowBands(SKBitmap bitmap, int top)
    {
        var pixels = bitmap.Pixels;
        var w = bitmap.Width;
        var bands = new List<(int Top, int Bottom, int Left, int Right, int Width)>();
        int curTop = -1, curBot = -1, curLeft = int.MaxValue, curRight = -1;
        for (var y = Math.Max(0, top); y < bitmap.Height; y++)
        {
            int rowLeft = int.MaxValue, rowRight = -1;
            for (var x = 0; x < w; x++)
                if (Distance(pixels[y * w + x], SKColors.White) > InkThreshold)
                { rowLeft = Math.Min(rowLeft, x); rowRight = Math.Max(rowRight, x + 1); }
            if (rowRight >= 0)
            {
                if (curTop < 0) curTop = y;
                curBot = y + 1;
                curLeft = Math.Min(curLeft, rowLeft);
                curRight = Math.Max(curRight, rowRight);
            }
            else if (curTop >= 0)
            {
                bands.Add((curTop, curBot, curLeft, curRight, curRight - curLeft));
                curTop = -1; curLeft = int.MaxValue; curRight = -1;
            }
        }
        if (curTop >= 0) bands.Add((curTop, curBot, curLeft, curRight, curRight - curLeft));
        return bands;
    }

    internal static double BandDarkness(SKBitmap bitmap, int y0, int y1)
    {
        var pixels = bitmap.Pixels;
        var w = bitmap.Width;
        double sum = 0;
        for (var y = Math.Max(0, y0); y < Math.Min(bitmap.Height, y1); y++)
        for (var x = 0; x < w; x++)
        {
            var p = pixels[y * w + x];
            var lum = (p.Red + p.Green + p.Blue) / 3.0;
            if (255 - lum > InkThreshold) sum += 255 - lum;
        }
        return sum;
    }

    /// <summary>"This text is within the green box": the instruction text's ink lies inside
    /// a box of the stated color. Also dispatches R2 box-and-text/linebox geometry variants.</summary>
    private static WptRunner.RunResult TextInBox(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        if (check.Variant == "overflow")
        {
            var boxColor = check.Color ?? "orange";
            var comps = Components(bitmap, top, out _);
            var box = TopLevel(comps).FirstOrDefault(s => s.Width >= 40 && s.Height >= 10 && Matches(boxColor, s.Color));
            if (box.Width == 0) return Fail2(assertion, $"no {boxColor} box below the instructions");
            // Scan raw pixels to the right of box.Right in the box's vertical band so overflowing
            // inline text is not clipped to the parent block's border box.
            int right = -1;
            for (var y = box.Top; y < box.Bottom; y++)
            for (var x = box.Right + 1; x < bitmap.Width; x++)
                if (Distance(bitmap.GetPixel(x, y), SKColors.White) > InkThreshold)
                    right = Math.Max(right, x + 1);
            return right > box.Right + 2
                ? Passed(assertion)
                : Fail2(assertion, $"no text ink extends beyond {boxColor} box right edge x={box.Right}");
        }
        if (check.Variant == "corner-marker")
        {
            var outerColor = check.Color ?? "orange";
            var innerColor = check.ColorA ?? "black";
            var comps = Components(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            var outer = TopLevel(comps).FirstOrDefault(s => Matches(outerColor, s.Color) && s.Width >= 24 && s.Height >= 24);
            if (outer.Width == 0) return Fail2(assertion, $"no {outerColor} box below the instructions");
            var inner = comps.FirstOrDefault(s => !s.Equals(outer) && Matches(innerColor, s.Color) &&
                s.Left >= outer.Left - 2 && s.Right <= outer.Right + 2 && s.Top >= outer.Top - 2 && s.Bottom <= outer.Bottom + 2 &&
                s.Width >= 10 && s.Height >= 10);
            if (inner.Width == 0) return Fail2(assertion, $"no {innerColor} box inside the {outerColor} box");
            if (Math.Abs(inner.Top - outer.Top) > 3)
                return Fail2(assertion, $"{innerColor} box top {inner.Top} is not at {outerColor} top {outer.Top}");
            if (check.Side == "right" ? Math.Abs(inner.Right - outer.Right) > 3 : Math.Abs(inner.Left - outer.Left) > 3)
                return Fail2(assertion, $"{innerColor} box is not in the upper-{check.Side} corner of {outerColor}");
            var bullets = comps.Where(s => Math.Max(s.Width, s.Height) <= 24 && s.Top < outer.Bottom && s.Bottom > outer.Top &&
                (check.Side == "right" ? s.Left >= outer.Right - EdgeTolerance : s.Right <= outer.Left + EdgeTolerance)).ToList();
            if (bullets.Count == 0) return Fail2(assertion, $"no marker bullet on the {check.Side}-hand side");
            if (check.BulletColor is { } bc && !bullets.Any(b => Matches(bc, b.Color)))
                return Fail2(assertion, $"marker bullet is not {bc}");
            return Passed(assertion);
        }
        if (check.Variant == "inner-same-height")
        {
            var outerColor = check.Color ?? "blue";
            var innerColor = check.ColorA ?? "black";
            var comps = Components(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            var outers = comps.Where(s => Matches(outerColor, s.Color) && s.Width >= 8 && s.Height >= 8).ToList();
            var inners = comps.Where(s => Matches(innerColor, s.Color) && s.Width >= 8 && s.Height >= 8).ToList();
            if (outers.Count == 0 || inners.Count == 0)
                return Fail2(assertion, $"found {outers.Count} {outerColor} and {inners.Count} {innerColor} boxes");
            var allHeights = outers.Concat(inners).Select(s => s.Height).ToList();
            return allHeights.Max() - allHeights.Min() <= EdgeTolerance
                ? Passed(assertion)
                : Fail2(assertion, $"heights differ: {string.Join(", ", allHeights)}");
        }
        if (check.Variant == "tight-wrap")
        {
            var outerColor = check.Color ?? "orange";
            var innerColor = check.ColorA ?? "black";
            var comps = Components(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            var outer = TopLevel(comps).FirstOrDefault(s => Matches(outerColor, s.Color) && s.Width >= 40 && s.Height >= 16);
            if (outer.Width == 0) return Fail2(assertion, $"no {outerColor} rectangle below the instructions");
            var inners = comps.Where(s => Matches(innerColor, s.Color) && s.Width >= 8 && s.Height >= 8 &&
                s.Left >= outer.Left - 2 && s.Right <= outer.Right + 2 && s.Top >= outer.Top - 2 && s.Bottom <= outer.Bottom + 2).ToList();
            if (inners.Count < 2) return Fail2(assertion, $"fewer than 2 {innerColor} squares inside {outerColor}");
            var minTop = inners.Min(s => s.Top);
            var maxBot = inners.Max(s => s.Bottom);
            if (Math.Abs(minTop - outer.Top) > 2 || Math.Abs(outer.Bottom - maxBot) > 2)
                return Fail2(assertion, $"{outerColor} ({outer.Top}..{outer.Bottom}) does not tightly wrap {innerColor} ({minTop}..{maxBot})");
            return Passed(assertion);
        }
        if (check.Variant == "step-boxes")
        {
            var bgColor = check.Color ?? "teal";
            var boxColor = check.ColorA ?? "white";
            var want = check.Count ?? 4;
            // Locate the tiled block from the layout tree (a tiled grid image like square-teal.png
            // splits into alternating teal/aqua grid lines that do not merge into one teal component).
            LayoutNode? blockNode = null;
            void FindBlock(LayoutNode n)
            {
                if (blockNode is not null) return;
                if (!n.TagName.StartsWith('#') && n.Box.BorderBox.Top >= top &&
                    n.Box.BorderBox.Width >= 80 && n.Box.BorderBox.Height >= 40 &&
                    n.TagName is "DIV" or "P") { blockNode = n; return; }
                foreach (var c in n.Children) FindBlock(c);
            }
            FindBlock(root);
            if (blockNode is null) return Fail2(assertion, $"no {bgColor} block below the instructions");
            var block = SKRectI.Round(blockNode.Box.BorderBox);
            block.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            var innerComps = Components(bitmap, new SKRectI(block.Left + 2, block.Top + 2, block.Right - 2, block.Bottom - 2), out _)
                .Where(s => Matches(boxColor, s.Color) && s.Rectangular && s.Width >= 12 && s.Height >= 12)
                .OrderBy(s => s.Left).ToList();
            if (innerComps.Count != want)
                return Fail2(assertion, $"expected {want} {boxColor} boxes in {bgColor} block, found {innerComps.Count}");
            if (innerComps.Max(s => s.Width) - innerComps.Min(s => s.Width) > EdgeTolerance ||
                innerComps.Max(s => s.Height) - innerComps.Min(s => s.Height) > EdgeTolerance)
                return Fail2(assertion, "the inner boxes differ in size");
            for (var i = 1; i < innerComps.Count; i++)
                if (innerComps[i].Top <= innerComps[i - 1].Top)
                    return Fail2(assertion, $"box {i + 1} (top {innerComps[i].Top}) is not lower than box {i} (top {innerComps[i - 1].Top})");
            return Passed(assertion);
        }
        if (check.Variant == "space-above-box")
        {
            var boxColor = check.Color ?? "blue";
            var comps = Components(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            var box = TopLevel(comps).FirstOrDefault(s => Matches(boxColor, s.Color) && s.Width >= 40 && s.Height >= 20);
            if (box.Width == 0) return Fail2(assertion, $"no {boxColor} box below the instructions");
            var aboveBands = InkBandsOf(comps.Where(c => c.Bottom <= box.Top + 1 && !Matches(boxColor, c.Color)).ToList());
            if (aboveBands.Count == 0) return Fail2(assertion, $"no text line above the {boxColor} box");
            var gap = box.Top - aboveBands[0].Bottom;
            return gap >= 2
                ? Passed(assertion)
                : Fail2(assertion, $"no space between first text line (bottom {aboveBands[0].Bottom}) and {boxColor} box (top {box.Top})");
        }
        if (check.Variant == "bottoms-aligned")
        {
            var bands = InkBands(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (bands.Count == 0) return Fail2(assertion, "no ink bands below the instructions");
            var last = bands[^1].Members.Where(c => c.Height >= 8).ToList();
            if (last.Count < 8) return Fail2(assertion, $"fewer than 8 glyph components on the aligned line ({last.Count})");
            var spread = last.Max(c => c.Bottom) - last.Min(c => c.Bottom);
            return spread <= 2
                ? Passed(assertion)
                : Fail2(assertion, $"glyph bottoms spread by {spread}px ({last.Min(c => c.Bottom)}..{last.Max(c => c.Bottom)})");
        }
        if (check.Variant == "right-half-le")
        {
            var comps = Components(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            var tops = TopLevel(comps);
            if (tops.Count != 1 || tops[0].Width < 20 || tops[0].Height < 12)
                return Fail2(assertion, $"expected one box below the instructions, found {tops.Count}");
            var s = tops[0];
            var midX = (s.Left + s.Right) / 2;
            int HalfHeight(int x0, int x1)
            {
                int minY = int.MaxValue, maxY = -1;
                for (var y = s.Top; y < s.Bottom; y++)
                for (var x = x0; x < x1; x++)
                    if (Distance(bitmap.GetPixel(x, y), SKColors.White) > InkThreshold)
                    { minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
                return maxY < minY ? 0 : maxY - minY + 1;
            }
            var lh = HalfHeight(s.Left + 1, midX - 1);
            var rh = HalfHeight(midX + 1, s.Right - 1);
            return rh >= 8 && rh <= lh + EdgeTolerance
                ? Passed(assertion)
                : Fail2(assertion, $"right half height {rh}px vs left half {lh}px");
        }
        if (check.Variant == "monotonic-grow")
        {
            var comps = TopLevel(Components(bitmap, top, out var clipped))
                .Where(c => c.Height >= 1 && c.Width >= 1).OrderBy(c => c.Left).ToList();
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (comps.Count < 4) return Fail2(assertion, $"only {comps.Count} shapes below the instructions");
            for (var i = 1; i < comps.Count; i++)
                if (comps[i].Height < comps[i - 1].Height - 1)
                    return Fail2(assertion, $"item {i + 1} ({comps[i].Height}px) is shorter than item {i} ({comps[i - 1].Height}px)");
            if (comps[^1].Height <= comps[0].Height + 2)
                return Fail2(assertion, $"shapes did not grow ({comps[0].Height}px to {comps[^1].Height}px)");
            return Passed(assertion);
        }
        if (check.Variant == "instruction-border")
        {
            var col = check.Color ?? "green";
            LayoutNode? pNode = null;
            void FindP(LayoutNode n)
            {
                if (pNode is not null) return;
                if (n.TagName == "P" && n.Box.BorderBox.Width > 0) { pNode = n; return; }
                foreach (var c in n.Children) FindP(c);
            }
            FindP(root);
            if (pNode is null) return new(WptRunner.Cat.Unsupported, "Visual check: no instruction paragraph", 0, 0);
            var b = SKRectI.Round(pNode.Box.BorderBox);
            b.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            if (b.Width < 10 || b.Height < 10) return Fail2(assertion, "paragraph box too small");
            bool EdgeHasColor(int x0, int y0, int x1, int y1)
            {
                long hit = 0, total = 0;
                for (var y = y0; y < y1; y++)
                for (var x = x0; x < x1; x++)
                {
                    total++;
                    if (ColorBlendMatches(col, bitmap.GetPixel(x, y), SKColors.White)) hit++;
                }
                return total > 0 && hit * 4 >= total;
            }
            var ok = EdgeHasColor(b.Left, b.Top, b.Right, Math.Min(b.Bottom, b.Top + 4)) &&
                     EdgeHasColor(b.Left, Math.Max(b.Top, b.Bottom - 4), b.Right, b.Bottom) &&
                     EdgeHasColor(b.Left, b.Top, Math.Min(b.Right, b.Left + 4), b.Bottom) &&
                     EdgeHasColor(Math.Max(b.Left, b.Right - 4), b.Top, b.Right, b.Bottom);
            return ok ? Passed(assertion) : Fail2(assertion, $"paragraph does not have a solid {col} border on all 4 sides");
        }
        if (check.Variant == "instruction-bg")
        {
            var col = check.Color ?? "green";
            var crop = new SKRectI(0, 0, bitmap.Width, Math.Min(bitmap.Height, top + 2));
            var (stated, all) = ColorShare(bitmap, crop, col);
            return stated >= 500 && all > 0
                ? Passed(assertion)
                : Fail2(assertion, $"instruction does not have a {col} background ({stated} {col} px)");
        }
        if (check.Variant == "instruction-text-color")
        {
            var col = check.Color ?? "green";
            var crop = new SKRectI(0, 0, bitmap.Width, Math.Min(bitmap.Height, top + 2));
            long stated = 0, all = 0;
            for (var y = crop.Top; y < crop.Bottom; y++)
            for (var x = crop.Left; x < crop.Right; x++)
            {
                var p = bitmap.GetPixel(x, y);
                if (Distance(p, SKColors.White) <= InkThreshold) continue;
                all++;
                if (ColorBlendMatches(col, p, SKColors.White)) stated++;
            }
            return all > 0 && stated * 2 >= all
                ? Passed(assertion)
                : Fail2(assertion, $"instruction sentence is not {col} ({stated}/{all} ink px)");
        }
        if (check.Variant == "box-no-fail")
        {
            var boxCol = check.Color ?? "green";
            var comps = Components(bitmap, top, out _);
            if (!TopLevel(comps).Any(s => Matches(boxCol, s.Color) && s.Width >= 20 && s.Height >= 10))
                return Fail2(assertion, $"no {boxCol} box below the instructions");
            // The element that CARRIES the word, not the ancestor whose aggregated text holds
            // it: a block's own box also holds whatever its ::first-line background paints.
            var failNode = FindNodeByText(root, top, "fail", innermost: true);
            if (failNode is not null)
            {
                var fb = SKRectI.Round(failNode.Box.BorderBox);
                fb.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
                long inkPx = 0;
                for (var y = fb.Top; y < fb.Bottom; y++)
                for (var x = fb.Left; x < fb.Right; x++)
                    if (Distance(bitmap.GetPixel(x, y), SKColors.White) > InkThreshold) inkPx++;
                if (inkPx > 10)
                    return Fail2(assertion, $"the word 'FAIL' is visible ({inkPx} ink px)");
            }
            return Passed(assertion);
        }
        if (check.Variant == "rtl-borders")
        {
            var bands = InkBands(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (bands.Count < 2) return Fail2(assertion, $"fewer than 2 lines below the instructions ({bands.Count})");
            var first = bands[0].Members;
            var last = bands[^1].Members;
            var firstRight = first.Max(m => m.Right);
            var lastLeft = last.Min(m => m.Left);
            var rightOrange = first.Any(m => Matches(check.ColorA!, m.Color) && m.Right >= firstRight - 4);
            var leftBlue = last.Any(m => Matches(check.ColorB!, m.Color) && m.Left <= lastLeft + 4);
            if (!rightOrange) return Fail2(assertion, $"first line has no {check.ColorA} border on its right");
            if (!leftBlue) return Fail2(assertion, $"last line has no {check.ColorB} border on its left");
            return Passed(assertion);
        }
        if (check.Variant == "three-band")
        {
            var comps = TopLevel(Components(bitmap, top, out var clipped))
                .Where(c => c.Rectangular && c.Width >= 8 && c.Height >= 8).OrderBy(c => c.Left).ToList();
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (comps.Count != 3) return Fail2(assertion, $"expected 3 solid rectangles, found {comps.Count}");
            if (comps.Max(c => c.Top) - comps.Min(c => c.Top) > 2 || comps.Max(c => c.Bottom) - comps.Min(c => c.Bottom) > 2)
                return Fail2(assertion, "the 3 rectangles do not align vertically into a band");
            for (var i = 1; i < 3; i++)
                if (comps[i].Left - comps[i - 1].Right > 2)
                    return Fail2(assertion, $"gap of {comps[i].Left - comps[i - 1].Right}px between rectangle {i} and {i + 1}");
            return Passed(assertion);
        }
        var components = Components(bitmap, top, out _);
        var defaultColor = check.Color ?? "green";
        var boxes = TopLevel(components).Where(s => s.Width >= 40 && s.Height >= 20 && Matches(defaultColor, s.Color)).ToList();
        foreach (var box in boxes)
        {
            var textInk = Components(bitmap, new SKRectI(box.Left + 2, box.Top + 2, box.Right - 2, box.Bottom - 2), out _)
                .Where(c => !Matches(defaultColor, c.Color)).ToList();
            if (textInk.Count > 0 && textInk.Max(c => (long)c.Width * c.Height) >= 8)
                return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        return Fail2(assertion, $"no text ink inside a {defaultColor} box");
    }

    /// <summary>"There are two boxes on the page and they are the same height. One box
    /// needs to be slanted to one side": two shapes with equal bounding-box heights, at
    /// least one non-rectangular. Also handles R2 two-box alignment/size/marker variants.</summary>
    private static string? SlantPair(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        if (check.Variant == "same-height-tops")
        {
            if (shapes.Count != 2) return $"{shapes.Count} shapes below (needs exactly 2)";
            if (Math.Abs(shapes[0].Height - shapes[1].Height) > EdgeTolerance)
                return $"heights differ: {shapes[0].Height}px vs {shapes[1].Height}px";
            if (Math.Abs(shapes[0].Top - shapes[1].Top) > EdgeTolerance)
                return $"tops differ: {shapes[0].Top} vs {shapes[1].Top}";
            return null;
        }
        if (check.Variant == "slant-tops")
        {
            if (shapes.Count != 2) return $"{shapes.Count} shapes below (needs exactly 2)";
            if (Math.Abs(shapes[0].Height - shapes[1].Height) > EdgeTolerance)
                return $"heights differ: {shapes[0].Height}px vs {shapes[1].Height}px";
            if (Math.Abs(shapes[0].Top - shapes[1].Top) > EdgeTolerance)
                return $"tops differ: {shapes[0].Top} vs {shapes[1].Top}";
            if (shapes.All(s => s.Rectangular)) return "neither box is slanted (both are exact rectangles)";
            return null;
        }
        if (check.Variant == "same-height-marker")
        {
            var a = shapes.FirstOrDefault(s => Matches(check.ColorA!, s.Color) && s.Width >= 20 && s.Height >= 20);
            var b = shapes.FirstOrDefault(s => Matches(check.ColorB!, s.Color) && s.Width >= 20 && s.Height >= 20);
            if (a.Width == 0 || b.Width == 0) return $"missing {check.ColorA} or {check.ColorB} box";
            if (Math.Abs(a.Height - b.Height) > EdgeTolerance)
                return $"heights differ: {a.Height}px vs {b.Height}px";
            var bullet = shapes.Any(s => Math.Max(s.Width, s.Height) <= 24 && s.Right <= a.Left + EdgeTolerance &&
                s.Top < a.Bottom && s.Bottom > a.Top);
            return bullet ? null : $"no marker bullet to the left of the {check.ColorA} box";
        }
        if (check.Variant == "same-size-bottom-marker")
        {
            var big = shapes.Where(s => s.Width >= 24 && s.Height >= 24).OrderBy(s => s.Top).ToList();
            if (big.Count != 2) return $"expected 2 boxes, found {big.Count}";
            if (Math.Abs(big[0].Width - big[1].Width) > EdgeTolerance || Math.Abs(big[0].Height - big[1].Height) > EdgeTolerance)
                return $"box sizes differ: {big[0].Width}x{big[0].Height} vs {big[1].Width}x{big[1].Height}";
            var bot = big[1];
            var bullet = shapes.Any(s => Math.Max(s.Width, s.Height) <= 24 && s.Right <= bot.Left + EdgeTolerance &&
                s.Top < bot.Bottom && s.Bottom > bot.Top);
            return bullet ? null : "no marker bullet to the left of the bottom box";
        }
        if (check.Variant == "left-ge-right")
        {
            if (shapes.Count != 2) return $"{shapes.Count} shapes below (needs exactly 2)";
            var ordered = shapes.OrderBy(s => s.Left).ToList();
            if (ordered[0].Width + EdgeTolerance < ordered[1].Width || ordered[0].Height + EdgeTolerance < ordered[1].Height)
                return $"left box ({ordered[0].Width}x{ordered[0].Height}) is smaller than right ({ordered[1].Width}x{ordered[1].Height})";
            return null;
        }
        if (check.Variant == "wider-or-equal")
        {
            var a = shapes.FirstOrDefault(s => Matches(check.ColorA!, s.Color) && s.Width >= 8);
            var b = shapes.FirstOrDefault(s => Matches(check.ColorB!, s.Color) && s.Width >= 8);
            if (a.Width == 0 || b.Width == 0) return $"missing {check.ColorA} or {check.ColorB} box";
            return a.Width + EdgeTolerance >= b.Width ? null : $"{check.ColorA} width {a.Width}px < {check.ColorB} width {b.Width}px";
        }
        if (shapes.Count != 2) return $"{shapes.Count} shapes below (needs exactly 2)";
        if (Math.Abs(shapes[0].Height - shapes[1].Height) > EdgeTolerance)
            return $"heights differ: {shapes[0].Height}px vs {shapes[1].Height}px";
        if (shapes.All(s => s.Rectangular)) return "neither box is slanted (both are exact rectangles)";
        return null;
    }

    /// <summary>"There should be a bright green line below the orange square": a square of
    /// the stated color with a line of the line color directly beneath it. Also handles R2
    /// vertical-order / white-space-gap / single-colored-box-present checks.</summary>
    private static string? LineBelow(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        if (check.Variant == "above")
        {
            var upper = shapes.FirstOrDefault(s => Matches(check.ColorA!, s.Color) && s.Width >= 8);
            var lower = shapes.FirstOrDefault(s => Matches(check.ColorB!, s.Color) && s.Width >= 8);
            if (upper.Width == 0 || lower.Width == 0) return $"missing {check.ColorA} or {check.ColorB} box";
            return upper.Bottom <= lower.Top + EdgeTolerance ? null
                : $"{check.ColorA} bottom {upper.Bottom} is not above {check.ColorB} top {lower.Top}";
        }
        if (check.Variant is "gap-below" or "gap-above")
        {
            var sq = shapes.FirstOrDefault(s => Matches(check.ColorA!, s.Color) && s.Width >= 16 && s.Height >= 16);
            var ln = shapes.FirstOrDefault(s => Matches(check.ColorB!, s.Color) && s.Width > s.Height * 3);
            if (sq.Width == 0 || ln.Width == 0) return $"missing {check.ColorA} square or {check.ColorB} line";
            return check.Variant == "gap-below"
                ? (sq.Top > ln.Bottom + 1 ? null : $"no vertical space between {check.ColorB} bottom {ln.Bottom} and {check.ColorA} top {sq.Top}")
                : (ln.Top > sq.Bottom + 1 ? null : $"no vertical space between {check.ColorA} bottom {sq.Bottom} and {check.ColorB} top {ln.Top}");
        }
        if (check.Variant == "has-box")
        {
            var found = shapes.Any(s => Matches(check.ColorA!, s.Color) && s.Rectangular && s.Width >= 16 && s.Height >= 16);
            return found ? null : $"no {check.ColorA} box below the instructions";
        }
        var squares = shapes.Where(s => Matches(check.ColorA!, s.Color) && s.Width >= 8).ToList();
        var lines = shapes.Where(s => Matches(check.ColorB!, s.Color) && s.Width > s.Height * 3).ToList();
        if (squares.Count == 0) return $"no {check.ColorA} square below the instructions";
        if (lines.Count == 0) return $"no {check.ColorB} line below the instructions";
        foreach (var square in squares)
            foreach (var line in lines)
                if (line.Top >= square.Bottom - EdgeTolerance && line.Top <= square.Bottom + 6 &&
                    line.Left >= square.Left - EdgeTolerance && line.Right <= square.Right + EdgeTolerance)
                    return null;
        return "the line does not sit directly below the square";
    }

    private static double BlackCoverage(SKBitmap bitmap, SKRectI crop) => Coverage(bitmap, crop,
        static c => c.Red <= 0x30 && c.Green <= 0x30 && c.Blue <= 0x30);

    private static string? TwoSize(IReadOnlyList<Component> shapes, SKBitmap? bitmap = null)
    {
        // Two boxes that TOUCH side by side (a small Ahem box aligned against a large one,
        // vertical-align-112..120) read as one L-shaped component: split it into its runs of
        // columns with the same vertical extent, which recovers the two boxes when each run
        // is a filled rectangle.
        if (shapes.Count == 1 && !shapes[0].Rectangular && bitmap is not null &&
            SplitSideBySide(shapes[0], bitmap) is { } pair)
            shapes = pair;
        if (shapes.Count != 2) return $"{shapes.Count} top-level shapes below the instructions";
        var areaA = (long)shapes[0].Width * shapes[0].Height;
        var areaB = (long)shapes[1].Width * shapes[1].Height;
        var (big, small) = areaA >= areaB ? (areaA, areaB) : (areaB, areaA);
        return small * 3 / 2 > big ? $"both boxes are about the same size ({areaA} vs {areaB} px)" : null;
    }

    /// <summary>Splits one component into exactly two side-by-side filled rectangles: the
    /// columns group into runs of equal ink extent (top and bottom within a pixel), and each run
    /// must be solid in the component's color. Null when the component is not two such boxes.</summary>
    private static IReadOnlyList<Component>? SplitSideBySide(Component shape, SKBitmap bitmap)
    {
        bool Ink(int x, int y) => y >= 0 && y < bitmap.Height && x >= 0 && x < bitmap.Width &&
            Math.Abs(bitmap.GetPixel(x, y).Red - shape.Color.Red) <= 24 &&
            Math.Abs(bitmap.GetPixel(x, y).Green - shape.Color.Green) <= 24 &&
            Math.Abs(bitmap.GetPixel(x, y).Blue - shape.Color.Blue) <= 24;
        var runs = new List<(int Left, int Right, int Top, int Bottom)>();
        for (var x = shape.Left; x < shape.Right; x++)
        {
            int top = -1, bottom = -1;
            for (var y = shape.Top; y < shape.Bottom; y++)
                if (Ink(x, y)) { if (top < 0) top = y; bottom = y + 1; }
            if (top < 0) return null;
            if (runs.Count > 0 && Math.Abs(runs[^1].Top - top) <= 1 && Math.Abs(runs[^1].Bottom - bottom) <= 1)
                runs[^1] = (runs[^1].Left, x + 1, runs[^1].Top, runs[^1].Bottom);
            else
                runs.Add((x, x + 1, top, bottom));
        }
        if (runs.Count != 2) return null;
        foreach (var r in runs)
            for (var x = r.Left; x < r.Right; x++)
                for (var y = r.Top + 1; y < r.Bottom - 1; y++)
                    if (!Ink(x, y)) return null;
        return runs.Select(r => new Component(r.Left, r.Top, r.Right, r.Bottom, true, shape.Color)).ToList();
    }

    /// <summary>One large non-rectangular shape: a box that has been slanted.</summary>
    internal static string? SlantedBox(IReadOnlyList<Component> shapes, SKBitmap? bitmap = null)
    {
        // A glyph edge between two pixel rows leaves a paler row or two along the box; it is
        // the box's own edge, not a second shape.
        var body = shapes.OrderByDescending(s => (long)s.Width * s.Height).FirstOrDefault();
        shapes = shapes.Where(s => s.Equals(body) || s.Height > 2 || s.Left < body.Left - 1 || s.Right > body.Right + 1 ||
                                   s.Bottom < body.Top || s.Top > body.Bottom).ToList();
        if (shapes.Count != 1) return $"{shapes.Count} top-level shapes below the instructions" + string.Concat(shapes.Select(q => $" ({q.Left},{q.Top}) {q.Width}x{q.Height}"));
        var shape = shapes[0];
        if (shape.Rectangular) return "the shape is a straight rectangle, not slanted";
        if ((long)shape.Width * shape.Height >= 1500) return null;
        // A smaller shape is the suite's own box: one slanted Ahem glyph at the 16px initial
        // size (20x16 once sheared). Size alone cannot tell it from a slanted letter, so read
        // the shape itself: a sheared box is a parallelogram — every row one run of the same
        // length, the runs' starts drifting one way.
        if (bitmap is null || shape.Height < 10)
            return $"the shape is only {shape.Width}x{shape.Height}";
        return Parallelogram(bitmap, shape) is { } why ? $"the {shape.Width}x{shape.Height} shape is not a slanted box: {why}" : null;
    }

    /// <summary>Null when the component reads as a sheared filled box: each interior row is
    /// a single ink run, the run lengths agree within 3px, the run starts move monotonically
    /// (1px jitter allowed) by at least 2px over the height, and the box is mostly ink.</summary>
    internal static string? Parallelogram(SKBitmap bitmap, Component shape)
    {
        var background = CropBackground(bitmap, SKRectI.Intersect(SKRectI.Inflate(
            new SKRectI(shape.Left, shape.Top, shape.Right, shape.Bottom), 4, 4), new SKRectI(0, 0, bitmap.Width, bitmap.Height)));
        var runs = new List<(int Start, int Length)>();
        for (var y = shape.Top + 1; y < shape.Bottom - 1; y++)
        {
            int start = -1, end = -1, count = 0;
            var inRun = false;
            for (var x = shape.Left; x < shape.Right; x++)
            {
                var ink = Distance(bitmap.GetPixel(x, y), background) > InkThreshold;
                if (ink && !inRun) { count++; if (start < 0) start = x; }
                if (ink) end = x;
                inRun = ink;
            }
            if (count != 1) return $"row {y} holds {count} ink runs";
            runs.Add((start, end - start + 1));
        }
        if (runs.Count < 6) return "too few rows";
        if (runs.Max(r => r.Length) - runs.Min(r => r.Length) > 3) return "the rows differ in length";
        var drift = runs[^1].Start - runs[0].Start;
        if (Math.Abs(drift) < 2) return "the rows do not shift";
        var sign = Math.Sign(drift);
        for (var k = 1; k < runs.Count; k++)
            if ((runs[k].Start - runs[k - 1].Start) * sign < -1) return "the rows shift both ways";
        if (FillRatio(bitmap, shape) < 0.6) return "the shape is mostly empty";
        return null;
    }

    /// <summary>The deepest element below <paramref name="top"/> whose text mentions the
    /// filler text. The decoration checks use it because the filler may sit in a float or an
    /// inline-block inside a wrapper: the wrapper's text aggregates the child's, but a block
    /// with only floated children has zero height, so an ink crop taken at the wrapper's
    /// border box is empty (text-decoration-propagation-004/005) and a line drawn only under
    /// the child is not detected (propagation-003). Other text checks keep the first-element
    /// subject: their comparison boxes are the wrapper's (text-align-applies-to-008–011).</summary>
    private static LayoutNode? FindFillerDeep(LayoutNode root, int top)
    {
        LayoutNode? best = null;
        void Walk(LayoutNode node)
        {
            if (!node.TagName.StartsWith('#') && node.Box.BorderBox.Top >= top &&
                Normalize(Text(node)).Contains("filler text", StringComparison.Ordinal))
                best = node;
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return best;
    }

    /// <summary>"The green text is visible. It can be partially obscured by the black text"
    /// (font-weight-010…014): two absolutely positioned copies of the filler text overlap, so
    /// the dominant ink can be the obscuring colour while the stated one still shows. The read
    /// counts the stated colour's own pixels (the pure keyword, not antialiased blends) over the
    /// filler-text elements' union: they must be at least 5% of the ink and 300px. Two
    /// identical glyph runs stacked exactly leave none of the lower colour pure, so a weight
    /// that did not apply fails.</summary>
    private static WptRunner.RunResult TextVisible(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        if (check.Color is null || !Named.ContainsKey(check.Color))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated color is not a named color", 0, 0);
        var nodes = new List<LayoutNode>();
        void Walk(LayoutNode node)
        {
            if (!node.TagName.StartsWith('#') && node.Box.BorderBox.Top >= top &&
                Normalize(Text(node)).Contains("filler text", StringComparison.Ordinal) &&
                node.Box.BorderBox.Width > 0 && node.Box.BorderBox.Height > 0)
                nodes.Add(node);
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        if (nodes.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no filler-text element below the instructions", 0, 0);
        var ink = ElementInk(bitmap, nodes, 1, out var box);
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the text painted no ink", 1, 1, [new(assertion, 1, "no ink")], 0);
        var (stated, all) = ColorShare(bitmap, box, check.Color);
        var share = all == 0 ? 0 : (double)stated / all;
        return stated >= 300 && share >= 0.05
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: {stated} {check.Color} pixels ({share:P0} of the ink; needs 300+ and 5%+)", 1, 1,
                [new(assertion, 1, $"{stated} {check.Color} pixels")], 0);
    }

    /// <summary>The stated colour's own (unblended) pixels and the whole ink count inside a
    /// crop: a partly obscured text run leaves a share of its pure colour, while a run covered
    /// exactly leaves none.</summary>
    internal static (long Stated, long Ink) ColorShare(SKBitmap bitmap, SKRectI box, string color)
    {
        var background = CropBackground(bitmap, box);
        long stated = 0, all = 0;
        for (var y = box.Top; y < box.Bottom; y++)
        for (var x = box.Left; x < box.Right; x++)
        {
            var p = bitmap.GetPixel(x, y);
            if (Distance(p, background) <= InkThreshold) continue;
            all++;
            if (Matches(color, new SKColor(p.Red, p.Green, p.Blue))) stated++;
        }
        return (stated, all);
    }

    /// <summary>Whether <paramref name="px"/> is the stated CSS colour or an antialiased blend
    /// of it over <paramref name="bg"/> (alpha in [0.25, 1]). Fail-closed: wrong hues and
    /// unrelated colours never match.</summary>
    internal static bool ColorBlendMatches(string colorName, SKColor px, SKColor bg)
    {
        if (Matches(colorName, px)) return true;
        if (!Named.TryGetValue(colorName, out var want)) return false;
        if (Distance(px, bg) <= InkThreshold) return false;
        static bool BlendOf(SKColor target, SKColor p, SKColor b)
        {
            double dr = target.Red - b.Red, dg = target.Green - b.Green, db = target.Blue - b.Blue;
            var denom = dr * dr + dg * dg + db * db;
            if (denom < 1) return false;
            var alpha = ((p.Red - b.Red) * dr + (p.Green - b.Green) * dg + (p.Blue - b.Blue) * db) / denom;
            if (alpha < 0.25 || alpha > 1.05) return false;
            var er = Math.Abs(p.Red - (b.Red + alpha * dr));
            var eg = Math.Abs(p.Green - (b.Green + alpha * dg));
            var eb = Math.Abs(p.Blue - (b.Blue + alpha * db));
            return Math.Max(er, Math.Max(eg, eb)) <= 24;
        }
        return BlendOf(want, px, bg) || (colorName == "green" && BlendOf(Named["lime"], px, bg));
    }

    /// <summary>The filler text's decoration lines read from the render: an over-line band
    /// just above the ink, an under-line band just below it, and a through-line as a
    /// mid-height row of the text inked nearly solid (glyph gaps filled by the line).</summary>
    private static WptRunner.RunResult TextDecoration(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        if (check.Variant == "between-squares")
            return TextDecorationBetweenSquares(check, bitmap, top, assertion);
        if (check.Variant == "skip-box")
            return TextDecorationSkipBox(check, bitmap, root, top, assertion);
        if (check.Variant == "text-not-image")
            return TextDecorationTextNotImage(check, bitmap, root, top, assertion);
        if (check.Variant == "parent-child")
            return TextDecorationParentChild(check, bitmap, root, top, assertion);
        if (check.Anchor == "page" && check.Under is false)
            return TextDecorationNoPageUnderlines(bitmap, root, top, assertion);

        // "the text below" names the first text element after the instructions; its own text
        // (not a wrapper's aggregate) locates the ink, because the family's subject may be a
        // float or an inline-block whose wrapper has zero height. When Scope=="all", read the
        // outermost filler container so every descendant span is checked.
        LayoutNode? filler;
        if (check.Needle is { } needle)
            filler = FindNodeByText(root, top, needle);
        else if (check.Anchor == "next")
            filler = check.Scope == "all"
                ? TextElementsBelow(root, top).FirstOrDefault(n => Normalize(Text(n)).Length > 0)
                : TextElementsBelow(root, top).FirstOrDefault(n => Normalize(n.DisplayText).Length > 0);
        else
            filler = check.Scope == "all" ? FindFiller(root, top) : FindFillerDeep(root, top);

        if (filler is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no filler-text element below the instructions", 0, 0);
        var pad = check.Needle is not null ? 24 : 6;
        var ink = ElementInk(bitmap, filler, pad, out var box);
        var text = ink.Where(c => c.Height > 5).ToList();
        if (text.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: the filler text painted no readable ink", 0, 0);
        // When a needle is checked inside a taller parent (sub/super line-through), restrict
        // textTop/textBottom to the glyph components inside filler's own border box.
        var glyphPool = check.Needle is not null
            ? text.Where(c => c.Top >= filler.Box.BorderBox.Top - 2 && c.Bottom <= filler.Box.BorderBox.Bottom + 2).ToList()
            : text;
        if (glyphPool.Count == 0) glyphPool = text;
        int textTop = glyphPool.Min(c => c.Top), textBottom = glyphPool.Max(c => c.Bottom);
        int textLeft = glyphPool.Min(c => c.Left), textRight = glyphPool.Max(c => c.Right);
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var background = CropBackground(bitmap, box);
        long RowInked(int y)
        {
            if (y < 0 || y >= bitmap.Height) return 0;
            long inked = 0;
            for (var x = textLeft; x < textRight; x++)
            {
                var px = pixels[y * width + x];
                if (check.Color is { } col ? ColorBlendMatches(col, px, background) : Distance(px, background) > InkThreshold)
                    inked++;
            }
            return inked;
        }
        var spanPx = textRight - textLeft;
        var thresholdNum = check.Scope == "all" ? 17 : 3;
        var thresholdDen = check.Scope == "all" ? 20 : 5;
        bool RowNearlyInk(int y) => spanPx > 0 && RowInked(y) * thresholdDen >= spanPx * thresholdNum;
        // Band geometry (retuned for the UA-default serif face, Times New Roman): the over
        // band ends AT textTop (exclusive) and the under band starts AT textBottom — the old
        // bands reached 2 rows into the glyph tops and 1 row into the glyph bottoms, where
        // TNR's serifs ink 77-82% of a narrow filler span (measured: row textTop = 17/22 =
        // 0.773, row textBottom-1 = 18/22 = 0.818 on text-decoration-065) and false-triggered
        // the 3/5 threshold. Real decoration lines are continuous (measured ratio 1.000) and
        // sit clear of the glyphs: overline at textTop-3..-4, underline at textBottom+1
        // (text-decoration-001/002, both fonts). The needle-case bands already used these
        // glyph-exclusive bounds; the plain case now matches.
        var overFrom = check.Needle is not null ? Math.Max(top, textTop - pad) : textTop - 6;
        var overEnd = check.Needle is not null ? textTop - 1 : textTop;
        var underFrom = check.Needle is not null ? textBottom + 1 : textBottom;
        var underEnd = check.Needle is not null ? Math.Min(bitmap.Height, textBottom + pad + 1) : textBottom + 6;
        var over = overEnd > overFrom && Enumerable.Range(overFrom, overEnd - overFrom).Any(RowNearlyInk);
        var under = underEnd > underFrom && Enumerable.Range(underFrom, underEnd - underFrom).Any(RowNearlyInk);
        // A through-line fills the glyph gaps: when a line color is stated, the line's own
        // pixels cross the text (≥50% of the span on one mid-height row); otherwise ≥85%.
        var throughNum = check.Color is not null ? 1 : 17;
        var throughDen = check.Color is not null ? 2 : 20;
        var midFrom = check.Needle is not null ? textTop + 2 : textTop;
        var midTo = check.Needle is not null ? Math.Max(midFrom + 1, textBottom - 2) : Math.Max(textTop + 1, textBottom);
        var through = spanPx > 0 && Enumerable.Range(midFrom, midTo - midFrom)
            .Select(RowInked).Max() * throughDen >= spanPx * throughNum;

        if (check is { Over: false, Under: false, Through: false })
        {
            var painted = new[] { ("over", over), ("under", under), ("through", through) }
                .Where(l => l.Item2).Select(l => l.Item1).ToList();
            return painted.Count == 0
                ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
                : new(WptRunner.Cat.Fail, $"{assertion}: a line {string.Join(", ", painted)} the text is painted", 1, 1,
                    [new(assertion, 1, $"painted: {string.Join(", ", painted)}")], 0);
        }
        var missing = new List<string>();
        if (check.Over == true && !over) missing.Add("over");
        if (check.Under == true && !under) missing.Add("under");
        if (check.Through == true && !through) missing.Add("through");
        if (missing.Count > 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no {string.Join(", ", missing)} line is visible", 1, 1,
                [new(assertion, 1, $"missing {string.Join(", ", missing)}")], 0);
        var forbidden = new List<string>();
        if (check.Over == false && over) forbidden.Add("over");
        if (check.Under == false && under) forbidden.Add("under");
        if (check.Through == false && through) forbidden.Add("through");
        if (forbidden.Count > 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: a forbidden {string.Join(", ", forbidden)} line is painted", 1, 1,
                [new(assertion, 1, $"unexpected {string.Join(", ", forbidden)}")], 0);
        if (check.ColorB is { } textCol)
        {
            long matched = 0, total = 0;
            for (var y = textTop; y < textBottom; y++)
            for (var x = textLeft; x < textRight; x++)
            {
                var px = pixels[y * width + x];
                if (Distance(px, background) <= InkThreshold) continue;
                total++;
                if (ColorBlendMatches(textCol, px, background)) matched++;
            }
            if (total == 0 || matched * 2 < total)
                return Fail2(assertion, $"text ink is not {textCol} ({matched}/{total} pixels)");
        }
        if (check.Variant is "contiguous" or "unbroken")
        {
            var err = CheckContiguousUnderline(pixels, width, bitmap.Height, textLeft, textRight, textBottom, background, check.Color,
                checkThickness: check.Variant == "contiguous");
            if (err is not null) return Fail2(assertion, err);
        }
        if (check.Marker)
        {
            var components = Components(bitmap, top, out _);
            var bullets = components.Where(s => Math.Max(s.Width, s.Height) <= 24 &&
                s.Right <= textLeft + EdgeTolerance && s.Top < textBottom && s.Bottom > textTop).ToList();
            if (bullets.Count == 0)
                return Fail2(assertion, "no marker bullet on the left-hand side of the text");
        }
        if (check.Span is { } span && !SpanHolds(span, check, ink, textTop, textBottom, textLeft, textRight, filler, bitmap, background))
            return new(WptRunner.Cat.Fail, $"{assertion}: the decoration line does not {(
                span == "text" ? "stop at the text" : "cover the spaces around the text")}", 1, 1,
                [new(assertion, 1, $"the line's extent is wrong for span '{span}'")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>Verifies an unbroken, constant-thickness horizontal underline spanning
    /// [textLeft+1, textRight-1) in the band below <paramref name="textBottom"/>.</summary>
    internal static string? CheckContiguousUnderline(SKColor[] pixels, int width, int height,
        int textLeft, int textRight, int textBottom, SKColor background, string? colorName, bool checkThickness = true)
    {
        if (textRight - textLeft < 8) return "text span too narrow";
        bool IsLine(int x, int y)
        {
            if (x < 0 || x >= width || y < 0 || y >= height) return false;
            var px = pixels[y * width + x];
            return colorName is not null ? ColorBlendMatches(colorName, px, background) : Distance(px, background) > InkThreshold;
        }
        // Find the contiguous vertical band of rows (within [textBottom-1, textBottom+8])
        // carrying the underline.
        var span = textRight - textLeft;
        var lineRows = new List<int>();
        for (var y = Math.Max(0, textBottom - 1); y < Math.Min(height, textBottom + 10); y++)
        {
            var count = 0;
            for (var x = textLeft; x < textRight; x++)
                if (IsLine(x, y)) count++;
            if (count * 10 >= span * 8) lineRows.Add(y);
        }
        if (lineRows.Count == 0) return "no continuous underline row below the text";
        var midY = (lineRows.Min() + lineRows.Max()) / 2;
        // Every interior column must be inked, and when checkThickness is set its contiguous
        // vertical thickness around midY must agree within 1px across the span.
        int minThick = int.MaxValue, maxThick = 0;
        for (var x = textLeft + 1; x < textRight - 1; x++)
        {
            if (!IsLine(x, midY)) return $"underline is broken at x={x}";
            if (!checkThickness) continue;
            var topY = midY;
            while (topY > textBottom - 1 && IsLine(x, topY - 1)) topY--;
            var botY = midY;
            while (botY + 1 < Math.Min(height, textBottom + 12) && IsLine(x, botY + 1)) botY++;
            var thick = botY - topY + 1;
            minThick = Math.Min(minThick, thick);
            maxThick = Math.Max(maxThick, thick);
        }
        if (checkThickness && maxThick - minThick > 1)
            return $"underline thickness varies ({minThick}..{maxThick}px)";
        return null;
    }

    private static WptRunner.RunResult TextDecorationNoPageUnderlines(SKBitmap bitmap, LayoutNode root, int top, string assertion)
    {
        var imgs = new List<LayoutNode>();
        void Walk(LayoutNode n)
        {
            if (n.TagName == "IMG" && n.Box.BorderBox.Top >= top && n.Box.BorderBox.Width > 0) imgs.Add(n);
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        if (imgs.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no image below the instructions", 0, 0);
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        foreach (var img in imgs)
        {
            var b = SKRectI.Round(img.Box.BorderBox);
            var span = b.Width;
            if (span < 4) continue;
            for (var y = Math.Max(top, b.Bottom); y < Math.Min(bitmap.Height, b.Bottom + 8); y++)
            {
                var inked = 0;
                for (var x = Math.Max(0, b.Left); x < Math.Min(width, b.Right); x++)
                    if (Distance(pixels[y * width + x], SKColors.White) > InkThreshold) inked++;
                if (inked * 5 >= span * 3)
                    return Fail2(assertion, $"an underline row is painted below the image at y={y}");
            }
        }
        return Passed(assertion);
    }

    private static WptRunner.RunResult TextDecorationBetweenSquares(VisualCheck check, SKBitmap bitmap, int top, string assertion)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var squares = TopLevel(components)
            .Where(s => Matches(check.ColorB!, s.Color) && s.Width >= 8 && s.Height >= 8)
            .OrderBy(s => s.Left).ToList();
        if (squares.Count != 2)
            return Fail2(assertion, $"expected 2 {check.ColorB} squares, found {squares.Count}");
        int gapLeft = squares[0].Right + 1, gapRight = squares[1].Left - 1;
        if (gapRight - gapLeft < 4)
            return Fail2(assertion, "no horizontal gap between the two squares");
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var baselineY = Math.Max(squares[0].Bottom, squares[1].Bottom);
        for (var y = Math.Max(top, baselineY - 6); y < Math.Min(bitmap.Height, baselineY + 8); y++)
        {
            var matched = 0;
            for (var x = gapLeft; x < gapRight; x++)
                if (ColorBlendMatches(check.Color!, pixels[y * width + x], SKColors.White)) matched++;
            if (matched * 5 >= (gapRight - gapLeft) * 3)
                return Passed(assertion);
        }
        return Fail2(assertion, $"no {check.Color} underline in the gap [{gapLeft}..{gapRight}] between the two {check.ColorB} squares");
    }

    private static WptRunner.RunResult TextDecorationTextNotImage(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string assertion)
    {
        var imgResult = TextDecorationNoPageUnderlines(bitmap, root, top, assertion);
        if (!imgResult.Passed) return imgResult;
        var textCheck = check with { Variant = null, Under = true };
        return TextDecoration(textCheck, bitmap, root, top, "");
    }

    private static WptRunner.RunResult TextDecorationParentChild(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string assertion)
    {
        var parent = FindFiller(root, top);
        var child = FindFillerDeep(root, top);
        if (parent is null || child is null || ReferenceEquals(parent, child))
            return new(WptRunner.Cat.Unsupported, "Visual check: could not locate parent and child filler-text elements", 0, 0);
        var childResult = TextDecoration(new VisualCheck("text-decoration", Under: true, Color: check.ColorB), bitmap, child, top, "");
        if (!childResult.Passed) return Fail2(assertion, $"child {check.ColorB} text has no underline");
        var parentInk = ElementInk(bitmap, parent, 6, out var box);
        var childLeft = (int)MathF.Floor(child.Box.BorderBox.Left);
        var leftGlyphs = parentInk.Where(c => c.Height > 5 && c.Right <= childLeft + 2).ToList();
        if (leftGlyphs.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no parent text glyphs to the left of child", 0, 0);
        int tLeft = leftGlyphs.Min(c => c.Left), tRight = leftGlyphs.Max(c => c.Right), tBottom = leftGlyphs.Max(c => c.Bottom);
        var bg = CropBackground(bitmap, box);
        var pixels = bitmap.Pixels;
        // Same serif retune as the plain bands: start AT tBottom, not one row inside the
        // glyph bottoms where TNR's baseline serifs ink ≥3/5 of a narrow parent span.
        for (var y = tBottom; y < Math.Min(bitmap.Height, tBottom + 6); y++)
        {
            var inked = 0;
            for (var x = tLeft; x < tRight; x++)
                if (Distance(pixels[y * bitmap.Width + x], bg) > InkThreshold) inked++;
            if (inked * 5 >= (tRight - tLeft) * 3)
                return Fail2(assertion, $"the {check.ColorA} parent text has an underline at y={y}");
        }
        return Passed(assertion);
    }

    private static WptRunner.RunResult TextDecorationSkipBox(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string assertion)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var blueComps = components.Where(c => Matches(check.ColorB!, c.Color)).ToList();
        if (blueComps.Count == 0)
            return Fail2(assertion, $"no {check.ColorB} box below the instructions");
        int bLeft = blueComps.Min(c => c.Left), bRight = blueComps.Max(c => c.Right);
        int bTop = blueComps.Min(c => c.Top), bBottom = blueComps.Max(c => c.Bottom);
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        // No line-color pixels anywhere in the blue box's horizontal column (under, inside, above, on).
        for (var y = top; y < bitmap.Height; y++)
        for (var x = bLeft; x < bRight; x++)
            if (ColorBlendMatches(check.Color!, pixels[y * width + x], SKColors.White))
                return Fail2(assertion, $"{check.Color} pixel found in the {check.ColorB} box column at ({x},{y})");
        // Orange line must appear both to the left of the box and to the right of the box, at the same Y.
        var leftYs = new HashSet<int>();
        var rightYs = new HashSet<int>();
        for (var y = top; y < bitmap.Height; y++)
        {
            int lc = 0, rc = 0;
            for (var x = 0; x < bLeft; x++)
                if (ColorBlendMatches(check.Color!, pixels[y * width + x], SKColors.White)) lc++;
            for (var x = bRight; x < width; x++)
                if (ColorBlendMatches(check.Color!, pixels[y * width + x], SKColors.White)) rc++;
            if (lc >= 15) leftYs.Add(y);
            if (rc >= 15) rightYs.Add(y);
        }
        if (!leftYs.Any(y => rightYs.Contains(y) || rightYs.Contains(y - 1) || rightYs.Contains(y + 1)))
            return Fail2(assertion, $"no single {check.Color} line on both sides of the {check.ColorB} box");
        return Passed(assertion);
    }

    /// <summary>The decoration line's extent, read from the rows that carry it: "text" —
    /// the line's own rows hold no ink beyond the glyph span (it may not run over a border);
    /// "beyond" — the line also covers the surrounding space.</summary>
    private static bool SpanHolds(string span, VisualCheck check, List<Component> ink,
        int textTop, int textBottom, int textLeft, int textRight, LayoutNode filler, SKBitmap bitmap, SKColor background)
    {
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        int LineEdge(int from, int to, bool fromRight)
        {
            int? edge = null;
            for (var y = from; y < to; y++)
            {
                if (y < 0 || y >= bitmap.Height) continue;
                var x = fromRight ? textRight - 1 : textLeft;
                while (x != (fromRight ? textLeft - 1 : textRight))
                {
                    if (x >= 0 && x < width && Distance(pixels[y * width + x], background) > InkThreshold)
                    {
                        edge = fromRight ? Math.Min(edge ?? x, x) : Math.Max(edge ?? x, x);
                        break;
                    }
                    x += fromRight ? -1 : 1;
                }
            }
            return edge ?? (fromRight ? textRight : textLeft);
        }
        // The line's rows: over — above the glyphs; under — below them; through — the middle.
        var (rowFrom, rowTo) = check.Over == true && check.Under is not true
            ? (textTop - 6, textTop + 2)
            : check.Under == true ? (textBottom - 1, textBottom + 6)
            : ((textTop + textBottom) / 2, (textTop + textBottom) / 2 + 1);
        var lineLeft = LineEdge(rowFrom, rowTo, fromRight: false);
        var lineRight = LineEdge(rowFrom, rowTo, fromRight: true);
        if (span == "text")
            return lineLeft >= textLeft - 3 && lineRight <= textRight + 3;
        return lineLeft <= textLeft - 2 || lineRight >= textRight + 2;
    }

    private static WptRunner.RunResult AlignRight(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        if (check.Variant == "bidi-list")
        {
            var items = new List<LayoutNode>();
            void FindLis(LayoutNode n)
            {
                if (n.TagName == "LI" && n.Box.BorderBox.Top >= top && n.Box.BorderBox.Width > 0) items.Add(n);
                foreach (var c in n.Children) FindLis(c);
            }
            FindLis(root);
            if (items.Count < 2)
                return new(WptRunner.Cat.Unsupported, $"Visual check: fewer than 2 list items below instructions ({items.Count})", 0, 0);
            var comps = Components(bitmap, top, out _);
            foreach (var li in items)
            {
                var cBox = SKRectI.Round(li.Box.ContentBox);
                cBox.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
                // Bullet must sit to the right of the list item's content box.
                var hasBullet = comps.Any(s => Math.Max(s.Width, s.Height) <= 24 &&
                    s.Left >= cBox.Right - 4 && s.Top < cBox.Bottom && s.Bottom > cBox.Top);
                if (!hasBullet)
                    return Fail2(assertion, $"no bullet to the right of list item at y={cBox.Top}");
                if (check.Side == "justify")
                {
                    var liBands = InkBandsOf(Components(bitmap, cBox, out _));
                    // Serif retune: merge bands that touch or overlap vertically before the
                    // justify read. Measured on bidi-list-004: InkBandsOf's merge test
                    // (c.Top < band.Bottom - EdgeTolerance) splits the last visual line into
                    // three thin strips under Times New Roman (y=145..147, 147..149, 148..157 —
                    // TNR's antialiased glyph bottoms land on adjacent device rows) where Arial
                    // reads one band (y=144..156). The justify check skips only the LAST band,
                    // so the split strips were judged as non-last lines and failed. Lines
                    // separated by any positive gap still read as separate bands (measured:
                    // inter-line gaps are 6-8px in both fonts).
                    var mergedBands = new List<(int Top, int Bottom, List<Component> Members)>();
                    foreach (var b in liBands)
                    {
                        if (mergedBands.Count > 0 && b.Top <= mergedBands[^1].Bottom)
                            mergedBands[^1] = (mergedBands[^1].Top, Math.Max(mergedBands[^1].Bottom, b.Bottom),
                                mergedBands[^1].Members.Concat(b.Members).ToList());
                        else
                            mergedBands.Add(b);
                    }
                    liBands = mergedBands;
                    if (liBands.Count >= 2)
                    {
                        for (var k = 0; k < liBands.Count - 1; k++)
                        {
                            var rowCrop = new SKRectI(cBox.Left, liBands[k].Top, cBox.Right, liBands[k].Bottom);
                            var (rl, rr) = RawInkHorizontalExtent(bitmap, rowCrop);
                            if (rl < 0 || Math.Abs(rl - cBox.Left) > 5 || Math.Abs(rr - cBox.Right) > 5)
                                return Fail2(assertion, $"list item line {k + 1} ({rl}..{rr}) not justified to ({cBox.Left}..{cBox.Right})");
                        }
                    }
                }
                else
                {
                    var (rl, rr) = RawInkHorizontalExtent(bitmap, cBox);
                    if (rl < 0) return Fail2(assertion, "list item painted no ink");
                    var lg = rl - cBox.Left;
                    var rg = cBox.Right - rr;
                    if (check.Side == "left" && lg > 6)
                        return Fail2(assertion, $"list item not left-aligned (left gap {lg}px)");
                    if (check.Side == "right" && rg > 6)
                        return Fail2(assertion, $"list item not right-aligned (right gap {rg}px)");
                    if (check.Side == "center" && Math.Abs(lg - rg) > 14)
                        return Fail2(assertion, $"list item not centered (gaps {lg}px and {rg}px)");
                }
            }
            return Passed($"{assertion} ({items.Count} items)");
        }
        if (check.Variant == "box-right")
        {
            LayoutNode? boxed = null;
            void FindBox(LayoutNode n)
            {
                if (boxed is not null) return;
                if (!n.TagName.StartsWith('#') && n.Box.BorderBox.Top >= top && n.Box.Border is { Left: > 0, Right: > 0 } &&
                    Normalize(Text(n)).Length > 0) { boxed = n; return; }
                foreach (var c in n.Children) FindBox(c);
            }
            FindBox(root);
            if (boxed is null || boxed.Parent is null)
                return new(WptRunner.Cat.Unsupported, "Visual check: no bordered text box below the instructions", 0, 0);
            var bContent = boxed.Box.ContentBox;
            var pContent = boxed.Parent.Box.ContentBox;
            if (Math.Abs(boxed.Box.BorderBox.Right - pContent.Right) > 3)
                return Fail2(assertion, $"box right edge {boxed.Box.BorderBox.Right:F0} is not right-aligned on page ({pContent.Right:F0})");
            var crop = SKRectI.Round(bContent);
            crop.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            var (rawLeft, _) = RawInkHorizontalExtent(bitmap, crop);
            if (rawLeft < 0) return Fail2(assertion, "no text ink inside the box");
            return Math.Abs(rawLeft - bContent.Left) <= 4
                ? Passed(assertion)
                : Fail2(assertion, $"text starts at {rawLeft}, box content left is {bContent.Left:F0}");
        }
        var filler = FindFiller(root, top);
        if (filler is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no filler-text element below the instructions", 0, 0);
        // The line box holding the text lives in its nearest block container (§9.4.2): the
        // filler itself when it is block-level, else the closest such ancestor — an inline
        // 'text-align' declaration does not apply (text-align-applies-to-001's inline #test
        // aligns by its 500px #parent, not by the body). The glyph ink is read inside that
        // container's content box (the container's own border paints in the element's ink).
        LayoutNode? container = filler;
        var crossesTable = false;
        while (container is not null && (container.TagName.StartsWith('#') || container.GetDisplay() is not (
                   DisplayType.Block or DisplayType.ListItem or DisplayType.InlineBlock)))
        {
            if (container.GetDisplay() is DisplayType.Table or DisplayType.InlineTable or DisplayType.TableRowGroup
                or DisplayType.TableRow or DisplayType.TableCell) crossesTable = true;
            container = container.Parent;
        }
        List<Component> ink;
        // A table page states "aligned to the right/left side of the box": the box is the one
        // that paints a border. Walk from the deepest element carrying the text (the cell or
        // caption whose line box holds it — both are block containers, §9.2.1) up to the
        // filler subject; the first bordered box names the side, and the glyph ink is read
        // inside its content box (its border is not text). The table box's content edge is
        // where its cells end: a bordered 'width: 100%' table is a content-box width (§10.2,
        // §17.4), so its border may legitimately pass the body's content edge
        // (text-align-applies-to-006..015).
        if (crossesTable && FindFillerDeep(root, top) is { } deep && BorderedBox(deep, filler) is { } bordered)
        {
            container = bordered;
            var box = bordered.Box.ContentBox;
            ink = ElementInk(bitmap, deep, 1, out _).Where(c => c.Left >= box.Left - 1 && c.Right <= box.Right + 1 &&
                                                            c.Top >= box.Top - 1 && c.Bottom <= box.Bottom + 1).ToList();
        }
        else if (crossesTable || container is null)
        {
            container = filler.Parent;
            while (container is { } parent && parent.Box.BorderBox.Width < filler.Box.BorderBox.Width * 1.5 && parent.Parent is not null)
                container = parent.Parent;
            if (container is null)
                return new(WptRunner.Cat.Unsupported, "Visual check: no container box around the filler text", 0, 0);
            ink = ElementInk(bitmap, filler, 1, out _);
        }
        else
        {
            var box = container.Box.ContentBox;
            var allInk = ElementInk(bitmap, filler, 1, out _);
            var inside = allInk.Where(c => c.Left >= box.Left - 1 && c.Right <= box.Right + 1 &&
                                           c.Top >= box.Top - 1 && c.Bottom <= box.Bottom + 1).ToList();
            ink = inside.Count > 0 ? inside : allInk;
        }
        var content = container.Box.ContentBox;
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the filler text painted no ink", 1, 1,
                [new(assertion, 1, "no ink")], 0);
        if (check.Side == "left")
        {
            var inkLeft = ink.Min(c => c.Left);
            var contentLeft = content.Left;
            return Math.Abs(inkLeft - contentLeft) <= 2
                ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
                : new(WptRunner.Cat.Fail, $"{assertion}: ink starts at {inkLeft}, container content edge is {contentLeft}", 1, 1,
                    [new(assertion, 1, $"ink left {inkLeft}, content left {contentLeft}")], 0);
        }
        var inkRight = ink.Max(c => c.Right);
        var contentRight = content.Right;
        if (Math.Abs(inkRight - contentRight) > 2)
            return new(WptRunner.Cat.Fail, $"{assertion}: ink ends at {inkRight}, container content edge is {contentRight}", 1, 1,
                [new(assertion, 1, $"ink right {inkRight}, content right {contentRight}")], 0);
        if (check.Marker)
        {
            var bBox = container.Box.BorderBox;
            var comps = Components(bitmap, top, out _);
            var hasBullet = comps.Any(s => Math.Max(s.Width, s.Height) <= 24 &&
                s.Right <= bBox.Left + EdgeTolerance && s.Top < bBox.Bottom && s.Bottom > bBox.Top);
            if (!hasBullet) return Fail2(assertion, "no marker bullet on the left-hand side of the box");
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The first box from <paramref name="deep"/> up to <paramref name="subject"/>
    /// (inclusive) that paints a border on both sides, or null — also null when
    /// <paramref name="deep"/> does not sit inside the subject.</summary>
    private static LayoutNode? BorderedBox(LayoutNode deep, LayoutNode subject)
    {
        LayoutNode? found = null;
        for (var node = deep; node is not null; node = node.Parent)
        {
            if (found is null && !node.TagName.StartsWith('#') && node.Box.Border is { Left: > 0, Right: > 0 }) found = node;
            if (ReferenceEquals(node, subject)) return found;
        }
        return null;
    }

    /// <summary>Whether a table box (table, row group, row or cell) lies on the path
    /// from <paramref name="deep"/> up to <paramref name="subject"/>, inclusive.</summary>
    private static bool CrossesTable(LayoutNode deep, LayoutNode subject)
    {
        for (var node = deep; node is not null; node = node.Parent)
        {
            if (!node.TagName.StartsWith('#') && node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable
                    or DisplayType.TableRowGroup or DisplayType.TableRow or DisplayType.TableCell)
                return true;
            if (ReferenceEquals(node, subject)) return false;
        }
        return false;
    }

    /// <summary>The letter "x" is rendered below the instructions; the "box-above" variant
    /// also requires exactly one box sitting entirely above it, not touching it.</summary>
    private static WptRunner.RunResult LetterX(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        if (check.Variant == "box-above")
            return LetterXBoxAbove(check, bitmap, root, top);
        var x = FindNodeByText(root, top, "x", exact: true);
        if (x is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no letter-x element below the instructions", 0, 0);
        var xTop = (int)MathF.Floor(x.Box.BorderBox.Top);
        // The ink presence read is GEOMETRIC, not component-based: a 16px glyph's antialiased
        // pixels separate past the join threshold and shatter into 1x1 fragments the component
        // size filter discards — the component read saw "no ink" over a plainly rendered letter
        // (font-033's `font: caption` X). Scan the box's own crop for ink pixels instead.
        var border = x.Box.BorderBox;
        var lx = SKRectI.Round(new SKRect(border.Left - 1, border.Top - 1, border.Right + 1, border.Bottom + 1));
        lx.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        var lpixels = bitmap.Pixels;
        long inkPixels = 0;
        for (var yy = lx.Top; yy < lx.Bottom; yy++)
        for (var xx = lx.Left; xx < lx.Right; xx++)
            if (ChannelDistance(lpixels[yy * bitmap.Width + xx], SKColors.White) > InkThreshold) inkPixels++;
        var ink = inkPixels >= 12
            ? new List<Component> { new(lx.Left, lx.Top, lx.Right, lx.Bottom, true, SKColors.Black) }
            : [];
        var xBox = lx;
        var assertion = Describe(check);
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the letter x painted no ink", 1, 1,
                [new(assertion, 1, "no ink in the x's box")], 0);
        if (check.Variant != "box-above")
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        var components = Components(bitmap, top, out var clipped);
        if (clipped)
            return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var above = TopLevel(components).Where(s => s.Bottom <= xTop + 1 &&
            !s.Intersects(new Component(xBox.Left, xBox.Top, xBox.Right, xBox.Bottom, true, default))).ToList();
        return above.Count == 1 && (long)above[0].Width * above[0].Height >= 400
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: {above.Count} boxes sit above the letter x", 1, 1,
                [new(assertion, 1, $"{above.Count} boxes above the x")], 0);
    }

    /// <summary>"There is a box above the letter 'X' below": the font-family-rule family puts
    /// the same "X" in two elements — the first in the test font (Ahem paints a filled box),
    /// the second in a font the page must fall back from. The letter is the LAST element whose
    /// text is exactly "x", and it must paint a glyph (the ink's own bounding box is not a
    /// solid rectangle); exactly one shape overlaps its column above it, and that shape is a
    /// filled rectangle (one Ahem glyph, 16px at the initial size). A page that paints both
    /// elements as boxes fails: there is no letter.</summary>
    private static WptRunner.RunResult LetterXBoxAbove(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var letters = new List<LayoutNode>();
        void Walk(LayoutNode node)
        {
            if (!node.TagName.StartsWith('#') && node.Box.BorderBox.Top >= top && Normalize(Text(node)) == "x")
            {
                // The deepest element carrying the text: a wrapper whose only text is the
                // letter is the same letter.
                letters.RemoveAll(l => IsAncestor(node, l) || IsAncestor(l, node));
                letters.Add(node);
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        if (letters.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: no letter-x element below the instructions", 0, 0);
        var letter = letters[^1];
        // The ink presence read is GEOMETRIC, like LetterX: a 16px fallback glyph's
        // antialiased pixels separate past the join threshold and shatter into 1x1 fragments
        // the component read discards (font-family-rule-013's sans-serif X).
        var border = letter.Box.BorderBox;
        // Do not inflate the top edge: the box above ends where the letter's line box starts,
        // and one inflated row would both contaminate the glyph's fill ratio and make the
        // shape above count as intersecting the letter.
        var lx = SKRectI.Round(new SKRect(border.Left - 1, border.Top, border.Right + 1, border.Bottom + 1));
        lx.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        var background = CropBackground(bitmap, lx);
        var pixels = bitmap.Pixels;
        int left = int.MaxValue, right = -1, minY = int.MaxValue, maxY = -1;
        long inkPixels = 0;
        for (var y = lx.Top; y < lx.Bottom; y++)
        for (var x = lx.Left; x < lx.Right; x++)
        {
            if (ChannelDistance(pixels[y * bitmap.Width + x], background) <= InkThreshold) continue;
            inkPixels++;
            left = Math.Min(left, x); right = Math.Max(right, x);
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
        }
        if (inkPixels < 12)
            return new(WptRunner.Cat.Fail, $"{assertion}: the letter x painted no ink", 1, 1,
                [new(assertion, 1, "no ink in the x's box")], 0);
        var glyph = new Component(left, minY, right + 1, maxY + 1, true, SKColors.Black);
        if (Math.Min(glyph.Width, glyph.Height) >= 8 && FillRatio(bitmap, glyph) >= 0.9)
            return new(WptRunner.Cat.Fail, $"{assertion}: the letter x renders as a filled box, not a letter", 1, 1,
                [new(assertion, 1, "the x is a box")], 0);
        var components = Components(bitmap, top, out var clipped);
        if (clipped)
            return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var guard = new Component(glyph.Left, glyph.Top, glyph.Right, glyph.Bottom, true, default);
        var above = TopLevel(components).Where(c => c.Bottom <= glyph.Top + 1 &&
            c.Left < glyph.Right && c.Right > glyph.Left && !c.Intersects(guard)).ToList();
        if (above.Count != 1)
            return new(WptRunner.Cat.Fail, $"{assertion}: {above.Count} shapes sit above the letter x", 1, 1,
                [new(assertion, 1, $"{above.Count} shapes above the x")], 0);
        var box = above[0];
        if (!box.Rectangular || Math.Min(box.Width, box.Height) < 12 || FillRatio(bitmap, box) < 0.9)
            return new(WptRunner.Cat.Fail, $"{assertion}: the shape above the x ({box.Width}x{box.Height}) is not a filled box", 1, 1,
                [new(assertion, 1, "the shape above is not a box")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    private static bool IsAncestor(LayoutNode ancestor, LayoutNode node)
    {
        for (var p = node.Parent; p is not null; p = p.Parent)
            if (ReferenceEquals(p, ancestor)) return true;
        return false;
    }

    /// <summary>The share of a component's bounding box that is ink against the crop's
    /// background: a filled box (an Ahem glyph) is near 1, a letter's strokes far below.</summary>
    internal static double FillRatio(SKBitmap bitmap, Component c)
    {
        // The background is read on a 2px ring just outside the box, never inside it.
        var counts = new Dictionary<uint, long>();
        for (var y = c.Top - 2; y < c.Bottom + 2; y++)
        for (var x = c.Left - 2; x < c.Right + 2; x++)
        {
            if (x < 0 || y < 0 || x >= bitmap.Width || y >= bitmap.Height) continue;
            if (x >= c.Left && x < c.Right && y >= c.Top && y < c.Bottom) continue;
            var p = (uint)bitmap.GetPixel(x, y);
            counts[p] = counts.GetValueOrDefault(p) + 1;
        }
        var background = counts.Count == 0 ? SKColors.White : new SKColor(counts.MaxBy(kv => kv.Value).Key);
        long ink = 0, total = 0;
        for (var y = c.Top; y < c.Bottom; y++)
        for (var x = c.Left; x < c.Right; x++)
        {
            total++;
            if (Distance(bitmap.GetPixel(x, y), background) > InkThreshold) ink++;
        }
        return total == 0 ? 0 : (double)ink / total;
    }

    /// <summary>The stated text renders (its element paints ink); an optional stated bullet
    /// must sit to its right. Generated content carries text in the layout tree, so this
    /// checks quotes and counters too; absence of the text is a fail.</summary>
    internal static WptRunner.RunResult TextInk(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path,
        IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint = null)
    {
        var assertion = Describe(check);
        // "The word PASS appears below (followed by a bullet on the right)": the bullet is read
        // against the word's own painted ink, found in the paint log's VISUAL text. The tree
        // carries logical text (bidi-override-004's 'SSAP' paints as PASS) and the first
        // element holding the word can be the list itself, whose box encloses its marker
        // (bidi-override-003). A word painted in the wrong order is not found here and falls
        // back to the tree read below.
        if (check.Bullet == "right" && PaintedWordBox(paint, top, check.Needle!) is { } word)
        {
            var pieces = Components(bitmap, top, out _);
            var glyphs = pieces.Where(c => c.Left < word.Right - 2 && c.Right > word.Left + 1 &&
                c.Top < word.Bottom && c.Bottom > word.Top).ToList();
            if (glyphs.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: the words painted no ink", 1, 1, [new(assertion, 1, "no ink")], 0);
            var inkRight = glyphs.Max(c => c.Right);
            var (inkTop, inkBottom) = (glyphs.Min(c => c.Top), glyphs.Max(c => c.Bottom));
            var bullet = pieces.Any(s => Math.Max(s.Width, s.Height) <= 24 && s.Left >= inkRight &&
                s.Top < inkBottom && s.Bottom > inkTop);
            return bullet
                ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
                : new(WptRunner.Cat.Fail, $"{assertion}: no bullet to the right of the text", 1, 1,
                    [new(assertion, 1, "no bullet")], 0);
        }
        var node = FindNodeByText(root, top, check.Needle!);
        List<LayoutNode>? run = null;
        if (node is null)
        {
            // Generated content splits a word across :before/:after pseudo elements — the
            // quotes family paints "PASS" as open/close-quote pairs producing "PA" | "SS"
            // on two nodes, and the alphabet families split their string the same way — so
            // no single element renders the needle. A run of consecutive text elements on
            // one line whose concatenated text contains it is the same rendering.
            run = FindTextRunByText(root, top, check.Needle!);
            if (run is null)
                return new(WptRunner.Cat.Fail, $"{assertion}: no element renders '{check.Needle}'", 1, 1,
                    [new(assertion, 1, "text not in the layout tree")], 0);
        }
        var ink = run is null
            ? ElementInk(bitmap, node!, 1, out var box)
            : ElementInk(bitmap, run, 1, out box);
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the words painted no ink", 1, 1, [new(assertion, 1, "no ink")], 0);
        if (check.Bullet == "right")
        {
            var components = Components(bitmap, top, out _);
            var bullets = components.Where(s => Math.Max(s.Width, s.Height) <= 24 &&
                s.Left >= box.Right - EdgeTolerance && s.Top < box.Bottom && s.Bottom > box.Top).ToList();
            if (bullets.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: no bullet to the right of the text", 1, 1,
                    [new(assertion, 1, "no bullet")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The painted box of a word below the instructions, from the paint log's visual
    /// text: the first entry whose text holds the needle (case-folded), its extent measured
    /// with the entry's own face and size from the entry's anchor and alignment.</summary>
    internal static SKRectI? PaintedWordBox(IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top, string needle)
    {
        if (paint is null || needle.Length == 0) return null;
        foreach (var e in paint)
        {
            if (e.BaselineY <= top) continue;
            var at = e.Text.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            using var typeface = SKTypeface.FromFamilyName(e.Typeface,
                e.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
                e.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
            using var font = new SKFont(typeface, e.Size);
            var total = font.MeasureText(e.Text);
            var start = e.Align switch { "Right" => e.X - total, "Center" => e.X - total / 2, _ => e.X };
            var left = start + font.MeasureText(e.Text[..at]);
            var right = left + font.MeasureText(e.Text.Substring(at, needle.Length));
            return SKRectI.Round(new SKRect(left, e.BaselineY - e.Size, right, e.BaselineY + e.Size * 0.25f));
        }
        return null;
    }

    /// <summary>A run of consecutive text elements whose concatenated text contains the
    /// needle (case-folded — the generator lowercases quoted needles while the tree carries
    /// authored case). Consecutive members must overlap vertically so cross-line
    /// concatenation cannot fabricate a match; document order is the paint order for the
    /// pseudo-element splits this read exists for. Null when no run renders the needle.</summary>
    private static List<LayoutNode>? FindTextRunByText(LayoutNode root, int top, string needle)
    {
        var texts = new List<LayoutNode>();
        void Walk(LayoutNode node)
        {
            // Generated content lives on pseudo-element nodes named "#pseudo-before"/"#pseudo-after"
            // — the '#' prefix otherwise marks text/fragment nodes, so admit the pseudo names.
            var pseudo = node.TagName.StartsWith("#pseudo", StringComparison.Ordinal);
            if ((!node.TagName.StartsWith('#') || pseudo) && node.Box.BorderBox.Top >= top &&
                Normalize(Text(node)).Length > 0)
                texts.Add(node);
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        for (var width = 2; width <= texts.Count; width++)
        {
            for (var start = 0; start + width <= texts.Count; start++)
            {
                var window = texts.GetRange(start, width);
                var joined = string.Concat(window.Select(n => Normalize(Text(n))));
                if (!joined.Contains(needle, StringComparison.OrdinalIgnoreCase)) continue;
                var sameLine = true;
                for (var k = 1; k < window.Count; k++)
                {
                    var a = window[k - 1].Box.BorderBox;
                    var b = window[k].Box.BorderBox;
                    if (b.Top >= a.Bottom || a.Top >= b.Bottom) { sameLine = false; break; }
                }
                if (sameLine) return window;
            }
        }
        return null;
    }

    /// <summary>The stated words render as glyphs (not one solid Ahem block) and a box of the
    /// stated color sits below them.</summary>
    private static WptRunner.RunResult WordsAndBox(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var node = FindNodeByText(root, top, check.Needle!);
        if (node is null)
            return new(WptRunner.Cat.Fail, $"{assertion}: no element renders '{check.Needle}'", 1, 1,
                [new(assertion, 1, "text not in the layout tree")], 0);
        var ink = ElementInk(bitmap, node, 1, out var box);
        if (ink.Count < 2)
            return new(WptRunner.Cat.Fail, $"{assertion}: the words render as {(ink.Count == 0 ? "no ink" : "one solid block")}, not glyphs", 1, 1,
                [new(assertion, 1, $"{ink.Count} ink component(s) in the words' box")], 0);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        // The suite's "box" is one Ahem glyph at the 16px initial size: a filled rectangle at
        // least 12px on a side (a fallback glyph is neither filled nor rectangular).
        var boxes = TopLevel(components).Where(s => Math.Min(s.Width, s.Height) >= 12 && s.Rectangular &&
            FillRatio(bitmap, s) >= 0.9 &&
            Matches(check.Color!, s.Color) && !s.Contains(new Component(box.Left, box.Top, box.Right, box.Bottom, true, default)) &&
            s.Top >= box.Bottom - 2).ToList();
        return boxes.Count >= 1
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: no {check.Color} box below the words", 1, 1,
                [new(assertion, 1, "no stated box below")], 0);
    }

    /// <summary>The stated element's ink is horizontally centered in its container's content
    /// box (text-align: center).</summary>
    private static WptRunner.RunResult AlignCenter(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string sentence, string path)
    {
        var node = check.Anchor == "instruction" ? InstructionNode(root, sentence)
            : check.Needle is { } needle ? FindNodeByText(root, top, needle)
            : FindFiller(root, top);
        if (node is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no element to center-check below the instructions", 0, 0);
        var ink = ElementInk(bitmap, node, 1, out _);
        // "…horizontally centered within the box" on a table page: the filler subject is the
        // table, whose ink includes the cell's border. As align-right reads it, the box is the
        // first bordered box from the deepest element carrying the text up to the subject (the
        // cell, a block container, §9.2.1 / §17.5), and the glyph ink is read inside its
        // content box (column-horizontal-alignment-003/005).
        LayoutNode? cellBox = null;
        if (check.Anchor != "instruction" && FindFillerDeep(root, top) is { } deep && CrossesTable(deep, node) &&
            BorderedBox(deep, node) is { } bordered)
        {
            cellBox = bordered;
            var inside = bordered.Box.ContentBox;
            ink = ElementInk(bitmap, deep, 1, out _).Where(c => c.Left >= inside.Left - 1 && c.Right <= inside.Right + 1 &&
                                                            c.Top >= inside.Top - 1 && c.Bottom <= inside.Bottom + 1).ToList();
        }
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{Describe(check)}: the text painted no ink", 1, 1,
                [new(Describe(check), 1, "no ink")], 0);
        // The container is the nearest block ancestor wide enough to hold the text line. The
        // walk used to assign parent.Parent, skipping the body: from the paragraph it landed
        // on the document box (0..800) instead of the body/P content box (8..792).
        var inkLeft = ink.Min(c => c.Left);
        var inkRight = ink.Max(c => c.Right);
        var textWidth = inkRight - inkLeft;
        var container = cellBox ?? node.Parent;
        while (cellBox is null && container is { } parent && parent.Box.ContentBox.Width < textWidth && parent.Parent is not null)
            container = parent.Parent;
        if (container is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no container around the text", 0, 0);
        var contentLeft = container.Box.ContentBox.Left;
        var contentRight = container.Box.ContentBox.Right;
        var leftGap = inkLeft - contentLeft;
        var rightGap = contentRight - inkRight;
        var assertion = Describe(check);
        if (check.Side is "left" or "right")
        {
            // Raw pixel scan inside container's content box so thin leading glyphs ('T') that
            // fragment below the component size filter are still measured at their true edge.
            var crop = SKRectI.Round(new SKRect(contentLeft, node.Box.BorderBox.Top, contentRight, node.Box.BorderBox.Bottom));
            crop.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            var (rawLeft, rawRight) = RawInkHorizontalExtent(bitmap, crop);
            if (rawLeft >= 0)
            {
                leftGap = rawLeft - contentLeft;
                rightGap = contentRight - rawRight;
            }
            if (check.Side == "left")
                return leftGap <= 5 ? Passed(assertion) : Fail2(assertion, $"left gap {leftGap:F0}px (not left-aligned)");
            return rightGap <= 5 ? Passed(assertion) : Fail2(assertion, $"right gap {rightGap:F0}px (not right-aligned)");
        }
        // The line box is centered on its advance width; the ink edges carry the first and
        // last glyphs' side bearings, up to ~5px each at 16px. A left/right-aligned line is
        // off by hundreds of px, so the bearing allowance stays far from a wrong render.
        return Math.Abs(leftGap - rightGap) <= 12
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: gaps {leftGap}px and {rightGap}px", 1, 1,
                [new(assertion, 1, "not centered")], 0);
    }

    private static (int Left, int Right) RawInkHorizontalExtent(SKBitmap bitmap, SKRectI crop)
    {
        if (crop.Width <= 0 || crop.Height <= 0) return (-1, -1);
        var bg = CropBackground(bitmap, crop);
        var pixels = bitmap.Pixels;
        var w = bitmap.Width;
        int left = int.MaxValue, right = -1;
        for (var y = crop.Top; y < crop.Bottom; y++)
        for (var x = crop.Left; x < crop.Right; x++)
            if (Distance(pixels[y * w + x], bg) > InkThreshold)
            { left = Math.Min(left, x); right = Math.Max(right, x + 1); }
        return right < 0 ? (-1, -1) : (left, right);
    }

    /// <summary>The stated number of ink bands below the instructions render identically —
    /// band-by-band pixel comparison, so text lines in any font count.</summary>
    private static WptRunner.RunResult LinesSame(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var bands = InkBandsOf(components);
        var want = check.Count ?? 2;
        if (bands.Count != want)
        {
            // The stated pair may sit SIDE BY SIDE ("the following two pictograms should look
            // identical"), which is one ink band but two column groups. Also try tight 1px-gap
            // column splitting when table-cell borders sit 2px apart (first-line-pseudo-011) or
            // multi-row columns sit side by side (font-size-115).
            var columns = ColumnBandsOf(components, gap: 8);
            if (columns.Count != want) columns = ColumnBandsOf(components, gap: 1, ignoreRowOverlap: true);
            if (columns.Count == want)
            {
                for (var k = 1; k < columns.Count; k++)
                {
                    var failure = ColumnDiff(columns[0], columns[k], bitmap, top, want);
                    if (failure is not null)
                        return new(WptRunner.Cat.Fail, $"{assertion}: {failure}", 1, 1, [new(assertion, 1, failure)], 0);
                }
                return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
            }
            return new(WptRunner.Cat.Fail, $"{assertion}: {bands.Count} ink bands below the instructions", 1, 1,
                [new(assertion, 1, $"{bands.Count} bands, not {want}")], 0);
        }
        var left = bands[0].Members.Min(m => m.Left);
        foreach (var band in bands.Skip(1))
        {
            var bandLeft = band.Members.Min(m => m.Left);
            if (Math.Abs(bandLeft - left) > 2 * EdgeTolerance)
                return new(WptRunner.Cat.Fail, $"{assertion}: a line starts at x {bandLeft}, the first at {left}", 1, 1,
                    [new(assertion, 1, "lines do not start at the same x")], 0);
            var diff = BandDiff(bands[0], band, bitmap, want: want);
            if (diff is { } failure)
                return new(WptRunner.Cat.Fail, $"{assertion}: {failure}", 1, 1, [new(assertion, 1, failure)], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>Vertical ink groups: components whose horizontal extents (with a small glyph
    /// gap) overlap, ordered left to right — the two side-by-side items a "look identical"
    /// sentence compares.</summary>
    private static List<(int Left, int Right, int Top, int Bottom, List<Component> Members)> ColumnBandsOf(
        IReadOnlyList<Component> components, int gap = 8, bool ignoreRowOverlap = false)
    {
        var ordered = components.OrderBy(c => c.Left).ThenBy(c => c.Top).ToList();
        var bands = new List<(int Left, int Right, int Top, int Bottom, List<Component> Members)>();
        foreach (var c in ordered)
        {
            var last = bands.Count > 0 ? bands[^1] : default;
            var overlapsRows = ignoreRowOverlap || (bands.Count > 0 && c.Top < last.Bottom - EdgeTolerance && last.Top < c.Bottom - EdgeTolerance);
            if (bands.Count > 0 && overlapsRows && c.Left <= last.Right + gap)
                bands[^1] = (last.Left, Math.Max(last.Right, c.Right), Math.Min(last.Top, c.Top),
                    Math.Max(last.Bottom, c.Bottom), last.Members.Concat([c]).ToList());
            else
                bands.Add((c.Left, c.Right, c.Top, c.Bottom, [c]));
        }
        return bands;
    }

    /// <summary>Pixel-compares two side-by-side groups aligned at their own top-left corners.
    /// The crop's first row belongs to the instruction line's own descenders (it is the
    /// instruction bottom), so the comparison starts one row in.</summary>
    private static string? ColumnDiff((int Left, int Right, int Top, int Bottom, List<Component> Members) a,
        (int Left, int Right, int Top, int Bottom, List<Component> Members) b, SKBitmap bitmap, int top, int want)
    {
        var aw = a.Right - a.Left;
        var bw = b.Right - b.Left;
        var ah = a.Bottom - a.Top;
        var bh = b.Bottom - b.Top;
        if (Math.Abs(aw - bw) > 3 || Math.Abs(ah - bh) > 3)
            return $"the two groups differ in size ({aw}x{ah} vs {bw}x{bh})";
        if (Math.Abs(a.Top - b.Top) > 3)
            return "the two groups do not share their rows";
        var height = Math.Min(ah, bh);
        var width = Math.Min(aw, bw);
        var pixels = bitmap.Pixels;
        var bitmapWidth = bitmap.Width;
        // Row 0 is the crop's boundary row (the instruction line's own bottom); a descender
        // there is not part of either group.
        for (var y = 1; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var ya = a.Top + y;
            var yb = b.Top + y;
            if (ya >= bitmap.Height || yb >= bitmap.Height) break;
            var pa = pixels[ya * bitmapWidth + a.Left + x];
            var pb = pixels[yb * bitmapWidth + b.Left + x];
            if (Distance(pa, pb) > PixelTolerance)
                return $"pixels differ at (+{x},+{y}): {pa} vs {pb}";
        }
        return null;
    }

    /// <summary>Pixel-compares two ink bands aligned at their left edges and tops.</summary>
    private static string? BandDiff((int Top, int Bottom, List<Component> Members) a,
        (int Top, int Bottom, List<Component> Members) b, SKBitmap bitmap, int want)
    {
        var aLeft = a.Members.Min(m => m.Left);
        var bLeft = b.Members.Min(m => m.Left);
        var height = Math.Min(a.Bottom - a.Top, b.Bottom - b.Top);
        var width = Math.Min(a.Members.Max(m => m.Right) - aLeft, b.Members.Max(m => m.Right) - bLeft);
        if (Math.Abs((a.Bottom - a.Top) - (b.Bottom - b.Top)) > 3 || Math.Abs(width - (a.Members.Max(m => m.Right) - aLeft)) > 3)
            return "the lines differ in size";
        var pixels = bitmap.Pixels;
        var bitmapWidth = bitmap.Width;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var pa = pixels[(a.Top + y) * bitmapWidth + aLeft + x];
            var pb = pixels[(b.Top + y) * bitmapWidth + bLeft + x];
            if (Distance(pa, pb) > PixelTolerance)
                return $"pixels differ at (+{x},+{y})";
        }
        return null;
    }

    /// <summary>The first text band's ink is the stated colour and the next band's is not.
    /// When Scope=="all", every band below the instructions must be the stated colour.</summary>
    private static WptRunner.RunResult FirstLineColor(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var bands = InkBands(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        if (bands.Count < 2)
            return new(WptRunner.Cat.Unsupported, $"Visual check: only {bands.Count} bands below the instructions", 0, 0);
        if (check.Scope == "all")
        {
            for (var i = 0; i < bands.Count; i++)
            {
                var col = DominantOf(bands[i].Members, bitmap);
                if (!ColorBlendMatches(check.Color!, col, SKColors.White))
                    return Fail2(assertion, $"line {i + 1} is {col}, expected {check.Color}");
            }
            return Passed($"{assertion} ({bands.Count} lines)");
        }
        var first = DominantOf(bands[0].Members, bitmap);
        var second = DominantOf(bands[1].Members, bitmap);
        if (!Matches(check.Color!, first))
            return new(WptRunner.Cat.Fail, $"{assertion}: the first line is {first}", 1, 1,
                [new(assertion, 1, $"first line {first}")], 0);
        if (Matches(check.Color!, second))
            return new(WptRunner.Cat.Fail, $"{assertion}: the other lines are {second} too", 1, 1,
                [new(assertion, 1, "second line also coloured")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    private static SKColor DominantOf(List<Component> members, SKBitmap bitmap)
    {
        // The largest member is the band's text; its CORE ink is the colour the sentence names.
        // The component's own colour can be an antialiased blend (green Filler Text read as
        // #219021 in first-line-selector-001), which no colour name matches.
        return members.MaxBy(c => (long)c.Width * c.Height) is { } biggest ? CoreColor(bitmap, biggest) : SKColors.White;
    }

    /// <summary>All but the last text band share both edges, and the last aligns with the
    /// block's start edge — text-align: justify. The bands are read inside the justified
    /// block's content box: a 1px border joins every line into one connected component, so a
    /// whole-page read sees a single band (text-align-bidi-008/009/010). The last line's edge
    /// is the start edge of the block's direction (§16.2, §8.6): left in ltr, right in rtl.</summary>
    private static WptRunner.RunResult Justify(SKBitmap bitmap, LayoutNode? root, int top, string path,
        IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint = null)
    {
        var assertion = Describe(new VisualCheck("justify"));
        // The box below the instructions holding its own text — the justified block.
        var subject = root is null ? null : TextElementsBelow(root, top).FirstOrDefault(n =>
            n.GetDisplay() is DisplayType.Block or DisplayType.ListItem or DisplayType.TableCell &&
            Normalize(n.DisplayText).Length > 0);
        List<int> lefts, rights;
        if (subject is not null && LineSlotExtents(bitmap, subject, paint) is { Count: >= 2 } slots)
        {
            lefts = slots.Select(e => e.Left).ToList();
            rights = slots.Select(e => e.Right).ToList();
            // "the text should line up with the box edges on both the left and right sides":
            // the justified lines reach the box's content edges (within a glyph's side
            // bearing), so lines that merely share a width (centred text) do not pass.
            var content = SKRectI.Round(subject.Box.ContentBox);
            if (Math.Abs(lefts[0] - content.Left) > 3 || Math.Abs(rights[0] - content.Right) > 3)
                return new(WptRunner.Cat.Fail, $"{assertion}: the first line ({lefts[0]}..{rights[0]}) does not reach the box edges ({content.Left}..{content.Right})", 1, 1,
                    [new(assertion, 1, "line not at the box edges")], 0);
        }
        else
        {
            List<(int Top, int Bottom, List<Component> Members)> bands;
            bool clipped;
            if (subject is not null)
            {
                var region = SKRectI.Round(subject.Box.ContentBox);
                bands = InkBandsOf(Components(bitmap, region, out clipped));
            }
            else bands = InkBands(bitmap, top, out clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (bands.Count < 2)
                return new(WptRunner.Cat.Unsupported, $"Visual check: only {bands.Count} text bands below the instructions", 0, 0);
            lefts = bands.Select(b => b.Members.Min(m => m.Left)).ToList();
            rights = bands.Select(b => b.Members.Max(m => m.Right)).ToList();
        }
        var lineCount = lefts.Count;
        for (var k = 0; k < lineCount - 1; k++)
        {
            if (Math.Abs(lefts[k] - lefts[0]) > 2 || Math.Abs(rights[k] - rights[0]) > 2)
                return new(WptRunner.Cat.Fail, $"{assertion}: line {k} does not line up on both edges (bands {string.Join("; ", lefts.Zip(rights, (l, r) => $"{l}..{r}"))})", 1, 1,
                    [new(assertion, 1, "line not justified")], 0);
        }
        // The last line of a justified paragraph never extends past the justified lines'
        // edges; it sits on the block's start edge.
        var rtl = subject?.GetDirection() == "rtl";
        var startMismatch = rtl ? Math.Abs(rights[^1] - rights[0]) > 2 : Math.Abs(lefts[^1] - lefts[0]) > 2;
        var overshoot = rtl ? lefts[^1] < lefts[0] - 2 : rights[^1] > rights[0] + 2;
        if (startMismatch || overshoot)
            return new(WptRunner.Cat.Fail, $"{assertion}: the last line does not sit inside the justified edges (left {lefts[^1]}, right {rights[^1]})", 1, 1,
                [new(assertion, 1, $"last line not { (rtl ? "right" : "left") }-aligned inside the block")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The ink extent of each line the painter drew inside the subject's content box.
    /// The lines are the paint log's baselines there (one per line box, §9.4.2). Line k's slot
    /// runs from a quarter pitch below line k-1's baseline to a quarter pitch below its own:
    /// the descent sits under a baseline, the ascent (and the dots above Arabic letters) over
    /// it. Inside each slot every pixel of ink in the content box counts, so a glyph whose
    /// antialiased 1px strokes fall apart into thin pieces ('T' at the start of a line), the
    /// dots above and below Arabic letters, and Hebrew letters of different heights all belong
    /// to their line. Null when fewer than two lines were painted there, or a slot holds no ink.</summary>
    private static List<(int Left, int Right)>? LineSlotExtents(SKBitmap bitmap, LayoutNode subject,
        IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint)
    {
        if (paint is null) return null;
        var box = SKRectI.Round(subject.Box.ContentBox);
        box.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (box.Width <= 0 || box.Height <= 0) return null;
        var baselines = paint.Where(e => e.Text.Trim().Length > 0 &&
                                         e.X >= box.Left - 2 && e.X < box.Right &&
                                         e.BaselineY > box.Top && e.BaselineY <= box.Bottom)
            .Select(e => e.BaselineY).OrderBy(y => y).ToList();
        var lines = new List<float>();
        foreach (var y in baselines)
            if (lines.Count == 0 || y - lines[^1] > 3) lines.Add(y);
        if (lines.Count < 2) return null;
        var counts = new Dictionary<uint, int>();
        var pixels = bitmap.Pixels;
        for (var y = box.Top; y < box.Bottom; y++)
        for (var x = box.Left; x < box.Right; x++)
            counts[(uint)pixels[y * bitmap.Width + x]] = counts.GetValueOrDefault((uint)pixels[y * bitmap.Width + x]) + 1;
        var background = (SKColor)counts.MaxBy(kv => kv.Value).Key;
        var result = new List<(int Left, int Right)>();
        for (var k = 0; k < lines.Count; k++)
        {
            var y0 = k == 0 ? box.Top : (int)MathF.Round(lines[k - 1] + (lines[k] - lines[k - 1]) / 4);
            var y1 = k + 1 < lines.Count ? (int)MathF.Round(lines[k] + (lines[k + 1] - lines[k]) / 4) : box.Bottom;
            y0 = Math.Max(y0, box.Top);
            y1 = Math.Min(y1, box.Bottom);
            int left = int.MaxValue, right = -1;
            for (var y = y0; y < y1; y++)
            for (var x = box.Left; x < box.Right; x++)
                if (Distance(pixels[y * bitmap.Width + x], background) > InkThreshold)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x + 1);
                }
            if (right < 0) return null;
            result.Add((left, right));
        }
        return result;
    }

    /// <summary>The stated (rightmost/leftmost) ink of the line is the stated colour.
    /// Also handles bidi word-position color/length checks.</summary>
    private static WptRunner.RunResult EdgeLetter(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        if (check.Variant is "words-2-4" or "left-longer-than-right" or "optional-rightmost")
        {
            var bands = InkBands(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (bands.Count == 0) return Fail2(assertion, "no ink below the instructions");
            var line = bands[0].Members;
            if (check.Variant == "optional-rightmost")
            {
                var blues = line.Where(c => ColorBlendMatches(check.Color!, c.Color, SKColors.White)).ToList();
                if (blues.Count == 0) return Passed($"{assertion} (no {check.Color} ink)");
                // In bidi-first-letter-006 ("אבב בב בב xxxx xxx"), the 5 words render left-to-right
                // as [בב, בב, בבא, xxxx, xxx]; the א is the rightmost letter of word 3 (index 2).
                var w5 = GroupWordClusters(line, gap: 6);
                if (w5.Count != 5) return Fail2(assertion, $"expected 5 words, found {w5.Count}");
                for (var i = 0; i < 5; i++)
                {
                    var hasBlue = w5[i].Members.Any(m => ColorBlendMatches(check.Color!, m.Color, SKColors.White));
                    if (i != 2 && hasBlue) return Fail2(assertion, $"{check.Color} ink found in word {i + 1}");
                }
                var w2 = w5[2].Members;
                var w2BlueLeft = w2.Where(m => ColorBlendMatches(check.Color!, m.Color, SKColors.White)).Min(m => m.Left);
                var nonBlueRight = w2.Any(m => !ColorBlendMatches(check.Color!, m.Color, SKColors.White) && m.Left > w2BlueLeft + 2);
                return nonBlueRight
                    ? Fail2(assertion, $"{check.Color} ink is not on the rightmost letter of the first Hebrew word")
                    : Passed(assertion);
            }
            if (check.Variant == "left-longer-than-right")
            {
                var words = GroupWordClusters(line, gap: 4);
                if (words.Count < 2) return Fail2(assertion, $"expected at least 2 words, found {words.Count}");
                var lw = words[0].Right - words[0].Left;
                var rw = words[^1].Right - words[^1].Left;
                return lw > rw + 4
                    ? Passed($"{assertion} (left {lw}px > right {rw}px)")
                    : Fail2(assertion, $"left word ({lw}px) is not longer than right word ({rw}px)");
            }
            // words-2-4: group space-separated words (gap > 5px) and check each word's dominant colour.
            // Serif retune: the gap threshold rises 5→6. Measured on bidi-color-001: Arial's
            // intra-word component gaps are ≤5px (word 2's first-to-second component gap is 2px)
            // while Times New Roman's are ≤6px (the same pair gaps 6px — TNR's wider side
            // bearings on the Arabic fallback). Inter-word gaps are ≥7px in both fonts
            // (measured: Arial 17/11/7, TNR 11/11/7), so 6 separates words cleanly in both.
            var w4 = GroupWordClusters(line, gap: 6);
            if (w4.Count != 4)
                return Fail2(assertion, $"expected 4 words, found {w4.Count}");
            bool WordIsCol(int idx)
            {
                var w = w4[idx];
                long stated = 0, total = 0;
                for (var y = bands[0].Top; y < bands[0].Bottom; y++)
                for (var x = w.Left; x < w.Right; x++)
                {
                    var p = bitmap.GetPixel(x, y);
                    if (Distance(p, SKColors.White) <= InkThreshold) continue;
                    total++;
                    if (ColorBlendMatches(check.Color!, p, SKColors.White)) stated++;
                }
                return total > 0 && stated * 2 >= total;
            }
            if (WordIsCol(0) || !WordIsCol(1) || WordIsCol(2) || !WordIsCol(3))
                return Fail2(assertion, $"word colors [{WordIsCol(0)},{WordIsCol(1)},{WordIsCol(2)},{WordIsCol(3)}] do not match [F,T,F,T]");
            return Passed(assertion);
        }
        List<Component> ink;
        if (check.Needle is { } needle)
        {
            var node = FindNodeByText(root, top, needle);
            if (node is null)
                return new(WptRunner.Cat.Fail, $"{assertion}: no element renders '{needle}'", 1, 1,
                    [new(assertion, 1, "needle not found")], 0);
            ink = ElementInk(bitmap, node, 1, out _);
        }
        else
        {
            var bands = InkBands(bitmap, top, out var clipped);
            if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
            if (bands.Count == 0)
                return new(WptRunner.Cat.Fail, $"{assertion}: no ink below the instructions", 1, 1,
                    [new(assertion, 1, "no ink")], 0);
            ink = bands[0].Members;
        }
        if (ink.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the text painted no ink", 1, 1, [new(assertion, 1, "no ink")], 0);
        var edge = check.Side == "leftmost" ? ink.MinBy(c => c.Left) : ink.MaxBy(c => c.Right);
        return Matches(check.Color!, edge.Color)
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: the {check.Side} ink is {edge.Color}", 1, 1,
                [new(assertion, 1, $"edge ink {edge.Color}")], 0);
    }

    internal static List<(int Left, int Right, List<Component> Members)> GroupWordClusters(List<Component> members, int gap)
    {
        var words = new List<(int Left, int Right, List<Component> Members)>();
        foreach (var c in members.OrderBy(m => m.Left))
        {
            if (words.Count > 0 && c.Left <= words[^1].Right + gap)
                words[^1] = (words[^1].Left, Math.Max(words[^1].Right, c.Right), words[^1].Members.Concat([c]).ToList());
            else
                words.Add((c.Left, c.Right, [c]));
        }
        return words;
    }

    /// <summary>Two filler-text lines render identically and the bottom one carries a marker
    /// bullet on its left.</summary>
    private static WptRunner.RunResult TextMarkerMatch(SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(new VisualCheck("text-marker-match"));
        var fillers = FindAllNodesByText(root, top, "filler text");
        if (fillers.Count < 2)
            return new(WptRunner.Cat.Unsupported, $"Visual check: only {fillers.Count} filler-text elements", 0, 0);
        var firstInk = ElementInk(bitmap, fillers[0], 1, out var firstBox);
        var secondInk = ElementInk(bitmap, fillers[^1], 1, out var secondBox);
        if (firstInk.Count == 0 || secondInk.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: a filler text painted no ink", 1, 1,
                [new(assertion, 1, "no ink")], 0);
        if (firstInk.Count != secondInk.Count ||
            firstInk.Zip(secondInk, (a, b) => Math.Abs(a.Left - b.Left) <= 2 && Math.Abs(a.Width - b.Width) <= 2).Any(ok => !ok))
            return new(WptRunner.Cat.Fail, $"{assertion}: the lines do not match styles", 1, 1,
                [new(assertion, 1, $"{firstInk.Count} vs {secondInk.Count} ink components")], 0);
        var components = Components(bitmap, top, out _);
        var bullets = components.Where(s => Math.Max(s.Width, s.Height) <= 24 &&
            s.Right <= secondBox.Left + EdgeTolerance && s.Top < secondBox.Bottom && s.Bottom > secondBox.Top).ToList();
        return bullets.Count >= 1
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: no marker bullet beside the bottom line", 1, 1,
                [new(assertion, 1, "no bullet")], 0);
    }
}
