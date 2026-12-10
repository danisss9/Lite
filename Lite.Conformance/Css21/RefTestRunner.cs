using Lite.Conformance.Harness;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using SkiaSharp;

namespace Lite.Conformance.Css21;

/// <summary>
/// CSS reftest runner: renders a test page and its reference page through the real
/// Lite pipeline and pixel-compares the two. Both sides are rendered by Lite, so font
/// rasterization differences cancel out — only layout/paint differences register.
/// </summary>
internal static class RefTestRunner
{
    // WPT reftest convention viewport
    public const int Width = 600;
    public const int Height = 600;

    public static int Run(string? filter, ShardSpec shard, string? reportPath = null)
    {
        var entries = Manifest.Filter(Manifest.Load(ConformancePaths.Manifest(Path.Combine("Css21", "css21-manifest.txt"))), filter, shard);
        if (entries.Count == 0)
        {
            Console.WriteLine("css21: no manifest entries match.");
            return 2;
        }

        ConformanceServer.Start();
        var result = new SuiteResult();
        var identity = ExecutionEvidence.CaptureIdentity();
        var started = DateTime.UtcNow;
        var evidence = new List<TestEvidence>();
        if (shard.Count > 1) Console.WriteLine($"  shard {shard}");
        // Curated reftests can stand in for reviewed defective suite cases, so their evidence
        // carries the same CSS identity the readiness gate checks on suite cases.
        var inventoryHash = Css21Inventory.InventoryHash();
        CssEvidence Css(string path) => new("screen",
            Path.GetExtension(path) is ".xht" or ".xhtml" or ".xml" ? "xhtml" : "html", inventoryHash,
            Width, Height, shard.Index, shard.Count, filter);

        foreach (var entry in entries)
        {
            // Explicit reference from the manifest, else the WPT <link rel="match"/"mismatch"> in the test file.
            var (reference, mismatch) = entry.Reference is not null
                ? (entry.Reference, false)
                : ResolveReferenceLink(entry.Path);

            if (reference is null)
            {
                result.Failed++;
                result.Problems.Add($"{entry.Path}: no reference (manifest 'test | ref' or a <link rel=match> in the test)");
                evidence.Add(new("css21-curated", entry.Path, "fail", "Missing reference", [], Kind: "reftest", Css: Css(entry.Path)));
                continue;
            }

            bool passed;
            string detail;
            var artifacts = new List<EvidenceArtifact>();
            try
            {
                using var testBitmap = Render(entry.Path, hideScrollbars: true);
                using var refBitmap = Render(reference, hideScrollbars: true);
                var diff = PixelDiff.Compare(refBitmap, testBitmap);
                // rel="mismatch": the renderings must DIFFER for the test to pass.
                passed = mismatch ? !diff.Match : diff.Match;
                detail = (mismatch ? "[mismatch] " : "") +
                    (diff.Detail ?? $"{diff.DiffPixels} differing pixels ({diff.DiffRatio.ToString("P3", System.Globalization.CultureInfo.InvariantCulture)})");
                if (!passed)
                {
                    PixelDiff.WriteFailureArtifacts(SafeName(entry.Path), refBitmap, testBitmap);
                    foreach (var suffix in new[] { "expected", "actual", "diff" })
                    {
                        var file = Path.Combine(ConformancePaths.EnsureArtifacts(), $"{SafeName(entry.Path)}-{suffix}.png");
                        if (File.Exists(file)) artifacts.Add(ExecutionEvidence.Artifact(file, suffix));
                    }
                }
            }
            catch (Exception ex)
            {
                passed = false;
                detail = $"render crashed: {ex.Message}";
            }

            Record(result, entry, passed, detail);
            evidence.Add(new("css21-curated", entry.Path, passed ? "pass" : "fail", detail,
                [new($"{(mismatch ? "!=" : "==")} {reference}", passed ? 0 : 1, detail)], Kind: "reftest", Artifacts: artifacts,
                Css: Css(entry.Path)));
        }

        ExecutionEvidence.Write(reportPath ?? Path.Combine(ConformancePaths.EnsureArtifacts(), $"css21-{shard.Index}-of-{shard.Count}.json"), identity, started, evidence);
        return result.Report("css21");
    }

