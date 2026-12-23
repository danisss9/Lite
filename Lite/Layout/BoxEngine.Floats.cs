using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

internal static partial class BoxEngine
{
    // -------------------------------------------------------------------------
    // Float tracking
    // -------------------------------------------------------------------------

    /// <summary>Represents an active float whose occupied area affects subsequent layout.</summary>
    private record struct ActiveFloat(float Left, float Top, float Right, float Bottom, FloatType Side, float CollapseShift, LayoutNode Node)
    {
        public ActiveFloat(float l, float t, float r, float b, FloatType s, float cs)
            : this(l, t, r, b, s, cs, null) { }
    }

    /// <summary>
    /// Returns the Y at which an element with the given <paramref name="clear"/> value
    /// should start, ensuring it is below any relevant active floats.
    /// </summary>
    private static float ApplyClear(ClearType clear, List<ActiveFloat> floats, float cursorY)
    {
        var bottom = ClearanceBottom(clear, floats);
        return bottom is { } b && b > cursorY ? b : cursorY;
    }

    /// <summary>The lowest bottom outer edge among the floats the given 'clear' value names,
    /// or null when none is relevant. Used for the §9.5.2 clearance amount itself: the cursor
    /// may already be below that edge (a negative clearance), which <see cref="ApplyClear"/>
    /// must not mask.</summary>
    private static float? ClearanceBottom(ClearType clear, List<ActiveFloat> floats)
    {
        if (clear == ClearType.None || floats.Count == 0) return null;
        float? y = null;
        foreach (var f in floats)
        {
            if (clear == ClearType.Both ||
                (clear == ClearType.Left && f.Side == FloatType.Left) ||
                (clear == ClearType.Right && f.Side == FloatType.Right))
            {
                y = y is { } v ? Math.Max(v, f.Bottom) : f.Bottom;
            }
        }
        return y;
    }

    /// <summary>
    /// Computes the available horizontal band at a given Y position,
    /// narrowed by any active floats that overlap vertically.
    /// Returns (effectiveX, effectiveWidth).
    /// </summary>
    private static (float x, float w) AvailableBand(
        List<ActiveFloat> floats, float y, float height,
        float contentX, float contentW)
    {
        var left = contentX;
        var right = contentX + contentW;
        foreach (var f in floats)
        {
            // Float overlaps vertically with the band [y, y+height)?
            if (f.Bottom <= y || f.Top >= y + height) continue;
            if (f.Side == FloatType.Left)
                left = Math.Max(left, f.Right);
            else
                right = Math.Min(right, f.Left);
        }
        return (left, Math.Max(0, right - left));
    }

    /// <summary>The nearest float bottom strictly below <paramref name="y"/>, or null when no
    /// float reaches past it — i.e. the next Y at which the available band can only get wider.</summary>
    private static float? NextFloatBottom(List<ActiveFloat> floats, float y)
    {
        float? best = null;
        foreach (var f in floats)
            if (f.Bottom > y + 0.5f && (best is null || f.Bottom < best))
                best = f.Bottom;
        return best;
    }

    /// <summary>
    /// The highest position at or below <paramref name="y"/> where a box of the given border-box
    /// <paramref name="width"/> and <paramref name="height"/> fits beside the floats, with the band
    /// (absolute left edge and width) it gets there. CSS 2.1 §9.5: a line box or the border box of
    /// a box that establishes a block formatting context must not overlap the margin box of any
    /// float in the same BFC — so the band is measured over the box's WHOLE height, not a 1px
    /// probe at its top: a float whose top starts partway down the box still narrows it
    /// (floats-wrap-top-below-bfc-002l: a 50px BFC at y=50 must not overlap a float starting at
    /// y=75). When the band is too narrow the box moves down to the next float bottom, one float
    /// at a time (the band can only widen there), until it fits or no float reaches lower —
    /// floats-wrap-top-below-003l's box fits beside the lower float at y=75 rather than going
    /// below every float.
    /// </summary>
    private static (float Y, float X, float W) FitBandBelow(
        List<ActiveFloat> floats, float y, float height, float width,
        float contentX, float contentW)
    {
        var h = Math.Max(height, 1f);
        var (bx, bw) = AvailableBand(floats, y, h, contentX, contentW);
        for (var attempt = 0; attempt < 512 && width > bw + 0.5f; attempt++)
        {
            // No float beside the box inside the containing block: it is wider than the block on
            // its own and overflows it where it stands — moving down cannot make it fit inside
            // the band. The caller's border-rectangle check still catches a float that lies
            // outside the containing block but in the box's way (floats-wrap-bfc-with-margin-008).
            if (bx <= contentX + 0.5f && bw >= contentW - 0.5f) break;
            if (NextFloatBottom(floats, y) is not { } next) break;
            y = next;
            (bx, bw) = AvailableBand(floats, y, h, contentX, contentW);
        }
        return (y, bx, bw);
    }

    /// <summary>Width of the narrowest thing that must fit on the first line before it may be
    /// shortened any further: the first atomic inline box, or the first word of the first text
    /// item. Whitespace-only items are skipped — they are dropped at the start of a line. A
    /// forced break (&lt;br&gt;) ends the first line before any following content, and a float is
    /// out of flow (float-no-content-beside-001).</summary>
    private static float FirstUnbreakableWidth(List<InlineItem> items)
    {
        foreach (var item in items)
        {
            switch (item.Kind)
            {
                case InlineItemKind.OutOfFlow or InlineItemKind.InlineEdge:
                    continue;
                case InlineItemKind.LineBreak or InlineItemKind.Float:
                    return 0f;
                case InlineItemKind.Text when item.Text is { } t:
                    var trimmed = t.TrimStartCss();
                    if (trimmed.Length == 0) continue;
                    if (item.Node.GetWhiteSpace() is WhiteSpace.NoWrap or WhiteSpace.Pre) return item.Width;
                    var end = trimmed.IndexOf(' ');
                    var word = end < 0 ? trimmed : trimmed[..end];
                    using (var font = TextMeasure.CreateFont(item.Node))
                        return font.MeasureText(word);
                default:
                    return item.Width;
            }
        }
        return 0f;
    }

