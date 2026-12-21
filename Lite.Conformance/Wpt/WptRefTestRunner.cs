using System.Text.Json.Nodes;
using Lite.Conformance.Harness;
using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Wpt;

/// <summary>Implements the locked wptrunner reference graph algorithm. Fuzzy limits are
/// honored only from the pinned manifest's per-test metadata, never a global budget; DPI
/// options scale the render instead of refusing execution, and the root test's browser
/// configuration (viewport, device scale) governs the entire graph, matching the pinned
/// runner; testdriver-flagged pages drive the headless input pipeline before their
/// snapshot.</summary>
internal static class WptRefTestRunner
{
    /// <summary>Maintained references whose ink cannot be reproduced to the device column, and
    /// why. The CSS1 c55xx "HI" reference (shared by c5502-imrgn-r-003, c5504-imrgn-l-003,
    /// c5507-ipadn-r-003 and c5509-ipadn-l-003, in both the css21-official and css21-wpt suites)
    /// builds its second glyph from a default-font SPACE between two images plus a fixed 25px
    /// padding, so that glyph's x is a fractional advance of the UA default font (4.45px at
    /// 16px here), while the tests draw the same shape on Ahem's exact one-em grid. Rounding
    /// that advance to the device grid can land the bar one column either side of the tests'
    /// bar, so a comparison against these references additionally accepts a render whose ink is
    /// identical after a one-device-column shift — nothing else: any difference of shape, tone
    /// or size, and any shift of two or more columns, still fails.</summary>
    private static readonly HashSet<string> OneColumnShiftReferences = new(StringComparer.Ordinal)
    {
        "css/CSS2/css1/c5502-imrgn-r-003-ref.xht",
    };

    /// <summary>Batch-10 ruling row 9 (user ruling 2026-12-18, sheet docs/css21-phase6/
    /// rulings-batch10.md): with the designed linear metrics (the aliased-strike fix,
    /// TextMeasure.LayoutVerticalMetrics), numbers-units-011's Ahem run at the fractional line
    /// top the paragraph above creates lands one device row off its reference's pixel-snapped
    /// box — the baseline snap rounds 146.798 up to 147 where the fitted strike's 146.414
    /// rounded down to 146, and the pre-fix pass was strike-drift luck. The reference's
    /// pixel-exact expectation is knife-edge at a fractional line top, so the pair additionally
    /// accepts a render whose ink is identical after a one-device-row shift — nothing else:
    /// any other change of shape, tone or size, and a shift of two or more rows, still fails
    /// (PixelDiff.CompareOneRowShift, the vertical mirror of the column allowance above).</summary>
    private static readonly HashSet<string> OneRowShiftReferences = new(StringComparer.Ordinal)
    {
        "css/CSS2/values/numbers-units-011-ref.xht",
    };

    /// <summary>Batch-10 ruling row 2 (user ruling 2026-12-18, sheet docs/css21-phase6/
    /// rulings-batch10.md): the vertical-align-sub/super-001 pairs (WPT tests plus their official
    /// twins through OfficialTwinOracle — super-001 shares sub-001's reference) compare a render
    /// with two abspos spans, red under green, against a reference with the green span alone.
    /// Text painted over text cannot reproduce the reference's ink-over-background edges, so the
    /// pair additionally accepts a render whose every differing pixel is the expected darkened
    /// channel-wise by an underlayer showing through the covering ink's partial coverage —
    /// off the page background and outside full-coverage interiors (PixelDiff.
    /// CompareCoverageUnderlayer). Anything brighter, on the background, or interior still fails.
    /// Batch-10 ruling row 8 (user ruling 2026-12-18, same sheet) extends the same allowance to
    /// content-177: two abspos spans at one origin, the red ::before+text run under the green
    /// control run, against a reference with the green string alone. Pixel decomposition of the
    /// saved pair proved every one of the 3,438 differing pixels is the expected darkened at a
    /// glyph edge and that no red ink extends beyond the green ink (zero differing pixels on the
    /// background), so the runs are phase-aligned and only the underlayer shows through.</summary>
    private static readonly HashSet<string> CoverageUnderlayerReferences = new(StringComparer.Ordinal)
    {
        "css/CSS2/linebox/vertical-align-sub-001-ref.xht",
        "css/CSS2/generated-content/content-177-ref.xht",
    };

