using Lite;
using Lite.Media;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// S8 batch 2 (P10, my custody half): canvas serialization and the script support types.
/// The element-facing methods (toDataURL/toBlob on JsElement, width/height reflection,
/// getClientRects) and the global registrations (ImageData, Path2D) are out of custody and
/// travel as patch requests (docs/html5-phase/patches/s8-b2-*.diff); these pins hold the
/// in-custody behavior independently of that wiring. Getter-order conversion
/// (ReadContextOptions against live JS getters) and the Uint8ClampedArray marshaling need a
/// page engine and are verified by the WPT entries once the patch requests land.
/// </summary>
public static class CanvasScriptTests
{
    // ----- CanvasSerialization ----------------------------------------------------------------

    [Test]
    public static void ToDataUrl_ZeroDimensionReturnsDataColonComma()
    {
        using var bmp = CanvasSerialization.CreateTransparent(4, 4);
        Equal("data:,", CanvasSerialization.ToDataUrl(bmp, 0, 4, null, null));
        Equal("data:,", CanvasSerialization.ToDataUrl(bmp, 4, 0, "image/png", null));
        True(CanvasSerialization.Encode(bmp, 0, 4, null, null) is null);   // toBlob null path
    }

    [Test]
    public static void ToDataUrl_TypeSelectionAndFallback()
    {
        using var bmp = CanvasSerialization.CreateTransparent(4, 4);
        True(CanvasSerialization.ToDataUrl(bmp, 4, 4, null, null).StartsWith("data:image/png;base64,"));
        True(CanvasSerialization.ToDataUrl(bmp, 4, 4, "image/png", null).StartsWith("data:image/png;base64,"));
        True(CanvasSerialization.ToDataUrl(bmp, 4, 4, "bogus", null).StartsWith("data:image/png;base64,"));
        True(CanvasSerialization.ToDataUrl(bmp, 4, 4, "image/example", null).StartsWith("data:image/png;base64,"));
        True(CanvasSerialization.ToDataUrl(bmp, 4, 4, "image/jpeg", null).StartsWith("data:image/jpeg;base64,"));
        Equal("image/png", CanvasSerialization.MimeForType("image/example"));
        Equal("image/jpeg", CanvasSerialization.MimeForType("image/jpeg"));
        Equal("image/png", CanvasSerialization.MimeForType(null));
    }

    [Test]
    public static void ToDataUrl_NullBitmapSerializesTransparentCanvas()
    {
        // WPT toDataURL.nocontext: serialization works before any context exists.
        var url = CanvasSerialization.ToDataUrl(null, 4, 4, null, null);
        True(url.StartsWith("data:image/png;base64,"));
        True(url.Length > "data:image/png;base64,".Length);
    }

    [Test]
    public static void ToDataUrl_JpegQualityChangesTheBytes()
    {
        using var bmp = CanvasSerialization.CreateTransparent(8, 8);
        using (var canvas = new SKCanvas(bmp))
        using (var paint = new SKPaint { Color = SKColors.Blue })
            canvas.DrawRect(0, 0, 8, 8, paint);
        var hi = CanvasSerialization.Encode(bmp, 8, 8, "image/jpeg", 0.99);
        var lo = CanvasSerialization.Encode(bmp, 8, 8, "image/jpeg", 0.01);
        True(hi is not null && lo is not null);
        True(!hi!.AsSpan().SequenceEqual(lo!), "quality 0.99 vs 0.01 must produce different JPEG bytes");
        // Out-of-range quality falls back to the default rather than throwing.
        True(CanvasSerialization.SkiaQuality(2.0) == CanvasSerialization.SkiaQuality(null));
        True(CanvasSerialization.SkiaQuality(0.5) == 50);
    }

