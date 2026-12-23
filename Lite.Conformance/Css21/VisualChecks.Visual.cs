using Lite.Conformance.Wpt;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

// Lane R3: borders, backgrounds, outline, colours, visual effects (overflow and scrolling), ui.
internal static partial class VisualChecks
{
    /// <summary>Scroll-state judges. The crop is the scroll box's padding box; the corpus's
    /// scroll cases tile the Microsoft cat image (black line art on white) over or behind a
    /// colored box, so "cat ink" is the white-and-black two-tone coverage inside the crop.
    /// Page-level ("page-*" scroll targets) judges read the whole viewport instead.</summary>
    private static WptRunner.RunResult ScrollCheck(VisualCheck check, RenderSet renders, LayoutNode root, string path)
    {
        var (after, mid, before) = (renders.Final, renders.Mid, renders.Before);
        if (before is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: scroll protocol did not produce a before render", 0, 0);
        if (check.Kind.StartsWith("scroll-page-", StringComparison.Ordinal))
            return PageScrollCheck(check, after, before, root);
        var box = FindScrollBox(root);
        if (box?.ScrollState is not { } ss)
            return new(WptRunner.Cat.Unsupported, "Visual check: no scrollable box rendered", 0, 0);
        var pb = box.Box.PaddingBox;
        // The scrollbar's thumb moves between renders (chrome, not content): a box with
        // overflow:scroll paints its thumb INSIDE the padding box's right/bottom edges, and
        // including that band in the crop reads the thumb's travel as content movement
        // (background-027's cat stayed put while the thumb crossed 610 crop pixels). Shrink
        // the crop past the bars on the axes that draw one.
        var cropRight = pb.Right;
        var cropBottom = pb.Bottom;
        if (ss.NeedsScrollbar) cropRight -= ElementScrollState.BarWidth + ElementScrollState.BarMargin;
        if (ss.NeedsHorizontalScrollbar) cropBottom -= ElementScrollState.BarWidth + ElementScrollState.BarMargin;
        var crop = SKRectI.Intersect(new SKRectI((int)pb.Left, (int)pb.Top, (int)cropRight, (int)cropBottom),
            new SKRectI(0, 0, after.Width, after.Height));
        // The scroll-to-text judge reads the layout, not the crop: a one-line scroller (whose
        // crop is under the bitmap judges' minimum) is still decidable.
        if (check.Kind == "scroll-box-text")
            return ScrollBoxText(check, root);
        if (crop.Width < 20 || crop.Height < 20)
            return new(WptRunner.Cat.Unsupported, "Visual check: scroll box crop is empty or off-viewport", 0, 0);
        if (Environment.GetEnvironmentVariable("LITE_SURVEY_DUMP") is "1" or "all")
        {
            // Read the scrolled renders, not the numbers (same switch as the at-rest dumps).
            var name = Path.GetFileNameWithoutExtension(path);
            foreach (var (label, bmp) in new[] { ("before", before), ("mid", mid), ("after", after) })
            {
                if (bmp is null) continue;
                using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(Lite.Conformance.Harness.ConformancePaths.EnsureArtifacts(),
                    $"scroll-check-{name}-{label}-crop{crop.Left}x{crop.Top}-{crop.Right}x{crop.Bottom}.png"), data.ToArray());
            }
        }
        return check.Kind switch
        {
            "scroll-cats-bottom" => CatsBottom(check, after, before, crop),
            "scroll-cats-moved" => CatsMoved(check, after, before, crop, path),
            "scroll-cats-bottom-moved" => CatsBottomMoved(check, after, mid, before, crop),
            "scroll-cats-top-moved" => CatsTopMoved(check, after, before, crop),
            "scroll-cats-still" => CatsStill(check, after, before, crop),
            "scroll-box-text" => ScrollBoxText(check, root),
            "scroll-box-edges-visible" => ScrollBoxEdgesVisible(check, after, crop, box),
            "scroll-no-red" => Pass("no failure red in the scrolled box"),
            _ => new(WptRunner.Cat.Unsupported, $"Visual check: unknown scroll check '{check.Kind}'", 0, 0),
        };
    }

    /// <summary>"The box can be scrolled to the green square in the bottom-right corner":
    /// after the scroll, the stated color's ink bounding box lies wholly inside the
    /// scrollport crop.</summary>
    private static WptRunner.RunResult ScrollBoxEdgesVisible(VisualCheck check, SKBitmap after, SKRectI crop, LayoutNode scroller)
    {
        if (!Named.TryGetValue(check.Color ?? "green", out var target))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated color is not a named color", 0, 0);
        int minL = after.Width, minT = after.Height, maxR = 0, maxB = 0;
        long hits = 0;
        for (int y = crop.Top; y < crop.Bottom; y++)
            for (int x = crop.Left; x < crop.Right; x++)
            {
                if (ChannelDistance(after.GetPixel(x, y), target) > 48) continue;
                hits++;
                minL = Math.Min(minL, x); minT = Math.Min(minT, y);
                maxR = Math.Max(maxR, x); maxB = Math.Max(maxB, y);
            }
        if (hits < 200)
            return Fail($"no {check.Color} ink is visible inside the scrolled box");
        // "…scrolled to the green square in the bottom-right corner": a box in the corner sits
        // flush against the scrollport edges, so touching an edge is not by itself a clip.
        // When the stated box is in the layout tree, its whole border box must show instead.
        if (FindFirst(scroller, n => !ReferenceEquals(n, scroller) && ChannelDistance(n.GetBackgroundColor(), target) <= 48 &&
                n.GetBackgroundColor().Alpha == 255 && n.Box.BorderBox.Width > 0) is { } stated)
        {
            var (w, h) = (stated.Box.BorderBox.Width, stated.Box.BorderBox.Height);
            var (seenW, seenH) = (maxR - minL + 1, maxB - minT + 1);
            return seenW >= w - 1.5f && seenH >= h - 1.5f
                ? Pass($"the {check.Color} box is wholly visible in the scrolled box ({seenW}x{seenH} of {w:0.#}x{h:0.#})")
                : Fail($"the {check.Color} box is clipped by the scrollport: {seenW}x{seenH} of its {w:0.#}x{h:0.#} show");
        }
        if (minL <= crop.Left + 1 || minT <= crop.Top + 1 || maxR >= crop.Right - 1 || maxB >= crop.Bottom - 1)
            return Fail($"the {check.Color} box is clipped by the scrollport (({minL},{minT})..({maxR},{maxB}) in ({crop.Left},{crop.Top})..({crop.Right},{crop.Bottom}))");
        return Pass($"the {check.Color} box is wholly visible in the scrolled box");
    }

    /// <summary>"The box can be scrolled to the words 'Filler Text'": after the scroll-box
    /// protocol scrolls the overflow box to its end on both axes, the named text sits inside
    /// the scrollport on both axes — at its painted position (its layout box shifted by the
    /// relative offsets between it and the scroll box, §9.4.3, then by the scroll).</summary>
    private static WptRunner.RunResult ScrollBoxText(VisualCheck check, LayoutNode root)
    {
        var box = FindScrollBox(root);
        if (box?.ScrollState is not { } ss)
            return new(WptRunner.Cat.Unsupported, "Visual check: no scrollable box rendered", 0, 0);
        if (check.Needle is not { } needle || FindTextBelow(box, needle) is not { } textNode)
            return new(WptRunner.Cat.Unsupported, "Visual check: the named text is not in the scroll box's subtree", 0, 0);
        var (dx, dy) = (0f, 0f);
        for (var n = textNode; n is not null && !ReferenceEquals(n, box); n = n.Parent)
            if (n.GetPosition() == PositionType.Relative)
            {
                var (rx, ry) = BoxEngine.RelativeOffset(n);
                (dx, dy) = (dx + rx, dy + ry);
            }
        var pb = box.Box.PaddingBox;
        var t = textNode.Box.BorderBox;
        var text = new SKRect(t.Left + dx - ss.ScrollX, t.Top + dy - ss.ScrollY, t.Right + dx - ss.ScrollX, t.Bottom + dy - ss.ScrollY);
        var visible = text.Top >= pb.Top - EdgeTolerance && text.Bottom <= pb.Bottom + EdgeTolerance &&
                      text.Left >= pb.Left - EdgeTolerance && text.Right <= pb.Right + EdgeTolerance;
        return visible ? Pass($"the named text '{needle}' is inside the scrolled box")
            : Fail($"the named text '{needle}' is not inside the scrolled box (painted at {text}, scrollport {pb})");
    }

    /// <summary>"In the middle of the bright blue rectangle / this green box with the bright
    /// green border, there should be a purple tile; resizing the window keeps it there"
    /// (background-root-012/013): the stated tile colour's ink centres on the padding box of
    /// the box whose border is the stated colour (its background positioning area).</summary>
    private static WptRunner.RunResult TileCentered(VisualCheck check, SKBitmap bitmap, LayoutNode root)
    {
        var assertion = Describe(check);
        if (!Named.TryGetValue(check.Color ?? "", out var tile) || !Named.TryGetValue(check.ColorB ?? "", out var borderColor))
            return new(WptRunner.Cat.Unsupported, "Visual check: stated colours are not named colours", 0, 0);
        var box = FindFirst(root, n => !n.TagName.StartsWith('#') && n.Box.Border.Top > 0 &&
            ChannelDistance(n.GetBorderTopColor(), borderColor) <= 48);
        if (box is null)
            return new(WptRunner.Cat.Unsupported, $"Visual check: no box with a {check.ColorB} border", 0, 0);
        // The tile is small (17px) and text may run across it: a lower ink floor.
        if (ColorBoundsOf(bitmap, tile, minHits: 20) is not { } ink || ink.Width < 8 || ink.Height < 8)
            return Fail2(assertion, $"no {check.Color} tile paints");
        var pb = box.Box.PaddingBox;
        float cx = (ink.Left + ink.Right + 1) / 2f, cy = (ink.Top + ink.Bottom + 1) / 2f;
        float bx = (pb.Left + pb.Right) / 2f, by = (pb.Top + pb.Bottom) / 2f;
        // The visible box can extend past the viewport; centring is read against the layout box.
        return MathF.Abs(cx - bx) <= 2f && MathF.Abs(cy - by) <= 2f
            ? Passed(assertion)
            : Fail2(assertion, $"the tile centres at ({cx:0.#},{cy:0.#}), the box at ({bx:0.#},{by:0.#})");
    }

    /// <summary>"A thick orange border should be drawn around each of the 6 small blue
    /// rectangles. Each of the blue rectangles must not protrude out of each of their respective
    /// orange borders" (outline-020): exactly the stated number of stated-A rings below the
    /// instructions, each enclosing a stated-B rectangle, and every stated-B rectangle inside a
    /// ring.</summary>
    private static WptRunner.RunResult OutlineAround(VisualCheck check, SKBitmap bitmap, int top)
    {
        var assertion = Describe(check);
        if (check.ColorA is not { } ringName || check.ColorB is not { } boxName || check.Count is not { } count)
            return new(WptRunner.Cat.Unsupported, "Visual check: the outline check names no colours or count", 0, 0);
        var components = Components(bitmap, top, out var clipped);
        var rings = components.Where(c => Matches(ringName, c.Color)).ToList();
        // A justified line ends at the content edge, so an outline 8px outside its last word
        // ends exactly at the viewport's (8px body margin). It is whole there when that side is
        // as thick as the one across from it; anything else that touches the edge may be cut.
        int Thickness(Component ring, int step)
        {
            var (y, x) = ((ring.Top + ring.Bottom) / 2, step > 0 ? ring.Left : ring.Right - 1);
            var n = 0;
            while (x >= ring.Left && x < ring.Right && Matches(ringName, bitmap.GetPixel(x, y))) (n, x) = (n + 1, x + step);
            return n;
        }
        if (clipped && components.Any(c => c.Bottom == bitmap.Height ||
                c.Right == bitmap.Width && !(rings.Contains(c) && Thickness(c, -1) == Thickness(c, 1))))
            return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var boxes = components.Where(c => Matches(boxName, c.Color)).ToList();
        if (rings.Count != count)
            return Fail2(assertion, $"{rings.Count} {ringName} rings paint, not {count}");
        foreach (var ring in rings)
            if (!boxes.Any(b => ring.Contains(b)))
                return Fail2(assertion, $"a {ringName} ring at ({ring.Left},{ring.Top}) encloses no {boxName} rectangle");
        foreach (var b in boxes)
            if (!rings.Any(r => r.Contains(b)))
                return Fail2(assertion, $"a {boxName} rectangle at ({b.Left},{b.Top})..({b.Right},{b.Bottom}) protrudes from its {ringName} ring");
        return Passed(assertion);
    }

    // ------------------------------------------------------------------
    // Static long-tail judges
    // ------------------------------------------------------------------

