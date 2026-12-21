using SkiaSharp;

namespace Lite.Conformance.Harness;

internal sealed record PixelDiffResult(bool Match, int DiffPixels, int TotalPixels, string? Detail)
{
    public double DiffRatio => TotalPixels == 0 ? 0 : (double)DiffPixels / TotalPixels;
}

/// <summary>Pixel comparison for reftests and Acid baselines.</summary>
internal static class PixelDiff
{
    /// <summary>Per-channel tolerance for anti-aliasing wobble.</summary>
    public const byte ChannelTolerance = 3;

    /// <summary>Fraction of pixels allowed to differ (anti-aliased edges).</summary>
    public const double DiffPixelBudget = 0.001; // 0.1%

    public static PixelDiffResult Compare(SKBitmap expected, SKBitmap actual,
        byte tolerance = ChannelTolerance, double budget = DiffPixelBudget)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            return new PixelDiffResult(false, 0, 0,
                $"size mismatch: expected {expected.Width}x{expected.Height}, actual {actual.Width}x{actual.Height}");

        var expectedPixels = expected.Pixels;
        var actualPixels = actual.Pixels;
        int diff = 0;
        for (int i = 0; i < expectedPixels.Length; i++)
        {
            var e = expectedPixels[i];
            var a = actualPixels[i];
            if (Math.Abs(e.Red - a.Red) > tolerance ||
                Math.Abs(e.Green - a.Green) > tolerance ||
                Math.Abs(e.Blue - a.Blue) > tolerance ||
                Math.Abs(e.Alpha - a.Alpha) > tolerance)
                diff++;
        }