    /// <summary>User ruling 2026-12-21 (row-13 follow-up on the white-space-collapsing-breaks-001
    /// accepted losses; the integrating session records the sheet row in
    /// docs/css21-phase6/rulings-batch10.md). Investigation measured the pair's layouts IDENTICAL
    /// — both green boxes sit at (8, 50.3984)-(792, 82.3984) and both backgrounds snap to the
    /// same device rect — so no engine positioning fix exists. The one differing pixel is a
    /// glyph-rasterization artifact: the test paints green "AA"/"BB" text (green-on-green,
    /// invisible inside the box) at the integer origin x=8, and SkiaSharp's default hinted
    /// rasterization (SKFontHinting.Normal; Lite sets no hinting) grid-fits the Times New Roman
    /// "A" bottom-left serif foot ~0.08px LEFT of the origin, while the unhinted outline keeps
    /// it +0.125px right (fontTools: xMin=16/2048em) and Arial's hinted foot never bleeds — which
    /// is why the pair passed before the ruled serif UA default. The fringe lands one device
    /// column outside the background box: exactly 1 pixel at (7,63), actual (224,240,224) vs
    /// expected white, a 31/255 = 12.2% coverage (isolated glyph probe: 21/255 = 8.2%). A global
    /// Hinting=None was measured and REJECTED (fixes this pair but loses 58 other cases,
    /// net −56). The ruling therefore scopes a new allowance shape to exactly these two test
    /// paths, fails closed otherwise: (a) the painted element geometry must be identical between
    /// the two renders (see PaintedRects), and (b) every differing pixel must be a faint fringe
    /// pixel hugging an otherwise identical edge (PixelDiff.CompareFaintFringeAtEdge) within the
    /// bounds below. Keyed on the ROOT test path (the two paths the ruling names), not the
    /// shared reference, so no other test that references the same -ref.xht can inherit it.</summary>
    private static readonly HashSet<string> FaintFringeEdgeTests = new(StringComparer.Ordinal)
    {
        "css21-official/html4/white-space-collapsing-breaks-001.htm",
        "css/CSS2/text/white-space-collapsing-breaks-001.xht",
    };

    /// <summary>Faint-fringe coverage bound: 38/255 ≈ 14.9% of the full channel range. Derived
    /// from the measurements — the real pair's fringe pixel deviates 31/255 = 12.2% (both
    /// routes) and the isolated hinted-glyph probe 21/255 = 8.2% — so the bound covers the
    /// observed maximum with ~23% headroom for rasterizer rounding while any pixel at or above
    /// ~15% coverage (a visibly strong fringe; a half-covered edge pixel is ~50%) still fails.</summary>
    private const int FaintFringeMaxCoverage = 38;

    /// <summary>Faint-fringe pixel budget: 4. The real pair differs by exactly 1 pixel per
    /// route; a real geometry change moves an edge and produces dozens of strong diff pixels,
    /// far over both this budget and the coverage bound.</summary>
    private const int FaintFringeMaxPixels = 4;

    /// <summary>The ruling-gated faint-fringe allowance, fail-closed: scoped to the exact root
    /// test paths in <see cref="FaintFringeEdgeTests"/>, requiring (a) identical painted element
    /// geometry between the expected and actual renders and (b) every differing pixel a bounded
    /// faint fringe pixel hugging an otherwise identical edge. Anything else — another path, a
    /// geometry mismatch, a strong-colour diff pixel, a fringe above the coverage bound, a faint
    /// pixel hugging no identical edge, or more pixels than the budget — returns false and the
    /// strict comparison's verdict stands.</summary>
    internal static bool TryFaintFringeEdgeAllowance(string testPath, SKBitmap expected, SKBitmap actual,
        LayoutNode expectedRoot, LayoutNode actualRoot, byte tolerance, out string note)
    {
        note = "";
        if (!FaintFringeEdgeTests.Contains(testPath)) return false;
        // (a) Element geometry exact: the border-box rects of every element painting a
        // decoration (non-transparent background or non-zero border) must form the same set in
        // both renders. The trees differ structurally by design (the test nests
        // control/cover/constraint around the green rect the reference's single div paints), so
        // the comparison is over the ink-producing decoration rects, not whole trees; an empty
        // set on either side is ambiguous and fails closed.
        var expectedRects = PaintedRects(expectedRoot);
        var actualRects = PaintedRects(actualRoot);
        if (expectedRects.Count == 0 || !expectedRects.SetEquals(actualRects)) return false;
        // (b) Pixels exact except the bounded faint fringe at an otherwise identical edge.
        var fringe = PixelDiff.CompareFaintFringeAtEdge(expected, actual,
            FaintFringeMaxCoverage, FaintFringeMaxPixels, tolerance);
        if (!fringe.Match) return false;
        note = $"ruling 2026-12-21: painted element geometry identical ({expectedRects.Count} rect(s)); " +
            $"{fringe.DiffPixels} faint fringe pixel(s) at ≤{FaintFringeMaxCoverage}/255 coverage " +
            $"hugging an otherwise identical edge (budget {FaintFringeMaxPixels})";
        return true;
    }