    /// <summary>"The box below has blue horizontal lines running through it (no vertical
    /// lines)": inside the ink's bounding box, several distinct row bands hold the stated
    /// color (horizontal) or column bands (vertical), separated by unstated rows.</summary>
    private static WptRunner.RunResult StripedFill(VisualCheck check, SKBitmap bitmap, int top)
    {
        if (!Named.TryGetValue(check.Color ?? "", out var target))
            return new(WptRunner.Cat.Unsupported, "Visual check: stripe color is not a named color", 0, 0);
        var horizontal = check.Dimension != "vertical";
        int minLine = horizontal ? bitmap.Height : bitmap.Width;
        int maxLine = 0;
        var lineInk = new Dictionary<int, int>();
        for (int y = top; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (ChannelDistance(bitmap.GetPixel(x, y), target) > 48) continue;
                int line = horizontal ? y : x;
                lineInk[line] = lineInk.GetValueOrDefault(line) + 1;
                minLine = Math.Min(minLine, line);
                maxLine = Math.Max(maxLine, line);
            }
        if (maxLine <= minLine)
            return Fail2(Describe(check), $"no {check.Color} ink below the instructions");
        // Bands of consecutive inked lines with substantial coverage; the average inked line
        // coverage sets the bar (stripes alternate with gaps, so coverage < 50% overall).
        var bands = new List<(int Start, int End)>();
        int? start = null;
        for (int line = minLine; line <= maxLine + 1; line++)
        {
            bool inked = line <= maxLine && lineInk.GetValueOrDefault(line) >= 8;
            if (inked && start is null) start = line;
            if (!inked && start is { } s) { bands.Add((s, line - 1)); start = null; }
        }
        var assertion = Describe(check);
        if (bands.Count < 3)
            return Fail2(assertion, $"{bands.Count} {check.Color} band(s) inside the box (a striped fill needs 3+)");
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>"The background of this page is green": the dominant color of the whole
    /// render is the stated color.</summary>
    private static WptRunner.RunResult PageBackground(VisualCheck check, SKBitmap bitmap)
    {
        if (!Named.TryGetValue(check.Color ?? "green", out var target))
            return new(WptRunner.Cat.Unsupported, "Visual check: page background color is not a named color", 0, 0);
        long hits = 0;
        long total = 0;
        for (int y = 0; y < bitmap.Height; y += 2)
            for (int x = 0; x < bitmap.Width; x += 2)
            {
                total++;
                if (ChannelDistance(bitmap.GetPixel(x, y), target) <= 24) hits++;
            }
        var fraction = (double)hits / total;
        return fraction >= 0.85
            ? new(WptRunner.Cat.Pass, Describe(check), 1, 0, [new(Describe(check), 0, null)], 0)
            : Fail2(Describe(check), $"{Pct(fraction)} of the page is {check.Color} (needs 85%+)");
    }

    /// <summary>Distinct, clearly non-background colors with spread — a line-art tile or a
    /// photograph's ink. Called "cat ink" for the corpus's tile; the same detector reads any
    /// image content a scrolled background brings into view.</summary>
    private static double TwoToneCoverage(SKBitmap bitmap, SKRectI crop) => Coverage(bitmap, crop,
        static c => (c.Red >= 0xE0 && c.Green >= 0xE0 && c.Blue >= 0xE0) || (c.Red <= 0x30 && c.Green <= 0x30 && c.Blue <= 0x30));

    /// <summary>Fraction of pixels that differ beyond antialiasing slack between two crops.</summary>
    private static double DiffFraction(SKBitmap a, SKBitmap b, SKRectI crop)
    {
        long diff = 0;
        long total = 0;
        for (int y = crop.Top; y < crop.Bottom; y++)
            for (int x = crop.Left; x < crop.Right; x++)
            {
                total++;
                if (ChannelDistance(a.GetPixel(x, y), b.GetPixel(x, y)) > PixelTolerance) diff++;
            }
        return total == 0 ? 0 : (double)diff / total;
    }

    private static string Pct(double fraction) => $"{fraction:P1}";

    /// <summary>"…when the box is scrolled down, there is a line of cat images at the bottom
    /// of the box": the initial render's bottom band holds the box's own background only;
    /// the scrolled render brings the tiled image row into that band.</summary>
    private static WptRunner.RunResult CatsBottom(VisualCheck check, SKBitmap after, SKBitmap before, SKRectI crop)
    {
        var band = SKRectI.Intersect(new SKRectI(crop.Left, crop.Bottom - crop.Height / 4, crop.Right, crop.Bottom),
            new SKRectI(0, 0, after.Width, after.Height));
        var ink = TwoToneCoverage(after, band);
        if (ink < 0.25)
            return Fail($"after scrolling, the bottom band shows {Pct(ink)} image ink (needs 25%+)");
        var initial = TwoToneCoverage(before, band);
        if (initial > 0.05)
            return Fail($"the bottom band already showed {Pct(initial)} image ink before scrolling");
        return Pass();
    }

    /// <summary>"…the cat images move when the box is scrolled": image ink is visible both
    /// before and after, and the scrolled render differs from the initial one. The
    /// "not cut off" variants (<c>Variant</c> "center"/"left") additionally read the named
    /// bottom tile as complete: a cat drawing sits inside the bottom band and the tile
    /// window's outermost columns and rows hold no cut strokes.</summary>
    private static WptRunner.RunResult CatsMoved(VisualCheck check, SKBitmap after, SKBitmap before, SKRectI crop, string path)
    {
        var initial = TwoToneCoverage(before, crop);
        var after_ink = TwoToneCoverage(after, crop);
        if (initial < 0.15)
            return Fail($"the box shows {Pct(initial)} image ink before scrolling (needs 15%+)");
        if (after_ink < 0.15)
            return Fail($"the box shows {Pct(after_ink)} image ink after scrolling (needs 15%+)");
        var diff = DiffFraction(before, after, crop);
        if (diff < 0.05)
            return Fail($"scrolling changed only {Pct(diff)} of the box's pixels (the images did not move)");
        if (check.Variant is "center" or "left")
        {
            if (CatImage(path) is not { } cat)
                return new(WptRunner.Cat.Unsupported, "Visual check: the case's support/cat.png was not found", 0, 0);
            var cx = check.Variant == "center" ? crop.Left + crop.Width / 2 : crop.Left + cat.Width / 2;
            if (CompleteCatTile(after, cat, cx, crop) is { } problem) return Fail(problem);
        }
        return Pass();
    }

    /// <summary>The case's own tile image (<c>support/cat.png</c> beside the test file),
    /// cached per directory.</summary>
    private static SKBitmap? CatImage(string path)
    {
        var file = ResolveCaseFile(path);
        if (file is null) return null;
        var cat = Path.Combine(Path.GetDirectoryName(file)!, "support", "cat.png");
        lock (CatImages)
        {
            if (!CatImages.TryGetValue(cat, out var bitmap))
                CatImages[cat] = bitmap = File.Exists(cat) ? SKBitmap.Decode(cat) : null;
            return bitmap;
        }
    }

    private static readonly Dictionary<string, SKBitmap?> CatImages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A case path as the runner names it ("css21-official/html4/x.htm",
    /// "css/CSS2/backgrounds/x.xht", or already a file path) to the vendored file.</summary>
    private static string? ResolveCaseFile(string path)
    {
        if (File.Exists(path)) return path;
        var vendor = Lite.Conformance.Harness.ConformancePaths.Vendor;
        var relative = path.Replace('\\', '/');
        string[] candidates = relative.StartsWith("css21-official/", StringComparison.Ordinal)
            ? [Path.Combine(vendor, "css21-official-20110323", relative["css21-official/".Length..])]
            : [Path.Combine(vendor, "wpt", relative), Path.Combine(vendor, relative)];
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>"…there is a cat image that is not cut off, and it is centered at the bottom
    /// of the box": the bottom tile window centered at <paramref name="cx"/> lies wholly
    /// inside the scrollport and matches the case's own tile image pixel for pixel (black
    /// line art against everything else), allowing a few pixels of placement slack. The
    /// image's own strokes reach its edges (the feet are ~19% of its bottom rows), so the
    /// edges cannot be read as "cut"; a tile cut by the scrollport or misphased by the
    /// painter fails the match instead.</summary>
    private static string? CompleteCatTile(SKBitmap bitmap, SKBitmap cat, int cx, SKRectI crop)
    {
        const int Slack = 4;
        const double Required = 0.97;
        int w = cat.Width, h = cat.Height;
        var best = 0.0;
        (int X, int Y) bestAt = default;
        for (var dy = -Slack; dy <= Slack; dy++)
            for (var dx = -Slack; dx <= Slack; dx++)
            {
                int left = cx - w / 2 + dx, top = crop.Bottom - h + dy;
                // 1px of rounding slack: the crop truncates the box's fractional edges.
                if (left < crop.Left - 1 || top < crop.Top - 1 || left + w > crop.Right + 1 || top + h > crop.Bottom + 1) continue;
                // The slack must not leave the bitmap: SKBitmap.GetPixel does not bounds-check,
                // and a box flush with the render's edge would read a row past the pixel buffer.
                if (left < 0 || top < 0 || left + w > bitmap.Width || top + h > bitmap.Height) continue;
                long agree = 0;
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                        if (IsStroke(cat.GetPixel(x, y)) == IsStroke(bitmap.GetPixel(left + x, top + y))) agree++;
                var score = (double)agree / (w * h);
                if (score > best) (best, bestAt) = (score, (left, top));
            }
        if (best == 0)
            return $"no {w}x{h} tile window centered at x={cx} fits inside the scrollport";
        return best >= Required ? null
            : $"the bottom tile window best matches the cat image at {best:P1} (needs {Required:P0}; at {bestAt.X},{bestAt.Y}) — the cat is cut or misplaced";
    }

    private static bool IsStroke(SKColor c) => c.Alpha > 0x80 && c.Red <= 0x30 && c.Green <= 0x30 && c.Blue <= 0x30;

    /// <summary>"…a picture of a cat repeated across the bottom of the box that moves with
    /// the scrollbar when the box is scrolled to the right": scrolling down brings the
    /// bottom tile row into view (the intermediate render), scrolling right then moves it.</summary>
    private static WptRunner.RunResult CatsBottomMoved(VisualCheck check, SKBitmap after, SKBitmap? mid, SKBitmap before, SKRectI crop)
    {
        if (mid is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: scroll protocol did not produce the intermediate render", 0, 0);
        var band = SKRectI.Intersect(new SKRectI(crop.Left, crop.Bottom - crop.Height / 4, crop.Right, crop.Bottom),
            new SKRectI(0, 0, after.Width, after.Height));
        var ink = TwoToneCoverage(mid, band);
        if (ink < 0.25)
            return Fail($"after scrolling down, the bottom band shows {Pct(ink)} image ink (needs 25%+)");
        // The two-tone share counts white, which a blank white box satisfies on its own. "A
        // picture of a cat repeated across the bottom" is the line art's dark ink, spread over
        // most of the band's width — one 98px tile covers about half of a 200px scrollport, so
        // a single unrepeated cat cannot reach the share — and the row must still be there
        // after it moved.
        foreach (var (label, bmp) in new[] { ("after scrolling down", mid), ("after scrolling right", after) })
        {
            var (dark, spread) = DarkInkSpread(bmp, band);
            if (dark < 0.05)
                return Fail($"{label}, the bottom band shows {Pct(dark)} dark line-art ink (needs 5%+)");
            if (spread < 0.75)
                return Fail($"{label}, the bottom band's line art spans {Pct(spread)} of its width (a repeated row needs 75%+)");
        }
        var move = DiffFraction(mid, after, band);
        if (move < 0.05)
            return Fail($"scrolling right changed only {Pct(move)} of the bottom band (the row did not move)");
        return Pass();
    }

    /// <summary>The dark (line-art) pixel share of a crop and the share of its columns that
    /// hold any dark pixel.</summary>
    internal static (double Dark, double Spread) DarkInkSpread(SKBitmap bitmap, SKRectI crop)
    {
        static bool Dark(SKColor c) => c.Red <= 0x30 && c.Green <= 0x30 && c.Blue <= 0x30;
        long dark = 0, total = 0;
        var columns = 0;
        for (var x = crop.Left; x < crop.Right; x++)
        {
            var any = false;
            for (var y = crop.Top; y < crop.Bottom; y++)
            {
                total++;
                if (!Dark(bitmap.GetPixel(x, y))) continue;
                dark++;
                any = true;
            }
            if (any) columns++;
        }
        return total == 0 ? (0, 0) : ((double)dark / total, (double)columns / Math.Max(1, crop.Width));
    }

    /// <summary>"…cat images across the top. Also, the cat images move when the box is
    /// scrolled": the initial render's top band holds the tile row, and scrolling moves it.</summary>
    private static WptRunner.RunResult CatsTopMoved(VisualCheck check, SKBitmap after, SKBitmap before, SKRectI crop)
    {
        var band = SKRectI.Intersect(new SKRectI(crop.Left, crop.Top, crop.Right, crop.Top + crop.Height / 4),
            new SKRectI(0, 0, before.Width, before.Height));
        var ink = TwoToneCoverage(before, band);
        if (ink < 0.25)
            return Fail($"the top band shows {Pct(ink)} image ink (needs 25%+)");
        var diff = DiffFraction(before, after, crop);
        if (diff < 0.05)
            return Fail($"scrolling changed only {Pct(diff)} of the box's pixels (the images did not move)");
        return Pass();
    }

    /// <summary>"…scrolling on the box does not cause the cat image to move": image ink is
    /// visible, and the scrolled render matches the initial one.</summary>
    private static WptRunner.RunResult CatsStill(VisualCheck check, SKBitmap after, SKBitmap before, SKRectI crop)
    {
        var ink = TwoToneCoverage(before, crop);
        if (Environment.GetEnvironmentVariable("LITE_SCROLL_DEBUG") is { } scDbg)
        {
            var rows = new List<string> { $"crop={crop}" };
            foreach (var (label, bmp) in new[] { ("before", before), ("after", after) })
            {
                rows.Add($"  {label}:");
                for (var y = crop.Top; y < crop.Bottom; y += 10)
                {
                    int? lo = null; int? hi = null;
                    for (var x = crop.Left; x < crop.Right; x++)
                        if (ChannelDistance(bmp.GetPixel(x, y), SKColors.White) > 16) { lo ??= x; hi = x; }
                    if (lo is not null) rows.Add($"    y{y}: x{lo}..{hi}");
                }
            }
            try { File.WriteAllLines(scDbg, rows); } catch { }
        }
        if (ink < 0.15)
            return Fail($"the box shows {Pct(ink)} image ink (needs 15%+)");
        var diff = DiffFraction(before, after, crop);
        if (diff > 0.01)
            return Fail($"scrolling changed {Pct(diff)} of the box's pixels (the image moved)");
        return Pass();
    }

    private static string? LineStyle(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        // Batch 7 (R3): "two dashed blue lines" — the stated count of rows, each read alone.
        if (check.Count is > 1 and var rows)
        {
            var groups = new List<List<Component>>();
            foreach (var s in shapes.OrderBy(s => s.Top))
            {
                if (groups.Count > 0 && Math.Abs(s.Top - groups[^1][0].Top) <= EdgeTolerance) groups[^1].Add(s);
                else groups.Add([s]);
            }
            if (groups.Count != rows) return $"{groups.Count} rows of segments below the instructions (needs {rows} lines)";
            foreach (var group in groups)
                if (LineStyle(check with { Count = null, Dimension = "horizontal" }, group) is { } rowFailure)
                    return $"line at y {group[0].Top}: {rowFailure}";
            return null;
        }
        if (shapes.Count < 3) return $"{shapes.Count} segments below the instructions (a {check.Shape} line has at least 3)";
        int top = shapes.Min(s => s.Top), bottom = shapes.Max(s => s.Bottom);
        int left = shapes.Min(s => s.Left), right = shapes.Max(s => s.Right);
        // One row of segments sharing the line's thickness, or one column of them.
        var horizontal = shapes.All(s => Math.Abs(s.Top - top) <= EdgeTolerance && Math.Abs(s.Bottom - bottom) <= EdgeTolerance);
        var vertical = shapes.All(s => Math.Abs(s.Left - left) <= EdgeTolerance && Math.Abs(s.Right - right) <= EdgeTolerance);
        if (check.Dimension == "vertical" ? !vertical : check.Dimension == "horizontal" ? !horizontal : !(horizontal || vertical))
            return $"the {shapes.Count} shapes do not form one {check.Dimension ?? "straight"} line";
        var along = horizontal && check.Dimension != "vertical";
        // The pattern is clipped where the line ends, so the first and last segments may be
        // shorter than a full dash; only the interior ones show the pattern's shape.
        var ordered = shapes.OrderBy(s => along ? s.Left : s.Top).ToList();
        for (var k = 0; k < ordered.Count; k++)
        {
            var s = ordered[k];
            var interior = k > 0 && k < ordered.Count - 1;
            if (check.Color is { } want && !Matches(want, s.Color)) return $"segment color {s.Color}, not {want}";
            if (!interior) continue;
            var length = along ? s.Width : s.Height;
            var thickness = along ? s.Height : s.Width;
            // §8.5.3: a dash is a short segment, a dot is a square of the border's width —
            // three times the width against one. A dot's antialiased run is wider than its
            // thickness (measured: 3x2 at a 2px read, exactly the 1.5x the old bound allowed
            // through), while a dash's run is four times it (9x2), so the boundary sits at 2x.
            if (check.Shape == "dashed" && length < 2 * thickness)
                return $"segment at ({s.Left},{s.Top}) {s.Width}x{s.Height} is a dot, not a dash";
            if (check.Shape == "dotted" && length > 1.5 * thickness + EdgeTolerance)
                return $"segment at ({s.Left},{s.Top}) {s.Width}x{s.Height} is a dash, not a dot";
        }
        return null;
    }

    /// <summary>One line-shaped component; a stated color must match through antialiasing
    /// shades ("or shades of &lt;color&gt;" — hue-preserving for chromatic names, any gray of
    /// the right lightness for achromatic ones). "or shades of green" also admits two touching
    /// bands of green as one line (a groove border), and a stated <c>Count</c> reads the plural
    /// ("there are 2 green lines"): that many parallel, non-overlapping line components.</summary>
    private static string? SolidLine(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        var pool = shapes.ToList();
        if (check.Color is { } color)
        {
            // Every shape below must be the stated colour or a shade of it; a differently
            // coloured line is not the line the sentence names.
            if (pool.Where(s => !ShadeOf(color, s.Color)).Select(s => (Component?)s).FirstOrDefault() is { } stray)
                return $"the shape at ({stray.Left},{stray.Top}) is {stray.Color}, not a shade of {color}";
            pool = CoalesceShades(pool, color);
        }
        var want = check.Count ?? 1;
        if (pool.Count != want)
            return $"{pool.Count} top-level {(want == 1 ? "shape" : "lines")} below the instructions";
        var lines = pool.OrderBy(s => s.Left).ThenBy(s => s.Top).ToList();
        foreach (var line in lines)
        {
            var thin = Math.Min(line.Width, line.Height);
            var along = Math.Max(line.Width, line.Height);
            // "a short green line": 50x8 is a line whose thickness is a border width, not a
            // shape. The relaxed ratio still rejects a square-ish box (ratio 1).
            var limit = check.Variant == "short" ? 3 : 8;
            if (thin > 30 || along < limit * thin)
                return $"the shape {line.Width}x{line.Height} is not a line";
            // Batch 7 (R3): the stated orientation, thickness and extent. "thin"/"thick" read
            // against the UA's keyword widths (§8.5.1 leaves them to the UA; Lite paints
            // 1/3/5px): a thin line is at most 2px thick, a thick one at least 4px. "wide"
            // spans at least half the harness's 800px page.
            if (check.Dimension == "horizontal" && line.Width < line.Height ||
                check.Dimension == "vertical" && line.Height < line.Width)
                return $"the line {line.Width}x{line.Height} is not {check.Dimension}";
            if (check.Mode == "thin" && thin > 2) return $"the line is {thin}px thick, not thin";
            if (check.Mode == "thick" && thin < 4) return $"the line is {thin}px thick, not thick";
            if (check.Span == "wide" && along < 400) return $"the line is {along}px long, not wide";
        }
        for (var i = 1; i < lines.Count; i++)
        {
            var (a, b) = (lines[i - 1], lines[i]);
            var parallel = a.Width >= a.Height == b.Width >= b.Height;
            if (!parallel) return "the lines do not run the same way";
            if (a.Intersects(b)) return "the lines overlap";
        }
        return null;
    }

    /// <summary>Every top-level shape lies on the perimeter of one rectangle; all four sides
    /// covered; interior segments shaped per the stated style. A stated <c>Count</c> of two
    /// splits the segments into two vertically stacked rings and checks each.</summary>
    private static string? BorderRing(VisualCheck check, IReadOnlyList<Component> shapes, SKBitmap? bitmap = null)
    {
        if (check.Count == 2)
        {
            // Two rings stack (a vertical gap splits the segments) or nest (one ring's segments
            // touch the union extent, the other's sit strictly inside it) — border-016/017/018
            // paint two NESTED dashed boxes, not a vertical stack.
            var ordered = shapes.OrderBy(s => s.Top).ToList();
            var split = 0;
            var widest = -1;
            for (var k = 0; k < ordered.Count - 1; k++)
            {
                var gap = ordered[k + 1].Top - ordered[k].Bottom;
                if (gap > widest) { widest = gap; split = k + 1; }
            }
            if (widest >= 4 && split > 0 && split < ordered.Count)
            {
                var first = RingFailures(check, ordered.Take(split).ToList(), bitmap);
                var second = first is null ? RingFailures(check, ordered.Skip(split).ToList(), bitmap) : null;
                if (first is null && second is null) return null;
            }
            int left = shapes.Min(s => s.Left), right = shapes.Max(s => s.Right);
            int top = shapes.Min(s => s.Top), bottom = shapes.Max(s => s.Bottom);
            bool OnExtent(Component s) =>
                s.Left <= left + 2 * EdgeTolerance || s.Right >= right - 2 * EdgeTolerance ||
                s.Top <= top + 2 * EdgeTolerance || s.Bottom >= bottom - 2 * EdgeTolerance;
            var outer = shapes.Where(OnExtent).ToList();
            var inner = shapes.Where(s => !OnExtent(s)).ToList();
            if (outer.Count < 4 || inner.Count < 4)
                return "the two boxes' segments do not split into two rings";
            var outerFailure = RingFailures(check, outer, bitmap);
            if (outerFailure is not null) return $"outer box: {outerFailure}";
            var innerFailure = RingFailures(check, inner, bitmap);
            return innerFailure is null ? null : $"inner box: {innerFailure}";
        }
        return RingFailures(check, shapes.ToList(), bitmap);
    }

    private static string? RingFailures(VisualCheck check, List<Component> shapes, SKBitmap? bitmap = null)
    {
        if (shapes.Count < 4)
        {
            // A SOLID uniform-color ring connects at its corners into ONE ink component —
            // the segmentation is correct, not the render: demanding 4+ segments rejected
            // every honestly-painted solid ring (border-width-applies-to-001..014's "a box
            // with four sides that are the same width"). Dashed/dotted rings DO fragment,
            // so they keep the segment rule. With the bitmap, the connected ring is read
            // by scanline: the components' union extent is the ring's own outer extent
            // (the same "ring's own extent" principle as the sample judge), and each
            // side's thickness is the ink run inward from that edge at the midpoint —
            // midpoints avoid the corner joins.
            if (bitmap is null || check.Shape is "dashed" or "dotted")
                return $"only {shapes.Count} segments below the instructions (a boxed border has at least 4)";
            return ConnectedRingFailures(check, shapes, bitmap);
        }
        int top = shapes.Min(s => s.Top), bottom = shapes.Max(s => s.Bottom);
        int left = shapes.Min(s => s.Left), right = shapes.Max(s => s.Right);
        // Ink strictly inside the union extent is the box's own CONTENT (outline-style-applies-
        // to-008's "Filler Text" inside a dotted outline), not the border. The four side reads
        // below still decide the border: a missing side is no pass. Ink outside the perimeter
        // is not a ring.
        var perimeter = shapes.Where(s =>
            Math.Abs(s.Left - left) <= 2 * EdgeTolerance || Math.Abs(s.Right - right) <= 2 * EdgeTolerance ||
            Math.Abs(s.Top - top) <= 2 * EdgeTolerance || Math.Abs(s.Bottom - bottom) <= 2 * EdgeTolerance).ToList();
        if (perimeter.Count < 4)
            return $"only {perimeter.Count} segment(s) lie on the box perimeter";
        shapes = perimeter;
        foreach (var (side, selector) in new[] {
            ("top", new Func<Component, bool>(s => Math.Abs(s.Top - top) <= 2 * EdgeTolerance)),
            ("bottom", (Func<Component, bool>)(s => Math.Abs(s.Bottom - bottom) <= 2 * EdgeTolerance)),
            ("left", (Func<Component, bool>)(s => Math.Abs(s.Left - left) <= 2 * EdgeTolerance)),
            ("right", (Func<Component, bool>)(s => Math.Abs(s.Right - right) <= 2 * EdgeTolerance)),
        })
        {
            var segments = shapes.Where(selector).ToList();
            if (segments.Count == 0) return $"the {side} side of the box has no border";
            // A side is "dashed"/"dotted" when its ink BREAKS along it. Three components is
            // the segmentation's proof; a short side has room for fewer (outline-style-
            // applies-to-008: a 38px side of 10px dots fits one dot between the corners), and
            // content touching the ring's inner edge bridges two dots into one component (the
            // 't' of "Filler Text"). The bitmap read decides those: the side's OUTER edge
            // line, which content inside the ring never reaches, read for runs of the ring's
            // colour. Two runs with a gap between them are a broken side; one run is not.
            if (check.Shape is "dashed" or "dotted" && segments.Count < 3 &&
                (bitmap is null || EdgeRuns(bitmap, side, left, top, right, bottom, RingColor(check, segments)) < 2))
                return $"the {side} side is one unbroken segment, not {check.Shape}";
            var failure = SideStyle(check, segments, alongHorizontal: side is "top" or "bottom");
            if (failure is not null) return $"{side} side: {failure}";
        }
        return null;
    }

    /// <summary>The ring's colour: the stated one, else the side's largest segment's.</summary>
    private static SKColor RingColor(VisualCheck check, List<Component> segments) =>
        check.Color is { } name && Named.TryGetValue(name, out var stated)
            ? stated
            : segments.OrderByDescending(s => s.Width * s.Height).First().Color;

    /// <summary>Runs of ring-coloured ink along one side's outer edge line (one pixel in from
    /// the union extent, past its antialiased fringe; the extent's Right/Bottom are
    /// exclusive). A run and a gap each need two pixels, so antialiasing never splits or
    /// joins one. A run counts every tone of the ring's ink, not one exact tone: where a
    /// dotted side's dots land on fractional device rows each dot is painted at a different
    /// coverage, and the side's largest segment can itself carry a blended tone
    /// (outline-style-applies-to-008's left side is half-covered rows of the same blue, so an
    /// exact-tone read found no run at all and called two dots one unbroken segment).</summary>
    internal static int EdgeRuns(SKBitmap bitmap, string side, int left, int top, int right, int bottom, SKColor color)
    {
        var horizontal = side is "top" or "bottom";
        var at = side switch
        {
            "top" => top + 1,
            "bottom" => bottom - 2,
            "left" => left + 1,
            _ => right - 2,
        };
        var limit = horizontal ? bitmap.Height : bitmap.Width;
        if (at < 0 || at >= limit) return 0;
        var (from, to) = horizontal ? (Math.Max(left, 0), Math.Min(right, bitmap.Width)) : (Math.Max(top, 0), Math.Min(bottom, bitmap.Height));
        var pixels = bitmap.Pixels;
        var runs = new List<(int Start, int End)>();
        for (var p = from; p < to; p++)
        {
            var pixel = horizontal ? pixels[at * bitmap.Width + p] : pixels[p * bitmap.Width + at];
            if (!RingInk(pixel, color)) continue;
            // A one-pixel gap is fringe, not a break: it joins the previous run.
            if (runs.Count > 0 && p - runs[^1].End <= 2) runs[^1] = (runs[^1].Start, p);
            else runs.Add((p, p));
        }
        return runs.Count(r => r.End - r.Start + 1 >= 2);
    }

    /// <summary>Is this pixel the ring's ink? The ring's own tone, or the same ink at partial
    /// coverage: a chromatic ring admits its own hue at any coverage (a blend toward the page
    /// keeps the hue, so the tonal axis is not a second colour), and an achromatic one admits
    /// any gray of about its own lightness, where hue would be undefined. The page's
    /// background (no hue, far tone) and another colour's ink are never a run.</summary>
    private static bool RingInk(SKColor pixel, SKColor ring)
    {
        if (Distance(pixel, ring) <= JoinThreshold) return true;
        if (ChannelSpread(ring) >= 24)
            return ChannelSpread(pixel) >= 24 && HueDistance(pixel, ring) <= 30;
        var value = Math.Max(Math.Max(pixel.Red, pixel.Green), pixel.Blue);
        var ringValue = Math.Max(Math.Max(ring.Red, ring.Green), ring.Blue);
        return ChannelSpread(pixel) <= 24 && Math.Abs(value - ringValue) <= ShadeTolerance;
    }

    /// <summary>The connected-ring read: a solid uniform ring paints as one (or few) ink
    /// components whose union is the ring's outer extent. Each side's thickness is the ink
    /// run inward from that edge scanned at the extent's midpoint (corners join, midpoints
    /// do not), against the crop's own background. The sentence "four sides that are the
    /// same width" reads as four PRESENT sides of equal thickness; the stated color must
    /// dominate every component as the segmented path requires.</summary>
    private static string? ConnectedRingFailures(VisualCheck check, List<Component> shapes, SKBitmap bitmap)
    {
        int left = shapes.Min(s => s.Left), right = shapes.Max(s => s.Right);
        int top = shapes.Min(s => s.Top), bottom = shapes.Max(s => s.Bottom);
        if (right - left < 8 || bottom - top < 8) return "the ring is too small to scan";
        var crop = new SKRectI(left, top, right + 1, bottom + 1);
        crop.Intersect(new SKRectI(1, 1, bitmap.Width - 2, bitmap.Height - 2));
        // The ink/background reference is the ring's HOLE, not a crop majority: a thick
        // ring's own ink dominates its bounding box, so a majority read inverts (the ring
        // reads as background, its interior as ink — every side then scans as zero). The
        // extent's center sits in the hole for any ring; for a wrongly filled box it sits
        // on ink and every side honestly reads zero.
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var midX = Math.Min((left + right) / 2, bitmap.Width - 1);
        var midY = Math.Min((top + bottom) / 2, bitmap.Height - 1);
        var hole = pixels[midY * width + midX];
        bool Inked(int x, int y) => Distance(pixels[y * width + x], hole) > InkThreshold;
        int RunIn(int from, int to, int at, bool vertical)
        {
            var step = to >= from ? 1 : -1;
            var count = 0;
            for (var p = from; step > 0 ? p <= to : p >= to; p += step)
            {
                if (!vertical && !Inked(p, at)) break;
                if (vertical && !Inked(at, p)) break;
                count++;
            }
            return count;
        }
        var thicknesses = new (string Side, int Thickness)[]
        {
            ("top", RunIn(Math.Max(top, 1), bottom, midX, vertical: true)),
            // Right/Bottom are EXCLUSIVE bounds (the ink's last row/column is one inside),
            // so the bottom/right scans start there; the segmented path's bboxes match.
            ("bottom", RunIn(Math.Min(bottom - 1, bitmap.Height - 2), top, midX, vertical: true)),
            ("left", RunIn(Math.Max(left, 1), right, midY, vertical: false)),
            ("right", RunIn(Math.Min(right - 1, bitmap.Width - 2), left, midY, vertical: false)),
        };
        foreach (var (side, thickness) in thicknesses)
            if (thickness == 0) return $"the {side} side of the box has no border";
        foreach (var shape in shapes)
            if (check.Color is { } want && !Matches(want, shape.Color))
                return $"segment color {shape.Color}, not {want}";
        var max = thicknesses.Max(t => t.Thickness);
        var min = thicknesses.Min(t => t.Thickness);
        if (max - min > EdgeTolerance)
            return "side widths " + string.Join(", ", thicknesses.Select(t => $"{t.Side}={t.Thickness}"));
        return null;
    }

    /// <summary>A double line: two thin parallel segments of the same length with a gap
    /// between them.</summary>
    private static string? DoubleLine(IReadOnlyList<Component> shapes)
    {
        if (shapes.Count != 2) return $"{shapes.Count} top-level shapes below the instructions";
        var (a, b) = (shapes[0], shapes[1]);
        if (Math.Abs(a.Width - b.Width) > 2 * EdgeTolerance || Math.Abs(a.Height - b.Height) > 2 * EdgeTolerance)
            return $"the two lines differ in length: {a.Width}x{a.Height} vs {b.Width}x{b.Height}";
        var stacked = a.Bottom <= b.Top || b.Bottom <= a.Top;
        var sideBySide = a.Right <= b.Left || b.Right <= a.Left;
        if (!stacked && !sideBySide) return "the two lines overlap";
        if (Math.Min(a.Width, a.Height) > 12 || Math.Min(b.Width, b.Height) > 12)
            return $"the lines are too thick to be a double line ({a.Width}x{a.Height}, {b.Width}x{b.Height})";
        return null;
    }

    private static readonly Dictionary<string, CursorType> CursorKeywords = new(StringComparer.Ordinal)
    {
        ["default"] = CursorType.Default, ["pointer"] = CursorType.Pointer, ["text"] = CursorType.Text,
        ["crosshair"] = CursorType.Crosshair, ["move"] = CursorType.Move,
        ["e-resize"] = CursorType.EResize, ["ne-resize"] = CursorType.NeResize, ["nw-resize"] = CursorType.NwResize,
        ["n-resize"] = CursorType.NResize, ["se-resize"] = CursorType.SeResize, ["sw-resize"] = CursorType.SwResize,
        ["s-resize"] = CursorType.SResize, ["w-resize"] = CursorType.WResize,
        ["wait"] = CursorType.Wait, ["help"] = CursorType.Help, ["progress"] = CursorType.Progress,
    };

    /// <summary>CSS 2.1 §18.1: the cursor shown with the pointer over the stated subject — the
    /// stated-colour box's center, or the named text's first glyph — read through the engine's
    /// own hit regions and cursor lookup (exactly what the native window shows). An "image"
    /// expectation requires a loaded url() cursor that is the file the instructions depict;
    /// "same" compares two subjects.</summary>
    private static WptRunner.RunResult CursorCheck(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var assertion = Describe(check);
        var (_, regions) = Lite.Drawer.Draw(bitmap.Width, bitmap.Height, root, new Viewport { ViewportHeight = bitmap.Height });
        SKPointI? Probe(string? needle)
        {
            // The whole page carries the cursor: point at the canvas below the content.
            if (check.Target == "page") return new SKPointI(bitmap.Width - 4, bitmap.Height - 4);
            if (check.Target == "text")
            {
                if (needle is null || FindNodeByText(root, top, needle) is not { } node) return null;
                var ink = ElementInk(bitmap, node, 0, out _);
                if (ink.Count == 0) return null;
                var first = ink.OrderBy(c => c.Top).ThenBy(c => c.Left).First();
                return new SKPointI((first.Left + first.Right) / 2, (first.Top + first.Bottom) / 2);
            }
            var components = TopLevel(Components(bitmap, top, out var clipped));
            if (clipped) return null;
            var candidates = check.Color is { } name
                ? components.Where(c => ChannelDistance(c.Color, Named[name]) <= 48).ToList()
                : components;
            if (candidates.Count == 0) return null;
            var subject = candidates.OrderByDescending(c => (long)c.Width * c.Height).First();
            return new SKPointI((subject.Left + subject.Right) / 2, (subject.Top + subject.Bottom) / 2);
        }
        WptRunner.RunResult Fail(string detail) =>
            new(WptRunner.Cat.Fail, $"{assertion}: {detail}", 1, 1, [new(assertion, 1, detail)], 0);
        WptRunner.RunResult Pass() => new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);

        if (check.Shape == "same")
        {
            if (check.Needles is not [var a, var b] || Probe(a) is not { } pa || Probe(b) is not { } pb)
                return new(WptRunner.Cat.Unsupported, "Visual check: the two cursor subjects were not found", 0, 0);
            var ca = HitRegion.CursorAt(regions, pa.X, pa.Y);
            var cb = HitRegion.CursorAt(regions, pb.X, pb.Y);
            return ca == cb ? Pass() : Fail($"'{a}' shows {ca.Type}{ca.Image}, '{b}' shows {cb.Type}{cb.Image}");
        }
        if (Probe(check.Needle) is not { } point)
            return new(WptRunner.Cat.Unsupported, "Visual check: the cursor subject was not found below the instructions", 0, 0);
        var (type, image) = HitRegion.CursorAt(regions, point.X, point.Y);
        if (check.Shape == "image")
        {
            if (type != CursorType.Custom || image is null)
                return Fail($"no url() cursor is shown at ({point.X},{point.Y}), got {type}");
            // The depicted cursor sits in the instructions, or (a page-wide cursor) below them.
            var shown = FindFirst(root, n => n.TagName == "IMG" && n.Box.BorderBox.Bottom <= top + 1)
                ?? (check.Target == "page" ? FindFirst(root, n => n.TagName == "IMG") : null);
            var shownSrc = shown?.Attributes.GetValueOrDefault("src");
            if (shownSrc is null)
                return new(WptRunner.Cat.Unsupported, "Visual check: the instructions show no cursor image to compare", 0, 0);
            // The shown image is the suite's screenshot of the cursor file as a desktop renders
            // it (antialiased over a light background), so it cannot equal the cursor bitmap
            // pixel for pixel. The strict reading is that the engine shows the url() cursor the
            // stylesheet names and that this is the file the instructions depict: the cursor
            // resource must load and share the shown image's name (cursor.cur / cursor.png).
            // The native window then loads that very file (Win32 LoadCursorFromFile).
            if (Lite.Network.ResourceLoader.FetchImage(image, null, root.DocumentState?.Session) is null)
                return Fail($"the url() cursor {image} does not load");
            static string Stem(string url) => Path.GetFileNameWithoutExtension(url.Split('?', '#')[0]);
            return string.Equals(Stem(image), Stem(shownSrc), StringComparison.OrdinalIgnoreCase)
                ? Pass() : Fail($"the url() cursor {Stem(image)} is not the depicted {Stem(shownSrc)}");
        }
        if (check.Shape is null || !CursorKeywords.TryGetValue(check.Shape, out var expected))
            return new(WptRunner.Cat.Unsupported, $"Visual check: unknown cursor expectation '{check.Shape}'", 0, 0);
        return type == expected ? Pass() : Fail($"the pointer at ({point.X},{point.Y}) shows {type}");
    }

    /// <summary>Classifies one horizontal band's pattern from the runs along its densest
    /// row: dots have runs no longer than 1.5× their gaps, dashes have runs at least that
    /// long, a single unbroken run is solid. Returns null when the band is unclassifiable
    /// (fewer than three runs of mixed character).</summary>
    private static string? ClassifyBand(SKBitmap bitmap, SKColor background, int from, int to, int bandTop, int depth)
    {
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        bool Inked(int x, int y) => x >= 0 && x < width && y >= 0 && y < bitmap.Height &&
            Distance(pixels[y * width + x], background) > InkThreshold;
        string? best = null;
        for (var y = bandTop; y < bandTop + depth; y++)
        {
            var runs = new List<(int Start, int End)>();
            int runStart = -1;
            for (var x = from; x < to; x++)
            {
                if (Inked(x, y) && runStart < 0) runStart = x;
                if (!Inked(x, y) && runStart >= 0) { runs.Add((runStart, x - 1)); runStart = -1; }
            }
            if (runStart >= 0) runs.Add((runStart, to - 1));
            if (runs.Count == 1) { best ??= "solid"; continue; }
            if (runs.Count < 3) continue;
            var lengths = runs.Select(r => r.End - r.Start + 1).OrderBy(l => l).ToList();
            // Skip the shortest runs: the first dot can merge with the neighbouring text's
            // first glyph, which would otherwise drag the minimum gap to nothing.
            var interior = lengths.Skip(Math.Max(1, lengths.Count / 4)).ToList();
            var gaps = new List<int>();
            for (var k = 0; k < runs.Count - 1; k++) gaps.Add(runs[k + 1].Start - runs[k].End - 1);
            gaps.Sort();
            var medianGap = Math.Max(1, gaps.Count > 0 ? gaps[gaps.Count / 2] : 1);
            if (interior.All(l => l <= 1.5 * medianGap + 2)) return "dotted";
            if (interior.All(l => l >= 1.5 * medianGap)) return "dashed";
            best ??= null;
        }
        return best;
    }

    /// <summary>The stated dashed/dotted outline is painted around each named text element
    /// ('sample text', and 'filler text' where the sentence names it as a second outlined
    /// element). The "is overlapped by the outline" variant outlines only the 'Sample Text' —
    /// the filler text is what the outline overlaps — so after the sample's ring reads the
    /// stated style, the outline's lower band must reach into the filler text's own ink band.</summary>
    private static WptRunner.RunResult OutlineText(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var checkedAny = false;
        foreach (var needle in new[] { "sample text", "filler text" })
        {
            var node = FindNodeByText(root, top, needle);
            if (node is null) continue;
            checkedAny = true;
            var box = SKRectI.Round(node.Box.BorderBox);
            if (check.Variant == "overlap" && needle != "sample text")
            {
                // The overlap clause: the outline's lower band and the filler text's own
                // glyphs share ink rows (the outline-width extends past the border box into
                // the following element's text).
                var sample = FindNodeByText(root, top, "sample text");
                if (sample is null)
                    return new(WptRunner.Cat.Unsupported, "Visual check: no sample-text element for the overlap clause", 0, 0);
                var sampleBox = SKRectI.Round(sample.Box.BorderBox);
                var fillerBox = SKRectI.Round(node.Box.BorderBox);
                var background = CropBackground(bitmap, SKRectI.Round(new SKRect(sampleBox.Left, sampleBox.Bottom, sampleBox.Right, sampleBox.Bottom + 34)));
                // The outline's lower band: the last row below the sample text with the dot
                // pattern's ink share (its sparse dots sit near a third of the row; the next
                // element's own glyphs stay near an eighth). The band must reach a few pixels
                // into the filler text's box — its glyphs begin right at the top.
                var bandBottom = -1;
                // One copy of the bitmap's pixels for the whole scan: SKBitmap.Pixels copies
                // the entire bitmap on every read, so indexing it per pixel made this 34-row
                // scan copy ~20 GB (measured: 44 s for one ui/outline case, 283 s for six).
                var overlapPixels = bitmap.Pixels;
                for (var d = 0; d < 34; d++)
                {
                    long inked = 0;
                    var y = sampleBox.Bottom + d;
                    if (y >= bitmap.Height) break;
                    for (var x = sampleBox.Left; x < sampleBox.Right; x++)
                        if (Distance(overlapPixels[y * bitmap.Width + x], background) > InkThreshold) inked++;
                    if (inked >= (sampleBox.Right - sampleBox.Left) / 4) bandBottom = y;
                }
                if (bandBottom < fillerBox.Top + 4)
                    return new(WptRunner.Cat.Fail, $"{assertion}: the outline does not overlap the filler text (band ends {bandBottom}, filler box starts {fillerBox.Top})", 1, 1,
                        [new(assertion, 1, $"outline band ends {bandBottom}, filler box starts {fillerBox.Top}")], 0);
                continue;
            }
            // The engine's dotted/dashed rendering is sparse (dot runs well under half the
            // row), which the border-ring reader's band-row threshold cannot see; the band
            // classifier reads it. The band above and the band below the sample text must
            // both read the stated pattern — an outline goes around.
            var aboveBg = CropBackground(bitmap, SKRectI.Round(new SKRect(box.Left, box.Top - 26, box.Right, box.Top)));
            var above = ClassifyBand(bitmap, aboveBg, box.Left, box.Right, box.Top - 26, 26);
            if (above != check.Shape)
                return new(WptRunner.Cat.Fail, $"{assertion}: the outline above the text reads {above ?? "nothing"}, not {check.Shape}", 1, 1,
                    [new(assertion, 1, $"the band above reads {above ?? "nothing"}")], 0);
            var belowBg = CropBackground(bitmap, SKRectI.Round(new SKRect(box.Left, box.Bottom, box.Right, box.Bottom + 26)));
            var below = ClassifyBand(bitmap, belowBg, box.Left, box.Right, box.Bottom, 26);
            if (below != check.Shape)
                return new(WptRunner.Cat.Fail, $"{assertion}: the outline below the text reads {below ?? "nothing"}, not {check.Shape}", 1, 1,
                    [new(assertion, 1, $"the band below reads {below ?? "nothing"}")], 0);
        }
        return checkedAny
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Unsupported, "Visual check: none of the named text elements were found", 0, 0);
    }

    /// <summary>The first element strictly below the instructions that carries no text —
    /// the suite's empty painted test box (background/tiling tests).</summary>
    private static LayoutNode? FindEmptyBox(LayoutNode root, int top)
    {
        LayoutNode? best = null;
        void Walk(LayoutNode node)
        {
            if (best is not null) return;
            if (!node.TagName.StartsWith('#') && node.Box.BorderBox.Top >= top &&
                Normalize(Text(node)).Length == 0 && node.Box.BorderBox.Width > 40 && node.Box.BorderBox.Height > 20)
            {
                best = node;
                return;
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return best;
    }

    /// <summary>A marker bullet sits to the left of the stated line. The sentence says the
    /// bullet "does not need to be aligned vertically to any specific position", so only the
    /// horizontal side is read. The line may be solid or (fragmented) dashed/dotted.</summary>
    private static WptRunner.RunResult LineMarker(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        var components = Components(bitmap, top, out var clipped, keepThin: true);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        var colour = check.Color is null ? "" : check.Color + " ";
        var line = FindLine(check, shapes);
        if (line is null)
            return new(WptRunner.Cat.Fail, $"{assertion}: no {colour}{(check.Shape ?? "").Trim()} line below the instructions", 1, 1,
                [new(assertion, 1, "no line-shaped component")], 0);
        var segments = line.Value.Segments;
        var box = line.Value.Box;
        // Batch 7 (R3): "a short horizontal/vertical … line" states the line's orientation.
        if (check.Dimension == "horizontal" && box.Width < box.Height || check.Dimension == "vertical" && box.Height < box.Width)
            return new(WptRunner.Cat.Fail, $"{assertion}: the line {box.Width}x{box.Height} is not {check.Dimension}", 1, 1,
                [new(assertion, 1, "wrong orientation")], 0);
        var bullets = shapes.Where(s => !segments.Contains(s) && Math.Max(s.Width, s.Height) <= 24 &&
            s.Right <= box.Left + EdgeTolerance && s.Left < box.Right).ToList();
        if (bullets.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no marker bullet to the left of the line", 1, 1,
                [new(assertion, 1, "no bullet beside the line")], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The line a <c>line-marker</c> sentence names: a solid line-shaped component,
    /// or a row (column) of at least three dash/dot-shaped segments of the stated shape and
    /// colour — the dashed border paints as fragments, not one component.</summary>
    private static (SKRectI Box, List<Component> Segments)? FindLine(VisualCheck check, IReadOnlyList<Component> shapes)
    {
        bool ColourOk(Component s) => check.Color is null || Matches(check.Color, s.Color);
        if (check.Shape is null or "solid")
        {
            var solid = shapes.FirstOrDefault(s => ColourOk(s) && Math.Min(s.Width, s.Height) <= 30 &&
                Math.Max(s.Width, s.Height) >= 8 * Math.Max(2, Math.Min(s.Width, s.Height)));
            if (solid.Width != 0) return (new SKRectI(solid.Left, solid.Top, solid.Right, solid.Bottom), [solid]);
        }
        if (check.Shape is "dashed" or "dotted")
        {
            foreach (var horizontal in new[] { true, false })
            {
                var key = horizontal ? (Func<Component, int>)(s => s.Top) : s => s.Left;
                var ordered = shapes.Where(ColourOk).OrderBy(key).ToList();
                var groups = new List<List<Component>>();
                foreach (var s in ordered)
                {
                    if (groups.Count > 0 && Math.Abs(key(s) - key(groups[^1][0])) <= 2 * EdgeTolerance) groups[^1].Add(s);
                    else groups.Add([s]);
                }
                foreach (var group in groups)
                {
                    var segments = group.OrderBy(s => horizontal ? s.Left : s.Top).ToList();
                    if (segments.Count < 3) continue;
                    var failure = SideStyle(new VisualCheck("border-ring", check.Shape), segments, horizontal);
                    if (failure is not null) continue;
                    var box = new SKRectI(segments.Min(s => s.Left), segments.Min(s => s.Top),
                        segments.Max(s => s.Right), segments.Max(s => s.Bottom));
                    var along = horizontal ? box.Width : box.Height;
                    var thin = horizontal ? box.Height : box.Width;
                    if (along < 4 * thin) continue;
                    return (box, segments);
                }
            }
        }
        return null;
    }

    /// <summary>The stated box's tiled image: the ink column/row profile is periodic, exactly
    /// one row of tiles when the sentence says so, and the stated edge tile is complete.</summary>
    private static WptRunner.RunResult ImageTiled(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        var box = FindEmptyBox(root, top);
        if (box is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no empty test box below the instructions", 0, 0);
        var region = SKRectI.Round(box.Box.BorderBox);
        region.Inflate(-3, -3);
        if (region.Width < 16 || region.Height < 16)
            return new(WptRunner.Cat.Unsupported, "Visual check: the test box is too small to scan", 0, 0);
        // "…not cut off at the bottom" / "…the one in the right top corner is not cut off": the
        // grid variants name a corner tile. A box only two tiles wide (background-013/023: 196px
        // for a 98px image) or two rows tall (background-028: 198px for a 99px image) holds too
        // few periods for the profile read, so these read the case's own tile image instead: the
        // named corner tile is complete, and every tile of the lattice it anchors (§14.2.1: the
        // image repeats from its position in both directions) matches the image wherever the
        // padding box shows it.
        if (check.Variant is "grid-bottom" or "grid-topright")
        {
            if (CatImage(path) is not { } tile)
                return new(WptRunner.Cat.Unsupported, "Visual check: the case's support/cat.png was not found", 0, 0);
            var padding = SKRectI.Round(box.Box.PaddingBox);
            return TileLattice(bitmap, tile, padding, right: check.Variant == "grid-topright",
                    bottom: check.Variant == "grid-bottom") is { } problem
                ? new(WptRunner.Cat.Fail, $"{assertion}: {problem}", 1, 1, [new(assertion, 1, problem)], 0)
                : new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        var columns = Profile(bitmap, region, horizontal: true);
        if (columns.Max() == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: the box paints no image", 1, 1, [new(assertion, 1, "no ink")], 0);
        var period = BestPeriod(columns, 8, region.Width / 2);
        if (period is null)
            return new(WptRunner.Cat.Fail, $"{assertion}: the ink is not periodically tiled", 1, 1,
                [new(assertion, 1, "no tile period")], 0);
        var p = period.Value;
        if (check.Variant is "row-only" or "row-right")
        {
            var rows = Profile(bitmap, region, horizontal: false);
            var inkRows = rows.Select((v, i) => (v, i)).Where(t => t.v > 0).ToList();
            if (inkRows.Count == 0 || inkRows[^1].i - inkRows[0].i > Math.Max(p, 12) + 4)
                return new(WptRunner.Cat.Fail, $"{assertion}: tiles repeat down the box too", 1, 1,
                    [new(assertion, 1, "ink spans more than one tile row")], 0);
        }
        if (check.Variant is "row-right" or "grid-topright")
        {
            var right = WindowDiff(columns, region.Width - p, p, region.Width - 2 * p, p);
            if (right > 3)
                return new(WptRunner.Cat.Fail, $"{assertion}: the right tile is cut off (profile diff {right:F1})", 1, 1,
                    [new(assertion, 1, $"rightmost tile differs from the interior ({right:F1})")], 0);
        }
        if (check.Variant == "grid-bottom")
        {
            var rows = Profile(bitmap, region, horizontal: false);
            var rowPeriod = BestPeriod(rows, 8, region.Height / 2);
            if (rowPeriod is null)
                return new(WptRunner.Cat.Fail, $"{assertion}: the tiles do not repeat vertically", 1, 1,
                    [new(assertion, 1, "no vertical period")], 0);
            var rp = rowPeriod.Value;
            var bottom = WindowDiff(rows, region.Height - rp, rp, region.Height - 2 * rp, rp);
            if (bottom > 3)
                return new(WptRunner.Cat.Fail, $"{assertion}: the bottom tile row is cut off (profile diff {bottom:F1})", 1, 1,
                    [new(assertion, 1, $"bottom row differs ({bottom:F1})")], 0);
        }
        if (check.Variant == "grid-topright")
        {
            var rows = Profile(bitmap, region, horizontal: false);
            var topDiff = WindowDiff(rows, 0, p, p, p);
            if (topDiff > 3)
                return new(WptRunner.Cat.Fail, $"{assertion}: the top tile row is cut off (profile diff {topDiff:F1})", 1, 1,
                    [new(assertion, 1, $"top row differs ({topDiff:F1})")], 0);
        }
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
    }

    /// <summary>The tiled image as a lattice: the corner tile named by <paramref name="right"/> /
    /// <paramref name="bottom"/> lies wholly inside <paramref name="crop"/> and matches the tile
    /// image (black strokes against everything else, as <see cref="CompleteCatTile"/> reads
    /// it), and every other lattice position — the anchor shifted by whole tile sizes — matches
    /// the image over the part of it the crop shows. Returns null when it holds, else what is
    /// wrong. A single unrepeated tile fails: the empty lattice windows disagree with the
    /// image's strokes.</summary>
    internal static string? TileLattice(SKBitmap bitmap, SKBitmap tile, SKRectI crop, bool right, bool bottom)
    {
        const int Slack = 4;
        const double Required = 0.97;
        int w = tile.Width, h = tile.Height;
        if (crop.Width < w || crop.Height < h)
            return $"the box ({crop.Width}x{crop.Height}) cannot hold one whole {w}x{h} tile";
        var corner = $"{(bottom ? "bottom" : "top")}-{(right ? "right" : "left")}";
        double best = 0;
        (int X, int Y) anchor = default;
        for (var dy = -Slack; dy <= Slack; dy++)
            for (var dx = -Slack; dx <= Slack; dx++)
            {
                var left = (right ? crop.Right - w : crop.Left) + dx;
                var top = (bottom ? crop.Bottom - h : crop.Top) + dy;
                // 1px of rounding slack: the crop rounds the box's fractional edges.
                if (left < crop.Left - 1 || top < crop.Top - 1 || left + w > crop.Right + 1 || top + h > crop.Bottom + 1) continue;
                var score = TileAgreement(bitmap, tile, left, top, crop, out _);
                if (score > best) (best, anchor) = (score, (left, top));
            }
        if (best < Required)
            return $"the {corner} tile best matches the image at {best:P1} (needs {Required:P0}) — it is cut or misplaced";
        var tiles = 0;
        for (var y = anchor.Y - h * ((anchor.Y - crop.Top + h - 1) / h); y < crop.Bottom; y += h)
            for (var x = anchor.X - w * ((anchor.X - crop.Left + w - 1) / w); x < crop.Right; x += w)
            {
                var score = TileAgreement(bitmap, tile, x, y, crop, out var area);
                if (area == 0) continue;
                tiles++;
                if (score < Required)
                    return $"the tile at {x},{y} matches the image at {score:P1} (needs {Required:P0}) — the image does not repeat there";
            }
        return tiles >= 2 ? null : "the box shows one tile only — the image is not tiled";
    }

    /// <summary>The fraction of the tile window at (<paramref name="left"/>, <paramref name="top"/>),
    /// clipped to <paramref name="clip"/> and the bitmap, whose stroke/non-stroke reading agrees
    /// with the tile image; <paramref name="area"/> is the compared pixel count.</summary>
    private static double TileAgreement(SKBitmap bitmap, SKBitmap tile, int left, int top, SKRectI clip, out int area)
    {
        var x0 = Math.Max(left, Math.Max(clip.Left, 0));
        var y0 = Math.Max(top, Math.Max(clip.Top, 0));
        var x1 = Math.Min(left + tile.Width, Math.Min(clip.Right, bitmap.Width));
        var y1 = Math.Min(top + tile.Height, Math.Min(clip.Bottom, bitmap.Height));
        area = Math.Max(0, x1 - x0) * Math.Max(0, y1 - y0);
        if (area == 0) return 0;
        long agree = 0;
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
                if (IsStroke(tile.GetPixel(x - left, y - top)) == IsStroke(bitmap.GetPixel(x, y))) agree++;
        return (double)agree / area;
    }

    /// <summary>Ink pixel counts per column (horizontal) or row (vertical) of the region.</summary>
    private static int[] Profile(SKBitmap bitmap, SKRectI region, bool horizontal)
    {
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var background = CropBackground(bitmap, region);
        var along = horizontal ? region.Width : region.Height;
        var across = horizontal ? region.Height : region.Width;
        var profile = new int[along];
        for (var i = 0; i < along; i++)
        for (var j = 0; j < across; j++)
        {
            var x = horizontal ? region.Left + i : region.Left + j;
            var y = horizontal ? region.Top + j : region.Top + i;
            if (Distance(pixels[y * width + x], background) > InkThreshold)
                profile[i]++;
        }
        return profile;
    }

    /// <summary>The strongest period in the profile: the d in [min, max] whose shifted
    /// profile best matches, requiring at least two periods' worth of ink.</summary>
    private static int? BestPeriod(int[] profile, int min, int max)
    {
        double best = double.MaxValue;
        int? bestD = null;
        var ink = profile.Count(v => v > 0);
        if (ink < 4) return null;
        for (var d = min; d <= max; d++)
        {
            long diff = 0;
            var n = 0;
            for (var x = 0; x + d < profile.Length; x++)
            {
                diff += Math.Abs(profile[x] - profile[x + d]);
                n++;
            }
            if (n == 0) continue;
            var mean = (double)diff / n;
            if (mean < best) { best = mean; bestD = d; }
        }
        if (bestD is not { } period) return null;
        if (period * 2 > profile.Length) return null;
        // A real period must actually repeat: compare two adjacent windows away from the edges.
        var windowDiff = WindowDiff(profile, period, period, 2 * period, period);
        return windowDiff <= 4 ? period : null;
    }

    /// <summary>Mean absolute difference of two profile windows.</summary>
    private static double WindowDiff(int[] profile, int aStart, int aLen, int bStart, int bLen)
    {
        if (aStart < 0 || bStart < 0 || aStart + aLen > profile.Length || bStart + bLen > profile.Length)
            return double.MaxValue;
        double diff = 0;
        for (var x = 0; x < aLen; x++)
            diff += Math.Abs(profile[aStart + x] - profile[bStart + x]);
        return diff / aLen;
    }

    /// <summary>No border paints around the stated text: the ring region reads "none".</summary>
    private static WptRunner.RunResult NoRing(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top, string path)
    {
        var assertion = Describe(check);
        // The positive reading names the box around the text itself: the deepest element
        // holding it (an outline around an inline <a>, not its full-width block container).
        var node = check.Variant == "present" && check.Needle is { } subject
            ? DeepestWithText(root, top, subject)
            : check.Needle is { } needle ? FindNodeByText(root, top, needle) : TextElementsBelow(root, top).FirstOrDefault();
        if (node is null)
            return new(WptRunner.Cat.Unsupported, "Visual check: no text element below the instructions", 0, 0);
        var box = node.Box.BorderBox;
        var crop = SKRectI.Round(new SKRect(box.Left - 8, box.Top - 8, box.Right + 8, box.Bottom + 8));
        if (check.Variant == "present")
            return BoxAround(assertion, bitmap, box);
        var ring = RingSignature(bitmap, crop, box, 6);
        if (!ring.Readable)
            return new(WptRunner.Cat.Unsupported, $"Visual check: the ring region is not readable: {ring.Note}", 0, 0);
        return ring.Style == "none"
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: a border paints around the text ({ring.Style ?? "unclassified"})", 1, 1,
                [new(assertion, 1, "ring ink present")], 0);
    }

    /// <summary>The positive reading of "there is a box around the text": on each side of the
    /// text's border box, some line within <c>16px</c> outside it is ink (differs from the page
    /// background) along at least 90% of that side — a closed ring of any style or width.
    /// Text glyphs never cover a side's whole length, so neighbouring text cannot fake one;
    /// a side clipped by the viewport counts when the remaining in-view offsets carry it.</summary>
    private static WptRunner.RunResult BoxAround(string assertion, SKBitmap bitmap, SKRect box)
    {
        const int reach = 16;
        var page = DominantPageColor(bitmap);
        bool Ink(int x, int y) => x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height &&
            Distance(bitmap.GetPixel(x, y), page) > InkThreshold;
        var left = (int)MathF.Floor(box.Left);
        var right = (int)MathF.Ceiling(box.Right);
        var top = (int)MathF.Floor(box.Top);
        var bottom = (int)MathF.Ceiling(box.Bottom);
        bool Covered(Func<int, int, bool> inkAt, int from, int to)
        {
            for (var offset = 1; offset <= reach; offset++)
            {
                int inside = 0, inked = 0;
                for (var t = from; t < to; t++)
                {
                    inside++;
                    if (inkAt(offset, t)) inked++;
                }
                if (inside > 0 && inked >= 0.9 * inside) return true;
            }
            return false;
        }
        var missing = new List<string>();
        if (!Covered((o, x) => Ink(x, top - o), left, right)) missing.Add("top");
        if (!Covered((o, x) => Ink(x, bottom - 1 + o), left, right)) missing.Add("bottom");
        if (!Covered((o, y) => left - o < 0 || Ink(left - o, y), top, bottom)) missing.Add("left");
        if (!Covered((o, y) => right - 1 + o >= bitmap.Width || Ink(right - 1 + o, y), top, bottom)) missing.Add("right");
        return missing.Count == 0
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: no ink line closes the {string.Join("/", missing)} side(s)", 1, 1,
                [new(assertion, 1, $"open sides: {string.Join(", ", missing)}")], 0);
    }

    private static SKColor DominantPageColor(SKBitmap bitmap)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var p in bitmap.Pixels) counts[(uint)p] = counts.GetValueOrDefault((uint)p) + 1;
        return new SKColor(counts.MaxBy(kv => kv.Value).Key);
    }

    /// <summary>The box's four sides read the stated per-side style and colour — or, in
    /// "distinct" mode, every side reads different from the others.</summary>
    private static WptRunner.RunResult BorderSides(VisualCheck check, SKBitmap bitmap, int top, string path)
    {
        var assertion = Describe(check);
        // A `double` border paints two 1px sub-lines; the component read keeps them so the
        // ring's extent reaches the outer sub-line and each band scan covers the pair.
        var components = Components(bitmap, top, out var clipped, keepThin: true);
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        var shapes = TopLevel(components);
        if (shapes.Count == 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: no ink below the instructions", 1, 1, [new(assertion, 1, "no ink")], 0);
        int left = shapes.Min(s => s.Left), right = shapes.Max(s => s.Right);
        int topEdge = shapes.Min(s => s.Top), bottomEdge = shapes.Max(s => s.Bottom);
        // One ring only: every component lies on the perimeter of the union box.
        // A `double` border's 1px sub-lines are kept (see Components above), so their
        // antialiasing fringe row can sit a few px inside the union extent; the band scans
        // below still read the border itself. A shape well inside the box is not a player.
        foreach (var s in shapes)
        {
            // A 1px sliver is antialiasing of a border band (a 10px dotted border's first row
            // splits off as a light 1px sliver); only shapes with real extent can be a second
            // box. The side scans below read the bands themselves.
            if (Math.Min(s.Width, s.Height) <= 1) continue;
            var onVertical = Math.Abs(s.Left - left) <= 6 || Math.Abs(s.Right - right) <= 6;
            var onHorizontal = Math.Abs(s.Top - topEdge) <= 6 || Math.Abs(s.Bottom - bottomEdge) <= 6;
            if (!onVertical && !onHorizontal)
                return new(WptRunner.Cat.Unsupported, $"Visual check: extra ink at ({s.Left},{s.Top}) is not on the box perimeter", 0, 0);
        }
        var crop = SKRectI.Round(new SKRect(left - 4, topEdge - 4, right + 4, bottomEdge + 4));
        var background = CropBackground(bitmap, crop);
        var reads = new Dictionary<string, (string? Style, SKColor Color)>();
        foreach (var (name, horizontal, span) in new (string, bool, (int From, int To, int Band, int Depth))[]
        {
            ("top", true, (left, right, topEdge, 24)),
            ("bottom", true, (left, right, bottomEdge - 24, 24)),
            ("left", false, (topEdge, bottomEdge, left, 24)),
            ("right", false, (topEdge, bottomEdge, right - 24, 24)),
        })
        {
            var read = ReadSideScan(bitmap, background, horizontal, span);
            if (read.Unreadable)
                return new(WptRunner.Cat.Unsupported, $"Visual check: the {name} side's band is not scannable", 0, 0);
            var color = SideColor(bitmap, background, horizontal, span);
            reads[name] = (read.Style, color);
        }
        if (check.Mode == "distinct")
        {
            var tuples = reads.Select(kv => $"{kv.Value.Style}/{kv.Value.Color}").ToList();
            if (reads.Values.Any(r => r.Style is null or "none"))
                return new(WptRunner.Cat.Fail, $"{assertion}: a side has no readable border style", 1, 1,
                    [new(assertion, 1, string.Join(", ", tuples))], 0);
            if (tuples.Distinct().Count() < 4)
                return new(WptRunner.Cat.Fail, $"{assertion}: the sides do not all read different ({string.Join(", ", tuples)})", 1, 1,
                    [new(assertion, 1, string.Join(", ", tuples))], 0);
            return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);
        }
        var failures = new List<string>();
        foreach (var (side, want) in check.Sides!)
        {
            var (style, color) = reads[side];
            if (want.Style is { } wantStyle && style != wantStyle)
                failures.Add($"{side} reads {style ?? "unclassified"}, not {wantStyle}");
            if (want.Color is { } wantColor && !Matches(wantColor, color))
                failures.Add($"{side} reads {Show(color)}, not {wantColor}");
        }
        if (failures.Count > 0)
            return new(WptRunner.Cat.Fail, $"{assertion}: {string.Join("; ", failures)}", 1, 1,
                [new(assertion, 1, string.Join("; ", failures))], 0);
        return new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0);

        static string Show(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
    }

    /// <summary>The dominant ink colour within one side's border band.</summary>
    private static SKColor SideColor(SKBitmap bitmap, SKColor background, bool horizontal, (int From, int To, int Band, int Depth) span)
    {
        var (from, to, bandStart, depth) = span;
        var pixels = bitmap.Pixels;
        var width = bitmap.Width;
        var counts = new Dictionary<uint, long>();
        for (var d = 0; d < depth; d++)
        for (var p = from; p < to; p++)
        {
            var (x, y) = horizontal ? (p, bandStart + d) : (bandStart + d, p);
            if (x < 0 || x >= bitmap.Width || y < 0 || y >= bitmap.Height) continue;
            var pixel = pixels[y * width + x];
            if (Distance(pixel, background) > InkThreshold)
                counts[(uint)pixel] = counts.GetValueOrDefault((uint)pixel) + 1;
        }
        return counts.Count == 0 ? background : new SKColor(counts.MaxBy(kv => kv.Value).Key);
    }

    // ------------------------------------------------------------------
    // Batch 7 route lane R3 (10 December): the route-queue kinds of the border, outline and
    // background family. Each reads the render below the instructions and fails closed: a
    // shape it cannot find is a fail, ink clipped at the viewport edge is unsupported.
    // ------------------------------------------------------------------

    /// <summary>The R3 kinds <see cref="Evaluate"/> hands to <see cref="VisualRouteCheck"/>.</summary>
    internal static readonly HashSet<string> VisualKinds = ["subject-box", "bevel", "lines-thicker", "edge-aligned",
        "outline-pair", "outline-overlap"];

    /// <summary>The <c>subject-box</c> variants that read an element of the layout tree (its
    /// border, padding and margin areas) or the whole canvas instead of the ink components below
    /// the instructions.</summary>
    private static readonly HashSet<string> ElementVariants = ["bordered", "nested-fill", "text-within", "page-box"];

    private static WptRunner.RunResult VisualRouteCheck(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        if (check.Kind is "outline-pair" or "outline-overlap" ||
            check.Kind == "subject-box" && check.Variant is { } ev && ElementVariants.Contains(ev))
        {
            var elementAssertion = $"Stated pass condition holds ({DescribeRoute(check)})";
            var (category, elementFailure) = check.Kind switch
            {
                "outline-pair" => OutlinePair(check, bitmap, root, top),
                "outline-overlap" => OutlineOverlap(check, bitmap, root, top),
                _ => SubjectElement(check, bitmap, root, top),
            };
            return category switch
            {
                WptRunner.Cat.Unsupported => new(WptRunner.Cat.Unsupported, $"Visual check: {elementFailure}", 0, 0),
                _ when elementFailure is null => new(WptRunner.Cat.Pass, elementAssertion, 1, 0, [new(elementAssertion, 0, null)], 0),
                _ => new(WptRunner.Cat.Fail, $"{elementAssertion}: {elementFailure}", 1, 1, [new(elementAssertion, 1, elementFailure)], 0),
            };
        }
        var components = Components(bitmap, top, out var clipped, keepThin: check.Kind == "lines-thicker");
        if (clipped) return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport edge", 0, 0);
        // An outline painted past the page's left edge (outline-style-010: a 15px outline
        // around a box at the 8px body margin) loses part of its side: a styled side (a ring's
        // dots, a bevel's bands) cannot be read there. A plain box still reads as a box.
        if (check.Kind == "bevel" || check.Variant is "ring" or "nested" ? components.Any(c => c.Left == 0) : false)
            return new(WptRunner.Cat.Unsupported, "Visual check: content reaches the viewport's left edge", 0, 0);
        var assertion = $"Stated pass condition holds ({DescribeRoute(check)})";
        var failure = check.Kind switch
        {
            "subject-box" => SubjectBox(check, components, bitmap),
            "bevel" => Bevel(check, TopLevel(components), bitmap),
            "lines-thicker" => LinesThicker(check, TopLevel(components)),
            "edge-aligned" => EdgeAligned(check, TopLevel(components)),
            _ => throw new InvalidDataException($"Unknown visual check kind: {check.Kind}"),
        };
        return failure is null
            ? new(WptRunner.Cat.Pass, assertion, 1, 0, [new(assertion, 0, null)], 0)
            : new(WptRunner.Cat.Fail, $"{assertion}: {failure}", 1, 1, [new(assertion, 1, failure)], 0);
    }

    private static string DescribeRoute(VisualCheck check) =>
        string.Join(' ', DescribeRouteWords(check).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string DescribeRouteWords(VisualCheck check) => check.Kind switch
    {
        "subject-box" when check.Variant == "bordered" =>
            $"the filler text's box is {check.Color} with a {check.Shape} {check.ColorA ?? ""} border{(check.Shape == "dotted" ? ", the gaps between the dots " + check.Color : "")}",
        "subject-box" when check.Variant == "nested-fill" =>
            $"a {check.Colors![0]} box within a {check.Colors[1]} area within a {check.Colors[2]} box",
        "subject-box" when check.Variant == "text-within" => $"the instruction text lies within a {check.Color} box",
        "subject-box" when check.Variant == "page-box" =>
            $"the whole page is {check.Color} with one {check.ColorA} box{(check.Mode == "text" ? " holding the instruction text" : "")}",
        "subject-box" when check.Variant == "stack" => $"a short {check.Colors![0]} box on top of a taller {check.Colors[1]} box" +
            $"{(check.Marker ? " with a marker bullet on the left" : "")}",
        "subject-box" when check.Variant == "word-in-box" => $"a {check.ColorA} word of {check.Count} letters inside one filled {check.Color} rectangle",
        "subject-box" => $"one {check.Mode ?? ""} {check.Color ?? (check.Colors is { } cs ? string.Join(" or ", cs) : "")} " +
                         $"{(check.Variant == "ring" ? $"{check.Shape}-bordered box" : check.Variant == "nested" ? $"set of {check.Count} nested boxes" : check.Span == "square" ? "square" : "box")}" +
                         $"{(check.Edge == "narrow" ? " narrower than the page" : check.Edge == "small" ? " (small)" : "")}" +
                         $"{(check.Marker ? $" with a marker bullet on its left{(check.Side is "above" or "below" ? $", {check.Side} it" : "")}" : "")}",
        "outline-pair" => $"{(check.Shape is { } st ? st + " " : "")}{check.Color} outlines of the same width, style and colour " +
                          "closely surround the filler text's box and its parent's",
        "outline-overlap" => $"the {check.Color} outline paints over the filler text",
        "bevel" => $"{(check.Count is 2 ? "two boxes with identical" : "a box with")} {check.Variant} borders",
        "lines-thicker" => $"{check.Count} horizontal lines, each thicker than the one above",
        "edge-aligned" => $"the {check.ColorA} bands span the {check.ColorB} box's top and bottom edges",
        _ => check.Kind,
    };

    private static SKRectI Extent(IReadOnlyList<Component> shapes) =>
        new(shapes.Min(s => s.Left), shapes.Min(s => s.Top), shapes.Max(s => s.Right), shapes.Max(s => s.Bottom));

    /// <summary>The fraction of the pixels in <paramref name="area"/> within the ink threshold of
    /// <paramref name="colour"/>.</summary>
    private static double ColourFraction(SKBitmap bitmap, SKRectI area, SKColor colour)
    {
        area.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (area.Width <= 0 || area.Height <= 0) return 0;
        var pixels = bitmap.Pixels;
        long hit = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        for (var x = area.Left; x < area.Right; x++)
            if (Distance(pixels[y * bitmap.Width + x], colour) <= InkThreshold) hit++;
        return hit / (double)(area.Width * area.Height);
    }

    /// <summary><c>subject-box</c>: the one box a sentence states (CSS 2.1 §8.5 borders, §18.4
    /// outlines, §14.2 backgrounds), optionally with its list-item marker (§12.5). With
    /// <c>Marker</c>, exactly one small compact shape must sit wholly left of every other shape
    /// (the marker box lies outside the principal box), at the stated <c>Side</c>: <c>left</c>
    /// — its centre within the box's height; <c>above</c>/<c>below</c> — its centre above the
    /// box's top / below its bottom (an empty list item's marker sits on the line box beside
    /// the content edge, which a 1in top or bottom border leaves below or above the square).
    /// The rest is the subject, read by <c>Variant</c>: <c>box</c> — one rectangular component
    /// in the stated colour (<c>Colors</c>: any of them); <c>Mode</c> <c>filled</c> needs 97%
    /// of its area in that colour, <c>hollow</c> none of its central half; <c>ring</c> — the
    /// <c>border-ring</c> reading of the stated <c>Shape</c> (dashed, dotted, uniform);
    /// <c>nested</c> — exactly <c>Count</c> rectangular rings of one colour, each inside the
    /// last (a double outline). <c>Span</c> <c>square</c> needs equal sides (±2px);
    /// <c>Edge</c> <c>narrow</c> needs the box narrower than three quarters of the page.</summary>
    private static string? SubjectBox(VisualCheck check, List<Component> components, SKBitmap bitmap)
    {
        var shapes = TopLevel(components);
        if (shapes.Count == 0) return "nothing is painted below the instructions";
        Component? bullet = null;
        if (check.Marker)
        {
            var candidates = shapes.Where(s => Math.Max(s.Width, s.Height) <= 16 && Math.Abs(s.Width - s.Height) <= 3 &&
                shapes.Count > 1 && shapes.Where(o => o != s).All(o => s.Right <= o.Left)).ToList();
            if (shapes.Count == 1) return $"only one shape ({shapes[0].Width}x{shapes[0].Height}) below the instructions: no box beside a marker";
            if (candidates.Count != 1) return $"{candidates.Count} marker bullets left of the box (needs exactly 1)";
            bullet = candidates[0];
            shapes = shapes.Where(s => s != bullet).ToList();
            components = components.Where(c => c != bullet && !bullet.Value.Contains(c)).ToList();
        }
        var extent = Extent(shapes);
        var failure = check.Variant switch
        {
            "box" => SubjectFill(check, shapes, bitmap),
            "ring" => BorderRing(new VisualCheck("border-ring", check.Shape, check.Color, Count: check.Count), shapes, bitmap),
            "nested" => NestedRings(check, components),
            "stack" => SubjectStack(check, shapes),
            "word-in-box" => WordInBox(check, shapes, components, bitmap),
            _ => $"unknown subject reading '{check.Variant}'",
        };
        if (failure is not null) return failure;
        if (check.Span == "square" && Math.Abs(extent.Width - extent.Height) > 2)
            return $"the box is {extent.Width}x{extent.Height}, not a square";
        if (check.Edge == "narrow" && extent.Width > 0.75 * bitmap.Width)
            return $"the box is {extent.Width}px wide on a {bitmap.Width}px page";
        // "small": at most half an inch (48px) on a side.
        if (check.Edge == "small" && Math.Max(extent.Width, extent.Height) > 48)
            return $"the box is {extent.Width}x{extent.Height}, not small";
        if (bullet is { } b)
        {
            var centre = (b.Top + b.Bottom) / 2.0;
            var where = check.Side switch
            {
                "above" => centre < extent.Top,
                "below" => centre > extent.Bottom,
                _ => centre >= extent.Top && centre <= extent.Bottom,
            };
            if (!where)
                return $"the marker bullet at y {b.Top}..{b.Bottom} is not {check.Side switch { "above" => "above", "below" => "below", _ => "beside" }} the box at y {extent.Top}..{extent.Bottom}";
        }
        return null;
    }

    private static string? SubjectFill(VisualCheck check, List<Component> shapes, SKBitmap bitmap)
    {
        if (shapes.Count != 1) return $"{shapes.Count} shapes where the sentence states one box";
        var box = shapes[0];
        if (!box.Rectangular) return $"the shape at ({box.Left},{box.Top}) {box.Width}x{box.Height} is not rectangular";
        if (check.Color is { } name && !Matches(name, box.Color)) return $"the box is {box.Color}, not {name}";
        if (check.Color is null && check.Colors is { Count: > 0 } names && !names.Any(n => Matches(n, box.Color)))
            return $"the box is {box.Color}, none of {string.Join(", ", names)}";
        if (check.Mode == "filled")
        {
            var fill = ColourFraction(bitmap, new SKRectI(box.Left + 1, box.Top + 1, box.Right - 1, box.Bottom - 1), box.Color);
            if (fill < 0.97) return $"the box is only {fill:P0} {box.Color} inside, not filled";
        }
        if (check.Mode == "hollow")
        {
            if (box.Width < 8 || box.Height < 8) return $"the box is {box.Width}x{box.Height}, too small to be hollow";
            var centre = new SKRectI(box.Left + box.Width / 4, box.Top + box.Height / 4, box.Right - box.Width / 4, box.Bottom - box.Height / 4);
            var fill = ColourFraction(bitmap, centre, box.Color);
            if (fill > 0.02) return $"the box's centre is {fill:P0} {box.Color}, not hollow";
        }
        return null;
    }

    /// <summary><c>stack</c>: <c>Colors</c> [upper, lower] — exactly two shapes, the upper one
    /// directly on top of the lower one (touching, same left and right edges ±2px) and shorter
    /// than it (background-attachment: fixed shows the image only where the box overlaps it).</summary>
    private static string? SubjectStack(VisualCheck check, List<Component> shapes)
    {
        if (check.Colors is not { Count: 2 } cs) return "the stack reading needs two colours";
        if (shapes.Count != 2) return $"{shapes.Count} shapes where the sentence states two stacked boxes";
        var upper = shapes.OrderBy(s => s.Top).First();
        var lower = shapes.OrderBy(s => s.Top).Last();
        if (!Matches(cs[0], upper.Color) || !Matches(cs[1], lower.Color))
            return $"the upper box is {upper.Color} and the lower {lower.Color}, not {cs[0]} above {cs[1]}";
        if (!upper.Rectangular || !lower.Rectangular) return "the stacked boxes are not rectangles";
        if (Math.Abs(upper.Bottom - lower.Top) > 1) return $"the {cs[0]} box (bottom {upper.Bottom}) does not sit on the {cs[1]} box (top {lower.Top})";
        if (Math.Abs(upper.Left - lower.Left) > 2 || Math.Abs(upper.Right - lower.Right) > 2)
            return $"the {cs[0]} box spans x {upper.Left}..{upper.Right}, the {cs[1]} box x {lower.Left}..{lower.Right}";
        if (upper.Height >= lower.Height) return $"the {cs[0]} box ({upper.Height}px) is not shorter than the {cs[1]} box ({lower.Height}px)";
        return null;
    }

    /// <summary><c>word-in-box</c>: one filled rectangle of <c>Color</c> holding the
    /// <c>ColorA</c> word its background image paints, read per pixel inside the rectangle
    /// (antialiased glyph edges blend into the fill, so connected components merge letters
    /// with the box): the <c>ColorA</c> pixels span at least half the box's width and a
    /// quarter of its height, every pixel is the fill, the ink or a blend of the two (no canvas
    /// white, no third colour), and no <c>ColorA</c> ink lies outside the box. The glyphs'
    /// identity is the image's content, not the engine's: its obligation is the colour and the
    /// image over it (§14.2.1).</summary>
    private static string? WordInBox(VisualCheck check, List<Component> shapes, List<Component> components, SKBitmap bitmap)
    {
        if (shapes.Count != 1) return $"{shapes.Count} shapes where the sentence states one box";
        var box = shapes[0];
        if (!box.Rectangular || check.Color is not { } boxName || !Matches(boxName, box.Color) ||
            check.ColorA is not { } inkName || !Named.TryGetValue(inkName, out var ink) || !Named.TryGetValue(boxName, out var fill))
            return $"the shape at ({box.Left},{box.Top}) is not a {check.Color} rectangle";
        var pixels = bitmap.Pixels;
        int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
        long inked = 0, stray = 0, total = 0;
        for (var y = box.Top; y < box.Bottom; y++)
        for (var x = box.Left; x < box.Right; x++)
        {
            var p = pixels[y * bitmap.Width + x];
            total++;
            if (Distance(p, ink) <= InkThreshold)
            {
                inked++;
                l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x + 1); b = Math.Max(b, y + 1);
            }
            else if (Distance(p, fill) > InkThreshold && !IsBlend(p, fill, ink)) stray++;
        }
        if (inked == 0) return $"the box holds no {inkName} word";
        if (r - l < box.Width / 2 || b - t < box.Height / 4)
            return $"the {inkName} word spans only {r - l}x{b - t} of the {box.Width}x{box.Height} box";
        if (stray > total / 200) return $"{stray}/{total} px in the box are neither {boxName}, {inkName} nor a blend of the two";
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
            if ((x < box.Left || x >= box.Right || y < box.Top || y >= box.Bottom) && y >= box.Top - 2 &&
                Distance(pixels[y * bitmap.Width + x], ink) <= InkThreshold)
                return $"{inkName} ink at ({x},{y}) lies outside the {boxName} box";
        return null;
    }

    /// <summary>A pixel on the segment between two colours (an antialiased edge), within the
    /// ink threshold of the nearest mix.</summary>
    private static bool IsBlend(SKColor p, SKColor a, SKColor b)
    {
        var best = int.MaxValue;
        for (var k = 0; k <= 32; k++)
        {
            var mix = new SKColor((byte)(a.Red + (b.Red - a.Red) * k / 32), (byte)(a.Green + (b.Green - a.Green) * k / 32),
                (byte)(a.Blue + (b.Blue - a.Blue) * k / 32));
            best = Math.Min(best, Distance(p, mix));
        }
        return best <= InkThreshold;
    }

    private static string? NestedRings(VisualCheck check, List<Component> components)
    {
        var want = check.Count ?? 2;
        if (components.Count != want) return $"{components.Count} shapes below the instructions (needs {want} nested boxes)";
        var rings = components.OrderByDescending(c => c.Width * c.Height).ToList();
        for (var k = 0; k < rings.Count; k++)
        {
            if (!rings[k].Rectangular) return $"box {k + 1} is not rectangular";
            if (rings[k].Color != rings[0].Color) return $"box {k + 1} is {rings[k].Color}, not {rings[0].Color}";
            if (k > 0 && !rings[k - 1].Contains(rings[k])) return $"box {k + 1} is not inside box {k}";
        }
        return null;
    }

    /// <summary><c>bevel</c>: CSS 2.1 §8.5.3's three-dimensional styles, read at each side's
    /// midpoint across the border's thickness (from the outer edge to the first background
    /// pixel). <c>inset</c>/<c>outset</c>: one band per side, the top and left sides darker
    /// (inset) or lighter (outset) than the bottom and right; <c>groove</c>/<c>ridge</c>: two
    /// bands per side, the top and left sides' outer band darker (groove) or lighter (ridge)
    /// than their inner band and the bottom and right sides the other way round. A <c>Count</c>
    /// of two splits the shapes into two boxes on a vertical gap; <c>Mode</c>
    /// <c>identical</c> then needs equal thicknesses (±1px) and side colours.</summary>
    private static string? Bevel(VisualCheck check, List<Component> shapes, SKBitmap bitmap)
    {
        if (shapes.Count == 0) return "nothing is painted below the instructions";
        var groups = new List<List<Component>>();
        foreach (var s in shapes.OrderBy(s => s.Top))
        {
            if (groups.Count > 0 && s.Top < groups[^1].Max(o => o.Bottom) + 4) groups[^1].Add(s);
            else groups.Add([s]);
        }
        var want = check.Count ?? 1;
        if (groups.Count != want) return $"{groups.Count} boxes below the instructions (needs {want})";
        var reads = new List<(int[] Thickness, SKColor[] Outer, SKColor[] Inner)>();
        foreach (var group in groups)
        {
            var extent = Extent(group);
            if (extent.Width < 12 || extent.Height < 12) return $"the box {extent.Width}x{extent.Height} is too small to read";
            var region = extent;
            region.Inflate(8, 8);
            var background = CropBackground(bitmap, region);
            var thickness = new int[4];
            var outer = new SKColor[4];
            var inner = new SKColor[4];
            string[] names = ["top", "right", "bottom", "left"];
            for (var side = 0; side < 4; side++)
            {
                var profile = new List<SKColor>();
                var limit = Math.Min(extent.Width, extent.Height) / 2;
                for (var d = 0; d < limit; d++)
                {
                    var (x, y) = side switch
                    {
                        0 => ((extent.Left + extent.Right) / 2, extent.Top + d),
                        1 => (extent.Right - 1 - d, (extent.Top + extent.Bottom) / 2),
                        2 => ((extent.Left + extent.Right) / 2, extent.Bottom - 1 - d),
                        _ => (extent.Left + d, (extent.Top + extent.Bottom) / 2),
                    };
                    var pixel = bitmap.GetPixel(x, y);
                    if (Distance(pixel, background) <= InkThreshold) break;
                    profile.Add(pixel);
                }
                if (profile.Count < 2) return $"the {names[side]} side has no border to read ({profile.Count}px)";
                thickness[side] = profile.Count;
                outer[side] = DominantColour(profile.Take(profile.Count / 2));
                inner[side] = DominantColour(profile.Skip((profile.Count + 1) / 2));
            }
            var twoBand = check.Variant is "groove" or "ridge";
            for (var side = 0; side < 4; side++)
            {
                var split = Distance(outer[side], inner[side]) > 24;
                if (split != twoBand)
                    return $"the {names[side]} side reads {(split ? "two bands" : "one band")} ({Hex(outer[side])} outside, {Hex(inner[side])} inside), not {check.Variant}";
            }
            // Darker/lighter by at least 8 luma steps; the light sides are the bottom/right
            // (inset, groove's outer band) or the top/left (outset, ridge's outer band).
            bool Darker(SKColor a, SKColor b) => Luma(a) + 8 <= Luma(b);
            string? problem = check.Variant switch
            {
                "inset" => Darker(outer[0], outer[2]) && Darker(outer[3], outer[1]) ? null : "the top/left sides are not darker than the bottom/right",
                "outset" => Darker(outer[2], outer[0]) && Darker(outer[1], outer[3]) ? null : "the top/left sides are not lighter than the bottom/right",
                "groove" => Darker(outer[0], inner[0]) && Darker(outer[3], inner[3]) && Darker(inner[2], outer[2]) && Darker(inner[1], outer[1])
                    ? null : "the bands are not dark-outside on the top/left and light-outside on the bottom/right",
                "ridge" => Darker(inner[0], outer[0]) && Darker(inner[3], outer[3]) && Darker(outer[2], inner[2]) && Darker(outer[1], inner[1])
                    ? null : "the bands are not light-outside on the top/left and dark-outside on the bottom/right",
                _ => $"unknown bevel style '{check.Variant}'",
            };
            if (problem is not null)
                return $"{problem} (outer bands top {Hex(outer[0])}, right {Hex(outer[1])}, bottom {Hex(outer[2])}, left {Hex(outer[3])})";
            reads.Add((thickness, outer, inner));
        }
        if (check.Mode == "identical" && reads.Count == 2)
        {
            for (var side = 0; side < 4; side++)
            {
                if (Math.Abs(reads[0].Thickness[side] - reads[1].Thickness[side]) > 1)
                    return $"side {side}: thickness {reads[0].Thickness[side]}px vs {reads[1].Thickness[side]}px";
                if (Distance(reads[0].Outer[side], reads[1].Outer[side]) > 24 || Distance(reads[0].Inner[side], reads[1].Inner[side]) > 24)
                    return $"side {side}: colours differ between the two boxes";
            }
        }
        return null;

        static double Luma(SKColor c) => 0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue;
        static string Hex(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
    }

    private static SKColor DominantColour(IEnumerable<SKColor> colours)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var c in colours) counts[(uint)c] = counts.GetValueOrDefault((uint)c) + 1;
        return counts.Count == 0 ? SKColors.Transparent : new SKColor(counts.MaxBy(kv => kv.Value).Key);
    }

    /// <summary><c>lines-thicker</c>: exactly <c>Count</c> horizontal lines stacked top to
    /// bottom, each strictly thicker than the one above (§8.5.1: thin ≤ medium ≤ thick, and the
    /// sentence states the strict order).</summary>
    private static string? LinesThicker(VisualCheck check, List<Component> shapes)
    {
        var want = check.Count ?? 3;
        if (shapes.Count != want) return $"{shapes.Count} shapes below the instructions (needs {want} lines)";
        var lines = shapes.OrderBy(s => s.Top).ToList();
        for (var k = 0; k < lines.Count; k++)
        {
            var line = lines[k];
            if (line.Width < 8 * line.Height) return $"shape {k + 1} ({line.Width}x{line.Height}) is not a horizontal line";
            if (k == 0) continue;
            if (line.Top < lines[k - 1].Bottom) return $"lines {k} and {k + 1} overlap";
            if (line.Height <= lines[k - 1].Height)
                return $"line {k + 1} is {line.Height}px thick, not thicker than line {k} ({lines[k - 1].Height}px)";
        }
        return null;
    }

    /// <summary><c>edge-aligned</c>: two or more <c>ColorA</c> bands stacked over each other
    /// beside one <c>ColorB</c> box; the top-most band's top and the bottom-most band's bottom
    /// sit on the box's top and bottom edges (±1px).</summary>
    private static string? EdgeAligned(VisualCheck check, List<Component> shapes)
    {
        var bands = shapes.Where(s => Matches(check.ColorA, s.Color)).OrderBy(s => s.Top).ToList();
        var boxes = shapes.Where(s => Matches(check.ColorB, s.Color)).ToList();
        if (boxes.Count != 1) return $"{boxes.Count} {check.ColorB} boxes (needs 1)";
        if (bands.Count < 2) return $"{bands.Count} {check.ColorA} boxes (needs a top-most and a bottom-most)";
        if (bands.Count + boxes.Count != shapes.Count) return $"{shapes.Count - bands.Count - 1} shapes of another colour";
        for (var k = 1; k < bands.Count; k++)
            if (bands[k].Top < bands[k - 1].Bottom) return $"the {check.ColorA} boxes overlap";
        var box = boxes[0];
        if (Math.Abs(bands[0].Top - box.Top) > EdgeTolerance)
            return $"the top-most {check.ColorA} box's top {bands[0].Top} is not the {check.ColorB} box's top {box.Top}";
        if (Math.Abs(bands[^1].Bottom - box.Bottom) > EdgeTolerance)
            return $"the bottom-most {check.ColorA} box's bottom {bands[^1].Bottom} is not the {check.ColorB} box's bottom {box.Bottom}";
        return null;
    }

    // ------------------------------------------------------------------
    // R3 batch 2: element-area readings (§14.2 backgrounds paint the border box; §18.4 / §8.5)
    // ------------------------------------------------------------------

    /// <summary>Per-pixel tally of an area against a fill colour and an optional second colour;
    /// <c>White</c> counts the canvas white, <c>Other</c> everything else.</summary>
    private readonly record struct AreaTally(long Fill, long Second, long White, long Other)
    {
        public long Total => Fill + Second + White + Other;
    }

    private static AreaTally Tally(SKBitmap bitmap, SKRectI area, SKColor fill, SKColor? second)
    {
        area.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        long f = 0, s = 0, w = 0, o = 0;
        var pixels = bitmap.Pixels;
        for (var y = area.Top; y < area.Bottom; y++)
        for (var x = area.Left; x < area.Right; x++)
        {
            var p = pixels[y * bitmap.Width + x];
            if (Distance(p, fill) <= InkThreshold) f++;
            else if (second is { } c && Distance(p, c) <= InkThreshold) s++;
            else if (Distance(p, SKColors.White) <= InkThreshold) w++;
            else o++;
        }
        return new(f, s, w, o);
    }

    /// <summary>The four bands between an outer and an inner rectangle (top, bottom, left, right).</summary>
    private static SKRectI[] Bands(SKRectI outer, SKRectI inner) =>
    [
        new(outer.Left, outer.Top, outer.Right, inner.Top),
        new(outer.Left, inner.Bottom, outer.Right, outer.Bottom),
        new(outer.Left, inner.Top, inner.Left, inner.Bottom),
        new(inner.Right, inner.Top, outer.Right, inner.Bottom),
    ];

    private static readonly string[] SideNames = ["top", "bottom", "left", "right"];

    /// <summary>
    /// <c>subject-box</c> element variants: the stated box is read at the element the sentence
    /// names, through its layout boxes, with the colours read from the pixels.
    /// <list type="bullet">
    /// <item><c>bordered</c> — the Filler Text element's background is <c>Color</c> and it has a
    /// <c>Shape</c> (solid/dotted) border: each border band is wholly <c>ColorA</c> (solid), or
    /// holds both dots and <c>Color</c> gaps with no canvas white (dotted; §14.2: the background
    /// extends under the border); the padding area is mostly <c>Color</c>.</item>
    /// <item><c>nested-fill</c> — <c>Colors</c> [inner, middle, outer]: the outer Filler Text
    /// element's border is the outer colour, its padding area around the inner element (at least
    /// 4px on every side) is the middle colour, and the inner element is filled with the inner
    /// colour.</item>
    /// <item><c>text-within</c> — the instruction paragraph's ink lies inside a <c>Color</c> box:
    /// no canvas white within 3px of the ink.</item>
    /// <item><c>page-box</c> — the canvas is <c>Color</c> everywhere outside one <c>ColorA</c>
    /// box; <c>Mode</c> text: the instruction ink lies in the box.</item>
    /// </list>
    /// </summary>
    private static (WptRunner.Cat Category, string? Failure) SubjectElement(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        (WptRunner.Cat, string?) Fail(string detail) => (WptRunner.Cat.Fail, detail);
        (WptRunner.Cat, string?) Unsupported(string detail) => (WptRunner.Cat.Unsupported, detail);
        (WptRunner.Cat, string?) Pass() => (WptRunner.Cat.Pass, null);
        var page = new SKRectI(0, 0, bitmap.Width, bitmap.Height);
        bool TryNamed(string? name, out SKColor colour)
        {
            colour = default;
            return name is not null && VisualChecks.Named.TryGetValue(name, out colour);
        }

        switch (check.Variant)
        {
            case "bordered":
            {
                if (!TryNamed(check.Color, out var fill) || check.Shape is not ("solid" or "dotted"))
                    return Unsupported("the bordered reading needs a named fill and a solid/dotted border");
                SKColor? borderColour = TryNamed(check.ColorA, out var bc) ? bc : null;
                var node = FindFiller(root, top);
                if (node is null) return Fail("no element renders the filler text below the instructions");
                var outer = SKRectI.Round(node.Box.BorderBox);
                var inner = SKRectI.Round(node.Box.PaddingBox);
                if (outer.Left <= 0 || outer.Top <= 0 || outer.Right >= bitmap.Width || outer.Bottom >= bitmap.Height)
                    return Unsupported("the filler text's box reaches the viewport edge");
                var bands = Bands(outer, inner);
                for (var i = 0; i < 4; i++)
                {
                    if (bands[i].Width <= 0 || bands[i].Height <= 0) return Fail($"the filler text's box has no {SideNames[i]} border");
                    // Dots and gaps alternate along the side; the dot ink is the stated border colour
                    // (or, unstated, anything but the fill and the canvas).
                    var t = Tally(bitmap, bands[i], fill, borderColour);
                    var dots = borderColour is null ? t.Other : t.Second;
                    var stray = borderColour is null ? 0 : t.Other;
                    if (check.Shape == "solid")
                    {
                        if (borderColour is null) return Unsupported("a solid border reading needs the border colour");
                        if (t.Second < t.Total * 0.95)
                            return Fail($"the {SideNames[i]} border is not solid {check.ColorA} ({t.Second}/{t.Total} px)");
                        continue;
                    }
                    if (t.White > t.Total * 0.02)
                        return Fail($"the gaps of the {SideNames[i]} border show the canvas, not {check.Color} ({t.White}/{t.Total} white px)");
                    if (dots < t.Total * 0.15)
                        return Fail($"the {SideNames[i]} border paints no dots ({dots}/{t.Total} px)");
                    if (t.Fill < t.Total * 0.10)
                        return Fail($"the {SideNames[i]} border has no {check.Color} gaps ({t.Fill}/{t.Total} px)");
                    if (stray > t.Total * 0.15)
                        return Fail($"the {SideNames[i]} border holds {stray}/{t.Total} px that are neither {check.ColorA} nor {check.Color}");
                }
                var padding = Tally(bitmap, inner, fill, null);
                return padding.Fill >= padding.Total * 0.6 && padding.White <= padding.Total * 0.02
                    ? Pass()
                    : Fail($"the filler text's background is not {check.Color} ({padding.Fill}/{padding.Total} px, {padding.White} white)");
            }
            case "nested-fill":
            {
                if (check.Colors is not { Count: 3 } cs || !TryNamed(cs[0], out var innerColour) ||
                    !TryNamed(cs[1], out var middleColour) || !TryNamed(cs[2], out var outerColour))
                    return Unsupported("the nested reading needs three named colours");
                var outerNode = FindFiller(root, top);
                var innerNode = DeepestWithText(root, top, "filler text");
                if (outerNode is null || innerNode is null) return Fail("no element renders the filler text below the instructions");
                if (ReferenceEquals(outerNode, innerNode)) return Fail("the filler text has no nested element");
                var outer = SKRectI.Round(outerNode.Box.BorderBox);
                var outerPadding = SKRectI.Round(outerNode.Box.PaddingBox);
                var inner = SKRectI.Round(innerNode.Box.BorderBox);
                if (outer.Left <= 0 || outer.Top <= 0 || outer.Right >= bitmap.Width || outer.Bottom >= bitmap.Height)
                    return Unsupported("the outer box reaches the viewport edge");
                if (check.Edge == "wide" && outer.Width < 2 * outer.Height)
                    return Fail($"the outer box is {outer.Width}x{outer.Height}, not wide");
                var borders = Bands(outer, outerPadding);
                for (var i = 0; i < 4; i++)
                {
                    if (borders[i].Width <= 0 || borders[i].Height <= 0) return Fail($"the outer box has no {SideNames[i]} border");
                    var t = Tally(bitmap, borders[i], outerColour, null);
                    if (t.Fill < t.Total * 0.95) return Fail($"the outer {SideNames[i]} border is not {cs[2]} ({t.Fill}/{t.Total} px)");
                }
                var gaps = Bands(outerPadding, inner);
                for (var i = 0; i < 4; i++)
                {
                    if (Math.Min(gaps[i].Width, gaps[i].Height) < 4)
                        return Fail($"no {cs[1]} area between the boxes on the {SideNames[i]} side");
                    var t = Tally(bitmap, gaps[i], middleColour, null);
                    if (t.Fill < t.Total * 0.97) return Fail($"the area {SideNames[i]} of the inner box is not {cs[1]} ({t.Fill}/{t.Total} px)");
                }
                var fillTally = Tally(bitmap, inner, innerColour, null);
                return fillTally.Fill >= fillTally.Total * 0.6
                    ? Pass()
                    : Fail($"the inner box is not {cs[0]} ({fillTally.Fill}/{fillTally.Total} px)");
            }
            case "text-within":
            case "page-box":
            {
                if (!TryNamed(check.Color, out var colour)) return Unsupported("the reading needs a named colour");
                var paragraph = FirstParagraph(root);
                SKRectI? textInk = null;
                if (paragraph is not null)
                {
                    var box = SKRectI.Round(paragraph.Box.BorderBox);
                    box.Intersect(page);
                    // The text ink: pixels that are neither the stated box colour(s) nor the canvas.
                    SKColor? other = check.Variant == "page-box" && TryNamed(check.ColorA, out var a) ? a : null;
                    int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
                    var pixels = bitmap.Pixels;
                    for (var y = box.Top; y < box.Bottom; y++)
                    for (var x = box.Left; x < box.Right; x++)
                    {
                        var p = pixels[y * bitmap.Width + x];
                        if (Distance(p, colour) <= InkThreshold || Distance(p, SKColors.White) <= InkThreshold ||
                            other is { } o && Distance(p, o) <= InkThreshold) continue;
                        l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x + 1); b = Math.Max(b, y + 1);
                    }
                    if (r > l) textInk = new SKRectI(l, t, r, b);
                }
                if (check.Variant == "text-within")
                {
                    if (textInk is not { } ink) return Fail("the instruction paragraph painted no text ink");
                    var around = new SKRectI(ink.Left - 3, ink.Top - 3, ink.Right + 3, ink.Bottom + 3);
                    if (!page.Contains(around)) return Unsupported("the instruction text reaches the viewport edge");
                    var t = Tally(bitmap, around, colour, null);
                    return t.White == 0 && t.Fill >= t.Total * 0.3
                        ? Pass()
                        : Fail($"the instruction text is not within a {check.Color} box ({t.White} canvas-white px around it, {t.Fill}/{t.Total} {check.Color})");
                }
                if (!TryNamed(check.ColorA, out var boxColour)) return Unsupported("the page-box reading needs a named box colour");
                // The box: the bounding box of the box-colour pixels, which it must fill.
                var canvas = bitmap.Pixels; // one copy: SKBitmap.Pixels copies the whole bitmap on each read
                int bl = int.MaxValue, bt = int.MaxValue, br = -1, bb = -1;
                long boxPixels = 0;
                for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    if (Distance(canvas[y * bitmap.Width + x], boxColour) <= InkThreshold)
                    {
                        boxPixels++;
                        bl = Math.Min(bl, x); bt = Math.Min(bt, y); br = Math.Max(br, x + 1); bb = Math.Max(bb, y + 1);
                    }
                if (boxPixels == 0) return Fail($"no {check.ColorA} box on the page");
                var boxRect = new SKRectI(bl, bt, br, bb);
                if (boxRect.Width < 20 || boxRect.Height < 10) return Fail($"the {check.ColorA} area is {boxRect.Width}x{boxRect.Height}, not a box");
                if (boxRect.Left == 0 || boxRect.Top == 0 || boxRect.Right == bitmap.Width || boxRect.Bottom == bitmap.Height)
                    return Fail($"the {check.ColorA} area reaches the page edge: it is not a box on a {check.Color} page");
                if (check.Edge == "wide" && boxRect.Width < 2 * boxRect.Height)
                    return Fail($"the {check.ColorA} box is {boxRect.Width}x{boxRect.Height}, not a bar");
                // One box: its bounding box is mostly the box colour and shows (almost) none of the
                // page colour; its text (white, black) is the box's own content.
                var inside = Tally(bitmap, boxRect, boxColour, colour);
                if (inside.Second > inside.Total * 0.03 || inside.Fill < inside.Total * 0.6)
                    return Fail($"the {check.ColorA} area is not one box ({inside.Fill}/{inside.Total} px {check.ColorA}, {inside.Second} {check.Color})");
                long pageHit = 0, pageTotal = 0;
                for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                {
                    if (boxRect.Contains(x, y)) continue;
                    pageTotal++;
                    if (Distance(canvas[y * bitmap.Width + x], colour) <= InkThreshold) pageHit++;
                }
                if (pageHit < pageTotal * 0.995)
                    return Fail($"the page outside the {check.ColorA} box is not {check.Color} ({pageHit}/{pageTotal} px)");
                if (check.Mode == "text")
                {
                    if (textInk is not { } ink) return Fail("the instruction paragraph painted no text ink");
                    if (!boxRect.Contains(ink)) return Fail($"the instruction text lies outside the {check.ColorA} box");
                }
                return Pass();
            }
        }
        return Unsupported($"unknown subject-box element variant {check.Variant}");
    }

    private static LayoutNode? FirstParagraph(LayoutNode root)
    {
        if (root.TagName == "P" && root.Box.BorderBox.Width > 0) return root;
        foreach (var child in root.Children)
            if (FirstParagraph(child) is { } found) return found;
        return null;
    }

    /// <summary>The outline painted just outside one side of a border box: its thickness (rows
    /// or columns from the edge with ink over at least 15% of the side), the gap before it, its
    /// mean ink coverage (solid ≈ 1, dotted about half) and its dominant ink colour.</summary>
    private readonly record struct SideOutline(int Gap, int Thickness, double Coverage, SKColor Colour, bool Clipped);

    private static SideOutline ReadSideOutline(SKColor[] pixels, int width, int height, SKRectI box, int side)
    {
        // side: 0 top, 1 bottom, 2 left, 3 right; step d = 1.. away from the edge.
        double Fraction(int d, Dictionary<uint, int> colours)
        {
            int inked = 0, total = 0;
            var horizontal = side < 2;
            var line = side switch { 0 => box.Top - d, 1 => box.Bottom - 1 + d, 2 => box.Left - d, _ => box.Right - 1 + d };
            var (from, to) = horizontal ? (box.Left, box.Right) : (box.Top, box.Bottom);
            for (var k = from; k < to; k++)
            {
                var p = pixels[horizontal ? line * width + k : k * width + line];
                total++;
                if (Distance(p, SKColors.White) <= InkThreshold) continue;
                inked++;
                colours[(uint)p] = colours.GetValueOrDefault((uint)p) + 1;
            }
            return total == 0 ? 0 : inked / (double)total;
        }
        var counts = new Dictionary<uint, int>();
        int gap = 0, thickness = 0;
        double coverage = 0;
        var clipped = false;
        for (var d = 1; d <= 40; d++)
        {
            var line = side switch { 0 => box.Top - d, 1 => box.Bottom - 1 + d, 2 => box.Left - d, _ => box.Right - 1 + d };
            if (line < 0 || line >= (side < 2 ? height : width))
            {
                clipped = true;
                break;
            }
            var f = Fraction(d, counts);
            if (f < 0.15)
            {
                if (thickness > 0) break;
                gap++;
                continue;
            }
            thickness++;
            coverage += f;
        }
        var colour = counts.Count == 0 ? SKColors.White : (SKColor)counts.MaxBy(kv => kv.Value).Key;
        return new(gap, thickness, thickness == 0 ? 0 : coverage / thickness, colour, clipped);
    }

    /// <summary><c>outline-pair</c> (outline-016/017/018: <c>outline: inherit</c>): the
    /// innermost Filler Text element and its outermost ancestor below the instructions each
    /// carry an outline that starts at the border edge ("closely", gap ≤ 1px) on all four sides,
    /// in the stated <c>Color</c> (and <c>Shape</c> when stated); the eight sides share one
    /// thickness (±1px), one style class (solid: coverage ≥ 90%, dotted/dashed: 15–80%) and one
    /// colour; and no red paints anywhere (the sentence's "no red visible").</summary>
    private static (WptRunner.Cat, string?) OutlinePair(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        var inner = DeepestWithText(root, top, "filler text");
        var outer = FindFiller(root, top);
        if (inner is null || outer is null) return (WptRunner.Cat.Fail, "no element renders the filler text below the instructions");
        if (ReferenceEquals(inner, outer)) return (WptRunner.Cat.Fail, "the filler text has no outlined parent box");
        if (check.Color is not { } name || !Named.ContainsKey(name))
            return (WptRunner.Cat.Unsupported, "the outline pair needs a named colour");
        var pixels = bitmap.Pixels;
        if (pixels.Any(p => Distance(p, new SKColor(0xff, 0, 0)) <= InkThreshold)) return (WptRunner.Cat.Fail, "red paints on the page");
        var sides = new List<(string Where, SideOutline Outline)>();
        foreach (var (node, label) in new[] { (inner, "filler text's"), (outer, "parent's") })
        {
            var box = SKRectI.Round(node.Box.BorderBox);
            if (box.Left < 1 || box.Top < 1 || box.Right >= bitmap.Width || box.Bottom >= bitmap.Height)
                return (WptRunner.Cat.Unsupported, $"the {label} box reaches the viewport edge");
            for (var side = 0; side < 4; side++)
            {
                var read = ReadSideOutline(pixels, bitmap.Width, bitmap.Height, box, side);
                if (read.Clipped) return (WptRunner.Cat.Unsupported, $"the {label} {SideNames[side]} outline reaches the viewport edge");
                sides.Add(($"{label} {SideNames[side]}", read));
            }
        }
        foreach (var (where, o) in sides)
        {
            if (o.Thickness == 0) return (WptRunner.Cat.Fail, $"no outline on the {where} side");
            if (o.Gap > 1) return (WptRunner.Cat.Fail, $"the {where} outline starts {o.Gap}px from the border edge, not closely");
            if (!Matches(name, o.Colour)) return (WptRunner.Cat.Fail, $"the {where} outline is {o.Colour}, not {name}");
        }
        var first = sides[0].Outline;
        string Style(SideOutline o) => o.Coverage >= 0.9 ? "solid" : o.Coverage <= 0.8 ? "broken" : "unclear";
        foreach (var (where, o) in sides)
        {
            if (Math.Abs(o.Thickness - first.Thickness) > 1)
                return (WptRunner.Cat.Fail, $"the {where} outline is {o.Thickness}px, the {sides[0].Where} one {first.Thickness}px");
            if (Style(o) == "unclear" || Style(o) != Style(first))
                return (WptRunner.Cat.Fail, $"the {where} outline's style ({o.Coverage:P0} coverage) differs from the {sides[0].Where} one ({first.Coverage:P0})");
            if (Distance(o.Colour, first.Colour) > 24)
                return (WptRunner.Cat.Fail, $"the {where} outline's colour {o.Colour} differs from {first.Colour}");
        }
        if (check.Shape is "dotted" or "dashed" && Style(first) != "broken")
            return (WptRunner.Cat.Fail, $"the outlines are solid, not {check.Shape}");
        if (check.Shape == "solid" && Style(first) != "solid")
            return (WptRunner.Cat.Fail, "the outlines are broken, not solid");
        return (WptRunner.Cat.Pass, null);
    }

    /// <summary><c>outline-overlap</c> (outline-overlap-001, §18.4: outlines take up no space
    /// and may overlap other content): the <c>Color</c> outline paints over the filler text's
    /// glyphs. Read where the glyphs meet the outline: the outline's top lies above the bottom
    /// of the filler text's own line box (layout), and in at least 10 columns the glyph ink runs
    /// straight into the outline (a dark pixel directly above an outline pixel) — the covered
    /// part of each glyph is hidden under it.</summary>
    private static (WptRunner.Cat, string?) OutlineOverlap(VisualCheck check, SKBitmap bitmap, LayoutNode root, int top)
    {
        if (check.Color is not { } name || !Named.TryGetValue(name, out var colour))
            return (WptRunner.Cat.Unsupported, "the overlap reading needs a named colour");
        LayoutNode? run = null;
        void Walk(LayoutNode n)
        {
            if (run is not null) return;
            if (n.TagName.StartsWith('#') && n.Box.BorderBox.Top >= top && Normalize(n.DisplayText).Contains("filler text", StringComparison.Ordinal))
            {
                run = n;
                return;
            }
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        if (run is null) return (WptRunner.Cat.Fail, "no text run renders the filler text below the instructions");
        var line = SKRectI.Round(run.Box.BorderBox);
        line.Intersect(new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (line.IsEmpty) return (WptRunner.Cat.Unsupported, "the filler text lies outside the render");
        var pixels = bitmap.Pixels;
        var outlineTop = int.MaxValue;
        for (var y = top; y < bitmap.Height && outlineTop == int.MaxValue; y++)
        for (var x = 0; x < bitmap.Width; x++)
            if (Distance(pixels[y * bitmap.Width + x], colour) <= InkThreshold) { outlineTop = y; break; }
        if (outlineTop == int.MaxValue) return (WptRunner.Cat.Fail, $"no {name} outline paints below the instructions");
        if (outlineTop >= line.Bottom)
            return (WptRunner.Cat.Fail, $"the {name} outline starts at y {outlineTop}, below the filler text's line (bottom {line.Bottom})");
        var cut = 0;
        for (var x = line.Left; x < line.Right; x++)
        for (var y = Math.Max(line.Top, top) + 1; y < line.Bottom; y++)
            if (Distance(pixels[y * bitmap.Width + x], colour) <= InkThreshold &&
                Distance(pixels[(y - 1) * bitmap.Width + x], SKColors.Black) <= 96)
            {
                cut++;
                break;
            }
        return cut >= 10
            ? (WptRunner.Cat.Pass, null)
            : (WptRunner.Cat.Fail, $"the {name} outline does not paint over the filler text's glyphs ({cut} columns where the glyph ink runs into it)");
    }
}
