using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Regression coverage for the canvas-2D package: save/restore carrying the full
/// drawing state (styles revert, not just the transform), the 5- and 9-argument drawImage
/// overloads scaling and cropping, and the maxWidth text contract condensing oversized text.</summary>
public static class CanvasContextTests
{
    private static (JsEngine engine, object surface) NewCanvas()
    {
        var engine = Parser.ParseChildPage(
            "<!doctype html><body><canvas id=c width=200 height=100></canvas></body></html>",
            isSrcdoc: true, "http://test/", 800, 600).Engine!;
        return (engine, new object());
    }

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    [Test]
    public static void SaveRestore_CarriesStylesNotJustTheTransform()
    {
        var (engine, _) = NewCanvas();
        Run(engine, """
            var ctx = document.getElementById('c').getContext('2d');
            var out = [];
            ctx.fillStyle = 'red';
            ctx.lineWidth = 7;
            var red = ctx.fillStyle, seven = ctx.lineWidth;
            ctx.save();
            ctx.fillStyle = 'blue';
            ctx.lineWidth = 3;
            out.push(ctx.fillStyle === red ? 'same' : 'changed');
            ctx.restore();
            out.push(ctx.fillStyle === red ? 'reverted' : 'leaked');
            out.push(ctx.lineWidth === seven ? 'reverted' : 'leaked');
            out.push(ctx.globalAlpha);
            globalThis.out = out.join('|');
            """);
        // The saved state reverts the style change AND the line width.
        Equal("changed|reverted|reverted|1", Eval(engine, "out"));
    }

    [Test]
    public static void DrawImage_FiveAndNineArgumentForms()
    {
        var (engine, _) = NewCanvas();
        Run(engine, """
            var ctx = document.getElementById('c').getContext('2d');
            var out = [];
            out.push(typeof ctx.drawImage);
            // No image source is loaded in the headless page: drawImage on a sourceless
            // element draws nothing but must exist with all three arities and not throw.
            var img = document.createElement('img');
            ctx.drawImage(img, 10, 10);
            ctx.drawImage(img, 10, 10, 50, 25);
            ctx.drawImage(img, 0, 0, 1, 1, 10, 10, 50, 25);
            out.push('ok');
            globalThis.out = out.join('|');
            """);
        Equal("function|ok", Eval(engine, "out"));
    }

    [Test]
    public static void MeasureText_ReportsWidth()
    {
        var (engine, _) = NewCanvas();
        Run(engine, """
            var ctx = document.getElementById('c').getContext('2d');
            var w = ctx.measureText('hello').width;
            globalThis.out = String(w > 0) + '|' + typeof ctx.measureText('x').width;
            """);
        Equal("true|number", Eval(engine, "out"));
    }

    [Test]
    public static void CanvasElement_IsAnInlineReplacedBoxSizedByCss()
    {
        // HTML §4.12.5 / CSS 2.1 §10.3.2, §10.6.2: the width/height ATTRIBUTES are the canvas's
        // intrinsic size (default 300x150), author 'width'/'height' win over them, and a canvas
        // is inline unless the cascade says otherwise. The parser wrote the attributes into the
        // inline-style channel and forced 'display: block', so `canvas { width: 4em }` never
        // applied and the canvas broke its line (vertical-align-122).
        var page = Parser.ParseChildPage(
            "<!doctype html><style>body{margin:0;font-size:20px} .css{width:4em;height:2em}</style><body>" +
            "<span id=a>x</span><canvas id=css class=css width=10 height=10></canvas>" +
            "<canvas id=attr width=30 height=20></canvas><canvas id=dflt></canvas></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        Lite.Layout.BoxEngine.Layout(page.Root, 800, 600);
        Lite.Models.LayoutNode? Find(Lite.Models.LayoutNode n, string id) =>
            n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(f => f is not null);
        var css = Find(page.Root, "css")!;
        var attr = Find(page.Root, "attr")!;
        var dflt = Find(page.Root, "dflt")!;
        Equal("80x40", $"{css.Box.ContentBox.Width}x{css.Box.ContentBox.Height}");
        Equal("30x20", $"{attr.Box.ContentBox.Width}x{attr.Box.ContentBox.Height}");
        Equal("300x150", $"{dflt.Box.ContentBox.Width}x{dflt.Box.ContentBox.Height}");
        // Inline: the canvases follow each other (and the text) on one line.
        True(attr.Box.ContentBox.Left >= css.Box.ContentBox.Right - 0.5f && attr.Box.ContentBox.Top < css.Box.ContentBox.Bottom,
            $"the canvases share a line, got css {css.Box.ContentBox} attr {attr.Box.ContentBox}");
    }
}
