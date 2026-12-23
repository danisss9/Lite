using Lite.Conformance.Wpt;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

// Lane R1: tables, border conflict, collapsing and separated borders, cell checks.
internal static partial class VisualChecks
{
    /// <summary>"From top-to-bottom, the boxes are labeled one through six": the paint log's
    /// number tokens appear below the instructions in ascending stated order.</summary>
    private static WptRunner.RunResult PaintedSequence(VisualCheck check, IReadOnlyList<Lite.Rendering.PaintLog.Entry>? paint, int top)
    {
        var needles = check.Needles ?? [];
        if (needles.Count == 0)
            return new(WptRunner.Cat.Unsupported, "Visual check: painted-sequence check names no sequence", 0, 0);
        var below = paint?.Where(e => e.BaselineY > top).ToList() ?? new List<Lite.Rendering.PaintLog.Entry>();
        // Tokens in visual order (bands top to bottom, fragments left to right).
        var tokens = new List<string>();
        foreach (var band in below.OrderBy(e => e.BaselineY).GroupBy(e => MathF.Round(e.BaselineY / 4f)))
            foreach (var entry in band.OrderBy(e => e.X))
                tokens.AddRange(NormalizeLine(entry.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var assertion = Describe(check);
        var positions = new List<int>();
        foreach (var needle in needles)
        {
            var found = -1;
            for (var i = (positions.Count > 0 ? positions[^1] + 1 : 0); i < tokens.Count; i++)
                if (string.Equals(tokens[i], needle, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
            if (found < 0)
                return Fail2(assertion, $"the painted sequence does not contain '{needle}' in order (painted: {Truncate(string.Join(' ', tokens))})");
            positions.Add(found);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"The middle column of the three-by-three table below is blue" (and the row
    /// variant): the stated color fills the middle cell(s)' interiors, the others do not.</summary>
    private static WptRunner.RunResult MiddleCellColor(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var table = FindTable(root, top);
        if (table is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no table below the instructions", 0, 0);
        var cells = TableCells(table);
        if (cells.Count < 9)
            return new(WptRunner.Cat.Unsupported, $"Visual check: the table has {cells.Count} cells, not nine", 0, 0);
        var targets = check.Dimension switch
        {
            "row" => new List<LayoutNode> { cells[3], cells[4], cells[5] },
            _ => new List<LayoutNode> { cells[1], cells[4], cells[7] },
        };
        if (!Named.TryGetValue(check.Color ?? "", out var want))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated color is not a named color", 0, 0);
        foreach (var cell in targets)
        {
            var box = cell.Box.BorderBox;
            var crop = SKRectI.Round(new SKRect(box.Left + 3, box.Top + 3, box.Right - 3, box.Bottom - 3));
            if (crop.Width <= 4 || crop.Height <= 4)
                return new(WptRunner.Cat.Unsupported, "Visual check: the middle cell's interior is empty", 0, 0);
            var color = Dominant(bitmap, crop);
            if (ChannelDistance(color, want) > 48)
                return Fail2(assertion, $"the middle cell reads #{color.Red:X2}{color.Green:X2}{color.Blue:X2}, not {check.Color}");
        }
        // The stated color must not flood the other cells either (a whole-table fill would
        // satisfy the middle cells vacuously).
        foreach (var cell in cells.Where(c => !targets.Contains(c)))
        {
            var box = cell.Box.BorderBox;
            var crop = SKRectI.Round(new SKRect(box.Left + 3, box.Top + 3, box.Right - 3, box.Bottom - 3));
            if (crop.Width > 4 && crop.Height > 4)
            {
                var color = Dominant(bitmap, crop);
                if (ChannelDistance(color, want) <= 24)
                    return Fail2(assertion, $"a non-middle cell also reads {check.Color}");
            }
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"From left-to-right, each square is a lighter blue than the previous one":
    /// components of the stated hue family ordered along the axis, each PERCEIVED lightness
    /// greater than its predecessor (at least three of them). "Lighter blue" admits the blue-
    /// cyan band (the suite's navy → blue → aqua is one blue family), so the hue window is
    /// ±60°; HSL lightness would read navy/blue/aqua as 0.25/0.5/0.5, while the perceived
    /// luminance (0.21R + 0.72G + 0.07B) rises monotonically through them.</summary>
    private static string? GradientLighter(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        if (!Named.TryGetValue(check.Color ?? "blue", out var hue)) return "the stated color is not a named color";
        var (wantHue, _) = HueSaturation(hue);
        var family = shapes.Where(s =>
        {
            var (h, sat) = HueSaturation(s.Color);
            return sat > 0.1 && Math.Abs(h - wantHue) <= 60;
        }).OrderBy(s => s.Left).ToList();
        if (family.Count < 3) return $"{family.Count} square(s) in the {check.Color} family (needs 3+)";
        for (var i = 1; i < family.Count; i++)
            if (Luminance(family[i].Color) <= Luminance(family[i - 1].Color))
                return $"square {i + 1} is not lighter than its predecessor";
        return null;
    }

    /// <summary>Perceived luminance (Rec. 601 weights), the "lighter" a person reads.</summary>
    private static double Luminance(SKColor c) => (0.2126 * c.Red + 0.7152 * c.Green + 0.0722 * c.Blue) / 255.0;

    /// <summary>"The blue box below spans the height of the three orange squares": one box
    /// of the stated color covers the vertical band from the first to the last stacked
    /// square of the other stated color.</summary>
    private static string? SpansStack(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        var spans = shapes.Where(s => Matches(check.ColorA!, s.Color)).ToList();
        var squares = shapes.Where(s => Matches(check.ColorB!, s.Color)).OrderBy(s => s.Top).ToList();
        if (spans.Count != 1) return $"{spans.Count} {check.ColorA} box(es) (needs exactly 1)";
        if (squares.Count < 3) return $"{squares.Count} {check.ColorB} square(s) (needs 3)";
        var top = squares.First().Top;
        var bottom = squares.Last().Bottom;
        var span = spans[0];
        if (span.Top > top + EdgeTolerance) return $"the box's top ({span.Top}) starts below the first square's ({top})";
        if (span.Bottom < bottom - EdgeTolerance) return $"the box's bottom ({span.Bottom}) ends above the last square's ({bottom})";
        return null;
    }

    /// <summary>"Two separate boxes below and the 'Filler Text' inside the boxes has the
    /// same alignment": each box's text ink sits at the same relative offsets (left-aligned
    /// text hugs both boxes' left edges; right-aligned the right edges).</summary>
    private static WptRunner.RunResult SameAlignment(VisualCheck check, SKBitmap bitmap, int top)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var boxes = TopLevel(components).Where(s => s.Width >= 40 && s.Height >= 14).ToList();
        if (boxes.Count < 2)
            return Fail2(Describe(check), $"{boxes.Count} box(es) below the instructions");
        var gaps = new List<(double Left, double Right)>();
        foreach (var box in boxes)
        {
            var textInk = Components(bitmap, new SKRectI(box.Left + 2, box.Top + 2, box.Right - 2, box.Bottom - 2), out _)
                .Where(c => c.Height <= box.Height / 2).ToList();
            if (textInk.Count == 0) return Fail2(Describe(check), "a box holds no text ink");
            int left = textInk.Min(c => c.Left), right = textInk.Max(c => c.Right);
            gaps.Add((left - box.Left, box.Right - right));
        }
        var (gl, gr) = gaps[0];
        var (gl2, gr2) = gaps[1];
        bool same = Math.Abs(gl - gl2) <= 3 && Math.Abs(gr - gr2) <= 3;
        return same
            ? new(WptRunner.Cat.Pass, Describe(check), 1, 0, [new(Describe(check), 0, null)], 0)
            : Fail2(Describe(check), $"text offsets differ: ({gl:F0},{gr:F0}) vs ({gl2:F0},{gr2:F0})");
    }

    /// <summary>Splits a non-rectangular component into its maximal runs of consecutive
    /// columns with the same vertical ink extent. A same-colour 1px marker that touches the
    /// bars either side of a 1px gap (border-spacing-003) merges into ONE component whose
    /// columns still carry the marker's own taller extent; the run geometry recovers the
    /// three bars. Every run must be a solid rectangle of the component's colour, or null.</summary>
    private static IReadOnlyList<Component>? SplitColumnRuns(Component shape, SKBitmap bitmap)
    {
        bool Ink(int x, int y)
        {
            if (x < 0 || x >= bitmap.Width || y < 0 || y >= bitmap.Height) return false;
            var p = bitmap.GetPixel(x, y);
            return Distance(p, shape.Color) <= JoinThreshold;
        }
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
        if (runs.Count < 2) return null;
        foreach (var r in runs)
            for (var x = r.Left; x < r.Right; x++)
            for (var y = r.Top; y < r.Bottom; y++)
                if (!Ink(x, y)) return null;
        return runs.Select(r => new Component(r.Left, r.Top, r.Right, r.Bottom, true, shape.Color)).ToList();
    }

    private static string? BarGap(IReadOnlyList<Component> shapes, SKBitmap? bitmap = null)
    {
        // A same-colour marker touching the bars it sits between merges into one component
        // (border-spacing-003's 1px marker exactly fills the 1px gap); its column runs are the
        // three bars again.
        if (shapes.Count != 3 && bitmap is not null)
        {
            var split = new List<Component>();
            foreach (var s in shapes)
            {
                if (s.Rectangular || SplitColumnRuns(s, bitmap) is not { } runs) split.Add(s);
                else split.AddRange(runs);
            }
            shapes = split;
        }
        if (shapes.Count != 3) return $"{shapes.Count} top-level shapes below the instructions";
        var bars = shapes.OrderBy(s => s.Left + s.Right).ToArray();
        var gap = bars[2].Left - bars[0].Right;
        return Math.Abs(bars[1].Width - gap) > EdgeTolerance ? $"middle bar {bars[1].Width}px, gap {gap}px" : null;
    }

    /// <summary>A line pair with stated styles, colors and arrangement: each stated color
    /// forms one line (all its segments aligned in one row or column); the solid line is a
    /// single component, a dashed/dotted line is a row of dash/dot shaped segments; the
    /// second line sits to the right of / below the first per the arrangement.</summary>
    private static string? LinePair(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        // Two lines of the same stated shape and one stated colour ("two dashed blue lines")
        // are symmetric: each cluster is read as one of the two parallel lines, by row or by
        // column. A differently-coloured pair ("a solid blue line and a dotted orange line")
        // keeps the single-line read for each stated colour.
        var twoOfAKind = check.FirstShape == check.SecondShape &&
                         (check.FirstColor is null || check.SecondColor is null);
        var first = LineCluster(shapes.Where(s => check.FirstColor is null || Matches(check.FirstColor, s.Color)).ToList(),
            check.FirstShape, twoOfAKind);
        if (first.Failure is not null) return $"first line: {first.Failure}";
        var second = LineCluster(shapes.Where(s => check.SecondColor is null || Matches(check.SecondColor, s.Color)).ToList(),
            check.SecondShape, twoOfAKind);
        if (second.Failure is not null) return $"second line: {second.Failure}";
        if (check.Arrangement == "right-of" && !(second.Box.Left >= first.Box.Right - EdgeTolerance))
            return $"the second line is not to the right of the first ({first.Box.Right} vs {second.Box.Left})";
        if (check.Arrangement == "below" && !(second.Box.Top >= first.Box.Bottom - EdgeTolerance))
            return $"the second line is not below the first ({first.Box.Bottom} vs {second.Box.Top})";
        return null;
    }

    /// <summary>All components of one color must form exactly one straight line of the
    /// stated shape.</summary>
    private static Cluster LineCluster(List<Component> items, string? shape, bool splitRows)
    {
        if (items.Count == 0) return new(default, "no components in the stated color");
        if (!splitRows)
        {
            int top = items.Min(s => s.Top), bottom = items.Max(s => s.Bottom);
            int left = items.Min(s => s.Left), right = items.Max(s => s.Right);
            var horizontal = items.All(s => Math.Abs(s.Top - top) <= EdgeTolerance && Math.Abs(s.Bottom - bottom) <= EdgeTolerance);
            var vertical = items.All(s => Math.Abs(s.Left - left) <= EdgeTolerance && Math.Abs(s.Right - right) <= EdgeTolerance);
            if (!horizontal && !vertical) return new(new SKRectI(left, top, right, bottom), "the segments do not form one straight line");
            var failure = SideStyle(new VisualCheck("border-ring", shape), items, alongHorizontal: horizontal);
            return failure is null
                ? new(new SKRectI(left, top, right, bottom), null)
                : new(new SKRectI(left, top, right, bottom), failure);
        }
        // Two lines of one color: cluster into aligned rows (or columns) and require two,
        // each shaped per the stated style.
        foreach (var horizontal in new[] { true, false })
        {
            var key = horizontal ? (Func<Component, int>)(s => s.Top) : s => s.Left;
            var ordered = items.OrderBy(key).ToList();
            var groups = new List<List<Component>> { new() { ordered[0] } };
            foreach (var s in ordered.Skip(1))
            {
                var g = groups[^1];
                if (Math.Abs(key(s) - key(g[^1])) <= 2 * EdgeTolerance) g.Add(s);
                else groups.Add([s]);
            }
            if (groups.Count != 2) continue;
            var failures = groups.Select(g => SideStyle(new VisualCheck("border-ring", shape), g,
                alongHorizontal: horizontal)).ToList();
            if (failures.All(f => f is null)) return new(default, null);
            return new(default, failures.FirstOrDefault(f => f is not null));
        }
        return new(default, "the segments do not form two straight lines");
    }

    /// <summary>The <c>#center</c> element's painted border ring must be similar to the
    /// <c>#table1</c> sample ring — the suite's own reference render of the winning style:
    /// same readable style word when the rings read as one of solid/dashed/dotted/double/
    /// none, otherwise the same structure (tone count, sub-lines, runs), and always the
    /// same thickness and color. The center cell's own text names its declared style, which
    /// may lose the conflict, so the text is not the oracle — the sample is.</summary>
    private static WptRunner.RunResult BorderSample(VisualCheck check, SKBitmap bitmap, LayoutNode root, string path)
    {
        var center = FindById(root, "center");
        if (center is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no #center element in the layout tree", 0, 0);
        var assertion = Describe(check);

        var centerBorder = Math.Max(center.Box.Border.MaxEdge(), 1f);
        var centerBox = center.Box.BorderBox;
        var centerCrop = SKRectI.Round(new SKRect(
            centerBox.Left - centerBorder - 2, centerBox.Top - centerBorder - 2,
            centerBox.Right + centerBorder + 2, centerBox.Bottom + centerBorder + 2));
        var centerRing = RingSignature(bitmap, centerCrop, center.Box.PaddingBox, centerBorder);
        // The "has no border" variant read from the engine: every resolved edge is none/hidden
        // (or zero wide), and the band carries no ink.
        if (check.Variant == "none" && center.CollapsedEdgeBorders is { } noneWon)
        {
            var anyVisible = noneWon.Values.Any(e => e.Style is not (BorderStyle.None or BorderStyle.Hidden) && e.Width > 0f);
            var inked = centerRing.Readable && centerRing.Style != "none";
            return !anyVisible && !inked
                ? new(WptRunner.Cat.Pass, $"{assertion} (every resolved edge is none/hidden)", 1, 0, [new(assertion, 0, null)], 0)
                : new(WptRunner.Cat.Fail, $"{assertion}: {(anyVisible ? "a resolved edge is visible" : "the band paints ink")}", 1, 1,
                    [new(assertion, 1, "the center box has a border")], 0);
        }
        if (!centerRing.Readable && center.CollapsedEdgeBorders is null)
            return new(WptRunner.Cat.Unsupported, $"Visual check: {centerRing.Note}", 0, 0);

        // The "has no border" variant states the whole condition: the center cell's own
        // band must carry no ink at all.
        if (check.Variant == "none")
            return centerRing.Style == "none"
                ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
                : new(WptRunner.Cat.Fail, $"{assertion}: the center box's border paints ({centerRing.Style}, {centerRing.Color})", 1, 1,
                    [new(assertion, 1, "the center cell's border band has ink")], 0);

        var sample = FindById(root, "table1");
        if (sample is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no #table1 sample to compare against", 0, 0);
        var sampleCell = FirstLeafCell(sample);
        if (sampleCell is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: the sample table has no readable cell", 0, 0);

        // Collapsing borders (§17.6.2.1): the table engine records each cell edge's resolved
        // winner. The sample is a one-cell table, so its winners are its own declared border —
        // the stated style. The center cell's winners are the conflict's outcome. Comparing them
        // edge by edge reads the resolution exactly, where the pixel reading misreads thin
        // dotted/double strokes; the render must still show the winning color in the center
        // band (or no ink when every winner is none/hidden).
        if (center.CollapsedEdgeBorders is { } won && sampleCell.CollapsedEdgeBorders is { } stated)
        {
            // The sample ring paints the stated style itself: shaded styles (groove, inset, …)
            // paint tones of the color, not the color, and must match the sample's tones.
            var sb = Math.Max(sampleCell.Box.Border.MaxEdge(), 1f);
            var sbox = sampleCell.Box.BorderBox;
            var sampleTones = RingSignature(bitmap, SKRectI.Round(new SKRect(sbox.Left - sb - 2, sbox.Top - sb - 2,
                sbox.Right + sb + 2, sbox.Bottom + sb + 2)), sampleCell.Box.PaddingBox, sb);
            // A shaded ring's sides read as different styles; its tones still decide the ink.
            var painted = centerRing.Readable || centerRing.ToneColors.Count > 0
                ? centerRing
                : centerRing with { ToneColors = BandTones(bitmap, centerCrop, center.Box.PaddingBox) };
            return BorderSampleFromEngine(assertion, won, stated, painted, sampleTones);
        }

        var sampleBorder = Math.Max(sampleCell.Box.Border.MaxEdge(), 1f);
        var sampleBox = sampleCell.Box.BorderBox;
        var sampleCrop = SKRectI.Round(new SKRect(
            sampleBox.Left - sampleBorder - 2, sampleBox.Top - sampleBorder - 2,
            sampleBox.Right + sampleBorder + 2, sampleBox.Bottom + sampleBorder + 2));
        var sampleRing = RingSignature(bitmap, sampleCrop, sampleCell.Box.PaddingBox, sampleBorder);
        if (!sampleRing.Readable)
            return new(WptRunner.Cat.Unsupported, $"Visual check: the sample ring is not readable: {sampleRing.Note}", 0, 0);

        if (centerRing.Style != sampleRing.Style)
            return new(WptRunner.Cat.Fail, $"{assertion}: the center ring reads {Show(centerRing)}, the sample reads {Show(sampleRing)}", 1, 1,
                [new(assertion, 1, $"center {Show(centerRing)} vs sample {Show(sampleRing)}")], 0);
        if (Math.Abs(sampleRing.Thickness - centerRing.Thickness) > 1.5)
            return new(WptRunner.Cat.Fail, $"{assertion}: ring thickness {centerRing.Thickness}px vs sample {sampleRing.Thickness}px", 1, 1,
                [new(assertion, 1, "center and sample rings differ in thickness")], 0);
        if (centerRing.Count > 0 && sampleRing.Count > 0 && centerRing.ToneColors.Count > 0 &&
            sampleRing.ToneColors.Count > 0 && !TonesMatch(centerRing.ToneColors, sampleRing.ToneColors))
            return new(WptRunner.Cat.Fail, $"{assertion}: ring colors {ShowTones(centerRing.ToneColors)} vs sample {ShowTones(sampleRing.ToneColors)}", 1, 1,
                [new(assertion, 1, "center and sample rings differ in color")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);

        static string Show(Ring r) => r.Style is null ? "an unclassified shaded band" : r.Style;
        static string ShowTones(System.Collections.Generic.List<SKColor> tones) =>
            string.Join("/", tones.Select(t => $"#{t.Red:X2}{t.Green:X2}{t.Blue:X2}"));

        // Every dominant tone of one ring sits within 48 of a dominant tone of the other —
        // shaded borders carry a light and a dark tone whose dominant can flip between
        // renders, so sets match more honestly than single dominants.
        static bool TonesMatch(System.Collections.Generic.List<SKColor> a, System.Collections.Generic.List<SKColor> b) =>
            a.All(ta => b.Any(tb => Distance(ta, tb) <= 48)) && b.All(tb => a.Any(ta => Distance(ta, tb) <= 48));
    }

    /// <summary>The significant colors of a border band: the pixels of <paramref name="outer"/>
    /// outside <paramref name="inner"/>, each color holding at least 8% of them, the background
    /// (the dominant color of the crop's outermost frame) left out.</summary>
    private static List<SKColor> BandTones(SKBitmap bitmap, SKRectI outer, SKRect inner)
    {
        outer.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        var frame = new Dictionary<uint, int>();
        var counts = new Dictionary<uint, int>();
        var total = 0;
        for (var y = outer.Top; y < outer.Bottom; y++)
            for (var x = outer.Left; x < outer.Right; x++)
            {
                var c = (uint)bitmap.GetPixel(x, y);
                if (y == outer.Top || y == outer.Bottom - 1 || x == outer.Left || x == outer.Right - 1)
                    frame[c] = frame.GetValueOrDefault(c) + 1;
                if (inner.Contains(x + 0.5f, y + 0.5f)) continue;
                total++;
                counts[c] = counts.GetValueOrDefault(c) + 1;
            }
        if (total == 0) return [];
        var background = frame.Count == 0 ? SKColors.White : new SKColor(frame.MaxBy(kv => kv.Value).Key);
        return counts.Where(kv => kv.Value * 100 >= total * 8 && Distance(new SKColor(kv.Key), background) > PixelTolerance)
            .Select(kv => new SKColor(kv.Key)).ToList();
    }

    /// <summary>The engine-fact reading of <see cref="BorderSample"/>: every center edge's
    /// resolved winner has the sample edge's style, width (within half a pixel) and color
    /// (within the 48-step tolerance), and the painted center ring agrees — ink of the winning
    /// color when the winners are visible, none when they are none/hidden.</summary>
    internal static WptRunner.RunResult BorderSampleFromEngine(string assertion,
        IReadOnlyDictionary<string, EdgeBorder> won, IReadOnlyDictionary<string, EdgeBorder> stated, Ring painted, Ring? sample = null)
    {
        static bool Invisible(EdgeBorder e) => e.Style is BorderStyle.None or BorderStyle.Hidden || e.Width <= 0f;
        // The painted band carries the winner's ink: the plain color, or — for the shaded
        // styles, which paint tones of it — the sample ring's own tones.
        bool InkMatches(SKColor winning) =>
            painted.ToneColors.Any(t => Distance(t, winning) <= 48) ||
            sample is { ToneColors.Count: > 0 } && painted.ToneColors.Count > 0 &&
            painted.ToneColors.All(t => sample.ToneColors.Any(u => Distance(t, u) <= 48)) &&
            sample.ToneColors.All(u => painted.ToneColors.Any(t => Distance(t, u) <= 48));
        foreach (var side in new[] { "top", "right", "bottom", "left" })
        {
            if (!won.TryGetValue(side, out var w) || !stated.TryGetValue(side, out var s))
                return new(WptRunner.Cat.Unsupported, $"Visual check: no resolved {side} edge", 0, 0);
            var sameStyle = Invisible(w) && Invisible(s) || w.Style == s.Style;
            if (!sameStyle || !Invisible(w) && (MathF.Abs(w.Width - s.Width) > 0.5f || Distance(w.Color, s.Color) > 48))
            {
                var detail = $"the {side} edge resolves to {w.Width:0.#}px {w.Style} {w.Color}, the sample is {s.Width:0.#}px {s.Style} {s.Color}";
                return new(WptRunner.Cat.Fail, $"{assertion}: {detail}", 1, 1, [new(assertion, 1, detail)], 0);
            }
        }
        var visible = won.Values.Any(e => !Invisible(e));
        if (!painted.Readable)
        {
            // The band's per-side styles differ or it is too thin to classify: the winning
            // color must still be among its tones.
            if (visible && !InkMatches(won.Values.First(e => !Invisible(e)).Color))
                return new(WptRunner.Cat.Unsupported, $"Visual check: {painted.Note}", 0, 0);
            return new(WptRunner.Cat.Pass, $"{assertion} (resolved edges match the sample)", 1, 0, [new(assertion, 0, null)], 0);
        }
        var paintedVisible = painted.Style != "none";
        if (visible != paintedVisible)
            return new(WptRunner.Cat.Fail, $"{assertion}: the resolved border is {(visible ? "visible" : "absent")} but the center ring paints {(paintedVisible ? "ink" : "nothing")}", 1, 1,
                [new(assertion, 1, "the paint disagrees with the resolved border")], 0);
        if (visible && painted.ToneColors.Count > 0)
        {
            var winning = won.Values.First(e => !Invisible(e)).Color;
            if (!InkMatches(winning))
                return new(WptRunner.Cat.Fail, $"{assertion}: the center ring paints no {winning} ink", 1, 1,
                    [new(assertion, 1, "the paint lacks the winning color")], 0);
        }
        return new(WptRunner.Cat.Pass, $"{assertion} (resolved edges match the sample)", 1, 0, [new(assertion, 0, null)], 0);
    }

    private static float MaxEdge(this EdgeSizes edges) => Math.Max(edges.Top, Math.Max(edges.Right, Math.Max(edges.Bottom, edges.Left)));

    private static LayoutNode? FirstLeafCell(LayoutNode table)
    {
        LayoutNode? best = null;
        void Walk(LayoutNode node)
        {
            if (best is not null) return;
            var display = node.TryResolveStyle("display", out var d) ? d : node.Style?.GetPropertyValueSafe("display");
            if (display is "table-cell") { best = node; return; }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(table);
        return best;
    }

    private static LayoutNode? FindById(LayoutNode root, string id)
    {
        if (string.Equals(root.Id, id, StringComparison.Ordinal)) return root;
        foreach (var child in root.Children)
            if (FindById(child, id) is { } found) return found;
        return null;
    }

    /// <summary>The "Filler Text" elements' first lines align — table cells' vertical-align
    /// and baseline checks. 'bottom' reads each element's FIRST ink band's bottom edge (the
    /// first baseline): a wrapped cell's later lines sit lower and would mask the alignment
    /// the sentence states. 'top' reads the element boxes' tops — the line box, not the ink
    /// (different font sizes leave different leading above the glyphs).</summary>
    private static WptRunner.RunResult TextBaseline(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        // The elements that RENDER "Filler Text" (an ancestor's recursive text must not become
        // a third filler); table-height-algorithm-031/032's caption is
        // <caption style="color: white"> a Filler Text </caption>, invisible by design, and the
        // sentence compares the two VISIBLE sets.
        var fillers = FindAllNodesByText(root, top, "filler text", deepest: true)
            .Where(f => f.GetColor() != new SKColor(255, 255, 255)).ToList();
        // table-height-algorithm-011 writes the filler as one word ("FillerText").
        if (fillers.Count < 2)
            fillers = FindAllNodesByText(root, top, "fillertext", deepest: true)
                .Where(f => f.GetColor() != new SKColor(255, 255, 255)).ToList();
        if (fillers.Count < 2)
            return new(WptRunner.Cat.Unsupported, $"Visual check: only {fillers.Count} filler-text elements below the instructions", 0, 0);
        var edges = new List<int>();
        foreach (var filler in fillers)
        {
            if (check.Edge == "top")
            {
                edges.Add((int)MathF.Round(filler.Box.BorderBox.Top));
                continue;
            }
            var ink = ElementInk(bitmap, filler, 1, out _);
            if (ink.Count == 0)
                return new(WptRunner.Cat.Fail, $"{Describe(check)}: a filler text painted no ink", 1, 1,
                    [new(Describe(check), 1, "no ink")], 0);
            // The cell's own border and its nested table's border are ink too; the sentence
            // compares the TEXT baselines, so only components inside the border box count.
            var border = filler.Box.BorderBox;
            var textInk = ink.Where(c => c.Left >= border.Left && c.Right <= border.Right &&
                c.Top >= border.Top && c.Bottom <= border.Bottom &&
                c.Bottom < border.Bottom - 1 && c.Right < border.Right - 1).ToList();
            if (textInk.Count == 0) textInk = ink;
            // The first band's bottom: the element's first baseline region.
            var bands = InkBandsOf(textInk);
            edges.Add(bands[0].Bottom);
        }
        var spread = edges.Max() - edges.Min();
        return spread <= 2
            ? new(WptRunner.Cat.Pass, Describe(check), 1, 0, [new(Describe(check), 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{Describe(check)}: {check.Edge ?? "bottom"} edges span {spread}px", 1, 1,
                [new(Describe(check), 1, string.Join(", ", edges.OrderBy(e => e).Distinct()))], 0);
    }

    /// <summary>One solid bar on top of a rows-by-cols grid of boxes.</summary>
    private static WptRunner.RunResult BarGrid(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        var want = check.Rows! * check.Cols! + 1;
        if (shapes.Count == 2)
        {
            // Touching bordered cells (basic-css-table-001: 1px gray cell borders inside the
            // table's own gray border, 'border-spacing' 0) join into ONE border lattice whose
            // holes are the cells (§17.6.1). The bar is the upper shape; the grid's boxes are
            // the lattice's direct children, read only when exactly rows x cols of them sit
            // inside it, so a lattice with missing or extra cells still fails on the count.
            var upper = shapes.MinBy(s => s.Top);
            var lattice = shapes.First(s => !s.Equals(upper));
            var inside = components.Where(c => lattice.Contains(c)).ToList();
            var cells = inside.Where(c => !inside.Any(o => o.Contains(c))).ToList();
            if (cells.Count == want - 1 && lattice.Top >= upper.Bottom - EdgeTolerance)
                shapes = [upper, .. cells];
        }
        if (shapes.Count != want)
            return new(WptRunner.Cat.Fail, $"{assertion}: {shapes.Count} shapes below the instructions (want bar + {check.Rows}x{check.Cols})", 1, 1,
                [new(assertion, 1, "wrong shape count")], 0);
        var ordered = shapes.OrderBy(s => s.Top).ThenBy(s => s.Left).ToList();
        var bar = ordered[0];
        if (bar.Height > 3 * ordered[1].Height || bar.Width < ordered[1].Width * 2)
            return new(WptRunner.Cat.Fail, $"{assertion}: the first shape is not a wide bar", 1, 1,
                [new(assertion, 1, "no bar on top")], 0);
        var grid = ordered.Skip(1).ToList();
        for (var r = 0; r < check.Rows; r++)
        for (var c = 0; c < check.Cols; c++)
        {
            var cell = grid[r * check.Cols.Value + c];
            var reference = grid[0];
            if (Math.Abs(cell.Width - reference.Width) > 2 || Math.Abs(cell.Height - reference.Height) > 2)
                return new(WptRunner.Cat.Fail, $"{assertion}: the grid cells differ in size", 1, 1,
                    [new(assertion, 1, "uneven grid")], 0);
            if (c > 0 && Math.Abs(cell.Left - grid[r * check.Cols.Value + c - 1].Right) > 4)
                return new(WptRunner.Cat.Fail, $"{assertion}: the grid cells are not adjacent in row {r}", 1, 1,
                    [new(assertion, 1, "grid gap")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The middle cell/row/column of a three-by-three table carries the stated
    /// border color (collapsed-border winners read from the render).</summary>
    private static WptRunner.RunResult CellBorder(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var table = FindTable(root, top);
        if (table is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no table below the instructions", 0, 0);
        var cells = TableCells(table);
        if (cells.Count < 9)
            return new(WptRunner.Cat.Unsupported, $"Visual check: the table has {cells.Count} cells, not nine", 0, 0);
        var targets = check.Target switch
        {
            "cell" => new List<LayoutNode> { cells[4] },
            "row" => new List<LayoutNode> { cells[3], cells[4], cells[5] },
            _ => new List<LayoutNode> { cells[1], cells[4], cells[7] },
        };
        // "…a blue border across the top of the middle column/row/cell": only the target's top
        // edge is stated. In the collapsing model (§17.6.2) a column's or row's border joins the
        // conflict on the grid lines it lies on, so the column's top border is the top edge of
        // its first cell only — its cells' other edges keep their own winners. Read the top edge
        // of the column's first cell (of each cell of a row), not each cell's whole ring.
        if (check.Edge == "top")
        {
            foreach (var cell in check.Target == "column" ? targets.Take(1) : targets)
                if (TopEdge(cell) is { Passed: false } failed) return failed;
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        foreach (var cell in targets)
        {
            var box = cell.Box.BorderBox;
            var crop = SKRectI.Round(new SKRect(box.Left - 10, box.Top - 10, box.Right + 10, box.Bottom + 10));
            var ring = RingSignature(bitmap, crop, box, 8);
            if (!ring.Readable)
                return new(WptRunner.Cat.Unsupported, $"Visual check: the cell's ring is not readable: {ring.Note}", 0, 0);
            if (ring.Style == "none")
                return new(WptRunner.Cat.Fail, $"{assertion}: the cell paints no border", 1, 1,
                    [new(assertion, 1, "no border")], 0);
            if (check.Color is { } want && !Matches(want, ring.Color) && ring.ToneColors.All(t => !Matches(want, t)))
                return new(WptRunner.Cat.Fail, $"{assertion}: the {check.Target}'s border reads #{ring.Color.Red:X2}{ring.Color.Green:X2}{ring.Color.Blue:X2}, not {want}", 1, 1,
                    [new(assertion, 1, $"border color #{ring.Color.Red:X2}{ring.Color.Green:X2}{ring.Color.Blue:X2}")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);

        // The stated colour must cover the edge band across the whole cell: every column of
        // the cell's border box (bar 2px at each end, where the neighbours' winners meet) has a
        // run of at least 2 stated-colour rows within 8px of its top edge.
        WptRunner.RunResult TopEdge(LayoutNode cell)
        {
            if (check.Color is not { } want)
                return new(WptRunner.Cat.Unsupported, "Visual check: the top-edge read needs a stated colour", 0, 0);
            var box = SKRectI.Round(cell.Box.BorderBox);
            int y0 = Math.Max(0, box.Top - 8), y1 = Math.Min(bitmap.Height, box.Top + 8);
            int x0 = Math.Max(0, box.Left + 2), x1 = Math.Min(bitmap.Width, box.Right - 2);
            if (x1 - x0 < 4 || y1 <= y0)
                return new(WptRunner.Cat.Unsupported, "Visual check: the cell's top edge is outside the render", 0, 0);
            for (var x = x0; x < x1; x++)
            {
                int run = 0, longest = 0;
                for (var y = y0; y < y1; y++)
                {
                    run = Matches(want, bitmap.GetPixel(x, y)) ? run + 1 : 0;
                    longest = Math.Max(longest, run);
                }
                if (longest < 2)
                {
                    var seen = bitmap.GetPixel(x, box.Top);
                    var problem = $"the {check.Target}'s top edge reads {ShowTone(seen)} at x={x}, not {want}";
                    return new(WptRunner.Cat.Fail, $"{assertion}: {problem}", 1, 1, [new(assertion, 1, problem)], 0);
                }
            }
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }

        static string ShowTone(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
    }

    private static LayoutNode? FindTable(LayoutNode root, int top)    {
        LayoutNode? best = null;
        void Walk(LayoutNode node)
        {
            if (best is not null) return;
            if (!node.TagName.StartsWith('#') && node.Box.BorderBox.Top >= top)
            {
                var display = node.TryResolveStyle("display", out var d) ? d : node.Style?.GetPropertyValueSafe("display");
                if (display is "table") { best = node; return; }
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return best;
    }

    private static List<LayoutNode> TableCells(LayoutNode table)
    {
        var cells = new List<LayoutNode>();
        void Walk(LayoutNode node)
        {
            var display = node.TryResolveStyle("display", out var d) ? d : node.Style?.GetPropertyValueSafe("display");
            if (display is "table-cell") { cells.Add(node); return; }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(table);
        return cells;
    }

    /// <summary>The filler text paints below (or above) its sibling box.</summary>
    private static WptRunner.RunResult TextBelowBox(VisualCheck check, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var filler = FindFiller(root, top);
        if (filler is null || filler.Parent is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no filler-text element below the instructions", 0, 0);
        var siblings = filler.Parent.Children.Where(c => !c.TagName.StartsWith('#')).ToList();
        var index = siblings.IndexOf(filler);
        var box = check.Side == "below" ? siblings.ElementAtOrDefault(index - 1) : siblings.ElementAtOrDefault(index + 1);
        if (box is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no sibling box beside the filler text", 0, 0);
        var ok = check.Side == "below"
            ? filler.Box.BorderBox.Top >= box.Box.BorderBox.Bottom - EdgeTolerance
            : filler.Box.BorderBox.Bottom <= box.Box.BorderBox.Top + EdgeTolerance;
        return ok
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: the filler text does not sit {check.Side} the box", 1, 1,
                [new(assertion, 1, $"filler top {filler.Box.BorderBox.Top}, box bottom {box.Box.BorderBox.Bottom}")], 0);
    }

    // ------------------------------------------------------------------
    // Batch 7 route queue (lane R1). Every kind below reads the engine's table structure
    // (cells, rows, captions) for WHERE to look and the render for WHAT painted there, and
    // fails closed (unsupported) whenever the structure the sentence names is not there.
    // ------------------------------------------------------------------

    /// <summary>The R1 kinds <see cref="Evaluate"/> hands to <see cref="TableCheck"/>.</summary>
    internal static readonly HashSet<string> TableKinds =
        ["caption-position", "cell-text-align", "cell-fill", "stack-sequence", "row-border"];

    private static WptRunner.RunResult TableCheck(VisualCheck check, RenderSet renders, SKBitmap bitmap, LayoutNode root,
        int top, string sentence, string path) => check.Kind switch
    {
        "caption-position" => CaptionPosition(check, bitmap, root, top),
        "cell-text-align" => CellTextAlign(check, bitmap, root, top),
        "cell-fill" => CellFill(check, bitmap, root, top),
        "stack-sequence" => StackSequence(check, bitmap, top),
        "row-border" => RowBorder(check, bitmap, root, top),
        _ => throw new InvalidDataException($"Unknown table check kind: {check.Kind}"),
    };

    internal static string TableDescribe(VisualCheck check) => check.Kind switch
    {
        "caption-position" => $"the caption \"{check.Needle}\" paints {check.Side} the table" +
            (check.Edge == "right" ? " and stays within its right edge" : "") +
            (check.Color is { } c ? $" in {c}" : "") + (check.Rows is { } r ? $" ({r}x{check.Cols} grid)" : ""),
        "cell-text-align" => $"the \"{check.Needle ?? "filler text"}\" ink sits " +
            string.Join(" and ", new[] { check.Side, check.Edge }.Where(s => s is not null)) + " in its cell",
        "cell-fill" => check.Colors is { } cs
            ? $"the table's {check.Dimension}s read {string.Join(", ", cs)}"
            : $"the middle {check.Count} {check.Dimension}(s) are {check.Color} and the others are not",
        "stack-sequence" => $"the {check.ColorA} square is stacked {check.Relation} the {check.ColorB} box(es)" +
            (check.Variant == "one-or-two" ? " (one on one side, one or two on the other)" : ""),
        "row-border" => $"the {check.Target} row's {(check.Edge == "all" ? "ring" : check.Edge + " edge")} is {check.Color}" +
            (check.Mode == "exclusive" ? $" and no {check.Color} paints elsewhere" : ""),
        _ => check.Kind,
    };

    private static WptRunner.RunResult TablePass(VisualCheck check, string? detail = null)
    {
        var assertion = TableDescribe(check);
        return new(WptRunner.Cat.Pass, detail is null ? assertion : $"{assertion} ({detail})", 1, 0, [new(assertion, 0, null)], 0);
    }

    private static WptRunner.RunResult TableFail(VisualCheck check, string detail) => Fail2(TableDescribe(check), detail);

    private static WptRunner.RunResult TableUnsupported(string detail) =>
        new(WptRunner.Cat.Unsupported, $"Visual check: {detail}", 0, 0);

    private static string DisplayOf(LayoutNode node) =>
        (node.TryResolveStyle("display", out var d) ? d : node.Style?.GetPropertyValueSafe("display")) ?? "";

    private static bool IsCaption(LayoutNode node) =>
        node.TagName == "CAPTION" || DisplayOf(node) == "table-caption";

    private static readonly HashSet<string> RowLevel =
        ["table-row-group", "table-header-group", "table-footer-group", "table-row"];

    /// <summary>The table grid's painted area: the union of the table's row groups and rows
    /// (CSS 2.1 §17.4: the caption box sits outside the table box proper).</summary>
    private static SKRect? GridBounds(LayoutNode table)
    {
        SKRect? bounds = null;
        foreach (var child in table.Children)
        {
            if (child.TagName.StartsWith('#') || !RowLevel.Contains(DisplayOf(child))) continue;
            var b = child.Box.BorderBox;
            if (b.Width <= 0 || b.Height <= 0) continue;
            bounds = bounds is { } u ? SKRect.Union(u, b) : b;
        }
        return bounds;
    }

    private static SKRectI Clamp(SKRectI r, SKBitmap bitmap)
    {
        r.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        return r;
    }

    /// <summary>The union of the ink components inside <paramref name="region"/> (read against
    /// the region's own background), or null when nothing paints there.</summary>
    private static SKRectI? InkBounds(SKBitmap bitmap, SKRectI region, out List<Component> ink)
    {
        region = Clamp(region, bitmap);
        ink = region.Width <= 0 || region.Height <= 0 ? [] : Components(bitmap, region, out _);
        if (ink.Count == 0) return null;
        return new SKRectI(ink.Min(c => c.Left), ink.Min(c => c.Top), ink.Max(c => c.Right), ink.Max(c => c.Bottom));
    }

    /// <summary>"The word "ABOVE" is above the box", "the "Filler Text" is below the blue box and
    /// does not extend beyond the box's right edge", "blue text (…) appears above the
    /// three-by-three grid" (§17.4, §17.4.1 'caption-side'). The needle's element must sit in a
    /// table caption; its painted ink is compared with the table grid (the row groups' union),
    /// which must itself paint: a filled box of the stated colour (variant 'box') or the stated
    /// rows-by-cols grid of cells (variant 'grid').</summary>
    private static WptRunner.RunResult CaptionPosition(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var needle = check.Needle ?? "filler text";
        var node = DeepestWithText(root, top, needle);
        if (node is null) return TableUnsupported($"no element holds \"{needle}\" below the instructions");
        var caption = node;
        while (caption is not null && !IsCaption(caption)) caption = caption.Parent;
        if (caption?.Parent is not { } table || DisplayOf(table) is not ("table" or "inline-table"))
            return TableUnsupported($"\"{needle}\" is not in a table caption");
        if (GridBounds(table) is not { } grid) return TableUnsupported("the table has no rows");
        var cap = caption.Box.BorderBox;
        // Text can paint outside its caption's box (overflow, a relative offset), so a question about
        // the right edge reads the caption's lines up to the edge of the page.
        var right = check.Edge == "right" ? bitmap.Width : cap.Right;
        if (InkBounds(bitmap, SKRectI.Round(new SKRect(cap.Left, cap.Top, right, cap.Bottom)), out var ink) is not { } text)
            return TableFail(check, "the caption paints no ink");
        var g = SKRectI.Round(grid);
        if (check.Side == "above" ? text.Bottom > g.Top + EdgeTolerance : text.Top < g.Bottom - EdgeTolerance)
            return TableFail(check, $"caption ink spans y {text.Top}..{text.Bottom}, the table grid {g.Top}..{g.Bottom}");
        if (check.Edge == "right" && text.Right > g.Right + EdgeTolerance)
            return TableFail(check, $"caption ink reaches x={text.Right}, past the table's right edge {g.Right}");
        if (check.Color is { } textColor)
        {
            // The strong ink (well away from the background) carries the text colour.
            var background = CropBackground(bitmap, Clamp(SKRectI.Round(cap), bitmap));
            int strong = 0, stated = 0;
            for (var y = text.Top; y < text.Bottom; y++)
            for (var x = text.Left; x < text.Right; x++)
            {
                var px = bitmap.GetPixel(x, y);
                if (Distance(px, background) < 128) continue;
                strong++;
                // A chromatic name needs chromatic ink of its hue (black text is not "blue");
                // an achromatic name takes the gray-ramp shade rule.
                if (Achromatic.Contains(textColor) ? ShadeOf(textColor, px)
                        : ChannelSpread(px) >= 64 && HueDistance(px, Named[textColor]) <= 30) stated++;
            }
            if (strong == 0 || stated * 10 < strong * 8)
                return TableFail(check, $"{stated} of {strong} strong caption ink pixels are {textColor}");
        }
        if (check.Variant == "grid")
        {
            var rows = TableCells(table).GroupBy(c => (int)MathF.Round(c.Box.BorderBox.Top)).ToList();
            if (rows.Count != check.Rows || rows.Any(r => r.Count() != check.Cols))
                return TableFail(check, $"the table lays out {rows.Count} rows of {string.Join("/", rows.Select(r => r.Count()))} cells");
            if (InkBounds(bitmap, g, out _) is null) return TableFail(check, "the table grid paints nothing");
            return TablePass(check);
        }
        // Variant 'box': the grid area paints as one filled box (of the stated colour).
        var inner = Clamp(new SKRectI(g.Left + 1, g.Top + 1, g.Right - 1, g.Bottom - 1), bitmap);
        if (inner.Width <= 2 || inner.Height <= 2) return TableUnsupported("the table grid is too small to read");
        // The page background beside the stack, at the right edge of the viewport.
        var page = bitmap.GetPixel(bitmap.Width - 2, Math.Clamp(g.Top, 0, bitmap.Height - 1));
        var fill = Dominant(bitmap, inner);
        var covered = Coverage(bitmap, inner, px => Distance(px, page) > InkThreshold);
        if (covered < 0.85) return TableFail(check, $"the table grid is only {covered:P0} painted, not a box");
        if (check.BoxColor is { } boxColor && ChannelDistance(fill, Named[boxColor]) > 48)
            return TableFail(check, $"the box reads #{fill.Red:X2}{fill.Green:X2}{fill.Blue:X2}, not {boxColor}");
        return TablePass(check);
    }

    /// <summary>"Filler Text" placed in its table cell (§17.5.3 'vertical-align' on cells, §16.2
    /// 'text-align' inherited into cells): for every element holding the needle, the ink inside
    /// its cell's content box is measured against that box. Horizontal: left/right within 2px
    /// plus the glyph side bearing (0.1em), centre within 3px, justify = every line but the last
    /// reaches both edges (two lines at least). Vertical: the gap below (bottom) or above (top)
    /// is at most the font's descent/ascent allowance (0.35em + 2px), middle = the two gaps
    /// agree within 0.2em + 2px.</summary>
    private static WptRunner.RunResult CellTextAlign(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var needle = check.Needle ?? "filler text";
        var nodes = FindAllNodesByText(root, top, needle, deepest: true);
        if (nodes.Count == 0) return TableUnsupported($"no element holds \"{needle}\" below the instructions");
        foreach (var node in nodes)
        {
            var cell = node;
            while (cell is not null && DisplayOf(cell) != "table-cell") cell = cell.Parent;
            if (cell is null) return TableUnsupported($"\"{needle}\" is not inside a table cell");
            // Lite places a cell's content for 'vertical-align' by growing the cell's used top
            // padding, so the layout's content box already sits where the text is. The box the
            // sentence means is the cell's own: its border box less its border and its
            // SPECIFIED padding.
            if (SpecifiedPadding(cell) is not { } pad) return TableUnsupported("the cell's padding is not a length");
            var bb = cell.Box.BorderBox;
            var border = cell.Box.Border;
            var content = SKRectI.Round(new SKRect(bb.Left + border.Left + pad.Left, bb.Top + border.Top + pad.Top,
                bb.Right - border.Right - pad.Right, bb.Bottom - border.Bottom - pad.Bottom));
            if (content.Width <= 4 || content.Height <= 4) return TableUnsupported("the cell's content box is too small to read");
            if (InkBounds(bitmap, content, out var ink) is not { } text)
                return TableFail(check, "the cell paints no text ink");
            var fs = node.GetFontSize();
            int gapL = text.Left - content.Left, gapR = content.Right - text.Right;
            int gapT = text.Top - content.Top, gapB = content.Bottom - text.Bottom;
            var where = $"gaps L{gapL} R{gapR} T{gapT} B{gapB} in a {content.Width}x{content.Height} cell";
            var side = 2 + 0.1 * fs;
            string? problem = check.Side switch
            {
                "left" when gapL > side || gapL >= gapR => "the text is not flush left",
                "right" when gapR > side || gapR >= gapL => "the text is not flush right",
                "center" when Math.Abs(gapL - gapR) > 3 => "the text is not centred",
                "justify" => Justified(bitmap, ink, content),
                _ => null,
            };
            problem ??= check.Edge switch
            {
                "bottom" when gapB > 0.35 * fs + 2 => "the text is not at the bottom",
                "top" when gapT > 0.35 * fs + 2 => "the text is not at the top",
                "middle" when Math.Abs(gapT - gapB) > 0.2 * fs + 2 => "the text is not vertically centred",
                _ => null,
            };
            if (problem is not null) return TableFail(check, $"{problem}: {where}");
        }
        return TablePass(check, $"{nodes.Count} element(s)");

        // Lines are the row ranges that carry ink pixels (a raw row projection: an 'i' dot or a
        // glyph that the component join splits stays on its line; a one-row gap is antialiasing,
        // not leading), and each line's extent is its ink pixels' span.
        static string? Justified(SKBitmap bitmap, List<Component> ink, SKRectI content)
        {
            var background = CropBackground(bitmap, content);
            var lines = new List<(int Top, int Bottom, int Left, int Right)>();
            for (var y = content.Top; y < content.Bottom; y++)
            {
                int left = int.MaxValue, right = -1;
                for (var x = content.Left; x < content.Right; x++)
                    if (Distance(bitmap.GetPixel(x, y), background) > InkThreshold) { left = Math.Min(left, x); right = x + 1; }
                if (right < 0) continue;
                if (lines.Count > 0 && y - lines[^1].Bottom <= 1)
                    lines[^1] = (lines[^1].Top, y + 1, Math.Min(lines[^1].Left, left), Math.Max(lines[^1].Right, right));
                else lines.Add((y, y + 1, left, right));
            }
            if (lines.Count < 2) return "the text sets one line, so justification is not visible";
            foreach (var (_, _, left, right) in lines.Take(lines.Count - 1))
            {
                if (left - content.Left > 3 || content.Right - right > 3)
                    return $"a non-final line spans x {left}..{right}, not the box {content.Left}..{content.Right}";
            }
            return null;
        }
    }

    /// <summary>A cell's specified padding in px (the UA's 1px when no author value), or null
    /// when a side is not a plain length.</summary>
    private static (float Left, float Top, float Right, float Bottom)? SpecifiedPadding(LayoutNode cell)
    {
        float? Side(string side)
        {
            var raw = cell.TryResolveStyle($"padding-{side}", out var v) ? v : cell.Style?.GetPropertyValueSafe($"padding-{side}");
            if (string.IsNullOrWhiteSpace(raw)) return 1f;
            return Lite.Layout.CssUnits.TryParse(raw.Trim(), cell.GetFontSize(), 0f, 0f, 0f, out var px) && px >= 0f ? px : null;
        }
        return Side("left") is { } l && Side("top") is { } t && Side("right") is { } r && Side("bottom") is { } b ? (l, t, r, b) : null;
    }

    /// <summary>"The two middle rows of the table are blue", "the table below has two blue
    /// columns on the left and two purple columns on the right" (§17.5.1 table layers: column,
    /// column-group, row and row-group backgrounds show through transparent cells). Each cell's
    /// interior (its border box less 3px) is read for its dominant colour, the cells are
    /// grouped into rows (by top) or columns (by left), and either every line matches the
    /// stated colour list, or the middle <c>Count</c> lines are all the stated colour and every
    /// cell of the outer lines (an equal number each side) is not.</summary>
    private static WptRunner.RunResult CellFill(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var table = FindTable(root, top);
        if (table is null) return TableUnsupported("no table below the instructions");
        var cells = TableCells(table);
        if (cells.Count == 0) return TableUnsupported("the table has no cells");
        var read = new List<(LayoutNode Cell, SKColor Color)>();
        // A cell with no area paints nothing: it is not one of the squares the sentence counts.
        foreach (var cell in cells.Where(c => c.Box.BorderBox.Width > 0 && c.Box.BorderBox.Height > 0))
        {
            var b = cell.Box.BorderBox;
            var crop = Clamp(SKRectI.Round(new SKRect(b.Left + 3, b.Top + 3, b.Right - 3, b.Bottom - 3)), bitmap);
            if (crop.Width <= 2 || crop.Height <= 2) return TableUnsupported("a cell's interior is too small to read");
            read.Add((cell, Dominant(bitmap, crop)));
        }
        var lines = (check.Dimension == "column"
                ? read.GroupBy(r => (int)MathF.Round(r.Cell.Box.BorderBox.Left / 2f)).OrderBy(g => g.Key)
                : read.GroupBy(r => (int)MathF.Round(r.Cell.Box.BorderBox.Top / 2f)).OrderBy(g => g.Key))
            .Select(g => g.Select(r => r.Color).ToList()).ToList();
        bool Is(SKColor c, string name) => ChannelDistance(c, Named[name]) <= 48;
        string Show(List<SKColor> line) => string.Join("/", line.Distinct().Select(c => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}"));
        if (check.Colors is { } colors)
        {
            if (lines.Count != colors.Count)
                return TableFail(check, $"the table has {lines.Count} {check.Dimension}s, not {colors.Count}");
            for (var i = 0; i < colors.Count; i++)
                if (!lines[i].All(c => Is(c, colors[i])))
                    return TableFail(check, $"{check.Dimension} {i + 1} reads {Show(lines[i])}, not {colors[i]}");
            return TablePass(check);
        }
        var want = check.Count ?? 1;
        var outer = lines.Count - want;
        if (outer < 2 || outer % 2 != 0)
            return TableFail(check, $"{lines.Count} {check.Dimension}s have no middle {want}");
        for (var i = 0; i < lines.Count; i++)
        {
            var middle = i >= outer / 2 && i < outer / 2 + want;
            if (middle && !lines[i].All(c => Is(c, check.Color!)))
                return TableFail(check, $"middle {check.Dimension} {i + 1} reads {Show(lines[i])}, not {check.Color}");
            if (!middle && lines[i].Any(c => Is(c, check.Color!)))
                return TableFail(check, $"outer {check.Dimension} {i + 1} also reads {check.Color}");
        }
        return TablePass(check);
    }

    /// <summary>"The blue square below is stacked on top of the orange box", "… stacked above
    /// either one or two orange squares and has one orange square above it" (§17.2 header and
    /// footer groups render first and last). Exactly one shape paints below the instructions;
    /// its centre column is read top to bottom as colour runs (runs under 4px are the cells'
    /// borders and separators), the subject run must be a square, and the run sequence must be
    /// the stated one.</summary>
    private static WptRunner.RunResult StackSequence(VisualCheck check, SKBitmap bitmap, int top)
    {
        var components = Components(bitmap, top, out var clipped);
        if (clipped) return TableUnsupported("content reaches the viewport edge");
        var shapes = TopLevel(components).OrderBy(s => s.Top).ToList();
        if (shapes.Count == 0) return TableFail(check, "nothing paints below the instructions");
        // The stack may paint as several shapes split by the table's border-spacing: they must
        // share one column and follow each other with gaps under 4px.
        for (var i = 1; i < shapes.Count; i++)
            if (shapes[i].Top - shapes[i - 1].Bottom >= 4 || shapes[i].Left >= shapes[i - 1].Right || shapes[i - 1].Left >= shapes[i].Right)
                return TableFail(check, $"{shapes.Count} shapes below the instructions do not form one vertical stack");
        var stack = new Component(shapes.Min(s => s.Left), shapes[0].Top, shapes.Max(s => s.Right), shapes[^1].Bottom, false, shapes[0].Color);
        var x = (stack.Left + stack.Right) / 2;
        var runs = new List<(string? Name, int Top, int Bottom)>();
        string? NameOf(SKColor c) => Named.FirstOrDefault(kv => kv.Key != "grey" && Matches(kv.Key, c)).Key;
        for (var y = stack.Top; y < stack.Bottom; y++)
        {
            var name = NameOf(bitmap.GetPixel(x, y));
            if (runs.Count > 0 && runs[^1].Name == name) runs[^1] = (name, runs[^1].Top, y + 1);
            else runs.Add((name, y, y + 1));
        }
        var blocks = runs.Where(r => r.Bottom - r.Top >= 4).ToList();
        var sequence = blocks.Select(b => b.Name ?? "other").ToList();
        // "The orange box" (singular): touching row groups of one colour read as one box. Only
        // the "one or two orange squares" reading counts the squares one by one.
        if (check.Variant != "one-or-two")
            sequence = sequence.Where((n, i) => i == 0 || n != sequence[i - 1]).ToList();
        if (sequence.Any(n => n != check.ColorA && n != check.ColorB))
            return TableFail(check, $"the stack reads {string.Join(", ", sequence)}");
        string a = check.ColorA!, b = check.ColorB!;
        var accepted = (check.Relation, check.Variant) switch
        {
            ("above", "one-or-two") => new[] { new[] { b, a, b }, new[] { b, a, b, b } },
            ("below", "one-or-two") => new[] { new[] { b, a, b }, new[] { b, b, a, b } },
            ("above", _) => new[] { new[] { a, b } },
            _ => new[] { new[] { b, a } },
        };
        if (!accepted.Any(s => s.SequenceEqual(sequence)))
            return TableFail(check, $"the stack reads {string.Join(", ", sequence)} top to bottom");
        var subject = blocks.First(r => r.Name == a);
        var subjectWidth = RunWidth(bitmap, x, (subject.Top + subject.Bottom) / 2, a);
        if (Math.Abs(subjectWidth - (subject.Bottom - subject.Top)) > 2)
            return TableFail(check, $"the {a} block is {subjectWidth}x{subject.Bottom - subject.Top}, not a square");
        return TablePass(check, string.Join(", ", sequence));

        static int RunWidth(SKBitmap bitmap, int x, int y, string name)
        {
            int l = x, r = x;
            while (l > 0 && Matches(name, bitmap.GetPixel(l - 1, y))) l--;
            while (r < bitmap.Width - 1 && Matches(name, bitmap.GetPixel(r + 1, y))) r++;
            return r - l + 1;
        }
    }

    /// <summary>"There is a blue border around the topmost row of a three-by-three table.
    /// There should be no blue anywhere else." and "… across the top (bottom) of the middle
    /// row …" (§17.6.2 collapsing borders: a row's border joins the conflict on the grid lines
    /// it lies on). The table must lay out three rows of three cells. The stated edge lines of
    /// the target row (its top/bottom across the whole row, and for a ring its outer left and
    /// right) must carry a run of at least 2 stated-colour pixels at every point within 8px of
    /// the line, and with <c>Mode</c> 'exclusive' no stated-colour pixel may paint farther
    /// than 8px from those lines.</summary>
    private static WptRunner.RunResult RowBorder(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        if (check.Color is not { } want) return TableUnsupported("the row-border read needs a stated colour");
        var table = FindTable(root, top);
        if (table is null) return TableUnsupported("no table below the instructions");
        var rows = TableCells(table).GroupBy(c => (int)MathF.Round(c.Box.BorderBox.Top / 2f)).OrderBy(g => g.Key)
            .Select(g => g.OrderBy(c => c.Box.BorderBox.Left).ToList()).ToList();
        if (rows.Count != 3 || rows.Any(r => r.Count != 3))
            return TableFail(check, $"the table lays out {rows.Count} rows of {string.Join("/", rows.Select(r => r.Count))} cells, not three-by-three");
        var row = rows[check.Target switch { "first" => 0, "last" => 2, _ => 1 }];
        int left = (int)MathF.Round(row[0].Box.BorderBox.Left), right = (int)MathF.Round(row[^1].Box.BorderBox.Right);
        int rowTop = (int)MathF.Round(row.Min(c => c.Box.BorderBox.Top)), rowBottom = (int)MathF.Round(row.Max(c => c.Box.BorderBox.Bottom));
        var lines = new List<(bool Horizontal, int At, int From, int To)>();
        if (check.Edge is "top" or "all") lines.Add((true, rowTop, left, right));
        if (check.Edge is "bottom" or "all") lines.Add((true, rowBottom, left, right));
        if (check.Edge == "all") { lines.Add((false, left, rowTop, rowBottom)); lines.Add((false, right, rowTop, rowBottom)); }
        foreach (var (horizontal, at, from, to) in lines)
        {
            for (var p = from + 2; p < to - 2; p++)
            {
                int run = 0, longest = 0;
                for (var q = at - 8; q < at + 8; q++)
                {
                    var (x, y) = horizontal ? (p, q) : (q, p);
                    var hit = x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height && Matches(want, bitmap.GetPixel(x, y));
                    run = hit ? run + 1 : 0;
                    longest = Math.Max(longest, run);
                }
                if (longest < 2)
                    return TableFail(check, $"the {(horizontal ? "horizontal" : "vertical")} edge at {at} is not {want} at {p}");
            }
        }
        if (check.Mode == "exclusive")
        {
            bool Near(int x, int y) => lines.Any(l => l.Horizontal
                ? Math.Abs(y - l.At) <= 8 && x >= l.From - 8 && x <= l.To + 8
                : Math.Abs(x - l.At) <= 8 && y >= l.From - 8 && y <= l.To + 8);
            for (var y = top; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (Matches(want, bitmap.GetPixel(x, y)) && !Near(x, y))
                    return TableFail(check, $"{want} also paints at ({x},{y}), away from the stated edges");
        }
        return TablePass(check);
    }
}
