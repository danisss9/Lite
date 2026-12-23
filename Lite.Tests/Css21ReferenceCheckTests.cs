using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Lite.Conformance.Css21;
using Lite.Conformance.Harness;
using Lite.Conformance.Wpt;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The authored-reference judge (Css21/ReferenceCheck.cs): exact comparison only, and
/// no reference without current evidence from an independent browser.</summary>
public static class Css21ReferenceCheckTests
{
    private const string Reference = "css21/refs/border-color-shorthand-001-ref.html";

    private static WptRunner.RunResult Judge(VisualCheck check, SKBitmap final, SKBitmap? before = null) =>
        ReferenceCheck.Judge(check, new RenderSet(final, null, before), null!, "css21-official/html4/unit-probe.htm");

    private static SKBitmap Draw(string page) => WptVisualPage.Render(page, "800x600", hideScrollbars: true, overlayScrollbars: true).Bitmap;

    [Test]
    public static void ReferenceCheck_AcceptsOnlyAnExactRender()
    {
        ConformanceServer.Start();
        using var same = Draw(Reference);
        True(Judge(new VisualCheck(ReferenceCheck.Kind, Target: Reference), same).Passed, "the identical render passes");
        using var off = same.Copy();
        off.SetPixel(400, 300, new SKColor(255, 255, 254));
        True(Judge(new VisualCheck(ReferenceCheck.Kind, Target: Reference), off).Cat == WptRunner.Cat.Fail,
            "one pixel one level off fails: there is no tolerance");
        using var blank = new SKBitmap(800, 600);
        blank.Erase(SKColors.White);
        True(Judge(new VisualCheck(ReferenceCheck.Kind, Target: Reference), blank).Cat == WptRunner.Cat.Fail, "a blank page fails");
    }

    [Test]
    public static void ReferenceCheck_NeverPassesWhatItCannotJudge()
    {
        ConformanceServer.Start();
        using var same = Draw(Reference);
        var check = new VisualCheck(ReferenceCheck.Kind, Target: Reference);
        void Unsupported(VisualCheck c, string why) => True(Judge(c, same, same).Cat == WptRunner.Cat.Unsupported, why);
        Unsupported(check with { Target = null }, "no reference named");
        Unsupported(check with { Target = "css21/refs/no-such-page.html" }, "missing page");
        Unsupported(check with { Target = "css21/sanity.html" }, "outside the reviewed folder");
        Unsupported(check with { Target = "css21/refs/../sanity.html" }, "path escape");
        Unsupported(check with { Interaction = new InteractionSpec("hover") }, "an interaction without an at-rest reference");
        Unsupported(check with { Frames = new() { ["mid"] = Reference } }, "a frame the protocol did not render");
        // Every frame counts: the right final state does not excuse a wrong state before it.
        using var blank = new SKBitmap(800, 600);
        blank.Erase(SKColors.White);
        True(Judge(check with { Interaction = new InteractionSpec("hover"), Frames = new() { ["before"] = Reference } }, same, blank).Cat ==
             WptRunner.Cat.Fail, "a wrong at-rest render fails");
    }

    [Test]
    public static void ReferencePages_AreUsedAndAgreeWithAnIndependentBrowser()
    {
        var cases = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest("Css21/css21-pass-conditions.json")))!["cases"]!
            .AsArray().OfType<JsonObject>().Where(c => c["check"]?["kind"]?.GetValue<string>() == ReferenceCheck.Kind).ToList();
        var evidence = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest("Css21/css21-reference-evidence.json")))!["entries"]!
            .AsArray().OfType<JsonObject>().ToLookup(e => e["path"]!.GetValue<string>());
        var used = new HashSet<string>(StringComparer.Ordinal);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        string Hash(string page)
        {
            if (hashes.TryGetValue(page, out var known)) return known;
            var file = ConformanceServer.ResolveFile("/" + page);
            True(file is not null, $"no such page: {page}");
            // Line endings are normalised, as scripts/css21-reference-evidence.py does.
            var bytes = File.ReadAllBytes(file!);
            var lf = bytes.Where((b, i) => !(b == '\r' && i + 1 < bytes.Length && bytes[i + 1] == '\n')).ToArray();
            return hashes[page] = Convert.ToHexString(SHA256.HashData(lf)).ToLowerInvariant();
        }
        foreach (var c in cases)
        {
            var path = c["path"]!.GetValue<string>();
            var check = c["check"]!;
            var references = new[] { check["target"]!.GetValue<string>() }
                .Concat((check["frames"] as JsonObject ?? []).Select(f => f.Value!.GetValue<string>())).ToList();
            foreach (var reference in references)
            {
                True(ReferenceCheck.IsReferencePath(reference), $"{path}: {reference} is outside {ReferenceCheck.Folder}");
                used.Add(reference);
                var rows = evidence[path].Where(e => e["reference"]!.GetValue<string>() == reference).ToList();
                True(rows.Count > 0, $"{path}: no browser evidence for {reference}; run scripts/css21-reference-evidence.py --write");
                foreach (var row in rows)
                {
                    True(row["referenceSha256"]!.GetValue<string>() == Hash(reference), $"{reference} changed since its evidence");
                    // The vendored suites are absent on a bare checkout; their hashes are pinned elsewhere.
                    if (ConformanceServer.ResolveFile("/" + path) is not null)
                        True(row["pathSha256"]!.GetValue<string>() == Hash(path), $"{path} changed since its evidence");
                    True(row["brokenPixels"]!.GetValue<int>() > 0, $"{reference} also accepts a broken {path}");
                    True(row["diffPixels"]!.GetValue<int>() == 0 || row["explanation"] is not null,
                        $"{path} differs from {reference} in the browser without a reviewed explanation");
                }
            }
        }
        foreach (var file in Directory.EnumerateFiles(Path.Combine(ConformancePaths.Overrides, "css21", "refs"), "*.html"))
            True(used.Contains(ReferenceCheck.Folder + Path.GetFileName(file)), $"unused reference page {Path.GetFileName(file)}");
    }
}
