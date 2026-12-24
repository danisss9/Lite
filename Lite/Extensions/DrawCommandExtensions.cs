using System.Globalization;
using AngleSharp.Css;
using AngleSharp.Css.Values;
using Lite.Layout;
using Lite.Models;
using Lite.Rendering;
using SkiaSharp;

namespace Lite.Extensions;

/// <summary>One layer of a box-shadow declaration.</summary>
public record struct BoxShadow(float OffsetX, float OffsetY, float Blur, float Spread, SKColor Color, bool Inset);

/// <summary>A text-shadow declaration.</summary>
public record struct TextShadow(float OffsetX, float OffsetY, float Blur, SKColor Color);

/// <summary>A parsed linear-gradient with angle and color stops.</summary>
public sealed class LinearGradient
{
    public float AngleDeg { get; set; } = 180; // default: to bottom
    /// <summary>Color stops: <c>Position</c> is a fraction of the gradient line (a percentage),
    /// <c>Pixels</c> a length along it; both null when the stop has no position.</summary>
    public List<(SKColor Color, float? Position, float? Pixels)> Stops { get; set; } = [];
    /// <summary>The gradient's place in the 'background-image' list, which picks its size,
    /// position and repeat out of theirs (CSS Backgrounds 3 §3.1).</summary>
    public int Layer { get; set; }
}

public enum DisplayType { Block, Inline, InlineBlock, ListItem, Flex, InlineFlex, Table, InlineTable, TableRowGroup, TableRow, TableCell, None }
public enum TextAlign { Left, Center, Right, Justify }
public enum WhiteSpace { Normal, NoWrap, Pre, PreWrap, PreLine }
public enum PositionType { Static, Relative, Absolute, Fixed, Sticky }
public enum OverflowType { Visible, Hidden, Scroll, Auto }
public enum FlexDirection { Row, RowReverse, Column, ColumnReverse }
public enum FlexWrap { NoWrap, Wrap, WrapReverse }
public enum JustifyContent { FlexStart, FlexEnd, Center, SpaceBetween, SpaceAround, SpaceEvenly }
public enum AlignItems { Stretch, FlexStart, FlexEnd, Center, Baseline }
public enum AlignSelf { Auto, Stretch, FlexStart, FlexEnd, Center, Baseline }
public enum AlignContent { Stretch, FlexStart, FlexEnd, Center, SpaceBetween, SpaceAround }
public enum Visibility { Visible, Hidden, Collapse }
public enum FloatType { None, Left, Right }
public enum ClearType { None, Left, Right, Both }
public enum TextTransform { None, Uppercase, Lowercase, Capitalize }
public enum BorderStyle { None, Solid, Dotted, Dashed, Double, Groove, Ridge, Inset, Outset, Hidden }
public enum ListStyleType { Disc, Circle, Square, Decimal, DecimalLeadingZero, LowerAlpha, UpperAlpha, LowerRoman, UpperRoman, LowerGreek, Armenian, Georgian, Hebrew, Hiragana, HiraganaIroha, Katakana, KatakanaIroha, CjkIdeographic, None }
public enum ListStylePosition { Outside, Inside }
public enum VerticalAlignType { Baseline, Top, Middle, Bottom, TextTop, TextBottom, Sub, Super, Length, Percentage }

public static class StyleExtensions
{
    /// <summary>
    /// Reads a CSS property value, swallowing the NullReferenceException that AngleSharp.Css
    /// 0.17 can throw while serializing certain periodic/invalid declarations — e.g. Acid2's
    /// <c>border-color: red yellow black yellow</c> or <c>border-spacing</c>. A failed read
    /// returns "" so the offending declaration is simply ignored (CSS error recovery).
    /// </summary>
    public static string GetPropertyValueSafe(this AngleSharp.Css.Dom.ICssStyleDeclaration style, string prop)
    {
        try { return style.GetPropertyValue(prop) ?? ""; }
        catch { return ""; }
    }

    /// <summary>
    /// CSS 2.1 §9.7: a floated or absolutely-positioned box is always block-level, so its
    /// specified 'display' is "blockified" — 'inline-table' becomes 'table', and 'inline',
    /// 'inline-block', 'table-caption' and every internal table display becomes 'block'.
    /// Everything else (including 'block', 'table' and 'list-item') is left as specified.
    /// <para>Only real elements are considered. Synthesized nodes (<c>#text</c>, the anonymous
    /// table boxes, generated content) share their originating element's
    /// <see cref="LayoutNode.Style"/> object, so a floated parent's non-inherited 'float' would
    /// otherwise read back as their own — the same trap that once spawned phantom floats from
    /// whitespace text nodes.</para>
    /// </summary>
    private static string BlockifyForFloatOrPosition(LayoutNode node, string raw)
    {
        if (node.TagName.Length > 0 && node.TagName[0] == '#') return raw;
        // An element with no display declaration anywhere computes to "" (AngleSharp emits no
        // value when not even the UA sheet supplies one): CSS's initial display value is
        // 'inline', so normalize first or the blockify below never fires — a floated/abs-pos
        // span stayed Inline and the painter's inline path, which has no box fragments for a
        // float, painted nothing (floats-027's empty floated spans).
        if (raw.Length == 0) raw = "inline";
        if (raw is "none" or "block" or "table" or "list-item" or "flex") return raw;

        var pos = node.GetPosition();
        if (node.GetFloat() == FloatType.None &&
            pos != PositionType.Absolute && pos != PositionType.Fixed) return raw;

        return raw switch
        {
            "inline-table" => "table",
            "inline-flex" => "flex",
            "inline" or "inline-block" or "table-caption" or "table-row-group" or "table-row" or
            "table-cell" or "table-column" or "table-column-group" or "table-header-group" or
            "table-footer-group" => "block",
            _ => raw,
        };
    }

    /// <summary>CSS Display 3 §2.4 (layout-internal display types): a replaced element with a
    /// layout-internal 'display' has a used value of 'inline'. Applied to the column keywords:
    /// CSS 2.1 §17.2 renders none of a column's contents, so a replaced 'table-column(-group)'
    /// generated no box at all (outline-applies-to-016/017's outlined image vanished); as an
    /// inline box the §17.2.1 anonymous table objects wrap it like any inline content. A replaced
    /// 'table-cell'/'table-row' keeps its table role: the CSS 2.1 suite's table-cell-002 builds a
    /// cell from an image (browsers split on it — table-anonymous-objects-211 passes only in
    /// Gecko). Only real elements: a generated box keeps its display.</summary>
    internal static string InlineIfReplacedTableInternal(LayoutNode node, string? raw)
    {
        raw = raw?.Trim() ?? "";
        if (raw is not ("table-column-group" or "table-column")) return raw;
        var replaced = node.TagName is "IMG" or "IFRAME" or "VIDEO" or "CANVAS" or "EMBED"
            || (node.TagName == "OBJECT" && (node.Image != null || node.Vector != null || node.ChildPage != null));
        return replaced ? "inline" : raw;
    }