    /// <summary><see cref="FirstUnbreakableWidth"/> for a single item: the first word of a text
    /// item (whitespace-only items measure 0), or the whole width of an atomic one. This is the
    /// piece a line box must be able to hold before it may stop shifting downward past float
    /// bottoms (§9.5 rule 7).</summary>
    private static float FirstPieceWidth(InlineItem item)
    {
        if (item.Kind != InlineItemKind.Text) return item.Width;
        if (item.Text is not { } t) return 0f;
        var trimmed = t.TrimStartCss();
        if (trimmed.Length == 0) return 0f;
        if (item.Node.GetWhiteSpace() is WhiteSpace.NoWrap or WhiteSpace.Pre) return item.Width;
        var end = trimmed.IndexOf(' ');
        var word = end < 0 ? trimmed : trimmed[..end];
        using var font = TextMeasure.CreateFont(item.Node);
        return font.MeasureText(word);
    }

    /// <summary>Whether some line of the element's own text, starting at <paramref name="contentY"/>,
    /// gets a band beside the floats that its longest word does not fit in.</summary>
    private static bool HasTooNarrowBand(LayoutNode node, List<ActiveFloat> floats, float contentX, float contentY, float contentW)
    {
        if (string.IsNullOrEmpty(node.DisplayText) || node.GetWhiteSpace() is WhiteSpace.Pre) return false;
        var lowest = floats.Max(f => f.Bottom);
        if (lowest <= contentY) return false;
        using var font = TextMeasure.CreateFont(node);
        var text = node.RenderedText();
        var longest = node.GetWhiteSpace() is WhiteSpace.NoWrap
            ? font.MeasureText(text.Trim())
            : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(word => font.MeasureText(word)).DefaultIfEmpty(0f).Max();
        var lineHeight = Math.Max(node.GetLineHeight(node.GetFontSize()), 1f);
        for (var y = contentY; y < lowest; y += lineHeight)
            if (AvailableBand(floats, y, lineHeight, contentX, contentW) is var (_, width) && width < contentW && width + 0.5f < longest)
                return true;
        return false;
    }

    /// <summary>
    /// The band (absolute left edge and width) of each successive line box of a wrapped text run
    /// starting at <paramref name="startY"/>, ending once no float reaches any lower — from there
    /// on every line has the containing block's full width, which the last entry carries.
    /// Returns null when no float shortens any of them.
    /// </summary>
    private static List<(float X, float Width)>? LineBandsFor(
        List<ActiveFloat> floats, float startX, float startY, float lineHeight,
        float contentX, float contentW, float firstLineWidth)
    {
        if (floats.Count == 0 || lineHeight <= 0f) return null;
        var lowest = floats.Max(f => f.Bottom);
        if (lowest <= startY + 0.5f) return null;

        var bands = new List<(float X, float Width)> { (startX, firstLineWidth) };
        var y = startY + lineHeight;
        // Bounded by the lowest float, so this cannot run away on a tall block.
        while (y < lowest && bands.Count < 512)
        {
            var (bx, bw) = AvailableBand(floats, y, lineHeight, contentX, contentW);
            bands.Add((bx, bw));
            y += lineHeight;
        }
        bands.Add((contentX, contentW));   // below every float: the full band
        return bands;
    }

    /// <summary>Remove floats whose bottom edge is at or above <paramref name="y"/>.</summary>
    private static void RetireFloats(List<ActiveFloat> floats, float y)
    {
        floats.RemoveAll(f => f.Bottom <= y);
    }

    /// <summary>
    /// CSS 2.1 §9.5.1 rules 1, 2, 3, 7, 9: tries to place a float of outer width
    /// <paramref name="outerW"/> on <paramref name="side"/> at vertical position <paramref name="y"/>
    /// within the containing block [<paramref name="contentX"/>, <paramref name="contentX"/> + <paramref name="contentW"/>].
    /// Unlike line boxes (which are clamped to the containing block's horizontal edges), a float
    /// with no same-side float to its outer side may extend past the opposite edge of its
    /// containing block (rule 7), provided it does not overlap an opposite-side float in the same
    /// BFC even when that float lies outside the containing block (rule 3,
    /// floats-rule3-outside-left-001 / floats-rule3-outside-right-001).
    /// </summary>
    private static bool TryPlaceFloatAt(
        List<ActiveFloat> floats, FloatType side, float y, float outerW,
        float contentX, float contentW, out float outerLeft)
    {
        var cbLeft = contentX;
        var cbRight = contentX + contentW;
        var leftEdge = cbLeft;
        var rightEdge = cbRight;
        var minRightFloatLeft = float.PositiveInfinity;
        var maxLeftFloatRight = float.NegativeInfinity;
        var hasLeftFloat = false;
        var hasRightFloat = false;

        foreach (var f in floats)
        {
            if (f.Bottom <= y || f.Top >= y + 1f) continue;
            if (f.Side == FloatType.Left)
            {
                hasLeftFloat = true;
                leftEdge = Math.Max(leftEdge, f.Right);
                maxLeftFloatRight = Math.Max(maxLeftFloatRight, f.Right);
            }
            else
            {
                hasRightFloat = true;
                rightEdge = Math.Min(rightEdge, f.Left);
                minRightFloatLeft = Math.Min(minRightFloatLeft, f.Left);
            }
        }

        if (side == FloatType.Left)
        {
            outerLeft = leftEdge;
            var outerRight = outerLeft + outerW;
            if (outerRight > minRightFloatLeft + 0.5f) return false;
            if (hasLeftFloat && outerRight > cbRight + 0.5f) return false;
            return true;
        }
        else
        {
            var outerRight = rightEdge;
            outerLeft = outerRight - outerW;
            if (outerLeft < maxLeftFloatRight - 0.5f) return false;
            if (hasRightFloat && outerLeft < cbLeft - 0.5f) return false;
            return true;
        }
    }

