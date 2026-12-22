using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using SkiaSharp;

namespace Lite.Media;

/// <summary>The converted getContext("2d", options) settings (HTML 5.0 §4.11.4's
/// CanvasRenderingContext2DSettings dictionary conversion).</summary>
public sealed record CanvasContextSettings(
    bool Alpha = true,
    string ColorSpace = "srgb",
    bool Desynchronized = false,
    bool WillReadFrequently = false);

/// <summary>
/// Script-facing canvas support types (S8 batch 2, P10): the getContext options conversion,
/// ImageData with its constructor validation, and a minimal Path2D. Registered as globals by
/// the S3 patch request (s8-b2-canvas-globals.diff); the element-facing methods delegate to
/// <see cref="CanvasSerialization"/>.
/// </summary>
public static class CanvasScriptTypes
{
    /// <summary>
    /// WebIDL dictionary conversion for getContext("2d", options): members are read in
    /// lexicographical order — alpha, colorSpace (converted via toString immediately), then
    /// desynchronized, willReadFrequently — on EVERY call, including cache hits (WPT
    /// 2d-getcontext-options asserts the exact read order twice). Each getter is invoked
    /// exactly once; the returned value is reused.
    /// </summary>
    public static CanvasContextSettings ReadContextOptions(JsValue? options)
    {
        var settings = new CanvasContextSettings();
        if (options is null || !options.IsObject()) return settings;

        var alpha = options.Get("alpha");
        if (!alpha.IsUndefined()) settings = settings with { Alpha = alpha.AsBoolean() };

        var colorSpace = options.Get("colorSpace");
        if (!colorSpace.IsUndefined())
        {
            // DOMString conversion calls the value's toString here, before the next member.
            settings = settings with { ColorSpace = colorSpace.AsString() };
        }

        var desynchronized = options.Get("desynchronized");
        if (!desynchronized.IsUndefined()) settings = settings with { Desynchronized = desynchronized.AsBoolean() };

        var willReadFrequently = options.Get("willReadFrequently");
        if (!willReadFrequently.IsUndefined()) settings = settings with { WillReadFrequently = willReadFrequently.AsBoolean() };

        return settings;
    }

    /// <summary>
    /// The toDataURL/toBlob quality argument is WebIDL `any`: a number in [0,1] is used, anything
    /// else (absent, string, out of range) falls back to the default (WPT toDataURL.arguments.1
    /// passes a string as the second argument and expects no exception).
    /// </summary>
    public static double? QualityFromJsValue(JsValue? quality)
    {
        if (quality is null || !quality.IsNumber()) return null;
        var value = quality.AsNumber();
        return value >= 0.0 && value <= 1.0 ? value : null;
    }
}

/// <summary>
/// ImageData (HTML 5.0 §4.11.4's canvas pixel data) with the WPT imagedata.html constructor
/// validation. Registered as the `ImageData` global by the S3 patch request.
///
/// Binding constraints discovered against the live host interop (Lite/Scripting/QuickJsInterop.cs),
/// which shape this type:
/// - Host constructors are selected by ARITY ONLY (candidates are ordered by parameter count and
///   the first whose arity matches wins; argument conversion never falls through), so the
///   (w, h) and (buffer, w) WebIDL overloads — both two arguments — cannot coexist as separate
///   C# constructors. A single constructor discriminates manually on the first argument.
/// - An object argument converted to a numeric parameter yields a silent sentinel (NaN cast),
///   not a conversion failure — another reason overloads cannot discriminate.
/// - A thrown error only surfaces to script with its .name intact when it carries an
///   engine-attached error object (JavaScriptException : QuickJsException passes
///   error.Native as the boundary's ErrorValue; a scalar error degrades to InternalError).
///   The engine is therefore captured from the constructor's own JsValue arguments rather
///   than the JsEngine.Instance singleton (which child-page parses save and restore).
///
/// Constructibility of ImageData in the 2014 REC text is a recorded uncertainty
/// (rulings-batch-13.md); the manifest classifies imagedata.html included (2026-11-05 review)
/// and the validation rules follow the WPT vectors.
/// </summary>
public class JsImageData
{
    private readonly double[] _pixels;
    private readonly Engine? _engine;
    private JsValue? _dataArray;

