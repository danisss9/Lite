using Lite.Conformance.Harness;
using Lite.Conformance.Wpt;
using Lite.Models;
using SkiaSharp;

namespace Lite.Conformance.Css21;

/// <summary>The authored-reference judge (check kind <c>reference</c>): a hand-written page in
/// <c>overrides/css21/refs/</c> draws what the case's stated condition describes, using simple
/// boxes, plain text and images and never the feature under test, and the case passes only
/// when its render equals that page exactly — no pixel tolerance, no budget, no allowance.
/// <list type="bullet">
/// <item><c>Target</c> is the reference for the final render. <c>Frames</c> adds references
/// for the other renders of a scroll or interaction protocol: <c>before</c> (at rest, or not
/// scrolled), <c>mid</c> (the first scroll phase, or the released button) and <c>state-N</c>
/// (the N-th further interacted state).</item>
/// <item><c>ScrollReference</c> scrolls the reference the way the case is scrolled, for pages
/// whose scrolled state includes scrollbars or fixed content.</item>
/// </list>
/// Every reference is compared with the case in an independent browser first
/// (<c>scripts/css21-reference-evidence.py</c> writes <c>Css21/css21-reference-evidence.json</c>),
/// because a page drawn by the engine under test could share its bug. Whatever cannot be
/// judged — a missing page, a reference that paints one flat colour, a frame the protocol did
/// not render — is unsupported or a failure, never a pass.</summary>
internal static class ReferenceCheck
{
    internal const string Kind = "reference";
    internal const string Folder = "css21/refs/";

    internal static WptRunner.RunResult Judge(VisualCheck check, RenderSet renders, LayoutNode root, string path)
    {
        if (check.Target is not { } target)
            return Unsupported("the reviewed entry names no reference page");
        var frames = new List<(string Name, SKBitmap Actual, string Reference, bool Scrolled)>
        {
            ("final render", renders.Final, target, check.ScrollReference),
        };
        foreach (var (key, reference) in check.Frames ?? [])
        {
            if (Frame(key, renders) is not { } actual)
                return Unsupported($"the protocol rendered no '{key}' frame");
            frames.Add((key, actual, reference, false));
        }
        // A two-state condition judged in one state only would accept a page that never changes.
        if ((check.Interaction is not null || check.Scroll is not null) && check.Frames is not { Count: > 0 })
            return Unsupported("an interaction or scroll protocol needs a reference for the state before it");
        var subtests = new List<SubtestEvidence>();
        foreach (var (name, actual, reference, scrolled) in frames)
        {
            if (!IsReferencePath(reference) || ConformanceServer.ResolveFile("/" + reference) is null)
                return Unsupported($"reference page not found: {reference}");
            var assertion = $"{name} equals the authored reference {reference}";
            using var expected = Draw(reference, actual.Width, actual.Height, scrolled ? check.Scroll : null);
            if (IsFlat(expected))
                return Unsupported($"the reference paints one flat colour: {reference}");
            var comparison = PixelDiff.Compare(expected, actual, tolerance: 0, pixelBudget: 0);
            if (comparison.Match)
            {
                subtests.Add(new(assertion, 0, null));
                continue;
            }
            var artifact = $"css21-reference-{Path.GetFileNameWithoutExtension(path)}-{(path.StartsWith("css/", StringComparison.Ordinal) ? "wpt" : "official")}-{name.Replace(' ', '-')}";
            PixelDiff.WriteFailureArtifacts(artifact, expected, actual, tolerance: 0);
            var detail = comparison.Detail ?? $"{comparison.DiffPixels} pixels differ";
            subtests.Add(new(assertion, 1, detail));
            return new(WptRunner.Cat.Fail, $"{assertion}: {detail}", subtests.Count, 1, subtests, 0);
        }
        return new(WptRunner.Cat.Pass, $"the render equals the authored reference {target}", subtests.Count, 0, subtests, 0);
    }

    internal static bool IsReferencePath(string reference) =>
        reference.StartsWith(Folder, StringComparison.Ordinal) && !reference.Contains("..", StringComparison.Ordinal);

    internal static SKBitmap? Frame(string key, RenderSet renders) => key switch
    {
        "before" => renders.Before,
        "mid" => renders.Mid,
        _ when key.StartsWith("state-", StringComparison.Ordinal) && int.TryParse(key["state-".Length..], out var n) &&
               n >= 1 && renders.States is { } states && n <= states.Count => states[n - 1].Bitmap,
        _ => null,
    };

    /// <summary>A reference that paints a single colour cannot tell a correct page from a
    /// blank one.</summary>
    internal static bool IsFlat(SKBitmap bitmap)
    {
        var pixels = bitmap.Pixels;
        return pixels.Length == 0 || Array.TrueForAll(pixels, p => p == pixels[0]);
    }

    private static SKBitmap Draw(string reference, int width, int height, ScrollSpec? scroll)
    {
        var page = scroll?.To.StartsWith("page-", StringComparison.Ordinal) == true;
        var (bitmap, root, mid, before, _, _) = WptVisualPage.Render(reference, $"{width}x{height}",
            elementScroll: page ? null : scroll,
            pageScroll: page ? root => VisualChecks.PageScrollExtent(scroll!.To, root, width, height) : null,
            hideScrollbars: true, overlayScrollbars: true);
        mid?.Dispose();
        before?.Dispose();
        // A server's error page is a page too; judging against it would only say 'pixels differ'.
        if (!IsReferenceDocument(root))
        {
            bitmap.Dispose();
            throw new InvalidDataException($"The reference page did not load: {reference}");
        }
        return bitmap;
    }

    private static bool IsReferenceDocument(LayoutNode node) =>
        node.TagName == "TITLE" && node.DomNode?.TextContent.Contains("authored reference", StringComparison.Ordinal) == true ||
        node.Children.Exists(IsReferenceDocument);

    private static WptRunner.RunResult Unsupported(string detail) =>
        new(WptRunner.Cat.Unsupported, $"Reference check: {detail}", 0, 0);
}