    private static ActiveFloat LayoutFloat(
        LayoutNode child, FloatType side,
        List<ActiveFloat> floats,
        float contentX, float cursorY, float contentW,
        float viewportWidth, float viewportHeight, float parentContentHeight,
        float openLineY = float.NaN, float openLineUsedW = 0f, float chainOffset = 0f)
    {
        var m = MeasureFloat(child, contentW, viewportHeight, parentContentHeight);
        var outerW = m.OuterWidth;

        // Find placement Y — must not overlap existing floats on the same side
        var placeY = cursorY;

        // CSS 2.1 §9.5.1 (rules 5-6): the top of a float is aligned with the top of the CURRENT
        // line box — a float written after inline content sits beside that content, and only drops
        // below the line when it no longer fits there (rule 7). Without this, `text <img
        // style="float:right">` pushed the image onto its own line under the text.
        if (!float.IsNaN(openLineY) && openLineY < placeY)
        {
            var (_, lbw) = AvailableBand(floats, openLineY, 1, contentX, contentW);
            if (openLineUsedW > 0f
                ? outerW <= lbw - openLineUsedW + 0.5f
                : TryPlaceFloatAt(floats, side, openLineY, outerW, contentX, contentW, out _))
                placeY = openLineY;
        }
        // §9.5.1 rule 5: the outer top of a floating box may not be higher than the outer top of
        // any block or floated box generated by an element earlier in the source document. The
        // cursor already sits at or below earlier blocks' tops; the active floats are the remaining
        // constraint — applied AFTER the open-line join so the join cannot drop the float back
        // above them (floats-146: the right float C may not rise beside A, above the dropped
        // float B).
        foreach (var f in floats) placeY = Math.Max(placeY, f.Top);
        // §9.5.2: 'clear' on a float requires its top outer edge to be below the bottom outer edge
        // of any earlier left-/right-floating boxes (constraint #10, applied to the float's own
        // placement without advancing the normal-flow cursor or retiring earlier floats).
        placeY = ApplyClear(child.GetClear(), floats, placeY);
        // Determine X based on side, respecting existing floats (§9.5.1 rules 1, 2, 3, 7, 9).
        float outerLeft;
        for (int attempt = 0; attempt < 50; attempt++)
        {
            if (TryPlaceFloatAt(floats, side, placeY, outerW, contentX, contentW, out outerLeft))
                goto placed;
            // Slide down past the nearest float bottom
            var nearest = float.MaxValue;
            foreach (var f in floats)
                if (f.Bottom > placeY) nearest = Math.Min(nearest, f.Bottom);
            if (nearest == float.MaxValue) break;
            placeY = nearest;
        }
        // Fallback: place at current position
        outerLeft = side == FloatType.Left ? contentX : contentX + contentW - outerW;

    placed:
        // The float's placement already sits at the running collapsed-margin chain's bottom
        // (placeY = runY + pendingMargin): record that offset so a self-collapsing ancestor's
        // re-anchoring shift only moves the float by the chain's remaining growth.
        return LayoutFloatBox(child, side, m, outerLeft, placeY, viewportWidth, viewportHeight,
                              parentContentHeight, chainOffset);
    }

    /// <summary>A float's used horizontal metrics (§10.3.5 / §10.3.2): its margins (auto used
    /// as 0), padding, border, used content width and the margin-box width placement works
    /// with, plus the replaced intrinsic size when it is a replaced element.</summary>
    private readonly record struct FloatMetrics(EdgeSizes Margin, EdgeSizes Padding, EdgeSizes Border,
        float ContentWidth, float OuterWidth, (float Width, float Height)? Replaced);

    /// <summary>Resolves a float's used width — shared by the direct-child path
    /// (<see cref="LayoutFloat"/>) and the in-run path (<see cref="PlaceInRunFloat"/>), so a
    /// float sizes the same however it was met. §10.3.5 (non-replaced: explicit width or
    /// shrink-to-fit) / §10.3.2 (replaced: the intrinsic size), then §10.4's max-width and
    /// min-width clamps.</summary>
    private static FloatMetrics MeasureFloat(LayoutNode child, float contentW, float viewportHeight,
        float parentContentHeight)
    {
        var fontSize = child.GetFontSize();
        var margin = child.GetMargin(contentW, viewportHeight, fontSize);
        // §10.3.5 (non-replaced) / §10.3.2 (replaced): a floated box's computed 'auto' left/right
        // margins are USED as 0 — the generic resolver's (total-size)/2 split is the in-flow
        // block's §10.3.3 centering rule, which does not apply here (float-non-replaced-width-
        // 001/003/005, float-replaced-width-001/003/005/006/011).
        if (child.IsAutoMarginLeft()) margin.Left = 0f;
        if (child.IsAutoMarginRight()) margin.Right = 0f;
        var padding = child.GetPadding(contentW, viewportHeight, fontSize);
        var border = child.GetBorderWidth();
        // Generated ::before/::after boxes share their originating element's Style object, so
        // non-inherited box edges (margin, padding, border) and width/height must only apply when
        // declared on the pseudo-element itself (floats-114's floated ::before/::after inside a
        // bordered, padded <p>).
        var isPseudo = child.TagName.StartsWith("#pseudo", StringComparison.Ordinal);
        if (isPseudo)
        {
            var ov = child.StyleOverrides;
            bool HasOv(string prop, string shorthand) => ov.ContainsKey(prop) || ov.ContainsKey(shorthand);
            if (!HasOv("margin-top", "margin")) margin.Top = 0f;
            if (!HasOv("margin-right", "margin")) margin.Right = 0f;
            if (!HasOv("margin-bottom", "margin")) margin.Bottom = 0f;
            if (!HasOv("margin-left", "margin")) margin.Left = 0f;
            if (!HasOv("padding-top", "padding")) padding.Top = 0f;
            if (!HasOv("padding-right", "padding")) padding.Right = 0f;
            if (!HasOv("padding-bottom", "padding")) padding.Bottom = 0f;
            if (!HasOv("padding-left", "padding")) padding.Left = 0f;
            bool HasBorderOv(string s) => ov.ContainsKey($"border-{s}-width") || ov.ContainsKey($"border-{s}")
                || ov.ContainsKey("border-width") || ov.ContainsKey("border");
            if (!HasBorderOv("top")) border.Top = 0f;
            if (!HasBorderOv("right")) border.Right = 0f;
            if (!HasBorderOv("bottom")) border.Bottom = 0f;
            if (!HasBorderOv("left")) border.Left = 0f;
        }

        // 'width: 0' is a used width of zero — only an AUTO width shrink-to-fits (floats-153's
        // zero-width float with a negative margin must not grow to its text).
        var hasExplicitW = !child.IsAutoWidth() && (!isPseudo || child.StyleOverrides.ContainsKey("width"));
        var explicitW = hasExplicitW ? child.GetWidth(contentW) : 0f;
        // A floated replaced box (§9.7 makes it block-level) is sized from the image, not
        // shrink-to-fit over children it does not have.
        var replaced = TryResolveReplacedSize(child, contentW, parentContentHeight, viewportHeight);
        if (replaced.HasValue) { explicitW = replaced.Value.Width; hasExplicitW = true; }
        var maxAvail = contentW - margin.Left - margin.Right - border.Left - border.Right - padding.Left - padding.Right;
        float childContentW;
        if (hasExplicitW)
        {
            var isBB = child.Style.GetPropertyValueSafe("box-sizing") == "border-box";
            childContentW = isBB
                ? Math.Max(0, explicitW - border.Left - border.Right - padding.Left - padding.Right)
                : explicitW;
        }
        else
        {
            // Shrink-to-fit (§10.3.5): min(max(min-content, available), max-content).
            childContentW = IntrinsicSizer.ShrinkToFit(child, Math.Max(0f, maxAvail), viewportHeight);
        }
        childContentW = Math.Max(0, childContentW);

        // §10.4: the tentative used width — shrink-to-fit or explicit — is clamped to max-width,
        // then min-width (min wins). The block and abs-pos paths applied this; the float path
        // didn't, so a float's max-width-constrained width never reached its parent's
        // shrink-to-fit (absolute-non-replaced-width-019..024) nor its own box.
        var isBorderBoxW = child.Style.GetPropertyValueSafe("box-sizing") == "border-box";
        var maxW = (!isPseudo || child.StyleOverrides.ContainsKey("max-width"))
            ? child.GetMaxWidth(contentW, fontSize) : float.PositiveInfinity;
        if (maxW < float.PositiveInfinity && !(IsPercentValue(child, "max-width") && contentW <= 0f))
        {
            var maxContent = isBorderBoxW
                ? Math.Max(0f, maxW - border.Left - border.Right - padding.Left - padding.Right) : maxW;
            childContentW = Math.Min(childContentW, maxContent);
        }
        var minW = (!isPseudo || child.StyleOverrides.ContainsKey("min-width"))
            ? child.GetMinWidth(contentW, fontSize) : 0f;
        if (minW > 0f && !(IsPercentValue(child, "min-width") && contentW <= 0f))
        {
            var minContent = isBorderBoxW
                ? Math.Max(0f, minW - border.Left - border.Right - padding.Left - padding.Right) : minW;
            childContentW = Math.Max(childContentW, minContent);
        }
        // §17.5.2.2: a table's width cannot be smaller than the minimum width required by its
        // columns/cells, even when a smaller explicit 'width' is specified on the floated table
        // (floated-table-wider-than-specified).
        if (child.GetDisplay() == DisplayType.Table)
        {
            var tableMinW = TableEngine.MeasureTableContentWidths(child, Math.Max(0f, maxAvail), viewportHeight).SumMin;
            childContentW = Math.Max(childContentW, tableMinW);
        }

        var outerW = margin.Left + border.Left + padding.Left + childContentW + padding.Right + border.Right + margin.Right;
        return new FloatMetrics(margin, padding, border, childContentW, outerW, replaced);
    }

