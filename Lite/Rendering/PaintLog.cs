using SkiaSharp;

namespace Lite.Rendering;

/// <summary>Thread-static collector of the text the painter actually draws. The stated-
/// condition judges read it as glyph-order evidence a bitmap cannot provide: the visual
/// order of a bidi line, a list marker's text, the typeface and size a run uses. Collection
/// is enabled only around the harness's renders; the live window never collects.</summary>
public static class PaintLog
{
    public sealed record Entry(string Text, float X, float BaselineY, string Typeface, float Size, string Align, bool Bold, bool Italic);

    [ThreadStatic] private static List<Entry>? _entries;
    [ThreadStatic] private static DrawTransform? _transform;

    /// <summary>The page-space origin and slant a canvas transform of the painter's own gives
    /// the runs drawn under it. CSS 2.1 §15.5 italic synthesis translates the canvas to the
    /// run's origin and skews it, so those runs draw at the local origin in an upright face:
    /// without this scope the log would place them at (0,0) and call them upright — a position
    /// and a slant no reader of the render would recognize, and every stated-condition judge
    /// that filters runs by position or style would misread the line (font-matching-rule-014).</summary>
    private sealed record DrawTransform(float PageX, float PageY, bool Slanted);

    /// <summary>Records the runs drawn until the returned scope is disposed at their true page
    /// position (<paramref name="pageX"/>, <paramref name="pageY"/> being the transform's
    /// translation) and, when <paramref name="slanted"/>, as the slanted runs the painter
    /// actually drew rather than the upright face it drew them with.</summary>
    internal static IDisposable TransformedDraw(float pageX, float pageY, bool slanted)
    {
        var saved = _transform;
        _transform = new DrawTransform(pageX, pageY, slanted);
        return new ResumeTransform(saved);
    }

    private sealed class ResumeTransform(DrawTransform? saved) : IDisposable
    {
        public void Dispose() => _transform = saved;
    }

    /// <summary>Starts collecting on this thread; <see cref="End"/> returns the entries.</summary>
    public static void Begin() => _entries = new List<Entry>();

    public static List<Entry> End()
    {
        var list = _entries ?? new List<Entry>();
        _entries = null;
        return list;
    }

    /// <summary>Pauses collection on this thread until the returned scope is disposed — for a
    /// draw that already recorded its laid-out text and only re-draws a derived string.</summary>
    internal static IDisposable Suspend()
    {
        var saved = _entries;
        _entries = null;
        return new Resume(saved);
    }

    private sealed class Resume(List<Entry>? saved) : IDisposable
    {
        public void Dispose() => _entries = saved;
    }

    internal static void Record(string text, float x, float baselineY, SKFont font, SKTextAlign align)
    {
        if (_entries is not { } list) return;
        var typeface = font.Typeface;
        var t = _transform;
        // Under the painter's own transform the draw coordinates are transform-local: add the
        // translation back so the entry reads in page space like every untransformed run, and
        // read the slant the painter applied, not only the face's own.
        list.Add(new Entry(text,
            t is null ? x : x + t.PageX,
            t is null ? baselineY : baselineY + t.PageY,
            typeface.FamilyName ?? "", font.Size, align.ToString(),
            typeface.FontWeight >= 600,
            t is { Slanted: true } || typeface.FontStyle.Slant != SkiaSharp.SKFontStyleSlant.Upright));
    }
}
