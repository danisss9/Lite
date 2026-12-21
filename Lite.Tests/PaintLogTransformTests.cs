using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the paint log's fidelity for runs the painter draws under a canvas transform
/// of its own: CSS 2.1 §15.5 italic synthesis translates the canvas to the run's origin and
/// skews it, so the run draws at the transform-local origin in an upright face. The log must
/// still read the run's true page position and the slant actually drawn — font-matching-rule-014's
/// "slanted box below" reading turned on exactly this (the run logged at (0,0), upright, was
/// invisible to every judge that filters runs by position or style).</summary>
public static class PaintLogTransformTests
{
    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "Lite.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    private static List<Lite.Rendering.PaintLog.Entry> RenderPaint(string css, string body, out LayoutNode root)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>{css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        Lite.Rendering.PaintLog.Begin();
        List<Lite.Rendering.PaintLog.Entry> paint;
        try
        {
            Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        }
        finally
        {
            paint = Lite.Rendering.PaintLog.End();
        }
        root = page.Root;
        return paint;
    }

    private static float InstructionBottom(LayoutNode root, string sentenceStart)
    {
        LayoutNode? found = null;
        void Walk(LayoutNode node)
        {
            if (found is null && !node.TagName.StartsWith('#') && node.TagName == "P")
                found = node;
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        True(found is not null, $"instruction paragraph '{sentenceStart}' not found");
        return found!.Box.BorderBox.Bottom;
    }

    [Test]
    public static void PaintLog_SynthesizedItalicRunReadsTruePositionAndSlant()
    {
        // Ahem carries a single upright face, so an italic request resolves to it and the
        // painter synthesizes the oblique (§15.5) — the same shape font-matching-rule-014
        // deposits with its MissingItalicOblique face.
        Lite.Layout.FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        const string sentence = "Test passes if there is a slanted box below.";
        const string body = "<p>Test passes if there is a slanted box below.</p><div>X</div>";

        var paint = RenderPaint("div { font-family: Ahem; font-style: italic }", body, out var root);
        var bottom = InstructionBottom(root, sentence);
        var run = paint.Single(e => e.Text == "X");
        Equal("Ahem", run.Typeface);
        True(run.BaselineY > bottom,
            $"the synthesized run must read at its true page position below the instructions (bottom {bottom:F1}), got y={run.BaselineY:F1}");
        True(run.X > 0f, $"the synthesized run must not read at the transform-local x=0, got x={run.X:F1}");
        True(run.Italic, "the synthesized oblique must read as the slanted run the painter drew, not the upright face");

        // Control: the same face without the italic request draws untransformed — the log
        // reads it upright at its true position, so the scope above neither leaks nor invents.
        var upright = RenderPaint("div { font-family: Ahem }", body, out var root2);
        var bottom2 = InstructionBottom(root2, sentence);
        var control = upright.Single(e => e.Text == "X");
        True(!control.Italic, "without the italic request the same face reads upright");
        True(control.BaselineY > bottom2 && control.X > 0f,
            $"the untransformed run reads at its true position, got ({control.X:F1},{control.BaselineY:F1})");
    }
}