    /// <summary>Lays a float out with its margin box's top-left corner at
    /// (<paramref name="outerLeft"/>, <paramref name="outerTop"/>) — shared by both float paths,
    /// so a float met inside an inline run lays its content out exactly like a direct-child
    /// float: a flex or table float through its own engine, a block float's children always
    /// (an explicit height fixes the box's height, not whether its content exists; §10.6.3 /
    /// §10.6.7 lay the content out either way — stack-floats-001's lime block inside a
    /// 'height: 3em' float), and §10.7's min/max-height clamp.</summary>
    private static ActiveFloat LayoutFloatBox(LayoutNode child, FloatType side, FloatMetrics m,
        float outerLeft, float outerTop, float viewportWidth, float viewportHeight,
        float parentContentHeight, float chainOffset)
    {
        var (margin, padding, border, childContentW, _, replaced) = m;
        var fontSize = child.GetFontSize();
        var placeContentX = outerLeft + margin.Left + border.Left + padding.Left;
        var placeContentY = outerTop + margin.Top + border.Top + padding.Top;

        // Lay out children inside the float
        var isPseudo = child.TagName.StartsWith("#pseudo", StringComparison.Ordinal);
        var isBorderBox = child.Style.GetPropertyValueSafe("box-sizing") == "border-box";
        var explicitH = (!isPseudo || child.StyleOverrides.ContainsKey("height"))
            ? child.GetHeight(parentContentHeight, 0, viewportHeight) : 0f;
        var knownH = explicitH > 0
            ? (isBorderBox ? Math.Max(0, explicitH - border.Top - border.Bottom - padding.Top - padding.Bottom) : explicitH)
            : 0f;
        // §10.7: the children see the CLAMPED height (a 100% child of a 'height: 200px;
        // max-height: 100px' float is 100px tall).
        if (knownH > 0f) knownH = ClampContentHeight(child, knownH, parentContentHeight, border, padding, fontSize);

        var nodeDisplay = child.GetDisplay();
        var childContentH = (nodeDisplay == DisplayType.Flex || nodeDisplay == DisplayType.InlineFlex)
            ? FlexEngine.LayoutFlex(child, placeContentX, placeContentY, childContentW, knownH, viewportWidth, viewportHeight)
            : nodeDisplay == DisplayType.Table
                ? TableEngine.LayoutTable(child, placeContentX, placeContentY, childContentW, viewportWidth, viewportHeight)
                : LayoutChildren(child.Children, placeContentX, placeContentY, childContentW, viewportWidth, viewportHeight, knownH);

        if (childContentH == 0 && !string.IsNullOrEmpty(child.DisplayText))
        {
            using var font = TextMeasure.CreateFont(child);
            var lh = child.GetLineHeight(child.GetFontSize());
            var lines = TextMeasure.WrapText(child.RenderedText(), Math.Max(childContentW, 1f), font, child.GetWhiteSpace(), lh, node: child);
            childContentH = lines.Sum(l => l.Height);
        }
        if (explicitH > 0)
            childContentH = isBorderBox
                ? Math.Max(0, explicitH - border.Top - border.Bottom - padding.Top - padding.Bottom)
                : explicitH;
        if (replaced.HasValue) childContentH = replaced.Value.Height;
        // §10.7: a float's used height clamps to min/max-height like any block's — the float
        // path skipped it, so 'height: 200px; max-height: 100px' stayed 200px
        // (max-height-applies-to-018). A floated <iframe> with an auto height takes §10.6.2's
        // 150px default first.
        else
        {
            if (DefaultObjectHeight(child, parentContentHeight, viewportWidth) is { } frameH) childContentH = frameH;
            childContentH = ClampContentHeight(child, childContentH, parentContentHeight, border, padding, fontSize);
        }

        child.CollapseShiftApplied = chainOffset;
        child.Box = new BoxDimensions
        {
            ContentBox = new SKRect(placeContentX, placeContentY,
                                    placeContentX + childContentW, placeContentY + childContentH),
            Padding = padding,
            Border = border,
            Margin = margin,
        };

        var outerBottom = outerTop + margin.Top + border.Top + padding.Top + childContentH + padding.Bottom + border.Bottom + margin.Bottom;
        var outerRight = outerLeft + margin.Left + border.Left + padding.Left + childContentW + padding.Right + border.Right + margin.Right;
        return new ActiveFloat(outerLeft, outerTop, outerRight, outerBottom, side, chainOffset, child);
    }