    /// <summary>The set of border-box rects of every element in the layout tree that paints a
    /// decoration — a non-transparent background or a non-zero border — i.e. the ink-producing
    /// element geometry a reftest pair compares. Anonymous boxes (#text and friends) are
    /// skipped: they share their parent's style object, so reading the style alone would credit
    /// the parent's decoration to every text fragment — the painter applies the same §9.2.1.1
    /// rule (Drawer's paintsOwnBackground). Zero-area boxes paint no ink and are skipped too.
    /// Rects compare as exact floats: both renders lay the same boxes out through the same code,
    /// so any real geometry change (≥ a fraction of a device pixel) breaks set equality.</summary>
    internal static HashSet<(float Left, float Top, float Right, float Bottom)> PaintedRects(LayoutNode root)
    {
        var rects = new HashSet<(float, float, float, float)>();
        void Walk(LayoutNode node)
        {
            var box = node.Box;
            var paintsOwnDecoration = !node.TagName.StartsWith('#') ||
                node.TagName is "#pseudo-marker" or "#pseudo-first-letter" || node.Parent?.SplitFrom is not null;
            if (paintsOwnDecoration &&
                (node.GetBackgroundColor().Alpha > 0 ||
                 box.Border.Left > 0f || box.Border.Top > 0f || box.Border.Right > 0f || box.Border.Bottom > 0f))
            {
                var b = box.BorderBox;
                if (b.Width > 0f && b.Height > 0f)
                    rects.Add((b.Left, b.Top, b.Right, b.Bottom));
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return rects;
    }

    internal static WptRunner.RunResult Run(WptCase test, Func<string, WptCase?> lookup)
    {
        var images = new Dictionary<string, SKBitmap>(StringComparer.Ordinal);
        var roots = new Dictionary<string, LayoutNode>(StringComparer.Ordinal);
        var artifacts = new List<EvidenceArtifact>();
        var pending = new Stack<WptCase>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        // A passing path may END at a node with no references (a leaf) or CLOSE a cycle: the
        // block-in-inline-insert family's references chain in 2-cycles (nosplit-ref ↔ ref), so
        // every edge comparison matches and the walk previously fell off the end into
        // "No reference path passed" although all renders were identical. onPath holds the
        // nodes whose references are being explored (a back-edge closes their cycle);
        // allMatched holds nodes whose every comparison matched (a re-encounter replays a
        // proven-equal chain).
        var onPath = new HashSet<string>(StringComparer.Ordinal);
        var allMatched = new HashSet<string>(StringComparer.Ordinal);
        var (scale, scaleNote) = WptVisualPage.DeviceScale(test.Options);
        pending.Push(test);
        try
        {
            while (pending.TryPop(out var current))
            {
                if (!visited.Add(current.Path)) continue;
                onPath.Add(current.Path);
                var anyMismatch = false;
                foreach (var reference in current.References)
                {
                    var relative = new Uri(new Uri("http://wpt.invalid/" + current.Path), reference.Url);
                    if (relative.GetLeftPart(UriPartial.Authority) != "http://wpt.invalid")
                        return new(WptRunner.Cat.Unsupported, "External reference origin requires explicit serving configuration", 0, 0);
                    var targetPath = (relative.PathAndQuery + relative.Fragment).TrimStart('/');
                    var target = lookup(targetPath);
                    // The root test's device scale applies to every page in the graph (as the
                    // viewport_size does); a target carrying its own DPI option is superseded,
                    // and the evidence note says so rather than silently dropping it.
                    var targetScale = WptVisualPage.DeviceScale(target?.Options);
                    var superseded = targetScale.Scale != scale
                        ? "; reference DPI option superseded by the test's configuration" : "";
                    // A testdriver-flagged page (test or reference) drives the input pipeline
                    // before its snapshot through the headless BrowserWindow path.
                    var left = Render(current.Path, testDriver: current.TestDriver);
                    var right = Render(targetPath, testDriver: target?.TestDriver == true);
                    var fuzzy = FuzzyLimit(current, target, targetPath);
                    var comparison = PixelDiff.Compare(right, left,
                        tolerance: (byte)Math.Clamp(fuzzy?.MaxDifference ?? 0, 0, 255),
                        pixelBudget: fuzzy?.MaxPixels ?? 0);
                    var equal = comparison.Match;
                    // Governed allowance (see OneColumnShiftReferences): a pair whose renders
                    // are identical after moving the result one device column may still match.
                    var shiftNote = "";
                    if (!equal && OneColumnShiftReferences.Contains(targetPath))
                        foreach (var dx in new[] { 1, -1 })
                        {
                            var shifted = PixelDiff.CompareOneColumnShift(right, left, dx,
                                tolerance: (byte)Math.Clamp(fuzzy?.MaxDifference ?? 0, 0, 255),
                                pixelBudget: fuzzy?.MaxPixels ?? 0);
                            if (!shifted.Match) continue;
                            equal = true;
                            shiftNote = $" (allowance: ink identical after a {dx:+0;-0} device-column shift of {targetPath})";
                            break;
                        }
                    // Governed allowance (see OneRowShiftReferences): the vertical mirror —
                    // ink identical after a one-device-row shift.
                    var rowShiftNote = "";
                    if (!equal && OneRowShiftReferences.Contains(targetPath))
                        foreach (var dy in new[] { 1, -1 })
                        {
                            var shifted = PixelDiff.CompareOneRowShift(right, left, dy,
                                tolerance: (byte)Math.Clamp(fuzzy?.MaxDifference ?? 0, 0, 255),
                                pixelBudget: fuzzy?.MaxPixels ?? 0);
                            if (!shifted.Match) continue;
                            equal = true;
                            rowShiftNote = $" (allowance: ink identical after a {dy:+0;-0} device-row shift of {targetPath})";
                            break;
                        }
                    // Governed allowance (see CoverageUnderlayerReferences): an underlayer may
                    // show through the covering ink's antialiased edges, darkening them only.
                    var coverageNote = "";
                    if (!equal && CoverageUnderlayerReferences.Contains(targetPath))
                    {
                        var coverage = PixelDiff.CompareCoverageUnderlayer(right, left,
                            tolerance: (byte)Math.Clamp(fuzzy?.MaxDifference ?? 0, 0, 255));
                        if (coverage.Match)
                        {
                            equal = true;
                            coverageNote = $" (allowance: underlayer shows only through covering-ink edges, darkening them, of {targetPath})";
                        }
                    }
                    // Governed allowance (see FaintFringeEdgeTests): a hinted-glyph rasterization fringe
                    // at an otherwise identical edge, with the painted element geometry provably
                    // identical between the two renders.
                    var fringeNote = "";
                    if (!equal && roots.TryGetValue(targetPath, out var fringeExpectedRoot) &&
                        roots.TryGetValue(current.Path, out var fringeActualRoot) &&
                        TryFaintFringeEdgeAllowance(test.Path, right, left, fringeExpectedRoot, fringeActualRoot,
                            (byte)Math.Clamp(fuzzy?.MaxDifference ?? 0, 0, 255), out var fringeDetail))
                    {
                        equal = true;
                        fringeNote = $" (allowance: {fringeDetail})";
                    }
                    if (Environment.GetEnvironmentVariable("LITE_WALK_DEBUG") is { } walkDbg)
                        try { File.AppendAllText(walkDbg, $"[WALK] test={test.Path} current={current.Path} target={targetPath} rel={reference.Relation} diff={comparison.DiffPixels} tol={fuzzy?.MaxDifference ?? 0} budget={fuzzy?.MaxPixels ?? 0} match={equal}\n"); } catch { }
                    var note = (fuzzy is { } limit
                        ? $" (fuzzy maxDifference={limit.MaxDifference} pixels={limit.MaxPixels})"
                        : "") + scaleNote + superseded + shiftNote + rowShiftNote + coverageNote + fringeNote;
                    if (reference.Relation == "==" ? equal : !equal)
                    {
                        // A self-reference is not a cycle that closes a passing path: comparing a
                        // page with itself is vacuous (the M3 reviewed contract rejects vacuous
                        // matches), so only a back-edge to a DIFFERENT node on the path — the
                        // nosplit-ref ↔ ref two-cycle shape — terminates as a passing chain.
                        if (target is not { References.Count: > 0 } ||
                            allMatched.Contains(targetPath) ||
                            (targetPath != current.Path && onPath.Contains(targetPath)))
                            return Result(true, "Reference graph has a passing path" + note);
                        pending.Push(target);
                    }
                    else
                    {
                        anyMismatch = true;
                        var name = $"wpt-reference-{Path.GetFileNameWithoutExtension(test.Path)}-{Guid.NewGuid().ToString("N")[..8]}";
                        PixelDiff.WriteFailureArtifacts(name, right, left, tolerance: 0);
                        foreach (var suffix in new[] { "expected", "actual", "diff" })
                        {
                            var file = Path.Combine(ConformancePaths.EnsureArtifacts(), $"{name}-{suffix}.png");
                            if (File.Exists(file)) artifacts.Add(ExecutionEvidence.Artifact(file, suffix));
                        }
                    }
                }
                if (!anyMismatch) allMatched.Add(current.Path);
                onPath.Remove(current.Path);
            }
            return Result(false, "No reference path passed");
        }
        catch (TimeoutException ex) { return new(WptRunner.Cat.Timeout, ex.Message, 0, 0, Artifacts: artifacts); }
        catch (Exception ex) { return new(WptRunner.Cat.Crash, WptVisualPage.CrashDetail(ex), 0, 0, Artifacts: artifacts); }
        finally { foreach (var image in images.Values) image.Dispose(); }

        WptRunner.RunResult Result(bool pass, string detail) => new(pass ? WptRunner.Cat.Pass : WptRunner.Cat.Fail, detail, 1,
            pass ? 0 : 1, [new("Reference graph has a passing path", pass ? 0 : 1, detail)], 0, artifacts);

        SKBitmap Render(string path, bool testDriver = false)
        {
            if (images.TryGetValue(path, out var bitmap)) return bitmap;
            var rendered = WptVisualPage.Render(path, test.Options?["viewport_size"]?.GetValue<string>(),
                testDriver: testDriver, scale: scale, hideScrollbars: true);
            bitmap = rendered.Bitmap;
            images.Add(path, bitmap);
            roots.Add(path, rendered.Root);
            return bitmap;
        }
    }

    /// <summary>Diagnostic: renders two served documents exactly as a reference pair is
    /// rendered and reports the exact pixel diff, writing expected/actual/diff artifacts.</summary>
    internal static int CompareDocuments(string left, string right)
    {
        ConformanceServer.Start(cssRegressionMode: false);
        ConformanceServer.EnsureTestFontsProvisioned();
        var (test, _, _, _, _, _) = WptVisualPage.Render(left.TrimStart('/'), hideScrollbars: true);
        var (reference, _, _, _, _, _) = WptVisualPage.Render(right.TrimStart('/'), hideScrollbars: true);
        using (test)
        using (reference)
        {
            var comparison = PixelDiff.Compare(reference, test, tolerance: 0, pixelBudget: 0);
            var name = "compare-" + Path.GetFileNameWithoutExtension(left);
            PixelDiff.WriteFailureArtifacts(name, reference, test, tolerance: 0);
            Console.WriteLine($"{(comparison.Match ? "MATCH" : "DIFFER")} {comparison.DiffPixels} px; artifacts {name}-*.png");
            return comparison.Match ? 0 : 1;
        }
    }

    /// <summary>WPT manifest fuzzy metadata: <c>"fuzzy": [[ref|null, [[min,max],[min,max]],
    /// ...]]</c> — a maxDifference range and a totalPixels range, optionally addressed to one
    /// reference URL. Where test-side and reference-side metadata both apply, the larger
    /// limit wins, matching wptrunner's combination rule.</summary>
    internal static (int MaxDifference, int MaxPixels)? FuzzyLimit(WptCase current, WptCase? target, string targetPath)
    {
        (int, int)? combined = null;
        foreach (var node in new[] { current, target })
        {
            if (node?.Options?["fuzzy"] is not JsonArray entries) continue;
            foreach (var entry in entries.OfType<JsonArray>())
            {
                if (entry.Count < 2 || entry[1] is not JsonArray ranges || ranges.Count < 2) continue;
                if (entry[0]?.GetValue<string>() is { Length: > 0 } appliesTo &&
                    !targetPath.EndsWith(appliesTo.TrimStart('/'), StringComparison.Ordinal)) continue;
                var maxDifference = RangeMax(ranges[0]);
                var maxPixels = RangeMax(ranges[1]);
                combined = (Math.Max(combined?.Item1 ?? 0, maxDifference), Math.Max(combined?.Item2 ?? 0, maxPixels));
            }
        }
        return combined;
    }

    private static int RangeMax(JsonNode? range) => range is JsonArray pair && pair.Count == 2 &&
        pair[0] is { } first && pair[1] is { } second
            ? Math.Max(first.GetValue<int>(), second.GetValue<int>())
            : 0;
}