    /// <summary>Reads a test file and returns the path of its WPT reference
    /// (&lt;link rel="match"&gt; or "mismatch"), resolved relative to the test, plus whether
    /// it is a mismatch reference. Returns (null, false) if none is found.</summary>
    private static (string? Reference, bool Mismatch) ResolveReferenceLink(string testPath)
    {
        var file = ConformanceServer.ResolveFile("/" + testPath.TrimStart('/'));
        if (file is null || !File.Exists(file)) return (null, false);

        var html = File.ReadAllText(file);
        var m = System.Text.RegularExpressions.Regex.Match(html,
            "<link\\s+[^>]*rel\\s*=\\s*[\"']?(match|mismatch)[\"']?[^>]*href\\s*=\\s*[\"']([^\"']+)[\"']",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            // rel and href can appear in the other order.
            m = System.Text.RegularExpressions.Regex.Match(html,
                "<link\\s+[^>]*href\\s*=\\s*[\"']([^\"']+)[\"'][^>]*rel\\s*=\\s*[\"']?(match|mismatch)[\"']?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return (null, false);
            var href2 = m.Groups[1].Value;
            var rel2 = m.Groups[2].Value;
            return (ResolveRelative(testPath, href2), rel2.Equals("mismatch", StringComparison.OrdinalIgnoreCase));
        }

        var rel = m.Groups[1].Value;
        var href = m.Groups[2].Value;
        return (ResolveRelative(testPath, href), rel.Equals("mismatch", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Resolves a reference href relative to the test's URL path.</summary>
    private static string ResolveRelative(string testPath, string href)
    {
        if (href.StartsWith('/')) return href.TrimStart('/');
        var dir = testPath.Contains('/') ? testPath[..testPath.LastIndexOf('/')] : "";
        var combined = string.IsNullOrEmpty(dir) ? href : $"{dir}/{href}";
        // Normalize ../ and ./ segments.
        var parts = new List<string>();
        foreach (var seg in combined.Split('/'))
        {
            if (seg == "." || seg.Length == 0) continue;
            if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else parts.Add(seg);
        }
        return string.Join('/', parts);
    }

    /// <summary>
    /// Surveys every reftest under a vendored directory (e.g. css/CSS2/normal-flow): auto-detects
    /// each test's &lt;link rel=match&gt; reference, renders both, and reports a pass-rate.
    /// Informational only — always returns 0 so it never gates CI. Use it to baseline progress
    /// and pick failing tests to promote into the curated manifest.
    /// </summary>
    public static int Survey(string relDir, int limit = 0)
    {
        var root = Path.Combine(ConformancePaths.Vendor, "wpt", relDir.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(root))
        {
            Console.WriteLine($"survey: directory not found: {root}");
            return 0;
        }

        ConformanceServer.Start();

        // Optional filename substring filter (LITE_SURVEY_FILTER) for drilling into one category.
        var nameFilter = Environment.GetEnvironmentVariable("LITE_SURVEY_FILTER");
        var tests = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".xht", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase))
            .Where(f => !IsReferenceFile(f))
            .Where(f => nameFilter is null || Path.GetFileName(f).Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        if (limit > 0) tests = tests.Take(limit).ToList();

        int pass = 0, fail = 0, noref = 0, crash = 0;
        var failed = new List<string>();
        var passedTests = new List<string>();

        // The failure list is capped so a broad survey stays readable. Set LITE_SURVEY_FAIL_LIMIT=0
        // for the full list (or LITE_SURVEY_LIST_PASSES=1 for the passing set) when attributing a
        // regression: comparing the two runs' per-test sets is the only reliable way to see which
        // tests actually flipped, since aggregate counts hide equal-sized wins and losses.
        var failLimit = int.TryParse(Environment.GetEnvironmentVariable("LITE_SURVEY_FAIL_LIMIT"), out var fl)
            ? fl : 40;
        bool listPasses = Environment.GetEnvironmentVariable("LITE_SURVEY_LIST_PASSES") == "1";

        foreach (var file in tests)
        {
            var urlPath = "css/" + Path.GetRelativePath(Path.Combine(ConformancePaths.Vendor, "wpt", "css"), file)
                .Replace('\\', '/');
            var (reference, mismatch) = ResolveReferenceLink(urlPath);
            if (reference is null) { noref++; continue; }

            try
            {
                using var testBmp = Render(urlPath, hideScrollbars: true);
                using var refBmp = Render(reference, hideScrollbars: true);
                var diff = PixelDiff.Compare(refBmp, testBmp);
                var ok = mismatch ? !diff.Match : diff.Match;
                if (ok) { pass++; if (listPasses) passedTests.Add(urlPath); }
                else
                {
                    fail++;
                    if (failLimit <= 0 || failed.Count < failLimit) failed.Add(urlPath);
                    if (Environment.GetEnvironmentVariable("LITE_SURVEY_DUMP") == "1")
                        PixelDiff.WriteFailureArtifacts(SafeName(urlPath), refBmp, testBmp);
                }
            }
            catch (Exception ex)
            {
                crash++;
                if (failLimit <= 0 || failed.Count < failLimit) failed.Add($"{urlPath} (crash: {ex.GetType().Name})");
            }
        }

        int total = pass + fail + crash;
        Console.WriteLine();
        Console.WriteLine($"=== survey {relDir}: {pass}/{total} passed " +
                          $"({(total == 0 ? 0 : 100.0 * pass / total):F1}%), {crash} crashed, {noref} skipped (no ref) ===");
        foreach (var f in failed) Console.WriteLine($"  fail: {f}");
        foreach (var p in passedTests) Console.WriteLine($"  pass: {p}");
        return 0;
    }

    /// <summary>Renders one page to a PNG under artifacts/ — the diagnostic companion to
    /// <see cref="ProbeGeometry"/>. Reading the render is what actually identifies a paint bug;
    /// geometry numbers alone repeatedly point the wrong way.</summary>
    public static int RenderToFile(string urlPath, string? outName = null, int width = Width, int height = Height)
    {
        ConformanceServer.Start();
        return RenderToFile(new NavigationRequest(ResolveRenderUrl(urlPath)), outName ?? SafeName(urlPath), width, height);
    }

    internal static int RenderToFile(NavigationRequest request, string outName, int width, int height)
    {
        ConformanceServer.Start();
        List<Lite.Rendering.PaintLog.Entry> paint;
        Lite.Rendering.PaintLog.Begin();
        try { using var bmp = Render(request, width, height); paint = Lite.Rendering.PaintLog.End(); using (bmp) { SaveRender(bmp, request, outName); } }
        catch { Lite.Rendering.PaintLog.End(); throw; }
        if (Environment.GetEnvironmentVariable("LITE_RENDER_PAINTLOG") is "1")
            foreach (var e in paint)
                Console.WriteLine($"[PAINT] '{Truncate(e.Text)}' x={e.X:F1} y={e.BaselineY:F1} face={e.Typeface} size={e.Size:F1} bold={e.Bold} italic={e.Italic}");
        return 0;

        static string Truncate(string text) => text.Length > 40 ? text[..40] + "…" : text;
    }

    private static void SaveRender(SKBitmap bmp, NavigationRequest request, string outName)
    {
        var dir = ConformancePaths.EnsureArtifacts();
        var path = Path.Combine(dir, outName + ".png");
        using (var image = SKImage.FromBitmap(bmp))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        using (var stream = File.OpenWrite(path))
            data.SaveTo(stream);
        Console.WriteLine($"rendered {request.Method} {request.Url} -> {path}");
    }

    /// <summary>Loads a page, runs its scripts, then prints the geometry of elements matching
    /// a selector — a diagnostic for check-layout-style tests.</summary>
    public static int ProbeGeometry(string urlPath, string selector)
    {
        ConformanceServer.Start();
        return ProbeGeometry(new NavigationRequest(ResolveRenderUrl(urlPath)), selector);
    }

    internal static int ProbeGeometry(NavigationRequest request, string selector, int width = 800, int height = 600)
    {
        ConformanceServer.Start();
        var (_, engine) = Harness.HeadlessPage.Load(request, width, height);
        Harness.HeadlessPage.PumpUntilIdle(engine, 2000);
        engine.Execute($@"
            (function() {{
                var els = document.querySelectorAll('{selector}');
                for (var i=0;i<els.length;i++) {{
                var e = els[i];
                var cs = getComputedStyle(e);
                console.log('[GEOM] ' + (e.id||e.tagName) + ' class=' + JSON.stringify(e.getAttribute('class')) + ' charset=' + document.characterSet +
                        ' offsetW=' + e.offsetWidth + ' offsetH=' + e.offsetHeight +
                        ' offsetLeft=' + e.offsetLeft + ' offsetTop=' + e.offsetTop +
                        ' clientW=' + e.clientWidth + ' clientH=' + e.clientHeight +
                        ' fontSize=' + cs.fontSize + ' fontFamily=' + cs.fontFamily + ' fontWeight=' + cs.fontWeight +
                        ' borderTop=' + cs.borderTopWidth +
                        ' width=' + cs.width + ' marginTop=' + cs.marginTop +
                        ' paddingTop=' + cs.paddingTop + ' paddingBottom=' + cs.paddingBottom +
                        ' lineHeight=' + cs.lineHeight +
                        ' bgColor=' + cs.backgroundColor + ' bgImage=' + cs.backgroundImage +
                        ' bgPos=' + cs.backgroundPosition + ' bgRepeat=' + cs.backgroundRepeat);
                    for (var c=e.firstElementChild; c; c=c.nextElementSibling) {{
                        console.log('[GEOM]   child ' + c.tagName +
                            ' offsetW=' + c.offsetWidth + ' offsetH=' + c.offsetHeight +
                            ' offsetTop=' + c.offsetTop);
                    }}
                }}
            }})();
        ");
        return 0;
    }

    private static bool IsReferenceFile(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.EndsWith("-ref", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith("-notref", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("-ref.", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("ref-", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Renders a served page to a bitmap at the reftest viewport size.
    /// When <paramref name="anchor"/> is given, the page is first laid out and then scrolled so
    /// that the element with that id sits at the top of the viewport (as following its in-page
    /// link would) — this is how Acid2 is meant to be viewed: the smiley face is assembled
    /// ~2600px down the page and only comes into view after jumping to <c>#top</c>.</summary>
    internal static SKBitmap Render(string path, int width = Width, int height = Height, float scrollY = 0, string? anchor = null,
        bool hideScrollbars = false)
        => Render(new NavigationRequest(ResolveRenderUrl(path)), width, height, scrollY, anchor, hideScrollbars);

    internal static SKBitmap Render(NavigationRequest request, int width = Width, int height = Height,
        float scrollY = 0, string? anchor = null, bool hideScrollbars = false)
    {
        // The official userstyle family states its prerequisite sheet through the same
        // flags/PREREQUISITE form the WPT twins use; without the session the renders read
        // the author-less page and every user-stylesheet case failed on white ink.
        var renderPath = Uri.TryCreate(request.Url, UriKind.Absolute, out var renderUrl)
            ? renderUrl.AbsolutePath.TrimStart('/')
            : request.Url;
        var (root, engine) = HeadlessPage.Load(request, width, height, Wpt.WptVisualPage.UserStyleSession(renderPath));
        HeadlessPage.PumpUntilIdle(engine, 2_000);
        var viewport = new Viewport { ViewportHeight = height, HideScrollbars = hideScrollbars };
        if (anchor is not null)
        {
            // First layout establishes box positions (and ContentHeight for the scroll clamp).
            Drawer.DrawToBitmap(width, height, root, viewport).Dispose();
            var target = FindById(root, anchor);
            if (target is not null) scrollY += target.Box.BorderBox.Top;
        }
        if (scrollY > 0)
        {
            if (anchor is null)
                Drawer.DrawToBitmap(width, height, root, viewport).Dispose();   // establish ContentHeight
            viewport.ScrollTo(scrollY);
        }
        Lite.Animation.AnimationEngine.ResetExcept(root);
        Lite.Animation.AnimationEngine.StartAnimations(root);
        Lite.Animation.AnimationEngine.Tick(root);
        return Drawer.DrawToBitmap(width, height, root, viewport);
    }

    private static string ResolveRenderUrl(string path) =>
        Uri.TryCreate(path, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"
            ? url.AbsoluteUri
            : $"{ConformanceServer.BaseUrl}/{path.TrimStart('/')}";

    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Id == id) return node;
        foreach (var child in node.Children)
        {
            var found = FindById(child, id);
            if (found is not null) return found;
        }
        return null;
    }

    private static string SafeName(string path) =>
        new(path.Select(c => c is '/' or '\\' or '.' || Path.GetInvalidFileNameChars().Contains(c)
            ? '_' : c).ToArray());

    private static void Record(SuiteResult result, ManifestEntry entry, bool passed, string detail)
    {
        if (passed && !entry.ExpectedFail)
        {
            result.Passed++;
            Console.WriteLine($"  PASS  {entry.Path}");
        }
        else if (!passed && entry.ExpectedFail)
        {
            result.ExpectedFailures++;
            Console.WriteLine($"  XFAIL {entry.Path} ({entry.Reason ?? "expected"})");
        }
        else if (passed && entry.ExpectedFail)
        {
            result.UnexpectedPasses++;
            result.Problems.Add($"{entry.Path} passes but is annotated expected-fail — update the manifest");
            Console.WriteLine($"  XPASS {entry.Path}");
        }
        else
        {
            result.Failed++;
            result.Problems.Add($"{entry.Path}: {detail}");
            Console.WriteLine($"  FAIL  {entry.Path}: {detail}");
        }
    }
}