    /// <summary>The outcome of placing a float that was met inside an inline run: a positive
    /// <see cref="Shift"/> moves the current line box's already-laid-out content right of the
    /// float (§9.5 — the line box created next to the float is shortened by its margin box, and
    /// content that was already on the line re-flows into the remaining band).</summary>
    private readonly record struct RunFloatPlacement(float Shift)
    {
        public static readonly RunFloatPlacement None = default;
    }

    /// <summary>An inline item's width without the collapsible space it ends with, which is
    /// removed at the end of a line (§16.6.1): text before a float, in a box shrunk to fit both,
    /// leaves the float exactly its room (floats-102).</summary>
    private static float WidthWithoutTrailingSpace(InlineItem item)
    {
        if (item.Kind != InlineItemKind.Text || item.Text is not { Length: > 0 } text || !IsCssSpace(text[^1]) ||
            item.Node?.GetWhiteSpace() is null or WhiteSpace.Pre or WhiteSpace.PreWrap)
            return item.Width;
        using var font = TextMeasure.CreateFont(item.Node);
        var (letter, word) = TextMeasure.SpacingOf(item.Node);
        return TextMeasure.MeasureSingleLine(text.TrimEndCss(), font, -1f, letter, word, item.Node).Width;
    }

    /// <summary>Lays out a float met inside an inline run: the node's content (a subtree or a
    /// text run) lays out at the float's box, and the returned active float narrows every band
    /// from the float's top down. Sizing follows §10.3.5 / §10.3.2 (explicit width, replaced
    /// intrinsic size, or shrink-to-fit, clamped by min/max); the Y placement follows §9.5.1
    /// rules 4-9 — as high as the current line box allows (or, when the run's last line box was
    /// just committed empty of content, on THAT line's top — rule 6 + rule 8, the same open-line
    /// join the direct-child path applies), no higher than an earlier float (rule 5), as far to
    /// its side as the band permits (rule 9), dropping below the line when there is not enough
    /// horizontal room (rule 7).</summary>
    private static RunFloatPlacement PlaceInRunFloat(InlineItem item, List<ActiveFloat> floats,
        float originX, float originY, float lineY, float lineX, float lineHeight, float maxWidth,
        float viewportWidth, float viewportHeight, float bandLeft,
        float openLineY = float.NaN, float openLineUsedW = 0f, float containingBlockHeight = 0f,
        float gluedAfterW = 0f)
    {
        var node = item.Node!;
        var side = node.GetFloat();
        var m = MeasureFloat(node, maxWidth, viewportHeight, containingBlockHeight);
        var outerW = m.OuterWidth;

        // §9.5.1: the float joins the current line box (rules 4/6 — its outer top is the line's
        // top) but may not be higher than an earlier float's outer top (rule 5). Past that floor
        // it is no longer beside the line and the placement becomes the plain slide-down form.
        // The band is measured over the extent the line actually occupies: a float whose top
        // starts partway down the line box still shortens it (§9.5 — a line box is "next to" a
        // float when they overlap vertically).
        var lineTopAbs = originY + lineY;
        var lineH = Math.Max(lineHeight, 1f);
        // §9.5.1 rules 6+8: a float generated while the run's last line box is still "open" in
        // source order — the line a <br> just ended, or the run's last line before a following
        // float — belongs on that line when it fits beside what the line already holds (the
        // same open-line join the direct-child float path applies). The line is closed, so its
        // content cannot re-flow: the fit test below is the whole join condition.
        var joinedLine = false;
        if (!float.IsNaN(openLineY) && originY + openLineY < lineTopAbs - 0.5f)
        {
            var (_, jw) = AvailableBand(floats, originY + openLineY, lineH, originX, maxWidth);
            if (openLineUsedW > 0f
                ? outerW <= jw - openLineUsedW + 0.5f
                : TryPlaceFloatAt(floats, side, originY + openLineY, outerW, originX, maxWidth, out _))
            {
                lineTopAbs = originY + openLineY;
                joinedLine = true;
            }
        }
        var outerTop = lineTopAbs;
        foreach (var f in floats) outerTop = Math.Max(outerTop, f.Top);
        // §9.5.2 constraint #10: 'clear' on an in-run float places its top outer edge below
        // earlier matching floats without advancing the inline flow cursor.
        outerTop = ApplyClear(node.GetClear(), floats, outerTop);
        var dropped = outerTop > lineTopAbs + 0.5f;
        var (bx, bw) = AvailableBand(floats, dropped ? outerTop : lineTopAbs, lineH, originX, maxWidth);
        var contentLeftAbs = originX + bandLeft;
        var contentRightAbs = originX + lineX;
        var lineHasContent = contentRightAbs > contentLeftAbs + 0.5f;
        float provLeft = 0f;
        if (!dropped && !TryPlaceFloatAt(floats, side, lineTopAbs, outerW, originX, maxWidth, out provLeft))
        {
            // Rule 7: not enough horizontal room beside existing floats at the line top.
            // When the line holds content, the float drops below the line box; when the line is
            // still empty (c414-flt-wrap-001's right float after a 1x1 left float), it slides
            // down past the blocking float's bottom without skipping an empty strut height.
            dropped = true;
            if (lineHasContent) outerTop = lineTopAbs + lineH;
        }
        if (!dropped && side == FloatType.Right && lineHasContent)
        {
            // A right float cannot move the line's content leftward: overlapping the line's
            // already-laid-out content (the overflowing nowrap line) drops it below the line.
            // The content glued after the float (no break opportunity at the float) stays on
            // this line too, so it counts as the line's content (float-nowrap-8).
            var provRight = provLeft + outerW;
            if (provLeft < contentRightAbs + gluedAfterW && provRight > contentLeftAbs)
            {
                dropped = true;
                outerTop = lineTopAbs + lineH;
            }
        }
        if (!dropped && side == FloatType.Left && !joinedLine && lineHasContent)
        {
            // Rule 7 on the left side too: re-flowing the line's content beside the float is
            // only possible while the content still fits the remaining band. When it does not
            // — floats-placement-vertical-003's 100px float beside a 5px "H" in a 100px body —
            // the float drops below the line box instead of pushing the content out.
            var contentWOnLine = Math.Max(0f, contentRightAbs - contentLeftAbs);
            if (bx < contentRightAbs && contentWOnLine + gluedAfterW + outerW > bw + 0.5f)
            {
                dropped = true;
                outerTop = lineTopAbs + lineH;
            }
        }
        float outerLeft = provLeft;
        if (dropped)
        {
            // Rule 7 continued: slide downward until either it fits or there are no more floats
            // present (LayoutFloat's loop).
            for (var attempt = 0; attempt < 50; attempt++)
            {
                if (TryPlaceFloatAt(floats, side, outerTop, outerW, originX, maxWidth, out outerLeft))
                    goto placedInRun;
                var nearest = float.MaxValue;
                foreach (var f in floats)
                    if (f.Bottom > outerTop) nearest = Math.Min(nearest, f.Bottom);
                if (nearest == float.MaxValue) break;
                outerTop = nearest;
            }
            outerLeft = side == FloatType.Left ? originX : originX + maxWidth - outerW;
        }
    placedInRun:
        var outerRight = outerLeft + outerW;
        var af = LayoutFloatBox(node, side, m, outerLeft, outerTop, viewportWidth, viewportHeight,
                                containingBlockHeight, 0f);
        floats.Add(af);
        // §9.5: the current line box — created next to the float — is shortened by the float's
        // margin box, and content that was already on the line re-flows into the remaining band
        // (floats-placement-vertical-001a, floats-006, c414-flt-wrap-001). A zero-height float at
        // the line top (af.Bottom <= lineTopAbs, floats-placement-001) does not narrow the line's
        // band and therefore does not shift lineX.
        var reflow = RunFloatPlacement.None;
        if (!dropped && !joinedLine && side == FloatType.Left && af.Bottom > lineTopAbs &&
            outerRight > contentLeftAbs &&
            (outerLeft < contentRightAbs || outerLeft <= contentLeftAbs + 0.5f))
            reflow = new RunFloatPlacement(outerRight - contentLeftAbs);

        return reflow;
    }

