using SkiaSharp;

namespace Lite.Media;

/// <summary>
/// Canvas bitmap serialization — the PNG/JPEG encoder behind HTMLCanvasElement.toDataURL and
/// toBlob (HTML 5.0 §4.11.4.2, "Serializing bitmaps to a file"; the element-facing methods live
/// in JsElement.cs, S2 custody, and delegate here per patch request s8-b2-canvas-element). Pure functions over an
/// <see cref="SKBitmap"/>: no engine, no JS values, so the whole surface is unit-testable.
///
/// Type selection follows the WPT vectors: null/empty/"image/png" → PNG; "image/jpeg" → JPEG;
/// any other (bogus or unrecognised) type falls back to PNG. A zero width or height yields
/// "data:," for toDataURL and a null blob for toBlob. JPEG quality is the 0..1 script value
/// mapped onto Skia's 0..100; out-of-range or absent quality uses the default (0.92).
/// </summary>
public static class CanvasSerialization
{
    /// <summary>The default JPEG quality when the script value is absent or out of [0,1].</summary>
    public const double DefaultJpegQuality = 0.92;

    /// <summary>A transparent bitmap of the given size — the canvas's initial state, and what
    /// toDataURL serializes before any context has been created (WPT toDataURL.nocontext).</summary>
    public static SKBitmap CreateTransparent(int width, int height)
    {
        var bitmap = new SKBitmap(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
            canvas.Clear(SKColors.Transparent);
        return bitmap;
    }

    /// <summary>The mime type actually used after the fallback rules above.</summary>
    public static string MimeForType(string? type) =>
        string.Equals(type, "image/jpeg", StringComparison.OrdinalIgnoreCase) ? "image/jpeg" : "image/png";

    /// <summary>Maps the script quality value onto Skia's 0..100 integer range.</summary>
    public static int SkiaQuality(double? quality)
    {
        var q = quality is { } v && v >= 0.0 && v <= 1.0 ? v : DefaultJpegQuality;
        return (int)Math.Round(q * 100.0);
    }

    /// <summary>
    /// Encodes the bitmap, or null when the canvas has a zero dimension (WPT toBlob.null: the
    /// callback receives null). A null bitmap serializes as a fresh transparent canvas of the
    /// given size (WPT toDataURL.nocontext).
    /// </summary>
    public static byte[]? Encode(SKBitmap? bitmap, int width, int height, string? type, double? quality)
    {
        if (width <= 0 || height <= 0) return null;
        var owns = bitmap is null;
        bitmap ??= CreateTransparent(width, height);
        try
        {
            var format = MimeForType(type) == "image/jpeg" ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
            var quality1To100 = format == SKEncodedImageFormat.Jpeg ? SkiaQuality(quality) : 100;
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(format, quality1To100);
            if (data is null) return null;
            return data.AsSpan().ToArray();
        }
        finally
        {
            if (owns) bitmap.Dispose();
        }
    }

    /// <summary>
    /// The toDataURL result: "data:," for a zero dimension, otherwise the base64 data URL with
    /// the chosen mime type (WPT toDataURL.zerowidth/zeroheight/bogustype/unrecognised).
    /// </summary>
    public static string ToDataUrl(SKBitmap? bitmap, int width, int height, string? type, double? quality)
    {
        var bytes = Encode(bitmap, width, height, type, quality);
        if (bytes is null) return "data:,";
        return $"data:{MimeForType(type)};base64,{Convert.ToBase64String(bytes)}";
    }
}