    [Test]
    public static void PngEncodeProducesRealPngBytes()
    {
        using var bmp = CanvasSerialization.CreateTransparent(4, 4);
        var bytes = CanvasSerialization.Encode(bmp, 4, 4, "image/png", null);
        True(bytes is not null && bytes.Length > 8);
        // PNG magic: 89 50 4E 47 0D 0A 1A 0A
        True(bytes![0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47);
    }

    // ----- QualityFromJsValue ------------------------------------------------------------------

    [Test]
    public static void QualityFromJsValue_AnyTypeNeverThrows()
    {
        // WPT toDataURL.arguments.1 passes a string as quality and expects no exception.
        JsValue num = 0.5;
        Near(0.5, CanvasScriptTypes.QualityFromJsValue(num) ?? -1.0);
        JsValue high = 0.99;
        Near(0.99, CanvasScriptTypes.QualityFromJsValue(high) ?? -1.0);
        True(CanvasScriptTypes.QualityFromJsValue((JsValue)2.0) is null);       // out of range
        True(CanvasScriptTypes.QualityFromJsValue((JsValue)(-1.0)) is null);
        True(CanvasScriptTypes.QualityFromJsValue((JsValue)"a string") is null); // WebIDL `any`
        True(CanvasScriptTypes.QualityFromJsValue(null) is null);
    }

    // ----- ReadContextOptions ------------------------------------------------------------------

    [Test]
    public static void ReadContextOptions_NonObjectYieldsDefaults()
    {
        var s = CanvasScriptTypes.ReadContextOptions(null);
        True(s.Alpha && !s.Desynchronized && !s.WillReadFrequently && s.ColorSpace == "srgb");
        var s2 = CanvasScriptTypes.ReadContextOptions((JsValue)"not an object");
        True(s2.Alpha && s2.ColorSpace == "srgb");
        // Getter read order against live JS objects needs a page engine; verified by WPT
        // 2d-getcontext-options.html once the S2/S3 patch requests land.
    }

    // ----- JsImageData constructor validation ---------------------------------------------------

    [Test]
    public static void ImageData_WidthHeightConstructor()
    {
        var ok = new JsImageData(2, 3);
        Equal(2, ok.width);
        Equal(3, ok.height);
        Equal(24, ok.Pixels.Length);
        ThrowsWith(() => new JsImageData(0, 1), "zero");
        ThrowsWith(() => new JsImageData(1, 0), "zero");
        ThrowsWith(() => new JsImageData(-1, 2), "negative");
    }

    [Test]
    public static void ImageData_BufferConstructorRejectsNonObjects()
    {
        // Without a page engine a scalar JsValue is not an object: a non-numeric first argument
        // takes the buffer path and must raise TypeError, not a CLR fault. (A numeric first
        // argument is the (w, h) form — see ImageData_LiveConstructorBinding.)
        ThrowsWith(() => new JsImageData((JsValue)"text", (JsValue)1), "Uint8ClampedArray");
        ThrowsWith(() => new JsImageData((JsValue)"text", (JsValue)1, (JsValue)1), "Uint8ClampedArray");
    }

    // ----- JsPath2D ------------------------------------------------------------------------------

    [Test]
    public static void Path2D_ConstructorAndBasicPathMethods()
    {
        var p = new JsPath2D();
        p.moveTo(0, 0);
        p.lineTo(10, 10);
        p.rect(1, 1, 5, 5);
        p.arc(5, 5, 3, 0, System.Math.PI);
        p.closePath();
        True(!p.Path.IsEmpty);
    }

    // ----- live-engine pins -------------------------------------------------------------------------
// These register the globals exactly as the S3 patch request (s8-b2-canvas-globals.diff) will,
// so the JS-facing behavior of the S8-custody types is pinned independently of that patch
// landing. Prototype-chain branding (instanceof ImageData, String(path2d) reading
// '[object Path2D]') needs the JsEngine bootstrap entries and is verified by WPT once the
// patch lands.

private static JsEngine NewPage()
{
    var engine = Parser.ParseChildPage(
        "<!doctype html><body><canvas id=c width=200 height=100></canvas></body></html>",
        isSrcdoc: true, "http://test/", 800, 600).Engine!;
    engine.RawEngine.SetValue("ImageData", typeof(JsImageData));
    engine.RawEngine.SetValue("Path2D", typeof(JsPath2D));
    return engine;
}

private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

[Test]
public static void ImageData_LiveConstructorBinding()
{
    var engine = NewPage();
    engine.RawEngine.Execute("""
        var d = new ImageData(2, 3);
        globalThis.r = d.width + ',' + d.height + ',' + d.data.length + ','
          + (d.data instanceof Uint8ClampedArray ? 'u8c' : 'plain');
        """);
    Equal("2,3,24,u8c", Eval(engine, "r"));
}

[Test]
public static void ImageData_LiveBufferOverloadFallthrough()
{
    // The (Uint8ClampedArray, w) call must fall through the (int, int) overload to the
    // buffer overloads — the binding order the WPT imagedata.html buffer subtests depend on.
    var engine = NewPage();
    engine.RawEngine.Execute("""
        var d = new ImageData(new Uint8ClampedArray(24), 2);
        globalThis.r = d.width + ',' + d.height + ',' + d.data.length;
        """);
    Equal("2,3,24", Eval(engine, "r"));
}

[Test]
public static void ImageData_LiveValidationErrorNames()
{
    var engine = NewPage();
    engine.RawEngine.Execute("""
        function nameOf(f) { try { f(); return 'none'; } catch (e) { return e.name || String(e); } }
        globalThis.r = nameOf(() => new ImageData(0, 1)) + '|'
          + nameOf(() => new ImageData(new Uint8ClampedArray(3), 1)) + '|'
          + nameOf(() => new ImageData(new Uint8ClampedArray(16), 4, 3)) + '|'
          + nameOf(() => new ImageData(new Uint8ClampedArray(16), 3));
        """);
    Equal("IndexSizeError|InvalidStateError|IndexSizeError|IndexSizeError", Eval(engine, "r"));
}

[Test]
public static void ReadContextOptions_LiveGetterOrder()
{
    // WPT 2d-getcontext-options asserts this exact read order on every getContext call.
    var engine = NewPage();
    engine.RawEngine.Execute("""
        globalThis.log = [];
        globalThis.options = {
          get alpha() { log.push('alpha'); return true; },
          get colorSpace() { log.push('colorSpace'); return { toString() { log.push('colorSpace toString'); return 'srgb'; } }; },
          get desynchronized() { log.push('desynchronized'); return false; },
          get willReadFrequently() { log.push('willReadFrequently'); return false; },
        };
        """);
    var settings = CanvasScriptTypes.ReadContextOptions(engine.RawEngine.Evaluate("options"));
    Equal("alpha|colorSpace|colorSpace toString|desynchronized|willReadFrequently", Eval(engine, "log.join('|')"));
    True(settings.Alpha && settings.ColorSpace == "srgb" && !settings.Desynchronized && !settings.WillReadFrequently);
}

[Test]
public static void Path2D_LiveConstructorAndMethods()
{
    var engine = NewPage();
    engine.RawEngine.Execute("""
        var p = new Path2D();
        p.moveTo(0, 0); p.lineTo(10, 10); p.rect(1, 1, 5, 5);
        p.arc(5, 5, 3, 0, Math.PI); p.closePath();
        globalThis.r = 'ok';
        """);
    Equal("ok", Eval(engine, "r"));
}

    // ----- drawSystemFocusRing (S8 batch 4, rulings-batch-15.md §1) ---------------------------

    [Test]
    public static void DrawSystemFocusRing_ApiSurfaceMinimal()
    {
        // Integrator scope ruling 2026-12-22, scope (a): the API surface — method exists,
        // accepts args, doesn't throw — is 2014-target (REC §4.11.4 via the Canvas 2D
        // Context CR Aug 2014). No WPT page asserts presence, so these pins hold the
        // obligation directly.
        var method = typeof(JsCanvasContext2D).GetMethod("drawSystemFocusRing");
        True(method is not null, "drawSystemFocusRing exists on the context");
        Equal(1, method!.GetParameters().Length); // 2014-era arity: (Element element)

        var node = new LayoutNode(null, "CANVAS", "", Parser.ParseFragment("<canvas></canvas>")[0].Style);
        var ctx = new JsCanvasContext2D(node, 4, 4);
        // Scope (a) literally: accepts args, doesn't throw — including null/undefined.
        ctx.drawSystemFocusRing((JsValue)"el");
        ctx.drawSystemFocusRing((JsValue)1);
        ctx.drawSystemFocusRing(JsValue.Null);
        ctx.drawSystemFocusRing(JsValue.Undefined);
        // Scope (b): appearance is profile-excluded — no pixel pins; the default color is
        // recorded for the paint-path follow-up (rulings-batch-15.md §1).
        True(JsCanvasContext2D.DefaultFocusRingColor == SKColors.Black);
    }

private static void ThrowsWith(Action action, string messagePart)
    {
        Exception? caught = null;
        try { action(); } catch (Exception ex) { caught = ex; }
        if (caught is null)
            throw new Exception($"Expected an exception containing \"{messagePart}\" but nothing was thrown");
        if (!caught.Message.Contains(messagePart, StringComparison.OrdinalIgnoreCase))
            throw new Exception($"Expected a message containing \"{messagePart}\" but got \"{caught.Message}\"");
    }

    private static void Near(double expected, double actual)
    {
        if (System.Math.Abs(expected - actual) > 1e-9)
            throw new Exception($"Expected {expected} but got {actual}");
    }
}