        bool match = (double)diff / expectedPixels.Length <= budget;
        return new PixelDiffResult(match, diff, expectedPixels.Length, null);
    }

    /// <summary>Reftest comparison with a per-channel tolerance and an absolute differing-pixel
    /// budget, as WPT fuzzy metadata specifies it (maxDifference and totalPixels).</summary>
    public static PixelDiffResult Compare(SKBitmap expected, SKBitmap actual, byte tolerance, int pixelBudget)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            return new PixelDiffResult(false, 0, 0,
                $"size mismatch: expected {expected.Width}x{expected.Height}, actual {actual.Width}x{actual.Height}");

        var expectedPixels = expected.Pixels;
        var actualPixels = actual.Pixels;
        int diff = 0;
        for (int i = 0; i < expectedPixels.Length; i++)
        {
            var e = expectedPixels[i];
            var a = actualPixels[i];
            if (Math.Abs(e.Red - a.Red) > tolerance ||
                Math.Abs(e.Green - a.Green) > tolerance ||
                Math.Abs(e.Blue - a.Blue) > tolerance ||
                Math.Abs(e.Alpha - a.Alpha) > tolerance)
                diff++;
        }

        bool match = diff <= pixelBudget;
        return new PixelDiffResult(match, diff, expectedPixels.Length,
            match ? null : $"{diff} pixels differ beyond the allowed {pixelBudget}");
    }

    /// <summary>The page background a shift pushes into frame.</summary>
    public static readonly SKColor Background = new(255, 255, 255);

    /// <summary>Compares two renders where one band of ink may sit <paramref name="dx"/> device
    /// columns to the right of the expected (negative: to the left). The band is the region the
    /// plain comparison already found differing, widened by the shift: inside it every expected
    /// pixel is read at the actual's shifted position (the page background outside the frame),
    /// and outside it the two renders must be identical, so a moved bar is allowed while any
    /// other change of shape, tone or size — and a shift of two or more columns — still fails.</summary>
    public static PixelDiffResult CompareOneColumnShift(SKBitmap expected, SKBitmap actual, int dx,
        byte tolerance = 0, int pixelBudget = 0)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            return new PixelDiffResult(false, 0, 0,
                $"size mismatch: expected {expected.Width}x{expected.Height}, actual {actual.Width}x{actual.Height}");
        if (dx == 0) return Compare(expected, actual, tolerance, pixelBudget);

        var expectedPixels = expected.Pixels;
        var actualPixels = actual.Pixels;
        int width = expected.Width;
        int height = expected.Height;
        bool Differs(int i) =>
            Math.Abs(expectedPixels[i].Red - actualPixels[i].Red) > tolerance ||
            Math.Abs(expectedPixels[i].Green - actualPixels[i].Green) > tolerance ||
            Math.Abs(expectedPixels[i].Blue - actualPixels[i].Blue) > tolerance ||
            Math.Abs(expectedPixels[i].Alpha - actualPixels[i].Alpha) > tolerance;

        int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                if (!Differs(row + x)) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) return new PixelDiffResult(true, 0, expectedPixels.Length, null);

        int from = Math.Max(0, minX - Math.Abs(dx));
        int to = Math.Min(width - 1, maxX + Math.Abs(dx));
        int diff = 0;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int source = x >= from && x <= to && y >= minY && y <= maxY ? x - dx : x;
                var a = source >= 0 && source < width ? actualPixels[row + source] : Background;
                if (Math.Abs(expectedPixels[row + x].Red - a.Red) > tolerance ||
                    Math.Abs(expectedPixels[row + x].Green - a.Green) > tolerance ||
                    Math.Abs(expectedPixels[row + x].Blue - a.Blue) > tolerance ||
                    Math.Abs(expectedPixels[row + x].Alpha - a.Alpha) > tolerance)
                    diff++;
            }
        }

        bool match = diff <= pixelBudget;
        return new PixelDiffResult(match, diff, expectedPixels.Length,
            match ? null : $"{diff} pixels differ after a {dx:+0;-0} device-column shift of ink at x {minX}..{maxX}, y {minY}..{maxY}, beyond the allowed {pixelBudget}");
    }

    /// <summary>Compares two renders where one band of ink may sit <paramref name="dy"/> device
    /// rows below the expected (negative: above) — the vertical mirror of
    /// <see cref="CompareOneColumnShift"/>, governed for batch-10 ruling row 9 (scoped by
    /// WptRefTestRunner.OneRowShiftReferences): with the designed linear metrics, an Ahem run
    /// at a fractional line top lands one device row off its reference's pixel-snapped box.
    /// Inside the differing region, widened by the shift, every expected pixel is read at the
    /// actual's shifted position (the page background outside the frame); outside it the two
    /// renders must be identical, so a moved band is allowed while any other change of shape,
    /// tone or size — and a shift of two or more rows — still fails.</summary>
    public static PixelDiffResult CompareOneRowShift(SKBitmap expected, SKBitmap actual, int dy,
        byte tolerance = 0, int pixelBudget = 0)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            return new PixelDiffResult(false, 0, 0,
                $"size mismatch: expected {expected.Width}x{expected.Height}, actual {actual.Width}x{actual.Height}");
        if (dy == 0) return Compare(expected, actual, tolerance, pixelBudget);

        var expectedPixels = expected.Pixels;
        var actualPixels = actual.Pixels;
        int width = expected.Width;
        int height = expected.Height;
        bool Differs(int i) =>
            Math.Abs(expectedPixels[i].Red - actualPixels[i].Red) > tolerance ||
            Math.Abs(expectedPixels[i].Green - actualPixels[i].Green) > tolerance ||
            Math.Abs(expectedPixels[i].Blue - actualPixels[i].Blue) > tolerance ||
            Math.Abs(expectedPixels[i].Alpha - actualPixels[i].Alpha) > tolerance;

        int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                if (!Differs(row + x)) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) return new PixelDiffResult(true, 0, expectedPixels.Length, null);

        int from = Math.Max(0, minY - Math.Abs(dy));
        int to = Math.Min(height - 1, maxY + Math.Abs(dy));
        int diff = 0;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int source = y >= from && y <= to && x >= minX && x <= maxX ? y - dy : y;
                var a = source >= 0 && source < height ? actualPixels[source * width + x] : Background;
                if (Math.Abs(expectedPixels[row + x].Red - a.Red) > tolerance ||
                    Math.Abs(expectedPixels[row + x].Green - a.Green) > tolerance ||
                    Math.Abs(expectedPixels[row + x].Blue - a.Blue) > tolerance ||
                    Math.Abs(expectedPixels[row + x].Alpha - a.Alpha) > tolerance)
                    diff++;
            }
        }

        bool match = diff <= pixelBudget;
        return new PixelDiffResult(match, diff, expectedPixels.Length,
            match ? null : $"{diff} pixels differ after a {dy:+0;-0} device-row shift of ink at x {minX}..{maxX}, y {minY}..{maxY}, beyond the allowed {pixelBudget}");
    }

    /// <summary>Governed allowance for text painted over text (batch-10 ruling row 2, scoped by
    /// WptRefTestRunner.CoverageUnderlayerReferences): the actual render may show an underlayer
    /// through the covering ink's antialiased edges, which no ink-over-background reference can
    /// reproduce. Every pixel differing beyond <paramref name="tolerance"/> must be the expected
    /// darkened channel-wise (actual ≤ expected in every channel — a pixel brighter than the
    /// expected in any channel still fails), must not sit on the page background (an underlayer
    /// fully visible where the covering ink is absent is not a glyph edge), and must not sit
    /// inside a full-coverage interior (the expected pixel's 3x3 neighbourhood must not be
    /// uniform — an interior hides the underlayer completely, so a difference there is a real
    /// mismatch such as the wrong ink).</summary>
    public static PixelDiffResult CompareCoverageUnderlayer(SKBitmap expected, SKBitmap actual, byte tolerance = 0)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            return new PixelDiffResult(false, 0, 0,
                $"size mismatch: expected {expected.Width}x{expected.Height}, actual {actual.Width}x{actual.Height}");

        var expectedPixels = expected.Pixels;
        var actualPixels = actual.Pixels;
        int width = expected.Width, height = expected.Height;

        // The page background: the dominant expected colour.
        var counts = new Dictionary<SKColor, int>();
        foreach (var p in expectedPixels)
            counts[p] = counts.TryGetValue(p, out var n) ? n + 1 : 1;
        var background = counts.OrderByDescending(kv => kv.Value).First().Key;

        bool Differs(int i) =>
            Math.Abs(expectedPixels[i].Red - actualPixels[i].Red) > tolerance ||
            Math.Abs(expectedPixels[i].Green - actualPixels[i].Green) > tolerance ||
            Math.Abs(expectedPixels[i].Blue - actualPixels[i].Blue) > tolerance ||
            Math.Abs(expectedPixels[i].Alpha - actualPixels[i].Alpha) > tolerance;

        bool UniformNeighbourhood(int x, int y)
        {
            var c = expectedPixels[y * width + x];
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || yy < 0 || xx >= width || yy >= height) continue;
                    if (expectedPixels[yy * width + xx] != c) return false;
                }
            return true;
        }

        int diff = 0;
        string? failure = null;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (!Differs(i)) continue;
                diff++;
                if (failure is not null) continue;
                var e = expectedPixels[i];
                var a = actualPixels[i];
                if (a.Red > e.Red || a.Green > e.Green || a.Blue > e.Blue || a.Alpha > e.Alpha)
                    failure = $"pixel ({x},{y}) is brighter than the expected {e} (actual {a})";
                else if (e == background)
                    failure = $"pixel ({x},{y}) sits on the page background {e} (actual {a}) — an underlayer fully visible, not a glyph edge";
                else if (UniformNeighbourhood(x, y))
                    failure = $"pixel ({x},{y}) sits inside a full-coverage interior (expected {e}, actual {a})";
            }

        bool match = failure is null;
        return new PixelDiffResult(match, diff, expectedPixels.Length,
            match ? null : $"{diff} pixels differ; first disallowed: {failure}");
    }

    /// <summary>Governed allowance for a hinted-glyph rasterization fringe (user ruling
    /// 2026-12-21, row-13 follow-up, scoped by WptRefTestRunner.FaintFringeEdgeTests): with
    /// the UA default serif, a hinted glyph's antialiased edge can bleed a fraction of a
    /// device pixel past an integer box edge that the reference's ink keeps inside, so the
    /// test render shows a faint fringe pixel where the reference shows the page background.
    /// Every pixel differing beyond <paramref name="tolerance"/> must be such a fringe
    /// pixel — its largest channel deviation from the expected at most
    /// <paramref name="maxCoverage"/> of the full channel range — and must sit 4-adjacent to
    /// a pixel that is identical in both renders (within the tolerance) and whose expected
    /// colour steps from this pixel's expected colour by more than the tolerance (the
    /// otherwise identical edge the fringe hugs). At most <paramref name="maxPixels"/>
    /// differing pixels in total: a strong-colour diff pixel, a fringe above the coverage
    /// bound, a faint pixel hugging no identical edge, or more pixels than the budget still
    /// fails.</summary>
    public static PixelDiffResult CompareFaintFringeAtEdge(SKBitmap expected, SKBitmap actual,
        int maxCoverage, int maxPixels, byte tolerance = 0)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            return new PixelDiffResult(false, 0, 0,
                $"size mismatch: expected {expected.Width}x{expected.Height}, actual {actual.Width}x{actual.Height}");

        var expectedPixels = expected.Pixels;
        var actualPixels = actual.Pixels;
        int width = expected.Width, height = expected.Height;

        bool Differs(int i) =>
            Math.Abs(expectedPixels[i].Red - actualPixels[i].Red) > tolerance ||
            Math.Abs(expectedPixels[i].Green - actualPixels[i].Green) > tolerance ||
            Math.Abs(expectedPixels[i].Blue - actualPixels[i].Blue) > tolerance ||
            Math.Abs(expectedPixels[i].Alpha - actualPixels[i].Alpha) > tolerance;

        int ChannelStep(SKColor a, SKColor b) =>
            Math.Max(Math.Max(Math.Abs(a.Red - b.Red), Math.Abs(a.Green - b.Green)),
                Math.Max(Math.Abs(a.Blue - b.Blue), Math.Abs(a.Alpha - b.Alpha)));

        int diff = 0;
        string? failure = null;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (!Differs(i)) continue;
                diff++;
                if (failure is not null) continue;
                var e = expectedPixels[i];
                var a = actualPixels[i];
                var delta = ChannelStep(e, a);
                if (delta > maxCoverage)
                {
                    failure = $"pixel ({x},{y}) deviates by {delta}/255, above the {maxCoverage}/255 faint-fringe bound (expected {e}, actual {a})";
                    continue;
                }
                var hugsEdge = false;
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    int j = ny * width + nx;
                    if (Differs(j)) continue;
                    if (ChannelStep(expectedPixels[j], e) > tolerance) { hugsEdge = true; break; }
                }
                if (!hugsEdge)
                    failure = $"pixel ({x},{y}) is faint ({delta}/255) but hugs no otherwise identical edge (expected {e}, actual {a})";
            }

        bool match = failure is null && diff <= maxPixels;
        return new PixelDiffResult(match, diff, expectedPixels.Length,
            match ? null : failure is not null
                ? $"{diff} pixels differ; first disallowed: {failure}"
                : $"{diff} pixels differ, above the {maxPixels}-pixel fringe budget");
    }

    /// <summary>Writes expected/actual/diff PNGs into the artifacts folder for triage.</summary>
    public static void WriteFailureArtifacts(string name, SKBitmap expected, SKBitmap actual, byte tolerance = ChannelTolerance)
    {
        var dir = ConformancePaths.EnsureArtifacts();
        SavePng(expected, Path.Combine(dir, $"{name}-expected.png"));
        SavePng(actual, Path.Combine(dir, $"{name}-actual.png"));

        if (expected.Width == actual.Width && expected.Height == actual.Height)
        {
            using var diff = new SKBitmap(expected.Width, expected.Height);
            var ep = expected.Pixels;
            var ap = actual.Pixels;
            var dp = new SKColor[ep.Length];
            for (int i = 0; i < ep.Length; i++)
            {
                bool same = Math.Abs(ep[i].Red - ap[i].Red) <= tolerance &&
                            Math.Abs(ep[i].Green - ap[i].Green) <= tolerance &&
                            Math.Abs(ep[i].Blue - ap[i].Blue) <= tolerance &&
                            Math.Abs(ep[i].Alpha - ap[i].Alpha) <= tolerance;
                dp[i] = same ? new SKColor(255, 255, 255) : new SKColor(255, 0, 0);
            }
            diff.Pixels = dp;
            SavePng(diff, Path.Combine(dir, $"{name}-diff.png"));
        }
    }

    public static void SavePng(SKBitmap bitmap, string path)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }

    public static SKBitmap? LoadPng(string path)
    {
        if (!File.Exists(path)) return null;
        return SKBitmap.Decode(path);
    }
}
