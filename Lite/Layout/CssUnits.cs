using System.Globalization;
using AngleSharp.Css.Values;

namespace Lite.Layout;

/// <summary>
/// Central CSS length-unit resolution. Converts every CSS 2.1 / common CSS3 length unit to
/// pixels: absolute (px, pt, pc, in, cm, mm, q), font-relative (em, rem, ex, ch), and
/// viewport (vw, vh, vmin, vmax), plus percentages. Replaces the per-call-site switch
/// statements that previously only knew px/em/%/vw/vh.
/// </summary>
internal static class CssUnits
{
    // CSS reference pixel: 96px == 1in.
    private const float PxPerPt = 96f / 72f;       // 1pt = 1/72 in
    private const float PxPerPc = 16f;             // 1pc = 12pt
    private const float PxPerIn = 96f;
    private const float PxPerCm = 96f / 2.54f;     // 1in = 2.54cm
    private const float PxPerMm = 96f / 25.4f;
    private const float PxPerQ = 96f / 101.6f;     // 1q = 1/40 cm

    /// <summary>Root element (html) font-size in px, used for rem. Set once per layout pass;
    /// defaults to the CSS initial 16px.</summary>
    public static float RootFontSize { get; set; } = 16f;

    [ThreadStatic] private static Lite.Models.LayoutNode? t_fontScope;

    /// <summary>Scopes 'ex' resolution to <paramref name="node"/>'s font (its x-height) until
    /// the returned scope is disposed. Callers resolving a length for an element pass the
    /// element; 'font-size' passes the parent, whose font its relative units refer to.
    /// Unscoped conversions keep the 0.5em approximation.</summary>
    public static FontScope ForFont(Lite.Models.LayoutNode? node)
    {
        var previous = t_fontScope;
        t_fontScope = node;
        return new FontScope(previous);
    }

    public readonly struct FontScope : IDisposable
    {
        private readonly Lite.Models.LayoutNode? _previous;
        internal FontScope(Lite.Models.LayoutNode? previous) => _previous = previous;
        public void Dispose() => t_fontScope = _previous;
    }

    private static float ExRatio => t_fontScope is { } node ? TextMeasure.XHeightRatio(node) : 0.5f;
    private static float ChRatio => t_fontScope is { } node ? TextMeasure.ZeroAdvanceRatio(node) : 0.5f;

    /// <summary>Converts an AngleSharp <see cref="CssLengthValue"/> to pixels.</summary>
    /// <param name="fontSize">The element's font-size (for em/ex/ch).</param>
    /// <param name="pctBasis">The basis for percentage values.</param>
    /// <param name="vw">Viewport width; <param name="vh">Viewport height (default to vw when unknown).</param></param>
    public static float ToPx(CssLengthValue length, float fontSize, float pctBasis, float vw, float vh) =>
        ToPx(length.Type, length.Value, fontSize, pctBasis, vw, vh);

    public static float ToPx(CssLengthValue.Unit unit, double value, float fontSize, float pctBasis, float vw, float vh)
    {
        var v = (float)value;
        return unit switch
        {
            CssLengthValue.Unit.Px => v,
            CssLengthValue.Unit.Em => v * fontSize,
            CssLengthValue.Unit.Rem => v * RootFontSize,
            CssLengthValue.Unit.Ex => v * fontSize * ExRatio,
            CssLengthValue.Unit.Ch => v * fontSize * ChRatio,
            CssLengthValue.Unit.Percent => v / 100f * pctBasis,
            CssLengthValue.Unit.Vw => v / 100f * vw,
            CssLengthValue.Unit.Vh => v / 100f * vh,
            CssLengthValue.Unit.Vmin => v / 100f * Math.Min(vw, vh),
            CssLengthValue.Unit.Vmax => v / 100f * Math.Max(vw, vh),
            CssLengthValue.Unit.Pt => v * PxPerPt,
            CssLengthValue.Unit.Pc => v * PxPerPc,
            CssLengthValue.Unit.In => v * PxPerIn,
            CssLengthValue.Unit.Cm => v * PxPerCm,
            CssLengthValue.Unit.Mm => v * PxPerMm,
            _ => v, // unknown unit: treat the number as px
        };
    }

    /// <summary>Converts a unit suffix (as found in a calc() token or raw string) + number to px.</summary>
    public static float UnitStringToPx(string unit, float value, float fontSize, float pctBasis, float vw, float vh)
        => unit.ToLowerInvariant() switch
        {
            "px" or "" => value,
            "em" => value * fontSize,
            "rem" => value * RootFontSize,
            "ex" => value * fontSize * ExRatio,
            "ch" => value * fontSize * ChRatio,
            "%" => value / 100f * pctBasis,
            "vw" => value / 100f * vw,
            "vh" => value / 100f * vh,
            "vmin" => value / 100f * Math.Min(vw, vh),
            "vmax" => value / 100f * Math.Max(vw, vh),
            "pt" => value * PxPerPt,
            "pc" => value * PxPerPc,
            "in" => value * PxPerIn,
            "cm" => value * PxPerCm,
            "mm" => value * PxPerMm,
            "q" => value * PxPerQ,
            _ => value,
        };

    private static readonly string[] KnownUnits =
        ["px", "rem", "em", "ex", "ch", "vw", "vh", "vmin", "vmax", "pt", "pc", "in", "cm", "mm", "q", "%"];

    /// <summary>Parses a single CSS length token (e.g. "12pt", "1.5rem", "50%") to pixels.
    /// Returns false for non-length tokens (auto, none, keywords, calc()).</summary>
    public static bool TryParse(string token, float fontSize, float pctBasis, float vw, float vh, out float px)
    {
        px = 0f;
        token = token.Trim();
        if (token.Length == 0) return false;

        // Unitless 0 is a valid length.
        if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var bare))
        {
            px = bare;
            return bare == 0f; // only unitless 0 is a valid length per CSS
        }

        foreach (var unit in KnownUnits)
        {
            if (!token.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) continue;
            var numPart = token[..^unit.Length];
            if (float.TryParse(numPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var num))
            {
                px = UnitStringToPx(unit, num, fontSize, pctBasis, vw, vh);
                return true;
            }
        }
        return false;
    }
}