    /// <summary>
    /// new ImageData(w, h) when the first argument is a number; new ImageData(buffer, w[, h])
    /// otherwise. Zero dimensions raise IndexSizeError; a buffer whose length is not a multiple
    /// of 4 raises InvalidStateError; a length mismatch against 4*w[*h] raises IndexSizeError.
    /// </summary>
    public JsImageData(JsValue widthOrData, JsValue heightOrWidth, JsValue? height = null)
    {
        _engine = widthOrData.Engine ?? heightOrWidth.Engine ?? height?.Engine;
        if (widthOrData.IsNumber())
        {
            if (height is not null && !height.IsUndefined())
                throw TypeError("Failed to construct 'ImageData': no overload takes (number, number, number).");
            var w = ToDimension(widthOrData);
            var h = ToDimension(heightOrWidth);
            if (w == 0 || h == 0)
                throw DomError("IndexSizeError",
                    $"Failed to construct 'ImageData': The input width ({w}) or height ({h}) is zero.");
            if (w < 0 || h < 0)
                throw DomError("IndexSizeError",
                    $"Failed to construct 'ImageData': The input width ({w}) or height ({h}) is negative.");
            width = w;
            this.height = h;
            _pixels = new double[checked(4L * w * h)];
            return;
        }

        // Buffer path: new ImageData(buffer, w) derives the height; (buffer, w, h) checks it.
        if (!widthOrData.IsObject())
            throw TypeError("Failed to construct 'ImageData': parameter 1 is not of type 'Uint8ClampedArray'.");
        if (!heightOrWidth.IsNumber())
            throw TypeError("Failed to construct 'ImageData': parameter 2 is not of type 'unsigned long'.");
        var count = BufferLength(widthOrData);
        if (count % 4 != 0)
            throw DomError("InvalidStateError",
                $"Failed to construct 'ImageData': The input data length ({count}) is not a multiple of 4.");
        var bw = ToDimension(heightOrWidth);
        int bh;
        if (height is null || height.IsUndefined())
        {
            if (bw == 0)
                throw DomError("IndexSizeError", "Failed to construct 'ImageData': The input width is zero.");
            if (count % (4L * bw) != 0)
                throw DomError("IndexSizeError",
                    $"Failed to construct 'ImageData': The input data length ({count}) is not a multiple of 4 * width ({bw}).");
            bh = (int)(count / (4L * bw));
        }
        else
        {
            if (!height.IsNumber())
                throw TypeError("Failed to construct 'ImageData': parameter 3 is not of type 'unsigned long'.");
            bh = ToDimension(height);
            if (bw == 0 || bh == 0)
                throw DomError("IndexSizeError",
                    $"Failed to construct 'ImageData': The input width ({bw}) or height ({bh}) is zero.");
            if (count != 4L * bw * bh)
                throw DomError("IndexSizeError",
                    $"Failed to construct 'ImageData': The input data length ({count}) does not equal 4 * width ({bw}) * height ({bh}).");
        }
        width = bw;
        this.height = bh;
        _pixels = new double[count];
        for (var i = 0; i < count; i++)
        {
            var v = widthOrData.Get(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _pixels[i] = v.IsNumber() ? v.AsNumber() : 0.0;
        }
    }

    private static int ToDimension(JsValue value)
    {
        var number = value.AsNumber();
        return double.IsNaN(number) || double.IsInfinity(number) ? 0 : (int)number;
    }

    private static long BufferLength(JsValue data)
    {
        var length = data.Get("length");
        return length.IsNumber() ? (long)length.AsNumber() : 0L;
    }

    // Engine-attached error forms: only an error object created on the calling engine survives
    // the host boundary with its .name intact (see the type remark). Without an engine (C#-side
    // construction in unit tests) the singleton forms degrade to a plain message error.
    private Exception DomError(string name, string message) =>
        _engine is { } eng ? JsErrors.Dom(eng, name, message) : JsErrors.Dom(name, message);

    private Exception TypeError(string message) =>
        _engine is { } eng ? JsErrors.Native(eng, "TypeError", message) : JsErrors.Native("TypeError", message);

    // Lowercase names: the interop binds the C# member name verbatim and JS reads
    // imageData.width / imageData.height (WPT imagedata.html).
    public int width { get; }
    public int height { get; }

    /// <summary>
    /// The pixel array as a real Uint8ClampedArray (WPT imagedata asserts
    /// `data instanceof Uint8ClampedArray`): constructed lazily on the capturing engine at
    /// first read and cached, so repeated reads return the same object. Without an engine
    /// (C#-side construction) the plain pixel array is returned. Mutations through the JS
    /// array do not write back to the C# pixels — the putImageData path is an engine gap
    /// tracked in the batch-2 rulings.
    /// </summary>
    public object data
    {
        get
        {
            if (_dataArray is not null) return _dataArray;
            if (_engine is null) return _pixels;
            // ConvertToNative materializes a double[] as a real JS array, which the typed-array
            // constructor accepts directly.
            _engine.SetValue("__s8_imageDataPixels", _pixels);
            try
            {
                _dataArray = _engine.Evaluate("new Uint8ClampedArray(__s8_imageDataPixels)");
            }
            finally
            {
                _engine.Evaluate("delete globalThis.__s8_imageDataPixels");
            }
            return _dataArray;
        }
    }

    /// <summary>The raw pixels (engine-internal use).</summary>
    internal double[] Pixels => _pixels;
}

/// <summary>
/// Path2D — a minimal SKPath-backed implementation (S8 batch 2). WPT historical.html requires
/// the constructor to exist; the full method surface and its 2014 REC membership are recorded
/// as follow-on/uncertain in the batch rulings. Registered as the `Path2D` global by the S3
/// patch request.
/// </summary>
public class JsPath2D
{
    internal SKPath Path { get; } = new();

    public JsPath2D() { }

    public void moveTo(double x, double y) => Path.MoveTo((float)x, (float)y);
    public void lineTo(double x, double y) => Path.LineTo((float)x, (float)y);
    public void closePath() => Path.Close();
    public void rect(double x, double y, double w, double h) =>
        Path.AddRect(SKRect.Create((float)x, (float)y, (float)w, (float)h));

    public void arc(double x, double y, double radius, double startAngle, double endAngle, bool counterclockwise = false)
    {
        if (radius <= 0) return;
        var sweep = (float)((endAngle - startAngle) * 180.0 / Math.PI);
        if (counterclockwise && sweep > 0) sweep -= 360;
        if (!counterclockwise && sweep < 0) sweep += 360;
        var oval = SKRect.Create((float)(x - radius), (float)(y - radius), (float)(radius * 2), (float)(radius * 2));
        Path.ArcTo(oval, (float)(startAngle * 180.0 / Math.PI), sweep, false);
    }
}
