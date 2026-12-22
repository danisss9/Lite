using Lite;
using Lite.Layout;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Batch s7-4 pins (rulings-batch-s7-4.md). P1: GetBorderSideWidth honours presentational-hint
/// keys (HintAppliedProps) in layout geometry, paint and getComputedStyle used reads, while
/// cascade-marked keys stay excluded (the Acid2 guard) and unmarked inline mutations keep
/// working. P2: headless EnsureLayout recurses into ChildPage roots mirroring the paint path
/// (PaintIframe → DrawToBitmap), so parent-realm computed-style reads of child-document
/// elements see laid-out used values; display:none subtrees stay unlaid-out, as in paint.
/// </summary>
public static class Html5S74HintBorderChildLayoutTests
{
    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Attributes.TryGetValue("id", out var value) && value == id) return node;
        foreach (var child in node.Children)
            if (FindById(child, id) is { } hit) return hit;
        return null;
    }

    // ── P1: hint-marked border widths are honoured (REC §14.3; rulings-batch-s1-15.md R6/R7) ──

    [Test]
    public static void HrSizeHint_WidthHonoredInGeometryAndComputedStyle()
    {
        // REC §14.3.12 via Parser.cs: <hr size=4 color=red> hints border-*-width: 2px (size ÷ 2)
        // on all four sides, beating the UA sheet's 1px inset rule. Before P1 the hint key was
        // excluded from GetBorderSideWidth, so geometry/paint/used reads could not see it.
        var page = Parser.ParseChildPage("<!doctype html><hr id=h size=4 color=red>", true, "http://p.test/", 400, 300);
        var hr = FindById(page.Root, "h")!;
        True(hr.HintAppliedProps.Contains("border-top-width"), "hr size hint was not stamped");
        Drawer.DrawToBitmap(400, 300, page.Root, new Viewport { ViewportHeight = 300 }).Dispose();
        True(Math.Abs(hr.Box.Border.Top - 2f) < 0.01f, $"hr size=4 hint: top should be 2px, got {hr.Box.Border.Top}");
        True(Math.Abs(hr.Box.Border.Right - 2f) < 0.01f, $"hr size=4 hint: right should be 2px, got {hr.Box.Border.Right}");
        True(Math.Abs(hr.Box.Border.Bottom - 2f) < 0.01f, $"hr size=4 hint: bottom should be 2px, got {hr.Box.Border.Bottom}");
        True(Math.Abs(hr.Box.Border.Left - 2f) < 0.01f, $"hr size=4 hint: left should be 2px, got {hr.Box.Border.Left}");
        // getComputedStyle used-value read (JsComputedStyle reads Box.Border).
        Equal("2px", new JsComputedStyle(hr).getPropertyValue("border-top-width"));
    }

    [Test]
    public static void HrSizeOneHint_ZeroBottomWidthHonored_OtherSidesKeepUa()
    {
        // <hr size=1> without color/noshade hints ONLY border-bottom-width: 0px (Parser.cs
        // §14.3.12); the other three sides keep the UA 1px. Both-ways pin.
        var page = Parser.ParseChildPage("<!doctype html><hr id=h size=1>", true, "http://p.test/", 400, 300);
        var hr = FindById(page.Root, "h")!;
        Drawer.DrawToBitmap(400, 300, page.Root, new Viewport { ViewportHeight = 300 }).Dispose();
        True(Math.Abs(hr.Box.Border.Bottom - 0f) < 0.01f, $"hr size=1: bottom should be 0px, got {hr.Box.Border.Bottom}");
        True(Math.Abs(hr.Box.Border.Top - 1f) < 0.01f, $"hr size=1: top should stay UA 1px, got {hr.Box.Border.Top}");
    }

    [Test]
    public static void CascadeMarkedBorderWidth_StillExcluded_Acid2Guard()
    {
        // A cascade-channel write (CascadeAppliedProps marking) must NOT be honoured here —
        // that exclusion is the Acid2 pseudo/anonymous-box constraint. Author CSS says 3px;
        // the marked 5px override must lose to node.Style.
        var page = Parser.ParseChildPage("<!doctype html><style>hr{border:3px solid}</style><hr id=h>", true, "http://p.test/", 400, 300);
        var hr = FindById(page.Root, "h")!;
        hr.StyleOverrides["border-top-width"] = "5px";
        hr.CascadeAppliedProps.Add("border-top-width");
        Drawer.DrawToBitmap(400, 300, page.Root, new Viewport { ViewportHeight = 300 }).Dispose();
        True(Math.Abs(hr.Box.Border.Top - 3f) < 0.01f,
            $"cascade-marked override must stay excluded: expected 3px, got {hr.Box.Border.Top}");
    }

    [Test]
    public static void UnmarkedInlineBorderWidth_StillHonored()
    {
        // The pre-existing inline-mutation channel (unmarked StyleOverrides key) must keep
        // working exactly as before P1.
        var page = Parser.ParseChildPage("<!doctype html><style>hr{border:3px solid}</style><hr id=h>", true, "http://p.test/", 400, 300);
        var hr = FindById(page.Root, "h")!;
        hr.StyleOverrides["border-top-width"] = "5px"; // unmarked, as JsStyle.Set leaves it
        Drawer.DrawToBitmap(400, 300, page.Root, new Viewport { ViewportHeight = 300 }).Dispose();
        True(Math.Abs(hr.Box.Border.Top - 5f) < 0.01f,
            $"unmarked inline override must be honoured: expected 5px, got {hr.Box.Border.Top}");
    }

    // ── P2: headless EnsureLayout recurses into ChildPage roots (rulings-batch-s7-4.md P2) ──

    [Test]
    public static void HeadlessParentRealmComputedStyle_SeesChildLayout()
    {
        // No DrawToBitmap anywhere: headless. Before any layout the child boxes are zero
        // (verified: BoxDimensions is a struct, never laid out at parse). The frame is CSS-sized
        // 200×100 (border 0) and the child body margin is zeroed, so the 50%-wide div must read
        // 100px once the child root is laid out at the frame's content box — vs 0px when nothing
        // lays it out. getComputedStyle triggers EnsureLayout through the static JsEngine.Instance,
        // the same condition the conformance harness runs under (HeadlessPage.cs).
        var page = Parser.ParseChildPage(
            "<!doctype html><style>iframe{width:200px;height:100px;border:0}</style>" +
            "<iframe id=f srcdoc=\"<!doctype html><body style='margin:0'><div id=inside style='width:50%'>x</div></body>\"></iframe>",
            true, "http://p.test/", 400, 300);
        True(FindById(page.Root, "f")?.ChildPage is not null, "srcdoc iframe has no child page after parse");
        var saved = JsEngine.Instance;
        try
        {
            JsEngine.Instance = page.Engine;
            page.Engine.RawEngine.Execute(
                "var f = document.getElementById('f');" +
                "var el = f.contentDocument.getElementById('inside');" +
                "globalThis.readWidth = f.contentWindow.getComputedStyle(el).width;");
            Equal("100px", page.Engine.RawEngine.GetValue("readWidth").ToString());
        }
        finally { JsEngine.Instance = saved; }
    }

    [Test]
    public static void HeadlessNestedIframe_RecursionReachesGrandchild()
    {
        // Nested frames built by script (avoids three-level attribute quoting). The grandchild
        // frame is sized by width/height ATTRIBUTES (presentational hints reach layout — the
        // IframeTests 304px pattern), the grandchild body margin is zeroed, and its div is 50%
        // of the 100px content box → 50px. The recursion must lay out the child root before
        // descending into it, so the grandchild frame's own content box exists when its
        // ChildPage is laid out. (Script-set inline styles on child-document elements are a
        // separate pre-existing style-channel gap — not this patch's scope; see rulings.)
        var page = Parser.ParseChildPage(
            "<!doctype html><style>iframe{width:200px;height:100px;border:0}</style>" +
            "<iframe id=f srcdoc=\"<!doctype html><div id=host></div>\"></iframe>",
            true, "http://p.test/", 400, 300);
        True(FindById(page.Root, "f")?.ChildPage is not null, "outer iframe has no child page");
        var saved = JsEngine.Instance;
        try
        {
            JsEngine.Instance = page.Engine;
            page.Engine.RawEngine.Execute(
                "var f = document.getElementById('f');" +
                "var doc = f.contentDocument;" +
                "var g = doc.createElement('iframe');" +
                "g.id = 'g';" +
                "g.setAttribute('width', '100');" +
                "g.setAttribute('height', '50');" +
                "g.setAttribute('srcdoc', '<!doctype html><body style=\"margin:0\"><div id=deep style=\"width:50%\">x</div></body>');" +
                "doc.getElementById('host').appendChild(g);");
            page.Engine.DrainTree(); // let the inserted iframe load its srcdoc
            page.Engine.RawEngine.Execute(
                "var f = document.getElementById('f');" +
                "var g = f.contentDocument.getElementById('g');" +
                "var el = g.contentDocument.getElementById('deep');" +
                "globalThis.deepWidth = f.contentWindow.getComputedStyle(el).width;");
            Equal("50px", page.Engine.RawEngine.GetValue("deepWidth").ToString());
        }
        finally { JsEngine.Instance = saved; }
    }
}