    /// <summary>True when an inline box is broken around an IN-FLOW block-level child (§9.2.1.1).
    /// Floated and absolutely/fixed-positioned children are blockified by §9.7 for their own
    /// layout, but they are out of flow and do not split their enclosing inline box
    /// (floats-149's inline wrapper around two floated spans keeps its margin-left).</summary>
    private static bool IsBrokenAroundInFlowBlock(LayoutNode node)
    {
        if (node.GetDisplay() is not (DisplayType.Inline or DisplayType.None)) return false;
        foreach (var child in node.Children)
        {
            if (child.GetFloat() != FloatType.None) continue;
            if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            if (child.GetDisplay() is DisplayType.Block or DisplayType.Flex or DisplayType.Table
                                    or DisplayType.ListItem)
                return true;
        }
        return false;
    }

    /// <summary>CSS 2.1 §9.5: "The border box of a table, a block-level replaced element, or an
    /// element in the normal flow that establishes a new block formatting context (such as an
    /// element with 'overflow' other than 'visible') must not overlap the margin box of any
    /// floats in the same block formatting context as the element itself."</summary>
    private static bool AvoidsFloatsInBfc(LayoutNode child) =>
        EstablishesBlockFormattingContext(child) || IsReplacedImage(child);

    /// <returns>The top the box is placed at, the band (absolute left edge and width) its own layout
    /// solves §10.3.3 in, the wanted border-box width (0 for an 'auto' width), the height the band
    /// was measured over, and whether the band came from <see cref="FitAutoWidthBfcBesideFloats"/>
    /// — such a band must be re-fitted there when the laid-out box outgrows the probe.
    /// <paramref name="probeHeight"/>, when positive, replaces the height taken from the box's
    /// style.</returns>
    private static (float BorderTop, float EffX, float EffW, float WantedW, float ProbeH, bool AutoWidthBand) FitBfcBesideFloats(
        LayoutNode child, List<ActiveFloat> floats, float borderTop,
        float contentX, float contentW, float parentContentHeight, float viewportHeight, float childFontSize,
        float probeHeight = 0f)
    {
        var childPad = child.GetPadding(contentW, viewportHeight, childFontSize);
        if (child.GetDisplay() is DisplayType.Table or DisplayType.InlineTable && TableEngine.IsBorderCollapse(child))
            childPad = default;
        var childBorder = child.GetBorderWidth();
        var horizBp = childBorder.Left + childBorder.Right + childPad.Left + childPad.Right;
        var vertBp = childBorder.Top + childBorder.Bottom + childPad.Top + childPad.Bottom;
        var isHtmlTable = child.TagName == "TABLE";
        var isBB = child.Style.GetPropertyValueSafe("box-sizing") == "border-box" || isHtmlTable;
        var replaced = TryResolveReplacedSize(child, contentW, parentContentHeight, viewportHeight);
        float wantedW;
        if (replaced.HasValue)
        {
            wantedW = (isBB ? Math.Max(0f, replaced.Value.Width - horizBp) : replaced.Value.Width) + horizBp;
        }
        else if (!child.IsAutoWidth())
        {
            var specW = child.GetWidth(contentW);
            wantedW = (isBB ? Math.Max(0f, specW - horizBp) : specW) + horizBp;
        }
        else
        {
            wantedW = 0f;
        }
        var maxW = child.GetMaxWidth(contentW, childFontSize);
        if (maxW < float.PositiveInfinity && !(IsPercentValue(child, "max-width") && contentW <= 0f))
        {
            var maxBorderBox = isBB ? Math.Max(0f, maxW) : maxW + horizBp;
            if (wantedW > maxBorderBox) wantedW = maxBorderBox;
        }
        var minW = child.GetMinWidth(contentW, childFontSize);
        if (minW > 0f && !(IsPercentValue(child, "min-width") && contentW <= 0f))
        {
            var minBorderBox = isBB ? Math.Max(0f, minW) : minW + horizBp;
            if (wantedW < minBorderBox) wantedW = minBorderBox;
        }
        // §17.5.2.2: a table's border box cannot shrink narrower than its minimum content width
        // plus its horizontal border/padding (floats-wrap-bfc-003-left-table / 003-right-table /
        // floats-wrap-bfc-004).
        if (child.GetDisplay() == DisplayType.Table)
        {
            var tableMinBorderBox = TableEngine.MeasureTableContentWidths(child, contentW, viewportHeight).SumMin + horizBp;
            wantedW = Math.Max(wantedW, tableMinBorderBox);
        }

        // §9.5: the BFC's BORDER box must not overlap any float's margin box. Check the box's
        // actual border rectangle against each float over its laid-out height, moving down one
        // float bottom at a time: a 51px start margin in a 50px band leaves no room beside a
        // right float (floats-wrap-bfc-with-margin-004), and a NEGATIVE margin that pulls a
        // 100px BFC left over a left float is blocked too (-009); the same negative margin
        // beside a float on the other side stays put (new-fc-beside-float-with-margin-rtl).
        var marginLeft = child.IsAutoMarginLeft() ? 0f : child.GetMarginLeft(total: contentW, size: childFontSize);
        var marginRight = child.IsAutoMarginRight() ? 0f : child.GetMarginRight(total: contentW, size: childFontSize);
        var autoWidthBfc = !replaced.HasValue && child.IsAutoWidth();
        var bfcRtl = child.Parent?.GetDirection() == "rtl";
        var marginStart = bfcRtl ? marginRight : marginLeft;
        var marginEnd = bfcRtl ? marginLeft : marginRight;
        var inlineMargins = autoWidthBfc ? marginStart + Math.Max(0f, marginEnd) : 0f;

        var probeH = 1f;
        if (replaced.HasValue)
        {
            var repContentH = isBB ? Math.Max(0f, replaced.Value.Height - vertBp) : replaced.Value.Height;
            repContentH = ClampContentHeight(child, repContentH, parentContentHeight, childBorder, childPad, childFontSize);
            probeH = repContentH + vertBp;
        }
        else if (!child.IsAutoHeight() && !IsPercentValue(child, "height"))
        {
            var specH = child.GetHeight(parentContentHeight, childFontSize, viewportHeight);
            var specContentH = isBB ? Math.Max(0f, specH - vertBp) : specH;
            specContentH = ClampContentHeight(child, specContentH, parentContentHeight,
                                              childBorder, childPad, childFontSize);
            probeH = specContentH + vertBp;
        }

        if (probeHeight > 0f) probeH = probeHeight;

        // An 'auto'-width block that is not a table is placed by that rule. A table keeps its
        // shrink-wrapped width, and a fixed-width or replaced box its wanted width: both stay on
        // the path below.
        if (autoWidthBfc && child.GetDisplay() is not (DisplayType.Table or DisplayType.InlineTable))
        {
            var minBorderBox = minW > 0f && !(IsPercentValue(child, "min-width") && contentW <= 0f)
                ? (isBB ? Math.Max(0f, minW) : minW + horizBp) : 0f;
            var maxBorderBox = maxW < float.PositiveInfinity && !(IsPercentValue(child, "max-width") && contentW <= 0f)
                ? (isBB ? Math.Max(0f, maxW) : maxW + horizBp) : float.PositiveInfinity;
            var (autoY, autoX, autoW) = FitAutoWidthBfcBesideFloats(floats, borderTop, Math.Max(probeH, 1f), contentX, contentW,
                marginLeft, marginRight, marginStart, marginEnd, (child.Parent ?? child).GetDirection() == "rtl",
                horizBp, minBorderBox, maxBorderBox);
            if (autoY > borderTop + 0.5f)
            {
                borderTop = autoY;
                RetireFloats(floats, borderTop);
            }
            return (borderTop, autoX, autoW, 0f, probeH, true);
        }

        // §10.3.3: a negative total inline margin "props up" an auto-width BFC's border box to
        // the containing-block width minus its margins. §9.5: a float with zero outer width
        // "cannot be overlapped" and shortens no band, and a negative START margin running into
        // one at the containing block's start edge is absorbed at its edge instead: when the
        // propped box would not fit and would drop below a real float, the box keeps the band
        // width (zero-width-floats-positioning: -50px in a 125px block beside a 0x50 left float
        // and a 25px right float keeps a 100px border box at the origin, instead of a 175px box
        // dropped below both). Without that collision the propping rule stands
        // (zero-width-floats: -50px on both sides still fills 200px; floats-wrap-bfc-*).
        var absorbZeroWidthStart = false;
        if (autoWidthBfc && inlineMargins < 0f)
        {
            var propped = Math.Max(0f, contentW - inlineMargins);
            if (marginStart < 0f)
            {
                var zeroWidthAtStart = false;
                foreach (var f in floats)
                {
                    if (f.Right - f.Left > 0.5f || f.Bottom - f.Top <= 0.5f) continue;
                    if (f.Top > borderTop + 0.5f || f.Bottom <= borderTop + 0.5f) continue;
                    if (bfcRtl ? f.Right >= contentX + contentW - 0.5f : f.Left <= contentX + 0.5f)
                    {
                        zeroWidthAtStart = true;
                        break;
                    }
                }
                if (zeroWidthAtStart)
                {
                    var (probeY, _, _) = FitBandBelow(floats, borderTop, probeH, propped, contentX, contentW);
                    absorbZeroWidthStart = probeY > borderTop + 0.5f;
                }
            }
            if (!absorbZeroWidthStart) wantedW = Math.Max(wantedW, propped);
        }

        var (fitY, fitX, fitW) = FitBandBelow(floats, borderTop, probeH, wantedW, contentX, contentW);
        // ... then confirm the resolved border rectangle is clear of every float (§9.5). The
        // band width only knows the containing block; a border box wider than it (or shifted by
        // margins) can still reach a float that sits outside the containing block.
        var h = Math.Max(probeH, 1f);
        var rtlBox = (child.Parent ?? child).GetDirection() == "rtl";
        var autoBand = wantedW <= 0f;
        var absorbsLeft = absorbZeroWidthStart && !bfcRtl;
        var absorbsRight = absorbZeroWidthStart && bfcRtl;
        float usedLeft = marginLeft, usedRight = marginRight;
        for (var attempt = 0; attempt < 512; attempt++)
        {
            // An auto-width BFC fills the band between the floats. A NEGATIVE margin on a side
            // that a float bounds is absorbed by the float's intrusion: the border edge stays at
            // the band edge instead of being pulled over the float, which §9.5 forbids. An auto
            // BFC with margin-left:-20px in an rtl block beside a 50px left float keeps its
            // 50px border box beside it (new-fc-beside-float-with-margin-rtl) instead of
            // overlapping by 20px and being pushed below.
            usedLeft = autoBand && marginLeft < 0f && (fitX > contentX + 0.5f || absorbsLeft) ? 0f : marginLeft;
            usedRight = autoBand && marginRight < 0f && (fitX + fitW < contentX + contentW - 0.5f || absorbsRight) ? 0f : marginRight;
            var borderW = autoBand ? Math.Max(0f, fitW - usedLeft - usedRight) : wantedW;
            // §10.3.3 anchors the box at the band's right edge when the containing block is rtl,
            // so the start margin there is the RIGHT one and shifts the border box left.
            var leftAbs = rtlBox ? fitX + fitW - usedRight - borderW : fitX + usedLeft;
            var overlaps = false;
            foreach (var f in floats)
            {
                if (f.Bottom <= fitY + 0.5f || f.Top >= fitY + h - 0.5f) continue;
                // §9.5 note: a float with zero outer width or height does not shorten lines and
                // cannot be overlapped — it blocks nothing (zero-width-floats).
                if (f.Right - f.Left <= 0.5f || f.Bottom - f.Top <= 0.5f) continue;
                if (leftAbs < f.Right - 0.5f && leftAbs + borderW > f.Left + 0.5f) { overlaps = true; break; }
            }
            if (!overlaps) break;
            if (NextFloatBottom(floats, fitY) is not { } next) break;
            fitY = next;
            (fitX, fitW) = AvailableBand(floats, fitY, h, contentX, contentW);
        }
        if (fitY > borderTop + 0.5f)
        {
            borderTop = fitY;
            RetireFloats(floats, borderTop);
        }
        // Lay the box out in a band widened by each absorbed margin, so §10.3.3 applied to the
        // box's own (negative) margins lands its border edges on the band edges checked above.
        if (usedLeft != marginLeft) { fitX += usedLeft - marginLeft; fitW -= usedLeft - marginLeft; }
        if (usedRight != marginRight) fitW -= usedRight - marginRight;
        return (borderTop, fitX, fitW, wantedW, probeH, false);
    }