    public static DisplayType GetDisplay(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.Display, out var ov)
            ? ov
            : node.Style.GetPropertyValueSafe(PropertyNames.Display);
        raw = InlineIfReplacedTableInternal(node, raw);
        raw = BlockifyForFloatOrPosition(node, raw);
        return raw switch
        {
            "block" or "flow-root" => DisplayType.Block,
            "inline-block" => DisplayType.InlineBlock,
            "list-item" => DisplayType.ListItem,
            "flex" => DisplayType.Flex,
            "inline-flex" => DisplayType.InlineFlex,
            "table" => DisplayType.Table,
            "inline-table" => DisplayType.InlineTable,
            "table-row-group" or "table-header-group" or "table-footer-group" => DisplayType.TableRowGroup,
            "table-row" => DisplayType.TableRow,
            "table-cell" => DisplayType.TableCell,
            // A caption is a block-level box laid out beside the table (TableEngine positions a real
            // <caption>); outside a table it simply behaves as a block.
            "table-caption" => DisplayType.Block,
            // CSS 2.1 §17.2: the contents of 'table-column' and 'table-column-group' boxes are not
            // rendered — a column box only contributes to column widths and backgrounds. Lite does
            // not implement column backgrounds, so not generating a box at all is the closest
            // correct behaviour; without this the column's text would render as an inline box.
            "table-column" or "table-column-group" => DisplayType.None,
            "none" => DisplayType.None,
            _ => DisplayType.Inline,
        };
    }

    public static FlexDirection GetFlexDirection(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.FlexDirection, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.FlexDirection);
        return raw switch
        {
            "row-reverse" => FlexDirection.RowReverse,
            "column" => FlexDirection.Column,
            "column-reverse" => FlexDirection.ColumnReverse,
            _ => FlexDirection.Row,
        };
    }

    public static FlexWrap GetFlexWrap(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.FlexWrap, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.FlexWrap);
        return raw switch
        {
            "wrap" => FlexWrap.Wrap,
            "wrap-reverse" => FlexWrap.WrapReverse,
            _ => FlexWrap.NoWrap,
        };
    }

    public static JustifyContent GetJustifyContent(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.JustifyContent, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.JustifyContent);
        return raw switch
        {
            "flex-end" => JustifyContent.FlexEnd,
            "center" => JustifyContent.Center,
            "space-between" => JustifyContent.SpaceBetween,
            "space-around" => JustifyContent.SpaceAround,
            "space-evenly" => JustifyContent.SpaceEvenly,
            _ => JustifyContent.FlexStart,
        };
    }

    public static AlignItems GetAlignItems(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.AlignItems, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.AlignItems);
        return raw switch
        {
            "flex-start" => AlignItems.FlexStart,
            "flex-end" => AlignItems.FlexEnd,
            "center" => AlignItems.Center,
            "baseline" => AlignItems.Baseline,
            _ => AlignItems.Stretch,
        };
    }

    public static AlignSelf GetAlignSelf(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.AlignSelf, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.AlignSelf);
        return raw switch
        {
            "flex-start" => AlignSelf.FlexStart,
            "flex-end" => AlignSelf.FlexEnd,
            "center" => AlignSelf.Center,
            "baseline" => AlignSelf.Baseline,
            "stretch" => AlignSelf.Stretch,
            _ => AlignSelf.Auto,
        };
    }

    public static AlignContent GetAlignContent(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("align-content", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("align-content");
        // CSS Box Alignment 3 §4.1: 'start' and 'end' are self-start/self-end aligned, which for a
        // flex container's cross axis is its cross-start/cross-end edge — 'flex-start'/'flex-end'.
        // Unrecognised, they fell through to 'stretch' and grew every wrapped line.
        return raw switch
        {
            "flex-start" => AlignContent.FlexStart,
            "start" => AlignContent.FlexStart,
            "flex-end" => AlignContent.FlexEnd,
            "end" => AlignContent.FlexEnd,
            "center" => AlignContent.Center,
            "space-between" => AlignContent.SpaceBetween,
            "space-around" => AlignContent.SpaceAround,
            _ => AlignContent.Stretch,
        };
    }

    public static int GetOrder(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("order", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("order");
        return int.TryParse(raw, out var v) ? v : 0;
    }

    public static Visibility GetVisibility(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.Visibility, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.Visibility);
        return raw switch
        {
            "hidden" => Visibility.Hidden,
            "collapse" => Visibility.Collapse,
            _ => Visibility.Visible,
        };
    }

    public static float GetMinWidth(this LayoutNode node, float total = 0, float size = 0)
        => GetSizeOrDefault(node, PropertyNames.MinWidth, total, size, 0f);
    public static float GetMaxWidth(this LayoutNode node, float total = 0, float size = 0)
        => GetSizeOrDefault(node, PropertyNames.MaxWidth, total, size, float.PositiveInfinity);
    public static float GetMinHeight(this LayoutNode node, float total = 0, float size = 0)
        => GetSizeOrDefault(node, PropertyNames.MinHeight, total, size, 0f);
    public static float GetMaxHeight(this LayoutNode node, float total = 0, float size = 0)
        => GetSizeOrDefault(node, PropertyNames.MaxHeight, total, size, float.PositiveInfinity);

    /// <summary>CSS 2.1 §9.2.1.1: an inline box containing a BLOCK-level box is broken around it,
    /// and its margins/borders/padding belong to the first and last fragment only. Neither the
    /// line (which sees one fragment at a time) nor the painter (which has no fragment boxes for
    /// a non-leaf inline box) can place those edges correctly, so both leave them off entirely
    /// rather than repeat them on every piece.</summary>
    public static bool IsBrokenAroundBlock(this LayoutNode node)
    {
        if (node.GetDisplay() is not (DisplayType.Inline or DisplayType.None)) return false;
        foreach (var child in node.Children)
            if (child.GetDisplay() is DisplayType.Block or DisplayType.Flex or DisplayType.Table
                                    or DisplayType.ListItem)
                return true;
        return false;
    }

    public static bool IsAutoMarginTop(this LayoutNode node) => IsAutoMargin(node, PropertyNames.MarginTop);
    public static bool IsAutoMarginBottom(this LayoutNode node) => IsAutoMargin(node, PropertyNames.MarginBottom);

    /// <summary>True when a margin is 'auto'. Reads the node's own resolved value first, so a
    /// margin set by script or by the engine's own cascade counts — checking only the AngleSharp
    /// style made those invisible, and an auto margin that is not seen simply computes to 0.</summary>
    private static bool IsAutoMargin(LayoutNode node, string property)
    {
        if (node.TryResolveStyle(property, out var ov))
            return ov.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase);
        return node.Style.GetProperty(property)?.RawValue is CssConstantValue<CssLengthValue>;
    }

    /// <summary>Returns true when min-width is auto/unset (not explicitly set to a length).</summary>
    public static bool IsAutoMinWidth(this LayoutNode node)
    {
        if (node.TryResolveStyle("min-width", out var ov) && ov.Trim() is not ("auto" or ""))
            return false;
        var raw = node.Style.GetProperty(PropertyNames.MinWidth)?.RawValue;
        return raw is null or CssConstantValue<CssLengthValue>;
    }

    /// <summary>Returns true when min-height is auto/unset (not explicitly set to a length).</summary>
    public static bool IsAutoMinHeight(this LayoutNode node)
    {
        if (node.TryResolveStyle("min-height", out var ov) && ov.Trim() is not ("auto" or ""))
            return false;
        var raw = node.Style.GetProperty(PropertyNames.MinHeight)?.RawValue;
        return raw is null or CssConstantValue<CssLengthValue>;
    }

    public static float GetFlexGrow(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.FlexGrow, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.FlexGrow);
        return float.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0f;
    }

    public static float GetFlexShrink(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.FlexShrink, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.FlexShrink);
        return float.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 1f;
    }

    /// <summary>Returns flex-basis in px, or float.NaN for 'auto'/'content'.</summary>
    public static float GetFlexBasis(this LayoutNode node, float containerMain)
    {
        var raw = node.TryResolveStyle(PropertyNames.FlexBasis, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.FlexBasis);
        if (string.IsNullOrEmpty(raw) || raw == "auto" || raw == "content") return float.NaN;
        if (TryEvalCalc(raw, containerMain, 16f, containerMain, out var calcPx)) return calcPx;
        if (raw.EndsWith("px") && float.TryParse(raw[..^2],
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var px)) return px;
        if (raw.EndsWith('%') && float.TryParse(raw[..^1],
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var pct))
        {
            // Percentage with indefinite container resolves to auto (§9.2)
            if (float.IsPositiveInfinity(containerMain) || containerMain == float.MaxValue) return float.NaN;
            return pct / 100f * containerMain;
        }
        if (node.Style.GetProperty(PropertyNames.FlexBasis)?.RawValue is CssLengthValue l)
            return l.Type == CssLengthValue.Unit.Px ? (float)l.Value : float.NaN;
        return float.NaN;
    }

    public static float GetGapRow(this LayoutNode node, float containerH, float fontSize)
        => GetGap(node, PropertyNames.RowGap, "row-gap", containerH, fontSize);
    public static float GetGapColumn(this LayoutNode node, float containerW, float fontSize)
        => GetGap(node, PropertyNames.ColumnGap, "column-gap", containerW, fontSize);

    /// <summary>Returns the gap value in px, or 0 when the property is not set.</summary>
    private static float GetGap(LayoutNode node, string prop, string fallback, float total, float fontSize)
    {
        // Check StyleOverrides first (populated from matched CSS rules)
        foreach (var name in new[] { prop, fallback })
        {
            if (node.TryResolveStyle(name, out var ov) && !string.IsNullOrEmpty(ov))
            {
                ov = ov.Trim();
                if (TryEvalCalc(ov, total, fontSize, total, out var calcPx)) return calcPx;
                if (CssUnits.TryParse(ov, fontSize, total, total, total, out var lp)) return lp;
                // Plain number (px assumed)
                if (float.TryParse(ov, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var plain)) return plain;
            }
        }

        // Fallback to AngleSharp computed style
        foreach (var name in new[] { prop, "grid-row-gap", "grid-column-gap" })
        {
            var raw = node.Style.GetProperty(name)?.RawValue;
            if (raw is CssLengthValue l)
                return CssUnits.ToPx(l, fontSize, total, total, total);
        }
        return 0f;
    }

    public static bool GetFontBold(this LayoutNode node)
    {
        // §15.6: the computed weight, so 600 and a resolved 'bolder' count as bold.
        return Lite.Layout.TextMeasure.ComputedFontWeight(node) >= 600;
    }

    public static bool GetFontItalic(this LayoutNode node)
    {
        var style = node.TryResolveStyle(PropertyNames.FontStyle, out var ov)
            ? ov
            : node.Style.GetPropertyValueSafe(PropertyNames.FontStyle);
        return style is "italic" or "oblique";
    }

    public static bool IsLineThrough(this LayoutNode node) => HasDecoration(node, "line-through");

    public static bool IsOverline(this LayoutNode node) => HasDecoration(node, "overline");

    public static TextAlign GetTextAlign(this LayoutNode node)
    {
        var raw = (node.TryResolveStyle(PropertyNames.TextAlign, out var ov)
            ? ov
            : node.Style.GetPropertyValueSafe(PropertyNames.TextAlign))?.Trim().ToLowerInvariant();
        var rtl = node.GetDirection() == "rtl";
        return raw switch
        {
            "center" => TextAlign.Center,
            "right" => TextAlign.Right,
            "left" => TextAlign.Left,
            "justify" => TextAlign.Justify,
            "start" => rtl ? TextAlign.Right : TextAlign.Left,
            "end" => rtl ? TextAlign.Left : TextAlign.Right,
            // Initial value is "start": right in RTL, left in LTR.
            _ => rtl ? TextAlign.Right : TextAlign.Left,
        };
    }

    /// <summary>Returns the computed inline base direction, "ltr" (default) or "rtl".
    /// direction is inherited, so a child of an RTL block reports "rtl".</summary>
    public static string GetDirection(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("direction", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("direction");
        return raw?.Trim().Equals("rtl", StringComparison.OrdinalIgnoreCase) == true ? "rtl" : "ltr";
    }

    /// <summary>Returns the element's own 'unicode-bidi' keyword (CSS 2.1 §16.2, initial
    /// "normal"). Unlike direction this is NOT inherited — only an element that declares
    /// 'embed' or 'bidi-override' boxes a bidi scope, so only the element's own cascade
    /// matters here.</summary>
    public static string GetUnicodeBidi(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("unicode-bidi", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("unicode-bidi");
        return raw?.Trim().ToLowerInvariant() is { Length: > 0 } keyword ? keyword : "normal";
    }

    /// <summary>Whether THIS element declares an active RTL bidi override (§16.2:
    /// 'unicode-bidi: bidi-override' together with 'direction: rtl'), which renders the
    /// content it boxes in reverse visual order. An override under 'ltr' forces level 0 —
    /// strong-LTR content keeps its logical order — so only the rtl form reverses anything.</summary>
    internal static bool BidiIsRtlOverride(this LayoutNode node) =>
        node.GetUnicodeBidi() == "bidi-override" && node.GetDirection() == "rtl";

    /// <summary>Whether a node's text content renders visually reversed: some ancestor-or-self
    /// up to and including its block container carries an active RTL override (§16.2 puts a
    /// block's own override over its inline content). This is the UAX #9 SUBSET the engine
    /// implements: character bidi classes are not classified, so reordering is decided per
    /// scope. Within a scope whose content is entirely strong-LTR or neutral — Latin script,
    /// digits, spaces — 'embed'/'normal' leave the logical order intact (even embedding levels
    /// never reverse), and 'bidi-override' + rtl reverses the scope's whole character stream,
    /// which decomposes exactly into "reverse each leaf's text and reverse the child sequence
    /// at every level inside the scope". The walk stops at the first box that is not inline
    /// (checked inclusively): block containers and atomic inlines each establish their own
    /// bidi paragraph (UAX #9 X8 resets at paragraph boundaries), so an outer block's override
    /// never reverses an inner block's content. Mixed-direction content (Arabic/Hebrew runs,
    /// nested embedding escapes) is not yet reordered; the css21 char-order ledger
    /// (scripts/gen_css21_bidi_expectations.py) tracks the full UBA work.</summary>
    internal static bool BidiReversesContent(this LayoutNode node)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            if (n.BidiIsRtlOverride()) return true;
            // The block-container stop applies to the FIRST node too: a BLOCK child of an
            // override element re-establishes its own paragraph (16.2: the override lays out
            // the element's INLINE boxes), so an outer override never reverses it
            // (direction-unicode-bidi-025's nested div painted the whole-stream reversal).
            if (n.GetDisplay() is not DisplayType.Inline) return false;
        }
        return false;
    }

    /// <summary>Whether the override scope that reverses <paramref name="node"/>'s content
    /// also contains edge-bearing inline boxes. The §8.6 physical-side edge reservation and
    /// the mirrored join sides of split boxes key on the legacy whole-stream reversal, which
    /// keeps every edge item at its physical boundaries; a scope without edge boxes has no
    /// such structure, and the paragraph-level reordering (Lite.Layout.Bidi) reproduces the
    /// reversal exactly — so the legacy reversal fires only here, and the paragraph pass
    /// owns the edge-less scopes.</summary>
    internal static bool ScopeHasEdgeBoxes(this LayoutNode node)
    {
        // The scope root: the nearest ancestor-or-self whose RTL override reverses content,
        // stopping at the first non-inline ancestor (the same walk BidiReversesContent makes).
        // A synthesized #text node carries no scope of its own - it shares its parent's style
        // object, so its computed bidi-override would name the parent while the subtree search
        // ran over the empty #text (bidi-box-model-003's trailing text read scope-less).
        var start = node is not null && node.TagName.StartsWith('#') ? node.Parent : node;
        for (var n = start; n is not null; n = n.Parent)
        {
            if (n.BidiIsRtlOverride())
                return Lite.Layout.BoxEngine.SubtreeHasEdgeBoxes(n);
            if (n != node && n.GetDisplay() is not DisplayType.Inline) return false;
        }
        return false;
    }

    /// <summary>The legacy whole-stream reversal's gate: true when the reversing override
    /// scope also carries edge boxes (see <see cref="ScopeHasEdgeBoxes"/>). The paragraph-level
    /// pass owns edge-less scopes, and every reversal site — the collection-time child
    /// sequence, RenderedText's leaf reversal — gates on this so layout and painting agree.</summary>
    internal static bool BidiReversesContentForLayout(this LayoutNode node) =>
        node.BidiReversesContent() && node.ScopeHasEdgeBoxes();

    /// <summary>Reverses a string's characters for painting under an RTL override. The
    /// reversal is character-wise: surrogate pairs (astral characters) are not re-composed —
    /// out of scope for the strong-LTR subset.</summary>
    internal static string ReverseText(string text)
    {
        var chars = text.ToCharArray();
        Array.Reverse(chars);
        return new string(chars);
    }

    /// <summary>CSS 2.1 §11.2: true when this box generates a box that affects layout but is not
    /// painted. Callers must still descend into the subtree — an invisible box's descendant that
    /// sets visibility:visible IS painted, because visibility is inherited rather than structural.
    /// ('collapse' behaves as 'hidden' outside table rows and columns; row/column collapsing is a
    /// layout effect, modelled for flex items in <see cref="Layout.FlexEngine"/> only.)</summary>
    public static bool IsInvisible(this LayoutNode node) => node.GetVisibility() != Visibility.Visible;

    /// <summary>Returns the computed line-height in pixels. Falls back to fontSize * 1.4.</summary>
    public static float GetLineHeight(this LayoutNode node, float fontSize)
    {
        using var font = CssUnits.ForFont(node);
        // A unitless line-height (e.g. `1`, `1.5`) is a font-size MULTIPLIER, not a pixel length —
        // and it INHERITS AS THE NUMBER (§10.8.1: "computed value: for length and percentage, the
        // absolute value; otherwise as specified"), so each element multiplies its OWN font-size.
        // A length inherits as the absolute computed value. Resolve the declaring element up the
        // ancestor chain: the harness cascade exposes no inherited longhand for a shorthand
        // component, so a span under `div { font: 20px/1 Ahem }` must find the multiplier on the
        // div's override and apply it to the span's own 20px — not fall back to 'normal'.
        for (var n = node; n is not null; n = n.Parent)
        {
            if (n.TryResolveStyle(PropertyNames.LineHeight, out var ov))
            {
                ov = ov.Trim();
                // §10.8.1 / §6.1.2: a length or percentage computes to an ABSOLUTE length on
                // the DECLARING element (em, ex and % against that element's own font) and
                // descendants inherit that length. Resolving an ancestor's '1em' or '200%'
                // against the descendant's font re-scaled it: a 50px child under
                // 'font-size: 10px; line-height: 1em' got 50px lines (line-height-125), a
                // 'font-size: 200%' paragraph under 'line-height: 200%' got 80px lines instead
                // of 40px (c548-ln-ht-003).
                var basis = ReferenceEquals(n, node) ? fontSize : n.GetFontSize();
                if (TryEvalCalc(ov, basis, basis, basis, out var calcPx)) return calcPx;
                if (ov.EndsWith("px") && float.TryParse(ov[..^2],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var px))
                    return px;
                if (float.TryParse(ov,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var mult))
                    return mult * fontSize;
                if (!ReferenceEquals(n, node))
                {
                    using var declScope = CssUnits.ForFont(n);
                    if (CssUnits.TryParse(ov, basis, basis, 0f, 0f, out var lenPx) && lenPx >= 0f)
                        return lenPx;
                }
                if (ov.Equals("inherit", StringComparison.OrdinalIgnoreCase))
                {
                    if (n.Parent is { } p) return p.GetLineHeight(fontSize);
                    using var nf = TextMeasure.CreateFont(node);
                    var nat = TextMeasure.NormalLineHeight(nf);
                    return nat > 0f ? nat : fontSize * 1.4f;
                }
                // 'normal' (or an unparseable value) is this element's own cascaded value and
                // terminates inheritance only when declared HERE; keep walking past it on an
                // ancestor is wrong, so stop either way — 'normal' means no multiplier applies.
                break;
            }
        }

        // Check the computed string for a bare number BEFORE the length branch, because AngleSharp
        // surfaces it as a unitless length that CssUnits.ToPx would otherwise treat as pixels
        // (e.g. `1`→1px, collapsing every line box to 1px tall). A value with any unit fails the
        // bare-number parse.
        var str = node.Style.GetPropertyValueSafe(PropertyNames.LineHeight);
        if (!string.IsNullOrEmpty(str) && str != "normal" &&
            float.TryParse(str, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var num))
            return num * fontSize;

        var raw = node.Style.GetProperty(PropertyNames.LineHeight)?.RawValue;
        if (raw is CssLengthValue lh2 && lh2.Value >= 0)
            return CssUnits.ToPx(lh2, fontSize, fontSize, fontSize, fontSize);

        // 'normal' is the FONT's natural line box, per §10.8.1 and browser behavior — a flat
        // 1.4em multiple half-led every solid glyph (the Ahem suite's 1in test glyphs sat 0.2em
        // below their divs and overlapped the reference swatches). §10.8.1 leaves the value to
        // the UA; the font's own spacing is ascent + descent + its line gap, and the half-leading
        // rule splits that gap above and below the baseline (TextMeasure.NormalLineHeight).
        using var naturalFont = TextMeasure.CreateFont(node);
        var natural = TextMeasure.NormalLineHeight(naturalFont);
        return natural > 0f ? natural : fontSize * 1.4f;
    }

    /// <summary>True when 'line-height' computes to 'normal' — i.e. nothing declared a length or a
    /// number, so <see cref="GetLineHeight"/> fell through to its font-size multiple.</summary>
    public static bool IsNormalLineHeight(this LayoutNode node)
    {
        if (node.TryResolveStyle(PropertyNames.LineHeight, out var ov))
        {
            ov = ov.Trim();
            if (ov.Length > 0 && !ov.Equals("normal", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        // §17.2.1: an anonymous table box inherits its inheritable properties — 'line-height'
        // among them — from its parent. It has no cascade entry of its own: it shares the
        // parent's style object, which holds only what was declared on the parent, so a value
        // the parent itself inherited (`div { font: 2em/1 serif }` over a 'table-row' <p>) read
        // as 'normal' here and the anonymous cell's strut grew to the font's 1.107em box while
        // GetLineHeight (which walks the ancestors) answered 1em (bidi-009a/b).
        if (node.TagName.StartsWith("#anon-", StringComparison.Ordinal) && node.Parent is { } host)
            return host.IsNormalLineHeight();
        var str = node.Style.GetPropertyValueSafe(PropertyNames.LineHeight);
        if (!string.IsNullOrEmpty(str) && str != "normal") return false;
        return node.Style.GetProperty(PropertyNames.LineHeight)?.RawValue is not CssLengthValue;
    }

    public static WhiteSpace GetWhiteSpace(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.WhiteSpace, out var ov)
            ? ov
            : node.Style.GetPropertyValueSafe(PropertyNames.WhiteSpace);
        return raw switch
        {
            "nowrap" => WhiteSpace.NoWrap,
            "pre" => WhiteSpace.Pre,
            "pre-wrap" => WhiteSpace.PreWrap,
            "pre-line" => WhiteSpace.PreLine,
            _ => WhiteSpace.Normal,
        };
    }

    public static PositionType GetPosition(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.Position, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.Position);
        return raw switch
        {
            "relative" => PositionType.Relative,
            "absolute" => PositionType.Absolute,
            "fixed" => PositionType.Fixed,
            "sticky" => PositionType.Sticky,
            _ => PositionType.Static,
        };
    }

    public static bool IsPositioned(this LayoutNode node) =>
        node.GetPosition() != PositionType.Static;

    /// <summary>The <c>overflow</c> value as declared on the element, i.e. the computed value
    /// before the ┬º11.1.1 viewport-propagation and table-box adjustments. The propagation
    /// itself must read this, not the used value: the element a value propagates FROM gets a
    /// used value of 'visible' while the viewport still applies the declared one.</summary>
    internal static OverflowType DeclaredOverflow(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.Overflow, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.Overflow);
        return raw switch
        {
            "hidden" => OverflowType.Hidden,
            "scroll" => OverflowType.Scroll,
            "auto" => OverflowType.Auto,
            _ => OverflowType.Visible,
        };
    }

    public static OverflowType GetOverflow(this LayoutNode node)
    {
        var declared = node.DeclaredOverflow();
        if (declared == OverflowType.Visible) return OverflowType.Visible;
        // ┬º11.1.1: "The element from which the value is propagated must then have a used value
        // for 'overflow' of 'visible'." Without this, an HTML/BODY box that is itself a table
        // (display:table) clipped its content to its table box on top of the viewport clip.
        if (PropagatesOverflowToViewport(node)) return OverflowType.Visible;
        // ┬º11.1.1 (erratum s.11.1.1b): 'scroll' and 'auto' ÔÇö "When used on table boxes, this
        // value has the same meaning as 'visible'".
        if (declared is OverflowType.Scroll or OverflowType.Auto && IsTableBoxForOverflow(node))
            return OverflowType.Visible;
        return declared;
    }

    /// <summary>True when <paramref name="node"/> is the element whose 'overflow' the UA applies
    /// to the viewport (┬º11.1.1): the root element, or the first BODY child of an HTML root whose
    /// own 'overflow' is 'visible'.</summary>
    private static bool PropagatesOverflowToViewport(LayoutNode node)
    {
        if (node.TagName == "HTML") return true;
        if (node.TagName != "BODY") return false;
        for (var a = node.Parent; a is not null; a = a.Parent)
            if (a.TagName == "HTML") return a.DeclaredOverflow() == OverflowType.Visible;
        return false;
    }

    private static bool IsTableBoxForOverflow(LayoutNode node) =>
        node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable;

    /// <summary>Parses the CSS <c>clip: rect(top,right,bottom,left)</c> property into an
    /// absolute clip rectangle (offsets relative to the element's border box). Returns null
    /// for <c>auto</c>/unset. <c>auto</c> on an edge means that edge of the border box.</summary>
    public static SkiaSharp.SKRect? GetClipRect(this LayoutNode node)
    {
        // CSS 2.1 §11.1.2: 'clip' applies only to absolutely positioned elements
        // ('position: absolute' or 'position: fixed' per §9.3.1).
        if (node.GetPosition() is not (PositionType.Absolute or PositionType.Fixed)) return null;
        var raw = node.TryResolveStyle("clip", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("clip");
        if (string.IsNullOrEmpty(raw)) return null;
        raw = raw.Trim();
        var open = raw.IndexOf('(');
        var close = raw.IndexOf(')');
        if (!raw.StartsWith("rect", StringComparison.OrdinalIgnoreCase) || open < 0 || close < 0) return null;

        var parts = raw[(open + 1)..close].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4) return null;

        var box = node.Box.BorderBox;
        var fontSize = node.GetFontSize();
        using var font = CssUnits.ForFont(node);
        float Edge(string s, float autoVal) =>
            s.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase) ? autoVal :
            CssUnits.TryParse(s.Trim(), fontSize, 0, 0, 0, out var px) ? px : autoVal;

        var top = Edge(parts[0], 0f);
        var right = Edge(parts[1], box.Width);
        var bottom = Edge(parts[2], box.Height);
        var left = Edge(parts[3], 0f);
        return new SkiaSharp.SKRect(box.Left + left, box.Top + top, box.Left + right, box.Top + bottom);
    }

    public static int GetZIndex(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.ZIndex, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.ZIndex);
        return int.TryParse(raw, out var z) ? z : 0;
    }

    /// <summary>Returns aspect-ratio as width/height (e.g. 16/9 → 1.777), or 0 if unset.</summary>
    public static float GetAspectRatio(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("aspect-ratio", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("aspect-ratio");
        if (string.IsNullOrWhiteSpace(raw) || raw == "auto") return 0f;
        // "16 / 9" or "16/9" or "1.5"
        raw = raw.Replace(" ", "");
        var slash = raw.IndexOf('/');
        if (slash > 0)
        {
            if (float.TryParse(raw[..slash], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) &&
                float.TryParse(raw[(slash + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0)
                return w / h;
        }
        else if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) && val > 0)
            return val;
        return 0f;
    }

    /// <summary>
    /// Returns the resolved border-radius as (Rx, Ry) in pixels.
    /// Rx is relative to the element width, Ry to the element height.
    /// Returns (0, 0) when unset.
    /// </summary>
    public static (float Rx, float Ry) GetBorderRadius(this LayoutNode node, float width, float height)
    {
        var raw = node.TryResolveStyle("border-radius", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("border-radius");
        if (string.IsNullOrWhiteSpace(raw)) return (0f, 0f);
        raw = raw.Trim();
        if (TryEvalCalc(raw, width, 16f, width, out var calcPx)) { var rc = Math.Max(0f, calcPx); return (rc, rc); }
        if (raw.EndsWith("px") && float.TryParse(raw[..^2],
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var px))
        {
            var r = Math.Max(0f, px);
            return (r, r);
        }
        if (raw.EndsWith('%') && float.TryParse(raw[..^1],
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var pct))
        {
            var f = Math.Clamp(pct / 100f, 0f, 1f);
            return (f * width, f * height);
        }
        return (0f, 0f);
    }

    public static float GetOpacity(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("opacity", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("opacity");
        return float.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var f)
            ? Math.Clamp(f, 0f, 1f) : 1f;
    }

    public static FloatType GetFloat(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("float", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("float");
        return raw switch
        {
            "left" => FloatType.Left,
            "right" => FloatType.Right,
            _ => FloatType.None,
        };
    }

    /// <summary>Returns true if text-overflow is "ellipsis".</summary>
    public static bool IsTextOverflowEllipsis(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("text-overflow", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("text-overflow");
        return raw == "ellipsis";
    }

    public static ClearType GetClear(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("clear", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("clear");
        return raw switch
        {
            "left" => ClearType.Left,
            "right" => ClearType.Right,
            "both" => ClearType.Both,
            _ => ClearType.None,
        };
    }

    /// <summary>The node's text as it renders, after 'text-transform' (§16.5) and — inside an
    /// RTL 'bidi-override' scope — reversed to the visual order (§16.2/UAX #9 subset; see
    /// <see cref="BidiReversesContent"/>). Layout must measure and paint this, not the source
    /// text: an uppercased "a" measured as lowercase left every centred line half a glyph-width
    /// off (text-transform-bicameral-*), and an override's source "dnoceS" paints as "Second".</summary>
    public static string RenderedText(this LayoutNode node)
    {
        var text = node.DisplayText;
        if (string.IsNullOrEmpty(text)) return text;
        var transform = node.GetTextTransform();
        if (transform == TextTransform.Capitalize && text.Length > 0 && !char.IsWhiteSpace(text[0]) &&
            ContinuesAWord(node))
        {
            // §16.5 'capitalize' upper-cases the first letter of each WORD: text that continues
            // a word begun in an earlier inline ('T<span>his</span>') keeps its first letter
            // (text-transform-cap-002).
            var rest = StyleExtensions.ApplyTextTransform(text[1..], transform, node.GetLanguage());
            text = text[0] + (rest.Length > 0 && !char.IsWhiteSpace(text[0]) ? LowerFirstIfWordContinues(text, rest) : rest);
        }
        else
            text = transform == TextTransform.None ? text : StyleExtensions.ApplyTextTransform(text, transform, node.GetLanguage());
        text = Lite.Layout.ArabicJoining.Join(text, node);
        // Only an edge-bearing override scope keeps the legacy character reversal: an edge-less
        // scope's layout routes to the paragraph-level pass (Bidi.Reorder), which produces the
        // visual text itself, so reversing here too would double-reverse it.
        return node.BidiReversesContentForLayout() ? ReverseText(text) : text;
    }

    /// <summary>After keeping the continued word's first letter, the rest of that word must not
    /// be capitalized either: re-attach the original continuation of the word.</summary>
    private static string LowerFirstIfWordContinues(string original, string capitalizedRest)
    {
        var wordEnd = 1;
        while (wordEnd < original.Length && !char.IsWhiteSpace(original[wordEnd])) wordEnd++;
        return original[1..wordEnd] + capitalizedRest[(wordEnd - 1)..];
    }

    /// <summary>True when the inline text right before this node, within the same block, ends
    /// in a character that keeps the word open — a letter, digit, combining mark or Mid
    /// separator. Opening punctuation ('"', '(') closed the word, so this node's first letter
    /// starts a new one (text-transform-cap-003).</summary>
    private static bool ContinuesAWord(LayoutNode node)
    {
        for (var n = node; n.Parent is { } parent; n = parent)
        {
            var index = parent.Children.IndexOf(n);
            for (var i = index - 1; i >= 0; i--)
            {
                // A forced break ends the line: the next word starts there, so this node's
                // first letter capitalizes (§16.5; text-transform-cap-003's 'i ask<br>
                // questions' renders 'Questions').
                if (parent.Children[i].TagName == "BR") return false;
                if (LastRenderedChar(parent.Children[i]) is { } c)
                    return char.IsLetterOrDigit(c)
                        || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
                            or System.Globalization.UnicodeCategory.SpacingCombiningMark
                            or System.Globalization.UnicodeCategory.EnclosingMark
                        || IsMidWordSeparator(c);
            }
            if (parent.GetDisplay() != DisplayType.Inline) return false;
        }
        return false;
    }

    private static char? LastRenderedChar(LayoutNode node)
    {
        if (node.GetDisplay() == DisplayType.None) return null;
        if (node.TagName != "#text" && node.GetDisplay() != DisplayType.Inline) return ' ';
        if (!string.IsNullOrEmpty(node.DisplayText) && node.Children.Count == 0) return node.DisplayText[^1];
        for (var i = node.Children.Count - 1; i >= 0; i--)
            if (LastRenderedChar(node.Children[i]) is { } c) return c;
        return null;
    }

    /// <summary>The block's own text as it paints under the paragraph-level bidi reordering
    /// (§16.2 / UAX #9): a text-bearing BLOCK's content is one bidi paragraph whose base
    /// direction is the block's own 'direction' — a line whose content carries RTL-class
    /// characters (or an embedding scope) reorders visually before painting. Only a run that
    /// fits ONE line reorders: line breaking must stay on the logical order (a wrapped RTL
    /// line re-evaluates the algorithm per line box — queued). Width is order-invariant, so
    /// the single-line gate measures the logical string. A block under the legacy
    /// bidi-override reversal keeps that mechanism's output (RenderedText already reversed
    /// it) — the paragraph-level pass does not yet model split-box edges.</summary>
    public static string BidiVisualBlockText(this LayoutNode node, float availableWidth, SkiaSharp.SKFont font)
    {
        var text = node.RenderedText();
        if (string.IsNullOrEmpty(text)) return text;
        // A bidi-override or base-RTL direction on the block reorders pure-Latin text too
        // ('SSAP SSAP' → 'PASS PASS' under override; '!a b c' → 'a b c!' under direction: rtl,
        // bidi-direction-001), so the strong-RTL content gate cannot stand alone.
        var overrideScope = node.BidiReversesContent() || node.GetUnicodeBidi() == "bidi-override";
        if (!Lite.Layout.Bidi.HasBidiContent(text) && !overrideScope && node.GetDirection() != "rtl") return text;
        // A block-leaf override scope WITH edge boxes keeps the legacy reversal (RenderedText
        // already returned the reversed text). An edge-less scope routes to the paragraph-level
        // reorder: the block's own content is one override span whose direction is the block's
        // OWN — an LTR override forces everything logical (direction-unicode-bidi-022), an RTL
        // one reverses the whole stream (direction-unicode-bidi-023) — and the reorder
        // reproduces both.
        if (node.BidiReversesContentForLayout()) return text;
        // The block's own content is one override span whose direction is the block's OWN —
        // an LTR override forces everything logical (direction-unicode-bidi-022), an RTL one
        // reverses the whole stream (direction-unicode-bidi-023). A declared override decides
        // pure-Latin content too (unicode-bidi-applies-to-009's 'SSAP SSAP').
        if (overrideScope)
        {
            var spans = new System.Collections.Generic.List<Lite.Layout.Bidi.Span>
                { new(0, text.Length, Rtl: node.GetDirection() == "rtl", Override: true) };
            var (_, overrideVisual) = Lite.Layout.Bidi.Reorder(text, node.GetDirection() != "rtl", spans);
            return overrideVisual;
        }
        if (Lite.Layout.TextMeasure.MeasureSingleLine(text, font).Width > availableWidth + 0.5f)
            // A wrapped paragraph reorders line by line (queued), but X9's explicit formatting
            // characters never render: strip them even when the whole-paragraph pass stands
            // down, or Ahem charges a glyph slot for RLO/PDF (fonts-011's red gaps).
            return Lite.Layout.Bidi.WithoutExplicitFormatting(text);
        var (_, visual) = Lite.Layout.Bidi.Reorder(text, node.GetDirection() != "rtl", System.Array.Empty<Lite.Layout.Bidi.Span>());
        return visual;
    }

    /// <summary>True when <see cref="BidiVisualBlockText"/> handed the painter the paragraph in
    /// LOGICAL order because it wraps: the painter then reorders each wrapped line itself
    /// (<see cref="Lite.Layout.Bidi.ReorderLines"/>, UAX #9 §3.4 L1-L2 per line). The gate is
    /// that method's own: bidi content or a base-rtl block, no override scope, and a run wider
    /// than the line.</summary>
    public static bool BidiReordersByLine(this LayoutNode node, string text, float availableWidth, SkiaSharp.SKFont font)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (node.BidiReversesContent() || node.GetUnicodeBidi() == "bidi-override" || node.BidiReversesContentForLayout())
            return false;
        if (!Lite.Layout.Bidi.HasBidiContent(text) && node.GetDirection() != "rtl") return false;
        return Lite.Layout.TextMeasure.MeasureSingleLine(text, font).Width > availableWidth + 0.5f;
    }

    public static TextTransform GetTextTransform(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("text-transform", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("text-transform");
        return raw switch
        {
            "uppercase" => TextTransform.Uppercase,
            "lowercase" => TextTransform.Lowercase,
            "capitalize" => TextTransform.Capitalize,
            _ => TextTransform.None,
        };
    }

    public static float GetLetterSpacing(this LayoutNode node, float fontSize = 16)
        => GetSpacing(node, "letter-spacing", fontSize);

    public static float GetWordSpacing(this LayoutNode node, float fontSize = 16)
        => GetSpacing(node, "word-spacing", fontSize);

    /// <summary>'letter-spacing'/'word-spacing' take ANY length unit. Hand-parsing px and em only
    /// silently dropped `72pt`, `2pc`, `2.54cm` and the rest to 0 — every non-px spacing test drew
    /// its text unspaced.</summary>
    private static float GetSpacing(LayoutNode node, string property, float fontSize)
    {
        using var font = CssUnits.ForFont(node);
        var raw = node.TryResolveStyle(property, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(property);
        if (string.IsNullOrWhiteSpace(raw)) return 0f;
        raw = raw.Trim();
        if (raw.Equals("normal", StringComparison.OrdinalIgnoreCase)) return 0f;
        if (TryEvalCalc(raw, 0f, fontSize, 0f, out var calcPx)) return calcPx;
        return CssUnits.TryParse(raw, fontSize, 0f, 0f, 0f, out var px) ? px : 0f;
    }

    /// <summary>CSS 2.1 §16.1 'text-indent': a length or a percentage of the containing block's
    /// width, and NEGATIVE values are allowed (a hanging indent). The size reader this used
    /// clamps negatives to its default, so 'text-indent: -100em' indented by 0
    /// (text-indent-010).</summary>
    public static float GetTextIndent(this LayoutNode node, float totalWidth = 0, float fontSize = 16)
    {
        using var font = CssUnits.ForFont(node);
        if (node.TryResolveStyle("text-indent", out var overrideStr))
        {
            overrideStr = overrideStr.Trim();
            if (TryEvalCalc(overrideStr, totalWidth, fontSize, totalWidth, out var calcPx)) return calcPx;
            return CssUnits.TryParse(overrideStr, fontSize, totalWidth, totalWidth, totalWidth, out var lp) ? lp : 0f;
        }
        return node.Style.GetProperty("text-indent")?.RawValue is CssLengthValue length
            ? CssUnits.ToPx(length, fontSize, totalWidth, totalWidth, totalWidth)
            : 0f;
    }

    public static BorderStyle GetBorderStyleTop(this LayoutNode node) => GetBorderStyleSide(node, "border-top-style");
    public static BorderStyle GetBorderStyleRight(this LayoutNode node) => GetBorderStyleSide(node, "border-right-style");
    public static BorderStyle GetBorderStyleBottom(this LayoutNode node) => GetBorderStyleSide(node, "border-bottom-style");
    public static BorderStyle GetBorderStyleLeft(this LayoutNode node) => GetBorderStyleSide(node, "border-left-style");

    private static BorderStyle GetBorderStyleSide(LayoutNode node, string prop)
    {
        var raw = node.TryResolveStyle(prop, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(prop);
        if (string.IsNullOrWhiteSpace(raw))
        {
            // Try shorthand 'border-style' — its 1-4 values map to top/right/bottom/left like
            // any box shorthand. Reading the whole value turned 'solid none solid none' (the
            // expansion of 'border: 5px solid; border-left: none; border-right: none') into a
            // solid LEFT side through the unknown-keyword fallback (block-in-inline-empty-001's
            // span grew 3px side borders).
            var shorthand = node.TryResolveStyle("border-style", out var ov2)
                ? ov2 : node.Style.GetPropertyValueSafe("border-style");
            var parts = (shorthand ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var side = prop switch { "border-top-style" => 0, "border-right-style" => 1, "border-bottom-style" => 2, _ => 3 };
            raw = parts.Length switch
            {
                0 => shorthand,
                1 => parts[0],
                2 => parts[side % 2],
                3 => parts[side == 3 ? 1 : side],
                _ => parts[side],
            };
        }
        // 'inherit' takes the parent's used style for the side (border-top-style-011).
        if (raw?.Trim() == "inherit")
            return node.Parent is { } parent ? GetBorderStyleSide(parent, prop) : BorderStyle.None;
        return raw?.Trim() switch
        {
            "dotted" => BorderStyle.Dotted,
            "dashed" => BorderStyle.Dashed,
            "double" => BorderStyle.Double,
            "groove" => BorderStyle.Groove,
            "ridge" => BorderStyle.Ridge,
            "inset" => BorderStyle.Inset,
            "outset" => BorderStyle.Outset,
            "hidden" => BorderStyle.Hidden,
            "none" => BorderStyle.None,
            "solid" => BorderStyle.Solid,
            // The initial border style is 'none' (§8.5.3): an unset side draws nothing.
            null or "" => BorderStyle.None,
            _ => BorderStyle.Solid,
        };
    }

    public static ListStyleType GetListStyleType(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("list-style-type", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("list-style-type");
        // Also check parent (UL/OL) if not set on LI
        if (string.IsNullOrWhiteSpace(raw) && node.Parent != null)
        {
            raw = node.Parent.TryResolveStyle("list-style-type", out var ov2)
                ? ov2 : node.Parent.Style.GetPropertyValueSafe("list-style-type");
        }
        return raw?.Trim() switch
        {
            "circle" => ListStyleType.Circle,
            "square" => ListStyleType.Square,
            "decimal" => ListStyleType.Decimal,
            "decimal-leading-zero" => ListStyleType.DecimalLeadingZero,
            "lower-alpha" or "lower-latin" => ListStyleType.LowerAlpha,
            "upper-alpha" or "upper-latin" => ListStyleType.UpperAlpha,
            "lower-roman" => ListStyleType.LowerRoman,
            "upper-roman" => ListStyleType.UpperRoman,
            "lower-greek" => ListStyleType.LowerGreek,
            "armenian" => ListStyleType.Armenian,
            "georgian" => ListStyleType.Georgian,
            "hebrew" => ListStyleType.Hebrew,
            "hiragana" => ListStyleType.Hiragana,
            "hiragana-iroha" => ListStyleType.HiraganaIroha,
            "katakana" => ListStyleType.Katakana,
            "katakana-iroha" => ListStyleType.KatakanaIroha,
            "cjk-ideographic" => ListStyleType.CjkIdeographic,
            "none" => ListStyleType.None,
            _ => ListStyleType.Disc,
        };
    }

    public static ListStylePosition GetListStylePosition(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("list-style-position", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("list-style-position");
        if (string.IsNullOrWhiteSpace(raw) && node.Parent != null)
        {
            raw = node.Parent.TryResolveStyle("list-style-position", out var ov2)
                ? ov2 : node.Parent.Style.GetPropertyValueSafe("list-style-position");
        }
        return raw?.Trim() switch
        {
            "inside" => ListStylePosition.Inside,
            _ => ListStylePosition.Outside,
        };
    }

    /// <summary>The inline width an 'inside' list marker consumes on the first line
    /// (§12.5.1: the marker box is the first inline box of the principal block). This is the
    /// first-line indent the layout reserves and the width the marker painting consumes;
    /// text markers measure their formatted text plus the trailing space the painter draws,
    /// bullet glyphs the box the painter draws. A loadable list-style-image is not reserved
    /// here (layout does not fetch).</summary>
    public static float InsideMarkerIndent(this LayoutNode node)
    {
        if (node.GetListStylePosition() != ListStylePosition.Inside) return 0f;
        // A generated marker is now a real inline child (§12.5.1), and it advances the first line
        // by its own width. Reserving the marker's indent as well would indent the item twice.
        if (node.Children.Any(c => c.TagName == "#pseudo-marker")) return 0f;
        if (node.GetListStyleImage() is { } listImage && listImage != "none")
        {
            // Same fetch the painter makes; the shared cache makes it once. An image that
            // fails to load reserves nothing (the painter then draws the type's marker).
            var bitmap = Lite.Network.ResourceLoader.FetchImage(listImage,
                node.DocumentState?.BaseUrl, node.DocumentState?.Session);
            return bitmap is null ? 0f : bitmap.Width + 4f;
        }
        var type = node.GetListStyleType();
        if (type == ListStyleType.None) return 0f;
        var fontSize = node.GetFontSize();
        var style = type switch
        {
            ListStyleType.Decimal => "decimal",
            ListStyleType.DecimalLeadingZero => "decimal-leading-zero",
            ListStyleType.LowerAlpha => "lower-alpha",
            ListStyleType.UpperAlpha => "upper-alpha",
            ListStyleType.LowerRoman => "lower-roman",
            ListStyleType.UpperRoman => "upper-roman",
            ListStyleType.LowerGreek => "lower-greek",
            ListStyleType.Armenian => "armenian",
            ListStyleType.Georgian => "georgian",
            ListStyleType.Hebrew => "hebrew",
            ListStyleType.Hiragana => "hiragana",
            ListStyleType.HiraganaIroha => "hiragana-iroha",
            ListStyleType.Katakana => "katakana",
            ListStyleType.KatakanaIroha => "katakana-iroha",
            ListStyleType.CjkIdeographic => "cjk-ideographic",
            _ => null,
        };
        if (style is null)
            return fontSize * 0.2f * 2 + fontSize * 0.3f + 4f;
        using var font = TextMeasure.CreateFont(node);
        var index = 1;
        if (node.Parent is { } parent)
            foreach (var sibling in parent.Children)
            {
                if (sibling == node) break;
                if (sibling.TagName == "LI") index++;
            }
        return font.MeasureText(Layout.CssCounterStyles.Format(index, style) + " ");
    }

    public static VerticalAlignType GetVerticalAlign(this LayoutNode node)
    {
        var hasOwnValue = node.TryResolveStyle("vertical-align", out var ov);
        // CSS 2.1 §17.5.4: 'vertical-align' on a table cell aligns the cell's content in its
        // row; it is not an inline alignment for the cell's anonymous text. A synthesized #text
        // box borrows the cell's style object, so it read the cell's 'middle' as its own and
        // pushed the cell's text below an adjacent span's (first-letter-selector-007's
        // reference vs test). An own value (a pseudo rule's, or the baseline ResetNonInherited
        // boxes carry) still wins; an inline element inside the cell has its own style and its
        // #text child's parent is that element, not the cell.
        if (!hasOwnValue && node.TagName.StartsWith('#') &&
            node.Parent?.GetDisplay() == DisplayType.TableCell)
            return VerticalAlignType.Baseline;
        var raw = hasOwnValue ? ov : node.Style.GetPropertyValueSafe("vertical-align");
        return raw?.Trim() switch
        {
            "top" => VerticalAlignType.Top,
            "middle" => VerticalAlignType.Middle,
            "bottom" => VerticalAlignType.Bottom,
            "text-top" => VerticalAlignType.TextTop,
            "text-bottom" => VerticalAlignType.TextBottom,
            "sub" => VerticalAlignType.Sub,
            "super" => VerticalAlignType.Super,
            // §10.8.1: <length> raises (positive) or lowers (negative) the box's baseline;
            // <percentage> does the same relative to the element's own line-height.
            var v when v.EndsWith('%') => VerticalAlignType.Percentage,
            var v when v.Length > 0 && (AsciiChar.IsDigit(v[0]) || v[0] is '-' or '.' or '+') => VerticalAlignType.Length,
            _ => VerticalAlignType.Baseline,
        };
    }

    /// <summary>The §10.8.1 length/percentage offset in px (positive raises the box), or 0 for
    /// the keyword kinds. Percentages resolve against the element's own line-height.</summary>
    public static float GetVerticalAlignOffset(this LayoutNode node)
    {
        var kind = node.GetVerticalAlign();
        if (kind is not (VerticalAlignType.Length or VerticalAlignType.Percentage)) return 0f;
        var raw = (node.TryResolveStyle("vertical-align", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("vertical-align"))?.Trim() ?? "";
        var fontSize = node.GetFontSize();
        var lineHeight = node.GetLineHeight(fontSize);
        // A percentage shifts relative to the element's own line-height (§10.8.1); em and ex,
        // like every length, refer to the element's font.
        using var font = CssUnits.ForFont(node);
        return CssUnits.TryParse(raw, fontSize, lineHeight, lineHeight, lineHeight, out var px) ? px : 0f;
    }

    // ---- Outline properties ----

    public static float GetOutlineWidth(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("outline-width", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("outline-width");
        // Initial value is 'medium' (§18.4); the painter draws nothing while the style is none.
        if (string.IsNullOrWhiteSpace(raw)) return 3f;
        raw = raw.Trim();
        // 'ex' against the element's own font, as border widths resolve it (outline-width-084).
        using var font = CssUnits.ForFont(node);
        return raw switch
        {
            "thin" => 1f,
            "medium" => 3f,
            "thick" => 5f,
            // Every CSS length unit, em against the element's own font size (outline-width-017's
            // 5pt and 028's 5pc read as 0 when only px was understood).
            _ => CssUnits.TryParse(raw, node.GetFontSize(), 0f, 0f, 0f, out var px) && px >= 0f ? px : 3f,
        };
    }

    public static SKColor GetOutlineColor(this LayoutNode node)
        => GetColor(node, "outline-color", SKColors.Black);

    public static BorderStyle GetOutlineStyle(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("outline-style", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("outline-style");
        return raw?.Trim() switch
        {
            "dotted" => BorderStyle.Dotted,
            "dashed" => BorderStyle.Dashed,
            "double" => BorderStyle.Double,
            "groove" => BorderStyle.Groove,
            "ridge" => BorderStyle.Ridge,
            "inset" => BorderStyle.Inset,
            "outset" => BorderStyle.Outset,
            "solid" => BorderStyle.Solid,
            _ => BorderStyle.None,
        };
    }

    public static float GetOutlineOffset(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("outline-offset", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("outline-offset");
        if (string.IsNullOrWhiteSpace(raw)) return 0f;
        raw = raw.Trim();
        return CssUnits.TryParse(raw, node.GetFontSize(), 0f, 0f, 0f, out var px) ? px : 0f;
    }

    // ---- Background image properties ----

    public static string? GetBackgroundImage(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("background-image", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-image");
        if (string.IsNullOrWhiteSpace(raw) || raw == "none") return null;
        // If it's a gradient, return null — handled by GetLinearGradient
        if (raw.Contains("gradient", StringComparison.OrdinalIgnoreCase)) return null;
        // Extract url('...') or url(...)
        raw = raw.Trim();
        if (raw.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            var inner = raw[4..];
            if (inner.EndsWith(')')) inner = inner[..^1];
            return inner.Trim().Trim('"', '\'');
        }
        return null;
    }

    /// <summary>Whether 'background-image' is an image rather than 'none', which decides whose
    /// background the canvas takes (CSS 2.1 §14.2). A gradient is an image (CSS Images 3 §3),
    /// including the radial and conic ones that Lite does not paint.</summary>
    public static bool HasBackgroundImage(this LayoutNode node)
    {
        if (node.GetBackgroundImage() is not null || node.GetLinearGradient() is not null) return true;
        var raw = node.TryResolveStyle("background-image", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-image");
        return raw?.Contains("gradient(", StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>Returns the url() of <c>list-style-image</c> (or the <c>list-style</c> shorthand),
    /// or null for none/unset.</summary>
    public static string? GetListStyleImage(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("list-style-image", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("list-style-image");
        if (string.IsNullOrWhiteSpace(raw))
        {
            // Fall back to a url() inside the list-style shorthand.
            var shorthand = node.TryResolveStyle("list-style", out var ls)
                ? ls : node.Style.GetPropertyValueSafe("list-style");
            raw = shorthand ?? "";
        }
        var idx = raw.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var inner = raw[(idx + 4)..];
        var close = inner.IndexOf(')');
        if (close < 0) return null;
        return inner[..close].Trim().Trim('"', '\'');
    }

    /// <summary>Parses a linear-gradient() from background-image or background.</summary>
    public static LinearGradient? GetLinearGradient(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("background-image", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-image");
        if (string.IsNullOrWhiteSpace(raw) || raw == "none")
        {
            // Also check shorthand "background" property
            raw = node.TryResolveStyle("background", out var bg)
                ? bg : node.Style.GetPropertyValueSafe("background");
        }
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return ParseLinearGradient(raw);
    }

    /// <summary>Parses CSS linear-gradient() syntax.</summary>
    private static LinearGradient? ParseLinearGradient(string value)
    {
        value = value.Trim();
        var idx = value.IndexOf("linear-gradient(", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var start = idx + "linear-gradient(".Length;
        // Find matching closing paren
        var depth = 1;
        var end = start;
        for (; end < value.Length && depth > 0; end++)
        {
            if (value[end] == '(') depth++;
            else if (value[end] == ')') depth--;
        }
        if (depth != 0) return null;
        var inner = value[start..(end - 1)].Trim();

        var grad = new LinearGradient { Layer = SplitGradientArgs(value[..idx]).Count - 1 };

        // Split on commas, but respect parentheses (for rgb()/hsl() color functions)
        var parts = SplitGradientArgs(inner);
        if (parts.Count == 0) return null;

        var stopStart = 0;
        var first = parts[0].Trim();

        // Check if first part is an angle or direction keyword
        if (first.EndsWith("deg", StringComparison.OrdinalIgnoreCase) &&
            float.TryParse(first[..^3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var deg))
        {
            grad.AngleDeg = deg;
            stopStart = 1;
        }
        else if (first.StartsWith("to ", StringComparison.OrdinalIgnoreCase))
        {
            grad.AngleDeg = ParseDirectionAngle(first[3..].Trim());
            stopStart = 1;
        }

        // Parse color stops
        for (var i = stopStart; i < parts.Count; i++)
        {
            var stop = parts[i].Trim();
            var tokens = stop.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // Last token might be a percentage
            float? position = null;
            float? pixels = null;
            var colorStr = stop;
            if (tokens.Length >= 2)
            {
                var last = tokens[^1];
                if (last.EndsWith('%') && float.TryParse(last[..^1].Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
                {
                    position = pct / 100f;
                    colorStr = stop[..stop.LastIndexOf(last, StringComparison.Ordinal)].Trim();
                }
                else if (last.EndsWith("px", StringComparison.OrdinalIgnoreCase))
                {
                    // A length along the gradient line, resolved against its length when painted
                    // (CSS Images 3 §3.4.3: "red 30px, green 30px" is a hard edge at 30px).
                    if (float.TryParse(last[..^2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var px))
                        pixels = px;
                    colorStr = stop[..stop.LastIndexOf(last, StringComparison.Ordinal)].Trim();
                }
            }

            // Handle rgb()/rgba()/hsl()/hsla() where the color part may contain commas
            // The colorStr might include function parens already since we split by commas within those
            var color = ParseCssColor(colorStr);
            if (color.HasValue)
                grad.Stops.Add((color.Value, position, pixels));
        }

        return grad.Stops.Count >= 2 ? grad : null;
    }

    /// <summary>Split gradient arguments on commas, respecting parentheses.</summary>
    private static List<string> SplitGradientArgs(string input)
    {
        var result = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] == '(') depth++;
            else if (input[i] == ')') depth--;
            else if (input[i] == ',' && depth == 0)
            {
                result.Add(input[start..i]);
                start = i + 1;
            }
        }
        result.Add(input[start..]);
        return result;
    }

    /// <summary>Converts "to bottom", "to right", "to top left" etc. to degrees.</summary>
    private static float ParseDirectionAngle(string direction)
    {
        return direction.ToLowerInvariant().Trim() switch
        {
            "top" => 0f,
            "right" => 90f,
            "bottom" => 180f,
            "left" => 270f,
            "top right" => 45f,
            "right top" => 45f,
            "bottom right" => 135f,
            "right bottom" => 135f,
            "bottom left" => 225f,
            "left bottom" => 225f,
            "top left" => 315f,
            "left top" => 315f,
            _ => 180f,
        };
    }

    /// <summary>The value of one background layer: the properties are comma-separated lists, and
    /// one shorter than the list of images repeats (CSS Backgrounds 3 §3.1).</summary>
    private static string? BackgroundLayerValue(string? raw, int layer)
    {
        if (raw is null || !raw.Contains(',')) return raw?.Trim();
        var layers = SplitGradientArgs(raw);
        return layers[layer % layers.Count].Trim();
    }

    public static string GetBackgroundRepeat(this LayoutNode node, int layer = 0)
    {
        var raw = node.TryResolveStyle("background-repeat", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-repeat");
        raw = BackgroundLayerValue(raw, layer);
        // AngleSharp reports an unset longhand of a shorthand as the literal "initial"; passing
        // that on made `background: green` behave as though it had no repeat at all.
        if (string.IsNullOrWhiteSpace(raw) || raw is "initial" or "unset") return "repeat";
        return raw;
    }

    /// <summary>
    /// The two components of 'background-position' (CSS 2.1 §14.2.1). Handles the forms the value
    /// actually arrives in: AngleSharp serialises the pair as a tuple ("(initial, 50%)"), reports
    /// an unset longhand of a shorthand as "initial", and a single value leaves the other axis
    /// centred — the old space-split produced "(initial," as the X component of all three.
    /// </summary>
    public static (string X, string Y) GetBackgroundPosition(this LayoutNode node, int layer = 0)
    {
        var raw = node.TryResolveStyle("background-position", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-position");
        raw = BackgroundLayerValue(raw, layer);
        if (string.IsNullOrWhiteSpace(raw) || raw is "initial" or "unset") return ("0%", "0%");

        // "(x, y)" → "x y"
        if (raw.StartsWith('(') && raw.EndsWith(')'))
            raw = raw[1..^1].Replace(',', ' ');

        var parts = raw.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        static string Norm(string v) => v is "initial" or "unset" ? "0%" : v;
        static bool IsVertical(string v) => v is "top" or "bottom";
        static bool IsHorizontal(string v) => v is "left" or "right";

        if (parts.Length == 0) return ("0%", "0%");
        if (parts.Length == 1)
            // One value sets its own axis; the other is centred.
            return IsVertical(parts[0]) ? ("50%", parts[0]) : (Norm(parts[0]), "50%");

        // The keywords may be written vertical-first ("bottom left").
        return IsVertical(parts[0]) && IsHorizontal(parts[1])
            ? (parts[1], parts[0])
            : (Norm(parts[0]), Norm(parts[1]));
    }

    /// <summary>True when <c>background-attachment: fixed</c> — the background is positioned
    /// relative to the viewport and does not scroll with the element (CSS 2.1 §14.2.1).</summary>
    public static bool IsBackgroundFixed(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("background-attachment", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-attachment");
        if (string.IsNullOrWhiteSpace(raw))
        {
            // AngleSharp doesn't always split the attachment out of the shorthand — scan it.
            raw = node.TryResolveStyle("background", out var bg)
                ? bg : node.Style.GetPropertyValueSafe("background");
        }
        return (raw ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(t => t.Equals("fixed", StringComparison.OrdinalIgnoreCase));
    }

    public static (string W, string H) GetBackgroundSize(this LayoutNode node, int layer = 0)
    {
        var raw = node.TryResolveStyle("background-size", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("background-size");
        raw = BackgroundLayerValue(raw, layer);
        // An unset longhand serialises as "initial"/"unset" — that is `auto auto` (the image's
        // intrinsic size), not a size to resolve against the area: treating it as a length
        // stretched the image over the positioning area and broke background-repeat tiling.
        if (string.IsNullOrWhiteSpace(raw) || raw is "auto" or "initial" or "unset") return ("auto", "auto");
        if (raw == "cover") return ("cover", "cover");
        if (raw == "contain") return ("contain", "contain");
        var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // AngleSharp computes an 'auto' component to the length "NaNpx".
        string Component(int i) => i < parts.Length && parts[i] != "NaNpx" ? parts[i] : "auto";
        return (Component(0), Component(1));
    }

    /// <summary>Applies text-transform to a string. Uppercase/lowercase use the full Unicode
    /// mappings (§16.5): ß capitalizes to SS and the ligatures unpack, and the language-sensitive
    /// Turkish/Azerbaijani i-rules apply when the element's inherited lang declares them.</summary>
    public static string ApplyTextTransform(string text, TextTransform transform, string? lang = null)
    {
        return transform switch
        {
            TextTransform.Uppercase => FullUppercase(text, lang),
            TextTransform.Lowercase => FullLowercase(text, lang),
            TextTransform.Capitalize => CapitalizeText(text),
            _ => text,
        };
    }

    private static string FullUppercase(string text, string? lang)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new System.Text.StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; )
        {
            // Supplementary-plane letters (Deseret, the bicameral family's U+10400 block)
            // uppercase per CODE POINT — a UTF-16 code-unit walk leaves each surrogate half
            // unchanged and the whole script untransformed.
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]))
            {
                sb.Append(char.ConvertFromUtf32(char.ConvertToUtf32(text, i)).ToUpperInvariant());
                i += 2;
                continue;
            }
            var c = text[i++];
            // Georgian Mkhedruli has had Mtavruli capitals since Unicode 11, but text-transform
            // leaves it alone, as browsers do (the script is unicameral in use): .NET's tables
            // uppercased U+10D0 (text-transform-unicase-001).
            if (c is >= '\u10D0' and <= '\u10FA' or >= '\u10FD' and <= '\u10FF')
            {
                sb.Append(c);
                continue;
            }
            // The Turkish/Azerbaijani i-rule: dotted/dotless i swap (Unicode SpecialCasing tr).
            if (LangMatches(lang, "tr") || LangMatches(lang, "az"))
            {
                switch (c)
                {
                    case 'i': sb.Append('\u0130'); continue;           // i -> İ
                    case '\u0131': sb.Append('I'); continue;           // ı -> I
                }
            }
            sb.Append(c switch
            {
                'ß' => "SS",
                'ﬀ' => "FF", 'ﬁ' => "FI", 'ﬂ' => "FL", 'ﬃ' => "FFI", 'ﬄ' => "FFL",
                'ﬅ' or 'ﬆ' => "ST",
                'ŉ' => "ʼN",
                'ǰ' => "J\u030C",
                'ẖ' => "H\u0331", 'ẗ' => "T\u0308", 'ẘ' => "W\u030A", 'ẙ' => "Y\u030A",
                'ẚ' => "A\u02BE", 'ẞ' => "SS",
                'ΐ' => "Ϊ\u0301", 'ΰ' => "Ϋ\u0301",
                'ϝ' => "Ϝ", 'ϙ' => "Ϙ", 'ϛ' => "Ϛ",
                // SpecialCasing.txt maps the dotless i to I unconditionally (field 3) — the
                // tr/az branch below only owns the i→İ side of the Turkish rule. .NET's
                // simple ToUpperInvariant leaves U+0131 unchanged, which broke every
                // text-transform-bicameral case containing it.
                'ı' => "I",
                _ => default(string?),
            } ?? c.ToString().ToUpperInvariant());
        }
        return sb.ToString();
    }

    private static string FullLowercase(string text, string? lang)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new System.Text.StringBuilder(text.Length);
        for (var i = 0; i < text.Length; )
        {
            // Supplementary plane: per code point (see FullUppercase).
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]))
            {
                sb.Append(char.ConvertFromUtf32(char.ConvertToUtf32(text, i)).ToLowerInvariant());
                i += 2;
                continue;
            }
            var c = text[i++];
            if (LangMatches(lang, "tr") || LangMatches(lang, "az"))
            {
                switch (c)
                {
                    case 'I': sb.Append('\u0131'); continue;           // I -> ı
                    case '\u0130': sb.Append('i'); continue;           // İ -> i
                }
            }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>Whether an inherited lang tag names (or inherits from) the given primary
    /// subtag — "tr-TR" matches "tr".</summary>
    private static bool LangMatches(string? inherited, string primary)
    {
        if (string.IsNullOrEmpty(inherited)) return false;
        var first = inherited.Split(['-', '_'], 2)[0];
        return first.Equals(primary, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The element's inherited document language (§5.11.4): its own lang/xml:lang
    /// attribute or the nearest ancestor's, empty when none declares one.</summary>
    public static string GetLanguage(this LayoutNode node)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            var lang = n.Attributes.GetValueOrDefault("lang") ?? n.Attributes.GetValueOrDefault("xml:lang");
            if (!string.IsNullOrEmpty(lang)) return lang.Trim();
        }
        return "";
    }

    private static string CapitalizeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var chars = text.ToCharArray();
        bool inWord = false;
        bool midSeparator = false;   // the run since the last letter is all Mid separators
        for (int i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            // Combining marks extend the previous character (UAX #29 WB4): an accent after a
            // letter neither opens a word nor closes one.
            if (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
                or System.Globalization.UnicodeCategory.SpacingCombiningMark
                or System.Globalization.UnicodeCategory.EnclosingMark)
                continue;
            if (char.IsWhiteSpace(c)) { inWord = false; midSeparator = false; continue; }
            if (char.IsLetterOrDigit(c))
            {
                // §16.5 'capitalize' upper-cases the first character of each WORD. Words run
                // UAX #29: a Mid separator (apostrophe, '.', ':', '·') between letters keeps
                // the word open ('don't', 'x.x'), other punctuation closes it and the next
                // letter starts a new word ('"questions"', '(x.x. XX)' — text-transform-cap-003,
                // c545-txttrans-000).
                if (!inWord && !midSeparator) chars[i] = char.ToUpperInvariant(chars[i]);
                inWord = true;
                midSeparator = false;
            }
            else
            {
                var mid = IsMidWordSeparator(c);
                midSeparator = (inWord || midSeparator) && mid;
                inWord = inWord && mid;
            }
        }
        return new string(chars);
    }

    /// <summary>UAX #29 MidLetter/MidNumLet separators that keep one word open between
    /// letters: the apostrophes and the dot family ('don't', 'x.x'). Numeric-context
    /// separators (',', ';') are left to close the word — the corpus words none.</summary>
    private static bool IsMidWordSeparator(char c) =>
        c is '\'' or '\u2019' or '.' or '\u00B7' or ':';

    /// <summary>Parses all box-shadow layers. Returns empty list when unset.</summary>
    public static List<BoxShadow> GetBoxShadows(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("box-shadow", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("box-shadow");
        if (string.IsNullOrWhiteSpace(raw) || raw == "none") return [];
        var result = new List<BoxShadow>();
        foreach (var layer in SplitShadowLayers(raw))
        {
            if (TryParseShadowLayer(layer, out var s)) result.Add(s);
        }
        return result;
    }

    /// <summary>Parses the text-shadow property. Returns null when unset.</summary>
    public static TextShadow? GetTextShadow(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("text-shadow", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("text-shadow");
        if (string.IsNullOrWhiteSpace(raw) || raw == "none") return null;
        // text-shadow uses same token format as box-shadow but without spread/inset
        if (TryParseShadowLayer(SplitShadowLayers(raw).FirstOrDefault() ?? "", out var s))
            return new TextShadow(s.OffsetX, s.OffsetY, s.Blur, s.Color);
        return null;
    }

    // ---- shadow parsing helpers ----

    /// <summary>Splits comma-separated shadow layers, keeping commas inside functional notation intact.</summary>
    private static IEnumerable<string> SplitShadowLayers(string value)
    {
        var sb = new System.Text.StringBuilder();
        int depth = 0;
        foreach (var c in value)
        {
            if (c == '(') { depth++; sb.Append(c); }
            else if (c == ')') { depth--; sb.Append(c); }
            else if (c == ',' && depth == 0)
            {
                var layer = sb.ToString().Trim();
                if (layer.Length > 0) yield return layer;
                sb.Clear();
            }
            else sb.Append(c);
        }
        var last = sb.ToString().Trim();
        if (last.Length > 0) yield return last;
    }

    /// <summary>Tokenises one shadow layer (spaces as delimiters, functional notation kept intact).</summary>
    private static IEnumerable<string> ShadowTokens(string layer)
    {
        var sb = new System.Text.StringBuilder();
        int depth = 0;
        foreach (var c in layer)
        {
            if (c == '(') { depth++; sb.Append(c); }
            else if (c == ')') { depth--; sb.Append(c); }
            else if (char.IsWhiteSpace(c) && depth == 0)
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
            }
            else sb.Append(c);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    internal static bool TryParseLengthPx(string token, out float px)
    {
        if (token.EndsWith("px", StringComparison.OrdinalIgnoreCase))
            return float.TryParse(token[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out px);
        // Unitless 0 is valid
        if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out px) && px == 0f)
            return true;
        px = 0;
        return false;
    }

    private static bool TryParseShadowLayer(string layer, out BoxShadow shadow)
    {
        shadow = default;
        var tokens = ShadowTokens(layer).ToList();
        bool inset = tokens.Remove("inset");
        var lengths = new List<float>();
        SKColor color = new SKColor(0, 0, 0, 102); // default: rgba(0,0,0,0.4)
        foreach (var token in tokens)
        {
            if (TryParseLengthPx(token, out var px))
                lengths.Add(px);
            else
            {
                var c = ParseCssColor(token);
                if (c.HasValue) color = c.Value;
            }
        }
        if (lengths.Count < 2) return false;
        shadow = new BoxShadow(
            OffsetX: lengths[0],
            OffsetY: lengths[1],
            Blur: lengths.Count > 2 ? lengths[2] : 0f,
            Spread: lengths.Count > 3 ? lengths[3] : 0f,
            Color: color,
            Inset: inset);
        return true;
    }

    /// <summary>Returns the value of a position offset property (top/right/bottom/left).
    /// Returns float.NaN when the property is 'auto' or unset.</summary>
    public static float GetOffsetTop(this LayoutNode node, float total = 0, float size = 0) => GetOffset(node, PropertyNames.Top, total, size);
    public static float GetOffsetRight(this LayoutNode node, float total = 0, float size = 0) => GetOffset(node, PropertyNames.Right, total, size);
    public static float GetOffsetBottom(this LayoutNode node, float total = 0, float size = 0) => GetOffset(node, PropertyNames.Bottom, total, size);
    public static float GetOffsetLeft(this LayoutNode node, float total = 0, float size = 0) => GetOffset(node, PropertyNames.Left, total, size);

    private static float GetOffset(LayoutNode node, string prop, float total, float size)
    {
        using var font = CssUnits.ForFont(node);
        if (node.TryResolveStyle(prop, out var ov))
        {
            ov = ov.Trim();
            if (ov == "auto") return float.NaN;
            if (ov == "inherit") return InheritedOffset(node, prop, total);
            if (TryEvalCalc(ov, total, size, total, out var calcPx)) return calcPx;
            if (CssUnits.TryParse(ov, size, total, total, total, out var lp)) return lp;
        }
        // 'inherit' takes the parent's computed value (CSS 2.1 §6.2 Inheritance); the cascade
        // keeps the keyword as the raw value, which read as 'auto' below — a relative box
        // inherited no shift and an abs-pos box fell back to its static position
        // (dynamic-top-change-001..005b's inherited 'top' chain).
        if (node.Style.GetPropertyValueSafe(prop)?.Trim() == "inherit")
            return InheritedOffset(node, prop, total);
        if (node.Style.GetProperty(prop)?.RawValue is CssConstantValue<CssLengthValue>) return float.NaN; // auto
        if (node.Style.GetProperty(prop)?.RawValue is CssLengthValue l)
        {
            // §6.2.1: AngleSharp's cascade substitutes an 'inherit' keyword by copying the
            // parent's SPECIFIED value into this element's declaration, so a font-relative
            // length (em/ex/ch) reads here as an authored value and would resolve against
            // THIS element's font — but 'inherit' carries the parent's COMPUTED value, which
            // for a font-relative length is the absolute length against the DECLARING
            // ancestor's font (inherit-static-offset-003: the static parent's '3.125em' at
            // 16px inherits as 50px, not 312.5px against the child's 6.25em font;
            // inherit-computed-002's border-width twin). The detection runs HERE at layout
            // time against the current cascade, so a script-set ancestor offset still
            // re-resolves live (dynamic-top-change-002/003) — nothing is stamped at parse
            // time, which is what reopened those tests when tried before. Percentages and
            // absolute lengths are substitution-safe (a computed percentage stays a
            // percentage and keeps the inheritor's basis — inherit-static-offset-002), so
            // only font-relative units take the detecting path.
            if ((l.Type is CssLengthValue.Unit.Em or CssLengthValue.Unit.Ex or CssLengthValue.Unit.Ch) &&
                OwnExplicitDeclaresInherit(node, prop) &&
                DeclaringAncestor(node, prop) is { } declarer)
            {
                using var declarerScope = CssUnits.ForFont(declarer);
                return CssUnits.ToPx(l, declarer.GetFontSize(), total, total, total);
            }
            return CssUnits.ToPx(l, size, total, total, total);
        }
        return float.NaN;
    }

    /// <summary>Whether the element's OWN cascade — style attribute, stylesheet and engine
    /// rules, without inheritance — declares 'inherit' for <paramref name="prop"/> (§6.2.1).
    /// The same detection StyleResolver uses for script propagation, so an AngleSharp
    /// inherit-substitution sitting in the declared channel can be told apart from an
    /// authored value. Script-set inline values and synthesized boxes never declare.</summary>
    private static bool OwnExplicitDeclaresInherit(LayoutNode node, string prop)
    {
        if (node.TagName.Length > 0 && node.TagName[0] == '#') return false;
        if (node.JsInlineStyleProps.Contains(prop)) return false;
        if (node.Attributes.GetValueOrDefault("style") is { Length: > 0 } inline &&
            Parser.ParseDeclarations(inline).Item1.TryGetValue(prop, out var inlineValue))
            return string.Equals(inlineValue?.Trim(), "inherit", StringComparison.OrdinalIgnoreCase);
        if (node.DomNode is AngleSharp.Dom.IElement element &&
            Parser.ComputeExplicitStyleFor(element) is { } explicitStyle)
            return string.Equals(explicitStyle.GetPropertyValueSafe(prop)?.Trim(), "inherit",
                StringComparison.OrdinalIgnoreCase);
        return false;
    }

    /// <summary>The ancestor whose specified value an 'inherit' substitution copied down the
    /// chain into <paramref name="node"/>'s declared channel: the first ancestor up whose own
    /// cascade does not declare 'inherit' for <paramref name="prop"/> (ancestors that do merely
    /// pass their own substitution through). A font-relative length computes against THIS
    /// element's font (§4.3.2) — the computed value every 'inherit' down the chain carries.</summary>
    private static LayoutNode? DeclaringAncestor(LayoutNode node, string prop)
    {
        for (var p = node.Parent; p is not null; p = p.Parent)
        {
            if (p.TagName.Length > 0 && p.TagName[0] == '#') continue; // synthesized: no own cascade
            if (!OwnExplicitDeclaresInherit(p, prop)) return p;
        }
        return null;
    }

    /// <summary>Walks the ancestors for the value 'inherit' stands for: each ancestor's own
    /// 'inherit' keeps walking (CSS 2.1 §6.2), and the first concrete value is parsed as that
    /// ancestor's COMPUTED value (§6.2.1) — a length resolves against the DECLARING ancestor's
    /// own font, not the inheritor's (inherit-static-offset-003: the static parent's '3.125em'
    /// at 16px inherits as 50px, not re-parsed as 312.5px against the child's 6.25em font),
    /// while a percentage computes to itself and keeps the inheritor's basis
    /// (inherit-static-offset-002). The walk itself stays at layout time, so a script-set
    /// ancestor offset still re-resolves live (dynamic-top-change-002/003) — only the parse
    /// basis changes; nothing is stamped at cascade time.</summary>
    private static float InheritedOffset(LayoutNode node, string prop, float total)
    {
        for (var p = node.Parent; p is not null; p = p.Parent)
        {
            var raw = p.TryResolveStyle(prop, out var pov)
                ? pov.Trim()
                : p.Style.GetPropertyValueSafe(prop)?.Trim();
            if (string.IsNullOrEmpty(raw)) continue;
            if (raw == "inherit") continue;
            if (raw == "auto") return float.NaN;
            using var ancestorFontScope = CssUnits.ForFont(p);
            var ancestorFont = p.GetFontSize();
            if (TryEvalCalc(raw, total, ancestorFont, total, out var calcPx)) return calcPx;
            if (CssUnits.TryParse(raw, ancestorFont, total, total, total, out var lp)) return lp;
            return float.NaN;
        }
        return float.NaN;
    }

    /// <summary>Returns true when the given horizontal margin side is 'auto'.</summary>
    public static bool IsAutoMarginLeft(this LayoutNode node) => IsAutoMargin(node, PropertyNames.MarginLeft);

    public static bool IsAutoMarginRight(this LayoutNode node) => IsAutoMargin(node, PropertyNames.MarginRight);

    public static SKColor GetBackgroundColor(this LayoutNode node) => GetColor(node, PropertyNames.BackgroundColor, SKColors.Transparent);
    public static SKColor GetColor(this LayoutNode node) => GetColor(node, PropertyNames.Color, SKColors.Black);
    // font-size: em/% are relative to the PARENT's font-size (not 16, and not the element's own —
    // that would be circular); unset inherits the parent. AngleSharp resolves inherited/absolute
    // font-size to a px length already, so that common case returns immediately without recursing.
    public static float GetFontSize(this LayoutNode node)
    {
        // A value set on the node itself (an author/pseudo-element declaration the Parser stored,
        // or element.style.fontSize from script) wins and resolves against the parent's size.
        if (node.TryResolveStyle(PropertyNames.FontSize, out var own) && !string.IsNullOrEmpty(own))
        {
            var basis = node.Parent?.GetFontSize() ?? Parser.DefaultFontSizePx;
            return GetSize(node, PropertyNames.FontSize, total: basis, size: basis, defaultValue: basis);
        }
        // Otherwise the Parser's computed length, which descendants inherit as-is.
        if (node.ComputedFontSize is { } computed) return computed;
        // Synthesized boxes (#text, anonymous table boxes, generated content) share their parent's
        // style object, so re-resolving a relative 'font-size' there would scale it a second time.
        if (node.TagName.Length > 0 && node.TagName[0] == '#' && node.Parent is { } synthParent)
            return synthParent.GetFontSize();

        if (node.Style.GetProperty(PropertyNames.FontSize)?.RawValue is CssLengthValue l && l.Type == CssLengthValue.Unit.Px)
            return (float)l.Value;
        var parentFs = node.Parent?.GetFontSize() ?? Parser.DefaultFontSizePx;
        return GetSize(node, PropertyNames.FontSize, total: parentFs, size: parentFs, defaultValue: parentFs);
    }
    // em/rem in width/height resolve against the element's own font-size; auto/unset → 0 so the
    // layout caller applies fill / shrink-to-fit. (Callers pass size=0, so default the em basis here.)
    public static float GetHeight(this LayoutNode node, float total = 0, float size = 0, float viewportHeight = -1f)
        => GetSizeOrDefault(node, PropertyNames.Height, total, size > 0 ? size : node.GetFontSize(), 0f, viewportHeight);

    /// <summary>True when height is auto/unset. Needed because GetHeight returns the
    /// containing-block height for auto (the width-style "fill" behaviour of GetSize), which
    /// callers must NOT treat as an explicit height — auto height is content-based.</summary>
    public static bool IsAutoHeight(this LayoutNode node)
    {
        if (IsNegativeSize(node, PropertyNames.Height)) return true;   // invalid → as if unset
        if (node.TryResolveStyle(PropertyNames.Height, out var h))
            return string.IsNullOrEmpty(h) || h.Trim() is "auto";
        var raw = node.Style.GetProperty(PropertyNames.Height)?.RawValue;
        return raw is null or CssConstantValue<CssLengthValue>;
    }
    public static float GetWidth(this LayoutNode node, float total = 0, float size = 0)
        => GetSizeOrDefault(node, PropertyNames.Width, total, size > 0 ? size : node.GetFontSize(), 0f);

    /// <summary>True when width is auto/unset — the companion of <see cref="IsAutoHeight"/>.
    /// Layout must not use "GetWidth() &gt; 0" to mean "a width was specified": 'width: 0' is a
    /// perfectly good used width, and treating it as auto made such a box fill its container.</summary>
    public static bool IsAutoWidth(this LayoutNode node)
    {
        if (IsNegativeSize(node, PropertyNames.Width)) return true;    // invalid → as if unset
        if (node.TryResolveStyle(PropertyNames.Width, out var w))
            return string.IsNullOrEmpty(w) || w.Trim() is "auto";
        var raw = node.Style.GetProperty(PropertyNames.Width)?.RawValue;
        return raw is null or CssConstantValue<CssLengthValue>;
    }

    /// <summary>True when a width of zero was specified (a percentage of zero included).</summary>
    public static bool HasZeroWidth(this LayoutNode node) => !node.IsAutoWidth() && node.GetWidth(1000f) == 0f;

    // Margins
    // §10.6.3/§10.6.4: an 'auto' top or bottom margin is 0 wherever the vertical axis is not
    // over-determined; the one case that shares out leftover space (an abs-pos box with top,
    // height and bottom all given) reads the IsAutoMargin* flags and solves it itself. The
    // generic 'auto' size here centred in the viewport, so margin collapsing read 384px for a
    // 'margin: auto 2px' block (inline-formatting-context-023-ref).
    public static float GetMarginTop(this LayoutNode node, float total = 0, float size = 0) =>
        node.IsAutoMarginTop() ? 0f : GetSize(node, PropertyNames.MarginTop, total, size);
    public static float GetMarginRight(this LayoutNode node, float total = 0, float size = 0) => GetSize(node, PropertyNames.MarginRight, total, size);
    public static float GetMarginBottom(this LayoutNode node, float total = 0, float size = 0) =>
        node.IsAutoMarginBottom() ? 0f : GetSize(node, PropertyNames.MarginBottom, total, size);
    public static float GetMarginLeft(this LayoutNode node, float total = 0, float size = 0) => GetSize(node, PropertyNames.MarginLeft, total, size);

    // CSS 2.1 §8.3 / §8.4: percentage margins AND padding resolve against the containing
    // block's WIDTH for all four sides — including top/bottom. (totalHeight is kept in the
    // signature for callers but is intentionally not used as the percentage basis here.)
    public static EdgeSizes GetMargin(this LayoutNode node, float totalWidth = 0, float totalHeight = 0, float fontSize = 16) => new()
    {
        Top = node.GetMarginTop(totalWidth, fontSize),
        Right = GetSize(node, PropertyNames.MarginRight, totalWidth, fontSize),
        Bottom = node.GetMarginBottom(totalWidth, fontSize),
        Left = GetSize(node, PropertyNames.MarginLeft, totalWidth, fontSize),
    };

    // Padding
    public static EdgeSizes GetPadding(this LayoutNode node, float totalWidth = 0, float totalHeight = 0, float fontSize = 16) => new()
    {
        Top = GetSize(node, PropertyNames.PaddingTop, totalWidth, fontSize),
        Right = GetSize(node, PropertyNames.PaddingRight, totalWidth, fontSize),
        Bottom = GetSize(node, PropertyNames.PaddingBottom, totalWidth, fontSize),
        Left = GetSize(node, PropertyNames.PaddingLeft, totalWidth, fontSize),
    };

    // Border widths
    public static EdgeSizes GetBorderWidth(this LayoutNode node)
    {
        // A block hoisted out of a broken inline (§9.2.1.1) that shares the inline's style object
        // has its inherited border suppressed — but GetBorderSideWidth deliberately ignores
        // StyleOverrides (honouring them globally broke Acid2's pseudo/anonymous boxes), so the
        // suppression must be readable here through the explicit flag.
        if (node.SharedBorderSuppressed) return default;
        // §17.6.2: in the collapsing model a cell's box holds half of each resolved (winning)
        // border, the table's border is half its outer borders, and rows/row groups/columns take
        // no border width of their own — geometry everywhere follows the collapsed widths.
        if (Lite.Layout.TableEngine.CollapsedBorderWidth(node) is { } collapsed) return collapsed;
        return node.GetOwnBorderWidth();
    }

    /// <summary>The border widths the element's own style declares (no collapsing model).</summary>
    public static EdgeSizes GetOwnBorderWidth(this LayoutNode node)
    {
        if (node.SharedBorderSuppressed) return default;
        // §8.5.3: a side whose style is 'none' or 'hidden' has a used width of 0, whatever its
        // 'border-width' says ('border-left: dashed; border-width: 5px' is a left border only).
        static float Used(LayoutNode n, string widthProperty, BorderStyle style) =>
            style is BorderStyle.None or BorderStyle.Hidden ? 0f : GetBorderSideWidth(n, widthProperty);
        return new()
        {
            Top = Used(node, PropertyNames.BorderTopWidth, node.GetBorderStyleTop()),
            Right = Used(node, PropertyNames.BorderRightWidth, node.GetBorderStyleRight()),
            Bottom = Used(node, PropertyNames.BorderBottomWidth, node.GetBorderStyleBottom()),
            Left = Used(node, PropertyNames.BorderLeftWidth, node.GetBorderStyleLeft()),
        };
    }

    // CSS 2.1 §8.5.2: the initial value of 'border-*-color' is "the value of the 'color'
    // property" — an undeclared border colour is the element's own computed colour, not
    // black (c5511-brdr-tw-001: 'border-style: solid; color: green' paints a green border).
    public static SKColor GetBorderTopColor(this LayoutNode node) => GetColor(node, PropertyNames.BorderTopColor, null);
    public static SKColor GetBorderRightColor(this LayoutNode node) => GetColor(node, PropertyNames.BorderRightColor, null);
    public static SKColor GetBorderBottomColor(this LayoutNode node) => GetColor(node, PropertyNames.BorderBottomColor, null);
    public static SKColor GetBorderLeftColor(this LayoutNode node) => GetColor(node, PropertyNames.BorderLeftColor, null);

    public static bool IsUnderline(this LayoutNode node) => HasDecoration(node, "underline");

    /// <summary>CSS 2.1 §16.3.1: a decoration declared on a box is propagated to its in-flow
    /// content — through inline and block descendants alike, and into the blocks that split an
    /// inline (§9.2.1.1, followed through <see cref="LayoutNode.SplitFrom"/>) — but not into
    /// floats, absolutely positioned boxes or the contents of atomic inlines, and a descendant's
    /// own 'none' cannot remove it. Each box only declared its own before, so the text of
    /// &lt;a href&gt;&lt;span&gt;x&lt;/span&gt;&lt;/a&gt; was never underlined.</summary>
    private static bool HasDecoration(LayoutNode node, string line)
    {
        for (var n = node; n is not null; n = n.SplitFrom ?? n.Parent)
        {
            if (OwnDecoration(n, line)) return true;
            if (n.TagName != "#text" && (n.GetFloat() != FloatType.None
                || n.GetPosition() is PositionType.Absolute or PositionType.Fixed
                || n.GetDisplay() is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex))
                return false;
        }
        return false;
    }

    /// <summary>CSS 2.1 §16.3.1: the boxes whose 'text-decoration' reaches
    /// <paramref name="node"/>'s text, nearest first — the box itself, then its ancestors up to
    /// the first float, absolutely positioned box or atomic inline (whose own decoration still
    /// counts but goes no further), following the blocks that split an inline. Each draws its
    /// lines in its own colour and at its own font's position. An anonymous #text box has no
    /// decoration of its own; a ::first-line proxy stands in for its block.</summary>
    public static List<LayoutNode> DecoratingBoxes(this LayoutNode node)
    {
        var owners = new List<LayoutNode>();
        for (var n = node; n is not null;)
        {
            if (n.TagName != "#text")
            {
                if (OwnDecoration(n, "underline") || OwnDecoration(n, "overline") || OwnDecoration(n, "line-through"))
                    owners.Add(n);
                if (n.GetFloat() != FloatType.None
                    || n.GetPosition() is PositionType.Absolute or PositionType.Fixed
                    || n.GetDisplay() is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex)
                    break;
            }
            n = n.TagName == "#first-line" ? n.Parent?.SplitFrom ?? n.Parent?.Parent : n.SplitFrom ?? n.Parent;
        }
        return owners;
    }

    /// <summary>The decoration lines <paramref name="node"/> declares itself (not the ones it
    /// is reached by).</summary>
    public static bool HasOwnDecoration(this LayoutNode node, string line) => OwnDecoration(node, line);

    /// <summary>The colour a box states for its decoration lines with the
    /// <c>text-decoration-color</c> extension, or null when it states none (the initial value is
    /// <c>currentColor</c>, and CSS 2.1 §16.3.1 then derives the line from the box's own
    /// <c>color</c>). A page may state the colour outright — content-070's reference paints an
    /// <c>ins</c>'s underline black over its green text — and that is the colour it declares.</summary>
    public static SKColor? GetTextDecorationColor(this LayoutNode node)
    {
        var raw = node.TryResolveStyle(PropertyNames.TextDecorationColor, out var stated) &&
                  !string.IsNullOrWhiteSpace(stated)
            ? stated : node.Style.GetPropertyValueSafe(PropertyNames.TextDecorationColor);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim();
        if (raw.Equals("currentColor", StringComparison.OrdinalIgnoreCase)) return null;
        return ParseCssColor(raw);
    }

    private static bool OwnDecoration(LayoutNode node, string line)
    {
        var dec = node.TryResolveStyle(PropertyNames.TextDecoration, out var ov2)
            ? ov2 : node.Style.GetPropertyValueSafe(PropertyNames.TextDecoration);
        // An explicit 'none' — the author override channel included — beats the UA sheet's
        // computed 'text-decoration-line: underline' (§6.4: author origin outranks UA).
        if (dec.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return false;
        var lines = node.TryResolveStyle(PropertyNames.TextDecorationLine, out var ov1)
            ? ov1 : node.Style.GetPropertyValueSafe(PropertyNames.TextDecorationLine);
        return lines.Contains(line, StringComparison.OrdinalIgnoreCase)
            || dec.Contains(line, StringComparison.OrdinalIgnoreCase);
    }

    public static CursorType GetCursor(this LayoutNode node) => node.GetCursorSpec().Type;

    /// <summary>The cursor a box shows (CSS 2.1 §18.1): the first url() entry whose image the
    /// user agent can load, else the closing keyword. A value that is not a well-formed
    /// <c>[ &lt;uri&gt; , ]* keyword</c> list is an invalid declaration and is ignored, so the
    /// box keeps the cursor it inherits (cursor is an inherited property).</summary>
    public static (CursorType Type, string? Image) GetCursorSpec(this LayoutNode node)
    {
        for (var current = node; current is not null; current = current.Parent)
        {
            var raw = current.TryResolveStyle(PropertyNames.Cursor, out var ov)
                ? ov : current.Style.GetPropertyValueSafe(PropertyNames.Cursor);
            raw = raw.Trim();
            // No value of its own, 'inherit', or an invalid list: the box takes its parent's
            // cursor; the root's initial value is 'auto'.
            if (raw.Length == 0 || raw.Equals("inherit", StringComparison.OrdinalIgnoreCase)) continue;
            if (ParseCursorList(raw) is not { } parsed) continue;
            foreach (var url in parsed.Urls)
                if (LoadableCursorImage(current, url) is { } image) return (CursorType.Custom, image);
            return (parsed.Keyword, null);
        }
        return (CursorType.Auto, null);
    }

    private static (List<string> Urls, CursorType Keyword)? ParseCursorList(string raw)
    {
        var parts = SplitTopLevelCommas(raw);
        var urls = new List<string>();
        for (var i = 0; i < parts.Count - 1; i++)
        {
            var part = parts[i].Trim();
            if (!part.StartsWith("url(", StringComparison.OrdinalIgnoreCase) || !part.EndsWith(')')) return null;
            urls.Add(part[4..^1].Trim().Trim('"', '\''));
        }
        CursorType? keyword = parts[^1].Trim().ToLowerInvariant() switch
        {
            "auto" => CursorType.Auto,
            "default" => CursorType.Default,
            "pointer" => CursorType.Pointer,
            "text" => CursorType.Text,
            "crosshair" => CursorType.Crosshair,
            "move" => CursorType.Move,
            "e-resize" => CursorType.EResize,
            "ne-resize" => CursorType.NeResize,
            "nw-resize" => CursorType.NwResize,
            "n-resize" => CursorType.NResize,
            "se-resize" => CursorType.SeResize,
            "sw-resize" => CursorType.SwResize,
            "s-resize" => CursorType.SResize,
            "w-resize" => CursorType.WResize,
            "wait" => CursorType.Wait,
            "help" => CursorType.Help,
            "progress" => CursorType.Progress,
            _ => null,
        };
        return keyword is { } k ? (urls, k) : null;
    }

    private static List<string> SplitTopLevelCommas(string value)
    {
        var parts = new List<string>();
        var depth = 0;
        char? quote = null;
        var start = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (quote is { } q) { if (c == q) quote = null; continue; }
            if (c is '"' or '\'') quote = c;
            else if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ',' && depth == 0) { parts.Add(value[start..i]); start = i + 1; }
        }
        parts.Add(value[start..]);
        return parts;
    }

    /// <summary>The absolute URL of a url() cursor whose resource loads and decodes as an
    /// image (Skia's ICO codec reads .cur files), else null so the next entry is tried.</summary>
    private static string? LoadableCursorImage(LayoutNode node, string url)
    {
        var baseUrl = node.DocumentState?.BaseUrl;
        if (Lite.Network.ResourceLoader.FetchImage(url, baseUrl, node.DocumentState?.Session) is null) return null;
        return Lite.Network.UrlUtils.Resolve(url, baseUrl) ?? url;
    }

    public static bool GetPointerEventsNone(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("pointer-events", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("pointer-events");
        return raw == "none";
    }

    /// <summary>Parses the CSS transform property into an SKMatrix. Returns null if none/unset.</summary>
    public static SKMatrix? GetTransform(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("transform", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("transform");
        if (string.IsNullOrWhiteSpace(raw) || raw == "none") return null;

        var result = SKMatrix.Identity;

        // Parse each transform function: rotate(), scale(), translate(), skew(), etc.
        var span = raw.AsSpan();
        while (span.Length > 0)
        {
            span = span.TrimStart();
            var parenIdx = span.IndexOf('(');
            if (parenIdx < 0) break;
            var funcName = span[..parenIdx].Trim().ToString().ToLowerInvariant();
            var closeIdx = span.IndexOf(')');
            if (closeIdx < 0) break;
            var argsStr = span[(parenIdx + 1)..closeIdx].ToString();
            span = span[(closeIdx + 1)..];

            var args = argsStr.Split(',', StringSplitOptions.TrimEntries);

            switch (funcName)
            {
                case "rotate":
                    if (TryParseAngle(args[0], out var deg))
                        result = result.PostConcat(SKMatrix.CreateRotationDegrees(deg));
                    break;
                case "scale":
                    if (float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var sx))
                    {
                        var sy = args.Length > 1 && float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var sy2)
                            ? sy2 : sx;
                        result = result.PostConcat(SKMatrix.CreateScale(sx, sy));
                    }
                    break;
                case "scalex":
                    if (float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var sxOnly))
                        result = result.PostConcat(SKMatrix.CreateScale(sxOnly, 1f));
                    break;
                case "scaley":
                    if (float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var syOnly))
                        result = result.PostConcat(SKMatrix.CreateScale(1f, syOnly));
                    break;
                case "translate":
                    if (TryParseLengthPx(args[0], out var tx))
                    {
                        var ty = args.Length > 1 && TryParseLengthPx(args[1], out var ty2) ? ty2 : 0f;
                        result = result.PostConcat(SKMatrix.CreateTranslation(tx, ty));
                    }
                    break;
                case "translatex":
                    if (TryParseLengthPx(args[0], out var txOnly))
                        result = result.PostConcat(SKMatrix.CreateTranslation(txOnly, 0f));
                    break;
                case "translatey":
                    if (TryParseLengthPx(args[0], out var tyOnly))
                        result = result.PostConcat(SKMatrix.CreateTranslation(0f, tyOnly));
                    break;
                case "skew":
                    if (TryParseAngle(args[0], out var skewX))
                    {
                        var skewY = args.Length > 1 && TryParseAngle(args[1], out var sky) ? sky : 0f;
                        result = result.PostConcat(SKMatrix.CreateSkew(
                            (float)Math.Tan(skewX * Math.PI / 180),
                            (float)Math.Tan(skewY * Math.PI / 180)));
                    }
                    break;
                case "skewx":
                    if (TryParseAngle(args[0], out var skx))
                        result = result.PostConcat(SKMatrix.CreateSkew((float)Math.Tan(skx * Math.PI / 180), 0f));
                    break;
                case "skewy":
                    if (TryParseAngle(args[0], out var sky2))
                        result = result.PostConcat(SKMatrix.CreateSkew(0f, (float)Math.Tan(sky2 * Math.PI / 180)));
                    break;
            }
        }

        return result == SKMatrix.Identity ? null : result;
    }

    internal static bool TryParseAngle(string value, out float degrees)
    {
        degrees = 0f;
        value = value.Trim();
        if (value.EndsWith("deg", StringComparison.OrdinalIgnoreCase))
            return float.TryParse(value[..^3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out degrees);
        if (value.EndsWith("rad", StringComparison.OrdinalIgnoreCase) &&
            float.TryParse(value[..^3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var rad))
        {
            degrees = (float)(rad * 180.0 / Math.PI);
            return true;
        }
        if (value.EndsWith("turn", StringComparison.OrdinalIgnoreCase) &&
            float.TryParse(value[..^4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var turn))
        {
            degrees = turn * 360f;
            return true;
        }
        // Bare number → degrees
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out degrees);
    }

    /// <summary>Returns the raw CSS filter property value, or null if none/unset.</summary>
    public static string? GetFilter(this LayoutNode node)
    {
        var raw = node.TryResolveStyle("filter", out var ov)
            ? ov : node.Style.GetPropertyValueSafe("filter");
        if (string.IsNullOrWhiteSpace(raw) || raw == "none") return null;
        return raw.Trim();
    }

    // Resolved font-family lists: the first part that names an AVAILABLE font (a provisioned
    // test font or an installed family, matched exactly apart from case) and its resolved name.
    // CSS 2.1 §15.3 leaves the initial 'font-family' to the UA; every major browser ships a
    // serif face here (Times New Roman on Windows), and the CSS 2.1 suite's references were
    // authored against those metrics. Arial (a sans face) made every reference that assumes
    // the browser default mis-render (escapes-001, margin-collapse-020/021, the em-inherit
    // pair): the test asks for 'serif' while its reference takes the UA default.
    // A user may prefer another face (PlatformFonts.UserDefault).
    private static readonly string[] s_defaultFontFamilies = [Lite.Layout.PlatformFonts.Serif];
    private static string[] DefaultFontFamilies =>
        Lite.Layout.PlatformFonts.UserDefault is { } preferred ? [preferred] : s_defaultFontFamilies;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> s_fontFamilyCache = new();

    public static string GetFontFamily(this LayoutNode node) => GetFontFamilies(node)[0];

    /// <summary>The ordered list of available font families from the node's computed 'font-family'
    /// list (CSS 2.1 §15.3). The first entry is the primary family; subsequent entries are tried
    /// when a character's glyph is missing from an earlier family (§15.2 / §15.3).</summary>
    public static string[] GetFontFamilies(this LayoutNode node)
    {
        var value = node.TryResolveStyle(PropertyNames.FontFamily, out var ov)
            ? ov
            : node.Style.GetPropertyValueSafe(PropertyNames.FontFamily);
        // A css-wide keyword computed into the family (a `font: inherit` shorthand Lite's own
        // cascade stored) is not a family name — resolve it as the inheritance it declares
        // instead of letting it fall through the matcher to a fallback face. At the root there
        // is nothing to inherit: the UA DEFAULT font applies (the probe would happily "match"
        // the suite's provisioned font literally named 'inherit').
        var trimmedValue = value.Trim();
        if (trimmedValue.Equals("inherit", StringComparison.OrdinalIgnoreCase))
            return node.Parent is { } parent ? parent.GetFontFamilies() : DefaultFontFamilies;
        if (string.IsNullOrEmpty(value) || trimmedValue is "initial" or "unset" or "none") return DefaultFontFamilies;
        return s_fontFamilyCache.GetOrAdd(value, ResolveFontFamilyList) is { Length: > 0 } families ? families : DefaultFontFamilies;
    }

    /// <summary>The available families of a list, empty when there is none.</summary>
    private static string[] ResolveFontFamilyList(string value)
    {
        // §15.3 family-list matching: each name is tried in order; a QUOTED name's internal
        // whitespace is significant ("CSSTest   FamilyName" with three spaces must NOT match
        // the provisioned "CSSTest FamilyName" — Skia's FromFamilyName would fuzzy-match it),
        // and matching is case-insensitive. Every available family is kept in order so missing
        // glyphs can fall back through the list (§15.2); generic keywords terminate the list.
        var resolved = new List<string>();
        foreach (var rawPart in value.Split(','))
        {
            var part = rawPart.Trim();
            if (part.Length == 0) continue;
            var quoted = part[0] is '"' or '\'';
            var name = part.Trim('"', '\'');
            // CSS Fonts 4 §2.1.1: an unquoted identifier that could be misinterpreted as a
            // pre-defined keyword or a CSS-wide keyword is not allowed as a family name — the
            // matcher must not consider it a match, so the whole declaration falls back to the
            // UA default font. Quoted, the same word is an ordinary name the provisioned faces
            // answer to (font-family-rule-011: unquoted 'default' vs "default").
            if (!quoted && name is "inherit" or "initial" or "unset" or "default")
                continue;
            // §15.3.1: an UNQUOTED generic keyword always matches and names the UA's own
            // implementation; it is never an ordinary family. A quoted "sans-serif" is just a
            // family name — the test suites provision fonts under exactly those names to prove
            // the difference, so the keyword must not reach the registry or it renders in them.
            if (!quoted && GenericFamily(name) is { } generic)
            {
                if (!resolved.Contains(generic, StringComparer.OrdinalIgnoreCase)) resolved.Add(generic);
                break;
            }
            if (quoted && Lite.Layout.FontRegistry.HasFamily(name))
            {
                if (!resolved.Contains(name, StringComparer.OrdinalIgnoreCase)) resolved.Add(name);
                continue;
            }
            var mapped = name switch
            {
                "system-ui" or "ui-sans-serif" or "-apple-system" or "BlinkMacSystemFont" => Lite.Layout.PlatformFonts.SystemUi,
                "monospace" or "ui-monospace" => Lite.Layout.PlatformFonts.Monospace,
                // The name, when that face is installed (§15.3); browsers read "Courier", a
                // bitmap face, as "Courier New".
                "Courier" or "Courier New" => Lite.Layout.PlatformFonts.CourierNew,
                _ => name,
            };
            if (Lite.Layout.FontRegistry.HasFamily(mapped))
            {
                if (!resolved.Contains(mapped, StringComparer.OrdinalIgnoreCase)) resolved.Add(mapped);
                continue;
            }
            using var probe = SKTypeface.FromFamilyName(mapped, SKFontStyleWeight.Normal,
                SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
            if (probe is not null && string.Equals(probe.FamilyName, mapped, StringComparison.OrdinalIgnoreCase))
            {
                if (!resolved.Contains(mapped, StringComparer.OrdinalIgnoreCase)) resolved.Add(mapped);
            }
            // Not available: keep trying the remaining parts.
        }
        // Nothing in the list resolved (the caller's part): the fallback is the UA DEFAULT font — the same face an
        // element without any font-family renders in — NOT Skia's fuzzy match of the unknown
        // name (a closest-face pick like Segoe UI differs from the reference's default and
        // fails the whole unknown-family family: font-family-name-017..024).
        return [.. resolved];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> s_genericFamilies =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The system family a CSS generic keyword resolves to (what Skia's font manager
    /// picks for the keyword), or null when <paramref name="name"/> is not a generic.</summary>
    private static string? GenericFamily(string name)
    {
        if (!name.Equals("serif", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("sans-serif", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("monospace", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("cursive", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("fantasy", StringComparison.OrdinalIgnoreCase))
            return null;
        if (name.Equals("monospace", StringComparison.OrdinalIgnoreCase)) return Lite.Layout.PlatformFonts.Monospace;
        // 'serif' asked directly returns Skia's DEFAULT face (Segoe UI on Windows — a sans face
        // whose 1.33em ascent+descent overflows a 1.2 line-height); name the serif face the
        // platform actually ships (PlatformFonts.Serif) as every browser does.
        if (name.Equals("serif", StringComparison.OrdinalIgnoreCase)) return Lite.Layout.PlatformFonts.Serif;
        // Skia knows neither of these on Windows and answers with its default sans face.
        if (name.Equals("cursive", StringComparison.OrdinalIgnoreCase)) return Lite.Layout.PlatformFonts.Cursive;
        if (name.Equals("fantasy", StringComparison.OrdinalIgnoreCase)) return Lite.Layout.PlatformFonts.Fantasy;
        return s_genericFamilies.GetOrAdd(name, static generic =>
        {
            using var typeface = SKTypeface.FromFamilyName(generic.ToLowerInvariant());
            return typeface?.FamilyName ?? "Arial";
        });
    }

    /// <param name="defaultColor">The colour for an undeclared value; <c>null</c> means the
    /// property's initial value is the element's own 'color' (the border colours, §8.5.2).</param>
    private static SKColor GetColor(LayoutNode node, string propertyName, SKColor? defaultColor)
    {
        // `currentColor` resolves to the element's computed `color` (CSS Color §4.4). Check the
        // serialized value FIRST — AngleSharp exposes currentColor as a black Color sentinel,
        // so the RawValue-is-Color branch below would otherwise return black. Guard against
        // self-reference on the color property itself.
        bool IsCurrentColor(string? v) =>
            propertyName != PropertyNames.Color &&
            v is not null &&
            v.Trim().Equals("currentColor", StringComparison.OrdinalIgnoreCase);

        if (node.TryResolveStyle(propertyName, out var overrideValue))
        {
            if (IsCurrentColor(overrideValue)) return node.GetColor();
            var parsed = ParseCssColor(overrideValue);
            if (parsed.HasValue) return parsed.Value;
        }

        if (IsCurrentColor(node.Style.GetPropertyValueSafe(propertyName))) return node.GetColor();

        // Try RawValue (works when AngleSharp exposes the value as a CSS color value)
        if (node.Style.GetProperty(propertyName)?.RawValue is CssColorValue color)
            return new SKColor(color.R, color.G, color.B, color.A);

        // Fallback: parse the serialized CSS string value (e.g. "#3b82f6", "rgb(59,130,246)")
        var str = node.Style.GetPropertyValueSafe(propertyName);
        if (!string.IsNullOrEmpty(str))
        {
            var parsed = ParseCssColor(str);
            if (parsed.HasValue) return parsed.Value;

            // A css-wide keyword that leaked into the stored value (AngleSharp serializes the
            // 'initial' of an omitted shorthand component literally) reads as the property's
            // INITIAL value (CSS 2.1 §6.1); for the border colors that initial is 'currentColor'
            // (css-color-3), resolved against this element's own color — border-color-012's
            // 'border-color: inherit' whose parent's 'border' shorthand omitted the color.
            var keyword = str.Trim().ToLowerInvariant();
            if (keyword is "initial" or "unset")
            {
                var initial = PropertyTable.InitialValue(propertyName);
                if (!string.IsNullOrEmpty(initial))
                {
                    if (initial.Trim().Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
                        return node.GetColor();
                    var parsedInitial = ParseCssColor(initial);
                    if (parsedInitial.HasValue) return parsedInitial.Value;
                }
            }
        }

        return defaultColor ?? node.GetColor();
    }

    internal static SKColor? ParseCssColor(string value)
    {
        value = value.Trim();
        if (string.IsNullOrEmpty(value)) return null;

        var lower = value.ToLowerInvariant();

        if (lower == "transparent") return SKColors.Transparent;

        // rgb(r, g, b) / rgba(r, g, b, a)
        if (lower.StartsWith("rgb") && lower.Contains('(') && lower.EndsWith(')'))
        {
            var inner = lower[(lower.IndexOf('(') + 1)..^1];
            var parts = inner.Split(',');
            if (parts.Length >= 3 &&
                byte.TryParse(parts[0].Trim(), out var r) &&
                byte.TryParse(parts[1].Trim(), out var g) &&
                byte.TryParse(parts[2].Trim(), out var b))
            {
                byte a = 255;
                if (parts.Length == 4 && float.TryParse(parts[3].Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var alpha))
                    a = (byte)(alpha * 255);
                return new SKColor(r, g, b, a);
            }
        }

        // hsl(h, s%, l%) / hsla(h, s%, l%, a)
        if (lower.StartsWith("hsl") && lower.Contains('(') && lower.EndsWith(')'))
        {
            return Rendering.SvgRenderer.ParseHsl(lower);
        }

        // Hex formats.
        if (SKColor.TryParse(value, out var skColor))
            return skColor;

        // CSS named colours. SKColor.TryParse only understands hex, so a keyword arriving here —
        // which is how every colour written into StyleOverrides looks, e.g. the 'red' pulled out
        // of a `background: red url(...)` shorthand — silently fell through to whatever AngleSharp
        // had computed for the element, quietly losing to a lower-specificity rule.
        var named = CssColorValue.FromName(lower);
        if (named.HasValue)
            return new SKColor(named.Value.R, named.Value.G, named.Value.B, named.Value.A);

        return null;
    }

    private static float GetBorderSideWidth(LayoutNode node, string propertyName)
    {
        // Border widths may use any length unit (px/em/rem/…). AngleSharp already resolves the
        // used width to 0 when border-style is none, so we just convert whatever length it gives,
        // resolving em/rem against the element's own font-size.
        // NOTE: this deliberately reads node.Style directly rather than going through
        // TryResolveStyle — making it honour StyleOverrides globally has been tried and breaks
        // Acid2, which relies on the current pseudo/anonymous-box border behaviour. Two override
        // channels ARE honoured here. An INLINE STYLE MUTATION (element.style.borderWidth = …) is
        // an author declaration (§6.4.3) whose key lands in StyleOverrides UNMARKED (JsStyle.Set
        // clears the marking). A PRESENTATIONAL HINT (REC §14.3) is an author-level declaration
        // too: the hint pass stamps its writes into HintAppliedProps, and the hinted used value
        // must be visible in layout geometry, paint and getComputedStyle's used reads
        // (JsComputedStyle reads Box.Border) — rulings-batch-s1-15.md R6/R7 (frameborder=0 →
        // border-*-width 0px must beat the UA 2px inset rule) and the hr size → width ÷ 2 hint
        // (Parser.cs §14.3.12). Only CASCADE-marked keys (CascadeAppliedProps) stay on
        // node.Style: honouring those is what broke Acid2's pseudo/anonymous boxes. Hint keys
        // are honoured for REAL elements only (S1's patch-request proposal,
        // patches/s1-b15-s7-border-box-hint-visibility.md): pseudo/anonymous ('#') boxes keep
        // the pre-batch behaviour exactly, so the Acid2 constraint cannot fire — verified with
        // --suite acid + AcidPrereqTests (rulings-batch-s7-4.md P1).
        // 'ex' is the element's own font's x-height (Ahem: 0.8em, border-top-width-083's 6ex).
        using var font = CssUnits.ForFont(node);
        var hintKey = node.HintAppliedProps.Contains(propertyName);
        // A :hover, :active or :focus rule's width stands while its state does (active-selector-002).
        string? inline = null;
        var overridden = node.DynamicStyles()?.TryGetValue(propertyName, out inline) == true ||
                         node.StyleOverrides.TryGetValue(propertyName, out inline) &&
                         !node.CascadeAppliedProps.Contains(propertyName) &&
                         (!hintKey || !node.TagName.StartsWith("#"));
        if (overridden && inline is not null)
        {
            // Same conversions the node.Style path below applies, on the inline text.
            var text = inline.Trim().ToLowerInvariant();
            var keyword = text switch
            {
                "thin" => 1f,
                "medium" => 3f,
                "thick" => 5f,
                "initial" or "unset" => 3f,
                _ => 0f,
            };
            if (keyword > 0f) return keyword;
            // A zero width is a usable width: the anonymous table boxes stamp 'border-*-width: 0'
            // (§17.2.1 — they take the initial value of every non-inherited property) over the
            // parent's shared style object, and a script may set 'borderWidth = 0'. Falling
            // through painted the parent's border around the anonymous row (caption-position-001,
            // abspos-containing-block-initial-004c/d/005b/d).
            if (CssUnits.TryParse(text, node.GetFontSize(), 0f, 0f, 0f, out var inlinePx) && inlinePx >= 0f)
                return inlinePx;
            // A value that is not a usable width falls through to the declared style.
        }
        var raw = node.Style.GetProperty(propertyName)?.RawValue;
        var computed = raw is CssLengthValue borderLength
            ? CssUnits.ToPx(borderLength, node.GetFontSize(), 0, 0, 0)
            : node.Style.GetPropertyValueSafe(propertyName)?.Trim().ToLowerInvariant() switch
            {
                "thin" => 1f,
                "medium" => 3f,
                "thick" => 5f,
                // A css-wide keyword that leaked into the stored value (AngleSharp serializes
                // the 'initial' of an omitted shorthand component literally) reads as the
                // property's initial width (CSS 2.1 §6.1/§8.5.2): 'medium'. 'unset' is the
                // initial too — border widths are not inherited.
                "initial" or "unset" => 3f,
                _ => 0f,
            };
        if (computed > 0f) return computed;

        var side = propertyName.Replace("border-", "").Replace("-width", "");

        // A NEGATIVE width is invalid: the declaration is dropped, so the initial 'medium' applies
        // wherever that side has a visible style (`border-top-width: -1px` next to
        // `border-top-style: solid` still paints a 3px line). Checked before the shorthand probe
        // below, whose serialized text would report the invalid length as an authored width.
        if (computed < 0f)
        {
            var styleProp = $"border-{side}-style";
            var declaredStyle = (node.TryResolveStyle(styleProp, out var sv)
                ? sv : node.Style.GetPropertyValueSafe(styleProp))?.Trim().ToLowerInvariant();
            return !string.IsNullOrEmpty(declaredStyle) && declaredStyle is not ("none" or "hidden") ? 3f : 0f;
        }

        // A computed 0 is usually genuine, but AngleSharp gets ONE case wrong: in the `border`
        // shorthand with the width omitted (`border: solid black`) it sets border-*-style correctly
        // yet computes border-*-width to 0px instead of the initial 'medium'. That form is very
        // common in the CSS 2.1 suite, and the border silently does not paint at all.
        // Detect it from the shorthand's own text: if it declares a visible style but contains no
        // width token, the used width is 'medium'. An authored zero (`border: 0 solid black`,
        // `border-width: 0`) still has a width token, or no shorthand, so it stays 0.
        foreach (var shorthand in new[] { $"border-{side}", "border" })
        {
            var decl = node.TryResolveStyle(shorthand, out var dv)
                ? dv : node.Style.GetPropertyValueSafe(shorthand);
            if (string.IsNullOrWhiteSpace(decl)) continue;

            string? style = null;
            var hasWidthToken = false;
            foreach (var token in decl.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var t = token.Trim().ToLowerInvariant();
                if (BorderStyleKeywords.Contains(t)) style = t;
                else if (t is "thin" or "medium" or "thick") hasWidthToken = true;
                else if (CssUnits.TryParse(t, node.GetFontSize(), 0, 0, 0, out _)) hasWidthToken = true;
                // Anything else (a colour, including a multi-token rgba(...)) is ignored.
            }
            if (hasWidthToken) return 0f;                       // the zero was authored
            if (style is not null and not "none" and not "hidden") return 3f;   // initial 'medium'
        }

        return 0f;
    }

    private static readonly HashSet<string> BorderStyleKeywords = new(StringComparer.Ordinal)
    { "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset" };

    /// <summary>Returns a size property value or <paramref name="defaultValue"/> when unset/auto/none.
    /// A negative value is invalid for every box dimension ('width', 'height', the min/max pair),
    /// so the declaration is dropped and the property falls back to its initial value — AngleSharp
    /// keeps such a declaration, and using it produced a zero-sized box where the spec asks for
    /// the auto/none behaviour.</summary>
    private static float GetSizeOrDefault(LayoutNode node, string propertyName, float total, float size, float defaultValue, float viewportSize = -1f)
    {
        using var font = CssUnits.ForFont(node);
        var vp = viewportSize >= 0 ? viewportSize : total;
        // Check StyleOverrides first
        if (node.TryResolveStyle(propertyName, out var overrideStr))
        {
            overrideStr = overrideStr.Trim();
            if (overrideStr is "" or "auto" or "none") return defaultValue;
            if (TryEvalCalc(overrideStr, total, size, vp, out var calcPx)) return calcPx < 0f ? defaultValue : calcPx;
            if (CssUnits.TryParse(overrideStr, size, total, vp, vp, out var lp)) return lp < 0f ? defaultValue : lp;
        }

        var raw = node.Style.GetProperty(propertyName)?.RawValue;
        if (raw is null or CssConstantValue<CssLengthValue>) return defaultValue; // auto/none/unset
        if (raw is not CssLengthValue length) return defaultValue;

        var px = CssUnits.ToPx(length, size, total, vp, vp);
        return px < 0f ? defaultValue : px;
    }

    /// <summary>True when a size property's declared value is a negative length — invalid, so the
    /// property behaves as if it had not been declared at all.</summary>
    private static bool IsNegativeSize(LayoutNode node, string propertyName)
    {
        if (node.TryResolveStyle(propertyName, out var ov) && !string.IsNullOrWhiteSpace(ov))
            return CssUnits.TryParse(ov.Trim(), node.GetFontSize(), 0, 0, 0, out var opx) && opx < 0f;
        return node.Style.GetProperty(propertyName)?.RawValue is CssLengthValue l &&
               CssUnits.ToPx(l, node.GetFontSize(), 0, 0, 0) < 0f;
    }

    /// <summary>
    /// Resolves a size CSS property.
    /// <paramref name="total"/> is used for percentage units (e.g. parent content height).
    /// <paramref name="viewportSize"/> is used for vh/vw units; falls back to <paramref name="total"/> when -1.
    /// </summary>
    private static float GetSize(LayoutNode node, string propertyName, float total = 0, float size = 0, float viewportSize = -1f, float defaultValue = 0f)
    {
        // 'ex' is the element's own x-height — except in 'font-size', whose relative units
        // refer to the parent's font.
        using var font = CssUnits.ForFont(propertyName == PropertyNames.FontSize ? node.Parent : node);
        var vp = viewportSize >= 0 ? viewportSize : total;
        // Inline style override (e.g. from element.style.setProperty)
        if (node.TryResolveStyle(propertyName, out var overrideStr))
        {
            overrideStr = overrideStr.Trim();
            if (TryEvalCalc(overrideStr, total, size, vp, out var calcPx))
                return calcPx;
            if (CssUnits.TryParse(overrideStr, size, total, vp, vp, out var lp))
                return lp;
        }

        if (node.Style.GetProperty(propertyName)?.RawValue is CssConstantValue<CssLengthValue>)
        {
            return size == 0 ? total - size : (total - size) / 2f;
        }

        // No usable length value → the property's default. Crucially this is NOT `size`
        // (the font-size, used as the em basis): returning it gave every element a phantom
        // 1em of padding/margin when the value was absent.
        if (node.Style.GetProperty(propertyName)?.RawValue is not CssLengthValue length)
        {
            return defaultValue;
        }

        return CssUnits.ToPx(length, size, total, vp, vp);
    }

    // ── calc() evaluator ──────────────────────────────────────────────────────
    //
    // Grammar (recursive descent):
    //   sum     = product ( ('+' | '-') product )*
    //   product = unary   ( ('*' | '/') unary   )*
    //   unary   = '-' unary | '+' unary | primary
    //   primary = VALUE | '(' sum ')'
    //
    // Units resolved at leaf time:  px em rem % vw vh  — and bare numbers (unitless).

    /// <summary>
    /// Evaluates a CSS <c>calc()</c> expression string to a pixel value.
    /// Returns false when <paramref name="raw"/> does not start with <c>calc(</c>.
    /// </summary>
    internal static bool TryEvalCalc(string raw, float total, float em, float vp, out float result)
    {
        result = 0f;
        if (string.IsNullOrEmpty(raw)) return false;
        raw = raw.Trim();
        if (!raw.StartsWith("calc(", StringComparison.OrdinalIgnoreCase)) return false;

        var inner = StripCalcWrapper(raw);
        if (inner is null) return false;

        // Flatten nested calc() calls into plain parentheses
        inner = System.Text.RegularExpressions.Regex.Replace(
            inner, @"calc\s*\(", "(", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        try
        {
            var tokens = CalcTokenize(inner);
            int pos = 0;
            result = CalcSum(tokens, ref pos, total, em, vp);
            return float.IsFinite(result);
        }
        catch { return false; }
    }

    private static string? StripCalcWrapper(string raw)
    {
        int start = raw.IndexOf('(');
        if (start < 0) return null;
        int depth = 0;
        for (int i = start; i < raw.Length; i++)
        {
            if (raw[i] == '(') depth++;
            else if (raw[i] == ')') { depth--; if (depth == 0) return raw[(start + 1)..i].Trim(); }
        }
        return null;
    }

    // ── Tokenizer ─────────────────────────────────────────────────────────────

    private enum CalcTokType { Value, Plus, Minus, Star, Slash, LParen, RParen }
    private readonly record struct CalcToken(CalcTokType Type, float Number = 0f, string Unit = "");

    private static List<CalcToken> CalcTokenize(string expr)
    {
        var tokens = new List<CalcToken>();
        int i = 0;
        while (i < expr.Length)
        {
            if (char.IsWhiteSpace(expr[i])) { i++; continue; }
            switch (expr[i])
            {
                case '+': tokens.Add(new CalcToken(CalcTokType.Plus)); i++; break;
                case '-': tokens.Add(new CalcToken(CalcTokType.Minus)); i++; break;
                case '*': tokens.Add(new CalcToken(CalcTokType.Star)); i++; break;
                case '/': tokens.Add(new CalcToken(CalcTokType.Slash)); i++; break;
                case '(': tokens.Add(new CalcToken(CalcTokType.LParen)); i++; break;
                case ')': tokens.Add(new CalcToken(CalcTokType.RParen)); i++; break;
                default:
                    if (char.IsDigit(expr[i]) || expr[i] == '.')
                    {
                        int s = i;
                        while (i < expr.Length && (char.IsDigit(expr[i]) || expr[i] == '.')) i++;
                        float.TryParse(expr[s..i], NumberStyles.Float, CultureInfo.InvariantCulture, out var num);
                        int us = i;
                        while (i < expr.Length && (char.IsLetter(expr[i]) || expr[i] == '%')) i++;
                        tokens.Add(new CalcToken(CalcTokType.Value, num, expr[us..i].ToLowerInvariant()));
                    }
                    else i++;
                    break;
            }
        }
        return tokens;
    }

    // ── Recursive descent ─────────────────────────────────────────────────────

    private static float CalcSum(List<CalcToken> t, ref int p, float total, float em, float vp)
    {
        var v = CalcProduct(t, ref p, total, em, vp);
        while (p < t.Count && t[p].Type is CalcTokType.Plus or CalcTokType.Minus)
        {
            var op = t[p++].Type;
            var r = CalcProduct(t, ref p, total, em, vp);
            v = op == CalcTokType.Plus ? v + r : v - r;
        }
        return v;
    }

    private static float CalcProduct(List<CalcToken> t, ref int p, float total, float em, float vp)
    {
        var v = CalcUnary(t, ref p, total, em, vp);
        while (p < t.Count && t[p].Type is CalcTokType.Star or CalcTokType.Slash)
        {
            var op = t[p++].Type;
            var r = CalcUnary(t, ref p, total, em, vp);
            v = op == CalcTokType.Star ? v * r : (r == 0f ? float.NaN : v / r);
        }
        return v;
    }

    private static float CalcUnary(List<CalcToken> t, ref int p, float total, float em, float vp)
    {
        if (p < t.Count && t[p].Type == CalcTokType.Minus) { p++; return -CalcPrimary(t, ref p, total, em, vp); }
        if (p < t.Count && t[p].Type == CalcTokType.Plus) { p++; return CalcPrimary(t, ref p, total, em, vp); }
        return CalcPrimary(t, ref p, total, em, vp);
    }

    private static float CalcPrimary(List<CalcToken> t, ref int p, float total, float em, float vp)
    {
        if (p >= t.Count) return 0f;
        if (t[p].Type == CalcTokType.LParen)
        {
            p++;
            var v = CalcSum(t, ref p, total, em, vp);
            if (p < t.Count && t[p].Type == CalcTokType.RParen) p++;
            return v;
        }
        if (t[p].Type == CalcTokType.Value)
        {
            var tok = t[p++];
            return CssUnits.UnitStringToPx(tok.Unit, tok.Number, em, total, vp, vp);
        }
        return 0f;
    }
}