    /// <summary>
    /// CSS 2.1 §9.5 with §10.3.3: the band an 'auto'-width block that establishes a new formatting
    /// context is laid out in beside floats. Only the box's BORDER box has to keep clear of the
    /// floats, so each of its inline edges is the further of the float's intrusion and the box's own
    /// margin on that side (a margin may lie under a float), and its width is §10.3.3's answer for
    /// the space between those edges. A negative total margin sets a lower bound on that border box
    /// — margins plus border box make up the containing block's width, which cannot be negative —
    /// and the box fits beside the floats only while the float intrusions plus that border box stay
    /// within the containing block; past that it goes below them, where §10.3.3 has the full width.
    /// floats-wrap-bfc-with-margin-001: beside a 14px float in a 30px block the 16px band takes
    /// 'margin-left: -16px' and no more — at -16 the box is the band itself; at -17 the lower bound
    /// is 17, 14 + 17 passes 30, and the box goes below the float, 30 + 17 wide. CSS 2 leaves it to
    /// implementations "when a UA may put said element next to the float or by how much said element
    /// may become narrower"; this is the rule browsers share.
    /// </summary>
    private static (float Y, float X, float W) FitAutoWidthBfcBesideFloats(
        List<ActiveFloat> floats, float top, float height,
        float contentX, float contentW, float marginLeft, float marginRight, float marginStart, float marginEnd,
        bool rtl, float horizBp, float minBorderBox, float maxBorderBox)
    {
        var y = top;
        for (var attempt = 0; ; attempt++)
        {
            var (bx, bw) = AvailableBand(floats, y, height, contentX, contentW);
            // Is any float beside the box here, inside its containing block's width? One wholly
            // outside it is not: the box's own layout never reaches it (zero-width-floats: two
            // zero-width floats on the containing block's edges leave 'margin: 0 -50px' filling
            // 200px, as with no float at all).
            var besideFloats = false;
            foreach (var f in floats)
            {
                if (f.Bottom <= y || f.Top >= y + height) continue;
                if (f.Right <= contentX + 0.5f || f.Left >= contentX + contentW - 0.5f) continue;
                besideFloats = true;
                break;
            }
            var floatStart = rtl ? contentX + contentW - (bx + bw) : bx - contentX;
            var floatEnd = rtl ? bx - contentX : contentX + contentW - (bx + bw);
            // Where the border box's edges go, counted in from the containing block's edges, and
            // the band the box's own layout is given: laid out there with its margins, its border
            // box lands between them (§10.3.3).
            var startEdge = floatStart;
            var endEdge = floatEnd;
            var startOffset = floatStart;
            var endOffset = floatEnd;
            if (besideFloats)
            {
                startEdge = Math.Max(floatStart, marginStart);
                endEdge = Math.Max(floatEnd, marginEnd);
                startOffset = Math.Max(0f, startEdge - marginStart);
                endOffset = Math.Max(0f, endEdge - marginEnd);
            }
            var x = contentX + (rtl ? endOffset : startOffset);
            var w = Math.Max(0f, contentW - startOffset - endOffset);
            // §10.3.3 in that band, and the border box the box needs beside the floats: that
            // width, or the lower bound a negative total margin sets.
            var bandBox = Math.Min(Math.Max(Math.Max(0f, w - marginStart - marginEnd - horizBp) + horizBp, minBorderBox), maxBorderBox);
            var fits = !besideFloats;
            if (besideFloats)
            {
                var neededBox = marginStart + marginEnd < 0f ? Math.Max(bandBox, -(marginStart + marginEnd)) : bandBox;
                fits = startEdge + neededBox + floatEnd <= contentW + 0.5f;
            }
            // The border rectangle the box's layout will produce in this band, to confirm against
            // every float: the band only knows the containing block, and a float outside it can
            // still be in the box's way. §10.3.3 measures from the band's right edge in an rtl
            // containing block — the box ends 'margin-right' inside it whichever margin had to
            // give (floats-wrap-bfc-with-margin-003: 'margin-left: 22px' in the 16px band beside
            // a right float leaves the box flush against the float, not at 22px inside it).
            var left = rtl ? x + w - marginRight - bandBox : x + marginLeft;
            var overlaps = false;
            if (fits)
            {
                foreach (var f in floats)
                {
                    if (f.Bottom <= y + 0.5f || f.Top >= y + height - 0.5f) continue;
                    // §9.5 note: a float with zero outer width or height does not shorten lines and
                    // cannot be overlapped — it blocks nothing (zero-width-floats).
                    if (f.Right - f.Left <= 0.5f || f.Bottom - f.Top <= 0.5f) continue;
                    if (left < f.Right - 0.5f && left + bandBox > f.Left + 0.5f) { overlaps = true; break; }
                }
            }
            // Fitting here, or no float left to move past: the box stays. Otherwise down to the next
            // float bottom, where the band can only be wider.
            if (fits && !overlaps || attempt >= 512 || NextFloatBottom(floats, y) is not { } next) return (y, x, w);
            y = next;
        }
    }
}
